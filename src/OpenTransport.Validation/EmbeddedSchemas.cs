using System;
using System.IO;
using System.Reflection;

namespace OpenTransport.Validation;

/// <summary>The JSON Schema texts packed in this assembly.</summary>
internal static class EmbeddedSchemas
{
    internal const string CatalogName = "OpenTransport.Validation.Schemas.catalog.schema.json";
    internal const string OpenApi32Name =
        "OpenTransport.Validation.Schemas.openapi-3.2.schema.json";

    /// <summary>The OpenTransport catalog 1.x schema (<c>spec/catalog.schema.json</c>).</summary>
    internal static string Catalog => Load(CatalogName);

    /// <summary>The official OpenAPI 3.2 schema (2025-09-17), vendored with provenance.</summary>
    internal static string OpenApi32 => Load(OpenApi32Name);

    private static string Load(string name)
    {
        var assembly = typeof(EmbeddedSchemas).GetTypeInfo().Assembly;
        using var stream =
            assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException("missing embedded schema " + name);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
