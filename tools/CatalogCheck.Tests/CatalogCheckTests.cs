// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.ExceptionServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using OpenTransport.Validation;

namespace CatalogCheck.Tests;

internal sealed partial class CatalogCheckTests
{
    private static readonly TimeSpan ToolTimeout = TimeSpan.FromSeconds(60);

    private static readonly string Root =
        CatalogFiles.FindRoot(AppContext.BaseDirectory)
        ?? throw new InvalidOperationException("no spec/catalog.md above the test binary");

    private static readonly CatalogFiles Repository = CatalogFiles.Load(Root);

    private static readonly CatalogChecker Checker = new(Repository.SchemaText);

    private static readonly JsonObject Refusals = JsonNode.Parse(Repository.RefusalsText)!.AsObject();

    private static readonly JsonArray SlotKinds = JsonNode.Parse(
        File.ReadAllText(Path.Combine(Root, "spec", "slots.json"))
    )!["kinds"]!.AsArray();

    private static readonly string[] Languages = ["csharp", "dart"];

    private static readonly string[] DartEnumMembers = ["values", "index", "name", "hashCode", "toString"];

    private static string Joined(IEnumerable<object> lines) => string.Join("\n", lines);

    public static IEnumerable<string> RefusalIds() => Refusals["cases"]!.AsArray().Select(c => (string)c!["id"]!);

    public static IEnumerable<string> FixtureNames() => Repository.Catalogs.Keys;

    public static IEnumerable<string> DiagnosticIds() =>
        JsonNode.Parse(Repository.DiagnosticsText)!["cases"]!.AsArray().Select(c => (string)c!["id"]!);

    private static JsonObject Refusal(string id) =>
        Refusals["cases"]!.AsArray().Select(c => c!.AsObject()).Single(c => (string)c["id"]! == id);

    private static IReadOnlyList<Finding> Run(JsonObject refusal) =>
        Checker.Check(refusal["catalog"] is { } catalog ? catalog.ToJsonString() : (string)refusal["catalogText"]!);

    private static CatalogFiles With(Func<CatalogFiles, CatalogFiles> change) => change(Repository);

    private static JsonObject Rich() => JsonNode.Parse(Repository.Catalogs["rich.catalog.json"])!.AsObject();

    private static JsonObject Type(JsonObject catalog, string name) =>
        catalog["types"]!.AsArray().Select(t => t!.AsObject()).Single(t => (string)t["name"]! == name);

    [GeneratedRegex("[A-Z][A-Za-z0-9]+")]
    private static partial Regex SlotTypeName();

    [GeneratedRegex("`([A-Za-z0-9]+)`")]
    private static partial Regex ListedName();

    [Test]
    public async Task TheRichCatalogHoldsAUuidInEveryPositionOfTheStrongTypeRule()
    {
        // OT-WIRE-407: a generator test finds a string uuid in a list, a nullable, a map key or value, a closed
        // generic argument or a union case only when the catalog it generates from holds one there.
        var rich = Rich();
        var types = rich["types"]!.AsArray().Select(t => t!.AsObject()).ToList();
        var memberTypes = types
            .Where(t => (string)t["entry"]! == "object")
            .SelectMany(t => t["members"]!.AsArray().Select(m => (string)m!["type"]!))
            .ToList();
        var unionCaseTypes = types
            .Where(t => (string)t["entry"]! == "union")
            .SelectMany(t => t["cases"]!.AsArray().Select(c => (string)c!["type"]!))
            .ToHashSet(StringComparer.Ordinal);
        var unionCaseHoldsAUuid = types
            .Where(t => unionCaseTypes.Contains((string)t["name"]!))
            .SelectMany(t => t["members"]!.AsArray().Select(m => (string)m!["type"]!))
            .Any(type => type.Contains("uuid", StringComparison.Ordinal));
        var closedUses = rich["closedUses"]!.AsArray().Select(u => (string)u!).ToList();
        var missing = new List<string>();
        void Require(string position, bool held)
        {
            if (!held)
            {
                missing.Add(position);
            }
        }

        Require("a member", memberTypes.Contains("uuid"));
        Require("a list item", memberTypes.Contains("list<uuid>"));
        Require("a nullable", memberTypes.Contains("nullable<uuid>"));
        Require("a nullable list item", memberTypes.Contains("list<nullable<uuid>>"));
        Require("a map key", memberTypes.Any(t => t.StartsWith("map<uuid,", StringComparison.Ordinal)));
        Require("a map value", memberTypes.Contains("map<uuid,uuid>"));
        Require("a closed generic argument", closedUses.Any(u => u.Contains("uuid", StringComparison.Ordinal)));
        Require("a union case", unionCaseHoldsAUuid);

        await Assert.That(Joined(missing)).IsEqualTo(string.Empty);
    }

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
    public async Task TheFixturesAreTheMinimalTheRichTheObjectVectorsTheClientDefaultsTheAnonymousOperationsTheDuplexHubAndTheSessionOnlyHubCatalog() =>
        await Assert
            .That(string.Join(",", Repository.Catalogs.Keys))
            .IsEqualTo(
                "anonymous-hub.catalog.json,anonymous.catalog.json,client-defaults.catalog.json,closed-uses-at-the-limit.catalog.json,dart-escapes.catalog.json,duplex-hub.catalog.json,files.catalog.json,finite-unions.catalog.json,generated-names.catalog.json,integer-limits.catalog.json,joiners.catalog.json,minimal.catalog.json,namespaces.catalog.json,objects.catalog.json,parent-chain-at-the-limit.catalog.json,pattern-limits.catalog.json,rich.catalog.json,session-only-hub.catalog.json,type-nesting-at-the-limit.catalog.json"
            );

    private static JsonObject SessionOnlyHub() =>
        JsonNode.Parse(Repository.Catalogs["session-only-hub.catalog.json"])!.AsObject();

    private static string Transports(JsonNode operation) =>
        string.Join(",", operation["transports"]!.AsArray().Select(t => (string)t!));

    [Test]
    public async Task TheSessionOnlyHubFixtureHoldsAUnaryAServerStreamAndAClientStreamOfAHubOnTheSessionPairAlone()
    {
        var service = SessionOnlyHub()["services"]![0]!;
        var hub = service["hubs"]![0]!;
        var sessionOnly = hub["operations"]!
            .AsArray()
            .Where(o => Transports(o!) == "websocket,webtransport")
            .Select(o => (string)o!["shape"]!)
            .Order(StringComparer.Ordinal);

        await Assert.That(string.Join(",", sessionOnly)).IsEqualTo("client-stream,duplex,server-stream,unary,unary");
        await Assert
            .That(
                hub["operations"]!
                    .AsArray()
                    .Any(o => (string)o!["shape"]! == "unary" && Transports(o) == "rest,websocket,webtransport")
            )
            .IsTrue();
        await Assert
            .That(
                service["operations"]!.AsArray().All(o => Transports(o!).StartsWith("rest", StringComparison.Ordinal))
            )
            .IsTrue();
    }

    [Test]
    [Arguments(0, "Health")]
    [Arguments(1, "Status")]
    public async Task AnOperationOutsideAHubWithoutRestIsStillRefusedWhereAHubOperationIsAccepted(
        int index,
        string name
    )
    {
        var catalog = SessionOnlyHub();
        var operation = catalog["services"]![0]!["operations"]![index]!;
        operation["transports"] = new JsonArray("websocket", "webtransport");
        operation.AsObject().Remove("method");

        var findings = Checker.Check(catalog.ToJsonString());

        await Assert.That((string)operation["name"]!).IsEqualTo(name);
        await Assert.That(Pairs(findings)).IsEqualTo($"invalid-transports@/services/0/operations/{index}/transports");
    }

    [Test]
    public async Task AHubOperationThatListsRestWithoutTheSessionPairIsRefusedForEveryClientShape()
    {
        var catalog = SessionOnlyHub();
        var operations = catalog["services"]![0]!["hubs"]![0]!["operations"]!.AsArray();
        var expected = new List<string>();
        for (var i = 0; i < operations.Count; i++)
        {
            if ((string)operations[i]!["shape"]! != "duplex")
            {
                operations[i]!["transports"] = new JsonArray("rest");
                operations[i]!["method"] = operations[i]!["request"] is null ? "GET" : "POST";
                expected.Add($"invalid-transports@/services/0/hubs/0/operations/{i}/transports");
            }
        }

        var findings = Checker.Check(catalog.ToJsonString());

        await Assert.That(Pairs(findings)).IsEqualTo(string.Join("\n", expected));
    }

    [Test]
    public async Task AHubDuplexOperationThatListsRestIsStillRefused()
    {
        var catalog = SessionOnlyHub();
        var watch = catalog["services"]![0]!["hubs"]![0]!["operations"]!
            .AsArray()
            .Single(o => (string)o!["shape"]! == "duplex")!;
        watch["transports"] = new JsonArray("rest", "websocket", "webtransport");
        watch["method"] = "GET";

        var findings = Checker.Check(catalog.ToJsonString());

        await Assert.That(findings.Single().Code).IsEqualTo("invalid-transports");
    }

    private static JsonObject Anonymous() => JsonNode.Parse(Repository.Catalogs["anonymous.catalog.json"])!.AsObject();

    private static JsonObject ServiceOf(JsonObject catalog, string id) =>
        catalog["services"]!.AsArray().Select(s => s!.AsObject()).Single(s => (string)s["id"]! == id);

    private static JsonObject HubOf(JsonObject service, string id) =>
        service["hubs"]!.AsArray().Select(h => h!.AsObject()).Single(h => (string)h["id"]! == id);

    private static string Pairs(IEnumerable<Finding> findings) =>
        string.Join("\n", findings.Select(f => f.Code + "@" + f.Path));

    [Test]
    public async Task TheAnonymousFixtureMarksEveryCallableShapeAndNoPush()
    {
        var catalog = Anonymous();
        var marked = catalog["services"]!
            .AsArray()
            .SelectMany(s =>
                s!["operations"]!.AsArray().Concat(s["hubs"]!.AsArray().SelectMany(h => h!["operations"]!.AsArray()))
            )
            .Where(o =>
                o!["security"] is JsonObject sec && sec.TryGetPropertyValue("roles", out var roles) && roles is null
            )
            .Select(o => (string)o!["shape"]!)
            .Order(StringComparer.Ordinal)
            .ToList();

        await Assert
            .That(string.Join(",", marked))
            .IsEqualTo("client-stream,duplex,server-stream,unary,unary,unary,unary");
        var members = ServiceOf(catalog, "members");
        var directAnonymous = members["operations"]!
            .AsArray()
            .Where(o =>
                o!["security"] is JsonObject sec && sec.TryGetPropertyValue("roles", out var roles) && roles is null
            )
            .Select(o => (string)o!["name"]!)
            .ToList();
        await Assert.That(string.Join(",", directAnonymous)).IsEqualTo("Health");
        var accountRoles = HubOf(members, "account")["operations"]!
            .AsArray()
            .Where(o => o!["security"]?["roles"] is JsonArray)
            .Select(o =>
                $"{(string)o!["name"]!}:{string.Join(",", o["security"]!["roles"]!.AsArray().Select(r => (string)r!))}"
            )
            .ToList();
        await Assert.That(string.Join("|", accountRoles)).IsEqualTo("Settings:Admin,User");
    }

    [Test]
    public async Task AnAnonymousOperationOverridesInheritedHubAndServiceRoles()
    {
        var inheritService = Anonymous();
        HubOf(ServiceOf(inheritService, "members"), "welcome").Remove("security");
        await Assert.That(Pairs(Checker.Check(inheritService.ToJsonString()))).IsEqualTo(string.Empty);

        var hubRoles = Anonymous();
        HubOf(ServiceOf(hubRoles, "members"), "welcome")["security"] = new JsonObject
        {
            ["roles"] = new JsonArray("Admin"),
        };
        await Assert.That(Pairs(Checker.Check(hubRoles.ToJsonString()))).IsEqualTo(string.Empty);

        var serviceRoles = Anonymous();
        ServiceOf(serviceRoles, "public")["security"] = new JsonObject { ["roles"] = new JsonArray("User") };
        await Assert.That(Pairs(Checker.Check(serviceRoles.ToJsonString()))).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task APushMarkedAnonymousInAGatedHubIsRefusedOnlyAsAnonymousOnPush()
    {
        var catalog = Anonymous();
        var lobby = HubOf(ServiceOf(catalog, "public"), "lobby");
        lobby["security"] = new JsonObject { ["roles"] = new JsonArray("User") };
        lobby["operations"]!.AsArray()[1]!["security"] = new JsonObject { ["roles"] = null };

        var findings = Checker.Check(catalog.ToJsonString());

        await Assert
            .That(Pairs(findings))
            .IsEqualTo("anonymous-on-push@/services/1/hubs/0/operations/1/security/roles");
    }

    [Test]
    public async Task RolesNullOnAServiceOrAHubOfFormat10IsRefusedAsASchemaFault()
    {
        var onService = Anonymous();
        ServiceOf(onService, "public")["security"] = new JsonObject { ["roles"] = null };
        await Assert
            .That(Pairs(Checker.Check(onService.ToJsonString())))
            .IsEqualTo("schema@/services/1/security/roles");

        var onHub = Anonymous();
        HubOf(ServiceOf(onHub, "public"), "lobby")["security"] = new JsonObject { ["roles"] = null };
        await Assert
            .That(Pairs(Checker.Check(onHub.ToJsonString())))
            .IsEqualTo("schema@/services/1/hubs/0/security/roles");
    }

    [Test]
    public async Task RolesNullOnAHubAndAServiceOfFormat11IsAccepted()
    {
        var catalog = JsonNode.Parse(Repository.Catalogs["anonymous-hub.catalog.json"])!.AsObject();
        var lobby = HubOf(ServiceOf(catalog, "front"), "lobby");
        await Assert.That(lobby["security"]!.AsObject().ContainsKey("roles")).IsTrue();
        await Assert.That(lobby["security"]!["roles"]).IsNull();
        await Assert.That(Pairs(Checker.Check(catalog.ToJsonString()))).IsEqualTo(string.Empty);

        ServiceOf(catalog, "kiosk")["security"] = new JsonObject { ["roles"] = null };
        await Assert.That(Pairs(Checker.Check(catalog.ToJsonString()))).IsEqualTo(string.Empty);
    }

    [Test]
    [Arguments("security-malformed.operation-roles-with-null", "schema@/services/0/operations/0/security/roles/0")]
    [Arguments("security-malformed.operation-roles-object", "schema@/services/0/operations/0/security/roles")]
    [Arguments("invalid-name.operation-role", "invalid-name@/services/0/operations/0/security/roles/0")]
    public async Task OperationRolesRefusalCasesMatchExpectedFindings(string id, string expected)
    {
        var ids = RefusalIds().ToHashSet(StringComparer.Ordinal);
        await Assert.That(ids.Contains(id)).IsTrue();
        await Assert.That(Pairs(Run(Refusal(id)))).IsEqualTo(expected);
    }

    [Test]
    public async Task TheValidatorReportsTheAnonymousFindingsOfTheCatalogChecker()
    {
        var catalog = Anonymous();
        var lobby = HubOf(ServiceOf(catalog, "public"), "lobby");
        lobby["operations"]!.AsArray()[1]!["security"] = new JsonObject { ["roles"] = null };
        var text = catalog.ToJsonString();

        var viaValidator = new SpecValidator(new ValidationOptions { IncludeLineColumn = false }).Validate(text);

        await Assert.That(Pairs(viaValidator.Findings)).IsEqualTo(Pairs(Checker.Check(text))).And.IsNotEmpty();
    }

    [Test]
    public async Task TheDuplexHubFixtureHasOneServiceOneHubAndOneDuplexOperationForTheUserRole()
    {
        var catalog = JsonNode.Parse(Repository.Catalogs["duplex-hub.catalog.json"])!.AsObject();
        var services = catalog["services"]!.AsArray();
        var service = services.Single()!.AsObject();
        var hub = service["hubs"]!.AsArray().Single()!.AsObject();
        var operation = hub["operations"]!.AsArray().Single()!.AsObject();

        await Assert.That((string)service["pattern"]!).IsEqualTo("v1");
        await Assert.That((string)hub["pattern"]!).IsEqualTo("connectors");
        await Assert.That(service["operations"]!.AsArray().Count).IsEqualTo(0);
        await Assert.That(hub["record"]).IsNull();
        await Assert.That((string)operation["shape"]!).IsEqualTo("duplex");
        await Assert
            .That(string.Join(",", operation["transports"]!.AsArray().Select(t => (string)t!)))
            .IsEqualTo("websocket,webtransport");
        await Assert
            .That(string.Join(",", hub["security"]!["roles"]!.AsArray().Select(r => (string)r!)))
            .IsEqualTo("User");
        await Assert.That((string)operation["request"]!).IsEqualTo((string)operation["response"]!);
    }

    [Test]
    public async Task TheDuplexHubFixtureStatesInItsServiceThatItStandsInForAProducersCatalog()
    {
        var catalog = JsonNode.Parse(Repository.Catalogs["duplex-hub.catalog.json"])!.AsObject();

        var description = (string)catalog["services"]![0]!["description"]!;

        await Assert.That(description).Contains("Stands in for a catalog that a producer emits");
    }

    [Test]
    public async Task TheDuplexHubFixtureModelsTheAuthorizeUrlMemberAsAUri()
    {
        var catalog = JsonNode.Parse(Repository.Catalogs["duplex-hub.catalog.json"])!.AsObject();
        var authorize = catalog["types"]!.AsArray().Single(t => (string)t!["name"]! == "AccountAuthorize")!;
        var member = authorize["members"]!.AsArray().Single(m => (string)m!["name"]! == "authorizeUrl")!;

        await Assert.That((string)member["type"]!).IsEqualTo("uri");
    }

    [Test]
    public async Task TheServicesOfTheDuplexHubFixtureAloneNameTheTypesTheyLack()
    {
        var catalog = JsonNode.Parse(Repository.Catalogs["duplex-hub.catalog.json"])!.AsObject();
        catalog["types"] = new JsonArray();

        var findings = Checker.Check(catalog.ToJsonString());

        await Assert
            .That(Joined(findings.Select(f => $"{f.Path} {f.Code}")))
            .IsEqualTo(
                "/services/0/hubs/0/operations/0/request unknown-type\n/services/0/hubs/0/operations/0/response unknown-type"
            );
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

        await Assert.That(codes.Count).IsEqualTo(97);
        await Assert.That(Joined(codes.Except(covered).Order(StringComparer.Ordinal))).IsEqualTo(string.Empty);
        await Assert.That(rules.Count).IsEqualTo(48);
    }

    [Test]
    [MethodDataSource(nameof(DiagnosticIds))]
    public async Task AGeneratorDiagnosticIsTheSameFaultAsTheCatalogCode(string id)
    {
        var diagnostic = JsonElement
            .Parse(Repository.DiagnosticsText)
            .GetProperty("cases"u8)
            .EnumerateArray()
            .Single(c => c.GetProperty("id"u8).GetString() == id);

        var findings = Checker.Check(DiagnosticsAdapter.ToCatalog(diagnostic));

        if (diagnostic.GetProperty("expect"u8).GetString() == "accept")
        {
            await Assert.That(Joined(findings)).IsEqualTo(string.Empty);
        }
        else
        {
            await Assert
                .That(findings.Select(f => f.Code))
                .Contains(diagnostic.GetProperty("diagnostic"u8).GetString()!);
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
        await Assert.That(findings.Any(f => f.Path.StartsWith("/types/0", StringComparison.Ordinal))).IsTrue();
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
            .Contains("#/$defs/member: an object schema with properties must set additionalProperties to false");
    }

    [Test]
    public async Task TheRepositoryCheckCatchesAnOpenObjectInAThenThatIsNoRefinement()
    {
        const string SCHEMA = """
            {"$schema":"https://json-schema.org/draft/2020-12/schema","description":"d","type":"object",
             "additionalProperties":false,"properties":{"a":{"description":"d","$ref":"#/$defs/open"}},
             "$defs":{"open":{"description":"d","if":{"type":"object"},
               "then":{"properties":{"b":{"description":"d","type":"string"}}}}}}
            """;

        var problems = CatalogSchema.Lint(SCHEMA);

        await Assert
            .That(Joined(problems))
            .IsEqualTo("#/$defs/open/then: an object schema with properties must set additionalProperties to false");
    }

    [Test]
    [Arguments("types")]
    [Arguments("services")]
    public async Task TheRepositoryCheckCatchesAMergedCatalogInAnotherOrder(string collection)
    {
        const string ID = "merge.ordered-by-namespace-then-name";
        var pairs = JsonNode.Parse(Repository.PairsText)!;
        var merged = pairs["cases"]!.AsArray().Single(c => (string?)c!["id"] == ID)!["merged"]!;
        var items = merged[collection]!.AsArray();
        var last = items[^1]!;
        items.RemoveAt(items.Count - 1);
        items.Insert(0, last);

        var problems = RepositoryCheck.Run(With(f => f with { PairsText = pairs.ToJsonString() }));

        await Assert.That(Joined(problems)).Contains(ID + " merged catalog is not the merge of the fragments");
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
        await Assert.That(Joined(problems)).Contains("#/$defs/orphan is defined and never referenced");
    }

    [Test]
    public async Task TheRepositoryCheckCatchesAFixtureThatStopsConforming()
    {
        var rich = Rich();
        Type(rich, "Sample")["members"]![0]!["position"] = 9;
        var files = With(f =>
            f with
            {
                Catalogs = new Dictionary<string, string>(f.Catalogs) { ["rich.catalog.json"] = rich.ToJsonString() },
            }
        );

        var problems = RepositoryCheck.Run(files);

        await Assert.That(Joined(problems)).Contains("conformance/catalog/rich.catalog.json: /types/");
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
    public async Task TheRepositoryCheckCatchesARefusedByDesignIndexPastTheCatalogs()
    {
        var pairs = JsonNode.Parse(Repository.PairsText)!.AsObject();
        var pair = pairs["cases"]!.AsArray().Single(c => (string)c!["id"]! == "merge.services-that-are-no-objects")!;
        pair["refusedByDesign"] = new JsonArray(1, 2);

        var problems = RepositoryCheck.Run(With(f => f with { PairsText = pairs.ToJsonString() }));

        await Assert.That(Joined(problems)).Contains("lists catalog 2 as refused and the case has 2 catalogs");
    }

    [Test]
    public async Task TheRepositoryCheckRefusesAnOversizedRefusalsSchemaAsAProblemNotAnException()
    {
        var oversized = "{}" + new string(' ', SuppliedSchema.MAX_BYTES);

        var problems = RepositoryCheck.Run(With(f => f with { RefusalsSchemaText = oversized }));

        await Assert.That(Joined(problems)).Contains("conformance/catalog/refusals.schema.json");
        await Assert.That(Joined(problems)).Contains("bytes and the most is");
    }

    [Test]
    public async Task TheRepositoryCheckRefusesARefusalsDocumentNestedPastTheDepthAsAProblemNotAnException()
    {
        var deep = string.Concat(Enumerable.Repeat("[", 300)) + string.Concat(Enumerable.Repeat("]", 300));

        var problems = RepositoryCheck.Run(With(f => f with { RefusalsText = deep }));

        await Assert.That(Joined(problems)).Contains("conformance/catalog/refusals.json: not JSON");
    }

    [Test]
    public async Task TheRepositoryCheckRefusesARefusalsDocumentThatRepeatsAMemberNameAsAProblem()
    {
        var problems = RepositoryCheck.Run(With(f => f with { RefusalsText = """{"cases":[],"cases":[]}""" }));

        await Assert.That(Joined(problems)).Contains("conformance/catalog/refusals.json: not JSON");
    }

    [Test]
    [Arguments("joiners")]
    [Arguments("derived")]
    [Arguments("pairs")]
    [Arguments("dart")]
    public async Task TheRepositoryCheckRefusesASchemaFileThatIsNoSchemaOfTheRepositoryAsAProblemNeverAnException(
        string which
    )
    {
        // a pattern with an unpaired surrogate escape: the engine throws a reader exception for it, and the check reports it
        const string REFUSED = """{"$schema":"https://json-schema.org/draft/2020-12/schema","pattern":"\udc00"}""";
        var problems = RepositoryCheck.Run(
            With(f =>
                which switch
                {
                    "joiners" => f with { JoinersSchemaText = REFUSED },
                    "derived" => f with { DerivedNamesSchemaText = REFUSED },
                    "dart" => f with { DartIdentifiersSchemaText = REFUSED },
                    _ => f with { PairsSchemaText = REFUSED },
                }
            )
        );

        await Assert.That(Joined(problems)).Contains("schema.json: the schema text does not compile");
    }

    [Test]
    public async Task TheRepositoryCheckRefusesASchemaTextNestedPastTheReaderAsAProblemNotAnException()
    {
        var deep = string.Concat(Enumerable.Repeat("{\"not\":", 99)) + "{}" + new string('}', 99);

        var problems = RepositoryCheck.Run(With(f => f with { SchemaText = deep }));

        await Assert.That(Joined(problems)).Contains("spec/catalog.schema.json: the schema is not read");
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

        var problems = RepositoryCheck.Run(With(f => f with { RefusalsText = cases.ToJsonString() }));

        await Assert.That(Joined(problems)).Contains("no case expects the code 'record-operation-missing'");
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

        await Assert.That(Joined(problems)).Contains("objects.catalog.json: the type 'Color' differs from the fixture");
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
            .That(JsonNode.Parse(Repository.Catalogs["objects.catalog.json"])!["types"]!.AsArray().Count)
            .IsEqualTo(21);
    }

    [Test]
    public async Task EveryKindOfTheSlotTableAppearsInTheRichCatalog()
    {
        var slots = SlotKinds;
        var rich = Rich();
        var expressions = rich["types"]!
            .AsArray()
            .SelectMany(t => t!["members"]?.AsArray().Select(m => (string?)m!["type"]).OfType<string>() ?? [])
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
        var flagsEntry = rich["types"]!.AsArray().Any(t => (string)t!["entry"]! == "enum" && t["flags"] is not null);
        var plainEnum = rich["types"]!.AsArray().Any(t => (string)t!["entry"]! == "enum" && t["flags"] is null);

        await Assert.That(slots.Count).IsEqualTo(35);
        await Assert.That(leaves.Count).IsEqualTo(27);
        foreach (var leaf in leaves)
        {
            await Assert.That(Uses(expressions, leaf)).IsTrue();
        }

        await Assert.That(expressions.Any(e => e.Contains("list<", StringComparison.Ordinal))).IsTrue();
        await Assert.That(expressions.Any(e => e.Contains("map<uuid,", StringComparison.Ordinal))).IsTrue();
        await Assert
            .That(
                expressions.Any(e =>
                    e.StartsWith("map<", StringComparison.Ordinal)
                    && !e.StartsWith("map<uuid,", StringComparison.Ordinal)
                )
            )
            .IsTrue();
        await Assert.That(expressions.Any(e => e.Contains("nullable<", StringComparison.Ordinal))).IsTrue();
        await Assert.That(expressions.Any(e => e.Contains("Page<", StringComparison.Ordinal))).IsTrue();
        await Assert.That(rich["types"]!.AsArray().Any(t => (string)t!["entry"]! == "union")).IsTrue();
        await Assert
            .That(rich["types"]!.AsArray().Any(t => (string)t!["entry"]! == "object" && t["abstract"] is not null))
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
                s!["operations"]!.AsArray().Concat(s["hubs"]!.AsArray().SelectMany(h => h!["operations"]!.AsArray()))
            )
            .Select(o => o!.AsObject())
            .ToList();
        var shapes = operations.Select(o => (string)o["shape"]!).Distinct().Order(StringComparer.Ordinal);
        var methods = operations
            .Select(o => (string?)o["method"])
            .OfType<string>()
            .Distinct()
            .Order(StringComparer.Ordinal);
        var records = rich["services"]!
            .AsArray()
            .SelectMany(s => s!["hubs"]!.AsArray())
            .Count(h => h!["record"] is not null);

        await Assert.That(string.Join(",", shapes)).IsEqualTo("client-stream,duplex,push,server-stream,unary");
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
    public async Task TheRichCatalogHoldsAUriAsAMemberAndAsAListItem()
    {
        var members = Type(Rich(), "Everything")["members"]!
            .AsArray()
            .ToDictionary(m => (string)m!["name"]!, m => (string)m!["type"]!, StringComparer.Ordinal);

        await Assert.That(members["uriValue"]).IsEqualTo("uri");
        await Assert.That(members["uriList"]).IsEqualTo("list<uri>");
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
        var level = new (string, int?)[] { ("alpha", null), ("aB", null), ("ab", null), ("b", null) };

        var ranked = MemberOrder.Rank([level]);

        await Assert.That(string.Join(" ", ranked.Select(r => r.Index))).IsEqualTo("1 2 0 3");
    }

    [Test]
    [Arguments("int32", "int32")]
    [Arguments("list<int32>", "list<int32>")]
    [Arguments("map<string>", "map<string>")]
    [Arguments("uri", "uri")]
    [Arguments("list<uri>", "list<uri>")]
    [Arguments("nullable<uri>", "nullable<uri>")]
    [Arguments("map<uri>", "map<uri>")]
    [Arguments("map<uuid,uri>", "map<uuid,uri>")]
    [Arguments("Page<uri>", "Page<uri>")]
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
    [Arguments("uri<int32>", "arity-mismatch")]
    [Arguments("map<uri,int32>", "invalid-map-key")]
    [Arguments("money", "banned-kind")]
    [Arguments("TimeSpan", "banned-kind")]
    public async Task AFaultyTypeExpressionIsRefusedWithItsCode(string text, string code)
    {
        var expression = TypeExpressions.TryParse(text, out var fault);

        await Assert.That(expression).IsNull();
        await Assert.That(fault!.Code).IsEqualTo(code);
    }

    [Test]
    public async Task TheTwentySevenLeafKindsAreExactlyTheKindsOfTheSlotTableThatNeedNoDeclaration()
    {
        var slots = SlotKinds;
        var structural = new[] { "enum", "flags", "list", "map", "ref", "generic", "union", "nullable" };
        var leaves = slots
            .Select(k => (string)k!["id"]!)
            .Where(id => !structural.Contains(id))
            .Order(StringComparer.Ordinal);

        await Assert
            .That(string.Join(",", leaves))
            .IsEqualTo(string.Join(",", TypeExpressions.LeafKinds.Order(StringComparer.Ordinal)));
        await Assert.That(TypeExpressions.LeafKinds.Count).IsEqualTo(27);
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
        rich["format"] = "1.2";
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

        await Assert.That(findings.Count).IsEqualTo(Refusal("generic-instantiation-limit")["expect"]!.AsArray().Count);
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
            var types = JsonNode.Parse(text)!["types"]!.AsArray().Select(t => t!.AsObject()).ToList();
            var parents = types
                .Select(t => (string?)t["parent"])
                .OfType<string>()
                .Select(p => p.Split('<')[0])
                .Distinct();

            foreach (var parent in parents)
            {
                var entry = types.Single(t => QualifiedName.Of((string?)t["namespace"], (string)t["name"]!) == parent);
                await Assert.That((string)entry["entry"]! == "union" || entry["abstract"] is not null).IsTrue();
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
                    union["members"]!.AsArray().Select(m => $"{(string)m!["name"]!}={(int)m["position"]!}")
                )
            )
            .IsEqualTo("source=0,at=1");
        await Assert.That((string)started["parent"]!).IsEqualTo("Event");
        await Assert.That((int)started["members"]![0]!["position"]!).IsEqualTo(2);
        await Assert.That(rich["types"]!.AsArray().Count(t => (string)t!["name"]! == "Event")).IsEqualTo(1);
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
            WithEnum("uint64", "", """{"name":"a","value":9007199254740993},{"name":"b","value":9007199254740993}""")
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
        var codes = Run(Refusal("generated-name-collision.hub-client-across-services")).Select(f => f.Code);

        await Assert.That(string.Join(",", codes)).IsEqualTo("generated-name-collision");
        await Assert.That(TypeRules.CoreTypeNames.Contains("List")).IsTrue();
        await Assert.That(TypeRules.CoreTypeNames.Count).IsEqualTo(98);
    }

    private static string Catalog(IEnumerable<string> types) =>
        $$"""{"format":"1.0","info":{"title":"x","version":"1.0"},"types":[{{string.Join(",", types)}}],"services":[]}""";

    private static string Obj(string name, params (string Name, string Type)[] members) =>
        $$"""{"name":"{{name}}","entry":"object","members":[{{string.Join(",", members.Select((m, i) => $$"""{"name":"{{m.Name}}","type":"{{m.Type}}","position":{{i}}}"""))}}]}""";

    private static string Template(string name, string parameters, params (string Name, string Type)[] members) =>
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
                    ("m2", $"Page<Page<{name}>>"),
                    ("m3", $"Pair<Page<{name}>,string>"),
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
            .SelectMany(type => SlotTypeName().Matches(type).Select(m => m.Value))
            .Distinct()
            .Order(StringComparer.Ordinal)
            .ToList();

        await Assert.That(names.Count).IsGreaterThan(20);
        await Assert.That(Joined(names.Where(n => !TypeRules.CoreTypeNames.Contains(n)))).IsEqualTo(string.Empty);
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
            "identical",
            "print",
        };

        await Assert
            .That(Joined(required.Where(n => !TypeRules.ReservedMemberNames.Contains(n))))
            .IsEqualTo(string.Empty);
        await Assert
            .That(Joined(DartEnumMembers.Where(n => !TypeRules.ReservedEnumMemberNames.Contains(n))))
            .IsEqualTo(string.Empty);
    }

    private static readonly HashSet<string> RouteCodes = ["reserved-pattern", "duplicate-path", "path-case-collision"];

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
                c!["catalog"] is not null && c["expect"]!.AsArray().Any(e => RouteCodes.Contains((string)e!["code"]!))
            )
            .Select(c => (string)c!["id"]!);

    [Test]
    [MethodDataSource(nameof(RouteRefusalIds))]
    public async Task EveryRouteComparisonRunsThroughOneNormaliserSoAParameterSegmentChangesNothing(string id)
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
    public async Task ARouteIsNormalisedByReplacingEveryParameterName(string route, string expected, string folded)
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
                .Append(Obj("UsesTheChain", ("root", "Tw00<int32>")))
        );

    [Test]
    [Arguments(20)]
    [Arguments(30)]
    public async Task ABranchingTemplateChainIsRefusedWithBoundedWorkAndMemory(int depth)
    {
        var findings = new List<Finding>();
        var rules = new TypeRules(CatalogModel.Read(JsonNode.Parse(BranchingChain(depth))!.AsObject()), findings);
        var before = GC.GetAllocatedBytesForCurrentThread();

        rules.Run();

        await Assert.That(rules.ClosedUseCount).IsLessThanOrEqualTo(TypeRules.MAX_CLOSED_USES + 1);
        await Assert.That(findings.Any(f => f.Code == "generic-instantiation-limit")).IsTrue();
        await Assert.That(GC.GetAllocatedBytesForCurrentThread() - before).IsLessThan(500_000_000);
    }

    private static string CatalogWithClosedUses(IEnumerable<string> types, IEnumerable<string> closedUses) =>
        Catalog(types)
            .Replace(
                "\"services\":[]",
                $"\"services\":[],\"closedUses\":[{string.Join(",", closedUses.Select(u => $"\"{u}\""))}]",
                StringComparison.Ordinal
            );

    [Test]
    [Arguments(16384, 0)]
    [Arguments(16385, 1)]
    [Timeout(120_000)]
    public async Task TheDistinctClosedUsesOfACatalogAreCountedOnceAndCappedAtSixteenThousandThreeHundredEightyFour(
        int distinct,
        int limitFindings,
        CancellationToken cancellationToken
    )
    {
        // every closed use is Box<Ty{i}>: the same use named by two members counts once, so 16,384 distinct are in
        // the catalog whatever the number of members that name them (OT-CAT-022)
        var types = new List<string> { Template("Box", "\"T\"", ("value", "T")) };
        types.AddRange(Enumerable.Range(0, distinct).Select(i => Obj($"Ty{i:0000}", ("a", "int32"))));
        types.AddRange(
            Enumerable
                .Range(0, distinct)
                .Select(i => Obj($"Us{i:0000}", ("m0", $"Box<Ty{i:0000}>"), ("m1", $"list<Box<Ty{i:0000}>>")))
        );
        var findings = Checker.Check(Catalog(types));
        cancellationToken.ThrowIfCancellationRequested();

        await Assert.That(findings.Count(f => f.Code == "generic-instantiation-limit")).IsEqualTo(limitFindings);
    }

    [Test]
    [Timeout(120_000)]
    public async Task ThousandAndTwentyFourClosedUsesEntriesCostTheirOwnSizeAndNoMore(
        CancellationToken cancellationToken
    )
    {
        // the case of issue 13: the most closedUses entries the schema allows, none named by anything else
        var types = new List<string> { Template("Page", "\"T\"", ("items", "list<T>")) };
        types.AddRange(Enumerable.Range(0, 1024).Select(i => Obj($"E{i:0000}", ("id", "uuid"))));
        var closed = Enumerable.Range(0, 1024).Select(i => $"Page<E{i:0000}>");

        var findings = Checker.Check(CatalogWithClosedUses(types, closed));
        cancellationToken.ThrowIfCancellationRequested();

        await Assert.That(Joined(findings.Select(f => $"{f.Code} {f.Path}"))).IsEqualTo(string.Empty);
    }

    [Test]
    [Timeout(120_000)]
    public async Task AValidAcyclicCatalogOfThirtyThousandTypesIsNeverRefusedForWork(
        CancellationToken cancellationToken
    )
    {
        // issue 9: the finite-value check has no work budget of its own; each type is visited once
        var types = Enumerable
            .Range(0, 30_000)
            .Select(i => Obj($"T{i:00000}", i == 29_999 ? ("x", "int32") : ("next", $"T{i + 1:00000}")));

        var findings = Checker.Check(Catalog(types));
        cancellationToken.ThrowIfCancellationRequested();

        await Assert.That(Joined(findings.Select(f => $"{f.Code} {f.Path}"))).IsEqualTo(string.Empty);
    }

    [Test]
    [Timeout(60_000)]
    public async Task AChainOfSixtyTemplatesThatNameTheirParameterHasNoClosedUseAndCostsNothing(
        CancellationToken cancellationToken
    )
    {
        // a use inside a template that still names its parameter is closed when a closed use of the template is: this
        // catalog has none, so the 2^59 uses that the chain could make are never made
        var types = new List<string> { Template("W1", "\"T\"", ("v", "T")), Template("W2", "\"T\"", ("v", "T")) };
        types.AddRange(
            Enumerable
                .Range(1, 59)
                .Select(i => Template($"A{i:00}", "\"T\"", ("a", $"A{i + 1:00}<W1<T>>"), ("b", $"A{i + 1:00}<W2<T>>")))
        );
        types.Add(Template("A60", "\"T\"", ("v", "T")));

        var findings = Checker.Check(Catalog(types));
        cancellationToken.ThrowIfCancellationRequested();

        await Assert.That(Joined(findings.Select(f => $"{f.Code} {f.Path}"))).IsEqualTo(string.Empty);
    }

    [Test]
    [Timeout(60_000)]
    public async Task ARequestThatReachesAChainOfFiveThousandObjectsCostsNoStackAndNoFinding(
        CancellationToken cancellationToken
    )
    {
        // OT-CAT-111: the walk has no depth of its own; the member marked at the end of the chain is request-only
        var types = Enumerable
            .Range(0, 5000)
            .Select(i => Obj($"C{i:0000}", ("next", i == 4999 ? "Deep" : $"C{i + 1:0000}")))
            .Append(
                """{"name":"Deep","entry":"object","members":[{"name":"flag","type":"boolean","position":0,"clientDefault":false}]}"""
            )
            .Append(Obj("Empty"))
            .ToList();
        var catalog = Catalog(types)
            .Replace(
                "\"services\":[]",
                "\"services\":[{\"id\":\"main\",\"pattern\":\"api\",\"mount\":\"main/session\",\"operations\":[{\"name\":\"Send\",\"pattern\":\"send\",\"shape\":\"unary\",\"method\":\"POST\",\"transports\":[\"rest\",\"websocket\",\"webtransport\"],\"parameters\":[],\"request\":\"C0000\",\"response\":\"Empty\",\"problems\":[]}],\"hubs\":[]}]",
                StringComparison.Ordinal
            );

        var findings = Checker.Check(catalog);
        cancellationToken.ThrowIfCancellationRequested();

        await Assert.That(Joined(findings.Select(f => $"{f.Code} {f.Path} {f.Message}"))).IsEqualTo(string.Empty);
    }

    private static string Repeated(string value, int count) => string.Join(",", Enumerable.Repeat(value, count));

    [Test]
    [Timeout(120_000)]
    public async Task ClosedUsesWithTextsOfNearlyAMillionCharactersAreKeyedByStructureAndNeverBuiltAsText(
        CancellationToken cancellationToken
    )
    {
        // 150 type names of 3,000 characters, each the argument of a template that names its parameter 300 times: each
        // of the 150 closed uses of Wide has a text of about 900,000 characters, which no check builds (OT-CAT-022)
        var names = Enumerable.Range(0, 150).Select(i => $"L{i:000}{new string('a', 3000)}").ToList();
        var parameters = string.Join(",", Enumerable.Range(0, 300).Select(i => $"\"P{i:000}\""));
        var types = new List<string>
        {
            Template("Wide", parameters, ("v", "P000")),
            Template("Hold", "\"T\"", ("w", $"Wide<{Repeated("T", 300)}>")),
        };
        types.AddRange(names.Select(n => Obj(n, ("a", "int32"))));
        types.AddRange(names.Select((n, i) => Obj($"U{i:000}", ("h", $"Hold<{n}>"))));
        var findings = new List<Finding>();
        var rules = new TypeRules(CatalogModel.Read(JsonNode.Parse(Catalog(types))!.AsObject()), findings);
        var before = GC.GetAllocatedBytesForCurrentThread();

        rules.Run();
        cancellationToken.ThrowIfCancellationRequested();

        await Assert.That(findings.Count).IsEqualTo(0);
        await Assert.That(rules.ClosedUseCount).IsEqualTo(300);
        await Assert.That(GC.GetAllocatedBytesForCurrentThread() - before).IsLessThan(250_000_000);
    }

    [Test]
    [Timeout(120_000)]
    public async Task AClosedUseOfExactlyOneThousandAndTwentyFourPartsIsAcceptedWithItsMembers(
        CancellationToken cancellationToken
    )
    {
        // Pair, Wide511 (512 parts) and Wide510 (511 parts) make 1 + 512 + 511 = 1,024 parts; one more is refused by the
        // case generic-instantiation-limit.closed-use-past-1024-parts
        static string Params(int count) => string.Join(",", Enumerable.Range(0, count).Select(i => $"\"P{i:000}\""));
        var types = new List<string>
        {
            Template("Wide511", Params(511), ("v", "P000")),
            Template("Wide510", Params(510), ("v", "P000")),
            Template("Pair", "\"A\",\"B\"", ("first", "A"), ("second", "B")),
            Obj("Q", ("x", "int32")),
            Obj("Holder", ("p", $"Pair<Wide511<{Repeated("Q", 511)}>,Wide510<{Repeated("Q", 510)}>>")),
        };

        var findings = Checker.Check(Catalog(types));
        cancellationToken.ThrowIfCancellationRequested();

        await Assert.That(Joined(findings.Select(f => $"{f.Code} {f.Path}"))).IsEqualTo(string.Empty);
    }

    // every level adds one member, so the position of the member of level i is i: the check of the positions, of the
    // wire names a level hides and of the chain itself costs the length of the chain once, not once per level
    private static string ParentChain(int levels)
    {
        string Level(int i)
        {
            var parent = i == 0 ? string.Empty : $",\"parent\":\"C{i - 1:000000}\"";
            var isAbstract = i < levels - 1 ? ",\"abstract\":true" : string.Empty;
            return $$"""{"name":"C{{i:000000}}","entry":"object"{{isAbstract}}{{parent}},"members":[{"name":"m{{i}}","type":"int32","position":{{i}}}]}""";
        }

        return Catalog(Enumerable.Range(0, levels).Select(Level));
    }

    // The findings the function returns, made on a thread with a stack of 256 KiB: a recursion with a frame of 64 bytes for each
    // level would need 640 KB for 10,000 levels and 6.4 MB for 100,000, and a stack overflow ends the process. The thread is a
    // background thread, so a check that never ends cannot keep the test host alive after the timeout has failed the test. What
    // the function throws is thrown again on the calling thread, as it was; an out of memory error is not captured (a catch of
    // every exception is refused by CA1031) and ends the test host, which is what a runaway allocation is.
    private static IReadOnlyList<Finding> OnSmallStack(Func<IReadOnlyList<Finding>> check)
    {
        IReadOnlyList<Finding> findings = [];
        ExceptionDispatchInfo? error = null;
        var thread = new Thread(
            () =>
            {
                try
                {
                    findings = check();
                }
                catch (Exception e) when (e is not OutOfMemoryException)
                {
                    error = ExceptionDispatchInfo.Capture(e);
                }
            },
            256 * 1024
        )
        {
            IsBackground = true,
        };
        thread.Start();
        thread.Join();
        error?.Throw();
        return findings;
    }

    // The findings of the rules of the types of a catalog: the catalog is read into a JsonNode and a CatalogModel and
    // TypeRules runs, with no pass for the numbers, the texts and the schema, and no rules of the services. TypeRules is what
    // reads the chain of a type.
    private static List<Finding> RulesOf(string catalog)
    {
        var findings = new List<Finding>();
        new TypeRules(CatalogModel.Read(JsonNode.Parse(catalog)!.AsObject()), findings).Run();
        return findings;
    }

    [Test]
    [Timeout(120_000)]
    public async Task AParentChainOfTenThousandLevelsIsJudgedWithNoStackAndOneFindingAtTheLimit(
        CancellationToken cancellationToken
    )
    {
        var text = ParentChain(10_000);
        // compiled on this thread, not on the small one
        _ = Checker.Check(ParentChain(1_000));

        var findings = OnSmallStack(() => Checker.Check(text));
        cancellationToken.ThrowIfCancellationRequested();

        await Assert
            .That(Joined(findings.Select(f => $"{f.Code} {f.Path}").Take(5)))
            .IsEqualTo("parent-chain-too-deep /types/65/parent");
    }

    // The whole check (the gate, the numbers, the texts, the schema, the rules) of 10,000 and of 20,000 levels: the bytes it allocates on
    // this thread are twice for twice the levels when each pass reads the catalog once, and more when one of them is quadratic.
    [Test]
    [Timeout(120_000)]
    public async Task TheAllocationOfTheWholeCheckOfAParentChainGrowsWithItsLengthAndNotWithItsSquare(
        CancellationToken cancellationToken
    )
    {
        static long Allocated(string text)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            _ = Checker.Check(text);
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        var half = ParentChain(10_000);
        var full = ParentChain(20_000);
        _ = Allocated(ParentChain(1_000));

        var halfBytes = Allocated(half);
        var fullBytes = Allocated(full);
        cancellationToken.ThrowIfCancellationRequested();

        await Assert.That(fullBytes).IsGreaterThan(halfBytes);
        await Assert.That(fullBytes).IsLessThan(halfBytes * 5 / 2);
    }

    // The rules alone take the chain at the scale of the test that took two minutes on a runner. A cost of the chain that is
    // quadratic in time and allocates nothing (a scan of the levels above each level) is about 5 x 10^9 steps here, which is
    // over the 120 s of the timeout when a step costs more than about 24 ns; a walk that allocates for each step is caught by
    // the allocation test below whatever its speed.
    [Test]
    [Timeout(120_000)]
    public async Task AParentChainOfOneHundredThousandLevelsIsJudgedByTheRulesWithNoStackAndOneFindingAtTheLimit(
        CancellationToken cancellationToken
    )
    {
        var text = ParentChain(100_000);
        _ = RulesOf(ParentChain(1_000));

        var findings = OnSmallStack(() => RulesOf(text));
        cancellationToken.ThrowIfCancellationRequested();

        await Assert
            .That(Joined(findings.Select(f => $"{f.Code} {f.Path}").Take(5)))
            .IsEqualTo("parent-chain-too-deep /types/65/parent");
    }

    // The time of a check is not measured: it varies with the machine and with what runs beside it. Bytes do not: twice the
    // levels allocate twice the bytes when the chain is judged once. The test fails when the extra bytes of a level, averaged
    // over the 10,000-level chain, pass a third of the linear bytes of a level, so any object allocated for each step up the
    // chain (24 bytes or more on a 64-bit runtime) fails it. A walk that allocates nothing is quadratic in time only, and the
    // rules at 100,000 levels, above, are what a timeout catches.
    [Test]
    [Timeout(120_000)]
    public async Task TheAllocationOfAParentChainGrowsWithItsLengthAndNotWithItsSquare(
        CancellationToken cancellationToken
    )
    {
        static long Allocated(string text)
        {
            var rules = new TypeRules(CatalogModel.Read(JsonNode.Parse(text)!.AsObject()), []);
            var before = GC.GetAllocatedBytesForCurrentThread();
            rules.Run();
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        var half = ParentChain(10_000);
        var full = ParentChain(20_000);
        _ = Allocated(ParentChain(1_000));

        var halfBytes = Allocated(half);
        var fullBytes = Allocated(full);
        cancellationToken.ThrowIfCancellationRequested();

        await Assert.That(fullBytes).IsGreaterThan(halfBytes);
        await Assert.That(fullBytes).IsLessThan(halfBytes * 5 / 2);
    }

    // The time of the rules on a chain of 20,000 levels against one of 2,500: a cost linear in the chain is 8 times, a
    // scan of the levels above each level is 64 times, and the line is 8 to the power of 1.5, halfway between them on a
    // log scale. The least of three runs of each is compared, and the test does not run beside other tests of its test
    // process (NotInParallel).
    [Test]
    [NotInParallel]
    [Timeout(120_000)]
    public async Task TheTimeOfAParentChainGrowsWithItsLengthAndNotWithItsSquare(CancellationToken cancellationToken)
    {
        static TimeSpan Fastest(string text)
        {
            var fastest = TimeSpan.MaxValue;
            for (var run = 0; run < 3; run++)
            {
                // the text is read into the model outside the clock: the time is the time of the rules
                var rules = new TypeRules(CatalogModel.Read(JsonNode.Parse(text)!.AsObject()), []);
                var started = Stopwatch.GetTimestamp();
                rules.Run();
                fastest = TimeSpan.FromTicks(Math.Min(fastest.Ticks, Stopwatch.GetElapsedTime(started).Ticks));
            }

            return fastest;
        }

        var shorter = ParentChain(2_500);
        var longer = ParentChain(20_000);
        _ = RulesOf(ParentChain(1_000));

        var shortTime = Fastest(shorter);
        var longTime = Fastest(longer);
        cancellationToken.ThrowIfCancellationRequested();

        await Assert.That(longTime.TotalMilliseconds).IsLessThan(shortTime.TotalMilliseconds * Math.Pow(8, 1.5));
    }

    // every level declares the member `m`: each level but the root hides the member of the root, and a level reports that once;
    // the chain is judged once, so the findings of 99,999 levels are made in the time of the chain
    [Test]
    [Timeout(120_000)]
    public async Task AParentChainWhoseEveryLevelHidesAMemberIsReportedOncePerLevel(CancellationToken cancellationToken)
    {
        const int LEVELS = 100_000;
        static string Level(int i)
        {
            var parent = i == 0 ? string.Empty : $",\"parent\":\"C{i - 1:000000}\"";
            var isAbstract = i < LEVELS - 1 ? ",\"abstract\":true" : string.Empty;
            return $$"""{"name":"C{{i:000000}}","entry":"object"{{isAbstract}}{{parent}},"members":[{"name":"m","type":"int32","position":{{i}}}]}""";
        }

        var text = Catalog(Enumerable.Range(0, LEVELS).Select(Level));
        _ = RulesOf(Catalog(Enumerable.Range(0, 3).Select(Level)));

        var findings = OnSmallStack(() => RulesOf(text));
        cancellationToken.ThrowIfCancellationRequested();

        var hidden = findings.Where(f => f.Code == "duplicate-member-name").ToList();
        await Assert.That(hidden.Count).IsEqualTo(LEVELS - 1);
        await Assert.That(hidden.Select(f => f.Path).Distinct().Count()).IsEqualTo(LEVELS - 1);
    }

    // levels of many members: twice the members at each of 1,000 levels allocate about twice the bytes, where a copy of the members of
    // the levels above for each member (not for each level, which the levels test above catches) would allocate four times
    [Test]
    [Timeout(120_000)]
    public async Task TheAllocationOfAParentChainGrowsWithItsMembersAndNotWithTheirSquare(
        CancellationToken cancellationToken
    )
    {
        static string Wide(int levels, int members)
        {
            string Level(int i)
            {
                var parent = i == 0 ? string.Empty : $",\"parent\":\"C{i - 1:0000}\"";
                var isAbstract = i < levels - 1 ? ",\"abstract\":true" : string.Empty;
                var own = string.Join(
                    ',',
                    Enumerable
                        .Range(0, members)
                        .Select(j =>
                            $$"""{"name":"l{{i:0000}}m{{j:000}}","type":"int32","position":{{(i * members) + j}}}"""
                        )
                );
                return $$"""{"name":"C{{i:0000}}","entry":"object"{{isAbstract}}{{parent}},"members":[{{own}}]}""";
            }

            return Catalog(Enumerable.Range(0, levels).Select(Level));
        }

        static long Allocated(string text)
        {
            var rules = new TypeRules(CatalogModel.Read(JsonNode.Parse(text)!.AsObject()), []);
            var before = GC.GetAllocatedBytesForCurrentThread();
            rules.Run();
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        var fewer = Wide(1_000, 100);
        var more = Wide(1_000, 200);
        _ = Allocated(Wide(50, 10));

        var fewerBytes = Allocated(fewer);
        var moreBytes = Allocated(more);
        cancellationToken.ThrowIfCancellationRequested();

        await Assert.That(moreBytes).IsGreaterThan(fewerBytes);
        await Assert.That(moreBytes).IsLessThan(fewerBytes * 5 / 2);
    }

    // a catalog of record hubs that all name one type of many members: the rules of the services ask whether the root of the type
    // declares an id of type uuid for each hub, and the answer is found once for the root
    private static string RecordHubs(int members, int hubs)
    {
        var root =
            $$"""{"name":"Root","entry":"object","members":[{{string.Join(",", Enumerable.Range(0, members).Select(j => $$"""{"name":"a{{j:000000}}","type":"int32","position":{{j}}}"""))}}]}""";
        var records = Enumerable
            .Range(0, hubs)
            .Select(j =>
                $$"""{"id":"h{{j}}","pattern":"h{{j}}","record":{"type":"Root","patch":"Patch"},"operations":[{"name":"Open","pattern":"open/{id}","shape":"duplex","method":"GET","transports":["websocket","webtransport"],"parameters":[{"name":"id","type":"uuid"}],"request":"Patch","response":"Root","problems":[404]}]}"""
            );
        return $$"""{"format":"1.0","info":{"title":"x","version":"1.0"},"types":[{{root}},{"name":"Patch","entry":"object","members":[]}],"services":[{"id":"s","mount":"s/session","hubs":[{{string.Join(",", records)}}],"operations":[]}]}""";
    }

    // Eight times the hubs and eight times the members of their type is 8 times the work when the type is read once and
    // 64 times when each hub reads its members, and the line is 8 to the power of 1.5, halfway between them on a log
    // scale. The least of three runs of each is compared, and the test does not run beside other tests of its test
    // process (NotInParallel).
    [Test]
    [NotInParallel]
    [Timeout(120_000)]
    public async Task TheTimeOfTheRulesOfRecordHubsGrowsWithTheirNumberAndNotWithTheirNumberTimesTheMembers(
        CancellationToken cancellationToken
    )
    {
        static TimeSpan Fastest(string text)
        {
            var fastest = TimeSpan.MaxValue;
            for (var run = 0; run < 3; run++)
            {
                var catalog = JsonNode.Parse(text)!.AsObject();
                var findings = new List<Finding>();
                var types = new TypeRules(CatalogModel.Read(catalog), findings);
                types.Run();
                var rules = new ServiceRules(catalog, types, findings, 0);
                var started = Stopwatch.GetTimestamp();
                rules.Run();
                fastest = TimeSpan.FromTicks(Math.Min(fastest.Ticks, Stopwatch.GetElapsedTime(started).Ticks));
            }

            return fastest;
        }

        var smaller = RecordHubs(10_000, 1_000);
        var larger = RecordHubs(80_000, 8_000);
        _ = Fastest(RecordHubs(200, 20));

        var smallTime = Fastest(smaller);
        var largeTime = Fastest(larger);
        cancellationToken.ThrowIfCancellationRequested();

        await Assert.That(largeTime.TotalMilliseconds).IsLessThan(smallTime.TotalMilliseconds * Math.Pow(8, 1.5));
    }

    // A loop that no root reaches records no chain, so the rules report it as a loop of parents, once for each type of it, and
    // each message names the first 16 types of the loop and a mark that there are more, not the loop.
    private static string ParentLoop(int types) =>
        Catalog(
            Enumerable
                .Range(0, types)
                .Select(i =>
                    $$"""{"name":"C{{i:000000}}","entry":"object","abstract":true,"parent":"C{{(i + 1) % types:000000}}","members":[]}"""
                )
        );

    [Test]
    [Timeout(120_000)]
    public async Task ALoopOfTenThousandParentsIsReportedOncePerTypeWithTheFirstSixteenNames(
        CancellationToken cancellationToken
    )
    {
        const int LEVELS = 10_000;
        var text = ParentLoop(LEVELS);
        _ = RulesOf(ParentLoop(40));

        var findings = OnSmallStack(() => RulesOf(text));
        cancellationToken.ThrowIfCancellationRequested();

        var loops = findings.Where(f => f.Code == "parent-cycle").ToList();
        await Assert.That(loops.Count).IsEqualTo(LEVELS);
        await Assert.That(loops.Select(f => f.Path).Distinct().Count()).IsEqualTo(LEVELS);
        await Assert.That(loops.All(f => f.Message.Split(" > ").Length == 17)).IsTrue();
        await Assert.That(loops.All(f => f.Message.EndsWith("...", StringComparison.Ordinal))).IsTrue();
    }

    [Test]
    [Timeout(120_000)]
    public async Task AChainOfSixtyThousandTemplatesIsJudgedOnceAndTheRequiredParameterReachesTheFirst(
        CancellationToken cancellationToken
    )
    {
        // each template requires the next with its own parameter, and the last requires the parameter: finding the
        // components of the templates and the parameters each requires costs the size of the catalog (OT-CAT-022, 023)
        const int COUNT = 60_000;
        var types = Enumerable
            .Range(0, COUNT)
            .Select(i =>
                i == COUNT - 1
                    ? Template($"S{i:00000}", "\"X\"", ("v", "X"))
                    : Template($"S{i:00000}", "\"X\"", ("n", $"S{i + 1:00000}<X>"))
            )
            .Append(Template("Tail", "\"X\"", ("t", "S00000<Tail<X>>")));

        var findings = Checker.Check(Catalog(types));
        cancellationToken.ThrowIfCancellationRequested();

        // Tail needs the first template, which needs its argument all the way down: Tail needs itself, and no use is closed
        await Assert
            .That(Joined(findings.Select(f => $"{f.Code} {f.Path}")))
            .IsEqualTo($"uninhabitable-type /types/{COUNT}");
    }

    [Test]
    public async Task AUnionNamedLikeAnObjectNeitherJudgesTheObjectAsAUnionNorIsReportedForIt()
    {
        // object U needs itself (it has no finite value); the union U is a second declaration of the name and is no node
        var types = new List<string>
        {
            Obj("U", ("a", "U")),
            """{"name":"U","entry":"union","cases":[{"id":"leaf","type":"Leaf","tag":0}]}""",
            Obj("Leaf", ("x", "int32")),
        };

        var findings = Checker.Check(Catalog(types)).Select(f => $"{f.Code} {f.Path}").ToList();

        await Assert.That(findings).Contains("duplicate-type-name /types/1/name");
        await Assert.That(findings).Contains("uninhabitable-type /types/0");
        await Assert.That(findings).DoesNotContain("uninhabitable-type /types/1");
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
            var unions = JsonNode.Parse(text)!["types"]!.AsArray().Where(t => (string)t!["entry"]! == "union");
            foreach (var c in unions.SelectMany(u => u!["cases"]!.AsArray()))
            {
                var type = QualifiedName.Simple((string)c!["type"]!);
                await Assert.That((string)c["id"]!).IsEqualTo(char.ToLowerInvariant(type[0]) + type[1..]);
            }
        }

        var output = Type(Rich(), "SurveyOutput")["cases"]!
            .AsArray()
            .Select(c => $"{(string)c!["id"]!}={(int)c["tag"]!}");
        await Assert.That(string.Join(",", output)).IsEqualTo("survey=0,surveyDeleted=1");
    }

    // ---- OT-CAT-011: free text

    [Test]
    [Arguments(0x20)]
    [Arguments(0x7E)]
    [Arguments(0xA0)]
    [Arguments(0xE9)]
    [Arguments(0x2027)]
    [Arguments(0x202F)]
    [Arguments(0x2065)]
    [Arguments(0x4E2D)]
    [Arguments(0xF900)]
    [Arguments(0xFFFC)]
    [Arguments(0xFFFD)]
    [Arguments(0x1F600)]
    [Arguments(0x2F800)]
    [Arguments(0xE0000)]
    public async Task AFreeTextMayHoldTheseCodePoints(int codePoint)
    {
        var text = "a" + char.ConvertFromUtf32(codePoint) + "b";

        await Assert.That(TextRules.Fault(text, 4096, singleLine: false)).IsNull();
    }

    [Test]
    [Arguments(0x0000, "a control character")]
    [Arguments(0x0008, "a control character")]
    [Arguments(0x000B, "a control character")]
    [Arguments(0x000C, "a control character")]
    [Arguments(0x000D, "a control character")]
    [Arguments(0x001B, "a control character")]
    [Arguments(0x001F, "a control character")]
    [Arguments(0x007F, "a control character")]
    [Arguments(0x0080, "a control character")]
    [Arguments(0x0085, "a control character")]
    [Arguments(0x009F, "a control character")]
    [Arguments(0x2028, "a line or paragraph separator")]
    [Arguments(0x2029, "a line or paragraph separator")]
    [Arguments(0xE000, "a private-use character")]
    [Arguments(0xF8FF, "a private-use character")]
    [Arguments(0xF0000, "a private-use character")]
    [Arguments(0xFFFFD, "a private-use character")]
    [Arguments(0x100000, "a private-use character")]
    [Arguments(0x10FFFD, "a private-use character")]
    [Arguments(0xFDD0, "a noncharacter")]
    [Arguments(0xFDEF, "a noncharacter")]
    [Arguments(0xFFFE, "a noncharacter")]
    [Arguments(0xFFFF, "a noncharacter")]
    [Arguments(0x1FFFE, "a noncharacter")]
    [Arguments(0x10FFFF, "a noncharacter")]
    [Arguments(0x00AD, "a format character")]
    [Arguments(0x061C, "a format character")]
    [Arguments(0x180E, "a format character")]
    [Arguments(0x200B, "a format character")]
    [Arguments(0x200C, "a format character")]
    [Arguments(0x200D, "a format character")]
    [Arguments(0x200E, "a format character")]
    [Arguments(0x200F, "a format character")]
    [Arguments(0x202A, "a format character")]
    [Arguments(0x202E, "a format character")]
    [Arguments(0x2060, "a format character")]
    [Arguments(0x2064, "a format character")]
    [Arguments(0x2066, "a format character")]
    [Arguments(0x2069, "a format character")]
    [Arguments(0x206F, "a format character")]
    [Arguments(0xFEFF, "a format character")]
    [Arguments(0xFFF9, "a format character")]
    [Arguments(0xFFFB, "a format character")]
    [Arguments(0x110BD, "a format character")]
    [Arguments(0x1D173, "a format character")]
    [Arguments(0xE0001, "a format character")]
    [Arguments(0xE0020, "a format character")]
    [Arguments(0xE007F, "a format character")]
    public async Task AFreeTextRefusesTheseCodePoints(int codePoint, string reason)
    {
        var fault = TextRules.Fault("a" + char.ConvertFromUtf32(codePoint) + "b", 4096, singleLine: false);

        await Assert.That(fault).IsNotNull();
        await Assert.That(fault).Contains(reason);
        await Assert.That(fault).Contains($"U+{codePoint.ToString("X4", CultureInfo.InvariantCulture)} at index 1");
    }

    [Test]
    public async Task ALineFeedAndATabAreAllowedInADescriptionAndALineFeedIsRefusedInATitle()
    {
        await Assert.That(TextRules.Fault("one\ntwo\tthree", 4096, singleLine: false)).IsNull();
        await Assert.That(TextRules.Fault("one\ttwo", 256, singleLine: true)).IsNull();
        await Assert
            .That(TextRules.Fault("one\ntwo", 256, singleLine: true))
            .Contains("a line feed in a field of one line");
        await Assert
            .That(TextRules.Fault("one\ttwo", 256, singleLine: true, refuseEveryControl: true))
            .Contains("a control character");
        await Assert.That(TextRules.Fault("say \"hi\" \\ $ {x} café", 256, true, true)).IsNull();
    }

    [Test]
    public async Task ALengthIsCountedInUtf16CodeUnitsNotInCodePoints()
    {
        var emoji = char.ConvertFromUtf32(0x1F600);

        await Assert.That(TextRules.Fault(string.Concat(Enumerable.Repeat(emoji, 2048)), 4096, false)).IsNull();
        await Assert
            .That(TextRules.Fault(string.Concat(Enumerable.Repeat(emoji, 2049)), 4096, false))
            .Contains("4098 UTF-16 code units");
        await Assert.That(TextRules.Fault(new string('a', 256), 256, true)).IsNull();
        await Assert.That(TextRules.Fault(new string('a', 257), 256, true)).IsNotNull();
    }

    [Test]
    public async Task ALoneSurrogateIsRefusedAndASurrogatePairIsOneCodePoint()
    {
        await Assert.That(TextRules.Fault("a\ud800b", 4096, false)).Contains("lone surrogate");
        await Assert.That(TextRules.Fault("a\udc00", 4096, false)).Contains("lone surrogate");
        await Assert.That(TextRules.Fault("\ud83d", 4096, false)).Contains("lone surrogate");
        await Assert.That(TextRules.Fault("😀", 4096, false)).IsNull();
    }

    [Test]
    public async Task AFindingQuotesAtMostSixtyFourCodeUnitsOfAnInvalidName()
    {
        var name = "a" + new string('b', 100_000);
        var catalog =
            $$"""{"format":"1.0","info":{"title":"t","version":"1.0"},"types":[{"name":"{{name}}","entry":"object","members":[]}],"services":[]}""";

        var findings = Checker.Check(catalog);

        await Assert.That(findings.Count).IsGreaterThan(0);
        await Assert
            .That(
                findings.Any(f =>
                    f.Message.Contains(
                        "'a" + new string('b', 63) + "... (100001 UTF-16 code units)'",
                        StringComparison.Ordinal
                    )
                )
            )
            .IsTrue();
    }

    [Test]
    public async Task TheFormatOfAnUnsupportedCatalogIsQuotedWithACut()
    {
        var catalog =
            $$"""{"format":"1.{{new string('9', 100_000)}}","info":{"title":"t","version":"1.0"},"types":[],"services":[]}""";

        var findings = Checker.Check(catalog);

        await Assert.That(findings.Single().Code).IsEqualTo("unsupported-format");
        await Assert.That(findings.Single().Message.Length).IsLessThan(400);
    }

    [Test]
    public async Task ASchemaTextThatRepeatsAMemberNameIsAProblemAndNeverAnException()
    {
        var problems = CatalogSchema.Lint(
            """{"$schema":"https://json-schema.org/draft/2020-12/schema","type":"object","type":"array"}"""
        );

        await Assert.That(problems.Single()).StartsWith("the schema is not read", StringComparison.Ordinal);
    }

    [Test]
    [Arguments("{")]
    [Arguments("true")]
    [Arguments("[]")]
    [Arguments("""{"$schema":"https://json-schema.org/draft/2020-12/schema","type":"object"}""")]
    public async Task ASchemaTextThatIsNotASchemaOfTheRepositoryIsOneProblemAndNeverAnException(string text)
    {
        var problems = CatalogSchema.Lint(text);

        await Assert.That(problems.Count).IsEqualTo(1);
    }

    [Test]
    public async Task ASchemaTextNestedPastTheReadDepthIsOneProblemAndNeverAnException()
    {
        var text = string.Concat(Enumerable.Repeat("""{"a":""", 70)) + "1" + new string('}', 70);

        var problems = CatalogSchema.Lint(text);

        await Assert.That(problems.Single()).StartsWith("the schema is not read", StringComparison.Ordinal);
    }

    [Test]
    public async Task AFindingMessageIsCappedAndKeepsItsRuleId()
    {
        var pattern = "x" + new string('y', 8_000);
        var catalog =
            $$"""{"format":"1.0","info":{"title":"t","version":"1.0"},"types":[],"services":[{"id":"s","pattern":"{{pattern}}!","hubs":[],"operations":[]}]}""";

        var findings = Checker.Check(catalog);

        // 8,000 characters is under the 8,192 of OT-CAT-071, so the pattern reaches the rule that refuses it
        // and the message that quotes it is cut
        await Assert.That(findings.Count).IsGreaterThan(0);
        await Assert.That(findings.Max(f => f.Message.Length)).IsLessThanOrEqualTo(Finding.MAX_MESSAGE_LENGTH);
        await Assert.That(findings.Any(f => f.RuleId == "OT-CAT-070")).IsTrue();
        await Assert
            .That(findings.Any(f => f.Message.Contains("UTF-16 code units", StringComparison.Ordinal)))
            .IsTrue();
    }

    [Test]
    public async Task AMessageOfTheCapIsKeptWholeAndOneUnitMoreIsCutKeepingItsTail()
    {
        var whole = new Finding("schema", string.Empty, new string('a', 1024));
        var over = new Finding("schema", string.Empty, new string('a', 1000) + " (OT-CAT-001)" + new string('b', 12));

        await Assert.That(whole.Message).IsEqualTo(new string('a', 1024));
        await Assert.That(over.Message.Length).IsLessThanOrEqualTo(Finding.MAX_MESSAGE_LENGTH);
        await Assert.That(over.Message).Contains("(1025 UTF-16 code units)");
        await Assert.That(over.Message).EndsWith("(OT-CAT-001)" + new string('b', 12));
        await Assert.That(over.RuleId).IsEqualTo("OT-CAT-001");
    }

    [Test]
    public async Task AMessageIsNeverCutInsideASurrogatePairAtItsHeadOrItsTail()
    {
        var headCut = new string('a', 831) + "\ud83d\ude00" + new string('c', 400);
        var tailCut = new string('a', 400) + new string('c', 496) + "\ud83d\ude00" + new string('t', 127);

        foreach (var text in new[] { headCut, tailCut })
        {
            var message = new Finding("schema", string.Empty, text).Message;

            for (var i = 0; i < message.Length; i++)
            {
                var lone =
                    (
                        char.IsHighSurrogate(message[i])
                        && (i + 1 == message.Length || !char.IsLowSurrogate(message[i + 1]))
                    ) || (char.IsLowSurrogate(message[i]) && (i == 0 || !char.IsHighSurrogate(message[i - 1])));
                await Assert.That(lone).IsFalse();
            }
        }
    }

    [Test]
    public async Task AQuotedValueIsNeverCutInsideASurrogatePair()
    {
        var value = new string('a', 63) + "\ud83d\ude00" + "tail";

        await Assert.That(CatalogSchema.Quoted(value)).IsEqualTo(new string('a', 63) + "... (69 UTF-16 code units)");
        await Assert
            .That(CatalogSchema.Quoted(new string('a', 65)))
            .IsEqualTo(new string('a', 64) + "... (65 UTF-16 code units)");
        await Assert.That(CatalogSchema.Quoted(new string('a', 64))).IsEqualTo(new string('a', 64));
        await Assert.That(CatalogSchema.Quoted("short")).IsEqualTo("short");
    }

    [Test]
    [Arguments("\u0645\u06cc\u200c\u062e\u0648\u0627\u0647\u0645")] // Persian: yeh, non-joiner, khah
    [Arguments("\u0643\u200c\u062a\u0627\u0628")] // kaf (dual joining), non-joiner, teh
    [Arguments("\u0628\u200c\u0627")] // beh (dual joining), non-joiner, alef (joins to the previous letter)
    [Arguments("\u0915\u094d\u200d\u0937")] // Devanagari: virama, joiner
    [Arguments("\u0915\u094d\u200c\u0937")] // Devanagari: virama, non-joiner
    [Arguments("\u0915\u094d\u200d")] // a joiner after a virama may end a text
    [Arguments("\ud83d\udc68\u200d\ud83d\udc69\u200d\ud83d\udc67")] // a family
    [Arguments("\ud83d\udc69\ud83c\udffd\u200d\ud83d\udcbb")] // a modifier before the joiner
    [Arguments("\u2764\ufe0f\u200d\ud83d\udd25")] // a variation selector before the joiner
    [Arguments("\u2764\ufe0f\ud83c\udffd\u200d\ud83d\udd25")] // a selector, then a modifier
    public async Task AJoinerIsAllowedWhereAScriptNeedsIt(string text)
    {
        await Assert.That(TextRules.Fault(text, 4096, singleLine: false)).IsNull();
        await Assert.That(TextRules.Fault(text, 256, singleLine: true, refuseEveryControl: true)).IsNull();
    }

    [Test]
    [Arguments("a\u200db", 1)]
    [Arguments("a\u200cb", 1)]
    [Arguments("\u200dab", 0)]
    [Arguments("ab\u200d", 2)]
    [Arguments("ab\u200c", 2)]
    [Arguments("\u06cc\u200c", 1)] // a non-joiner at the end, after a letter that joins
    [Arguments("\u200c\u06cc", 0)] // a non-joiner at the start
    [Arguments("\u06cc\u200ca", 1)] // the next one is a Latin letter
    [Arguments("a\u200c\u062e", 1)] // the one before is a Latin letter
    [Arguments("\u0627\u200c\u0628", 1)] // an alef joins only to the previous letter
    public async Task AJoinerIsRefusedElsewhere(string text, int index)
    {
        var fault = TextRules.Fault(text, 4096, singleLine: false);

        await Assert.That(fault).IsNotNull();
        await Assert.That(fault).Contains($"at index {index.ToString(CultureInfo.InvariantCulture)}");
    }

    [Test]
    [Arguments("\ud83d\udc68\u200d\u200d\ud83d\udc69")] // two joiners
    [Arguments("\ud83d\udc68\u200da")] // an emoji, a joiner, a letter
    [Arguments("a\u200d\ud83d\udc68")] // a letter, a joiner, an emoji
    [Arguments("a\ufe0f\u200d\ud83d\udc68")] // a selector that follows no emoji
    [Arguments("\ud83d\udc68\u200c\ud83d\udc69")] // a non-joiner is no emoji joiner
    [Arguments("\u0915\u200d\u0937")] // a consonant is no virama
    [Arguments("\u200d\u0915")] // a joiner at the start
    public async Task AJoinerIsRefusedInTheseSequences(string text) =>
        await Assert.That(TextRules.Fault(text, 4096, singleLine: false)).IsNotNull();

    [Test]
    public async Task AnIntegerTokenOfAMillionDigitsIsOneFindingAndIsNeverParsedAsABigInteger()
    {
        var catalog =
            $$"""{"format":"1.0","info":{"title":"t","version":"1.0"},"types":[{"name":"A","entry":"enum","underlying":"int64","members":[{"name":"x","value":{{new string('9', 1_000_000)}}}]}],"services":[]}""";

        var findings = Checker.Check(catalog);

        await Assert.That(findings.Count).IsEqualTo(1);
        await Assert.That(findings[0].Code).IsEqualTo("schema");
        await Assert.That(findings[0].Message.Length).IsLessThan(400);
    }

    // A service and a hub with patterns of the longest length (OT-CAT-071: 8,192 characters) and many operations: the composed
    // path of an operation is 16,000 characters or more, and a rule that kept it would hold the text of the service and of the hub
    // again for each operation (65 KB for each with the template and the folded text, 13 GB for 200,000 operations). The rules
    // keep the patterns, which the catalog holds once, and what they retain is a few bytes for each operation.
    // the memory of the process is measured, so no other test runs beside this one
    [Test]
    [NotInParallel]
    [Timeout(120_000)]
    public async Task TheRulesOfTheServicesRetainNoComposedPathForAServiceAndAHubOfTheLongestPatterns(
        CancellationToken cancellationToken
    )
    {
        const int OPERATIONS = 2_000;
        var segments = string.Concat(Enumerable.Repeat("seg/", 2_047)) + "seg";
        var operations = string.Join(
            ',',
            Enumerable
                .Range(0, OPERATIONS)
                .Select(i =>
                    $$"""{"name":"Op{{i}}","pattern":"o{{i}}","shape":"duplex","method":"GET","transports":["websocket","webtransport"],"parameters":[],"request":"Req","response":"Req","problems":[]}"""
                )
        );
        var text =
            $$"""{"format":"1.0","info":{"title":"x","version":"1.0"},"types":[{"name":"Req","entry":"object","members":[]}],"services":[{"id":"s","mount":"s/session","pattern":"{{segments}}","hubs":[{"id":"h","pattern":"{{segments}}","operations":[{{operations}}]}],"operations":[]}]}""";
        var catalog = JsonNode.Parse(text)!.AsObject();
        var findings = new List<Finding>();
        var types = new TypeRules(CatalogModel.Read(catalog), findings);
        types.Run();
        var rules = new ServiceRules(catalog, types, findings, 0);

        var before = GC.GetTotalMemory(forceFullCollection: true);
        rules.Run();
        var retained = GC.GetTotalMemory(forceFullCollection: true) - before;
        GC.KeepAlive(rules);
        cancellationToken.ThrowIfCancellationRequested();

        // 2,000 composed paths of 16,000 characters kept as template and folded text are 130 MB; the patterns, the owners and the nodes
        // of 2,000 routes are a few MB: the line is 16 MB
        await Assert.That(retained).IsLessThan(16L * 1024 * 1024);
    }

    // The reserved routes (the client channel of each hub) are looked for in every composed path: a service and a hub
    // whose patterns are made of `client` segments have as many candidates as the path has characters over 7, and a
    // lookup of each prefix of the path is quadratic in its length. The time of the rules on a path of 2,000 segments
    // against one of 250: a cost linear in the length is 8 times, a lookup of each prefix is 64 times, and the line is
    // 8 to the power of 1.5, halfway between them on a log scale. The least of three runs of each is compared, and the
    // test does not run beside other tests of its test process (NotInParallel).
    [Test]
    [NotInParallel]
    [Timeout(120_000)]
    public async Task TheTimeOfTheReservedRouteSearchGrowsWithTheLengthOfAPathAndNotWithItsSquare(
        CancellationToken cancellationToken
    )
    {
        static TimeSpan Fastest(int segments)
        {
            var pattern = string.Concat(Enumerable.Repeat("client/", segments)) + "client";
            var operations = string.Join(
                ',',
                Enumerable
                    .Range(0, 300)
                    .Select(i =>
                        $$"""{"name":"Op{{i}}","pattern":"o{{i}}","shape":"duplex","method":"GET","transports":["websocket","webtransport"],"parameters":[],"request":"Req","response":"Req","problems":[]}"""
                    )
            );
            var text =
                $$"""{"format":"1.0","info":{"title":"x","version":"1.0"},"types":[{"name":"Req","entry":"object","members":[]}],"services":[{"id":"s","mount":"s/session","pattern":"{{pattern}}","hubs":[{"id":"h","pattern":"{{pattern}}","operations":[{{operations}}]}],"operations":[]}]}""";
            var fastest = TimeSpan.MaxValue;
            for (var run = 0; run < 3; run++)
            {
                var catalog = JsonNode.Parse(text)!.AsObject();
                var findings = new List<Finding>();
                var types = new TypeRules(CatalogModel.Read(catalog), findings);
                types.Run();
                var rules = new ServiceRules(catalog, types, findings, 0);
                var started = Stopwatch.GetTimestamp();
                rules.Run();
                fastest = TimeSpan.FromTicks(Math.Min(fastest.Ticks, Stopwatch.GetElapsedTime(started).Ticks));
            }

            return fastest;
        }

        _ = Fastest(100);
        var shorter = Fastest(250);
        var longer = Fastest(2_000);
        cancellationToken.ThrowIfCancellationRequested();

        await Assert.That(longer.TotalMilliseconds).IsLessThan(shorter.TotalMilliseconds * Math.Pow(8, 1.5));
    }

    // Every type of a catalog whose name is invalid has a finding that quotes the name, found by its place in the array
    // of types: an element of an array is found by counting from the start of the array, so a finding for each of N
    // types would cost N times N unless the array is read once. Eight times the types is 8 times the time, or 64 times
    // when each finding counts again, and the line is 8 to the power of 1.5, halfway between them on a log scale. The
    // least of three runs of each is compared, and the test does not run beside other tests of its test process
    // (NotInParallel).
    [Test]
    [NotInParallel]
    [Timeout(120_000)]
    public async Task TheTimeOfTheFindingsOfManyTypesGrowsWithTheirNumberAndNotWithItsSquare(
        CancellationToken cancellationToken
    )
    {
        static TimeSpan Fastest(int types)
        {
            var text = Catalog(
                Enumerable.Range(0, types).Select(i => $$"""{"name":"a{{i}}","entry":"object","members":[]}""")
            );
            var fastest = TimeSpan.MaxValue;
            for (var run = 0; run < 3; run++)
            {
                var started = Stopwatch.GetTimestamp();
                _ = Checker.Check(text);
                fastest = TimeSpan.FromTicks(Math.Min(fastest.Ticks, Stopwatch.GetElapsedTime(started).Ticks));
            }

            return fastest;
        }

        _ = Fastest(1_000);
        var fewer = Fastest(12_500);
        var more = Fastest(100_000);
        cancellationToken.ThrowIfCancellationRequested();

        await Assert.That(more.TotalMilliseconds).IsLessThan(fewer.TotalMilliseconds * Math.Pow(8, 1.5));
    }

    [Test]
    public async Task TheCodePointTablesAgreeWithTheUnicodeCategoriesOfTheRuntime()
    {
        var differences = new List<string>();
        for (var codePoint = 0; codePoint <= 0x10FFFF; codePoint++)
        {
            if (codePoint is >= 0xD800 and <= 0xDFFF)
            {
                continue;
            }

            var category = CharUnicodeInfo.GetUnicodeCategory(codePoint);
            var byCategory =
                (
                    codePoint is not (9 or 10)
                    && category
                        is UnicodeCategory.Control
                            or UnicodeCategory.Format
                            or UnicodeCategory.LineSeparator
                            or UnicodeCategory.ParagraphSeparator
                            or UnicodeCategory.PrivateUse
                )
                || codePoint is >= 0xFDD0 and <= 0xFDEF
                || (codePoint & 0xFFFE) == 0xFFFE;
            if (byCategory != (TextRules.Refusal(codePoint, singleLine: false) is not null))
            {
                differences.Add($"U+{codePoint.ToString("X4", CultureInfo.InvariantCulture)} is {category}");
            }
        }

        await Assert.That(Joined(differences.Take(20))).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task EveryFreeTextFieldOfTheRichCatalogIsChecked()
    {
        var rich = Rich();
        var marked = Mark(rich, "$schema") + Mark(rich["info"]!, "title");

        marked += MarkAll(rich);
        var findings = Checker.Check(rich.ToJsonString());

        await Assert.That(marked).IsGreaterThan(20);
        await Assert.That(findings.Count).IsEqualTo(marked);
        await Assert.That(findings.All(f => f.Code == "invalid-text")).IsTrue();
    }

    private static int Mark(JsonNode node, string key)
    {
        node.AsObject()[key] = "bad\r";
        return 1;
    }

    private static int MarkAll(JsonNode? node)
    {
        var marked = 0;
        switch (node)
        {
            case JsonObject o:
                foreach (var key in o.Select(p => p.Key).ToList())
                {
                    if (key is "description" or "summary" or "obsolete" && o[key] is JsonValue)
                    {
                        o[key] = "bad\r";
                        marked++;
                    }
                    else
                    {
                        marked += MarkAll(o[key]);
                    }
                }

                break;
            case JsonArray a:
                marked += a.Sum(MarkAll);
                break;
            default:
                break;
        }

        return marked;
    }

    [Test]
    public async Task TheMessageOfAFindingNeverCarriesACharacterThatTheTextRuleRefuses()
    {
        var messages = Refusals["cases"]!
            .AsArray()
            .SelectMany(c => c!["expect"]!.AsArray())
            .Select(e => (string?)e!["message"])
            .OfType<string>()
            .ToList();
        var bad = messages.Where(m =>
            m.EnumerateRunes().Any(r => TextRules.Refusal(r.Value, singleLine: false) is not null)
        );

        await Assert.That(messages.Count).IsGreaterThan(200);
        await Assert.That(Joined(bad)).IsEqualTo(string.Empty);
    }

    // ---- OT-CAT-053: nesting

    private static string Lists(int count, string inner) =>
        string.Concat(Enumerable.Repeat("list<", count)) + inner + new string('>', count);

    private static string Pages(int count, string inner) =>
        string.Concat(Enumerable.Repeat("Page<", count)) + inner + new string('>', count);

    [Test]
    [Arguments("int32", 0)]
    [Arguments("Flat", 0)]
    [Arguments("json", 0)]
    [Arguments("list<int32>", 1)]
    [Arguments("nullable<int32>", 0)]
    [Arguments("nullable<list<int32>>", 1)]
    [Arguments("list<nullable<list<int32>>>", 2)]
    [Arguments("map<int32>", 1)]
    [Arguments("map<uuid,list<int32>>", 2)]
    [Arguments("Page<int32>", 1)]
    [Arguments("Page<Page<int32>>", 2)]
    [Arguments("Pair<list<int32>,map<int32>>", 2)]
    [Arguments("Pair<int32,Page<Page<int32>>>", 3)]
    public async Task TheNestingOfATypeExpressionIsCountedOnItsText(string text, int levels)
    {
        var expression = TypeExpressions.TryParse(text, out var fault);

        await Assert.That(fault).IsNull();
        await Assert.That(TypeExpressions.Depth(expression!)).IsEqualTo(levels);
    }

    [Test]
    [Arguments(1, 0)]
    [Arguments(63, 0)]
    [Arguments(64, 0)]
    [Arguments(65, 1)]
    [Arguments(300, 1)]
    [Arguments(680, 1)]
    public async Task AMemberTypeThatNestsMoreThanSixtyFourLevelsIsRefused(int levels, int faults)
    {
        var findings = Checker.Check(Catalog([Obj("Deep", ("rows", Lists(levels, "int32")))]));

        await Assert.That(Joined(findings.Where(f => f.Code != "type-nesting-too-deep"))).IsEqualTo(string.Empty);
        await Assert.That(findings.Count(f => f.Code == "type-nesting-too-deep")).IsEqualTo(faults);
    }

    [Test]
    public async Task ANullableDoesNotCountAsALevelAndAClosedGenericDoes()
    {
        var types = new[]
        {
            Template("Page", "\"T\"", ("items", "list<T>")),
            Obj("A", ("m", "nullable<" + Lists(64, "nullable<int32>") + ">")),
            Obj("B", ("m", Pages(64, "int32"))),
            Obj("C", ("m", Pages(65, "int32"))),
        };

        var findings = Checker.Check(Catalog(types));

        await Assert
            .That(Joined(findings.Select(f => $"{f.Path} {f.Code}")))
            .IsEqualTo("/types/3/members/0/type type-nesting-too-deep");
    }

    [Test]
    [Arguments(2, 0)]
    [Arguments(3, 1)]
    public async Task ClosingATemplateIsRefusedWhenTheClosedMemberNestsMoreThanSixtyFourLevels(
        int argumentLevels,
        int faults
    )
    {
        var types = new[]
        {
            Template("Page", "\"T\"", ("items", "list<T>")),
            Template("Nest", "\"T\"", ("rows", Lists(62, "T"))),
            Obj("Holder", ("m", "Nest<" + Pages(argumentLevels, "int32") + ">")),
        };

        var findings = Checker.Check(Catalog(types));

        await Assert
            .That(
                findings.Count(f =>
                    f.Code == "type-nesting-too-deep" && f.Path.StartsWith("/types/2", StringComparison.Ordinal)
                )
            )
            .IsEqualTo(faults);
        await Assert.That(findings.Count).IsEqualTo(faults);
    }

    // ---- OT-CAT-054 and 055: generic arguments

    private static string[] GenericTypes(string holderType) =>
        [
            Template("Page", "\"T\"", ("items", "list<T>")),
            Template("Pair", "\"A\",\"B\"", ("first", "A"), ("second", "B")),
            Obj("Flat", ("a", "int32")),
            Obj("Holder", ("value", holderType)),
        ];

    [Test]
    [Arguments("Page<int32>")]
    [Arguments("Page<string>")]
    [Arguments("Page<json>")]
    [Arguments("Page<Flat>")]
    [Arguments("Page<nullable<int32>>")]
    [Arguments("Page<nullable<Flat>>")]
    [Arguments("Page<Page<int32>>")]
    [Arguments("Pair<string,uuid>")]
    [Arguments("list<Page<int32>>")]
    [Arguments("nullable<Page<int32>>")]
    public async Task AnArgumentThatIsNoCollectionIsAccepted(string type) =>
        await Assert.That(Joined(Checker.Check(Catalog(GenericTypes(type))))).IsEqualTo(string.Empty);

    [Test]
    [Arguments("Page<list<int32>>")]
    [Arguments("Page<map<string>>")]
    [Arguments("Page<map<uuid,Flat>>")]
    [Arguments("Page<bytes>")]
    [Arguments("Page<nullable<list<int32>>>")]
    [Arguments("Page<nullable<bytes>>")]
    [Arguments("Page<Page<bytes>>")]
    [Arguments("Pair<string,list<int32>>")]
    [Arguments("list<Page<bytes>>")]
    public async Task AnArgumentThatIsACollectionIsRefusedOnce(string type)
    {
        var findings = Checker.Check(Catalog(GenericTypes(type)));

        await Assert
            .That(Joined(findings.Select(f => $"{f.Path} {f.Code}")))
            .IsEqualTo("/types/3/members/0/type generic-argument-is-collection");
    }

    [Test]
    public async Task EveryArgumentThatIsACollectionIsRefusedAtTheSamePointer()
    {
        var findings = Checker.Check(Catalog(GenericTypes("Pair<list<int32>,map<string>>")));

        await Assert
            .That(Joined(findings.Select(f => $"{f.Path} {f.Code}")))
            .IsEqualTo(
                "/types/3/members/0/type generic-argument-is-collection\n/types/3/members/0/type generic-argument-is-collection"
            );
    }

    [Test]
    [Arguments("nullable<T>", 1)]
    [Arguments("list<nullable<T>>", 1)]
    [Arguments("map<nullable<T>>", 1)]
    [Arguments("Page<nullable<T>>", 1)]
    [Arguments("nullable<Page<T>>", 0)]
    [Arguments("nullable<Box<T>>", 0)]
    [Arguments("list<nullable<Page<T>>>", 0)]
    [Arguments("nullable<int32>", 0)]
    public async Task ANullableOfATypeParameterIsRefusedWhereItIsWritten(string member, int faults)
    {
        var types = new[]
        {
            Template("Page", "\"T\"", ("items", "list<T>")),
            Template("Box", "\"T\"", ("value", member)),
        };

        var findings = Checker.Check(Catalog(types));

        await Assert.That(findings.Count(f => f.Code == "nullable-type-parameter")).IsEqualTo(faults);
        await Assert.That(findings.Count).IsEqualTo(faults);
    }

    [Test]
    public async Task ANullableArgumentMakesTheMemberOfTheParameterTypeNullable()
    {
        var types = new[]
        {
            Template("Box", "\"T\"", ("value", "T")),
            Obj("Holder", ("a", "Box<nullable<int32>>"), ("b", "Box<nullable<json>>")),
        };

        var findings = Checker.Check(Catalog(types));

        await Assert
            .That(Joined(findings.Select(f => $"{f.Path} {f.Code}")))
            .IsEqualTo("/types/1/members/1/type redundant-nullable");
    }

    // ---- OT-CAT-093 and 094: reserved names

    [Test]
    [Arguments("int")]
    [Arguments("double")]
    [Arguments("num")]
    [Arguments("bool")]
    [Arguments("dynamic")]
    public async Task ACoreTypeOfDartIsRefusedAsAMemberName(string name)
    {
        var findings = Checker.Check(Catalog([Obj("Holder", (name, "int32"))]));

        await Assert
            .That(Joined(findings.Select(f => $"{f.Path} {f.Code}")))
            .IsEqualTo("/types/0/members/0/name reserved-word");
    }

    [Test]
    public async Task TheLowerCaseTypesOfTheDartColumnAreRefusedAsNames()
    {
        var lowerCase = SlotKinds
            .Select(k => (string)k!["languages"]!["dart"]!["type"]!)
            .Where(t => t.Length > 0 && char.IsAsciiLetterLower(t[0]) && !t.Contains(' ', StringComparison.Ordinal))
            .Distinct()
            .Order(StringComparer.Ordinal)
            .ToList();

        await Assert.That(lowerCase.Count).IsGreaterThan(2);
        await Assert
            .That(
                Joined(
                    lowerCase.Where(t =>
                        !TypeRules.DartCoreTypeIdentifiers.Contains(t) && !TypeRules.DartReservedWords.Contains(t)
                    )
                )
            )
            .IsEqualTo(string.Empty);
        await Assert.That(TypeRules.DartCoreTypeIdentifiers.Count).IsEqualTo(5);
        foreach (var name in TypeRules.DartCoreTypeIdentifiers)
        {
            await Assert.That(Repository.SpecText).Contains($"`{name}`");
        }
    }

    [Test]
    public async Task EveryReservedTypeNameIsRefusedAsTheNameOfATypeParameter()
    {
        var names = TypeRules
            .CoreTypeNames.Concat(TypeRules.DartBuiltInTypeNames)
            .Order(StringComparer.Ordinal)
            .ToList();
        var wrong = new List<string>();
        foreach (var name in names)
        {
            var findings = Checker.Check(Catalog([Template("Holder", $"\"{name}\"", ("value", "int32"))]));
            if (
                string.Join(",", findings.Select(f => $"{f.Path} {f.Code}"))
                != "/types/0/parameters/0 reserved-type-parameter-name"
            )
            {
                wrong.Add(name);
            }
        }

        await Assert.That(names.Count).IsEqualTo(99);
        await Assert.That(Joined(wrong)).IsEqualTo(string.Empty);
    }

    [Test]
    [Arguments("T")]
    [Arguments("TKey")]
    [Arguments("Item")]
    [Arguments("Key2")]
    public async Task AnOrdinaryTypeParameterNameIsAccepted(string name)
    {
        var findings = Checker.Check(Catalog([Template("Holder", $"\"{name}\"", ("value", name))]));

        await Assert.That(Joined(findings)).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task TheSpecListsExactlyTheReservedTypeNamesOfTheTool()
    {
        var spec = Repository.SpecText;
        var start = spec.IndexOf("The list: ", StringComparison.Ordinal);
        var end = spec.IndexOf(". The format", start, StringComparison.Ordinal);
        var listed = ListedName().Matches(spec[start..end]).Select(m => m.Groups[1].Value).ToList();

        await Assert.That(start).IsGreaterThan(0);
        await Assert.That(end).IsGreaterThan(start);
        await Assert
            .That(string.Join(",", listed))
            .IsEqualTo(string.Join(",", TypeRules.CoreTypeNames.Order(StringComparer.Ordinal)));
        await Assert.That(listed).Contains("Null");
        await Assert.That(listed).Contains("Never");
    }

    [Test]
    public async Task TheRichCatalogHasADescriptionWithMarkupCharactersAsATestInputForGenerators()
    {
        var description = (string)Type(Rich(), "Tick")["description"]!;

        await Assert.That(description).Contains("</summary>");
        await Assert.That(description).Contains("<include file='x' path='y'/>");
        await Assert.That(description).Contains("&&");
        await Assert.That(Joined(Checker.Check(Rich().ToJsonString()))).IsEqualTo(string.Empty);
        await Assert.That(Repository.SpecText).Contains("`&amp;`");
    }

    // ---- OT-CAT-004: closed uses

    [Test]
    public async Task TheObjectCatalogListsTheClosedUsesOfTheObjectVectorsThatNoMemberNames()
    {
        var objects = JsonNode.Parse(Repository.Catalogs["objects.catalog.json"])!.AsObject();
        var templates = objects["types"]!
            .AsArray()
            .Where(t => t!["parameters"] is not null)
            .Select(t => (string)t!["name"]!)
            .ToHashSet(StringComparer.Ordinal);
        var named = objects["types"]!
            .AsArray()
            .SelectMany(t => t!["members"]?.AsArray() ?? [])
            .Select(m => (string?)m!["type"])
            .OfType<string>()
            .SelectMany(e => ClosedGenerics(e, templates))
            .ToHashSet(StringComparer.Ordinal);
        var vectorText = await File.ReadAllTextAsync(Path.Combine(Root, "vectors", "objects.json"))
            .ConfigureAwait(false);
        var vectors = JsonNode.Parse(vectorText)!["cases"]!
            .AsArray()
            .Select(c => (string?)c!["slot"])
            .OfType<string>()
            .SelectMany(e => ClosedGenerics(e, templates))
            .Where(use => !named.Contains(use))
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToList();
        var listed = objects["closedUses"]!.AsArray().Select(u => (string)u!).ToList();

        await Assert.That(string.Join(",", listed)).IsEqualTo("Page<Flat5>,Page<int32>,Page<string>");
        await Assert.That(string.Join(",", listed)).IsEqualTo(string.Join(",", vectors));
    }

    private static IEnumerable<string> ClosedGenerics(string text, IReadOnlySet<string> templates)
    {
        var expression = TypeExpressions.TryParse(text, out _);
        return expression is null ? [] : ClosedGenerics(expression, templates);
    }

    private static IEnumerable<string> ClosedGenerics(TypeExpr expression, IReadOnlySet<string> templates)
    {
        var children = expression switch
        {
            ListExpr l => [l.Item],
            MapExpr m => [m.Value],
            NullableExpr n => [n.Inner],
            NamedExpr named => named.Args,
            _ => [],
        };
        IEnumerable<string> own =
            expression is NamedExpr { Args.Count: > 0 } use && templates.Contains(use.Name) ? [use.Text] : [];
        return own.Concat(children.SelectMany(c => ClosedGenerics(c, templates)));
    }

    [Test]
    public async Task TheRichCatalogListsClosedUsesThatNothingElseNames()
    {
        var rich = Rich();
        var listed = rich["closedUses"]!.AsArray().Select(u => (string)u!).ToList();
        var templates = rich["types"]!
            .AsArray()
            .Where(t => t!["parameters"] is not null)
            .Select(t => (string)t!["name"]!)
            .ToHashSet(StringComparer.Ordinal);
        var named = rich["types"]!
            .AsArray()
            .SelectMany(t => t!["members"]?.AsArray() ?? [])
            .Select(m => (string?)m!["type"])
            .OfType<string>()
            .Concat(rich["services"]!.AsArray().SelectMany(Frames))
            .SelectMany(e => ClosedGenerics(e, templates))
            .ToHashSet(StringComparer.Ordinal);

        await Assert.That(listed.Count).IsGreaterThan(0);
        await Assert.That(Joined(listed.Where(named.Contains))).IsEqualTo(string.Empty);
    }

    private static string ClosedUsesCatalog(IEnumerable<string> uses) =>
        Catalog([
                Template("Pair", "\"A\",\"B\"", ("first", "A"), ("second", "B")),
                .. Enumerable.Range(0, 32).Select(i => Obj($"Ty{i}", ("a", "int32"))),
            ])
            .Replace(
                "\"services\":[]",
                $"\"services\":[],\"closedUses\":[{string.Join(",", uses.Select(u => $"\"{u}\""))}]",
                StringComparison.Ordinal
            );

    // a number no double and no decimal holds, in an array the schema checks for unique items
    private const string HUGE_NUMBER_CATALOG =
        """{"format":"1.0","info":{"title":"Notes","version":"1.0"},"types":[{"name":"Note","entry":"object","members":[{"name":"id","type":"uuid","position":0}]}],"services":[{"id":"notes","hubs":[],"operations":[{"name":"Get","pattern":"get/{id}","shape":"unary","method":"GET","transports":["rest"],"parameters":[{"name":"id","type":"uuid"}],"response":"Note","problems":[1e999999,404]}]}]}""";

    public static IEnumerable<string> BadDocuments() =>
        [
            "huge-number-in-a-uniqueItems-array",
            "position-past-int32",
            "union-tag-past-int32",
            "two-templates-with-one-name",
            "lone-surrogate-member-name",
            "invalid-utf8",
            "too-deep",
        ];

    // a catalog the checks refuse for its unknown key, exactly `depth` levels deep: the root is level 1
    private static byte[] CatalogNestedAt(int depth) =>
        Encoding.UTF8.GetBytes(
            "{\"format\":\"1.0\",\"extra\":"
                + string.Concat(Enumerable.Repeat("{\"x\":", depth - 1))
                + "1"
                + new string('}', depth - 1)
                + "}"
        );

    [Test]
    [MethodDataSource(nameof(BadDocuments))]
    public async Task TheFileModeRefusesABadDocumentWithAFindingNotACrash(string kind)
    {
        var rich = await File.ReadAllBytesAsync(Path.Combine(Root, "conformance", "catalog", "rich.catalog.json"))
            .ConfigureAwait(false);
        var text = Encoding.UTF8.GetString(rich);
        var bytes = kind switch
        {
            "huge-number-in-a-uniqueItems-array" => Encoding.UTF8.GetBytes(HUGE_NUMBER_CATALOG),
            "position-past-int32" => Encoding.UTF8.GetBytes(PositionDocument("2147483648")),
            "union-tag-past-int32" => Encoding.UTF8.GetBytes(UnionTagDocument("2147483648")),
            "two-templates-with-one-name" => Encoding.UTF8.GetBytes(
                Catalog([Template("Page", "\"T\"", ("items", "list<T>")), Template("Page", "\"T\"", ("n", "int32"))])
            ),
            "lone-surrogate-member-name" => Encoding.UTF8.GetBytes(
                text.Replace("\"name\": \"maybeValue\"", "\"\\ud800\": 1", StringComparison.Ordinal)
            ),
            "invalid-utf8" => [.. Encoding.UTF8.GetBytes("{\"a\":\""), 0xED, 0xA0, 0x80, .. "\"}"u8],
            _ => Encoding.UTF8.GetBytes(new string('[', 300) + new string(']', 300)),
        };
        var directory = Directory.CreateTempSubdirectory("ot-catalogcheck-file-");
        try
        {
            var path = Path.Combine(directory.FullName, "bad.catalog.json");
            await File.WriteAllBytesAsync(path, bytes).ConfigureAwait(false);

            var result = await RunFileModeAsync(path, null).ConfigureAwait(false);

            await Assert.That(result.ExitCode).IsEqualTo(1).Because(kind);
            await Assert.That(result.Error).IsEqualTo(string.Empty).Because(kind);
            await Assert.That(result.Output).Contains("catalog-check: ").Because(kind);
            await Assert.That(result.Output).DoesNotContain(directory.FullName).Because(kind);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    // A catalog nested within the depth limit of 256 gets the findings its content deserves, past or at the 64 levels of
    // the schema engine's own reader: the same output as the same catalog with a shallow value, and no refusal for depth.
    [Test]
    [Arguments(64)]
    [Arguments(65)]
    [Arguments(100)]
    [Arguments(255)]
    [Arguments(256)]
    public async Task FileModeGivesANestedCatalogTheFindingsOfAShallowOne(int depth)
    {
        var directory = Directory.CreateTempSubdirectory("ot-catalogcheck-nested-");
        try
        {
            var shallowPath = Path.Combine(directory.FullName, "shallow.catalog.json");
            var deepPath = Path.Combine(directory.FullName, "deep.catalog.json");
            await File.WriteAllBytesAsync(shallowPath, CatalogNestedAt(2)).ConfigureAwait(false);
            await File.WriteAllBytesAsync(deepPath, CatalogNestedAt(depth)).ConfigureAwait(false);

            var shallow = await RunFileModeAsync(shallowPath, null).ConfigureAwait(false);
            var deep = await RunFileModeAsync(deepPath, null).ConfigureAwait(false);

            await Assert.That(shallow.Output).Contains("/extra");
            await Assert.That(deep.ExitCode).IsEqualTo(1);
            await Assert.That(deep.Error).IsEqualTo(string.Empty);
            await Assert.That(deep.Output).IsEqualTo(shallow.Output);
            await Assert.That(deep.Output).DoesNotContain("maximum configured depth");
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Test]
    [Arguments("{\"$ref\":\"https://example.invalid/never.json\"}", "the schema text does not compile")]
    [Arguments("{\"pattern\":\"\\udc00\"}", "the schema text does not compile")]
    [Arguments("{\"properties\":{\"\\ud800\":{}}}", "the schema text does not compile")]
    [Arguments("{\"enum\":[\"\\ud800\"]}", "the schema text does not compile")]
    // a schema whose references loop: it is evaluated once for each level of the document, so it is refused when read
    [Arguments("{\"$ref\":\"#\"}", "its references loop")]
    [Arguments("{\"allOf\":[{\"$ref\":\"#\"}]}", "its references loop")]
    [Arguments("{\"$defs\":{\"a\":{\"$ref\":\"#/$defs/a\"}},\"$ref\":\"#/$defs/a\"}", "its references loop")]
    public async Task FileModeWithASchemaThatCannotBeUsedExitsOneWithAMessage(string schemaText, string expectedMessage)
    {
        var result = await RunFileModeAsync(
                Path.Combine(Root, "conformance", "catalog", "minimal.catalog.json"),
                schemaText
            )
            .ConfigureAwait(false);

        await Assert.That(result.ExitCode).IsEqualTo(1);
        await Assert.That(result.Error).Contains(expectedMessage);
        await Assert.That(result.Error).DoesNotContain("Unhandled exception");
        await Assert.That(result.Output).IsEqualTo(string.Empty);
    }

    // A schema that is larger than the limit is refused before the engine reads it: a long chain of references
    // overflows the stack of the engine's compiler, which no handler catches.
    public static IEnumerable<(string Name, string Text)> SchemasOverTheSizeLimit() =>
        [
            ("padding", "{}" + new string(' ', SuppliedSchema.MAX_BYTES)),
            (
                "a chain of 20,000 allOf links to references",
                "{\"$ref\":\"#/$defs/d0\",\"$defs\":{"
                    + string.Concat(
                        Enumerable
                            .Range(0, 20_000)
                            .Select(i => $"\"d{i}\":{{\"allOf\":[{{\"$ref\":\"#/$defs/d{i + 1}\"}}]}},")
                    )
                    + "\"d20000\":{}}}"
            ),
        ];

    public static IEnumerable<string> SchemaNamesOverTheSizeLimit() => SchemasOverTheSizeLimit().Select(s => s.Name);

    [Test]
    [MethodDataSource(nameof(SchemaNamesOverTheSizeLimit))]
    public async Task FileModeWithASchemaOverTheSizeLimitExitsOneWithAMessage(string name)
    {
        var text = SchemasOverTheSizeLimit().Single(s => s.Name == name).Text;

        var result = await RunFileModeAsync(Path.Combine(Root, "conformance", "catalog", "minimal.catalog.json"), text)
            .ConfigureAwait(false);

        await Assert.That(result.ExitCode).IsEqualTo(1).Because(name);
        await Assert.That(result.Error).Contains("the schema text does not compile").Because(name);
        await Assert.That(result.Error).Contains("bytes and the most is").Because(name);
        await Assert.That(result.Error).DoesNotContain("Unhandled exception").Because(name);
        await Assert.That(result.Output).IsEqualTo(string.Empty).Because(name);
    }

    // A schema that accepts a document the catalog rules cannot read gives the findings of the packed schema, as
    // the default checker does, and never a crash in the rules.
    [Test]
    [Arguments("{}", "{}")]
    [Arguments("true", "{}")]
    [Arguments("{}", "[]")]
    [Arguments("true", "null")]
    [Arguments("true", "{\"format\":\"1.0\"}")]
    [Arguments("{\"type\":\"object\"}", "{\"format\":\"1.0\",\"types\":7}")]
    public async Task FileModeWithAPermissiveSchemaGivesTheFindingsOfThePackedSchemaNotACrash(
        string schemaText,
        string catalogText
    )
    {
        var directory = Directory.CreateTempSubdirectory("ot-catalogcheck-permissive-");
        try
        {
            var catalog = Path.Combine(directory.FullName, "doc.catalog.json");
            await File.WriteAllTextAsync(catalog, catalogText).ConfigureAwait(false);

            var withSchema = await RunFileModeAsync(catalog, schemaText).ConfigureAwait(false);
            var packed = await RunFileModeAsync(catalog, null).ConfigureAwait(false);

            await Assert.That(withSchema.ExitCode).IsEqualTo(1);
            await Assert.That(withSchema.Error).IsEqualTo(string.Empty);
            await Assert.That(withSchema.Output).Contains("catalog-check: ");
            await Assert.That(withSchema.Output).IsEqualTo(packed.Output);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    // A pattern that takes exponential time (a counted repeat of a group) is refused in a schema a caller gives: the tool exits 1
    // with the message, as for any schema it cannot use.
    [Test]
    public async Task FileModeWithASchemaWhosePatternTakesExponentialTimeExitsOneWithAMessage()
    {
        var directory = Directory.CreateTempSubdirectory("ot-catalogcheck-pattern-");
        try
        {
            var catalog = Path.Combine(directory.FullName, "doc.catalog.json");
            await File.WriteAllTextAsync(catalog, "{\"x\":\"" + new string('a', 5000) + "!\"}").ConfigureAwait(false);

            var result = await RunFileModeAsync(
                    catalog,
                    "{\"properties\":{\"x\":{\"pattern\":\"^(a{1,1000}){1,1000}$\"}}}"
                )
                .ConfigureAwait(false);

            await Assert.That(result.ExitCode).IsEqualTo(1);
            await Assert.That(result.Error).Contains("repeats a group a counted number of times");
            await Assert.That(result.Error).DoesNotContain("Unhandled exception");
            await Assert.That(result.Output).IsEqualTo(string.Empty);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private sealed record ToolRun(int ExitCode, string Output, string Error);

    // Runs `CatalogCheck file <catalog> [--schema <file with schemaText>]` as a process. Both streams are read at
    // once (a tool that fills one pipe while the test waits on the other would hang) and the process is bounded:
    // a tool that does not end is a failure of the test, never a wait without end.
    private static async Task<ToolRun> RunFileModeAsync(string catalogPath, string? schemaText)
    {
        var directory = Directory.CreateTempSubdirectory("ot-catalogcheck-schema-");
        try
        {
            var tool = Path.Combine(AppContext.BaseDirectory, "CatalogCheck.dll");
            var startInfo = new ProcessStartInfo("dotnet")
            {
                ArgumentList = { tool, "file", catalogPath },
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            if (schemaText is not null)
            {
                var schema = Path.Combine(directory.FullName, "supplied.schema.json");
                await File.WriteAllTextAsync(schema, schemaText).ConfigureAwait(false);
                startInfo.ArgumentList.Add("--schema");
                startInfo.ArgumentList.Add(schema);
            }

            using var process = Process.Start(startInfo)!;
            var outputTask = process.StandardOutput.ReadToEndAsync();
            var errorTask = process.StandardError.ReadToEndAsync();
            try
            {
                await Task.WhenAll(outputTask, errorTask, process.WaitForExitAsync())
                    .WaitAsync(ToolTimeout)
                    .ConfigureAwait(false);
                return new ToolRun(
                    process.ExitCode,
                    await outputTask.ConfigureAwait(false),
                    await errorTask.ConfigureAwait(false)
                );
            }
            catch (TimeoutException)
            {
                process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync().ConfigureAwait(false);
                throw new InvalidOperationException(
                    "CatalogCheck did not end within "
                        + ToolTimeout
                        + " for the schema "
                        + (schemaText is null ? "(packed)" : schemaText[..Math.Min(80, schemaText.Length)])
                );
            }
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static string WideDefault(string kind, string value) =>
        Regex.Replace(
            Repository.Catalogs["client-defaults.catalog.json"],
            """("name": "wide",\s*"type": )"int128"(,\s*"position": 8,\s*"clientDefault": )0""",
            "${1}\"" + kind + "\"${2}" + value,
            RegexOptions.None,
            TimeSpan.FromSeconds(5)
        );

    [Test]
    [Arguments("int128", "170141183460469231731687303715884105727", "")]
    [Arguments("int128", "-170141183460469231731687303715884105728", "")]
    [Arguments("int128", "79228162514264337593543950336", "")]
    [Arguments("int128", "170141183460469231731687303715884105728", "client-default-range")]
    [Arguments("int128", "-170141183460469231731687303715884105729", "client-default-range")]
    [Arguments("uint128", "340282366920938463463374607431768211455", "")]
    [Arguments("uint128", "340282366920938463463374607431768211456", "client-default-range")]
    [Arguments("uint128", "-1", "client-default-range")]
    public async Task AnInt128OrUint128ClientDefaultIsJudgedByTheRangeOfItsKindNotRefusedAsANumber(
        string kind,
        string value,
        string expected
    )
    {
        var text = WideDefault(kind, value);
        var findings = Checker.Check(text);
        var viaValidator = new SpecValidator(new ValidationOptions { IncludeLineColumn = false }).Validate(text);

        await Assert
            .That(string.Join("\n", viaValidator.Findings.Select(f => f.Code + "@" + f.Path)))
            .IsEqualTo(string.Join("\n", findings.Select(f => f.Code + "@" + f.Path)));
        await Assert
            .That(string.Join("\n", findings.Select(f => f.Code + "@" + f.Path)))
            .IsEqualTo(expected.Length == 0 ? string.Empty : expected + "@/types/3/members/8/clientDefault")
            .Because(kind + " " + value);
    }

    private static string PositionDocument(string value) =>
        Catalog([Obj("T", ("a", "int32"))])
            .Replace("\"position\":0", "\"position\":" + value, StringComparison.Ordinal);

    // a member with an explicit order: its position is its rank, so the document is valid whatever the order is
    private static string OrderDocument(string value) =>
        Catalog([Obj("T", ("a", "int32"))])
            .Replace("\"position\":0", "\"position\":0,\"order\":" + value, StringComparison.Ordinal);

    private static string UnionTagDocument(string value) =>
        Catalog([
            """{"name":"Circle","entry":"object","parent":"Shape","members":[]}""",
            """{"name":"Shape","entry":"union","cases":[{"id":"circle","type":"Circle","tag":"""
                + value
                + """},{"id":"square","type":"Square","tag":1}]}""",
            """{"name":"Square","entry":"object","parent":"Shape","members":[]}""",
        ]);

    [Test]
    [Arguments("position", "2147483647", "invalid-position")]
    [Arguments("position", "2147483648", "invalid-position")]
    [Arguments("position", "18446744073709551616", "invalid-position")]
    [Arguments("tag", "2147483647", "union-tag")]
    [Arguments("tag", "2147483648", "union-tag")]
    [Arguments("tag", "18446744073709551616", "union-tag")]
    [Arguments("order", "2147483647", "")]
    [Arguments("order", "2147483648", "")]
    [Arguments("order", "18446744073709551616", "")]
    public async Task AnIntegerPastInt32InPositionOrderOrTagIsJudgedByTheRulesNotACrashOnEveryEntryPoint(
        string key,
        string value,
        string expected
    )
    {
        var text = key switch
        {
            "position" => PositionDocument(value),
            "order" => OrderDocument(value),
            _ => UnionTagDocument(value),
        };
        var bytes = Encoding.UTF8.GetBytes(text);
        var catalogOnly = new SpecValidator(new ValidationOptions { Kind = DocumentKind.Catalog });
        var merged = new SpecValidator(new ValidationOptions { Kind = DocumentKind.Merged });
        var results = new Dictionary<string, IReadOnlyList<Finding>>
        {
            ["CatalogChecker(string)"] = Checker.Check(text),
            ["CatalogChecker(bytes)"] = Checker.Check(bytes.AsSpan()),
            ["CatalogChecker(stream)"] = Checker.Check(new MemoryStream(bytes)),
            ["SpecValidator(string)"] = new SpecValidator().Validate(text).Findings,
            ["SpecValidator(bytes)"] = new SpecValidator().Validate(bytes.AsSpan()).Findings,
            ["SpecValidator(stream)"] = new SpecValidator().Validate(new MemoryStream(bytes)).Findings,
            ["SpecValidator(Catalog)"] = catalogOnly.Validate(text).Findings,
            ["SpecValidator(Merged)"] = merged.Validate(text).Findings,
        };

        foreach (var (entry, findings) in results)
        {
            if (expected.Length == 0)
            {
                await Assert.That(findings.Select(f => f.Code)).IsEmpty().Because(entry);
            }
            else
            {
                await Assert.That(findings.Select(f => f.Code)).Contains(expected).Because(entry);
            }
        }
    }

    private const string BIG = "79228162514264337593543950336";

    private static string TwoWide(string key) => "[{\"" + key + "\":" + BIG + "},{\"" + key + "\":" + BIG + "}]";

    [Test]
    [Arguments("closedUses", "\"closedUses\":{0}", "clientDefault")]
    [Arguments("an escaped key", "\"closedUses\":{0}", "cl\\u0069entDefault")]
    [Arguments("roles", "\"security\":{{\"roles\":{0}}}", "clientDefault")]
    public async Task AWideIntegerWhereEqualObjectsAreComparedIsRefusedAtTheDocumentNotACrash(
        string where,
        string template,
        string key
    )
    {
        var text =
            "{\"format\":\"1.0\",\"info\":{\"title\":\"t\",\"version\":\"1.0\"},\"types\":[],\"services\":[],"
            + string.Format(CultureInfo.InvariantCulture, template, TwoWide(key))
            + "}";

        var fromText = Checker.Check(text);
        var fromBytes = Checker.Check(Encoding.UTF8.GetBytes(text).AsSpan());
        var viaValidator = new SpecValidator().Validate(text).Findings;
        var merge = MergedDocumentRules.CheckCatalogMerge([text]);

        foreach (
            var (findings, path) in new[]
            {
                (fromText, string.Empty),
                (fromBytes, string.Empty),
                (viaValidator, string.Empty),
                (merge, "/0"),
            }
        )
        {
            await Assert.That(findings.Count).IsEqualTo(1).Because(where);
            await Assert.That(findings[0].Code).IsEqualTo("schema").Because(where);
            await Assert.That(findings[0].Path).IsEqualTo(path).Because(where);
        }
    }

    [Test]
    public async Task AWideIntegerNestedInAClientDefaultOrInAnotherMemberKeyIsRefused()
    {
        var nested = Catalog([
            Obj("T", ("m", "int128"))
                .Replace(
                    "\"position\":0",
                    "\"position\":0,\"clientDefault\":{\"clientDefault\":" + BIG + "}",
                    StringComparison.Ordinal
                ),
        ]);

        var findings = Checker.Check(nested);

        await Assert.That(findings.Count).IsEqualTo(1);
        await Assert.That(findings[0].Path).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task AnEscapedClientDefaultKeyAtTheMemberIsTheSameKeyAndIsJudgedByRange()
    {
        var max = "170141183460469231731687303715884105727";
        var text = WideDefault("int128", max)
            .Replace("\"clientDefault\": " + max, "\"cl\\u0069entDefault\": " + max, StringComparison.Ordinal);

        await Assert.That(Checker.Check(text)).IsEmpty();
    }

    [Test]
    [Arguments("int128", "170141183460469231731687303715884105727")]
    [Arguments("uint128", "340282366920938463463374607431768211455")]
    public async Task MergingAndComparingACatalogWithAWideClientDefaultIsAccepted(string kind, string value)
    {
        var text = WideDefault(kind, value);

        await Assert.That(Checker.Check(text)).IsEmpty();
        await Assert.That(MergedDocumentRules.CheckCatalogMerge([text, text])).IsEmpty();
        await Assert.That(MergedDocumentRules.CheckCatalogDrift(text, text)).IsEmpty();
    }

    [Test]
    public async Task NoNumberComparingKeywordAppliesWhereTheGateLetsAWideIntegerThrough()
    {
        // the gate lets an integer past a decimal through only as /types/N/members/M/clientDefault; the schema keywords
        // that read a number as a decimal (uniqueItems, const, enum, multipleOf, the bounds) must never reach that value
        var root = JsonNode.Parse(Repository.SchemaText)!.AsObject();
        string[] numberKeywords =
        [
            "uniqueItems",
            "const",
            "enum",
            "multipleOf",
            "minimum",
            "maximum",
            "exclusiveMinimum",
            "exclusiveMaximum",
        ];

        List<JsonObject> Applying(JsonObject schema, int depth = 0)
        {
            var all = new List<JsonObject> { schema };
            if (depth > 16)
            {
                return all;
            }

            if (schema["$ref"] is JsonValue reference)
            {
                var name = reference.GetValue<string>()["#/$defs/".Length..];
                all.AddRange(Applying(root["$defs"]![name]!.AsObject(), depth + 1));
            }

            foreach (var keyword in new[] { "allOf", "anyOf", "oneOf" })
            {
                foreach (var branch in (schema[keyword] as JsonArray ?? []).OfType<JsonObject>())
                {
                    all.AddRange(Applying(branch, depth + 1));
                }
            }

            foreach (var keyword in new[] { "if", "then", "else" })
            {
                if (schema[keyword] is JsonObject branch)
                {
                    all.AddRange(Applying(branch, depth + 1));
                }
            }

            return all;
        }

        List<JsonObject> Property(List<JsonObject> at, string name) =>
            [.. at.SelectMany(s => s["properties"]?[name] is JsonObject child ? Applying(child) : [])];
        List<JsonObject> Items(List<JsonObject> at) =>
            [.. at.SelectMany(s => s["items"] is JsonObject child ? Applying(child) : [])];
        bool HasKeyword(JsonNode? node) =>
            node switch
            {
                JsonObject o => o.Any(p => numberKeywords.Contains(p.Key) || HasKeyword(p.Value)),
                JsonArray a => a.Any(HasKeyword),
                _ => false,
            };

        var rootLevel = Applying(root);
        var types = Property(rootLevel, "types");
        var typeEntries = Items(types);
        var members = Property(typeEntries, "members");
        var memberObjects = Items(members);
        var clientDefault = Property(memberObjects, "clientDefault");

        // the containers of the value must not compare their items or themselves as numbers
        var containers = rootLevel.Concat(types).Concat(typeEntries).Concat(members).Concat(memberObjects);
        var violations = containers
            .Where(s => s["uniqueItems"]?.GetValue<bool>() == true || s["const"] is not null || s["enum"] is not null)
            .Select(s => s.ToJsonString())
            .Concat(clientDefault.Where(HasKeyword).Select(s => s.ToJsonString()))
            .ToList();

        // a keyword that applies a schema to the value through a path this guard does not follow would hide a violation
        string[] notWalked =
        [
            "not",
            "patternProperties",
            "dependentSchemas",
            "dependencies",
            "contains",
            "prefixItems",
            "additionalItems",
            "unevaluatedItems",
            "unevaluatedProperties",
            "propertyNames",
            "$dynamicRef",
            "$recursiveRef",
        ];
        violations.AddRange(
            containers
                .Concat(clientDefault)
                .Where(s => notWalked.Any(s.ContainsKey) || s["additionalProperties"] is JsonObject)
                .Select(s => "a keyword this guard does not walk: " + s.ToJsonString())
        );

        await Assert.That(clientDefault.Count).IsGreaterThan(0);
        await Assert.That(memberObjects.Count).IsGreaterThan(0);
        await Assert.That(string.Join("\n", violations)).IsEqualTo(string.Empty);
    }

    [Test]
    [Arguments("Page", "list<T>", "int32")]
    [Arguments("Slot", "T", "string")]
    public async Task TwoTemplatesWithOneNameAreADuplicateTypeNameNotACrash(
        string name,
        string firstMember,
        string secondMember
    )
    {
        var text = Catalog([
            Template(name, "\"T\"", ("items", firstMember)),
            Template(name, "\"T\"", ("n", secondMember)),
        ]);

        var fromText = Checker.Check(text);
        var fromBytes = Checker.Check(Encoding.UTF8.GetBytes(text).AsSpan());

        await Assert.That(fromText.Select(f => f.Code)).Contains("duplicate-type-name");
        await Assert.That(fromBytes.Select(f => f.Code)).Contains("duplicate-type-name");
    }

    [Test]
    public async Task ATemplateThatRepeatsAParameterNameIsAFindingNotACrashWhenItIsUsed()
    {
        var text = Catalog([Template("Pair", "\"A\",\"A\"", ("first", "A")), Obj("Use", ("p", "Pair<int32,string>"))]);

        var findings = Checker.Check(text);

        await Assert.That(findings.Select(f => f.Code)).Contains("duplicate-parameter");
    }

    private static string NestedNullable(int depth) =>
        string.Concat(Enumerable.Repeat("nullable<", depth)) + "int32" + new string('>', depth);

    [Test]
    public async Task AChainOfNestedNullablesIsOneFindingAtItsSiteNotOnePerLevel()
    {
        var findings = Checker.Check(Catalog([Obj("Box", ("v", NestedNullable(30)))]));

        var nested = findings.Where(f => f.Code == "nested-nullable").ToList();
        await Assert.That(nested.Count).IsEqualTo(1);
        await Assert.That(nested[0].Path).IsEqualTo("/types/0/members/0/type");
        await Assert.That(nested[0].Message).StartsWith("'" + NestedNullable(30) + "'");
        await Assert.That(findings.Count).IsEqualTo(1);
    }

    [Test]
    public async Task EachSiteOfANestedNullableChainReportsOnce()
    {
        var members = Enumerable.Range(0, 200).Select(i => ($"m{i}", $"list<{NestedNullable(30)}>")).ToArray();

        var findings = Checker.Check(Catalog([Obj("Box", members)]));

        await Assert.That(findings.Count(f => f.Code == "nested-nullable")).IsEqualTo(200);
    }

    [Test]
    [Arguments(1024, 0)]
    [Arguments(1025, 1)]
    public async Task AtMostAThousandAndTwentyFourClosedUsesAreAccepted(int count, int faults)
    {
        var uses = Enumerable
            .Range(0, 33)
            .SelectMany(i => Enumerable.Range(0, 32).Select(j => $"Pair<Ty{i % 32},Ty{j}>"))
            .Distinct(StringComparer.Ordinal)
            .Append("Pair<Ty0,uuid>")
            .Append("Pair<Ty1,uuid>")
            .Order(StringComparer.Ordinal)
            .Take(count)
            .ToList();

        var findings = Checker.Check(ClosedUsesCatalog(uses));

        await Assert.That(uses.Count).IsEqualTo(count);
        await Assert.That(findings.Count).IsEqualTo(faults);
        if (faults > 0)
        {
            await Assert.That(findings.Single().Code).IsEqualTo("schema");
        }
    }

    private static string WithClosedUses(string catalog, params string[] uses) =>
        catalog.Replace(
            "\"services\":[]",
            $"\"services\":[],\"closedUses\":[{string.Join(",", uses.Select(u => $"\"{u}\""))}]",
            StringComparison.Ordinal
        );

    private static string[] RedundancyTypes(params (string Name, string Type)[] holder) =>
        [
            Template("Page", "\"T\"", ("items", "list<T>")),
            Template("Outer", "\"T\"", ("page", "Page<T>")),
            Template("Chain", "\"T\"", ("next", "nullable<Chain<T>>"), ("value", "T")),
            Template("Ping", "\"T\"", ("pong", "Pong<T>")),
            Template("Pong", "\"T\"", ("ping", "nullable<Ping<T>>")),
            Obj("Holder", holder),
        ];

    [Test]
    [Arguments("Page<int32>", "int32", 0)]
    [Arguments("Page<string>", "int32", 0)]
    [Arguments("Chain<int32>", "int32", 0)]
    [Arguments("Ping<int32>", "int32", 0)]
    [Arguments("Page<int32>", "Page<int32>", 1)]
    [Arguments("Page<int32>", "list<Page<int32>>", 1)]
    [Arguments("Page<int32>", "nullable<Page<int32>>", 1)]
    [Arguments("Page<int32>", "Outer<int32>", 1)]
    [Arguments("Page<int32>", "Page<Page<int32>>", 1)]
    [Arguments("Outer<int32>", "Page<Outer<int32>>", 1)]
    [Arguments("Chain<int32>", "Chain<int32>", 1)]
    [Arguments("Chain<int32>", "Chain<string>", 0)]
    public async Task AClosedUseThatAMemberNamesOrClosingReachesIsRedundant(string listed, string member, int faults)
    {
        var text = WithClosedUses(Catalog(RedundancyTypes(("value", member))), listed);

        var findings = Checker.Check(text);

        await Assert
            .That(Joined(findings.Select(f => $"{f.Path} {f.Code}")))
            .IsEqualTo(faults == 0 ? string.Empty : "/closedUses/0 redundant-closed-use");
    }

    [Test]
    [Arguments("Page<Page<int32>>", "Page<int32>", 1)]
    [Arguments("Outer<int32>", "Page<int32>", 1)]
    [Arguments("Ping<int32>", "Pong<int32>", 1)]
    [Arguments("Page<int32>", "Page<string>", 0)]
    [Arguments("Outer<int32>", "Outer<string>", 0)]
    public async Task AClosedUseThatAnotherEntryNamesOrReachesIsRedundant(string first, string second, int faults)
    {
        var uses = new[] { first, second }.Order(StringComparer.Ordinal).ToArray();
        var text = WithClosedUses(Catalog(RedundancyTypes(("value", "int32"))), uses);

        var findings = Checker.Check(text);

        var expected = faults == 0 ? "" : "/closedUses/1 redundant-closed-use";
        await Assert.That(uses[0]).IsEqualTo(first);
        await Assert.That(Joined(findings.Select(f => $"{f.Path} {f.Code}"))).IsEqualTo(expected);
    }

    [Test]
    public async Task AClosedUseThatTheRichCatalogAlreadyNamesIsRedundant()
    {
        var rich = Rich();
        rich["closedUses"] = new JsonArray("Chain<int32>", "Page<Survey>", "Pair<string,uuid>");

        var findings = Checker.Check(rich.ToJsonString());

        await Assert
            .That(Joined(findings.Select(f => $"{f.Path} {f.Code}")))
            .IsEqualTo("/closedUses/0 redundant-closed-use\n/closedUses/1 redundant-closed-use");
    }

    private static IEnumerable<string> Frames(JsonNode? service) =>
        service!["operations"]!
            .AsArray()
            .Concat(service["hubs"]!.AsArray().SelectMany(h => h!["operations"]!.AsArray()))
            .SelectMany(o =>
                new[] { (string?)o!["request"], (string?)o["response"] }.Where(e => e is not null).Select(e => e!)
            );

    private static bool Uses(IEnumerable<string> expressions, string kind) =>
        expressions.Any(e => TypeExpressions.TryParse(e, out _) is { } parsed && Contains(parsed, kind));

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

    [Test]
    public async Task EveryScenarioFileConformsToItsSchemaAndItsCatalogIsClean()
    {
        var folder = Path.Combine(Root, "conformance", "scenarios");
        var schema = CompiledSchema.FromText(
            await File.ReadAllTextAsync(Path.Combine(folder, "scenarios.schema.json")).ConfigureAwait(false)
        );
        var problems = new List<string>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var files = Directory
            .GetFiles(folder, "*.json")
            .Select(Path.GetFileName)
            .Where(n => n is not "scenarios.schema.json" && !n!.EndsWith(".catalog.json", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)
            .ToList();
        foreach (var name in files)
        {
            var text = await File.ReadAllTextAsync(Path.Combine(folder, name!)).ConfigureAwait(false);
            using var document = JsonDocument.Parse(text);
            if (!schema.IsValid(text, DocumentGate.DEFAULT_MAX_DEPTH))
            {
                problems.Add($"{name}: does not conform to scenarios.schema.json");
            }

            var root = JsonNode.Parse(text)!;
            if ((string)root["file"]! != name)
            {
                problems.Add($"{name}: its file member names another file");
            }

            foreach (var scenario in root["scenarios"]!.AsArray())
            {
                if (!ids.Add(name + "::" + (string)scenario!["id"]!))
                {
                    problems.Add($"{name}: the scenario id {scenario["id"]} is used twice");
                }
            }
        }

        var catalogText = await File.ReadAllTextAsync(Path.Combine(folder, "session.catalog.json"))
            .ConfigureAwait(false);
        problems.AddRange(Checker.Check(catalogText).Select(f => $"session.catalog.json: {f.Code} at {f.Path}"));

        await Assert.That(files.Count).IsGreaterThanOrEqualTo(10);
        await Assert.That(Joined(problems)).IsEqualTo(string.Empty);
    }
}
