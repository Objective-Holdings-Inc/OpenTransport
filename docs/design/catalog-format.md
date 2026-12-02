# Catalog format: what exists and what to decide (work package C0)

Status: design note that precedes `spec/catalog.md`. It records what the real producers emit, what the
design lock and `spec/protocol.md` section 4 already fix, and the decisions this package takes. Every
decision is an open point (`s0-open-points.md`, P31 onwards) with its default and what a flip changes.

## The problem

Every generator and tool of the project reads "the catalog": the .NET generator, the Dart generator, the
C# client emitter, the OpenAPI 3.2 emitter and the OpenEndpoints schema writer and merge tool. This
repository did not specify that document. `vectors/fixture.opentransport.json` is a stand-in that holds
only what the object vectors need (object, enum and union entries with a `types` array and nothing else).
The only real catalog is the one a product server emits today.

## What the real producer emits (counts, no names)

The producer is a source generator plus a typed model with a validator, mirrored by a Dart twin. Its
document is a JSON object with `version` (the string `"1.0"`; the brief of this package says 3, the
producer says `"1.0"` in its generator, its model and its output), `info` (a title), `serializers`,
`defaultSerializer`, `types` and `services`.

| Measure of the real catalog | Count |
| --- | ---: |
| named types | 802 |
| object types (561 roots, 36 at depth 1, 26 at depth 2; 8 abstract; 62 with a parent) | 623 |
| enum types (883 integer member values, 10 string member values) | 168 |
| generic templates (every parameter constrained to an enum) | 8 |
| interface types (7 types implement one) | 3 |
| members of object and generic types | 2,926 |
| services / hubs | 5 / 20 |
| operations (238 unary, 23 duplex, 5 server stream, 1 client stream) | 267 |
| operations that declare a path parameter | 0 |

Its shape differs from the stand-in in every field name: a type is `id` and `kind`, an object lists
`properties`, and a type expression is a nested object (`{ "kind": "list", "items": { ... } }`), not text.
It carries no `position`, no `order` and no union. Its kinds are the pre-lock names (`money`, `f64`,
`set`, `integer`-less ints, `string` with `format`). `serializers`, `defaultSerializer` and per-operation
`serializers` hold constants (every one of the 267 operations lists the same two). Every description is a
copy of the name.

## What is already fixed (not decided here)

- D4, D10, D14: one wire form per type, no serializer choice, no options; the catalog names a kind and
  never describes a form (`protocol.md` 4.1).
- D17, D19, OT-WIRE-523 and 524: member order, `position` carried and checked, `order` optional.
- OT-WIRE-527: wire names `^[a-z][A-Za-z0-9]*$`; union case ids too. OT-WIRE-530: the tag is the rank of the
  case id by UTF-8 bytes. OT-WIRE-511 to 514: map keys are `string` or `uuid`. OT-WIRE-528: a minor version
  adds types, operations and hubs only.
- D20, D21, OT-WIRE-407 and 408: strong `uuid`, immutable DTOs. Both are generator rules about generated
  code, not catalog fields.
- D1: REST projection (hub = root path, operation = sub path, non-hubs literal). D7: record hubs.

## Decisions this package takes

1. **One document, one grammar.** The type expression is the text grammar of `vectors/README.md`
   (`list<int32>`, `nullable<string>`, `map<uuid,V>`, `Page<int32>`), identical for members, parameters,
   frames and the vectors. The producer's nested form is replaced.
2. **Field names follow the stand-in** (`name`, `entry`, `parent`, `parameters`, `members`, `type`, `order`,
   `position`, `cases`, `tag`, `underlying`, `flags`), so the object vectors and the generators share one
   format, and the services part is new.
3. **Two versions.** `format` (top level, `"1.0"`) is the version of the document format; `info.version` is the API's
   own `"<major>.<minor>"` (round 2 of the review split the single `version` of the first draft, P31). The legacy
   producer's top-level `version` is the API version.
4. **`serializers` and `defaultSerializer` are legacy** (D10: no serializer choice; media types are envelope
   constants). Default: absent and refused (P32).
5. **Fields that are derivable or redundant are dropped** where the producer's validator already requires
   them to equal something else: member `nullable` (equals `type.nullable`), operation `initiator` (the shape
   decides), `signature` (the name and parameters decide), `typeParams` objects (names only), `format` and
   `offset`, `obsolete` as a flag beside `obsoleteMessage` (one optional message), `displayName` as the
   method name (an explicit `name`), required placeholder descriptions (P33).
6. **Interfaces, `implements` and type-parameter constraints leave the catalog** (CLR-only, no wire fact;
   P34). Closed generics exist only as type expressions; there is no entry per instantiation (P35). No
   aliases (D10).
7. **Operations.** `shape`, `method`, `transports`, `parameters`, `request`, `response`, `problems` stay,
   with the rules the producer's validator already enforces, a closed status vocabulary and path-parameter
   types limited to kinds with a canonical text (P36, P37).
8. **Record hub.** A hub carries an optional `record` (the record type and its patch type); protocol
   section 9 is still an outline, so the frame types are an open point (P38).
9. **Validation.** `spec/catalog.schema.json` for shape, `tools/CatalogCheck` for the rules a schema cannot
   express, with a negative fixture per rule and the diagnostic codes of `vectors/generator-diagnostics.json`
   where one exists.

## Plan

`spec/catalog.md`, then the schema, then `tools/CatalogCheck` with its negative fixtures, then the neutral
fixtures and the alignment of the vector fixture, then the findings against the real catalog
(`catalog-findings.md`). The runtimes read the stand-in with their own adapters; a changed fixture needs
adapter changes there, so the stand-in stays and the runtimes get follow-up issues.
