// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace SlotsCheck;

/// <summary>
/// Checks that every <c>Guard:</c> entry of DESIGN-LOCK.md names something that exists, so a guard cannot be a dead
/// reference. A code span of a guard line is a reference when it holds a path (it has a <c>/</c>) or a
/// <c>path::name</c> pair; wildcards and plain words are prose. The path must exist inside the repository. The name
/// must occur as a whole token in the file, or in a <c>.cs</c> file under the directory. While the design lock says
/// <c>built: false</c> a path that does not exist yet is planned and is not a finding; a name that is missing from
/// a file that does exist always is.
/// </summary>
internal static partial class GuardPaths
{
    private const string DESIGN_LOCK = "DESIGN-LOCK.md";

    /// <summary>Returns one "file:line: message" per dead reference; empty when every guard resolves.</summary>
    public static IReadOnlyList<string> Check(string root)
    {
        ArgumentNullException.ThrowIfNull(root);
        var text = File.ReadAllText(Path.Combine(root, DESIGN_LOCK));
        var planned = IsPlanned(text);
        var findings = new List<string>();
        var lines = text.Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            if (!lines[i].StartsWith("- Guard:", StringComparison.Ordinal))
            {
                continue;
            }

            var where = $"{DESIGN_LOCK}:{(i + 1).ToString(CultureInfo.InvariantCulture)}";
            foreach (Match span in CodeSpan().Matches(lines[i]))
            {
                var reference = span.Groups[1].Value;
                if (IsReference(reference))
                {
                    CheckReference(root, reference, planned, where, findings);
                }
            }
        }

        return findings;
    }

    private static void CheckReference(
        string root,
        string reference,
        bool planned,
        string where,
        List<string> findings
    )
    {
        var separator = reference.IndexOf("::", StringComparison.Ordinal);
        var path = separator < 0 ? reference : reference[..separator];
        var name = separator < 0 ? null : reference[(separator + 2)..];
        var full = Path.GetFullPath(Path.Combine(root, path));
        if (
            !full.StartsWith(
                Path.TrimEndingDirectorySeparator(Path.GetFullPath(root))
                    + Path.DirectorySeparatorChar,
                StringComparison.Ordinal
            )
        )
        {
            findings.Add($"{where}: guard '{reference}' names a path outside the repository");
            return;
        }

        var isFile = File.Exists(full);
        if (!isFile && !Directory.Exists(full))
        {
            if (!planned)
            {
                findings.Add($"{where}: guard '{reference}': '{path}' does not exist");
            }

            return;
        }

        if (name is not null && !Sources(full, isFile).Any(source => HoldsToken(source, name)))
        {
            findings.Add($"{where}: guard '{reference}': '{name}' does not occur in '{path}'");
        }
    }

    private static IEnumerable<string> Sources(string full, bool isFile) =>
        isFile
            ? [File.ReadAllText(full)]
            : Directory
                .EnumerateFiles(full, "*.cs", SearchOption.AllDirectories)
                .Where(f => !IsBuildOutput(f))
                .Select(File.ReadAllText);

    private static bool IsBuildOutput(string path) =>
        path.Contains(
            Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar,
            StringComparison.Ordinal
        )
        || path.Contains(
            Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar,
            StringComparison.Ordinal
        );

    private static bool HoldsToken(string source, string name) =>
        Regex.IsMatch(
            source,
            $"(?<![A-Za-z0-9_-]){Regex.Escape(name)}(?![A-Za-z0-9_-])",
            RegexOptions.None,
            TimeSpan.FromSeconds(5)
        );

    private static bool IsReference(string span) =>
        !span.Contains('*', StringComparison.Ordinal)
        && !span.Any(char.IsWhiteSpace)
        && (
            span.Contains('/', StringComparison.Ordinal)
            || span.Contains("::", StringComparison.Ordinal)
        );

    /// <summary>True when the front matter says <c>built: false</c>: no guard exists yet, so a missing path is planned.</summary>
    private static bool IsPlanned(string text)
    {
        var lines = text.Split('\n');
        if (lines.Length == 0 || lines[0].TrimEnd() != "---")
        {
            return false;
        }

        foreach (var line in lines.Skip(1))
        {
            if (line.TrimEnd() == "---")
            {
                return false;
            }

            if (line.StartsWith("built:", StringComparison.Ordinal))
            {
                return line["built:".Length..].Trim() == "false";
            }
        }

        return false;
    }

    [GeneratedRegex("`([^`]+)`", RegexOptions.None, matchTimeoutMilliseconds: 5000)]
    private static partial Regex CodeSpan();
}
