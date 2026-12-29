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
    /// JSON parser maximum depth. Spec default 256. A value above 1,024 is lowered to 1,024, because the schema
    /// engine recurses and holds a document of that depth on a stack of 512 KiB.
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

    /// <summary>
    /// Most findings a validation lists, and (with them) at most twice the length of the document plus 64 Ki characters of
    /// JSON pointer in all, because a pointer is as long as the member names on its way and a document may make those
    /// as long as itself. The checks run in a fixed order (a catalog: the numbers, the texts, the schema, the rules; an OpenAPI
    /// document: the schema, the operation ids, the component names, the path parameters, the references, the media types;
    /// a merged document adds its own rules) and, once one finding does not fit, none does: the findings listed are the first ones
    /// of that order, and one more finding at the document says the rest are not listed. The findings of the schema engine and
    /// of the catalog rules are made before they are counted. 0 lists them all. Default 1,000.
    /// </summary>
    public int MaxFindings { get; init; } = 1000;

    /// <summary>When true, each finding carries the 1-based line and column of its JSON pointer.</summary>
    public bool IncludeLineColumn { get; init; } = true;

    /// <summary>
    /// Force a kind. <see cref="DocumentKind.Unknown"/> (the default) auto-detects a catalog vs OpenAPI 3.2.
    /// </summary>
    public DocumentKind Kind { get; init; }
}
