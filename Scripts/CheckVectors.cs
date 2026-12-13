#!/usr/bin/env dotnet
// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
// The local gate for the vector files while CI is paused: regenerates every vector file in memory with
// tools/VectorGen (running the Java, Node.js and C cross-checks) and compares the result with the committed
// files (the catalog form of the object-vector fixture included); then runs tools/SlotsCheck and tools/CatalogCheck.
// Exit 0 when nothing drifted and every tool is clean, 1 otherwise.
//   dotnet Scripts/CheckVectors.cs
using System;
using System.Diagnostics;
using System.IO;

var root = Directory.GetCurrentDirectory();
while (root is not null && !File.Exists(Path.Combine(root, "spec", "slots.json")))
{
    root = Path.GetDirectoryName(root);
}

if (root is null)
{
    Console.Error.WriteLine("run this from inside the repository (no spec/slots.json found)");
    return 2;
}

var failed = false;
foreach (var tool in new[] { "VectorGen", "SlotsCheck", "CatalogCheck" })
{
    var arguments =
        tool == "VectorGen"
            ? new[] { "run", "--project", Path.Combine("tools", tool), "--", "check", root }
            : new[] { "run", "--project", Path.Combine("tools", tool), "--", root };
    var info = new ProcessStartInfo("dotnet") { WorkingDirectory = root };
    foreach (var argument in arguments)
    {
        info.ArgumentList.Add(argument);
    }

    using var process = Process.Start(info)!;
    process.WaitForExit();
    Console.WriteLine($"{tool}: exit code {process.ExitCode}");
    failed |= process.ExitCode != 0;
}

Console.WriteLine($"check-vectors: failed={failed}");
return failed ? 1 : 0;
