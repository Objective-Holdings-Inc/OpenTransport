// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using OpenTransport.Validation;

namespace CatalogCheck;

/// <summary>The files the repository check reads, held as text so tests can change them in memory.</summary>
internal sealed record CatalogFiles(
    string SchemaText,
    string SpecText,
    IReadOnlyDictionary<string, string> Catalogs,
    string RefusalsText,
    string RefusalsSchemaText,
    string DiagnosticsText,
    string LegacyFixtureText
)
{
    private const string FIXTURE_FOLDER = "conformance/catalog";

    /// <summary>Reads the files from a repository root.</summary>
    public static CatalogFiles Load(string root)
    {
        var catalogs = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (
            var path in Directory.GetFiles(Path.Combine(root, FIXTURE_FOLDER), "*.catalog.json")
        )
        {
            catalogs[Path.GetFileName(path)] = File.ReadAllText(path);
        }

        return new CatalogFiles(
            File.ReadAllText(Path.Combine(root, "spec", "catalog.schema.json")),
            File.ReadAllText(Path.Combine(root, "spec", "catalog.md")),
            catalogs,
            File.ReadAllText(Path.Combine(root, FIXTURE_FOLDER, "refusals.json")),
            File.ReadAllText(Path.Combine(root, FIXTURE_FOLDER, "refusals.schema.json")),
            File.ReadAllText(Path.Combine(root, "vectors", "generator-diagnostics.json")),
            File.ReadAllText(Path.Combine(root, "vectors", "fixture.opentransport.json"))
        );
    }

    /// <summary>Finds the repository root: the nearest ancestor of <paramref name="start"/> holding spec/catalog.md.</summary>
    public static string? FindRoot(string start)
    {
        for (var dir = new DirectoryInfo(start); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "spec", "catalog.md")))
            {
                return dir.FullName;
            }
        }

        return null;
    }
}

/// <summary>
/// The repository check: the schema is a valid, closed, described 2020-12 schema; every committed catalog
/// fixture conforms; every refusal case gives exactly the findings it states and every code and rule has a
/// case; the generator diagnostics are the same faults; the vector fixture and its catalog form agree.
/// </summary>
internal static partial class RepositoryCheck
{
    private const string SCHEMA = "spec/catalog.schema.json";
    private const string REFUSALS = "conformance/catalog/refusals.json";
    private const string OBJECTS_FIXTURE = "objects.catalog.json";

    /// <summary>Rules that compare two catalogs: the merge tool and the drift guard check them, not this tool.</summary>
    private static readonly HashSet<string> RulesOfTwoCatalogs = new(StringComparer.Ordinal)
    {
        "OT-CAT-090",
        "OT-CAT-100",
    };

    /// <summary>Runs every check; empty when the repository is consistent.</summary>
    public static IReadOnlyList<string> Run(CatalogFiles files)
    {
        ArgumentNullException.ThrowIfNull(files);
        var problems = new List<string>();
        foreach (var problem in CatalogSchema.Lint(files.SchemaText))
        {
            problems.Add($"{SCHEMA}: {problem}");
        }

        if (problems.Count > 0)
        {
            return problems;
        }

        var checker = new CatalogChecker(files.SchemaText);
        foreach (var (name, text) in files.Catalogs)
        {
            problems.AddRange(checker.Check(text).Select(f => $"conformance/catalog/{name}: {f}"));
        }

        CheckRefusals(checker, files, problems);
        CheckDiagnostics(checker, files.DiagnosticsText, problems);
        if (files.Catalogs.TryGetValue(OBJECTS_FIXTURE, out var objects))
        {
            problems.AddRange(
                FixtureParity
                    .Compare(files.LegacyFixtureText, objects)
                    .Select(p => $"{OBJECTS_FIXTURE}: {p}")
            );
        }
        else
        {
            problems.Add($"conformance/catalog/{OBJECTS_FIXTURE} is missing");
        }

        return problems;
    }

    /// <summary>The codes of section 12 of catalog.md.</summary>
    public static IReadOnlySet<string> SpecCodes(string spec)
    {
        var start = spec.IndexOf("## 12. Codes", StringComparison.Ordinal);
        var end = spec.IndexOf("## 13.", StringComparison.Ordinal);
        var section = spec[start..end];
        var list = section[..section.IndexOf("The codes `", StringComparison.Ordinal)];
        return Backticked()
            .Matches(list)
            .Select(m => m.Groups[1].Value)
            .ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>The OT-CAT ids catalog.md defines (a bold id at the start of a rule).</summary>
    public static IReadOnlySet<string> SpecRules(string spec) =>
        RuleDefinition()
            .Matches(spec)
            .Select(m => m.Groups[1].Value)
            .ToHashSet(StringComparer.Ordinal);

    [GeneratedRegex(@"`([a-z]+(?:-[a-z]+)*)`", RegexOptions.CultureInvariant)]
    private static partial Regex Backticked();

    [GeneratedRegex(@"\*\*(OT-CAT-[0-9]{3})[ .(]", RegexOptions.CultureInvariant)]
    private static partial Regex RuleDefinition();

    private static void CheckRefusals(
        CatalogChecker checker,
        CatalogFiles files,
        List<string> problems
    )
    {
        var codes = SpecCodes(files.SpecText);
        var rules = SpecRules(files.SpecText);
        var coveredCodes = new HashSet<string>(StringComparer.Ordinal);
        var coveredRules = new HashSet<string>(StringComparer.Ordinal);
        var ids = new HashSet<string>(StringComparer.Ordinal);
        using var document = JsonDocument.Parse(files.RefusalsText);
        if (
            !CompiledSchema
                .FromText(files.RefusalsSchemaText)
                .IsValid(files.RefusalsText, DocumentGate.DEFAULT_MAX_DEPTH)
        )
        {
            problems.Add($"{REFUSALS}: does not match refusals.schema.json");
            return;
        }

        foreach (var refusal in document.RootElement.GetProperty("cases"u8).EnumerateArray())
        {
            var id = refusal.GetProperty("id"u8).GetString()!;
            if (!ids.Add(id))
            {
                problems.Add($"{REFUSALS}: the case id '{id}' appears twice");
            }

            foreach (
                var rule in refusal
                    .GetProperty("rules"u8)
                    .EnumerateArray()
                    .Select(r => r.GetString()!)
            )
            {
                coveredRules.Add(rule);
                if (!rules.Contains(rule))
                {
                    problems.Add(
                        $"{REFUSALS}: {id} cites {rule}, which catalog.md does not define"
                    );
                }
            }

            var expected = refusal
                .GetProperty("expect"u8)
                .EnumerateArray()
                .Select(e =>
                    (
                        Code: e.GetProperty("code"u8).GetString()!,
                        Path: e.GetProperty("path"u8).GetString()!,
                        Message: e.TryGetProperty("message"u8, out var m) ? m.GetString() : null
                    )
                )
                .ToList();
            var actual = checker.Check(
                refusal.TryGetProperty("catalog"u8, out var catalog)
                    ? catalog.GetRawText()
                    : refusal.GetProperty("catalogText"u8).GetString()!
            );
            foreach (var (code, _, _) in expected)
            {
                coveredCodes.Add(code);
                if (!codes.Contains(code))
                {
                    problems.Add(
                        $"{REFUSALS}: {id} expects the code '{code}', which catalog.md section 12 does not list"
                    );
                }
            }

            problems.AddRange(Compare(id, expected, actual));
        }

        foreach (
            var code in codes.Where(c => !coveredCodes.Contains(c)).Order(StringComparer.Ordinal)
        )
        {
            problems.Add($"{REFUSALS}: no case expects the code '{code}'");
        }

        foreach (
            var rule in rules
                .Where(r => !coveredRules.Contains(r) && !RulesOfTwoCatalogs.Contains(r))
                .Order(StringComparer.Ordinal)
        )
        {
            problems.Add($"{REFUSALS}: no case covers {rule}");
        }
    }

    private static IEnumerable<string> Compare(
        string id,
        List<(string Code, string Path, string? Message)> expected,
        IReadOnlyList<Finding> actual
    )
    {
        var remaining = actual.ToList();
        foreach (var (code, path, message) in expected)
        {
            var match = remaining.FindIndex(f =>
                f.Code == code && f.Path == path && (message is null || f.Message == message)
            );
            if (match < 0)
            {
                var near = remaining
                    .Where(f => f.Code == code && f.Path == path)
                    .Select(f => f.Message)
                    .FirstOrDefault();
                yield return near is null
                    ? $"{REFUSALS}: {id} expects {code} at '{path}' and the tool does not report it"
                    : $"{REFUSALS}: {id} expects the message '{message}' at '{path}' and the tool says '{near}'";
                continue;
            }

            remaining.RemoveAt(match);
        }

        foreach (var extra in remaining)
        {
            yield return $"{REFUSALS}: {id} is also refused with {extra}, which it does not expect";
        }
    }

    /// <summary>
    /// The generator diagnostics are the same faults as the catalog codes: each case becomes a catalog (its types
    /// made whole with the positions and tags the case leaves out) and must report the code, or no fault when accepted.
    /// </summary>
    private static void CheckDiagnostics(
        CatalogChecker checker,
        string diagnosticsText,
        List<string> problems
    )
    {
        using var document = JsonDocument.Parse(diagnosticsText);
        foreach (var diagnostic in document.RootElement.GetProperty("cases"u8).EnumerateArray())
        {
            var id = diagnostic.GetProperty("id"u8).GetString()!;
            var catalog = DiagnosticsAdapter.ToCatalog(diagnostic);
            var findings = checker.Check(catalog);
            if (diagnostic.GetProperty("expect"u8).GetString() == "accept")
            {
                problems.AddRange(
                    findings.Select(f =>
                        $"generator-diagnostics.json: {id} is accepted by the generator but the catalog check says {f}"
                    )
                );
                continue;
            }

            var code = diagnostic.GetProperty("diagnostic"u8).GetString()!;
            if (!findings.Any(f => f.Code == code))
            {
                problems.Add(
                    $"generator-diagnostics.json: {id} expects the diagnostic '{code}' and the catalog check reports [{string.Join("; ", findings.Select(f => f.Code))}]"
                );
            }
        }
    }
}
