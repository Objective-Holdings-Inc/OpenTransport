// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;

namespace OpenTransport.Validation;

/// <summary>
/// Limits and switches of <see cref="SpecValidator"/> and <see cref="CatalogChecker"/>. Defaults are the
/// numbers of <c>spec/catalog.md</c> (depth 256, description 4,096, title 256). A size of 0 means no extra byte limit.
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

    /// <summary>Most UTF-16 code units of a description or obsolete message (OT-CAT-011). Spec default 4,096.</summary>
    public int MaxDescriptionLength { get; init; } = 4096;

    /// <summary>Most UTF-16 code units of a title, summary or <c>$schema</c> URI (OT-CAT-011). Spec default 256.</summary>
    public int MaxTitleLength { get; init; } = 256;

    /// <summary>When true, each finding carries the 1-based line and column of its JSON pointer.</summary>
    public bool IncludeLineColumn { get; init; } = true;

    /// <summary>
    /// Force a kind. <see cref="DocumentKind.Unknown"/> (the default) auto-detects a catalog vs OpenAPI 3.2.
    /// </summary>
    public DocumentKind Kind { get; init; }
}
