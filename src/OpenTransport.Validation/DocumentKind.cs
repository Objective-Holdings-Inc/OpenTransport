// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
namespace OpenTransport.Validation;

/// <summary>The kind of JSON document the validator reads.</summary>
public enum DocumentKind
{
    /// <summary>Not yet classified, or the text is not a catalog and not OpenAPI 3.2.</summary>
    Unknown = 0,

    /// <summary>An OpenTransport catalog of format 1.x (<c>spec/catalog.md</c>).</summary>
    Catalog = 1,

    /// <summary>An OpenAPI 3.2 document.</summary>
    OpenApi32 = 2,

    /// <summary>The merged output of several catalogs or several OpenAPI documents.</summary>
    Merged = 3,
}
