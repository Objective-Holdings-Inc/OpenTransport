# S0 open points (wire forms, slot table, vectors)

Status: partly decided. These are the points the S0 design could not decide alone: owner decisions, choices
the design documents do not make, and errata in those documents. Each point carries its own status line;
`resolved` means the owner ruled or the vector slice proved it, `assumed` means the recommendation is built in
and the owner has not answered, `pending-owner` means the vectors that depend on it are marked so. Each has the options and a
recommendation. Where the spec text already uses the recommendation, the point says so, so that a
different answer is a known edit.

Tags: **[verified: how]** was checked on this host (.NET SDK 11.0.100, Node.js 24.21.0, OpenJDK
21.0.13) with a scratch program; **[unverified]** was not.

## P1. The slot table has 34 kinds, not 37

Status: **resolved** (the owner accepted 34 kinds, 2026-12-01).

- **Finding.** The design lists 17 numeric kinds, 10 scalar, time and enumeration kinds
  (`boolean`, `string`, `bytes`, `uuid`, `datetime`, `date`, `time`, `duration`, `enum`, `flags`)
  and 7 structural kinds (`list`, `map`, `ref`, `generic`, `union`, `json`, `nullable`). That is
  34. The "37 slot kinds" total in the design's type matrix is an addition error [verified: count
  of its own list].
- **Options.** (a) 34 kinds, as listed. (b) Find three kinds the list missed.
- **Recommendation.** (a). `spec/slots.json` has 34 rows; `tools/SlotsCheck.Tests` asserts the
  count per category.

## P2. `union` and `json` kinds (owner question Q14)

Status: **resolved** (the owner answered yes to Q14, 2026-12-01): `union` and `json` are `stable` in `slots.json` and "(proposed)" is gone from OT-WIRE-530, 531, 540 and 541.

- **State.** Both are designed (`protocol.md` OT-WIRE-530, 531, 540, 541) and carry
  `"status": "proposed"` in `slots.json`. `SlotsCheck` refuses a stable kind that cites a
  proposed rule.
- **Recommendation.** Yes to both, as designed. On yes, change their status to `stable` and drop
  "(proposed)" from the four rules.

## P3. JSON whitespace outside strings is refused (OT-WIRE-020)

Status: **resolved** (design lock D16): a JSON reader refuses whitespace outside strings. The vectors carry `"status": "decided"`, `"openPoint": "P3"` and the group `refuse-whitespace`.

- **Why it is open.** The design's principle "readers refuse every other byte string" implies it,
  but no ruling names whitespace. It means a third-party REST client must not pretty-print request
  bodies.
- **Options.** (a) Refuse (one text per value, as written). (b) Accept and ignore whitespace on
  read only.
- **Recommendation.** (a). Option (b) is a second form of the same value; D10 says "no leniency".

## P4. Key order inside a `json` value

Status: **resolved** (design lock D16): the keys of a `json` value are sorted by their UTF-8 bytes; OT-WIRE-540 says so and `json` has the reason `unsorted-key`. The vectors carry `"status": "decided"`, `"openPoint": "P4"` and the group `json-value-key-order`.

- **Why it is open.** The design gives `map` sorted keys but says nothing about the order of
  object keys inside a `json` tree. JavaScript objects move integer-like keys (`"1"`, `"2"`) to the
  front whatever the insertion order [unverified: ECMAScript property order rule, not run], so
  "keep the value's order" cannot be byte-identical across languages for such keys.
- **Options.** (a) Sorted by UTF-8 bytes, as `map`. (b) The value's order.
- **Recommendation.** (a). `protocol.md` OT-WIRE-540 currently says (b) and points here; it
  changes with the answer.

## P5. MessagePack: a non-negative integer uses the `uint` formats

Status: **resolved** (confirmed as recommended).

- **Why it is open.** "Shortest encoding" is ambiguous: `2147483647` is 5 bytes as `ce 7fffffff`
  and as `d2 7fffffff` [verified: byte count]. OT-WIRE-101 picks the `uint` formats for every
  non-negative value and the `int` formats only for negative values.
- **Recommendation.** Confirm. MessagePack-CSharp also writes non-negative values in the `uint`
  formats [unverified: not run in this slice].

## P6. No independent oracle for binary128 texts

Status: **resolved**, option (a), with a C compiler as generation-time tooling: `tools/VectorGen/crosscheck/quad.c` (GCC `__float128`, `libquadmath`) is compiled into the git-ignored `artifacts/` at run time and every binary128 JSON text vector carries the entry `c` in `checkedAgainst`; it found no mismatch.

- **State.** The binary128 rows in `number-text.md` come from the reference algorithm only: no
  runtime on this host has a binary128 formatter (.NET has no binary128 type; Rust `f128` is
  unstable; Java has none) [verified for .NET, from the earlier design probes for Rust].
- **Options.** (a) Cross-check in VectorGen with GCC `__float128` (`libquadmath` `strtoflt128` to
  prove that every text parses back to its bits and that no shorter text does). (b) An exact
  rational check inside VectorGen only (same author, weaker). (c) Leave binary128 at `dotnet`.
- **Recommendation.** (a), as a test-only harness under VectorGen's `artifacts/`, not shipped. It
  needs a C compiler on the generating host; if that is not acceptable, (b).

## P7. The UTC instant of a `datetime` must lie in years 0001 to 9999 (OT-WIRE-411)

Status: **assumed** (recommendation built in: OT-WIRE-411 stays).

- **Why it is open.** ADR 0056 limits the offset and the text, not the instant. .NET refuses
  `0001-01-01T00:00:00+01:00` and `9999-12-31T23:00:00-01:00` [verified: `DateTimeOffset`
  constructor throws]; Java `OffsetDateTime` holds both [unverified]. Without the rule one value
  exists in one language only.
- **Recommendation.** Keep the rule (refuse in every language).

## P8. Base64 with non-zero unused bits is refused (OT-WIRE-403)

Status: **assumed** (recommendation built in: OT-WIRE-403 refuses non-zero unused bits and whitespace).

- **Why it is open.** "Padded standard base64" does not say what happens to the unused bits of the
  last character. `QQ==` and `QR==` both decode to the byte `41`. .NET `Convert.FromBase64String`
  refuses `QR==` and unpadded `QQ`; Node.js `Buffer.from(…, "base64")` accepts `QR==` [verified:
  both run]. .NET accepts embedded whitespace (`Q Q==`) [verified], so the .NET reader cannot use
  `FromBase64String` alone.
- **Recommendation.** Refuse non-zero unused bits and every whitespace (one text per value).

## P9. The reason-code list grows from 11 to 28

Status: **assumed**, with additions: `slots.json` now also lists `universalReadRefusals` (`syntax`, `trailing-bytes`, `null-not-allowed`), `range` as a write refusal of the decimals, `wrong-type` and `under-read` for `nullable`, `ext-mismatch` for `ref`, and `unsorted-key` for `json`; each addition is something a vector needed and the text of section 4 already implies.

- **State.** The design's closed list (`ext-mismatch`, `length`, `non-shortest`, `range`,
  `non-finite`, `non-canonical`, `negative-zero`, `non-canonical-text`, `wrong-type`, `too-long`,
  `under-read`) has no code for the structural and text refusals. `slots.json` adds `syntax`,
  `trailing-bytes`, `invalid-utf8`, `unpaired-surrogate`, `duplicate-key`, `unsorted-key`,
  `unknown-member`, `missing-member`, `member-order`, `escaped-name`, `undeclared-enum`,
  `flags-mask`, `null-not-allowed`, `depth`, `sub-microsecond`, and the proposed `union-tag` and
  `integral-double`.
- **Recommendation.** Confirm the list. A runner asserts the exact code, so a later rename breaks
  every runner.

## P10. OpenAPI form of a nullable slot

Status: **assumed** (recommendation built in).

- **Options.** (a) Always `anyOf: [<inner>, {"type": "null"}]`. (b) `type: [<t>, "null"]` for
  primitives and `anyOf` for references (the design allows both).
- **Recommendation.** (a): one form for the OpenAPI document too, simpler for generators.
  `slots.json` uses (a).

## P11. Java type for `flags`

Status: **assumed** (recommendation built in).

- **Options.** (a) A generated wrapper over the underlying integer with named constants (as Dart).
  (b) `EnumSet<E>` (loses unknown-bit refusal at the type level; needs a bit per member).
- **Recommendation.** (a). `slots.json` names the choice as open in the Java column.

## P12. Where the slot table lives

Status: **assumed** (recommendation built in).

- **State.** D10 says "one slot table in the catalog drives …"; the design says the catalog never
  describes a form (`design.md` section 6.1). `spec/slots.json` is that table, pinned by the spec
  tag the catalog version names, and hashed by the drift guard's `SlotTablePinned` check.
- **Recommendation.** Confirm that reading of D10.

## P13. Errata in the design documents (coordination folder, not this repository)

Status: **resolved for this repository**; the design documents in the coordination folder were not edited (see the list below, which now also holds the errata the vector slice found).

Found while verifying; the spec here uses the corrected values.

| Document | Statement | Correction | Evidence |
| --- | --- | --- | --- |
| `json-number-forms.md` section 4 item 6 | decimal64 longest text `-0.0000019999999999999999` (24) | that text has 17 digits and 25 bytes; a 24-byte example is `-0.000001999999999999999` | [verified: the strict reader refuses the design's example as too long and accepts the corrected one] |
| same | decimal32 longest `-0.0000019999999` (15) | 8 digits, 16 bytes; a 15-byte example is `-0.000001999999` | [verified, as above] |
| `json-number-forms.md` section 0 | `binary64` longest text 24 | 25: `-0.0000027633422770366734` (n = −5, 17 digits) | [verified: found by the random run] |
| `data-type-matrix.md` section 5 | binary16 golden "max 65504" | the canonical text of 65504 is `65500` (shortest text that rounds to it); `65504` is refused as not canonical | [verified: exhaustive binary16 run; .NET `Half.MaxValue.ToString("R")` is `65500`] |
| `data-type-matrix.md` section 0 | "37 slot kinds" | 34 (P1) | [verified: count] |

Errata found by the vector slice (also not edited in the coordination folder):

| Document | Statement | Correction | Evidence |
| --- | --- | --- | --- |
| `decimal.md` section 11 | decimal refusal counts 52 / 36 / 40 | the manifest and `data-type-matrix.md` section 5 plan 26 / 18 / 20 per width for each of `decimal.json` and `json-numbers.json`; the vectors follow the manifest | `vectors/manifest.json` |
| `decimal.md` section 4 rule 3 | `Divide(a, b, quantum, mode)` "gives a 34-digit IEEE quotient, then an explicit Quantize" | two roundings can disagree with one: `0.6999999999999999999999999999999999 / 2` is exactly `0.34999999999999999999999999999999995`, whose 34-digit quotient is `0.3500000000000000000000000000000000`, which rounds half-even to `0.4` at one place, while the exact value rounds to `0.3` [verified: .NET 11 `Decimal128`, scratch program]. `decimal-arith.json` defines `divide` as one rounding of the exact quotient (Java `BigDecimal.divide(b, scale, mode)`) | scratch run |
| `decimal.md` section 4 | `Round(x, digits, mode)` and `Quantize` are listed together | they differ: `Round` never adds digits (`Round(1.5, 4)` is `1.5`), `Quantize` always gives the quantum's exponent (`1.5000`); `Round` takes no negative digit count and `Quantize` has no rounding mode (it rounds half-even) [verified: .NET 11]. `decimal-arith.json` has both ops | scratch run |
| `data-type-matrix.md` section 5 | the reason list has 11 codes | 28 (P9); the file format names `bytes` and `family` where the repository uses `input` and `file` | `spec/slots.json` |
| `design.md` sections 4 and 5.3, `minimalserializers-evaluation.md` section 5.1 | members in declaration order; `[DataMember(Order)]` is an error (`OTS0005`) | superseded by design lock D17 and `messagepack-layout.md` (the order is level, order, name) | `DESIGN-LOCK.md` |
| `design.md` section 5.1 | member names are ASCII identifiers | the wire name must match `^[a-z][A-Za-z0-9]*$` (OT-WIRE-527), so a non-ASCII or capitalised name is refused by the generator | `generator-diagnostics.json` |

## P14. OT-WIRE-602 (body limits) is not a vector

Status: **assumed** (recommendation built in).

- **State.** The 16 MiB body ceiling cannot sit in a vector file. `manifest.json` lists it under
  `coveredElsewhere`, pointing at a planned conformance scenario for limits.
- **Recommendation.** The protocol-writing slice adds that scenario when section 2 becomes
  normative.

## P15. MessagePack layout of objects and unions (owner questions O1 to O5 of `messagepack-layout.md`)

Status: **resolved 2026-12-01** (lock D19, change record C9). The owner approved the recommended layout and answered
O1 to O5 yes: an object is a MessagePack `array` of exactly N items indexed by the position of OT-WIRE-523 and
OT-WIRE-524 (no holes, no names, `c0` for a null member), and a union is an `array` of an integer case tag followed
by the case's members. The 47 object, union and generic vectors that carried `"status": "pending-owner"` and
`"openPoint": "P15"` are active (with the 15 unmarked MessagePack refusals the runners held back, 62 cases run on the MessagePack side) (the JSON vectors of the same types were always decided). The member order
itself (D17) and the JSON object form are decided.

## P16. Reader precedence for object members (added by the vector slice)

Status: **assumed**. OT-WIRE-521 and OT-WIRE-526 name the reasons but not which one wins when an object has more
than one fault. OT-WIRE-526 now says: the reader goes entry by entry, an undeclared name is `unknown-member`, a
declared name below the expected position is `duplicate-key`, above it `member-order`, and an object that ends
early is `missing-member`. The vectors have one fault each, so any reader that follows the text agrees. A
different precedence changes the text of OT-WIRE-526 and no vector.

## P17. Ambiguities in section 4 the first vectors worked around

Status: **resolved** by the vector-gaps slice, which wrote the choices below as rules (see P23 for the ones the
owner may still overrule). The first vectors had worked around each of them:

- `+1` and `01` in a JSON number slot: `syntax`. `number-text.md` section 0 now says so as step 0 (the token is
  judged as a JSON number before its length), and OT-WIRE-007 repeats it.
- Ext tokens in a slot that is not an ext slot: `wrong-type` (OT-WIRE-015). `ext-mismatch` and `length` belong to
  the ext slots.
- A truncated JSON text is `under-read` and bytes after a JSON value are `syntax` (OT-WIRE-026).
- A `json` value that holds `-0`: it is an integer value (zero), so a writer refuses it (`integral-double`), and
  no text can carry it. A reader meets the JSON token `1.0` as non-canonical text; `integral-double` is therefore
  only reachable on MessagePack.
- Which reason a token with several faults gets follows OT-WIRE-007; which fault wins across different tokens
  of one body is P20.

## P18. .NET `DataContractSerializer` and MessagePack-CSharp against design lock D17

Status: **resolved** (information for the owner; checked with a scratch program on .NET SDK 11.0.100 and
MessagePack-CSharp 3.1.12, not committed).

| Rule | `DataContractSerializer` [verified] | D17 |
| --- | --- | --- |
| Members without `Order` and with `Order` | members without `Order` first, alphabetical by ordinal comparison; members with `Order` last | members with `Order` first, then the others by name: reversed (a) |
| Two members with the same `Order` | accepted; ties are broken alphabetically (`P` before `Q` for two `Order = 1`) | a generator error (`duplicate-order`) (b) |
| Negative `Order` | refused at serialization (`'Order' property specified was not found`) | refused (`negative-order`) |
| Inheritance | base type members first, then the type's own | the same, by level (stacked numbering) |
| A name repeated in a hierarchy (`new` hiding) | accepted: the XML holds both elements (`<Name/><Name>x</Name>`) (c) | refused (`duplicate-member-name`) |

MessagePack-CSharp 3.1.12 with `[DataContract]` and `[DataMember]` (dynamic code enabled): a type without
`Order` is written as a map keyed by the member name in declaration order (`82 a3 5a6564 01 a5 4170706c65 02`);
`[DataMember(Name = "z")]` changes the key; `[DataMember(Order = n)]` turns the keys into integers and the
object into an array indexed by `n` with `c0` holes (`96 02 03 c0 c0 c0 01` for the orders 5, 0 and 1), and mixing
members with and without `Order` throws (`all members key type must be same`). When the host is built for Native AOT (a file-based app is by default [unverified]) the dynamic resolver
is unavailable and the same types throw `FormatterNotRegisteredException`.
Neither library gives the D17 order, and the position of OT-WIRE-524 is a rank, not the literal `Order`.

The MessagePack form of OT-WIRE-520 uses an array indexed by position (P15), and the JSON form a name-keyed
object, so one catalog walk feeds both. A name-keyed map would name the member in every refusal and make a
same-kind swap detectable, at 45 to 65 % more bytes (`messagepack-layout.md` section 3); a positional array would
make the position the contract, which is why a change of the member order is a breaking change (OT-WIRE-528).

## P19. Design lock D18: "DateOnly and TimeOnly as integers" (found by the .NET implementer, S1b-F1)

Status: **resolved** (design lock v8 clarified D18: the exception covers today's server form, not the strict 1.0 form; the spec and the vectors stand, which is option (a)).

- **State.** D18 (design lock v7) said the Dart regeneration takes `DateOnly` and `TimeOnly` "as integers" and
  that "the readers take the integer only". `date` and `time` are text on both wires (OT-WIRE-412, 413) and a
  reader refuses an integer (OT-WIRE-414, the vectors `date.refuse.day-number-integer` and
  `time.refuse.tick-count-integer`). The two cannot both hold.
- **Options.** (a) D18 is about the Dart field types that hold these values (a day number or a tick count inside
  the Dart type), not about the wire form: the spec and the vectors stand, and the wording of D18 is corrected.
  (b) The wire carries integers for `date` and `time`: OT-WIRE-412 to 414, `slots.json`, `number-text.md`
  section 7 and every date and time vector change, and D4's "dates use the forms in section 4" gets a second text
  for `datetime`.
- **Recommendation.** (a). Option (b) removes the text form that JSON readers in every language already
  handle and adds a second integer rule for two kinds. Nothing in this repository changes under (a) except
  the wording of D18, which is the owner's change record.

## P20. Which fault wins across the tokens of one body

Status: **assumed** (the owner thread adopted option (a) as a reversible default): OT-WIRE-007 now says the first
faulty token in text order wins, the reference codec reads JSON in that order, and each wire has combining vectors
(`*.refuse.text-order-*`: an early token fault before a later structural fault, and the reverse).

- **State (before the change).** OT-WIRE-007 ordered the faults of one token only. The .NET reader went in text
  order: the first fault in the bytes decided. The reference codec of `tools/VectorGen` parsed the whole JSON text
  first, so a syntax fault anywhere beat a type fault earlier in the text. Examples, with the slot `map<int32>`:
  `{"a":"x","b":tru` is `wrong-type` (text order) or `under-read` (syntax first); in a `string` slot
  `"\ud800\x"` is `non-canonical-text` (text order) or `syntax` (syntax first). MessagePack has no such
  difference: `c1` is the only syntax fault, and `trailing-bytes` is judged last by both.
- **Options.** (a) Text order: the first fault in the bytes decides. (b) Syntax first: a JSON body is judged as
  JSON before any type or canonical-text fault, so a reader needs the whole body before it can report a type fault.
- **Recommendation.** (a). A streaming reader cannot do (b) without buffering the body, (a) allocates nothing,
  and every fault stays one that a reader can name at the byte where it stops. Under (a) the reference codec
  would parse the JSON text lazily (a change inside `tools/VectorGen`, no vector affected), and one rule
  replaces the last paragraph of OT-WIRE-007.
- **What was done.** The parser of `tools/VectorGen` no longer throws: it stops at the first fault and the typed
  reader meets that fault in text order. One rule had to be written for a token whose own bytes are faulty and
  whose kind is wrong (`tru` in an `int32` slot): it is `wrong-type` at its first byte. It is in OT-WIRE-007.
  Every earlier vector kept its reason; only the new combining vectors depend on the choice.

## P21. `duration` and `System.TimeSpan` (found by the .NET implementer, S1a-8)

Status: **assumed** (the owner thread adopted option (a) as a reversible default; no change to the text).

- **State.** `duration` is an `int64` count of microseconds and `slots.json` names `System.TimeSpan` for C#. A
  `TimeSpan` holds about 29,000 years either way, so the vector `duration.golden.max` (`9223372036854775807`
  microseconds) has no `TimeSpan`.
- **Options.** (a) A member typed `TimeSpan` refuses (`range`) a count a `TimeSpan` cannot hold when it is read,
  and the wire is unchanged. (b) The C# column of `slots.json` names `long` (microseconds) and the generated
  code offers a `TimeSpan` view that can refuse.
- **Recommendation.** (a). The wire form and every vector stay; only the C# binding documents the narrower range
  (OT-WIRE-700: "a conversion that can lose information MUST be exact or refuse").

## P22. Writers and the depth limit

Status: **assumed** (the owner thread adopted option (a) as a reversible default): OT-WIRE-604 says a writer
refuses a value deeper than 64 (`depth`) where the container opens, `depth` is a write refusal of `list`, `map`,
`ref`, `union` and `json` in `slots.json`, and 16 `write-refuse` vectors cover arrays, objects, both
mixed orders, typed lists and maps, json trees under a typed container, an object and a
union under 64 lists (typed boundary goldens at 64 levels are in `wire.json` and `objects.json`).

- **State (before the change).** OT-WIRE-600 named the reader. The .NET writers already refused to write a 65th
  level (`depth`), and `depth` was not among the `writeRefusals` of any kind in `slots.json`, so no write-refuse
  vector existed.
- **Options.** (a) A writer MUST refuse a value deeper than 64 (`depth`), `depth` joins the `writeRefusals` of
  `list`, `map`, `ref`, `union` and `json`, and `write-refuse` vectors follow. (b) Only readers refuse.
- **Recommendation.** (a): a writer that can emit a body no reader accepts breaks `write(read(bytes)) == bytes`
  reasoning (OT-WIRE-001) the other way round. It is one sentence in OT-WIRE-600 and a handful of vectors.

## P23. Choices the vector-gaps slice made (reversible)

Status: **assumed**. Each is now normative text and has vectors; each lists the alternative, which changes the
named rule and the named vectors only.

| Choice | Rule | Alternative | Vectors that change |
| --- | --- | --- | --- |
| Bytes after a JSON value are `syntax`, never `trailing-bytes` | OT-WIRE-004, 026 | `trailing-bytes` on both wires | `*.refuse.json-bytes-after-value`, `json-two-values`, `json-whitespace-after-value` |
| A JSON text that ends early is `under-read`; a number token that ends early (`-`, `1.`) is `syntax` | OT-WIRE-026, 007 | `syntax` for every cut text | `*.refuse.json-cut-*`, `boolean.refuse.json-cut-literal`, `string.refuse.json-empty-input` |
| A number token is `syntax` before it is `too-long` | OT-WIRE-007, `number-text.md` step 0 | length first, as the old step order read | `int8.refuse.text.syntax-before-length`, `decimal32.refuse.text.syntax-before-length` |
| A key repeated but not adjacent is `unsorted-key` (a key is judged against its predecessor only) | OT-WIRE-512 | `duplicate-key` (a reader keeps a set of keys) | `*.refuse.repeated-key-not-adjacent-*` |
| A `c0` key in a MessagePack map is `null-not-allowed` | OT-WIRE-512, 550 | `wrong-type` | `map.refuse.msgpack-nil-key` |
| A malformed JSON escape (`\x`, `\u12`) is `syntax`; an escape JSON allows but OT-WIRE-022 never writes (`\/`, `\u00e9`, any `\ud800`) is `non-canonical-text` | OT-WIRE-022, 027 | `non-canonical-text` for every escape that is not written | `string.refuse.json-escape-*` |
| An escape in the text of `bytes`, `uuid`, `datetime`, `date` or `time` is `non-canonical-text` | OT-WIRE-028 | the kind's own grammar decides | `*.refuse.escape-in-text` |
| Depth is judged after the header checks on MessagePack and at the bracket on JSON; an empty container at level 65 is refused | OT-WIRE-603 | depth first on MessagePack | `list.refuse.depth-65-header-cut`, `depth-65-non-shortest-header` |

## P29. A `map` may have uuid keys (strong types in collection keys, design lock D20)

Status: **assumed** (the owner ruled "list/set/map values and keys where the language allows" and strong types
for every uuid; the key form below is the adopted default, reversible).

- **State.** OT-WIRE-511 gave a `map` `string` keys only. A generated client then holds a map keyed by an id
  either as a string-keyed map (a string-typed uuid, which OT-WIRE-407 forbids) or not at all.
- **Options.** (a) A `map` has one key kind, `string` or `uuid`. A uuid key is the canonical lowercase text on JSON
  and `fixext 16` code `0x11` with the 16 RFC 9562 bytes on MessagePack; the entries are strictly ascending by the
  16 bytes. (b) Any scalar kind as a key (integers, dates, enums). (c) A uuid key as `str` text on MessagePack too.
- **Recommendation and default.** (a). The key is the same form as the `uuid` kind on each wire (one form per type,
  D4); (c) would give one uuid two MessagePack forms. (b) is not asked for: a JSON object key is text, so every
  other kind would need a text form and a refusal grammar of its own. Every other key kind is refused when a
  generator builds the catalog (OT-WIRE-514, `invalid-map-key`).
- **Order.** The ascending order of the 16 bytes equals the ascending order of the canonical texts, so one order serves
  both wires, as both texts have 36
  characters with the `-` at the same positions, the first position where two texts differ holds two lowercase hex
  digits, and `0`–`9` (U+0030–0039) precede `a`–`f` (U+0061–0066) in code point order exactly as the digit values ascend.
  The first differing digit therefore decides the byte comparison (the high nibble before the low one) and the text
  comparison the same way. The reference codec checks this against `System.Guid` bytes for every golden (`tools/VectorGen`,
  the .NET oracle), and the order of `Guid.CompareTo` agrees with it on .NET (0 differences in 200,000 random pairs rich in the bytes 0x00, 0x7f, 0x80 and 0xff), but the rule is the 16 bytes, not a library's comparison: a runner compares the bytes (or the canonical texts) and never the bytes of `ToByteArray`, which are little-endian in their first three fields.
- **Slot expression.** `map<V>` is a `string`-keyed map (every existing vector); `map<uuid,V>` is a uuid-keyed map.
- **If flipped.** To (b): OT-WIRE-511 to 514 change and each added key kind needs a text grammar, a refusal set and
  vectors. To (c): OT-WIRE-513 and the MessagePack key vectors of `map.refuse.uuid-key*` change. To string keys only:
  OT-WIRE-513 and 514, the `uuid-key*` and `uuid-keys-*` vectors of `wire.json`, the four `registry-*` vectors of
  `objects.json`, the nine `invalid-map-key` and accept cases of `generator-diagnostics.json` and the key kinds of
  the `map` row go, and OT-WIRE-407 would have to forbid a uuid-keyed collection in a generated client.

## P30. `IReadOnlySet<T>` has no wire kind (design lock D21)

Status: **assumed**.

- **State.** D21 lists `IReadOnlySet<T>` among the read-only collection types a C# DTO may hold "as the shape
  needs", and Dart sets as unmodifiable sets. The slot table has `list` and `map` only: no `set` kind.
- **Options.** (a) No set kind: a generator emits `IReadOnlyList<T>` and a Dart `List<T>` for every collection, and
  uses a set type only when a later `set` kind exists. (b) Add a `set` kind: a `list` on the wire whose items are
  strictly ascending and unique (a reader refuses a repeat and an order fault), with vectors and a row.
- **Recommendation and default.** (a). A set kind is a new wire kind with its own order and refusal rules; it
  needs the owner's decision on the element kinds (a set of strings, of uuids). If flipped to (b): a new row in
  `spec/slots.json`, rules and vectors, and the generator contract of OT-WIRE-408 names the set type.

## Decisions waiting on the owner (defaults adopted by the owner thread, reversible)

One line per point: the question in plain words, the default adopted, and what changes if the owner flips it. P3
and P4 are decided (design lock D16) and are not listed. Nothing here blocks a runner: each default is built into
the rules and vectors, and a different answer is a known edit.

- **P5, uint formats for non-negative integers.** Should a non-negative integer use the `uint` MessagePack formats (`ce 7fffffff`)? Default: yes, confirm. If the owner flips it: OT-WIRE-101 changes and every golden and `non-shortest` refusal that holds a non-negative value in a `d0` to `d3` form changes bytes in `ieee.json`, `wire.json` and `objects.json`.
- **P7, year range of the UTC instant of a `datetime`.** Must the instant, not only the text, fall in years 0001 to 9999? Default: yes (OT-WIRE-411). If flipped: OT-WIRE-411 goes, the five `datetime.refuse.instant-*` vectors become goldens, and .NET needs a wider type than `DateTimeOffset`.
- **P8, base64 with non-zero unused bits.** Is `QR==` refused? Default: yes, with every whitespace (OT-WIRE-403 and 406). If flipped: two texts name one byte string, OT-WIRE-001 needs an exception, and the `bytes.refuse.nonzero-unused-bits*` vectors become goldens.
- **P10, OpenAPI form of a nullable slot.** Is it always `anyOf: [inner, {"type": "null"}]`? Default: yes. If flipped: only the `openapi` column of `slots.json` and the generator change; no vector changes.
- **P11, Java type for `flags`.** A generated wrapper over the integer (as Dart), or `EnumSet`? Default: the wrapper. If flipped: only the Java column of `slots.json` changes; no vector changes.
- **P16, precedence of object member faults on JSON.** Does the first fault in the text decide (undeclared, then repeated, then out of order, then missing)? Default: yes (OT-WIRE-526). If flipped: the text of OT-WIRE-526 changes; no vector has two faults of that kind.
- **P17, ambiguities the first vectors worked around.** Resolved by the vector-gaps slice and written as rules (P23 lists the ones still reversible); nothing waits on the owner.
- **P18, `DataContractSerializer` and MessagePack-CSharp against D17.** Information only: neither library gives the D17 order, so the generator owns it. Default: no action. If the owner wants a library adapter, that is a new slice; no rule or vector changes.
- **P19, wording of D18 (`DateOnly` and `TimeOnly` as integers).** Fixed in design lock v8: D18's exception covers today's server form, not the strict 1.0 form, so `date` and `time` stay text. Nothing waits.
- **P20, which fault wins across the tokens of one body.** First faulty token in text order, or JSON judged as JSON first? Default: text order (OT-WIRE-007). If flipped: the last paragraph of OT-WIRE-007 reverses, the reference reader parses first again, and four vectors change their reason (`map.refuse.text-order-wrong-type-before-cut-json`, `map.refuse.text-order-unsorted-key-before-cut-json`, `string.refuse.text-order-non-canonical-escape-before-syntax`, `ref.refuse.text-order-wrong-type-before-cut-json`).
- **P21, `duration` outside `System.TimeSpan`.** A `TimeSpan` member refuses (`range`) a count it cannot hold, and the wire stays an `int64`. Default: yes. If flipped: the C# column of `slots.json` names `long` and a `TimeSpan` view; no vector changes.
- **P22, writers and the depth limit.** Does a writer refuse a value deeper than 64 (`depth`)? Default: yes (OT-WIRE-604). If flipped: OT-WIRE-604 and the `depth` write refusals of five kinds in `slots.json` go, and 16 `write-refuse` vectors go (`wire.json` 6, `objects.json` 10).
- **P23, choices the vector-gaps slice made.** Default: they stand (the table above lists the rule and the vectors each one touches); no new question.
- **P24, wrong kind of token.** A token that starts a different KIND of token than the slot takes is `wrong-type` at its first byte (`tru` in an `int32` slot is `wrong-type`, not `under-read`), consistent with OT-WIRE-015. Default (confirmed by the owner thread, reversible): `wrong-type`. If flipped to `under-read`: OT-WIRE-007 text and the text-order vectors that start a wrong-kind token change.
- **P25, a whole number of 2^63 or more in a `json` tree.** Does a writer refuse it? Its canonical text is plain digits up to 1e21 (`9223372036854776000`), which every reader takes for an integer outside `int64` and refuses, so the value could not be read back. Default: yes, the writer refuses every whole binary64 of magnitude 2^63 or more with `range`, on both wires, 1e21 and above included although their text (`1e+21`) has an exponent and would read back (OT-WIRE-542; the value set is the one `slots.json` already named: `int64` integers and non-whole binary64 values). Readers refuse the same numbers, with the same reasons, in the same order, on both wires: a MessagePack `float 64` of 2^63 or more and a JSON number text such as `1e+21` are `range` (-2^63 is within `int64`: `integral-double`). Reversal of the first default, which left readers unchanged (a reader still accepted `1e+21` and a MessagePack float of 2^63 or more, which no writer produces): both implementations found, by a MessagePack fuzz test, that an accepted input then has no written form, which breaks OT-WIRE-001 (`write(read(bytes)) == bytes`), and both closed the set on read; the owner's rule is "perfect or refused" (design lock D16). Adopted by default in the reader slice P25r (a change of defaults, not of the lock; no new lock decision). The nine reader vectors are `json.refuse.whole-*` in `objects.json` (`objects.json` 179 to 188). If flipped back to readers that accept such a value: OT-WIRE-542 loses its reader sentence, OT-WIRE-001 needs the exception "every accepted input except the whole numbers of a `json` tree", the nine vectors go (or become goldens a reader returns and a writer cannot write), and both ports delete the check in two readers. If flipped to the narrow rule (refuse only 2^63 up to just below 1e21): OT-WIRE-542 and the `slots.json` value set change, and the write refusals for 1e21 and the largest finite value (`json.write-refuse.integral-1e21-first-exponent-text`, `json.write-refuse.integral-largest-finite`) become goldens, as do the reader vectors for 1e21 and the largest finite value (`json.refuse.whole-*1e21*` and `json.refuse.whole-*largest-finite*`, both wires).
- **P26, the tag of a union on JSON.** A case id follows the wire-name pattern (OT-WIRE-527), a `$type` that is not a string is `wrong-type`, `null` is `null-not-allowed` (the reference codec said `wrong-type`), and a string that is no valid case id (`Square`, empty) is `union-tag`; a generator refuses such an id (`invalid-case-id`, five new `generator-diagnostics.json` cases). Default: yes. If flipped to free-form case ids: OT-WIRE-527 drops the sentence on case ids, the five diagnostics go, and the escaping rule for a case id in the tag is needed.
- **P27, member names and separators on JSON.** A member name with any well-formed escape is `escaped-name` (`\n`, `\/`, `A`, `\ud800` as well as `a`), a malformed or cut escape in a name is `syntax` or `under-read`, a name that is not a string and a trailing comma are `syntax`. Default: yes (OT-WIRE-020, 023, 526). If flipped (for example an escape that decodes to a name that does not exist is `unknown-member`): OT-WIRE-023 changes and the `ref` vectors of `objects.json` named `json-escaped-name-*` change their reason (the 8 escape vectors); nothing is marked pending.
- **P28, vector gaps and unspecified orders found by the .NET and Dart implementers of objects, unions and `json` trees** (S1c-11 to S1c-13 and the vector-gap list of S1c; S4c-F7 and S4c-15 to S4c-19). Both ports chose the same default for each line below, and no vector pins any of them yet (adding vectors is a later slice). A flip changes the rule named and the ports' readers.
  - **Depth against length.** At the 65th level of an object or union array, depth is judged before the length (`depth`, not `missing-member` or `union-tag`, and an empty union array at the 65th level is `depth`); OT-WIRE-521 and 603 do not say. Default: depth first. If flipped: one sentence in OT-WIRE-603 and the reader order in both ports.
  - **A nil union tag.** `c0` as a union tag on MessagePack is `union-tag` (a token of another kind), while `$type: null` on JSON is `null-not-allowed` (OT-WIRE-531, P26). Default: keep the difference (the tag is an integer on MessagePack and a `string` slot on JSON). If unified: either `c0` becomes `null-not-allowed` (one line in OT-WIRE-531, both ports) or `$type: null` becomes `union-tag` (reverses P26).
  - **Other union tag tokens on MessagePack.** A tag that is not an integer (a string, nil, a boolean, a float, an array) is `union-tag`; `c1` is `syntax`; a tag that is cut is `under-read` and one that is not shortest is `non-shortest` (OT-WIRE-007); a negative tag, a tag of 2^63 or more and a tag that names no case are `union-tag`; the tag is judged before the length of the case array (`93 05 00 00` is `union-tag`). Default: as stated. If flipped: OT-WIRE-531 names the tokens, and the ports change the reason of the token that moves. Vectors hold only a string tag and an undeclared integer.
  - **Large unions.** A union of more than 128 cases (a tag in the `uint 8` format `cc 80`) and a union whose case ids are not given in tag order (the tag is the rank by UTF-8 bytes, OT-WIRE-530; the fixture's unions have two cases in rank order). Default: the rank rule holds for any order and count; no vector. If flipped: only a rank rule that limits the count or fixes the order of the catalog.
  - **Odd tokens in a `json` tree.** A `float 32` (`ca`), a fixext or ext 8 and `bin` are `wrong-type` (only `bin` has a vector), a map key that is not a string is `wrong-type` and a nil key is `null-not-allowed` (OT-WIRE-512), `-0.0` is `integral-double` (it is the integer 0), and a MessagePack integer that is not shortest is `non-shortest`. OT-WIRE-540 names `cb` as the one float token and says nothing of `ca`; this is what the ports implement, not an addition to the spec text. Default: as stated. If flipped: OT-WIRE-540 and 541 name the refusals, with their vectors.
  - **Swapped members of one kind.** Two adjacent members of the same kind written in each other's places read back without a refusal on MessagePack, because the positional layout cannot see it (`ref.golden.pair2-adjacent-strings` is a golden; the cost is named in the layout note). No refusal is possible without names; a vector that states it as accepted would make the cost a decision. Default: accepted, no vector. If flipped: the layout carries names or a check, which reverses D19.

- **P29, uuid keys in a `map`.** May a `map` have `uuid` keys, as the `uuid` kind on each wire, ascending by the 16 bytes? Default: yes, `string` or `uuid` only (OT-WIRE-511, 513, 514). If flipped: see P29.
- **P30, a set collection.** Is there a `set` wire kind? Default: no; generated DTOs hold `IReadOnlyList<T>` and unmodifiable lists. If flipped: a new row, rules and vectors (P30).

### Answered by the owner

P15 and O1 to O5 were answered yes, as recommended, on 2026-12-01 (lock D19, change record C9). Kept here with what a flip would have changed.

- **A generated client holds a uuid as a strong type** (owner ruling relayed 2026-12-01: "It's non-optional. String over the wire but strong types in every client that can represent them." and "it also means that C# gets Guids, of course, not strings, on clients that are generated from the spec file."). Lock D20, change records C10 and C11, rule OT-WIRE-407; `slots.json` fixes the type per language (`System.Guid` in C#, `UuidValue` of `package:uuid` in Dart) and `SlotsCheck` refuses a string type in the `uuid` column and any other type for C# and Dart. The wire form of OT-WIRE-404 and 405 does not change; the collection keys of P29 add vectors.
- **P15, MessagePack layout of objects and unions** (design document `messagepack-layout.md`, questions O1 to O5 below). Default: a positional array, no names, an integer case tag. If flipped: OT-WIRE-520, 521 and 530 change, and the 47 vectors of `objects.json` marked `pending-owner` are regenerated; every JSON vector stays.
- **O1, what a minor version may change.** A minor catalog version adds types, operations and hubs only (OT-WIRE-528). If flipped to allow new members: positions are no longer a stable contract and the positional array of P15 cannot hold.
- **O2, the union tag on MessagePack.** An integer: the rank of the case id by UTF-8 bytes (OT-WIRE-530). If flipped to the case id string: OT-WIRE-530 and 531 change, and the union vectors marked `pending-owner` change their tag byte.
- **O3, what `Order` means.** A sort key, not an index (OT-WIRE-524): `[Order = 5]` on the only member is position 0. If flipped to an index: holes appear in the array, and OT-WIRE-520, 521, 523 and 524 and the order vectors change.
- **O4, partial record-hub updates.** They become their own patch type, not a partly filled record (the record-hub section of the protocol is still an outline). If flipped: the patch type is not written and a partial update would need an absent-member rule, which OT-WIRE-551 forbids.
- **O5, REST JSON key order.** The change of JSON key order for REST bodies belongs to the single cut that moves every wire to its strict form, never to a piecemeal change. If flipped: a REST-only migration step is added and one body would have two forms for a while, which OT-WIRE-001 forbids.
