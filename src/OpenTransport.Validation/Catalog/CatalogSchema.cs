// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace OpenTransport.Validation;

/// <summary>
/// Validates a catalog against <c>spec/catalog.schema.json</c> and turns each fault into a catalog code
/// (the schema definition that failed names the code), and lints the schema itself.
/// </summary>
internal sealed class CatalogSchema
{
    private const string DEFS_PREFIX = "#/$defs/";

    /// <summary>
    /// The <c>then</c> and <c>else</c> subschemas that refine a value another schema declares and closes: the two format
    /// branches of the root, the two operation refinements and the three file-shape conditions. No other <c>then</c> or
    /// <c>else</c> is excused from closing its objects.
    /// </summary>
    private static readonly HashSet<string> RefinementLocations =
    [
        with(StringComparer.Ordinal),
        "#/allOf/0/then",
        "#/allOf/1/then",
        DEFS_PREFIX + "operation10/then",
        DEFS_PREFIX + "operation11/then",
        DEFS_PREFIX + "fileOperation/allOf/0/then",
        DEFS_PREFIX + "fileOperation/allOf/1/then",
        DEFS_PREFIX + "fileOperation/allOf/2/else",
    ];

    /// <summary>The most characters of the <c>pattern</c> of a service, a hub and an operation (OT-CAT-071, <c>maxLength</c> of the schema).</summary>
    internal const int MAX_PATTERN_LENGTH = 8192;

    /// <summary>The most UTF-16 code units of a document value that a finding message quotes.</summary>
    internal const int MAX_QUOTED_LENGTH = 64;

    /// <summary>The keywords whose failure is a fault of the value itself; the others only report that a child failed.</summary>
    private static readonly HashSet<string> LeafKeywords =
    [
        with(StringComparer.Ordinal),
        "type",
        "const",
        "enum",
        "pattern",
        "minimum",
        "maximum",
        "minLength",
        "maxLength",
        "minItems",
        "maxItems",
        "uniqueItems",
        "required",
    ];

    /// <summary>
    /// Failed schema locations and the codes they stand for, with the message ({0} is the value); the first
    /// match wins, every other failure is <c>schema</c>.
    /// </summary>
    private static readonly (string Location, string Code, string Message)[] CodeByLocation =
    [
        (
            "/$defs/typeName/pattern",
            "invalid-type-name",
            "the type name '{0}' must match ^[A-Z][A-Za-z0-9]*$ (OT-CAT-010)"
        ),
        (
            "/$defs/memberName/pattern",
            "invalid-member-name",
            "the wire name '{0}' must match ^[a-z][A-Za-z0-9]*$ (OT-WIRE-527)"
        ),
        ("/$defs/caseId/pattern", "invalid-case-id", "the case id '{0}' must match ^[a-z][A-Za-z0-9]*$ (OT-WIRE-527)"),
        (
            "/$defs/parameterName/pattern",
            "invalid-name",
            "the type parameter '{0}' must match ^[A-Z][A-Za-z0-9]*$ (OT-CAT-010)"
        ),
        (
            "/$defs/enumMemberName/pattern",
            "invalid-name",
            "the enum member name '{0}' must match ^[A-Za-z][A-Za-z0-9]*$ (OT-CAT-010)"
        ),
        (
            "/$defs/reference10/pattern",
            "invalid-type-name",
            "the type name '{0}' must match ^[A-Z][A-Za-z0-9]*$ (OT-CAT-010)"
        ),
        (
            "/$defs/reference11/pattern",
            "invalid-type-name",
            "the type name '{0}' must match ^[A-Z][A-Za-z0-9]*(\\.[A-Z][A-Za-z0-9]*)*$ (OT-CAT-097)"
        ),
        (
            "/$defs/namespaceName/pattern",
            "invalid-name",
            "the namespace '{0}' must match ^[A-Z][A-Za-z0-9]*(\\.[A-Z][A-Za-z0-9]*)*$ (OT-CAT-097)"
        ),
        (
            "/$defs/absentNamespace/type",
            "schema",
            "the key 'namespace' is not allowed in a catalog of format 1.0 (OT-CAT-001)"
        ),
        ("/$defs/id/pattern", "invalid-name", "the id '{0}' must match ^[a-z][a-z0-9]*(-[a-z0-9]+)*$ (OT-CAT-010)"),
        (
            "/$defs/operationName/pattern",
            "invalid-name",
            "the operation name '{0}' must match ^[A-Z][A-Za-z0-9]*$ (OT-CAT-010)"
        ),
        (
            "/$defs/pathParameterName/pattern",
            "invalid-name",
            "the path parameter name '{0}' must match ^[a-z][A-Za-z0-9]*$ (OT-CAT-010)"
        ),
        ("/$defs/role/pattern", "invalid-name", "the role '{0}' must match ^[A-Za-z][A-Za-z0-9._-]*$ (OT-CAT-010)"),
        (
            "/$defs/objectEntry/properties/parameters/uniqueItems",
            "duplicate-parameter",
            "the type parameters are not unique (OT-CAT-022)"
        ),
        ("/properties/closedUses/uniqueItems", "duplicate-closed-use", "the closed uses are not unique (OT-CAT-004)"),
        ("/$defs/member/properties/order/minimum", "negative-order", "the order {0} is negative (OT-WIRE-523)"),
        (
            "/$defs/operation/properties/transports",
            "invalid-transports",
            "the transports are not a unique list of rest, websocket and webtransport (OT-CAT-061)"
        ),
    ];

    /// <summary>The message of a key that the schema forbids where it stands.</summary>
    private const string KEY_NOT_ALLOWED = "this key is not allowed here (OT-CAT-001)";

    private readonly CompiledSchema _schema;

    // the pointers, from the schema root, of the properties whose subschema is false: a key that is forbidden under a
    // condition
    private readonly HashSet<string> _forbidden = [with(StringComparer.Ordinal)];

    /// <summary>Compiles the schema text.</summary>
    /// <exception cref="ArgumentException">The text is over a limit of <see cref="SuppliedSchema"/>, or does not compile.</exception>
    public CatalogSchema(string schemaText)
    {
        ArgumentNullException.ThrowIfNull(schemaText);
        _schema = CompiledSchema.FromSuppliedText(schemaText);
        using var document = JsonDocument.Parse(
            schemaText,
            new JsonDocumentOptions { MaxDepth = SuppliedSchema.READ_DEPTH }
        );
        CollectForbidden(document.RootElement, string.Empty, _forbidden);
    }

    // the recursion is as deep as the schema text, which SuppliedSchema has bounded
    private static void CollectForbidden(JsonElement element, string pointer, HashSet<string> found)
    {
        if (element.ValueKind == JsonValueKind.Array)
        {
            var index = 0;
            foreach (var item in element.EnumerateArray())
            {
                CollectForbidden(item, $"{pointer}/{index++.ToString(CultureInfo.InvariantCulture)}", found);
            }
        }
        else if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var member in element.EnumerateObject())
            {
                var child = $"{pointer}/{CatalogChecker.Escape(member.Name)}";
                if (member.Name == "properties" && member.Value.ValueKind == JsonValueKind.Object)
                {
                    found.UnionWith(
                        member
                            .Value.EnumerateObject()
                            .Where(p => p.Value.ValueKind == JsonValueKind.False)
                            .Select(p => $"{child}/{CatalogChecker.Escape(p.Name)}")
                    );
                }

                CollectForbidden(member.Value, child, found);
            }
        }
    }

    /// <summary>The faults of a catalog document against the schema; empty when it conforms.</summary>
    public IReadOnlyList<Finding> Validate(JsonElement catalog, int maxDepth)
    {
        var findings = new List<Finding>();
        var values = new ValueResolver(catalog);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        // required is reported at each missing key; the fault is the object's, one finding naming every key.
        var missing = new SortedDictionary<string, SortedSet<string>>(StringComparer.Ordinal);
        SchemaFailure? unexplained = null;
        SchemaFailure? anyFailure = null;
        foreach (var failure in _schema.Failures(catalog.GetRawText(), maxDepth))
        {
            anyFailure ??= failure;
            if (failure.IsCondition)
            {
                continue;
            }

            unexplained ??= failure;

            var keyword = failure.Keyword;
            if (keyword == "required")
            {
                var slash = failure.InstanceLocation.LastIndexOf('/');
                var owner = failure.InstanceLocation[..slash];
                if (!missing.TryGetValue(owner, out var keys))
                {
                    keys = [with(StringComparer.Ordinal)];
                    missing[owner] = keys;
                }

                keys.Add(
                    failure
                        .InstanceLocation[(slash + 1)..]
                        .Replace("~1", "/", StringComparison.Ordinal)
                        .Replace("~0", "~", StringComparison.Ordinal)
                );
                continue;
            }

            // The false schema of additionalProperties reports the unknown key itself, and so does the false schema of a
            // property that a condition forbids.
            var unknownKey =
                keyword == "additionalProperties" || _forbidden.Contains(SchemaPointer(failure.SchemaLocation));
            if (!unknownKey && !LeafKeywords.Contains(keyword))
            {
                continue;
            }

            var path = failure.InstanceLocation;
            var (code, text) = unknownKey
                ? ("schema", KEY_NOT_ALLOWED)
                : Describe(values, failure.SchemaLocation, path, failure.Message);
            if (seen.Add($"{code}|{path}|{text}"))
            {
                findings.Add(new Finding(code, path, text));
            }
        }

        foreach (var (owner, keys) in missing)
        {
            findings.Add(
                new Finding(
                    "schema",
                    owner,
                    $"the required keys {string.Join(", ", keys.Select(k => $"'{k}'"))} are missing (OT-CAT-001)"
                )
            );
        }

        // A schema refuses the document through a keyword that is not one of the leaves above (a false schema, not,
        // maxProperties, contains, dependentRequired): the document is refused and says so, once, where it failed.
        // The verdict is a refusal when the engine gave any failure: where the first one that is no condition failed, or the document.
        if (findings.Count == 0 && (unexplained ?? anyFailure) is { } refused)
        {
            findings.Add(
                new Finding(
                    "schema",
                    unexplained?.InstanceLocation ?? string.Empty,
                    // a refusal of the document as a whole (more work than the results describe) names no keyword: its message stands alone
                    refused.IsRefusal
                        ? refused.Message
                        : $"the schema refuses this value: {refused.Message}"
                )
            );
        }

        return [.. findings.OrderBy(f => f.Path, StringComparer.Ordinal).ThenBy(f => f.Code, StringComparer.Ordinal)];
    }

    // a schema location is a JSON pointer from the schema root, or a URI whose fragment is that pointer
    private static string SchemaPointer(string location) =>
        location.StartsWith('/') ? location : location[(location.IndexOf('#', StringComparison.Ordinal) + 1)..];

    private static (string Code, string Message) Describe(
        ValueResolver catalog,
        string schemaLocation,
        string path,
        string libraryMessage
    )
    {
        foreach (var (location, code, message) in CodeByLocation)
        {
            if (schemaLocation.Contains(location, StringComparison.Ordinal))
            {
                return (code, message.Replace("{0}", Quoted(catalog.TextAt(path)), StringComparison.Ordinal));
            }
        }

        return ("schema", libraryMessage);
    }

    /// <summary>
    /// A value of the document as a message quotes it: at most <see cref="MAX_QUOTED_LENGTH"/> UTF-16 code units, never
    /// half a surrogate pair, and the length of the whole value after a cut, so a finding is never as long as the text.
    /// </summary>
    internal static string Quoted(string value) => Quoted(value, value.Length);

    /// <summary>
    /// The same for a value of which only the head is at hand: <paramref name="head"/> is the whole value, or at least its
    /// first <see cref="MAX_QUOTED_LENGTH"/> code units, and <paramref name="length"/> the length of the whole value.
    /// </summary>
    internal static string Quoted(string head, int length)
    {
        if (length <= MAX_QUOTED_LENGTH)
        {
            return head;
        }

        var cut = char.IsHighSurrogate(head[MAX_QUOTED_LENGTH - 1]) ? MAX_QUOTED_LENGTH - 1 : MAX_QUOTED_LENGTH;
        return $"{head[..cut]}... ({length.ToString(CultureInfo.InvariantCulture)} UTF-16 code units)";
    }

    /// <summary>
    /// Finds the values of a document by JSON pointer. An element of an array is found by its index, which the document
    /// reader counts from the start of the array for every call, so an array is read into a list once, and many pointers into
    /// one array (a finding for each of a million types) cost the length of the array once and not once for each.
    /// </summary>
    private sealed class ValueResolver(JsonElement root)
    {
        private readonly Dictionary<string, JsonElement[]> _arrays = [with(StringComparer.Ordinal)];

        /// <summary>The text of the value at a JSON pointer, or the pointer itself when it does not resolve.</summary>
        public string TextAt(string pointer)
        {
            var current = root;
            var prefix = string.Empty;
            foreach (var segment in pointer.Split('/', StringSplitOptions.RemoveEmptyEntries))
            {
                var key = segment
                    .Replace("~1", "/", StringComparison.Ordinal)
                    .Replace("~0", "~", StringComparison.Ordinal);
                if (current.ValueKind == JsonValueKind.Object && current.TryGetProperty(key, out var member))
                {
                    current = member;
                }
                else if (
                    current.ValueKind == JsonValueKind.Array
                    && int.TryParse(key, CultureInfo.InvariantCulture, out var index)
                    && index >= 0
                )
                {
                    if (!_arrays.TryGetValue(prefix, out var items))
                    {
                        _arrays[prefix] = items = [.. current.EnumerateArray()];
                    }

                    if (index >= items.Length)
                    {
                        return pointer;
                    }

                    current = items[index];
                }
                else
                {
                    return pointer;
                }

                prefix = prefix + "/" + segment;
            }

            return current.ValueKind == JsonValueKind.String ? current.GetString() ?? pointer : current.GetRawText();
        }
    }

    /// <summary>Checks the schema itself: valid under the 2020-12 meta-schema, closed, resolved, described.</summary>
    public static IReadOnlyList<string> Lint(string schemaText)
    {
        ArgumentNullException.ThrowIfNull(schemaText);
        var problems = new List<string>();
        // the size is judged before anything reads the text
        if (SuppliedSchema.SizeRefusal(schemaText) is { } tooLarge)
        {
            problems.Add($"the schema text is refused: {tooLarge}");
            return problems;
        }

        JsonNode? parsed;
        try
        {
            parsed = JsonNode.Parse(
                schemaText,
                documentOptions: new JsonDocumentOptions
                {
                    AllowDuplicateProperties = false,
                    MaxDepth = SuppliedSchema.READ_DEPTH,
                }
            );
        }
        catch (JsonException e)
        {
            problems.Add($"the schema is not read: {e.Message}");
            return problems;
        }

        if (parsed is not JsonObject root)
        {
            problems.Add("the schema is not read: it is not a JSON object");
            return problems;
        }

        if (SuppliedSchema.Refusal(schemaText, allowLoops: false) is { } refusal)
        {
            problems.Add($"the schema text is refused: {refusal}");
            return problems;
        }

        if (!CompiledSchema.MetaSchema202012().IsValid(schemaText, SuppliedSchema.READ_DEPTH))
        {
            problems.Add("the schema is not valid under the JSON Schema 2020-12 meta-schema");
            return problems;
        }

        var referenced = new HashSet<string>(StringComparer.Ordinal);
        Walk(root, "#", root, referenced, problems, refinement: false);
        if (root["$defs"] is JsonObject defs)
        {
            foreach (var (name, _) in defs.Where(d => !referenced.Contains(d.Key)))
            {
                problems.Add($"{DEFS_PREFIX}{name} is defined and never referenced");
            }
        }

        return problems;
    }

    private static void Walk(
        JsonNode? node,
        string path,
        JsonObject root,
        HashSet<string> referenced,
        List<string> problems,
        bool refinement
    )
    {
        if (node is not JsonObject schema)
        {
            return;
        }

        CheckObject(schema, path, root, referenced, problems, refinement);
        foreach (var (key, value) in schema)
        {
            switch (key)
            {
                case "properties" or "$defs":
                    foreach (var (name, child) in value!.AsObject())
                    {
                        Walk(child, $"{path}/{key}/{name}", root, referenced, problems, refinement && key != "$defs");
                    }

                    break;
                case "items" or "then" or "else" or "additionalProperties":
                    var childPath = $"{path}/{key}";
                    Walk(
                        value,
                        childPath,
                        root,
                        referenced,
                        problems,
                        refinement || RefinementLocations.Contains(childPath)
                    );
                    break;
                case "allOf" or "anyOf" or "oneOf":
                    var index = 0;
                    foreach (var child in value!.AsArray())
                    {
                        var number = index++.ToString(CultureInfo.InvariantCulture);
                        Walk(child, $"{path}/{key}/{number}", root, referenced, problems, refinement);
                    }

                    break;
                default:
                    break;
            }
        }
    }

    private static void CheckObject(
        JsonObject schema,
        string path,
        JsonObject root,
        HashSet<string> referenced,
        List<string> problems,
        bool refinement
    )
    {
        var target = (string?)schema["$ref"];
        if (target is not null)
        {
            var name = target.StartsWith(DEFS_PREFIX, StringComparison.Ordinal) ? target[DEFS_PREFIX.Length..] : null;
            if (name is null || root["$defs"] is not JsonObject defs || defs[name] is null)
            {
                problems.Add($"{path}: $ref '{target}' does not resolve to a $defs entry");
            }
            else
            {
                referenced.Add(name);
            }
        }

        var closedShell = schema["allOf"] is not null;
        // what stands in one of RefinementLocations refines a value that another schema declares and closes: closing it
        // would refuse every key it does not refine
        if (
            schema["properties"] is not null
            && !refinement
            && !closedShell
            && !(schema["additionalProperties"] is JsonValue value && !value.GetValue<bool>())
        )
        {
            problems.Add($"{path}: an object schema with properties must set additionalProperties to false");
        }

        var isDefinition = path.StartsWith(DEFS_PREFIX, StringComparison.Ordinal) && path.Count(c => c == '/') == 2;
        var segments = path.Split('/');
        var isProperty = segments.Length >= 2 && segments[^2] == "properties";
        var describedByReference = target is not null && isProperty;
        if ((isDefinition || isProperty || path == "#") && schema["description"] is null && !describedByReference)
        {
            problems.Add($"{path}: has no description");
        }
    }
}
