<!--
  Copyright (c) 2026 Objective Holdings Inc.
  SPDX-License-Identifier: LicenseRef-Objective-Holdings-Spec-1.0
  OpenTransport Specification. Free to implement under SPEC-LICENSE.md; grants no right to our code.
-->
# OpenTransport protocol

Status: section 4 (wire forms) is normative text here; section 13 is normative in `catalog.md`; sections
1, 2, 5 to 12 and 14 are normative in `session.md` (the session and RPC protocol, rule ids `OT-SES-nnn`),
as the list below says. Section 3 is normative in `session.md` section 2.3 (the session codec) and 10.3
(the REST media types).

The key words MUST, MUST NOT, SHOULD and MAY are to be read as described in RFC 2119 and RFC 8174
when, and only when, they appear in capitals.

1. Transports and selection: `session.md` section 2 (WebTransport first, WebSocket fallback section 11, REST projection section 10)
2. Frame: `session.md` section 3 (type, varint length, payload; limits section 12; terminal frames section 5.4)
3. Codecs and media types: `session.md` sections 2.3 and 10.3
4. Wire forms (normative, below)
5. Operation shapes: `session.md` section 5 (unary, server-stream, client-stream, duplex, and in catalog format 1.1 file-download and file-upload; `push` section 8; no datagram in protocol 1)
6. Hubs: `session.md` section 8 (a hub per session, the client channel, `push`)
7. REST projection: `session.md` section 10
8. Errors: `session.md` section 6 (RFC 9457 problem details on every transport)
9. Record hubs: `session.md` section 9
10. Authentication, sessions, revocation: `session.md` sections 2.4 and 4.3 to 4.7 (refresh in place: 4.5)
11. Cancellation and deadlines: `session.md` section 7
12. Limits and fairness: `session.md` section 12
13. Catalog (OpenTransportApi 1.1): normative in `catalog.md`, with `catalog.schema.json` and `tools/CatalogCheck`
14. Version negotiation: the protocol token (`session.md` 2.3), the catalog version in the hello (`session.md` 4.2), the WebTransport draft (`draft-matrix.md`)

See `draft-matrix.md` for the WebTransport-over-HTTP/3 draft capability table.

## 4. Wire forms

This section implements these design lock decisions (quoted from `DESIGN-LOCK.md`):

- **D4:** "every type has exactly one wire form on every wire; readers refuse every other form;
  numbers are numeric, enums are integers, decimals and GUIDs and dates use the forms in
  `spec/protocol.md` section 4."
- **D10:** the serializers "have no user-visible options, resolvers, converters, naming policies,
  contexts, switches or attributes that can alter a wire form ... One slot table in the catalog
  drives the C# serializers, the Dart codecs, REST bodies and OpenAPI 3.2 schemas ... Readers
  refuse every other form (no leniency, no case-insensitivity, no aliases)."
- **D11:** "the money and decimal slot is IEEE 754-2008 decimal, with Decimal128 as the general
  decimal and Decimal32 and Decimal64 also fully supported as their own slot kinds ... The slot
  table covers the full IEEE 754 set."
- **D12:** "in JSON only strings and dates and times are text. Every other numeric kind is a real
  JSON number with one canonical text ... GUIDs and base64 bytes have no numeric form and stay
  text."
- **D13:** "there is no wire-profile extension point."
- **D14:** "no float or decimal slot carries NaN or infinity on any wire. Decimals fold negative
  zero to positive zero on write and refuse it on read; binary floats carry negative zero ...
  `duration` is a kind: an int64 count of microseconds, a JSON number. The decimal JSON text is the
  to-scientific-string form. Decimals and the wider kinds use MessagePack ext codes 0x12
  decimal128, 0x13 decimal64, 0x14 decimal32, 0x15 int128, 0x16 uint128, 0x17 binary128, 0x18
  binary16 (GUID stays 0x11; 0x10 is retired and never reused)."
- **D15:** "the Dart package targets native and dart2wasm. Both hold the 64-bit and wider kinds
  exactly. dart2js is unsupported for 1.0: the browser target is dart2wasm only."

The machine-readable slot table `spec/slots.json` is the single source of the per-kind facts this
section states in words. A disagreement between this text and `slots.json` is a defect in the
specification; `tools/SlotsCheck` checks the parts a program can check. The number-text grammars
and algorithms in `spec/number-text.md` are normative.

Every MUST below carries a conformance id `OT-WIRE-nnn`. `vectors/manifest.json` lists the vector
files that cover each id. A reader refusal is an error that carries one reason code from the closed
list `reasons` in `spec/slots.json`; the vector files use the same codes. Examples are hex bytes
(MessagePack) or JSON text.

### 4.1 Kinds and the slot table

The wire carries values of 35 kinds, each a row of `spec/slots.json`:

| Category | Kinds |
| --- | --- |
| signed integers | `int8`, `int16`, `int32`, `int64`, `int128` |
| unsigned integers | `uint8`, `uint16`, `uint32`, `uint64`, `uint128` |
| binary floats | `binary16`, `binary32`, `binary64`, `binary128` |
| decimals | `decimal32`, `decimal64`, `decimal128` |
| scalars | `boolean`, `string`, `bytes`, `uuid`, `uri` |
| time | `datetime`, `date`, `time`, `duration` |
| enumerations | `enum`, `flags` |
| structural | `list`, `map`, `ref` (an object), `generic`, `union`, `json`, `nullable` |

All 35 kinds have the status `stable` in `slots.json`. The owner adopted `union` and `json`
(`docs/design/s0-open-points.md`, point P2).

The catalog names a kind; it never describes a form. The form of a kind is fixed by this section
and `slots.json`. Nothing (a catalog field, an option, an attribute or a negotiation) changes it.

### 4.2 Rules for every kind

- **OT-WIRE-001.** A writer MUST produce exactly the form this section gives for the value's kind,
  and a reader MUST accept exactly that form. Every value therefore has one byte string on
  MessagePack and one text on JSON, and `write(read(bytes)) == bytes` holds for every accepted
  input.
- **OT-WIRE-002.** A reader MUST refuse a token of another kind or format than the slot expects
  (`wrong-type`): a `str` where an `int64` is expected, or a JSON string that holds a number.
- **OT-WIRE-003.** A reader MUST refuse input that ends before a value is complete (`under-read`),
  including an ext or `bin` payload shorter than its header declares.
- **OT-WIRE-004.** A reader MUST refuse bytes after the end of a body's top-level MessagePack value
  (`trailing-bytes`). On JSON the bytes after the top-level value are `syntax` (OT-WIRE-026).
- **OT-WIRE-005.** A reader MUST NOT map a refused form to null, a default, the nearest value or
  any other value. A refusal is an error that names one reason code, and the read yields no value.
- **OT-WIRE-006.** A writer MUST refuse a value outside the kind's value set, and MUST NOT round,
  truncate or replace it. The one exception is the decimal negative-zero fold (OT-WIRE-305), which
  replaces a value by an equal one.
- **OT-WIRE-007.** When one token or header has more than one fault, a reader MUST report the first
  of them in the order below, and the vectors check the reason. The order covers the faults of one
  token. A path that names a value in a refusal (a finding, a message, a log line) holds peer text wherever it holds the
  key of a `map` or the name of a `json` object member: a reader MUST write such a segment escaped (a control
  character, U+2028, U+2029 and a format character as an escape, never raw), and `session.md` section 14 requires a server to
  escape every peer-controlled string it logs.

  When a body has faults in different tokens, the first faulty token in text order decides,
  whatever kind of fault the later ones are: a reader reports it and reads nothing after it. A
  `wrong-type` value before a `syntax` error later in the text is `wrong-type`, and a `syntax`
  error before a `wrong-type` value is `syntax`. A fault belongs to the byte where a reader can name
  it:

  - A token that starts a kind of token the slot does not take is `wrong-type` at its first byte
    (`null-not-allowed` for `null` and `c0`), whatever else is wrong inside the token. A byte that no
    token starts with is `syntax` in every slot.
  - A fault of the token's own bytes (a malformed escape, invalid UTF-8, a number or a literal that
    ends early, a text that is cut) belongs to the byte that shows it.
  - A fault that needs the whole token (a canonical text, a range, the grammar of the text of a
    kind) belongs to the end of the token, after any fault inside it.
  - A key that is out of order or repeated belongs to that key, and a member that is missing to the
    end of its object.
  - Bytes after the top-level value come last (`trailing-bytes`, or `syntax` on JSON, OT-WIRE-026).

  Within one JSON string the first fault in the bytes wins: `"\ud800\x"` is `non-canonical-text`
  and `"\x\ud800"` is `syntax`. (Point P20.)

  MessagePack, for one slot:

  1. No byte left (`under-read`). The byte `c1` (`syntax`), in every slot.
  2. `c0` in a slot that is not nullable and not `json` (`null-not-allowed`), a map key included.
  3. A token of another format than the slot's (`wrong-type`), except in an ext slot, where
     `fixext 1`, `ext 8`, `ext 16` and `ext 32` are `ext-mismatch`, and a `fixext 2`, `4`, `8` or
     `16` is judged by its code (`ext-mismatch`), then its width (`length`), then its payload
     (`under-read`), so that the timestamp `d6 ff` in a `decimal128` slot is `ext-mismatch` and the
     right code in the wrong width with a short payload is `length`. In a slot that is not an ext
     slot every ext token is `wrong-type` (OT-WIRE-015).
  4. An integer: a header cut short (`under-read`), then the shortest form (`non-shortest`), then
     the kind's range (`range`). `d3 ffffffffffffffff` in a `uint64` slot is `non-shortest`, and
     its shortest form `ff` is `range`.
  5. A `str`, `bin`, `array` or `map`: a header cut short (`under-read`), then the shortest header
     (`non-shortest`), then a declared length or count that needs more bytes than remain
     (`under-read`, OT-WIRE-601), then for an `array` or `map` the depth (`depth`, OT-WIRE-603),
     then the contents (a `str` that is not UTF-8 is `invalid-utf8`).

  JSON, for one number token: the RFC 8259 grammar first (`syntax`; a token that ends early such as
  `-`, `1.` or `1E+` is `syntax`), then the length bound (`too-long`), then the rules of the kind
  (`number-text.md` section 0). `+11111` in an `int8` slot is `syntax`, not `too-long`.

### 4.3 MessagePack

- **OT-WIRE-010.** A writer MUST use only these MessagePack formats: `nil` (`c0`), `false` (`c2`),
  `true` (`c3`), positive fixint, negative fixint, `uint 8` to `uint 64` (`cc`–`cf`), `int 8` to
  `int 64` (`d0`–`d3`), `float 32` (`ca`), `float 64` (`cb`), the `str`, `bin`, `array` and `map`
  families, and `fixext 2`, `fixext 4`, `fixext 8` and `fixext 16` with the codes of OT-WIRE-013.
  A reader MUST refuse every other format: `c1` (`syntax`); `fixext 1`, `ext 8`, `ext 16`,
  `ext 32` and the timestamp extension (type −1) (`ext-mismatch` in an ext slot, `wrong-type` in
  any other slot, OT-WIRE-015).
- **OT-WIRE-011.** Every `str`, `bin`, `array` and `map` header MUST use the shortest format that
  holds its length: fixstr up to 31 bytes, then `str 8`, `str 16`, `str 32`; `bin 8`, `bin 16`,
  `bin 32`; fixarray up to 15 items, then `array 16`, `array 32`; fixmap up to 15 entries, then
  `map 16`, `map 32`. A reader MUST refuse a longer header (`non-shortest`).
- **OT-WIRE-012.** A slot whose form is a `fixext` MUST be written with that exact `fixext` width
  and ext code. A reader MUST refuse another ext code (`ext-mismatch`) and the right code in a
  `fixext 2`, `4`, `8` or `16` of another width (`length`); a `fixext 1` and the `ext` formats are
  `ext-mismatch` whatever their code (OT-WIRE-010).
- **OT-WIRE-013.** The ext codes are:

  | Code | Kind | Header |
  | --- | --- | --- |
  | `0x10` | retired, never assigned again | refused |
  | `0x11` | `uuid` | `d8 11` |
  | `0x12` | `decimal128` | `d8 12` |
  | `0x13` | `decimal64` | `d7 13` |
  | `0x14` | `decimal32` | `d6 14` |
  | `0x15` | `int128` | `d8 15` |
  | `0x16` | `uint128` | `d8 16` |
  | `0x17` | `binary128` | `d8 17` |
  | `0x18` | `binary16` | `d5 18` |
  | `0x19`–`0x1f` | reserved for later OpenTransport kinds | refused |

  A reader MUST refuse every code that is not assigned (`ext-mismatch`). A later version MUST NOT
  assign `0x10`.
- **OT-WIRE-014.** A `str` payload MUST be well-formed UTF-8 (RFC 3629): no overlong sequence, no
  encoded surrogate (U+D800–U+DFFF), nothing above U+10FFFF and no truncated sequence. A reader
  MUST refuse any other payload (`invalid-utf8`). This applies to every `str`, map keys and member
  names included.
- **OT-WIRE-015.** The reasons `ext-mismatch` and `length` belong to the ext slots only: `uuid`,
  `int128`, `uint128`, `binary16`, `binary128` and the decimals. In every other slot (the integers
  up to 64 bits, `binary32`, `binary64`, `boolean`, `string`, `uri`, `bytes`, the date and time kinds and
  the structural kinds) a reader MUST refuse every ext token, the timestamp extension included, as
  a token of another format (`wrong-type`).

### 4.4 JSON

- **OT-WIRE-020.** A JSON body MUST be one RFC 8259 JSON text in UTF-8, with no byte order mark
  and no whitespace outside strings (design lock D16). A reader MUST refuse a byte order mark, whitespace outside
  strings, comments, trailing commas and any token RFC 8259 does not define, `NaN` and `Infinity`
  included (`syntax`). A trailing comma is `syntax` at the byte after it, where a `]` or `}` starts no
  token (`[1,]`, `{"a":1,}`). (Point P27.)
- **OT-WIRE-021.** A reader MUST refuse an object (of an object kind or a `map`) that holds the
  same key twice. The reason is `duplicate-key` for an object kind (OT-WIRE-526); for a `map` or a
  `json` object it is `duplicate-key` when the second key follows the first and `unsorted-key`
  otherwise (OT-WIRE-512).
- **OT-WIRE-022.** A writer MUST write a string as `"`, then every code point raw in UTF-8 except
  these, then `"`: `"` as `\"`; `\` as `\\`; U+0008, U+0009, U+000A, U+000C and U+000D as `\b`,
  `\t`, `\n`, `\f` and `\r`; every other code point from U+0000 to U+001F as `\u00` and two
  lowercase hex digits. A reader MUST refuse every other escape that RFC 8259 defines, `\/`, `\u`
  escapes of any other code point (`\u0041`, `\u00e9`, `\u0008`, `\u0022`, `\u007f`), uppercase hex
  digits and every escaped surrogate (`\ud800`, `\udc00`, a pair such as `\ud83d\ude00`)
  included (`non-canonical-text`), and a raw U+0000–U+001F (`syntax`). A text that is not an escape
  RFC 8259 defines is OT-WIRE-027.
- **OT-WIRE-023.** An object member name MUST be written without escapes. A reader MUST refuse a
  member name that holds an escape (`escaped-name`): any escape OT-WIRE-027 admits, the canonical ones
  (`\n`, `\"`), `\/` and every `\u` escape (`\u0061`, `\u0041`, `\ud800`) included, even one that decodes to
  the expected name. The first escape decides and nothing after it in the name is judged. An escape that
  is malformed is `syntax`, and one that the text ends inside is `under-read` (OT-WIRE-027), because that
  is a fault of the bytes of the token itself (OT-WIRE-007); a fault before the first escape (a raw
  U+0000–U+001F, invalid UTF-8) comes first. The `$type` key of a union is a member name like any other.
  The keys of a `map` with `string` keys are ordinary strings and follow OT-WIRE-022; the keys of
  a `map` with `uuid` keys are `uuid` text and follow OT-WIRE-028 (OT-WIRE-513). (Point P27.)
- **OT-WIRE-024.** A JSON string MUST be well-formed UTF-8 (`invalid-utf8`, as OT-WIRE-014). A
  writer whose strings are UTF-16 MUST refuse an unpaired surrogate (`unpaired-surrogate`) and MUST
  NOT replace it. An escaped surrogate such as `\ud800` is refused under OT-WIRE-022.
- **OT-WIRE-025.** A reader MUST decide every number from the exact bytes of the number token. It
  MUST NOT convert the token to a binary floating-point or fixed-width integer value first and
  decide from that value. (A reader that parses through a double loses `9007199254740993`, the
  cohort of `1.50` and the sign of `-0`.)
- **OT-WIRE-026.** A JSON text that ends before its value is complete MUST be refused `under-read`:
  empty input, a text that ends inside a string, an escape or a literal (`tru`, `"ab\`), and a text
  with an array or object still open (`[1,2`, `{"a":1`). A text that no continuation can complete
  (`trux`, `[1;`, a byte that no JSON token starts with) is `syntax`. Bytes after the end of the
  top-level value, whitespace included (design lock D16), MUST be refused `syntax`, never
  `trailing-bytes`, which is the MessagePack reason of OT-WIRE-004. A number token is judged on its
  own bytes, so a token that ends early (`-`, `1.`, `1E+`) is `syntax`, as OT-WIRE-007 says.
- **OT-WIRE-027.** In a JSON string a backslash MUST be followed by one of `"`, `\`, `/`, `b`, `f`,
  `n`, `r`, `t` or by `u` and four hex digits (either case). A reader MUST refuse every other
  escape as `syntax` (`\x`, `\U0041`, `\'`, `\u12`, `\u12G4`), and a text that ends inside an escape
  as `under-read` (OT-WIRE-026). An escape that this grammar admits but OT-WIRE-022 never writes is
  `non-canonical-text`, not `syntax`.
- **OT-WIRE-028.** A JSON string that carries the text of `bytes`, `uuid`, `uri`, `datetime`, `date` or
  `time` MUST hold no escape at all. A reader MUST refuse one that does (`non-canonical-text`),
  whatever the escape decodes to (`"QQ\u003d\u003d"`, a date followed by `\n`), before it applies
  the kind's grammar. A raw U+0000–U+001F in it is `syntax` first (OT-WIRE-022).

### 4.5 Integers

- **OT-WIRE-100.** `int8`, `int16`, `int32`, `int64`, `uint8`, `uint16`, `uint32` and `uint64`
  MUST be written in the MessagePack int family. A reader MUST refuse a value outside the kind's
  range (`range`): `int8` −128..127, `int16` −32768..32767, `int32` −2^31..2^31 − 1, `int64`
  −2^63..2^63 − 1, `uint8` 0..255, `uint16` 0..65535, `uint32` 0..2^32 − 1, `uint64` 0..2^64 − 1.
- **OT-WIRE-101.** A non-negative value MUST be written as a positive fixint (0..127) or, above
  127, in the smallest of `uint 8`, `uint 16`, `uint 32` and `uint 64` that holds it. A negative
  value MUST be written as a negative fixint (−32..−1) or, below −32, in the smallest of `int 8`,
  `int 16`, `int 32` and `int 64` that holds it. A reader MUST refuse any other encoding
  (`non-shortest`), a non-negative value in an `int` format included. Byte length alone does not
  decide: `2147483647` is `ce 7fffffff`, and the equally long `d2 7fffffff` is refused.
- **OT-WIRE-102.** On JSON an integer MUST be written as its canonical integer text
  (`number-text.md` section 2): `-?(0|[1-9][0-9]*)`, with a minus sign only for a negative value.
  A reader MUST refuse a leading `+` and a leading zero (`+1`, `01`), which are not a JSON number
  (`syntax`, OT-WIRE-020), `-0`, a fraction (`1.0`) and an exponent (`1e3`, `1E+0`), which are a
  JSON number that is not canonical (`non-canonical-text`), a quoted number (`wrong-type`), and a
  value outside the kind's range (`range`). (Point P55.)
- **OT-WIRE-103.** A reader MUST refuse an integer token longer than the kind's longest text
  before it parses the token (`too-long`): `int8` 4, `int16` 6, `int32` 11, `int64` 20, `int128`
  40, `uint8` 3, `uint16` 5, `uint32` 10, `uint64` 20 and `uint128` 39 bytes.
- **OT-WIRE-104.** `int128` MUST be written as `fixext 16` code `0x15` with the 16-byte two's
  complement value, big-endian, and `uint128` as `fixext 16` code `0x16` with the 16-byte unsigned
  value, big-endian. This holds for every value, however small: `int128` 5 is `d8 15`, fifteen
  `00` bytes and `05`. A reader MUST refuse a 128-bit kind in the int family (`wrong-type`).
- **OT-WIRE-105.** On JSON, `int128` and `uint128` MUST be written as canonical integer text
  (OT-WIRE-102), in full.

### 4.6 Binary floats

- **OT-WIRE-200.** `binary16` MUST be written as `fixext 2` code `0x18` with its 2 IEEE 754 bytes,
  `binary32` as `float 32` (`ca`) with 4 bytes, `binary64` as `float 64` (`cb`) with 8 bytes, and
  `binary128` as `fixext 16` code `0x17` with 16 bytes, all big-endian. A reader MUST refuse
  another width (`ca` in a `binary64` slot, `cb` in a `binary32` slot) and an integer
  (`wrong-type`).
- **OT-WIRE-201.** No binary float slot carries NaN or an infinity, on any wire. A writer MUST
  refuse them (`non-finite`), and a reader MUST refuse their bits, quiet or signalling, with any
  payload (`non-finite`).
- **OT-WIRE-202.** Negative zero MUST be carried: its bits on MessagePack (`cb 8000000000000000`)
  and the text `-0` on JSON. A reader MUST return negative zero for it.
- **OT-WIRE-203.** On JSON a binary float MUST be written as the shortest-digits text for its
  width in the ECMAScript layout (`number-text.md` section 3). A reader MUST refuse every other
  text, even one that rounds to the same value (`non-canonical-text`): `1.0`, `1E+21`, `1e21`, and
  `0.10000000149011612` in a `binary32` slot.
- **OT-WIRE-204.** A reader MUST refuse a JSON number whose value rounds to an infinity in the
  slot's width (`range`): `1e+309` for `binary64`, `65520` for `binary16`. A text whose value
  rounds to a finite value but is not that value's canonical text is refused under OT-WIRE-203.
- **OT-WIRE-205.** Subnormal values MUST be carried like any other finite value: `5e-324`,
  `binary32` `1e-45`, `binary16` `6e-8`.
- **OT-WIRE-206.** A reader MUST refuse a binary float token longer than the width's longest text
  before it parses the token (`too-long`): `binary16` 11, `binary32` 22, `binary64` 25 and
  `binary128` 44 bytes.

### 4.7 Decimals

The decimal kinds are the IEEE 754-2008 decimal interchange formats with the binary integer
significand (BID) encoding:

| Kind | Bytes | Digits p | Exponent q range | Bias | Header |
| --- | --- | --- | --- | --- | --- |
| `decimal32` | 4 | 7 | −101..90 | 101 | `d6 14` |
| `decimal64` | 8 | 16 | −398..369 | 398 | `d7 13` |
| `decimal128` | 16 | 34 | −6176..6111 | 6176 | `d8 12` |

A datum is a triple (sign, coefficient c, exponent q) with 0 ≤ c < 10^p. Its value is
(−1)^sign × c × 10^q. Data with equal values and different exponents (`1.50` and `1.5`) are
members of one cohort, and they are distinct data.

- **OT-WIRE-300.** A decimal MUST be written as the kind's `fixext` header, followed by the BID
  encoding of the datum as one unsigned integer of the kind's width, big-endian (`number-text.md`
  section 5 gives the bit layout).
- **OT-WIRE-301.** A writer MUST use the small form (the two bits after the sign are not `11`) when
  c < 2^23, 2^53 or 2^113 (for 32, 64 and 128 bits), and the large form otherwise. A reader MUST
  refuse a coefficient of 10^p or more in either form (`non-canonical`). For `decimal128` every
  large form is therefore refused, because 10^34 − 1 < 2^113.
- **OT-WIRE-302.** A reader MUST refuse the NaN bit patterns (the five bits after the sign are
  `11111`) and the infinity bit patterns (`11110`) (`non-finite`). A writer MUST refuse NaN and both
  infinities (`non-finite`).
- **OT-WIRE-303.** A writer MUST NOT change the cohort: `1.50` is written with exponent −2 and
  `1.5` with exponent −1, on both wires. A reader MUST return the datum, exponent included. Neither
  side normalizes.
- **OT-WIRE-304.** A reader MUST refuse a datum with sign 1 and coefficient 0 on both wires
  (`negative-zero`): the bits, and the texts `-0`, `-0.00` and `-0E+3`.
- **OT-WIRE-305.** A writer MUST write a negative zero (with any exponent) as positive zero with
  the same exponent. This fold is the only replacement a writer makes (OT-WIRE-006).
- **OT-WIRE-306.** On JSON a decimal MUST be written as the to-scientific-string text of the datum
  (`number-text.md` section 4): `1.50`, `1E+3`, `0E-8`, `-1.234E-7`. A reader MUST refuse every
  other text (`non-canonical-text`): `1e+3`, `1E3`, `1E+03`, `1000E+0`, `1.0E+0`, and `0.0000001`
  (the datum (1, −7) is written `1E-7`).
- **OT-WIRE-307.** A reader MUST refuse a JSON decimal whose datum does not exist in the kind:
  more than p significant digits, or an exponent outside the q range (`range`). Neither side
  clamps or rounds. `1.5E+6144` is refused for `decimal128`, because its datum would need
  q = 6143; the member of that value's cohort with the largest exponent is
  `1.500000000000000000000000000000000E+6144`.
- **OT-WIRE-308.** A reader MUST refuse a decimal token longer than the kind's longest text before
  it parses the token (`too-long`): `decimal32` 15, `decimal64` 24 and `decimal128` 42 bytes.

### 4.8 Boolean, string, bytes, uuid and uri

- **OT-WIRE-400.** `boolean` MUST be `c2` / `c3` on MessagePack and `false` / `true` on JSON.
- **OT-WIRE-401.** `string` MUST be written in the `str` family on MessagePack (OT-WIRE-011,
  OT-WIRE-014) and as a JSON string (OT-WIRE-022, OT-WIRE-024). A reader MUST refuse `bin` in a
  `string` slot (`wrong-type`).
- **OT-WIRE-402.** `bytes` MUST be written in the `bin` family on MessagePack (OT-WIRE-011). A
  reader MUST refuse `str` and an array of integers (`wrong-type`).
- **OT-WIRE-403.** On JSON, `bytes` MUST be a string holding RFC 4648 section 4 base64 text
  (alphabet `A`–`Z`, `a`–`z`, `0`–`9`, `+`, `/`), padded with `=` to a multiple of 4 characters,
  with nothing else in it, and with the unused bits of the last character zero. A reader MUST
  refuse unpadded text, the URL-safe alphabet, whitespace, line breaks and non-zero unused bits
  (`QR==` for the one byte `41`, whose text is `QQ==`) (`non-canonical-text`). The empty string is
  the empty byte string. OT-WIRE-406 states the whole refusal set.
- **OT-WIRE-406.** A reader MUST accept a base64 text only when it is the text the writer of
  OT-WIRE-403 writes for the bytes it decodes to, so that every text has one reading and every
  byte string one text. It MUST refuse every other text (`non-canonical-text`), among them: a
  length that is not a multiple of 4 (`QQ=`, `QUI`, `QQ===`); `=` anywhere but the last one or two
  characters (`QQ==QUJD`, `QQ=Q`); a group that is only padding or has one data character
  (`====`, `Q===`); a character outside the alphabet (`QQ!=`, a space, a line break);
  the URL-safe `-` and `_` (`_w==`); and non-zero unused bits (`QUJ=`, `/x==`).
- **OT-WIRE-404.** `uuid` MUST be written on MessagePack as `fixext 16` code `0x11` with the 16
  bytes in RFC 9562 order (the order of the hex digits in the canonical text).
- **OT-WIRE-405.** On JSON, and in URL paths, `uuid` MUST be the RFC 9562 text in lowercase: 8, 4,
  4, 4 and 12 hex digits joined by `-`. A reader MUST refuse uppercase hex, braces, the 32-digit
  form without hyphens, a `urn:uuid:` prefix and every other spelling (`non-canonical-text`).
- **OT-WIRE-407.** A client generated from the catalog, the slot table or an OpenAPI document
  MUST hold a `uuid` as the strong type its language lists in the `languages` column of the slot
  table, and MUST NOT expose it as a string, whether as a member, a parameter, a return value, a
  list element, a map key or a map value. The generated code of a language that has a strong type
  therefore contains no string-typed `uuid` anywhere, and the generator's tests MUST assert it
  (`docs/design/generator-requirements.md`). It MUST parse the JSON, path or query text at the
  boundary with the grammar of OT-WIRE-405 and refuse every other spelling
  (`non-canonical-text`), never mapping one to null or a default; it writes the text of
  OT-WIRE-405 and the ext of OT-WIRE-404. The wire form does not change.
- **OT-WIRE-408.** A client or a server contract generated from the catalog, the slot table or an
  OpenAPI document MUST generate every DTO (an object, a closed generic, a case of a union) as an
  immutable value (design lock D21). Every member is set once, when the value is constructed, and
  can not be changed afterwards: the type has no public setter and no mutable field. A `list`
  member is typed as the language's read-only list or collection type, and a `map` member as its
  read-only dictionary type, each over a backing that throws when something tries to change it; the
  `languages` column of the slot table names these types. A generated member has no default value
  on the wire and none when it is read (OT-WIRE-552). A generated client constructor may omit a
  member only when the catalog gives that member a `clientDefault` and the member's type is
  request-only (OT-CAT-110, OT-CAT-111); the writer still writes the member, and a reader still
  refuses a frame that omits it. A generated client never defaults on read. The wire form does
  not change, and a generated DTO is read and written by the
  strict codecs of this section and by no other serializer (design lock D10): a library's own
  mapping or JSON methods on the generated type are not generated. The generator's tests MUST
  assert all of this (`docs/design/generator-requirements.md`).
- **OT-WIRE-420.** `uri` is text on both wires, in the forms of `string` (OT-WIRE-401): a `str` on
  MessagePack (OT-WIRE-011, OT-WIRE-014) and a JSON string (OT-WIRE-022, OT-WIRE-024), with the
  same characters, so `ab://b` is `a661623a2f2f62` and `"ab://b"`. No ext code is used and the form of
  `string` does not change. The text MUST be an absolute URI with an authority, the form
  `scheme://host[:port]` followed by a path, a query and a fragment when it has them (the grammar is in
  `number-text.md` section 9, a narrowing of the `URI` production of RFC 3986): ASCII only, every other
  character being percent-encoded as RFC 3986 requires; at most 8,192 bytes; a scheme of 2 to 64
  characters; a host that is an IPv6 literal in brackets or a hostname of letters, digits and hyphens; a
  port of at least one digit with the value 0 to 65535 (leading zeros are digits); no user name and no
  password; and a scheme that is not one of `data`, `file`, `mailto`, `net.pipe`, `news`, `uuid` and
  `vsmacros` in any case. The empty string, a relative reference (`/a/b`, `//host/a`, `a/b`, `?q`,
  `#f`) and a URI without an authority (`mailto:a@b`, `urn:isbn:1`, `data:text/plain,a`,
  `javascript:void(0)`, `http:/a/b`, `http:a/b`, `http:///`) are no `uri`: a value that needs one of
  these is a `string`. The grammar is what the platform URI types of the supported languages all hold
  (point P82), by a rule that is the same in every language and tested by the pass test of
  `vectors/README.md` (`tools/UriHoldCheck`: the platform builds the text, and the scheme, the host, the
  port, the query and the fragment are those of the grammar). Its limits that no platform parser can
  hold are shapes (a scheme of one character, which .NET reads as a DOS drive; an empty port; a scheme of
  more than 64 characters, a limit of this grammar where .NET fails above 1,024) and names, the seven
  above, each with the line of the platform that refuses it (`number-text.md` section 9). The shapes
  and the names are the result of a differential run of a date (2026-12-07; .NET SDK 11.0.100, OpenJDK
  21.0.13.1, Dart 3.14.0). A platform bug found later is handled by a change of this specification that
  adds the name or the shape with its evidence line and its vectors: that change makes readers of the
  new tag refuse a text that a writer of an older tag may have written, so it is a change with its own
  record in the design lock, never a reader that refuses what its own platform cannot build.
  The text is the value: a reader MUST return
  the text it read and MUST NOT normalize, decode, resolve, lowercase, add a path or rewrite it in any
  way. Two texts that differ in one byte are two values, even where RFC 3986 section 6 calls them
  equivalent (`HTTP://Example.com` and `http://example.com`, `%7e` and `~`, `%7E` and `%7e`,
  `https://example.com` and `https://example.com/`). The equality of two `uri` values is therefore the
  equality of their texts, byte for byte; an equality of a language type that ignores the case of the
  scheme or host or the case of a percent-encoding is not the equality of the value. The check is of
  syntax only: it accepts every other scheme, `javascript://example.com/%0aalert(1)`, `ssh:` and `wss:`
  texts among them (a consumer allow-lists schemes), a host that other parsers read as an address or
  find no host in (`127.1`, `0x7f.1`, `0`, `4294967296`, `0177.1`), a path that starts with a second slash
  (`http://a//b`), a path that other parsers shorten (`/x/%2e%2e/admin` is `/admin` to several of them,
  and `/x/./y` is `/x/y`), a query that a parser reads as part of the path (the .NET parsers of `ftp`
  and three more schemes) and a percent-encoded control character in a path, a query or a fragment
  (`%00`, `%0d%0a`), and it decodes nothing; `number-text.md` section 9 and point P82 list what each
  platform does. A
  consumer that follows, fetches or redirects to a `uri`, or hands it to a browser or to an
  operating-system URL handler (which parses it again, by rules of its own), MUST parse it with its own parser, then
  allow-list the scheme and the host of that parse (and judge the path of that parse, never the path of
  the text), and never match the text by prefix. A `uri` is a slot like a `string`: a member, a list
  item, a map value, a closed-generic argument or the inner kind of a `nullable`; it is never a map key
  (OT-WIRE-514) and never a path parameter (OT-CAT-062). (Point P82.)
- **OT-WIRE-421.** A reader MUST refuse, with the reason in brackets: a token that is not a string,
  an integer, `bin` and every ext token included (`wrong-type`, OT-WIRE-002, OT-WIRE-015); a `str`
  payload or a JSON string that is not well-formed UTF-8 (`invalid-utf8`, OT-WIRE-014,
  OT-WIRE-024); a text longer than 8,192 bytes (`too-long`); and a text outside the grammar
  (`non-canonical-text`): the empty string, a text with no scheme or no `://` after it, a scheme
  of one character, of more than 64 or one of the seven names of OT-WIRE-420, a user name before the host (`http://u@a/`), an empty host, a host that is not
  an IPv6 literal or a hostname (a percent-encoding, `_`, `~` or a sub-delimiter in the host, a
  label of more than 63 bytes or of none, a label that starts or ends with `-`, a hostname of more than
  253 bytes, an IPvFuture literal, a zone identifier, brackets around anything but an IPv6 address), a
  port that is empty, has a non-digit or is above 65535, a space or another control character, `"`, `<`, `>`, `\`, `^`,
  a backtick, `{`, `|`, `}`, DEL, any non-ASCII character, a `%` that is not followed by two hex
  digits, and a malformed IPv6 literal. The faults of one token are judged in the order of OT-WIRE-007. On
  MessagePack that is the header checks (cut, not shortest, longer than the bytes left), then `too-long`
  on the declared length before any payload byte is read, then `invalid-utf8`, then the grammar. On
  JSON it is the first fault in the bytes of the string (OT-WIRE-007: a raw control character is
  `syntax`, invalid UTF-8 `invalid-utf8`, a malformed escape `syntax`, and an escape that OT-WIRE-022
  never writes, such as `\/` or `\u0061`, is `non-canonical-text` at its own byte); then any other
  escape, such as `\n` or `\"`, which is `non-canonical-text` (OT-WIRE-028); then `too-long` on the byte
  length of the text at the closing quote; then the grammar. So a JSON text of 9,000 bytes with invalid
  UTF-8 at its last byte is `invalid-utf8`, one with an escape is `non-canonical-text`, and one that is
  only too long is `too-long`. The bound is a count of UTF-8 bytes, and a text of 8,192 bytes is
  accepted. A reader MUST NOT map a refused text to null, a default, the text of a neighbouring value
  or a repaired text (OT-WIRE-005), and a refusal never depends on the language of the reader or on
  what its URI type can build.
- **OT-WIRE-422.** A writer MUST write the text of a `uri` value as it is and MUST refuse a value
  whose text is outside OT-WIRE-420 (`unpaired-surrogate` for a UTF-16 text, OT-WIRE-024, then
  `too-long`, then `non-canonical-text`, in the order of OT-WIRE-421). It MUST NOT percent-encode,
  normalize, truncate or replace it (OT-WIRE-006). A language type that builds a normalized form from
  a text (the `languages` column of `slots.json` names each) MUST keep the original text beside it and
  MUST write that text, never the normalized form, so that `write(read(bytes)) == bytes` holds
  (OT-WIRE-001). A language type that cannot be built from a text the grammar accepts is a defect to report against
  this specification (the vectors are where it shows, and `tools/UriHoldCheck` where it is found), and
  not a case a reader handles: until the specification adds the shape or the name, the implementation is
  not conformant for that text and its conformance run fails on it. A reader has no refusal for it: every
  reason of OT-WIRE-421 names a fault of the text, and this one is a fault of the platform, so there is
  no reason to give, and the reader does not turn the failure into a refusal, a null, a default or a
  repaired text (OT-WIRE-005, OT-WIRE-006) or let the platform decide what the grammar accepts. If the
  failure happens anyway (a runtime newer than the pinned SDK), it is a fault of the implementation, not a
  fault of the value: it is contained to the call or the read it happens in (a server answers the call
  `internal-error` with a null `detail`, `session.md` section 6.2; a client reports the call failed), it
  never ends the connection loop or the process, and the message of the platform's exception, which holds
  the text, is neither logged, wrapped nor passed on (OT-WIRE-423). The tripwire is `tools/UriHoldCheck`,
  which a language repository runs again with every change of the SDK it pins. (Point P82.)
- **OT-WIRE-423.** A `uri` can carry a secret (a one-time code, a state value, a token in the query). A
  reader or a writer MUST NOT put the text of a `uri` value, or any part of it, in a refusal reason, a
  finding, an exception message or any other text it produces or passes on about a refusal or a failure:
  the reason is a code (OT-WIRE-421, OT-WIRE-422) and the position of the value is its path. A segment of
  that path that is a map key is peer text too (the general rule is OT-WIRE-007). A library MUST NOT write the text of a `uri` value to a log or to a telemetry attribute (a
  payload is never logged, `session.md` section 14); an application that does writes it as a peer-controlled
  string, escaped. A generated type that has a `uri` member MUST NOT print the text of it in a text it
  builds for diagnostics, the `ToString` or `toString` a language derives for a record or a class included.
  (Point P84.)

### 4.9 Dates, times and durations

`datetime`, `date` and `time` are text on both wires: a `str` on MessagePack and a JSON string,
with the same characters. The grammars are in `number-text.md` section 7.

- **OT-WIRE-410.** `datetime` MUST be written as `YYYY-MM-DDThh:mm:ss.ffffff`, then `Z` when the
  offset is zero, or `+hh:mm` / `-hh:mm` otherwise: exactly 4 year digits, an uppercase `T`,
  exactly 6 fractional digits, and an offset from −14:00 to +14:00 with minutes 00–59. A reader
  MUST refuse a missing offset, `+00:00` and `-00:00`, an offset beyond ±14:00, fewer or more than
  6 fractional digits, a lowercase `t` or `z`, a space separator, hour `24`, second `60`, the basic
  form without separators, week and ordinal dates, and a calendar date that does not exist
  (`non-canonical-text`).
- **OT-WIRE-411.** A `datetime`'s year MUST be 0001–9999, and so MUST the year of its UTC instant.
  A reader MUST refuse `0001-01-01T00:00:00.000000+01:00`, whose instant falls in year 0000
  (`range`).
- **OT-WIRE-412.** `date` MUST be written as `YYYY-MM-DD`, year 0001–9999, an existing date of the
  proleptic Gregorian calendar. A reader MUST refuse a time part, an offset, `2026-02-29` and every
  other spelling (`non-canonical-text`).
- **OT-WIRE-413.** `time` MUST be written as `hh:mm:ss.ffffff`, from `00:00:00.000000` to
  `23:59:59.999999`. A reader MUST refuse an offset, fewer or more than 6 fractional digits,
  `24:00:00.000000` and second `60` (`non-canonical-text`).
- **OT-WIRE-414.** On MessagePack a date or time kind MUST be a `str`. A reader MUST refuse an
  integer (a day number or a tick count), the timestamp extension and `bin` (`wrong-type`).
- **OT-WIRE-415.** A writer MUST refuse a `datetime`, `time` or `duration` value with a
  sub-microsecond part (`sub-microsecond`), and MUST NOT round or truncate it.
- **OT-WIRE-416.** `duration` MUST be written as its signed count of microseconds as an `int64`:
  the int family on MessagePack (OT-WIRE-100, OT-WIRE-101) and the canonical integer text on JSON
  (OT-WIRE-102). A reader MUST refuse a fraction or an exponent (`non-canonical-text`), text such
  as `"PT1S"` or `"00:00:01"` (`wrong-type`), and a value outside `int64` (`range`).

### 4.10 Enumerations

- **OT-WIRE-500.** An `enum` MUST be written as its declared integer value in the form of its
  underlying integer kind, which every enum declares (`catalog.md` OT-CAT-030: a catalog holds no
  default, so no kind is assumed). A reader MUST refuse an
  undeclared value (`undeclared-enum`) and a member name as text (`wrong-type`). A writer MUST
  refuse an undeclared value (`undeclared-enum`).
- **OT-WIRE-501.** A `flags` value MUST be written as the integer of its set bits in the form of
  its underlying integer kind. A reader MUST refuse a bit outside the union of the declared member
  values, the mask (`flags-mask`). Zero is legal, and so is every combination of declared bits,
  whether or not a member has that exact value. The reader judges one token in the order of
  OT-WIRE-007: the integer as a value of the underlying kind first (its format, its shortest form,
  then its range, so a negative value of an unsigned kind, or one above the kind, is `range`), and
  only then the mask. A negative value of a signed kind is in range and has the sign bit set, which
  the mask never has (OT-CAT-030 requires every declared value to be at least 0), so it is
  `flags-mask`. A writer MUST refuse a value that has a bit outside the mask (`flags-mask`), 256
  and -1 in a `uint8` slot included: a typed value cannot hold an integer outside its kind, so
  `range` is not a refusal of a flags writer. (Points P52 and P53.)

### 4.11 Lists and maps

- **OT-WIRE-510.** A `list` MUST be an `array` on MessagePack (OT-WIRE-011) and a JSON array, with
  its items in order, each in its item kind's form.
- **OT-WIRE-511.** A `map` has one key kind, `string` or `uuid` (point P29), and a value kind. A
  `map` with `string` keys (the form `map<V>` in a slot expression) MUST be a `map` with `str` keys
  on MessagePack and a JSON object, with its entries in ascending order of the keys' UTF-8 bytes
  (byte-wise unsigned comparison, which is Unicode code point order). A reader MUST refuse a key of
  another kind (`wrong-type`), a repeated key (`duplicate-key`) and keys out of order
  (`unsorted-key`), as OT-WIRE-512 judges them. A `map` with `uuid` keys is OT-WIRE-513.
- **OT-WIRE-512.** The keys of a `map` or of a `json` object MUST be strictly ascending in the
  order of OT-WIRE-511 (OT-WIRE-513 for `uuid` keys). A reader judges each key by itself first (a
  `uuid` key must be a well-formed key before it is compared), then against the key before it
  only: equal is `duplicate-key`, lower is `unsorted-key`. A key that repeats an earlier key which
  is not its predecessor (`a`, `b`, `a`) is therefore `unsorted-key`, because it is not greater than
  its predecessor; a body that passes the order check holds no repeated key. The reader needs no set
  of the keys it has read. On JSON a key MUST be a string: any other token where a key begins
  (`{1:2}`, `{null:1}`, `{a:1}`) is `syntax`, because the text is not JSON. On MessagePack a key
  that is not of the map's key form is `wrong-type`, and a `c0` key is `null-not-allowed`
  (OT-WIRE-007). The empty string is a key like any other in a `map` with `string` keys. A key is
  judged where it ends, before the reader reads what follows it, because the bytes of the key come
  before the bytes after it (OT-WIRE-007): on JSON `{"b":1,"a"}` is `unsorted-key` and `{"a":1,"a"}` is
  `duplicate-key`, not `syntax` for the colon that is missing after the second key, and a `uuid` key
  that is not the canonical text is `non-canonical-text` there too.
- **OT-WIRE-513.** A `map` whose key kind is `uuid` (the form `map<uuid,V>`) MUST be written on
  MessagePack as a `map` whose keys are `fixext 16` code `0x11` with the 16 bytes in RFC 9562 order
  (OT-WIRE-404), and on JSON as a JSON object whose key strings are the lowercase canonical text of
  OT-WIRE-405. Its entries MUST be strictly ascending by the 16 key bytes, compared as unsigned
  bytes from the first. That order is also the ascending order of the canonical texts: all texts
  have 36 characters with the `-` at the same positions, the first position where two texts differ
  holds two lowercase hex digits, and the code points of `0`–`9` and `a`–`f` ascend in the order of
  the digits' values, so the first differing digit decides both comparisons the same way. One order
  therefore serves both wires. A reader MUST judge a key under the rules of the `uuid` kind and
  refuse a key in any other form: on MessagePack a `str` (the text form), an integer, `bin` or any
  other token is `wrong-type`, `c0` is `null-not-allowed`, a `fixext 1`, an `ext 8`, an `ext 16` and
  an `ext 32` are `ext-mismatch` whatever their code (the timestamp extension included), a `fixext 2`,
  `4`, `8` or `16` with another code is `ext-mismatch` and with the code `0x11` in a width other than 16
  is `length`, and a payload that ends early is `under-read` (OT-WIRE-007 step 3, OT-WIRE-012); on JSON a key that is not the
  canonical text, or holds an escape (OT-WIRE-028), is `non-canonical-text`, and the empty key is
  too. Then OT-WIRE-512 judges the order: duplicates are `duplicate-key` and descending keys are
  `unsorted-key`. A writer writes the keys in this order. Values are in the form of their kind. The wire form of a `map` with `string` keys does not
  change.
- **OT-WIRE-514.** A generator MUST refuse to build a catalog in which a `map` has a key of any
  kind other than `string` or `uuid` (`invalid-map-key`): an integer, a `bytes`, a `json`, a
  nullable `uuid`, a list, an object or a type parameter, anywhere in the type expressions of the
  members, nested lists, maps and closed generics included. A type parameter is refused as a key where
  the generic declares it, even when every closing of that generic names `uuid`, and a closed generic is
  refused as a key like any other named type. It is a diagnostic of the generator, not
  a wire refusal; its vectors are in `vectors/generator-diagnostics.json`.

### 4.12 Objects and generics

An object type has members, each declared by one class of an inheritance chain. The member order
and the position of a member are fixed by the first two rules; the MessagePack and JSON forms and
their readers follow. The MessagePack layout is an array indexed by position (rules OT-WIRE-520,
521, 530 and 531; design lock D19); the member order and the JSON form are decided (design lock
D17).

- **OT-WIRE-523.** The members of an object type MUST be ordered by this key, ascending:
  1. the inheritance level of the class that declares the member, the root class being level 0;
  2. members with an explicit order (`[DataMember(Order = n)]`, an integer n of at least 0) before
     members without one;
  3. for members with an explicit order, n;
  4. the member's wire name, as the unsigned bytes of its UTF-8 encoding, compared byte-wise (which
     is code point order).

  ```text
  memberOrder(T):
      chain  = T and its base types, root first
      result = empty list
      for each type U in chain:
          ordered   = members declared by U with an order, sorted by order ascending
          unordered = members declared by U without an order, sorted by name bytes ascending
          append ordered, then unordered, to result
      return result
  ```

  A generator MUST refuse to build a catalog from a type in which two members of one level have the
  same order (`duplicate-order`, never a tie-break), an order is negative (`negative-order`), or a
  wire name occurs twice in the inheritance chain (`duplicate-member-name`; hiding a base member is
  included, and so are names that differ only in the case of the first letter). Orders may be
  skipped, may be given to some members of a level only, and two levels may use the same numbers.
  These refusals are diagnostics of the generator, not wire refusals; their vectors are in
  `vectors/generator-diagnostics.json`.
- **OT-WIRE-524.** The position of a member is the 0-based rank of its key (OT-WIRE-523) among all
  the members of the type, every level included. The catalog MUST carry the position of each
  member, and a reader of a catalog MUST refuse one whose positions differ from the ranks or are
  not exactly 0 to N − 1 for a type with N members (`invalid-position`, a catalog diagnostic like
  the generator's). The order is a sort key, not an index: an order of 5 on the only member of a
  type gives position 0, never 5. A base type's members are a fixed prefix of the positions of
  every subtype.
- **OT-WIRE-520.** An object (a `ref` to an object type) MUST be written on MessagePack as an
  `array` (OT-WIRE-011) of exactly N items, N being the number of members of the type, every level
  included. Item i MUST be the value of the member at position i, in its kind's form; a nullable
  member that holds null is `c0`. A MessagePack object MUST NOT carry member names, and no position
  is ever reserved or left empty. An object without members is `90`. A `map` or `json` value stays
  a MessagePack `map`, because its keys are data.
- **OT-WIRE-525.** An object MUST be written on JSON as a JSON object that holds every member,
  keyed by its wire name, with the members in position order. Member names compare by exact,
  case-sensitive code point equality.
- **OT-WIRE-521.** A reader of a MessagePack object MUST refuse any token other than an `array`,
  a `map` included (`wrong-type`); an array of fewer than N items (`missing-member`); an array of
  more than N items (`unknown-member`); and `c0` at the position of a member that is not nullable
  (`null-not-allowed`). It MUST NOT ignore an item, supply a value for a position it did not read,
  or accept an array whose length differs from N. The length is judged after the header checks of
  OT-WIRE-011 and OT-WIRE-601.
- **OT-WIRE-526.** A reader of a JSON object MUST refuse any token other than a JSON object, an
  array included (`wrong-type`); a member name the type does not declare, one that differs only in
  case included (`unknown-member`); a declared member that is absent (`missing-member`); a member
  out of position order (`member-order`); and a repeated member (`duplicate-key`). It decides
  entry by entry: let e be the position of the member expected next (0 at the start). An entry
  whose name is not declared is `unknown-member`. An entry whose name is declared at a position
  below e is `duplicate-key`, and at a position above e it is `member-order`; at e it is read, and
  e grows by 1. When the object ends and e is below N, the reader refuses `missing-member`. The
  first fault in the text decides (this precedence is an addition of the vector slice, point P16). A
  member name MUST be a string: any other token where a name begins (`{1:2}`, `{null:1}`, `{a:1}`) is
  `syntax`, because the text is not JSON, as for a `map` key (OT-WIRE-512); so is a trailing comma
  (OT-WIRE-020). (Point P27.)
- **OT-WIRE-522.** A closed `generic` MUST be written as the object it denotes, with every type
  parameter replaced by its argument's kind and form. Its positions are the positions of the open
  type; a position never depends on a type argument, and nothing on either wire names the
  arguments.
- **OT-WIRE-527.** A wire name MUST match `^[a-z][A-Za-z0-9]*$`, so that its byte order is the
  same in UTF-8, UTF-16 and ASCII. A generator MUST refuse another name (`invalid-member-name`).
  The id of a union case is a wire name in this sense, because the tag of a case on MessagePack is
  the rank of its id by byte order (OT-WIRE-530): a generator MUST refuse another case id
  (`invalid-case-id`). (Point P26.)
- **OT-WIRE-528.** Within one catalog major, the members of an existing object type (their
  positions, names, kinds and nullability), the members of an existing enum or flags type, and the
  cases of an existing union MUST NOT change. A minor version MAY add types, operations and hubs
  only.

Worked example 1, a hierarchy of three levels (`-` means no order; the wire names are the names
below):

| Type (level) | Declares (name, order) | Positions it takes |
| --- | --- | --- |
| `root` (0) | `kind` -, `id` 1 | 0 `id`, 1 `kind` |
| `mid` (1), base `root` | `createdAt` - | 2 `createdAt` |
| `leaf` (2), base `mid` | `title` -, `zoom` 1, `note` - | 3 `zoom`, 4 `note`, 5 `title` |

`id` and `zoom` both have the order 1: orders are per level. The order of `leaf` is `id`, `kind`,
`createdAt`, `zoom`, `note`, `title`; `mid` and `root` keep their own positions 0 to 2 as a prefix.

Worked example 2, names and orders in one level: the members `zeta` (order 2), `beta` (order 0),
`alpha`, `mid` and `aB` (no order) take the positions 0 `beta`, 1 `zeta`, 2 `aB`, 3 `alpha`, 4
`mid`. The members with an order come first, ascending by order; the others follow ascending by
name bytes, and `aB` (`61 42`) comes before `alpha` (`61 6c`) because `B` (`42`) is less than `l`
(`6c`).

Worked example 3, an order is not an index: `[Order = 5]` on the only member gives position 0. Two
members of one level with `[Order = 5]` are refused (`duplicate-order`).

### 4.13 Unions and JSON values

- **OT-WIRE-530.** A `union` value MUST be written on MessagePack as an `array` of 1 + N items,
  where N is the number of members of the case type: item 0 MUST be the case tag, the 0-based rank
  of the case id among the union's case ids, ordered by their UTF-8 bytes, in the uint family
  (OT-WIRE-101); item 1 + i MUST be the case's member at position i. On JSON a union value MUST be
  a JSON object whose first key is `$type`, holding the case id as a `string`, followed by the
  case's members as in OT-WIRE-525.
- **OT-WIRE-531.** A reader MUST refuse an empty array, a tag of another kind, and a tag that names
  no declared case (`union-tag`), then apply OT-WIRE-521 to the remaining items; on JSON it MUST
  refuse a value whose first key is not `$type`, whose `$type` is absent (`{}` included), or whose
  case id the union does not declare (`union-tag`), then apply OT-WIRE-526 to the remaining members.
  The first key is a member name (OT-WIRE-023: an escape in it is `escaped-name`). The value of
  `$type` is a `string` slot, so OT-WIRE-007 judges it: a token that is not a string is `wrong-type`
  (a number, `true`, an array, an object) and `null` is `null-not-allowed`, never `union-tag`; a
  string that is no valid case id (OT-WIRE-527: `Square`, the empty string) names no declared case
  and is `union-tag`. A second `$type` after the tag is `unknown-member`: the case does not declare it.
  (Point P26.)
- **OT-WIRE-540.** A `json` value is a tree of null, boolean, integer, binary64 number,
  string, array and string-keyed object. It MUST be written with `nil`, `c2` / `c3`, the int family
  (OT-WIRE-101, `int64` range), `cb`, `str`, `array` and `map` on MessagePack, and the matching
  JSON tokens, with integers in the canonical integer text and numbers in the binary64 text
  (OT-WIRE-203). Object keys are unique (OT-WIRE-021) and sorted by their UTF-8 bytes, as for a
  `map` (OT-WIRE-511, design lock D16). A reader MUST refuse a repeated key (`duplicate-key`) and
  keys out of order (`unsorted-key`).
- **OT-WIRE-541.** A number whose value is an integer within `int64` MUST be written as
  an integer, never as a float. A reader MUST refuse a float that holds such a value
  (`integral-double`): `cb 3ff0000000000000` is refused, and JSON `1` is the integer 1. A reader
  MUST refuse `bin` and every ext (`wrong-type`), and an integer outside `int64` (`range`). A JSON
  integer token is judged as an `int64` token (OT-WIRE-102, 103): `9223372036854775808` and
  `-9223372036854775809` are `range`, and a token longer than 20 bytes (`100000000000000000000`) is
  `too-long` first.
- **OT-WIRE-542.** A writer MUST refuse a binary64 number in a `json` tree whose value is an
  integer outside `int64`, that is, a whole number of magnitude 2^63 or more (`range`), on both
  wires, and MUST NOT write it as an integer or any other way. The canonical text of such a value
  has no `.`, and from 2^63 up to just below 1e21 no exponent either (`9223372036854776000` for
  2^63, `100000000000000000000` for 1e20), so a reader takes it for an integer outside `int64` and
  refuses it (OT-WIRE-541): the value would not read back. The rule covers every such value, the
  ones from 1e21 up included (their text, `1e+21`, has an exponent), so that the numbers of a `json`
  tree are the same set on both wires: the `int64` integers and the finite binary64 values that are
  not whole. A writer judges a number in this order: non-finite (`non-finite`), a whole number
  within `int64` (`integral-double`, OT-WIRE-541), a whole number outside it (`range`). A reader
  MUST refuse the same numbers, on both wires, and judges them in the same order, so that a value a
  reader accepts is a value the writer writes back (OT-WIRE-001): on MessagePack a `float 64` token
  (`cb`) whose value is a whole number of magnitude 2^63 or more (`cb 43e0000000000000`, 2^63, and
  `cb 7fefffffffffffff`, the largest finite value, are `range`), and on JSON a number text whose
  value is such a whole number and which is written with an exponent (`1e+21`, `-1e+21` and
  `1.7976931348623157e+308` are `range`; the texts of the values below 1e21 have no exponent and are
  integers outside `int64` already, OT-WIRE-541). -2^63 is within `int64`: `cb c3e0000000000000` is
  `integral-double`, and `cb c3e0000000000001` (the next value down) is `range`. (Point P25.)

### 4.14 Nullable values, presence and default values

- **OT-WIRE-550.** A `nullable` slot MUST hold either null (`c0` on MessagePack, `null` on JSON) or
  a value in its inner kind's form. A reader MUST refuse null in a slot that is not nullable
  (`null-not-allowed`). Nullable does not nest: a nullable of a nullable does not exist.
- **OT-WIRE-551.** Every member of an object MUST be written, whatever its value. A null member is
  written as null, never omitted. A reader MUST refuse an absent member, nullable or not
  (`missing-member`).
- **OT-WIRE-552.** There are no default values on the wire. A writer MUST write a zero, an empty
  string, an empty list, an empty map and `false` like any other value, and a reader MUST NOT
  supply a value for a member it did not read. An empty string, list or map is distinct from null.

### 4.15 Limits

- **OT-WIRE-600.** The nesting depth of a value MUST NOT exceed 64, where every array, map,
  object, union and `json` container adds one level (64 nested arrays are legal, 65 are not). A
  reader MUST refuse a deeper value before it reads the 65th level's contents (`depth`). A value
  that is not a container adds no level, so the 64th array may hold a number.
- **OT-WIRE-601.** A reader MUST refuse a `str`, `bin`, `array` or `map` header whose declared
  length or count needs more bytes than remain in the body (`under-read`), before it allocates
  storage for it. An array of n items needs at least n bytes, and a map of n entries at least 2n.
  These two numbers are the check and a reader uses no other: a larger bound for an entry with a `uuid`
  key (19 bytes) would put `under-read` before the fault of the first entry that OT-WIRE-007 gives, so
  the reason a body is refused for would depend on the reader. A reader MUST NOT reserve storage for the
  items of an `array` or the entries of a `map` from the declared count, not even after the check above:
  what it builds grows as it reads and judges each item, so that what it holds follows the items it has
  read and never what a header claims. (A `str` or `bin` whose length passed the check may be read into
  storage of exactly that length: the bytes are there.) A `map` header `df 00 3f ff fb` in front of a body
  of 16 MiB passes the check, claims 4,194,299 entries, and a reader that reserved room for them before it
  read the first key would hold some 32 MiB (8 bytes an entry) for a body whose first key is refused. What a reader holds
  for each item it has read is its own constant; a reader SHOULD hold an empty `array`, an empty `map` and
  an empty `str` as one shared immutable instance, because a body of n one-byte tokens (`90`, `80`, `a0`)
  would otherwise make n objects. (Point P83.)
- **OT-WIRE-602.** The body length limits of section 2 (the 16 MiB protocol ceiling and the
  per-operation limit) apply to every value. This section sets no other size limit, except the 8,192 bytes of a `uri` (OT-WIRE-421).
- **OT-WIRE-603.** A reader judges the depth of a container where the container opens. On
  MessagePack that is after the header checks of OT-WIRE-007 (a header that is cut, not shortest or
  longer than the bytes left is refused for that reason, not as `depth`) and before the contents; on
  JSON it is at the opening `[` or `{`, before anything after it is read. A container that is empty
  is refused at the 65th level exactly like one that holds a value (`90` at level 65 is `depth`, and
  so is `[]`). The limit counts the levels of the slot as well as of a `json` tree: a `list<json>`
  holding 63 nested arrays is 64 levels.
- **OT-WIRE-604.** A writer MUST refuse a value nested deeper than 64 levels (`depth`), counting
  levels as OT-WIRE-600 does, and MUST NOT truncate, flatten or replace it. It judges the depth where
  a container opens, as OT-WIRE-603 does for a reader, before it writes anything of that container:
  an empty container at level 65 is refused like one that holds a value. A writer therefore never
  writes a body that OT-WIRE-600 makes a reader refuse. (Point P22.)

### 4.16 Language bindings

- **OT-WIRE-700.** Every implementation MUST hold each kind in the type `slots.json` names for its
  language, or in a typed wrapper over the kind's exact bits where the language has no such type.
  A wrapper MUST NOT round when it is built from wire data, and a conversion that can lose
  information MUST be exact or refuse.
- **OT-WIRE-701.** An implementation that cannot hold a kind exactly on a target (a runtime whose
  integers are doubles) MUST refuse, with a clear error and before it reads or writes a value of
  the 64-bit and wider kinds on that target (for example when the reader or writer is created). It MUST NOT
  handle them inexactly. Note (not normative): dart2js is such a target and is unsupported for 1.0; the browser target is dart2wasm only
  (D15). No conformance run targets dart2js. A Dart library's own guard, which refuses when a
  reader or writer is created on such a runtime, is its way of meeting this rule and is tested in
  that library's repository, not by a conformance run of this specification.
