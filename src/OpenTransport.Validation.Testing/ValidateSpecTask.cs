// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;
using OpenTransport.Validation;

namespace OpenTransport.Validation.Testing;

/// <summary>
/// MSBuild task of the <c>OpenTransportValidateSpec</c> target: each item in
/// <see cref="Files"/> is validated; any finding fails the build.
/// </summary>
public sealed class ValidateSpecTask : Task
{
    /// <summary>The project directory. Paths must stay under it.</summary>
    [Required]
    public string ProjectDirectory { get; set; } = "";

    /// <summary>The documents to validate, relative to <see cref="ProjectDirectory"/> or under it.</summary>
    [SuppressMessage(
        "Performance",
        "CA1819:Properties should not return arrays",
        Justification = "MSBuild binds an item list to a task parameter of type ITaskItem[]."
    )]
    public ITaskItem[]? Files { get; set; }

    /// <summary>Validates every file and logs each finding as an error.</summary>
    public override bool Execute()
    {
        if (Files is null || Files.Length == 0)
        {
            return true;
        }

        var paths = Files.Select(static f =>
        {
            var full = f.GetMetadata("FullPath");
            return string.IsNullOrEmpty(full) ? f.ItemSpec : full;
        });
        foreach (var (path, finding) in SpecFileValidator.Check(ProjectDirectory, paths))
        {
            Log.LogError(
                subcategory: null,
                errorCode: finding.Code,
                helpKeyword: finding.RuleId,
                file: path,
                lineNumber: finding.Line ?? 0,
                columnNumber: finding.Column ?? 0,
                endLineNumber: 0,
                endColumnNumber: 0,
                message: "{0}: {1}",
                finding.Path,
                finding.Message
            );
        }

        return !Log.HasLoggedErrors;
    }
}
