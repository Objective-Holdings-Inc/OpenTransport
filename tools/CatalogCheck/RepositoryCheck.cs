// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using OpenTransport.Validation;

namespace CatalogCheck;

/// <summary>The files the repository check reads, held as text so tests can change them in memory.</summary>
internal sealed record CatalogFiles(
    string SchemaText,
    string SpecText,
    IReadOnlyDictionary<string, string> Catalogs,
    string RefusalsText,
    string RefusalsSchemaText,
    string DiagnosticsText,
    string LegacyFixtureText,
    string PairsText,
    string PairsSchemaText,
    string JoinersText,
    string JoinersSchemaText,
    string DerivedNamesText,
    string DerivedNamesSchemaText,
    string DartIdentifiersText,
    string DartIdentifiersSchemaText
)
{
    private const string FIXTURE_FOLDER = "conformance/catalog";

    /// <summary>Reads the files from a repository root.</summary>
    public static CatalogFiles Load(string root)
    {
        var catalogs = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var path in Directory.GetFiles(Path.Combine(root, FIXTURE_FOLDER), "*.catalog.json"))
        {
            catalogs[Path.GetFileName(path)] = File.ReadAllText(path);
        }

        return new CatalogFiles(
            File.ReadAllText(Path.Combine(root, "spec", "catalog.schema.json")),
            File.ReadAllText(Path.Combine(root, "spec", "catalog.md")),
            catalogs,
            File.ReadAllText(Path.Combine(root, FIXTURE_FOLDER, "refusals.json")),
            File.ReadAllText(Path.Combine(root, FIXTURE_FOLDER, "refusals.schema.json")),
            File.ReadAllText(Path.Combine(root, "vectors", "generator-diagnostics.json")),
            File.ReadAllText(Path.Combine(root, "vectors", "fixture.opentransport.json")),
            File.ReadAllText(Path.Combine(root, FIXTURE_FOLDER, "pairs.json")),
            File.ReadAllText(Path.Combine(root, FIXTURE_FOLDER, "pairs.schema.json")),
            File.ReadAllText(Path.Combine(root, "spec", "free-text-joiners.json")),
            File.ReadAllText(Path.Combine(root, "spec", "free-text-joiners.schema.json")),
            File.ReadAllText(Path.Combine(root, FIXTURE_FOLDER, "derived-names.json")),
            File.ReadAllText(Path.Combine(root, FIXTURE_FOLDER, "derived-names.schema.json")),
            File.ReadAllText(Path.Combine(root, FIXTURE_FOLDER, "dart-identifiers.json")),
            File.ReadAllText(Path.Combine(root, FIXTURE_FOLDER, "dart-identifiers.schema.json"))
        );
    }

    /// <summary>Finds the repository root: the nearest ancestor of <paramref name="start"/> holding spec/catalog.md.</summary>
    public static string? FindRoot(string start)
    {
        for (var dir = new DirectoryInfo(start); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "spec", "catalog.md")))
            {
                return dir.FullName;
            }
        }

        return null;
    }
}

/// <summary>
/// The repository check: the schema is a valid, closed, described 2020-12 schema; every committed catalog
/// fixture conforms; every refusal case gives exactly the findings it states and every code and rule has a
/// case; the generator diagnostics are the same faults; the vector fixture and its catalog form agree.
/// </summary>
internal static partial class RepositoryCheck
{
    private const string SCHEMA = "spec/catalog.schema.json";
    private const string REFUSALS = "conformance/catalog/refusals.json";
    private const string PAIRS = "conformance/catalog/pairs.json";
    private const string JOINERS = "spec/free-text-joiners.json";
    private const string DERIVED_NAMES = "conformance/catalog/derived-names.json";
    private const string DART_IDENTIFIERS = "conformance/catalog/dart-identifiers.json";
    private const string REFUSALS_SCHEMA = "conformance/catalog/refusals.schema.json";
    private const string OBJECTS_FIXTURE = "objects.catalog.json";

    /// <summary>Runs every check; empty when the repository is consistent.</summary>
    public static IReadOnlyList<string> Run(CatalogFiles files)
    {
        ArgumentNullException.ThrowIfNull(files);
        var problems = new List<string>();
        foreach (var problem in CatalogSchema.Lint(files.SchemaText))
        {
            problems.Add($"{SCHEMA}: {problem}");
        }

        if (problems.Count > 0)
        {
            return problems;
        }

        var checker = new CatalogChecker(files.SchemaText);
        foreach (var (name, text) in files.Catalogs)
        {
            problems.AddRange(checker.Check(text).Select(f => $"conformance/catalog/{name}: {f}"));
        }

        problems.AddRange(CheckJoiners(files));
        var otherRules = CheckPairs(checker, files, problems);
        otherRules.UnionWith(CheckDerivedNames(files, problems));
        otherRules.UnionWith(CheckDartIdentifiers(files, problems));
        CheckRefusals(checker, files, problems, otherRules);
        CheckDiagnostics(checker, files.DiagnosticsText, problems);
        if (files.Catalogs.TryGetValue(OBJECTS_FIXTURE, out var objects))
        {
            problems.AddRange(
                FixtureParity.Compare(files.LegacyFixtureText, objects).Select(p => $"{OBJECTS_FIXTURE}: {p}")
            );
        }
        else
        {
            problems.Add($"conformance/catalog/{OBJECTS_FIXTURE} is missing");
        }

        return problems;
    }

    /// <summary>The codes of section 12 of catalog.md.</summary>
    public static IReadOnlySet<string> SpecCodes(string spec)
    {
        var start = spec.IndexOf("## 12. Codes", StringComparison.Ordinal);
        var end = spec.IndexOf("## 13.", StringComparison.Ordinal);
        var section = spec[start..end];
        var list = section[..section.IndexOf("The codes `", StringComparison.Ordinal)];
        return Backticked().Matches(list).Select(m => m.Groups[1].Value).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>The OT-CAT ids catalog.md defines (a bold id at the start of a rule).</summary>
    public static IReadOnlySet<string> SpecRules(string spec) =>
        RuleDefinition().Matches(spec).Select(m => m.Groups[1].Value).ToHashSet(StringComparer.Ordinal);

    [GeneratedRegex(@"`([a-z]+(?:-[a-z]+)*)`", RegexOptions.CultureInvariant)]
    private static partial Regex Backticked();

    [GeneratedRegex(@"\*\*(OT-CAT-[0-9]{3})[ .(]", RegexOptions.CultureInvariant)]
    private static partial Regex RuleDefinition();

    private static void CheckRefusals(
        CatalogChecker checker,
        CatalogFiles files,
        List<string> problems,
        IReadOnlySet<string> otherRules
    )
    {
        var codes = SpecCodes(files.SpecText);
        var rules = SpecRules(files.SpecText);
        var coveredCodes = new HashSet<string>(StringComparer.Ordinal);
        var coveredRules = new HashSet<string>(otherRules, StringComparer.Ordinal);
        var ids = new HashSet<string>(StringComparer.Ordinal);
        // the schema file is judged by the limits of a supplied schema (a recursive schema file is allowed), and the document is read at the depth it is evaluated at
        CompiledSchema refusalsSchema;
        try
        {
            refusalsSchema = CompiledSchema.FromRepositoryText(files.RefusalsSchemaText);
        }
        catch (ArgumentException e)
        {
            problems.Add($"{REFUSALS_SCHEMA}: {e.Message}");
            return;
        }

        // the cases hold catalogs of any shape (an integer past a decimal, an unpaired surrogate escape that OT-CAT-011 refuses), so
        // the file is read as JSON at the depth it is evaluated at, with one value for each name
        using var document = ReadStrictly(files.RefusalsText, REFUSALS, problems);
        if (document is null)
        {
            return;
        }

        if (!refusalsSchema.IsValid(files.RefusalsText, DocumentGate.DEFAULT_MAX_DEPTH))
        {
            problems.Add($"{REFUSALS}: does not match refusals.schema.json");
            return;
        }

        foreach (var refusal in document.RootElement.GetProperty("cases"u8).EnumerateArray())
        {
            var id = refusal.GetProperty("id"u8).GetString()!;
            if (!ids.Add(id))
            {
                problems.Add($"{REFUSALS}: the case id '{id}' appears twice");
            }

            foreach (var rule in refusal.GetProperty("rules"u8).EnumerateArray().Select(r => r.GetString()!))
            {
                coveredRules.Add(rule);
                if (!rules.Contains(rule))
                {
                    problems.Add($"{REFUSALS}: {id} cites {rule}, which catalog.md does not define");
                }
            }

            var expected = refusal
                .GetProperty("expect"u8)
                .EnumerateArray()
                .Select(e =>
                    (
                        Code: e.GetProperty("code"u8).GetString()!,
                        Path: e.GetProperty("path"u8).GetString()!,
                        Message: e.TryGetProperty("message"u8, out var m) ? m.GetString() : null
                    )
                )
                .ToList();
            var actual = checker.Check(
                refusal.TryGetProperty("catalog"u8, out var catalog)
                    ? catalog.GetRawText()
                    : refusal.GetProperty("catalogText"u8).GetString()!
            );
            foreach (var (code, _, _) in expected)
            {
                coveredCodes.Add(code);
                if (!codes.Contains(code))
                {
                    problems.Add(
                        $"{REFUSALS}: {id} expects the code '{code}', which catalog.md section 12 does not list"
                    );
                }
            }

            problems.AddRange(Compare(id, expected, actual));
        }

        foreach (var code in codes.Where(c => !coveredCodes.Contains(c)).Order(StringComparer.Ordinal))
        {
            problems.Add($"{REFUSALS}: no case expects the code '{code}'");
        }

        foreach (var rule in rules.Where(r => !coveredRules.Contains(r)).Order(StringComparer.Ordinal))
        {
            problems.Add($"{REFUSALS}: no case covers {rule}");
        }
    }

    /// <summary>A file read as JSON at the depth it is evaluated at, with one value for each name; null, and a problem, when it is not.</summary>
    private static JsonDocument? ReadStrictly(string text, string file, List<string> problems)
    {
        try
        {
            return JsonDocument.Parse(
                text,
                new JsonDocumentOptions { AllowDuplicateProperties = false, MaxDepth = DocumentGate.DEFAULT_MAX_DEPTH }
            );
        }
        catch (JsonException e)
        {
            problems.Add($"{file}: not JSON text: {e.Message}");
            return null;
        }
    }

    /// <summary>A schema file of this repository, judged by the limits of a supplied schema: a problem, never an exception.</summary>
    private static bool TryCompile(
        string text,
        string file,
        [NotNullWhen(true)] out CompiledSchema? schema,
        [NotNullWhen(false)] out string? problem
    )
    {
        try
        {
            schema = CompiledSchema.FromRepositoryText(text);
            problem = null;
            return true;
        }
        catch (ArgumentException e)
        {
            schema = null;
            problem = $"{file}: {e.Message}";
            return false;
        }
    }

    /// <summary>
    /// The joiner sets of <c>spec/free-text-joiners.json</c> match their schema, and each set is a list of ranges in
    /// ascending order that neither overlap nor touch, so the packed copy of the library reads one set one way.
    /// </summary>
    private static IEnumerable<string> CheckJoiners(CatalogFiles files)
    {
        if (
            !TryCompile(
                files.JoinersSchemaText,
                "spec/free-text-joiners.schema.json",
                out var joinersSchema,
                out var joinersProblem
            )
        )
        {
            yield return joinersProblem;
            yield break;
        }

        if (!joinersSchema.IsValid(files.JoinersText, DocumentGate.DEFAULT_MAX_DEPTH))
        {
            yield return $"{JOINERS}: does not match free-text-joiners.schema.json";
            yield break;
        }

        using var document = JsonDocument.Parse(files.JoinersText);
        foreach (var name in new[] { "virama", "joinsToNext", "joinsToPrevious", "pictographic", "emojiModifiers" })
        {
            var last = -1;
            foreach (var item in document.RootElement.GetProperty(name).EnumerateArray())
            {
                var text = item.GetString()!;
                var dots = text.IndexOf("..", StringComparison.Ordinal);
                var first = Convert.ToInt32(dots < 0 ? text : text[..dots], 16);
                var end = dots < 0 ? first : Convert.ToInt32(text[(dots + 2)..], 16);
                if (first <= last + 1 || end < first || end > 0x10FFFF)
                {
                    yield return $"{JOINERS}: {name} has the range '{text}' out of order, touching the one before it, or past U+10FFFF";
                }

                last = end;
            }
        }
    }

    /// <summary>
    /// The cases of derived-names.json: every expression parses, has no collection argument and gets the name the case
    /// states. Returns the rules the cases cover.
    /// </summary>
    private static HashSet<string> CheckDerivedNames(CatalogFiles files, List<string> problems)
    {
        var covered = new HashSet<string>(StringComparer.Ordinal);
        if (
            !TryCompile(
                files.DerivedNamesSchemaText,
                "conformance/catalog/derived-names.schema.json",
                out var derivedSchema,
                out var derivedProblem
            )
        )
        {
            problems.Add(derivedProblem);
            return covered;
        }

        if (!derivedSchema.IsValid(files.DerivedNamesText, DocumentGate.DEFAULT_MAX_DEPTH))
        {
            problems.Add($"{DERIVED_NAMES}: does not match derived-names.schema.json");
            return covered;
        }

        using var document = JsonDocument.Parse(files.DerivedNamesText);
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in document.RootElement.GetProperty("cases"u8).EnumerateArray())
        {
            var id = item.GetProperty("id"u8).GetString()!;
            if (!ids.Add(id))
            {
                problems.Add($"{DERIVED_NAMES}: the case id '{id}' appears twice");
            }

            foreach (var rule in item.GetProperty("rules"u8).EnumerateArray())
            {
                covered.Add(rule.GetString()!);
            }

            var expression = TypeExpressions.TryParse(item.GetProperty("expression"u8).GetString()!, out var fault);
            if (expression is null)
            {
                problems.Add($"{DERIVED_NAMES}: {id} does not parse: {fault}");
                continue;
            }

            var expected = item.GetProperty("name"u8).GetString();
            string actual;
            try
            {
                actual = TypeExpressions.DerivedName(expression);
            }
            catch (ArgumentException e)
            {
                problems.Add($"{DERIVED_NAMES}: {id} has no derived name: {e.Message}");
                continue;
            }

            if (actual != expected)
            {
                problems.Add($"{DERIVED_NAMES}: {id} is '{actual}' and the case states '{expected}'");
            }
        }

        return covered;
    }

    /// <summary>
    /// The cases of dart-identifiers.json: each name gets, at its position, the Dart identifier the case states
    /// (OT-CAT-098). Returns the rules the cases cover.
    /// </summary>
    private static HashSet<string> CheckDartIdentifiers(CatalogFiles files, List<string> problems)
    {
        var covered = new HashSet<string>(StringComparer.Ordinal);
        if (
            !TryCompile(
                files.DartIdentifiersSchemaText,
                "conformance/catalog/dart-identifiers.schema.json",
                out var identifiersSchema,
                out var identifiersProblem
            )
        )
        {
            problems.Add(identifiersProblem);
            return covered;
        }

        if (!identifiersSchema.IsValid(files.DartIdentifiersText, DocumentGate.DEFAULT_MAX_DEPTH))
        {
            problems.Add($"{DART_IDENTIFIERS}: does not match dart-identifiers.schema.json");
            return covered;
        }

        using var document = JsonDocument.Parse(files.DartIdentifiersText);
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in document.RootElement.GetProperty("cases"u8).EnumerateArray())
        {
            var id = item.GetProperty("id"u8).GetString()!;
            if (!ids.Add(id))
            {
                problems.Add($"{DART_IDENTIFIERS}: the case id '{id}' appears twice");
            }

            foreach (var rule in item.GetProperty("rules"u8).EnumerateArray())
            {
                covered.Add(rule.GetString()!);
            }

            var expected = item.GetProperty("identifier"u8).GetString();
            var actual = TypeRules.DartIdentifier(
                item.GetProperty("name"u8).GetString()!,
                enumConstant: item.GetProperty("position"u8).GetString() == "enum"
            );
            if (actual != expected)
            {
                problems.Add($"{DART_IDENTIFIERS}: {id} is '{actual}' and the case states '{expected}'");
            }
        }

        return covered;
    }

    /// <summary>
    /// The cases of pairs.json: every catalog of a pair conforms, and the merge or the drift guard reports exactly the
    /// findings the case states. Returns the rules the cases cover.
    /// </summary>
    private static HashSet<string> CheckPairs(CatalogChecker checker, CatalogFiles files, List<string> problems)
    {
        var covered = new HashSet<string>(StringComparer.Ordinal);
        if (
            !TryCompile(
                files.PairsSchemaText,
                "conformance/catalog/pairs.schema.json",
                out var pairsSchema,
                out var pairsProblem
            )
        )
        {
            problems.Add(pairsProblem);
            return covered;
        }

        if (!pairsSchema.IsValid(files.PairsText, DocumentGate.DEFAULT_MAX_DEPTH))
        {
            problems.Add($"{PAIRS}: does not match pairs.schema.json");
            return covered;
        }

        using var document = JsonDocument.Parse(files.PairsText);

        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var pair in document.RootElement.GetProperty("cases"u8).EnumerateArray())
        {
            var id = pair.GetProperty("id"u8).GetString()!;
            if (!ids.Add(id))
            {
                problems.Add($"{PAIRS}: the case id '{id}' appears twice");
            }

            foreach (var rule in pair.GetProperty("rules"u8).EnumerateArray())
            {
                covered.Add(rule.GetString()!);
            }

            var merge = pair.GetProperty("kind"u8).GetString() == "merge";
            var catalogs = merge
                ? [.. pair.GetProperty("fragments"u8).EnumerateArray().Select(c => c.GetRawText())]
                : new List<string>
                {
                    pair.GetProperty("previous"u8).GetRawText(),
                    pair.GetProperty("current"u8).GetRawText(),
                };
            var refused = pair.TryGetProperty("refusedByDesign"u8, out var listed)
                ? listed.EnumerateArray().Select(e => e.GetInt32()).ToHashSet()
                : [];
            foreach (var index in refused.Where(n => n >= catalogs.Count))
            {
                problems.Add(
                    $"{PAIRS}: {id} lists catalog {index} as refused and the case has {catalogs.Count} catalogs"
                );
            }

            for (var i = 0; i < catalogs.Count; i++)
            {
                var own = checker.Check(catalogs[i]);
                if (refused.Contains(i) && own.Count == 0)
                {
                    problems.Add($"{PAIRS}: {id} lists catalog {i} as refused and no rule refuses it");
                }

                if (!refused.Contains(i))
                {
                    problems.AddRange(own.Select(f => $"{PAIRS}: {id} catalog {i} is refused with {f}"));
                }
            }

            var expected = pair.GetProperty("expect"u8)
                .EnumerateArray()
                .Select(e =>
                    (
                        Code: e.GetProperty("code"u8).GetString()!,
                        Path: e.GetProperty("path"u8).GetString()!,
                        Message: e.TryGetProperty("message"u8, out var m) ? m.GetString() : null
                    )
                )
                .ToList();
            var actual = merge
                ? MergedDocumentRules.CheckCatalogMerge(catalogs)
                : MergedDocumentRules.CheckCatalogDrift(catalogs[0], catalogs[1]);
            problems.AddRange(
                Compare(id, expected, actual).Select(p => p.Replace(REFUSALS, PAIRS, StringComparison.Ordinal))
            );
            if (pair.TryGetProperty("merged"u8, out var merged))
            {
                if (expected.Count > 0)
                {
                    problems.Add($"{PAIRS}: {id} states a merged catalog for a merge it expects to be refused");
                }

                problems.AddRange(CheckMerged(checker, id, catalogs, merged.GetRawText()));
            }
        }

        return covered;
    }

    /// <summary>
    /// The merged catalog of an accepted merge (OT-CAT-090): it conforms and is the whole document of the fragments, as
    /// section 9 of catalog.md writes it. Only <c>info</c> is taken from the case: it comes from the merge configuration.
    /// </summary>
    private static IEnumerable<string> CheckMerged(
        CatalogChecker checker,
        string id,
        List<string> fragments,
        string merged
    )
    {
        foreach (var finding in checker.Check(merged))
        {
            yield return $"{PAIRS}: {id} merged catalog is refused with {finding}";
        }

        var stated = JsonNode.Parse(merged)!.AsObject();
        if (!JsonNode.DeepEquals(ExpectedMerge(checker, fragments, stated["info"]), stated))
        {
            yield return $"{PAIRS}: {id} merged catalog is not the merge of the fragments: each type and service once, in the order of section 9, and the closed uses that nothing else names";
        }
    }

    private static JsonObject ExpectedMerge(CatalogChecker checker, List<string> fragments, JsonNode? info)
    {
        var parsed = fragments.Select(f => JsonNode.Parse(f)!.AsObject()).ToList();
        var types = parsed
            .SelectMany(f => f["types"]!.AsArray())
            .DistinctBy(t => ((string?)t!["namespace"], (string?)t["name"]))
            .OrderBy(t => (string?)t!["namespace"], StringComparer.Ordinal)
            .ThenBy(t => (string?)t!["name"], StringComparer.Ordinal)
            .Select(t => t!.DeepClone())
            .ToArray();
        var services = parsed
            .SelectMany(f => f["services"]!.AsArray())
            .DistinctBy(s => (string?)s!["id"])
            .OrderBy(s => (string?)s!["id"], StringComparer.Ordinal)
            .Select(s => MergedService(s!.AsObject()))
            .ToArray();
        var expected = new JsonObject
        {
            ["format"] = parsed[0]["format"]!.DeepClone(),
            ["info"] = info?.DeepClone(),
            ["types"] = new JsonArray(types),
            ["services"] = new JsonArray(services),
        };

        var uses = parsed
            .SelectMany(f => f["closedUses"]?.AsArray() ?? [])
            .Select(u => (string)u!)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToList();
        if (uses.Count == 0)
        {
            return expected;
        }

        // OT-CAT-004: what the merged catalog names or reaches is what the rules call redundant in the union
        var union = expected.DeepClone().AsObject();
        union["closedUses"] = new JsonArray([.. uses.Select(u => (JsonNode?)JsonValue.Create(u))]);
        var redundant = checker
            .Check(union.ToJsonString())
            .Where(f => f.Code == "redundant-closed-use")
            .Select(f => f.Path)
            .ToHashSet(StringComparer.Ordinal);
        var kept = uses.Where((_, k) => !redundant.Contains("/closedUses/" + k.ToString(CultureInfo.InvariantCulture)))
            .Select(u => (JsonNode?)JsonValue.Create(u))
            .ToArray();
        if (kept.Length > 0)
        {
            expected["closedUses"] = new JsonArray(kept);
        }

        return expected;
    }

    /// <summary>A service as a merge writes it: hubs ascending by id, operations by composed path and then by name.</summary>
    private static JsonObject MergedService(JsonObject service)
    {
        var copy = service.DeepClone().AsObject();
        var prefix = (string?)copy["pattern"];
        copy["operations"] = OrderedOperations(copy["operations"]!.AsArray(), prefix);
        var hubs = copy["hubs"]!
            .AsArray()
            .OrderBy(h => (string?)h!["id"], StringComparer.Ordinal)
            .Select(h =>
            {
                var hub = h!.DeepClone().AsObject();
                hub["operations"] = OrderedOperations(
                    hub["operations"]!.AsArray(),
                    Composed(prefix, (string?)hub["pattern"])
                );
                return (JsonNode?)hub;
            })
            .ToArray();
        copy["hubs"] = new JsonArray(hubs);
        return copy;
    }

    private static JsonArray OrderedOperations(JsonArray operations, string? prefix) =>
        [
            .. operations
                .OrderBy(o => Composed(prefix, (string?)o!["pattern"]), StringComparer.Ordinal)
                .ThenBy(o => (string?)o!["name"], StringComparer.Ordinal)
                .Select(o => o!.DeepClone()),
        ];

    private static string Composed(string? prefix, string? pattern) =>
        string.Join('/', new[] { prefix, pattern }.Where(s => !string.IsNullOrEmpty(s)));

    private static IEnumerable<string> Compare(
        string id,
        List<(string Code, string Path, string? Message)> expected,
        IReadOnlyList<Finding> actual
    )
    {
        var remaining = actual.ToList();
        foreach (var (code, path, message) in expected)
        {
            var match = remaining.FindIndex(f =>
                f.Code == code && f.Path == path && (message is null || f.Message == message)
            );
            if (match < 0)
            {
                var near = remaining
                    .Where(f => f.Code == code && f.Path == path)
                    .Select(f => f.Message)
                    .FirstOrDefault();
                yield return near is null
                    ? $"{REFUSALS}: {id} expects {code} at '{path}' and the tool does not report it"
                    : $"{REFUSALS}: {id} expects the message '{message}' at '{path}' and the tool says '{near}'";
                continue;
            }

            remaining.RemoveAt(match);
        }

        foreach (var extra in remaining)
        {
            yield return $"{REFUSALS}: {id} is also refused with {extra}, which it does not expect";
        }

        if (
            remaining.Count == 0
            && !expected.Select(e => (e.Code, e.Path)).SequenceEqual(actual.Select(f => (f.Code, f.Path)))
        )
        {
            yield return $"{REFUSALS}: {id} gives its findings in another order than the order of the pointer, then the code (OT-CAT-013)";
        }
    }

    /// <summary>
    /// The generator diagnostics are the same faults as the catalog codes: each case becomes a catalog (its types
    /// made whole with the positions and tags the case leaves out) and must report the code, or no fault when accepted.
    /// </summary>
    private static void CheckDiagnostics(CatalogChecker checker, string diagnosticsText, List<string> problems)
    {
        using var document = JsonDocument.Parse(diagnosticsText);
        foreach (var diagnostic in document.RootElement.GetProperty("cases"u8).EnumerateArray())
        {
            var id = diagnostic.GetProperty("id"u8).GetString();
            var catalog = DiagnosticsAdapter.ToCatalog(diagnostic);
            var findings = checker.Check(catalog);
            if (diagnostic.GetProperty("expect"u8).GetString() == "accept")
            {
                problems.AddRange(
                    findings.Select(f =>
                        $"generator-diagnostics.json: {id} is accepted by the generator but the catalog check says {f}"
                    )
                );
                continue;
            }

            var code = diagnostic.GetProperty("diagnostic"u8).GetString();
            if (!findings.Any(f => f.Code == code))
            {
                problems.Add(
                    $"generator-diagnostics.json: {id} expects the diagnostic '{code}' and the catalog check reports [{string.Join("; ", findings.Select(f => f.Code))}]"
                );
            }
        }
    }
}
