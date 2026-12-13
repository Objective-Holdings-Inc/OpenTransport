// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using OpenTransport.Validation.Testing;
using TUnit.Assertions;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace OpenTransport.Validation.Tests;

/// <summary>
/// A document nested within the depth limit of the options gets the verdict its content deserves on every entry
/// point, and a document nested past it is one <c>schema</c> finding at the document. The depths pin the places
/// where two limits meet: the 64 of the schema engine's own reader (the default of the reader when nobody sets
/// one) and the 256 of <see cref="ValidationOptions.MaxJsonDepth"/>.
/// </summary>
internal sealed class JsonDepthTests
{
    // the nesting depth the engine's reader allows when it is given no limit: a document 64 levels deep is read, one
    // 65 levels deep is not
    private const int ENGINE_DEFAULT_DEPTH = 64;

    private const int LIMIT = 256;

    private const string OPENAPI_HEAD =
        """{"openapi":"3.2.0","info":{"title":"Pets","version":"1.0.0"},"paths":{},"x-deep":""";

    /// <summary>The depths of a document that is within the limit, around each place a limit applies.</summary>
    public static IEnumerable<int> DepthsWithinTheLimit() =>
        [
            ENGINE_DEFAULT_DEPTH - 1,
            ENGINE_DEFAULT_DEPTH,
            ENGINE_DEFAULT_DEPTH + 1,
            ENGINE_DEFAULT_DEPTH + 2,
            128,
            LIMIT - 1,
            LIMIT,
        ];

    // `levels` objects inside each other, around the number 1: levels 0 is the number itself
    private static string Nest(int levels) =>
        string.Concat(Enumerable.Repeat("{\"x\":", levels)) + "1" + new string('}', levels);

    /// <summary>A catalog the checks refuse for its unknown key, whose document is exactly <paramref name="depth"/> levels deep.</summary>
    private static string CatalogAt(int depth) =>
        "{\"format\":\"1.0\",\"extra\":" + Nest(depth - 1) + "}";

    /// <summary>An OpenAPI 3.2 document that conforms, whose document is exactly <paramref name="depth"/> levels deep.</summary>
    private static string OpenApiAt(int depth) => OPENAPI_HEAD + Nest(depth - 1) + "}";

    /// <summary>A document of no kind, exactly <paramref name="depth"/> levels deep.</summary>
    private static string UnknownAt(int depth) => "{\"extra\":" + Nest(depth - 1) + "}";

    private static List<(string Name, Func<string, IReadOnlyList<Finding>> Run)> Entries(
        ValidationOptions options
    )
    {
        List<(string Name, Func<string, IReadOnlyList<Finding>> Run)> entries =
        [
            ("Validate(string)", t => new SpecValidator(options).Validate(t).Findings),
            (
                "Validate(bytes)",
                t => new SpecValidator(options).Validate(Encoding.UTF8.GetBytes(t)).Findings
            ),
            (
                "Validate(stream)",
                t =>
                    new SpecValidator(options)
                        .Validate(new MemoryStream(Encoding.UTF8.GetBytes(t)))
                        .Findings
            ),
            ("Validate(string, no line and column)", t => new SpecValidator(
                        new ValidationOptions
                        {
                            Kind = options.Kind,
                            MaxJsonDepth = options.MaxJsonDepth,
                            IncludeLineColumn = false,
                        }
                    ).Validate(t).Findings),
            ("SpecAssert.IsValid(string)", t => Asserted(() => SpecAssert.IsValid(t, options))),
            (
                "SpecAssert.IsValid(stream)",
                t =>
                    Asserted(() =>
                        SpecAssert.IsValid(new MemoryStream(Encoding.UTF8.GetBytes(t)), options)
                    )
            ),
        ];

        // the MSBuild task reads its files with the default options and takes no others
        if (options.MaxJsonDepth == LIMIT)
        {
            entries.Add(("SpecFileValidator (the MSBuild task)", FromFile));
        }

        return entries;
    }

    // SpecAssert reports the findings in its one exception; any other exception is the fault under test
    private static IReadOnlyList<Finding> Asserted(Action assert)
    {
        try
        {
            assert();
            return [];
        }
        catch (SpecValidationException e)
        {
            return e.Findings;
        }
    }

    private static IReadOnlyList<Finding> FromFile(string text)
    {
        var folder = Directory.CreateTempSubdirectory("ot-depth-");
        try
        {
            var path = Path.Combine(folder.FullName, "doc.json");
            File.WriteAllBytes(path, Encoding.UTF8.GetBytes(text));
            return [.. SpecFileValidator.Check(folder.FullName, [path]).Select(r => r.Finding)];
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    private static string Describe(IEnumerable<Finding> findings) =>
        string.Join("\n", findings.Select(f => $"{f.Code} {f.Path} {f.Message}"));

    private static List<string> VerdictsDifferFromTheShallowOne(
        Func<int, string> document,
        int depth,
        ValidationOptions options
    )
    {
        var failures = new List<string>();
        foreach (var (name, run) in Entries(options))
        {
            try
            {
                var shallow = Describe(run(document(2)));
                var deep = Describe(run(document(depth)));
                if (shallow != deep)
                {
                    failures.Add($"{name}: depth {depth}: '{deep}' instead of '{shallow}'");
                }
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                failures.Add(
                    $"{name}: depth {depth}: {e.GetType().Name}: {e.Message.Split('\n')[0]}"
                );
            }
        }

        return failures;
    }

    [Test]
    [MethodDataSource(nameof(DepthsWithinTheLimit))]
    public async Task ACatalogNestedWithinTheLimitGetsTheFindingsOfAShallowOneOnEveryEntryPoint(
        int depth
    )
    {
        foreach (var kind in new[] { DocumentKind.Unknown, DocumentKind.Catalog })
        {
            var failures = VerdictsDifferFromTheShallowOne(
                CatalogAt,
                depth,
                new ValidationOptions { Kind = kind }
            );

            await Assert
                .That(string.Join("\n", failures))
                .IsEqualTo(string.Empty)
                .Because(kind.ToString());
        }

        await Assert
            .That(Describe(new CatalogChecker().Check(CatalogAt(depth))))
            .IsEqualTo(Describe(new CatalogChecker().Check(CatalogAt(2))));
        await Assert
            .That(
                Describe(
                    new CatalogChecker().Check(Encoding.UTF8.GetBytes(CatalogAt(depth)).AsSpan())
                )
            )
            .IsEqualTo(Describe(new CatalogChecker().Check(CatalogAt(2))));
    }

    [Test]
    [MethodDataSource(nameof(DepthsWithinTheLimit))]
    public async Task AnOpenApiDocumentNestedWithinTheLimitIsValidOnEveryEntryPoint(int depth)
    {
        foreach (var kind in new[] { DocumentKind.Unknown, DocumentKind.OpenApi32 })
        {
            var failures = VerdictsDifferFromTheShallowOne(
                OpenApiAt,
                depth,
                new ValidationOptions { Kind = kind }
            );

            await Assert
                .That(string.Join("\n", failures))
                .IsEqualTo(string.Empty)
                .Because(kind.ToString());
        }

        await Assert
            .That(Describe(new OpenApiValidator().Check(OpenApiAt(2))))
            .IsEqualTo(string.Empty);
        await Assert
            .That(Describe(new OpenApiValidator().Check(OpenApiAt(depth))))
            .IsEqualTo(string.Empty);
    }

    [Test]
    [MethodDataSource(nameof(DepthsWithinTheLimit))]
    public async Task ADocumentOfNoKindNestedWithinTheLimitGetsTheFindingsOfAShallowOne(int depth)
    {
        var failures = VerdictsDifferFromTheShallowOne(UnknownAt, depth, new ValidationOptions());

        await Assert.That(string.Join("\n", failures)).IsEqualTo(string.Empty);
        await Assert
            .That(new SpecValidator().Validate(UnknownAt(depth)).Findings.Count)
            .IsEqualTo(1);
    }

    [Test]
    [Arguments(LIMIT + 1)]
    [Arguments(LIMIT + 100)]
    public async Task ADocumentNestedPastTheLimitIsOneSchemaFindingAtTheDocumentOnEveryEntryPoint(
        int depth
    )
    {
        foreach (
            var (kind, text) in new[]
            {
                (DocumentKind.Catalog, CatalogAt(depth)),
                (DocumentKind.OpenApi32, OpenApiAt(depth)),
                (DocumentKind.Unknown, CatalogAt(depth)),
                (DocumentKind.Unknown, OpenApiAt(depth)),
                (DocumentKind.Unknown, UnknownAt(depth)),
            }
        )
        {
            foreach (var (name, run) in Entries(new ValidationOptions { Kind = kind }))
            {
                var findings = run(text);

                await Assert.That(findings.Count).IsEqualTo(1).Because($"{name} {kind}");
                await Assert.That(findings[0].Code).IsEqualTo("schema").Because($"{name} {kind}");
                await Assert
                    .That(findings[0].Path)
                    .IsEqualTo(string.Empty)
                    .Because($"{name} {kind}");
                await Assert
                    .That(findings[0].Message)
                    .Contains("maximum configured depth of 256")
                    .Because($"{name} {kind}");
            }
        }
    }

    [Test]
    [Arguments(10, 10, true)]
    [Arguments(10, 11, false)]
    [Arguments(ENGINE_DEFAULT_DEPTH, ENGINE_DEFAULT_DEPTH, true)]
    [Arguments(ENGINE_DEFAULT_DEPTH, ENGINE_DEFAULT_DEPTH + 1, false)]
    [Arguments(1024, 1024, true)]
    [Arguments(1024, 1025, false)]
    public async Task TheDepthOfTheOptionsIsTheLimitOnEveryEntryPointAndNothingElseLimitsTheEngine(
        int maxJsonDepth,
        int depth,
        bool within
    )
    {
        var options = new ValidationOptions { MaxJsonDepth = maxJsonDepth };
        foreach (var (name, run) in Entries(options))
        {
            var openApi = run(OpenApiAt(depth));
            var catalog = run(CatalogAt(depth));

            await Assert
                .That(openApi.Count == 0)
                .IsEqualTo(within)
                .Because($"{name} openapi {depth}/{maxJsonDepth}");
            if (within)
            {
                await Assert
                    .That(Describe(catalog))
                    .IsEqualTo(Describe(run(CatalogAt(2))))
                    .Because($"{name} catalog {depth}/{maxJsonDepth}");
            }
            else
            {
                await Assert
                    .That(catalog.Count)
                    .IsEqualTo(1)
                    .Because($"{name} catalog {depth}/{maxJsonDepth}");
                await Assert.That(catalog[0].Code).IsEqualTo("schema");
                await Assert.That(openApi.Single().Code).IsEqualTo("schema");
            }
        }
    }
}
