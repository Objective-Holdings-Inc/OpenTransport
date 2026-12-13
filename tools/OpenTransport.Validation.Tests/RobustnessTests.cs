// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using TUnit.Assertions;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace OpenTransport.Validation.Tests;

/// <summary>
/// No document, however malformed, makes a validation entry point throw: it is a finding. The reviewed faults
/// are pinned as minimal documents; the fixed-seed fuzz test runs mutated documents through every entry point.
/// No test here measures time: the entry points take no cancellation and a wall-clock cap would measure the host,
/// so a call that never returns is stopped only by the timeout of the CI job.
/// </summary>
internal sealed class RobustnessTests
{
    private const int FUZZ_DOCUMENTS = 2000;
    private const ulong FUZZ_SEED = 6001;

    private const string CATALOG = """
        {"format":"1.0","info":{"title":"Notes","version":"1.0"},
         "types":[
           {"name":"Note","entry":"object","members":[
             {"name":"id","type":"uuid","position":0},
             {"name":"tags","type":"list<string>","position":1},
             {"name":"text","type":"string","position":2}]},
           {"name":"Kind","entry":"enum","underlying":"int32","members":[{"name":"a","value":0},{"name":"b","value":1}]}],
         "services":[{"id":"notes","hubs":[],"operations":[
           {"name":"Get","pattern":"get/{id}","shape":"unary","method":"GET","transports":["rest"],
            "parameters":[{"name":"id","type":"uuid"}],"response":"Note","problems":[404]}]}]}
        """;

    private const string CLIENT_DEFAULTS = """
        {"format":"1.0","info":{"title":"Client defaults","version":"1.0"},
         "types":[{"name":"Draft","entry":"object","members":[{"name":"label","type":"string","position":0,"clientDefault":"abc"}]},
                  {"name":"Ack","entry":"object","members":[]}],
         "services":[{"id":"notes","hubs":[],"operations":[
           {"name":"Create","pattern":"create","shape":"unary","method":"POST","transports":["rest"],
            "parameters":[],"request":"Draft","response":"Ack","problems":[]}]}]}
        """;

    private const string OPENAPI = """
        {"openapi":"3.2.0","info":{"title":"Pets","version":"1.0.0"},
         "paths":{"/pets/{id}":{
           "parameters":[{"name":"id","in":"path","required":true,"schema":{"type":"string"}}],
           "get":{"operationId":"getPet","parameters":[{"$ref":"#/components/parameters/Limit"}],
             "responses":{"200":{"description":"ok","content":{"application/json":{"schema":{"$ref":"#/components/schemas/Pet"}}}},
                          "404":{"$ref":"#/components/responses/NotFound"}}}}},
         "components":{
           "schemas":{"Pet":{"type":"object","required":["id"],"properties":{"id":{"type":"string"},"age":{"type":"integer","minimum":0}}}},
           "parameters":{"Limit":{"name":"limit","in":"query","schema":{"type":"integer"}}},
           "responses":{"NotFound":{"description":"missing"}}}}
        """;

    private const string MERGED = """
        {"openapi":"3.2.0","info":{"title":"Merged","version":"1.0.0"},
         "paths":{"/tags":{"get":{"operationId":"listTags","responses":{"200":{"description":"ok","content":{"application/json":{"schema":{"$ref":"#/components/schemas/Tag"}}}}}}}},
         "components":{"schemas":{
           "Note":{"title":"Note","type":"object","properties":{"id":{"type":"string"},"text":{"type":"string"}}},
           "Note2":{"title":"Note","properties":{"text":{"type":"string"},"id":{"type":"string"}},"type":"object"},
           "Tag":{"type":"object","properties":{"name":{"type":"string"}}}}}}
        """;

    private static readonly (string Name, string Text)[] Seeds =
    [
        ("catalog", CATALOG),
        ("client-defaults", CLIENT_DEFAULTS),
        ("merged", MERGED),
        ("openapi", OPENAPI),
    ];

    private static readonly SpecValidator[] Validators =
    [
        new(),
        new(new ValidationOptions { Kind = DocumentKind.Catalog }),
        new(new ValidationOptions { Kind = DocumentKind.OpenApi32 }),
        new(new ValidationOptions { Kind = DocumentKind.Merged }),
        new(new ValidationOptions { Kind = DocumentKind.Merged, IncludeLineColumn = false }),
    ];

    private static readonly CatalogChecker Checker = new();
    private static readonly OpenApiValidator OpenApi = new();

    /// <summary>The minimal documents of the reviewed faults, as (name, text).</summary>
    public static IEnumerable<(string Name, string Text)> Repros()
    {
        yield return ("raw lone surrogate", "{\"a\":\"\ud800\"}");
        yield return ("raw lone low surrogate in a name", "{\"\udc00\":1}");
        yield return ("escaped lone surrogate, openapi value", "{\"openapi\":\"\\ud800\"}");
        yield return ("escaped lone surrogate, format value", "{\"format\":\"\\ud800\"}");
        yield return ("escaped lone surrogate, member name", "{\"\\ud800\":1}");
        yield return (
            "merged schema title with a lone surrogate",
            "{\"openapi\":\"3.2.0\",\"components\":{\"schemas\":{\"A\":{\"title\":\"\\ud800\"}}}}"
        );
        yield return (
            "operationId with a lone surrogate",
            "{\"openapi\":\"3.2.0\",\"info\":{\"title\":\"x\",\"version\":\"1\"},\"paths\":{\"/a\":{\"get\":{\"operationId\":\"\\ud800\",\"responses\":{}}}}}"
        );
        yield return (
            "catalog member name with a lone surrogate",
            CATALOG.Replace("\"name\":\"text\"", "\"name\":\"\\ud800\"", StringComparison.Ordinal)
        );
        yield return (
            "huge number in a uniqueItems array",
            CATALOG.Replace(
                "\"problems\":[404]",
                "\"problems\":[1e999999,404]",
                StringComparison.Ordinal
            )
        );
        yield return (
            "huge number in transports",
            CATALOG.Replace(
                "\"transports\":[\"rest\"]",
                "\"transports\":[1e999999,\"rest\"]",
                StringComparison.Ordinal
            )
        );
        yield return ("huge number, plain", "{\"format\":\"1.0\",\"x\":1e999999}");
        yield return ("huge number, negative", "{\"format\":\"1.0\",\"transports\":[-1e999999]}");
        yield return (
            "integer beyond decimal",
            "{\"format\":\"1.0\",\"x\":1" + new string('0', 40) + "}"
        );
        yield return (
            "two templates with one name",
            """{"format":"1.0","info":{"title":"t","version":"1.0"},"types":[{"name":"Page","entry":"object","parameters":["T"],"members":[{"name":"items","type":"list<T>","position":0}]},{"name":"Page","entry":"object","parameters":["T"],"members":[{"name":"n","type":"int32","position":0}]}],"services":[]}"""
        );
        yield return (
            "a template that repeats a parameter, used",
            """{"format":"1.0","info":{"title":"t","version":"1.0"},"types":[{"name":"Pair","entry":"object","parameters":["A","A"],"members":[{"name":"first","type":"A","position":0}]},{"name":"Use","entry":"object","members":[{"name":"p","type":"Pair<int32,string>","position":0}]}],"services":[]}"""
        );
        yield return (
            "integer past a decimal outside a clientDefault",
            "{\"format\":\"1.0\",\"x\":170141183460469231731687303715884105727}"
        );
        foreach (var (name, text) in WideDefaultsInArrays)
        {
            yield return ("a client default past a decimal outside a member: " + name, text);
        }

        // within the depth limit of the options but past the 64 of the engine's own reader: a clean verdict, no throw
        foreach (var depth in new[] { 64, 65, 100, 255, 256 })
        {
            var nested =
                string.Concat(Enumerable.Repeat("{\"x\":", depth - 1))
                + "1"
                + new string('}', depth - 1);
            yield return (
                $"catalog {depth} levels deep",
                "{\"format\":\"1.0\",\"extra\":" + nested + "}"
            );
            yield return (
                $"openapi {depth} levels deep",
                "{\"openapi\":\"3.2.0\",\"info\":{\"title\":\"t\",\"version\":\"1\"},\"paths\":{},\"x-deep\":"
                    + nested
                    + "}"
            );
            yield return ($"no kind {depth} levels deep", "{\"extra\":" + nested + "}");
        }

        yield return ("duplicate key", "{\"a\":1,\"a\":2}");
        yield return (
            "deeper than the limit",
            string.Concat(Enumerable.Repeat("[", 300)) + string.Concat(Enumerable.Repeat("]", 300))
        );
        yield return ("null", "null");
        yield return ("empty", string.Empty);
    }

    private const string BIG_NUMBER = "79228162514264337593543950336";

    private static string WideDocument(string types, string extra) =>
        "{\"format\":\"1.0\",\"info\":{\"title\":\"t\",\"version\":\"1.0\"},\"types\":"
        + types
        + ",\"services\":[]"
        + extra
        + "}";

    private static string TwoObjects(string key) =>
        "[{\"" + key + "\":" + BIG_NUMBER + "},{\"" + key + "\":" + BIG_NUMBER + "}]";

    /// <summary>Documents that hold a client default past a decimal anywhere but at a member of a type.</summary>
    private static readonly (string Name, string Text)[] WideDefaultsInArrays =
    [
        ("closedUses", WideDocument("[]", ",\"closedUses\":" + TwoObjects("clientDefault"))),
        (
            "security roles",
            WideDocument("[]", ",\"security\":{\"roles\":" + TwoObjects("clientDefault") + "}")
        ),
        (
            "an escaped key",
            WideDocument("[]", ",\"closedUses\":" + TwoObjects("cl\\u0069entDefault"))
        ),
        (
            "type parameters",
            WideDocument(
                "[{\"name\":\"T\",\"entry\":\"object\",\"parameters\":"
                    + TwoObjects("clientDefault")
                    + ",\"members\":[]}]",
                string.Empty
            )
        ),
        (
            "nested in a client default",
            WideDocument(
                "[{\"name\":\"T\",\"entry\":\"object\",\"members\":[{\"name\":\"m\",\"type\":\"int128\",\"position\":0,\"clientDefault\":{\"clientDefault\":"
                    + BIG_NUMBER
                    + "}}]}]",
                string.Empty
            )
        ),
        (
            "an operation's transports",
            WideDocument(
                    "[]",
                    ",\"services\":[{\"id\":\"s\",\"hubs\":[],\"operations\":[{\"name\":\"O\",\"transports\":"
                        + TwoObjects("clientDefault")
                        + "}]}]"
                )
                .Replace(",\"services\":[],", ",", StringComparison.Ordinal)
        ),
    ];

    public static IEnumerable<string> ReproNames() => Repros().Select(r => r.Name);

    [Test]
    [MethodDataSource(nameof(ReproNames))]
    public async Task AReviewedFaultIsAFindingOnEveryEntryPoint(string name)
    {
        var text = Repros().Single(r => r.Name == name).Text;
        var failures = RunEntries(text, Encoding.UTF8.GetBytes(text), "repro");

        await Assert.That(string.Join("\n", failures)).IsEqualTo(string.Empty);
    }

    [Test]
    [Arguments(new byte[] { 0xED, 0xA0, 0x80 })]
    [Arguments(new byte[] { 0xC3 })]
    [Arguments(new byte[] { 0xFF, 0xFE })]
    public async Task BytesThatAreNotUtf8AreAFindingWithTheOffsetOnEveryBytesEntryPoint(byte[] bad)
    {
        byte[] document = [.. "{\"a\":\""u8, .. bad, .. "\"}"u8];

        var fromBytes = new SpecValidator().Validate(document.AsSpan());
        var fromStream = new SpecValidator().Validate(new MemoryStream(document));
        var fromChecker = Checker.Check(document.AsSpan());
        var fromCheckerStream = Checker.Check(new MemoryStream(document));

        foreach (
            var findings in new[]
            {
                fromBytes.Findings,
                fromStream.Findings,
                fromChecker,
                fromCheckerStream,
            }
        )
        {
            await Assert.That(findings.Count).IsEqualTo(1);
            await Assert.That(findings[0].Code).IsEqualTo("schema");
            await Assert
                .That(findings[0].Message)
                .Contains("not valid UTF-8 (first invalid byte at offset 6)");
        }
    }

    [Test]
    public async Task AnUnpairedSurrogateAndAnUnrepresentableNumberAreRefusedAtTheDocument()
    {
        // CTJ001 (Corvus.Text.Json analyzer) asks for UTF-8 literals here. These two cases test the string
        // overload on purpose: an escaped unpaired surrogate in UTF-16 text, and a raw unpaired UTF-16
        // surrogate, which has no UTF-8 form at all. A u8 literal would test another entry point.
#pragma warning disable CTJ001
        var surrogate = new SpecValidator().Validate("{\"openapi\":\"\\ud800\"}");
        var raw = new SpecValidator().Validate("{\"a\":\"\ud800\"}");
#pragma warning restore CTJ001
        var number = new SpecValidator().Validate(
            CATALOG.Replace(
                "\"problems\":[404]",
                "\"problems\":[1e999999,404]",
                StringComparison.Ordinal
            )
        );

        await Assert.That(surrogate.IsValid).IsFalse();
        await Assert.That(raw.IsValid).IsFalse();
        await Assert.That(raw.Findings[0].Code).IsEqualTo("schema");
        await Assert.That(number.Findings.Count).IsEqualTo(1);
        await Assert.That(number.Findings[0].Code).IsEqualTo("schema");
        await Assert.That(number.Findings[0].Path).IsEqualTo(string.Empty);
        await Assert.That(number.Findings[0].Message).Contains("byte offset");
    }

    [Test]
    public async Task MaxJsonDepthIsLoweredToTheSupportedBoundAndADeepDocumentIsAFindingNotAStackOverflow()
    {
        var options = new ValidationOptions
        {
            MaxJsonDepth = 50_010,
            Kind = DocumentKind.Catalog,
            IncludeLineColumn = false,
        };
        var deep = new string('[', 45_000) + new string(']', 45_000);

        var result = new SpecValidator(options).Validate(deep);
        var checkerResult = new CatalogChecker(options).Check(deep);

        await Assert.That(options.MaxJsonDepth).IsEqualTo(1024);
        await Assert.That(result.Findings.Count).IsEqualTo(1);
        await Assert.That(result.Findings[0].Code).IsEqualTo("schema");
        await Assert.That(checkerResult.Count).IsEqualTo(1);
    }

    [Test]
    public async Task AnUnpairedSurrogateInACatalogValueIsStillInvalidTextAtItsPointer()
    {
        var result = Checker.Check(
            CATALOG.Replace(
                "\"title\":\"Notes\"",
                "\"title\":\"a\\ud800b\"",
                StringComparison.Ordinal
            )
        );

        await Assert.That(result.Select(f => f.Code)).Contains("invalid-text");
        await Assert
            .That(result.First(f => f.Code == "invalid-text").Path)
            .IsEqualTo("/info/title");
    }

    [Test]
    public async Task TheSeedsAreCleanBeforeTheyAreMutated()
    {
        foreach (var (name, text) in Seeds)
        {
            var kind = name == "merged" ? DocumentKind.Merged : DocumentKind.Unknown;
            var result = new SpecValidator(
                new ValidationOptions { Kind = kind, IncludeLineColumn = false }
            ).Validate(text);

            await Assert
                .That(string.Join("\n", result.Findings))
                .IsEqualTo(string.Empty)
                .Because(name);
        }
    }

    [Test]
    public async Task MutatedDocumentsNeverMakeAnEntryPointThrowOrLeakAPath()
    {
        var random = new SeededSource(FUZZ_SEED);
        var documents = Enumerable
            .Range(0, FUZZ_DOCUMENTS)
            .Select(i =>
            {
                var (name, seed) = Seeds[i % Seeds.Length];
                var (text, bytes) = DocumentMutator.Mutate(seed, random);
                return (Label: $"{i} ({name})", Text: text, Bytes: bytes);
            })
            .ToList();
        var failures = new ConcurrentBag<string>();

        Parallel.ForEach(
            documents,
            document =>
            {
                foreach (var failure in RunEntries(document.Text, document.Bytes, document.Label))
                {
                    failures.Add(failure);
                }
            }
        );

        await Assert
            .That(string.Join("\n", failures.Order(StringComparer.Ordinal).Take(10)))
            .IsEqualTo(string.Empty);
    }

    private static IEnumerable<(string Name, Func<IEnumerable<Finding>> Run)> Entries(
        string text,
        byte[] bytes
    )
    {
        foreach (var (index, validator) in Validators.Index())
        {
            yield return ($"Validate(string)[{index}]", () => validator.Validate(text).Findings);
        }

        yield return ("Validate(bytes)", () => Validators[0].Validate(bytes.AsSpan()).Findings);
        yield return (
            "Validate(stream)",
            () => Validators[3].Validate(new MemoryStream(bytes)).Findings
        );
        yield return (
            "Detect",
            () =>
            {
                SpecValidator.Detect(text);
                return Array.Empty<Finding>();
            }
        );
        yield return ("CheckMergedOpenApi", () => MergedDocumentRules.CheckMergedOpenApi(text));
        yield return (
            "CheckCatalogDrift(seed,x)",
            () => MergedDocumentRules.CheckCatalogDrift(CATALOG, text)
        );
        yield return (
            "CheckCatalogDrift(x,seed)",
            () => MergedDocumentRules.CheckCatalogDrift(text, CATALOG)
        );
        yield return (
            "CheckCatalogDrift(x,x)",
            () => MergedDocumentRules.CheckCatalogDrift(text, text)
        );
        yield return (
            "CheckCatalogMerge",
            () => MergedDocumentRules.CheckCatalogMerge([CATALOG, text])
        );
        yield return ("CatalogChecker(string)", () => Checker.Check(text));
        yield return ("CatalogChecker(bytes)", () => Checker.Check(bytes.AsSpan()));
        yield return ("OpenApiValidator", () => OpenApi.Check(text));
    }

    private static readonly string[] Forbidden =
    [
        .. new[] { Path.GetTempPath(), AppContext.BaseDirectory, Environment.CurrentDirectory }
            .Select(p => p.TrimEnd('/', '\\'))
            .Where(p => p.Length > 1),
        "/home/",
        "/repos/",
        "/tmp/",
        "file://",
    ];

    private static List<string> RunEntries(string text, byte[] bytes, string label)
    {
        var failures = new List<string>();
        foreach (var (name, run) in Entries(text, bytes))
        {
            try
            {
                var findings = run().ToList();
                failures.AddRange(
                    from finding in findings
                    from bad in Forbidden
                    where
                        finding.Message.Contains(bad, StringComparison.Ordinal)
                        || finding.Path.Contains(bad, StringComparison.Ordinal)
                    select $"{label} {name}: a path '{bad}' in {finding}"
                );
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                failures.Add($"{label} {name}: {e.GetType().Name}: {e.Message.Split('\n')[0]}");
            }
        }

        return failures;
    }
}
