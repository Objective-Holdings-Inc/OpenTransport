using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace VectorGen;

/// <summary>Builds every vector file, runs the cross-checks and renders the files.</summary>
internal static class Generator
{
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
        findings.AddRange(
            files
                .Values.SelectMany(l => l)
                .GroupBy(c => c.Id, StringComparer.Ordinal)
                .Where(g => g.Count() > 1)
                .Select(g => $"case id {g.Key} is used {g.Count()} times")
        );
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
        texts["vectors/generator-diagnostics.json"] = DiagnosticCases.Render();
        return new Output(texts, findings, files, judged);
    }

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
