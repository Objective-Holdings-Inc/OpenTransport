// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using OpenTransport.Validation;

namespace OpenTransport.Validation.Testing;

/// <summary>
/// Thrown by <see cref="SpecAssert.IsValid(string, ValidationOptions)"/> when the document has findings.
/// The message is a multi-line listing of every finding.
/// </summary>
public sealed class SpecValidationException : Exception
{
    /// <summary>Creates an empty exception. Prefer the document-and-findings constructor.</summary>
    public SpecValidationException()
        : this("document", []) { }

    /// <summary>Creates an exception with a message and no findings.</summary>
    public SpecValidationException(string message)
        : base(message)
    {
        Document = "document";
        Findings = [];
    }

    /// <summary>Creates an exception with a message and an inner exception.</summary>
    public SpecValidationException(string message, Exception innerException)
        : base(message, innerException)
    {
        Document = "document";
        Findings = [];
    }

    /// <summary>Creates the exception.</summary>
    public SpecValidationException(string document, IReadOnlyList<Finding> findings)
        : base(Format(document, findings))
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(findings);
        Document = document;
        Findings = findings;
    }

    /// <summary>The path or label of the document.</summary>
    public string Document { get; }

    /// <summary>The findings that failed the assertion.</summary>
    public IReadOnlyList<Finding> Findings { get; }

    /// <summary>A multi-line listing of path, code, message and optional line:column.</summary>
    public static string Format(string document, IReadOnlyList<Finding> findings)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(findings);
        var text = new StringBuilder();
        text.Append(document)
            .Append(" is not a valid OpenTransport document (")
            .Append(findings.Count.ToString(CultureInfo.InvariantCulture))
            .Append(" finding(s)):");
        foreach (var finding in findings)
        {
            text.AppendLine().Append("  ").Append(finding);
            if (finding.Line is { } line)
            {
                text.Append(" @")
                    .Append(line.ToString(CultureInfo.InvariantCulture))
                    .Append(':')
                    .Append((finding.Column ?? 0).ToString(CultureInfo.InvariantCulture));
            }
        }

        return text.ToString();
    }
}
