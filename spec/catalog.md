<!--
  Copyright (c) 2026 Objective Holdings Inc.
  SPDX-License-Identifier: LicenseRef-Objective-Holdings-Spec-1.0
  OpenTransport Specification. Free to implement under SPEC-LICENSE.md; grants no right to our code.
-->
# OpenTransport catalog (OpenTransportApi 1.1)

Status: normative text for section 13 of `protocol.md`. The machine-readable form is
`catalog.schema.json` (JSON Schema 2020-12); the rules a schema cannot express are checked by
`tools/CatalogCheck`. `conformance/catalog/` holds the neutral fixtures, and
`conformance/catalog/refusals.json` holds one refused catalog per rule.

The key words MUST, MUST NOT, SHOULD and MAY are to be read as described in RFC 2119 and RFC 8174 when,
and only when, they appear in capitals. Every MUST carries a conformance id `OT-CAT-nnn`. A rule that a
catalog reader refuses names one code from the closed list in section 12; the vectors of
`refusals.json` use the same codes.

## 1. What the catalog is

The catalog is the one document that names every type, service, hub and operation of an API. Everything
that is generated or checked from the API reads it: the server generators (the OpenTransport catalog and
the OpenAPI 3.2 document come from one model, design lock D2), the C# and Dart client generators, the
OpenAPI emitter, the schema and route writers of the merge tool, and the drift guard that compares a
catalog with the last released one.

The catalog names a kind and never describes a form (`protocol.md` 4.1). It has no serializer choice, no
option, no naming policy and no switch (design lock D10): the form of every kind is fixed by
`protocol.md` section 4 and `slots.json`, so two readers of one catalog can never disagree about a byte.

A catalog is a JSON document in UTF-8 with no duplicate member name. Every number in it is an integer in
canonical text (no fraction, no exponent, no leading zero) of at most 40 characters, sign included; a reader refuses
another number (`schema`). Forty is the length of the widest value that a catalog can hold, the minimum of an `int128`
(`-170141183460469231731687303715884105728`; the maximum of a `uint128` has 39), so a longer token has no legal value and
is refused before any reader turns it into a big integer, which takes time in proportion to the square of its length
(point P125). A
document with a fault of the document layer, a number that is not canonical (`schema`), a text that is refused
(`invalid-text`, OT-CAT-011) or a shape that the schema refuses (`schema`), has those findings and no other: the
rules of the sections below read the typed content that this layer has not accepted, so none of them is judged and
none adds a finding. `1.5` as the `clientDefault` of a `boolean` member is `schema` alone, not also
`client-default-kind`, and as the `clientDefault` of a `decimal128` member it is `schema` alone, not also
`client-default-ineligible`. An
enum value of a 64-bit underlying kind can exceed the safe-integer range of a double (`Mask64` of
`conformance/catalog/rich.catalog.json` holds 2^63 and 2^64 - 1), so a reader MUST parse every integer
losslessly, never through a double: Dart's `jsonDecode` turns an integer above 2^63 - 1 into a double, and a
reader that uses it reads the wrong constants without an error. `-0` is not an integer in canonical text. A catalog is a build artefact, not a wire value, so
its text is not canonical byte for byte; its content is.

## 2. Document

```json
{
  "format": "1.1",
  "info": { "title": "Example API", "version": "1.0" },
  "types": [],
  "services": []
}
```

| Key | Rule |
| --- | --- |
| `$schema` | optional string, the URI of `catalog.schema.json` |
| `format` | required, the string `"<major>.<minor>"`: the version of this document format (OT-CAT-002) |
| `info` | required, `{ "title": <non-empty string>, "version": "<major>.<minor>" }`; `version` is the API's own version (section 11); no other key |
| `types` | required array of type entries (section 4); may be empty |
| `services` | required array of services (section 8); may be empty |
| `closedUses` | optional non-empty array of closed generic uses (OT-CAT-004): type expressions, ascending, unique, at most 1,024 |

- **OT-CAT-001.** A catalog MUST have exactly the keys above. A reader MUST refuse any other key at any
  level of the document, a missing required key, a value of another JSON type, a repeated key and text that
  is not JSON (`schema`). It MUST NOT ignore, default or rename anything.
- **OT-CAT-002.** `format` MUST be `"1.<minor>"` for a catalog of this specification, with `minor` a decimal
  integer without a leading zero. This specification is format `1.1`. A reader of this specification MUST refuse
  another major (`unsupported-format`) and a minor higher than the one it implements (`unsupported-format`), and it
  MUST judge a catalog by the rules of the minor the catalog states: the rules of format `1.0` are retained, so a
  `1.0` catalog has the findings it had and no rule that this text gives to format `1.1` applies to it. A producer
  that implements format `1.1` MUST write `"1.1"`, whether or not the catalog uses anything `1.1` adds, so that the
  fragments of one API merge (OT-CAT-090). `format` changes only when this specification changes, never when an API
  changes.
- **OT-CAT-003.** `info.version` is the API's own version, `"<major>.<minor>"` (`schema` when malformed). It is
  the version of section 11, the one the hello of a session carries (design lock D14), and the one an OpenAPI
  emitter writes as `info.version`. The two fields are independent: an API at `3.2` is written in format `1.1`,
  and an API that adds an operation moves `info.version` and leaves `format` alone.
- **OT-CAT-004 (closed uses).** The members, parents and operations of a catalog name closed generic uses
  (`Page<int32>`), and a generator emits the codecs of each of them. A library that other code calls with a use
  that no member or operation of this catalog names, directly or by closing a template (the catalog of a client library, a service whose callers pick
  the argument) has no way to say so, and two generators would emit different sets. `closedUses` lists those
  uses, so that every generator emits the codecs of exactly the closed uses the catalog names, the closed uses
  that closing them leads to, and these. An entry MUST be a type expression (section 5) that names a declared
  template with its arguments: a kind, a `list`, a `map`, a `nullable`, and the name of a type that is not a
  template are not closed uses (`invalid-closed-use`). An entry is checked as any type expression is, with no type
  parameter in scope and every fault under its own code: an undeclared name is `unknown-type`, a wrong number of
  arguments `arity-mismatch`, an abstract template `abstract-type-used`, a nesting of more than 64 levels
  `type-nesting-too-deep` (OT-CAT-053, also when closing the template makes a member nest that deep), and an
  argument that is a collection `generic-argument-is-collection` (OT-CAT-054). The entries MUST be unique (`duplicate-closed-use`) and ascending by the UTF-8 bytes of their
  text (`closed-use-order`); there are at most 1,024 of them and the key is absent, never empty (`schema`).
  `closedUses` is the minimal set: an entry MUST NOT be a closed use that the rest of the catalog already names or
  reaches (`redundant-closed-use`). It is named when a member, a `parent`, a parameter type, a `request` or a
  `response` holds it, as the whole expression or inside another (`Page<int32>` in `list<Page<int32>>` or as an
  argument); it is reached when closing a template that one of them names, or that another entry names, makes it
  (`Outer<int32>` with a member `Page<T>` reaches `Page<int32>`); and it is named or reached by another entry when
  that entry holds it or closes to it. Of two entries that reach each other (`Ping<int32>` and `Pong<int32>`, each
  with a member that names the other), the later one is redundant. So two producers of one API write one
  catalog, and a generator emits the codecs of the closed uses it finds in the catalog and of these entries, with the
  uses their closing leads to. The key changes no wire form and no other rule: a catalog without it is valid. (Point
  P50.)

The producer of a catalog that predates this specification wrote its API version in a top-level `version`
key, `"1.0"`, with another shape (nested type expressions, `properties`, `serializers`). The key is not in
this format, so a reader refuses it as an unknown key (`schema`, `/version`). `docs/design/catalog-findings.md`
lists the differences; the legacy producer is replaced at the single wire cut.

There is no `serializers` or `defaultSerializer` key. The two serializers are the envelope constants
`application/msgpack` and `application/json` of `protocol.md` section 3; an operation does not list them
and a catalog does not declare them (point P32).

## 3. Names

| Name | Pattern | Where |
| --- | --- | --- |
| type name | `^[A-Z][A-Za-z0-9]*$` | a `types[].name` |
| namespace | `^[A-Z][A-Za-z0-9]*(\.[A-Z][A-Za-z0-9]*)*$` | a `types[].namespace` of format `1.1` (OT-CAT-097) |
| type parameter | `^[A-Z][A-Za-z0-9]*$` | `parameters[]` of an object |
| wire name | `^[a-z][A-Za-z0-9]*$` | a member `name`, a union case `id` (OT-WIRE-527) |
| enum member name | `^[A-Za-z][A-Za-z0-9]*$` | an enum member `name`; never on a wire |
| service id, hub id | `^[a-z][a-z0-9]*(-[a-z0-9]+)*$` | `services[].id`, `hubs[].id` |
| operation name | `^[A-Z][A-Za-z0-9]*$` | an operation `name` |
| parameter name | `^[a-z][A-Za-z0-9]*$` | a path parameter `name` |
| role | `^[A-Za-z][A-Za-z0-9._-]*$` | `security.roles[]` when `roles` is an array (service, hub or operation) |

- **OT-CAT-010.** Every name MUST match its pattern (`invalid-type-name`, `invalid-member-name` for a wire
  name, `invalid-case-id` for a case id, `invalid-name` for the others). A type entry is identified by its
  namespace and its name in format `1.1` (OT-CAT-097) and by its name in format `1.0`; the number of its
  `parameters` is no part of the identity, so two entries of one identity are refused whatever their parameters
  or shape (`duplicate-type-name`). Both comparisons are exact and case-sensitive. Two names of one namespace
  (in format `1.0`: of one catalog) that differ only in ASCII case are refused too (`name-case-collision`): they
  would be one file on a case-insensitive file system and one identifier after the casing rules of a target
  language. The same holds for the member names of one
  enum and the operation names of one scope. Wire member names are exempt: they are compared exactly
  (OT-WIRE-526), and a generator changes only the first letter of one (section 10), so the only case-only
  difference a wire name can have is that first letter, which the pattern forbids; `aB` and `ab` stay two
  members (`vectors/generator-diagnostics.json`, the accepted case `names-by-bytes-not-by-case`: `AB` and
  `Ab` in C#). Everything else folds and collides (point P43); a type parameter MUST NOT equal the simple
  name of a declared type, in any namespace, or a kind name (`parameter-shadows-type`). The kind names and `list`, `map` and `nullable`
  are reserved by the grammar of section 5 and no pattern above matches them.

A wire name begins with a lowercase letter so that byte order is the same in UTF-8, UTF-16 and ASCII
(OT-WIRE-527). The names a generator derives from the catalog are in section 10.

### 3.1 Free text

A few strings of a catalog are text for people and no name: `info.title`, `$schema`, and every `description`,
`summary` and `obsolete` (of a type, a member, an enum member, a service, a hub, an operation and a path parameter),
and a string `clientDefault` (OT-CAT-110).
A generator writes them into comments and documentation. A character that ends a line turns the rest of a comment
into code (C# ends a line comment at CR, LF, U+0085, U+2028 and U+2029, Dart at CR and LF), and an invisible or
bidirectional control character hides code from the person who reviews generated files. A catalog is a build
artefact that is merged, edited by hand and taken from other producers, so these texts are checked where they enter
and no generator has to guess.

- **OT-CAT-011 (free text).** A free text MUST have at most 4,096 UTF-16 code units (`description`, `obsolete`) or at
  most 256 (`info.title`, `summary`, `$schema`), and it MUST NOT hold any of:
  - a control character (category Cc, U+0000 to U+001F and U+007F to U+009F) other than U+000A (line feed) and
    U+0009 (tab): so no CR, no NUL, no ESC and no U+0085 (next line);
  - U+2028 or U+2029 (categories Zl and Zp);
  - a format character (category Cf), except the two joiners in the places below: U+00AD, U+0600 to U+0605, U+061C,
    U+06DD, U+070F, U+0890 to U+0891, U+08E2,
    U+180E, U+200B to U+200F (zero-width and directional marks), U+202A to U+202E (bidirectional embeddings and
    overrides), U+2060 to U+2064 (word joiner and invisible operators), U+2066 to U+206F (bidirectional isolates and
    the deprecated controls), U+FEFF (byte order mark), U+FFF9 to U+FFFB, U+110BD, U+110CD, U+13430 to U+1343F,
    U+1BCA0 to U+1BCA3, U+1D173 to U+1D17A, U+E0001 and U+E0020 to U+E007F (tag characters);
  - a private-use code point (category Co: U+E000 to U+F8FF, U+F0000 to U+FFFFD and U+100000 to U+10FFFD) or a
    noncharacter (U+FDD0 to U+FDEF and the last two code points of every plane, U+FFFE, U+FFFF, U+1FFFE and so on);
  - a surrogate code unit that has no partner (a lone surrogate); a pair is one code point and is allowed.

  U+200C (the zero-width non-joiner) and U+200D (the zero-width joiner) are format characters that a script needs and
  that a person can read, and they are allowed in exactly these places (point P117), in every free text, a string
  `clientDefault` included, and refused in every other place with the same finding:
  - U+200C and U+200D directly after a virama (a code point with the canonical combining class 9: the sign that
    ends a consonant in Devanagari, Bengali, Tamil and the other Indic scripts, and in Khmer, Myanmar and the other
    scripts of that kind), where the first stops a conjunct and the second asks for a half form;
  - U+200C between two code points that join in a cursive script (Arabic, as Persian, Urdu and Kurdish write it,
    Syriac, N'Ko, Mongolian and the others whose joining type `DerivedJoiningType.txt` gives): the one before it joins
    to the next letter (joining type left or dual) and the one after it to the previous letter (joining type right or
    dual), with no other code point between them, a mark included;
  - U+200D inside an emoji sequence (UAX 29, rule GB11): after an emoji (Extended_Pictographic) that is followed by any number of emoji
    modifiers (U+1F3FB to U+1F3FF) and emoji variation selectors (U+FE0F), in any order, and directly before an emoji.

  So `a<U+200D>b`, a joiner at the start of a text, a joiner at its end that does not follow a virama, two joiners in a row (after a virama too), a non-joiner between Latin
  letters and a joiner between an emoji and a letter are refused. The sets are the lists of
  `spec/free-text-joiners.json` (Unicode 17.0, with the source and the licence named in the file), and
  `conformance/catalog/joiners.catalog.json` holds descriptions that are accepted and
  `refusals.json` the cases `invalid-text.joiner-*` that are refused.

  `info.title`, `$schema` and `summary` are one line, so U+000A is refused in them too. A reader reports the first
  fault of a field once, as `invalid-text` at the pointer of the field. A lone surrogate in any other string of the
  catalog, a name or an id included, is refused the same way (`invalid-text` at its pointer, before any other rule is
  read), and one in a member name is not text either: the document is not JSON for this format (`schema` at the
  document, as for any text that is not JSON).
  The code points are those of Unicode 17.0; a later version that adds a format character adds it here in a
  minor format version, and a code point that is unassigned is not refused, because its category depends on the
  Unicode version of the reader.

  A string `clientDefault` is free text under this rule. Its cap is 256 UTF-16 code units, the cap of a one-line
  field (`info.title`, `summary`, `$schema`), not the 4,096 of a comment: the generator writes the value as one
  string literal, so the comment-block cap does not fit. Every control character is refused, U+0009 and U+000A
  included, which a `description` may hold. The other refusals of this rule apply. The finding is `invalid-text`
  at the member's `clientDefault`. Quotes, backslashes, `$`, braces and non-ASCII text are ordinary characters
  and are allowed; the generator escapes them when it writes the literal
  (`docs/design/generator-requirements.md`). `Draft.literal` of
  `conformance/catalog/client-defaults.catalog.json` is that text.

- **OT-CAT-012 (pattern text).** Every pattern of this specification and of `catalog.schema.json` is matched as a
  JSON Schema 2020-12 `pattern` is: an ECMA-262 regular expression where `^` and `$` are the start and the end of
  the whole text, so a value that ends in a line feed does not match, and `[0-9]` is the ten ASCII digits and no
  other digit. A reader whose regular-expression engine reads `$` or a digit class otherwise MUST still give these
  answers (`conformance/catalog/refusals.json`: the cases `*.ends-in-a-line-feed`, and
  `schema.format-with-a-non-ascii-digit`, which pins the answer and is refused by an engine of either reading).

A generator writes a text into a comment one comment line per line feed of the text, and writes a text of one line on
one line. No character that can end or hide a comment is left, so the text cannot leave the comment, but what the
comment is written in still decides what else a generator does. The `///` documentation of C# is XML: a C# generator
writes `&`, `<` and `>` as `&amp;`, `&lt;` and `&gt;` (and `"` and `'` as `&quot;` and `&apos;` inside an attribute
value), because a description such as `x</summary><remarks>y`, `<include file='...' path='*'/>` or `a < b` would
otherwise restructure the documentation, make the compiler read a file of the build machine into it, or give CS1570
(badly formed XML), which is an error under warnings as errors. A Dart generator writes the text as it is after `///`:
a Dart documentation comment is no XML. `Tick` of `conformance/catalog/rich.catalog.json` has a description with
these characters, as the input of that test. The limits are the size
of a comment block a person reads (4,096 code units are about fifty lines of eighty) and of a header or a list entry
(256), and they bound the size of the generated documentation by the size of the catalog (point P45).

## 4. Type entries

`types[]` holds three entry kinds, told apart by `entry`: `object`, `enum` and `union`. Entries are
unordered; a producer SHOULD write them ascending by the UTF-8 bytes of the name, in format `1.1` of the
namespace and then of the name (OT-CAT-097), so that a merge and a drift comparison see a stable file. There are
no alias entries: a second name for a type would be a second
form (design lock D10). There is no entry per closed generic (section 4.4), and none for an interface or
a constraint (point P34).

In format `1.1` every entry also has a `namespace`, and every place that names a declared type writes its
qualified name (OT-CAT-097). The examples of this section are in format `1.0`; in format `1.1` the entry below
is `{ "namespace": "Contracts.Items", "name": "Leaf", "entry": "object", "parent": "Contracts.Items.Mid", ... }`.

- **OT-CAT-097 (namespaces).** In format `1.1` every object, enum and union entry MUST have a `namespace`: segments
  that each begin with a capital letter and hold letters and digits, joined by dots (`invalid-name`), at most 256
  characters in all (`schema`). There is no global or empty namespace. A catalog of format `1.0` MUST NOT have the
  key (`schema`). The **qualified name** of a type is its namespace, a dot and its `name`, and the `name` stays a
  simple name with no dot (`invalid-type-name`). Every reference to a declared type, in a member type, a `parent`,
  a case `type`, `record.type`, `record.patch`, a parameter type, a `request`, a `response`, a `closedUses` entry
  and a generic argument, MUST be its qualified name, also from a type of the same namespace: there is no short form,
  so a reference has one spelling and means the same everywhere. A qualified name therefore has a dot, a kind, a
  constructor and a type parameter have none, and an undotted name that is no kind, constructor or type parameter in
  scope is `unknown-type`. The identity of a type is its namespace and its name, compared exactly, and the number of
  its parameters is no part of it: a name is declared once in a namespace (`duplicate-type-name`), and the same name
  in another namespace is another type. Two namespaces, or two prefixes of namespaces, that differ only in ASCII case
  are refused (`name-case-collision`, at the `namespace` of the first entry, in document order, of the later
  spelling). Each clashing spelling is reported once, and an entry gets at most one `name-case-collision` finding,
  at its shortest clashing prefix. A type whose qualified name is a namespace or a prefix of one, ignoring case, is refused
  (`generated-name-collision`, at its `name`): `Contracts.Items` cannot be both a type and a namespace in a
  generated language. The rules that keep a generated identifier legal judge the simple name: `reserved-type-name`,
  `reserved-word` for `Function`, `member-named-as-its-type`, `parameter-shadows-type`, the id of a union case and
  the collision with a generated client name (OT-CAT-091). The code of a malformed reference follows the place
  that holds it. In format `1.0` a dot in a reference is refused by the schema: `invalid-type-name` at a union case
  `type`, at `record.type` and at `record.patch`, which hold a type name, and `schema` at a member `type`, a
  `parent`, a parameter `type`, a `request`, a `response` and a `closedUses` entry, which hold a type expression.
  In format `1.1` a union case `type`, a `record.type` or a `record.patch` that does not match the pattern of a
  namespace (section 3), the whole text (OT-CAT-012), is `invalid-type-name`. At a place that holds a type
  expression, a name with a dot that is not segments joined by dots, each beginning with a capital letter, is
  `invalid-type-expression`, and a character outside the characters of an expression, a line feed included, is
  `schema`.

Every entry and every member MAY carry `description` (a non-empty string) and `obsolete` (a non-empty
string, the message that names the replacement; present exactly when the thing is obsolete). Neither
changes a wire form.

### 4.1 `object`

```json
{
  "name": "Leaf",
  "entry": "object",
  "parent": "Mid",
  "members": [
    { "name": "title", "type": "string", "position": 5 },
    { "name": "zoom", "type": "nullable<int32>", "order": 1, "position": 3 }
  ]
}
```

| Key | Rule |
| --- | --- |
| `name`, `entry` | required; `entry` is `"object"` |
| `parent` | optional type expression naming an abstract object type, or a union (a closed generic with arguments is allowed) |
| `parameters` | optional non-empty array of unique type parameter names: the type is a generic template |
| `abstract` | optional, `true` only: the type is a base and no value of it exists; required of every type that another type names as `parent` |
| `members` | required array of the members this type declares itself, in any order; may be empty |

A member is `{ name, type, position, order?, description?, obsolete?, clientDefault? }`:

- `name` is a wire name; `type` is a type expression (section 5); `position` is an integer of at least 0;
  `order` is an integer of at least 0.
- A member is always written: there is no optional member and no default on the wire or on read
  (OT-WIRE-551, 552). A member is nullable only when its type expression is `nullable<...>`; the catalog
  carries no second flag and no `required` flag, because every member is required on the wire.
- `clientDefault`, when present, is the constant a generated client uses when its caller omits the member
  (OT-CAT-110, OT-CAT-111). The key is the marker. A member without it has no client default, and nothing
  is inferred from the member being new: the catalog has no release notion. The value is not a default on
  the wire and not a default a reader applies.
- **OT-CAT-110 (client default).** `clientDefault` is a key of a member of an object or of a union. It is
  legal only on an eligible slot of an object that is not a case of a union. A member a union declares, and
  a member a union case declares, are refused with `client-default-ineligible` and the value is not judged
  further: callers construct the case, not the union, and the case constructor takes a union member as
  `required super.`, so a default on either stops before the call site. The value is one constant in that
  member's own slot JSON form, stored bare: a JSON boolean for `boolean`; a canonical integer in the range
  of the kind for `int8`, `int16`, `int32`, `int64`, `int128`, `uint8`, `uint16`, `uint32`, `uint64` and
  `uint128`; the underlying integer of a plain `enum`, never the member's name and never `flags`; a JSON
  string for `string`, the empty string included; or, for a `nullable` of one of those, that same form or
  JSON null. A `flags` member is `client-default-ineligible` in v1: a flags combination has no public
  constant the generated DTO can name as a default. A plain enum value MUST be one of the declared values.
  The generator emits that member as an identifier, Dart `Type.caseName` and the C# initializer, not the
  integer. A string value is free text under OT-CAT-011, with the 256 cap and with every control character
  refused; a text fault is `invalid-text` at this key. The type name, the enum member name and the wire
  member name written beside the default are identifiers (OT-CAT-010). A generator emits them as identifiers
  and never pastes them into a literal. A lone surrogate in any of them is already `invalid-text`. No other
  slot carries the key: not `flags`, not a `list`, a `map`, an object, a union, a closed generic, a type
  parameter, `decimal32`, `decimal64`, `decimal128`, `binary16`, `binary32`, `binary64`, `binary128`,
  `bytes`, `uuid`, `uri`, `datetime`, `date`, `time`, `duration` or `json`, and not a `nullable` of one of those,
  and not a member of a union or of a union case. The key is not a key of an enum member; a document that puts it
  on one is `schema`. The catalog writer and a catalog checker both refuse a marker that is not one
  constant of the slot, and they do not write the key: `client-default-ineligible` when the slot cannot
  carry one, and the value is not judged further; `client-default-not-constant` when the value is a JSON
  array or a JSON object; `client-default-missing` when the value is null and the member is not nullable,
  which is a marker with no constant; `client-default-kind` when the JSON type is not the slot's form;
  `client-default-range` when an integer, a plain enum's underlying integer included, is outside the
  kind's range; `client-default-undeclared` when a plain enum integer is inside the range and is not a declared
  value. The finding is at the member's `clientDefault`. The key changes no wire fact, and OT-WIRE-551
  and OT-WIRE-552 stay as they are: the writer always writes the member, and when a generated client
  caller omits it the writer writes this constant; a reader still requires the member and refuses a frame
  that omits it. There is no optional member and no default on read. Adding a member is still a new major
  (OT-CAT-100). The key does not relax that rule.
- **OT-CAT-111 (request-only).** A `clientDefault` is allowed only on a type reachable from a request and
  not reachable from a read. A type a read reaches is refused with `client-default-on-read` and not also
  with `client-default-not-request`: a default on a type the client also reads would hide a missing
  member. A type neither side reaches is refused with `client-default-not-request`. Reachable means a
  declared object or union name, not a separate closed instantiation. A template is reached when any
  closed use of it is reached, and the member is judged once on that name, so a template used as a
  request and also as a response is `client-default-on-read`. The input roots, walked into the request
  set, are the `request` and each entry of `parameters` of an operation whose shape is `unary`,
  `server-stream`, `client-stream`, `duplex`, `file-download` or `file-upload`, and `record.patch`. The read roots, walked into the read
  set, are the `response` of every operation, a push included; the `request` and each entry of
  `parameters` of a push, because the client sends nothing on a push (OT-SES-611) and that request is not
  an input; `record.type`; and every entry of `closedUses`. The catalog has no event list. An event the
  client reads is a response, a push payload, or a type those reach, and no name is inferred.
  `closedUses` carries no direction, so every entry is a read root and nothing is inferred. A catalog
  that later needs a request-only closed use adds a direction on that entry. Until then a closed use
  does not make a type request-only. The walk is the same for both sets. A value walk of an object adds
  its name, value-walks each member type after substituting the type arguments of that use, and
  parent-walks its parent. A value walk of a union adds its name, value-walks its members and value-walks
  every case. A parent walk of a union adds its name and value-walks its members, and does not walk the
  other cases. A `clientDefault` on a union's own member, or on a case's own member, is
  `client-default-ineligible` even when that name is request-only (OT-CAT-110). The walk still classifies
  the name, so a case a read reaches is also `client-default-on-read`. A `list`, a `map` and a `nullable`
  value-walk their inner type. A kind and an enum stop. An unknown name, a use that names a type that is not declared, a bare type parameter and a
  member type that does not parse stop, and the other rules report those. A type is expanded once per
  set as a value, and a union once more per set as a parent, so a cycle ends: a declared type, and a closed use
  of a template counted once for the whole catalog (OT-CAT-022), is expanded once per set, so the work of the
  walk is bounded by the types, their members and the closed uses, it has no count of steps and no depth limit
  of its own, and the depth to which types name types costs no stack. It makes no closed use of its own: it walks the
  closed members that OT-CAT-022 made, so it has the limits of OT-CAT-022 and no others. When it reaches a closed use
  that OT-CAT-022 refuses (a closed use or a closed member of more than 1,024 parts, the 16,385th closed use, or closed
  members past 1,048,576 parts in all) or did not close, it stops, and if the catalog has any `clientDefault` the checker treats every such member as reachable
  from a read (`client-default-on-read`); the one `generic-instantiation-limit` is the finding of OT-CAT-022, and the
  walk adds none. A catalog
  checker decides each marked member from those two sets and from nothing else: the read set, then the
  request set, then neither.

An object lists only its own members. A type with a `parent` also has the members of every ancestor, and its
wire members are the members of the whole chain in the order of OT-WIRE-523.

- **OT-CAT-020 (order and position).** The `order` of two members of one type MUST differ
  (`duplicate-order`). A wire name MUST NOT occur twice in a chain, hiding a base member included
  (`duplicate-member-name`). The `position` of every member MUST be the rank of its sort key among all the
  members of the type, every level included (OT-WIRE-523, 524): the positions of the members of a chain
  are exactly 0 to N - 1, and the members of a base type keep the positions they have in every descendant
  (`invalid-position`). A reader of a catalog reads `position` and never computes it; it refuses a catalog
  whose positions differ from the ranks. `order` is a sort key, not an index.
- **OT-CAT-021 (inheritance).** `parent` MUST name a declared object type or a union with matching arity
  (`unknown-type`, `parent-not-object`, `arity-mismatch`), and the chain MUST NOT contain a cycle
  (`parent-cycle`), and a type MUST NOT have more than 64 ancestors (`parent-chain-too-deep`, at the `parent` of the type with
  65 ancestors, the first over the limit of its chain, so a chain is reported once). The limit is that of OT-CAT-053
  and of a value, because a generator writes the members of the whole chain into each leaf type, so the output grows
  with the leaves times the chain (point P125). A type named as a `parent` MUST be abstract, a union being abstract by nature
  (`parent-not-abstract`): a slot of a concrete base type that holds a subtype would be written with the
  base's members and silently drop the subtype's, and a generated record that is neither sealed nor an
  abstract base cannot be expressed by the generators (S2 refuses it as `not-sealed`). A value is therefore
  always of a sealed type; polymorphism is a union. The members of an abstract type are a prefix of the
  members of every subtype. An abstract type MUST NOT be named in a type expression, except as a `parent`
  (`abstract-type-used`).
- **OT-CAT-022 (generic templates).** A type with `parameters` is a template. A type parameter is a bare name
  in the type expressions of its own members and of its own `parent` arguments, takes no arguments, and
  stands for any type expression of its use site. Positions never depend on an argument (OT-WIRE-522).
  Parameter names MUST be unique (`duplicate-parameter`). A template named without its arguments, or a
  non-generic type named with arguments, is an arity mismatch (`arity-mismatch`). A template MAY name itself,
  directly or through other templates, only with its own parameters, each bare and in order (regular
  recursion: `Chain<T>` names `Chain<T>`). A template that names itself or a template on a path back to it
  with other arguments (`Node<T>` naming `Node<list<T>>`) has no finite set of closed types and is refused
  (`non-regular-generic`). A *closed use* is a template named with all its arguments, as a type expression, none of them a type parameter:
  two closed uses are one when their texts are equal. A use inside a template that still names a type parameter
  (`A02<W1<T>>` in the members of `A01<T>`) is no closed use: it is closed when a closed use of its template is, and it
  is not counted. A check and a generator count every closed use once for the whole catalog, wherever it is written (a
  member, a `parent`, a `request`, a `response`, a parameter or a `closedUses` entry, any number of times) and every
  closed use that closing a template reaches, the arguments of the closed members included; closing a closed use again
  adds nothing, costs nothing and reports nothing. Three limits bound every check, and they are the only budget of a
  catalog: it MUST NOT have more than 16,384 distinct closed uses; a closed use, and each closed member of a closed use (the
  member type or the parent of its template with the arguments in place), MUST NOT have more than 1,024 parts (a part
  is a name, a kind, `list`, `map` or `nullable`), a member counted before it is built; and the closed members of all the closed uses
  together MUST NOT have more than 1,048,576 parts. A check or a generator refuses a catalog that passes one of them
  (`generic-instantiation-limit`, once, at the type expression whose closing first reaches the limit, in the order
  `/types`, then `/services`, then `/closedUses`, depth first in member order), closes nothing that passes the second,
  and stops closing at the use that passes the first or the third. Every other work of a check is bounded by the
  size of the catalog and these three numbers, and a catalog of any number of types that keeps within them is never
  refused for the work of a check. A reader keys what it keeps of a closed use by its structure and never by its text,
  which can be millions of characters long when each of 1,000 arguments is a name of 4,000 characters. A type expression nests at
  most 64 levels (OT-CAT-053) and a reader of expressions MUST refuse one that nests more than 130 syntactic levels
  (`type-nesting-too-deep`) before it builds it. A syntactic level is a constructor (`nullable<`, `list<`, `map<`, a
  closed generic `Name<`) or the kind or bare name at the end of one path of the text, counted along the deepest path
  (`G<list<int32>,list<int32>>` has 3 syntactic levels, as OT-CAT-053 counts its levels), so the most that a valid
  expression has is 130: the 64 levels that count (OT-CAT-053) with a `nullable` around each of them and around the
  innermost kind (64 + 65 + 1). The 64 of OT-CAT-053 is the unit of the nesting of a value, the 130 is the unit of the
  text, and an expression that the second lets through and the first refuses (65 `list` levels with 64 `nullable`
  between them are 130 syntactic levels) is refused by OT-CAT-053 after it is built. (Points P90 and P130.)
- **OT-CAT-023 (finite values).** A type MUST have at least one finite value: an object whose non-nullable
  members, outside lists, maps and nullable slots, lead back to the object itself has none
  (`uninhabitable-type`). A union has a value when one of its cases has. The check judges a generic once, as written, taking each type
  parameter for a type that has a finite value; a use of it also needs the argument of each parameter that the generic
  requires, which a generic that names another generic requires too. So `Tree` with a member `Page<Tree>` has the
  finite value whose list is empty, `Bad` with a member `Box<Bad>`, `Box<T>` holding a `T`, has none, and neither has
  `Loop<T>` with a member `Box<Loop<T>>`. The check closes no use and has no budget of its own. The check judges every type of the catalog except what another rule has refused at its
  own place, which it takes to have a value: a template refused as `non-regular-generic` is not followed (a limit of OT-CAT-022 refuses a use, never a template, and the
  check closes none), and a name, an arity or a `parent` that `unknown-type`, `arity-mismatch` or
  `parent-cycle` refuses is not followed. So the findings of OT-CAT-022 and of the rules that refuse a name stand
  next to the `uninhabitable-type` findings of the rest of the catalog, and none of them adds or removes one. A
  union is reported once, when none of its cases has a value; a case whose own members need that case, or need
  its union, does not have one. `conformance/catalog/finite-unions.catalog.json` is a union with one case that has a value and
  one that needs the union, which is accepted; the cases `uninhabitable-type.union-*` of `refusals.json` are a union
  whose cases need each other, whose only case needs its union, and whose own member needs its case.

### 4.2 `enum`

```json
{
  "name": "Permission",
  "entry": "enum",
  "underlying": "uint8",
  "flags": true,
  "members": [
    { "name": "read", "value": 1 },
    { "name": "write", "value": 2 }
  ]
}
```

| Key | Rule |
| --- | --- |
| `underlying` | required, one of `int8`, `int16`, `int32`, `int64`, `uint8`, `uint16`, `uint32`, `uint64` |
| `flags` | optional, `true` only: the kind is `flags` (OT-WIRE-501); otherwise `enum` (OT-WIRE-500) |
| `members` | required non-empty array of `{ name, value, description?, obsolete? }`, any order |

A `value` is a JSON integer, never text, and is read losslessly (section 1): `Mask64.all` is 18446744073709551615
and `Mask64.high` 9223372036854775808, and two values that are one double apart are two values.

- **OT-CAT-030.** Member names MUST be unique, also under ASCII case folding (`duplicate-enum-name`,
  `name-case-collision`), and values MUST be unique (`duplicate-enum-value`). Every value MUST lie in the range of `underlying` (`enum-value-range`). In a
  `flags` enum every value MUST be at least 0 (`flags-negative-value`); the mask of OT-WIRE-501 is the OR of
  the declared values, and a declared value of 0 is legal. The `underlying` kind is explicit: a catalog
  holds no default.

A wire value of an `enum` that is not a declared value is refused (`undeclared-enum`). A wire value of a `flags` type
is refused when it has a bit outside the mask (`flags-mask`); a combination of declared bits is valid even when no
member has that exact value. Both are wire rules, not catalog rules. (Point P54.)

### 4.3 `union`

```json
{
  "name": "Event",
  "entry": "union",
  "members": [
    { "name": "source", "type": "uuid", "order": 0, "position": 0 },
    { "name": "at", "type": "datetime", "position": 1 }
  ],
  "cases": [
    { "id": "started", "type": "Started", "tag": 0 },
    { "id": "stopped", "type": "Stopped", "tag": 1 }
  ]
}
```

A union entry is the abstract base of its cases (it is the abstract base record of a C# contract): one entry
with one name. `members` is optional and is the first level of every case, with positions and orders as for an
object; `cases` is a required non-empty array of `{ id, type, tag }`, written ascending by `tag`. `id` is a
wire name, `type` the name of a case type.

- **OT-CAT-040.** `tag` MUST be the 0-based rank of `id` among the case ids ordered by their UTF-8 bytes
  (OT-WIRE-530), so the tags of a union are exactly 0 to N - 1 (`union-tag`) and the cases are listed in tag
  order (`case-order`). Case ids MUST be unique (`duplicate-case-id`) and so MUST case types
  (`duplicate-case-type`). A case type MUST be a declared, concrete, non-generic object type
  (`unknown-type`, `case-not-object`). The `id` of a case MUST be its case type's `name`, the simple name in
  format `1.1`, with the first letter
  lowered, as every C# generator derives it (`case-id-not-type-name`); the tag is the rank of that id. A union
  MUST NOT be a case of a union: a case type names an object. Every case type MUST have the union in its
  parent chain, whether or not the union declares `members` (`union-case-not-derived`): the union is the
  abstract base of its cases (a C# abstract record with `[KnownType]` cases, a Dart sealed class with
  subclasses: the `union` row of `slots.json`), and a case whose parent is an unrelated abstract object cannot
  be that. Every concrete type that has a union in its parent chain MUST be one of its cases
  (`union-subtype-not-case`), or a slot of the union that holds it has no tag to write. A type is a case of at
  most one union (`case-of-two-unions`): it has one parent. A case type is concrete and therefore never a
  `parent`.

On the wire a value of a union is `[tag, members...]` on MessagePack and `{ "$type": id, ... }` on JSON
(OT-WIRE-530). The members of the union's base level come first, then the case type's own: they are the members of
the case type's whole chain, in the order of OT-WIRE-523.

### 4.4 Generics: templates and closed uses

A generic is declared once, as an `object` with `parameters`, and used by type expressions that close it:
`Page<int32>`, `Page<Item>`. No entry exists for a closed use. A generator derives one closed type
per distinct closed expression (OT-WIRE-522: it is written as the object it denotes, its positions are the
template's). Closing a template substitutes the arguments into the member types and MUST NOT make a
member type invalid: the closed member type nests at most 64 levels (`type-nesting-too-deep`, OT-CAT-053). The
other faults a substitution could make cannot occur, because they are refused where they would come from: an
argument is never a collection (OT-CAT-054), so no closed member is a collection that a type parameter chose; a
`nullable` never wraps a type parameter (OT-CAT-055), so closing makes no `nullable<nullable<T>>` and no
`nullable<json>`; and a map key is `string` or `uuid`, never a type parameter (OT-CAT-051). There is no
constraint on a type parameter (point P34).
A closed generic is an object whose members a generator freezes (design lock D21): a `list`, a `map` and `bytes` it
holds are copied into unmodifiable values when the value is built. A member typed by a type parameter is not a
collection when the generator writes the template, so it cannot be frozen there, and an argument that is a
collection would put a mutable collection in the value. A collection that a generic must carry is wrapped in an
object type (`Page<ItemIds>` with `ItemIds` an object that has the list), which the generator freezes as it freezes
every object (point P48).

## 5. Type expressions

```text
type      = kind / list / map / nullable / named
kind      = "int8" / "int16" / "int32" / "int64" / "int128"
          / "uint8" / "uint16" / "uint32" / "uint64" / "uint128"
          / "binary16" / "binary32" / "binary64" / "binary128"
          / "decimal32" / "decimal64" / "decimal128"
          / "boolean" / "string" / "bytes" / "uuid" / "uri"
          / "datetime" / "date" / "time" / "duration" / "json"
list      = "list<" type ">"
map       = "map<" type ">" / "map<uuid," type ">"
nullable  = "nullable<" type ">"
named     = qualified [ "<" type *( "," type ) ">" ]
qualified = segment *( "." segment )
segment   = [A-Z] *[A-Za-z0-9]
```

This is the slot-expression grammar of `vectors/README.md`, with no space anywhere. A name with a dot is a
qualified name of format `1.1` (OT-CAT-097); a catalog of format `1.0` has no dot in an expression (`schema`).
The text is the only
form: `map<string,V>` is refused, because the key kind `string` is written by leaving the key out
(`non-canonical-type-expression`).

| Slot kind (`slots.json`) | Appears as |
| --- | --- |
| the 27 kinds `int8` to `int128`, `uint8` to `uint128`, `binary16` to `binary128`, `decimal32` to `decimal128`, `boolean`, `string`, `bytes`, `uuid`, `uri`, `datetime`, `date`, `time`, `duration`, `json` | the kind's own name |
| `list` | `list<T>` |
| `map` | `map<V>` (string keys) or `map<uuid,V>` (uuid keys) |
| `nullable` | `nullable<T>` |
| `ref` | the name of an `object` entry that is not generic |
| `generic` | the name of a template with its arguments: `Page<int32>` |
| `union` | the name of a `union` entry |
| `enum` | the name of an `enum` entry without `flags` |
| `flags` | the name of an `enum` entry with `flags: true` |

- **OT-CAT-050.** A type expression MUST parse under the grammar (`invalid-type-expression`), name only a
  kind, a constructor, a declared type or a type parameter of the enclosing template (`unknown-type`), and
  give the arguments the arity of the named type: `list`, `nullable` and `map` one (`map` two with a uuid
  key), a template its parameter count, every other type none (`arity-mismatch`). A name that spells a
  CLR-only or legacy kind is refused with its replacement (`banned-kind`): `money` and `decimal` (use
  `decimal128`), `f16`, `f32`, `f64`, `f128` (`binary16`, `binary32`, `binary64`, `binary128`), `set` (a
  `list`), `integer`, `number`, `int`, `long`, `short`, `byte`, `bool`, `float`, `double`, `char`,
  `object`, `dynamic`, `Guid`, `DateTime`, `DateTimeOffset`, `TimeSpan` and `Decimal`.
- **OT-CAT-051.** `nullable` does not nest (OT-WIRE-550: `nested-nullable`), and `nullable<json>` is refused
  because a `json` slot holds null itself (OT-WIRE-007; `redundant-nullable`). A map key is `string`
  (written by omission) or `uuid`; any other key, a type parameter included, is refused
  (OT-WIRE-514; `invalid-map-key`). A `uuid` is the kind `uuid` in every position (OT-WIRE-407); a catalog
  has no way to write a uuid as text, and a generator holds the strong type of its language. A `nullable` of a type
  parameter is refused too (OT-CAT-055).
- **OT-CAT-052.** A type expression longer than 4,096 characters is refused (`schema`): every member type, `parent`,
  `request`, `response`, parameter type and entry of `closedUses` is held to it by the schema.
- **OT-CAT-053 (nesting).** A type expression MUST NOT nest deeper than 64 levels (`type-nesting-too-deep`), the depth
  limit of a value (OT-WIRE-600 to 604: a reader refuses the 65th level of a value and a writer never writes it). The
  nesting of an expression is counted on its text: a kind and a bare name nest 0 levels, `nullable<T>` nests as `T`
  (a `nullable` is not a container), and `list<T>`, `map<V>`, `map<uuid,V>` and a closed generic `Name<A,...>` nest
  1 level more than the deepest of their arguments; so `list<list<int32>>` nests 2 levels and `Page<Page<int32>>`
  nests 2. This count of the text is the rule, and no estimate of the depth of a value: it never counts the object that holds
  a member or the frame that holds a response, and a template adds a level at every use, also when it never uses
  its parameter (`Ph<T>` with no member of type `T`, used as `Ph<Ph<...>>` 65 times, is refused although each value of
  it is one object deep). The reason is the generator: it spells the full type at every level, so the output grows with
  the nesting of the text, and for a list or a map of 65 levels no wire value can fill the innermost slot. The check applies to every type expression (member types, `parent`, `request`, `response`, parameter
  types and `closedUses`) and to the expression that closing a template makes of a member type, so `Wrap<A>` whose
  member is a `list<list<T>>` is refused when the closed generic `A` nests 63 levels, at the use. A value that is deeper than 64 levels
  because its objects nest (a `Tree`) is a wire fault of OT-WIRE-600, never a catalog fault. The most that a valid
  expression has is 130 syntactic levels, counted as OT-CAT-022 states. (Points P46 and P130.)
- **OT-CAT-054 (generic arguments).** A type argument of a closed generic MUST NOT be a collection: a `list`, a `map`,
  `bytes`, or a `nullable` of one of them (`generic-argument-is-collection`). The rule applies to every closed
  use, wherever it is written: a member type, a `parent`, a `request`, a `response` and an entry of `closedUses`,
  inside a `list` or another closed use as well. A generated DTO owns its collections and freezes them (D21), and in
  C# and in Dart a member whose type is a type parameter cannot be frozen where the template is written, so
  `Page<list<uuid>>` would hold a mutable list that the generator never saw. `Page<IdList>` with an object type
  `IdList` that has a `list<uuid>` member is the form (point P48). An argument that is a closed generic, an object, an
  enum, a union, `json` or any other kind is allowed, and so is a `nullable` of those (`Page<nullable<int32>>`): the
  generator emits the nullable of a scalar as the language does.
- **OT-CAT-055 (nullable type parameter).** A `nullable` MUST NOT wrap a bare type parameter (`nullable-type-parameter`):
  `nullable<T>` inside a template is refused wherever it occurs, also inside a `list`, a `map` or another closed
  use. In C# an unconstrained `T?` is no `Nullable<T>` for a value type, so a generated `Box<int>` with a `T?` member
  could not hold a null; a nullable argument says so itself (`Box<nullable<int32>>` makes the member of type `T` a
  nullable). A `nullable` of a closed generic that is built from the parameter is allowed (`nullable<Chain<T>>`), and
  so is a `nullable` of a type with a name (`nullable<Item>`) (point P49).

## 6. Wire facts the catalog implies

These are consequences of the slot table and the wire rules; a generator MUST NOT read them from anywhere
else.

- Every member of an object is written, in position order (OT-WIRE-520, 525); a `nullable` member holds
  null as `c0` or `null`. There is no optional member. A `clientDefault` is not an absent member: a
  generated client that omits it still has the member written as that constant, and a reader still
  refuses a frame that omits the member (OT-CAT-110, OT-WIRE-551, 552).
- The MessagePack form of an object is an array of exactly N items, N being the number of members of the
  whole chain; the JSON form is an object in the same order (D17, D19).
- A closed generic and a case of a union are objects like any other. A union's tag is `tag`.
- An enum is its integer in the form of `underlying`; `flags` is the same with a mask.
- A `uuid` is a `Guid` in C# and a `UuidValue` in Dart wherever it occurs: member, parameter, request,
  response, list element, map key or map value (D20, OT-WIRE-407). It is never a string. The catalog says
  `uuid`, and nothing in it can say otherwise.
- A `uri` is the URI type of the language (the `languages` column of `slots.json`, a `System.Uri` in C#) holding
  the text it was read from, and it is written as that text, never as a normalized form (OT-WIRE-420 to
  422). Its text is an absolute RFC 3986 URI with an authority (`scheme://host`, a scheme of 2 to 64 characters, seven scheme names excluded) of at most 8,192 bytes; `mailto:`, `urn:` and the like are a `string`. Its OpenAPI schema is a `string` with
  `format: uri`, the exact `pattern` of the grammar (ECMA-262, tested against the vectors) and `maxLength: 8192`; the body of a REST request or response is the strict
  JSON form like any other (`session.md` section 10.3). It is never a path parameter and never a map key.
- Every DTO a generator builds is an immutable value (D21, OT-WIRE-408). Immutability is a generator rule,
  not a catalog field: no key of the catalog switches it.

## 7. Operations

An operation is one call. It lives in a service (a literal, non-hub endpoint) or in a hub of a service.

```json
{
  "name": "GetNote",
  "pattern": "{id}",
  "shape": "unary",
  "method": "GET",
  "transports": ["rest", "websocket", "webtransport"],
  "parameters": [ { "name": "id", "type": "uuid" } ],
  "response": "Note",
  "problems": [401, 404]
}
```

| Key | Rule |
| --- | --- |
| `name` | required operation name; unique within its hub, or within the service's own operations |
| `pattern` | required string, may be empty (exactly the parent path); a path pattern (section 8.1) |
| `shape` | required: `unary`, `server-stream`, `client-stream`, `duplex` or `push`; in format `1.1` also `file-download` or `file-upload` (OT-CAT-065, OT-CAT-066) |
| `method` | present exactly when `rest` is listed: `GET`, `DELETE`, `POST` or `PATCH`, uppercase; no other (OT-CAT-060) |
| `transports` | required non-empty array, unique, ascending: a subset of `rest`, `websocket`, `webtransport` |
| `parameters` | required array of path parameters `{ name, type, description? }`; empty when the path has no braces |
| `request` | optional type expression: the body of a unary POST or PATCH, the frame type the client sends on a stream; a `push` has none (OT-CAT-060) |
| `response` | type expression: the body of a unary call, the frame type the server sends on a stream; required, except that a `file-download` has none (OT-CAT-065) |
| `file` | required on `file-download` and `file-upload`, absent on every other shape (OT-CAT-065 to 069) |
| `problems` | required array of unique HTTP status integers from the vocabulary of OT-CAT-063, ascending; may be empty |
| `security` | optional `{ roles: [role...] \| null }`: overrides the parent's `security` (section 8.2); `null` is anonymous, `[]` is deny-all, absent inherits |
| `summary`, `description`, `obsolete` | optional |

The REST projection and the OpenAPI document of an operation are not defined here. They are `session.md` section 10,
and a generator or an emitter takes from it, and does not invent: which operations have a route (10.1), the URL text of
a path parameter and its percent-encoding (10.2), the media types of a body and of a stream (10.3), the success status
and the problem statuses, and how 405 is documented (10.4 and 10.7).

`shape` follows `protocol.md` section 5; the two file shapes are format `1.1` (design lock D22), and a catalog of format `1.0` that holds one, or a `file` key, is refused (`schema`). `push` is the server-initiated shape, and a server-to-client call of a
hub is a `push` operation (point P36); `datagram` is not in the catalog (point P39). The per-connection client
channel that carries those calls is protocol (`protocol.md` section 6), not an operation of the catalog.

- **OT-CAT-060 (request, method).** The `method` is the method of the REST route, so an operation has one exactly when
  it lists `rest`, and a duplex, a push or a session-only operation of a hub has none: a key with no meaning would be a
  second spelling of one operation, and OT-CAT-100 would count a change between the two spellings as a break
  (`invalid-method`, at the operation when it is missing and at the key when it is there). A unary operation that
  lists `rest` with `GET` or `DELETE` has no `request` (`request-not-allowed`). A unary operation that lists `rest` with
  `POST` or `PATCH` has one (`request-required`); a unary operation that lists no `rest` has a `request` or has none,
  as it has frames to send or not. A streaming operation (`server-stream`, `client-stream` and `duplex`) has one: the
  frame type the client sends (`request-required`). A `push` has none (`request-not-allowed`): the server initiates it
  and sends `PUSH` frames of the `response` type, and the client sends nothing per call (OT-SES-611; points P60 and P121). The `request` and `response` of a stream are frame
  types, not HTTP bodies. An operation that lists `rest` and has a request carries a body, and `GET` and
  `DELETE` have none: a server stream or a client stream that lists `rest` uses `POST` or `PATCH`
  (`invalid-method`). There is no query, header or cookie parameter and no `PUT`.
- **OT-CAT-061 (transports).** `websocket` and `webtransport` are present together or not at all (the
  fallback of design lock D1: `invalid-transports`). `duplex` and `push` operations are not projectable to
  REST and MUST NOT list `rest`, and need the session pair (`invalid-transports`). Every other shape (`unary`,
  `server-stream` and `client-stream`, and in format `1.1` `file-download` and `file-upload`, which follow the rules
  of `unary`) of an operation that is not in a hub MUST list `rest` (D1, read as: every
  client-initiated non-duplex operation outside a hub is also exposed as REST; `invalid-transports`). An operation of a
  hub of one of those shapes MAY omit `rest`: it then lists the session pair only, is served on the session
  transports and has no REST route (design lock D1, amended). The rest of this section and OT-CAT-070 apply to it
  unchanged: its composed path is still its operation key and still a route that no other operation may take
  (`reserved-pattern`, `duplicate-path`, `path-case-collision`). A `push` is initiated by the server, so D1 does not
  apply to it. The composed route `<hub path>/client` of every hub, and every route below it, belong to the
  protocol's client channel and are reserved, compared without regard to case: no operation of the service or of a
  hub (`Client`, `client/x`, `h/client` beside a hub `h`), and no other hub root, may compose to it
  (`reserved-pattern`). A `push` is declared in a hub, because the channel that carries it is the hub's (`push-outside-hub`). An operation of a
  hub MUST list the session pair, because a hub lives for its session connection (`invalid-transports`).
  An operation that lists the session pair needs its service to declare a `mount` (`mount-required`).
- **OT-CAT-062 (parameters).** The braces of the composed path (section 8.1) and the `parameters` MUST name
  the same names in the same order (`path-parameter-mismatch`), and a name occurs once in a path
  (`duplicate-path-parameter`): a generated method has one parameter of each name. A path parameter is never nullable and its
  type is one of the kinds with a canonical text in a URL path (the REST projection, `session.md`
  section 10.2): the integer kinds, `boolean`, `string`, `uuid`, `date`, `time`, `datetime` or the name of an `enum` entry
  (`invalid-parameter-type`). Decimals, floats, `bytes`, `uri`, `duration`, `json`, lists, maps and objects never
  appear in a path: a `uri` holds `/`, `?`, `#` and `:`, which the path text would have to encode
  (`protocol.md` OT-WIRE-420, point P82). A `uri` is a member, a list item, a map value, a closed-generic
  argument or the inner kind of a `nullable`; as a map key it is refused like any key but `string` and `uuid`
  (OT-CAT-051).
- **OT-CAT-063 (problems).** The vocabulary is 400, 401, 403, 404, 409, 413, 422, 429 and 503. The statuses
  405 (a call over REST to an operation that has no REST route) and 500 are implied and never listed. Another
  number is refused (`schema`). The array is a set and has one form: its statuses are in ascending numeric order
  (`problems-order`, at the array), as `transports` is in ascending order, so two producers of one API write one catalog (point P122). Errors are RFC 9457 problem details on every transport (`protocol.md` section 8).
- **OT-CAT-064 (types).** Every type expression of an operation obeys section 5. A `request`, `response` or
  parameter type MUST NOT name an abstract type (`abstract-type-used`). A `request` and a `response` MUST NOT be a
  `nullable` (`nullable-operation-type`, at the key): a body or a frame that is null has no form on a stream, where
  the end of the frames is `END` and no value, and no form on REST, where an empty body is no null. A `nullable` in a
  member, a list item, a map value or a closed-generic argument of the body is allowed (point P119).

A response is never null: an operation that returns nothing returns an object type without members, whose
MessagePack form is `90`.

### 7.1 File transfer (format 1.1)

A file is transferred by an operation of shape `file-download` or `file-upload` (design lock D22). On a session a
file is a `head` and its raw bytes (`session.md` OT-SES-113 and 114); a REST download is the raw bytes. The `head` is a
protocol type and no catalog names it. A REST upload has the one form that the operation's definition fixes
(`session.md` OT-SES-814): the raw bytes of the file when the operation has no `request` and takes one file, and
`multipart/form-data`, the `request` first, when it has a `request` or takes more than one. There is no query parameter
and no key or option that selects a form.

```json
{ "name": "UploadAttachments", "pattern": "{id}/attachments", "shape": "file-upload", "method": "POST",
  "transports": ["rest", "websocket", "webtransport"], "parameters": [ { "name": "id", "type": "uuid" } ],
  "request": "Contracts.Files.AttachmentNote", "response": "Contracts.Files.AttachmentList",
  "problems": [401, 413],
  "file": { "mediaTypes": ["application/pdf", "image/png"], "maxFileBytes": 10485760, "maxTotalBytes": 20971520,
    "maxFiles": 4 } }
```

| Key of `file` | On | Rule |
| --- | --- | --- |
| `mediaTypes` | both | required, the media types a file may have (OT-CAT-067) |
| `maxBytes` | `file-download` | required byte limit of the file (OT-CAT-068) |
| `disposition` | `file-download` | optional, `attachment` or `inline` (OT-CAT-069) |
| `maxFileBytes` | `file-upload` | required byte limit of one file (OT-CAT-068) |
| `maxTotalBytes` | `file-upload` | required byte limit of all files of a call (OT-CAT-068) |
| `minFiles`, `maxFiles` | `file-upload` | optional, each 1 when absent (OT-CAT-068) |

- **OT-CAT-065 (`file-download`).** A `file-download` answers one file. It has a `file` and no `response` (`schema`).
  Listed on `rest` its method is `GET` or `POST` (`invalid-method`); with `GET` it has no `request`
  (`request-not-allowed`) and with `POST` it has one (`request-required`). Listed on the session pair only (a hub), it
  has no `method` and may have a `request` or none. Its `file` holds `mediaTypes`, `maxBytes` and optionally
  `disposition`, and no other key.
- **OT-CAT-066 (`file-upload`).** A `file-upload` takes one or more files. It has a `file` and a `response`
  (`schema`) and may have a `request`, the typed value that holds the other properties of the call and is sent before the files. It takes
  one file when `maxFiles` is 1 and a collection when it is more. Listed on `rest` its method is
  `POST` (`invalid-method`). Its `file` holds `mediaTypes`, `maxFileBytes`, `maxTotalBytes` and optionally `minFiles`
  and `maxFiles`, and no other key.
- **OT-CAT-067 (media types).** `mediaTypes` is a non-empty array of unique media types, each `type/subtype` in lower
  case with no parameter and no wildcard (`schema`), in ascending order of their UTF-8 bytes (`media-types-order`, at
  the array). A `file-download` MUST NOT list a media type a browser can run, whatever its `disposition`
  (`active-media-type`, at the item). The list is exact and closed: `text/html`, `application/xhtml+xml`,
  `image/svg+xml`, `application/xml`, `text/xml`, every media type whose subtype ends in `+xml`, `text/xsl`,
  `multipart/x-mixed-replace`, and the JavaScript MIME types of the WHATWG MIME Sniffing Standard section 4.6:
  `application/ecmascript`, `application/javascript`, `application/x-ecmascript`, `application/x-javascript`,
  `text/ecmascript`, `text/javascript`, `text/javascript1.0`, `text/javascript1.1`, `text/javascript1.2`,
  `text/javascript1.3`, `text/javascript1.4`, `text/javascript1.5`, `text/jscript`, `text/livescript`,
  `text/x-ecmascript` and `text/x-javascript`.
- **OT-CAT-068 (limits).** A byte limit is an integer from 1 to 9223372036854775807 and a file count an integer from 1
  to 2147483647 (`schema`). A reader compares them as integers, never as floating point. `maxTotalBytes` MUST NOT be
  below `maxFileBytes` (`file-limit-range`, at `maxTotalBytes`), and `maxFiles` MUST NOT be below `minFiles`, each 1
  when absent (`file-count-range`, at `file`).
- **OT-CAT-069 (disposition).** `disposition` belongs to a `file-download` only and is `attachment` or `inline`
  (`schema`). Absent means `attachment`.

## 8. Services and hubs

```json
{
  "id": "notes",
  "pattern": "api",
  "mount": "notes/.well-known/example",
  "security": { "roles": ["User"] },
  "hubs": [],
  "operations": []
}
```

| Key | Rule |
| --- | --- |
| `id` | required service id, unique in the catalog |
| `pattern` | optional path prefix of every operation of the service (section 8.1); absent: none |
| `mount` | optional relative path of the service's WebTransport session; the WebSocket fallback is the same path plus `-ws`; not part of the path join |
| `security` | optional `{ roles: [role...] }`; `roles` is unique, `[]` is deny-all (fail-closed), absent defaults to `[]`, and `null` is not allowed |
| `hubs` | required array of hubs; may be empty |
| `operations` | required array of the service's own, non-hub operations; may be empty |
| `description`, `obsolete` | optional |

A hub is `{ id, pattern, security?, operations, record?, description?, obsolete? }`: `id` a hub id unique in
its service, `pattern` a required non-empty path pattern, `operations` a non-empty array, and `security` an optional
`{ roles: [role...] | null }`, where `null` needs format `1.1`, as it does on a service (section 8.2).

### 8.1 Path patterns and the join

A path pattern is zero or more segments joined by `/`, with no leading or trailing `/`. A segment is a
literal `[A-Za-z0-9][A-Za-z0-9._-]*` or a parameter `{name}` with `name` a parameter name. Only an
operation's `pattern` may be empty.

```text
path(service, hub, operation) = join(service.pattern, hub.pattern, operation.pattern)
```

`join` skips an absent or empty segment and joins the rest with `/`. The result has no leading `/`, and a
client prefixes its own base URL. This is the REST projection of design lock D1: a hub is a root path, its
operations are sub paths, and a service's own operations are literals. An operation that does not list `rest`
(a `duplex`, a `push`, a session-only operation of a hub, OT-CAT-061) has the composed path as its operation key on
the session and no route on REST.

- **OT-CAT-070.** Every pattern MUST be a path pattern (`invalid-pattern`) and `mount` a non-empty relative
  path of literal segments, each of which may begin with one dot (`.well-known`), with no leading or trailing
  `/` and no `://` (`invalid-pattern`). Ids and operation names MUST be unique in their scope
  (`duplicate-service-id`, `duplicate-hub-id`, `duplicate-operation-name`). Composed paths are compared as route
  templates: every `{name}` is one placeholder, so `x/{id}` and `x/{noteId}` are one route and a second
  operation on it is refused (`duplicate-path`); literal segments compare ordinally and case-sensitively, and a
  path that differs from another only in ASCII case is refused as well, because a server or a proxy that folds
  case would take them for one route (`path-case-collision`). A literal segment and a placeholder at one position make
  two routes, whatever the methods of their operations; `session.md` OT-SES-800
  ranks them. A `mount` MUST be unique in a catalog, no mount
  may equal another mount plus `-ws`, and neither a mount nor its `-ws` route may be the composed REST path of
  an operation, all compared without regard to case (`m/x` and `M/x` are one endpoint to a server that folds case;
  `duplicate-mount`): two sessions on one endpoint cannot be routed. The root of a hub, the join of its service's
  `pattern` and its own, is the identity of the hub (design lock D1), so no two hubs of a catalog have one root,
  compared as a route template and without regard to case (`duplicate-path`, at the `pattern` of the second hub; point P122); that `h/client` is no operation of a hub is OT-CAT-061 and stays.
- **OT-CAT-071 (pattern length).** The `pattern` of a service, of a hub and of an operation has at most 8,192
  code points (a surrogate pair is one, as `maxLength` of JSON Schema counts; `schema`, at the key): the shape layer refuses a longer one before any rule reads it. 8,192 is the size of the request line that a server or a proxy reads by default, so no route needs a longer part, and the longest pattern of the other catalog fixtures has 49 characters. The limit is on a part and not on the composed path
  because a tool that merges catalogs composes the pattern of a service with that of every operation, and a
  pattern of a megabyte, with the operations of a service, took time and memory in the product of the two (point
  P127). `conformance/catalog/pattern-limits.catalog.json` holds the four patterns at the limit (a service, a hub, an operation and an operation of a hub), and
  `refusals.json` the cases `schema.*-pattern-one-over`.

### 8.2 Security

`security.roles` is the single three-state authorization field for services, hubs and operations: `null` means
**anonymous** (allowed on an operation and, in format `1.1`, on a hub and a service), `[]` means **fail-closed deny-all**, and a
non-empty array `[r1, ...]` means an authenticated caller holding at least one listed role. There is no "any authenticated caller without a role"
state. In format `1.1` the roles of every operation MUST be stated somewhere, on the operation, its hub or its
service (OT-CAT-121): nothing becomes public by omission. A `1.0` catalog keeps its rule, where omitting
`security` on a service is `[]` (deny-all). The catalog does not invent authentication flows (`protocol.md` section
10); enforcement belongs to the host.

Every operation needs a principal (an authenticated session, or a REST request with a bearer token) unless its
effective `security.roles` is `null`, in which case a session or a REST request without a principal can call it
(`session.md` OT-SES-226, 316 and 830). An operation is anonymous when it carries `"security": { "roles": null }`, or
when it has no `security` and the nearest of its hub and its service that has one carries it. An operation that a
minor version adds where it would inherit `null` from an already released hub or service states its own `security`
(OT-CAT-100). An absent `security` is not
`null`: it inherits. A hub's client channel is never anonymous.

```json
{ "name": "Hello", "pattern": "hello", "shape": "unary", "method": "GET",
  "transports": ["rest", "websocket", "webtransport"], "parameters": [], "response": "Ack",
  "problems": [], "security": { "roles": null } }
```

- **OT-CAT-120 (anonymous operation, hub and service).** There is one form of the anonymous marker: the `security` of an
  operation, or in format `1.1` of a hub or a service, holds the one key `roles`, and its value is `null` (`{ "roles": null }`).
  Any other value for an anonymous marker, `roles` set to `null` on a service or a hub of format `1.0`, a `roles`
  value that is neither an array of unique strings nor `null`, a `null`
  or empty `security`, a legacy `anonymous` key on any catalog schema object (including `security`), and any other key
  inside `security` are refused (`schema`); a role string failing the role pattern (`^[A-Za-z][A-Za-z0-9._-]*$`) is
  refused as `invalid-name` (OT-CAT-010), and object-valued `clientDefault` entries are refused under OT-CAT-110. An anonymous operation MUST NOT be a `push` (`anonymous-on-push`, at `<operation>/security/roles`):
  the server calls a push and no client does, and it travels on the client channel of its hub, which is no operation of
  the catalog and is never anonymous. It MUST NOT be an operation of a record hub (`anonymous-on-record`, at
  `<operation>/security/roles`): the read and write checks of a record judge the principal of the session
  (`session.md` OT-SES-700 to 702), which an anonymous caller has none of. Every other shape, the two file shapes of
  format `1.1` included, may be anonymous, in a
  service or in a hub, on REST, on the session pair or on both. The two refusals hold for a hub whose effective `roles` is
  `null` too, its own or its service's, each once, at `<hub>/security/roles` where the hub states it and at `<hub>` where
  it inherits it: the hub MUST NOT declare a `push` operation (`anonymous-on-push`),
  whatever the `security` of that operation, because the client channel takes the roles of the hub, and MUST NOT be a
  record hub (`anonymous-on-record`). A route that is not a catalog operation, which the REST projection does not serve (`session.md` OT-SES-800), is outside this rule.
- **OT-CAT-121 (roles states and inheritance).** The effective `security.roles` of an operation MUST be resolved
  nearest-wins: the operation's own `security.roles` when `operation.security` is present, else its hub's
  `security.roles` when `hub.security` is present, else its service's `security.roles` when `service.security` is
  present, else `[]` (deny-all), which only a `1.0` catalog reaches. The effective `security.roles` of a hub (used for its client channel, `session.md`
  OT-SES-612) is its own `security.roles` when present, else its service's, else `[]`; it is never `null` where there is
  a client channel, because a hub whose effective `roles` is `null` declares no `push` (OT-CAT-120). Each of the three states has
  one meaning:
  - `null` (an operation, or a hub or a service of format `1.1`): anonymous. It overrides any parent `security`, so the former
    `anonymous-with-roles` refusal
    is removed. The operation is callable without a principal (when the host allows anonymous sessions, or on REST with
    no `Authorization` header) and callable by any authenticated principal (even one holding no roles); `session.md`
    OT-SES-312 does not apply, and any `Authorization` header present on REST is still judged (OT-SES-830).
  - `[r1, ...]` (one or more roles): authenticated caller holding at least one listed role, matched ordinally by exact
    UTF-8 bytes. Missing credentials are 401 `unauthenticated`; lacking every listed role is 403 `forbidden`.
  - `[]` (empty array, or omitted `service.security` in `1.0`): fail-closed deny-all. An unauthenticated caller is refused 401
    `unauthenticated` before OT-SES-312 runs (`session.md` OT-SES-316 and OT-SES-803 step 4); an authenticated caller is
    refused 403 `forbidden` by OT-SES-312 because no principal holds a role in an empty set.

  In format `1.1`, an operation that has no `security` and whose hub and service have none is refused
  (`roles-missing`, at `<operation>`), and so is a hub that declares a `push` and has no `security` under a service that
  has none, whatever its operations state, because its client channel would have no stated roles (`roles-missing`, at
  `<hub>`). `[]` and `null` are stated roles. A `1.0` catalog has no such finding (OT-CAT-002).
- **OT-CAT-122 (roles order).** Whenever `security.roles` is an array — on a service, a hub or an operation — the
  names are a set and have one form: they MUST be in ascending order of their UTF-8 bytes (`roles-order`, at the
  `roles` array), so two producers of one API write one catalog (OT-CAT-004 does the same for `closedUses`; point P122).

A generator writes `security: { "roles": null }` on a service, a hub or an operation exactly where the contract states that its
roles are null: null roles are the anonymous mark and there is no second one. It never infers it from a contract that
states no roles (it writes no `security`, which inherits), from a route or from a name. Where a contract states roles
nowhere for an operation or a client channel, a generator MUST report a build error, whatever format it writes.

In an OpenAPI document (`session.md` section 10.7), effective `roles: null`
projects to `security: []` with no `x-roles`, non-empty `roles: ["..."]` projects to `security: [{"bearer": []}]` with
`x-roles: ["..."]`, and empty `roles: []` (deny-all) projects to `security: [{"bearer": []}]` with `x-roles: []`. A
generated client calls an anonymous operation as it calls any other; a session that was opened anonymously is refused
every other operation (`session.md` OT-SES-316).

### 8.3 Record hubs

```json
{
  "id": "notes",
  "pattern": "notes",
  "record": { "type": "Note", "patch": "NotePatch" },
  "operations": [
    { "name": "Open", "pattern": "open/{id}", "shape": "duplex",
      "transports": ["websocket", "webtransport"],
      "parameters": [ { "name": "id", "type": "uuid" } ],
      "request": "NotePatch", "response": "Note", "problems": [401, 403, 404] }
  ]
}
```

A record hub is the abstract record with a `uuid` id and bidirectional streamed updates (design lock D7).
`record.type` names the record type, `record.patch` the type of a partial update, which is its own type and
never a partly filled record (design lock D19): the two names differ. The `id` is a non-nullable `uuid`
(D7).

- **OT-CAT-080.** `record.type` MUST name a concrete object type whose root ancestor declares a member `id`
  of type `uuid` (`invalid-record-type`), and `record.patch` a concrete object type other than the record type
  (`invalid-record-type`). A record hub MUST have an operation named `Open` of shape `duplex`
  (`record-operation-missing`) that takes exactly one path parameter, `id` of type `uuid`, whose `request` is
  the patch type or a union with a case of it, and whose `response` is the record type or a union with a case
  of it (`invalid-record-operation`). The rest of the frames (the end of a record, events) is not fixed by this
  section (point P38); protocol section 9 does.

## 9. Merging

A merge tool joins the catalogs of several services into one. A merged catalog is itself a catalog and
passes every rule above. A catalog reader judges one catalog; OT-CAT-090 and OT-CAT-100 compare several, so the
merge tool and the drift guard check them, and `conformance/catalog/pairs.json` holds their cases (checked by
`tools/CatalogCheck` against `CheckCatalogMerge` and `CheckCatalogDrift` of the validation library).

- **OT-CAT-090.** The fragments MUST have the same `format`. A type that occurs in two fragments, found by its
  name and in format `1.1` by its namespace and name (OT-CAT-097), MUST
  have identical content, its parameters included (a type shared by two services is declared once); two fragments MUST NOT declare
  the same service id or the same composed path, unless the services are identical. Otherwise the merge
  fails and names the entry. Identical is equal as a JSON value: the members of an object in any order, the items of
  an array in the order they have, and every text the same, a `description` included, so a type that two services
  describe differently is a conflict and the author of one of them changes the text. Composed paths are compared
  as OT-CAT-070 compares them, as route templates and without regard to ASCII case. The merge reports
  `merge-format` (at `/<i>/format`, for each fragment `i` whose format differs from that of fragment 0),
  `merge-type-conflict`, `merge-service-conflict` and `merge-path-conflict` (at the pointer, preceded by the index
  of its fragment, `/<i>/types/<k>`, of the type or the service that differs from the first one met under that name or
  takes a path that another service has), and, for a fragment that is no JSON object, `schema` at `/<i>`. A fragment
  holds the number rules of OT-CAT-001 (a number that is not an integer in canonical text, or has more than 40
  characters, is `schema` at its pointer under `/<i>`), so that two fragments that spell one number differently never pass as equal, and the length of OT-CAT-071 (a `pattern` of more than 8,192 code points is `schema` at its pointer under `/<i>`), so that the merge never composes a longer one. An entry of `services`, `hubs` or `operations` that is no JSON object gives no finding of the merge, which copies it unchanged into the result, after the entries it orders and in fragment order, and never drops it, so the catalog check of the result refuses it (`schema`). The pairs of `conformance/catalog/pairs.json` hold
  the merges that pass and the ones that fail, for every implementation of the merge (point P123).

  The merge also refuses four cross-fragment name collisions, over the fragments in their order and the
  types of each in their order. A namespace, or a prefix of one, that differs only in ASCII case from the first
  spelling of it, when another fragment wrote that first spelling, is `name-case-collision` at
  `/<i>/types/<k>/namespace`; as in OT-CAT-097, each clashing spelling is reported once and an entry once, at its
  shortest clashing prefix. A type whose simple name differs only in ASCII case from the first spelling in the
  same namespace (in format `1.0`, in the catalog), when another fragment wrote that first spelling, is
  `name-case-collision` at `/<i>/types/<k>/name`. A type whose qualified name is, ignoring case, a namespace or a
  prefix of one that another fragment wrote first is `generated-name-collision` at `/<i>/types/<k>/name`. A type
  parameter with the simple name of a type that other fragments declare and its own fragment does not is
  `parameter-shadows-type` at `/<i>/types/<k>/parameters`. A type that several fragments declare is judged at the
  first of them. A collision inside one fragment is a fault of that fragment (OT-CAT-010, OT-CAT-097), not of the
  merge; any other rule two valid fragments can break together, such as generated client names (OT-CAT-091), is
  caught by the required catalog check of the merged result.

The merged `info.title` comes from the merge configuration. The merge writes its collections in the
order of sections 4 and 8: types ascending by name, in format `1.1` by namespace and then by name (both ordinal,
so `A` + `Z` comes before `A.B` + `C`), services ascending by id, hubs ascending by id,
operations ascending by composed path and then by name, and `closedUses` (OT-CAT-004) as the union of the
fragments' entries, ascending, with no entry twice and without an entry that the merged catalog now names or reaches
(a use that was a root of one fragment may be named by a member of another); it is absent when nothing is left.
The merged catalog is checked as any catalog is, also after a merge that reports no finding.

## 10. Names generators derive

These conventions are shared by the generators so that a client of one language reads like a client of
another; none changes a wire form.

| Generated name | Derivation |
| --- | --- |
| DTO, enum, union base | the `name` of the entry, in format `1.1` inside the namespace of the entry (OT-CAT-097) |
| a member | the member's wire name; a generator changes **the first letter only** (`aB` is `AB` in C#, `aB` in Dart), never another letter |
| service client | `Pascal(service.id)` + `Client` |
| hub client | `Pascal(hub.id)` + `HubClient` |
| a method | the operation's `name`; a Dart generator lowers its first letter |
| a Dart identifier of a member, an enum or flags constant, an operation or a path parameter | in format `1.1`, OT-CAT-098 |
| a closed generic, where a document or a report needs one name for it | `Name_Arg_Arg` (OT-CAT-096) |

`Pascal(s)` splits `s` at each `-`, uppercases the first letter of each part and joins the parts. A generator
changes the first letter of a name and no other letter, with one exception: a wire name that is a keyword of C#
is written with the `@` prefix where a generator uses it as an identifier (`@class`, `@string`); the wire name
stays the key and the `@` is not part of it. A reserved word of Dart has no escape in the language: format `1.0`
refuses it where it would become an identifier (OT-CAT-093) and format `1.1` gives the identifier a trailing `$`
(OT-CAT-098). The case id of a union is the case type's `name` with the first
letter lowered: that is the id a C# generator derives from the type (OT-CAT-040).

- **OT-CAT-091 (one namespace).** The type names, the simple names in format `1.1`, and the generated client names
  (the service clients and the hub clients of the table) are one namespace in a catalog, compared under ASCII case folding: a name that
  occurs twice is refused (`generated-name-collision`). Two services each with a hub `notes` would both
  produce `NotesHubClient`; a type `MainClient` and a service `main` would both produce `MainClient`. A type
  name MUST NOT be a name that generated code uses unqualified (`reserved-type-name`). The list is derived from
  the C# and Dart `type` columns of `spec/slots.json` (every capitalised identifier in them, namespaces
  included) plus the attribute, package and runtime names the generators import, the other types of `dart:core`
  that a generated library or client names (the values `BigInt`, `Comparable`, `Iterator`, `Pattern`, `Record`,
  `StackTrace` and `Symbol` and the errors `ArgumentError`, `FormatException`, `RangeError`, `StateError`,
  `TypeError` and `UnsupportedError`) and the CLR names of the keyword types of C# (`Byte`, `Char`, `Int16`, `Int32`,
  `Int64`, `IntPtr`, `SByte`, `Single`, `UInt16`, `UInt32`, `UInt64` and `UIntPtr`, which generated code can write as
  `System.Int32`; `nint` and `nuint` are keyword aliases of the two pointer-sized ones and no type name);
  `tools/CatalogCheck.Tests` fails when `slots.json` gains a name the list lacks and when this text and the list
  of the tool differ. The names of a runtime package that only one generator imports (the exports of the Dart
  runtime and of the builder it uses) are the business of that generator and are not on this list (point P47). The list: `ArgumentError`, `Array`, `BigInt`, `Binary128`, `Bool`, `Boolean`, `Byte`, `Char`, `Comparable`, `DataContract`, `DataMember`, `DateOnly`, `DateTime`, `DateTimeOffset`, `Decimal`, `Decimal128`, `Decimal32`, `Decimal64`, `Dictionary`, `Double`, `Duration`, `Dynamic`, `Enum`, `EnumMember`, `Error`, `Exception`, `Flags`, `Float128`, `Float16`, `Float32`, `FormatException`, `Future`, `Guid`, `Half`, `IReadOnlyCollection`, `IReadOnlyDictionary`, `IReadOnlyList`, `IReadOnlySet`, `Int`, `Int128`, `Int16`, `Int32`, `Int64`, `IntPtr`, `Integer`, `Iterable`, `Iterator`, `JsonNode`, `JsonValue`, `KnownType`, `List`, `LocalDate`, `LocalTime`, `Map`, `MappableClass`, `MappableEnum`, `MappableField`, `MappableValue`, `Never`, `Null`, `Nullable`, `Numerics`, `Object`, `OffsetDateTime`, `OpenTransport`, `OtReader`, `OtWriter`, `Pattern`, `RangeError`, `Record`, `SByte`, `Serialization`, `Set`, `Single`, `StackTrace`, `StateError`, `Stream`, `String`, `Symbol`, `System`, `Task`, `TimeOnly`, `TimeSpan`, `Type`, `TypeError`, `UInt128`, `UInt16`, `UInt32`, `UInt64`, `UIntPtr`, `Uint128`, `Uint64`, `Uint8List`, `UnsupportedError`, `Uri`, `Uuid`, `UuidValue`, `Void`. The format
  refuses these collisions. In format `1.0` no generator therefore has to alias or qualify a name (points P43 and
  P47). In format `1.1`, where a namespace segment can hide a namespace of the language or of a sibling, a C#
  generator writes every catalog type, `System.*` and `OpenTransport.*` reference with `global::`, and a Dart
  generator imports with sorted aliases (`docs/design/generator-requirements.md`). The names are also refused
  as the name of a type parameter (OT-CAT-094).
- **OT-CAT-092 (member identifiers).** A generated member must not clash with a member the language defines on
  every object. A wire member name, with its first letter in the case of the target language, MUST NOT be one
  of `equals`, `getHashCode`, `toString`, `getType`, `referenceEquals`, `memberwiseClone`, `finalize`, `equalityContract`, `deconstruct`, `printMembers`, `hashCode`, `runtimeType`, `noSuchMethod`, `copyWith`, `identical`, `print` (`reserved-member-name`): these are the members of `System.Object`
  (`Equals`, `GetHashCode`, `ToString`, `GetType`, `ReferenceEquals`, `MemberwiseClone`, `Finalize`), the members a C#
  `record` synthesises (`EqualityContract`, `Deconstruct`, `PrintMembers`), the members of the `Object` of
  `dart:core` (`hashCode`, `runtimeType`, `toString`, `noSuchMethod`), the `copyWith` of `dart_mappable`
  (design lock D21), and the functions `identical` and `print` of `dart:core`, which generated code may call unqualified inside
  a class, and a member of the name would hide them. A member MUST NOT have the name of its enclosing type in another first-letter case
  (`member-named-as-its-type`: `foo` in `Foo` is CS0542 in C#), nor the name of a type parameter of its generic
  type in another first-letter case (`member-named-as-type-parameter`: `t` in `Box<T>` is CS0102). An operation
  name, with its first letter lowered, MUST NOT be one of the member names above (`reserved-member-name`:
  `ToString`, `HashCode`, `GetType`, `NoSuchMethod` and `RuntimeType` would become methods of the generated
  client that clash with `Object`), and MUST NOT be the name of its own generated client, `Pascal(service.id)` +
  `Client` for an operation of a service and `Pascal(hub.id)` + `HubClient` for one of a hub
  (`member-named-as-its-type`, CS0542). An enum member, with its first letter lowered,
  MUST NOT be one of `values`, `index`, `name`, `hashCode`, `toString`, `runtimeType`, `noSuchMethod`, which a Dart `enum` defines itself
  (`reserved-member-name`). That enum member rule is a rule of format `1.0`: format `1.1` escapes those names
  (OT-CAT-098). The other rules of this paragraph hold in both formats. The sources are the C# language specification, the Roslyn record rules and
  `dart:core`; a language that adds a universal member adds it to these lists in a minor format version.
- **OT-CAT-093 (reserved words).** In format `1.0` the names below are refused at the places below. Format `1.1`
  escapes them (OT-CAT-098) and refuses none of them; `Function` as a type name stays refused in both formats.
  The reserved words of Dart (the language specification, "Reserved words", with
  `await` and `yield`, which are reserved inside the async bodies and generators of a client) are: `assert`, `await`, `break`, `case`, `catch`, `class`, `const`, `continue`, `default`, `do`, `else`, `enum`, `extends`, `false`, `final`, `finally`, `for`, `if`, `in`, `is`, `new`, `null`, `rethrow`, `return`, `super`, `switch`, `this`, `throw`, `true`, `try`, `var`, `void`, `while`, `with`, `yield`. A wire member name, an enum member
  name or an operation name with its first letter lowered, and a path parameter name, that is one of them is
  refused (`reserved-word`): Dart has no escape, and `dart analyze` refuses `final int in`. The core types of Dart
  that are written in lower case, `int`, `double`, `num`, `bool` and `dynamic`, are no reserved words but a member
  of that name hides the type inside its class, where a generated field or method names it (`final int int;` is
  "'int' isn't a type"). They are refused at the same places and under the same code. `void` and `null`, the other
  lower-case names of types, are in the list above, and their capitalised forms are type names (`Void` and `Null` of
  OT-CAT-091). The sources are the language specification ("Reserved words" and "Built-in identifiers") and the Dart
  column of `spec/slots.json`: `tools/CatalogCheck.Tests` fails when a lower-case type of that column (`int`,
  `double`, `bool`) is missing from the list. A type name that is a built-in identifier of Dart written with a capital, which is `Function` only, is refused (`reserved-word`):
  Dart refuses to declare a type with a built-in identifier (`built_in_identifier_in_declaration`). The other
  built-in identifiers (`abstract`, `as`, `get`, `set`, `static` and the rest) are lower case, can be a field or
  method name, and are no refusal. The keywords of C# (the C# language reference, "C# keywords") are not refused
  because C# has an escape: `abstract`, `as`, `base`, `bool`, `break`, `byte`, `case`, `catch`, `char`, `checked`, `class`, `const`, `continue`, `decimal`, `default`, `delegate`, `do`, `double`, `else`, `enum`, `event`, `explicit`, `extern`, `false`, `finally`, `fixed`, `float`, `for`, `foreach`, `goto`, `if`, `implicit`, `in`, `int`, `interface`, `internal`, `is`, `lock`, `long`, `namespace`, `new`, `null`, `object`, `operator`, `out`, `override`, `params`, `private`, `protected`, `public`, `readonly`, `ref`, `return`, `sbyte`, `sealed`, `short`, `sizeof`, `stackalloc`, `static`, `string`, `struct`, `switch`, `this`, `throw`, `true`, `try`, `typeof`, `uint`, `ulong`, `unchecked`, `unsafe`, `ushort`, `using`, `virtual`, `void`, `volatile`, `while`. A wire name that is one of them is written
  with `@` where a generator uses it as an identifier (section 10); a PascalCase name never is.
- **OT-CAT-094 (type parameters).** The name of a type parameter is a type name inside its generic: a generator
  writes `class Box<T>` and the member `T value`, and a parameter named `String` would make every `String` inside the
  class mean the parameter (`final String label` then binds to it). A type parameter MUST NOT be one of the names of
  the list of OT-CAT-091 or `Function` (`reserved-type-parameter-name`, at the parameter). The pattern of a parameter
  name (OT-CAT-010) has a capital letter first, so the lower-case names of OT-CAT-093 never meet it.
- **OT-CAT-095 (names a generator adds).** A generator adds parameters to the method of an operation and members to
  the client of a service or a hub, and a name that the catalog chooses MUST NOT be one of them. The names, with
  their source (the code that the generators of this specification's language repositories write for every
  catalog), are:

  | Added name | Where it is added | A catalog name that clashes |
  | --- | --- | --- |
  | `request` | the parameter that holds the body of an operation that has a `request`, after the path parameters, in every call shape | a path parameter `request` |
  | `cancellationToken` | the last parameter of every C# client method and every C# stub method | a path parameter `cancellationToken` |
  | `call` | the parameter that holds the open call of a C# stub method | a path parameter `call` |
  | `session` | the field that holds the session in a Dart client of a service or a hub, which every generated method calls | an operation named `Session`, and a path parameter `session`, which would hide the field |
  | `file`, `files` | the parameter that holds the file or files of a `file-upload` method | a path parameter `file` or `files` of a `file-upload` |
  | `OpenClientChannel` | the method that opens the client channel in the client of a hub that has a `push` operation | an operation of that hub named `OpenClientChannel` |

  A path parameter that is `request`, `cancellationToken`, `call` or `session` is refused at its `name`
  (`reserved-parameter-name`), for every operation whether or not it has a request or lists the session transports:
  the check reads the names and no transport. A path parameter `file` or `files` of a `file-upload` is refused in
  the same way (`reserved-parameter-name`), and is allowed on every other shape. An operation that clashes with a member of the table is refused at its
  `name` (`generated-name-collision`); the push itself is never a method of the client, so it is not refused for its
  own name. The locals of a generated method body are not on the list: a catalog name that a generator cannot write
  without hiding a local of its own is that generator's diagnostic (a diagnostic outside this specification) and never a
  catalog finding, the same as the names of a runtime package that one generator imports (OT-CAT-091, point P47). A
  language that adds a parameter or a member adds it to this table in a minor format version. The generated
  client has no base class; a base-class member that a generator adds is a row of this table (point P118).

- **OT-CAT-098 (Dart identifiers).** In format `1.1` the Dart identifier of a member, an enum or flags constant, an
  operation or a path parameter is its name with the first letter in lower case, and when that identifier is in the
  table below, one `$` is appended to it (`New` is `new$`, `Name` is `name$`, `Int` is `int$`). The escape changes no
  wire name, no enum value and no text of the catalog.

  | Position | Escaped identifiers (complete) |
  | --- | --- |
  | all four | `assert`, `await`, `break`, `case`, `catch`, `class`, `const`, `continue`, `default`, `do`, `else`, `enum`, `extends`, `false`, `final`, `finally`, `for`, `if`, `in`, `is`, `new`, `null`, `rethrow`, `return`, `super`, `switch`, `this`, `throw`, `true`, `try`, `var`, `void`, `while`, `with`, `yield` |
  | all four | `bool`, `double`, `dynamic`, `int`, `num` |
  | enum and flags constants only | `values`, `index`, `name`, `hashCode`, `toString`, `runtimeType`, `noSuchMethod`, `wireValue`, `wireName` |

  `wireValue` and `wireName` are the members of the wire enum interface of a Dart runtime. No name of a catalog holds
  a `$` (OT-CAT-010), so an escaped identifier is never the identifier of another name. The names of OT-CAT-092 that
  are refused for a member or an operation, `Function` as a type name, and the names of OT-CAT-094 and OT-CAT-095
  stay refused. Format `1.0` escapes nothing. The cases of `conformance/catalog/dart-identifiers.json` are the
  vectors.

- **OT-CAT-096 (the name of a closed generic).** A closed generic has no entry (section 4.4), and a document that
  holds one entry per closed generic (the components of an OpenAPI document, the types of a merged document, a
  report of a tool) needs one name for it, the same for every emitter, so that a merge of the output of two of them
  joins the same type (OT-CAT-090). The name is the name of the template, then, for each argument in order, `_` and
  the name of the argument. The name of an argument is: a kind as the catalog spells it (`int32`, `uuid`, `datetime`: a
  type name begins with a capital letter, so a kind never has the name of a type, and `Date` and `date` are two
  names), the name of a declared type (in format `1.1` always its qualified name, also where no other namespace has
  the simple name), its own name for a closed generic, and `Nullable_` followed by the name of what a
  `nullable` wraps. So `Page<int32>` is `Page_int32`, `Pair<string,uuid>` is `Pair_string_uuid`,
  `Outer<Page<Item>>` is `Outer_Page_Item` and `Page<nullable<int32>>` is `Page_Nullable_int32`. In format `1.1` the
  name of a template is qualified too: a declared type is `Contracts.Items.Item` and a closed generic
  `Contracts.Queries.Page_Contracts.Items.Item`. The problem types `Problem` and `ProblemError` that an OpenAPI
  document adds are no types of the catalog and keep their bare names; no qualified name is bare. A list and a map are never an argument (OT-CAT-054), so they have no name here. The `_`
  is in no type name or namespace (OT-CAT-010), so a derived name is never the name of a declared type, and the arity of a
  template fixes how a name reads back, so two closed generics never have one name. The language of a generator keeps
  its own spelling for a generic class, which has no name in this sense; this rule is for the names in a document. The cases of `conformance/catalog/derived-names.json` are the
  vectors (point P120).

## 11. Versions

`info.version` is the API's own `"<major>.<minor>"`. The hello of a session carries only this version
(design lock D14), and an OpenAPI emitter writes it as `info.version`. The format field is separate
(OT-CAT-002): a minor API version never changes it, and no reader refuses an API version for being new.

- **OT-CAT-100.** Within a major of `info.version` everything a catalog says is frozen, except the texts for people
  (`description`, `summary` and `obsolete` of any element, and `info.title`) and what a minor adds. A minor version
  MAY add types, services, hubs of an existing service, operations of an existing service or hub, and closed uses
  (`closedUses`, OT-CAT-004). It MUST NOT remove anything, and for every element that the last released catalog of the
  major has, every other key and value is the same. An element of `types` is found by its name, in format `1.1` by its
  namespace and name, so a type that moves to another namespace is removed, and every element that names it is
  changed. A release that moves `format` from `1.0` to `1.1` is no change of the catalog's content: it is compared
  without the namespaces, a type of the older catalog matched to the one entry of the newer with its name, and when
  several entries of the newer have that name, each of them is `changed-type`. In that move alone, a service of the older
  catalog that omits `security` is the same as one of the newer that states `{"roles": []}` on it, because both mean
  deny-all and `1.1` has roles stated (OT-CAT-121). Of an object type its `abstract`, `parent`, `parameters` and its
  members (their positions, names, types, `order` and `clientDefault`, OT-WIRE-528); of an enum or flags type its
  `underlying`, `flags` and members; of a union its cases and their types; of a service its `id`, `pattern`, `mount` and
  `security`; of a hub its `id`, `pattern`, `security` and `record`; of an operation its `name`, `shape`, `method`,
  `pattern`, `transports`, `parameters`, `request`, `response`, `file`, `problems` and `security` (`file` is compared as
  written, so an explicit `disposition` or file count and an omitted one differ; for each of service, hub and
  operation, `security` is compared as a JSON value as written, not as resolved effective roles, so omitted `security`,
  `{"roles": []}` and `{"roles": null}` are three distinct values, on a hub too: a hub or an operation that becomes
  public, or stops being public, is a change that needs a new major). An operation that a minor adds where it would
  inherit `roles: null` from a hub or a service that the last released catalog of the major has MUST carry its own
  `security`, `null` or an array: added without one to such a hub with `null` roles of its own, or under such a service
  with `null` roles, directly, in a hub that states none or in a new hub that states none, the drift guard reports
  `roles-missing` at the operation in the new catalog. A service or a hub that the minor adds and that states `null`
  itself is its author's statement for its operations. Adding a member to an object, a
  case to a union or a value to an enum is a new major, because an older reader would refuse the new value
  (`protocol.md` 4.12, design lock D19). `closedUses` is not compared: what it names is reached again by what
  stays. The drift guard reports `removed-type`, `removed-service`, `removed-hub` and `removed-operation` at the
  pointer of the element in the last released catalog, and `changed-type`, `changed-service`, `changed-hub` and
  `changed-operation` at the pointer of the element in the new catalog (a service or a hub is changed when a key
  other than its operations, or its hubs, is, and each operation is judged on its own); it finds nothing between two
  majors, and for a catalog that is no JSON object it reports `schema` at `/previous` or `/current`, and for a number that breaks OT-CAT-001 `schema` at its pointer under them; it then compares nothing. The cases of
  `conformance/catalog/pairs.json` hold the pairs that pass and the ones that fail (point P123).
- A change of the catalog that is not allowed in a minor changes the major. The drift guard compares a
  catalog with the last released one and fails a build that breaks this rule within a major
  (`CatalogBreakingDiff` of the serialization design; it is the producer's tool, not part of this
  repository).

Positions are therefore a stable contract: the last released catalog of a major is the pin, and no second
file assigns them.

## 12. Codes

`schema` (a shape fault the JSON Schema reports), `unsupported-format`, `invalid-name`, `invalid-type-name`,
`invalid-member-name`, `invalid-case-id`, `duplicate-type-name`, `parameter-shadows-type`,
`duplicate-parameter`, `duplicate-order`, `negative-order`, `duplicate-member-name`, `invalid-position`, `unknown-type`,
`parent-not-object`, `parent-cycle`, `abstract-type-used`, `arity-mismatch`, `uninhabitable-type`,
`duplicate-enum-name`, `duplicate-enum-value`, `enum-value-range`, `flags-negative-value`, `union-tag`,
`case-order`, `duplicate-case-id`, `duplicate-case-type`, `case-not-object`, `invalid-type-expression`,
`non-canonical-type-expression`, `banned-kind`, `nested-nullable`, `redundant-nullable`, `invalid-map-key`,
`request-not-allowed`, `request-required`, `invalid-transports`, `mount-required`,
`path-parameter-mismatch`, `invalid-parameter-type`, `invalid-pattern`, `duplicate-service-id`,
`duplicate-hub-id`, `duplicate-operation-name`, `duplicate-path`, `invalid-record-type`,
`record-operation-missing`, `parent-not-abstract`, `union-case-not-derived`, `name-case-collision`,
`reserved-type-name`, `generated-name-collision`, `non-regular-generic`, `generic-instantiation-limit`,
`path-case-collision`, `duplicate-path-parameter`, `invalid-method`, `reserved-pattern`, `duplicate-mount`,
`invalid-record-operation`, `union-subtype-not-case`, `case-of-two-unions`, `push-outside-hub`,
`reserved-member-name`, `member-named-as-its-type`, `member-named-as-type-parameter`, `reserved-word`,
`case-id-not-type-name`, `invalid-text`, `type-nesting-too-deep`, `reserved-type-parameter-name`,
`reserved-parameter-name`, `nullable-operation-type`, `parent-chain-too-deep`, `problems-order`, `roles-order`,
`invalid-closed-use`, `duplicate-closed-use`, `closed-use-order`, `redundant-closed-use`,
`generic-argument-is-collection`, `nullable-type-parameter`, `client-default-ineligible`,
`client-default-not-constant`, `client-default-missing`, `client-default-kind`, `client-default-range`,
`client-default-undeclared`, `client-default-on-read`, `client-default-not-request`, `anonymous-on-push`,
`anonymous-on-record`, `roles-missing`, `media-types-order`, `active-media-type`, `file-limit-range`, `file-count-range`.

The codes `duplicate-order`, `invalid-member-name`, `invalid-case-id`, `duplicate-member-name`,
`invalid-position` and `invalid-map-key` are the generator diagnostics of
`vectors/generator-diagnostics.json`; a catalog reader and a generator report one fault under one code.

- **OT-CAT-013 (findings).** A reader judges a catalog in layers and reports the findings of the first layer that has
  any, and no finding of a later layer: the document layer first (text that is not JSON, a repeated key, a number
  that is not canonical, a text that is refused, a shape that the schema refuses: section 1); then the format
  (`unsupported-format` at `/format`, OT-CAT-002: the rules of the other sections are written against the format
  this specification reads, so none is judged for another); then every other rule of this specification, all of them, so that
  one fix does not show the next fault. A finding is a code of this section and the JSON pointer
  of the element at fault. The findings of one catalog are reported in ascending order of the pointer, compared
  as text by UTF-16 code unit (so `/types/10` comes before `/types/9`), and for one pointer in ascending order of the
  code, compared the same way; the message is no part of the order or of the finding. A reader whose findings
  come in another order, or that reports a finding of a later layer, does not conform (`refusals.json` is read in this
  order; `unsupported-format.rule-faults-are-not-judged`, `findings-order.pointer-text-not-index` and
  `client-default-ineligible-and-on-read.list-member-of-a-response-type`, two codes at one pointer, pin it; point P124).

## 13. Worked catalogs

`conformance/catalog/minimal.catalog.json` is the smallest valid catalog. `rich.catalog.json` has every wire
kind, inheritance, a generic, a union, enums and flags, nullable members, lists, maps with string and uuid
keys, `json`, decimals, dates, durations, a `uri` member and a `uri` list, and `uuid` in every position, and a service with a hub, unary,
stream and duplex operations, a record hub, a REST-exposed operation and `closedUses`. `objects.catalog.json`
is the fixture of the object vectors in this format; its `closedUses` are the closed generic uses the object
vectors name and no member does. `client-defaults.catalog.json` is a valid catalog whose request-only
members carry `clientDefault` (OT-CAT-110, 111). `Draft.literal` in that catalog is the string a generator
emits as an escaped literal. `duplex-hub.catalog.json` is a valid catalog of one service with one hub of one
`duplex` operation whose request and response are one union. `namespaces.catalog.json` and
`dart-escapes.catalog.json` are valid catalogs of format `1.1`: the first declares one simple name in several
namespaces, with a parent, a union, a record and a generic across namespaces (OT-CAT-097), the second holds every
name of the table of OT-CAT-098 at every position it applies to.
`anonymous-hub.catalog.json` is a valid catalog of format `1.1` with a hub whose `roles` is `null` in a role-gated
service, one in a service that omits `security` and a service whose `roles` is `null` (OT-CAT-120, 121).
`files.catalog.json` is a valid catalog of format `1.1` of `file-download` and `file-upload` operations
(OT-CAT-065 to 069). `anonymous.catalog.json` is a valid catalog of two
services whose anonymous operations (`security: { "roles": null }`, OT-CAT-120, 121) are of every callable shape,
REST-only, on the session pair and on both, including `roles: null` directly inside a role-gated service, sorted
non-empty operation-level `roles`, a service that omits `security` (defaulting to `[]`, deny-all), and a hub that sets
explicit `roles: []` (deny-all) inside a role-gated service.
`session-only-hub.catalog.json` is a valid catalog whose hub holds a `server-stream`, a `unary`, a `client-stream` and a
`duplex` operation that list the session pair only (OT-CAT-061), and a `unary` that also lists `rest`.
`refusals.json` holds a refused catalog for every code.
