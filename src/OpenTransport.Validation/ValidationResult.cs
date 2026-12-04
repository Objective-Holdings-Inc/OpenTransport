using System.Collections.Generic;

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

    /// <summary>True when there are no findings.</summary>
    public bool IsValid => Findings.Count == 0;
}
