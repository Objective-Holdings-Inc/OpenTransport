// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CatalogCheck;
using OpenTransport.Validation;

// Checks the catalog format of spec/catalog.md.
//   dotnet run --project tools/CatalogCheck [-- <repo root>]
//       the repository check: the schema, every fixture, every refusal case, the generator diagnostics and
//       the fixture of the object vectors. Exit 0 clean, 1 findings, 2 usage.
//   dotnet run --project tools/CatalogCheck -- file <catalog.json> [--schema <path>] [--summary]
//       the findings of one catalog. --schema is optional: the packed schema is used when it is omitted;
//       a schema that does not compile, or that recurses without consuming the document, exits 1 with its message.
//       A document the schema accepts and the packed schema refuses is reported with the findings of the packed schema.
if (args.Length > 0 && args[0] == "file")
{
    return CheckFile(args);
}

var root = args.Length > 0 ? args[0] : CatalogFiles.FindRoot(Directory.GetCurrentDirectory());
if (root is null || !File.Exists(Path.Combine(root, "spec", "catalog.md")))
{
    Console.Error.WriteLine(
        "usage: CatalogCheck [<repo root>] | file <catalog.json> [--schema <path>] [--summary]"
    );
    return 2;
}

var problems = RepositoryCheck.Run(CatalogFiles.Load(root));
foreach (var problem in problems)
{
    Console.WriteLine(problem);
}

Console.WriteLine(
    problems.Count == 0 ? "catalog-check: ok" : $"catalog-check: {problems.Count} finding(s)"
);
return problems.Count == 0 ? 0 : 1;

static int CheckFile(string[] args)
{
    var path = args.Length > 1 ? args[1] : null;
    var schemaIndex = Array.IndexOf(args, "--schema");
    var schemaPath =
        schemaIndex >= 0 && schemaIndex + 1 < args.Length ? args[schemaIndex + 1] : null;
    if (path is null || !File.Exists(path))
    {
        Console.Error.WriteLine(
            "usage: CatalogCheck file <catalog.json> [--schema <path>] [--summary]"
        );
        return 2;
    }

    if (schemaPath is not null && !File.Exists(schemaPath))
    {
        Console.Error.WriteLine("schema file was not found: " + schemaPath);
        return 2;
    }

    CatalogChecker checker;
    try
    {
        checker = schemaPath is null
            ? new CatalogChecker()
            : new CatalogChecker(File.ReadAllText(schemaPath));
    }
    catch (ArgumentException e)
    {
        Console.Error.WriteLine(e.Message);
        return 1;
    }
    IReadOnlyList<Finding> findings;
    try
    {
        findings = checker.Check(File.ReadAllBytes(path));
    }
    catch (SchemaEvaluationException e)
    {
        // a schema that compiles and then recurses without consuming the document: refused like one that does not compile
        Console.Error.WriteLine(e.Message);
        return 1;
    }

    if (args.Contains("--summary"))
    {
        foreach (
            var group in findings
                .GroupBy(f => f.Code)
                .OrderByDescending(g => g.Count())
                .ThenBy(g => g.Key, StringComparer.Ordinal)
        )
        {
            Console.WriteLine($"{group.Count(), 8}  {group.Key}");
        }
    }
    else
    {
        foreach (var finding in findings)
        {
            Console.WriteLine(finding);
        }
    }

    Console.WriteLine(
        findings.Count == 0 ? "catalog-check: ok" : $"catalog-check: {findings.Count} finding(s)"
    );
    return findings.Count == 0 ? 0 : 1;
}
