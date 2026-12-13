// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.IO;
using System.Linq;
using SlotsCheck;

// Validates spec/slots.json, the vector files and the manifest against their schemas and checks
// their internal consistency (see SlotChecks). Exit 0 clean, 1 findings, 2 usage.
//   dotnet run --project tools/SlotsCheck [-- <repo root>]
//       the slot table, the vector files and the manifest, then every Guard entry of DESIGN-LOCK.md (GuardPaths).
//   dotnet run --project tools/SlotsCheck -- guards [<repo root>]
//       only the guard entries: each resolves to an existing file or test.
var guards = args.Length > 0 && args[0] == "guards";
var rootArgument = args.Skip(guards ? 1 : 0).FirstOrDefault();
var root = rootArgument ?? SpecSet.FindRoot(Directory.GetCurrentDirectory());
if (root is null || !File.Exists(Path.Combine(root, "spec", "slots.json")))
{
    Console.Error.WriteLine("usage: SlotsCheck [<repo root>] (no spec/slots.json found)");
    return 2;
}

var findings = guards
    ? GuardPaths.Check(root)
    : [.. SlotChecks.Run(SpecSet.Load(root)), .. GuardPaths.Check(root)];
foreach (var finding in findings)
{
    Console.WriteLine(finding);
}

Console.WriteLine(
    findings.Count == 0 ? "slots-check: ok" : $"slots-check: {findings.Count} finding(s)"
);
return findings.Count == 0 ? 0 : 1;
