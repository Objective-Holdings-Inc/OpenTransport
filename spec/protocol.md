# OpenTransport protocol

Status: section 4 (wire forms) is normative text; every other section is still an outline. Each
section becomes normative text (MUST / SHOULD) with a conformance id per MUST. The sources are the
existing library documents; text lands with the spec-writing slice.

The key words MUST, MUST NOT, SHOULD and MAY are to be read as described in RFC 2119 and RFC 8174
when, and only when, they appear in capitals.

1. Transports and selection (WebTransport first, WebSocket fallback, REST projection)
2. Frame (magic, version, kind, stream id, pattern, body, limits, terminal frame)
3. Codecs and media types
4. Wire forms (normative, below)
5. Operation shapes (unary, server-stream, client-stream, duplex, push, datagram)
6. Hubs (server interface, client binding, one client stream per connection)
7. REST projection (hub = root path, operation = sub path, literals for non-hubs)
8. Errors (RFC 9457 problem details on every transport)
9. Record hubs (abstract record with a Guid id, bidirectional streamed updates)
10. Authentication, sessions, revocation
11. Cancellation and deadlines
12. Limits and fairness
13. Catalog (OpenTransportApi 1.0)
14. Version negotiation (wire, catalog, WebTransport draft)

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
- **D15:** "a debug dart2js path, if any, is not a correctness target: it refuses the 64-bit and
  wider kinds at start-up with a clear error."

The machine-readable slot table `spec/slots.json` is the single source of the per-kind facts this
section states in words. A disagreement between this text and `slots.json` is a defect in the
specification; `tools/SlotsCheck` checks the parts a program can check. The number-text grammars
and algorithms in `spec/number-text.md` are normative.

Every MUST below carries a conformance id `OT-WIRE-nnn`. `vectors/manifest.json` lists the vector
files that cover each id. A reader refusal is an error that carries one reason code from the closed
list `reasons` in `spec/slots.json`; the vector files use the same codes. Examples are hex bytes
(MessagePack) or JSON text.

### 4.1 Kinds and the slot table

The wire carries values of 34 kinds, each a row of `spec/slots.json`:

| Category | Kinds |
| --- | --- |
| signed integers | `int8`, `int16`, `int32`, `int64`, `int128` |
| unsigned integers | `uint8`, `uint16`, `uint32`, `uint64`, `uint128` |
| binary floats | `binary16`, `binary32`, `binary64`, `binary128` |
| decimals | `decimal32`, `decimal64`, `decimal128` |
| scalars | `boolean`, `string`, `bytes`, `uuid` |
| time | `datetime`, `date`, `time`, `duration` |
| enumerations | `enum`, `flags` |
| structural | `list`, `map`, `ref` (an object), `generic`, `union`, `json`, `nullable` |

All 34 kinds have the status `stable` in `slots.json`. The owner adopted `union` and `json`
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
- **OT-WIRE-004.** A reader MUST refuse bytes after the end of a body's top-level value
  (`trailing-bytes`).
- **OT-WIRE-005.** A reader MUST NOT map a refused form to null, a default, the nearest value or
  any other value. A refusal is an error that names one reason code, and the read yields no value.
- **OT-WIRE-006.** A writer MUST refuse a value outside the kind's value set, and MUST NOT round,
  truncate or replace it. The one exception is the decimal negative-zero fold (OT-WIRE-305), which
  replaces a value by an equal one.

### 4.3 MessagePack

- **OT-WIRE-010.** A writer MUST use only these MessagePack formats: `nil` (`c0`), `false` (`c2`),
  `true` (`c3`), positive fixint, negative fixint, `uint 8` to `uint 64` (`cc`–`cf`), `int 8` to
  `int 64` (`d0`–`d3`), `float 32` (`ca`), `float 64` (`cb`), the `str`, `bin`, `array` and `map`
  families, and `fixext 2`, `fixext 4`, `fixext 8` and `fixext 16` with the codes of OT-WIRE-013.
  A reader MUST refuse every other format: `c1` (`syntax`); `fixext 1`, `ext 8`, `ext 16`,
  `ext 32` and the timestamp extension (type −1) (`ext-mismatch`).
- **OT-WIRE-011.** Every `str`, `bin`, `array` and `map` header MUST use the shortest format that
  holds its length: fixstr up to 31 bytes, then `str 8`, `str 16`, `str 32`; `bin 8`, `bin 16`,
  `bin 32`; fixarray up to 15 items, then `array 16`, `array 32`; fixmap up to 15 entries, then
  `map 16`, `map 32`. A reader MUST refuse a longer header (`non-shortest`).
- **OT-WIRE-012.** A slot whose form is a `fixext` MUST be written with that exact `fixext` width
  and ext code. A reader MUST refuse another ext code (`ext-mismatch`) and the right code in
  another `fixext` width (`length`).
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

### 4.4 JSON

- **OT-WIRE-020.** A JSON body MUST be one RFC 8259 JSON text in UTF-8, with no byte order mark
  and no whitespace outside strings (design lock D16). A reader MUST refuse a byte order mark, whitespace outside
  strings, comments, trailing commas and any token RFC 8259 does not define, `NaN` and `Infinity`
  included (`syntax`).
- **OT-WIRE-021.** A reader MUST refuse an object (of an object kind or a `map`) that holds the
  same key twice (`duplicate-key`).
- **OT-WIRE-022.** A writer MUST write a string as `"`, then every code point raw in UTF-8 except
  these, then `"`: `"` as `\"`; `\` as `\\`; U+0008, U+0009, U+000A, U+000C and U+000D as `\b`,
  `\t`, `\n`, `\f` and `\r`; every other code point from U+0000 to U+001F as `\u00` and two
  lowercase hex digits. A reader MUST refuse every other escape, `\/`, `\u` escapes of any other
  code point and uppercase hex digits included (`non-canonical-text`), and a raw U+0000–U+001F
  (`syntax`).
- **OT-WIRE-023.** An object member name MUST be written without escapes. A reader MUST refuse a
  member name that holds an escape, even one that decodes to the expected name (`escaped-name`).
  Map keys are ordinary strings and follow OT-WIRE-022.
- **OT-WIRE-024.** A JSON string MUST be well-formed UTF-8 (`invalid-utf8`, as OT-WIRE-014). A
  writer whose strings are UTF-16 MUST refuse an unpaired surrogate (`unpaired-surrogate`) and MUST
  NOT replace it. An escaped surrogate such as `\ud800` is refused under OT-WIRE-022.
- **OT-WIRE-025.** A reader MUST decide every number from the exact bytes of the number token. It
  MUST NOT convert the token to a binary floating-point or fixed-width integer value first and
  decide from that value. (A reader that parses through a double loses `9007199254740993`, the
  cohort of `1.50` and the sign of `-0`.)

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
  A reader MUST refuse `-0`, a leading `+`, a leading zero, a fraction (`1.0`) and an exponent
  (`1e3`, `1E+0`) (`non-canonical-text`), a quoted number (`wrong-type`), and a value outside the
  kind's range (`range`).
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

### 4.8 Boolean, string, bytes and uuid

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
  (`QR==` for the one byte `41`, whose text is `QQ==`) (`non-canonical-text`).
- **OT-WIRE-404.** `uuid` MUST be written on MessagePack as `fixext 16` code `0x11` with the 16
  bytes in RFC 9562 order (the order of the hex digits in the canonical text).
- **OT-WIRE-405.** On JSON, and in URL paths, `uuid` MUST be the RFC 9562 text in lowercase: 8, 4,
  4, 4 and 12 hex digits joined by `-`. A reader MUST refuse uppercase hex, braces, the 32-digit
  form without hyphens, a `urn:uuid:` prefix and every other spelling (`non-canonical-text`).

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
  declared underlying integer kind (`int32` when none is declared). A reader MUST refuse an
  undeclared value (`undeclared-enum`) and a member name as text (`wrong-type`). A writer MUST
  refuse an undeclared value (`undeclared-enum`).
- **OT-WIRE-501.** A `flags` value MUST be written as the integer of its set bits in the form of
  its underlying integer kind. A reader MUST refuse a bit outside the union of the declared member
  values (`flags-mask`). Zero is legal.

### 4.11 Lists and maps

- **OT-WIRE-510.** A `list` MUST be an `array` on MessagePack (OT-WIRE-011) and a JSON array, with
  its items in order, each in its item kind's form.
- **OT-WIRE-511.** A `map` has `string` keys. It MUST be a `map` with `str` keys on MessagePack
  and a JSON object, with its entries in ascending order of the keys' UTF-8 bytes (byte-wise
  unsigned comparison, which is Unicode code point order). A reader MUST refuse a key of another
  kind (`wrong-type`), a repeated key (`duplicate-key`) and keys out of order (`unsorted-key`).

### 4.12 Objects and generics

- **OT-WIRE-520.** An object (a `ref` to an object type) MUST be a JSON object that holds every
  member of the type, keyed by the member name from the catalog, in the member order of
  OT-WIRE-523. The MessagePack layout of an object is `layout-pending-owner`: this text and the
  vectors do not yet say whether it is a `map` keyed by the same names or an array indexed by the
  member order, and no MessagePack object vector exists until the owner decides. The member order
  of OT-WIRE-523 holds for either layout. Member names compare by exact, case-sensitive code point
  equality.
- **OT-WIRE-521.** A reader MUST refuse a member name the type does not declare, one that differs
  only in case included (`unknown-member`), a declared member that is absent (`missing-member`), a
  member out of the member order (`member-order`) and a repeated member (`duplicate-key`). A reader
  decides in this order, entry by entry: let e be the position, in the member order, of the member
  the reader expects next (0 at the start). An entry whose name is not declared is
  `unknown-member`. An entry whose name is declared at a position below e is `duplicate-key`; at a
  position above e it is `member-order`; at e it is read and e grows by 1. When the object ends and
  e is below the number of members, the reader refuses `missing-member`. (The first fault in the
  text decides; the precedence is the vector slice's addition, open point P15.)
- **OT-WIRE-522.** A closed `generic` MUST be written as the object it denotes, with every type
  parameter replaced by its argument's kind and form. Nothing on the wire names the arguments. Its
  members are in the member order of the open type (OT-WIRE-523), whatever the arguments are.
- **OT-WIRE-523.** The members of an object are written, and a reader requires them, in one total
  order, the member order. Every declared member has a level (0 for the members declared by the
  root type of its hierarchy, 1 for those of a direct subtype, and so on), an optional order (an
  integer of at least 0, from the declaration's `Order`) and a name. The order is:
  1. by level, ascending (a base type's members before a subtype's);
  2. within a level, the members that have an order first, ascending by order;
  3. then the members that have no order, ascending by name, compared as the byte strings of the
     names in UTF-8 (unsigned byte-wise, which is code point order).

  ```text
  memberOrder(T):
      chain  = T and its base types, root first
      result = empty list
      for each type U in chain:
          ordered   = the members declared by U with an order, sorted by order ascending
          unordered = the members declared by U without an order, sorted by name bytes ascending
          append ordered, then unordered, to result
      return result
  ```

  The stacked numbering is a way to read the rule: the root type's members are numbered 1, 2, 3, 4
  in that order, the members of its subtype 1-1, 1-2, 1-3, and so on, and the order is the order
  of those numbers, so no two members of a hierarchy overlap. A union case (OT-WIRE-530) lists the
  case type's members after `$type` in this order. A change to the member order of a published type
  (a member added, removed, renamed or moved, an order or a level changed) is a breaking change of
  the catalog.

  Worked example 1, a hierarchy of three levels (names are the catalog names; `n` is the order, `-`
  means none):

  | Type (level) | Declares (name, order) | Its part of the order |
  | --- | --- | --- |
  | `entity` (0) | `tag` -, `version` 3, `id` 1, `createdAt` - | `id`, `version`, `createdAt`, `tag` |
  | `person` (1), base `entity` | `alias` -, `birthDate` 7, `name` 2 | `name`, `birthDate`, `alias` |
  | `employee` (2), base `person` | `badge` -, `salary` 5 | `salary`, `badge` |

  The order of `employee` is `id`, `version`, `createdAt`, `tag`, `name`, `birthDate`, `alias`,
  `salary`, `badge`. Orders are skipped (1 and 3; 2 and 7), and `employee` has two members and one
  order. A member written in a subtype's own position before a base member, such as `name` before
  `tag`, is refused as `member-order`.

  Worked example 2, names that tie in a case-insensitive or UTF-16 sort (one level, no orders):

  | Name | UTF-8 bytes (hex) |
  | --- | --- |
  | `Ab` | `41 62` |
  | `Zeta` | `5a 65 74 61` |
  | `aB` | `61 42` |
  | `ab` | `61 62` |
  | `élan` | `c3 a9 6c 61 6e` |
  | `Ａ` (U+FF21) | `ef bc a1` |
  | `𐐀` (U+10400) | `f0 90 90 80` |

  The order is the order of the rows: upper case before lower case, `élan` after every ASCII name,
  and U+FF21 before U+10400 (a UTF-16 sort puts U+10400, whose first code unit is U+D801, first).

  Worked example 3, orders and names together (one level): `zulu` 5, `alpha` -, `bravo` 0,
  `yankee` 5 is an error (OT-WIRE-524); with `yankee` 6 the order is `bravo`, `zulu`, `yankee`,
  `alpha`.
- **OT-WIRE-524.** A generator MUST refuse to build a catalog from contract types in which two
  members of one level have the same order (`duplicate-order`, never a tie-break), an order is
  negative (`negative-order`), or a member name occurs twice in one hierarchy (the type and its
  base types, at one level or at several, a hiding member included) (`duplicate-member-name`).
  Orders may be skipped, may be given to some members of a level only, and two levels may use the
  same numbers. These refusals are diagnostics of the generator, not wire refusals; their vectors
  are in `vectors/generator-diagnostics.json`.

### 4.13 Unions and JSON values

- **OT-WIRE-530.** A `union` value MUST be a JSON object whose first key is `$type`, holding the
  case id as a `string`, followed by the case type's members as in OT-WIRE-520 and OT-WIRE-523.
  Its MessagePack layout is `layout-pending-owner`, as for an object (OT-WIRE-520).
- **OT-WIRE-531.** A reader MUST refuse a union value whose first key is not `$type`,
  whose `$type` is absent, or whose case id the union does not declare (`union-tag`).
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
  MUST refuse `bin` and every ext (`wrong-type`), and an integer outside `int64` (`range`).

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
  reader MUST refuse a deeper value before it reads the 65th level's contents (`depth`).
- **OT-WIRE-601.** A reader MUST refuse a `str`, `bin`, `array` or `map` header whose declared
  length or count needs more bytes than remain in the body (`under-read`), before it allocates
  storage for it. An array of n items needs at least n bytes, and a map of n entries at least 2n.
- **OT-WIRE-602.** The body length limits of section 2 (the 16 MiB protocol ceiling and the
  per-operation limit) apply to every value. This section sets no other size limit.

### 4.16 Language bindings

- **OT-WIRE-700.** Every implementation MUST hold each kind in the type `slots.json` names for its
  language, or in a typed wrapper over the kind's exact bits where the language has no such type.
  A wrapper MUST NOT round when it is built from wire data, and a conversion that can lose
  information MUST be exact or refuse.
- **OT-WIRE-701.** An implementation that cannot hold a kind exactly on a target (Dart compiled to
  JavaScript, where integers are doubles) MUST refuse, at start-up and with a clear error, to
  read or write the 64-bit and wider kinds on that target (D15). It MUST NOT handle them inexactly.
