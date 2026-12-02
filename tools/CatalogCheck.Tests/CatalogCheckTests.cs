using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using TUnit.Assertions;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace CatalogCheck.Tests;

internal sealed class CatalogCheckTests
{
    private static readonly string Root =
        CatalogFiles.FindRoot(AppContext.BaseDirectory)
        ?? throw new InvalidOperationException("no spec/catalog.md above the test binary");

    private static readonly CatalogFiles Repository = CatalogFiles.Load(Root);

    private static readonly CatalogChecker Checker = new(Repository.SchemaText);

    private static readonly JsonObject Refusals = JsonNode
        .Parse(Repository.RefusalsText)!
        .AsObject();

    private static readonly JsonArray SlotKinds = JsonNode.Parse(
        File.ReadAllText(Path.Combine(Root, "spec", "slots.json"))
    )!["kinds"]!.AsArray();

    private static readonly string[] Languages = ["csharp", "dart"];

    private static readonly string[] DartEnumMembers =
    [
        "values",
        "index",
        "name",
        "hashCode",
        "toString",
    ];

    private static string Joined(IEnumerable<object> lines) => string.Join("\n", lines);

    public static IEnumerable<string> RefusalIds() =>
        Refusals["cases"]!.AsArray().Select(c => (string)c!["id"]!);

    public static IEnumerable<string> FixtureNames() => Repository.Catalogs.Keys;

    public static IEnumerable<string> DiagnosticIds() =>
        JsonNode.Parse(Repository.DiagnosticsText)!["cases"]!
            .AsArray()
            .Select(c => (string)c!["id"]!);

    private static JsonObject Refusal(string id) =>
        Refusals["cases"]!.AsArray().Select(c => c!.AsObject()).Single(c => (string)c["id"]! == id);

    private static IReadOnlyList<Finding> Run(JsonObject refusal) =>
        Checker.Check(
            refusal["catalog"] is { } catalog
                ? catalog.ToJsonString()
                : (string)refusal["catalogText"]!
        );

    private static CatalogFiles With(Func<CatalogFiles, CatalogFiles> change) => change(Repository);

    private static JsonObject Rich() =>
        JsonNode.Parse(Repository.Catalogs["rich.catalog.json"])!.AsObject();

    private static JsonObject Type(JsonObject catalog, string name) =>
        catalog["types"]!
            .AsArray()
            .Select(t => t!.AsObject())
            .Single(t => (string)t["name"]! == name);

    [Test]
    public async Task TheCheckedInRepositoryIsConsistent()
    {
        var problems = RepositoryCheck.Run(Repository);

        await Assert.That(Joined(problems)).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task TheSchemaIsAClosedDescribed2020Schema()
    {
        var problems = CatalogSchema.Lint(Repository.SchemaText);

        await Assert.That(Joined(problems)).IsEqualTo(string.Empty);
    }

    [Test]
    [MethodDataSource(nameof(FixtureNames))]
    public async Task EveryCommittedCatalogFixtureConforms(string name)
    {
        var findings = Checker.Check(Repository.Catalogs[name]);

        await Assert.That(Joined(findings)).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task TheFixturesAreTheMinimalTheRichAndTheObjectVectorsCatalog()
    {
        await Assert
            .That(string.Join(",", Repository.Catalogs.Keys))
            .IsEqualTo("minimal.catalog.json,objects.catalog.json,rich.catalog.json");
    }

    [Test]
    [MethodDataSource(nameof(RefusalIds))]
    public async Task ARefusedCatalogGivesExactlyTheFindingsItStates(string id)
    {
        var refusal = Refusal(id);
        var expected = refusal["expect"]!
            .AsArray()
            .Select(e => $"{(string)e!["path"]!} {(string)e["code"]!}")
            .Order(StringComparer.Ordinal);

        var actual = Run(refusal).Select(f => $"{f.Path} {f.Code}").Order(StringComparer.Ordinal);

        await Assert.That(Joined(actual)).IsEqualTo(Joined(expected));
    }

    [Test]
    [MethodDataSource(nameof(RefusalIds))]
    public async Task ARefusalStatesTheExactMessageWhereTheToolWritesIt(string id)
    {
        var refusal = Refusal(id);
        var actual = Run(refusal);

        foreach (var stated in refusal["expect"]!.AsArray().Where(e => e!["message"] is not null))
        {
            var path = (string)stated!["path"]!;
            var code = (string)stated["code"]!;
            var message = actual.Single(f => f.Path == path && f.Code == code).Message;

            await Assert.That(message).IsEqualTo((string)stated["message"]!);
        }
    }

    [Test]
    public async Task TheRefusalsCoverEveryCodeAndEveryRuleOfTheSpec()
    {
        var codes = RepositoryCheck.SpecCodes(Repository.SpecText);
        var covered = Refusals["cases"]!
            .AsArray()
            .SelectMany(c => c!["expect"]!.AsArray().Select(e => (string)e!["code"]!))
            .ToHashSet(StringComparer.Ordinal);
        var rules = RepositoryCheck.SpecRules(Repository.SpecText);

        await Assert.That(codes.Count).IsEqualTo(68);
        await Assert
            .That(Joined(codes.Except(covered).Order(StringComparer.Ordinal)))
            .IsEqualTo(string.Empty);
        await Assert.That(rules.Count).IsEqualTo(25);
    }

    [Test]
    [MethodDataSource(nameof(DiagnosticIds))]
    public async Task AGeneratorDiagnosticIsTheSameFaultAsTheCatalogCode(string id)
    {
        var diagnostic = JsonElement
            .Parse(Repository.DiagnosticsText)
            .GetProperty("cases")
            .EnumerateArray()
            .Single(c => c.GetProperty("id").GetString() == id);

        var findings = Checker.Check(DiagnosticsAdapter.ToCatalog(diagnostic));

        if (diagnostic.GetProperty("expect").GetString() == "accept")
        {
            await Assert.That(Joined(findings)).IsEqualTo(string.Empty);
        }
        else
        {
            await Assert
                .That(findings.Select(f => f.Code))
                .Contains(diagnostic.GetProperty("diagnostic").GetString()!);
        }
    }

    [Test]
    public async Task ARealCatalogOfTheProducerThatPredatesTheSpecIsRefusedAtItsFirstKey()
    {
        var legacy =
            """{"version":"1.0","info":{"title":"x"},"serializers":[{"id":"msgpack","contentType":"application/msgpack"}],"defaultSerializer":"msgpack","types":[{"id":"A","kind":"object","obsolete":false,"description":"A","properties":[]}],"services":[]}""";

        var findings = Checker.Check(legacy);

        await Assert.That(findings.Any(f => f.Path == "/defaultSerializer")).IsTrue();
        await Assert.That(findings.Any(f => f.Path == "/version")).IsTrue();
        await Assert.That(findings.Any(f => f.Path == "/serializers")).IsTrue();
        await Assert
            .That(findings.Any(f => f.Path.StartsWith("/types/0", StringComparison.Ordinal)))
            .IsTrue();
    }

    [Test]
    public async Task TheRepositoryCheckCatchesAnOpenObjectSchema()
    {
        var open = Repository.SchemaText.Replace(
            "\"additionalProperties\": false,\n      \"required\": [\"name\", \"type\", \"position\"]",
            "\"required\": [\"name\", \"type\", \"position\"]",
            StringComparison.Ordinal
        );

        var problems = CatalogSchema.Lint(open);

        await Assert.That(open).IsNotEqualTo(Repository.SchemaText);
        await Assert
            .That(Joined(problems))
            .Contains(
                "#/$defs/member: an object schema with properties must set additionalProperties to false"
            );
    }

    [Test]
    public async Task TheRepositoryCheckCatchesAnUndescribedAndAnUnreferencedDefinition()
    {
        var edited = Repository.SchemaText.Replace(
            "\"$defs\": {",
            "\"$defs\": {\n    \"orphan\": { \"type\": \"string\" },",
            StringComparison.Ordinal
        );

        var problems = CatalogSchema.Lint(edited);

        await Assert.That(Joined(problems)).Contains("#/$defs/orphan: has no description");
        await Assert
            .That(Joined(problems))
            .Contains("#/$defs/orphan is defined and never referenced");
    }

    [Test]
    public async Task TheRepositoryCheckCatchesAFixtureThatStopsConforming()
    {
        var rich = Rich();
        Type(rich, "Sample")["members"]![0]!["position"] = 9;
        var files = With(f =>
            f with
            {
                Catalogs = new Dictionary<string, string>(f.Catalogs)
                {
                    ["rich.catalog.json"] = rich.ToJsonString(),
                },
            }
        );

        var problems = RepositoryCheck.Run(files);

        await Assert
            .That(Joined(problems))
            .Contains("conformance/catalog/rich.catalog.json: /types/");
        await Assert.That(Joined(problems)).Contains("invalid-position");
    }

    [Test]
    public async Task TheRepositoryCheckCatchesARefusalThatStopsGivingItsMessage()
    {
        var edited = Repository.RefusalsText.Replace(
            "is already declared at /types/3",
            "is declared twice",
            StringComparison.Ordinal
        );

        var problems = RepositoryCheck.Run(With(f => f with { RefusalsText = edited }));

        await Assert.That(Joined(problems)).Contains("duplicate-type-name");
        await Assert.That(Joined(problems)).Contains("expects the message");
    }

    [Test]
    public async Task TheRepositoryCheckCatchesACodeNoRefusalCovers()
    {
        var cases = JsonNode.Parse(Repository.RefusalsText)!.AsObject();
        var array = cases["cases"]!.AsArray();
        var keep = array
            .Where(c => (string)c!["id"]! != "record-operation-missing")
            .Select(c => c!.DeepClone())
            .ToList();
        array.Clear();
        foreach (var c in keep)
        {
            array.Add(c);
        }

        var problems = RepositoryCheck.Run(
            With(f => f with { RefusalsText = cases.ToJsonString() })
        );

        await Assert
            .That(Joined(problems))
            .Contains("no case expects the code 'record-operation-missing'");
    }

    [Test]
    public async Task TheRepositoryCheckCatchesAFixtureThatDriftsFromTheObjectVectorFixture()
    {
        var objects = JsonNode.Parse(Repository.Catalogs["objects.catalog.json"])!.AsObject();
        Type(objects, "Color")["members"]![0]!["value"] = 7;
        var files = With(f =>
            f with
            {
                Catalogs = new Dictionary<string, string>(f.Catalogs)
                {
                    ["objects.catalog.json"] = objects.ToJsonString(),
                },
            }
        );

        var problems = RepositoryCheck.Run(files);

        await Assert
            .That(Joined(problems))
            .Contains("objects.catalog.json: the type 'Color' differs from the fixture");
    }

    [Test]
    public async Task TheObjectVectorFixtureAndItsCatalogFormDescribeTheSameTypes()
    {
        var differences = FixtureParity.Compare(
            Repository.LegacyFixtureText,
            Repository.Catalogs["objects.catalog.json"]
        );

        await Assert.That(Joined(differences)).IsEqualTo(string.Empty);
        await Assert
            .That(
                JsonNode.Parse(Repository.Catalogs["objects.catalog.json"])!["types"]!
                    .AsArray()
                    .Count
            )
            .IsEqualTo(18);
    }

    [Test]
    public async Task EveryKindOfTheSlotTableAppearsInTheRichCatalog()
    {
        var slots = SlotKinds;
        var rich = Rich();
        var expressions = rich["types"]!
            .AsArray()
            .SelectMany(t =>
                t!["members"]?.AsArray().Select(m => (string?)m!["type"]).OfType<string>() ?? []
            )
            .Concat(rich["services"]!.AsArray().SelectMany(Frames))
            .ToList();
        var leaves = slots
            .Select(k => k!["catalog"]!)
            .Where(c =>
                c["typeExpr"] is JsonValue v
                && v.GetValue<string>() != "ref"
                && v.GetValue<string>() != "list"
                && v.GetValue<string>() != "map"
                && v.GetValue<string>() != "generic"
            )
            .Select(c => (string)c["typeExpr"]!)
            .ToList();
        var flagsEntry = rich["types"]!
            .AsArray()
            .Any(t => (string)t!["entry"]! == "enum" && t["flags"] is not null);
        var plainEnum = rich["types"]!
            .AsArray()
            .Any(t => (string)t!["entry"]! == "enum" && t["flags"] is null);

        await Assert.That(slots.Count).IsEqualTo(34);
        await Assert.That(leaves.Count).IsEqualTo(26);
        foreach (var leaf in leaves)
        {
            await Assert.That(Uses(expressions, leaf)).IsTrue();
        }

        await Assert
            .That(expressions.Any(e => e.Contains("list<", StringComparison.Ordinal)))
            .IsTrue();
        await Assert
            .That(expressions.Any(e => e.Contains("map<uuid,", StringComparison.Ordinal)))
            .IsTrue();
        await Assert
            .That(
                expressions.Any(e =>
                    e.StartsWith("map<", StringComparison.Ordinal)
                    && !e.StartsWith("map<uuid,", StringComparison.Ordinal)
                )
            )
            .IsTrue();
        await Assert
            .That(expressions.Any(e => e.Contains("nullable<", StringComparison.Ordinal)))
            .IsTrue();
        await Assert
            .That(expressions.Any(e => e.Contains("Page<", StringComparison.Ordinal)))
            .IsTrue();
        await Assert
            .That(rich["types"]!.AsArray().Any(t => (string)t!["entry"]! == "union"))
            .IsTrue();
        await Assert
            .That(
                rich["types"]!
                    .AsArray()
                    .Any(t => (string)t!["entry"]! == "object" && t["abstract"] is not null)
            )
            .IsTrue();
        await Assert.That(flagsEntry && plainEnum).IsTrue();
    }

    [Test]
    public async Task TheRichCatalogHoldsEveryShapeOfOperationAndARecordHub()
    {
        var rich = Rich();
        var operations = rich["services"]!
            .AsArray()
            .SelectMany(s =>
                s!["operations"]!
                    .AsArray()
                    .Concat(s["hubs"]!.AsArray().SelectMany(h => h!["operations"]!.AsArray()))
            )
            .Select(o => o!.AsObject())
            .ToList();
        var shapes = operations
            .Select(o => (string)o["shape"]!)
            .Distinct()
            .Order(StringComparer.Ordinal);
        var methods = operations
            .Select(o => (string)o["method"]!)
            .Distinct()
            .Order(StringComparer.Ordinal);
        var records = rich["services"]!
            .AsArray()
            .SelectMany(s => s!["hubs"]!.AsArray())
            .Count(h => h!["record"] is not null);

        await Assert
            .That(string.Join(",", shapes))
            .IsEqualTo("client-stream,duplex,push,server-stream,unary");
        await Assert.That(string.Join(",", methods)).IsEqualTo("DELETE,GET,PATCH,POST");
        await Assert.That(records).IsEqualTo(1);
        await Assert.That(operations.Any(o => o["parameters"]!.AsArray().Count > 0)).IsTrue();
        await Assert.That(operations.Any(o => o["transports"]!.AsArray().Count == 1)).IsTrue();
        await Assert.That(operations.Any(o => o["obsolete"] is not null)).IsTrue();
    }

    [Test]
    public async Task TheRichCatalogHoldsAUuidInEveryPosition()
    {
        var ids = Type(Rich(), "Ids")["members"]!
            .AsArray()
            .Select(m => (string)m!["type"]!)
            .Order(StringComparer.Ordinal)
            .ToList();

        await Assert
            .That(string.Join(",", ids))
            .IsEqualTo(
                "list<map<uuid,string>>,list<nullable<uuid>>,list<uuid>,map<uuid,Everything>,map<uuid,uuid>,nullable<uuid>,uuid"
            );
    }

    [Test]
    public async Task APositionAndAnOrderOfTheWorkedExamplesOfTheProtocolAreRanked()
    {
        var root = new (string, int?)[] { ("kind", null), ("id", 1) };
        var mid = new (string, int?)[] { ("createdAt", null) };
        var leaf = new (string, int?)[] { ("title", null), ("zoom", 1), ("note", null) };

        var ranked = MemberOrder.Rank([root, mid, leaf]);

        await Assert
            .That(string.Join(" ", ranked.Select(r => $"{r.Level}.{r.Index}")))
            .IsEqualTo("0.1 0.0 1.0 2.1 2.2 2.0");
    }

    [Test]
    public async Task NamesAreOrderedByTheirBytesNotByCase()
    {
        var level = new (string, int?)[]
        {
            ("alpha", null),
            ("aB", null),
            ("ab", null),
            ("b", null),
        };

        var ranked = MemberOrder.Rank([level]);

        await Assert.That(string.Join(" ", ranked.Select(r => r.Index))).IsEqualTo("1 2 0 3");
    }

    [Test]
    [Arguments("int32", "int32")]
    [Arguments("list<int32>", "list<int32>")]
    [Arguments("map<string>", "map<string>")]
    [Arguments("map<uuid,list<Shape>>", "map<uuid,list<Shape>>")]
    [Arguments("nullable<map<uuid,json>>", "nullable<map<uuid,json>>")]
    [Arguments("Page<Pair<string,nullable<int32>>>", "Page<Pair<string,nullable<int32>>>")]
    public async Task ATypeExpressionParsesAndRendersAsItIsWritten(string text, string canonical)
    {
        var expression = TypeExpressions.TryParse(text, out var fault);

        await Assert.That(fault).IsNull();
        await Assert.That(expression!.Text).IsEqualTo(canonical);
    }

    [Test]
    [Arguments("list<", "invalid-type-expression")]
    [Arguments("", "invalid-type-expression")]
    [Arguments("list<int32>>", "invalid-type-expression")]
    [Arguments("map<string,int32>", "non-canonical-type-expression")]
    [Arguments("map<int32,int32>", "invalid-map-key")]
    [Arguments("map<a,b,c>", "arity-mismatch")]
    [Arguments("nullable<int32,int32>", "arity-mismatch")]
    [Arguments("uuid<int32>", "arity-mismatch")]
    [Arguments("money", "banned-kind")]
    [Arguments("TimeSpan", "banned-kind")]
    public async Task AFaultyTypeExpressionIsRefusedWithItsCode(string text, string code)
    {
        var expression = TypeExpressions.TryParse(text, out var fault);

        await Assert.That(expression).IsNull();
        await Assert.That(fault!.Code).IsEqualTo(code);
    }

    [Test]
    public async Task TheTwentySixLeafKindsAreExactlyTheKindsOfTheSlotTableThatNeedNoDeclaration()
    {
        var slots = SlotKinds;
        var structural = new[]
        {
            "enum",
            "flags",
            "list",
            "map",
            "ref",
            "generic",
            "union",
            "nullable",
        };
        var leaves = slots
            .Select(k => (string)k!["id"]!)
            .Where(id => !structural.Contains(id))
            .Order(StringComparer.Ordinal);

        await Assert
            .That(string.Join(",", leaves))
            .IsEqualTo(string.Join(",", TypeExpressions.LeafKinds.Order(StringComparer.Ordinal)));
        await Assert.That(TypeExpressions.LeafKinds.Count).IsEqualTo(26);
    }

    [Test]
    public async Task EveryLeafKindIsNamedInTheTableOfTheSpec()
    {
        var spec = Repository.SpecText;

        foreach (var kind in TypeExpressions.LeafKinds)
        {
            await Assert
                .That(
                    spec.Contains($"`{kind}`", StringComparison.Ordinal)
                        || spec.Contains($"\"{kind}\"", StringComparison.Ordinal)
                )
                .IsTrue();
        }
    }

    [Test]
    public async Task ANumberThatIsNotAnIntegerInCanonicalTextIsRefused()
    {
        var text = Repository
            .Catalogs["minimal.catalog.json"]
            .Replace(
                "\"types\": []",
                "\"types\": [{\"name\":\"A\",\"entry\":\"enum\",\"underlying\":\"int32\",\"members\":[{\"name\":\"a\",\"value\":1e2}]}]",
                StringComparison.Ordinal
            );

        var findings = Checker.Check(text);

        await Assert.That(findings.Single().Path).IsEqualTo("/types/0/members/0/value");
        await Assert.That(findings.Single().Message).Contains("not an integer in canonical text");
    }

    [Test]
    public async Task AFindingPrintsItsPathItsCodeAndItsMessage()
    {
        var finding = new Finding("invalid-position", "/types/0", "text");

        await Assert.That(finding.ToString()).IsEqualTo("/types/0: invalid-position: text");
    }

    private static string WithEnum(string underlying, string flags, string members) =>
        $$"""{"format":"1.0","info":{"title":"x","version":"1.0"},"types":[{"name":"E","entry":"enum","underlying":"{{underlying}}"{{flags}},"members":[{{members}}]}],"services":[]}""";

    [Test]
    public async Task AnApiVersionMovesWithoutTheFormatMoving()
    {
        var rich = Rich();
        var original = (string)rich["info"]!["version"]!;
        rich["info"]!["version"] = "9.14";
        var moved = Checker.Check(rich.ToJsonString());
        rich["format"] = "1.1";
        var formatMoved = Checker.Check(rich.ToJsonString());

        await Assert.That(original).IsEqualTo("3.2");
        await Assert.That((string)Rich()["format"]!).IsEqualTo("1.0");
        await Assert.That(Joined(moved)).IsEqualTo(string.Empty);
        await Assert.That(formatMoved.Single().Code).IsEqualTo("unsupported-format");
    }

    [Test]
    public async Task ARecursiveGenericThroughTheListOfItsParameterIsRefusedAndTheCheckEnds()
    {
        var findings = Run(Refusal("non-regular-generic.self-with-changed-arguments"));

        await Assert.That(findings.Count).IsEqualTo(1);
        await Assert.That(findings[0].Code).IsEqualTo("non-regular-generic");
    }

    [Test]
    public async Task AGenericWhoseClosureGrowsWithoutEndStopsAtTheBoundAndIsRefused()
    {
        var findings = Run(Refusal("generic-instantiation-limit"));

        await Assert
            .That(findings.Count)
            .IsEqualTo(Refusal("generic-instantiation-limit")["expect"]!.AsArray().Count);
        await Assert.That(findings.All(f => f.Code == "generic-instantiation-limit")).IsTrue();
        await Assert.That(findings.Any(f => f.Path == "/types/3/members/2/type")).IsTrue();
    }

    [Test]
    public async Task ATreeWhoseChildrenAreAGenericPageHasAFiniteValue()
    {
        var rich = Rich();
        var tree = Type(rich, "Tree")["members"]!.AsArray().Select(m => (string)m!["type"]!);

        await Assert.That(string.Join(",", tree)).IsEqualTo("Page<Tree>,string");
        await Assert.That(Joined(Checker.Check(rich.ToJsonString()))).IsEqualTo(string.Empty);
        await Assert
            .That(Run(Refusal("uninhabitable-type.required-through-a-generic")).Single().Path)
            .IsEqualTo("/types/13");
    }

    [Test]
    public async Task EveryTypeNamedAsAParentInTheFixturesIsAbstract()
    {
        foreach (var (name, text) in Repository.Catalogs)
        {
            var types = JsonNode.Parse(text)!["types"]!
                .AsArray()
                .Select(t => t!.AsObject())
                .ToList();
            var parents = types
                .Select(t => (string?)t["parent"])
                .OfType<string>()
                .Select(p => p.Split('<')[0])
                .Distinct();

            foreach (var parent in parents)
            {
                var entry = types.Single(t => (string)t["name"]! == parent);
                await Assert
                    .That((string)entry["entry"]! == "union" || entry["abstract"] is not null)
                    .IsTrue();
            }

            await Assert.That(name).IsNotNull();
        }
    }

    [Test]
    public async Task AUnionThatIsTheBaseOfItsCasesCarriesTheMembersEveryCaseStartsWith()
    {
        var rich = Rich();
        var union = Type(rich, "Event");
        var started = Type(rich, "Started");

        await Assert
            .That(
                string.Join(
                    ",",
                    union["members"]!
                        .AsArray()
                        .Select(m => $"{(string)m!["name"]!}={(int)m["position"]!}")
                )
            )
            .IsEqualTo("source=0,at=1");
        await Assert.That((string)started["parent"]!).IsEqualTo("Event");
        await Assert.That((int)started["members"]![0]!["position"]!).IsEqualTo(2);
        await Assert
            .That(rich["types"]!.AsArray().Count(t => (string)t!["name"]! == "Event"))
            .IsEqualTo(1);
    }

    [Test]
    public async Task IntegersAbove2Pow53AreReadLosslessly()
    {
        var apart = Checker.Check(
            WithEnum(
                "uint64",
                "",
                """{"name":"a","value":9007199254740992},{"name":"b","value":9007199254740993},{"name":"c","value":18446744073709551615}"""
            )
        );
        var same = Checker.Check(
            WithEnum(
                "uint64",
                "",
                """{"name":"a","value":9007199254740993},{"name":"b","value":9007199254740993}"""
            )
        );
        var over = Checker.Check(
            WithEnum(
                "uint64",
                ",\"flags\":true",
                """{"name":"a","value":9223372036854775808},{"name":"b","value":18446744073709551616}"""
            )
        );

        await Assert.That(Joined(apart)).IsEqualTo(string.Empty);
        await Assert.That(same.Single().Code).IsEqualTo("duplicate-enum-value");
        await Assert.That(over.Single().Code).IsEqualTo("enum-value-range");
        await Assert.That(over.Single().Message).Contains("18446744073709551616");
    }

    [Test]
    public async Task AGenerationNameIsCheckedAcrossTypesAndClients()
    {
        var codes = Run(Refusal("generated-name-collision.hub-client-across-services"))
            .Select(f => f.Code);

        await Assert.That(string.Join(",", codes)).IsEqualTo("generated-name-collision");
        await Assert.That(TypeRules.CoreTypeNames.Contains("List")).IsTrue();
        await Assert.That(TypeRules.CoreTypeNames.Count).IsEqualTo(73);
    }

    private static string Catalog(IEnumerable<string> types) =>
        $$"""{"format":"1.0","info":{"title":"x","version":"1.0"},"types":[{{string.Join(",", types)}}],"services":[]}""";

    private static string Obj(string name, params (string Name, string Type)[] members) =>
        $$"""{"name":"{{name}}","entry":"object","members":[{{string.Join(",", members.Select((m, i) => $$"""{"name":"{{m.Name}}","type":"{{m.Type}}","position":{{i}}}"""))}}]}""";

    private static string Template(
        string name,
        string parameters,
        params (string Name, string Type)[] members
    ) =>
        Obj(name, members)
            .Replace(
                "\"entry\":\"object\"",
                $"\"entry\":\"object\",\"parameters\":[{parameters}]",
                StringComparison.Ordinal
            );

    [Test]
    public async Task AnUninhabitableTypeIsFoundBeyondTheOldNodeCapOfAnEightHundredTypeCatalog()
    {
        var types = new List<string>
        {
            Template("Page", "\"T\"", ("items", "list<T>")),
            Template("Pair", "\"A\",\"B\"", ("first", "A"), ("second", "B")),
            Template("Box", "\"T\"", ("value", "T")),
            Obj("Zbad", ("b", "Box<Zbad>")),
        };
        for (var i = 0; i < 800; i++)
        {
            var name = $"Ty{i}";
            types.Add(
                Obj(
                    name,
                    ("m0", $"Page<Pair<int32,{name}>>"),
                    ("m1", $"Page<{name}>"),
                    ("m2", $"Page<list<{name}>>"),
                    ("m3", $"Pair<list<{name}>,string>"),
                    ("m4", $"Page<nullable<{name}>>")
                )
            );
        }

        var findings = Checker.Check(Catalog(types));

        await Assert.That(findings.Count).IsEqualTo(1);
        await Assert.That(findings[0].Code).IsEqualTo("uninhabitable-type");
        await Assert.That(findings[0].Path).IsEqualTo("/types/3");
    }

    [Test]
    public async Task AnUninhabitableTypeIsFoundAmongFourThousandTwoHundredPlainTypes()
    {
        var types = new List<string> { Obj("Bad", ("b", "Bad")) };
        types.AddRange(Enumerable.Range(0, 4200).Select(i => Obj($"Ty{i}", ("a", "int32"))));

        var findings = Checker.Check(Catalog(types));

        await Assert.That(findings.Count).IsEqualTo(1);
        await Assert.That(findings[0].Code).IsEqualTo("uninhabitable-type");
    }

    [Test]
    public async Task EveryTypeNameOfTheSlotTableColumnsOfCSharpAndDartIsReserved()
    {
        var names = SlotKinds
            .SelectMany(k => Languages.Select(l => (string)k!["languages"]![l]!["type"]!))
            .SelectMany(type =>
                System
                    .Text.RegularExpressions.Regex.Matches(type, "[A-Z][A-Za-z0-9]+")
                    .Select(m => m.Value)
            )
            .Distinct()
            .Order(StringComparer.Ordinal)
            .ToList();

        await Assert.That(names.Count).IsGreaterThan(20);
        await Assert
            .That(Joined(names.Where(n => !TypeRules.CoreTypeNames.Contains(n))))
            .IsEqualTo(string.Empty);
    }

    [Test]
    public async Task TheReservedMemberNamesCoverTheObjectMembersOfCSharpAndDart()
    {
        var required = new[]
        {
            "equals",
            "getHashCode",
            "toString",
            "getType",
            "memberwiseClone",
            "finalize",
            "equalityContract",
            "deconstruct",
            "printMembers",
            "hashCode",
            "runtimeType",
            "noSuchMethod",
        };

        await Assert
            .That(Joined(required.Where(n => !TypeRules.ReservedMemberNames.Contains(n))))
            .IsEqualTo(string.Empty);
        await Assert
            .That(
                Joined(DartEnumMembers.Where(n => !TypeRules.ReservedEnumMemberNames.Contains(n)))
            )
            .IsEqualTo(string.Empty);
    }

    private static readonly HashSet<string> RouteCodes =
    [
        "reserved-pattern",
        "duplicate-path",
        "path-case-collision",
    ];

    /// <summary>Prefixes every route of a catalog with one path parameter: every comparison between two routes must hold as before.</summary>
    private static JsonObject WithTenantPrefix(JsonObject catalog)
    {
        foreach (var service in catalog["services"]!.AsArray().Select(x => x!.AsObject()))
        {
            var pattern = (string?)service["pattern"];
            service["pattern"] = pattern is null ? "{tenant}" : "{tenant}/" + pattern;
            var operations = service["operations"]!
                .AsArray()
                .Concat(service["hubs"]!.AsArray().SelectMany(h => h!["operations"]!.AsArray()));
            foreach (var operation in operations)
            {
                operation!["parameters"]!
                    .AsArray()
                    .Insert(0, new JsonObject { ["name"] = "tenant", ["type"] = "uuid" });
            }
        }

        return catalog;
    }

    public static IEnumerable<string> RouteRefusalIds() =>
        Refusals["cases"]!
            .AsArray()
            .Where(c =>
                c!["catalog"] is not null
                && c["expect"]!.AsArray().Any(e => RouteCodes.Contains((string)e!["code"]!))
            )
            .Select(c => (string)c!["id"]!);

    [Test]
    [MethodDataSource(nameof(RouteRefusalIds))]
    public async Task EveryRouteComparisonRunsThroughOneNormaliserSoAParameterSegmentChangesNothing(
        string id
    )
    {
        var refusal = Refusal(id);
        var original = Run(refusal)
            .Select(f => f.Code)
            .Where(RouteCodes.Contains)
            .Distinct()
            .Order(StringComparer.Ordinal);
        var prefixed = WithTenantPrefix((JsonObject)refusal["catalog"]!.DeepClone());

        var changed = Checker
            .Check(prefixed.ToJsonString())
            .Select(f => f.Code)
            .Where(RouteCodes.Contains)
            .Distinct()
            .Order(StringComparer.Ordinal);

        await Assert.That(Joined(changed)).IsEqualTo(Joined(original));
    }

    [Test]
    [Arguments("a/{id}", "a/{}", "a/{}")]
    [Arguments("{x}/{y}/Z", "{}/{}/Z", "{}/{}/z")]
    public async Task ARouteIsNormalisedByReplacingEveryParameterName(
        string route,
        string expected,
        string folded
    )
    {
        await Assert.That(RouteKey.Normalize(route)).IsEqualTo(expected);
        await Assert.That(RouteKey.Fold(route)).IsEqualTo(folded);
    }

    private static string BranchingChain(int depth) =>
        Catalog(
            Enumerable
                .Range(0, depth + 1)
                .Select(i =>
                    i == depth
                        ? Template($"Tw{i:00}", "\"X\"", ("v", "X"))
                        : Template(
                            $"Tw{i:00}",
                            "\"X\"",
                            ("a", $"Tw{i + 1:00}<list<X>>"),
                            ("b", $"Tw{i + 1:00}<map<X>>")
                        )
                )
        );

    [Test]
    [Arguments(20)]
    [Arguments(30)]
    public async Task ABranchingTemplateChainIsRefusedWithBoundedWorkAndMemory(int depth)
    {
        var findings = new List<Finding>();
        var rules = new TypeRules(
            CatalogModel.Read(JsonNode.Parse(BranchingChain(depth))!.AsObject()),
            findings
        );
        var before = GC.GetAllocatedBytesForCurrentThread();

        rules.Run();

        await Assert.That(rules.WorkUnits).IsLessThanOrEqualTo(TypeRules.MAX_WORK);
        await Assert.That(findings.Any(f => f.Code == "generic-instantiation-limit")).IsTrue();
        await Assert.That(GC.GetAllocatedBytesForCurrentThread() - before).IsLessThan(500_000_000);
    }

    [Test]
    public async Task TheWorkBudgetOfOneCatalogEndsTheFiniteValueCheckWithOneFindingAtTheRoot()
    {
        var types = new List<string>
        {
            Template("Page", "\"T\"", ("items", "list<T>")),
            Template("Box", "\"T\"", ("value", "T")),
        };
        types.AddRange(
            Enumerable
                .Range(0, 300)
                .Select(i =>
                    Obj($"Ty{i}", ("m0", $"Box<Page<Ty{i}>>"), ("m1", $"Box<Ty{(i + 1) % 300}>"))
                )
        );
        var findings = new List<Finding>();
        var rules = new TypeRules(
            CatalogModel.Read(JsonNode.Parse(Catalog(types))!.AsObject()),
            findings,
            maxWork: 50
        );

        rules.Run();

        await Assert.That(rules.WorkUnits).IsEqualTo(50);
        await Assert
            .That(findings.Count(f => f.Code == "generic-instantiation-limit"))
            .IsEqualTo(1);
        await Assert
            .That(findings.Single(f => f.Code == "generic-instantiation-limit").Message)
            .Contains("visited 50 closed uses");
    }

    [Test]
    public async Task TheSpecDefinesPascalAndListsTheKeywordsOfBothLanguages()
    {
        var spec = Repository.SpecText;

        await Assert.That(spec).Contains("`Pascal(s)` splits `s` at each `-`");
        foreach (
            var word in TypeRules
                .DartReservedWords.Concat(TypeRules.CSharpKeywords)
                .Concat(TypeRules.DartBuiltInTypeNames)
        )
        {
            await Assert.That(spec.Contains($"`{word}`", StringComparison.Ordinal)).IsTrue();
        }
    }

    [Test]
    public async Task EveryCaseIdOfTheFixturesIsItsCaseTypeWithTheFirstLetterLowered()
    {
        foreach (var (_, text) in Repository.Catalogs)
        {
            var unions = JsonNode.Parse(text)!["types"]!
                .AsArray()
                .Where(t => (string)t!["entry"]! == "union");
            foreach (var c in unions.SelectMany(u => u!["cases"]!.AsArray()))
            {
                var type = (string)c!["type"]!;
                await Assert
                    .That((string)c["id"]!)
                    .IsEqualTo(char.ToLowerInvariant(type[0]) + type[1..]);
            }
        }

        var output = Type(Rich(), "SurveyOutput")["cases"]!
            .AsArray()
            .Select(c => $"{(string)c!["id"]!}={(int)c["tag"]!}");
        await Assert.That(string.Join(",", output)).IsEqualTo("survey=0,surveyDeleted=1");
    }

    private static IEnumerable<string> Frames(JsonNode? service) =>
        service!["operations"]!
            .AsArray()
            .Concat(service["hubs"]!.AsArray().SelectMany(h => h!["operations"]!.AsArray()))
            .SelectMany(o =>
                new[] { (string?)o!["request"], (string?)o["response"] }
                    .Where(e => e is not null)
                    .Select(e => e!)
            );

    private static bool Uses(IEnumerable<string> expressions, string kind) =>
        expressions.Any(e =>
            TypeExpressions.TryParse(e, out _) is { } parsed && Contains(parsed, kind)
        );

    private static bool Contains(TypeExpr expression, string kind) =>
        expression switch
        {
            KindExpr k => k.Kind == kind,
            ListExpr l => Contains(l.Item, kind),
            MapExpr m => (kind == "uuid" && m.UuidKeys) || Contains(m.Value, kind),
            NullableExpr n => Contains(n.Inner, kind),
            NamedExpr named => named.Args.Any(a => Contains(a, kind)),
            _ => false,
        };
}
