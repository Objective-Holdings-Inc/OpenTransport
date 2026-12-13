using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace OpenTransport.Validation;

/// <summary>
/// What a schema text must satisfy before the schema engine reads it, when a caller (or a tool of this repository)
/// gives the text: it is judged by its size, its one strict JSON form, the forms it uses, and the work the engine would
/// do for it, and a text over a limit is refused with a message. The packed schemas are fixed and small and are not
/// judged here.
/// </summary>
/// <remarks>
/// The engine's compiler and evaluator recurse, one frame for each level of subschema in place, and evaluate a
/// subschema once for each way a reference reaches it, so the size of a text says little about the work and the stack
/// it takes: a chain of 1,000 subschemas of 41 KB overflows a 2 MiB stack, and a fan-out of 1.8 KB (each of 28
/// definitions refers twice to the next) takes 82 seconds and 26 GB. A schema whose references loop is evaluated once
/// for each level of the document it is given, which no property of the text bounds, so a text a caller gives may not
/// loop, and a schema file of this repository may loop only through a keyword that moves into the document (a loop in
/// place is evaluated for ever). The analysis follows the references that stay in the text (<c>#</c> and
/// <c>#/pointer</c>, to a subschema) through every keyword that holds a subschema, <c>$defs</c> included, and refuses a
/// text whose longest chain of subschemas passes <see cref="MAX_CHAIN"/> or whose subschemas, each counted once for each
/// way it is reached, pass <see cref="MAX_EXPANSION"/>. Everything that changes what a reference reaches or how the
/// engine reads the text is refused wherever it occurs in the text, because the analysis cannot follow it: a reference
/// that leaves the text, a nested <c>$id</c>, an anchor, a dynamic reference, a dialect other than 2020-12. A pattern is
/// limited in size and may not use a back reference, a member name in length, and the pointers the judging itself builds
/// in total, because the engine's results, its matcher and a pointer made of long names have limits of their own.
/// </remarks>
internal static class SuppliedSchema
{
    /// <summary>The most UTF-8 bytes of a schema text a caller may give.</summary>
    /// <remarks>The packed catalog schema is about 20 KB. A guard against an oversized text, judged before anything is read.</remarks>
    internal const int MAX_BYTES = 48 * 1024;

    /// <summary>The nesting depth the engine's compiler reads a schema at (its reader's default); a deeper text does not compile.</summary>
    internal const int READ_DEPTH = 64;

    /// <summary>The most subschemas in one chain, references included: the stack of the engine holds one frame for each.</summary>
    internal const int MAX_CHAIN = 128;

    /// <summary>The most subschemas a schema stands for, each counted once for each way it is reached; a pattern counts its size over 32.</summary>
    internal const int MAX_EXPANSION = 20_000;

    /// <summary>The most characters of a pattern: the cost of a match is the size of the pattern times the size of the text.</summary>
    internal const int MAX_PATTERN_CHARACTERS = 1024;

    /// <summary>The most characters of JSON pointer the judging builds, in all: a pointer is as long as the names on its way.</summary>
    internal const int MAX_POINTER_CHARACTERS = 4 * 1024 * 1024;

    /// <summary>The one dialect a supplied schema may name: the keywords the analysis follows are the ones of 2020-12.</summary>
    private const string DIALECT = "https://json-schema.org/draft/2020-12/schema";

    // keywords that change what a reference reaches or how it is found, or that name subschemas the analysis does not follow
    // (`dependencies` holds subschemas in the drafts before 2019-09)
    private static readonly string[] Unfollowed =
    [
        "$dynamicRef",
        "$recursiveRef",
        "$anchor",
        "$dynamicAnchor",
        "$recursiveAnchor",
        "dependencies",
    ];

    // the keywords whose members are names the author chose, not keywords
    private static readonly string[] NameMaps =
    [
        "properties",
        "patternProperties",
        "dependentSchemas",
        "$defs",
        "definitions",
    ];

    /// <summary>The refusal of a schema text, or null when the engine may read it.</summary>
    /// <param name="text">The schema text.</param>
    /// <param name="allowLoops">
    /// True for a schema file of this repository (a recursive schema of a document, which a reviewed file may be),
    /// false for a text a caller gives: a loop in it is evaluated once for each level of the document.
    /// </param>
    public static string? Refusal(string text, bool allowLoops) => Judge(text, allowLoops).Refusal;

    /// <summary>The refusal of a schema text over the most bytes, or null: judged before anything reads the text.</summary>
    public static string? SizeRefusal(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        // a character is at least one byte and at most four, so the encoder is asked only for a text that may fit
        if (text.Length > MAX_BYTES * 4)
        {
            return $"it is over {(MAX_BYTES * 4).ToString(CultureInfo.InvariantCulture)} bytes and the most is {MAX_BYTES.ToString(CultureInfo.InvariantCulture)}";
        }

        var bytes = Encoding.UTF8.GetByteCount(text);
        return bytes > MAX_BYTES
            ? $"it is {bytes.ToString(CultureInfo.InvariantCulture)} bytes and the most is {MAX_BYTES.ToString(CultureInfo.InvariantCulture)}"
            : null;
    }

    /// <summary>The refusal of a schema text (or null), and how many subschemas it stands for, each counted for each way it is reached.</summary>
    public static (string? Refusal, long Expanded) Judge(string text, bool allowLoops)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (SizeRefusal(text) is { } tooLarge)
        {
            return (tooLarge, 0);
        }

        // the engine reads text with one strict form: the gate refuses what it would throw for or read in two ways
        if (DocumentGate.Check(text, READ_DEPTH, DocumentGateMode.Strict) is { } fault)
        {
            return (fault, 0);
        }

        using var document = JsonDocument.Parse(
            text,
            new JsonDocumentOptions { MaxDepth = READ_DEPTH }
        );
        var pointers = new PointerBudget { StrictPatterns = !allowLoops };
        if (Scan(document.RootElement, string.Empty, null, 0, pointers) is { } scanned)
        {
            return (scanned, 0);
        }

        var result = new Analysis(document.RootElement, allowLoops, pointers).Run();
        return (result.Refusal, result.Expanded);
    }

    /// <summary>The longest chain and the expansion of a schema text that passes <see cref="Refusal"/>; for the tests.</summary>
    internal static (long Expanded, int Chain) Measure(string text)
    {
        using var document = JsonDocument.Parse(
            text,
            new JsonDocumentOptions { MaxDepth = READ_DEPTH }
        );
        var result = new Analysis(
            document.RootElement,
            allowLoops: false,
            new PointerBudget()
        ).Run();
        return (result.Expanded, result.Chain);
    }

    /// <summary>The characters of pointer the judging may still build.</summary>
    private sealed class PointerBudget
    {
        private long _left = MAX_POINTER_CHARACTERS;

        /// <summary>True for a text a caller gives: its patterns may not use what makes a match take exponential time.</summary>
        public bool StrictPatterns { get; init; }

        /// <summary>The refusal when <paramref name="length"/> characters do not fit, or null.</summary>
        public string? Spend(int length)
        {
            _left -= length;
            return _left < 0
                ? $"its member names, repeated into the pointers of its subschemas, make more than {MAX_POINTER_CHARACTERS.ToString(CultureInfo.InvariantCulture)} characters of pointer"
                : null;
        }
    }

    // Every value of the text, whatever keyword holds it (a value of enum or const that looks like a keyword is refused too:
    // the analysis would have to know what it is). The text is at most READ_DEPTH levels deep, so the recursion is short.
    private static string? Scan(
        JsonElement element,
        string pointer,
        string? key,
        int depth,
        PointerBudget pointers
    )
    {
        if (
            key is not null
            && KeywordRefusal(element, pointer, key, depth == 1, pointers.StrictPatterns)
                is { } refusal
        )
        {
            return refusal;
        }

        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (var member in element.EnumerateObject())
                {
                    var childPointer = pointer + "/" + CatalogChecker.Escape(member.Name);
                    var spent =
                        pointers.Spend(childPointer.Length)
                        ?? NameRefusal(member.Name, childPointer);
                    if (spent is not null)
                    {
                        return spent;
                    }

                    // the names under patternProperties are patterns
                    if (
                        key == "patternProperties"
                        && PatternRefusal(member.Name, pointers.StrictPatterns)
                            is { } patternRefusal
                    )
                    {
                        return $"the pattern at '{childPointer}' {patternRefusal}";
                    }

                    // the members of properties and the like are names that the author chose, not keywords: only what is
                    // inside the schema each one holds is read as keywords. A schema is never a string, so a string there
                    // is read as a keyword in any context (a reference may land on such a map and the engine read it as a schema).
                    var isNameMap = key is not null && Array.IndexOf(NameMaps, key) >= 0;
                    var isKeyword = !isNameMap || member.Value.ValueKind == JsonValueKind.String;
                    if (
                        Scan(
                            member.Value,
                            childPointer,
                            isKeyword ? member.Name : null,
                            depth + 1,
                            pointers
                        ) is
                        { } inner
                    )
                    {
                        return inner;
                    }
                }

                break;
            case JsonValueKind.Array:
                var index = 0;
                foreach (var item in element.EnumerateArray())
                {
                    var childPointer =
                        pointer + "/" + (index++).ToString(CultureInfo.InvariantCulture);
                    if (pointers.Spend(childPointer.Length) is { } spent)
                    {
                        return spent;
                    }

                    if (Scan(item, childPointer, null, depth + 1, pointers) is { } inner)
                    {
                        return inner;
                    }
                }

                break;
            default:
                break;
        }

        return null;
    }

    // `atRoot`: the member is a member of the root object of the text.
    private static string? KeywordRefusal(
        JsonElement value,
        string pointer,
        string key,
        bool atRoot,
        bool strictPatterns
    )
    {
        if (Array.IndexOf(Unfollowed, key) >= 0)
        {
            return $"it uses '{key}' at '{pointer}', which a supplied schema may not: only references inside the text (#, #/pointer) are followed, and the keywords of 2020-12";
        }

        if (key == "$id" && !atRoot)
        {
            return $"it uses '$id' at '{pointer}', which a supplied schema may only have at its root: it would change what a reference reaches";
        }

        if (
            key == "$id"
            && value.ValueKind == JsonValueKind.String
            && IsMetaSchemaUri(value.GetString()!)
        )
        {
            return $"it names itself with the identifier of a meta-schema at '{pointer}', which the engine resolves to its own copy";
        }

        if (key == "$schema" && (!atRoot || !IsString(value, DIALECT)))
        {
            return $"it names a dialect at '{pointer}': a supplied schema is 2020-12, named once at its root as {DIALECT}";
        }

        if (key == "pattern" && value.ValueKind == JsonValueKind.String)
        {
            return PatternRefusal(value.GetString() ?? string.Empty, strictPatterns) is { } refusal
                ? $"the pattern at '{pointer}' {refusal}"
                : null;
        }

        if (key == "$ref" && value.ValueKind == JsonValueKind.String)
        {
            return ReferenceRefusal(value.GetString()!, pointer);
        }

        return null;
    }

    // A reference is # or #/ followed by the characters of a URI fragment that need no decoding: the engine parses it as a URI
    // and the analysis reads it as written, so they must read the same names.
    private static string? ReferenceRefusal(string reference, string pointer)
    {
        if (reference != "#" && !reference.StartsWith("#/", StringComparison.Ordinal))
        {
            return $"it refers to '{reference}' at '{pointer}', which does not stay in the text: only #, and #/pointer are followed";
        }

        foreach (var c in reference.AsSpan(1))
        {
            if (!IsFragmentCharacter(c))
            {
                return $"it refers to '{reference}' at '{pointer}' with a character that a URI fragment writes as an escape: write the names plainly (letters, digits and -._~!$&'()*+,;=:@/?)";
            }
        }

        return EscapedLength(reference) > CompiledSchema.MAX_DESCRIBED_NAME_BYTES
            ? $"it refers to a pointer over {CompiledSchema.MAX_DESCRIBED_NAME_BYTES.ToString(CultureInfo.InvariantCulture)} bytes at '{pointer}'"
            : null;
    }

    // RFC 3986: the characters of a fragment that are not written as a percent escape
    private static bool IsFragmentCharacter(char c) =>
        c
            is >= 'a'
                and <= 'z'
                or >= 'A'
                and <= 'Z'
                or >= '0'
                and <= '9'
                or '-'
                or '.'
                or '_'
                or '~'
                or '!'
                or '$'
                or '&'
                or '\''
                or '('
                or ')'
                or '*'
                or '+'
                or ','
                or ';'
                or '='
                or ':'
                or '@'
                or '/'
                or '?';

    private static bool IsMetaSchemaUri(string id) =>
        id.StartsWith("https://json-schema.org/", StringComparison.OrdinalIgnoreCase)
        || id.StartsWith("http://json-schema.org/", StringComparison.OrdinalIgnoreCase);

    private static bool IsString(JsonElement value, string expected) =>
        value.ValueKind == JsonValueKind.String
        && string.Equals(value.GetString(), expected, StringComparison.Ordinal);

    // a member name of the text appears in the locations of the results of the engine, which are limited in length
    private static string? NameRefusal(string name, string pointer) =>
        EscapedLength(name) > CompiledSchema.MAX_DESCRIBED_NAME_BYTES
            ? $"it has a member name of more than {CompiledSchema.MAX_DESCRIBED_NAME_BYTES.ToString(CultureInfo.InvariantCulture)} bytes at '{pointer}'"
            : null;

    private static int EscapedLength(string text)
    {
        var length = Encoding.UTF8.GetByteCount(text);
        foreach (var c in text)
        {
            if (c is '~' or '/')
            {
                length++;
            }
        }

        return length;
    }

    // Why a pattern may not be matched, or null. A back reference makes a match take time that no size bounds, and so does a
    // look-around or a counted repeat of a group in a pattern a caller gives (`(.|.){0,40}` takes time exponential in the repeat
    // count, which the engine's own timeout of a second for each match is the only bound of); a schema file of this
    // repository is reviewed and may use them. The cost of any other match is the size of the pattern times the size of the text.
    private static string? PatternRefusal(string pattern, bool strict)
    {
        if (pattern.Length > MAX_PATTERN_CHARACTERS)
        {
            return $"is {pattern.Length.ToString(CultureInfo.InvariantCulture)} characters long and the most is {MAX_PATTERN_CHARACTERS.ToString(CultureInfo.InvariantCulture)}";
        }

        var inClass = false;
        for (var i = 0; i < pattern.Length; i++)
        {
            var c = pattern[i];
            if (c == '\\')
            {
                if (i + 1 < pattern.Length && pattern[i + 1] is >= '1' and <= '9' or 'k')
                {
                    return "uses a back reference, which takes time that no limit of the text bounds";
                }

                i++;
                continue;
            }

            if (inClass)
            {
                inClass = c != ']';
                continue;
            }

            if (c == '[')
            {
                inClass = true;
            }
            else if (
                strict
                && c == '('
                && i + 2 < pattern.Length
                && pattern[i + 1] == '?'
                && (
                    pattern[i + 2] is '=' or '!'
                    || (
                        pattern[i + 2] == '<'
                        && i + 3 < pattern.Length
                        && pattern[i + 3] is '=' or '!'
                    )
                )
            )
            {
                return "uses a look-around, which takes time that no limit of the text bounds";
            }
            else if (
                strict
                && c == ')'
                && i + 2 < pattern.Length
                && pattern[i + 1] == '{'
                && char.IsAsciiDigit(pattern[i + 2])
            )
            {
                return "repeats a group a counted number of times, which takes time that no limit of the text bounds";
            }
        }

        return null;
    }

    private readonly record struct Result(long Expanded, int Chain, string? Refusal);

    private sealed class Analysis(JsonElement root, bool allowLoops, PointerBudget pointers)
    {
        // the keywords that hold subschemas, and whether the subschema is evaluated against something else than the
        // instance the keyword is at (a part of it: a property, an item): a loop through one of those is bounded by the document
        private static readonly string[] InPlaceSingle = ["not", "if", "then", "else"];

        private static readonly string[] ConsumingSingle =
        [
            "items",
            "additionalItems",
            "additionalProperties",
            "unevaluatedProperties",
            "unevaluatedItems",
            "contains",
            "propertyNames",
            "contentSchema",
        ];

        private static readonly string[] InPlaceList = ["allOf", "anyOf", "oneOf"];

        private static readonly string[] ConsumingList = ["prefixItems", "items"];

        private static readonly string[] InPlaceMap = ["dependentSchemas", "$defs", "definitions"];

        private static readonly string[] ConsumingMap = ["properties", "patternProperties"];

        // the pointers of the subschemas of the text, found without following a reference: a reference may name only these
        private readonly HashSet<string> _positions = new(StringComparer.Ordinal);

        // the expansion and the chain of each subschema reached, by its JSON pointer in the text
        private readonly Dictionary<string, (long Expanded, int Chain)> _known = new(
            StringComparer.Ordinal
        );

        // the subschemas on the way down, by their place on it, and how many of the steps of the way move into the document
        private readonly Dictionary<string, int> _onTheWay = new(StringComparer.Ordinal);
        private readonly List<int> _consuming = [0];

        private string? _refusal;

        public Result Run()
        {
            Collect(root, string.Empty);
            if (_refusal is null)
            {
                var (expanded, chain, _) = Expand(root, string.Empty, 1, false);
                return new Result(expanded, chain, _refusal);
            }

            return new Result(1, 1, _refusal);
        }

        // the subschemas of the text, where they are written (the structure of the text, no reference followed)
        private void Collect(JsonElement schema, string pointer)
        {
            if (_refusal is not null || schema.ValueKind != JsonValueKind.Object)
            {
                return;
            }

            _positions.Add(pointer);
            foreach (
                var (childPointer, child, _) in Children(schema, pointer, followReferences: false)
            )
            {
                Collect(child, childPointer);
            }
        }

        // Returns the expansion, the chain, and the place on the way of the highest subschema that a reference in this one
        // goes back to (int.MaxValue when none): what is known of a subschema that goes back above itself is not all of it.
        private (long Expanded, int Chain, int GoesBackTo) Expand(
            JsonElement schema,
            string pointer,
            int depth,
            bool consumes
        )
        {
            if (_refusal is not null || schema.ValueKind != JsonValueKind.Object)
            {
                return (1, 1, int.MaxValue);
            }

            if (_known.TryGetValue(pointer, out var known))
            {
                Check(depth + known.Chain - 1, known.Expanded);
                return (known.Expanded, known.Chain, int.MaxValue);
            }

            // one frame for each call: the depth is bounded by the limit, so is the stack of the analysis
            if (depth > MAX_CHAIN)
            {
                _refusal =
                    $"its subschemas nest more than {MAX_CHAIN.ToString(CultureInfo.InvariantCulture)} levels, references included, at '{pointer}'";
                return (1, 1, int.MaxValue);
            }

            var place = depth - 1;
            _onTheWay[pointer] = place;
            _consuming.Add(_consuming[^1] + (consumes ? 1 : 0));
            long expanded = 1 + PatternCost(schema);
            var chain = 1;
            var goesBackTo = int.MaxValue;
            foreach (
                var (childPointer, child, childConsumes) in Children(
                    schema,
                    pointer,
                    followReferences: true
                )
            )
            {
                if (_refusal is not null)
                {
                    break;
                }

                if (_onTheWay.TryGetValue(childPointer, out var target))
                {
                    // the steps from that subschema to here, and this one: does any of them move into the document?
                    var movesIntoTheDocument =
                        childConsumes || _consuming[^1] - _consuming[target + 1] > 0;
                    if (!movesIntoTheDocument)
                    {
                        _refusal =
                            $"its references loop at '{childPointer}' without moving into the document: it would be evaluated for ever";
                        break;
                    }

                    if (!allowLoops)
                    {
                        _refusal =
                            $"its references loop at '{childPointer}': a subschema that refers to itself is evaluated once for each level of the document, which no limit of the text bounds";
                        break;
                    }

                    // counted once: the document bounds the recursion of a reviewed schema
                    expanded++;
                    goesBackTo = Math.Min(goesBackTo, target);
                    continue;
                }

                var (childExpanded, childChain, childGoesBackTo) = Expand(
                    child,
                    childPointer,
                    depth + 1,
                    childConsumes
                );
                expanded = Math.Min(expanded + childExpanded, MAX_EXPANSION + 1L);
                chain = Math.Max(chain, childChain + 1);
                goesBackTo = Math.Min(goesBackTo, childGoesBackTo);
                Check(depth + chain - 1, expanded);
            }

            _onTheWay.Remove(pointer);
            _consuming.RemoveAt(_consuming.Count - 1);
            // what is known of a subschema that goes back above itself depends on the way it was reached: it is not kept
            if (goesBackTo >= place)
            {
                _known[pointer] = (expanded, chain);
            }

            return (expanded, chain, goesBackTo < place ? goesBackTo : int.MaxValue);
        }

        // a pattern costs the size of the pattern times the size of the text it is matched against: its size over 32 more units
        private static long PatternCost(JsonElement schema)
        {
            long cost = 0;
            if (
                schema.TryGetProperty("pattern"u8, out var pattern)
                && pattern.ValueKind == JsonValueKind.String
            )
            {
                cost += pattern.GetString()!.Length / 32;
            }

            if (
                schema.TryGetProperty("patternProperties"u8, out var patterns)
                && patterns.ValueKind == JsonValueKind.Object
            )
            {
                foreach (var member in patterns.EnumerateObject())
                {
                    cost += member.Name.Length / 32;
                }
            }

            return cost;
        }

        private void Check(int chain, long expanded)
        {
            if (_refusal is null && chain > MAX_CHAIN)
            {
                _refusal =
                    $"its subschemas nest more than {MAX_CHAIN.ToString(CultureInfo.InvariantCulture)} levels, references included";
            }
            else if (_refusal is null && expanded > MAX_EXPANSION)
            {
                _refusal =
                    $"its references expand to more than {MAX_EXPANSION.ToString(CultureInfo.InvariantCulture)} subschemas";
            }
        }

        // The subschemas an object schema holds or, when references are followed, refers to, each with its JSON pointer in
        // the text and whether it is evaluated against a part of the instance.
        private IEnumerable<(string Pointer, JsonElement Schema, bool Consumes)> Children(
            JsonElement schema,
            string pointer,
            bool followReferences
        )
        {
            foreach (var member in schema.EnumerateObject())
            {
                var name = member.Name;
                var value = member.Value;
                if (name == "$ref")
                {
                    if (
                        followReferences
                        && value.ValueKind == JsonValueKind.String
                        && Resolve(value.GetString()!) is { } target
                    )
                    {
                        yield return (target.Pointer, target.Schema, false);
                    }
                }
                else if (
                    value.ValueKind == JsonValueKind.Object
                    && (IsIn(InPlaceMap, name) || IsIn(ConsumingMap, name))
                )
                {
                    var consumes = IsIn(ConsumingMap, name);
                    foreach (var entry in value.EnumerateObject())
                    {
                        yield return (Join(pointer, name, entry.Name), entry.Value, consumes);
                    }
                }
                else if (
                    value.ValueKind == JsonValueKind.Array
                    && (IsIn(InPlaceList, name) || IsIn(ConsumingList, name))
                )
                {
                    var consumes = IsIn(ConsumingList, name);
                    var index = 0;
                    foreach (var item in value.EnumerateArray())
                    {
                        yield return (
                            Join(pointer, name, (index++).ToString(CultureInfo.InvariantCulture)),
                            item,
                            consumes
                        );
                    }
                }
                else if (IsIn(InPlaceSingle, name) || IsIn(ConsumingSingle, name))
                {
                    yield return (Join(pointer, name, null), value, IsIn(ConsumingSingle, name));
                }
            }
        }

        private static bool IsIn(string[] names, string name) => Array.IndexOf(names, name) >= 0;

        private string Join(string pointer, string keyword, string? entry)
        {
            var joined =
                pointer
                + "/"
                + CatalogChecker.Escape(keyword)
                + (entry is null ? string.Empty : "/" + CatalogChecker.Escape(entry));
            _refusal ??= pointers.Spend(joined.Length);
            return joined;
        }

        // The pointer and the element a reference names, or null when it names nothing; a reference that names something that
        // is no subschema of the text (a keyword's map, the data of an enum) is refused, because the engine would read it as a
        // schema in a way the analysis does not. The reference is # or #/pointer of plain names (the scan refused every other form).
        private (string Pointer, JsonElement Schema)? Resolve(string reference)
        {
            var current = root;
            var pointer = new StringBuilder();
            foreach (
                var encoded in reference.Length == 1
                    ? Array.Empty<string>()
                    : reference[2..].Split('/')
            )
            {
                var segment = encoded
                    .Replace("~1", "/", StringComparison.Ordinal)
                    .Replace("~0", "~", StringComparison.Ordinal);
                if (
                    current.ValueKind == JsonValueKind.Object
                    && current.TryGetProperty(segment, out var member)
                )
                {
                    current = member;
                }
                else if (
                    current.ValueKind == JsonValueKind.Array
                    && IsIndex(segment, out var index)
                    && index < current.GetArrayLength()
                )
                {
                    current = current[index];
                }
                else
                {
                    return null;
                }

                pointer.Append('/').Append(CatalogChecker.Escape(segment));
            }

            var text = pointer.ToString();
            if (current.ValueKind == JsonValueKind.Object && !_positions.Contains(text))
            {
                _refusal ??=
                    $"it refers to '{reference}', which is not a subschema of the text (a map of subschemas, the data of an enum or a const): the engine would read it as a schema";
                return null;
            }

            return (text, current);
        }

        // An index of an array in a pointer: digits without a leading zero (RFC 6901).
        private static bool IsIndex(string segment, out int index)
        {
            index = 0;
            return segment.Length > 0
                && (segment == "0" || segment[0] != '0')
                && int.TryParse(
                    segment,
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out index
                );
        }
    }
}
