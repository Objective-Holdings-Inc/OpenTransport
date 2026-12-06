# Validating generated documents

`OpenTransport.Validation` checks an OpenTransport catalog (format 1.0), an OpenAPI 3.2 document,
or the merged output of several of either. `OpenTransport.Validation.Testing` is the embeddable
gate: a test assertion and an MSBuild target. Both packages are WASM-safe on the validation side;
the Testing package is for test hosts and MSBuild (it is not AOT-trimmed).

The Blazor WebAssembly host in `tools/ValidatorWeb` uses the same library in a browser: pick a
file, paste JSON, or load a URL (when CORS allows). Publish it as static files:

```text
dotnet publish tools/ValidatorWeb -c Release
```

The page refuses a document larger than 16 MiB from the file input, a paste or a URL alike. A
`ValidationOptions.MaxDocumentBytes` above 0 also bounds `SpecValidator.Validate(Stream)`: it reads
at most one byte past the limit before refusing. The default of 0 applies no limit.

`ValidationResult.IsValid` is true when no finding has error severity. A finding of
`FindingSeverity.Warning` is advice and does not fail the document; no rule emits one yet.

## Merging and drift

`MergedDocumentRules` holds the rules that compare documents. Each returns findings and never
throws on a document that is not JSON or not an object: the finding has code `schema`, an empty
path, and names the document (`fragment 1`, `previous`, `current`).

| API                                                  | Rule                                                          |
| ---------------------------------------------------- | ------------------------------------------------------------- |
| `CheckCatalogMerge(IReadOnlyList<string>)`           | OT-CAT-090: the catalog fragments of one merge agree          |
| `CheckCatalogDrift(string previous, string current)` | OT-CAT-100: nothing is removed or changed within a major      |
| `CheckMergedOpenApi(string)`                         | OT-OAS-003, OT-OAS-020, OT-OAS-021 on one merged OpenAPI file |

`ValidationOptions.Kind = DocumentKind.Merged` validates one document. For an OpenAPI document it
runs the OpenAPI rules and `CheckMergedOpenApi`. For a catalog it runs the catalog rules: the
output of a catalog merge is a catalog, and OT-CAT-090 compares fragments, so it needs
`CheckCatalogMerge` with the fragments themselves.

## SpecAssert (any test framework)

There is no TUnit, xunit or NUnit dependency. The method throws
`SpecValidationException` with a multi-line listing of findings (JSON pointer, code, message,
line:column).

### TUnit

```csharp
using OpenTransport.Validation.Testing;
using TUnit.Core;

internal sealed class CatalogGate
{
    [Test]
    public void TheGeneratedCatalogIsValid()
    {
        SpecAssert.IsValid("obj/catalog/app.catalog.json");
    }

    [Test]
    public void TheGeneratedOpenApiDocumentIsValid()
    {
        SpecAssert.IsValid("obj/openapi/app.openapi.json");
    }
}
```

### xunit

```csharp
using OpenTransport.Validation.Testing;
using Xunit;

public sealed class CatalogGate
{
    [Fact]
    public void TheGeneratedCatalogIsValid()
    {
        SpecAssert.IsValid("obj/catalog/app.catalog.json");
    }
}
```

A JSON string is accepted when it starts with `{` or `[` (after whitespace). Merged documents set
`Kind` on the options:

```csharp
SpecAssert.IsValid(
    mergedJson,
    new OpenTransport.Validation.ValidationOptions
    {
        Kind = OpenTransport.Validation.DocumentKind.Merged,
    }
);
```

## MSBuild target

A project that references `OpenTransport.Validation.Testing` can fail the build when a generated
file is invalid. Paths are relative to the project directory; a path that normalizes outside that
directory is refused (the same hermetic rule as `OpenTransportCatalogOutput`).

```xml
<ItemGroup>
  <PackageReference Include="OpenTransport.Validation.Testing" Version="0.0.0-local" />
  <OpenTransportValidateSpecFiles Include="obj/catalog/app.catalog.json" />
  <OpenTransportValidateSpecFiles Include="obj/openapi/app.openapi.json" />
</ItemGroup>
```

The target `OpenTransportValidateSpec` runs after `Build` when the item list is non-empty, and is
skipped in a design-time build.
