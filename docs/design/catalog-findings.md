# Catalog findings: the real catalog against the format, and the producer's adoption list

Status: result of work package C0. The real catalog is the one a product server emits today with the
producer of the pre-specification catalog (a source generator, a typed model and a validator, mirrored by a
Dart twin). It is described here in counts and shapes only. Nothing in this document names a product, a
tenant, a type or a person.

## Method

1. `dotnet run --project tools/CatalogCheck -- file <catalog>` validates the document against
   `spec/catalog.schema.json` and, where the schema passes, the cross rules of `spec/catalog.md`.
2. The real catalog differs from the format in every field name, so the first run refuses it wholesale. A
   throwaway program (not committed) then converted it mechanically: field renames, type expressions written
   as text, `position` computed by OT-WIRE-523, the dead fields dropped, every fact that has no form in the
   format left as it is. The checker was run on the result, which isolates what is wrong with the data from
   what is only another spelling.
3. Each refusal is classed (a) the schema is too strict or wrong, so the schema changes, or (b) a defect or a
   legacy artefact of the producer, which goes on the adoption list.

## The real catalog in counts

| Measure | Count |
| --- | ---: |
| size of the file | 1.3 MB |
| named types: object 623, enum 168, generic template 8, interface 3 | 802 |
| object and generic members | 2,926 |
| object types with a parent: 36 at depth 1, 26 at depth 2 | 62 |
| abstract object types (the bases of 60 of the 62 subtypes) | 8 |
| objects that implement an interface | 7 |
| enum members (883 integer values and 10 text values; the text values are in one enum) | 893 |
| generic templates, each with one parameter constrained to an enum | 8 |
| services, each with a mount | 5 |
| hubs | 20 |
| operations | 267 |
| operations by shape: unary 238, duplex 23, server stream 5, client stream 1 | 267 |
| operations by method: `POST` 241, `GET` 26 | 267 |
| operations with a path parameter | 0 |
| operations served on `rest` only (all unary, none in a hub) | 118 |
| operations served on `websocket` and `webtransport` only | 149 |

Type expressions in members, parameters and frames, by kind: `ref` 1,206, `string` 921, `uuid` 554,
`list` 347, `int32` 245, `boolean` 235, `datetime` 105, `money` 94, `int64` 34, `f64` 21, `generic` 18,
`bytes` 17, `typeParam` 14, `time` 12, `enum` 8 (type-parameter constraints), `map` 4, `uint64` 2,
`uint32` 1. No `set`, no `f16`, `f32`, `f128`, no `int128`, no `date`, and no map with a key other than
`string`. 1,243 of the 2,926 members are nullable and not one disagrees with its type expression, 74 lists are
nullable, 2 lists hold nullable items.

## Result

### The document as it is

`CatalogCheck file` reports 2,747 findings: 2,745 `schema` and 2 `invalid-name`. The first fault of each of the
802 types is the missing `entry`, and a type with that fault is not judged further. The rest are the shape of
the services: the keys `displayName`, `initiator` and `serializers` of every operation (267) and `summary` and
`displayName` of every hub (20) that the format has no place for, `obsolete` written as a boolean where the
format has a string, type expressions written as objects where the format has text, `request` and `pattern`
written as `null`, and the root `serializers` and `defaultSerializer`. All of them belong to class (b): the
shape is the pre-specification shape. The differences, field by field:

| Real catalog | Format of `spec/catalog.md` |
| --- | --- |
| `serializers`, `defaultSerializer`, per operation `serializers` (every one of the 267 operations lists the same two) | none: envelope constants (P32) |
| type: `id`, `kind`, `properties`, `members` of an enum, `signature`, `typeParams` as objects | `name`, `entry`, `members`, `members` of an enum, none, `parameters` as names |
| type expression as a nested object (`kind`, `nullable`, `items`, `id`, `args`, `format`, `offset`) | text: `list<T>`, `nullable<T>`, `Page<int32>` |
| member `nullable` beside `type.nullable` (equal in all 2,926) | only `nullable<...>` in the type expression |
| no `position`, no `order`, no union | `position` on every member, optional `order`, `union` entries |
| `obsolete` (always present, never true) and `obsoleteMessage` | one optional `obsolete` message |
| `description` required (798 of the 802 type descriptions are the type's own name, and every one of the 2,926 member descriptions is the member's name) | optional |
| `interface` entries, `implements`, constraints on type parameters | none (P34) |
| operation `displayName` (245 of 267 are free text with spaces), `initiator` (always `client`), `request: null` | `name` (an identifier), none, `request` absent |
| hub `displayName`, `summary` | none |
| service `pattern: null` | `pattern` absent |
| kinds `money`, `f16` to `f128`, `string` with `format` | `decimal128`, `binary16` to `binary128`, no `format` |
| `datetime` with `format: iso8601` (105), `time` with `format: ticks` and `offset: 0` (12) | `datetime` and `time` without a form: the text forms of OT-WIRE-410 and 413 |

### After a mechanical conversion

Fourteen faults remain at the schema, and once they are set aside the cross rules report 11 more. (Amended 2026-12-07: they reported 137, which is the 125 `invalid-transports` findings of A4, one more
`invalid-transports` on the `client` operation (a server stream, which is also the reserved route of A14 and was reported
twice), and the 11 findings below. A hub operation may omit `rest` (OT-CAT-061), so the 126 `invalid-transports`
findings on session-pair-only operations are gone for the operations that are in a hub, which is every one that A4
records (the real catalog lists no `rest` on a hub operation), and 11 remain, the `client` operation once, as the reserved route.) Nothing else: the positions, parents, generic templates and their closures, finite values, names, composed paths,
mounts, parameters and request rules of everything else pass.

| Finding | Count | Class |
| --- | ---: | --- |
| `schema`: an enum member value that is text | 10 | (b) A1 |
| `schema`: a declared problem status outside the vocabulary (501, 502) | 2 | (b) A2 |
| `invalid-name`: a hub id that is a path (`<segment>/<segment>`) | 2 | (b) A3 |
| `invalid-transports`: a client-initiated non-duplex operation served on the session pair without `rest` (unary 120, server stream 4, client stream 1): valid in a hub since 2026-12-07 (A4: the real catalog lists no `rest` on a hub operation), still refused outside a hub | 0 | (b) A4 |
| `reserved-pattern`: a hub operation whose pattern is `client` (a server stream: the per-connection client channel) | 1 | (b) A14 |
| `parent-not-abstract`: a subtype whose parent is concrete | 2 | (b) A15 |
| `reserved-member-name`: an enum member named `Name`, which a Dart enum defines itself | 3 | (b) A16 |
| `reserved-word`: four enum members and one member name that are reserved words of Dart (`new`, `final` twice, `in`, `with`, with the first letter lowered) | 5 | (b) A17 |

### Class (a): the schema was adjusted by the real data

- A service `mount` is a path whose segment may begin with one dot: the real mounts all have the form
  `<name>/.well-known/<name>`. The first draft of the segment pattern refused them (found while the fixtures
  were written, and confirmed by the five real mounts); the pattern now allows one leading dot in a `mount`
  segment (OT-CAT-070).
- A path pattern allows several segments (`a/b/c`) and camelCase, kebab-case and digits in a segment: the
  real operation patterns are all of these, and a hub's `pattern` has two segments in 2 hubs.
- No other refusal came from the schema being too strict: the 267 operations, 20 hubs and 5 services convert
  with no change of rule, and the 631 object and generic types convert with positions equal to the ranks of
  OT-WIRE-523.

## The producer's adoption list (class b)

The producer is replaced at the single cut; this is what its replacement emits. Each item names the rule of
the format and, where the number of things it touches is known, the count.

| Id | Item | Touches |
| --- | --- | ---: |
| A1 | An enum member value is a JSON integer, never text; the mixed enum keeps its 30 integer members and its 10 text members become integers. Every enum declares its `underlying` kind: the real catalog has none and every value fits `int32` (0 to 6,005; 10 enums have gaps) | 168 enums, 10 members |
| A2 | `problems` lists statuses of the closed vocabulary (400, 401, 403, 404, 409, 413, 422, 429, 503); two operations declare 501 and 502 | 2 operations |
| A3 | A hub `id` is an identifier of lowercase words joined by `-`; a hub's path stays in `pattern` | 2 hubs |
| A4 | Every non-duplex operation lists `rest` (design lock D1); a hub operation lists the session pair. 125 client-initiated non-duplex operations of the real catalog are served on the session pair without `rest` (the real catalog never lists `rest` for an operation of a hub); the 118 operations that list `rest` only are valid and stay. D1 is read as "client-initiated" (P36); a server-to-client call is a `push`. Amended 2026-12-07 (design lock D1, C17): a unary, server-stream or client-stream operation of a hub may list the session pair only, so the operations of this finding that are in a hub are valid as they are; only those outside a hub still need `rest` | 125 operations |
| A5 | Every operation has an explicit `name` that is an identifier; the generated method name is no longer a function of free text | 245 operations |
| A6 | Every member carries `position` (the D17 rank) and, where the source sets it, `order`. Declaration order differs from position order in 405 of the 631 object and generic types, so the JSON key order of those types changes at the cut; 62 types with a parent start after their base | 631 types |
| A7 | The kinds are renamed: `money` becomes `decimal128` (94 members, a wire change that is part of the cut). Of the 21 `f64` members, design lock D14 moves the nine money and rate fields of the first adopter to `decimal128` and the other 12 become `binary64`. The catalog cannot tell which nine: the 21 are coordinates, confidences, margins and chart values by their shape, none evidently money, so the adopter's list of nine (its ticket) decides and is reconciled with these 21 before the cut | 94 + 21 members |
| A8 | `format` leaves the type expressions: 105 `datetime` members move from the round-trip `iso8601` text to the six-fraction-digit text of OT-WIRE-410, 12 `time` members move from `ticks` to the text of OT-WIRE-413 (D18 allows the interim integers until the cut), and 36 `string` slots (3 of them operation responses) that carry `format: json` become either `json` or plain `string`, slot by slot | 153 slots |
| A9 | The 8 abstract object types are the bases of 60 subtypes. Where a hierarchy is used polymorphically on the wire it needs a `union` entry whose cases are the concrete subtypes; the real catalog has none, and its validator forbids naming an abstract type as a wire type | 8 hierarchies |
| A10 | Interfaces and `implements` leave the catalog (3 interfaces, 7 implementors) and the 8 enum constraints on type parameters leave with them (P34); the C# source may keep them | 18 entries |
| A11 | `serializers`, `defaultSerializer`, operation `serializers` and `initiator` leave the document | 267 operations |
| A12 | The 798 type descriptions and the 2,926 member descriptions that repeat the name are omitted: `description` is optional and a placeholder is noise in the generated documentation | 3,724 |
| A13 | The top-level `version` of the pre-specification catalog is the API's own version (the catalog changes with the API). In this format it is `info.version`, and the new top-level `format` (`"1.0"`) is the version of the document format (P31); a reader refuses the old key as an unknown key | 1 document |
| A14 | The per-connection client channel (a hub operation with the pattern `client`, a server stream) is protocol; each server-to-client call it carries is catalogued as a `push` operation of the hub, and `client` stays reserved as a hub operation pattern (P36) | 1 operation |
| A15 | A type named as a parent is abstract (OT-CAT-021): 2 of the 62 subtypes have a concrete parent, and 60 have an abstract one. A hierarchy that a slot holds polymorphically is a `union` entry, which is the abstract base and may declare the base members (OT-CAT-040) | 2 types |
| A16 | Three enums have a member `Name`, which a Dart `enum` defines itself (`name`, like `values`, `index`, `hashCode` and `toString`): the producer renames the member, and its generated Dart cannot compile today without an escape (OT-CAT-092). Resolved in format `1.1`: the Dart identifier is `name$` and the catalog keeps `Name` (OT-CAT-098) | 3 enum members |
| A17 | Five names are reserved words of Dart, which has no escape: four enum members whose first-letter-lowered form is `new`, `final`, `final` and `in`, and one member named `with`. The producer renames them (C# would write `@with`; Dart cannot) (OT-CAT-093). Resolved in format `1.1`: the Dart identifiers are `new$`, `final$`, `in$` and `with$` and no name changes (OT-CAT-098) | 5 names |

## Counts to keep (for the producer's tests)

The conversion is a good regression target for the replacement: 802 named types become 799 entries (3
interfaces leave), the 8 generic templates keep their 8 parameters with no constraint, the 14 uses of a type
parameter and the 18 closed generics stay, and the 267 operations keep their patterns, shapes and methods.
