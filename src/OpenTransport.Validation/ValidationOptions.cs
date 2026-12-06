using System;

namespace OpenTransport.Validation;

/// <summary>
/// Limits and switches of <see cref="SpecValidator"/> and <see cref="CatalogChecker"/>. Defaults are the
/// numbers of <c>spec/catalog.md</c> (depth 256, nesting 64, work 100,000, instantiations 512, nodes 1,024,
/// description 4,096, title 256). A size of 0 means no extra byte limit.
/// </summary>
public sealed class ValidationOptions
{
    /// <summary>The spec defaults.</summary>
    public static ValidationOptions Default { get; } = new();

    /// <summary>
    /// Refuse a document larger than this many UTF-8 bytes. 0 (the default) applies no extra size limit: the
    /// catalog specification does not name one.
    /// </summary>
    public int MaxDocumentBytes { get; init; }

    /// <summary>
    /// JSON parser maximum depth. Spec default 256. A value above 1,024 is lowered to 1,024, because the checks walk
    /// the document recursively and a deeper limit would let a document overflow the stack.
    /// </summary>
    public int MaxJsonDepth
    {
        get;
        init => field = Math.Min(value, DocumentGate.MAX_SUPPORTED_DEPTH);
    } = 256;

    /// <summary>Type-expression nesting (OT-CAT-053, OT-WIRE-600). Spec default 64.</summary>
    public int MaxNesting { get; init; } = 64;

    /// <summary>Finite-value work budget of one catalog (OT-CAT-022). Spec default 100,000.</summary>
    public int MaxWork { get; init; } = 100_000;

    /// <summary>Most distinct closed uses one site may lead to. Spec default 512.</summary>
    public int MaxInstantiations { get; init; } = 512;

    /// <summary>Most nodes of one closed expression. Spec default 1,024.</summary>
    public int MaxNodes { get; init; } = 1024;

    /// <summary>Most UTF-16 code units of a description or obsolete message (OT-CAT-011). Spec default 4,096.</summary>
    public int MaxDescriptionLength { get; init; } = 4096;

    /// <summary>Most UTF-16 code units of a title, summary or <c>$schema</c> URI (OT-CAT-011). Spec default 256.</summary>
    public int MaxTitleLength { get; init; } = 256;

    /// <summary>Client-default reachability walk step budget (OT-CAT-111). Spec default 8,192.</summary>
    public int MaxReachabilitySteps { get; init; } = 8192;

    /// <summary>Client-default reachability walk depth (OT-CAT-111). Spec default 64.</summary>
    public int MaxReachabilityDepth { get; init; } = 64;

    /// <summary>When true, each finding carries the 1-based line and column of its JSON pointer.</summary>
    public bool IncludeLineColumn { get; init; } = true;

    /// <summary>
    /// Force a kind. <see cref="DocumentKind.Unknown"/> (the default) auto-detects a catalog vs OpenAPI 3.2.
    /// </summary>
    public DocumentKind Kind { get; init; }
}
