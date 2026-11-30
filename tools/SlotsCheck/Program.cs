using System;
using System.IO;
using SlotsCheck;

// Validates spec/slots.json, the vector files and the manifest against their schemas and checks
// their internal consistency (see SlotChecks). Exit 0 clean, 1 findings, 2 usage.
//   dotnet run --project tools/SlotsCheck [-- <repo root>]
var root = args.Length > 0 ? args[0] : SpecSet.FindRoot(Directory.GetCurrentDirectory());
if (root is null || !File.Exists(Path.Combine(root, "spec", "slots.json")))
{
    Console.Error.WriteLine("usage: SlotsCheck [<repo root>] (no spec/slots.json found)");
    return 2;
}

var findings = SlotChecks.Run(SpecSet.Load(root));
foreach (var finding in findings)
{
    Console.WriteLine(finding);
}

Console.WriteLine(
    findings.Count == 0 ? "slots-check: ok" : $"slots-check: {findings.Count} finding(s)"
);
return findings.Count == 0 ? 0 : 1;
