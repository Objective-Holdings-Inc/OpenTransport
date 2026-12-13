using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using TUnit.Assertions;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace SlotsCheck.Tests;

internal sealed class SlotChecksTests
{
    /// <summary>The cases of objects.json tagged positional (D19): the P15 layout vectors.</summary>
    private const int POSITIONAL_OBJECT_VECTORS = 43;

    private static readonly SpecSet Repository = SpecSet.Load(
        SpecSet.FindRoot(AppContext.BaseDirectory)
            ?? throw new InvalidOperationException("no spec/slots.json above the test binary")
    );

    [Test]
    public async Task ADocumentWithAMemberNameThatHoldsAnUnpairedSurrogateEscapeIsAFindingNotAnException()
    {
        // the name cannot be read as text, so the document is read as one that is not JSON (one value for each name is checked)
        var findings = SlotChecks.Validate(
            "{\"type\":\"object\",\"required\":[\"x\"]}",
            "{\"\\udc00\":1}",
            "doc"
        );

        await Assert.That(Joined(findings)).Contains("doc: not JSON");
    }

    [Test]
    public async Task ASchemaFileThatIsOverALimitIsAFindingNotAnException()
    {
        var findings = SlotChecks.Validate("{}" + new string(' ', 50_000), "{}", "doc");

        await Assert.That(Joined(findings)).Contains("its schema is refused");
        await Assert.That(Joined(findings)).Contains("bytes and the most is");
    }

    [Test]
    public async Task TheCheckedInSpecIsConsistent()
    {
        var findings = SlotChecks.Run(Repository);

        await Assert.That(Joined(findings)).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task TheSlotTableHasEveryKindOfTheDesign()
    {
        var kinds = Kinds(JsonNode.Parse(Repository.SlotsJson)!.AsObject());
        var byCategory = kinds
            .GroupBy(k => (string)k["category"]!, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);

        await Assert.That(kinds.Count).IsEqualTo(35);
        await Assert.That(byCategory["signed-integer"]).IsEqualTo(5);
        await Assert.That(byCategory["unsigned-integer"]).IsEqualTo(5);
        await Assert.That(byCategory["binary-float"]).IsEqualTo(4);
        await Assert.That(byCategory["decimal"]).IsEqualTo(3);
        await Assert.That(byCategory["scalar"]).IsEqualTo(5);
        await Assert.That(byCategory["time"]).IsEqualTo(4);
        await Assert.That(byCategory["enumeration"]).IsEqualTo(2);
        await Assert.That(byCategory["structural"]).IsEqualTo(7);
    }

    [Test]
    public async Task ADuplicateKindIdIsReported()
    {
        var findings = RunWithSlots(slots => Kind(slots, "int16")["id"] = "int8");

        await Assert.That(Joined(findings)).Contains("kind 'int8' appears twice");
    }

    [Test]
    public async Task ReusingTheRetiredExtCodeIsReported()
    {
        var findings = RunWithSlots(slots =>
        {
            var entry = slots["extCodes"]!.AsArray().Single(e => (string)e!["code"]! == "0x10")!;
            entry["status"] = "assigned";
            entry["kind"] = "decimal128";
        });

        await Assert
            .That(Joined(findings))
            .Contains("ext code 0x10 is retired and must never be reused");
    }

    [Test]
    public async Task AKindUsingAnotherKindsExtCodeIsReported()
    {
        var findings = RunWithSlots(slots =>
            Kind(slots, "decimal64")["msgpack"]!["extCode"] = "0x12"
        );

        await Assert.That(Joined(findings)).Contains("kind 'decimal64' uses ext code 0x12");
    }

    [Test]
    public async Task AFixextMarkerOfTheWrongWidthIsReported()
    {
        var findings = RunWithSlots(slots => Kind(slots, "decimal32")["msgpack"]!["marker"] = "d8");

        await Assert
            .That(Joined(findings))
            .Contains("kind 'decimal32' marker d8 does not carry 4 payload bytes");
    }

    [Test]
    public async Task AMissingLanguageColumnIsReported()
    {
        var findings = RunWithSlots(slots =>
            Kind(slots, "binary128")["languages"]!.AsObject().Remove("rust")
        );

        await Assert.That(Joined(findings)).Contains("spec/slots.json: does not match its schema");
    }

    [Test]
    public async Task ARuleTheProtocolDoesNotDefineIsReported()
    {
        var findings = RunWithSlots(slots =>
            Kind(slots, "uuid")["rules"]!.AsArray().Add("OT-WIRE-999")
        );

        await Assert.That(Joined(findings)).Contains("kind 'uuid' cites OT-WIRE-999");
    }

    [Test]
    public async Task AStableKindCitingAProposedRuleIsReported()
    {
        var slots = JsonNode.Parse(Repository.SlotsJson)!.AsObject();
        Kind(slots, "string")["rules"]!.AsArray().Add("OT-WIRE-997");
        var set = Repository with
        {
            ProtocolMarkdown =
                Repository.ProtocolMarkdown + "\n- **OT-WIRE-997 (proposed).** A proposed rule.\n",
            SlotsJson = slots.ToJsonString(),
        };

        await Assert
            .That(Joined(SlotChecks.Run(set)))
            .Contains("stable kind 'string' cites proposed rule OT-WIRE-997");
    }

    [Test]
    public async Task MemberOrderRulesAreSpecified()
    {
        var manifest = JsonNode.Parse(Repository.ManifestJson)!.AsObject();
        var covered = manifest["files"]!
            .AsArray()
            .SelectMany(f => f!["covers"]!.AsArray().Select(r => (string)r!))
            .Concat(
                manifest["diagnostics"]!
                    .AsArray()
                    .SelectMany(d => d!["covers"]!.AsArray().Select(r => (string)r!))
            )
            .Concat(manifest["coveredElsewhere"]!.AsArray().Select(e => (string)e!["rule"]!))
            .ToHashSet(StringComparer.Ordinal);
        var objectsCases = JsonNode.Parse(Repository.VectorFiles["objects.json"])![
            "cases"
        ]!.AsArray();
        var cited = objectsCases
            .SelectMany(c => c!["rules"]!.AsArray().Select(r => (string)r!))
            .Concat(
                JsonNode.Parse(Repository.DiagnosticsJson)!["cases"]!
                    .AsArray()
                    .SelectMany(c => c!["rules"]!.AsArray().Select(r => (string)r!))
            )
            .ToHashSet(StringComparer.Ordinal);
        var problems = new List<string>();
        foreach (
            var rule in new[]
            {
                "OT-WIRE-520",
                "OT-WIRE-521",
                "OT-WIRE-522",
                "OT-WIRE-523",
                "OT-WIRE-524",
                "OT-WIRE-525",
                "OT-WIRE-526",
                "OT-WIRE-527",
                "OT-WIRE-528",
            }
        )
        {
            if (!Repository.ProtocolMarkdown.Contains($"**{rule}.**", StringComparison.Ordinal))
            {
                problems.Add($"protocol.md does not define {rule}");
            }

            if (!covered.Contains(rule))
            {
                problems.Add($"the manifest covers {rule} nowhere");
            }

            if (rule != "OT-WIRE-528" && !cited.Contains(rule) && rule != "OT-WIRE-522")
            {
                problems.Add($"no objects or diagnostics case cites {rule}");
            }
        }

        foreach (
            var example in new[] { "Worked example 1", "Worked example 2", "Worked example 3" }
        )
        {
            if (!Repository.ProtocolMarkdown.Contains(example, StringComparison.Ordinal))
            {
                problems.Add($"protocol.md has no \"{example}\" of the member order");
            }
        }

        await Assert.That(Joined(problems)).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task EveryLanguageHoldsAUuidAsAStrongType()
    {
        var uuid = Kind(JsonNode.Parse(Repository.SlotsJson)!.AsObject(), "uuid");
        var languages = uuid["languages"]!.AsObject();
        var stringTypes = new[] { "string", "String", "str", "java.lang.String", "System.String" };
        var problems = new List<string>();
        foreach (var language in new[] { "csharp", "dart", "java", "rust", "typescript" })
        {
            var type = (string?)languages[language]?["type"];
            if (string.IsNullOrWhiteSpace(type) || stringTypes.Contains(type))
            {
                problems.Add($"{language} holds a uuid as '{type}'");
            }
        }

        // the owner fixed the type of the two languages that have one (design lock D20, change record C11)
        if ((string?)languages["csharp"]?["type"] != "System.Guid")
        {
            problems.Add("csharp does not hold a uuid as System.Guid");
        }

        if ((string?)languages["dart"]?["type"] != "UuidValue")
        {
            problems.Add("dart does not hold a uuid as UuidValue (package:uuid)");
        }

        var manifest = JsonNode.Parse(Repository.ManifestJson)!.AsObject();
        var elsewhere = manifest["coveredElsewhere"]!
            .AsArray()
            .Select(e => (string)e!["rule"]!)
            .ToHashSet(StringComparer.Ordinal);
        if (!Repository.ProtocolMarkdown.Contains("**OT-WIRE-407.**", StringComparison.Ordinal))
        {
            problems.Add("protocol.md does not define OT-WIRE-407");
        }

        if (!elsewhere.Contains("OT-WIRE-407"))
        {
            problems.Add("the manifest does not list OT-WIRE-407 as covered elsewhere");
        }

        if (!uuid["rules"]!.AsArray().Any(r => (string?)r == "OT-WIRE-407"))
        {
            problems.Add("the uuid kind does not cite OT-WIRE-407");
        }

        await Assert.That(Joined(problems)).IsEqualTo(string.Empty);
        await Assert.That(languages.Count).IsEqualTo(5);
    }

    [Test]
    [Arguments("csharp", "System.String")]
    [Arguments("dart", "String")]
    [Arguments("java", "java.lang.String")]
    [Arguments("rust", "str")]
    [Arguments("typescript", "string")]
    public async Task AUuidHeldAsAStringInAnyLanguageIsReported(string language, string type)
    {
        var findings = RunWithSlots(slots =>
            Kind(slots, "uuid")["languages"]![language]!["type"] = type
        );

        await Assert
            .That(Joined(findings))
            .Contains(
                $"kind 'uuid' holds '{type}' in {language}, which is a string type or no type; a uuid is a strong type in every language (OT-WIRE-407)"
            );
    }

    [Test]
    [Arguments("csharp", "Guid", "System.Guid")]
    [Arguments("csharp", "byte[]", "System.Guid")]
    [Arguments("dart", "WireUuid", "UuidValue")]
    [Arguments("dart", "Uint8List", "UuidValue")]
    public async Task ACSharpOrDartUuidThatIsNotTheOwnersTypeIsReported(
        string language,
        string type,
        string required
    )
    {
        var findings = RunWithSlots(slots =>
            Kind(slots, "uuid")["languages"]![language]!["type"] = type
        );

        await Assert
            .That(Joined(findings))
            .Contains(
                $"kind 'uuid' holds '{type}' in {language}, but the strong type of {language} is '{required}' (OT-WIRE-407, design lock D20)"
            );
    }

    [Test]
    public async Task AMapKeyKindOtherThanStringAndUuidInTheSlotTableIsReported()
    {
        var findings = RunWithSlots(slots =>
            Kind(slots, "map")["catalog"]!["keyKinds"]!.AsArray().Add("int32")
        );

        await Assert.That(Joined(findings)).Contains("does not match its schema");
    }

    [Test]
    public async Task AMapThatDropsTheUuidKeyKindIsReported()
    {
        var findings = RunWithSlots(slots =>
        {
            var keys = Kind(slots, "map")["catalog"]!["keyKinds"]!.AsArray();
            keys.RemoveAt(1);
        });

        await Assert
            .That(Joined(findings))
            .Contains("kind 'map' must list the key kinds string and uuid in catalog.keyKinds");
    }

    [Test]
    public async Task UuidKeyedMapsAreSpecifiedAndRefusedWhenAnyOtherKeyKindIsUsed()
    {
        var manifest = JsonNode.Parse(Repository.ManifestJson)!.AsObject();
        var diagnostics = manifest["diagnostics"]!.AsArray().Single()!;
        var cited = JsonNode.Parse(Repository.DiagnosticsJson)!["cases"]!
            .AsArray()
            .Where(c => (string?)c!["diagnostic"] == "invalid-map-key")
            .ToList();
        var wireCases = JsonNode.Parse(Repository.VectorFiles["wire.json"])!["cases"]!.AsArray();
        var keyed = wireCases
            .Where(c =>
                ((string?)c!["slot"] ?? string.Empty).StartsWith(
                    "map<uuid,",
                    StringComparison.Ordinal
                )
            )
            .ToList();
        var problems = new List<string>();
        foreach (var rule in new[] { "OT-WIRE-513", "OT-WIRE-514" })
        {
            if (!Repository.ProtocolMarkdown.Contains($"**{rule}.**", StringComparison.Ordinal))
            {
                problems.Add($"protocol.md does not define {rule}");
            }
        }

        if (!diagnostics["covers"]!.AsArray().Any(r => (string?)r == "OT-WIRE-514"))
        {
            problems.Add("the diagnostics file does not list OT-WIRE-514");
        }

        if (cited.Count < 5)
        {
            problems.Add($"only {cited.Count} invalid-map-key diagnostics");
        }

        // every refused spelling of a uuid key reaches non-canonical-text (JSON) or wrong-type, ext-mismatch, length
        // or null-not-allowed (MessagePack), and the order faults are duplicate-key and unsorted-key
        var reasons = keyed
            .Where(c => (string?)c!["expect"] == "refuse")
            .Select(c => (string)c!["reason"]!)
            .ToHashSet(StringComparer.Ordinal);
        foreach (
            var reason in new[]
            {
                "non-canonical-text",
                "wrong-type",
                "ext-mismatch",
                "length",
                "under-read",
                "null-not-allowed",
                "duplicate-key",
                "unsorted-key",
                "non-shortest",
                "syntax",
            }
        )
        {
            if (!reasons.Contains(reason))
            {
                problems.Add($"no uuid-keyed map vector is refused with {reason}");
            }
        }

        await Assert.That(Joined(problems)).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task GeneratedDtosAreImmutableAndTheGeneratorsAreHeldToIt()
    {
        var root =
            SpecSet.FindRoot(AppContext.BaseDirectory)
            ?? throw new InvalidOperationException("no spec/slots.json above the test binary");
        var contract = await System
            .IO.File.ReadAllTextAsync(
                System.IO.Path.Combine(root, "docs", "design", "generator-requirements.md")
            )
            .ConfigureAwait(false);
        var manifest = JsonNode.Parse(Repository.ManifestJson)!.AsObject();
        var elsewhere = manifest["coveredElsewhere"]!
            .AsArray()
            .ToDictionary(
                e => (string)e!["rule"]!,
                e => (string)e!["where"]!,
                StringComparer.Ordinal
            );
        var problems = new List<string>();
        foreach (var rule in new[] { "OT-WIRE-407", "OT-WIRE-408" })
        {
            if (!elsewhere.TryGetValue(rule, out var where))
            {
                problems.Add($"the manifest does not list {rule} as covered elsewhere");
            }
            else if (!where.Contains("generator-requirements.md", StringComparison.Ordinal))
            {
                problems.Add($"the manifest guard of {rule} does not name the generator contract");
            }

            if (!contract.Contains($"## {rule}", StringComparison.Ordinal))
            {
                problems.Add($"docs/design/generator-requirements.md has no section for {rule}");
            }
        }

        foreach (
            var assertion in new[]
            {
                "no string-typed uuid",
                "no public setter",
                "no mutable collection type",
                "no non-final field",
                "generator test suites assert it",
            }
        )
        {
            if (!contract.Contains(assertion, StringComparison.Ordinal))
            {
                problems.Add($"the generator contract does not state '{assertion}'");
            }
        }

        await Assert.That(Joined(problems)).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task ADtoKindThatDoesNotSayHowItIsHeldImmutablyIsReported()
    {
        var findings = RunWithSlots(slots =>
            Kind(slots, "ref")["languages"]!["dart"]!["note"] = "a generated class"
        );

        await Assert
            .That(Joined(findings))
            .Contains("kind 'ref' says nothing in dart of how a generated DTO holds it immutably");
    }

    [Test]
    public async Task ARuleThatLeavesOutTheImmutabilityRequirementIsReported()
    {
        var set = Repository with
        {
            ProtocolMarkdown = Repository.ProtocolMarkdown.Replace(
                "no public setter",
                "a setter is fine",
                StringComparison.Ordinal
            ),
        };

        await Assert
            .That(Joined(SlotChecks.Run(set)))
            .Contains("OT-WIRE-408 does not say 'no public setter'");
    }

    [Test]
    public async Task NoVectorIsPendingOwnerForP15()
    {
        var pending = new List<string>();
        foreach (var (file, text) in Repository.VectorFiles)
        {
            if (JsonNode.Parse(text)?["cases"] is not JsonArray cases)
            {
                continue;
            }

            foreach (var vector in cases)
            {
                if (
                    (string?)vector!["status"] == "pending-owner"
                    || (string?)vector["openPoint"] == "P15"
                )
                {
                    pending.Add($"{file}: {(string)vector["id"]!}");
                }
            }
        }

        var positional = JsonNode.Parse(Repository.VectorFiles["objects.json"])!["cases"]!
            .AsArray()
            .Count(c =>
                c!["groups"] is JsonArray groups && groups.Any(g => (string?)g == "positional")
            );

        await Assert.That(Joined(pending)).IsEqualTo(string.Empty);
        await Assert.That(positional).IsEqualTo(POSITIONAL_OBJECT_VECTORS);
    }

    [Test]
    public async Task AProtocolRuleWithNoVectorFileIsReported()
    {
        var set = Repository with
        {
            ProtocolMarkdown = Repository.ProtocolMarkdown + "\n- **OT-WIRE-998.** A new rule.\n",
        };

        await Assert
            .That(Joined(SlotChecks.Run(set)))
            .Contains("no vector file covers OT-WIRE-998");
    }

    [Test]
    public async Task APlannedCountThatMissesTheNumericTargetIsReported()
    {
        var manifest = JsonNode.Parse(Repository.ManifestJson)!.AsObject();
        manifest["numericTarget"] = 1;
        var set = Repository with { ManifestJson = manifest.ToJsonString() };

        await Assert.That(Joined(SlotChecks.Run(set))).Contains("numericTarget is 1");
    }

    [Test]
    public async Task NumericTargetIsTheSumOfThePlannedNumericCases()
    {
        // The numeric kinds of spec/slots.json plus duration, enum and flags (integers on the wire).
        var manifest = JsonNode.Parse(Repository.ManifestJson)!.AsObject();
        var kinds = Kinds(JsonNode.Parse(Repository.SlotsJson)!.AsObject());
        var numeric = manifest["files"]!
            .AsArray()
            .Select(f => f!.AsObject())
            .SelectMany(f => f["planned"]!.AsArray().Select(p => p!.AsObject()))
            .Where(p =>
            {
                var category = (string)
                    kinds.First(k => (string)k["id"]! == (string)p["kind"]!)["category"]!;
                return category
                        is "signed-integer"
                            or "unsigned-integer"
                            or "binary-float"
                            or "decimal"
                    || (string)p["kind"]! is "duration" or "enum" or "flags";
            })
            .Sum(p => (int)p["golden"]! + (int)p["refuse"]! + (int)p["write"]!);

        await Assert.That((int)manifest["numericTarget"]!).IsEqualTo(numeric);
    }

    [Test]
    public async Task AVectorReasonTheKindCannotRaiseIsReported()
    {
        var decimals = JsonNode.Parse(Repository.VectorFiles["decimal.json"])!.AsObject();
        var refusal = decimals["cases"]!
            .AsArray()
            .First(c => (string)c!["expect"]! == "refuse" && (string)c["kind"]! == "decimal128")!;
        refusal["reason"] = "depth";
        var files = new Dictionary<string, string>(Repository.VectorFiles, StringComparer.Ordinal)
        {
            ["decimal.json"] = decimals.ToJsonString(),
        };
        var set = Repository with { VectorFiles = files };

        await Assert
            .That(Joined(SlotChecks.Run(set)))
            .Contains("reason 'depth' is not in decimal128 readRefusals");
    }

    private static IReadOnlyList<string> RunWithSlots(Action<JsonObject> change)
    {
        var slots = JsonNode.Parse(Repository.SlotsJson)!.AsObject();
        change(slots);
        return SlotChecks.Run(Repository with { SlotsJson = slots.ToJsonString() });
    }

    private static List<JsonObject> Kinds(JsonObject slots) =>
        slots["kinds"]!.AsArray().Select(k => k!.AsObject()).ToList();

    private static JsonObject Kind(JsonObject slots, string id) =>
        Kinds(slots).Single(k => (string)k["id"]! == id);

    private static string Joined(IReadOnlyList<string> findings) => string.Join('\n', findings);

    [Test]
    public async Task ADocumentThatRepeatsAMemberNameIsNotJson()
    {
        var findings = SlotChecks.Validate("{}", "{\"a\":1,\"a\":2}", "doc");

        await Assert.That(findings.Single()).StartsWith("doc: not JSON", StringComparison.Ordinal);
    }
}
