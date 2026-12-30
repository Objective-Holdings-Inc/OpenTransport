// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Collections.Generic;
using System.IO;

namespace SlotsCheck;

/// <summary>The spec files the checks read, held as text so tests can change them in memory.</summary>
internal sealed record SpecSet(
    string SlotsJson,
    string SlotsSchema,
    string ProtocolMarkdown,
    string ManifestJson,
    string VectorsSchema,
    IReadOnlyDictionary<string, string> VectorFiles,
    string DiagnosticsJson,
    string DiagnosticsSchema
)
{
    /// <summary>Reads the spec files from a repository root.</summary>
    public static SpecSet Load(string root)
    {
        var vectorFiles = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var path in Directory.GetFiles(Path.Combine(root, "vectors"), "*.json"))
        {
            var name = Path.GetFileName(path);
            if (
                name
                is "manifest.json"
                    or "vectors.schema.json"
                    or "fixture.opentransport.json"
                    or "generator-diagnostics.json"
                    or "generator-diagnostics.schema.json"
                    or "session.json"
                    or "session.schema.json"
                    or "agui-wire-vectors.json"
            )
            {
                continue;
            }

            vectorFiles[name] = File.ReadAllText(path);
        }

        return new SpecSet(
            File.ReadAllText(Path.Combine(root, "spec", "slots.json")),
            File.ReadAllText(Path.Combine(root, "spec", "slots.schema.json")),
            File.ReadAllText(Path.Combine(root, "spec", "protocol.md")),
            File.ReadAllText(Path.Combine(root, "vectors", "manifest.json")),
            File.ReadAllText(Path.Combine(root, "vectors", "vectors.schema.json")),
            vectorFiles,
            File.ReadAllText(Path.Combine(root, "vectors", "generator-diagnostics.json")),
            File.ReadAllText(Path.Combine(root, "vectors", "generator-diagnostics.schema.json"))
        );
    }

    /// <summary>Finds the repository root: the nearest ancestor of <paramref name="start"/> holding spec/slots.json.</summary>
    public static string? FindRoot(string start)
    {
        for (var dir = new DirectoryInfo(start); dir != null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "spec", "slots.json")))
            {
                return dir.FullName;
            }
        }

        return null;
    }
}
