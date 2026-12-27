# Validating generated documents

`OpenTransport.Validation` checks an OpenTransport catalog (format 1.0 or 1.1, each by its own rules), an OpenAPI 3.2 document,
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

The memory of a validation is the document, plus the pointers of its findings. A pointer is as long as the
member names on its way, which a document may make as long as itself, so a result is limited by two numbers
(`ValidationOptions.MaxFindings`, 1,000 by default; 0 lists everything): its findings, and the characters of
their pointers, twice the length of the document plus 64 Ki in all. Once one finding does not fit, none does,
and one more finding at the document says the rest are not listed, so the findings listed are the first ones
of the order of the checks: for a catalog, the numbers, the texts, the schema, then the rules; for an OpenAPI
document, the schema, the operation ids, the component names, the path parameters, the references and the media
types, and for a merged document the DTO shapes and the dangling sub-paths after them. The numbers, texts,
operation ids, component names, path parameters, references, media types, DTO shapes and dangling sub-paths take
room before they build a pointer. The findings of the schema engine and of the catalog rules are made first and cut
afterwards, so the budget does not bound their work; a message quotes at most 64 UTF-16 code units of a name, an id or a value
of the document and the length of the whole where it quotes one, and no message is longer than `Finding.MAX_MESSAGE_LENGTH`. The schema engine collects its own
results before they are counted. The walks over a document for numbers, texts, references, media types and
the line and column of a finding are iterative, so the stack they take does not grow with the depth of the
document, and they build a pointer only for a value that has a finding. The rules of a merged document compare
schemas with a recursive walk, so a merged document is read at 256 levels at most. A text is measured and a stream is
read in bytes without the encoder, which throws for a text over what a string holds (1 Gi characters), so a
document too large for a validator is a finding, not an exception.

`MergedDocumentRules.CheckMergedOpenApi` and `CheckCatalogMerge` take no options and list at most 1,000 findings (the
default of `ValidationOptions.MaxFindings`) of the kinds the budget counts, for the whole call, fragments together, with
one finding at the document when the rest are not listed; `CheckCatalogDrift` lists one finding for each type, service,
hub or operation of its documents at the most.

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
- A schema text given to `CatalogChecker` (and one that a tool of this repository reads) is judged before
  the engine reads it, by `SuppliedSchema` (issue #88):
  - at most 48 KiB of UTF-8 (the catalog schema is about 20 KiB), in one strict JSON form at 64 levels of
    nesting (the reader depth of the engine's compiler);
  - no chain of more than 128 subschemas (references included), and no more than 20,000 subschemas once each
    is counted for each way it is reached (`$defs` that nothing refers to are counted too, because the
    engine compiles them);
  - no reference back to a subschema on the way: a schema that refers to itself is evaluated once for each
    level of the document, and no property of the text bounds that, so a text a caller gives may not be
    recursive. A schema file of this repository, which `CatalogCheck` and `SlotsCheck` read, may loop through
    a keyword that moves into the document (`vectors/vectors.schema.json` is recursive), and gets every other
    limit; a loop that stays in place (`{"$ref":"#"}`) is refused for both, because it is evaluated for ever;
  - references stay in the text (`#` and `#/pointer`, to a subschema, in the characters of a URI fragment that
    need no escape); a nested `$id`, an anchor, `$dynamicRef`, `$recursiveRef` and `dependencies` anywhere, and
    a `$schema` other than 2020-12 at the root, are refused, because each changes what a reference reaches or
    which keywords hold subschemas;
  - a pattern of at most 1,024 characters with no back reference (a pattern adds its size over 32 to the
    count of subschemas), no member name of more than 4,095 bytes as a pointer segment (the engine's results
    describe no more), and at most 4 Mi characters of pointer built in all by the judging itself;
  - for a document: the subschemas of the schema times the values of the document are at most
    1,000,000,000 evaluations, and 20,000,000 when the results are to be described (the engine keeps a result
    for each evaluation, with the pointer of its value: those pointers are at most 16 Mi characters); over that, the document is one `schema` finding at the document.

  A text over a limit, or one that does not compile, is an `ArgumentException`; `CatalogCheck file --schema`
  prints its message and exits 1. A pattern that does not finish matching in time is an
  `InvalidOperationException` from `Check` (exit 1 in the tool).
- A schema that refuses a document through a keyword other than the leaf keywords the checker names (a false
  schema, `not`, `maxProperties`, `contains`, `dependentRequired`) gives one `schema` finding at the place
  the document failed, so a refused document is never reported as valid (issue #89). An OpenAPI document
  gets the same finding, with `(OT-OAS-001)`.
- The engine's results describe a value at a JSON pointer of at most 4,096 bytes of UTF-8 (a `~` or a `/` of a
  name counts as two, as a pointer writes it, and each segment has its slash): one name of 4,095 bytes, or
  several names that add up to that. A document that conforms to the schema is not affected: the verdict needs
  no results. A document that fails the schema and holds a value at a longer pointer is one `schema` finding at
  the document that names the length (issue #95).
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
`CheckCatalogMerge` with the fragments themselves. `CheckCatalogMerge` compares the fragments and does not replace
the catalog rules: the merged result must be validated against the catalog rules as well.

The findings of the two comparisons have the codes and the pointers of `spec/catalog.md` section 9 and 11
(`merge-format`, `merge-type-conflict`, `merge-service-conflict`, `merge-path-conflict`, and between fragments
`name-case-collision`, `generated-name-collision` and `parameter-shadows-type`; `removed-` and `changed-` plus
`type`, `service`, `hub` or `operation`; a merge finding is at a pointer that begins with the index of its fragment, `/1/types/0`, and a drift `schema` finding is at a pointer that begins with `/previous` or `/current`), and `conformance/catalog/pairs.json` holds the cases that every implementation
of a merge or a drift guard must give. `tools/CatalogCheck` runs them against this library.

In format 1.1 both comparisons match a type by its namespace and name (OT-CAT-097). A drift comparison of a `1.0`
release with a `1.1` release compares the two without the namespaces.
A change of the `file` object of an operation is a change of that operation (OT-CAT-100), compared as written.

## File shapes (format 1.1)

For the shapes `file-download` and `file-upload` (OT-CAT-065 to 069 of `spec/catalog.md`) a 1.0 catalog is refused by
the schema at the operation's `shape` and `file`. In 1.1 the rules report `media-types-order`, `active-media-type`,
`file-limit-range` and `file-count-range`. Byte limits are compared as integers, never as floating point, so the
largest limit, 9223372036854775807, and the value one above it are told apart.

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
