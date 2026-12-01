# Canonical texts: grammars and algorithms

Status: normative. `protocol.md` section 4 refers here for the exact text of every number kind
(JSON), the BID bit layout of the decimal kinds, and the text of the date and time kinds (both
wires). Grammars are ABNF (RFC 5234, with RFC 7405 `%s` for case-sensitive strings). Every grammar
is case-sensitive.

A reader decides from the token's bytes (OT-WIRE-025). For every kind below, a reader:

0. checks that the token is a JSON number (RFC 8259 section 6) and refuses any other bytes
   (`syntax`), a token that ends early such as `-`, `1.` or `1E+` included, whatever its length;
1. checks the token's length against the kind's bound (section 6) and refuses a longer token
   (`too-long`);
2. checks the token against the grammar of its section and refuses any other token
   (`non-canonical-text`);
3. computes the value and refuses one outside the kind (`range`, `negative-zero`);
4. formats that value with this document's writer algorithm and refuses the token unless the bytes
   are equal (`non-canonical-text`).

Step 4 alone is sufficient for correctness. Steps 1 to 3 bound the work done on hostile input and
pick the reason code. Where two reason codes apply, the first failing step's code is reported.

## 1. Common rules

```abnf
digit    = %x30-39            ; 0-9
nzdigit  = %x31-39            ; 1-9
minus    = %x2D               ; -
```

Every number text is a JSON number token (RFC 8259 section 6) and never a JSON string.

## 2. Integers (`int8` to `int128`, `uint8` to `uint128`, `enum`, `flags`, `duration`)

```abnf
int-text  = "0" / [minus] nzdigit *digit
uint-text = "0" / nzdigit *digit
```

The writer emits the decimal digits of the value with no leading zero, and a minus sign only for a
negative value. Zero is `0`; `-0` does not exist. The signed kinds use `int-text`; the unsigned
kinds, and the `flags` of an unsigned underlying kind, use `uint-text`.

| Text | Verdict |
| --- | --- |
| `0`, `-128`, `18446744073709551615` (`uint64`) | canonical |
| `-170141183460469231731687303715884105728` (`int128` minimum, 40 bytes) | canonical |
| `-0`, `1.0`, `1e3`, `1E+0` | refused, `non-canonical-text` |
| `+1`, `01`, `-` | refused, `syntax` (step 0: not a JSON number) |
| `128` in `int8`, `-1` in `uint8` | refused, `range` |
| `"1"` | refused, `wrong-type` |

## 3. Binary floats (`binary16`, `binary32`, `binary64`, `binary128`)

### 3.1 Formats

| Kind | Precision P (bits, with the hidden bit) | Exponent bits | Bias | Max shortest digits | Longest text |
| --- | --- | --- | --- | --- | --- |
| `binary16` | 11 | 5 | 15 | 5 | 11 |
| `binary32` | 24 | 8 | 127 | 9 | 22 |
| `binary64` | 53 | 11 | 1023 | 17 | 25 |
| `binary128` | 113 | 15 | 16383 | 36 | 44 |

Max shortest digits is ⌈P × log10(2)⌉ + 1.

### 3.2 Shortest digits

Let x be a finite, non-zero value of the width (the sign is handled separately). Let x⁻ and x⁺ be
its neighbours in the width (the next smaller and larger representable magnitudes; at the largest
finite magnitude, x⁺ is the value one unit in the last place above it, as if the exponent range
were unbounded). The rounding interval of x is the set of real numbers that round to x under
round-to-nearest, ties-to-even:

- low = (x⁻ + x) / 2 and high = (x + x⁺) / 2;
- the interval is closed (both ends included) when x's significand is even, and open otherwise.

At a binade boundary (x is a power of two and not the smallest normal), x⁻ is half as far from x
as x⁺ is; the interval is not symmetric.

The digits are found by this procedure:

1. Find the decimal exponent E with 10^E ≤ x < 10^(E+1).
2. For k = 1, 2, 3, … : let t = E − k + 1. Collect the integers s with s × 10^t inside the
   rounding interval. There are at most two such s with s ≥ 10^(k−1) (the floor and the ceiling of
   x / 10^t). If there is none, continue with k + 1.
3. Take the s whose s × 10^t is closest to x. If two are equally close, take the even one.
4. Remove the trailing zeros of s. The remaining digits d1 … dk' are the digits, and
   n = t + (the number of decimal digits of s) is the position of the decimal point
   (x ≈ 0.d1…dk' × 10^n).

This is the "shortest round-trip" digit string that ECMA-262 `Number::toString` specifies for
binary64 (steps 5 and its note: "if there are two such possible values of s, choose the one that is
even"), applied to the given width. All arithmetic is exact (big integers or exact rationals); a
reader or writer that uses floating-point intermediates for this is not conforming.

### 3.3 Layout

With digits d1 … dk (k ≥ 1) and point position n, the text is (ECMA-262 `Number::toString`
steps 6 to 10):

| Condition | Text | Examples |
| --- | --- | --- |
| k ≤ n ≤ 21 | the k digits, then n − k zeros | `100`, `65500`, `100000000000000000000` |
| 0 < n ≤ 21 | the first n digits, `.`, the other k − n digits | `1.5`, `123.25` |
| −6 < n ≤ 0 | `0.`, then −n zeros, then the k digits | `0.1`, `0.000001`, `0.00006104` |
| otherwise | d1, then `.` and d2 … dk when k > 1, then `e`, `+` or `-`, and the decimal digits of abs(n − 1) | `1e+21`, `1e-7`, `5e-324`, `3.4028235e+38` |

A negative value is `-` followed by the text of its magnitude. Positive zero is `0`; negative zero
is `-0` (ECMA-262 `JSON.stringify` writes `0` for negative zero, so a JavaScript writer must test
for it).

```abnf
float-text   = [minus] float-mag
float-mag    = "0" / plain-int / plain-frac / small-frac / sci
plain-int    = nzdigit *20digit                         ; n <= 21, no fraction
plain-frac   = nzdigit *digit "." *digit nzdigit         ; 0 < n <= 21
small-frac   = "0." *5"0" *digit nzdigit                ; -6 < n <= 0
sci          = nzdigit ["." *digit nzdigit] "e" ("+" / "-") exp-digits
exp-digits   = "0" / nzdigit *digit
```

The grammar is a filter: a token that matches it is still refused unless it equals the writer's
text for the value it denotes (step 4 of the reader procedure).

### 3.4 Worked examples and edge cases

All rows below were produced by the reference algorithm and checked as stated in
`vectors/README.md` (binary64 against Node.js `String(x)`; binary16 against .NET `Half` over every
finite bit pattern).

| Kind | Bits | Text | Note |
| --- | --- | --- | --- |
| binary64 | `0000000000000000` | `0` | positive zero |
| binary64 | `8000000000000000` | `-0` | negative zero |
| binary64 | `0000000000000001` | `5e-324` | smallest subnormal |
| binary64 | `0010000000000000` | `2.2250738585072014e-308` | smallest normal |
| binary64 | `7fefffffffffffff` | `1.7976931348623157e+308` | largest finite |
| binary64 | `3fb999999999999a` | `0.1` | |
| binary64 | `3eb0c6f7a0b5ed8d` | `0.000001` | last plain fraction (n = −5) |
| binary64 | `3e7ad7f29abcaf48` | `1e-7` | first small exponent form |
| binary64 | `4415af1d78b58c40` | `100000000000000000000` | 1e20, last plain integer magnitude |
| binary64 | `441ac53a7e04bcda` | `123456789012345680000` | n = 21, k = 17 |
| binary64 | `444b1ae4d6e2ef50` | `1e+21` | first large exponent form |
| binary32 | `3dcccccd` | `0.1` | shortest for 32 bits, not `0.10000000149011612` |
| binary32 | `4b800000` | `16777216` | also the value of `16777217` rounded, which is refused as not canonical |
| binary32 | `7f7fffff` | `3.4028235e+38` | largest finite |
| binary32 | `00000001` | `1e-45` | smallest subnormal |
| binary32 | `00800000` | `1.1754944e-38` | smallest normal |
| binary16 | `3e00` | `1.5` | |
| binary16 | `2e66` | `0.1` | |
| binary16 | `7bff` | `65500` | largest finite (65504): the shortest text that rounds to it |
| binary16 | `0001` | `6e-8` | smallest subnormal |
| binary16 | `03ff` | `0.000061` | largest subnormal |
| binary16 | `0400` | `0.00006104` | smallest normal |
| binary128 | `3fff8000000000000000000000000000` | `1.5` | |
| binary128 | `3ffb999999999999999999999999999a` | `0.1` | nearest binary128 to 1/10 |
| binary128 | `00000000000000000000000000000001` | `6e-4966` | smallest subnormal |
| binary128 | `7ffeffffffffffffffffffffffffffff` | `1.189731495357231765085759326628007e+4932` | largest finite |

The binary128 rows come from the reference algorithm only; no independent binary128 formatter
was available to cross-check them (`docs/design/s0-open-points.md`, point P6).

Consequences a reader must handle:

- `65504` is refused in a `binary16` slot (`non-canonical-text`): the value is 65504, and its text
  is `65500`. `65520` is refused (`range`): it rounds to infinity in binary16.
- `1e+309` is refused in a `binary64` slot (`range`). `1e-400` denotes a value that rounds to zero,
  whose text is `0`, so it is refused (`non-canonical-text`).

## 4. Decimals: to-scientific-string (`decimal32`, `decimal64`, `decimal128`)

The text is the *to-scientific-string* conversion of the General Decimal Arithmetic specification
(Cowlishaw), the conversion Java `BigDecimal.toString()` implements.

### 4.1 Writer algorithm

Input: a finite datum (sign, c, q) of the kind, with negative zero already folded (OT-WIRE-305).

1. Let C be the decimal digits of c with no leading zeros (`0` when c = 0), and L its length.
2. Let adjusted = q + (L − 1).
3. If sign = 1, emit `-`.
4. If q ≤ 0 and adjusted ≥ −6 (plain notation):
   1. If q = 0, emit C.
   2. Otherwise let d = L + q (the number of digits before the point). If d > 0, emit the first d
      digits of C, `.`, and the other L − d digits. If d ≤ 0, emit `0.`, then −d zeros, then C.
5. Otherwise (scientific notation): emit the first digit of C; if L > 1, emit `.` and the other
   L − 1 digits; then emit `E`, then `+` if adjusted ≥ 0 or `-` otherwise, then the decimal
   digits of abs(adjusted) with no leading zeros.

### 4.2 Grammar

```abnf
dec-text   = [minus] dec-mag
dec-mag    = plain / sci-dec
plain      = 1*digit ["." 1*digit]
sci-dec    = digit ["." 1*digit] %s"E" ("+" / "-") exp-digits
```

As in section 3, the grammar is a filter and the equality check of the reader procedure decides.

### 4.3 Reader algorithm

1. Refuse a token longer than the kind's bound (section 6), `too-long`.
2. Parse the JSON number token into sign, digit string D (integer and fraction digits
   concatenated, leading zeros removed, `0` if none remain), fraction length f and exponent e (0
   when absent). Let c = D, q = e − f.
3. If D has more than p digits, or q is outside the kind's range, refuse (`range`).
4. If sign is `-` and c = 0, refuse (`negative-zero`).
5. Format (sign, c, q) with the writer algorithm. If the result differs from the token, refuse
   (`non-canonical-text`).

The datum is (sign, c, q). The reader never rounds, clamps or normalizes.

### 4.4 Worked examples

| Datum (sign, c, q) | adjusted | Text |
| --- | --- | --- |
| (0, 0, 0) | 0 | `0` |
| (0, 0, −2) | −2 | `0.00` |
| (0, 0, −8) | −8 | `0E-8` |
| (0, 0, 3) | 3 | `0E+3` |
| (0, 1, 0) | 0 | `1` |
| (1, 1, 0) | 0 | `-1` |
| (0, 15, −1) | 0 | `1.5` |
| (0, 150, −2) | 0 | `1.50` |
| (0, 1, 3) | 3 | `1E+3` |
| (0, 1000, 0) | 3 | `1000` |
| (0, 10, 2) | 3 | `1.0E+3` |
| (1, 1230, −2) | 1 | `-12.30` |
| (0, 1, −6) | −6 | `0.000001` |
| (0, 1, −7) | −7 | `1E-7` |
| (1, 1234, −10) | −7 | `-1.234E-7` |
| (0, 10^34 − 1, 0) | 33 | `9999999999999999999999999999999999` |
| (0, 10^34 − 1, 6111) | 6144 | `9.999999999999999999999999999999999E+6144` |
| (0, 1, −6176) | −6176 | `1E-6176` |
| (0, 15 × 10^32, 6111) | 6144 | `1.500000000000000000000000000000000E+6144` |

Edge cases:

- **Zero.** Every exponent of zero is a distinct datum: `0`, `0.00`, `0E-8`, `0E+3`. Negative zero
  never appears in text (OT-WIRE-304, OT-WIRE-305).
- **The 10^−6 boundary.** `0.000001` (adjusted −6) is plain; `1E-7` (adjusted −7) is scientific.
  `0.0000001` and `0.00000001` are refused.
- **Positive exponents** are always scientific: (1, 3) is `1E+3`, never `1000`, which is the
  distinct datum (1000, 0).
- **Exponent limits.** For `decimal128`, q runs from −6176 to 6111, so adjusted runs from −6176 to
  6144. The text `1E+6145` and the text `1E-6177` are refused (`range`), and so is `1.5E+6144`,
  because its datum (15, 6143) has q above 6111. For `decimal64`, q is −398..369 (adjusted up to
  384); for `decimal32`, q is −101..90 (adjusted up to 96).
- **34-digit coefficients** (decimal128): `9999999999999999999999999999999999` is legal; a 35-digit
  text is refused (`range`), even when its trailing digits are zeros (`10000000000000000000000000000000000`
  denotes (10^34, 0), not (10^33, 1)).

## 5. BID bit layout (`decimal32`, `decimal64`, `decimal128`)

Let N be the width (32, 64, 128), w the exponent field width (8, 10, 14), and t = N − 1 − w the
small-form coefficient width (23, 53, 113). The encoded exponent is E = q + bias (101, 398, 6176).
Bits are numbered from the most significant bit, which is the sign s.

| Form | Bits after the sign | Coefficient |
| --- | --- | --- |
| small (the two bits after the sign are not `11`) | E (w bits), then c (t bits) | c |
| large (the two bits after the sign are `11`, and the next two are not `11`) | `11`, E (w bits), then t − 2 trailing bits | 2^t + the trailing bits |
| infinity | `11110` | refused |
| NaN | `11111` | refused |

In the large form the coefficient is the binary digits `100` followed by the t − 2 trailing bits,
that is c = 2^t + trailing. A writer uses the small form when c < 2^t and the large form otherwise
(OT-WIRE-301); a reader refuses c ≥ 10^p in either form. Because 10^34 − 1 < 2^113, no
`decimal128` datum uses the large form. Because 2^53 ≤ 10^16 − 1 and 2^23 ≤ 10^7 − 1, the
`decimal64` and `decimal32` coefficients from 2^53 and 2^23 up use it.

The payload is the N-bit integer, big-endian. Worked examples (checked against .NET 11
`Decimal128.EncodeBinary`, `Decimal64.EncodeBinary` and `Decimal32.EncodeBinary`):

| Kind | Datum | Payload |
| --- | --- | --- |
| decimal128 | `1.5` | `303e000000000000000000000000000f` |
| decimal128 | `1.50` | `303c0000000000000000000000000096` |
| decimal128 | `1E+3` | `30460000000000000000000000000001` |
| decimal128 | `1000` | `304000000000000000000000000003e8` |
| decimal128 | `0` | `30400000000000000000000000000000` |
| decimal128 | `-1` | `b0400000000000000000000000000001` |
| decimal128 | `9.999999999999999999999999999999999E+6144` | `5fffed09bead87c0378d8e63ffffffff` |
| decimal128 | `1E-6176` | `00000000000000000000000000000001` |
| decimal64 | `1.5` | `31a000000000000f` |
| decimal64 | `9999999999999999` | `6c7386f26fc0ffff` (large form) |
| decimal64 | `9007199254740992` | `6c70000000000000` (large form, c = 2^53) |
| decimal32 | `1.5` | `3200000f` |
| decimal32 | `9999999` | `6cb8967f` (large form) |
| decimal32 | `8388608` | `6ca00000` (large form, c = 2^23) |
| decimal32 | `8388607` | `32ffffff` (small form, c = 2^23 − 1) |

Refused payloads (decimal128): `fc000000000000000000000000000000` (the NaN .NET writes),
`7e000000000000000000000000000001` (signalling NaN with a payload), `78000000000000000000000000000000`
and `f8000000000000000000000000000000` (infinities), `3041ed09bead87c0378d8e6400000000`
(c = 10^34, small form; .NET `DecodeBinary` accepts it and prints `0`, so a reader must check
first), `6c100000000000000000000000000000` (any large form), `b0400000000000000000000000000000`
(negative zero).

## 6. Length bounds

A reader refuses a number token longer than its kind's bound before parsing it (`too-long`).

| Kind | Bound (bytes) | Longest text |
| --- | --- | --- |
| `int8` / `uint8` | 4 / 3 | `-128` / `255` |
| `int16` / `uint16` | 6 / 5 | `-32768` / `65535` |
| `int32` / `uint32` | 11 / 10 | `-2147483648` / `4294967295` |
| `int64` / `uint64` / `duration` | 20 / 20 / 20 | `-9223372036854775808` / `18446744073709551615` |
| `int128` / `uint128` | 40 / 39 | `-170141183460469231731687303715884105728` / `340282366920938463463374607431768211455` |
| `binary16` | 11 | measured over every finite pattern |
| `binary32` | 22 | a negative 21-digit plain integer, such as `-100000000000000000000` |
| `binary64` | 25 | a negative plain fraction with n = −5 and 17 digits, such as `-0.0000027633422770366734` |
| `binary128` | 44 | a negative plain fraction with n = −5 and 36 digits, or a 36-digit scientific text with a 4-digit exponent |
| `decimal32` | 15 | `-0.000001999999` (7 digits, adjusted −6) |
| `decimal64` | 24 | `-0.000001999999999999999` (16 digits) |
| `decimal128` | 42 | `-9.999999999999999999999999999999999E+6144`, `-0.000001234567890123456789012345678901234` |

An `enum` or `flags` uses the bound of its underlying kind.

## 7. Date and time texts (`datetime`, `date`, `time`)

```abnf
date-text      = year "-" month "-" mday
time-text      = hour ":" minute ":" second "." micros
datetime-text  = date-text %s"T" time-text offset
year           = 4digit                 ; 0001-9999
month          = 2digit                 ; 01-12
mday           = 2digit                 ; 01-28, 29, 30 or 31 by month and year
hour           = 2digit                 ; 00-23
minute         = 2digit                 ; 00-59
second         = 2digit                 ; 00-59 (no leap second)
micros         = 6digit
offset         = %s"Z" / ("+" / "-") off-hour ":" minute
off-hour       = 2digit                 ; 00-14; 14 only with minute 00
```

Rules the grammar cannot express:

- `year` is not `0000`; `mday` exists in that month of that year (proleptic Gregorian, so
  `2024-02-29` exists and `2026-02-29` does not).
- `offset` is `Z` when the offset is zero: `+00:00` and `-00:00` are refused.
- The UTC instant of a `datetime` (the local time minus the offset) lies within
  `0001-01-01T00:00:00.000000Z` to `9999-12-31T23:59:59.999999Z` (OT-WIRE-411).

| Text | Kind | Verdict |
| --- | --- | --- |
| `2026-11-15T09:30:00.000000-05:00` | datetime | canonical |
| `2026-11-15T14:30:00.000000Z` | datetime | canonical |
| `2026-11-15T14:30:00.000000+00:00` | datetime | refused |
| `2026-11-15T14:30:00Z`, `2026-11-15T14:30:00.0000000Z` | datetime | refused (not 6 digits) |
| `2026-11-15t14:30:00.000000z`, `2026-11-15 14:30:00.000000Z` | datetime | refused |
| `2026-11-15T14:30:00.000000+14:01` | datetime | refused |
| `0001-01-01T00:00:00.000000+01:00` | datetime | refused, `range` |
| `2026-11-15` | date | canonical |
| `2026-02-29`, `2026-11-15T00:00:00.000000Z` | date | refused |
| `09:30:00.000000` | time | canonical |
| `24:00:00.000000`, `23:59:60.000000`, `09:30:00.000000Z` | time | refused |

## 8. Microsecond and duration values

A `duration` is the integer number of microseconds (section 2). A `datetime` or `time` value, and
a `duration` value held in a language type with finer units (C# `TimeSpan` ticks of 100 ns, Java
`Duration` nanoseconds), is written only when its sub-microsecond part is zero (OT-WIRE-415):
`TimeSpan` 15 ticks (1.5 µs) is refused on write; 10 ticks is the `duration` `1`.
