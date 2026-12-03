# Catalog fixtures

Neutral, invented catalogs in the format of `spec/catalog.md`, checked against `spec/catalog.schema.json` and
the rules of `tools/CatalogCheck`. They name no product, tenant or person.

| File | Holds |
| --- | --- |
| `minimal.catalog.json` | the smallest valid catalog: no type, no service (format `1.0`, API version `1.0`) |
| `rich.catalog.json` | every wire kind, inheritance of three levels with explicit orders (every parent abstract), unions that are the abstract base of their cases (every case derives from its union; one declares members, the record hub's response union declares the record's `id`), an `int64` enum of two values one double apart, a template that names itself with its own parameters, an abstract template as the parent of a closed use, a tree whose children are a generic page, generic templates and closed uses, a union, enums and flags (a 64-bit mask included), nullable members, lists and maps with string and uuid keys, `json`, decimals, dates, durations, a `uuid` in every position, a list carried by a closed generic through an object type (`IdList`, OT-CAT-054), two `closedUses`, and two services: a hub of unary, streaming, duplex and push operations with path parameters, a record hub (`Open` takes the patch and answers the record), literal REST-only and session operations, and an obsolete operation; it is format `1.0` at API version `3.2`, so the two versions are seen to differ |
| `objects.catalog.json` | the types of `vectors/fixture.opentransport.json` in the catalog format; written by `tools/VectorGen` (`generate`, `check`), with the `closedUses` that its object vectors name and no member does, and `tools/CatalogCheck` fails when the two files describe different types |
| `client-defaults.catalog.json` | a valid catalog: `clientDefault` on request-only members (a boolean, an integer, a plain enum, a string, an empty string, null of a nullable string, `Draft.literal`, and a patch of a record hub) |
| `refusals.json` | one refused catalog per code and per rule of `spec/catalog.md` (327 cases) with the findings every reader must report; the format is `refusals.schema.json` |

## Refusal cases

A case holds a whole catalog (`catalog`, or `catalogText` for text that is not JSON or repeats a key), the
`rules` it proves and the `expect`ed findings. A finding is the code and the JSON pointer of the faulty
element; every implementation that reads catalogs reports exactly these and no others. The `message` is the
text of `tools/CatalogCheck` and is only stated where the tool writes it; another implementation needs to
match the code and the path.

## Checking

```text
dotnet run --project tools/CatalogCheck                          # the repository: schema, fixtures, refusals, diagnostics
dotnet run --project tools/CatalogCheck -- file <catalog.json>   # one catalog; --summary counts the findings by code
dotnet test --project tools/CatalogCheck.Tests
dotnet Scripts/CheckVectors.cs                                   # VectorGen, SlotsCheck and CatalogCheck
```

The runtimes still read `vectors/fixture.opentransport.json` with their own adapters (an enum value is text
there and a number here); they move to `objects.catalog.json` when their adapters do.
