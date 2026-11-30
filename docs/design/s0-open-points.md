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

Status: **pending-owner**. The vectors implement the recommended layout: an object is a MessagePack `array` of
exactly N items indexed by the position of OT-WIRE-523 and OT-WIRE-524 (no holes, no names, `c0` for a null
member), and a union is an `array` of an integer case tag followed by the case's members. Every MessagePack
object or union vector carries `"status": "pending-owner"` and `"openPoint": "P15"` (the JSON vectors of the same
types are decided). The member order itself (D17) and the JSON object form are decided. A different answer to
O1 to O3 changes only the vectors with this marker and OT-WIRE-520, 521 and 530.

## P16. Reader precedence for object members (added by the vector slice)

Status: **assumed**. OT-WIRE-521 and OT-WIRE-526 name the reasons but not which one wins when an object has more
than one fault. OT-WIRE-526 now says: the reader goes entry by entry, an undeclared name is `unknown-member`, a
declared name below the expected position is `duplicate-key`, above it `member-order`, and an object that ends
early is `missing-member`. The vectors have one fault each, so any reader that follows the text agrees. A
different precedence changes the text of OT-WIRE-526 and no vector.

## P17. Ambiguities in section 4 the vectors work around

Status: **open**. No vector exists for a case the text does not decide; the choices below are the ones the
vectors made, each visible in the reason of one case.

- `+1` and `01` in a JSON number slot: OT-WIRE-102 says `non-canonical-text`, `number-text.md` section 2 says
  `syntax` (JSON itself refuses them). The vectors use `syntax`.
- Ext tokens in a slot that is not an ext slot: OT-WIRE-010 says `ext-mismatch`, OT-WIRE-414 and OT-WIRE-541 say
  `wrong-type`, and `slots.json` lists `ext-mismatch` only for the ext kinds. The vectors use `wrong-type` for
  the timestamp extension in a date slot and `ext-mismatch` for `fixext 1` and `ext 8` in an ext slot.
- A truncated JSON text (`under-read` or `syntax`) and non-whitespace bytes after a JSON value (`trailing-bytes` or
  `syntax`): not decided, no vector.
- A `json` value that holds `-0`: it is an integer value (zero), so a writer refuses it (`integral-double`), and
  no text can carry it. A reader meets the JSON token `1.0` as non-canonical text; `integral-double` is therefore
  only reachable on MessagePack.
- Which reason a text with several faults gets (for example a `float` token longer than the bound and not
  canonical) follows the step order of `number-text.md`; the vectors have one fault each.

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
