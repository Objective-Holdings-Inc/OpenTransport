<!--
  Copyright (c) 2026 Objective Holdings Inc.
  SPDX-License-Identifier: LicenseRef-Objective-Holdings-Spec-1.0
  OpenTransport Specification. Free to implement under SPEC-LICENSE.md; grants no right to our code.
-->
# Conformance vectors

Every wire-form rule in `spec/protocol.md` section 4 (`OT-WIRE-nnn`) maps to vectors here. Every
language's runner reads these files; no language regenerates them. `tools/VectorGen` writes them from a
reference codec written from the spec and proves each case against independent implementations; its output
is checked in.

## Files

`manifest.json` lists every file, the kinds and case counts each holds, the rules each covers, and the
design-lock guard groups each carries. `tools/SlotsCheck` fails when a rule in `protocol.md` is covered by no
file, when a case cites a rule its file does not list, or when the planned numeric counts do not add up to
`numericTarget`. `tools/VectorGen` fails when a planned count (per file and kind) differs from the cases it builds.
The table below is written by `generate` between the markers from the manifest and the built cases; `check` fails
when it drifts.

<!-- vector-counts:start -->
| File | Holds | Cases |
| --- | --- | ---: |
| `ieee.json` | integers (8 to 128 bits), binary16/32/64/128, `duration`: MessagePack goldens (each with its JSON text), MessagePack refusals (every integer format edge included) and write refusals | 488 |
| `decimal.json` | decimal32/64/128: goldens, MessagePack refusals, write refusals, the negative-zero fold | 180 |
| `json-numbers.json` | JSON number-text refusals for every numeric kind, and the whitespace refusals of design lock D16 | 170 |
| `decimal-arith.json` | decimal128 conversions and arithmetic, byte-identical in every language | 118 |
| `objects.json` | enums, flags, objects, closed generics, unions, `json` trees and nullable slots against `fixture.opentransport.json` | 295 |
| `wire.json` | booleans, strings, bytes, uuid, uri, dates and times, lists, maps (string and uuid keys), nullable | 683 |
| `fixture.opentransport.json` | the fixture catalog the objects vectors use (types, orders, positions, enums, union cases) | n/a |
| `generator-diagnostics.json` | what a generator refuses when it builds a catalog (OT-WIRE-523, 524, 527, 514, and union case ids) | 34 |
| `session.json` | the session frame codec of `spec/session.md` (frames, varint lengths, the WebSocket message, protocol objects in both codecs): goldens and refusals | 108 |
<!-- vector-counts:end -->

`session.json` holds the frames of the session protocol (`spec/session.md`): goldens of every frame type in both codecs,
the varint length boundaries and the WebSocket message, and refusals with the frame reasons of OT-SES-106; its format is
`session.schema.json`, and `tools/VectorGen` writes it from the reference frame codec (`SessionCodec.cs`). OT-SES-227,
OT-SES-228, OT-SES-259, OT-SES-260, OT-SES-261, OT-SES-329, OT-SES-824, OT-SES-835, OT-SES-931, OT-SES-932 and OT-SES-945 are not cases of that file: a deadline, an application callback, a
validator that does not return or throws, a write the transport does not take, a receiver that pauses, a file transfer without progress and the end of a REST call on its credential are not bytes a writer produces.
Neither is OT-SES-262: an unsolicited `REFRESHED` or
control `PROBLEM` has the bytes of an answered one, and a refusal that depends on whether a `REFRESH` awaits is a state
of the session, not a property of the bytes (its scenarios: `client-unsolicited-refreshed`,
`client-unsolicited-control-problem`, `client-refreshed-on-anonymous-session`,
`client-second-refreshed-after-the-answer` and `client-refreshed-after-a-refused-refresh` of
`conformance/scenarios/refresh.json`). Other `frame-order` refusals that depend on the state of a stream or a session are
scenario-only in the same way: `second-open`, `message-after-end` and `duplicate-end` (`framing.json`),
`second-authenticate` and `anonymous-session` (`session.json`) and `refresh-before-ready` (`refresh.json`). The bound
of OT-SES-111 on `expiresIn` (greater than zero and at most 86,400,000,000 microseconds) is refused as a session
(`protocol-violation`), which is no frame reason: `session.json::authenticated-expires-in-zero-closes`,
`::authenticated-expires-in-above-the-ceiling-closes` and `refresh.json::client-refreshed-above-the-ceiling-closes` carry them, and
the golden `frame.golden.authenticated-at-the-ceiling` is the largest value a frame holds. The
reset code `internal-error` and the close code `internal-error` are already in the closed lists. The exchanges are
`conformance/scenarios/refresh.json` (`refresh-demote-deadline-expires`, `refresh-hook-throw-closes`,
`refresh-validation-deadline-expires`, `refresh-validation-refusal-keeps-session`) and
`conformance/scenarios/session.json` (`handshake-validation-deadline-expires`,
`handshake-validation-deadline-counts-from-the-validator`, `handshake-validation-throw-closes`, with
`authenticate-refused` for the refusal, and `client-handshake-timeout-no-hello`,
`client-handshake-timeout-no-authenticated`, `client-handshake-timeout-write-blocked-webtransport`,
`client-handshake-timeout-write-blocked-websocket`, `client-handshake-timeout-no-close-after-problem`,
`client-handshake-timeout-configured`, `client-handshake-timeout-token-provider-stalled`,
`client-handshake-token-provider-throws-fails-at-once`,
`client-handshake-token-provider-null-connects-anonymous`,
`client-handshake-token-provider-null-refused-by-server`,
`client-handshake-token-provider-empty-fails-at-once`,
`client-handshake-budget-ends-on-authenticated-despite-pending-write-completion`,
`client-handshake-problem-before-hello-closes-protocol-violation`,
`client-handshake-problem-with-detail-closes-protocol-violation`,
`client-handshake-authenticated-after-problem-closes-protocol-violation`,
`client-handshake-version-mismatch-fails-at-once`, `client-handshake-refused-reports-problem`,
`client-handshake-timeout-zero-refused`,
`client-handshake-timeout-above-max-refused` and `client-handshake-timeout-at-max-accepted` for OT-SES-228). The re-judge deadline
scenario also orders the `PROBLEM`: it follows the handler's return, and it is absent when the deadline abandons the
handler.
It also holds the frames of a file: a case with `"payload": "fileHead"` is a `MESSAGE` that is
judged as a frame and then its payload as a `FileHead` (OT-SES-113), and one with `"payload": "fileData"` is a `DATA`,
whose bytes are in no codec (OT-SES-114).

`agui-wire-vectors.json` is an informative vector file for carrying AG-UI 1.0 messages as OpenTransport `json`
values (see `docs/agui-mapping.md`). It is outside `manifest.json` and `vectors.schema.json`; it holds 141
golden cases (135 valid fixtures copied from the AG-UI 1.0 specification, MIT licence, attributed in
`THIRD-PARTY-NOTICES.md`, plus six adapter cases: one for an exact whole float above 2^53 and five for
optional AG-UI 1.0 event members absent from the upstream fixtures) paired with their canonical
OpenTransport JSON text and MessagePack bytes, and 18 refusal cases for values the `json` kind does not
carry.

`vectors.schema.json` (JSON Schema 2020-12) defines the vector-file format, `generator-diagnostics.schema.json`
the diagnostics file. `status` is `seed` while a file holds only the first verified cases, and `complete` when
it holds every case `manifest.json` plans (all of them now).

The fixture catalog is a stand-in with only what the vectors need: object types (`parent`, `parameters`, members
with `type`, optional `order` and `position`), enums (`underlying`, `flags`, members with `value`) and unions
(`cases` with `id`, `type` and `tag`). The catalog format is `spec/catalog.md` (section 13 of the protocol), and
`conformance/catalog/objects.catalog.json` is this fixture in that format: `tools/VectorGen` writes both, and
`tools/CatalogCheck` fails when they describe different types (they differ only in the form the catalog needs, an enum
value as a number instead of text). The runners still read this stand-in; they take the catalog form when their
adapters do. `position` is the rank of OT-WIRE-523 (OT-WIRE-524); a runner reads it and does not compute it.

## Regenerate and check

```text
dotnet run --project tools/VectorGen -- generate    # writes every file above
dotnet run --project tools/VectorGen -- check       # the same in memory; exit 1 on a difference or a cross-check finding
dotnet Scripts/CheckVectors.cs                      # the local gate: check, then SlotsCheck
dotnet test --project tools/VectorGen.Tests         # drift guard, re-reads every vector, counts, rules, banned terms
```

Generation is deterministic (stable order, LF, no timestamps). It needs `javac` and `java` (21), `node` (24) and
`gcc` with `libquadmath` on the path; their programs live in `tools/VectorGen/crosscheck/` as source and are
compiled into the git-ignored `artifacts/` at run time. A mismatch between an oracle and a case is a finding: the
tool writes nothing and exits 1.

## Case format

```json
{
  "id": "decimal128.golden.cohort-1.50",
  "kind": "decimal128",
  "expect": "golden",
  "rules": ["OT-WIRE-300", "OT-WIRE-301", "OT-WIRE-303", "OT-WIRE-306"],
  "groups": ["cohort"],
  "value": { "sign": 0, "coefficient": "150", "exponent": -2 },
  "msgpack": "d812303c0000000000000000000000000096",
  "json": "1.50",
  "checkedAgainst": ["dotnet", "java"]
}
```

| Field | Meaning |
| --- | --- |
| `id` | `<kind>.<expect>.<name>`, unique across all files |
| `kind` | a kind id from `spec/slots.json` |
| `slot` | the type expression of the slot when it is not the plain kind: `list<int32>`, `nullable<string>`, a fixture type, a closed generic such as `Page<int32>`; a map is `map<V>` with `string` keys and `map<uuid,V>` with `uuid` keys (OT-WIRE-511, 513); `tools/VectorGen` refuses `map<string,V>`, the second spelling that the catalog refuses as `non-canonical-type-expression` |
| `expect` | `golden`, `refuse`, `write-refuse` or `write-fold` (below) |
| `rules` | the `OT-WIRE` ids the case proves |
| `groups` | the design-lock guard groups the case belongs to (`decimal.json::negative-zero` is the group `negative-zero` of `decimal.json`); `golden-and-refusal` and `refusal-vectors` are file-level (the file holds both) and have no per-case tag |
| `status`, `openPoint` | `decided` (an owner ruling in the design lock, for example `P3`, `P4`) or `pending-owner` (the owner has not answered; allowed by the schema, and no vector carries it since P15 was resolved); absent when the case needs no marker |
| `value` | the typed value, language-neutral and exact (below) |
| `foldedValue` | for `write-fold`, the value a reader returns |
| `msgpack` | the MessagePack bytes, lowercase hex |
| `json` | the JSON text, exactly |
| `wire`, `input` | for `refuse`, the wire and the input (hex for `msgpack`, text for `json`); an empty `input` is an empty body |
| `inputHex` | for a `json` refusal whose input is not text (invalid UTF-8): the input bytes in hex |
| `reason` | for `refuse` and `write-refuse`, the reason code (`spec/slots.json` `reasons`) |
| `op`, `operands`, `mode`, `from`, `to`, `result` | for `decimal-arith.json`: the operation, its operands (values), the rounding mode, the kinds converted from and to, and the result (below) |
| `checkedAgainst` | the independent implementations that agree with the case (below) |

### Value encodings

The vector file is test data, not a wire, so big numbers are strings here.

| Kinds | `value` |
| --- | --- |
| integers, `duration`, `enum`, `flags` | `{ "int": "-128" }`, decimal digits (an enum or flags value is its integer) |
| binary floats | `{ "bits": "3ff8000000000000" }`, the IEEE bits in hex, most significant first |
| decimals | `{ "sign": 0, "coefficient": "150", "exponent": -2 }`; a value that is not a datum (NaN, for `write-refuse`) is given as `{ "bits": "…" }` |
| `string`, `uri`, `datetime`, `date`, `time`, `uuid` | `{ "text": "…" }`; a `datetime` or `time` for a sub-microsecond `write-refuse` has more than 6 fraction digits |
| `string` with an unpaired surrogate | `{ "utf16": "d800" }`, the UTF-16 code units in hex |
| `bytes` | `{ "bytes": "4142" }` |
| `boolean`, null | `{ "bool": true }`, `{ "null": true }` |
| `duration` finer than a microsecond | `{ "nanoseconds": "1500" }` (`write-refuse` only) |
| `list` | `{ "items": [ … ] }` |
| containers nested more than 8 deep (the depth vectors) | `{ "nested": 64 }` is 64 lists, one item per level, the innermost empty. `"shape"` names the container of each level, outermost first: `list` (the default), `map` (one member named `a` per level), `list-map` or `map-list` (the two alternating, starting with the named one). `"leaf"` is the one value the innermost container holds instead of nothing |
| `map`, objects, unions, `json` objects | `{ "members": [ { "name": "a", "value": … } ] }`, in wire order: an object by position (OT-WIRE-523), a union with `$type` first, a map or `json` object by key bytes; the `name` of an entry of a `map<uuid,V>` is the canonical lowercase text of its key, in ascending order of the 16 key bytes |

### What a runner asserts

- **`golden`:** `write(value)` equals `msgpack` and `json` byte for byte (each field present), and
  `read(msgpack)` and `read(json)` equal `value` exactly: bit-exact for floats, the same datum
  (exponent included) for decimals.
- **`refuse`:** `read(input)` on `wire` fails with exactly `reason`, and yields no value.
- **`write-refuse`:** `write(value)` fails with exactly `reason`.
- **`write-fold`:** `write(value)` equals `msgpack` and `json`, and reading them returns
  `foldedValue`.
- **arithmetic:** the result of `op` on `operands` equals `result` (a decimal128 datum, exponent included, or
  for `compare` the integer -1, 0 or 1), or the operation fails with `reason`. `divide` rounds the exact quotient
  once to the exponent of its third operand with `mode`; `quantize` gives the exponent of its second operand
  (extending with zeros if needed); `round` keeps at most `digits` fraction digits and never extends; `add`,
  `subtract` and `multiply` keep the IEEE preferred exponent and fail with `range` when the exact result needs
  more than 34 digits at any exponent, and with `non-finite` when it is above the largest value. A `convert`
  keeps the datum (sign, coefficient and exponent) and fails with `range` when the target cannot hold exactly that
  datum; `fixed96` is a 96-bit coefficient with a scale of 0 to 28 (the shape of `System.Decimal`).

A case whose subject is a member of an object (a hole marker in a `binary16` position) names the kind of the
whole slot; its reason is one a member kind can give.

## How cases are checked (`checkedAgainst`)

A case lists every independent implementation that produced or confirmed it. `dotnet` is always present: the
reference strict codec of `tools/VectorGen` (written from the spec with big integers) agreed, and where a .NET
type exists the type agreed too. Allowed entries: `dotnet`, `java`, `node`, `c`, `dart-native`, `dart-wasm`,
`rust`.

| Check | Applied to |
| --- | --- |
| `dotnet`: BID bits equal `Decimal32/64/128.EncodeBinary(Parse(text))`; the NaN, infinity and negative-zero patterns decode as such | decimal goldens, MessagePack refusals of NaN, infinity and negative zero |
| `dotnet`: the MessagePack bytes equal an encoder over `BinaryPrimitives` (shortest int formats, `Int128`, `UInt128`); `ToString` of the typed value is the JSON text; `TryParse` of the type refuses the out-of-range tokens | integers and `duration` |
| `dotnet`: `Half`, `float` and `double` give the bits and the shortest text (`"R"` re-laid out by the ECMAScript layout); parsing a refused text gives infinity or another text | binary16, binary32, binary64 |
| `dotnet`: `Guid` bytes (big-endian), `Convert.ToBase64String`, `DateTimeOffset`, `DateOnly` and `TimeOnly` parse the canonical text | uuid, bytes, datetime, date, time goldens |
| `dotnet`: `Uri.TryCreate` as an absolute URI and `OriginalString` equal to the text (every golden is held: that is the point of the grammar of number-text.md section 9; .NET accepts a space and non-ASCII and refuses fewer texts than the grammar, so it cannot confirm a refusal; the entry `dotnet` of `checkedAgainst` stays the reference codec, as the paragraph above says) | uri goldens |
| `dotnet`: every key of a `map<uuid,V>` golden parses as a `Guid`, its canonical text is the key, the keys ascend by the big-endian bytes `Guid` writes and by the ordinal order of the texts, and the MessagePack bytes hold each key as `d811` and its 16 bytes | uuid-keyed map goldens |
| `dotnet`: `Decimal128` operators, `Round` and `Quantize` give the result and overflow gives infinity; the casts to `Decimal64`, `Decimal32` and `decimal` and back are exact only when value and quantum survive | decimal-arith (not the rounding modes at a positive quantum, which `Round` cannot express) |
| `java`: `BigInteger` gives the value, range and canonical text of an integer token | integers and `duration`, JSON |
| `java`: `BigDecimal` gives the datum, the range, the negative zero and `toString()` equals the text | decimal32/64/128, JSON |
| `java`: `Double` and `Float` parse and the shortest digits (found by rounding the exact value to the least precision that parses back, because `Double.toString` prints two digits at least) laid out by the ECMAScript layout | binary32 and binary64, JSON; binary16 value and range only (Java has no half-precision text) |
| `java`: `BigDecimal` add, subtract, multiply with `MathContext.DECIMAL128`, `divide` and `setScale` with the rounding mode; digits, exponent range and bit width for the conversions | decimal-arith |
| `node`: `BigInt` for integers; `Number`, `String(x)` and `Math.fround` for binary64 and binary32 | integers, binary64 text, binary32 value and range |
| `node`: `JSON.stringify` equals the canonical string text, `TextDecoder` with `fatal` refuses invalid UTF-8, `Buffer` base64 round trip | strings and bytes, JSON |
| `node`: one regular expression composed from the ABNF of number-text.md section 9 (the reference codec parses the same text by hand) gives the verdict, and the bound of 8,192 bytes comes first | uri goldens and the refusals that the grammar or the bound decides, both wires (a refusal that an escape, a raw control character, invalid UTF-8 or a header decides is judged by the reference codec only) |
| `c`: GCC `__float128` with `libquadmath` (`strtoflt128`, `quadmath_snprintf`) gives the bits, the range and the shortest digits | binary128, JSON |

Where an oracle cannot judge a case (a syntax-level refusal, a layout nothing else implements) it is not listed.
`objects.json` and most of `wire.json` list only `dotnet`: no other implementation of the object and collection
layouts exists yet; the Dart and Rust runners add `dart-native`, `dart-wasm` and `rust`.

### The pass test of the `uri` kind (`tools/UriHoldCheck`)

The grammar of `uri` (`spec/number-text.md` section 9) is narrowed to the texts that the platform URI types hold, so a
reader in no language refuses what its platform cannot build. One pass test decides it, with the platform differences
that the table states, and `tools/UriHoldCheck` runs it:

```text
dotnet run --project tools/UriHoldCheck -- [--count N] [--seed S] [--result tools/UriHoldCheck/RESULT.md]
```

It needs `dotnet`, `java` (21, single-file source launch) and `dart`; nothing is fetched. It generates N texts of the
grammar (the reference parser `tools/VectorGen/UriText.cs` decides what is one): every scheme name of
`tools/UriHoldCheck/iana-uri-schemes.txt` that the grammar accepts (the names of the IANA registry, vendored with its
provenance and date), the platform special names (`http https ftp gopher ldap nntp telnet net.tcp ws wss urn about
javascript blob jar resource view-source`, in lower, upper and capitalized case; the excluded names are not generated
because the grammar refuses them, they are shown as exclusions), the shapes (scheme lengths 2 and 64), hosts of every
class (names, 63-byte labels, 253-byte names, digit-only names, IPv4-like names, IPv6 forms), ports up to thousands of
leading zeros, paths, queries and fragments, then fuzzed combinations up to N. For each text the platform must pass:

| Platform | Pass test |
| --- | --- |
| .NET `System.Uri(text, UriKind.Absolute)` | builds; `Scheme` equals the scheme of the grammar (compared without regard to case, .NET lower-cases it); `Host` equals the host (without regard to case, an IPv6 address by value), except when `HostNameType` is `IPv4` (.NET reads `127.1` as 127.0.0.1); `Port` equals the explicit port; `Query` and `Fragment` equal those of the text (percent-encodings compared as RFC 3986 section 6.2.2 normalizes them), except that the parsers of `ftp`, `gopher`, `telnet` and `nntp` hold the query in the path (`%3F`), so the query of those is not compared; `OriginalString` equals the text (by the contract of the API: it is the argument, so it is not evidence) |
| Java `java.net.URI` | builds; `getScheme` as above; `getHost` equals the host (an IPv6 address by value) and `getPort` the port, except where Java reads a registry-based authority (`getHost` is null, for a hostname whose last label starts with a digit and is not an address, `a.1`, `127.1`): then the raw authority must equal the authority of the text; `getRawQuery` and `getRawFragment` as above; `toString` equals the text (by contract, not evidence) |
| Dart `Uri.parse` | builds; `scheme` (lower-cased by Dart), `host` (lower-cased, an IPv6 address by value, a numeric name kept as written) and `port` equal those of the grammar; `query` and `fragment` as above; `toString` is NOT required to equal the text (Dart normalizes: `HTTP://EXAMPLE.com/a%7e` becomes `http://example.com/a~`), so Dart keeps the original text in the wrapper (OT-WIRE-422) |

The path is not compared on any platform: they remove dot segments and change the case of its percent-encodings.

The tool prints, per platform, how many texts were held and the failures grouped by scheme; then, for every shape and
name that the grammar excludes, what each platform did with sample texts (lower, upper and capitalized case for a name:
the evidence lines of `number-text.md` section 9). It exits 1 when a platform does not hold a text of the grammar or
when no platform fails on the samples of an exclusion (an exclusion nobody needs is a reason to relax the grammar), and
2 when a platform did not run. `tools/UriHoldCheck/RESULT.md` is the
output of the last run (per-platform counts, the platform versions and the evidence table). It is not part of
`dotnet test`: it starts `java` and `dart`.

The reference algorithms behind the seeds were also run in bulk (scratch program, not checked in):

| Run | Result |
| --- | --- |
| 200,000 random decimal data (all three widths, coefficients of 1 to p digits, the full exponent range, both signs): reference encode vs .NET `EncodeBinary`, decode, text and strict parse | 0 mismatches |
| every finite binary16 bit pattern: reference shortest text vs .NET `Half.ToString("R")` re-laid out | 0 mismatches |
| 300,000 binary32 and 300,000 binary64 patterns (random, subnormals, the plain-fraction range): the same comparison | 0 mismatches |
| 400,000 random texts built from URI fragments, IP literals, percent signs, spaces and non-ASCII characters (44,723 accepted by the first, whole-RFC draft of the grammar; the draft is not in the repository, the row says how the two implementations were first compared): the hand-written grammar of the reference codec vs the ABNF regular expression of `node` | 0 mismatches |
| 1,000,000 texts generated from the final grammar by `tools/UriHoldCheck` (520 scheme names, hosts of every class, ports up to thousands of leading zeros): the pass test on `System.Uri`, `java.net.URI` and Dart `Uri.parse`; the result of that run is `tools/UriHoldCheck/RESULT.md`, and two more seeds of the same size gave the same | 0 texts not held on any platform |
| 100,000 one-to-three-character mutations of 200,000 texts of the final grammar (30,828 accepted): the hand-written grammar of the reference codec vs the ABNF regular expression of `node` (scratch run, not checked in) | 0 mismatches |
| 20,000 of the binary64 texts against Node.js `String(x)` | 0 mismatches |
