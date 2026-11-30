# S0 open points (wire forms, slot table, vectors)

Status: open. These are the points the S0 design could not decide alone: owner decisions, choices
the design documents do not make, and errata in those documents. Each has the options and a
recommendation. Where the spec text already uses the recommendation, the point says so, so that a
different answer is a known edit.

Tags: **[verified: how]** was checked on this host (.NET SDK 11.0.100, Node.js 24.21.0, OpenJDK
21.0.13) with a scratch program; **[unverified]** was not.

## P1. The slot table has 34 kinds, not 37

- **Finding.** The design lists 17 numeric kinds, 10 scalar, time and enumeration kinds
  (`boolean`, `string`, `bytes`, `uuid`, `datetime`, `date`, `time`, `duration`, `enum`, `flags`)
  and 7 structural kinds (`list`, `map`, `ref`, `generic`, `union`, `json`, `nullable`). That is
  34. The "37 slot kinds" total in the design's type matrix is an addition error [verified: count
  of its own list].
- **Options.** (a) 34 kinds, as listed. (b) Find three kinds the list missed.
- **Recommendation.** (a). `spec/slots.json` has 34 rows; `tools/SlotsCheck.Tests` asserts the
  count per category.

## P2. `union` and `json` kinds (owner question Q14, still open)

- **State.** Both are designed (`protocol.md` OT-WIRE-530, 531, 540, 541) and carry
  `"status": "proposed"` in `slots.json`. `SlotsCheck` refuses a stable kind that cites a
  proposed rule.
- **Recommendation.** Yes to both, as designed. On yes, change their status to `stable` and drop
  "(proposed)" from the four rules.

## P3. JSON whitespace outside strings is refused (OT-WIRE-020)

- **Why it is open.** The design's principle "readers refuse every other byte string" implies it,
  but no ruling names whitespace. It means a third-party REST client must not pretty-print request
  bodies.
- **Options.** (a) Refuse (one text per value, as written). (b) Accept and ignore whitespace on
  read only.
- **Recommendation.** (a). Option (b) is a second form of the same value; D10 says "no leniency".

## P4. Key order inside a `json` value

- **Why it is open.** The design gives `map` sorted keys but says nothing about the order of
  object keys inside a `json` tree. JavaScript objects move integer-like keys (`"1"`, `"2"`) to the
  front whatever the insertion order [unverified: ECMAScript property order rule, not run], so
  "keep the value's order" cannot be byte-identical across languages for such keys.
- **Options.** (a) Sorted by UTF-8 bytes, as `map`. (b) The value's order.
- **Recommendation.** (a). `protocol.md` OT-WIRE-540 currently says (b) and points here; it
  changes with the answer.

## P5. MessagePack: a non-negative integer uses the `uint` formats

- **Why it is open.** "Shortest encoding" is ambiguous: `2147483647` is 5 bytes as `ce 7fffffff`
  and as `d2 7fffffff` [verified: byte count]. OT-WIRE-101 picks the `uint` formats for every
  non-negative value and the `int` formats only for negative values.
- **Recommendation.** Confirm. MessagePack-CSharp also writes non-negative values in the `uint`
  formats [unverified: not run in this slice].

## P6. No independent oracle for binary128 texts

- **State.** The binary128 rows in `number-text.md` come from the reference algorithm only: no
  runtime on this host has a binary128 formatter (.NET has no binary128 type; Rust `f128` is
  unstable; Java has none) [verified for .NET, from the earlier design probes for Rust].
- **Options.** (a) Cross-check in VectorGen with GCC `__float128` (`libquadmath` `strtoflt128` to
  prove that every text parses back to its bits and that no shorter text does). (b) An exact
  rational check inside VectorGen only (same author, weaker). (c) Leave binary128 at `dotnet`.
- **Recommendation.** (a), as a test-only harness under VectorGen's `artifacts/`, not shipped. It
  needs a C compiler on the generating host; if that is not acceptable, (b).

## P7. The UTC instant of a `datetime` must lie in years 0001 to 9999 (OT-WIRE-411)

- **Why it is open.** ADR 0056 limits the offset and the text, not the instant. .NET refuses
  `0001-01-01T00:00:00+01:00` and `9999-12-31T23:00:00-01:00` [verified: `DateTimeOffset`
  constructor throws]; Java `OffsetDateTime` holds both [unverified]. Without the rule one value
  exists in one language only.
- **Recommendation.** Keep the rule (refuse in every language).

## P8. Base64 with non-zero unused bits is refused (OT-WIRE-403)

- **Why it is open.** "Padded standard base64" does not say what happens to the unused bits of the
  last character. `QQ==` and `QR==` both decode to the byte `41`. .NET `Convert.FromBase64String`
  refuses `QR==` and unpadded `QQ`; Node.js `Buffer.from(…, "base64")` accepts `QR==` [verified:
  both run]. .NET accepts embedded whitespace (`Q Q==`) [verified], so the .NET reader cannot use
  `FromBase64String` alone.
- **Recommendation.** Refuse non-zero unused bits and every whitespace (one text per value).

## P9. The reason-code list grows from 11 to 28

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

- **Options.** (a) Always `anyOf: [<inner>, {"type": "null"}]`. (b) `type: [<t>, "null"]` for
  primitives and `anyOf` for references (the design allows both).
- **Recommendation.** (a): one form for the OpenAPI document too, simpler for generators.
  `slots.json` uses (a).

## P11. Java type for `flags`

- **Options.** (a) A generated wrapper over the underlying integer with named constants (as Dart).
  (b) `EnumSet<E>` (loses unknown-bit refusal at the type level; needs a bit per member).
- **Recommendation.** (a). `slots.json` names the choice as open in the Java column.

## P12. Where the slot table lives

- **State.** D10 says "one slot table in the catalog drives …"; the design says the catalog never
  describes a form (`design.md` section 6.1). `spec/slots.json` is that table, pinned by the spec
  tag the catalog version names, and hashed by the drift guard's `SlotTablePinned` check.
- **Recommendation.** Confirm that reading of D10.

## P13. Errata in the design documents (coordination folder, not this repository)

Found while verifying; the spec here uses the corrected values.

| Document | Statement | Correction | Evidence |
| --- | --- | --- | --- |
| `json-number-forms.md` section 4 item 6 | decimal64 longest text `-0.0000019999999999999999` (24) | that text has 17 digits and 25 bytes; a 24-byte example is `-0.000001999999999999999` | [verified: the strict reader refuses the design's example as too long and accepts the corrected one] |
| same | decimal32 longest `-0.0000019999999` (15) | 8 digits, 16 bytes; a 15-byte example is `-0.000001999999` | [verified, as above] |
| `json-number-forms.md` section 0 | `binary64` longest text 24 | 25: `-0.0000027633422770366734` (n = −5, 17 digits) | [verified: found by the random run] |
| `data-type-matrix.md` section 5 | binary16 golden "max 65504" | the canonical text of 65504 is `65500` (shortest text that rounds to it); `65504` is refused as not canonical | [verified: exhaustive binary16 run; .NET `Half.MaxValue.ToString("R")` is `65500`] |
| `data-type-matrix.md` section 0 | "37 slot kinds" | 34 (P1) | [verified: count] |

## P14. OT-WIRE-602 (body limits) is not a vector

- **State.** The 16 MiB body ceiling cannot sit in a vector file. `manifest.json` lists it under
  `coveredElsewhere`, pointing at a planned conformance scenario for limits.
- **Recommendation.** The protocol-writing slice adds that scenario when section 2 becomes
  normative.
