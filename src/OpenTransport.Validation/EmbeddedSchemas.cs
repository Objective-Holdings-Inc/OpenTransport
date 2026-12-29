// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.IO;
using System.Reflection;

namespace OpenTransport.Validation;

/// <summary>The JSON Schema texts packed in this assembly.</summary>
internal static class EmbeddedSchemas
{
    internal const string CATALOG_NAME = "OpenTransport.Validation.Schemas.catalog.schema.json";
    internal const string OPEN_API32_NAME = "OpenTransport.Validation.Schemas.openapi-3.2.schema.json";

    /// <summary>The OpenTransport catalog 1.x schema (<c>spec/catalog.schema.json</c>).</summary>
    internal static string Catalog => Load(CATALOG_NAME);

    /// <summary>The official OpenAPI 3.2 schema (2025-09-17), vendored with provenance.</summary>
    internal static string OpenApi32 => Load(OPEN_API32_NAME);

    /// <summary>The text of a file packed in this assembly under its logical name.</summary>
    internal static string Load(string name)
    {
        var assembly = typeof(EmbeddedSchemas).GetTypeInfo().Assembly;
        using var stream =
            assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException("missing embedded file " + name);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
