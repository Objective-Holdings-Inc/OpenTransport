// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using TUnit.Assertions;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace OpenTransport.Validation.Tests;

/// <summary>
/// The anonymous marker (OT-CAT-120, 121) put into every place a document has an object, in every shape a
/// writer could get wrong, through every entry point: nothing throws, every code is on the closed list, an
/// anonymous finding names the marker, and the entry points agree.
/// </summary>
internal sealed partial class SecurityVariantTests
{
    private const string DUPLICATE_KEY = "\"@@duplicate@@\"";

    private static readonly string Root = FindRoot();

    private static readonly string[] CatalogFiles =
    [
        "conformance/catalog/anonymous.catalog.json",
        "conformance/scenarios/session.catalog.json",
        "conformance/catalog/rich.catalog.json",
    ];

    /// <summary>The value written at the key <c>security</c>, and a bare <c>anonymous</c> key.</summary>
    private static readonly (string Name, string Json)[] Variants =
    [
        ("anonymous", """{"anonymous":true}"""),
        ("anonymous-false", """{"anonymous":false}"""),
        ("anonymous-null", """{"anonymous":null}"""),
        ("anonymous-text", """{"anonymous":"true"}"""),
        ("anonymous-number", """{"anonymous":1}"""),
        ("anonymous-array", """{"anonymous":[true]}"""),
        ("empty", "{}"),
        ("roles-empty", """{"roles":[]}"""),
        ("roles-user", """{"roles":["User"]}"""),
        ("anonymous-and-roles", """{"anonymous":true,"roles":[]}"""),
        ("anonymous-unknown-key", """{"anonymous":true,"x":1}"""),
        ("anonymous-twice", DUPLICATE_KEY),
        ("security-array", "[]"),
        ("security-text", "\"anonymous\""),
        ("security-true", "true"),
    ];

    private static readonly bool[] Bare = [false, true];

    private static readonly CatalogChecker Checker = new();
    private static readonly SpecValidator Validator = new(
        new ValidationOptions { Kind = DocumentKind.Catalog, IncludeLineColumn = false }
    );

    private static readonly HashSet<string> CatalogCodes = ClosedCodes();

    /// <summary>What the two-document rules report: their own codes, and a fragment that is no catalog is a schema fault.</summary>
    private static readonly HashSet<string> TwoDocumentCodes =
    [
        "schema",
        "removed-type",
        "changed-type",
        "removed-service",
        "changed-service",
        "merge-format",
        "merge-type-conflict",
        "merge-service-conflict",
        "merge-path-conflict",
    ];

    [Test]
    public async Task EveryMarkerVariantAtEveryObjectOfTheServicesNeverThrowsAndIsJudgedByTheClosedCodes()
    {
        var problems = new ConcurrentBag<string>();
        var documents = 0;
        foreach (var file in CatalogFiles)
        {
            var seed = await File.ReadAllTextAsync(Path.Combine(Root, file)).ConfigureAwait(false);
            var parsed = JsonNode.Parse(seed)!;
            var pointers = ObjectPointers(parsed)
                .Where(p => file.Contains("rich", StringComparison.Ordinal) ? Interesting(p) : true)
                .ToList();
            var mutants = (
                from pointer in pointers
                from variant in Variants
                from bare in Bare
                where !bare || variant.Name == "anonymous"
                select Mutant(seed, pointer, variant, bare)
            ).ToList();
            documents += mutants.Count;
            Parallel.ForEach(mutants, mutant => Judge(file, seed, mutant, problems));
        }

        await Assert.That(documents).IsGreaterThan(1000);
        await Assert
            .That(string.Join("\n", problems.Order(StringComparer.Ordinal).Take(10)))
            .IsEqualTo(string.Empty);
    }

    /// <summary>Rich has many type objects; the markers go on the root and on every service, hub and operation.</summary>
    private static bool Interesting(string pointer) =>
        pointer.Length == 0 || pointer.StartsWith("/services", StringComparison.Ordinal);

    private static void Judge(
        string file,
        string seed,
        (string Label, string Text) mutant,
        ConcurrentBag<string> problems
    )
    {
        var bytes = System.Text.Encoding.UTF8.GetBytes(mutant.Text);
        var label = $"{file} {mutant.Label}";
        var entries = new (string Name, Func<IEnumerable<Finding>> Run)[]
        {
            ("Validate(string)", () => Validator.Validate(mutant.Text).Findings),
            ("Validate(bytes)", () => Validator.Validate(bytes.AsSpan()).Findings),
            ("Validate(stream)", () => Validator.Validate(new MemoryStream(bytes)).Findings),
            ("Check(string)", () => Checker.Check(mutant.Text)),
            ("Check(bytes)", () => Checker.Check(bytes.AsSpan())),
            ("drift(seed,x)", () => MergedDocumentRules.CheckCatalogDrift(seed, mutant.Text)),
            ("drift(x,seed)", () => MergedDocumentRules.CheckCatalogDrift(mutant.Text, seed)),
            ("drift(x,x)", () => MergedDocumentRules.CheckCatalogDrift(mutant.Text, mutant.Text)),
            ("merge(seed,x)", () => MergedDocumentRules.CheckCatalogMerge([seed, mutant.Text])),
            ("merge(x,seed)", () => MergedDocumentRules.CheckCatalogMerge([mutant.Text, seed])),
            ("merge(x,x)", () => MergedDocumentRules.CheckCatalogMerge([mutant.Text, mutant.Text])),
        };
        var results = new Dictionary<string, List<Finding>>(StringComparer.Ordinal);
        foreach (var (name, run) in entries)
        {
            try
            {
                results[name] = [.. run()];
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                problems.Add($"{label} {name}: {e.GetType().Name}: {e.Message.Split('\n')[0]}");
            }
        }

        foreach (var (name, findings) in results)
        {
            foreach (var finding in findings)
            {
                var allowed =
                    name.StartsWith("drift", StringComparison.Ordinal)
                    || name.StartsWith("merge", StringComparison.Ordinal)
                        ? TwoDocumentCodes
                        : CatalogCodes;
                if (!allowed.Contains(finding.Code))
                {
                    problems.Add(
                        $"{label} {name}: the code '{finding.Code}' is not on a closed list"
                    );
                }

                if (
                    finding.Code.StartsWith("anonymous-", StringComparison.Ordinal)
                    && !finding.Path.EndsWith("/security/anonymous", StringComparison.Ordinal)
                )
                {
                    problems.Add($"{label} {name}: {finding} does not name the marker");
                }
            }
        }

        if (
            results.TryGetValue("Check(string)", out var reference)
            && Keys(results, "Validate(string)") is { } viaValidator
            && viaValidator != Keys(reference)
        )
        {
            problems.Add($"{label}: Validate(string) and Check(string) disagree");
        }

        foreach (var other in new[] { "Validate(bytes)", "Validate(stream)", "Check(bytes)" })
        {
            if (
                results.TryGetValue("Check(string)", out var text)
                && Keys(results, other) is { } keys
                && keys != Keys(text)
            )
            {
                problems.Add($"{label}: {other} and Check(string) disagree");
            }
        }
    }

    private static string? Keys(Dictionary<string, List<Finding>> results, string name) =>
        results.TryGetValue(name, out var findings) ? Keys(findings) : null;

    private static string Keys(IEnumerable<Finding> findings) =>
        string.Join("\n", findings.Select(f => f.Code + "@" + f.Path));

    [Test]
    public async Task TheMarkerOnAnOperationOfANoRoleServiceIsAcceptedAndTheSameMarkerOnAHubOrAServiceIsASchemaFault()
    {
        var seed = await File.ReadAllTextAsync(Path.Combine(Root, CatalogFiles[0]))
            .ConfigureAwait(false);
        var catalogs = new[]
        {
            Mutant(seed, "/services/1/operations/2", Variants[0], bare: false),
            Mutant(seed, "/services/1/hubs/0", Variants[0], bare: false),
            Mutant(seed, "/services/1", Variants[0], bare: false),
        };

        await Assert.That(Keys(Checker.Check(catalogs[0].Text))).IsEqualTo(string.Empty);
        await Assert
            .That(Keys(Checker.Check(catalogs[1].Text)))
            .IsEqualTo(
                "schema@/services/1/hubs/0/security\nschema@/services/1/hubs/0/security/anonymous"
            );
        await Assert
            .That(Keys(Checker.Check(catalogs[2].Text)))
            .IsEqualTo("schema@/services/1/security\nschema@/services/1/security/anonymous");
    }

    private static (string Label, string Text) Mutant(
        string seed,
        string pointer,
        (string Name, string Json) variant,
        bool bare
    )
    {
        var root = JsonNode.Parse(seed)!;
        var target = pointer.Length == 0 ? root : Resolve(root, pointer);
        var key = bare ? "anonymous" : "security";
        var value =
            variant.Json == DUPLICATE_KEY
                ? JsonValue.Create("@@duplicate@@")
                : JsonNode.Parse(variant.Json);
        target.AsObject()[key] = bare ? JsonValue.Create(true) : value;
        var text = root.ToJsonString();
        if (variant.Json == DUPLICATE_KEY && !bare)
        {
            text = text.Replace(
                DUPLICATE_KEY,
                """{"anonymous":true,"anonymous":true}""",
                StringComparison.Ordinal
            );
        }

        return (
            $"{(pointer.Length == 0 ? "/" : pointer)} {(bare ? "bare-anonymous" : variant.Name)}",
            text
        );
    }

    private static JsonNode Resolve(JsonNode root, string pointer)
    {
        var node = root;
        foreach (var segment in pointer[1..].Split('/'))
        {
            node = node is JsonArray array
                ? array[int.Parse(segment, System.Globalization.CultureInfo.InvariantCulture)]!
                : node[segment]!;
        }

        return node;
    }

    private static IEnumerable<string> ObjectPointers(JsonNode node, string path = "")
    {
        switch (node)
        {
            case JsonObject obj:
                yield return path;
                foreach (var (key, child) in obj)
                {
                    foreach (
                        var pointer in ObjectPointers(
                            child!,
                            path
                                + "/"
                                + key.Replace("~", "~0", StringComparison.Ordinal)
                                    .Replace("/", "~1", StringComparison.Ordinal)
                        )
                    )
                    {
                        yield return pointer;
                    }
                }

                break;
            case JsonArray array:
                for (var i = 0; i < array.Count; i++)
                {
                    foreach (
                        var pointer in ObjectPointers(
                            array[i]!,
                            path
                                + "/"
                                + i.ToString(System.Globalization.CultureInfo.InvariantCulture)
                        )
                    )
                    {
                        yield return pointer;
                    }
                }

                break;
            default:
                break;
        }
    }

    /// <summary>The codes of spec/catalog.md section 12.</summary>
    private static HashSet<string> ClosedCodes()
    {
        var spec = File.ReadAllText(Path.Combine(Root, "spec", "catalog.md"));
        var start = spec.IndexOf("## 12. Codes", StringComparison.Ordinal);
        var section = spec[start..spec.IndexOf("The codes `", start, StringComparison.Ordinal)];
        var codes = Backticked()
            .Matches(section)
            .Select(m => m.Groups[1].Value)
            .ToHashSet(StringComparer.Ordinal);
        return codes;
    }

    [GeneratedRegex("`([a-z]+(?:-[a-z]+)*)`", RegexOptions.CultureInvariant)]
    private static partial Regex Backticked();

    private static string FindRoot()
    {
        for (
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            dir is not null;
            dir = dir.Parent
        )
        {
            if (File.Exists(Path.Combine(dir.FullName, "spec", "catalog.md")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("no spec/catalog.md above the test binary");
    }
}
