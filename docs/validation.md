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

## Schema engine

The JSON Schema checks (the catalog schema, the OpenAPI 3.2 schema, the 2020-12 meta-schema that
lints the catalog schema, and the spec tools' own schemas) run on Corvus.Text.Json, pinned to one
exact version in `Directory.Packages.props` (Apache License 2.0; see `src/THIRD-PARTY-NOTICES.md`,
which both packages and the published `tools/ValidatorWeb` site carry with the licence texts of
`src/licenses/`). The settings are fixed in one place,
`CompiledSchema`, and are not options of this library:

- JSON Schema 2020-12 as written: `format` is an annotation, never an assertion.
- An OpenAPI `schema` finding (OT-OAS-001) is the fault of a leaf keyword (`type`, `const`, `enum`, `pattern`,
  `required`, `additionalProperties`, `unevaluatedProperties`, `minimum`, and the others that assert on the instance) at
  the pointer of the instance. A failed `allOf`, `anyOf`, `oneOf`, `then`, `else` or `not` only says that a branch
  failed: its finding is kept only when no leaf finding under that applicator is at, or below, the same pointer, so a refused document
  never reports no finding and one fault is not reported again for every applicator around it (point P95).
- No reference is fetched from a file or over the network; only the standard meta-schemas the
  engine carries resolve.
- The schema is interpreted, never compiled to code at run time, so a JIT, a Native AOT and a
  WebAssembly host give the same answers.
- A pattern is an ECMA-262 regular expression: `$` is the end of the text and `[0-9]` the ASCII
  digits (`spec/catalog.md` section 3).

Limits on the text the engine reads:

- A document is read at the depth of `ValidationOptions.MaxJsonDepth` (256 by default, at most 1,024)
  by the well-formedness gate and by the schema evaluator alike. The reader default of the engine (64
  levels) never applies to a document: a document within the limit gets the findings its content
  deserves, and one past it is a single `schema` finding at the document.
- A schema text given to `CatalogChecker` is limited before the engine reads it: at most 48 KiB of
  UTF-8 (the catalog schema is about 20 KiB) and 64 levels of nesting (the reader depth of the
  engine's compiler). A text over either limit, or one that does not compile, is an
  `ArgumentException`; `CatalogCheck file --schema` prints its message and exits 1. A pattern that
  does not finish matching in time, or references that loop without consuming the document, is an
  `InvalidOperationException` from `Check` (exit 1 in the tool). These limits guard against an
  oversized or malformed text. They are not a bound on the work of a schema: a text under 48 KiB can
  still overflow a small stack or take memory and time out of proportion to its size (issue #88), so a
  schema text is configuration of the person who runs the tool, not input to hand to a stranger.
- The rules after the schema are written against the packed catalog schema. A document that a
  supplied schema accepts and the packed schema refuses is reported with the findings of the packed
  schema; the rules never read it.

Every checker compiles its schema into an evaluator of its own. Nothing goes through a process-wide
cache keyed by `$id`, so two checkers over different schema texts with the same `$id` never share
rules, even when they are built at the same time. A checker retains its compiled evaluator, and
nothing else, for as long as it is referenced.

`tools/OpenTransport.Validation.Tests/SchemaEngine` is the upgrade check of the engine:
`probes.json` holds the 2020-12 answers the validator relies on (numbers compared exactly,
`uniqueItems`, ECMA-262 patterns, lengths in code points, `format` as an annotation), and
`catalog-findings.txt` the codes and pointers of the catalog checker over a fixed corpus of mutated
catalogs. A new engine version passes both, or the changed answers are reviewed and recorded in the
same change.

The Corvus.Text.Json package also carries Roslyn analyzers (`CTJ001` and others). The .NET SDK (9
and 11) adds the analyzers of every package in a project's restore graph to its compilation, whatever
`PrivateAssets`, `ExcludeAssets` or the nuspec dependency say (`ResolvePackageAssets` does not read
those flags for analyzers), and `CTJ001` warns on any call with a `ReadOnlySpan<byte>` overload, a
`System.Text.Json` lookup or `SpecValidator.Validate(string)` included.

- A consumer of the package: the package carries
  `buildTransitive/OpenTransport.Validation.targets`, which removes the analyzers of package
  Corvus.Text.Json, and only those, from the consumer's compilation, also when the consumer references
  Corvus.Text.Json itself. Issue #47 tracks removing the file.
  `ConsumerBuildTests` packs the library and builds and runs such a consumer with warnings as errors.
- A consumer through a project reference (to `src/OpenTransport.Validation` or
  `src/OpenTransport.Validation.Testing`): MSBuild imports no file of a referenced project, so nothing
  in this repository can remove the analyzers there. Such a consumer applies the analyzer's fix
  (`"format"u8`) or keeps its own suppression with a reason. Projects of this repository are such
  consumers and apply the fix.

In both kinds of consumer the source generator of Corvus.Regex.Ecma262 (a dependency of
Corvus.Text.Json) still runs in the compilation: the targets file removes only Corvus.Text.Json's
analyzers, and the generator writes nothing unless the consumer asks it to.

## Merging and drift

`MergedDocumentRules` holds the rules that compare documents. Each returns findings and never
throws on a document that is not JSON or not an object: the finding has code `schema`, an empty
path, and names the document (`fragment 1`, `previous`, `current`).

| API                                                  | Rule                                                                        |
| ---------------------------------------------------- | --------------------------------------------------------------------------- |
| `CheckCatalogMerge(IReadOnlyList<string>)`           | OT-CAT-090: the catalog fragments of one merge agree                        |
| `CheckCatalogDrift(string previous, string current)` | OT-CAT-100: nothing is removed or changed within a major, a minor only adds |
| `CheckMergedOpenApi(string)`                         | OT-OAS-003, OT-OAS-020, OT-OAS-021 on one merged OpenAPI file               |

`ValidationOptions.Kind = DocumentKind.Merged` validates one document. For an OpenAPI document it
runs the OpenAPI rules and `CheckMergedOpenApi`. For a catalog it runs the catalog rules: the
output of a catalog merge is a catalog, and OT-CAT-090 compares fragments, so it needs
`CheckCatalogMerge` with the fragments themselves.

The findings of the two comparisons have the codes and the pointers of `spec/catalog.md` section 9 and 11
(`merge-format`, `merge-type-conflict`, `merge-service-conflict`, `merge-path-conflict`; `removed-` and `changed-` plus
`type`, `service`, `hub` or `operation`; a merge finding is at a pointer that begins with the index of its fragment, `/1/types/0`, and a drift `schema` finding is at a pointer that begins with `/previous` or `/current`), and `conformance/catalog/pairs.json` holds the cases that every implementation
of a merge or a drift guard must give. `tools/CatalogCheck` runs them against this library.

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
