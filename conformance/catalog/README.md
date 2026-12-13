# Catalog fixtures

Neutral, invented catalogs in the format of `spec/catalog.md`, checked against `spec/catalog.schema.json` and
the rules of `tools/CatalogCheck`. They name no product, tenant or person.

| File | Holds |
| --- | --- |
| `minimal.catalog.json` | the smallest valid catalog: no type, no service (format `1.0`, API version `1.0`) |
| `rich.catalog.json` | every wire kind, inheritance of three levels with explicit orders (every parent abstract), unions that are the abstract base of their cases (every case derives from its union; one declares members, the record hub's response union declares the record's `id`), an `int64` enum of two values one double apart, a template that names itself with its own parameters, an abstract template as the parent of a closed use, a tree whose children are a generic page, generic templates and closed uses, a union, enums and flags (a 64-bit mask included), nullable members, lists and maps with string and uuid keys, `json`, decimals, dates, durations, a `uri` as a member and as a list item, a `uuid` in every position, a list carried by a closed generic through an object type (`IdList`, OT-CAT-054), a `list<date>`, a `map<time>` and a template that closes two others with its own parameter (`More` and `Wrapper<T>`, which holds `Pair<string,T>` and `list<Page<T>>`), a request that is the kind `uuid` (`Forget`), two `closedUses`, and two services: a hub of unary, streaming, duplex and push operations with path parameters, a record hub (`Open` takes the patch and answers the record), literal REST-only and session operations, and an obsolete operation; it is format `1.0` at API version `3.2`, so the two versions are seen to differ |
| `objects.catalog.json` | the types of `vectors/fixture.opentransport.json` in the catalog format; written by `tools/VectorGen` (`generate`, `check`), with the `closedUses` that its object vectors name and no member does, and `tools/CatalogCheck` fails when the two files describe different types |
| `anonymous.catalog.json` | a valid catalog of two services whose anonymous operations (`security.anonymous`, OT-CAT-120 and 121) are a unary, a client stream, a server stream and a duplex operation, one REST-only and one on the session pair and REST, in a service with no role gate and in a hub whose empty `roles` lifts the role gate of its service; a push, a record hub operation and the operations that need a principal stay unmarked |
| `client-defaults.catalog.json` | a valid catalog: `clientDefault` on request-only members (a boolean, an integer, a plain enum, a string, an empty string, null of a nullable string, `Draft.literal`, and a patch of a record hub) |
| `duplex-hub.catalog.json` | a valid catalog of one service, one hub and one `duplex` operation (the service `pattern` `v1`, the hub `pattern` `connectors` and the operation `pattern` `stream`, which compose to `v1/connectors/stream`; roles `User` on the hub, problems 401 and 403, both transports of the session pair), whose request and response are one union of six cases, with two enums, `uuid` members, one `uri` member (`authorizeUrl` of `AccountAuthorize`, an absolute URI with an authority: OT-WIRE-420) and no decimal or date. `ageMicroseconds` is a plain `int64` of microseconds by design, not the `duration` kind. It is the shape of a hand-authored `services` fragment merged with the types of a catalog writer: the `services` array alone, without the types, is refused with `unknown-type` at the `request` and the `response` (`tools/CatalogCheck.Tests`). It says in its service `description` that it stands in for a catalog a producer emits (a catalog has no comment: OT-CAT-001). It is not a record hub (`record` is absent) and adds no rule: the `duplex` shape is proved by `conformance/scenarios/operations.json::duplex` |
| `finite-unions.catalog.json` | a valid catalog of one union with two cases, one that has a finite value and one whose member needs the union (OT-CAT-023: a union has a value when one of its cases has); the refusals are the cases `uninhabitable-type.union-*` of `refusals.json` |
| `generated-names.catalog.json` | a valid catalog whose names stay close to the names a generator adds without being one (OT-CAT-095): path parameters `requestId`, `callId`, `token` and `sessionId`, an operation `Sessions`, an operation `OpenClientChannel` in a hub that has no push, and a hub whose only operation is a push; the refusals of the same rule are the cases `reserved-parameter-name.*` and `generated-name-collision.operation-session` and `.hub-open-client-channel` of `refusals.json` |
| `joiners.catalog.json` | a valid catalog whose descriptions hold the places where U+200C and U+200D are allowed in a free text (OT-CAT-011, point P117), written with `\u` escapes so that a reader of the file sees them: a Persian word with a non-joiner between two letters that join and a Syriac word with one, emoji sequences (a family, a skin tone modifier, a variation selector, both orders) and a Devanagari conjunct with a joiner and with a non-joiner after a virama, a text that ends with a joiner after a virama, and a string `clientDefault` that holds one; the refusals are the cases `invalid-text.joiner-*` and `invalid-text.non-joiner-*` of `refusals.json` |
| `integer-limits.catalog.json` | a valid catalog whose request holds the two widest integer constants (OT-CAT-001, point P125): the maximum of a `uint128` (39 characters) and the minimum of an `int128` (40 characters, the longest token a catalog may hold); the refusals are `schema.integer-token-of-41-characters` and `schema.negative-integer-token-of-41-characters` |
| `parent-chain-at-the-limit.catalog.json` | a valid catalog of 65 object types, `T00` to `T64`, each the parent of the next: `T64` has 64 ancestors, the most OT-CAT-021 allows (point P125); the refusal is `parent-chain-too-deep.sixty-five-ancestors`, one more type |
| `pattern-limits.catalog.json` | a valid catalog whose service, hub and operation each have a `pattern` of exactly 8,192 characters, the most OT-CAT-071 allows (point P127); the refusals are `schema.service-pattern-one-over`, `schema.hub-pattern-one-over` and `schema.operation-pattern-one-over` |
| `session-only-hub.catalog.json` | a valid catalog of one service whose hub lists, on the session pair only, a `server-stream`, a `unary`, a `client-stream` and a `duplex` operation (OT-CAT-061: a non-duplex operation of a hub may omit `rest`) and one `unary` that also lists `rest`; the two operations outside the hub list `rest` (one the session pair too), as a non-duplex operation outside a hub must; the hub also holds a unary operation with a `request` (`Rewind`, OT-CAT-060: a session-only unary has frames to send or not) |
| `closed-uses-at-the-limit.catalog.json` | a valid catalog with exactly 16,384 distinct closed uses (OT-CAT-022): `Root` names `A01<int32>`, a chain of thirteen templates each closed twice, with the wrappers `W1<T>` and `W2<T>` (a use inside a template that still names `T` is no closed use and is not counted), so level j holds 2^(j-1) closed uses and the wrappers they name hold the rest (together 2^14 - 3 = 16,381), and `Z<int32>`, `Z<string>` and `Z<boolean>` bring it to 16,384. The case `generic-instantiation-limit.one-closed-use-past-the-count` of `refusals.json` is this catalog with `Z<uuid>` added, the 16,385th, which is refused once, at the member that names it |
| `refusals.json` | one refused catalog per code and per rule of `spec/catalog.md` with the findings every reader must report; the format is `refusals.schema.json` |
| `derived-names.json` | a type expression of a catalog and the name that every emitter and merge tool writes for a closed generic (OT-CAT-096, point P120); the format is `derived-names.schema.json` |
| `pairs.json` | the rules that compare catalogs, which no single catalog can show: the merges of OT-CAT-090 and the comparisons of OT-CAT-100 (a minor adds, nothing else changes), each with the findings every merge tool and drift guard must report, or none when the merge or the next catalog is accepted; every catalog of a pair is itself valid; the format is `pairs.schema.json` |

## Refusal cases

A case holds a whole catalog (`catalog`, or `catalogText` for text that is not JSON or repeats a key), the
`rules` it proves and the `expect`ed findings. A finding is the code and the JSON pointer of the faulty
element; every implementation that reads catalogs reports exactly these and no others. The `message` is the
text of `tools/CatalogCheck` and is only stated where the tool writes it; another implementation needs to
match the code and the path.

A case that pins a rule without having failed first is a pin and says so: `schema.format-with-a-non-ascii-digit` is
refused by an engine whose `[0-9]` is ASCII as well as by one whose class takes other digits, because the `format`
pattern of the schema uses `[0-9]` (OT-CAT-012); it holds the answer in place for a reader that writes the pattern
as `\d`, and the OpenAPI check of the version, which did read digits with a Unicode-aware class, has its own test.

## Checking

```text
dotnet run --project tools/CatalogCheck                          # the repository: schema, fixtures, refusals, diagnostics
dotnet run --project tools/CatalogCheck -- file <catalog.json>   # one catalog; --summary counts the findings by code
dotnet test --project tools/CatalogCheck.Tests
dotnet Scripts/CheckVectors.cs                                   # VectorGen, SlotsCheck and CatalogCheck
```

The runtimes still read `vectors/fixture.opentransport.json` with their own adapters (an enum value is text
there and a number here); they move to `objects.catalog.json` when their adapters do.
