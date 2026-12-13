using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using TUnit.Assertions;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace OpenTransport.Validation.Tests;

/// <summary>
/// The checks that read a whole document hold a document of the deepest limit on a small stack, and do not build a
/// pointer text for a value that has no finding.
/// </summary>
internal sealed class WalkTests
{
    // The deepest nesting MaxJsonDepth allows is 1,024; the stack is one a secondary thread or a WebAssembly host
    // may have. The schema engine holds that depth on it; the walks of this library must too.
    private const int DEEPEST = 1024;
    private const int SMALL_STACK_BYTES = 256 * 1024;

    private static readonly ValidationOptions Deepest = new() { MaxJsonDepth = DEEPEST };

    // The result of the function, run on a thread with the small stack: an overflow ends the process.
    private static T OnSmallStack<T>(Func<T> function)
    {
        T? result = default;
        Exception? error = null;
        var thread = new Thread(
            () =>
            {
                try
                {
                    result = function();
                }
                catch (Exception e) when (e is not OutOfMemoryException)
                {
                    error = e;
                }
            },
            SMALL_STACK_BYTES
        );
        thread.Start();
        thread.Join();
        return error is null
            ? result!
            : throw new InvalidOperationException("the check threw", error);
    }

    [Test]
    public async Task ACatalogAsDeepAsTheLimitAllowsIsCheckedOnASmallStack()
    {
        // 1,020 arrays hold one number with a fraction: the root, the member and the arrays make 1,022 levels
        var text =
            "{\"format\":\"1.0\",\"x\":"
            + new string('[', 1020)
            + "1.5"
            + new string(']', 1020)
            + "}";
        var checker = new CatalogChecker(Deepest);

        var findings = OnSmallStack(() => checker.Check(text));

        await Assert
            .That(findings.Any(f => f.Message.Contains("'1.5'", StringComparison.Ordinal)))
            .IsTrue();
        await Assert
            .That(findings.First(f => f.Message.Contains("'1.5'", StringComparison.Ordinal)).Path)
            .IsEqualTo("/x" + string.Concat(Enumerable.Repeat("/0", 1020)));
    }

    [Test]
    public async Task AnOpenApiDocumentAsDeepAsTheLimitAllowsIsCheckedOnASmallStack()
    {
        // a media type that is no media type, at the bottom of 1,020 objects
        var text =
            "{\"openapi\":\"3.2.0\",\"x\":"
            + string.Concat(Enumerable.Repeat("{\"a\":", 1020))
            + "{\"content\":{\"not a media type\":{}}}"
            + new string('}', 1020)
            + "}";
        var validator = new SpecValidator(
            new ValidationOptions { MaxJsonDepth = DEEPEST, IncludeLineColumn = false }
        );

        var result = OnSmallStack(() => validator.Validate(text));

        var finding = result.Findings.Single(f => f.Code == "invalid-media-type");
        await Assert
            .That(finding.Path)
            .IsEqualTo(
                "/x" + string.Concat(Enumerable.Repeat("/a", 1020)) + "/content/not a media type"
            );
    }

    // The same 40,000 numbers that are fine, `depth` arrays down.
    private static string Numbers(int depth) =>
        "{\"format\":\"1.0\",\"x\":"
        + new string('[', depth)
        + string.Join(',', Enumerable.Repeat("1", 40_000))
        + new string(']', depth)
        + "}";

    private static long Allocated(CatalogChecker checker, string text)
    {
        _ = checker.Check(text);
        var before = GC.GetAllocatedBytesForCurrentThread();
        _ = checker.Check(text);
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    [Test]
    public async Task APointerIsBuiltOnlyForAValueWithAFinding()
    {
        // A pointer text for each of 40,000 numbers 250 levels down would be 40,000 strings of about 500 characters: 40 MB more
        // than the same numbers 5 levels down. Nothing in these documents has a finding but the keys at the root.
        var checker = new CatalogChecker(new ValidationOptions { IncludeLineColumn = false });

        var shallow = Allocated(checker, Numbers(5));
        var deep = Allocated(checker, Numbers(250));

        await Assert.That(deep).IsLessThan(shallow + 4_000_000);
    }

    private static string Fractions(int count) =>
        "{\"format\":\"1.0\",\"x\":[" + string.Join(',', Enumerable.Repeat("1.5", count)) + "]}";

    private static int NumberFindings(IReadOnlyList<Finding> findings) =>
        findings.Count(f =>
            f.Message.Contains("is not an integer in canonical text", StringComparison.Ordinal)
        );

    private static bool IsSummary(Finding finding) =>
        finding.Path.Length == 0
        && finding.Message.Contains("the rest are not listed", StringComparison.Ordinal);

    // the findings of a catalog whose only fault is the key x, which no number or text finding is among
    private static readonly int Baseline = new CatalogChecker(
        new ValidationOptions { MaxFindings = 0 }
    )
        .Check(Fractions(0))
        .Count;

    [Test]
    public async Task ARunOfNumbersThatAreNotIntegersFillsTheBudgetAndOneFindingSaysTheRestAreNotListed()
    {
        var checker = new CatalogChecker(new ValidationOptions { MaxFindings = 10 });

        var findings = checker.Check(Fractions(50));

        await Assert.That(findings.Count).IsEqualTo(11);
        await Assert.That(NumberFindings(findings)).IsEqualTo(10);
        await Assert.That(IsSummary(findings[^1])).IsTrue();
        await Assert.That(findings[^1].Code).IsEqualTo("schema");
    }

    [Test]
    public async Task AResultOfExactlyMaxFindingsHasNoFindingThatSaysMore()
    {
        var checker = new CatalogChecker(new ValidationOptions { MaxFindings = 10 });

        var findings = checker.Check(Fractions(10 - Baseline));

        await Assert.That(findings.Count).IsEqualTo(10);
        await Assert.That(findings.Any(IsSummary)).IsFalse();
    }

    [Test]
    public async Task OneFindingMoreThanMaxFindingsIsOneFindingThatSaysMore()
    {
        var checker = new CatalogChecker(new ValidationOptions { MaxFindings = 10 });

        var findings = checker.Check(Fractions(11 - Baseline));

        await Assert.That(findings.Count).IsEqualTo(11);
        await Assert.That(IsSummary(findings[^1])).IsTrue();
    }

    [Test]
    public async Task ZeroMaxFindingsListsEveryFinding()
    {
        var checker = new CatalogChecker(new ValidationOptions { MaxFindings = 0 });

        var findings = checker.Check(Fractions(1500));

        await Assert.That(NumberFindings(findings)).IsEqualTo(1500);
        await Assert.That(findings.Any(IsSummary)).IsFalse();
    }

    [Test]
    public async Task TheDefaultListsAThousandFindingsAndNoMore()
    {
        var findings = new CatalogChecker().Check(Fractions(1500));

        await Assert.That(findings.Count).IsEqualTo(1001);
        await Assert.That(IsSummary(findings[^1])).IsTrue();
    }

    [Test]
    public async Task ARunOfRefusedTextsFillsTheBudgetAndTheSchemaIsNotRead()
    {
        // a description with a control character is refused (OT-CAT-011); the key x would be refused by the schema
        var items = string.Join(',', Enumerable.Repeat("{\"description\":\"\\u0001\"}", 30));
        var checker = new CatalogChecker(new ValidationOptions { MaxFindings = 10 });

        var findings = checker.Check("{\"format\":\"1.0\",\"x\":[" + items + "]}");

        await Assert.That(findings.Count).IsEqualTo(11);
        await Assert.That(findings.Take(10).All(f => f.Code == "invalid-text")).IsTrue();
        await Assert.That(IsSummary(findings[^1])).IsTrue();
    }

    [Test]
    public async Task ExactlyMaxFindingsTextsAreAllListedAndTheSchemaIsRead()
    {
        var items = string.Join(
            ',',
            Enumerable.Repeat("{\"description\":\"\\u0001\"}", 10 - Baseline)
        );
        var checker = new CatalogChecker(new ValidationOptions { MaxFindings = 10 });

        var findings = checker.Check("{\"format\":\"1.0\",\"x\":[" + items + "]}");

        await Assert.That(findings.Count).IsEqualTo(10);
        await Assert.That(findings.Count(f => f.Code == "invalid-text")).IsEqualTo(10 - Baseline);
        await Assert.That(findings.Count(f => f.Code == "schema")).IsEqualTo(Baseline);
    }

    [Test]
    public async Task ThePointersOfAResultAreNoLongerThanTwiceTheDocumentAndSixtyFourKi()
    {
        // 100 numbers with a fraction, 30 levels down, under member names of 10,000 characters: each pointer is 300,000
        // characters long and the document holds the names once. A thousand such pointers would be 300 MB.
        var name = new string('k', 10_000);
        var text =
            "{\"format\":\"1.0\",\"x\":"
            + string.Concat(Enumerable.Repeat("{\"" + name + "\":", 30))
            + "["
            + string.Join(',', Enumerable.Repeat("1.5", 100))
            + "]"
            + new string('}', 30)
            + "}";

        var findings = new CatalogChecker().Check(text);

        await Assert
            .That(findings.Sum(f => (long)f.Path.Length))
            .IsLessThan(2L * text.Length + 65_536L);
        await Assert.That(IsSummary(findings[^1])).IsTrue();
    }

    [Test]
    [Arguments("{\"format\":\"1.0\",\"info\":{\"title\":\"@\"}}", "/info/title", true)]
    [Arguments("{\"format\":\"1.0\",\"x\":{\"title\":\"@\"}}", "/x/title", false)]
    [Arguments("{\"format\":\"1.0\",\"info\":{\"x\":{\"title\":\"@\"}}}", "/info/x/title", false)]
    [Arguments("{\"format\":\"1.0\",\"$schema\":\"@\"}", "/$schema", true)]
    [Arguments("{\"format\":\"1.0\",\"x\":{\"$schema\":\"@\"}}", "/x/$schema", false)]
    [Arguments("{\"format\":\"1.0\",\"x\":[{\"title\":\"@\"}]}", "/x/0/title", false)]
    public async Task OnlyTheTitleOfInfoAndTheSchemaOfTheRootAreLimitedToTheTitleLength(
        string template,
        string path,
        bool refused
    )
    {
        var text = template.Replace("@", new string('a', 300), StringComparison.Ordinal);

        var findings = new CatalogChecker().Check(text);

        await Assert
            .That(findings.Any(f => f.Code == "invalid-text" && f.Path == path))
            .IsEqualTo(refused);
    }

    private static string DeepReference(int levels) =>
        "{\"openapi\":\"3.2.0\",\"x\":"
        + string.Concat(Enumerable.Repeat("{\"a\":", levels))
        + "{\"$ref\":\"#/nope\"}"
        + new string('}', levels)
        + "}";

    [Test]
    public async Task AReferenceThatDoesNotResolveIsFoundHoweverDeepItIs()
    {
        // 1,018 levels: the document is 1,021 deep, and the reference walk once stopped at 256
        var text = DeepReference(1018);
        var validator = new SpecValidator(
            new ValidationOptions { MaxJsonDepth = DEEPEST, IncludeLineColumn = false }
        );

        var result = OnSmallStack(() => validator.Validate(text));

        await Assert
            .That(
                result.Findings.Any(f =>
                    f.Code == "unresolved-ref"
                    && f.Path == "/x" + string.Concat(Enumerable.Repeat("/a", 1018)) + "/$ref"
                )
            )
            .IsTrue();
    }

    [Test]
    public async Task AMergedDocumentIsWalkedForReferencesOnceAndReportedOnce()
    {
        var text = DeepReference(200);
        var validator = new SpecValidator(
            new ValidationOptions { Kind = DocumentKind.Merged, IncludeLineColumn = false }
        );

        var result = validator.Validate(text);

        await Assert.That(result.Findings.Count(f => f.Code == "unresolved-ref")).IsEqualTo(1);
    }

    [Test]
    public async Task AMergedDocumentDeeperThanTheRulesReadIsOneFindingAtTheDocumentNotAFalseOne()
    {
        // a merged document is read at 256 levels at most, whatever MaxJsonDepth says
        var validator = new SpecValidator(
            new ValidationOptions
            {
                Kind = DocumentKind.Merged,
                MaxJsonDepth = DEEPEST,
                IncludeLineColumn = false,
            }
        );

        var result = validator.Validate(DeepReference(300));

        await Assert.That(result.Findings.Count).IsEqualTo(1);
        await Assert.That(result.Findings[0].Path).IsEqualTo(string.Empty);
        await Assert.That(result.Findings[0].Message).Contains("depth");
    }

    [Test]
    public async Task AMergedDocumentSharesOneBudgetBetweenItsChecks()
    {
        var references = string.Join(
            ',',
            Enumerable.Range(0, 600).Select(i => $"{{\"$ref\":\"#/nope/{i}\"}}")
        );
        var types = string.Join(
            ',',
            Enumerable.Range(0, 600).Select(i => $"\"not a media type {i}\":{{}}")
        );
        var text =
            "{\"openapi\":\"3.2.0\",\"x-refs\":["
            + references
            + "],\"x-media\":{\"content\":{"
            + types
            + "}}}";
        var validator = new SpecValidator(
            new ValidationOptions { Kind = DocumentKind.Merged, IncludeLineColumn = false }
        );

        var findings = validator.Validate(text).Findings;

        await Assert.That(findings.Count).IsEqualTo(1001);
        await Assert.That(findings.Count(IsSummary)).IsEqualTo(1);
        await Assert.That(IsSummary(findings[^1])).IsTrue();
        await Assert.That(findings.Count(f => f.Code == "unresolved-ref")).IsEqualTo(600);
    }

    [Test]
    public async Task AnOpenApiResultListsAtMostMaxFindingsFindings()
    {
        var types = string.Join(
            ',',
            Enumerable.Range(0, 3000).Select(i => $"\"not a media type {i}\":{{}}")
        );
        var text = "{\"openapi\":\"3.2.0\",\"x\":{\"content\":{" + types + "}}}";

        var findings = new SpecValidator(new ValidationOptions { IncludeLineColumn = false })
            .Validate(text)
            .Findings;

        await Assert.That(findings.Count).IsEqualTo(1001);
        await Assert.That(IsSummary(findings[^1])).IsTrue();
    }

    // once one finding does not fit, none does: a short one later is not listed in the place of the long ones that were skipped
    [Test]
    public async Task OnceAFindingDoesNotFitNoLaterFindingIsListed()
    {
        var name = new string('k', 10_000);
        var text =
            "{\"format\":\"1.0\",\"description\":\"\\u0001\",\"x\":"
            + string.Concat(Enumerable.Repeat("{\"" + name + "\":", 30))
            + "["
            + string.Join(',', Enumerable.Repeat("1.5", 100))
            + "]"
            + new string('}', 30)
            + "}";

        var findings = new CatalogChecker().Check(text);

        // pointers of 300,000 characters: two fit in twice the document, the third does not, and the short fault of the
        // description after it (a text, a refusal of the schema) is not listed
        await Assert.That(NumberFindings(findings)).IsEqualTo(2);
        await Assert.That(findings.Any(f => f.Code == "invalid-text")).IsFalse();
        await Assert.That(IsSummary(findings[^1])).IsTrue();
        await Assert.That(findings.Count).IsEqualTo(3);
    }

    [Test]
    public async Task AFaultWhoseEscapedPointerIsLongerThanTheDocumentIsListed()
    {
        // 100,000 slashes are 200,000 characters of pointer, more than the 100,000 characters of the document and 64 Ki
        var text = "{\"format\":\"1.0\",\"x\":{\"" + new string('/', 100_000) + "\":1.5}}";

        var findings = new CatalogChecker().Check(text);

        await Assert
            .That(
                findings.Any(f =>
                    f.Path.Length > 200_000 && f.Message.Contains("1.5", StringComparison.Ordinal)
                )
            )
            .IsTrue();
    }

    private static readonly string[] PathMethods =
    [
        "get",
        "put",
        "post",
        "delete",
        "options",
        "head",
        "patch",
        "trace",
        "query",
    ];

    [Test]
    public async Task APathWithManyParametersOnManyMethodsMakesAListNoLongerThanTheBudget()
    {
        // 600 parameters nobody declares, in a path of 3,600 characters (the results of the schema describe a pointer of 4,096 bytes at
        // most), on 9 methods: 5,400 findings, each with that pointer
        var template =
            "/"
            + string.Concat(
                Enumerable
                    .Range(0, 600)
                    .Select(i =>
                        "{p" + i.ToString(System.Globalization.CultureInfo.InvariantCulture) + "}"
                    )
            );
        var methods = string.Join(',', PathMethods.Select(m => "\"" + m + "\":{}"));
        var text =
            "{\"openapi\":\"3.2.0\",\"info\":{\"title\":\"t\",\"version\":\"1\"},\"paths\":{\""
            + template
            + "\":{"
            + methods
            + "}}}";

        var findings = new SpecValidator(new ValidationOptions { IncludeLineColumn = false })
            .Validate(text)
            .Findings;

        await Assert
            .That(findings.Sum(f => (long)f.Path.Length))
            .IsLessThan(2L * text.Length + 65_536L);
        await Assert.That(IsSummary(findings[^1])).IsTrue();
    }

    // a message quotes a name of the document up to 64 UTF-16 code units (CatalogSchema.Quoted): a type of a few thousand letters with many faults
    // does not put them in each of its messages
    [Test]
    public async Task AMessageQuotesAtMostSixtyFourCodeUnitsOfAName()
    {
        var name = "A" + new string('b', 5000);
        var members = string.Join(
            ',',
            Enumerable
                .Range(0, 20)
                .Select(i =>
                    "{\"name\":\"x\",\"type\":\"int32\",\"position\":"
                    + i.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    + "}"
                )
        );
        var text =
            "{\"format\":\"1.0\",\"info\":{\"title\":\"x\",\"version\":\"1.0\"},\"types\":[{\"name\":\""
            + name
            + "\",\"entry\":\"object\",\"members\":["
            + members
            + "]}],\"services\":[]}";

        var findings = new CatalogChecker().Check(text);

        await Assert.That(findings.Count).IsGreaterThan(0);
        await Assert.That(findings.All(f => f.Message.Length < 400)).IsTrue();
        await Assert
            .That(
                findings.Any(f =>
                    f.Message.Contains("... (5001 UTF-16 code units)", StringComparison.Ordinal)
                )
            )
            .IsTrue();
    }

    [Test]
    public async Task ABudgetThatRefusedOneFindingRefusesEveryLaterOne()
    {
        var budget = FindingBudget.For(new ValidationOptions { MaxFindings = 5 }, 10);

        await Assert.That(budget.TryTake(1_000_000)).IsFalse();
        await Assert.That(budget.TryTake(1)).IsFalse();
        await Assert.That(budget.Exhausted).IsTrue();
        await Assert.That(budget.Summary()).IsNotNull();
    }

    [Test]
    public async Task TheFragmentsOfAMergeShareOneBudgetAndOneSummary()
    {
        var fractions = string.Join(',', Enumerable.Repeat("1.5", 1_001));
        var fragment = "{\"format\":\"1.0\",\"x\":[" + fractions + "]}";

        var findings = MergedDocumentRules.CheckCatalogMerge([fragment, fragment, fragment]);

        await Assert.That(findings.Count).IsEqualTo(1_001);
        await Assert.That(findings.Count(IsSummary)).IsEqualTo(1);
        await Assert.That(findings.Single(IsSummary).Path).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task ADuplicateOperationIdIsReportedAtTheSecondOperationAndNamesTheFirst()
    {
        var text =
            "{\"openapi\":\"3.2.0\",\"info\":{\"title\":\"t\",\"version\":\"1\"},\"paths\":{\"/a~b\":{\"get\":{\"operationId\":\"x\"},\"post\":{\"operationId\":\"x\"}}}}";

        var findings = new SpecValidator()
            .Validate(text)
            .Findings.Where(f => f.Code == "duplicate-operation-id")
            .ToList();

        await Assert.That(findings.Count).IsEqualTo(1);
        await Assert.That(findings[0].Path).IsEqualTo("/paths/~1a~0b/post/operationId");
        await Assert.That(findings[0].Message).Contains("/paths/~1a~0b/get/operationId");
    }

    // a pointer is a string: one that is longer than a string holds is never built, whatever MaxFindings says
    [Test]
    [Arguments(0)]
    [Arguments(1_000)]
    public async Task APointerLongerThanAStringHoldsIsRefusedWhateverTheOptionsSay(int maxFindings)
    {
        var budget = FindingBudget.For(new ValidationOptions { MaxFindings = maxFindings }, 1_000);

        var taken = budget.TryTake(DocumentGate.MAX_BYTES + 1L);

        await Assert.That(taken).IsFalse();
        await Assert.That(budget.Exhausted).IsTrue();
        await Assert.That(budget.Summary()).IsNotNull();
    }

    [Test]
    public async Task AnUnlimitedBudgetTakesEveryPointerThatIsAString()
    {
        var budget = FindingBudget.For(new ValidationOptions { MaxFindings = 0 }, 1_000);

        await Assert.That(budget.TryTake(DocumentGate.MAX_BYTES)).IsTrue();
        await Assert.That(budget.Exhausted).IsFalse();
        await Assert.That(budget.Summary()).IsNull();
    }
}
