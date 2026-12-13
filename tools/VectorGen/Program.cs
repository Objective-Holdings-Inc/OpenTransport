// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.IO;
using System.Linq;
using VectorGen;

// vectorgen generate [<repo root>]   build every vector file, run the cross-checks, write the files
// vectorgen check [<repo root>]      the same, then compare with the files on disk: exit 1 on any difference
// Exit codes: 0 clean, 1 drift or a cross-check finding, 2 usage.
if (args.Length is 0 or > 2 || args[0] is not ("generate" or "check"))
{
    Console.Error.WriteLine("usage: vectorgen generate|check [<repo root>]");
    return 2;
}

var root = args.Length > 1 ? args[1] : Generator.FindRoot(Directory.GetCurrentDirectory());
if (root is null || !File.Exists(Path.Combine(root, "spec", "slots.json")))
{
    Console.Error.WriteLine("no spec/slots.json found; pass the repository root");
    return 2;
}

var output = Generator.Generate(root);
foreach (var finding in output.Findings)
{
    Console.WriteLine("finding: " + finding);
}

if (output.Findings.Count > 0)
{
    Console.WriteLine($"vectorgen: {output.Findings.Count} finding(s); nothing written");
    return 1;
}

var drift = 0;
foreach (var (relative, text) in output.Texts.OrderBy(t => t.Key, StringComparer.Ordinal))
{
    var path = Path.Combine(root, relative);
    if (args[0] == "generate")
    {
        File.WriteAllText(path, text);
    }
    else if (!File.Exists(path) || File.ReadAllText(path) != text)
    {
        Console.WriteLine("drift: " + relative);
        drift++;
    }
}

foreach (var (name, cases) in output.Cases.OrderBy(c => c.Key, StringComparer.Ordinal))
{
    var matrix = cases
        .GroupBy(c => c.CheckedAgainst.Count)
        .OrderBy(g => g.Key)
        .Select(g => $"{g.Key} oracle(s): {g.Count()}");
    Console.WriteLine($"{name}: {cases.Count} cases; {string.Join(", ", matrix)}");
}

Console.WriteLine(
    args[0] == "generate" ? "vectorgen: written"
    : drift == 0 ? "vectorgen: no drift"
    : $"vectorgen: {drift} file(s) drifted"
);
return drift == 0 ? 0 : 1;
