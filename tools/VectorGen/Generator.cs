// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;

namespace VectorGen;

/// <summary>Builds every vector file, runs the cross-checks and renders the files.</summary>
internal static class Generator
{
    private const string COUNTS_START = "<!-- vector-counts:start -->";
    private const string COUNTS_END = "<!-- vector-counts:end -->";
    private const string FIXTURE_HOLDS =
        "the fixture catalog the objects vectors use (types, orders, positions, enums, union cases)";

    public static readonly string[] FileNames =
    [
        "ieee.json",
        "decimal.json",
        "json-numbers.json",
        "decimal-arith.json",
        "objects.json",
        "wire.json",
    ];

    internal sealed record Output(
        IReadOnlyDictionary<string, string> Texts,
        IReadOnlyList<string> Findings,
        IReadOnlyDictionary<string, List<Case>> Cases,
        int BclJudged
    );

    /// <summary>Builds the cases and renders every file; the external oracles run when <paramref name="root"/> is given.</summary>
    public static Output Generate(string? root)
    {
        var findings = new List<string>();
        var builder = new Builder(new Codec(Fixture.Catalog));
        var files = new Dictionary<string, List<Case>>(StringComparer.Ordinal)
        {
            ["ieee.json"] = IeeeCases.Build(builder),
            ["decimal.json"] = DecimalCases.Build(builder),
            ["json-numbers.json"] = JsonNumberCases.Build(builder),
            ["decimal-arith.json"] = ArithCases.Build(),
            ["objects.json"] = ObjectsCases.Build(builder),
            ["wire.json"] = WireCases.Build(builder),
        };

        findings.AddRange(DiagnosticCases.Verify());
        var session = SessionCases.Build();
        findings.AddRange(SessionCases.Verify(session));
        findings.AddRange(
            files
                .Values.SelectMany(l => l)
                .GroupBy(c => c.Id, StringComparer.Ordinal)
                .Where(g => g.Count() > 1)
                .Select(g => $"case id {g.Key} is used {g.Count()} times")
        );
        if (root is not null)
        {
            findings.AddRange(PlanFindings(root, files));
            findings.AddRange(SessionPlanFindings(root, session.Count));
        }

        if (findings.Count > 0)
        {
            return new Output(new Dictionary<string, string>(), findings, files, 0);
        }

        var judged = 0;
        foreach (var c in files.Values.SelectMany(l => l))
        {
            var message = DotnetOracle.Check(c, out var didJudge);
            judged += didJudge ? 1 : 0;
            if (message is not null)
            {
                findings.Add($"dotnet disagrees on {c.Id}: {message}");
            }
        }

        if (root is not null)
        {
            findings.AddRange(Oracles.Run(root, files));
        }

        var texts = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (name, cases) in files)
        {
            texts["vectors/" + name] = CaseJson.WriteFile(name, "complete", cases);
        }

        texts["vectors/fixture.opentransport.json"] = Fixture.ToJson();
        texts["conformance/catalog/objects.catalog.json"] = Fixture.ToCatalogJson(
            Fixture.ClosedUsesOf(files["objects.json"])
        );
        texts["vectors/generator-diagnostics.json"] = DiagnosticCases.Render();
        texts["vectors/session.json"] = SessionCases.Render(session);
        if (root is not null)
        {
            var readme = ReadmeWithCounts(
                root,
                files,
                texts["vectors/generator-diagnostics.json"],
                session.Count
            );
            if (readme is null)
            {
                findings.Add("vectors/README.md: the vector-counts markers are missing");
            }
            else
            {
                texts["vectors/README.md"] = readme;
            }
        }

        return new Output(texts, findings, files, judged);
    }

    /// <summary>The planned counts of manifest.json must equal the cases built for each file and kind.</summary>
    private static List<string> PlanFindings(string root, Dictionary<string, List<Case>> files)
    {
        var findings = new List<string>();
        foreach (var file in ReadManifest(root)["files"]!.AsArray().Select(f => f!.AsObject()))
        {
            var name = (string)file["file"]!;
            if (!files.TryGetValue(name, out var cases))
            {
                findings.Add(
                    $"vectors/manifest.json lists {name}, which the generator does not build"
                );
                continue;
            }

            var planned = file["planned"]!.AsArray().Select(p => p!.AsObject()).ToList();
            foreach (var plan in planned)
            {
                var kind = (string)plan["kind"]!;
                var of = cases.Where(c => c.Kind == kind).ToList();
                var built = (
                    of.Count(c => c.Expect == "golden"),
                    of.Count(c => c.Expect == "refuse"),
                    of.Count(c => c.Expect is "write-refuse" or "write-fold")
                );
                var expected = ((int)plan["golden"]!, (int)plan["refuse"]!, (int)plan["write"]!);
                if (built != expected)
                {
                    findings.Add($"{name} {kind}: planned {expected}, built {built}");
                }
            }

            var total = planned.Sum(p => (int)p["golden"]! + (int)p["refuse"]! + (int)p["write"]!);
            if (cases.Count != total)
            {
                findings.Add($"{name}: planned {total} cases, built {cases.Count}");
            }
        }

        return findings;
    }

    /// <summary>The planned count of the session vectors in manifest.json must equal the cases built.</summary>
    private static List<string> SessionPlanFindings(string root, int built)
    {
        var plan = ReadManifest(root)["session"]
            ?.AsArray()
            .Select(s => s!.AsObject())
            .SingleOrDefault();
        if (plan is null)
        {
            return ["vectors/manifest.json has no session entry"];
        }

        var planned = (int)plan["cases"]!;
        return planned == built ? [] : [$"session.json: planned {planned} cases, built {built}"];
    }

    /// <summary>The README with the table between the count markers rebuilt from the manifest and the built cases; null when a marker is missing.</summary>
    private static string? ReadmeWithCounts(
        string root,
        Dictionary<string, List<Case>> files,
        string diagnosticsText,
        int sessionCount
    )
    {
        var text = File.ReadAllText(Path.Combine(root, "vectors", "README.md"));
        var start = text.IndexOf(COUNTS_START, StringComparison.Ordinal);
        var end = text.IndexOf(COUNTS_END, StringComparison.Ordinal);
        if (start < 0 || end < start)
        {
            return null;
        }

        var manifest = ReadManifest(root);
        var lines = new List<string> { "| File | Holds | Cases |", "| --- | --- | ---: |" };
        foreach (var file in manifest["files"]!.AsArray().Select(f => f!.AsObject()))
        {
            var name = (string)file["file"]!;
            lines.Add($"| `{name}` | {(string)file["holds"]!} | {files[name].Count} |");
        }

        lines.Add($"| `fixture.opentransport.json` | {FIXTURE_HOLDS} | n/a |");
        var diagnostics = manifest["diagnostics"]!.AsArray().Select(d => d!.AsObject()).Single();
        var count = JsonNode.Parse(diagnosticsText)!["cases"]!.AsArray().Count;
        lines.Add(
            $"| `{(string)diagnostics["file"]!}` | {(string)diagnostics["holds"]!} | {count} |"
        );
        var session = manifest["session"]!.AsArray().Select(s => s!.AsObject()).Single();
        lines.Add(
            $"| `{(string)session["file"]!}` | {(string)session["holds"]!} | {sessionCount} |"
        );
        return text[..(start + COUNTS_START.Length)]
            + "\n"
            + string.Join('\n', lines)
            + "\n"
            + text[end..];
    }

    private static JsonObject ReadManifest(string root) =>
        JsonNode
            .Parse(File.ReadAllText(Path.Combine(root, "vectors", "manifest.json")))!
            .AsObject();

    public static string? FindRoot(string start)
    {
        for (var dir = new DirectoryInfo(start); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "spec", "slots.json")))
            {
                return dir.FullName;
            }
        }

        return null;
    }
}
