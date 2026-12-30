// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Text.Json.Nodes;

namespace OpenTransport.Validation.Tests;

/// <summary>
/// The rules of mounts, routes and path parameters (OT-CAT-061, 062, 070 and 090): their findings as whole lists, and
/// their cost, which is that of the text of the catalog and never the number of the operations times the text around them.
/// </summary>
internal sealed class MountScaleTests
{
    private const int OPERATIONS = 2_000;

    /// <summary>
    /// What a longer text around the operations may add to the bytes of a check: some copies of the text itself (16 KB
    /// each) and of its parameter names. One composed route for each of the operations is 32 MB at the least.
    /// </summary>
    private const long MAX_EXTRA_BYTES = 16L * 1024 * 1024;

    private static string Operation(string name, string pattern, params string[] parameters)
    {
        var declared = string.Join(',', parameters.Select(p => $$"""{"name":"{{p}}","type":"string"}"""));
        return $$"""{"name":"{{name}}","pattern":"{{pattern}}","shape":"unary","method":"GET","transports":["rest","websocket","webtransport"],"parameters":[{{declared}}],"response":"Ack","problems":[]}""";
    }

    private static string Hub(string id, string pattern, params IEnumerable<string> operations) =>
        $$"""{"id":"{{id}}","pattern":"{{pattern}}","operations":[{{string.Join(',', operations)}}]}""";

    private static string Service(
        string id,
        string? pattern,
        string mount,
        IEnumerable<string> hubs,
        IEnumerable<string> operations
    )
    {
        var patternMember = pattern is null ? string.Empty : $"\"pattern\":\"{pattern}\",";
        return $$"""{"id":"{{id}}",{{patternMember}}"mount":"{{mount}}","hubs":[{{string.Join(',', hubs)}}],"operations":[{{string.Join(',', operations)}}]}""";
    }

    private static string Catalog(params IEnumerable<string> services) =>
        $$"""{"format":"1.0","info":{"title":"x","version":"1.0"},"types":[{"name":"Ack","entry":"object","members":[]}],"services":[{{string.Join(',', services)}}]}""";

    /// <summary>The whole findings of a catalog, in order: the pointer, the code and the message of each.</summary>
    private static string Check(string catalog) => string.Join("\n", new CatalogChecker().Check(catalog));

    private static ServiceRules RulesOf(string text)
    {
        var catalog = JsonNode.Parse(text)!.AsObject();
        var findings = new List<Finding>();
        var types = new TypeRules(CatalogModel.Read(catalog), findings);
        types.Run();
        return new ServiceRules(catalog, types, findings, 0);
    }

    /// <summary>The bytes that the rules of the services allocate, without the gate and the schema before them.</summary>
    private static long RuleBytes(string text)
    {
        var rules = RulesOf(text);
        var before = GC.GetAllocatedBytesForCurrentThread();
        rules.Run();
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    private static long MergeBytes(string fragment)
    {
        var before = GC.GetAllocatedBytesForCurrentThread();
        _ = MergedDocumentRules.CheckCatalogMerge([fragment, fragment]);
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    /// <summary>A pattern of about 8,000 characters, near the most of OT-CAT-071, whose segments are a literal or a parameter.</summary>
    private static string LongPattern(string head, bool isParameter) =>
        string.Join(
            '/',
            Enumerable.Range(0, 1_000).Select(i => isParameter ? "{" + $"{head}{i:0000}" + "}" : $"{head}{i:000000}")
        );

    [Test]
    public async Task ManyMountsAllocateInProportionToTheirNumber()
    {
        static string Mounts(int count) =>
            Catalog(
                Enumerable
                    .Range(0, count)
                    .Select(i =>
                        Service($"s{i}", $"s{i}", $"m{i}/" + new string('a', 200), [], [Operation("Ping", "ping")])
                    )
            );

        _ = RuleBytes(Mounts(10));
        var fewer = RuleBytes(Mounts(500));
        var more = RuleBytes(Mounts(1_000));

        // twice the mounts are twice the bytes, and four times when each mount is compared with every other one
        await Assert.That(more).IsLessThan(fewer * 3);
    }

    [Test]
    public async Task ManyRoutesBelowTheClientChannelOfTheLastOfManyHubsAllocateInProportionToTheirNumber()
    {
        static string Channels(int count) =>
            Catalog(
                Service(
                    "s",
                    "s",
                    "m",
                    Enumerable
                        .Range(0, count)
                        .Select(i => Hub($"h{i}", $"h{i}", Operation("Ping", "ping")))
                        .Append(
                            Hub(
                                "last",
                                "last",
                                Enumerable.Range(0, count).Select(i => Operation($"Op{i}", $"client/x{i}"))
                            )
                        ),
                    []
                )
            );

        _ = RuleBytes(Channels(10));
        var fewer = RuleBytes(Channels(500));
        var more = RuleBytes(Channels(1_000));

        await Assert.That(more).IsLessThan(fewer * 3);
    }

    [Test]
    [Arguments(false, "")] // each operation after the first is a duplicate of it
    [Arguments(true, "")]
    [Arguments(false, "o")] // each operation has its own route
    [Arguments(true, "o")] // and each has a finding, for the parameters it does not declare
    public async Task ALongServiceAndHubPatternAreReadOnceAndNotForEachOperation(bool isParameter, string operation)
    {
        string Routes(string service, string hub) =>
            Catalog(
                Service(
                    "s",
                    service,
                    "m",
                    [
                        Hub(
                            "h",
                            hub,
                            Enumerable
                                .Range(0, OPERATIONS)
                                .Select(i => Operation($"Op{i}", operation.Length == 0 ? string.Empty : operation + i))
                        ),
                    ],
                    []
                )
            );

        var brief = Routes(isParameter ? "{s}" : "s", isParameter ? "{h}" : "h");
        var lengthy = Routes(LongPattern("s", isParameter), LongPattern("h", isParameter));
        _ = RuleBytes(brief);

        await Assert.That(RuleBytes(lengthy) - RuleBytes(brief)).IsLessThan(MAX_EXTRA_BYTES);
    }

    [Test]
    public async Task TheLongParameterNameOfOneRouteIsNotReadAgainForEachDuplicateOfTheRoute()
    {
        static string Routes(string name) =>
            Catalog(
                Service(
                    "s",
                    "s",
                    "m",
                    [],
                    Enumerable
                        .Range(0, OPERATIONS)
                        .Select(i => Operation($"Op{i}", i == 0 ? $"{{{name}}}" : "{p}", i == 0 ? name : "p"))
                )
            );

        var brief = Routes("p");
        _ = RuleBytes(brief);

        await Assert.That(RuleBytes(Routes(new string('p', 8_190))) - RuleBytes(brief)).IsLessThan(MAX_EXTRA_BYTES);
    }

    [Test]
    public async Task TheParameterNamesOfAServiceAreReadOnceAndNotForEachHub()
    {
        static string Hubs(string service) =>
            Catalog(
                Service(
                    "s",
                    service,
                    "m",
                    Enumerable.Range(0, OPERATIONS).Select(i => Hub($"h{i}", $"h{i}/{{z}}", Operation("Ping", "ping"))),
                    []
                )
            );

        var brief = Hubs("{s}");
        _ = RuleBytes(brief);

        await Assert
            .That(RuleBytes(Hubs(LongPattern("s", isParameter: true))) - RuleBytes(brief))
            .IsLessThan(MAX_EXTRA_BYTES);
    }

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task TheNameOfAClientIsMadeOnceAndNotForEachOperation(bool inHub)
    {
        string Clients(string id)
        {
            var operations = Enumerable.Range(0, OPERATIONS).Select(i => Operation($"Op{i}", $"o{i}"));
            return Catalog(
                inHub ? Service("s", "s", "m", [Hub(id, "h", operations)], []) : Service(id, "s", "m", [], operations)
            );
        }

        var brief = Clients("i");
        _ = RuleBytes(brief);

        await Assert.That(RuleBytes(Clients(new string('i', 50_000))) - RuleBytes(brief)).IsLessThan(MAX_EXTRA_BYTES);
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task TheMergeOfTwoEqualFragmentsReadsTheTextAroundTheOperationsOnce(bool isParameter)
    {
        static string Fragment(string id, string service, string hub) =>
            Catalog(
                Service(
                    id,
                    service,
                    "m",
                    [Hub("h", hub, Enumerable.Range(0, OPERATIONS).Select(i => Operation($"Op{i}", $"o{i}")))],
                    []
                )
            );

        var brief = Fragment("s", "s", "h");
        var lengthy = Fragment(new string('s', 8_000), LongPattern("s", isParameter), LongPattern("h", isParameter));
        _ = MergeBytes(brief);

        await Assert.That(MergeBytes(lengthy) - MergeBytes(brief)).IsLessThan(MAX_EXTRA_BYTES);
        await Assert
            .That(string.Join("\n", MergedDocumentRules.CheckCatalogMerge([lengthy, lengthy])))
            .IsEqualTo(string.Empty);
    }

    // A structure with a node for each segment keeps about 330 bytes for each of two characters: 200 MB here. The base of this
    // guard is the text of the patterns, 1.2 MB. The memory of the process is measured, so no other test runs beside this one.
    [Test]
    [NotInParallel]
    public async Task TheRulesRetainNothingForEachSegmentOfAPattern()
    {
        var tail = string.Concat(Enumerable.Repeat("/a", 1_500));
        var rules = RulesOf(
            Catalog(
                Service("s", null, "m", [], Enumerable.Range(0, 200).Select(i => Operation($"Op{i}", $"o{i}{tail}")))
            )
        );

        var before = GC.GetTotalMemory(forceFullCollection: true);
        rules.Run();
        var retained = GC.GetTotalMemory(forceFullCollection: true) - before;
        GC.KeepAlive(rules);

        await Assert.That(retained).IsLessThan(16L * 1024 * 1024);
    }

    [Test]
    [Arguments("chat/session", "CHAT/SESSION", "CHAT/SESSION")]
    [Arguments("chat/session", "chat/session-ws", "chat/session-ws")]
    [Arguments("chat/session-ws", "chat/session", "chat/session-ws")]
    public async Task AMountThatCollidesWithAnEarlierOneIsRefused(string first, string second, string route)
    {
        var findings = Check(
            Catalog(
                Service("a", "a", first, [], [Operation("Ping", "ping")]),
                Service("b", "b", second, [], [Operation("Ping", "ping")])
            )
        );

        await Assert
            .That(findings)
            .IsEqualTo(
                $"/services/1/mount: duplicate-mount: the mount '{second}' collides with the mount '{first}' of /services/0 on the route '{route}', compared without regard to case: the server cannot route two services to one endpoint (OT-CAT-070)"
            );
    }

    [Test]
    public async Task AMountNamesTheFirstOfTheMountsItCollidesWith()
    {
        var findings = Check(
            Catalog(
                Service("a", "a", "x-ws", [], [Operation("Ping", "ping")]),
                Service("b", "b", "y", [], [Operation("Ping", "ping")]),
                Service("c", "c", "X", [], [Operation("Ping", "ping")]),
                Service("d", "d", "x", [], [Operation("Ping", "ping")])
            )
        );

        await Assert
            .That(findings)
            .IsEqualTo(
                """
                /services/2/mount: duplicate-mount: the mount 'X' collides with the mount 'x-ws' of /services/0 on the route 'X-ws', compared without regard to case: the server cannot route two services to one endpoint (OT-CAT-070)
                /services/3/mount: duplicate-mount: the mount 'x' collides with the mount 'X' of /services/2 on the route 'x', compared without regard to case: the server cannot route two services to one endpoint (OT-CAT-070)
                """
            );
    }

    [Test]
    [Arguments("api/items", "items", "api/items")]
    [Arguments("API/items", "ITEMS-ws", "API/items-ws")]
    public async Task AMountThatIsARestPathIsRefused(string mount, string operation, string route)
    {
        var findings = Check(Catalog(Service("a", "api", mount, [], [Operation("Ping", operation)])));

        await Assert
            .That(findings)
            .IsEqualTo(
                $"/services/0/mount: duplicate-mount: the route '{route}' of the session at '{mount}' is also the REST path of /services/0/operations/0, compared without regard to case (OT-CAT-070)"
            );
    }

    // {Abc} is no parameter, for its first letter is a capital, and {abc} is one: a text folded twice is another route than one folded once
    [Test]
    public async Task AMountIsFoldedOnceWhenItIsComparedWithARestPath()
    {
        var findings = Check(Catalog(Service("a", null, "{Abc}", [], [Operation("Ping", "{Abc}")])));

        await Assert
            .That(findings)
            .IsEqualTo(
                """
                /services/0/mount: duplicate-mount: the route '{Abc}' of the session at '{Abc}' is also the REST path of /services/0/operations/0, compared without regard to case (OT-CAT-070)
                /services/0/mount: invalid-pattern: '{Abc}' is not a relative path of literal segments with no leading or trailing '/' (OT-CAT-070)
                /services/0/operations/0/pattern: invalid-pattern: '{Abc}' is not a path pattern (OT-CAT-070)
                """
            );
    }

    [Test]
    public async Task ALeadingATrailingAndADoubleSlashAreEachARouteOfTheirOwn()
    {
        var findings = Check(
            Catalog(
                Service(
                    "a",
                    "a",
                    "m",
                    [],
                    [
                        Operation("Leading", "/b"),
                        Operation("Trailing", "b/"),
                        Operation("Middle", "b//c"),
                        Operation("Plain", "b/c"),
                        Operation("Again", "b/"),
                    ]
                )
            )
        );

        await Assert
            .That(findings)
            .IsEqualTo(
                """
                /services/0/operations/0/pattern: invalid-pattern: '/b' is not a path pattern (OT-CAT-070)
                /services/0/operations/1/pattern: invalid-pattern: 'b/' is not a path pattern (OT-CAT-070)
                /services/0/operations/2/pattern: invalid-pattern: 'b//c' is not a path pattern (OT-CAT-070)
                /services/0/operations/4/pattern: duplicate-path: the composed path 'a/b/' is the route 'a/b/' of /services/0/operations/1: parameter names do not tell routes apart (OT-CAT-070)
                /services/0/operations/4/pattern: invalid-pattern: 'b/' is not a path pattern (OT-CAT-070)
                """
            );
    }

    [Test]
    public async Task OneRouteIsFoundHoweverItIsSplitAndWhateverItsParametersAreNamed()
    {
        var findings = Check(
            Catalog(
                Service("one", "a/b", "m1", [], [Operation("Get", "c/{x}", "x")]),
                Service("three", null, "m3", [], [Operation("Get", "A/b/c/{z}", "z")]),
                Service("two", "a", "m2", [Hub("h", "b", Operation("Get", "c/{y}", "y"))], [])
            )
        );

        await Assert
            .That(findings)
            .IsEqualTo(
                """
                /services/1/operations/0/pattern: path-case-collision: the composed path 'A/b/c/{z}' differs from the route 'a/b/c/{}' only in case: matching is ordinal, but a server that folds case would take them for one route (OT-CAT-070)
                /services/2/hubs/0/operations/0/pattern: duplicate-path: the composed path 'a/b/c/{y}' is the route 'a/b/c/{}' of /services/0/operations/0: parameter names do not tell routes apart (OT-CAT-070)
                """
            );
    }

    [Test]
    public async Task TwoHubsWithOneRootAreRefusedHoweverTheRootIsSplit()
    {
        var findings = Check(
            Catalog(
                Service("one", "a", "m1", [Hub("h", "b/{x}", Operation("Get", "one", "x"))], []),
                Service("two", "a/B", "m2", [Hub("k", "{y}", Operation("Get", "two", "y"))], [])
            )
        );

        await Assert
            .That(findings)
            .IsEqualTo(
                "/services/1/hubs/0/pattern: duplicate-path: the hub root 'a/B/{y}' is the root of /services/0/hubs/0, compared as a route template and without regard to case: a hub is identified by its root path (OT-CAT-070)"
            );
    }

    [Test]
    public async Task ARouteAtOrBelowTheClientChannelOfAHubIsRefusedAndOneBesideItIsNot()
    {
        var findings = Check(
            Catalog(
                Service(
                    "s",
                    "a",
                    "m",
                    [Hub("h", "b", Operation("Below", "client/x")), Hub("k", "B/CLIENT", Operation("Root", ""))],
                    [Operation("Beside", "b/clients"), Operation("At", "b/Client")]
                )
            )
        );

        await Assert
            .That(findings)
            .IsEqualTo(
                """
                /services/0/hubs/0/operations/0/pattern: reserved-pattern: the composed path 'a/b/client/x' is the route of a hub's client channel or below it: the channel is protocol and a server-to-client call is a push operation, compared without regard to case (OT-CAT-061)
                /services/0/hubs/1/operations/0/pattern: path-case-collision: the composed path 'a/B/CLIENT' differs from the route 'a/b/Client' only in case: matching is ordinal, but a server that folds case would take them for one route (OT-CAT-070)
                /services/0/hubs/1/operations/0/pattern: reserved-pattern: the composed path 'a/B/CLIENT' is the route of a hub's client channel or below it: the channel is protocol and a server-to-client call is a push operation, compared without regard to case (OT-CAT-061)
                /services/0/hubs/1/pattern: reserved-pattern: the hub root 'a/B/CLIENT' is the route of the client channel of another hub, which is reserved (OT-CAT-061)
                /services/0/operations/1/pattern: reserved-pattern: the composed path 'a/b/Client' is the route of a hub's client channel or below it: the channel is protocol and a server-to-client call is a push operation, compared without regard to case (OT-CAT-061)
                """
            );
    }

    [Test]
    public async Task TheParametersOfAnOperationAreThoseOfItsServiceItsHubAndItsOwnInOrder()
    {
        var findings = Check(
            Catalog(
                Service(
                    "s",
                    "{a}",
                    "m",
                    [
                        Hub(
                            "h",
                            "{b}",
                            Operation("Right", "x/{c}", "a", "b", "c"),
                            Operation("Repeated", "y/{a}", "a"),
                            Operation("Order", "z/{c}", "a", "c", "b"),
                            Operation("Missing", "w")
                        ),
                    ],
                    []
                )
            )
        );

        await Assert
            .That(findings)
            .IsEqualTo(
                """
                /services/0/hubs/0/operations/1/parameters: duplicate-path-parameter: the path '{a}/{b}/y/{a}' names a parameter twice: a generated method would have two parameters of one name (OT-CAT-062)
                /services/0/hubs/0/operations/2/parameters: path-parameter-mismatch: the path '{a}/{b}/z/{c}' has the braces [a, b, c] and the parameters are [a, c, b]: they must match in order (OT-CAT-062)
                /services/0/hubs/0/operations/3/parameters: path-parameter-mismatch: the path '{a}/{b}/w' has the braces [a, b] and the parameters are []: they must match in order (OT-CAT-062)
                """
            );
    }

    [Test]
    public async Task ARouteOfAMessageIsCutAt64CharactersAndNeverInsideASurrogatePair()
    {
        // the pair is the characters 64 and 65 of the composed path, so the cut leaves it out
        const string PAIR = "\ud83d\ude00";
        var service = new string('a', 62);
        var findings = Check(
            Catalog(Service("s", service, "m", [], [Operation("One", PAIR + "z"), Operation("Two", PAIR + "z")]))
        );

        await Assert
            .That(findings)
            .IsEqualTo(
                $"""
                /services/0/operations/0/pattern: invalid-pattern: '{PAIR}z' is not a path pattern (OT-CAT-070)
                /services/0/operations/1/pattern: duplicate-path: the composed path '{service}/... (66 UTF-16 code units)' is the route '{service}/... (66 UTF-16 code units)' of /services/0/operations/0: parameter names do not tell routes apart (OT-CAT-070)
                /services/0/operations/1/pattern: invalid-pattern: '{PAIR}z' is not a path pattern (OT-CAT-070)
                """
            );
    }

    [Test]
    public async Task ARouteThatAServiceOfAnotherFragmentHasIsRefusedByTheMerge()
    {
        var findings = MergedDocumentRules.CheckCatalogMerge([
            Catalog(Service("one", "a/b", "m1", [], [Operation("Get", "c/{x}", "x")])),
            Catalog(Service("two", "A", "m2", [Hub("h", "b", Operation("Get", "c/{y}", "y"))], [])),
            Catalog(Service("one", "a/b", "m1", [], [Operation("Get", "c/{x}", "x")])),
        ]);

        await Assert
            .That(string.Join("\n", findings))
            .IsEqualTo(
                "/1/services/0: merge-path-conflict: composed path 'A/b/c/{y}' of service 'two' in fragment 1 is already used by 'one' (OT-CAT-090)"
            );
    }
}
