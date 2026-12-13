using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using OpenTransport.Validation;

namespace SlotsCheck;

/// <summary>
/// Schema validation and consistency checks over the slot table, protocol.md section 4, the vector
/// files and the vector manifest. Every check returns findings as "file: message" lines; an empty
/// list means the set is consistent.
/// </summary>
internal static partial class SlotChecks
{
    private const string SLOTS = "spec/slots.json";
    private const string PROTOCOL = "spec/protocol.md";
    private const string MANIFEST = "vectors/manifest.json";
    private const string DIAGNOSTICS = "vectors/generator-diagnostics.json";
    private const int MAX_SCHEMA_MESSAGES = 8;

    private static readonly Dictionary<string, int> FixextPayloadBytes = new(StringComparer.Ordinal)
    {
        ["d5"] = 2,
        ["d6"] = 4,
        ["d7"] = 8,
        ["d8"] = 16,
    };

    private static readonly HashSet<string> NumericCategories = new(StringComparer.Ordinal)
    {
        "signed-integer",
        "unsigned-integer",
        "binary-float",
        "decimal",
    };

    private static readonly HashSet<string> NumericExtraKinds = new(StringComparer.Ordinal)
    {
        "duration",
        "enum",
        "flags",
    };

    /// <summary>The spellings of a string type in the language columns; none may be a uuid type (OT-WIRE-407).</summary>
    private static readonly HashSet<string> StringTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "string",
        "str",
        "&str",
        "java.lang.String",
        "System.String",
    };

    /// <summary>The exact strong type of the languages whose type the owner fixed (design lock D20, change record C11).</summary>
    private static readonly Dictionary<string, string> RequiredUuidTypes = new(
        StringComparer.Ordinal
    )
    {
        ["csharp"] = "System.Guid",
        ["dart"] = "UuidValue",
    };

    /// <summary>Runs every check.</summary>
    public static IReadOnlyList<string> Run(SpecSet set)
    {
        ArgumentNullException.ThrowIfNull(set);
        var findings = new List<string>();

        findings.AddRange(Validate(set.SlotsSchema, set.SlotsJson, SLOTS));
        foreach (var (name, text) in set.VectorFiles)
        {
            findings.AddRange(Validate(set.VectorsSchema, text, "vectors/" + name));
        }

        findings.AddRange(Validate(set.DiagnosticsSchema, set.DiagnosticsJson, DIAGNOSTICS));

        if (findings.Count > 0)
        {
            // The consistency checks assume schema-valid documents.
            return findings;
        }

        var slots = JsonNode.Parse(set.SlotsJson)!.AsObject();
        var manifest = JsonNode.Parse(set.ManifestJson)!.AsObject();
        var protocol = ParseProtocol(set.ProtocolMarkdown, findings);
        var kinds = CheckSlots(slots, protocol, set.ProtocolMarkdown, findings);
        var reasons = Strings(slots["reasons"]!.AsArray().Select(r => r!["code"])).ToList();
        var universal = Strings(slots["universalReadRefusals"]!.AsArray()).ToList();
        foreach (var code in universal.Where(c => !reasons.Contains(c, StringComparer.Ordinal)))
        {
            findings.Add($"{SLOTS}: universalReadRefusals names unknown reason '{code}'");
        }

        CheckManifest(manifest, protocol, kinds, set.VectorFiles.Keys, findings);
        CheckDiagnostics(set.DiagnosticsJson, manifest, protocol, findings);
        CheckVectors(set.VectorFiles, manifest, protocol, kinds, reasons, universal, findings);
        return findings;
    }

    internal static List<string> Validate(string schemaText, string documentText, string name)
    {
        var findings = new List<string>();
        JsonDocument document;
        try
        {
            // read at the depth the schema evaluates it at, with one value for each name
            document = JsonDocument.Parse(
                documentText,
                new JsonDocumentOptions
                {
                    AllowDuplicateProperties = false,
                    MaxDepth = DocumentGate.DEFAULT_MAX_DEPTH,
                }
            );
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException)
        {
            // an InvalidOperationException is what the reader throws for a name that holds an unpaired surrogate escape, which it
            // reads as text to compare the names
            findings.Add($"{name}: not JSON ({e.Message})");
            return findings;
        }

        using (document)
        {
            CompiledSchema schema;
            try
            {
                // the schema file is judged by the limits of a supplied schema (a recursive schema file is allowed)
                schema = CompiledSchema.FromRepositoryText(schemaText);
            }
            catch (ArgumentException e)
            {
                findings.Add($"{name}: its schema is refused: {e.Message}");
                return findings;
            }

            var failures = schema.Failures(documentText, DocumentGate.DEFAULT_MAX_DEPTH);
            if (failures.Count == 0)
            {
                return findings;
            }

            // The detailed output also holds the failed alternatives of if/oneOf branches; show the
            // first few distinct messages after the verdict.
            findings.Add($"{name}: does not match its schema");
            findings.AddRange(
                failures
                    .Select(f =>
                        $"{name}:   {f.SchemaLocation} at '{f.InstanceLocation}': {f.Message}"
                    )
                    .Distinct(StringComparer.Ordinal)
                    .Take(MAX_SCHEMA_MESSAGES)
            );
            return findings;
        }
    }

    /// <summary>The OT-WIRE ids protocol.md defines, with whether each is marked "(proposed)".</summary>
    private static Dictionary<string, bool> ParseProtocol(string markdown, List<string> findings)
    {
        var defined = new Dictionary<string, bool>(StringComparer.Ordinal);
        foreach (Match match in DefinitionRegex().Matches(markdown))
        {
            var id = match.Groups["id"].Value;
            if (!defined.TryAdd(id, match.Groups["proposed"].Success))
            {
                findings.Add($"{PROTOCOL}: {id} is defined twice");
            }
        }

        foreach (Match match in ReferenceRegex().Matches(markdown))
        {
            if (!defined.ContainsKey(match.Value))
            {
                findings.Add($"{PROTOCOL}: {match.Value} is referenced but not defined");
            }
        }

        if (defined.Count == 0)
        {
            findings.Add($"{PROTOCOL}: defines no OT-WIRE id");
        }

        return defined;
    }

    private static Dictionary<string, JsonObject> CheckSlots(
        JsonObject slots,
        Dictionary<string, bool> protocol,
        string protocolMarkdown,
        List<string> findings
    )
    {
        var kinds = new Dictionary<string, JsonObject>(StringComparer.Ordinal);
        foreach (var kind in slots["kinds"]!.AsArray().Select(k => k!.AsObject()))
        {
            var id = (string)kind["id"]!;
            if (!kinds.TryAdd(id, kind))
            {
                findings.Add($"{SLOTS}: kind '{id}' appears twice");
            }
        }

        var reasons = new HashSet<string>(StringComparer.Ordinal);
        foreach (var code in Strings(slots["reasons"]!.AsArray().Select(r => r!["code"])))
        {
            if (!reasons.Add(code))
            {
                findings.Add($"{SLOTS}: reason '{code}' appears twice");
            }
        }

        var assigned = CheckExtCodes(slots, kinds, findings);

        foreach (var (id, kind) in kinds)
        {
            if (!protocolMarkdown.Contains($"`{id}`", StringComparison.Ordinal))
            {
                findings.Add($"{SLOTS}: kind '{id}' is not named in {PROTOCOL}");
            }

            CheckMessagePack(id, kind["msgpack"]!.AsObject(), assigned, findings);

            foreach (var field in new[] { "readRefusals", "writeRefusals", "writeFolds" })
            {
                foreach (var reason in Strings(kind[field]!.AsArray()))
                {
                    if (!reasons.Contains(reason))
                    {
                        findings.Add(
                            $"{SLOTS}: kind '{id}' {field} names unknown reason '{reason}'"
                        );
                    }
                }
            }

            var proposedKind = (string)kind["status"]! == "proposed";
            foreach (var rule in Strings(kind["rules"]!.AsArray()))
            {
                if (!protocol.TryGetValue(rule, out var proposedRule))
                {
                    findings.Add(
                        $"{SLOTS}: kind '{id}' cites {rule}, which {PROTOCOL} does not define"
                    );
                }
                else if (proposedRule && !proposedKind)
                {
                    findings.Add($"{SLOTS}: stable kind '{id}' cites proposed rule {rule}");
                }
            }

            CheckOpenApi(id, kind, findings);
        }

        CheckUuidIsStronglyTyped(kinds, findings);
        CheckMapKeys(kinds, findings);
        CheckImmutableDtos(kinds, protocolMarkdown, findings);
        return kinds;
    }

    /// <summary>
    /// OT-WIRE-407 and design lock D20: no language holds a uuid as a string, and the two languages with a strong
    /// type that the owner named hold exactly that type: <c>System.Guid</c> in C# and <c>UuidValue</c> (package:uuid) in Dart.
    /// </summary>
    private static void CheckUuidIsStronglyTyped(
        Dictionary<string, JsonObject> kinds,
        List<string> findings
    )
    {
        if (!kinds.TryGetValue("uuid", out var uuid))
        {
            findings.Add($"{SLOTS}: there is no kind 'uuid' (OT-WIRE-407)");
            return;
        }

        foreach (var (language, column) in uuid["languages"]!.AsObject())
        {
            var type = ((string)column!["type"]!).Trim();
            if (type.Length == 0 || StringTypes.Contains(type))
            {
                findings.Add(
                    $"{SLOTS}: kind 'uuid' holds '{type}' in {language}, which is a string type or no type; a uuid is a strong type in every language (OT-WIRE-407)"
                );
            }
            else if (RequiredUuidTypes.TryGetValue(language, out var required) && type != required)
            {
                findings.Add(
                    $"{SLOTS}: kind 'uuid' holds '{type}' in {language}, but the strong type of {language} is '{required}' (OT-WIRE-407, design lock D20)"
                );
            }
        }
    }

    /// <summary>OT-WIRE-511, 513 and 514: a map key is a string or a uuid, and the slot table says so.</summary>
    private static void CheckMapKeys(Dictionary<string, JsonObject> kinds, List<string> findings)
    {
        if (!kinds.TryGetValue("map", out var map))
        {
            findings.Add($"{SLOTS}: there is no kind 'map'");
            return;
        }

        var keyKinds = Strings(map["catalog"]!["keyKinds"]?.AsArray() ?? [])
            .Order(StringComparer.Ordinal);
        if (!keyKinds.SequenceEqual(["string", "uuid"], StringComparer.Ordinal))
        {
            findings.Add(
                $"{SLOTS}: kind 'map' must list the key kinds string and uuid in catalog.keyKinds (OT-WIRE-511, 513)"
            );
        }

        foreach (var rule in new[] { "OT-WIRE-513", "OT-WIRE-514" })
        {
            if (!Strings(map["rules"]!.AsArray()).Contains(rule, StringComparer.Ordinal))
            {
                findings.Add($"{SLOTS}: kind 'map' does not cite {rule}");
            }
        }
    }

    /// <summary>
    /// OT-WIRE-408 and design lock D21: the structural kinds a generated DTO is made of cite the rule, and the C# and
    /// Dart columns say how they are held, immutably. The text of the rule names what the generator tests assert.
    /// </summary>
    private static void CheckImmutableDtos(
        Dictionary<string, JsonObject> kinds,
        string protocolMarkdown,
        List<string> findings
    )
    {
        foreach (var id in new[] { "list", "map", "ref", "generic", "union" })
        {
            if (!kinds.TryGetValue(id, out var kind))
            {
                continue;
            }

            if (!Strings(kind["rules"]!.AsArray()).Contains("OT-WIRE-408", StringComparer.Ordinal))
            {
                findings.Add($"{SLOTS}: kind '{id}' does not cite OT-WIRE-408");
            }

            foreach (var language in new[] { "csharp", "dart" })
            {
                var note = (string?)kind["languages"]![language]!["note"] ?? string.Empty;
                if (!note.Contains("OT-WIRE-408", StringComparison.Ordinal))
                {
                    findings.Add(
                        $"{SLOTS}: kind '{id}' says nothing in {language} of how a generated DTO holds it immutably (OT-WIRE-408)"
                    );
                }
            }
        }

        var start = protocolMarkdown.IndexOf("**OT-WIRE-408.**", StringComparison.Ordinal);
        if (start < 0)
        {
            findings.Add($"{PROTOCOL}: OT-WIRE-408 (generated DTOs are immutable) is not defined");
            return;
        }

        var end = protocolMarkdown.IndexOf("- **OT-WIRE-", start + 1, StringComparison.Ordinal);
        var text = protocolMarkdown[start..(end < 0 ? protocolMarkdown.Length : end)];
        foreach (
            var phrase in new[]
            {
                "immutable",
                "no public setter",
                "no mutable field",
                "read-only",
                "throws",
                "no other serializer",
            }
        )
        {
            if (!text.Contains(phrase, StringComparison.Ordinal))
            {
                findings.Add($"{PROTOCOL}: OT-WIRE-408 does not say '{phrase}'");
            }
        }
    }

    private static Dictionary<string, string> CheckExtCodes(
        JsonObject slots,
        Dictionary<string, JsonObject> kinds,
        List<string> findings
    )
    {
        var assigned = new Dictionary<string, string>(StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var retiredTen = false;
        foreach (var entry in slots["extCodes"]!.AsArray().Select(e => e!.AsObject()))
        {
            var code = (string)entry["code"]!;
            var status = (string)entry["status"]!;
            if (!seen.Add(code))
            {
                findings.Add($"{SLOTS}: ext code {code} appears twice");
            }

            if (code == "0x10")
            {
                retiredTen = status == "retired";
                if (!retiredTen)
                {
                    findings.Add($"{SLOTS}: ext code 0x10 is retired and must never be reused");
                }
            }

            if (status != "assigned")
            {
                continue;
            }

            var kind = (string)entry["kind"]!;
            if (!kinds.ContainsKey(kind))
            {
                findings.Add($"{SLOTS}: ext code {code} is assigned to unknown kind '{kind}'");
            }
            else if (assigned.ContainsValue(kind))
            {
                findings.Add($"{SLOTS}: kind '{kind}' has more than one ext code");
            }

            assigned[code] = kind;
        }

        if (!retiredTen)
        {
            findings.Add($"{SLOTS}: ext code 0x10 must be listed as retired");
        }

        return assigned;
    }

    private static void CheckMessagePack(
        string id,
        JsonObject msgpack,
        Dictionary<string, string> assigned,
        List<string> findings
    )
    {
        var extCode = (string?)msgpack["extCode"];
        if ((string)msgpack["family"]! != "fixext")
        {
            if (extCode != null)
            {
                findings.Add($"{SLOTS}: kind '{id}' has an ext code but is not a fixext form");
            }

            if (assigned.ContainsValue(id))
            {
                findings.Add($"{SLOTS}: kind '{id}' holds an ext code but is not a fixext form");
            }

            return;
        }

        if (extCode == null || !assigned.TryGetValue(extCode, out var owner) || owner != id)
        {
            findings.Add(
                $"{SLOTS}: kind '{id}' uses ext code {extCode}, which extCodes does not assign to it"
            );
        }

        var marker = (string)msgpack["marker"]!;
        var bytes = (int)msgpack["payloadBytes"]!;
        if (!FixextPayloadBytes.TryGetValue(marker, out var expected) || expected != bytes)
        {
            findings.Add(
                $"{SLOTS}: kind '{id}' marker {marker} does not carry {bytes} payload bytes"
            );
        }
    }

    private static void CheckOpenApi(string id, JsonObject kind, List<string> findings)
    {
        var schema = kind["openapi"]!["schema"]!.AsObject();
        var declaredKind = (string?)schema["x-opentransport-kind"];
        if (declaredKind != null && declaredKind != id)
        {
            findings.Add($"{SLOTS}: kind '{id}' OpenAPI x-opentransport-kind is '{declaredKind}'");
        }

        var token = (string)kind["json"]!["token"]!;
        var type = (string?)schema["type"];
        var expected = token switch
        {
            "number" => (string)kind["category"]! is "binary-float" or "decimal"
                ? "number"
                : "integer",
            "string" => "string",
            "boolean" => "boolean",
            "array" => "array",
            _ => null,
        };
        if (expected != null && type != expected)
        {
            findings.Add(
                $"{SLOTS}: kind '{id}' JSON token '{token}' needs OpenAPI type '{expected}', not '{type}'"
            );
        }
    }

    private static void CheckManifest(
        JsonObject manifest,
        Dictionary<string, bool> protocol,
        Dictionary<string, JsonObject> kinds,
        IEnumerable<string> vectorFiles,
        List<string> findings
    )
    {
        var covered = new HashSet<string>(StringComparer.Ordinal);
        var files = new HashSet<string>(StringComparer.Ordinal);
        var numeric = 0;
        foreach (var file in manifest["files"]!.AsArray().Select(f => f!.AsObject()))
        {
            var name = (string)file["file"]!;
            if (!files.Add(name))
            {
                findings.Add($"{MANIFEST}: file '{name}' is listed twice");
            }

            foreach (var rule in Strings(file["covers"]!.AsArray()))
            {
                if (!protocol.ContainsKey(rule))
                {
                    findings.Add(
                        $"{MANIFEST}: '{name}' covers {rule}, which {PROTOCOL} does not define"
                    );
                }

                covered.Add(rule);
            }

            foreach (var plan in file["planned"]!.AsArray().Select(p => p!.AsObject()))
            {
                var kind = (string)plan["kind"]!;
                if (!kinds.TryGetValue(kind, out var slot))
                {
                    findings.Add($"{MANIFEST}: '{name}' plans cases for unknown kind '{kind}'");
                    continue;
                }

                if (IsNumeric(kind, slot))
                {
                    numeric += (int)plan["golden"]! + (int)plan["refuse"]! + (int)plan["write"]!;
                }
            }
        }

        foreach (var entry in manifest["coveredElsewhere"]!.AsArray())
        {
            covered.Add((string)entry!["rule"]!);
        }

        foreach (var diagnostics in manifest["diagnostics"]!.AsArray().Select(d => d!.AsObject()))
        {
            foreach (var rule in Strings(diagnostics["covers"]!.AsArray()))
            {
                if (!protocol.ContainsKey(rule))
                {
                    findings.Add(
                        $"{MANIFEST}: diagnostics cover {rule}, which {PROTOCOL} does not define"
                    );
                }

                covered.Add(rule);
            }
        }

        foreach (
            var rule in protocol.Keys.Where(r => !covered.Contains(r)).Order(StringComparer.Ordinal)
        )
        {
            findings.Add($"{MANIFEST}: no vector file covers {rule}");
        }

        var target = (int)manifest["numericTarget"]!;
        if (numeric != target)
        {
            findings.Add(
                $"{MANIFEST}: planned numeric cases sum to {numeric.ToString(CultureInfo.InvariantCulture)}, numericTarget is {target.ToString(CultureInfo.InvariantCulture)}"
            );
        }

        foreach (var name in vectorFiles.Where(n => !files.Contains(n)))
        {
            findings.Add($"vectors/{name}: not listed in {MANIFEST}");
        }
    }

    private static void CheckVectors(
        IReadOnlyDictionary<string, string> vectorFiles,
        JsonObject manifest,
        Dictionary<string, bool> protocol,
        Dictionary<string, JsonObject> kinds,
        IEnumerable<string> reasonList,
        IReadOnlyCollection<string> universal,
        List<string> findings
    )
    {
        var reasons = new HashSet<string>(reasonList, StringComparer.Ordinal);
        var plans = manifest["files"]!
            .AsArray()
            .Select(f => f!.AsObject())
            .ToDictionary(f => (string)f["file"]!, StringComparer.Ordinal);
        var ids = new HashSet<string>(StringComparer.Ordinal);

        foreach (var (name, text) in vectorFiles)
        {
            var where = "vectors/" + name;
            var file = JsonNode.Parse(text)!.AsObject();
            if ((string)file["file"]! != name)
            {
                findings.Add($"{where}: 'file' says '{(string)file["file"]!}'");
            }

            plans.TryGetValue(name, out var plan);
            var covers = plan is null
                ? []
                : new HashSet<string>(Strings(plan["covers"]!.AsArray()), StringComparer.Ordinal);
            var guards = plan is null
                ? []
                : new HashSet<string>(Strings(plan["guards"]!.AsArray()), StringComparer.Ordinal);

            foreach (var item in file["cases"]!.AsArray().Select(c => c!.AsObject()))
            {
                CheckCase(
                    where,
                    item,
                    ids,
                    covers,
                    guards,
                    protocol,
                    kinds,
                    reasons,
                    universal,
                    findings
                );
            }
        }
    }

    private static void CheckCase(
        string where,
        JsonObject item,
        HashSet<string> ids,
        HashSet<string> covers,
        HashSet<string> guards,
        Dictionary<string, bool> protocol,
        Dictionary<string, JsonObject> kinds,
        HashSet<string> reasons,
        IReadOnlyCollection<string> universal,
        List<string> findings
    )
    {
        var id = (string)item["id"]!;
        var kind = (string)item["kind"]!;
        var expect = (string)item["expect"]!;
        if (!ids.Add(id))
        {
            findings.Add($"{where}: case id '{id}' is used twice");
        }

        if (!id.StartsWith(kind + "." + expect + ".", StringComparison.Ordinal))
        {
            findings.Add($"{where}: case id '{id}' does not start with '{kind}.{expect}.'");
        }

        if (!kinds.TryGetValue(kind, out var slot))
        {
            findings.Add($"{where}: case '{id}' names unknown kind '{kind}'");
            return;
        }

        foreach (var rule in Strings(item["rules"]!.AsArray()))
        {
            if (!protocol.ContainsKey(rule))
            {
                findings.Add(
                    $"{where}: case '{id}' cites {rule}, which {PROTOCOL} does not define"
                );
            }
            else if (!covers.Contains(rule))
            {
                findings.Add(
                    $"{where}: case '{id}' cites {rule}, which {MANIFEST} does not list for this file"
                );
            }
        }

        foreach (var group in Strings(item["groups"]?.AsArray() ?? []))
        {
            if (!guards.Contains(group))
            {
                findings.Add(
                    $"{where}: case '{id}' is in group '{group}', which {MANIFEST} does not list for this file"
                );
            }
        }

        var reason = (string?)item["reason"];
        if (reason is null)
        {
            return;
        }

        var field = expect == "refuse" ? "readRefusals" : "writeRefusals";
        if (!reasons.Contains(reason))
        {
            findings.Add($"{where}: case '{id}' has unknown reason '{reason}'");
        }
        else if (
            !Strings(slot[field]!.AsArray()).Contains(reason, StringComparer.Ordinal)
            && !(expect == "refuse" && universal.Contains(reason, StringComparer.Ordinal))
        )
        {
            findings.Add(
                $"{where}: case '{id}' reason '{reason}' is not in {kind} {field} in {SLOTS}"
            );
        }
    }

    /// <summary>The generator-diagnostics file: ids unique, rules defined and listed in the manifest, the case count as planned.</summary>
    private static void CheckDiagnostics(
        string text,
        JsonObject manifest,
        Dictionary<string, bool> protocol,
        List<string> findings
    )
    {
        var plan = manifest["diagnostics"]!.AsArray().Select(d => d!.AsObject()).SingleOrDefault();
        var file = JsonNode.Parse(text)!.AsObject();
        var cases = file["cases"]!.AsArray().Select(c => c!.AsObject()).ToList();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var covers = plan is null
            ? []
            : new HashSet<string>(Strings(plan["covers"]!.AsArray()), StringComparer.Ordinal);
        foreach (var item in cases)
        {
            var id = (string)item["id"]!;
            if (!ids.Add(id))
            {
                findings.Add($"{DIAGNOSTICS}: case id '{id}' is used twice");
            }

            foreach (var rule in Strings(item["rules"]!.AsArray()))
            {
                if (!protocol.ContainsKey(rule))
                {
                    findings.Add(
                        $"{DIAGNOSTICS}: case '{id}' cites {rule}, which {PROTOCOL} does not define"
                    );
                }
                else if (!covers.Contains(rule))
                {
                    findings.Add(
                        $"{DIAGNOSTICS}: case '{id}' cites {rule}, which {MANIFEST} does not list for this file"
                    );
                }
            }
        }

        if (plan is null || (int)plan["cases"]! != cases.Count)
        {
            findings.Add(
                $"{DIAGNOSTICS}: holds {cases.Count.ToString(CultureInfo.InvariantCulture)} cases, {MANIFEST} plans {(plan is null ? "none" : ((int)plan["cases"]!).ToString(CultureInfo.InvariantCulture))}"
            );
        }
    }

    private static bool IsNumeric(string kind, JsonObject slot) =>
        NumericCategories.Contains((string)slot["category"]!) || NumericExtraKinds.Contains(kind);

    private static IEnumerable<string> Strings(IEnumerable<JsonNode?> nodes) =>
        nodes.Select(n => (string)n!);

    [GeneratedRegex(@"\*\*(?<id>OT-WIRE-[0-9]{3})(?<proposed> \(proposed\))?\.\*\*")]
    private static partial Regex DefinitionRegex();

    [GeneratedRegex(@"OT-WIRE-[0-9]{3}")]
    private static partial Regex ReferenceRegex();
}
