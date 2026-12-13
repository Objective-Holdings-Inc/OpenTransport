// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Collections.Generic;
using System.IO;
using OpenTransport.Validation;

namespace OpenTransport.Validation.Testing;

/// <summary>
/// Shared path rules of the MSBuild target: relative paths (or rooted paths still under the project
/// directory), no <c>..</c> escape, missing files are findings.
/// </summary>
internal static class SpecFileValidator
{
    /// <summary>Validates each file. The first item of each pair is the path the caller supplied.</summary>
    public static IReadOnlyList<(string Path, Finding Finding)> Check(
        string projectDirectory,
        IEnumerable<string> files
    )
    {
        ArgumentNullException.ThrowIfNull(projectDirectory);
        ArgumentNullException.ThrowIfNull(files);
        var root = WithTrailingSeparator(Path.GetFullPath(projectDirectory));
        var results = new List<(string Path, Finding Finding)>();
        foreach (var item in files)
        {
            if (string.IsNullOrWhiteSpace(item))
            {
                continue;
            }

            var full = Path.IsPathRooted(item)
                ? Path.GetFullPath(item)
                : Path.GetFullPath(Path.Combine(projectDirectory, item));
            if (!IsUnder(root, full))
            {
                results.Add(
                    (
                        item,
                        new Finding(
                            "path",
                            string.Empty,
                            "spec path '" + item + "' is outside the project directory"
                        )
                    )
                );
                continue;
            }

            if (!File.Exists(full))
            {
                results.Add(
                    (
                        item,
                        new Finding("path", string.Empty, "spec file '" + item + "' was not found")
                    )
                );
                continue;
            }

            var result = new SpecValidator().Validate(File.ReadAllBytes(full));
            foreach (var finding in result.Findings)
            {
                results.Add((item, finding));
            }
        }

        return results;
    }

    private static string WithTrailingSeparator(string path) =>
        path.EndsWith(Path.DirectorySeparatorChar) || path.EndsWith(Path.AltDirectorySeparatorChar)
            ? path
            : path + Path.DirectorySeparatorChar;

    private static bool IsUnder(string rootWithSeparator, string full)
    {
        var candidate = Path.GetFullPath(full);
        return candidate.StartsWith(rootWithSeparator, StringComparison.Ordinal)
            || string.Equals(
                candidate.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                rootWithSeparator.TrimEnd(
                    Path.DirectorySeparatorChar,
                    Path.AltDirectorySeparatorChar
                ),
                StringComparison.Ordinal
            );
    }
}
