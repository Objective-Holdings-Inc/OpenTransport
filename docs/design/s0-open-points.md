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
  count per category. (Later: the owner added `uri`, point P82, so the table has 35 rows and five scalars.)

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

## P30. `IReadOnlySet<T>` has no wire kind (design lock D21, before lock 15)

Status: **resolved** (option (a), lock 15: D21 no longer names a set type; issue 8).

- **State.** D21 lists `IReadOnlySet<T>` among the read-only collection types a C# DTO may hold "as the shape
  needs", and Dart sets as unmodifiable sets. The slot table has `list` and `map` only: no `set` kind.
- **Options.** (a) No set kind: a generator emits `IReadOnlyList<T>` and a Dart `List<T>` for every collection, and
  uses a set type only when a later `set` kind exists. (b) Add a `set` kind: a `list` on the wire whose items are
  strictly ascending and unique (a reader refuses a repeat and an order fault), with vectors and a row.
- **Recommendation and default.** (a). A set kind is a new wire kind with its own order and refusal rules; it
  needs the owner's decision on the element kinds (a set of strings, of uuids). If flipped to (b): a new row in
  `spec/slots.json`, rules and vectors, and the generator contract of OT-WIRE-408 names the set type.

## P31. `format` and `info.version`: two versions, two fields (work package C0, round 2)

Status: **assumed** (the owner's round-2 decision, adopted default, reversible).

- **State.** The first draft used one top-level `version` for two things: the version of the document format
  (OT-CAT-002: a reader refuses another major and a higher minor) and the API's own version (section 11, the hello of
  D14, OpenAPI `info.version`). The first API that published a minor `"1.1"` would have been refused by every
  reader, and an OpenAPI emitter had no API version to write. The pre-specification producer writes `"1.0"` in a
  top-level `version` (the brief of C0 said 3; no 3 exists in the producer); there it is the API version.
- **Decision.** `format` (top level, `"1.0"` for this specification, OT-CAT-002) is the document format and changes
  only when `catalog.md` does. `info.version` is the API's `"<major>.<minor>"` (OT-CAT-003, OT-CAT-100). A minor API
  version never changes `format`. The old top-level `version` is an unknown key and refused. The label collision of
  the first draft is gone.
- **Evidence.** `rich.catalog.json` is format `1.0` at API version `3.2` and conforms; the test
  `AnApiVersionMovesWithoutTheFormatMoving`; refusals `unsupported-format.*`, `schema.api-version-is-not-major-minor`,
  `schema.missing-api-version`, `schema.legacy-version-key`.
- **If flipped.** Back to one field: the schema, the three fixtures, `CatalogChecker`, OT-CAT-002, 003 and 100 and
  the findings (A13) change, and an API minor refuses at every reader that implements an older format minor.

## P32. `serializers`, `defaultSerializer` and the per-operation `serializers` are legacy

Status: **assumed** (follows design lock D10).

- **State.** The pre-specification catalog declares two serializers (`msgpack`, `json` with their media types),
  a `defaultSerializer` that must be `msgpack`, and a `serializers` list on every operation. All 267 operations of
  the real catalog list the same two, and the validator accepts no other.
- **Evidence.** D10: no serializer choice exists and nothing is configurable; `protocol.md` section 3 and the
  design note fix the media types as envelope constants. A list that has one possible value carries no
  information, and a key a catalog may set is a configuration point.
- **Options.** (a) Absent from the format, and refused where present (OT-CAT-001). (b) Kept as constants.
- **Recommendation and default.** (a).
- **If flipped.** To (b): `serializers` returns to the root and to every operation as a closed constant
  (`["msgpack","json"]`), `catalog.schema.json` and the fixtures gain it, and the producer's output stays as it
  is.

## P33. Fields the format does not carry

Status: **assumed**.

- **State.** The pre-specification catalog writes: `nullable` on every member, parameter and type parameter
  (equal to the nullability of the type expression in all 2,926 members and every parameter); `initiator` on
  every operation (always `client`; the shape `push` is the server-initiated one); `signature` on a generic;
  `typeParams` as objects; `format` and `offset` on date and time kinds, `format` on strings; `obsolete` as a
  boolean beside `obsoleteMessage`; a required `description` (a copy of the name in 798 of 802 types and every
  member); an operation `displayName` (245 of 267 are free text) from which the generated method name is derived.
- **Options.** (a) Drop each: the type expression carries nullability (`nullable<T>`); the shape decides the
  initiator; the name and `parameters` decide a signature; a form is the slot table's (`protocol.md` 4.1: the
  catalog names a kind and never a form); one optional `obsolete` message says both; `description` is optional;
  an operation has an explicit `name` (an identifier). (b) Keep any of them, which gives a second place for a fact
  and a rule that they agree (the pre-specification validator has that rule four times).
- **Recommendation and default.** (a) (OT-CAT-020, section 7, section 10).
- **If flipped.** Per field: a key returns to the schema, a rule says it equals what it duplicates, and every
  fixture and refusal that has the key changes.

## P34. Interfaces, `implements`, type-parameter constraints and aliases are not in the catalog

Status: **assumed**.

- **State.** The pre-specification catalog has `interface` entries (3), `implements` (7 types), and constraints
  on type parameters (`number`, `class`, `enum`, a reference); all 8 generic templates constrain their one
  parameter to an enum. An alias entry does not exist.
- **Evidence.** None of these is a wire fact: positions and forms never depend on an interface or a bound
  (OT-WIRE-522), D10 puts only contract types on the wire, and a second name for a type would be a second form.
- **Options.** (a) None of them. A C# source may keep its interfaces and bounds; they are not generated into other
  languages. (b) Interfaces and constraints as optional entries and fields, checked by the cross rules the
  pre-specification validator has (about 25 rules).
- **Recommendation and default.** (a).
- **If flipped.** To (b): `interface` becomes a fourth entry kind with its own rules, `implements` and
  `constraint` return, and generators emit interfaces and bounds in every language.

## P35. A closed generic has no entry; a `parent` may be a closed generic

Status: **assumed**.

- **State.** A generic is a template (`parameters`) and a closed use is a type expression (`Page<int32>`).
  OT-WIRE-522 writes a closed generic as the object it denotes with the positions of the template.
- **Options.** (a) No entry per closed use; a generator derives one type per distinct closed expression; a
  `parent` is a type expression, so a base may be a closed generic and D17's levels stay (a flattened base would
  lose its level). (b) An entry per closed use, which duplicates a template once per argument list.
- **Recommendation and default.** (a). Closing a template must not break a rule of its members (nested nullable,
  `nullable<json>`: OT-CAT-022, 051).
- **If flipped.** To (b): `types` gains a `closed` entry kind and every use names it; the real catalog's 18
  uses become entries.
- **Round 4 (NB6).** The finite-value pass memoises per closed use, skips a template whose closure was already refused, and has one work
  budget of 100,000 closed uses for the whole catalog (`generic-instantiation-limit` once, at the pointer where it ran out). A branching chain of
  thirty templates ends in 0.7 s and 54 MB; the tests count work units instead of time.
- **Round 2 (B2, B8).** A template may name itself, directly or through others, only with its own parameters bare and
  in order (regular recursion); any other recursion (`Node<T>` naming `Node<list<T>>`) is `non-regular-generic`,
  because a generator that derives one closed type per distinct closed expression would never end (the first draft's
  checker did not either). Every check that closes a template stops after 512 closed uses or 1,024 parts
  (`generic-instantiation-limit`). The finite-value rule closes generics before it looks at required members, so a
  tree whose children are a generic page is valid. If flipped to allowing growth: no checker or generator can
  terminate on the inputs, so a bound is the only alternative.

## P36. `transports`: explicit, D1 read as "client-initiated", the client channel is protocol (round 2)

Status: **assumed**; **needs one owner line**.

- **State.** Every operation lists its transports. The real catalog lists `rest` for 118 unary operations that are not
  in a hub and the session pair for the 149 others; no hub operation lists `rest`. D1 says every non-duplex operation
  is also exposed as REST. `plan.md` 3.6 and 3.7 make a hub's per-connection client channel the carrier of
  server-to-client calls: opened once, a second open is 409, and over REST it answers 405 (each REST request gets its
  own hub instance).
- **Decision (option d of the review).** The catalog is strict on D1 for client-initiated operations: a unary, a
  server-stream or a client-stream operation lists `rest`; a duplex operation never does; a hub operation lists the
  session pair; an operation on the session pair needs the service `mount`. A server-to-client call is a `push`
  operation of the hub (session pair, no `rest`, server-initiated). The client channel itself is protocol
  (`protocol.md` section 6) and not an operation: `client` is a reserved hub operation pattern
  (`reserved-pattern`). No exemption keyed on a name.
- **For the owner.** The adopted reading is "D1 means client-initiated operations", which covers `push` (a `push` is
  never REST-exposed). The text of D1 says "every non-duplex operation"; please confirm the reading.
- **Amended 2026-12-07 (design lock D1, C17).** The owner decided that a non-duplex client-initiated operation of a hub
  may list the session pair only and have no REST route: OT-CAT-061 now requires `rest` of a `unary`, a `server-stream`
  and a `client-stream` outside a hub, and a hub operation lists the session pair with or without `rest`. A session-only
  hub operation answers 405 `not-allowed` on REST like a `duplex`, and the OpenAPI document does not hold it.
- **Evidence.** `invalid-transports.*`, `reserved-pattern.client`, `invalid-transports.push-listing-rest`; the real
  catalog broke D1 125 times (A4; none for a hub operation since the amendment above, A4 recording that no hub operation lists `rest`) and uses the reserved pattern once (A14).
- **If flipped.** To an exemption by name (option b): OT-CAT-061 names an operation `Client` of shape `server-stream`
  and the catalog carries the channel. To deriving the transports (option c): the field leaves the schema and a
  service-level REST-only operation needs another way to be said.

## P37. Problem statuses, path-parameter kinds, composed-path uniqueness

Status: **assumed**.

- **State.** `plan.md` 8 fixes a status vocabulary; the real catalog declares 501 and 502 once each. The
  pre-specification spec limits parameters to the path but gives no list of types; `design.md` 6.3 says a path
  parameter uses the slot text forms and that decimals never appear. The producer rejects two operations on one
  composed path.
- **Options and defaults.** (a) `problems` is a unique list from 400, 401, 403, 404, 409, 413, 422, 429, 503
  (405 and 500 are implied); a path parameter is an integer kind, `boolean`, `string`, `uuid`, `date`, `time`,
  `datetime` or an enum; the composed path of an operation is unique in the catalog (the session addresses an
  operation by path alone, so `GET` and `DELETE` on one path would collide there). (b) A wider vocabulary,
  floats and durations in a path, or uniqueness by method and path.
- **If flipped.** The schema enum of `problems`, OT-CAT-062 and 070, the refusals `invalid-parameter-type.*`,
  `duplicate-path` and `schema.problem-status-outside-the-vocabulary`.

## P38. The record hub (`protocol.md` section 9 is still an outline) (round 2)

Status: **assumed**; **owner conflict noted**.

- **State.** D7 puts the abstract record with a `Guid` id and bidirectional streamed updates in scope; O4 and D19 give a
  partial update its own patch type. `plan.md` 3.9 proposes `kind: "record"` with `recordType` and a `RecordOpen`
  first frame (create with a null id) that the owner has not ruled on; the first draft carried that frame in `rich`.
- **Decision.** The hub carries `record: { type, patch }`. `type` is a concrete, non-generic object type whose root
  ancestor declares `id` of type `uuid`; `patch` is a concrete, non-generic object type that differs from `type`
  (D19: never a partly filled record). The hub has an operation named `Open` of shape `duplex` with exactly one path
  parameter, `id` of type `uuid` (the owner's ruling 8: `HandleAsync(id, updates)`), whose `request` is the patch type or
  a union with a case of it and whose `response` is the record type or a union with a case of it. The frame that creates a
  record with a null id is removed from `rich` until the owner rules on it; the rest of the frames stays for section 9.
- **Conflict for the owner.** Ruling 8 says the id type follows the record's key type; D7 says the id is a `uuid`. The
  catalog follows D7 (a non-nullable `uuid`); a record keyed by another type would need the rulings reconciled.
- **Evidence.** `invalid-record-type.patch-is-the-record-type`, `invalid-record-operation.*`, `rich.catalog.json`.
- **If flipped.** The frame types become built-in catalog types (a `RecordOpen` and a union of frames) and OT-CAT-080
  checks `Open` against them; or the key type becomes a parameter of the hub.

## P39. `push` is in the shape list, `datagram` is not

Status: **assumed**.

- **State.** `protocol.md` section 5 lists unary, server stream, client stream, duplex, push and datagram. The real
  catalog has no `push` operation; the pre-specification validator accepts the shape. `plan.md` 5 says datagram is
  "defined but optional: a peer advertises the capability" and 13 adds "a capability flag for datagram" to the catalog.
- **Options.** (a) `push` stays (a closed list that the producer already knows, with the rules of the other
  streams); `datagram` is a session capability negotiated at the hello, not a catalog fact. (b) Drop `push` until an
  operation needs it. (c) Add `datagram` as a shape.
- **Recommendation and default.** (a).
- **If flipped.** (b): `push` leaves the schema enum and OT-CAT-060 and 061. (c): a shape and a transports rule.

## P40. Two spellings of a type expression are refused

Status: **assumed**.

- **State.** The grammar of `vectors/README.md` and the reference parser of `tools/VectorGen` accept `map<string,V>`
  (read as `map<V>`) and `nullable<json>`.
- **Options.** (a) Refuse both in a catalog: `map<string,V>` is a second text for one slot (`non-canonical-type-expression`),
  `nullable<json>` is a second form of null (`redundant-nullable`, OT-WIRE-007 gives `json` its own null). (b) Accept
  both and normalise.
- **Recommendation and default.** (a): one text per type, as D4 says of the wire.
- **If flipped.** (b): two codes and four refusals go, and a generator normalises before it compares expressions.

## P41. Enum values are JSON integers; `underlying` is explicit; catalog numbers are canonical integers

Status: **assumed**.

- **State.** The stand-in fixture writes an enum value as text (`"value": "5"`, so that 128-bit values fit), and
  both runtimes read it so. The pre-specification catalog writes integers (883) and text (10, in one enum), with no
  `underlying`.
- **Options.** (a) A JSON integer, never text (D12: only text and dates are text), the underlying kind explicit
  and one of the eight integer kinds a C# enum can have (`int8` to `int64`, `uint8` to `uint64`); every number in
  a catalog is an integer in canonical text, and a reader needs a lossless number parser. (b) Text for every
  value. (c) A default `underlying` of `int32`.
- **Recommendation and default.** (a). The runtimes keep reading the stand-in until their adapters take
  `conformance/catalog/objects.catalog.json`, which `tools/CatalogCheck` proves is the same data (follow-up issues in
  both runtime repositories).
- **If flipped.** To (b): `value` is a string in the schema and the 128-bit kinds could be underlying kinds.
  To (c): `underlying` becomes optional with a stated default, which is a default value in a catalog.
- **Round 2 (P41, N6, N14).** `-0` is refused (an integer in canonical text is `0` or `-?[1-9][0-9]*`). A reader
  MUST parse integers losslessly, never through a double: Dart's `jsonDecode` turns an integer above 2^63 - 1 into a
  double, so `Mask64.all` (18446744073709551615) and `Mask64.high` (9223372036854775808) are required test values of
  every generator that reads a catalog. `CatalogCheck` proves it with `IntegersAbove2Pow53AreReadLosslessly` (2^53 and
  2^53 + 1 are two values; 2^64 is out of range).

## P42. A union is the abstract base, and a parent is abstract (round 2, B6 and B7)

Status: **assumed** (the owner's round-2 decision).

- **State.** The S2 generator (`OpenTransport.NET`, branch `wp/s2-generator`) builds a union as the abstract base record
  with `[KnownType]` cases deriving from it, refuses a contract record that is neither sealed nor an abstract union base
  (`OTS0015`), and its fixtures mark `Root` and `Mid` abstract. The first draft needed a `union` entry and an abstract
  `object` entry that both wanted the C# name, and let a concrete type be a parent, so a slot of the base type that held a
  subtype dropped its members.
- **Decision.** A union entry IS the abstract base: one entry with one name, optional `members` (the first level of every
  case) and `cases`. Every case type has the union in its parent chain, whether or not the union has members
  (`union-case-not-derived`: `slots.json` says a C# abstract base with `[KnownType]` cases and a Dart sealed class with
  subclasses, and S2 refuses any other case); every concrete type that has a union in its chain is one of its cases
  (`union-subtype-not-case`); a type is a case of at most one union (`case-of-two-unions`). The record-hub frames of `rich` are
  one union per direction with distinct case types, and `Survey`, `SurveyPatch`, `Circle` and `Square` derive from their unions
  (round 3, NB1). A type
  named as a `parent` is abstract (`parent-not-abstract`); a case type is concrete, so it is never a parent. A slot names
  a union, never an abstract object (`abstract-type-used`). `rich` and `objects.catalog.json` (written by `VectorGen`) mark
  `Stamp`, `Located`, `Root` and `Mid` abstract; the stand-in fixture needs no key (the parity check derives it).
- **Round 4 (NB9).** S2 (`TypeWalker`) derives a case id from the case type's name with the first letter lowered, so the catalog's case id
  MUST be exactly that (`case-id-not-type-name`, OT-CAT-040). `rich`'s `SurveyOutput` is `survey` (tag 0) and `surveyDeleted` (tag 1), which
  is what S2 produces by hand: `Survey` and `SurveyDeleted` lowered, ranked by UTF-8 bytes. If flipped: a case-id attribute in S2.
- **Evidence.** `parent-not-abstract.*`, `union-case-not-derived`, `invalid-position.union-base-members`, the union `Event`
  of `rich`, `AUnionThatIsTheBaseOfItsCasesCarriesTheMembersEveryCaseStartsWith`; the real catalog has 2 subtypes with a
  concrete parent (A15).
- **If flipped.** To cases that need not derive (interfaces or wrappers in the generators): every generator guesses, and S2 can
  never produce the catalog. To concrete parents: a client generator must emit non-sealed records and a slot would need a rule for the
  subtype's members, which a positional array cannot carry.

## P43. Names: case folding, reserved core names, one namespace for generated names (round 2, B9 and B13)

Status: **decided** (issue 127, owner rulings of 2026-12-26; change record C33). Format `1.0` keeps the decision
below; format `1.1` changes it in two places:

- A type is identified by namespace and name, with no overloading by arity (OT-CAT-010, 097). Names that differ only in
  ASCII case are refused within a namespace, and so are namespaces that differ only in case.
- A Dart identifier that collides is escaped with a trailing `$` and is not refused (OT-CAT-098), the enum member names
  `wireValue` and `wireName` included. The C# universal members (`ToString`, `GetHashCode`, `Equals`,
  `EqualityContract`, `Deconstruct` and the rest of OT-CAT-092) stay refused.

- **State.** Enum members `read` and `Read`, types `Foo` and `FOO`, and operations `Ping` and `PING` collapse into one
  identifier or one file in C# and Dart. Two services with a hub `notes` produce one `NotesHubClient`; a type `NotesClient`
  collides with the client of the service `notes`; a type `List` or `Map` shadows a core type in generated code.
- **Decision.** Type names, the member names of one enum and the operation names of one scope are unique under ASCII case
  folding (`name-case-collision`); the type names and the generated client names (`Pascal(id)` + `Client`, `Pascal(hub id)` +
  `HubClient`) are one namespace (`generated-name-collision`); a closed list of 71 names (98 since P47) is refused as a type name
  (`reserved-type-name`, OT-CAT-091): every capitalised identifier of the C# and Dart columns of `slots.json` plus the attribute,
  package and runtime names the generators import; a test fails when `slots.json` gains a name that is not on the list (round 3,
  NB4). A member whose identifier is one the language defines on every object (`toString`, `hashCode`, `runtimeType`,
  `noSuchMethod`, `copyWith`, `equals`, `getHashCode`, `getType`, `memberwiseClone`, `finalize`, `equalityContract`,
  `deconstruct`, `printMembers`, `referenceEquals`), a member named as its type in another first-letter case (CS0542), and a Dart
  enum member `values`, `index`, `name`, `hashCode`, `toString`, `runtimeType` or `noSuchMethod` are refused
  (`reserved-member-name`, `member-named-as-its-type`, OT-CAT-092). **Wire member names are exempt:** they compare exactly
  (OT-WIRE-526), a generator changes the first letter only (section 10), and the accepted diagnostics case
  `names-by-bytes-not-by-case` holds `aB` and `ab` (`AB` and `Ab` after PascalCase). The generator diagnostics file predates
  OT-CAT-092; its one accepted case with a member `a` in a type `A` now names the type `Sparse` (`VectorGen`; no wire byte changes),
  and the repository check applies every rule of the catalog to every accepted case, with no exemption (round 4).
- **Round 4 (NB7, NB8).** `Pascal(s)` and the escape rule are back in section 10: a generator changes the first letter only, and a wire
  name that is a C# keyword is written with `@` where it is an identifier. Dart has no escape, so the reserved words of Dart (the
  language specification, with `await` and `yield`) are refused as wire member names, enum member names and path parameter names and,
  with the first letter lowered, as operation names; `Function`, the one built-in identifier of Dart written with a capital, is refused
  as a type name (`reserved-word`, OT-CAT-093; both keyword lists with their sources are in `catalog.md`). A member named like a
  type parameter of its type (`t` in `Box<T>`, CS0102), an operation named like an `Object` member, and an operation named like its own
  generated client (CS0542) are refused (OT-CAT-092). The real catalog has 5 reserved words and 3 enum members `Name` (A16, A17).
- **If flipped.** Generators alias or qualify instead (each its own convention, which two readers of one catalog would
  not share); or wire names fold too, which removes `names-by-bytes-not-by-case` and changes OT-WIRE-523.

## P44. Routes, methods and mounts (round 2, B3, B4 and B11)

Status: **assumed**.

- **Decision.** Composed paths compare as route templates (`x/{id}` and `x/{noteId}` are one route: `duplicate-path`);
  literals compare ordinally and a path that differs only in ASCII case is refused (`path-case-collision`), because a server
  or proxy that folds case would take them for one route; a path names a parameter once (`duplicate-path-parameter`); an
  operation that lists `rest` and carries a request (a stream) uses `POST` or `PATCH`, never the body-less `GET` or
  `DELETE` (`invalid-method`; the `Watch` operation of `rich` is `POST`); a mount is unique, no mount is another's `-ws`
  route, and no mount or `-ws` route is a REST path, all compared without regard to case (`duplicate-mount`); the composed route
  `<hub path>/client` and every route below it are reserved against every operation and every other hub root, in any case
  (`reserved-pattern`); a `push` is declared in a hub only (`push-outside-hub`) (round 3, NB3). Round 4 (NB5): every route comparison (reserved routes, hub roots, duplicate paths, case collisions, mounts) runs through one
  normaliser, `RouteKey` (`{name}` becomes `{}`, then case folding where the rule says so), so a path parameter in a hub or service pattern
  cannot hide a collision; a property test prefixes every route of every refusal case with a parameter and requires the same route codes.
- **If flipped.** Raw-text path comparison and shared mounts are the first draft; a REST stream would need a body-less
  request form, which `protocol.md` section 7 does not have.

## P45. Free text: characters and lengths (work package C1, from the review of the first Dart generator)

Status: **assumed**.

- **State.** `info.title`, `description`, `summary` and `obsolete` were any non-empty string. A generator writes them into
  comments, so a CR in a description ended a Dart `///` comment and the rest of the line was code (the review proved it
  with a top-level declaration and with a member that shadows a runtime class), a CR, U+2028 or U+0085 does the same in C#,
  and a bidirectional control or a zero-width character hides code from a reviewer of the generated file. A title with a
  line break left the header comment of every generated file.
- **Decision.** OT-CAT-011 (`invalid-text`, at the pointer of the field): at most 4,096 UTF-16 code units for a `description`
  and an `obsolete` message (about fifty lines of eighty, the same bound as a type expression) and 256 for `info.title`,
  `summary` and `$schema`; no control character (Cc) but LF and TAB, so no CR, NUL, ESC or NEL; no U+2028 or U+2029; no format
  character (Cf, the explicit list of Unicode 17.0 in `catalog.md`: soft hyphen, zero-width and directional marks, bidi
  embeddings, overrides and isolates, the byte order mark, tag characters); no private-use code point and no noncharacter; no
  lone surrogate. The title, the summary and `$schema` are one line, so LF is refused there. Unassigned code points are
  allowed (their category depends on the Unicode version). A lone surrogate in a member name makes the document not JSON
  (`schema`). The tool keeps its own table of the Cf code points and a test compares it with every code point of the runtime.
- **Escaping.** The rule keeps catalog text inside its comment; it does not make it XML. A C# generator XML-escapes `&`, `<` and `>`
  (and quotes in an attribute) in `///` documentation, a Dart generator writes the text as it is; `Tick` of the `rich` fixture
  is the test input (`generator-requirements.md`).
- **If flipped.** Allow LF in the title and summary: generators must split or collapse them. U+200C and U+200D (Persian
  text and emoji sequences need them) are allowed where a script needs them and refused elsewhere (P117). Other limits: only the two numbers of the rule and their refusal cases change. Allow CR: no, a
  generator would have to neutralise it everywhere, which is the bug the rule removes.

## P46. Nesting limit of a type expression (work package C1)

Status: **assumed**.

- **State.** A type expression could nest as deep as its 4,096 characters allow (680 levels). Generators spell the full type
  at every level, so the output grew faster than the nesting (the review measured 42 MiB at 200 levels and a formatter crash at
  260), and no wire value can fill a slot below level 64 (OT-WIRE-600 to 604).
- **Decision.** OT-CAT-053 (`type-nesting-too-deep`): at most 64 levels, counted on the text: `list`, `map` and a closed generic
  add one level to their deepest argument, `nullable`, a kind and a bare name add none. It applies to every type expression and
  to the member type that closing a template makes, and it never counts the object that holds a member. The count of the text is
  the rule and no estimate of the depth of a value: a template adds a level at every use, also when it never uses its
  parameter (`Ph<T>` with no member of type `T`, used 65 times in one another, is refused although each of its values is one
  object deep). The reason is the output of a generator, which grows with the nesting of the text.
- **If flipped.** Count the declared object types too (`list<Item>` is 2 levels): stricter, needs the declared types and
  resolves recursion by the depth of the longest chain; the count then moves with every type a catalog adds. No limit: every
  generator carries its own bound and the refusal codes differ per generator.

## P47. Reserved names: lower-case core types, type parameters, the grown type-name list (work package C1)

Status: **assumed**.

- **State.** OT-CAT-093 refused the reserved words of Dart but not `int`, `double`, `num`, `bool` and `dynamic`, which a Dart
  class cannot use as a member (`final int int;` is "'int' isn't a type"); OT-CAT-091 refused type names but not the names of
  type parameters (`Box<String>` compiled to a class whose `String` is the parameter); the spec list lacked `Null` and
  `Never`, which the tool refused; the list had none of the other `dart:core` names or the CLR names of the C# keyword types.
- **Decision.** The five lower-case names are refused as a wire member, an enum member (first letter lowered), an operation
  (first letter lowered) and a path parameter, under `reserved-word`, with the Dart column of `slots.json` pinned by a test.
  A type parameter may not be a name of the OT-CAT-091 list or `Function` (`reserved-type-parameter-name`, OT-CAT-094). The list
  grows from 73 to 98 names: `ArgumentError`, `BigInt`, `Comparable`, `FormatException`, `Iterator`, `Pattern`, `RangeError`,
  `Record`, `StackTrace`, `StateError`, `Symbol`, `TypeError`, `UnsupportedError` (types of `dart:core` a generated library or
  client names) and `Byte`, `Char`, `Int16`, `Int32`, `Int64`, `SByte`, `Single`, `UInt16`, `UInt32`, `UInt64`, `IntPtr`, `UIntPtr` (the CLR names of
  the C# keyword types; `nint` and `nuint` are their aliases and cannot be type names). `identical` and `print`, the top-level
  functions of `dart:core` that generated code may call inside a class, are reserved member names (`reserved-member-name`). The text of OT-CAT-091 now lists every name of the tool, with `Null` and `Never`, and a test fails when
  they differ. The exports of one generator's runtime package (`WireReason`, the builder's `Field`, `Then`, ...) are not in the
  list: they belong to that generator, which refuses them itself (S5-Q12 item 2 of the Dart generator).
- **If flipped.** Leave `identical` and `print` to the generator (it renames or qualifies its calls): the catalog then accepts a
  member of those names that a Dart class can declare only if every call is qualified. Put the runtime names of the Dart generator in the catalog list: the catalog then names the packages of one
  language, and every package change is a minor format version. Narrow the list to the names the generators use today: fewer
  refusals of real type names (`Match`, `Symbol`), and a generator that starts to use one more name breaks catalogs that were
  valid.

## P48. A closed generic never takes a collection as an argument (work package C1)

Status: **assumed** (owner decision relayed with the work package).

- **State.** `Page<list<uuid>>` closed a template with a collection. Generated DTOs own and freeze their collections (D21), but
  a member typed by a type parameter is not a collection where the template is written, so a generator could not freeze it,
  and `Page<List<UuidValue>>` was a value whose inner list was mutable.
- **Decision.** OT-CAT-054 (`generic-argument-is-collection`): an argument is not a `list`, a `map`, `bytes` or a `nullable` of
  those, in any closed use (member, parent, request, response, `closedUses`). The form is an object type that has the
  collection. `json`, objects, enums, unions, closed generics and `nullable` of those are allowed. The `rich` fixture wraps its
  list (`IdList`); the object vectors name no such use, so no vector changes. The non-regular and instantiation-limit refusal
  cases use `Page` and `Slot` where they used `list` and `map`, with the same codes and pointers.
- **If flipped.** A generator emits one class per closed use that has a collection argument and keeps the template private
  (the other choice of S5-Q3), which makes the generated code grow with the closed uses.

## P49. A nullable type parameter is refused (work package C1)

Status: **assumed** (owner decision relayed with the work package).

- **State.** `Slot<T>` with `value: nullable<T>` was valid. In C# an unconstrained `T?` is not `Nullable<T>`, so
  `Slot<int>` could not hold a null.
- **Decision.** OT-CAT-055 (`nullable-type-parameter`): `nullable` does not wrap a bare type parameter, anywhere in a template; the
  argument says it is nullable (`Slot<nullable<int32>>`). `nullable<Chain<T>>` stays. Closing a template can no longer make a
  `nullable<nullable<T>>` or `nullable<json>`, so the two refusal cases that closing produced
  (`nested-nullable.after-closing-a-generic`, `redundant-nullable.after-closing-a-generic`) are `...in-a-generic-argument` now,
  with the same codes and pointers and the fault written as an argument. The `Slot` of every base catalog has a `T` member.
- **If flipped.** A generator constrains the parameter or emits a second class per nullable use; the two cases return to their
  old form.

## P50. `closedUses`: roots a catalog names that no member names (work package C1)

Status: **assumed**.

- **State.** The Dart generator found that a catalog says how members name closed uses but not which further closed uses a
  library needs codecs for (`objects.catalog.json` had no member that closes `Page`, while the object vectors name
  `Page<int32>`, `Page<string>` and `Page<Flat5>`).
- **Decision.** An optional top-level `closedUses` (OT-CAT-004): type expressions, each a template with its arguments, ascending by
  UTF-8 bytes, unique, 1 to 1,024 entries, absent when none. Faults keep the codes of a type expression and add
  `invalid-closed-use`, `duplicate-closed-use`, `closed-use-order` and `redundant-closed-use`. The list is the minimal set (round 2 of
  the review): an entry that a member, a parent, a parameter, a request or a response names or that closing reaches, or that
  another entry names or reaches (the later of two that reach each other), is refused, so two producers of one API write one
  catalog. `rich` lists two, `objects.catalog.json` three (derived by `VectorGen` from the slots of `objects.json`, without
  what a member names or closing reaches, so the vectors do not change). A merge unions the lists and removes what the merged
  catalog now names; a minor version may add entries.
- **If flipped.** Redundant entries allowed: two producers write two catalogs of one set, and the drift guard compares the closure
  set, not the text; the code `redundant-closed-use` goes with its cases. Unordered or repeatable entries: two readers see two lists of one set and the drift guard needs a set compare.
  An empty array allowed: absence has two forms. No key: every generator takes its roots from a configuration of its own, which
  is the position the Dart generator found.

## P51. `obsolete` is a remark, not an attribute (work package C1)

Status: **assumed**.

- **State.** The catalog carries an `obsolete` message and generators had to decide what it becomes.
- **Decision.** C#: the XML documentation of the member or type, a `<remarks>` element that names the replacement, and no
  `[Obsolete]`; Dart: a line of the doc comment and no `@Deprecated`. Generated code is the first user of every member, so an
  attribute would make a client that treats warnings as errors fail whenever a server marks something obsolete, and `obsolete`
  changes no wire form. Written in `generator-requirements.md`.
- **If flipped.** The attribute and the annotation, with the generated code suppressing the warning where it touches the
  member; each generator test then asserts the suppression. The message is escaped like any other catalog text in C#
  (`generator-requirements.md`).

## P52. A negative `flags` value of a signed kind is `flags-mask`, of an unsigned kind `range` (work package V1)

Status: **assumed** (owner ruling of the owner thread, 2026-12-02).

- **State.** OT-WIRE-501 named only the mask. A negative value has no bits in the sense of the rule unless the text says how
  a negative integer is judged.
- **Decision.** The reader judges the integer as a value of the underlying kind first (OT-WIRE-007: format, shortest form,
  range), then the mask. On an unsigned kind a negative value is `range`. On a signed kind it is in range, has the sign bit
  set and the mask never has it (OT-CAT-030: declared values of at least 0), so it is `flags-mask`. Vectors: `Mask8`
  (`int8`, members 1, 2, 64) and the negative vectors of `Permission` and `Mask64`.
- **If flipped.** To `range` for every negative value: OT-WIRE-501 and the `flags-mask` text of `slots.json` change, and the
  four negative vectors of `Mask8` (`-1` and `-128`, both wires) change their reason.

## P53. A `flags` writer refuses a value outside the kind as `flags-mask` (work package V1)

Status: **assumed** (owner ruling, 2026-12-02).

- **State.** `slots.json` lists only `flags-mask` as a flags write refusal; a value outside the kind (256 into a `uint8`
  slot) had no reason.
- **Decision.** It carries bits outside the mask, so it is `flags-mask`. A typed value cannot hold an integer outside its
  kind, so `range` is not a refusal of a flags writer. Vectors: `flags.write-refuse.above-range-256` and
  `flags.write-refuse.int8-negative-one`.
- **If flipped.** A `range` write refusal is added to the `flags` row of `slots.json` and these two vectors change reason.

## P54. A combination of declared `flags` bits is valid whether or not a member has that value (work package V1)

Status: **assumed** (owner ruling, 2026-12-02).

- **State.** `catalog.md` 4.2 said a wire value is refused when it is "not a declared value (`undeclared-enum`)", which read
  literally also refused `read|execute` for a flags type.
- **Decision.** `undeclared-enum` is the refusal of an `enum` only. A `flags` value is refused only for a bit outside the
  mask (`flags-mask`), so a part of a multi-bit member, or the sum of two members that no member names, is valid. The
  sentence of `catalog.md` is tightened to say so. Vectors: the `Access` goldens.
- **If flipped.** A flags value must then be a declared value or a sum of whole members: OT-WIRE-501 gains a second refusal and
  the `Access` goldens `combined-member-low-bit-only` and `combined-member-high-bit-only` become refusals.

## P55. A leading `+` or a leading zero in a JSON integer is `syntax` (work package V1)

Status: **resolved** by the existing vectors (`uint8.refuse.text.leading-zero`) and `number-text.md` section 2; the rule text
was the one that disagreed.

- **State.** OT-WIRE-102 listed `+` and a leading zero under `non-canonical-text`; `number-text.md` and the vectors say
  `syntax` (the token is not a JSON number, RFC 8259).
- **Decision.** OT-WIRE-102 now says `syntax` for both. No vector changes.
- **If flipped.** The vectors `*.refuse.text.leading-zero` and `flags.refuse.leading-zero-json` change reason to
  `non-canonical-text`, and OT-WIRE-020 stops covering them.

## P56. The protocol token is required on WebTransport (work package P1)

Status: **resolved (owner decision relayed 2026-12-02, adopted default, reversible)**.

- **State.** `spec/session.md` 2.3 negotiates the protocol major and the session codec with `WT-Available-Protocols` and
  `WT-Protocol` (`Sec-WebSocket-Protocol` on the WebSocket). Chrome 158 and Firefox 161 send and expose them (captured,
  `chrome-wt-protocols-1.json`, `firefox-wt-protocols-1.json`); Safari 27.2 was not captured sending them, and no passing
  Safari CONNECT is captured at all (`draft-matrix.md` 8).
- **Options.** (a) Required: a CONNECT without a supported token is 400 (OT-SES-010). (b) Optional, with MessagePack as the
  default codec (a default is a configuration point, D10). (c) The codec in a request header (browsers cannot set one).
- **Recommendation and default.** (a). A Safari that cannot offer a token reaches the service through the WebSocket
  fallback (D1), whose `Sec-WebSocket-Protocol` every browser supports.
- **If flipped.** To (b): OT-SES-010 and 011 gain a default, the scenario `session.json::connect-without-protocol` becomes
  a success, and every client must still send the token on the WebSocket.

## P57. Credentials travel in-band only (work package P1)

Status: **resolved (owner decision relayed 2026-12-02, adopted default, reversible)**.

- **State.** Browsers cannot set headers on a WebTransport CONNECT or a WebSocket upgrade, and WebTransport omits cookies,
  so the source implementation authenticates browsers with an in-band first call and native clients with an
  `Authorization` header on the CONNECT (two carriers). `spec/session.md` keeps one: `AUTHENTICATE` on the control stream
  for every client (OT-SES-013, 220), and refuses the header, a query and a cookie.
- **Options.** (a) In-band only. (b) In-band for browsers and the CONNECT header for native clients (refuse a session
  that uses both). (c) The header only, with browsers on a ticket in the URL (refused: a credential in a URL).
- **Recommendation and default.** (a): one path that every client and every test exercises; a refused token costs one
  round trip more than a refused CONNECT, which the 10 s handshake deadline bounds.
- **If flipped.** To (b): OT-SES-013 allows `Authorization` on a CONNECT from a client without `Origin`, OT-SES-220 makes
  `AUTHENTICATE` absent for such a session, and the scenarios `session.json::authorization-header-refused` and
  `session.json::ready` gain a header variant.

## P58. Anonymous operations (work package P1; catalog change)

Status: **superseded** by **P135** / `DESIGN-LOCK.md` C32 (`lockVersion` 16, 2026-12-18). Originally resolved by owner decision relayed 2026-12-02 for the anonymous session and owner decision 2026-12-06, issue OpenTransport-archive#80,
option (a), for the catalog marker (`DESIGN-LOCK.md`, C14 and C16).

Confirmed 2026-12-26 (owner ruling, issue 126): P135 stays in force for every shape, `file-download` and `file-upload`
included; `security.anonymous` does not come back.

- **State.** `catalog.md` 8.2 read absent roles as "authenticated, no role gate", so format 1.0 could not mark an
  operation anonymous. The adopter has anonymous endpoints today (sign-up, verification, an unauthenticated mount), and
  a server could host a pre-sign-in hub only at the session layer, with no operation to call.
- **Decision.** Protocol 1 has anonymous sessions: `AUTHENTICATE` with a null token (OT-SES-226), the session can open only
  operations the catalog marks anonymous (OT-SES-316, 401 otherwise), lives for the credential cap and cannot be
  refreshed; REST serves such an operation without `Authorization` (OT-SES-830).
- **The marker (owner decision 2026-12-06, option (a)).** An optional `security: { "anonymous": true }` on an
  **operation** (`catalog.md` 8.2, schema `operationSecurity`). One strict form: the key is `true` or absent; `false`,
  another type, an empty `security` and a `roles` key on an operation are `schema` refusals. Nothing else changes in
  format `1.0` (nothing is released; `clientDefault` was added the same way).
  - *Operation only, no inheritance.* The 2026-12-02 draft of this point also put the marker on a service and a hub,
    nearest wins, as roles do. It is narrower now, on purpose: a hub-level default would make every operation added to
    that hub later public without anyone writing it, and it needs a second form (`false`) to override. Catalogs are
    written by generators, so a marker on each operation costs nothing, and nobody resolves an inheritance to learn who
    may call an operation. A hub-level shorthand can be added later as a new optional key without breaking this one.
  - *Roles (OT-CAT-121).* An anonymous caller has no principal and so holds no role, so an operation that is both is
    refused, `anonymous-with-roles`: the effective `security.roles` (the hub's own, else the service's) of an anonymous
    operation must be absent or empty. The alternative, letting the marker win over the roles silently, hides a
    mistake in the one place where a mistake exposes an operation. A gate is lifted with an empty `roles` on the hub
    that holds the anonymous operations, which `catalog.md` 8.2 already allows under a gated service; a service's own
    operations have the service's roles.
  - *Shapes (OT-CAT-120).* A `push` is refused, `anonymous-on-push`: the server calls it and its channel, the client
    channel of the hub, is no operation and is never anonymous. An operation of a record hub is refused,
    `anonymous-on-record`: its reads and writes are judged against the principal (OT-SES-700 to 702). Unary, client
    stream, server stream and duplex operations outside a record hub may be anonymous.
  - *An unmarked operation* is unchanged: an anonymous session gets `PROBLEM` 401 `unauthenticated` (OT-SES-316), a REST
    request with no token gets 401 (OT-SES-830). An authenticated session may call an anonymous operation.
  - *REST.* Only a request with no `Authorization` header is anonymous; any header that is present is judged and
    anything but one `Bearer <token>` is 401 (OT-SES-830), so a server never ignores a credential it was given and two
    servers cannot disagree on a malformed header (`rest.json::rest-anonymous-operation-malformed-authorization`). An
    anonymous operation is reachable by anyone, so section 14 requires a limit keyed by something other than a
    principal (the 429 row of `session.md` names the key). The OpenAPI document of an anonymous
    operation carries `security: []` (`session.md` 10.7).
  - *Validators and generators.* `CatalogCheck` and `OpenTransport.Validation` report `anonymous-on-push`,
    `anonymous-on-record` and `anonymous-with-roles`; a generator writes the marker only from an explicit mark of the
    contract. OT-CAT-100 counts `security` in the signature of an operation, so a minor version cannot make an operation
    anonymous or take the mark away.
  - *Evidence.* `conformance/catalog/anonymous.catalog.json`, the `anonymous-*` cases of `refusals.json`, the scenarios
    `session.json::anonymous-operation`, `anonymous-operation-on-authenticated-session` and `anonymous-session`, and
    `rest.json::rest-anonymous-operation` and `rest-anonymous-operation-refused-token`.
- **If flipped.** To no anonymous sessions: `Authenticate.token` is not nullable again, OT-SES-226 and 316 go, the marker,
  OT-CAT-120 and 121 and the three codes go with them, and the scenario `session.json::anonymous-session` becomes a
  refusal. To a hub-level marker: a new optional `security.anonymous` on a hub with a rule for the operations that
  override it; the operation marker stays.

## P59. Credentials are refreshed in place; revocation closes the session (work package P1)

Status: **resolved** (owner requirement relayed 2026-12-02: a session is never torn down at token expiry, its state stays
hot, modelled on the authentication refresh of SignalR in .NET 11).

- **State.** The source implementation ends a session at the token's expiry (capped at one hour) and has no refresh, so a
  client with 300 s tokens loses every live stream every five minutes. The extraction plan (section 3.10) also asks for a
  revocation signal.
- **Decision.** `REFRESH` and `REFRESHED` on the control stream (`spec/session.md` 4.5, OT-SES-250 to 258): same subject,
  a later expiry, a rate limit, an atomic swap of principal and expiry, the role gate re-run on open streams, relative
  lifetimes (`expiresIn`), a close at expiry plus a grace without one, and a close (`auth-expired`) on revocation. The
  design note (`session-protocol.md` S5a) holds the evidence and the alternatives. Points P69 to P72 are the parts the
  owner may still turn.
- **If flipped.** Back to no refresh: section 4.5 goes and the session ends at its credential's expiry.

## P60. A `push` operation carries a `request` and a `method` that nothing uses (work package P1; catalog change)

Status: **adopted**, option (a), with P121 (design lock C24); the text below is the state before the change.

- **State.** OT-CAT-060 required a `request` of every streaming shape, `push` included, and the schema a `method` of every
  operation (the `rich` fixture's `Notify` has `request: Empty`, `method: GET`). On the wire a `push` is one `PUSH` frame
  with a value of its `response` type on the hub's client channel (OT-SES-611); the client sends nothing per call. The
  adopter's ADR 0059 does not build client replies ("the client answers by invoking a hub operation").
- **Options.** (a) The catalog refuses a `request` on a `push` (`request-not-allowed`) and fixes its `method` (or drops it for
  `push`). (b) The catalog keeps both and the protocol ignores them (a catalog field with no meaning, refused elsewhere as a
  configuration point). (c) The `request` becomes a client reply to each call (result-returning client calls, a new frame).
- **Recommendation and default.** (a), in the next catalog format change; until then the protocol does not carry the
  `request` (OT-SES-611), which is (b) for format 1.0.
- **If flipped.** To (c): a reply frame, a correlation per `PUSH`, and a deadline for the reply.

## P61. Creating a record: `RecordOpen` (work package P1; follows P38; catalog change)

Status: **resolved** (owner decision relayed 2026-12-02: records are upserted, a null id is new; adopted, reversible);
**catalog change needed**.

- **State.** OT-CAT-080 gives a record hub's `Open` exactly one path parameter, `id` of type `uuid`, non-nullable, so
  "a null id creates" could not be said.
- **Decision.** The parameters object of a record hub's `Open` is the protocol object `RecordOpen { id: nullable<uuid> }`
  (`spec/session.md` section 9, OT-SES-700, 706): null creates a record whose id the server assigns and sends first; a set
  id opens it, and an unknown or invisible id is 404 `record-not-found`. The server never creates under a client's id.
- **Catalog change (a follow-up catalog package).** OT-CAT-080: a record hub's `Open` MUST declare no path parameter (its
  `pattern` has no braces and `parameters` is empty) instead of exactly one `id`; the code `invalid-record-operation`
  covers a parameter; `rich.catalog.json` (`open/{id}` of `surveys`), `refusals.json` (`invalid-record-operation.*`) and
  `conformance/scenarios/session.catalog.json` follow. Until it lands, catalogs keep the format 1.0 shape (`open/{id}`),
  the key of `Open` keeps its placeholder, and `RecordOpen.id` (nullable) stands in the place of the path parameter
  (`spec/session.md` section 9); the scenarios use `v1/boards/open/{id}` with a `RecordOpen`, so nothing in them changes
  but the key when the catalog does.
- **If flipped.** To an `id` path parameter (the first default): creation is a separate operation of the hub, 404 on an
  unknown id, and `RecordOpen` goes.

## P62. No record version: last writer wins (work package P1)

Status: **resolved** (owner decision relayed 2026-12-02, adopted default, reversible).

- **State.** The extraction plan proposed a server-assigned version and 409 on a stale update; the source implementation
  has none on the wire.
- **Decision.** Last writer wins; a domain refusal is a `PROBLEM` 409 or a case of the response union (OT-SES-702, 703).
  A hub that counts takes intent cases (`increment`) in its request union, because absolute patches lose concurrent
  increments.
- **If flipped.** To a version: OT-CAT-080 requires an `int64` `version` member, OT-SES-702 refuses a stale patch (409),
  and `record-hub.json::stale-patch-conflict` becomes a version conflict.

## P63. A patch whose nullable member means "unchanged" cannot clear a nullable member (work package P1)

Status: **assumed**; information for the catalog owners.

- **State.** The `rich` fixture's `SurveyPatch` has `nullable<string> title`: a null reads as "not changed", so a record
  member that is itself nullable cannot be set to null through it. What a patch means is the hub's contract; the protocol
  only carries the value (OT-SES-702).
- **Options.** (a) The hub's contract, not the protocol's. (b) A patch type per member with an explicit "set" flag, or a
  union per member (`set`, `clear`).
- **Recommendation and default.** (a).
- **If flipped.** To (b): a catalog convention for patch types and a rule in `catalog.md` 8.3.

## P64. A REST stream body is a frame sequence (work package P1)

Status: **assumed**.

- **State.** The source implementation streams REST as concatenated MessagePack items or NDJSON, which cannot carry an error
  or an end after the status line, so a cut stream reads as complete. `spec/session.md` 10.3 uses the frames of the session
  (`MESSAGE`, `END`, `PROBLEM`) under `application/vnd.opentransport.msgpack-frames` and
  `application/vnd.opentransport.json-frames`.
- **Options.** (a) Frames. (b) NDJSON and concatenated MessagePack, with an error object as a possible last line (a second
  shape of each item). (c) Server-sent events.
- **Recommendation and default.** (a). The media type names are not registered; a registration (IANA vendor tree) is the
  owner's choice.
- **If flipped.** To (b) or (c): OT-SES-812 and 820, the REST scenarios, and what the OpenAPI emitter writes.

## P65. Datagrams are not in protocol 1 (work package P1)

Status: **assumed** (follows P39).

- **State.** The source implementation fails every datagram endpoint closed; P39 keeps `datagram` out of the catalog; design
  lock D14 lets the hello carry only the catalog version, so a datagram capability cannot be negotiated there.
- **Options.** (a) No datagram in protocol 1; a peer that sends one closes the session (OT-SES-020). (b) A later protocol
  token adds datagrams for operations the catalog marks.
- **Recommendation and default.** (a) now, (b) when an operation needs it (a lock change, a catalog shape, a token).
- **If flipped.** A new protocol major, a catalog shape and a datagram framing.

## P66. Problem type URIs (work package P1)

Status: **assumed**.

- **State.** RFC 9457 names a problem type by an absolute URI. `spec/session.md` 6.2 uses
  `https://opentransport.dev/problems/<code>` for the protocol's own problems (the host already names the repository's
  schemas) and the code as `title`.
- **Options.** (a) That base. (b) A `tag:` URI, which needs no host. (c) `about:blank` and the code in `title` only.
- **Recommendation and default.** (a), with a page per code published when the site exists.
- **If flipped.** The `type` of every protocol problem in the scenarios and the vectors.

## P67. The client channel takes no open request (work package P1)

Status: **assumed**.

- **State.** The adopter's ADR 0059 maps the client channel with an open request `TOpen`; the catalog has no place for it
  (the channel is protocol, OT-CAT-061, P36), so `spec/session.md` opens it with no parameters and no message (OT-SES-610).
- **Options.** (a) No open request. (b) A hub key naming the open request type, sent as one `MESSAGE` after `OPEN`.
- **Recommendation and default.** (a).
- **If flipped.** To (b): a hub key in the catalog, OT-SES-610 sends one `MESSAGE`, and its type is checked like a request.

## P68. The numbers of the limits (work package P1)

Status: **resolved for the message limit (owner decision relayed 2026-12-02: fixed at 4 MiB in protocol 1, servers may only lower it); the other numbers assumed**.

- **State.** `spec/session.md` section 12 takes its defaults from the source implementation (4 MiB per message, 16 MiB
  ceiling, 100 streams (98 operation streams since round 2, OT-SES-951), 16 MiB buffered per session, 10 s handshake, 10 s first frame, 30 s frame read, one hour of
  lifetime, 1,024 queued client calls) and adds 16 KiB for control and `OPEN` frames and 64 KiB for a `PROBLEM`. The QUIC
  layer budgets 8 MiB per connection (its Q2-Q8).
- **Recommendation and default.** These numbers. A server may be stricter, never looser.
- **If flipped.** Only the table and the limit scenarios.

## P69. A refresh with another subject closes the session (work package P1)

Status: **resolved (owner decision relayed 2026-12-02, adopted default, reversible)**.

- **State.** SignalR refuses a refresh whose user differs (403) and keeps the connection with its current identity.
- **Options.** (a) Refuse with 403 `subject-changed` and close the session (`subject-changed`, OT-SES-254). (b) Refuse
  with 403 and keep the session (SignalR).
- **Recommendation and default.** (a): another subject on an open session is a security event.
- **If flipped.** To (b): OT-SES-254 drops the close and the close code 9; the scenario
  `refresh.json::refresh-other-subject-closes` keeps the session open.

## P70. Refresh rate limits (work package P1)

Status: **resolved (owner decision relayed 2026-12-02, adopted default, reversible; the client backoff of round 2 keeps a conforming client under the limit)**.

- **State.** SignalR names no rate limit. `spec/session.md` refuses a refresh sooner than five seconds after the last
  accepted one (429) and closes a session that sends more than ten in sixty seconds (`overloaded`).
- **Recommendation and default.** These numbers; a server may be stricter.
- **If flipped.** The limits table and `refresh.json::refresh-flood`.

## P71. No option to keep a session past its credential's expiry (work package P1)

Status: **resolved (owner decision relayed 2026-12-02, adopted default, reversible)**.

- **State.** SignalR keeps a connection open past its token's expiry unless `CloseOnAuthenticationExpiration` is set.
  `spec/session.md` always closes at expiry plus a small grace (five seconds by default, at most 30 s, OT-SES-225).
- **Options.** (a) Always close. (b) A server option to keep the session open past expiry.
- **Recommendation and default.** (a): a session that outlives its credential is the gap the refresh closes, and an option
  makes two behaviours a client cannot tell apart.
- **If flipped.** To (b): OT-SES-225 becomes a server choice and `refresh.json::expiry-without-refresh` is skipped under
  it.

## P72. Every server implements refresh (work package P1)

Status: **resolved (owner decision relayed 2026-12-02, adopted default, reversible)**.

- **State.** SignalR's refresh is off unless the server enables it and needs protocol version 1 or later. Protocol 1 of
  OpenTransport is new, so no older peer exists.
- **Options.** (a) Mandatory for every server, no switch (OT-SES-257). (b) Optional, announced in `AUTHENTICATED`.
- **Recommendation and default.** (a). A client may still never refresh and gets the close at expiry.
- **If flipped.** To (b): `Authenticated` gains a member (`refresh: boolean`), and a client must handle a server without
  refresh by reconnecting before expiry.

## P73. The hook after an accepted refresh has no wire behaviour (work package P1)

Status: **resolved (spec follow-up, owner-thread default 2026-12-02, reversible)**.

- **State.** SignalR runs `OnAuthenticationRefreshedAsync` on the hub after each refresh. `spec/session.md` names the
  equivalent (`onCredentialRefreshed`) in the informative surface of section 4.5. The hook is server API, not a frame.
  A server that offers it runs it after `REFRESHED` is written and before the re-judge, so only the credential replacement has been
  committed when it runs. A throw is observable: the replacement stands, the re-judge still runs, and the server then
  cannot go on (OT-SES-240).
- **Options.** (a) The hook is not required, and a throw has a specified outcome (OT-SES-260). (b) A rule that every
  server offers the hook, tested by the harness. (c) A throw leaves the session open after the re-judge.
- **Recommendation and default.** (a). The session's observable behaviour does not depend on the callback. When a server
  invokes it after `REFRESHED` and it throws, the credential replacement stands, the re-judge of OT-SES-253 still runs,
  and the session closes `internal-error` with the code name only. No exception text is on the wire. The SignalR parity
  table does not contradict this: it says the hook is not required wire behaviour, and it is silent on a throw.
- **If flipped.** To (b): a harness step that the hook ran. To (c): OT-SES-260 loses the close, and
  `refresh.json::refresh-hook-throw-closes` expects the session to stay up after the `PROBLEM`.

## P74. Close codes a browser does not show (work package P1, round 2)

Status: **assumed**; **needs evidence** (a browser capture, Q2-2b row of the WebTransport layer's browser runbook).

- **State.** Firefox was captured closing with `H3_NO_ERROR` and no session-close capsule. Whether it surfaces a server's
  close code to the page is not captured (unverified). Clients depend on the code to choose between reconnecting with a
  new token (`auth-expired`), stopping (`subject-changed`, `version-mismatch`) and reconnecting now (`going-away`).
- **Decision.** A session that ends with no code is reported as `going-away` (OT-SES-242).
- **If flipped.** If a browser drops codes, the server also writes the code in a last control frame before the close (a
  new frame type, so protocol 2), or the client treats a missing code as `auth-expired` when its credential is near expiry.

## P75. Points the round-2 review raised that wait for a later package (work package P1)

Status: **assumed**: each is open with the default stated; none changes a byte of protocol 1.

- **The fallback trigger (D1).** How long a client waits for WebTransport before the WebSocket, and which outcomes trigger
  it. Default: fall back after 3 s or on a transport failure (UDP blocked, QUIC timeout), never on an HTTP refusal (400,
  401, 403, 404), and remember the choice per origin for the page's life. If flipped: a client rule in section 2.
- **A pre-authentication budget.** Before `AUTHENTICATED` a peer may use the session's 16 MiB. Default: a server buffers only
  control frames (16 KiB) before readiness and gives operation streams no credit. If flipped: a row in section 12.
- **`HELLO` with merged catalogs.** A merged catalog's `info.version` and a service's own can differ in major. Default: a
  server answers the version of the merged catalog it was generated from. If flipped: a per-service version (OT-CAT-090).
- **A mount below a base path.** Default: a session's mount is at the origin root. If flipped: OT-SES-001 allows a base path.
- **A strict `Content-Type`.** `application/json; charset=utf-8` (which the Dart `http` package adds to string bodies) is
  refused (OT-SES-810, D16); S5b sets the header itself.

## P76. The re-judge deadline (work package P1)

Status: **adopted default (spec follow-up, 2026-12-02, reversible)**.

- **State.** OT-SES-253 required a `PROBLEM` and named no duration. Section 14 requires every server wait to have a
  deadline, and OT-SES-251 judges one `REFRESH` at a time, so a demote that waits on a handler or on a peer that never
  reads holds the control loop and session teardown. A deadline at or below zero makes the `PROBLEM` unreachable. A
  deadline a timer cannot arm faults the session run. The parity table has no SignalR counterpart: SignalR does not
  re-judge a live stream.
- **Recommendation and default.** The server option `rejudgeDeadline` MUST be five seconds when unset. An implementation
  MAY configure it. A configured value MUST be greater than zero and at most 30 seconds. Thirty seconds is the ceiling
  already used for the grace and for a started frame (OT-SES-225, OT-SES-510), so one demote cannot outlast the other
  bounded waits of the session, and it sits far below a runtime timer's own ceiling, so every implementation can arm
  it. The whole re-judge (cancel, the handler returning, the terminal `PROBLEM` write) shares that one deadline. A
  stream has one writer, the handler until it returns, so the `PROBLEM` is written only after that return and is not
  interleaved with the handler's writes. If the handler returns inside the deadline, exactly one `PROBLEM` 403
  follows. If the deadline passes first, the stream is reset `internal-error` and abandoned, and no `PROBLEM` follows
  (OT-SES-259, OT-SES-501).
- **If flipped.** A different default or ceiling: OT-SES-259, the limits table, and
  `refresh.json::refresh-demote-deadline-expires` (the scenario advances the default of five seconds).

## P77. Keep-alive bounds and a silent peer (work package P1)

Status: **adopted (owner ruling, 2026-12-02, reversible)**; the 10 s maximum of `keepAliveInterval` is superseded by
**P143** (owner decision, 2026-12-31): the maximum is one third of `idleTimeout`. `webSocketPingInterval` and the fixed 30 s of
silence on the WebSocket are superseded by **P146** (owner decision, 2026-12-31): `keepAliveInterval` and `idleTimeout` hold there too.

- **State.** OT-SES-021 required ack-eliciting traffic at least every 10 s and an idle timeout of at least 30 s, and did
  not say what a peer that stops acknowledging means, when a mis-set option is refused, or whether keep-alive counts as
  session activity. OT-SES-940 required a WebSocket ping at least every 15 s and a close after 30 s of silence, and named
  no close code. Nothing bounded a ping storm.
- **Decision.** Liveness on WebTransport is the QUIC layer's (OT-SES-021). The server sends a QUIC PING at least every
  `keepAliveInterval` (default 10 s, maximum 10 s, minimum 1 s). `idleTimeout` defaults to 30 s, the floor is 30 s and the
  ceiling is one hour, the maximum credential lifetime of section 12. A value outside those bounds is refused before
  serving: construction fails with an error, not a close code. A client that controls its QUIC stack uses the same
  idle-timeout bounds. If the peer stops acknowledging, the QUIC idle timeout closes the connection with no session close
  code, and each side reports `going-away` (OT-SES-242). There is no new close code and no session-level liveness frame.
  On the WebSocket, `webSocketPingInterval` keeps its rule (default 15 s, at most 15 s) and gains the same 1 s minimum,
  refused the same way (OT-SES-940). The side that has received nothing for 30 s closes the transport. That close frame
  carries no status code: OT-SES-940 names no section 4.7 code, OT-SES-941 applies to a session close that has one, and
  OT-SES-242 already reports an end with no code as `going-away`. The local RFC 6455 indication 1005 is not a code on the
  wire and is not `protocol-violation`. Keep-alive traffic is below the session layer. A QUIC PING has no payload and is
  the QUIC implementation's to protect against floods. A WebSocket ping is an RFC 6455 control frame subject to the
  section 11.5 payload limit (125 bytes, RFC 6455) and carries none. No new session limit counts pings. Keep-alive
  traffic is not a `REFRESH` and is not activity for any session deadline other than the QUIC idle timeout; that sentence
  was not in OT-SES-250 to OT-SES-256, so it is stated on the keep-alive rules that cite them.
- **If flipped.** A silence close that sends `going-away` (WebSocket 4005, or a new code) changes OT-SES-940, OT-SES-242
  and the limits table. A floor below 30 s, a keep-alive maximum above 10 s, or an idle ceiling other than one hour
  changes OT-SES-021 and the same table. A ping-storm rate limit is a new row of section 12. The scenarios
  `session.json::idle-timeout-below-floor-refused` and `session.json::keep-alive-interval-above-maximum-refused` expect
  the construction refusal.

## P78. Client constructor defaults for an appended member (catalog)

Status: **adopted (owner ruling, 2026-12-02, reversible inside the ruling)**. Round 2 the same day: a string default is OT-CAT-011 text, and flags and union-case members are ineligible in v1.

- **State.** A generated client constructor treated every member as required, including a member appended to a request type whose C# declaration already had a constant initializer. The wire was not the question: OT-WIRE-551 and OT-WIRE-552 stay (every member is written, a reader refuses a missing member). The catalog had no way to say which members are appended, and it has no release notion, so a new member cannot be inferred.
- **Decision.** The contract author marks the member. The catalog key is `clientDefault` (OT-CAT-110, OT-CAT-111). The value is the constant in the member's own slot JSON form, stored bare. JSON null on a non-nullable member is a marker with no constant (`client-default-missing`); a wrapper object would not be the slot's own form. Eligible values in v1 are boolean, the ten integer kinds, a plain enum as its underlying integer, and string, plus null of a nullable one of those. A flags member is ineligible (`client-default-ineligible`): a flags combination has no public constant a generated DTO can name. A member a union declares, and a member a union case declares, are ineligible for the same code: callers construct the case, and that constructor takes a union member as `required super.`, so a default stops there. A plain enum integer that is in range but not declared is `client-default-undeclared`; the generator emits the declared member as an identifier (Dart `Type.caseName`, C# the initializer), not the integer. A string value is free text under OT-CAT-011 with the one-line cap of 256 UTF-16 code units and with every control character refused, and a generator emits it only as an escaped string literal. The type name, the enum member name and the wire member name are identifiers (OT-CAT-010) and are emitted as identifiers. The key is optional on format 1.0, the same way `closedUses` was. An old reader refuses the unknown key as `schema`; language repositories pin a tag. Reachability is by declared type name. A template is that name once any closed use of it is reached. A type in the read set is `client-default-on-read` only. A parent walk of a union reaches the union and its members and does not reach sibling cases; a value walk of a union reaches every case. `closedUses` has no direction, so every entry is a read root and nothing is inferred. The catalog does not gain a field for that. The smallest later addition, if a request-only closed use is needed, is a direction on each closed-use entry. Push request and parameters are read roots (OT-SES-611: the client sends nothing). The catalog has no event list (P38); an event the client reads is a response, a push payload, or a type those reach. The C# client keeps the member `required` and init-only and keeps the initializer; the marker changes the Dart generator and the catalog. The .NET marker, when the catalog writer lands, is `ClientDefaultAttribute` in the namespace `OpenTransport.Serialization`, package `OpenTransport.Serialization`, with no arguments; the constant is the member initializer. If the reachability walk hits its bound and any `clientDefault` exists, every such member is `client-default-on-read` and the existing code `generic-instantiation-limit` is reported once at `/types`.
- **If flipped.** A direction on `closedUses` is a new key and a change to OT-CAT-111. Allowing a flags default, a default on a union or a union case, a collection, or a decimal changes OT-CAT-110 and the `client-default-*` refusals. A string default outside OT-CAT-011 changes that rule and the `invalid-text.client-default-*` cases. Making the C# client omit `required` changes `docs/design/generator-requirements.md` and D21. A wire default, or a reader that fills a missing member, reverses OT-WIRE-551 and OT-WIRE-552 and is outside this ruling.

## P79. The refresh validation deadline (work package P1)

Status: **adopted (owner ruling, 2026-12-04, reversible)**; the option is now `credentialValidationDeadline`, one for every
validation (**P146**, owner decision, 2026-12-31).

- **State.** OT-SES-252 steps 2 and 5 named no duration, and section 12 had no row. A `Validate` that ignores
  cancellation, and a blocking refresh policy hook, hold that session's control loop. One refresh is in flight
  (OT-SES-251), so this is one wait per session. The expiry callback can still close `auth-expired` on its own timer.
  A late result must not replace the principal: a 500 `PROBLEM` that left the session open would let the control loop
  read the next frame while the late task was still running, and a late success could store a principal after a newer
  `REFRESH` had been judged.
- **Recommendation and default.** The server option `refreshValidationDeadline` MUST be 10 seconds when unset, the
  handshake budget of OT-SES-222, because step 2 validates a refresh token as `AUTHENTICATE` does. An implementation
  MAY configure it. A configured value MUST be greater than zero and at most 30 seconds, the same ceiling as
  `rejudgeDeadline` (OT-SES-259), so one refresh cannot outlast the other bounded waits of the session. A server MUST
  refuse any other value before it serves a session. One deadline covers the credential validation of step 2 and the
  refresh policy hook of step 5 of one `REFRESH`, starting when step 2 starts. The cheap checks are not part of this
  wait. If the step returns inside the deadline, a judged refusal is that step's `PROBLEM` and the session stays open
  (OT-SES-255). If the deadline passes first, or the validator or the hook throws, the server discards the result,
  including a late completion, MUST NOT replace the principal, writes no control `PROBLEM`, and closes the session
  `internal-error` with the code name only (OT-SES-240). This is not `handshake-timeout` (a `REFRESH` has arrived) and
  not the re-judge of OT-SES-259 (that bounds work after acceptance). The rule applies on every session transport
  (OT-SES-261).
- **If flipped.** A different default or ceiling: OT-SES-261, the limits table, and
  `refresh.json::refresh-validation-deadline-expires` (the scenario advances the default of 10 seconds). A 500
  `PROBLEM` that leaves the session open: the control loop continues, and a late success could store after a newer
  `REFRESH`.

## P80. A fault in the validation of `AUTHENTICATE` (work package P1)

Status: **adopted (owner decision, 2026-12-06, reversible)**; the length and the start of the deadline are superseded by
**P146** (owner decision, 2026-12-31): `credentialValidationDeadline`, counted from the call of the validator.

- **State.** OT-SES-221 covered a refused token only. OT-SES-222 closes `handshake-timeout` when `HELLO` or `AUTHENTICATE`
  has not arrived. OT-SES-261 bounds the validation of a `REFRESH`. Nothing said which close a validator of
  `AUTHENTICATE` gets when it does not return or throws, so a server could close `handshake-timeout`, `internal-error` or
  `protocol-violation` for the same fault, and a client could not tell a refused credential from a server fault. The
  reference server already shares the handshake budget between the frames and the validation, closes `internal-error`
  when a validator expires or faults, and bounds a validator that blocks its caller as well.
- **Proposed default.** The credential validation of `AUTHENTICATE` is bounded by the handshake budget of OT-SES-222:
  10 s after the session was established, not 10 s after the frame, and with no option. A validator that blocks its
  caller or ignores cancellation does not hold the handshake past it. If the validation returns inside the deadline, a
  valid token is `AUTHENTICATED` and a refused token is OT-SES-221 (the `PROBLEM` and `unauthenticated`); a result at the
  instant the deadline passes may be judged either way. If the deadline passes first, or the validation ends without a
  result for a reason other than the session closing, the server discards the result (including a late one), never sets
  the principal or the expiry, sends no `AUTHENTICATED` and no `PROBLEM`, and closes `internal-error` with the code
  name only (OT-SES-240). This is not `handshake-timeout`, because the frame arrived (OT-SES-227). The code table row 8
  and the limits table carry it.
- **Not decided here.** A cap on handshakes pending across sessions. Section 14 leaves the caps on pending sessions and
  streams to the WebTransport layer, and this point does not add one.
- **If flipped.** `handshake-timeout` for the expiry: OT-SES-227, the code table row 6, the limits table and the scenario
  `session.json::handshake-validation-deadline-expires` change, and a client can no longer tell a silent peer from a
  slow validator. A `PROBLEM` 500 before the close: OT-SES-227 and the two fault scenarios gain that frame, and the
  rule of OT-SES-402 is the only barrier to leaking the exception. A deadline counted from the frame:
  `session.json::handshake-validation-deadline-counts-from-the-validator` is that case (P146), and a client that sends `AUTHENTICATE`
  late holds the session open for 10 s more.

## P81. A C# `System.Decimal` in a `decimal128` slot (slot table)

Status: **resolved** (owner selection 2026-12-05, confirmed by the owner decision of 2026-12-06). Supersedes the withdrawn
draft P81 referenced on OpenTransport-archive#33.

- **Owner selection** (2026-12-05, "Decimal wire"): "The lock wins: Decimal128 (Recommended): One money kind
  everywhere: the spec's decimal128, a real JSON number, ext 0x10 stays retired. C# decimal is converted to/from
  Decimal128 at the edge (OpenEndpoints maps decimal to decimal128)..." The option text continues "no spec amendment"
  for a new kind.
- **State.** OT-WIRE-700 holds each kind in the type `spec/slots.json` names, and the C# column of `decimal128` named
  only `System.Numerics.Decimal128`. `vectors/decimal-arith.json` already held the `fixed96` converts (the shape of
  `System.Decimal`) under OT-WIRE-700.
- **Change.** A note in the C# column of the `decimal128` row of `spec/slots.json`, the same mechanism as the `list`
  and `map` rows: `System.Decimal` also maps here under the `fixed96` convert. The write keeps the datum, scale
  included (`1.50` stays `1.50`). The read refuses (`range`) a datum outside a 96-bit coefficient and a scale of 0 to
  28, as the `write-refuse` `fixed96` convert cases pin. No new kind, no wire change, no rule text, no lockVersion of
  its own (lockVersion 13 covers it with the other accepted changes: `DESIGN-LOCK.md`, C16); the other languages keep
  their columns. Three `convert` goldens are new: `to-fixed96-min-value`, `from-fixed96-min-value` and
  `from-fixed96-cohort-kept`. Applied on the instruction of the product owner's orchestrator as the mechanical
  consequence of that selection, and confirmed by the owner decision of 2026-12-06.
- **If flipped.** The note goes, and a C# contract holds `System.Numerics.Decimal128` only. The vectors stay.

## P82. A `uri` kind (slot table, catalog)

Status: **adopted (owner decision, 2026-12-07, reversible inside the ruling)**; design lock C18, `lockVersion` 14.
The narrowing of item 2 is an Orchestrator decision of 2026-12-07 on this point (below); owner-acknowledged 2026-12-08.

- **Owner decision** (2026-12-07): "Owner decision (2026-12-07): item 13, a uri kind". The language type `System.Uri`
  (and the equivalent of other languages) maps to a string-on-the-wire `uri` kind with a read-side rule.
- **State.** A `Uri`-typed member of a hub DTO was refused by the C# serialization core (`OTS0001 contract-missing:
  'Uri'`) because the scalar table had no `System.Uri` and the specification had no such kind. The OpenAPI projection of
  a C# `Uri` was `string` with `format: uri` for REST only.
- **Decisions inside the ruling.**
  1. *Wire form.* No new slot and no ext code: a `uri` is a `str` on MessagePack and a JSON string, the form of `string`
     (OT-WIRE-401), as `date` is a text kind. The kind differs from `string` by its read-side rule only. The ext codes
     `0x19` to `0x1f` stay reserved.
  2. *Grammar: an absolute URI with an authority, narrowed to what the platform types hold.* The first draft took the
     `URI` production of RFC 3986 whole. A differential run showed that `System.Uri` (and `java.net.URI` for some) cannot
     be built from texts of that grammar, and a reader that depends on what the platform type can build has a second
     form (rule 3 of `CLAUDE.md`, D4). So, on the **Orchestrator decision of 2026-12-07 on item 8 of this point (owner-acknowledged
     2026-12-08)**, the grammar is narrowed instead of a reason code being added or a wrapper type being
     made the type of the kind (the owner decision names `System.Uri`, so the wrapper-type option is not taken):
     `scheme "://" host [":" port] path ["?" query] ["#" fragment]`; the host is a bracketed IPv6 address or a hostname
     (labels of 1 to 63 letters, digits and hyphens, at most 253 bytes); the port has one digit or more, value 0 to 65535;
     no user name; no IPvFuture; ASCII only. **A `uri` is an absolute URI with an authority.** A consumer that needs
     `mailto:`, `urn:`, `tel:`, `data:` or another URI without an authority uses `string`. A fragment stays allowed, as
     `System.Uri` and JSON Schema `format: uri` carry one. An internationalized text is refused and percent-encoded by the
     caller (RFC 3987 is not adopted: an IRI gives one character two spellings, against D4), and an internationalized
     host is written in its `xn--` form.
     *Exclusions, by shape where the cause is a shape, by name where a platform parses the scheme specially.* Shapes: a
     scheme of 2 to 64 characters (`System.Uri` reads a one-character scheme as a DOS drive, `a://b` has `Scheme` `file`
     and `IsFile`; it refuses a scheme of more than 1,024 characters, and nothing needs more than 64) and a port of at least
     one digit (`System.Uri` reads `ab://h:/` with no host). The limit of 64 is a choice of the grammar (the platforms
     hold longer schemes, and .NET fails above 1,024), as are the limits of the DNS (63 and 253 bytes). Names, in any case, one evidence line each (the run of
     2026-12-07, .NET SDK 11.0.100, OpenJDK 21.0.13.1, Dart 3.14.0; `number-text.md` section 9 has the lines): `data` (Dart
     refuses any authority), `file`, `net.pipe` and `vsmacros` (`System.Uri` refuses a port), `mailto` (no host, port 25),
     `news` and `uuid` (no host). The list is the result of that run, found by `tools/UriHoldCheck`; a platform bug found
     later is handled by a change of the specification that adds the shape or the name with its evidence line, never by
     a reader that refuses what its own platform cannot build; it is a change with its own record in the design lock,
     because readers of the new tag refuse what a writer of an older tag may have written. Until it is made, an
     implementation whose type cannot be built from an accepted text fails that text (it reports the defect, and does not
     refuse the text with another reason). The evidence is .NET SDK 11.0.100 with its registered parsers: a later .NET, or
     an application that registers a `UriParser` for a scheme, is outside it.
     *The pass test* (`vectors/README.md`, one test for the three platforms): the platform builds the text; the scheme
     is the grammar's (compared without regard to case); the host is the grammar's (compared without regard to case, an
     IPv6 address by value) except where a platform reads a numeric hostname (a last label that starts with a digit) as
     an address (.NET) or finds no host (Java: `getHost()` is null, and then the raw authority must be the text's), the port
     is the grammar's, and the query and the fragment are the text's (except the query of `ftp`, `gopher`, `telnet` and
     `nntp` in .NET, which holds it in the path). .NET (`OriginalString`) and Java (`toString`) return the argument by
     contract, which is not evidence; Dart's `Uri.toString` does not (`Uri.parse` normalizes), so for Dart the original
     text is the wrapper's (OT-WIRE-422).
     *Evidence* (not an assertion): `tools/UriHoldCheck` is in the repository: it generates texts of the grammar (every
     scheme name of the vendored IANA registry list, the .NET special schemes, scheme lengths 2 and 64, hosts of every
     class, ports up to thousands of leading zeros, paths, queries, fragments), runs the pass test on `System.Uri`,
     `java.net.URI` and Dart `Uri.parse`, and prints what each platform does with the excluded names and shapes. Its
     last result (1,000,000 texts per run): 0 texts not held by any of the three; the file is
     `tools/UriHoldCheck/RESULT.md`. The `uri.golden.*` vectors carry accepted texts and the `uri.refuse.*` vectors the
     refused ones of every exclusion.
  3. *No normalization.* The text is the value: a reader returns the text it read, a writer writes the text of the value.
     RFC 3986 section 6 equivalences (`HTTP://Example.com` and `http://example.com`, `%7e` and `~`, `%7E` and `%7e`, a
     path of `/` and none) are different values. `System.Uri` and the `Uri` of Dart normalize on construction (verified:
     `https://example.com` is `https://example.com/` in `ToString`), so a language type keeps the original text beside
     it and writes that (OT-WIRE-422; the C# column names `OriginalString`). The equality of the value is the equality of
     the text; the platform `Equals` of `System.Uri` and `java.net.URI` is not (the slot table says so).
  4. *Bound.* 8,192 bytes, a new bound (`string` has none beyond the body limit of OT-WIRE-602): a URI is passed to
     parsers, logs and redirects. RFC 9110 recommends support for at least 8,000 octets in a request line, and a request
     object of an authorization flow can run to several kilobytes. A longer text is `too-long`, judged before the grammar,
     on the declared length on MessagePack and at the closing quote on JSON; the description of the reason `too-long`
     names the `uri`. The bound counts bytes, and a text of 8,192 bytes is accepted.
  5. *Reasons.* No new reason: `non-canonical-text` for a text outside the grammar (the empty string, a relative
     reference, a text without an authority, a space, a control character, non-ASCII, a bad percent-encoding, a bad host
     or port), `too-long`, `invalid-utf8`, `wrong-type`, `non-shortest`, `under-read`. A JSON escape is
     `non-canonical-text` (OT-WIRE-028).
  6. *Where it may appear.* A member, a list item, a map value, a closed-generic argument, the inner kind of a
     `nullable`. Not a map key (OT-WIRE-514: only `string` and `uuid`), not a path parameter (OT-CAT-062: a `uri` holds
     `/`, `?`, `#` and `:`, and there is no query parameter, OT-SES-802), and no `clientDefault` (OT-CAT-110: only
     boolean, integers, a plain enum and string). The OpenAPI schema is `type: string`, `format: uri`, a `pattern` of the
     exact pattern (an ECMA-262 pattern with lookahead, tested against every `uri` vector by `check.mjs`, with a first
     lookahead that refuses a line feed so that an engine whose end anchor matches before a final line feed answers the
     same) and `maxLength: 8192`; a body on REST is the JSON form like any other.
  7. *Lock.* No bump of its own: `lockVersion` 14 is the single next publication bump (C17), and this change is its record C18.
  8. *Holdability: resolved by the narrowing of item 2, as an Orchestrator decision (owner-acknowledged 2026-12-08).* The
     first draft left it open (a platform type that cannot be built from a text the grammar accepts). It is closed by
     narrowing the grammar to texts every platform type holds, so that a refusal never depends on the language. If a
     platform type is found that cannot hold an accepted text, the grammar narrows further (a shape or a name) and the
     golden of that text becomes a refusal; the process is a change of the specification.
  9. *Consumer risk.* The check is syntax only. A scheme without an authority such as `javascript:void(0)` is refused,
     and so is a user name before the host and a percent-encoded host, but **`javascript:` with an authority is accepted**
     (`javascript://example.com/%0aalert(1)` is a golden, and a browser runs it). Still accepted: any other scheme,
     `ssh:` or `wss:` for example (a consumer allow-lists schemes), a host that other parsers read as an address or find no host in (`127.1`, `0x7f.1`,
     `4294967296`, `999.999.999.999`; `java.net.URI.getHost` is null for `a.1` and `127.1`), a second slash at the start of a
     path (`http://a//b`), a path that other parsers shorten (`/x/%2e%2e/admin` is `/admin` to a WHATWG parser, to Dart and to .NET),
     a query that .NET reads as part of the path for `ftp`, `gopher`, `telnet` and `nntp`, an octal host (`0177.1` to a
     WHATWG parser), and a percent-encoded NUL or line break in a path, a query or a fragment. OT-WIRE-420 says the consumer allow-lists the scheme and the host after
     its own parse, never by prefix. The vectors carry these as goldens so a runner cannot start refusing them (a second
     form).
- **Not decided here.** The language repositories: the serialization core scalar table, the catalog writer, the OpenAPI
  projection and the generated clients (issues on each repository).
- **If flipped.** One holder type per language for every text of the RFC 3986 grammar (the alternative to the narrowing:
  `System.Uri` itself would then not be the type of the member, which the owner decision names, or a reader would
  refuse what it cannot build, which is a second form): the exclusions of item 2 go and so do the pass test and its tool.
  The `absolute-URI` production (no fragment) changes number-text.md section 9 and the goldens with a
  fragment. A different bound changes OT-WIRE-421, the slot table and the over-the-limit vectors. Accepting
  non-ASCII (an IRI) changes the grammar and adds a second spelling of a character, against D4. Normalizing on read is
  a second form (OT-WIRE-001) and is not available inside D4. Going back to the whole RFC grammar (scheme-only forms,
  user names, IPvFuture) makes the first draft's holdability question return (a reason code, or a wrapper in C#, or
  `System.Uri` refusing valid texts), and the goldens and refusals of the narrowing flip.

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
- **P30, a set collection.** Is there a `set` wire kind? Resolved in lock 15: no; generated DTOs hold `IReadOnlyList<T>` and unmodifiable lists, and D21 names no set type. If flipped: a new row, rules and vectors (P30).

- **P31 to P44, the catalog format (work package C0, round 2 included).** `format` `"1.0"` and `info.version` are two fields (the producer's own version is `"1.0"`, not 3); a union is the abstract base and a parent is abstract; case-folded and reserved names are refused; routes compare as templates;
  no serializer fields; the redundant and derivable fields of the pre-specification catalog are dropped;
  interfaces, `implements`, constraints and aliases are not catalogued; a closed generic is an expression, not an
  entry; `transports` explicit with D1 enforced; a closed problem-status vocabulary and path-parameter kinds;
  `record: { type, patch }` on a record hub with an `Open` duplex operation; `push` stays and `datagram` is not
  catalogued; `map<string,V>` and `nullable<json>` are refused; enum values are JSON integers with an explicit
  `underlying`. Each default is reversible as the section of its number says.
- **P45 to P51, rules the Dart generator review asked for (work package C1).** Free text without line breaks, controls, invisible or bidirectional characters and with length limits; a type expression nests at most 64 levels; `int`, `double`, `num`, `bool` and `dynamic` and the type-parameter names that shadow a core type are reserved, and the reserved type-name list grows to 96; no closed generic takes a collection as an argument; no `nullable` of a type parameter; an optional `closedUses` key; `obsolete` is a remark, not an attribute. Each default is reversible as the section of its number says.
- **P52 to P55, flags and integer text rules (work package V1).** A negative flags value is `flags-mask` on a signed kind and `range` on an unsigned kind (the integer is judged as a value of its kind first, then the mask); a flags writer refuses a value outside the kind as `flags-mask`; a combination of declared bits is valid even when no member has that value, and `undeclared-enum` is an enum refusal only; a leading `+` or leading zero in a JSON integer is `syntax`. Each default is reversible as the section of its number says.
- **P56 to P80, the session protocol (work package P1; round 2 resolved P56 to P58, P61, P62, P68 for the message limit, and P69 to P72 with the owner's decisions; the spec follow-up resolved P73 and adopted P76; the owner adopted P77, P79 and P80).** The protocol token is required on WebTransport (a Safari without it uses the WebSocket); credentials travel only in `AUTHENTICATE` and `REFRESH` on the control stream; an anonymous session can call only an operation the catalog marks `security.anonymous` (operation only, OT-CAT-120 and 121; P58, superseded by P135 / C32); credentials are refreshed in place (resolved, P59), a refresh with another subject closes the session (P69), refreshes are rate-limited (P70), no option keeps a session past its credential (P71), every server implements refresh (P72); a throwing refresh callback still re-judges and then closes `internal-error` (P73); a re-judge is bounded by `rejudgeDeadline` (P76); revocation closes the session; a `push` carries no request on the wire (the catalog should stop requiring one); creating a record is not part of `Open`; no record version, last writer wins; a patch's meaning is the hub's contract; a REST stream body is a frame sequence; no datagrams; problem types under `https://opentransport.dev/problems/`; the client channel takes no open request; the limits are the source implementation's; keep-alive bounds, a silent peer with no new close code, and no ping-storm limit are owner-adopted (P77); the validation of one `REFRESH` and the refresh policy hook are bounded by `refreshValidationDeadline` (P79); a validator of `AUTHENTICATE` that does not return by the handshake budget or throws closes `internal-error` (P80). Each default is reversible as the section of its number says.
- **P81, a C# `System.Decimal` in a `decimal128` slot (confirmed by the owner decision of 2026-12-06).** The C# column note of `decimal128` in `spec/slots.json` maps `System.Decimal` under the `fixed96` convert: exact write, scale kept, `range` refusal on read; no new kind, no wire change, no rule text, no lockVersion. Reversible as the section of its number says.
- **P82, a `uri` kind (adopted by the owner decision of 2026-12-07; the narrowing is an Orchestrator decision, owner-acknowledged 2026-12-08).** Is a `uri` an absolute URI with an authority only, narrowed to what `System.Uri`, `java.net.URI` and Dart `Uri` all hold (default; scheme-only forms such as `mailto:` and `urn:` are a `string`), or the whole RFC 3986 grammar with a wrapper type or a reason code for the texts a platform type cannot hold? If flipped: OT-WIRE-420 to 422, number-text.md section 9, the `uri` row of `spec/slots.json` and the goldens and refusals of the narrowing change; no other kind is touched.
- **P137, how a REST call ends on its credential.** Confirmed by the owner, 2026-12-28. Nothing waits.
- **P141, null roles on a hub.** Decided by the owner, 2026-12-29.

## P83 to P89. Lock 15: wire rules, uri text, key kind, guards, fixtures

Status: **adopted** by the owner decision of 2026-12-13 (design lock C20); each is reversible as its own line says.

- **P83, the map header and what a reader reserves (OT-WIRE-601, OT-WIRE-512, OT-WIRE-513).** A `map` header claims a count that
  a reader must not trust: `df 00 3f ff fb` before a body of 16 MiB claims 4,194,299 entries and passes the check. Options. (a) A per-entry
  minimum per key kind in the check (19 bytes for a `uuid` key: the 18 bytes of a `fixext 16` and a one-byte value),
  refused at the header. (b) The check stays (n and 2n) and a reader MUST NOT reserve storage from a declared count, so
  the storage is bounded by the bytes it has read. Default: (b). (a) puts `under-read` before the fault of the first entry
  in `uuid-key-fixext-8-width`, `uuid-key-timestamp-ext`, `uuid-key-integer` and `uuid-key-nil` (their bodies are shorter
  than 19 bytes), which changes the reasons of six vectors (the four named, the new `fixext 1` case and the passing boundary vector) and refuses no body that was
  accepted; and (b) bounds the same memory. The residual constant of memory per item read (an empty container is
  one object per byte of `90`) is the implementation's; a shared empty instance is a SHOULD. Also decided here: a key is judged where it ends, before the colon (JSON `{"b":1,"a"}` is `unsorted-key`),
  as OT-WIRE-007 already implies for the bytes of a key, and the ext refusals of a `uuid` key are worded as OT-WIRE-007
  step 3 words them. If flipped to (a): OT-WIRE-601 gives 19 for a `uuid` key, and the six vectors change their reasons.
- **P84, a `uri` can carry a secret (OT-WIRE-423).** Options: say nothing; say a refusal never quotes the text and a log
  should not; say a library never holds it. Default: the middle: MUST NOT quote it in a reason, finding or message
  (checkable per language), a path segment that holds a map key or a `json` member name is written escaped (OT-WIRE-007), and a library MUST NOT log it or put it in a telemetry attribute. The consumer-risk paragraph of OT-WIRE-420 names a browser or an operating-system URL
  handler beside a fetch. The related question of OT-WIRE-422 (which reason a platform type that cannot hold an accepted text
  reports): none; there is no refusal, the tripwire is `tools/UriHoldCheck` at every SDK pin, a failure that happens
  anyway is contained to the call with its message passed on nowhere, and a new reason would be a second form that
  depends on the platform (D4). A generated `toString` prints no `uri` member either (a C# record prints every property by
  default, so D21 names the `PrintMembers` override). If flipped: a new reason code and vectors.
- **P85, the key kind of an OpenAPI `map` (issue 4).** Options: an extension member `x-opentransport-key-kind`; or the
  presence of `propertyNames` as it is. Default: `propertyNames` only. A second member would state the same fact twice
  (one form), and every JSON Schema consumer reads `propertyNames`. The row's note says so exactly. If flipped: a member in
  every emitter and a SlotsCheck rule.
- **P86, the Dart conversion of `decimal128` to `Decimal` of package:decimal (issue 44).** Options: a conformance rule with a
  pinned cohort and vectors, or a library convenience. Default: a convenience outside the conformance surface; the wire
  carries the datum of the `Decimal128` value (OT-WIRE-303). If flipped: the cohort rule of the plain text of the value and
  vectors in `decimal-arith.json`.
- **P87, the vector tool and `map<string,V>` (issue 3).** The catalog refuses it (`non-canonical-type-expression`); the
  reference parser of `tools/VectorGen` now refuses it too, so no slot of a vector spells a map with string keys twice.
- **P88, the guards of the lock (issue 55).** The six lines (seven markers) name tests that read the property (the guard groups and refusals of the
  vector files, and the four workflow files, each pinned byte for byte, comments included). The alternative, adding markers to the workflow files, would touch the release
  workflow. `slots-check` runs the guard check by default, and a test reads the real lock; the D4, D5, D6, D11, D12 and D18
  lines name tests that read the manifest and the workflows, because a marker word occurring anywhere in a file would
  stay green when the property was removed.
- **P89, the fixture and the uuid positions (issue 5).** The fixture `vectors/fixture.opentransport.json` holds a `uuid` only at
  `Root.id` and `Registry.byId`. Options: extend it (changes the counts and positions of `objects.json`, which every language
  pins, for no new wire form: `wire.json` already holds `uuid` in a list, a map key and value and a nullable) or name the
  catalog the generator guard of OT-WIRE-407 reads. Default: the second. `conformance/catalog/rich.catalog.json` holds a `uuid`
  as a member, a list item, a nullable, a nullable list item, a map key and a map value, a closed generic argument
  (`Pair<string,uuid>`) and in a union case, and `tools/CatalogCheck.Tests` asserts each position, so a generator suite that
  generates from it can fail on a string `uuid` in any of them. If flipped: the fixture, `objects.json` and its pins change.

## P90 to P95. Lock 15: catalog budgets, finding sets, patterns, security, OpenAPI findings

Status: **adopted** by the owner decision of 2026-12-13 (design lock C21); each is reversible as its own line says.

- **P90, the budget of closed uses (OT-CAT-022, OT-CAT-111; issues 13, 9, 75).** Options. (a) A budget per root, with a total cap
  of its own (the code before lock 15: 512 per use site, 100,000 in all, 8,192 steps of the reachability walk). (b) One
  catalog-wide count of 512 distinct closed uses (the Dart reader). (c) One catalog-wide count of distinct closed uses, each
  closed once (memoised), with a number that admits the 1,024 `closedUses` entries the schema allows. Default: (c) with 16,384: a catalog of 800 types with seven closed uses each is 5,600.
  (a) takes 102 s for 1,024 entries and leaves two numbers that no text defined; (b) refuses a catalog of about 600
  entities with a page type each. A step is no longer a unit of any limit: a check visits a declared type or a closed use once,
  so the work is bounded by the size of the catalog, and no catalog is refused for the work of a check. A finding about a closed
  use is reported once at the place whose closing first reaches the limit. Two more numbers make the claim true: a closed use,
  and each closed member of a closed use, has at most 1,024 parts (a member counted before it is built), and the closed
  members of all uses together at most 1,048,576 parts (a catalog of 800 types with seven closed uses each has about
  60,000); the case `generic-instantiation-limit.parts-of-the-closed-members-past-the-budget` has 7,146 parts for each of its
  entities (5,120 in the five closed members of `G<E>` and 2,026 in the nine nested closed uses of `P`), so the 147th
  passes the budget. The one check that is not bounded by the size of the catalog alone is the minimality of `closedUses`: it walks what each of at most
  1,024 entries reaches, so at the limits it costs about 10^9 integer steps (seconds), a bound of constants that no catalog exceeds. If flipped to 512: the constant, the case at 16,385 and the fixture
  at the limit change.
- **P91, what OT-CAT-022 and OT-CAT-023 report together (OpenTransport.Dart issue 77).** Options: the finite-value check does
  not run on a catalog that has a `non-regular-generic` or a limit (the Dart generator), or it runs on everything the first
  rule did not refuse (the reference). Default: the reference. A template refused as non-regular and an unresolved name are taken to have a
  value, so the findings do not depend on the order of the checks. The check judges each template once, as written, with
  the parameters whose argument it requires (one fixed point over the templates), and closes no use, so it has no budget and
  a hostile catalog cannot make it build more than the catalog holds; the alternative, closing each template in its declared
  form, either counts template-relative uses against the budget or drops the uses that name a parameter in a non-bare
  argument, which accepted `Loop<T>` with a member `Box<Loop<T>>` (the case `uninhabitable-type.generic-requiring-itself-through-an-argument`).
  If flipped: four cases change.
- **P92, a document fault stands alone (OpenTransport.Dart issue 37 item 1).** `1.5` as a `clientDefault` of a `boolean` member
  can be read as `schema` alone or as `schema` and `client-default-kind`. Default: alone, as the reference reports it
  (the schema layer stops the check), so the finding set of a catalog does not depend on how far a reader goes.
- **P93, the pattern rule (issues 50, 51).** OT-CAT-012; the case `schema.format-with-a-non-ascii-digit` stays as a pin
  (replacing it needs a check that reads digits with a Unicode-aware class, and the one that did has its own test).
- **P94, a malformed `security` (issue 78).** `schema` at the faulty element; a malformed hub `security` beside an anonymous
  operation is `schema` alone (P92).
- **P95, the findings of the OpenAPI schema (issue 48).** A leaf keyword reports; an applicator summary is kept only when
  nothing below it reports. No normative text defines OT-OAS-001's findings or their number, so this is a tool detail.
  Issue 49 (the Unknown-kind document is slower) is answered by the profile in the issue: no schema is evaluated for it and
  the time was the locator of line and column that every finding cost (an option, `IncludeLineColumn`). Recorded with
  `SpecValidator.Validate` of `vectors/ieee.json` (171,571 characters, one finding at the root), Release, JIT, x64 Linux,
  300 calls after 100 warm-up calls, three rounds with the two settings in turn: on fe97ba5 6.0 to 6.4 ms with
  line and column and 1.9 to 2.0 ms without; with the locator that follows only the pointers of the findings 2.1 to
  2.5 ms and 1.95 to 2.2 ms. `rich.catalog.json` has no finding and takes 2.4 to 2.9 ms either way.

## P96 to P108 and P116. Lock 15: session limits, stalled writes, client rules, REST token

Status: **adopted** by the owner decision of 2026-12-13 (design lock C22); each is reversible as its own line says.

- **P96, the session cap (issue 39).** A default, a ceiling or a required option? Default: required, no default and no
  ceiling: a server with no cap is a server a host forgot to size, and a number that suits one deployment is a denial of
  service for another. If flipped to a default: a row with the number and the 503 scenario holds it.
- **P97, a runtime that cannot preempt (issue 33).** A per-runtime class of scenarios, or one rule with a documented
  exemption? Default: one rule: bound for every validator and hook that yields, a blocking one is documented as outside
  it, the result is discarded and the session closes `internal-error` when control returns. The scenarios say `stall`
  yields, so every runtime meets them. No scenario is limited to one runtime.
- **P98, the client side of a problem (issues 31 and 32).** Options: a server rule for the characters and length of
  `title` and `detail` with a client refusal (a wire change), or the text is untrusted and escaped. Default: untrusted,
  escaped, and the text a client composes holds the status and the protocol code only. If flipped: a character rule in
  OT-SES-402, vectors for it and a refusal in OT-SES-342.
- **P99, the cost of a queued frame (issue 143 of OpenTransport.NET).** Options: a count cap per stream, or a fixed overhead
  per queued frame charged to the byte budget. Default: 64 bytes per frame on the per-session byte budget (one number,
  no new close). A message that a server keeps for its application (OT-SES-353) is charged 64 bytes for each value in it besides its payload, because a decoded value is an object too. If flipped to a count cap: a limits row and a reset per stream.
- **P100, the address and the cleartext rule (issues 34 and 38).** Option 1: nothing normative (a convention of each language);
  2: one language-neutral sentence and the names only in the scenarios README; 3: the sentence and the runner contract.
  Default: 2, with the loopback classes of the rule (`127.0.0.0/8`, `::1`, the mapped form, `localhost`) and a refusal
  scenario; the allowed classes are not a scenario, because a client may refuse more.
- **P101, a record open that races a change (issue 41).** The first message is the record as read at the open (the
  reading of the first implementation), or a 404 when it is gone by the time the first message would go. Default: as read;
  the deletion is never lost. A refused open reveals nothing.
- **P102, a record client whose consumer stops listening (issue 28).** Keep following until the handle ends (cost bounded by
  OT-SES-701), or stop following. Default: keep following. If flipped: a client resets on a cancelled subscription.
- **P103, the REST token (issue 46).** 1 to 8,192 bytes as the session token, a server's header limit admits it. Default: the
  one bound.
- **P104, the control stream and the accept queue (issues 26 and 27).** A close `overloaded` for both (a cap of a buffer),
  not `protocol-violation` (the peer sent nothing the protocol refuses). The control cap is the payload limit of one frame:
  one frame being judged and one waiting fit.
- **P105, a write in flight (issues 36 and 37).** The 2 s bound of the first implementation is normative for sending a
  close frame; a frame the peer does not take ends the session at the 30 s of OT-SES-510 applied to sending, on the session
  clock; the stream cancel never abandons a frame on the wire. If flipped to a progress rule: the row of section 12 and the
  scenario change.
- **P106, a frame after the peer's END, and silence (issue 40).** `frame-error`, as OT-SES-340 says (a host that answers
  `overloaded` is a defect of that host); a partial message does not restart the silence timer.
- **P107, a scenario on the duplex hub fixture (issue 29).** Closed with no scenario: `operations.json::duplex` and the generator
  round trips of each language prove the shape, and a second served catalog with a `User` token in every runner would buy no
  rule.
- **P108, the re-judge deadline with a peer that does not read (issue 15).** The wire shape of the defect is a terminal
  `PROBLEM` waiting in a full queue of the server, which no step of the scenario format can create without naming the queue of
  an implementation, and on the WebSocket a frame whose write has started is never abandoned (OT-SES-943), so a held write
  does not tell a server that has a deadline from one that has none. Options: (a) a harness step that fills the write queue
  of one stream (implementation-defined), (b) say in OT-SES-259 what the deadline bounds on the WebSocket (the wait for the
  writer, the handler and the start of the write; a started `PROBLEM` is finished) and hold each language to it with a test of
  its own (`docs/design/generator-requirements.md`), (c) leave the two unit tests as they are. Default: (b). If flipped to
  (a): a step, a scenario and a README paragraph.
- **P116, the bound on a terminal frame the session writes itself (OT-SES-944; OpenTransport.NET issue 137).** A `PROBLEM` or an
  `END` that the server writes on an operation stream and that a peer that never reads blocks (the refusal of a record open, the
  `internal-error` after a failing handler, the `client-too-slow` of a client channel) kept its operation slot and its pump until
  the session ended: OT-SES-259 bounds only the re-judge, OT-SES-510 only a read, OT-SES-613 states no bound, and OT-SES-943 is
  the WebSocket's and ends the session. Options: (a) one deadline, a new option `terminalWriteDeadline` (default 5 s, at most 30 s),
  reset `internal-error` and the slot released at the reset (the proposal of the NET issue, default); (b) reuse `rejudgeDeadline`
  for both (one option fewer, two meanings); (c) end the session (too hard a cut for one stream). The handler's own terminal frame
  is under the same deadline. The `PROBLEM` of a re-judge keeps OT-SES-259. If flipped to (b): the option name in the rule, the
  limits row and the option list; the scenarios do not change.

## P109 to P115. Lock 15: the end of a call, a client that cannot encode, the OpenAPI text of a kind, readiness, the credential lifetime

Status: **adopted** by the owner decision of 2026-12-13 (design lock C23); each is reversible as its own line says.

- **P109, a handler that returns without ending the call (OpenTransport.NET issue 138).** Options: the dispatcher answers
  500 `internal-error` for every such return, or a return completes the call when its shape allows. Default: the second: a
  server stream or a duplex that wrote its items and returned is ended with `END`; a unary or a client stream that wrote no
  response is 500. Generated read paths that reset `frame-error` and return are over and get nothing (OT-SES-501). If flipped
  to 500 for every return: OT-SES-334 and the second scenario change.
- **P110, the reset code of a client that cannot encode (OpenTransport.NET issue 154).** `cancel` (the sender gives up the
  call) or `frame-error` (a refusal of a frame). Default: `cancel`: no frame of the peer was refused, the client gave up its
  own call. A record patch that cannot be encoded resets nothing.
- **P112, when a server has sent AUTHENTICATED (OT-SES-223).** The moment the transport accepts the frame for sending, or
  the moment the write completes. Default: the first. A transport may report completion late, and a client that opens a
  stream right after it reads the frame would be refused for a state it cannot see. If flipped to completion: a server may
  refuse a stream that raced the report, and every client must wait.
- **P113, the bounds of `maximumCredentialLifetime` (OT-SES-224).** A ceiling: none (a value near the largest duration
  overflows the clock arithmetic of the handshake in a runtime), the 1 h default, or 24 h. A floor: zero, or 30 s. Default:
  at most 24 h, because a session that outlives its credential needs a refresh (OT-SES-250) and a day is the longest a
  bearer token should be valid without one, and at least 30 s, the floor the spec chooses for the refresh schedule, the number of the SHOULD of
  OT-SES-224. If flipped: the row of section 12 and two scenarios.
- **P114, a token provider that fails on an automatic refresh (OT-SES-263).** A failed refresh with the same retry as a
  refusal (default), a closed session, or no retry. Default: the schedule 5, 10, 20, 40 s and then every 60 s, shared with
  refused refreshes, a MUST for a client with automatic refresh (OT-SES-258 only allowed it). If flipped to closing the
  session: a token source that fails once ends a session that still has its credential.
- **P115, a client that loses its transport (OT-SES-264).** Close the session with a code, signal the host in another way,
  or end the session as a lost connection reported `going-away` (default, the report OT-SES-242 already gives a connection
  that ends with no code). One signal and no rethrow of the write error: a refresh that waits for its answer fails with the
  closed session. If flipped to a close code: no code of the table fits a failure of the client's own transport.
- **P111, the OpenAPI text of a kind (OpenEndpoints issue 52).** The three questions of that issue. (1) `format: time`
  contradicts its pattern (RFC 3339 `full-time` needs an offset): drop `format` from `time` (default), keep it as an
  annotation, or name another format. (2) A pattern cannot state every refusal (`-0`, `1.0`, `+00:00`, an out of range date):
  the schema says it admits a superset and the reader refuses the rest, with no member that states the text again (one
  form, D4), or an `x-opentransport-text` member. (3) A REST client must send `...T10:00:00.000000Z`: the strict form stays
  (rule 3), the document is not a way to a looser one. The decimal128 projection is a JSON number only (owner decision of
  2026-12-06, unchanged). If flipped on (2): a member in every emitter and a SlotsCheck rule.

### Answered by the owner

P15 and O1 to O5 were answered yes, as recommended, on 2026-12-01 (lock D19, change record C9). Kept here with what a flip would have changed.

- **A generated client holds a uuid as a strong type** (owner ruling relayed 2026-12-01: "It's non-optional. String over the wire but strong types in every client that can represent them." and "it also means that C# gets Guids, of course, not strings, on clients that are generated from the spec file."). Lock D20, change records C10 and C11, rule OT-WIRE-407; `slots.json` fixes the type per language (`System.Guid` in C#, `UuidValue` of `package:uuid` in Dart) and `SlotsCheck` refuses a string type in the `uuid` column and any other type for C# and Dart. The wire form of OT-WIRE-404 and 405 does not change; the collection keys of P29 add vectors.
- **P15, MessagePack layout of objects and unions** (design document `messagepack-layout.md`, questions O1 to O5 below). Default: a positional array, no names, an integer case tag. If flipped: OT-WIRE-520, 521 and 530 change, and the 47 vectors of `objects.json` marked `pending-owner` are regenerated; every JSON vector stays.
- **O1, what a minor version may change.** A minor catalog version adds types, operations and hubs only (OT-WIRE-528). If flipped to allow new members: positions are no longer a stable contract and the positional array of P15 cannot hold.
- **O2, the union tag on MessagePack.** An integer: the rank of the case id by UTF-8 bytes (OT-WIRE-530). If flipped to the case id string: OT-WIRE-530 and 531 change, and the union vectors marked `pending-owner` change their tag byte.
- **O3, what `Order` means.** A sort key, not an index (OT-WIRE-524): `[Order = 5]` on the only member is position 0. If flipped to an index: holes appear in the array, and OT-WIRE-520, 521, 523 and 524 and the order vectors change.
- **O4, partial record-hub updates.** They become their own patch type, not a partly filled record (the record-hub section of the protocol is still an outline). If flipped: the patch type is not written and a partial update would need an absent-member rule, which OT-WIRE-551 forbids.
- **O5, REST JSON key order.** The change of JSON key order for REST bodies belongs to the single cut that moves every wire to its strict form, never to a piecemeal change. If flipped: a REST-only migration step is added and one body would have two forms for a while, which OT-WIRE-001 forbids.

## P117 to P127. Lock 15: the joiners of free text, the names a generator adds, the shape rules and the comparisons (issues 10, 12 and 14)

Status: **adopted** under the maintainer's rule that every open issue of this version is fixed (design lock C24); each is reversible as its own line says.

- **P117, U+200C and U+200D in free text (issue 14, P45).** The first rule refused every format character, so Persian and
  Indic text, and every emoji sequence with a joiner, could not be written in a `description`. Options: (a) keep refusing
  (the first default: a person who needs them writes the text another way); (b) allow both anywhere (a generator then
  writes an invisible character that can sit inside any word of a comment, with no use for it); (c) allow them only where
  a script needs them, and refuse them anywhere else. Default: (c). The places are those of the Unicode standard, not an
  invention: after a virama, a non-joiner between two letters of a cursive-script word that join (Arabic, Syriac, N'Ko, Mongolian and the others of `DerivedJoiningType.txt`; the contexts of RFC 5892 appendix A.1 and A.2, which the IDNA registry uses for the same two characters, without the transparent marks between the letters), a joiner inside an emoji sequence (UAX 29 rule GB11, with the emoji modifiers and the variation selector 16
  that the sequences use). The sets are the Unicode 17.0 data in `spec/free-text-joiners.json`, with their source and
  licence in the file. The refusals stay the same finding (`invalid-text`). Cost: a reader needs those tables, as it
  needs the list of the format characters. If flipped to (a): the two characters return to the list of OT-CAT-011 and
  the accepted file `joiners.catalog.json` goes; to (b): the contexts go and so do the cases `invalid-text.*joiner*`.
  What this does not allow: a joiner or a non-joiner between Latin letters, at the start or the end of a text, twice in a
  row, or between an emoji and a letter; a mark between the letter and a non-joiner in a cursive word (it is refused, and the first catalog that needs it adds the transparent marks of the RFC to the rule); a joiner at the end of a text is allowed only after a virama.
- **P118, the names a generator adds (issue 10).** A path parameter named `request`, `cancellationToken`, `call` or `session` would be a second parameter of that name in a generated method (or would hide the `session` field that every Dart client method calls), and an operation named `Session`, or `OpenClientChannel` in a hub that has a push, clashes with a member of the generated client. (An operation `Read` plus the name of a push is no clash: the C# reader of a push takes a channel and so has another signature, and the Dart client has no such member.) Options: (a) list them in the catalog rules
  (OT-CAT-095), with their source, and refuse a clash; (b) leave each generator to refuse (what each does now, with its own
  list, so one catalog was valid for one generator and refused by another); (c) also list the locals of a method body.
  Default: (a), without the locals: a local that a generator cannot keep apart from a catalog name is that generator's
  diagnostic, as the names of a runtime package that only it imports are (P47), so `item`, `message` and `end` stay legal
  path parameters. If flipped to (c): about thirty names more are refused in every catalog, for ever. The generated client
  has no base class today; a base-class member is a row of the table when it exists.
- **P119, a nullable request or response (issue 12, N5).** The text said a response is never null and the checker accepted
  `nullable<string>`. Options: refuse a `nullable` as the whole `request` or `response` (`nullable-operation-type`), or say
  what null means on each transport. Default: refuse: a null frame has no form on a stream (the end is `END`, no value)
  and an empty REST body is no null. A nullable member, item or argument is allowed. If flipped: a rule per transport and
  a form for an empty stream item.
- **P120, the name of a closed generic (issue 12, N2).** A document with one entry per closed generic needs one name for it.
  Two spellings existed: `Name_Arg_Arg` (the default of the OpenAPI emitter) and `NameOfArgAndArg` (its profile setting, and
  the codec names of the C# generator). Default: `Name_Arg_Arg` (OT-CAT-096), the one a document shows, because `_` is in
  no type name, so a derived name is never the name of a declared type and needs no escape; a kind is written as the catalog spells it (`uuid`, `int32`; a type name begins with a capital letter, so `Page<date>` and `Page<Date>` are two names), and `nullable<T>` is `Nullable_` plus the name of `T`. A class name that a generator keeps
  for itself is outside the rule. If flipped to `Of`/`And`: `Pair<A,B>` is `PairOfAAndB`, with the same cases rewritten, and
  `Of` and `And` become unusable inside a type name where they would be read as the separators.
- **P121, `method` and the `request` of a `push` (issue 12, N3, and P60).** `method` was required on every operation
  and meant nothing on a duplex, a push and a session-only operation of a hub, so `GET` and `POST` were two spellings of one
  operation, and OT-CAT-100 called a change between them a break. Options: fix a value for such operations, or make `method`
  exist exactly when `rest` is listed. Default: the second (`invalid-method` for both faults); a unary operation that lists
  no `rest` has a `request` or has none. P60 option (a) is taken with it: a `push` has no `request`
  (`request-not-allowed`), because the server sends the `response` and nothing is sent back. If flipped to a fixed value:
  every writer of a catalog writes a value nobody reads.
- **P122, sets in a stable order, and the identity of a hub (issue 12, N10 and N11).** `problems` and `roles` are sets, and
  `transports` and `closedUses` are written in order, so two producers of one API wrote two catalogs: both are now ascending
  (`problems-order`, `roles-order`; OT-CAT-063 and OT-CAT-122). Two hubs of a catalog must not have one root path, compared as
  a route template and without regard to case (OT-CAT-070, `duplicate-path`), because the root is the identity of a hub (D1).
  If flipped: the two orders go, and a diff of two catalogs of one API reports an order.
- **P123, what a merge and a drift guard compare (issue 12, N4 and N9).** Identical content in OT-CAT-090 is equality as a
  JSON value (object members in any order, array items in order, every text included). OT-CAT-100 is stated as what is
  frozen: everything but the texts and `info.title`, with what a minor adds (types, services, hubs, operations); `closedUses`
  is not compared. Options for a text that differs in a shared type: a conflict (default) or the first one wins (the merged
  file then depends on the order of the fragments). The cases are `conformance/catalog/pairs.json`; the checks that were in
  the library compared a whole service and refused the addition of an operation to a service, which the text of OT-CAT-100
  always allowed.
- **P124, the layers and the order of findings (issue 12, N8).** OT-CAT-013: the document layer, then the format, then every
  rule, with the findings of the first layer that has any and no other, ascending by pointer (compared by UTF-16 code
  unit) and then by code. Options: compare refusal cases as sets (what `refusals.json` did, so another implementation could
  report any order). Default: one order, because a reader that lists and a reader that streams then give one report. If
  flipped: `expect` is a set, and OT-CAT-013 loses its last sentence.
- **P125, the length of an integer token and the depth of a parent chain (raised by the Dart reader review).** (1) A catalog
  integer had no bound on its text, and a reader that parses it as a big integer spends time in proportion to the square of its
  length (a token of 16 MB takes minutes). Options: no bound (a reader parses with a bound of its own), a bound in the
  format. Default: at most 40 characters, sign included, a `schema` refusal at the document layer, so no later rule reads it.
  40 is exact, not a round number: the widest legal value is the minimum of an `int128` (40 characters; the maximum of a
  `uint128` has 39, an enum value or a position at most 20), so no legal catalog is refused. If flipped: every reader carries
  its own bound and two readers disagree about a catalog with a 100-digit position. (2) A parent chain had no depth bound
  (only a cycle was refused), and a generator writes the members of the whole chain into each leaf type. Nothing else bounds
  it (the 64 levels of OT-CAT-053 are those of a type expression, and the closed-use budget of OT-CAT-022 counts uses, not
  parents). Default: at most 64 ancestors (`parent-chain-too-deep`, reported once per chain at the first type over the limit), the limit of a value and of an expression. If flipped to
  a larger or no limit: the size of generated code is the number of leaves times the length of the longest chain.
- **P126, a `RESET` for an id that is already answered or over (OpenTransport.NET issue 139, WebSocket).** OT-SES-920 says what
  a side does with the first `RESET` of an id and with the answer, and was silent about a further one. Options: (a) close the
  session `protocol-violation` (`frame-order`, OT-SES-105): the proposal of that issue, with the argument that a conforming
  peer never sends one; (b) answer it (two sides answer each other for ever); (c) drop it. Default: (c) (OT-SES-922). A
  conforming peer can send one: a cancel that crosses the last frame of the call finds the stream over, and OT-SES-910 already
  lets a `RESET` through for that case, so (a) would let a caller end a session of its own by cancelling a call at the wrong
  moment, and a side cannot tell an id that was answered from one that completed without a table of every id it has ever used
  (the text forgets them). The first code recorded for a stream is kept. If flipped to (a): the table must keep every id
  that was reset, for ever, or the rule is a guess, and the cancel race ends sessions. A `RESET` for an id that was never opened (an id greater than the last one the client opened) closes the session on either side, `unknown-stream`: one number tells it from an id that is over. The four scenarios are `ws-reset-after-its-answer-is-dropped`, `ws-reset-after-the-end-of-the-call-is-dropped`, `ws-reset-for-an-id-never-opened-closes-the-server` and `ws-reset-for-an-id-never-opened-closes-the-client`.
- **P127, the length of a path pattern (found by the security review of the tools that merge catalogs).** The merge composes
  the `pattern` of a service with that of every operation of it, so a service pattern of a megabyte and many operations cost
  the product of the two in time and memory. Options: no bound (each tool bounds itself and two tools disagree), a bound on
  the composed path (a check after the join, which a tool cannot make before it has composed), a bound on each part in the
  shape layer. Default: at most 8,192 characters for the `pattern` of a service, a hub and an operation, a `maxLength` of the
  schema, so that the refusal is `schema` at the key (OT-CAT-071). 8,192 is the request line that servers and proxies read by
  default, so no route needs a longer part, and the longest pattern of the other catalog fixtures has 49 characters. The product is then
  bounded by 8,192 times the number of operations, and a tool that wants less bounds the document. If flipped to a lower
  number (2,048 would still hold every route of a common server): only the three limit cases change.
- **P128, the two problems a client raises itself (OpenTransport.NET client alignment, its pull request 204).** A client
  that reports a failed automatic refresh with a `Problem` (a language that has one form for every failed refresh) builds
  one for a failure that no server sent: a token provider that fails (OT-SES-263) and a lost connection (OT-SES-264). Both
  use the protocol's type prefix and status 503 and were in no table. Options: (a) leave it to each client (the two types
  then differ between languages); (b) list them in the spec as local problems, with the protocol's own prefix so that an
  application matches on `type` as for every other protocol problem; (c) another type namespace for them (a second URI
  space that an application must know). The review found that (b) alone lets a server forge either code (503 is a status a
  server may send, and a handler may choose any absolute URI), so that an application that matches on `type` takes a
  forged problem for a failure of its own client. Default: (b) with these two codes only, and the two `type` values are reserved (compared byte for byte on `type`,
  never as a parsed URI, so that another case or a fragment is another type): a
  client refuses a `PROBLEM` whose `type` is reserved as it refuses a status outside OT-SES-401 (`range`; the control stream is
  closed `protocol-violation`, an operation stream reset `frame-error`), and a server answers a handler's problem of such a
  type with 500 `internal-error`. Scenarios: `client-refresh-answered-with-a-local-problem-closes` and `client-automatic-refresh-answered-with-a-local-problem-closes` (`refresh.json`),
  `client-reads-a-local-problem-on-a-call` (`framing.json`), `application-problem-of-a-local-code` (`operations.json`,
  with 503 added to the problems of `Get` in `session.catalog.json`). If flipped to (c): the two `type` values change and
  nothing else. If flipped to pass a forged code on as any problem: an application can no longer trust the type of a
  refresh failure.
- **P129, ids that wait for an answer to a `RESET` (found by the OpenTransport.NET reviewers; WebSocket).** OT-SES-920 makes a
  side that sent a `RESET` discard the frames of that id until it reads the answer or the peer's terminal frame, so the id is
  kept. A peer that opens streams, is refused (the protocol layer resets over the operation cap, a refused `OPEN`, a
  `PROBLEM` with its stop) and never answers makes the side hold one entry for each, and nothing bounded them: an entry
  was a stream object and a bounded channel, outside the 16 MiB budget of OT-SES-930. Options: (a) no bound; (b) charge
  each entry to the byte budget (a close `overloaded` at 16 MiB, after 100,000 entries or more of the size of a stream
  object, which is a lot of memory for a refused peer); (c) a count, and the entry is the id alone. Default: (c), 1,024 at
  once for a server and for a client, a close `overloaded` instead of the `RESET` that would be the 1,025th (OT-SES-923,
  a row of section 12 whose number is fixed and no option, so that a server cannot lower it and close a conforming
  client). Only a `RESET` that is not an answer and that is sent while the peer's direction is open waits for one
  (the review found that without this a conforming client would fill the count with the resets that its peer must not
  answer). 1,024 is over ten times the 98 operation streams plus the two that wait to be resolved; a conforming peer
  answers a `RESET` as it reads it, so the ids held are the resets sent within the time it takes to answer, a round trip
  plus at most one frame being written (OT-SES-943). If flipped to a smaller number (256 still holds ten times the cap): a
  client that is refused more than that many calls within that time on a long link would see its session closed. If
  flipped to a larger one: more memory for a peer that never answers (a number each). Scenarios (`websocket.json`):
  `ws-reset-awaiting-answer-cap-closes-overloaded`, `ws-reset-answer-frees-a-place-in-the-count`,
  `ws-reset-answers-do-not-accumulate`, `ws-reset-that-answers-holds-no-id` and, for a client with a hostile server,
  `ws-client-reset-awaiting-answer-cap-closes-overloaded` (the scenario `ws-client-reset-after-the-terminal-frame-holds-no-id`
  was withdrawn, point P134).
  A `count` on the `reset` step, on any frame step and on the `call` step of the application is added to the scenario
  language. The second review round added the definition of the end of a direction to OT-SES-920 (the write of its
  terminal frame has started, OT-SES-943): without it a cancel that crosses a queued `END` left the id waiting for ever.
  The number is not a bound on a client's streams in flight: a client refused or cancelling more than 1,024 streams within
  the time its peer takes to answer is closed, as a peer that never answers is.
- **P130, the unit of the parse-depth guard of a type expression (issue 114, found by the OpenTransport.NET review).** OT-CAT-022
  makes a reader refuse an expression that nests more than 129 syntactic levels before it builds it, and OT-CAT-053
  bounds the nesting at 64 levels. The 129 allows 64 levels, a `nullable` on each of them and the kind (64 + 64 + 1), and that
  forgets that a valid expression can also put a `nullable` around the innermost kind, 65 in all. The most that a valid expression has is
  64 `list` levels, 65 `nullable` and the kind, 130 syntactic levels, so a guard of 129 refused `nullable<list<nullable<...
  nullable<int32>...>>>` with 64 `list` levels although OT-CAT-053 accepts it. Options: (a) keep 129 and say that the rule
  counts constructors (a valid expression then has at most 128 of them: 64 levels and 64 `nullable`, which refuses a
  `nullable` at the outermost level of a 64-level list, a rule no one wrote); (b) move the guard to 130, the most that
  OT-CAT-053 lets a text have, and say what a syntactic level is; (c) drop the guard and rely on OT-CAT-053 after the
  build (a reader would then build an unbounded tree from a hostile text, the reason for the guard). Default: (b).
  A syntactic level is a constructor or the kind or bare name at the end of a path; a text of 130 levels that has 65
  levels that count (65 `list` and 64 `nullable` between) passes the guard and is refused by OT-CAT-053 after it is built.
  Vectors: `type-nesting-at-the-limit.catalog.json` (130 and 129 syntactic levels, accepted) and the refusals
  `type-nesting-too-deep.sixty-five-levels-in-130-syntactic-levels`, `type-nesting-too-deep.one-over-130-syntactic-levels`,
  `type-nesting-too-deep.opened-130-levels-and-never-closed` and `invalid-type-expression.opened-129-levels-and-never-closed` (the
  boundary of the guard, in both directions). If flipped to (a): the guard is 129 again and a catalog with a `nullable`
  around the outermost 64-level list is refused.
- **P131, a floor for the automatic refresh and a backoff for the reconnect (found by the security review of the
  OpenTransport.Dart client).** OT-SES-258 schedules an automatic `REFRESH` at `max(L / 2, min(0.8 L, L -
  refreshBeforeExpiration))` from the lifetime `L` that the peer sent. A server that answers every `REFRESH` with a
  lifetime of one microsecond makes `L / 2` zero: the client refreshes at the rate of a round trip and asks its token
  source each time. OT-SES-256 limits the `REFRESH` frames a server accepts, not the work of a client. Options: (a)
  nothing (a client bounds itself); (b) a floor on the interval between two automatic `REFRESH` frames of the client;
  (c) a lower bound on `expiresIn` that a client accepts (a new frame refusal, and a legitimate short credential would
  close the session). Default: (b), 10 s from `AUTHENTICATED` for the first and from the previous `REFRESH` answered with
  `REFRESHED` for the others, the later of that and the schedule, a monotonic clock; after a refusal or a failure the existing backoff
  (5 s, 10 s, ...) applies instead. Why 10 s and not the 5 s the review proposed (the first step of the backoff): the
  worst case that a hostile server can drive is a `REFRESHED` and a refusal in turn, 10 s and 5 s apart, nine `REFRESH`
  frames in a closed 60 s window (under the ten of OT-SES-256); a floor of 5 s would allow thirteen, and the client would be closed
  `overloaded`. The schedule is never earlier than `L / 2`, so the floor binds only a lifetime below 20 s, and the
  SHOULD of OT-SES-224 (30 s) keeps a conforming server away from it; a lifetime of 10 s to 20 s is refreshed at 10 s
  before it ends (the first one within the grace if the frame was slow), a shorter one after it ended and the session lives only through the grace (OT-SES-225). The review also
  found that the floor stops at the session: a server that closes every session at once (or sends a lifetime of one
  microsecond and then closes) makes a client that reconnects at once ask for a new token at the rate of a round trip.
  OT-SES-960 therefore gives a client that reconnects by itself a backoff (at once after a session of 60 s or more, else
  5 s, 10 s, 20 s, 40 s, 60 s, a failed connect counting as one attempt, a connection the application asks for resetting
  the count). Not covered by a scenario, and why: a scenario is an exchange of frames between a client or a server
  under test and a runner that plays its peer, and an automatic reconnect is a behaviour of the host that owns the
  client (when it opens a new connection after a close), which the scenario language has no step for and no way to
  observe; the conformance evidence of OT-SES-960 is a unit test that each language provides, with this table: the first
  attempt after a session that lasted 60 s or more is at once; after any other attempt the waits are 5 s, 10 s, 20 s, 40
  s, then 60 s for every further one, counted from the end of the session or the failure of the attempt; a refused
  CONNECT or upgrade, a 503 or 429 and a failure of the transport each count as one attempt; a session lasts from the
  moment the client read `AUTHENTICATED` until its end, and one that lasted 60 s or more resets the count; a connection
  that the application asks for resets the count; the alignment issues list the test as required. If flipped to 5 s: a client under a hostile server is closed `overloaded`
  after eleven refreshes. If flipped to (c): a server that wants short credentials is refused by every client.
  Scenarios: `client-refresh-floor-after-a-short-lifetime`, `client-refresh-floor-after-a-short-first-lifetime` and
  `client-refresh-backoff-after-a-refusal-is-not-the-floor` (`refresh.json`).
- **P132, a close with code 0 and an empty reason, and a reason that is not the name of the code (found by the
  OpenTransport.Dart and OpenTransport.NET reviews).** The close table has `done` as code 0, and OT-SES-240 makes the
  reason the name of the code. A transport that closes a session without being given a code writes code 0 and an empty
  reason on WebTransport (draft-ietf-webtrans-http3-17 section 6: a clean end of the CONNECT stream without a close
  capsule is that close, from-IETF-text; the `WebTransportCloseInfo` of the W3C API defaults to `closeCode` 0 and an empty
  `reason`, from-third-party-text; neither captured) and the close code 1000 with an empty reason on the WebSocket (RFC
  6455 section 5.5.1, from-IETF-text; not captured). The language clients already read a code of the table whose reason
  is not its name as `protocol-violation` (OpenTransport.NET, OpenTransport.Dart); the specification did not say so.
  Options: (a) leave it undefined (readers disagree); (b) a code of the table with a reason that is not its name is
  `protocol-violation`, except the two closes with an empty reason, which are read as a session that ended with no code,
  `going-away` (OT-SES-242); (c) read the two as `done`. Default: (b): a `done` close carries the reason `done`, so an
  empty reason is no `done` close, and `going-away` is the report that every client already gives a session that ends with
  no code (a client may reconnect). A hostile server gains nothing: it can already send `going-away` or an error code.
  If flipped to (c): a session that a peer or a proxy ends with that close reads as a normal end and a client does not reconnect. The OpenTransport.NET
  WebSocket reader reads 1000 with an empty reason as `protocol-violation`: it changes. Scenarios (`session.json`):
  `client-reads-a-close-with-no-reason-as-going-away`, `client-reads-a-done-close`,
  `client-reads-a-close-whose-reason-is-not-its-name` and `client-reads-a-code-outside-the-table`, with the `network`
  steps `close-without-reason`, `close-with-wrong-reason` and `close-with-unknown-code` added to the scenario language.
  Not captured: the claim about what a stack writes when it is given no code (unknown for the WebSocket).
- **P133, the charge of a message comes before the decoding and the judging of its value (issue 118, found by the OpenTransport.NET
  reviews).** OT-SES-353 charged a message that a server keeps for its application at its payload plus 64 bytes for each
  value in it, and OT-SES-341 makes the server answer a refused value `PROBLEM` 400 `invalid-data` when it has read the
  frame. For a message that would be refused and whose charge passes the budget the two left the order open. An
  implementation that decodes first builds the whole value (tens to hundreds of MB for a message of 4 MiB of one-byte
  members) before it charges it, so the memory is held with no charge; one that charges from the bytes first closes the
  session `overloaded` and never writes the 400. The security review of the first draft (which covered only the messages
  that a server keeps) found that every other request message (a unary or server-stream request held decoded until `END`,
  a duplex message, a client stream that the server does not collect) was decoded charged only payload plus 64, the same
  unbounded memory. Options: (a) leave it open; (b) charge from the bytes first, for the messages a server keeps only;
  (c) charge from the bytes first, for every message a server decodes; (d) judge first and charge after. Default and
  decision of the maintainer's rule that a finding is fixed and not parked: (c). The walk is defined exactly
  (OT-SES-354, with the counts of `conformance/session/message-values.json`): every token counts, a map key and a JSON
  member name included, because a walk that must know which token is a key keeps a state per level and a hostile payload
  of 4 MiB of `91` is four million levels; it keeps one count (MessagePack) or one depth (JSON), stops at the end of the
  top-level value, at a byte that no token starts and where the payload ends, and a message deeper than 64 levels is
  charged like any other (`overloaded` wins over `depth`). A message that fits and is refused is released before the
  `PROBLEM` is queued. This changes the charge of a map (an entry counts two, as the token stream has it) and makes every
  server charge every request message: OpenTransport.NET (the order is already its own; the count of the walk and the
  release before the `PROBLEM` are to be aligned) and OpenTransport.Dart (no charge today) change. A REST request has
  no session and no budget: its body is bounded by section 12. If flipped to (b): the unary, duplex and uncollected
  client-stream decode stays unbounded by the budget (a 4 MiB `dc ffff` payload per stream, 98 streams per session). If
  flipped to (d): a 4 MiB message of one-byte members is decoded whole before any charge. Scenarios (`operations.json`,
  MessagePack, `sessionBufferBytes` 4,096): `client-stream-refused-message-over-the-budget-closes-overloaded` (4,097
  bytes against 4,096: `overloaded`, no `PROBLEM`), `client-stream-refused-message-within-the-budget-is-answered` (4,032
  bytes: `PROBLEM` 400 `wrong-type`, the charge is released: a second stream collects 3,900 bytes),
  `unary-request-over-the-budget-closes-overloaded` (4,098), `unary-request-within-the-budget-is-answered` (4,033),
  `duplex-message-over-the-budget-closes-overloaded`; and `limits.json` `message-of-millions-of-values-closes-overloaded`
  (a message of exactly 4 MiB, 4,194,300 values), `message-deeper-than-64-levels-is-charged-first` (4,290 bytes) and
  `open-parameters-over-the-budget-close-overloaded` (the payload of an `OPEN`, 4,179). Vectors:
  `conformance/session/message-values.json` (the walk, 33 cases) with the reference walk in `tools/VectorGen/MessageValues.cs`.
- **P134, a client that refuses a frame on a stream that is already over (issue 119, found by the OpenTransport.NET review).**
  OT-SES-342 makes a client that refuses a frame from the server reset the stream with `frame-error` (when the stream is
  not already over). When the refused
  frame is the terminal frame of the server direction and the client's own direction has ended, the stream is over
  (OT-SES-333, OT-SES-910): there is nothing to reset, and on the WebSocket a `RESET` for it is a frame that the receiver
  drops (OT-SES-922). The scenario `ws-client-reset-after-the-terminal-frame-holds-no-id` had a client send `OPEN` and
  `END`, read a `PROBLEM` 418 and then reset, so it required a `RESET` for an over stream, which a library that writes
  nothing for a finished call (so that finishing a call never costs a frame) does not send. Options: (a) the client MUST
  reset even then (every refusal costs a frame the receiver drops); (b) the client has nothing to reset and writes
  nothing, a `RESET` that a library writes is dropped, both conform, and a runner accepts the `RESET` and requires none;
  (c) the client MUST NOT write it. Initial default (2026-12-15, C30): (b), with the review's recommendation of (c)
  recorded as the flip. **Resolved (2026-12-18, owner decision Q7, option A, design lock C31): (c).** Under OT-SES-333,
  the client direction ends on the WebSocket once its terminal frame has started to be written (OT-SES-920), and on
  WebTransport once its terminal frame and FIN have been handed to the transport for sending (without waiting for peer
  acknowledgement, matching OT-SES-223 and OT-SES-920). A refused frame counts as the server direction's terminal frame
  only when it passed the framing checks of OT-SES-106 through its full payload bytes (`END` or `PROBLEM`, shortest
  `length`, fixed length 0 for `END`, within the size limit, and full payload bytes received; refusals include, for
  example, OT-SES-320, `protocol.md` section 4 decoding, OT-SES-401, OT-SES-412, and record-hub completion rules
  OT-SES-700 and OT-SES-704). Frames rejected earlier at the framing layer (`unknown-frame`, `frame-order` for a
  transport-disallowed frame type, `non-shortest`, `frame-length`, `frame-too-large`, `under-read`), non-terminal
  frames, and FIN without a terminal frame (`missing-end`, OT-SES-331) do not end the server direction: on the
  WebSocket, message-level faults of OT-SES-900 still close the session `protocol-violation` and other refusals reset
  the stream. When refusing a well-framed terminal frame, the server direction ends on the WebSocket when that frame is
  read, and on WebTransport only if the server's FIN has already been received alongside or with that frame
  (OT-SES-330). On WebTransport the client checks any already-received or buffered FIN without blocking and MUST NOT
  block waiting for a FIN that has not arrived; when the stream is not over, `RESET_STREAM` MUST be sent when the
  client's send direction is open and MUST NOT be sent when it already ended, and when the server direction has not
  ended, `STOP_SENDING` MUST be sent in `Recv` or `Size Known`, whereas once the QUIC receive stream is in `Data Recvd`
  or `Data Read` (FIN and all preceding bytes already received) for any unended server direction refused in that state
  (such as `under-read`, `missing-end` of OT-SES-331, a framing-layer fault accompanied by FIN, or a refused
  non-terminal frame accompanied by FIN), RFC 9000 section 3.5 treats `STOP_SENDING` as unnecessary, so a conforming
  implementation MAY omit wire `STOP_SENDING` (and request a local read-abort if applicable; if emitted, it MUST carry
  the refusal's reset code). When both directions have ended, the client MUST NOT write a `RESET` (or, on WebTransport,
  send `RESET_STREAM` or `STOP_SENDING`, OT-SES-500); it reports the call failed with the reason and writes nothing. A
  library that writes it is non-conforming, and a runner refuses (fails on) an unlisted client reset for an
  already-over stream (and any reset for an already-ended direction of a WebTransport `reset` or `stopSending` step,
  while neither requiring nor forbidding wire `STOP_SENDING` in `Data Recvd` or `Data Read` without a protocol terminal
  frame, as in `fin-without-end-from-server`, requiring any emitted `STOP_SENDING` to carry the step's code and
  verifying stream 1's clean closure for each already-ended direction on WebTransport across both already-over and
  half-open scenarios), making the four scenarios below strict (each paired with a follow-up stream-2 call, alongside
  two WebTransport half-open counter-scenarios in `operations.json`:
  `wt-client-resets-half-open-record-on-refused-problem` and `wt-client-stops-sending-on-refused-problem-without-fin`,
  two framing-layer counter-scenarios in `framing.json`: `client-resets-malformed-end-after-client-end` and
  `client-resets-oversized-problem-after-client-end`, and the transport-filtered WebSocket fix for
  `limits.json::response-over-client-limit` so it does not trip OT-SES-900 truncation). The receiver
  rule of OT-SES-922 is unchanged: a receiver still drops a late `RESET` for an already-over stream because, for
  example, a client `cancel` or an earlier reset can race the end of a call on the wire
  (`ws-reset-after-the-end-of-the-call-is-dropped`), not because a client refusing a frame on an already-over stream
  may send one. The scenario `ws-client-reset-after-the-terminal-frame-holds-no-id`
  is withdrawn, and four scenarios that required the over-stream `RESET` dropped that step
  (`client-refuses-unknown-status`, `client-refuses-a-problem-with-a-status-outside-the-table`,
  `client-reads-a-local-problem-on-a-call`, `unary-response-without-message`: each still expects the call to fail, and a
  runner now fails if the client writes a reset). What the withdrawn scenario meant to test (a `RESET` sent after the
  peer's terminal frame while the client's own direction is still open waits for no answer and holds no id, OT-SES-923)
  is covered by the deterministic scenario `ws-client-reset-after-the-terminal-frame-of-an-open-record-holds-no-id`: a
  record hub stream keeps the client direction open until the application ends it, so it sends 1,025 `OPEN` frames,
  answers each with a `PROBLEM` 418 and never answers the client's resets, and the session stays open. OT-SES-401,
  OT-SES-403 and OT-SES-412 say that the client writes no reset when the stream is already over (OT-SES-403 mirrors
  OT-SES-342 for `too-large`, WebSocket OT-SES-900, and WebTransport `Data Recvd` / `Data Read`); OT-SES-500 carries the
  symmetric RFC 9000 section 3.5 `Data Recvd` / `Data Read` rule for either side on WebTransport, and OT-SES-332 and
  OT-SES-340 reference `per OT-SES-500`. If flipped back to (b):
  both behaviours conform again and a runner accepts the unlisted reset. If flipped to (a): every client writes a dropped
  frame for each refused terminal frame of a finished call.
- **P135, unified three-state `security.roles` model (supersedes P58; owner decisions Q-A1 to Q-A3, 2026-12-18, design lock C32, `lockVersion` 16).**
  Under P58 (`C14`), `security.roles: []` and omitted `security` meant "authenticated, no role gate", while anonymous
  operations used a separate marker `security: { "anonymous": true }` and failed `anonymous-with-roles` whenever an
  enclosing hub or service carried roles. Owner decisions Q-A1 to Q-A3 (2026-12-18) unify authorization into one
  three-state `security.roles` field ("It's either anonymous (roles = null) or has to have at least one role or no one
  can access."), while keeping OpenID Connect and pre-sign-in HTTP endpoints outside OpenTransport (Q-A1: the final
  sentence of OT-CAT-120 stands) and keeping catalog `format` at `"1.0"`. Effective `security.roles` resolves
  nearest-wins (operation, else hub, else service, else `[]`): (1) `null` (operation only) is anonymous, overrides any
  parent `security` (removing `anonymous-with-roles`, dropping catalog codes from 93 to 92 while keeping 41 rules), is
  callable without a principal when the host enables `allowAnonymous` (which gates only `AUTHENTICATE` with a null
  token) or on REST without `Authorization`, is callable by any authenticated principal (even with empty roles and even
  when anonymous sessions are refused), skips OT-SES-312 (so open anonymous `server-stream` and `duplex` calls survive
  refresh re-judge under OT-SES-253), and still judges any present REST `Authorization` header (OT-SES-830);
  `anonymous-on-push` and `anonymous-on-record` move their pointer to `<operation>/security/roles`; (2) `[r1, ...]`
  (one or more roles, sorted ascending by UTF-8 bytes under OT-CAT-122 on services, hubs and operations alike) requires
  an authenticated caller holding at least one listed role by exact ordinal UTF-8 match (401 without credentials, 403
  without a role); (3) `[]` (or omitted `service.security`) is fail-closed deny-all (401 `unauthenticated` on
  unauthenticated calls via OT-SES-316 and OT-SES-803 step 4 before OT-SES-312 runs; 403 `forbidden` on authenticated
  calls via OT-SES-312 because an empty role set matches nobody). Two design choices are locked within Q-A2/Q-A3:
  (a) *operation-only `roles: null` (Variant 2)* keeps `$defs/security.properties.roles.type` as `"array"` on services
  and hubs and allows `["array", "null"]` only in `$defs/operationSecurity`, preserving the accidental-exposure guard of
  C14/P58 and ensuring a hub's client channel (OT-SES-612) can never be anonymous; the rejected alternative (allowing
  `null` on hubs and services) would let a newly added operation become anonymous by inheritance; (b) *omitted
  `service.security` defaults to `[]`* (deny-all) rather than making `security` required on every service (rejected as
  boilerplate with identical semantics) or treating absence as "any authenticated caller" (rejected by Q-A2/Q-A3). For
  drift checks (OT-CAT-100), service, hub and operation `security` are compared as a JSON value as written, not as
  resolved effective roles, so omitted, `{"roles": []}` and `{"roles": null}` are distinct. For OpenAPI 3.2 (`spec/session.md` 10.7), `roles: null` maps to `security: []` with no `x-roles`, non-empty
  `roles` maps to `security: [{"bearer": []}]` with `x-roles: ["..."]`, and deny-all `roles: []` maps to
  `security: [{"bearer": []}]` with `x-roles: []` (never OpenAPI `security: []`, which means anonymous). If flipped: to
  allow `roles: null` on hubs or services, widen `$defs/security.properties.roles.type` and define client-channel
  anonymity; to require `service.security`, add `"security"` to `service.required`; to restore an open-authenticated
  state, introduce a distinct explicit marker rather than overloading `[]`.
  Confirmed 2026-12-26 (owner ruling, issue 126): `roles: null` is the only anonymous marker on every shape, an
  anonymous `file-download` or `file-upload` included.
  Choice (a) is replaced for hubs and services of format `1.1` by point P141 (owner decision 2026-12-29).
- **P136, anonymous download links gated by a token (issue 126; owner decision 2026-12-26, design lock C34,
  `lockVersion` 17).** A link that downloads a file without a session or an `Authorization` header carries its token as
  a path parameter of a `file-download` operation whose `security.roles` is `null`, rate limited as every anonymous
  operation is (`spec/session.md` section 14). REST keeps refusing query parameters (OT-SES-802), and one click on the
  link downloads the file with no screen between. The token is a secret in a URL: a server logs the operation key or the
  route template and never a path-parameter value, and never the raw path of an unmatched request (OT-SES-970); a
  response carries `Referrer-Policy: no-referrer` and `Cache-Control: no-store`; a deployment redacts path segments
  from the access logs of its reverse proxy and host. If flipped: a header or a `POST` body carries the token, which
  needs a client-side step between the link and the download.
- **P137, how a REST call ends when its token expires or is revoked, and REST credential validation (OT-SES-823, OT-SES-824, OT-SES-835; OpenTransport.NET issue
  275).** Status: **confirmed by the owner, 2026-12-28** (answers relayed; only the words in quotation marks are the
  owner's).
  1. A unary, `client-stream` or `file-upload` response still being written completes: "Let it finish". This replaces
     the recommendation to abort it. It has a time limit, `terminalWriteDeadline`: "Limit, 5 s default". It completes
     within that limit or is aborted.
  2. A `file-download` with no status yet is answered 401 `unauthenticated`; after the status its file data is aborted
     (its error response is point 7).
  3. The 401 or the `PROBLEM` waits for the cancelled handler, bounded by `terminalWriteDeadline`. OT-SES-824 states
     what follows when it passes: the handler is abandoned, a 401 is sent before the status and the response is aborted
     after it, and a 401 that the client does not take within one further `terminalWriteDeadline` is aborted.
  4. A revocation learned while the token is being validated refuses the request.
  5. REST uses the server option `terminalWriteDeadline` of OT-SES-944 and has no second option.
  6. A server stream's error response (a status other than 200, with a problem body) that is being written also
     completes, under the same limit: "Finish it".
  7. A `file-download`'s error response (a status other than 200) that is being written completes under the same limit:
     "Finish the same way". File data is still aborted.
  8. Confirmed by the owner, 2026-12-29 ("Accept", on the two cases in OpenTransport.NET PR 311): OT-SES-824 keeps its
     definition of "taken" and requires a server that cannot tell whether the transport has taken a response that was
     not complete at the decision to end the call to treat it as not taken and abort it when OT-SES-824 or OT-SES-823
     has an untaken response aborted. Bytes already accepted by the transport before the decision to end the call may
     still reach the client, and a response already complete at that moment (the handler has returned, every body write
     and the completion of the response have returned, and none is waiting) may still be read by the client afterwards
     only when the server cannot tell that the transport has not taken it or can no longer withdraw it (for example an
     HTTP/2 client opening its flow-control window later); a server that can tell and can still reset the stream aborts
     it. The server starts to send no result and no `MESSAGE` of the handler after that decision; a response already
     being written follows the bullets of OT-SES-824. The effect of an abort on HTTP/3 bytes already accepted by the
     transport is **unknown** until captured.
  9. Confirmed by the owner, 2026-12-29 ("Add a setting", on OpenTransport.NET PR 311): REST credential validation is
     bounded by the server option `credentialValidationDeadline` (default 10 s, greater than zero and at most 30 s,
     matching `refreshValidationDeadline` of OT-SES-261). RFC 6750 section 3.1 (from-IETF-text) defines `invalid_token`
     for a token that is expired, revoked, malformed or invalid for other reasons; by the orchestrator's reading, a
     server that has no validator result yet does not know the token's subject and cannot say that of the token. Point
     4 stands (the request is still refused): a by-subject revocation learned during validation answers 401
     `unauthenticated` once the validator returns the subject within the deadline (no handler, aborted if not taken
     within one `terminalWriteDeadline`), while client abort, deadline expiry, or validator throw/cancellation cancels
     the validator, discards any later result, and does not invoke the handler — owing no answer on client abort, and
     answering 500 `internal-error` (`detail` null, `Cache-Control: no-store`) when the deadline passes or validation
     ends without a result, whether or not a revocation occurred meanwhile, aborting an untaken 500 after one
     `terminalWriteDeadline` (OT-SES-835).
- **P138, results and items that had arrived when a session ends (OT-SES-266; OpenTransport.NET issue 296).** Status:
  **confirmed by the owner, 2026-12-28**, with the order of precedence below (relayed; only the words in quotation marks
  are the owner's). The answers: "Deliver, then close"; "Lost yes, violation no"; "Only what was read"; "Report at
  once"; "Server too"; "The result". The order: "all cases you should be aligning with RFCs first. My decisions if no
  answer comes from RFCs." "(And no answer from big implementations that are otherwise aligned with the RFCs)". So an
  RFC or draft comes first, then what large conforming implementations do, then the owner's answer. Implementations that
  disagree with each other give no answer. **One answer is replaced by that order**: "The result".

  RFCs and drafts (from-IETF-text; the W3C and WHATWG texts from-third-party-text; nothing captured):
  RFC 9000 section 3.2 lets a receiver deliver or discard data of a reset stream that was not consumed, and section 10.2
  treats the streams of a closed connection as reset. RFC 6455 section 7.1.7 stops further processing of the peer's data
  after a failed connection and says nothing about messages already received whole.
  draft-ietf-webtrans-http3-17 section 6 requires an endpoint to abort reading; the HTTP/2 draft says nothing. No text
  answers the report of the closed session, server handlers, a result without `END`, the handler's cancellation or a
  handler not yet started. RFC 9114 section 4.1 makes the end of a stream mark a complete HTTP message. RFC 9220 and
  RFC 8441 add nothing.

  Implementations (source read at the commit in each link, from-third-party-text; nothing run or captured):
  - **Items read before the end are delivered before it is reported** (close, lost connection): the SignalR client
    completes each stream channel with the error, after the buffered items
    ([InvocationRequest.cs line 139](https://github.com/dotnet/aspnetcore/blob/d2747c28fe99ff86b0e47062081ec94af8aca584/src/SignalR/clients/csharp/Client.Core/src/Internal/InvocationRequest.cs#L139)); the gRPC
    Go client appends the error behind the received data
    ([http2_client.go line 1007](https://github.com/grpc/grpc-go/blob/698819aca0bc323db6ec6d5b62f63327e17cefa4/internal/transport/http2_client.go#L1007)). Agrees with the answer.
  - **Protocol violation**: split, so "violation no" stands, for clients and servers. The SignalR and gRPC Go clients
    deliver what they had buffered; the .NET HTTP/2 client, under gRPC .NET, aborts every stream on a connection protocol
    error ([Http2Connection.cs line 628](https://github.com/dotnet/runtime/blob/9dc8f5c93b2838af1b63d5c410698d6df3951b28/src/libraries/System.Net.Http/src/System/Net/Http/SocketsHttpHandler/Http2Connection.cs#L628)) and throws before it reads its buffer
    ([Http2Stream.cs line 1123](https://github.com/dotnet/runtime/blob/9dc8f5c93b2838af1b63d5c410698d6df3951b28/src/libraries/System.Net.Http/src/System/Net/Http/SocketsHttpHandler/Http2Stream.cs#L1123)). Servers are split as below.
  - **Only what was read**: the draft answers; quic-go drops unread stream data at a connection close
    ([receive_stream.go line 599](https://github.com/quic-go/quic-go/blob/cc8ae60d615b5721eeb095894ec7463274a0c4d6/receive_stream.go#L599)) and Chromium errors the receive streams
    ([web_transport.cc line 2598](https://github.com/chromium/chromium/blob/b9b31d73118cecccd0a583ae9b82f3be46591db8/third_party/blink/renderer/modules/webtransport/web_transport.cc#L2598)).
  - **Report at once**: the SignalR client raises its closed event without waiting for stream consumers
    ([HubConnection.cs line 2101](https://github.com/dotnet/aspnetcore/blob/d2747c28fe99ff86b0e47062081ec94af8aca584/src/SignalR/clients/csharp/Client.Core/src/HubConnection.cs#L2101)). Agrees.
  - **Server handlers**: split, so the answer stands. SignalR completes the handler's channels after their buffered items
    ([HubConnectionContext.cs line 936](https://github.com/dotnet/aspnetcore/blob/d2747c28fe99ff86b0e47062081ec94af8aca584/src/SignalR/server/Core/src/HubConnectionContext.cs#L936)); gRPC Go may return the
    cancellation first ([transport.go line 287](https://github.com/grpc/grpc-go/blob/698819aca0bc323db6ec6d5b62f63327e17cefa4/internal/transport/transport.go#L287)); Kestrel fails the request
    body with its buffered bytes unread
    ([Http2Stream.cs line 639](https://github.com/dotnet/aspnetcore/blob/d2747c28fe99ff86b0e47062081ec94af8aca584/src/Servers/Kestrel/Core/src/Internal/Http2/Http2Stream.cs#L639),
    [Pipe.cs line 1075](https://github.com/dotnet/runtime/blob/9dc8f5c93b2838af1b63d5c410698d6df3951b28/src/libraries/System.IO.Pipelines/src/System/IO/Pipelines/Pipe.cs#L1075)).
  - **A single result without its end**: gRPC fails the call
    ([stream.go line 216](https://github.com/grpc/grpc-go/blob/698819aca0bc323db6ec6d5b62f63327e17cefa4/stream.go#L216), [GrpcCall.cs line 568](https://github.com/grpc/grpc-dotnet/blob/7c1a477368ddb27327d018a344b858ace64b3fec/src/Grpc.Net.Client/Internal/GrpcCall.cs#L568)). SignalR has no such case:
    result and completion are one message. **Replaces** "The result".
  - **Handler cancellation is signalled at once**: SignalR
    ([HubConnectionContext.cs line 879](https://github.com/dotnet/aspnetcore/blob/d2747c28fe99ff86b0e47062081ec94af8aca584/src/SignalR/server/Core/src/HubConnectionContext.cs#L879)), gRPC Go
    ([http2_server.go line 1367](https://github.com/grpc/grpc-go/blob/698819aca0bc323db6ec6d5b62f63327e17cefa4/internal/transport/http2_server.go#L1367)), Kestrel
    ([Http2Stream.cs line 635](https://github.com/dotnet/aspnetcore/blob/d2747c28fe99ff86b0e47062081ec94af8aca584/src/Servers/Kestrel/Core/src/Internal/Http2/Http2Stream.cs#L635)).
  - **A call read before the end still runs**: SignalR dispatches each invocation as it reads it, before it reads the
    end ([HubConnectionHandler.cs line 517](https://github.com/dotnet/aspnetcore/blob/d2747c28fe99ff86b0e47062081ec94af8aca584/src/SignalR/server/Core/src/HubConnectionHandler.cs#L517)); gRPC Go starts the
    handler when the headers arrive ([server.go line 1110](https://github.com/grpc/grpc-go/blob/698819aca0bc323db6ec6d5b62f63327e17cefa4/server.go#L1110)).

  **Two further maintainer decisions**, on points that no RFC or draft settles and on which the implementations read
  differ: a side that ends the session itself (drain deadline, `overloaded`, expired credential, stalled write) does not
  give its calls or handlers what had arrived; and a write of a handler after the close fails (gRPC Go fails it
  ([http2_server.go line 1223](https://github.com/grpc/grpc-go/blob/698819aca0bc323db6ec6d5b62f63327e17cefa4/internal/transport/http2_server.go#L1223)),
  SignalR completes it silently
  ([HubConnectionContext.cs line 287](https://github.com/dotnet/aspnetcore/blob/d2747c28fe99ff86b0e47062081ec94af8aca584/src/SignalR/server/Core/src/HubConnectionContext.cs#L287))).
  The silence close of OT-SES-940, the idle timeout and OT-SES-264 stay lost connections, which deliver ("Lost yes").

  **Maintainer decisions on the points that the security review and the rule raised**, none of which an RFC, a draft or
  an implementation read settles:
  - After the credential's expiry plus grace, or its revocation (OT-SES-225), no handler starts or is given more, and a
    call that a re-judge cancelled is given nothing (OT-SES-259).
  - What is held after the end is bounded by a deadline only (`heldInputDeadline`, default 5 s, at most 30 s), and the
    `maxSessions` slot is free as soon as the transport has ended. The maintainer chose this over keeping the slot until
    everything is released.
  - A `WT_SESSION_GONE` reset with no end of the session is `internal-error` after 5 s.
  - A `protocol-violation` close that the peer sends delivers nothing.

  Also maintainer decisions: "a side that ends the session itself" includes an application's normal close (`done`), not
  only the drain deadline, `overloaded`, the expired credential and the stalled write; and the option is named
  `heldInputDeadline`.

  REST has no session and is not touched.
- **P139, client-side handshake budget (OT-SES-228; issue 139).** Status: **confirmed by the owner, 2026-12-29,
  except the open question at the end** (relayed; only the words in quotation marks are the owner's).
  - **The budget.** `"One 10 s budget, configurable"` for the whole handshake, like OT-SES-227, with close reason
    `handshake-timeout`. One client budget counted from session establishment covers every wait of the handshake (token
    acquisition and writing `HELLO`/`AUTHENTICATE`, reading `HELLO`, reading `AUTHENTICATED`/`PROBLEM`, and waiting for
    the server's `unauthenticated` close after a refusing `PROBLEM`). When the budget passes, the client closes
    `handshake-timeout` and fails the handshake immediately without waiting for the peer's close answer (keeping a
    refusing `PROBLEM` 401 if already read). The option name is `handshakeTimeout`.
  - **The bound.** "cap handshakeTimeout at 30 s like the other deadlines (default stays 10 s)."
  - **A provider that returns no token.** "Spec PR #145: when the token provider returns no token, connect without a
    credential like SignalR does (server decides). Align spec and .NET/Dart clients." Clarified by the owner
    (2026-12-29, relayed): `"Return null and fix the bugs. \"no token\" is by definition null, not an empty string."`
    So only null is "no token": the client sends `AUTHENTICATE` with a null token (OT-SES-226). `OpenTransport.NET`'s
    `AccessTokenProvider` returns `ValueTask<string?>`, and `OpenTransport.Dart`'s returns `Future<String?>`. (By
    contrast, SignalR's `AccessTokenHttpMessageHandler.SetAccessToken` at `d2747c28` omits `Authorization` for either
    null or empty.) `OpenTransport.NET` (`SessionClient.cs:1076-1090` at `03a0b218`) and `OpenTransport.Dart`
    (`_encodeTokenFrame`, `session_client.dart:654-661` at `bce0ad69`) failed the handshake for null as well and
    change.
  - **A provider that fails.** "When the token provider fails mid-handshake, close the session with an error code, not
    `done`; pick the code that marks a client-side failure per the RFCs/spec, and tell me which you picked." Picked:
    `internal-error` (8; 4008 on the WebSocket).
    - RFC 6455 section 7.4.1 has one code for an endpoint that ends the connection for a fault of its own, 1011, "an
      unexpected condition that prevented it from fulfilling the request". The text says "a server"; erratum 3227 (held
      for document update) and the IANA registry entry that cites it extend it to clients. RFC 9000 section 20.1
      `INTERNAL_ERROR` ("The endpoint encountered an internal error and cannot continue with the connection") names
      either endpoint too. (from-IETF-text)
    - `internal-error` is the code of the table with that meaning. Its row spoke of the server only and now names both
      sides; no code is added and no wire value changes.
    - The other codes blame the peer (`protocol-violation`, `version-mismatch`), state what the server decided about a
      credential (`unauthenticated`, `auth-expired`, `subject-changed`) or name another cause (`going-away`,
      `handshake-timeout`, `overloaded`).
    - That the handshake fails at once with the provider's failure is what SignalR (`HttpConnection.cs` at `d2747c28`),
      `OpenTransport.NET` (`SessionClient.cs:230-232` at `03a0b218`) and `OpenTransport.Dart` (`session_client.dart:185`
      at `bce0ad69`) do. SignalR gets the token before it opens the WebSocket, so it has no session to close.
  - **An empty string from the token provider on initial connect (owner decision N9, 2026-12-29, relayed).** Option A:
    a provider returning an empty string is a provider failure; the handshake fails and closes `internal-error`
    (OT-SES-228), matching the pre-existing behaviour for the empty string.
  - **Open question (awaiting the owner): a provider that returns `null` or the empty string for a `REFRESH`.** The
    answers above are about connecting and do not settle it. OT-SES-263 (P114) makes either a failed refresh with a
    retry; this change leaves that text as it was, and the owner has not confirmed it for this case.
- **P141, null roles on a hub or a service (OT-CAT-120, OT-CAT-121; design lock C35).** Status: **decided by the
  owner, 2026-12-29** (relayed). The words: "hubs/hub operations with null roles are
  anonymous, 'like everywhere else' (spec OT-CAT-120 changes; drop the explicit IsAnonymous)."
  - *Hubs.* A hub whose `security.roles` is `null` is anonymous, and so is an operation of it that has no `security`.
    Choice (a) of P135 is replaced for hubs and services. There is no second mark.
  - *Services (was Q2).* A service may have `roles: null`: "yes. But it's an affirmative set. you MUST fill in a value,
    including null, it isn't \"default null\"."
  - *Absent roles (was Q1).* They inherit. Where nothing states roles, it is a build error: in format `1.1`,
    `roles-missing`.
  - *Push and record hubs (was Q3 and Q4).* Refused where the effective roles of the hub are `null`.
  - *Format.* OT-CAT-002 says a `1.0` catalog keeps the findings it had, so `null` on a hub or a service, and
    `roles-missing`, belong to format `1.1`.
  - *Operations a minor adds (was Q6).* One that would inherit `null`, from a hub or service that is already public,
    states its own roles, `null` or an array: otherwise the drift guard reports `roles-missing` (OT-CAT-100). A hub or
    service that becomes anonymous or stops being so is `changed-hub` or `changed-service`.
- **P140, time limit and failure mode of the optional per-call rate-limit check (OT-SES-317, OT-SES-803; OpenTransport issue 125).**
  Status: **confirmed by the owner, 2026-12-29** (relayed; only the words in quotation marks are the owner's): `"Same as Envoy"`.
  - **What the RFCs leave open (from-IETF-text).** [RFC 6585 section 4](https://www.rfc-editor.org/rfc/rfc6585.html#section-4)
    defines 429 Too Many Requests for a caller that sends too many requests in a given time, and does not specify a
    timeout on a server's rate-limit check or whether a failed or timed-out check fails open or closed.
  - **Envoy evidence (from-third-party-text; source read at commit `66f759b`, nothing captured).** Envoy's HTTP rate
    limit filter
    ([`rate_limit.proto` at `66f759b`](https://github.com/envoyproxy/envoy/blob/66f759bb083321b51631ba013822462a462fb602/api/envoy/extensions/filters/http/ratelimit/v3/rate_limit.proto#L105-L112),
    [`config.cc` at `66f759b`](https://github.com/envoyproxy/envoy/blob/66f759bb083321b51631ba013822462a462fb602/source/extensions/filters/http/ratelimit/config.cc#L28-L33),
    [`rate_limit_filter.rst` at `66f759b`](https://github.com/envoyproxy/envoy/blob/66f759bb083321b51631ba013822462a462fb602/docs/root/configuration/http/http_filters/rate_limit_filter.rst)):
    - `timeout`: default 20 ms; `0` disables the timeout (infinite); no upper bound (no validation ceiling in
      `rate_limit.proto` and no maximum in `config.cc`; negative durations are refused in
      [`utility.cc`](https://github.com/envoyproxy/envoy/blob/66f759bb083321b51631ba013822462a462fb602/source/common/protobuf/utility.cc#L34-L46)).
    - `failure_mode_deny`: boolean, default `false` (fail-open: on timeout or check failure, the call is let through).
    - `status_on_error`: default HTTP 500 (when `failure_mode_deny` is `true`, OpenTransport answers 500 `internal-error`
      with `detail` null and no exception text on the wire, OT-SES-402).
    - When a request is destroyed, Envoy cancels the in-flight RPC
      (`Filter::onDestroy` in [`ratelimit.cc`](https://github.com/envoyproxy/envoy/blob/66f759bb083321b51631ba013822462a462fb602/source/extensions/filters/http/ratelimit/ratelimit.cc#L401-L404),
      `GrpcClientImpl::cancel()` in [`ratelimit_impl.cc`](https://github.com/envoyproxy/envoy/blob/66f759bb083321b51631ba013822462a462fb602/source/extensions/filters/common/ratelimit/ratelimit_impl.cc#L59-L66))
      and never continues the request; a server-initiated cancellation is therefore not a failure of the check and never
      lets a call through.
  - **Option names.** `rateLimitTimeout` and `failureModeDeny` stand as lowerCamelCase names following Envoy (not words
    given by the owner).
  - **Refresh during a held check.** Neither RFCs nor Envoy have in-place session credential refresh; consistent with
    OT-SES-253 (which re-judges running streams) and OT-SES-317, a stream whose `OPEN` the rate-limit check still holds
    is not re-judged at the `REFRESH` itself and is instead judged against the new principal by OT-SES-317 when the call
    is let through.
- **P142, a control-stream write that the transport does not take (OT-SES-945; owner decisions N11 = A and N16–N20).**
  Status: **decided by the owner (N11 = A, N16–N20 and the two follow-ups of the second review, relayed)**; **P148**
  (owner ruling, 2027-01-01; Round-2 B2 = A) narrows OT-SES-945 to post-authentication only: the answering `HELLO` is
  OT-SES-222's 10 s handshake deadline, a pre-auth refusing `PROBLEM` 401 after a taken answering `HELLO` is
  OT-SES-221's fixed 5 s, and a client's `HELLO` and `AUTHENTICATE` are OT-SES-228. A post-authentication control-stream
  write gets 30 s, like OT-SES-943, then the session closes `overloaded`. The 30 s has no option.
  - **Send buffering (owner).** The owner's words: "Buffering should be an option both default and per endpoint. It
    should be on by default." (File streams: off by default, **P143**.) With it on, a write counts as taken when the local stack has buffered it, so a bound of
    OT-SES-945, OT-SES-613 or OT-SES-944 fires only once the send buffer is full; with it off, when the peer has
    acknowledged it. Option names are each language's own. The 2 s close-capsule bound of OT-SES-240 is always peer
    acknowledgement of the capsule and the peer's end of its CONNECT direction (FIN or reset), whatever the buffering
    setting: local buffer accept does not satisfy it. When the 2 s pass without both, the side resets its sending
    direction if needed and sends `STOP_SENDING` `WT_SESSION_GONE` if the peer's direction is open; the session slot
    of OT-SES-005 is free then, and if the connection holds no other session the server closes it (PINGs and ACKs of
    the server's PINGs do not hold the slot). The same 2 s slot bound applies when the peer starts the close (capsule,
    FIN or reset): the side that learns of it ends its sending direction and sends `STOP_SENDING` if needed; the slot
    is free at the latest 2 s after it learned of the close (security review of OT-SES-240; WebTransport draft
    section 6). Bytes still in the stack's send buffer after a write is taken are outside
    `sessionBufferBytes` and outside the client-channel queue of OT-SES-613 (section 12 row); OT-SES-351 applies with
    send buffering on or off, and a stack whose send buffer has no bound of its own does not meet it. Owner ruling
    **A** (2026-12-30): OT-SES-823, OT-SES-824 and OT-SES-835 keep P137 point 8 — bytes still in the server's own
    buffer (including the local QUIC send buffer under this setting) are **not** taken, and are aborted as P137 point 8
    and OT-SES-824 say; send buffering does not weaken revocation. Scenario
    `rest-file-download-revoked-body-in-send-buffer-is-aborted` proves the abort for a body that the server's own buffer has accepted.
  - **Browser WebSocket (owner).** The owner chose "Close at 16 MiB": the session closes `overloaded` when the count
    of queued bytes plus the frame being handed would exceed the per-session byte budget, with no polling; that frame
    is not handed over (OT-SES-930). **P143** (owner decision, 2026-12-31) puts a wait before that close (OT-SES-932). On that transport OT-SES-942, OT-SES-943 and the WebSocket control-frame ordering
    of OT-SES-945 (**N16**) do not apply: nothing more is handed over, `overloaded` is reported at once, and the queued
    bytes stay until the browser ends the connection.
  - **Both peers, both transports.** Every post-authentication control-stream frame on both sides (`AUTHENTICATED`,
    `REFRESH`, `REFRESHED`, a control `PROBLEM` after readiness including `PROBLEM` 403 `subject-changed`, `DRAIN`) is
    bounded by 30 s counted from when writing that frame to the transport starts (until the transport has taken the whole
    frame, as OT-SES-945 defines it). The server's answering `HELLO` is **P148** / OT-SES-222. A client's `HELLO` and
    `AUTHENTICATE` are OT-SES-228. A refusing `PROBLEM` 401 after a taken answering `HELLO` is the fixed 5 s of
    OT-SES-221 (**P148**, owner ruling B2 = A, 2027-01-01). On WebTransport, the
    session close travels on the CONNECT stream rather than behind stream 0, so the side closes `overloaded` (code 7,
    reason `overloaded`, OT-SES-240), abandoning the control-stream write only by the `WT_SESSION_GONE` reset. Sending
    the close capsule on the CONNECT stream is bounded to 2 s by peer acknowledgement and the peer's end of CONNECT (as
    OT-SES-942 on the WebSocket), after which the side resets its sending direction if needed and sends `STOP_SENDING`
    `WT_SESSION_GONE` if the peer's direction is open; the local report does not wait (**N19**). That bound applies to
    every WebTransport session close, not only this one (follow-up: owner chose every close; OT-SES-240). On the
    WebSocket, a control-stream frame is the next frame written after the one currently on the wire, ahead of queued
    operation data, and once its write starts it is governed by OT-SES-943 (abort with no close frame and report
    `overloaded`); there is no separate "waited without starting" branch (**N16**), except on a browser
    `bufferedAmount` transport where that ordering does not apply (see Browser WebSocket above). The first reason, that
    OT-SES-943 ends a stuck frame ahead of it within 30 s, no longer holds while the peer sends pings (**P143**): a queued
    frame then waits as long as the frame ahead of it, and only a 403 `subject-changed` has a bound of its own.
  - **`WT_SESSION_GONE` on stream 0 (N20).** In OT-SES-201, a `WT_SESSION_GONE` reset of the control stream waits for
    the session's end for the same fixed five seconds as OT-SES-266, closing `protocol-violation` if the session has not
    ended by then and keeping the session close if it arrives first (OT-SES-241).
  - **Re-judge and throwing refresh callback (N17, N18).** After an accepted `REFRESH`, the re-judge of OT-SES-253
    starts when the credential is replaced and never waits for `REFRESHED` to be taken by the transport (**N17**). If
    the application's refresh callback (`onCredentialRefreshed`, OT-SES-260) throws while the `REFRESHED` write is still
    not taken, the server closes `internal-error` at once, without waiting for `REFRESHED` to be taken, for
    `terminalWriteDeadline`, or for the 30 s of OT-SES-945 (**N18**). It does not wait for the re-judge either: the
    close cancels every call (follow-up: owner chose to close now). With send buffering on (the default), a small
    `REFRESHED` is usually taken as soon as it is buffered, so the throwing callback more often follows the older path:
    re-judge first, then close `internal-error`, with up to `rejudgeDeadline` for a stream; "closes at once" is the
    path when `REFRESHED` is still untaken (for example under `hold-writes` or with send buffering off).
  - **Distinction from OT-SES-264.** A client control-stream write that *fails* (transport error or lost stream) stays
    OT-SES-264 (`going-away`); a write that is *not taken* for 30 s closes `overloaded` (OT-SES-945).
  - **Interaction with `terminalWriteDeadline` (OT-SES-944), `OT-SES-942`, and related work.**
    - `terminalWriteDeadline` (default 5 s, ceiling 30 s, reset `internal-error`) covers operation streams only; the
      control stream is never reset alone (OT-SES-202).
    - `OT-SES-942` (2 s WebSocket close-frame bound) is unchanged.
    - OpenTransport.NET#343 and OpenTransport.Dart#179 track the language gaps for OT-SES-945 (including WebSocket
      priority under **N16**, WebTransport close-capsule peer-ACK-and-CONNECT-end bound under **N19**, stream-0
      `WT_SESSION_GONE` under **N20**, and closing `internal-error` at once under **N18**).
    - Under **P148**, a client's `HELLO` and `AUTHENTICATE` belong solely to OT-SES-228 (default 10 s, ceiling 30 s,
      close `handshake-timeout`); they are not under OT-SES-945 and do not race that rule.
    - `OT-SES-021` (QUIC idle timeout) and `OT-SES-940` (WebSocket silence timer) keep counting; whichever fires first
      keeps its code (OT-SES-241).
    - `OT-SES-266`: closing `overloaded` is a close by the side itself, so it delivers nothing further.
  - **Language columns.** OpenTransport.NET: gap — [OpenTransport.NET#343](https://github.com/Objective-Holdings-Inc/OpenTransport.NET/issues/343).
    OpenTransport.Dart: gap — [OpenTransport.Dart#179](https://github.com/Objective-Holdings-Inc/OpenTransport.Dart/issues/179)
    (the browser `bufferedAmount` close is part of that gap; OpenTransport.Dart#181 does not close it alone).
- **P143, file transfers on a slow peer, and the keep-alive maximum (OT-SES-021, OT-SES-325, OT-SES-329, OT-SES-931, OT-SES-932, OT-SES-943;
  owner decisions, 2026-12-31, relayed).** Status: **decided by the owner; changed in part by P146**: the parts of a write, a frame
  that a peer which pings does not take (60 s and then the connection), and the least rate of a slow reader.
  - **L1, pause.** A WebSocket receiver whose buffer of a file stream is full stops reading the connection instead of
    resetting the stream `overloaded` (OT-SES-931). RFC 6455 has no flow control, so the TCP receive window is the only
    one, and every other stream of the socket waits. The unsolicited pong of a paused client is RFC 6455 section 5.5.3
    (a unidirectional heartbeat). Everything else of OT-SES-930 stays.
  - **L1, send buffering of file streams.** The owner's words: "file streams should probably automatically disable
    buffering for memory purposes by default and can be manually enabled on the endpoint". QUIC send buffering is off by
    default for the stream of an upload or a download on WebTransport, on both sides, and the per-endpoint override turns
    it on; other streams keep it on by default as P142 says (OT-SES-945). The rule is what taken means for each stream,
    because a stack may have one setting for a whole connection (MsQuic `SendBufferingEnabled`). With it off, a writer
    that waits for each chunk to be taken before it writes the next sends one chunk in a round trip.
  - **L2, wait.** A sender that sees only `bufferedAmount` waits for it to fall before it hands over a frame that would
    pass the budget; the close at 16 MiB stays behind the wait (OT-SES-932). The ceiling is one total: the count and the
    frames held together. So that the close is behind the wait and not beside it, the wait starts at a lower mark, half of
    the budget. This changes the browser part of P142.
  - **L4, no progress.** 60 s by default, set per operation, on a session and on REST (OT-SES-329). A client that has
    paused for a download applies it too: a server that has written the whole file has no timer left, and the pause would
    hold every other stream and the session slot. It takes the place of
    the optional deadline on an unread anonymous download in OT-SES-823. The reset is the existing `timeout`: RFC 9000
    sections 2.4 and 3.5 end a stream that way, and a blocked download has no room for a `PROBLEM`. On REST the answer is
    503 `unavailable`; RFC 9110 section 15.5.9 describes 408 for a request that did not arrive in time and does not
    require it, and 408 is not in the closed list of OT-SES-401.
  - **L7, keep-alive.** `keepAliveInterval` keeps the 10 s default and may be raised to one third of `idleTimeout`
    (OT-SES-021).
  - **Unchanged by decision.** L5: a token's expiry always ends a transfer. L8: the two ceilings stay.
  - **The write limit during a pause.** While the peer still sends pings or pongs, the 30 s of OT-SES-943 do not end the
    session, so that the no-progress timeout ends the one transfer and not every call. This changes P105 and the
    WebSocket part of P142. The exemption starts when the session is ready: only `AUTHENTICATED` and the 403
    `subject-changed` keep a flat 30 s from the decision to write (queue wait included). `REFRESH`, `REFRESHED`,
    `DRAIN`, and other post-readiness control `PROBLEM` frames keep OT-SES-945's fixed 30 s from when writing to the
    transport starts. The answering `HELLO` is the handshake deadline of OT-SES-222 (**P148**); a client's `HELLO` and
    `AUTHENTICATE` are OT-SES-228; a refusing `PROBLEM` 401 after a taken answering `HELLO` is the fixed 5 s of
    OT-SES-221 (**P148**, B2 = A).
    A message that is not whole after 30 s also ends it. A silent peer is aborted 30 s after its last ping or pong; a peer that sends pings and takes
    nothing keeps its session until the side closes it, except below, at the latest at the expiry of the credential in force plus the grace, which an accepted `REFRESH` moves.
    Five existing scenarios of `websocket.json` follow the new moment.
  - **After the no-progress timeout (owner, 2026-12-31).** When that timeout has reset a transfer whose frame is still on
    the wire, the 30 s apply to the frame again and drop the connection, pings or not. They count from the reset, and
    again from each part taken. There is no other cap: a frame that is not of such a transfer waits as before.
  - **Slow readers are spared (owner, 2026-12-31).** The connection is dropped only when nothing at all is being read; a
    client that still reads, however slowly, keeps it. So any part of a frame that the transport takes is progress for
    OT-SES-329 (download) and for the 30 s of OT-SES-943. It does not restart the silence timer of OT-SES-940: it only defers
    the close while a data frame is outstanding, and that frame taken whole gives a fresh 30 s. A frame
    taken in less than 1 s of the session clock does neither; else a vanished peer that is sent a small message every 10 s would
    never be found. The time decides and not whether the write completed at once, which differs from one runtime to
    another. The 1 s is approved (owner, 2026-12-31). A paused receiver reads on
    into whatever room there is (OT-SES-931); it used to read nothing until the whole payload fitted, up to 4 MiB. The
    flat 30 s from the decision to write stays only for `AUTHENTICATED` and the 403 `subject-changed`; other
    post-authentication control frames of OT-SES-945 keep 30 s from write start (answering `HELLO`: **P148** /
    OT-SES-222; refusing `PROBLEM` 401: **P148** / OT-SES-221's 5 s).
  - **How a server sees that something is read** (from third-party source, read 2026-12-31).
    - *WebSocket on Kestrel 10.0.0.* `ManagedWebSocket.SendAsync` copies the whole frame and gives it to its stream in one
      `WriteAsync` (`ManagedWebSocket.cs`, line 603), so its completion says nothing of a part. The rule sets parts of at most 65,536 bytes, on
      every transport, and a wait for each only on the WebSocket: on WebTransport and REST one part for each round trip would cap the
      speed of a transfer. Either of two ways shows
      parts: fragments (`endOfMessage` false), or a stream given to `WebSocket.CreateFromStream` that splits the write. A
      part completes when Kestrel's output pipe is below `MaxWriteBufferSize`, 64 KiB by default
      (`SocketTransportOptions.cs`, line 81), and that pipe empties when `Socket.SendAsync` completes
      (`SocketConnection.cs`, line 286), which is when the kernel took the bytes.
    - *WebTransport on MsQuic.* `QuicStream.WriteAsync` completes at `SEND_COMPLETE`; with send buffering off that is when
      the peer has acknowledged all bytes of that write (`docs/Streams.md`, Send Buffering), so writes in parts show parts.
      The peer's credit moves in steps: MsQuic as a receiver raises it after a quarter of its window was read
      (`QUIC_RECV_BUFFER_DRAIN_RATIO`), 16 KiB of its default 64 KiB. A stream that times out there is reset alone.
    - *REST on Kestrel.* Its own `MinResponseDataRate` (240 bytes a second, 5 s of grace) aborts a slower reader first. It
      can be changed for one request on HTTP/1.1 only (`IHttpMinResponseDataRateFeature`), else for the server. P146 corrects the first
      sentence (the server banks credit, so it rarely comes first) and decides what to do about it.
  - **The limit: a very slow reader that TCP hides (owner, 2026-12-31: accepted).** A client too slow to show progress is
    dropped like one that reads nothing. A host that expects slow clients raises `fileNoProgressTimeout`. No wire change and
    no rule for a small receive buffer. The evidence: the kernel of the reader keeps the window at zero until a
    share of its receive buffer is free (Linux 6.12, `__tcp_select_window`: a sixteenth of the buffer, and one segment), so
    the sender receives no acknowledgement of new bytes, and no API of the server can show the reading. Measured on Linux over
    loopback with segments of 1,460 bytes, longest time without a completed write (and, equal to it, without a newly acknowledged byte):

    | The peer reads | receive buffer sized by the kernel | receive buffer fixed at 64 KiB |
    | --- | --- | --- |
    | 500 bytes a second | nothing in 45 s | 17 s |
    | 5,000 bytes a second | nothing in 45 s | 19 s |
    | 50,000 bytes a second | 5.5 s | not measured |

    With a receive buffer grown to 32 MiB, a sixteenth is 2 MiB, which must be read within 60 s, about 35 KiB a second. A
    proxy between the two sides hides the reading as well. Not taken: a client that fixes a small
    receive buffer, which also limits the speed of a fast link, and a frame in which a paused client says that its
    application took bytes.
  - **Settled with it.** The no-progress timeout has no ceiling and cannot be turned off; a stalled handler counts as no
    progress; REST answers 503 and not 408; the wait of OT-SES-932 has no time limit for a frame that is not of a file,
    and begins at half of the budget, 8 MiB.
  - **Keep-alive in use.** It is also at most one third of the idle timeout that the client advertises, since RFC 9000
    section 10.1 applies the lower of the two. The 1 s minimum of the interval holds there too (accepted by the
    owner), so a client cannot ask for a PING every few milliseconds.
  - **How the keep-alive cap is met (owner, 2026-12-31): best effort.** The cap applies where the QUIC stack exposes the
    idle timeout that the peer advertises; elsewhere the interval in use stays at 10 s at most. Evidence, from the review
    and not from a capture: MsQuic 2.6.5 stores the peer's value and uses it only inside; no `QUIC_PARAM_CONN_*` of
    `src/inc/msquic.h` (lines 1047 to 1079) returns it, and `QUIC_PARAM_CONN_SETTINGS` returns the local settings.
    System.Net.Quic 10.0.0 has no property for it, and Kestrel 10.0.0 does not expose it. `KeepAliveIntervalMs` can be
    changed on a live connection, so only the reading is missing.
  - **Names.** The options are `fileNoProgressTimeout` and `fileLimits` (`maxBytes`, `maxFileBytes`, `maxTotalBytes`,
    `maxFiles`; they only lower), each set per operation.
  - **Vectors.** None: no frame or value changes.
  - **Scenarios.** `websocket.json` (`ws-file-upload-buffer-full-pauses-reading`,
    `ws-paused-upload-without-progress-is-reset`, `ws-file-download-buffer-full-pauses-reading`,
    `ws-paused-download-without-progress-is-cancelled`, `ws-pause-for-another-stream-is-not-counted`,
    `ws-paused-download-read-slowly-is-not-cancelled`, `ws-frame-not-taken-by-a-peer-that-pings-ends-at-60-s`,
    `ws-client-frame-not-taken-by-a-server-that-pings-keeps-the-session`,
    `ws-frame-not-taken-by-a-peer-that-pings-ends-at-the-close`, `ws-refresh-does-not-move-the-end-of-a-frame-not-taken`,
    `ws-frame-not-taken-by-a-peer-that-sends-only-messages-ends-at-30-s`,
    `ws-partial-message-ends-a-session-whose-frame-is-not-taken`,
    `ws-stalled-hello-write-ends-at-handshake-timeout`,
    `ws-stalled-hello-write-with-refused-authenticate-ends-at-handshake-timeout`,
    `ws-stalled-refusing-problem-write-ends-at-5-s-although-the-client-pings`,
    `ws-stalled-subject-changed-problem-ends-at-30-s-although-the-client-pings`,
    `ws-subject-changed-problem-behind-a-held-frame-ends-at-30-s`,
    `ws-held-download-ends-the-session-at-60-s`,
    `ws-refreshed-not-taken-ends-the-session-at-30-s-although-the-client-pings`, `ws-browser-total-equal-to-the-budget-is-allowed`,
    `ws-browser-total-one-byte-over-the-budget-closes-overloaded`, `ws-own-pause-is-not-counted-by-the-write-limit`,
    `ws-close-during-a-pause-reads-and-drops`,
    `ws-browser-buffered-amount-over-the-mark-waits`,
    `ws-browser-waiting-upload-takes-nothing-from-its-source`,
    `ws-browser-waiting-frames-over-the-budget-close-overloaded`,
    `ws-stalled-hello-before-version-mismatch-ends-at-handshake-timeout`,
    `ws-download-read-slowly-keeps-the-connection`,
    `ws-frame-read-slowly-by-a-silent-peer-keeps-the-session`, `ws-paused-client-reads-on-into-the-room-it-has`,
    `ws-frame-taken-whole-gives-a-silent-peer-a-fresh-30-s`, `ws-small-messages-taken-do-not-hide-a-silent-peer`,
    `ws-frames-taken-within-1-s-do-not-hide-a-silent-peer`, `ws-frame-taken-after-1-s-gives-a-silent-peer-a-fresh-30-s`,
    `ws-frame-outstanding-under-1-s-does-not-defer-the-close`),
    `operations.json` (`file-upload-without-progress-resets-timeout`, `file-upload-progress-restarts-the-timeout`,
    `file-download-without-progress-resets-timeout`, `file-download-the-client-does-not-read-resets-timeout`,
    `file-download-a-part-taken-is-progress`,
    `file-no-progress-timeout-of-one-operation`, `file-no-progress-timeout-of-zero-or-less-refused`,
    `client-no-progress-timeout-of-zero-or-less-refused`, `file-limits-lowered-by-the-server`,
    `file-limits-above-the-catalog-refused`,
    `file-download-send-buffering-is-off-by-default`, `file-download-send-buffering-turned-on-for-the-endpoint`,
    `file-upload-send-buffering-is-off-by-default`), `rest.json` (`rest-file-upload-without-progress-is-503`,
    `rest-file-download-without-progress-is-aborted`, `rest-download-read-slowly-is-not-aborted`, `rest-anonymous-download-the-client-does-not-read-is-aborted`) and
    `session.json` (`keep-alive-interval-is-capped-by-the-idle-timeout-of-the-client`,
    `keep-alive-interval-cap-keeps-the-1-s-minimum`,
    `keep-alive-interval-in-use-without-the-timeout-of-the-client`, `keep-alive-interval-is-not-capped-by-an-idle-timeout-of-0`,
    `keep-alive-interval-default-stays-with-a-raised-idle-timeout`,
    `keep-alive-interval-at-a-third-of-the-idle-timeout-accepted`,
    `keep-alive-interval-above-a-third-of-the-idle-timeout-refused`). `session.catalog.json` gains `Archive` and `Fetch`,
    two file operations large enough to fill the per-stream cap.
  - **Language columns.** OpenTransport.NET: gap — [OpenTransport.NET#356](https://github.com/Objective-Holdings-Inc/OpenTransport.NET/issues/356).
    OpenTransport.Dart: gap — [OpenTransport.Dart#184](https://github.com/Objective-Holdings-Inc/OpenTransport.Dart/issues/184).
- **P144, the wire forms of a file (OT-SES-113, 114, 335, 336 and 814 to 816; owner decisions of 2026-12-31, relayed, quoted in
  C36 of `DESIGN-LOCK.md`).** Status: **decided by the owner; the points under "Left open" are not**.
  The minimum upload rate holds for a call with a token too since P146.
  - **Session.** `DATA` has the code `15`, the first free one after the operation frames; no frame used it, and the
    refusal vector of an unknown type that held it moves to `16`. On a JSON session it saves the third that base64 adds,
    and on both codecs the decoding of a value for every chunk. A union's tags are the ranks of its case ids
    (OT-WIRE-530), so `head` alone could not keep its tag 1: it is a plain object, like the other protocol objects.
  - **REST.** RFC 9110 gives a raw body its `Content-Type` and `Content-Length`, RFC 7578 gives properties and files one
    body. RFC 6266 defines `Content-Disposition` for responses, and nothing defines it for a request, so OT-SES-815
    gives it the form of OT-SES-821. RFC 7578 section 4.8 allows a part no length, so a file of a `multipart/form-data`
    body has no known length at the handler, while the same file on a session has one.
  - **Fastest path.** The form follows from `request` and `maxFiles`, which OT-CAT-100 freezes within a major, so a
    generator writes one path for each operation and a route never changes its form in a minor.
  - **Cross-origin.** `Content-Disposition` is no safelisted request header of a browser, so a preflight of a raw upload
    allows it (OT-SES-832).
  - **Added at review, accepted by the owner on 2026-12-31 (relayed).** Each closes a gap that the review of the draft named.
    - The limits of a multipart body. 16 header fields and 16,384 bytes for one part are the defaults of `MultipartReader`
      of ASP.NET Core (`DefaultHeadersCountLimit`, `DefaultHeadersLengthLimit`), and that reader holds the preamble, the
      epilogue and a delimiter line to the same 16,384 bytes and to 100 bytes (from-third-party-text). RFC 2046 has a
      receiver ignore a preamble and an epilogue and accept padding, so they are capped and not refused.
    - A `Content-Encoding` on an upload is refused, and so is a `Content-Transfer-Encoding` that would change the bytes.
    - A repeated `Content-Disposition`, `Content-Type`, `Content-Transfer-Encoding`, `name` or `filename` is refused, and
      the first `"` ends a quoted string. A folded header field and whitespace before the colon are refused, and an unknown
      parameter of `Content-Disposition` is ignored.
    - The window of OT-SES-335 starts at 131,072 bytes and may grow as the connection allows. The start is the default
      ideal send buffer of MsQuic (`QUIC_DEFAULT_IDEAL_SEND_BUFFER_SIZE`, `0x20000`, from-third-party-text), the amount
      that stack asks an application to keep in flight with send buffering off, and MsQuic reports a larger one as the path
      allows. A window that stays there holds a file to about 2.6 MB/s at a round trip of 50 ms. The wire does
      not show the window of one stream, so that has no scenario.
    - All `DATA` in flight on a session stays within half of its byte budget, the mark that OT-SES-932 already sets for
      a browser. Without it a full window left no room, and the next ordinary frame closed the session `overloaded`.
      `file-download-window-leaves-room-for-an-ordinary-call` tests it on two streams.
    - A chunk that does not fit the half is split. An exception for one larger `DATA` would not do: a `DATA` larger than
      the whole budget could still never be sent. `file-download-chunk-larger-than-the-budget-is-split` tests it.
  - **The minimum rate of an anonymous upload (OT-SES-336, accepted by the owner on 2026-12-31, relayed).** Any byte of a
    file is progress (OT-SES-329), so without it an anonymous upload of a few bytes a minute lasts until its expiry, an hour by
    default (OT-SES-226, OT-SES-824). 240 bytes in
    a second after 5 s is Kestrel's default for a request body (`KestrelServerLimits.MinRequestBodyDataRate`, 10.0.0,
    from-third-party-text). Confirmed by the owner on 2026-12-31 (relayed): the names `MinimumUploadRate` and
    `MinimumUploadRateAfter`, written `minimumUploadRate` and `minimumUploadRateAfter` here; that nothing turns the rule off
    for an anonymous upload; and its scope. Choices of this text: the rule holds on
    an anonymous session too; the answer is the one of OT-SES-329, where Kestrel ends the connection; each upload is judged
    by itself, where Kestrel adds up the bodies of an HTTP/2 connection; a server judges at least once in every second, the
    interval of Kestrel's timer; and there is no value that turns the rule off, where Kestrel has one.
  - **The window of 20 s (approved by the owner on 2026-12-31, relayed: fixed, first judged at 5 s).** The owner refused the average from the start on 2026-12-31 (relayed),
    because a fast start could be banked: 1 MiB at once stayed above the rate for about 73 minutes. The rate has to be
    measured over a recent time window. What other servers do (from-third-party-text):
    - Kestrel 10.0.0 has no window. [`TimeoutControl.CheckForReadDataRateTimeout`](https://github.com/dotnet/aspnetcore/blob/v10.0.0/src/Servers/Kestrel/Core/src/Internal/Infrastructure/TimeoutControl.cs#L75-L141)
      divides all bytes read by all time spent waiting, from the start of the body, on a timer of 1 s, so it banks a fast
      start. Kestrel's own limit is therefore no implementation of this rule.
    - Apache httpd 2.4.66 has no window either. [`mod_reqtimeout`](https://httpd.apache.org/docs/2.4/mod/mod_reqtimeout.html)
      gives a body 20 s and 1 s more for every 500 bytes (`body=20,MinRate=500`) with no upper limit, so it banks too.
    - nginx has no rate: [`client_body_timeout`](https://nginx.org/en/docs/http/ngx_http_core_module.html#client_body_timeout),
      60 s, limits the time between two reads, as OT-SES-329 does.

    20 s is what Apache lets a body wait before any byte must have come. It also outlasts a short loss of the network: the
    retransmission timer of TCP starts at 1 s and doubles (RFC 6298 sections 2 and 5.5), so a sender tries again about 1,
    3, 7 and 15 s after the loss. A window of 5 s would end an upload that comes back at the 7 s try, and one of 30 s or more
    would add little, as the next try is at 31 s. The window is not an option, so it needs no public name. An upload
    that never was fast still ends after 5 s, because the window is then all the time counted.
  - **Decided by the owner on 2026-12-31 (relayed).** A part with `filename*` is refused, the strict reading of RFC 7578,
    and a `filename` that is no quoted string stays refused. `maxFiles` 1 is one file, and more is a collection. The parts
    are named `request`, `file` and `files`. The stock multipart writer of .NET (`MultipartFormDataContent`) sends
    `filename*` and an unquoted `filename`, as the review reports, so a client on it writes the header field itself.
  - **File names outside ASCII.** A part holds the UTF-8 bytes of the name in `filename`. A raw upload and a download are no
    `multipart/form-data`, so RFC 7578 does not reach them: their `Content-Disposition` is a field of HTTP, whose one
    standard form for such a name is the `filename*` of RFC 6266 and RFC 8187. The owner confirmed on 2026-12-31 (relayed) that it
    stays there and is refused only in a part.
  - **Accepted as drafted by the owner on 2026-12-31 (relayed).** A name in a part that holds the three characters `%22` is
    read back with a `"`, as browsers write it. Any byte of a file in a REST upload is progress (OT-SES-329).
  - **`minimumUploadRateAfter` is at most 60 s, and a larger value is refused before serving (decided by the owner on
    2026-12-31, relayed).** Without a ceiling a very large value turns the
    rule off, which the owner excluded. 60 s is also
    the default of the no-progress timeout (OT-SES-329). `minimumUploadRate` has no ceiling, because a high value only makes the rule stricter.
  - **A `filename` on the `request` part is ignored (decided by the owner on 2026-12-31, relayed).** A page sets the `Content-Type` of
    a part only with a `Blob`, and the browser then writes `filename="blob"` (WHATWG HTML, "create an entry": a `Blob` that is no
    `File` becomes one named `blob`, from-third-party-text). The `request` is a value and has no name, so the
    parameter means nothing there. A client of ours writes none, and `filename*` stays refused in every part.
  - **Clear detail codes from day one (decided by the owner on 2026-12-31, relayed).** Where no standard code exists,
    each refusal condition carries its own `detail` code instead of reusing `file-order`, `missing-end`, `syntax`,
    `file-name`, `file-count`, `file-length` or `file-chunk`: 400 `invalid-data` uses `data-before-head`, `unknown-part`,
    `request-not-first`, `missing-request`, `repeated-request`, `missing-close-delimiter`, `missing-content-disposition`,
    `missing-part-name`, `repeated-part-header`, `repeated-part-parameter`, `unquoted-part-parameter`,
    `extended-file-name`, `malformed-part-header`, `malformed-delimiter`, `invalid-utf8`, `non-canonical-text`,
    `file-name-length`, `file-name-character`, `file-name-reserved`, `malformed-content-disposition`,
    `repeated-content-disposition`, `too-many-files`, `too-few-files`, `file-too-short`, `file-too-long`,
    `negative-length` and `empty-data`; 413 `payload-too-large` uses `file-too-large`, `files-too-large`,
    `part-headers-too-large`, `preamble-too-large`, `epilogue-too-large` and `delimiter-too-long`. Protocol-wide HTTP
    status alignment (415, 406, 408) is deferred to [issue #157](https://github.com/Objective-Holdings-Inc/OpenTransport/issues/157),
    and moving machine-readable reason codes out of RFC 9457 `detail` to
    [issue #158](https://github.com/Objective-Holdings-Inc/OpenTransport/issues/158).
  - **Vectors.** `session.json`: goldens and refusals of `DATA` and of the untagged `head`; the cases of `chunk` are gone.
  - **Scenarios.** `framing.json` (`data-outside-a-file-direction`), `operations.json`
    (`file-upload-anonymous-below-the-minimum-rate-resets-timeout`,
    `file-upload-anonymous-fast-start-then-trickle-ends`, `file-upload-anonymous-short-stalls-inside-the-window`,
    `file-upload-anonymous-bytes-of-an-unfinished-frame-count`, `anonymous-upload-rate-of-zero-or-less-refused`,
    `anonymous-upload-rate-judged-later-than-60-s-refused`, `file-upload-anonymous-judged-after-its-handler-returned`,
    `file-download-window-leaves-room-for-an-ordinary-call`, `file-download-chunk-larger-than-the-budget-is-split`,
    `file-upload-data-before-the-request`, `file-upload-one-file-with-a-request`, `file-upload-source-stays-open`), `rest.json` (`rest-file-upload`,
    `rest-file-upload-refusals`, `rest-file-upload-request-part-refusals`, `rest-file-upload-one-file-with-a-request`,
    `rest-file-upload-part-headers`, `rest-file-upload-raw`, `rest-file-upload-raw-without-name-or-length`,
    `rest-file-upload-raw-refusals`, `rest-file-upload-raw-cors`, `rest-file-upload-multipart-at-the-limits`,
    `rest-file-upload-multipart-over-the-limits`, `rest-file-upload-boundary-refusals`, `rest-file-upload-encodings`,
    `rest-file-upload-ambiguous-part-headers`, `rest-file-upload-folded-part-header`,
    `rest-file-upload-space-before-the-colon`, `rest-file-upload-unknown-disposition-parameter`,
    `rest-file-upload-request-part-with-a-filename`, `rest-file-upload-unquoted-parameters`, `rest-file-upload-name-that-is-not-utf-8`,
    `rest-file-upload-client-writes-a-name-outside-ascii`, `rest-file-upload-raw-client-writes-a-name-outside-ascii`,
    `rest-file-download-name-outside-ascii`, `rest-file-download-client-reads-a-name-outside-ascii`,
    `rest-file-download-client-refuses-a-malformed-name`, `rest-anonymous-upload-below-the-minimum-rate-is-503`,
    `rest-anonymous-upload-fast-start-is-no-credit`, `rest-anonymous-upload-window-stands-still-while-the-handler-waits`,
    `rest-anonymous-upload-rate-before-the-window-is-full`, `rest-anonymous-upload-rate-of-one-operation`,
    `rest-anonymous-upload-waiting-for-its-handler-is-not-judged`, `rest-anonymous-upload-judged-after-its-handler-reads-on`,
    `rest-anonymous-upload-judged-after-its-handler-returned`, `rest-upload-with-a-token-keeps-the-minimum-rate`), `websocket.json`
    (`ws-anonymous-upload-bytes-of-an-unfinished-message-count`, `ws-anonymous-upload-pause-for-another-stream-is-not-judged`,
    `ws-anonymous-upload-window-stands-still-in-a-pause`), and every file scenario that held a `chunk`.
    `session.catalog.json` gains `Depot`, `Drop`, `Inbox` and `Stamp`.
  - **Language columns.** OpenTransport.NET: gap — [OpenTransport.NET#357](https://github.com/Objective-Holdings-Inc/OpenTransport.NET/issues/357).
    OpenTransport.Dart: gap — [OpenTransport.Dart#185](https://github.com/Objective-Holdings-Inc/OpenTransport.Dart/issues/185).
- **P145, a deadline for a message that the peer does not take (OT-SES-946).** Status: **decided by the owner
  (2026-12-31, relayed)**: 60 s by default with another value for an operation, the name `messageWriteDeadline`, and the
  end of that stream alone. It is a limit on the time without progress and not on a whole `MESSAGE`: any part taken starts
  it again, with the meaning of OT-SES-329 and OT-SES-943 (P143). **P146** adds a minimum rate, and ends the connection
  when the frame on the wire of a WebSocket is not taken.
  - **Why.** OT-SES-943 no longer ends a session whose peer sends pings (P143), and OT-SES-944 bounds only terminal
    frames, so a handler that waits to write a `MESSAGE` had no bound short of the session's end.
  - **The standards name the risk and give no number.** RFC 9000 section 21.6: a peer can open flow-control windows
    gradually to hold a connection, and deployments SHOULD mitigate it, for example with a minimum transfer speed. RFC
    9113 section 10.5: a peer can give credit at the HTTP/2 layer and withhold it at the TCP layer.
  - **Implementations** (from third-party source, read 2026-12-31):

    | Implementation | Default | What ends |
    | --- | --- | --- |
    | SignalR, `TransportSendTimeout` (ASP.NET Core 10.0.0, `HttpConnectionDispatcherOptions.cs`) | 10 s for one send | the connection |
    | Kestrel, `MinResponseDataRate` (10.0.0, `KestrelServerLimits.cs`), used by its HTTP/2 and HTTP/3 writers | 240 bytes a second, with 5 s of grace for each write; none on upgraded connections such as a WebSocket | the connection |
    | nginx, `send_timeout` | 60 s between two writes | the connection |
    | Envoy, `stream_idle_timeout` (`http_connection_manager.proto`) | 5 min without an event on the stream | the stream |
    | Go `net/http`, `Server.WriteTimeout` | none | |
    | grpc-go, `ServerStream.SendMsg` (`stream.go`) | none of its own: it blocks until there is flow control or the stream ends; the caller's deadline or the keep-alive ends it | the stream or the connection |

  - **Why 60 s and not 10 s.** SignalR ends the connection and has no pause. Here a client may pause the whole
    WebSocket for a file for 60 s without progress, and longer when it reads slowly (OT-SES-931, OT-SES-329). A shorter
    deadline would reset the other streams of an honest client in more of these pauses; 60 s does not spare them in all. Not taken: 10 s as SignalR, 30 s as the write limit of OT-SES-943.
  - **With OT-SES-944.** The 5 s of a terminal frame start only when the `MESSAGE` before it was taken. Else the `END` that
    follows a unary answer at once would end the stream after 5 s and the 60 s would never apply.
  - **Every write of a REST response (owner, 2026-12-31).** The same 60 s, and the same value per operation, bound a unary, a
    `client-stream` and a `file-upload` response, a problem, and the final `END` or `PROBLEM` of a `server-stream`. Before,
    an untaken response to a call without a token had no end. The file of a download keeps OT-SES-329 and its own option.
  - **Accepted, then replaced by P146 (owner, 2026-12-31): a peer just inside each deadline.** A peer that takes one `MESSAGE`, or a part of one,
    shortly before each deadline passes keeps its stream and its slot for as long as there are messages, on a session until the credential
    ends. No total limit is added.
  - **Decided in P146: a minimum rate of the HTTP stack.** Kestrel aborts a REST response that is read at less than 240 bytes
    a second after 5 s of grace (`MinResponseDataRate`), so there a slow reader is not spared as OT-SES-329 and this rule
    say. Off, only our deadlines end it. It can be off for one request on HTTP/1.1 and only for the whole server on
    HTTP/2 and HTTP/3. The choice: a server MUST turn such a rate off; or the host decides, and the rule says that slow
    REST readers may be cut off earlier.
  - **An anonymous call ends too (owner, 2026-12-31).** An anonymous stream ends after the maximum credential lifetime, one
    hour by default, plus the grace, identically on WebTransport, WebSocket and REST. A session already did (OT-SES-226). On
    REST a call without a token had no expiry, so a client that took a little within each deadline could hold it for ever; it
    now ends as a call whose token expired does (OT-SES-823, OT-SES-824), for every shape. On a session the hour is
    that of the session, so a stream that is opened later in it is shorter. Scenarios `anonymous-session-ends-at-the-maximum-lifetime`,
    `rest-anonymous-server-stream-ends-at-the-maximum-lifetime`, `rest-anonymous-unary-ends-at-the-maximum-lifetime`,
    `rest-anonymous-download-ends-at-the-maximum-lifetime`.
  - **What it asks of a link.** A `MESSAGE` that is being taken needs only that some part of it is taken in each 60 s. One that
    waits on a WebSocket behind frames of other streams has no part taken meanwhile: with the whole budget of 16 MiB
    ahead of it (OT-SES-930), those must be taken in 60 s, about 280 KiB a second. A host that serves slower links raises
    the deadline of the operation.
  - **Why the stream and not the connection.** The slot and the handler are what is held, and OT-SES-329 ends a file in
    the same way. P146 ends the connection too when the frame on the wire of a
    WebSocket is the one not taken, because it holds up every other stream.
  - **Name.** `messageWriteDeadline`, after `terminalWriteDeadline`. Not taken: `messageSendTimeout`,
    `messageNoProgressTimeout`.
  - **Vectors.** None: no frame or value changes.
  - **Scenarios.** `operations.json` (`stream-message-not-taken-resets-timeout`,
    `stream-message-not-taken-resets-although-the-handler-goes-on`, `unary-answer-not-taken-resets-timeout-at-60-s`, `message-write-deadline-of-one-operation`,
    `message-write-deadline-of-zero-or-less-refused`), `websocket.json` (`ws-stream-message-not-taken-ends-the-session`,
    `ws-stream-message-behind-a-held-frame-resets-timeout`, `ws-stream-that-moves-slowly-is-not-reset`) and `rest.json`
    (`rest-server-stream-message-not-taken-is-aborted`, `rest-anonymous-unary-response-not-taken-is-aborted`,
    `rest-server-stream-final-frame-not-taken-is-aborted`, `rest-unary-response-read-slowly-is-not-aborted`), and for the parts
    `ws-stream-message-read-slowly-is-not-reset` and `stream-message-a-part-taken-starts-the-deadline-again`.
  - **Language columns.** OpenTransport.NET: gap — [OpenTransport.NET#356](https://github.com/Objective-Holdings-Inc/OpenTransport.NET/issues/356).
    OpenTransport.Dart: gap — [OpenTransport.Dart#184](https://github.com/Objective-Holdings-Inc/OpenTransport.Dart/issues/184).
- **P146, one default and one setting for every limit (OT-SES-005, 021, 227, 261, 329, 336, 355, 510, 835, 931, 940, 943, 945, 946, 947
  and 952; owner decisions, 2026-12-31, relayed).** Status: **decided by the owner**.
  - **The rule, in the owner's words.** "The defaults should be identiical for webtransport, websocket and rest across
    the board and settings should be for all 3 with overrides allowed on each but not necessary because it should just
    behave identically." So OT-SES-952: one object `openTransportLimits` with the optional members `webTransport`,
    `webSocket` and `rest`; the value of an operation goes first, then the override of the transport, the shared value and
    the default. The names `minimumResponseRate`, `minimumResponseRateAfter`, `credentialValidationDeadline`,
    `messageLimit` and `clientStreamLimit` are approved too.
  - **What the peer takes: 240 bytes in a second, 5 s (OT-SES-947).** The formula is the one of a widely used HTTP
    server (Kestrel 11.0.0, `TimeoutControl.cs`, lines 284 to 310), with two changes. It banks credit without an end, so a
    client that took 100 MiB quickly may then stall for about 5 days; here at most 273 s are in hand, which is 65,536 bytes at
    240 bytes in a second. And our own meter runs on all three transports, so that they end the same peer at the same time.
    Parts are 14,400 bytes, 60 s at the rate, in place of 65,536: a peer at exactly the rate would need 273 s for a larger one and
    would be ended at 60 s as one that takes nothing.
  - **The floor goes before "any part taken is progress".** The owner had accepted a peer that takes a little just inside
    each deadline (P145); that is withdrawn. A part still starts the 60 s of OT-SES-329, 943 and 946 again.
  - **A WebSocket peer that pings and does not read loses the connection after 60 s (OT-SES-943),** as REST does. It replaces the
    exemption for a peer that pings (P143), the 30 s after a no-progress reset, and the end at the expiry that a `REFRESH`
    moved. A client in a pause has 60 s in which its application must take something. A client keeps no such limit against
    a server that pings, as it has none on WebTransport.
  - **What a client sends (OT-SES-336, OT-SES-510).** The minimum upload rate holds for a call with a token too. The 30 s
    for one started frame cut off a message of 4 MiB below about 140 KB in a second; the same rate takes its place, for a REST body too. A second limit of
    60 s without any byte is not needed: the rate is judged at 60 s at the latest and a frame of which nothing arrives is
    below any rate. The time between two frames stays unlimited.
  - **Silence on the WebSocket (OT-SES-940).** `keepAliveInterval` (10 s, was 15 s) and `idleTimeout` replace
    `webSocketPingInterval` and the fixed 30 s. Any byte received now counts, as any QUIC packet does. Else the new rule for a
    slow message would be worth nothing: no pong can pass inside a message without fragments, so 4 MiB at 50 KB in a second, 84 s, would
    end as silence. A started message that never ends is bounded by the rate and then by one `idleTimeout`, also on a
    stream that was reset before for another reason: else such a message would block the connection until the expiry.
  - **What a client receives (OT-SES-510, OT-SES-940, OT-SES-947).** A client judges every started frame that it
    receives on a session (other than handshake frames, which keep OT-SES-222 and OT-SES-228) as OT-SES-947 does, using
    `minimumResponseRate` and `minimumResponseRateAfter` in its own limits (14,400-byte parts of frame header + payload
    excluding the WebSocket stream id, `due` formula counted within the frame with up to 273 s in hand; `now` is the
    frame's first byte for part 1 — on the WebSocket, the first byte of the WebSocket message, as for started frames at
    the server — and the previous part's last byte for each subsequent part, excluding client pause
    time), plus 60 s without a completed 14,400-byte part (`fileNoProgressTimeout` for a download,
    `messageWriteDeadline` otherwise, counted from the frame's first byte — on the WebSocket, the first byte of the
    WebSocket message — and restarted only when a 14,400-byte part
    completes, never on individual bytes; client pause not counted). This supersedes audit D3's literal upload-rate
    wording on the client: applying the 20 s upload window with no credit would cancel calls that the server deliberately
    spares (owner decision, 2026-12-31, relayed).
  - **A slower client than the defaults.** Both sides must adjust: the server lowers `minimumResponseRate` and raises
    `minimumResponseRateAfter` along with `messageWriteDeadline` or `fileNoProgressTimeout`, and the client lowers its
    own `minimumResponseRate` and raises its own `minimumResponseRateAfter` (and its no-progress deadline) too, because
    whichever side's limit is reached first ends the call.
  - **One `credentialValidationDeadline` (OT-SES-227, 261, 835),** 10 s from the call of the validator at all three moments. It
    replaces `refreshValidationDeadline` and, for `AUTHENTICATE`, the rest of the 10 s of OT-SES-222.
  - **`clientStreamLimit`, 64 MiB on all three (OT-SES-355).** It was an option of one REST host only.
  - **The QUIC stack's own limit for unacknowledged data (OT-SES-021).** MsQuic 2.6.5 ends a connection after
    `DisconnectTimeoutMs`, 16 s by default, so before the 30 s of `idleTimeout`. It admits at most 600,000 ms (`quicdef.h`, lines 315 to 321;
    `settings.c`, lines 496 to 503), hence "or the highest value the stack admits".
  - **The minimum rates of an HTTP stack.** Kestrel has one for requests and one for responses, 240 bytes in a second
    with 5 s, from source, not run. The one for a request body can be turned off for each request on every HTTP version
    (`IHttpMinRequestBodyDataRateFeature.MinDataRate = null`); the one for a response only on HTTP/1.1 (`IHttpMinResponseDataRateFeature`), and
    for the whole server on HTTP/2 and HTTP/3. The owner decided that setup does not turn off the server-wide one: it would leave the other
    endpoints of the host without it. It rarely comes first, because it banks credit and waits only once about 64 KiB
    are buffered. The documentation of Kestrel says that upgraded connections are exempt, and P145 repeats it. In the source the
    upgraded stream writes through the same timed path, so an implementation turns the rate off before the
    upgrade and tests it.
  - **Exceptions, approved.** Send buffering off for files is WebTransport's alone; the close at 16 MiB of a browser is
    the WebSocket's alone; the wait for the header fields of a REST request is the host's. The table of section 12.1 holds these and
    the differences that the transports make themselves.
  - **Decided on the draft (owner, 2026-12-31, relayed).**
    - *A write that is not taken at all ends at 60 s and not at 5 s.* The least time of a small part is 5 s, and the decision says that a
      client taking nothing is dropped at 60 s. So a part is judged when it is taken, and one never taken is left to the 60 s. The other reading
      ends every small message after 5 s.
    - *A frame of the control stream has 30 s on the WebSocket too, whatever pings come*, as on WebTransport (OT-SES-945). The other reading
      gives it the 60 s of other frames there.
    - *`minimumResponseRateAfter` is at most 60 s*, as the owner decided for the upload (P144).
    - *A request that never comes.* A session call with a single request that opens and does not send it is cut off by
      the minimum rate, as a REST body is (OT-SES-510). The time runs to the `END` and not only to the `MESSAGE`,
      because the handler waits for the `END` (OT-SES-321) and a call without a request message has nothing else to send.
    - *The 10 minutes of MsQuic are accepted and documented.* With an `idleTimeout` above 600 s, a connection whose data is not
      acknowledged ends at 600 s (OT-SES-021).
    - *Client judgement of received frames uses OT-SES-947, not the 20 s upload window.* This supersedes audit D3's
      literal upload-rate wording on the client; the client uses `minimumResponseRate`, `minimumResponseRateAfter` and
      60 s without progress (`fileNoProgressTimeout` / `messageWriteDeadline`), with its own pause not counted
      (OT-SES-510).
    - *WebSocket: receiving another stream's message does not count against a waiting call.* On the WebSocket, time in
      which a message of another open stream is arriving (never a reset or over stream) is tentatively not counted
      toward a `file-upload` (OT-SES-336) or a waiting single request (OT-SES-510), capped at `n / minimumUploadRate`
      per message; the tentative exclusion ends and settles when the message finishes or when its stream is reset before
      the message finishes, whichever comes first, charging `max(0, elapsed - n / minimumUploadRate)` computed from the
      `elapsed` time and `n` bytes accumulated while the stream was open.
    - *Quiet REST `client-stream`: 60 s without progress.* Because REST has no keep-alive pings, a REST `client-stream`
      whose request body yields no bytes for 60 s (while the server waits for the client) ends 503 `unavailable`
      (OT-SES-510).
  - **Vectors.** None: no frame or value changes.
  - **Scenarios.** Rates: `frame-below-the-minimum-rate-resets-timeout`, `message-of-4-mb-at-50-kb-a-second-is-read`,
    `ws-frame-below-the-minimum-rate-is-reset-and-then-ends-the-session`, `rest-body-below-the-minimum-rate-is-503`,
    `request-that-never-comes-resets-timeout`, `request-without-its-end-resets-timeout`, `duplex-that-sends-nothing-is-not-judged`,
    `rest-body-of-4-mb-at-50-kb-a-second-is-read`, `file-upload-with-a-token-below-the-minimum-rate-resets-timeout`,
    `rest-upload-with-a-token-keeps-the-minimum-rate`, `response-below-the-minimum-rate-resets-timeout`,
    `response-at-the-minimum-rate-goes-on`, `file-download-below-the-minimum-rate-resets-timeout`, `response-rate-of-one-operation`,
    `rest-response-below-the-minimum-rate-is-aborted`, `rest-response-at-the-minimum-rate-goes-on`,
    `ws-response-rate-credit-is-capped`, `ws-frame-below-the-minimum-rate-ends-the-session`, `minimum-response-rate-bounds`. Silence:
    `server-keep-alive`, `ws-silence-timer-is-the-idle-timeout`, `ws-keep-alive-interval-in-use-is-10-s-at-most`,
    `ws-partial-open-is-reset-and-then-ends-the-session`. Not taken: `ws-frame-not-taken-by-a-peer-that-pings-ends-at-60-s`,
    `ws-held-download-ends-the-session-at-60-s`, `ws-stream-message-not-taken-ends-the-session`,
    `ws-refresh-does-not-move-the-end-of-a-frame-not-taken`,
    `ws-refreshed-not-taken-ends-the-session-at-30-s-although-the-client-pings`. Validation:
    `handshake-validation-deadline-counts-from-the-validator`, `handshake-validation-deadline-configured`,
    `refresh-validation-deadline-configured`, `rest-credential-validation-deadline-configured`,
    `credential-validation-deadline-bounds`. Sizes and sessions: `client-stream-at-its-limit`, `client-stream-over-its-limit`,
    `rest-client-stream-at-its-limit`, `rest-client-stream-over-its-limit`, `message-and-client-stream-limit-bounds`,
    `session-cap-counts-both-transports`. Overrides: `limit-override-on-the-websocket`,
    `limit-override-of-another-transport-changes-nothing`, `rest-limit-override`, `limit-override-out-of-bounds-refused`.
    Added at the review: `ws-partial-message-on-a-reset-stream-ends-the-session`,
    `ws-message-on-a-reset-stream-above-the-minimum-rate-is-read`,
    `ws-control-frame-below-the-minimum-rate-closes-the-session`,
    `ws-message-write-deadline-of-one-operation-ends-the-session`,
    `ws-file-no-progress-timeout-of-one-operation-ends-the-session`,
    `ws-frame-that-recovers-after-the-rate-reset-keeps-the-session`,
    `ws-client-frame-below-the-minimum-rate-is-cancelled-and-then-ends-the-session`,
    `client-frame-below-the-minimum-rate-is-cancelled`, `client-frame-of-4-mb-at-50-kb-a-second-is-read`,
    `client-trickled-bytes-do-not-restart-no-progress-deadline`,
    `client-download-data-below-the-minimum-rate-is-cancelled`,
    `client-frame-with-lowered-minimum-response-rate-is-read`,
    `client-partial-hello-ends-handshake-timeout`, `client-slow-hello-completes-handshake`,
    `client-minimum-response-rate-bounds`, `ws-other-stream-message-does-not-count-against-waiting-call`,
    `ws-trickled-short-messages-on-another-stream-do-not-pause-waiting-call`,
    `rest-client-stream-quiet-for-60-s-is-503`,
    `control-frame-below-the-minimum-rate-closes-the-session`,
    `client-control-frame-below-the-minimum-rate-closes-the-session`, `limit-override-judged-on-the-values-in-force`.
    No scenario shows the unacknowledged-data limit of a QUIC stack: it is a setting below this protocol, and a test of the
    language repository proves it.
  - **Language columns.** OpenTransport.NET: gap — [OpenTransport.NET#359](https://github.com/Objective-Holdings-Inc/OpenTransport.NET/issues/359).
    OpenTransport.Dart: gap — [OpenTransport.Dart#186](https://github.com/Objective-Holdings-Inc/OpenTransport.Dart/issues/186).
    The transport library below OpenTransport.NET: gap — [OpenTransport.Quic#80](https://github.com/Objective-Holdings-Inc/OpenTransport.Quic/issues/80).

- **P147, a REST request timeout (OT-SES-825, OT-SES-826; owner ruling Q1 = A, Q2 = A, L3 = Y).** Status: **decided by the
  owner**. A REST call may end at a configured `requestTimeout` counted from request acceptance with no grace of
  OT-SES-225: before the status the answer is 503 `unavailable` with `detail` null, `Cache-Control: no-store` and no
  `WWW-Authenticate` (plus `Referrer-Policy: no-referrer` on a `file-download`, OT-SES-834); after a 200 a
  `server-stream` ends with a `PROBLEM` 503 (`detail` null) and a `file-download` is aborted as OT-SES-824 ends one.
  The second window is `terminalWriteDeadline`. A service-wide value covers `unary` only; other shapes take an
  operation value only and never fall back to the service-wide or transport override (OT-SES-826, OT-SES-952). When the
  timeout passes during OT-SES-835 credential validation it wins over that rule's 500; during OT-SES-317 it cancels the
  check and answers 503 at once. Whichever of the request timeout, expiry plus grace, or revocation triggers first
  decides and starts `terminalWriteDeadline`; a later trigger neither changes the answer nor restarts that deadline.
  - **Vectors.** None: no frame or value changes.
  - **Scenarios.** Construction: `rest-request-timeout-zero-refused`, `rest-request-timeout-negative-refused`,
    `rest-request-timeout-above-the-ceiling-refused`, `rest-request-timeout-at-the-ceiling-accepted`,
    `rest-request-timeout-infinite-accepted`, `rest-request-timeout-per-operation-zero-refused`. Behaviour:
    `rest-unary-request-timeout-is-503`, `rest-anonymous-unary-request-timeout-is-503`,
    `rest-unary-request-timeout-503-not-taken-is-aborted`, `rest-service-wide-request-timeout-skips-server-stream`,
    `rest-service-wide-request-timeout-skips-file-download`, `rest-service-wide-request-timeout-skips-client-stream`,
    `rest-service-wide-request-timeout-skips-file-upload`, `rest-operation-request-timeout-ends-server-stream`,
    `rest-operation-request-timeout-ends-file-download`, `rest-operation-request-timeout-ends-client-stream`,
    `rest-operation-request-timeout-ends-file-upload`, `rest-operation-request-timeout-replaces-service-wide`,
    `rest-server-stream-request-timeout-after-200-is-problem-503`,
    `rest-file-download-request-timeout-after-200-is-aborted`,
    `rest-unary-late-result-after-request-timeout-is-503`,
    `rest-unary-stalled-handler-request-timeout-503-not-taken-is-aborted`,
    `rest-request-timeout-during-credential-validation-is-503`,
    `rest-request-timeout-during-rate-limit-check-is-503`.
  - **Language columns.** OpenTransport.NET: gap — [OpenTransport.NET#261](https://github.com/Objective-Holdings-Inc/OpenTransport.NET/issues/261)
    / [PR #317](https://github.com/Objective-Holdings-Inc/OpenTransport.NET/pull/317). OpenTransport.Dart: N/A — no REST
    server.

- **P148, pre-auth `HELLO` write bounded by the handshake deadline (OT-SES-211, OT-SES-221, OT-SES-222, OT-SES-945;
  owner ruling, 2027-01-01, issue 159; Round-2 owner ruling B2 = A, 2027-01-01 10:01 ET).** Status: **decided by the
  owner**. A stalled pre-authentication answering `HELLO` (including when a refused `AUTHENTICATE` waits for that write
  under OT-SES-211) is bounded by the 10 s handshake deadline of OT-SES-222 and closes `handshake-timeout`, tearing down
  the transport when withheld credit keeps the close from going. `OT-SES-945`'s 30 s control-stream write bound is
  strictly post-authentication only: `AUTHENTICATED`, `REFRESH`, `REFRESHED`, a control `PROBLEM` after readiness
  (including `PROBLEM` 403 `subject-changed`), and `DRAIN`. A client's `HELLO` and `AUTHENTICATE` are OT-SES-228, not
  OT-SES-945. A refusing `PROBLEM` 401 after a taken answering `HELLO` is a fixed 5 s from write start (OT-SES-221; no
  option; close `overloaded`). Narrows P142 for the answering `HELLO` and for that refusing `PROBLEM` 401.
  - **Vectors.** None: no frame or value changes.
  - **Scenarios.** `session.json`: `server-stalled-hello-write-closes-handshake-timeout`,
    `server-stalled-hello-write-with-refused-authenticate-closes-handshake-timeout`,
    `server-stalled-hello-write-handshake-timeout-teardown-with-withheld-connect-credit`,
    `server-stalled-refusing-problem-write-closes-overloaded` (5 s of OT-SES-221), and the post-auth
    `server-stalled-authenticated-write-closes-overloaded` and `server-stalled-drain-write-closes-overloaded` on the 30 s
    of OT-SES-945. `websocket.json`: `ws-stalled-hello-write-ends-at-handshake-timeout`,
    `ws-stalled-hello-write-with-refused-authenticate-ends-at-handshake-timeout`,
    `ws-stalled-hello-before-version-mismatch-ends-at-handshake-timeout`,
    `ws-stalled-refusing-problem-write-ends-at-5-s-although-the-client-pings`.
  - **Language columns.** OpenTransport.NET: gap — [OpenTransport.NET#368](https://github.com/Objective-Holdings-Inc/OpenTransport.NET/issues/368).
    OpenTransport.Dart: gap — [OpenTransport.Dart#189](https://github.com/Objective-Holdings-Inc/OpenTransport.Dart/issues/189).
