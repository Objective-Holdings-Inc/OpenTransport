# OpenTransport.Validation

Validates an OpenTransport catalog (format 1.0 or 1.1), an OpenAPI 3.2 document, or the merged output of
several of either. The core API has no file-system or process dependency: pass a string, UTF-8
bytes or a stream, and receive a deterministic list of findings with JSON pointers and OT-CAT /
OT-OAS ids.

```csharp
var result = new SpecValidator().Validate(json);
if (!result.IsValid)
{
    foreach (var finding in result.Findings)
    {
        Console.WriteLine(finding); // /types/0: invalid-position: ...
    }
}
```

`tools/CatalogCheck` is a thin console over this library. Tests of a generated document can use
`OpenTransport.Validation.Testing` (`SpecAssert.IsValid` and the `OpenTransportValidateSpec`
MSBuild target).

The catalog JSON Schema is packed as a resource. The OpenAPI 3.2 schema is the official document
at `https://spec.openapis.org/oas/3.2/schema/2025-09-17`, vendored with provenance in
`Schemas/PROVENANCE.md`.
