// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Collections.Generic;
using System.Linq;

namespace OpenTransport.Validation;

/// <summary>The classified kind of a document and the findings against it, in a deterministic order.</summary>
public sealed class ValidationResult
{
    /// <summary>Creates a result.</summary>
    public ValidationResult(DocumentKind kind, IReadOnlyList<Finding> findings)
    {
        Kind = kind;
        Findings = findings;
    }

    /// <summary>The kind that was detected or forced.</summary>
    public DocumentKind Kind { get; }

    /// <summary>The faults, empty when the document conforms. Ordered by path, then code, then message.</summary>
    public IReadOnlyList<Finding> Findings { get; }

    /// <summary>True when no finding is an error. A <see cref="FindingSeverity.Warning"/> does not fail the document.</summary>
    public bool IsValid => !Findings.Any(static f => f.Severity == FindingSeverity.Error);
}
