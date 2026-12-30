// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace OpenTransport.Validation.Tests;

/// <summary>
/// Security object variants (OT-CAT-120 to 122) put into every place a document has an object, in every shape a
/// writer could get wrong, through every entry point: nothing throws, every code is on the closed list, an
/// anonymous finding names <c>/security/roles</c>, and the entry points agree.
/// </summary>
internal sealed partial class SecurityVariantTests
{
    private const string DUPLICATE_KEY = "\"@@duplicate@@\"";
    private const string DUPLICATE_ROLES_KEY = "\"@@duplicate-roles@@\"";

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
        ("roles-null", """{"roles":null}"""),
        ("roles-empty", """{"roles":[]}"""),
        ("roles-user", """{"roles":["User"]}"""),
        ("roles-unsorted", """{"roles":["Reader","Editor"]}"""),
        ("roles-duplicate", """{"roles":["a","a"]}"""),
        ("roles-false", """{"roles":false}"""),
        ("roles-null-unknown-key", """{"roles":null,"x":1}"""),
        ("anonymous-and-roles", """{"anonymous":true,"roles":[]}"""),
        ("anonymous-unknown-key", """{"anonymous":true,"x":1}"""),
        ("anonymous-twice", DUPLICATE_KEY),
        ("roles-twice", DUPLICATE_ROLES_KEY),
        ("security-null", "null"),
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
        "removed-hub",
        "changed-hub",
        "removed-operation",
        "changed-operation",
        "roles-missing",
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
            var parsed = JsonNode.Parse(seed);
            var pointers = ObjectPointers(parsed)
                .Where(p => !file.Contains("rich", StringComparison.Ordinal) || Interesting(p))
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
        await Assert.That(string.Join("\n", problems.Order(StringComparer.Ordinal).Take(10))).IsEqualTo(string.Empty);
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
                    problems.Add($"{label} {name}: the code '{finding.Code}' is not on a closed list");
                }

                if (
                    finding.Code.StartsWith("anonymous-", StringComparison.Ordinal)
                    && !finding.Path.EndsWith("/security/roles", StringComparison.Ordinal)
                    && !IsHubWithoutSecurity(mutant.Text, finding.Path)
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

    /// <summary>OT-CAT-120: a hub that inherits its null roles is named itself, having no marker to name.</summary>
    private static bool IsHubWithoutSecurity(string text, string path)
    {
        var parts = path.Split('/');
        if (parts is not ["", "services", var service, "hubs", var hub])
        {
            return false;
        }

        using var document = JsonDocument.Parse(text);
        return !document
            .RootElement.GetProperty("services"u8)[int.Parse(service, CultureInfo.InvariantCulture)]
            .GetProperty("hubs"u8)[int.Parse(hub, CultureInfo.InvariantCulture)]
            .TryGetProperty("security"u8, out _);
    }

    private static string? Keys(Dictionary<string, List<Finding>> results, string name) =>
        results.TryGetValue(name, out var findings) ? Keys(findings) : null;

    private static string Keys(IEnumerable<Finding> findings) =>
        string.Join("\n", findings.Select(f => f.Code + "@" + f.Path));

    [Test]
    public async Task RolesNullOnAnOperationOverridesParentRolesAndIsRefusedOnAHubOrAService()
    {
        var seed = await File.ReadAllTextAsync(Path.Combine(Root, CatalogFiles[0])).ConfigureAwait(false);
        var rolesNull = Variants.Single(v => v.Name == "roles-null");
        var legacy = Variants.Single(v => v.Name == "anonymous");
        var rolesTwice = Variants.Single(v => v.Name == "roles-twice");
        var catalogs = new[]
        {
            Mutant(seed, "/services/1/operations/2", rolesNull, bare: false),
            Mutant(seed, "/services/0/hubs/0/operations/0", rolesNull, bare: false),
            Mutant(seed, "/services/1/hubs/0", rolesNull, bare: false),
            Mutant(seed, "/services/1", rolesNull, bare: false),
            Mutant(seed, "/services/1/operations/2", legacy, bare: false),
            Mutant(seed, "/services/1/operations/2", rolesTwice, bare: false),
        };

        await Assert.That(Keys(Checker.Check(catalogs[0].Text))).IsEqualTo(string.Empty);
        await Assert.That(Keys(Checker.Check(catalogs[1].Text))).IsEqualTo(string.Empty);
        await Assert.That(Keys(Checker.Check(catalogs[2].Text))).IsEqualTo("schema@/services/1/hubs/0/security/roles");
        await Assert.That(Keys(Checker.Check(catalogs[3].Text))).IsEqualTo("schema@/services/1/security/roles");
        await Assert
            .That(Keys(Checker.Check(catalogs[4].Text)))
            .IsEqualTo("schema@/services/1/operations/2/security\nschema@/services/1/operations/2/security/anonymous");
        var duplicateRolesFindings = Checker.Check(catalogs[5].Text);
        await Assert.That(duplicateRolesFindings.Count).IsEqualTo(1);
        await Assert.That(duplicateRolesFindings[0].Code).IsEqualTo("schema");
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
        var value = variant.Json switch
        {
            DUPLICATE_KEY => JsonValue.Create("@@duplicate@@"),
            DUPLICATE_ROLES_KEY => JsonValue.Create("@@duplicate-roles@@"),
            _ => JsonNode.Parse(variant.Json),
        };
        target.AsObject()[key] = bare ? JsonValue.Create(true) : value;
        var text = root.ToJsonString();
        if (!bare)
        {
            if (variant.Json == DUPLICATE_KEY)
            {
                text = text.Replace(DUPLICATE_KEY, """{"anonymous":true,"anonymous":true}""", StringComparison.Ordinal);
            }
            else if (variant.Json == DUPLICATE_ROLES_KEY)
            {
                text = text.Replace(DUPLICATE_ROLES_KEY, """{"roles":[],"roles":null}""", StringComparison.Ordinal);
            }
        }

        return ($"{(pointer.Length == 0 ? "/" : pointer)} {(bare ? "bare-anonymous" : variant.Name)}", text);
    }

    private static JsonNode Resolve(JsonNode root, string pointer)
    {
        var node = root;
        foreach (var segment in pointer[1..].Split('/'))
        {
            node = node is JsonArray array ? array[int.Parse(segment, CultureInfo.InvariantCulture)]! : node[segment]!;
        }

        return node;
    }

    private static IEnumerable<string> ObjectPointers(JsonNode? node, string path = "")
    {
        switch (node)
        {
            case JsonObject obj:
                yield return path;
                foreach (var (key, child) in obj)
                {
                    foreach (
                        var pointer in ObjectPointers(
                            child,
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
                        var pointer in ObjectPointers(array[i], path + "/" + i.ToString(CultureInfo.InvariantCulture))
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
        var codes = Backticked().Matches(section).Select(m => m.Groups[1].Value).ToHashSet(StringComparer.Ordinal);
        return codes;
    }

    [GeneratedRegex("`([a-z]+(?:-[a-z]+)*)`", RegexOptions.CultureInvariant)]
    private static partial Regex Backticked();

    private static string FindRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "spec", "catalog.md")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("no spec/catalog.md above the test binary");
    }
}
