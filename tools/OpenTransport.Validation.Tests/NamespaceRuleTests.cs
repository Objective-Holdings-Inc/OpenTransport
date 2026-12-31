using System.Diagnostics;
using System.Globalization;

namespace OpenTransport.Validation.Tests;

/// <summary>
/// The namespace rules of format 1.1 (OT-CAT-097) over many and deep namespaces, across the fragments of a merge
/// (OT-CAT-090) and in a drift comparison (OT-CAT-100).
/// </summary>
internal sealed class NamespaceRuleTests
{
    private static string Catalog(string format, IEnumerable<string> types) =>
        $$"""{"format":"{{format}}","info":{"title":"x","version":"1.0"},"types":[{{string.Join(",", types)}}],"services":[]}""";

    private static string Type(string space, string name) =>
        $$"""{"namespace":"{{space}}","name":"{{name}}","entry":"object","members":[]}""";

    private static string Template(string name, string parameter) =>
        $$"""{"name":"{{name}}","entry":"object","parameters":["{{parameter}}"],"members":[{"name":"value","type":"{{parameter}}","position":0}]}""";

    private static string Pairs(IEnumerable<Finding> findings) =>
        string.Join("\n", findings.Select(f => f.Code + "@" + f.Path));

    [Test]
    public async Task AnAmbiguousNameOfADriftIsReportedOnceForEachNewEntryHoweverManyOldEntriesHaveIt()
    {
        const int COUNT = 2000;
        var previous = Catalog("1.0", Enumerable.Repeat("""{"name":"Item","entry":"object","members":[]}""", COUNT));
        var current = Catalog("1.1", Enumerable.Range(0, COUNT).Select(i => Type($"N{i}", "Item")));

        var findings = MergedDocumentRules.CheckCatalogDrift(previous, current);

        await Assert.That(findings.Count).IsEqualTo(COUNT);
        await Assert.That(findings.Select(f => f.Path).Distinct(StringComparer.Ordinal).Count()).IsEqualTo(COUNT);
        await Assert.That(findings.All(f => f.Code == "changed-type")).IsTrue();
    }

    [Test]
    public async Task ManyDistinctNamespacesOfTheMostCharactersAreJudgedByTheirShortestClashingPrefix()
    {
        const int COUNT = 2000;
        var deep = string.Concat(Enumerable.Repeat(".A", 125));
        var types = Enumerable
            .Range(0, COUNT)
            .Select(i => Type($"Nn{i}{deep}", "T"))
            .Append(Type("NN0", "Other"))
            .Append(Type("Nn1", "A"));

        var findings = new CatalogChecker().Check(Catalog("1.1", types));

        await Assert
            .That(Pairs(findings))
            .IsEqualTo("name-case-collision@/types/2000/namespace\ngenerated-name-collision@/types/2001/name");
    }

    [Test]
    public async Task ATypeOfOneFragmentThatIsANamespaceOfAnotherIsRefusedByTheMerge()
    {
        var findings = MergedDocumentRules.CheckCatalogMerge([
            Catalog("1.1", [Type("Contracts", "Items")]),
            Catalog("1.1", [Type("Contracts.Items", "Item")]),
        ]);

        await Assert.That(Pairs(findings)).IsEqualTo("generated-name-collision@/0/types/0/name");
    }

    [Test]
    public async Task NamespacesOfTwoFragmentsThatDifferOnlyInCaseAreRefusedByTheMerge()
    {
        var findings = MergedDocumentRules.CheckCatalogMerge([
            Catalog("1.1", [Type("Contracts.Items", "Item")]),
            Catalog("1.1", [Type("Contracts.ITems", "Order")]),
        ]);

        await Assert.That(Pairs(findings)).IsEqualTo("name-case-collision@/1/types/0/namespace");
    }

    [Test]
    public async Task AParameterThatShadowsATypeOfAnotherFragmentIsRefusedByTheMerge()
    {
        var findings = MergedDocumentRules.CheckCatalogMerge([
            Catalog("1.0", [Template("Box", "Item")]),
            Catalog("1.0", ["""{"name":"Item","entry":"object","members":[]}"""]),
        ]);

        await Assert.That(Pairs(findings)).IsEqualTo("parameter-shadows-type@/0/types/0/parameters");
    }

    [Test]
    public async Task AFaultInsideOneFragmentIsLeftToTheCatalogCheck()
    {
        var findings = MergedDocumentRules.CheckCatalogMerge([
            Catalog("1.1", [Type("Contracts", "Items"), Type("Contracts.Items", "Item")]),
        ]);

        await Assert.That(Pairs(findings)).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task TypesInOneNamespaceOfTwoFragmentsThatDifferOnlyInCaseAreRefusedByTheMerge()
    {
        var collision = MergedDocumentRules.CheckCatalogMerge([
            Catalog("1.1", [Type("Contracts", "Item")]),
            Catalog("1.1", [Type("Contracts", "ITEM")]),
        ]);
        var distinctNamespaces = MergedDocumentRules.CheckCatalogMerge([
            Catalog("1.1", [Type("A", "Item")]),
            Catalog("1.1", [Type("B", "ITEM")]),
        ]);

        await Assert.That(Pairs(collision)).IsEqualTo("name-case-collision@/1/types/0/name");
        await Assert.That(Pairs(distinctNamespaces)).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task TypesOfTwoFormat10FragmentsThatDifferOnlyInCaseAreRefusedByTheMerge()
    {
        var findings = MergedDocumentRules.CheckCatalogMerge([
            Catalog("1.0", ["""{"name":"Item","entry":"object","members":[]}"""]),
            Catalog("1.0", ["""{"name":"ITEM","entry":"object","members":[]}"""]),
        ]);

        await Assert.That(Pairs(findings)).IsEqualTo("name-case-collision@/1/types/0/name");
    }

    [Test]
    public async Task TypesOfOneFragmentThatDifferOnlyInCaseAreLeftToTheCatalogCheck()
    {
        var findings = MergedDocumentRules.CheckCatalogMerge([
            Catalog("1.1", [Type("Contracts", "Item"), Type("Contracts", "ITEM")]),
        ]);

        await Assert.That(Pairs(findings)).IsEqualTo(string.Empty);
    }

    private static (T Result, long Bytes) MeasureBytes<T>(Func<T> action)
    {
        var before = GC.GetAllocatedBytesForCurrentThread();
        var result = action();
        return (result, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    private static (T Result, TimeSpan Elapsed) Fastest<T>(Func<T> action)
    {
        T result = default!;
        var fastest = TimeSpan.MaxValue;
        for (var run = 0; run < 3; run++)
        {
            var started = Stopwatch.GetTimestamp();
            result = action();
            var elapsed = Stopwatch.GetElapsedTime(started);
            if (elapsed < fastest)
            {
                fastest = elapsed;
            }
        }

        return (result, fastest);
    }

    private static async Task AssertLinearDriftScalingAsync(
        Func<int, (string Previous, string Same, string Changed)> build,
        string expectedCode,
        string expectedPath
    )
    {
        const int SMALL = 1000;
        const int LARGE = 2000;
        var (warmPrevious, warmSame, warmChanged) = build(10);
        _ = MergedDocumentRules.CheckCatalogDrift(warmPrevious, warmSame);
        _ = MergedDocumentRules.CheckCatalogDrift(warmPrevious, warmChanged);

        var (smallPrevious, smallSame, smallChanged) = build(SMALL);
        var (largePrevious, largeSame, largeChanged) = build(LARGE);
        var (smallNone, smallSameBytes) = MeasureBytes(() =>
            MergedDocumentRules.CheckCatalogDrift(smallPrevious, smallSame)
        );
        var (largeNone, largeSameBytes) = MeasureBytes(() =>
            MergedDocumentRules.CheckCatalogDrift(largePrevious, largeSame)
        );
        var (smallDetected, smallChangedBytes) = MeasureBytes(() =>
            MergedDocumentRules.CheckCatalogDrift(smallPrevious, smallChanged)
        );
        var (largeDetected, largeChangedBytes) = MeasureBytes(() =>
            MergedDocumentRules.CheckCatalogDrift(largePrevious, largeChanged)
        );

        await Assert.That(smallNone.Count).IsEqualTo(0);
        await Assert.That(largeNone.Count).IsEqualTo(0);
        await Assert.That(smallDetected.Count).IsEqualTo(SMALL);
        await Assert.That(largeDetected.Count).IsEqualTo(LARGE);
        await Assert.That(largeDetected.All(f => f.Code == expectedCode)).IsTrue();
        await Assert.That(largeDetected.All(f => f.Path == expectedPath)).IsTrue();
        await Assert.That(largeSameBytes).IsLessThan(smallSameBytes * 3);
        await Assert.That(largeChangedBytes).IsLessThan(smallChangedBytes * 3);
    }

    [Test]
    public async Task DuplicateOldServicesAgainstOneNewServiceWithManyOperationsMatchAndDetectChange()
    {
        static (string Previous, string Same, string Changed) Build(int count)
        {
            const string OP = """{"name":"Op0","method":"GET"}""";
            var previous =
                $$"""{"format":"1.1","info":{"title":"x","version":"1.0"},"types":[],"services":[{{string.Join(",", Enumerable.Repeat($$"""{"id":"svc","pattern":"s","operations":[{{OP}}],"hubs":[]}""", count))}}]}""";
            var matchingOps = string.Join(
                ",",
                Enumerable.Range(0, count).Select(i => $$"""{"name":"Op{{i}}","method":"GET"}""")
            );
            var changedOps = string.Join(
                ",",
                Enumerable
                    .Range(0, count)
                    .Select(i => $$"""{"name":"Op{{i}}","method":"{{(i == 0 ? "POST" : "GET")}}"}""")
            );
            var same =
                $$"""{"format":"1.1","info":{"title":"x","version":"1.1"},"types":[],"services":[{"id":"svc","pattern":"s","operations":[{{matchingOps}}],"hubs":[]}]}""";
            var changed =
                $$"""{"format":"1.1","info":{"title":"x","version":"1.1"},"types":[],"services":[{"id":"svc","pattern":"s","operations":[{{changedOps}}],"hubs":[]}]}""";
            return (previous, same, changed);
        }

        await AssertLinearDriftScalingAsync(Build, "changed-operation", "/services/0/operations/0")
            .ConfigureAwait(false);
    }

    [Test]
    public async Task DuplicateOldHubsAgainstOneNewHubWithManyOperationsMatchAndDetectChange()
    {
        static (string Previous, string Same, string Changed) Build(int count)
        {
            const string OP = """{"name":"Op0","method":"GET"}""";
            var oldHubs = string.Join(
                ",",
                Enumerable.Repeat($$"""{"id":"hub","pattern":"h","operations":[{{OP}}]}""", count)
            );
            var previous =
                $$"""{"format":"1.1","info":{"title":"x","version":"1.0"},"types":[],"services":[{"id":"svc","pattern":"s","operations":[],"hubs":[{{oldHubs}}]}]}""";
            var matchingOps = string.Join(
                ",",
                Enumerable.Range(0, count).Select(i => $$"""{"name":"Op{{i}}","method":"GET"}""")
            );
            var changedOps = string.Join(
                ",",
                Enumerable
                    .Range(0, count)
                    .Select(i => $$"""{"name":"Op{{i}}","method":"{{(i == 0 ? "POST" : "GET")}}"}""")
            );
            var same =
                $$"""{"format":"1.1","info":{"title":"x","version":"1.1"},"types":[],"services":[{"id":"svc","pattern":"s","operations":[],"hubs":[{"id":"hub","pattern":"h","operations":[{{matchingOps}}]}]}]}""";
            var changed =
                $$"""{"format":"1.1","info":{"title":"x","version":"1.1"},"types":[],"services":[{"id":"svc","pattern":"s","operations":[],"hubs":[{"id":"hub","pattern":"h","operations":[{{changedOps}}]}]}]}""";
            return (previous, same, changed);
        }

        await AssertLinearDriftScalingAsync(Build, "changed-operation", "/services/0/hubs/0/operations/0")
            .ConfigureAwait(false);
    }

    [Test]
    public async Task DuplicateOldServicesAgainstOneNewServiceWithManyHubsMatchAndDetectChange()
    {
        static (string Previous, string Same, string Changed) Build(int count)
        {
            const string HUB = """{"id":"Hub0","pattern":"h0","operations":[]}""";
            var previous =
                $$"""{"format":"1.1","info":{"title":"x","version":"1.0"},"types":[],"services":[{{string.Join(",", Enumerable.Repeat($$"""{"id":"svc","pattern":"s","operations":[],"hubs":[{{HUB}}]}""", count))}}]}""";
            var matchingHubs = string.Join(
                ",",
                Enumerable.Range(0, count).Select(i => $$"""{"id":"Hub{{i}}","pattern":"h{{i}}","operations":[]}""")
            );
            var changedHubs = string.Join(
                ",",
                Enumerable
                    .Range(0, count)
                    .Select(i =>
                        $$"""{"id":"Hub{{i}}","pattern":"{{(i == 0 ? "h0-changed" : $"h{i}")}}","operations":[]}"""
                    )
            );
            var same =
                $$"""{"format":"1.1","info":{"title":"x","version":"1.1"},"types":[],"services":[{"id":"svc","pattern":"s","operations":[],"hubs":[{{matchingHubs}}]}]}""";
            var changed =
                $$"""{"format":"1.1","info":{"title":"x","version":"1.1"},"types":[],"services":[{"id":"svc","pattern":"s","operations":[],"hubs":[{{changedHubs}}]}]}""";
            return (previous, same, changed);
        }

        await AssertLinearDriftScalingAsync(Build, "changed-hub", "/services/0/hubs/0").ConfigureAwait(false);
    }

    // Eight times the entries and eight times the escaped text: a cost linear in them is 8 times, and a rescan of the
    // escaped text for each entry is 64 times. The line is 8 to the power of 1.5, halfway between them on a log scale;
    // the least of three runs of each is compared, and the test does not run beside other tests of its test process
    // (NotInParallel).
    [Test]
    [NotInParallel]
    [Timeout(120_000)]
    public async Task DuplicateOldEntriesWithEscapedStringsAgainstOneLargeNewEntryStayBoundedInDrift(
        CancellationToken cancellationToken
    )
    {
        var equivalentOld =
            """{"format":"1.1","info":{"title":"x","version":"1.0"},"types":[{"name":"Item","entry":"object","members":[{"name":"v","type":"string","position":0,"description":"old","summary":"s1","obsolete":"o1"}],"description":"d1","summary":"s1","obsolete":"o1","x":"\u0061","a":1,"b":2}],"services":[]}""";
        var equivalentNew =
            """{"format":"1.1","info":{"title":"x","version":"1.1"},"types":[{"b":2,"a":1,"x":"a","obsolete":"o2","summary":"s2","description":"d2","members":[{"obsolete":"o2","summary":"s2","description":"new","position":0,"type":"string","name":"v"}],"entry":"object","name":"Item"}],"services":[]}""";
        await Assert.That(MergedDocumentRules.CheckCatalogDrift(equivalentOld, equivalentNew).Count).IsEqualTo(0);

        static (string Previous, string Current) Build(int count, int escapes)
        {
            var largeEscaped = string.Concat(Enumerable.Repeat("\\u0061", escapes));
            var previous =
                $$"""{"format":"1.1","info":{"title":"x","version":"1.0"},"types":[{{string.Join(",", Enumerable.Repeat("""{"name":"Item","entry":"object","members":[],"x":"\u0061"}""", count))}}],"services":[]}""";
            var current =
                $$"""{"format":"1.1","info":{"title":"x","version":"1.1"},"types":[{"name":"Item","entry":"object","members":[],"x":"{{largeEscaped}}"}],"services":[]}""";
            return (previous, current);
        }

        const int SMALL_COUNT = 250;
        const int SMALL_ESCAPES = 12_500;
        const int LARGE_COUNT = 2_000;
        const int LARGE_ESCAPES = 100_000;
        var (warmPrevious, warmCurrent) = Build(10, 10);
        _ = MergedDocumentRules.CheckCatalogDrift(warmPrevious, warmCurrent);

        var (smallPrevious, smallCurrent) = Build(SMALL_COUNT, SMALL_ESCAPES);
        var (largePrevious, largeCurrent) = Build(LARGE_COUNT, LARGE_ESCAPES);
        var (smallFindings, smallElapsed) = Fastest(() =>
            MergedDocumentRules.CheckCatalogDrift(smallPrevious, smallCurrent)
        );
        var (largeFindings, largeElapsed) = Fastest(() =>
            MergedDocumentRules.CheckCatalogDrift(largePrevious, largeCurrent)
        );

        cancellationToken.ThrowIfCancellationRequested();
        await Assert.That(smallFindings.Count).IsEqualTo(SMALL_COUNT);
        await Assert.That(largeFindings.Count).IsEqualTo(LARGE_COUNT);
        await Assert.That(largeFindings.All(f => f.Code == "changed-type")).IsTrue();
        await Assert.That(largeFindings.All(f => f.Path == "/types/0")).IsTrue();
        await Assert.That(largeElapsed.TotalMilliseconds).IsLessThan(smallElapsed.TotalMilliseconds * Math.Pow(8, 1.5));
    }

    // Eight times the entries and eight times the escaped text, as in the drift test: a cost linear in them is 8 times
    // and a rescan of the escaped text for each entry is 64 times. The line is 8 to the power of 1.5, and the test does
    // not run beside other tests of its test process (NotInParallel).
    [Test]
    [NotInParallel]
    [Timeout(120_000)]
    public async Task DuplicateFragmentEntriesWithEscapedStringsAgainstOneLargeEntryStayBoundedInMerge(
        CancellationToken cancellationToken
    )
    {
        var equivalentA =
            """{"format":"1.1","info":{"title":"x","version":"1.0"},"types":[{"name":"Item","entry":"object","members":[],"x":"\u0061","a":1,"b":2}],"services":[{"id":"svc","pattern":"s","operations":[],"hubs":[],"x":"\u0061","a":1,"b":2}]}""";
        var equivalentB =
            """{"format":"1.1","info":{"title":"x","version":"1.0"},"types":[{"b":2,"a":1,"x":"a","members":[],"entry":"object","name":"Item"}],"services":[{"b":2,"a":1,"x":"a","hubs":[],"operations":[],"pattern":"s","id":"svc"}]}""";
        await Assert.That(MergedDocumentRules.CheckCatalogMerge([equivalentA, equivalentB]).Count).IsEqualTo(0);

        static (string First, string Second) BuildTypes(int count, int escapes)
        {
            var largeEscaped = string.Concat(Enumerable.Repeat("\\u0061", escapes));
            var first =
                $$"""{"format":"1.1","info":{"title":"x","version":"1.0"},"types":[{"name":"Item","entry":"object","members":[],"x":"{{largeEscaped}}"}],"services":[]}""";
            var second =
                $$"""{"format":"1.1","info":{"title":"x","version":"1.0"},"types":[{{string.Join(",", Enumerable.Repeat("""{"name":"Item","entry":"object","members":[],"x":"\u0061"}""", count))}}],"services":[]}""";
            return (first, second);
        }

        static (string First, string Second) BuildServices(int count, int escapes)
        {
            var largeEscaped = string.Concat(Enumerable.Repeat("\\u0061", escapes));
            var first =
                $$"""{"format":"1.1","info":{"title":"x","version":"1.0"},"types":[],"services":[{"id":"svc","pattern":"s","operations":[],"hubs":[],"x":"{{largeEscaped}}"}]}""";
            var second =
                $$"""{"format":"1.1","info":{"title":"x","version":"1.0"},"types":[],"services":[{{string.Join(",", Enumerable.Repeat("""{"id":"svc","pattern":"s","operations":[],"hubs":[],"x":"\u0061"}""", count))}}]}""";
            return (first, second);
        }

        // the small merge must reach MaxFindings (1,000) conflicts, so it has at least 1,000 entries
        const int SMALL_COUNT = 1_000;
        const int SMALL_ESCAPES = 12_500;
        const int LARGE_COUNT = 8_000;
        const int LARGE_ESCAPES = 100_000;
        var (warmTypeFirst, warmTypeSecond) = BuildTypes(10, 10);
        var (warmServiceFirst, warmServiceSecond) = BuildServices(10, 10);
        _ = MergedDocumentRules.CheckCatalogMerge([warmTypeFirst, warmTypeSecond]);
        _ = MergedDocumentRules.CheckCatalogMerge([warmServiceFirst, warmServiceSecond]);

        var (smallTypeFirst, smallTypeSecond) = BuildTypes(SMALL_COUNT, SMALL_ESCAPES);
        var (largeTypeFirst, largeTypeSecond) = BuildTypes(LARGE_COUNT, LARGE_ESCAPES);
        var (smallTypeFindings, smallTypeElapsed) = Fastest(() =>
            MergedDocumentRules.CheckCatalogMerge([smallTypeFirst, smallTypeSecond])
        );
        var (largeTypeFindings, largeTypeElapsed) = Fastest(() =>
            MergedDocumentRules.CheckCatalogMerge([largeTypeFirst, largeTypeSecond])
        );

        var (smallServiceFirst, smallServiceSecond) = BuildServices(SMALL_COUNT, SMALL_ESCAPES);
        var (largeServiceFirst, largeServiceSecond) = BuildServices(LARGE_COUNT, LARGE_ESCAPES);
        var (smallServiceFindings, smallServiceElapsed) = Fastest(() =>
            MergedDocumentRules.CheckCatalogMerge([smallServiceFirst, smallServiceSecond])
        );
        var (largeServiceFindings, largeServiceElapsed) = Fastest(() =>
            MergedDocumentRules.CheckCatalogMerge([largeServiceFirst, largeServiceSecond])
        );

        cancellationToken.ThrowIfCancellationRequested();
        await Assert
            .That(smallTypeFindings.Count(f => f.Code == "merge-type-conflict"))
            .IsEqualTo(ValidationOptions.Default.MaxFindings);
        await Assert
            .That(largeTypeFindings.Count(f => f.Code == "merge-type-conflict"))
            .IsEqualTo(ValidationOptions.Default.MaxFindings);
        await Assert
            .That(largeTypeElapsed.TotalMilliseconds)
            .IsLessThan(smallTypeElapsed.TotalMilliseconds * Math.Pow(8, 1.5));
        await Assert
            .That(smallServiceFindings.Count(f => f.Code == "merge-service-conflict"))
            .IsEqualTo(ValidationOptions.Default.MaxFindings);
        await Assert
            .That(largeServiceFindings.Count(f => f.Code == "merge-service-conflict"))
            .IsEqualTo(ValidationOptions.Default.MaxFindings);
        await Assert
            .That(largeServiceElapsed.TotalMilliseconds)
            .IsLessThan(smallServiceElapsed.TotalMilliseconds * Math.Pow(8, 1.5));
    }

    [Test]
    [NotInParallel]
    [Timeout(120_000)]
    public async Task AStringPastTheJsonWriterTokenLimitIsComparedWithoutThrowingInDriftMergeAndOpenApi(
        CancellationToken cancellationToken
    )
    {
        const int OVER_WRITER_LIMIT = 166_666_667;

        static (IReadOnlyList<Finding> Same, IReadOnlyList<Finding> Changed) CheckDrift()
        {
            var huge =
                $$"""{"format":"1.1","info":{"title":"x","version":"1.0"},"types":[{"name":"Item","entry":"object","members":[],"extra":"{{new string('a', OVER_WRITER_LIMIT)}}"}],"services":[]}""";
            var shortCatalog =
                """{"format":"1.1","info":{"title":"x","version":"1.0"},"types":[{"name":"Item","entry":"object","members":[],"extra":"a"}],"services":[]}""";
            return (
                MergedDocumentRules.CheckCatalogDrift(huge, huge),
                MergedDocumentRules.CheckCatalogDrift(shortCatalog, huge)
            );
        }

        static (IReadOnlyList<Finding> Same, IReadOnlyList<Finding> Changed) CheckMerge()
        {
            var huge =
                $$"""{"format":"1.1","info":{"title":"x","version":"1.0"},"types":[{"name":"Item","entry":"object","members":[],"extra":"{{new string('a', OVER_WRITER_LIMIT)}}"}],"services":[]}""";
            var shortCatalog =
                """{"format":"1.1","info":{"title":"x","version":"1.0"},"types":[{"name":"Item","entry":"object","members":[],"extra":"a"}],"services":[]}""";
            return (
                MergedDocumentRules.CheckCatalogMerge([huge, huge]),
                MergedDocumentRules.CheckCatalogMerge([huge, shortCatalog])
            );
        }

        static IReadOnlyList<Finding> CheckOpenApi()
        {
            var hugeOpenApi =
                $$"""{"openapi":"3.2.0","info":{"title":"Merged","version":"1.0.0"},"paths":{},"components":{"schemas":{"Note":{"title":"Note","description":"d1","type":"object","x-note":"{{new string('a', OVER_WRITER_LIMIT)}}"},"Note2":{"title":"Note","description":"d2","type":"object","x-note":"a"} } } }""";
            return MergedDocumentRules.CheckMergedOpenApi(hugeOpenApi);
        }

        var (driftSame, driftChanged) = CheckDrift();
        cancellationToken.ThrowIfCancellationRequested();
        await Assert.That(driftSame.Count).IsEqualTo(0);
        await Assert.That(Pairs(driftChanged)).IsEqualTo("changed-type@/types/0");

        var (mergeSame, mergeChanged) = CheckMerge();
        cancellationToken.ThrowIfCancellationRequested();
        await Assert.That(mergeSame.Count).IsEqualTo(0);
        await Assert.That(Pairs(mergeChanged)).IsEqualTo("merge-type-conflict@/1/types/0");

        var openApiFindings = CheckOpenApi();
        cancellationToken.ThrowIfCancellationRequested();
        await Assert.That(Pairs(openApiFindings)).IsEqualTo("duplicate-dto-shape@/components/schemas/Note2");
    }

    [Test]
    public async Task CheckCatalogMergeDoesNotOverflowWhenCombinedFragmentLengthsExceedIntMaxValue()
    {
        // Unpaired surrogate at index 0 is refused before UTF-8 encoding or JSON parsing,
        // so the combined length exceeds int.MaxValue without retaining parsed documents.
        var fragment = "\uD800" + new string(' ', 1_000_000);
        const int FRAGMENT_COUNT = 2_150;
        await Assert.That((long)fragment.Length * FRAGMENT_COUNT).IsGreaterThan(int.MaxValue);

        var fragments = Enumerable.Repeat(fragment, FRAGMENT_COUNT).ToList();
        var findings = MergedDocumentRules.CheckCatalogMerge(fragments);
        var expectedPaths = Enumerable
            .Range(0, FRAGMENT_COUNT)
            .Select(i => "/" + i.ToString(CultureInfo.InvariantCulture))
            .OrderBy(p => p, StringComparer.Ordinal)
            .ToList();

        await Assert.That(findings.Count).IsEqualTo(FRAGMENT_COUNT);
        await Assert.That(findings.All(f => f.Code == "schema")).IsTrue();
        await Assert.That(findings.Select(f => f.Path).SequenceEqual(expectedPaths)).IsTrue();
    }
}
