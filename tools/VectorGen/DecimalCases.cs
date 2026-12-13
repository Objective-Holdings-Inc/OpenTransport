// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using static VectorGen.Builder;

namespace VectorGen;

/// <summary>decimal.json: decimal32, decimal64 and decimal128 goldens, MessagePack refusals, write refusals and folds.</summary>
internal static class DecimalCases
{
    private static readonly string[] Golden = R(
        "OT-WIRE-300",
        "OT-WIRE-301",
        "OT-WIRE-303",
        "OT-WIRE-306"
    );
    private static readonly string[] Cohort = ["cohort"];
    private static readonly string[] NonFiniteGroup = ["refuse-nan-infinity"];
    private static readonly string[] NegativeZeroGroup = ["negative-zero"];

    public static List<Case> Build(Builder b)
    {
        var cases = new List<Case>();
        foreach (
            var format in new[]
            {
                DecimalFormat.Decimal32,
                DecimalFormat.Decimal64,
                DecimalFormat.Decimal128,
            }
        )
        {
            Goldens(b, cases, format);
            Refusals(b, cases, format);
            Writes(b, cases, format);
        }

        return cases;
    }

    private static VDec D(int sign, string coefficient, int exponent) =>
        Dec(sign, coefficient, exponent);

    private static void Goldens(Builder b, List<Case> cases, DecimalFormat f)
    {
        var kind = f.Kind;
        var p = f.Digits;
        var nines = new string('9', p);
        var top = Big.Str(BigInteger.Parse("15") * Big.Pow10(p - 2));
        var list = new List<(string Name, VDec Value, string[]? Groups)>
        {
            ("zero", D(0, "0", 0), null),
            ("one", D(0, "1", 0), null),
            ("minus-one", D(1, "1", 0), null),
            ("cohort-1.50", D(0, "150", -2), Cohort),
            ("cohort-1.5", D(0, "15", -1), Cohort),
            ("cohort-1E+3", D(0, "1", 3), Cohort),
            ("cohort-1000", D(0, "1000", 0), Cohort),
            ("zero-exponent-minus-8", D(0, "0", -8), Cohort),
            ("max-coefficient", D(0, nines, 0), null),
            ("max-value", D(0, nines, f.MaxExponent), null),
            ("min-subnormal", D(0, "1", f.MinExponent), null),
            ("cohort-1.500", D(0, "1500", -3), Cohort),
            ("cohort-1.0E+3", D(0, "10", 2), Cohort),
            ("zero-two-places", D(0, "0", -2), Cohort),
            ("zero-plus-3", D(0, "0", 3), Cohort),
            ("zero-min-exponent", D(0, "0", f.MinExponent), Cohort),
            ("zero-max-exponent", D(0, "0", f.MaxExponent), Cohort),
            ("plain-fraction-limit", D(0, "1", -6), null),
            ("first-exponent-form", D(0, "1", -7), null),
            ("twelve-point-thirty-four", D(0, "1234", -2), null),
            ("minus-point-zero-one", D(1, "1", -2), null),
            ("clamped-top", D(0, top, f.MaxExponent), null),
            ("max-exponent-one", D(0, "1", f.MaxExponent), null),
            ("cohort-0.30", D(0, "30", -2), Cohort),
            ("cohort-0.3", D(0, "3", -1), Cohort),
            ("minus-one-point-five", D(1, "15", -1), null),
            ("minus-1E+3", D(1, "1", 3), null),
            ("ten-with-exponent-one", D(0, "1", 1), Cohort),
            ("ten", D(0, "10", 0), Cohort),
            ("negative-min-subnormal", D(1, "1", f.MinExponent), null),
            ("minus-one-point-234e-7", D(1, "1234", -10), null),
            ("point-five", D(0, "5", -1), null),
            ("adjusted-minus-six", D(0, "12345", -10), null),
        };
        switch (kind)
        {
            case "decimal128":
                list.AddRange([
                    ("power-of-ten-p-minus-1", D(0, Big.Str(Big.Pow10(33)), 0), null),
                    ("two-pow-112", D(0, Big.Str(Big.Pow2(112)), 0), null),
                    ("money-1234567.89", D(0, "123456789", -2), null),
                    ("hundred-two-places", D(0, "10000", -2), Cohort),
                    ("forty-two-bytes-max", D(1, nines, f.MaxExponent), null),
                    (
                        "forty-two-bytes-plain",
                        D(1, "1234567890123456789012345678901234", -39),
                        null
                    ),
                    ("forty-two-bytes-min-exponent", D(1, nines, f.MinExponent), null),
                    ("sixteen-nines", D(0, "9999999999999999", 0), null),
                    ("34-digit-fraction", D(0, "3141592653589793238462643383279503", -33), null),
                    ("one-with-33-zeros", D(0, Big.Str(Big.Pow10(33)), -33), Cohort),
                    ("one-hundred", D(0, "100", 0), null),
                ]);
                break;
            case "decimal64":
                list.AddRange([
                    ("large-form-2e53", D(0, "9007199254740992", 0), null),
                    ("small-form-below-2e53", D(0, "9007199254740991", 0), null),
                    ("large-form-above-2e53", D(0, "9007199254740993", 0), null),
                    ("large-form-negative", D(1, nines, 0), null),
                    ("twenty-four-bytes", D(1, "1999999999999999", -21), null),
                    ("power-of-ten-p-minus-1", D(0, Big.Str(Big.Pow10(15)), 0), null),
                    ("money-123456789.12", D(0, "12345678912", -2), null),
                ]);
                break;
            default:
                list.AddRange([
                    ("large-form-2e23", D(0, "8388608", 0), null),
                    ("small-form-below-2e23", D(0, "8388607", 0), null),
                    ("large-form-negative", D(1, nines, 0), null),
                    ("fifteen-bytes", D(1, "1999999", -12), null),
                    ("seven-digits-small-form", D(0, "1234567", 0), null),
                ]);
                break;
        }

        var dropped = kind == "decimal128" ? [] : DroppedNames(kind);
        foreach (var (name, value, groups) in list.Where(c => !dropped.Contains(c.Name)))
        {
            var id =
                name == "max-coefficient" && kind != "decimal128"
                    ? "large-form-max-coefficient"
                    : name;
            var rules = (kind, id) switch
            {
                ("decimal128", "max-value" or "min-subnormal") => R(
                    "OT-WIRE-300",
                    "OT-WIRE-301",
                    "OT-WIRE-303",
                    "OT-WIRE-306",
                    "OT-WIRE-307"
                ),
                (not "decimal128", "large-form-max-coefficient") => R(
                    "OT-WIRE-300",
                    "OT-WIRE-301",
                    "OT-WIRE-303",
                    "OT-WIRE-306",
                    "OT-WIRE-012"
                ),
                ("decimal64", "zero") => R(
                    "OT-WIRE-001",
                    "OT-WIRE-300",
                    "OT-WIRE-301",
                    "OT-WIRE-303",
                    "OT-WIRE-306"
                ),
                _ => Golden,
            };
            cases.Add(b.Golden(kind, id, value, rules, groups));
        }
    }

    private static HashSet<string> DroppedNames(string kind)
    {
        var names = new HashSet<string>(System.StringComparer.Ordinal)
        {
            "point-five",
            "adjusted-minus-six",
            "minus-one-point-234e-7",
            "negative-min-subnormal",
            "ten",
            "ten-with-exponent-one",
            "cohort-0.3",
            "cohort-0.30",
            "minus-1E+3",
            "minus-one-point-five",
        };
        if (kind == "decimal32")
        {
            names.Add("cohort-1.500");
            names.Add("max-exponent-one");
        }

        return names;
    }

    /// <summary>BID bits of any pattern: the small form (c below 2^t) or the large form (the trailing bits after the implied 100).</summary>
    private static string BidBits(
        DecimalFormat f,
        int sign,
        int biased,
        BigInteger coefficient,
        bool large
    )
    {
        var n = f.Bytes * 8;
        var t = f.SmallCoefficientBits;
        var bits = large
            ? (new BigInteger(3) << (n - 3))
                | (new BigInteger(biased) << (t - 2))
                | (coefficient - Big.Pow2(t))
            : (new BigInteger(biased) << t) | coefficient;
        if (sign == 1)
        {
            bits |= Big.Pow2(n - 1);
        }

        return Hex.Encode(Big.ToBytes(bits, f.Bytes));
    }

    private static string Header(DecimalFormat f) =>
        Hex.Encode([Kinds.ExtMarker(f.Kind), (byte)Kinds.ExtCode(f.Kind)]);

    private static void Refusals(Builder b, List<Case> cases, DecimalFormat f)
    {
        var kind = f.Kind;
        var header = Header(f);
        var n = f.Bytes * 2; // hex digits of a payload
        var bias = f.Bias;
        var one = BidBits(f, 0, bias - 1, 15, false); // the datum 1.5
        var limit = f.CoefficientLimit;
        var maxLarge = Big.Pow2(f.SmallCoefficientBits) + Big.Pow2(f.SmallCoefficientBits - 2) - 1;
        string Pad(string prefix) => prefix + new string('0', n - prefix.Length);
        var (wrongWidthMarker, wrongWidthPayload) =
            kind == "decimal32" ? ("d7", 8)
            : kind == "decimal64" ? ("d8", 16)
            : ("d7", 8);
        var code = Hex.Encode([(byte)Kinds.ExtCode(kind)]);
        var width = kind switch
        {
            "decimal32" => 4,
            "decimal64" => 8,
            _ => 16,
        };

        var list = new List<Case>
        {
            b.RefuseMp(
                kind,
                "quiet-nan",
                header + Pad("fc"),
                "non-finite",
                R("OT-WIRE-302"),
                NonFiniteGroup
            ),
            b.RefuseMp(
                kind,
                "signalling-nan-payload",
                header + Pad("7e").Remove(n - 1) + "1",
                "non-finite",
                R("OT-WIRE-302"),
                NonFiniteGroup
            ),
            b.RefuseMp(
                kind,
                "positive-infinity",
                header + Pad("78"),
                "non-finite",
                R("OT-WIRE-302"),
                NonFiniteGroup
            ),
            b.RefuseMp(
                kind,
                "negative-infinity",
                header + Pad("f8"),
                "non-finite",
                R("OT-WIRE-302"),
                NonFiniteGroup
            ),
            b.RefuseMp(
                kind,
                "coefficient-10e" + f.Digits,
                header + BidBits(f, 0, bias, limit, !(limit < Big.Pow2(f.SmallCoefficientBits))),
                "non-canonical",
                R("OT-WIRE-301")
            ),
            b.RefuseMp(
                kind,
                "negative-zero",
                header + BidBits(f, 1, bias, 0, false),
                "negative-zero",
                R("OT-WIRE-304"),
                NegativeZeroGroup
            ),
            b.RefuseMp(
                kind,
                kind == "decimal128" ? "guid-ext-code" : "uuid-ext-code",
                Hex.Encode([Kinds.ExtMarker(kind), 0x11]) + one,
                "ext-mismatch",
                R("OT-WIRE-012")
            ),
            b.RefuseMp(kind, "under-read", header + one[..(n - 2)], "under-read", R("OT-WIRE-003")),
            b.RefuseMp(
                kind,
                "nan-negative",
                header + Pad("fe"),
                "non-finite",
                R("OT-WIRE-302"),
                NonFiniteGroup
            ),
            b.RefuseMp(
                kind,
                "nan-large-payload",
                header + Pad("7e").Remove(n - 8) + "ffffffff",
                "non-finite",
                R("OT-WIRE-302"),
                NonFiniteGroup
            ),
            b.RefuseMp(
                kind,
                "large-form-maximum",
                header + BidBits(f, 0, bias, maxLarge, true),
                "non-canonical",
                R("OT-WIRE-301")
            ),
            b.RefuseMp(
                kind,
                "negative-zero-with-exponent",
                header + BidBits(f, 1, bias - 2, 0, false),
                "negative-zero",
                R("OT-WIRE-304"),
                NegativeZeroGroup
            ),
            b.RefuseMp(
                kind,
                "other-decimal-ext-code",
                Hex.Encode([Kinds.ExtMarker(kind), (byte)(kind == "decimal64" ? 0x12 : 0x13)])
                    + one,
                "ext-mismatch",
                R("OT-WIRE-012")
            ),
            b.RefuseMp(
                kind,
                "retired-code-0x10",
                Hex.Encode([Kinds.ExtMarker(kind), 0x10]) + one,
                "ext-mismatch",
                R("OT-WIRE-012", "OT-WIRE-013")
            ),
            b.RefuseMp(
                kind,
                "reserved-code-0x19",
                Hex.Encode([Kinds.ExtMarker(kind), 0x19]) + one,
                "ext-mismatch",
                R("OT-WIRE-012", "OT-WIRE-013")
            ),
            b.RefuseMp(
                kind,
                "other-fixext-width",
                wrongWidthMarker + code + new string('0', wrongWidthPayload),
                "length",
                R("OT-WIRE-007", "OT-WIRE-012")
            ),
            b.RefuseMp(
                kind,
                "ext8-format",
                "c7" + Hex.Encode([(byte)width]) + code + one,
                "ext-mismatch",
                R("OT-WIRE-010", "OT-WIRE-012")
            ),
            b.RefuseMp(
                kind,
                "fixext1-format",
                "d4" + code + "00",
                "ext-mismatch",
                R("OT-WIRE-010")
            ),
            b.RefuseMp(
                kind,
                "trailing-bytes",
                header + one + "00",
                "trailing-bytes",
                R("OT-WIRE-004", "OT-WIRE-005")
            ),
            b.RefuseMp(kind, "int-family", "05", "wrong-type", R("OT-WIRE-002")),
            b.RefuseMp(kind, "header-only", header, "under-read", R("OT-WIRE-003", "OT-WIRE-007")),
            b.RefuseMp(
                kind,
                "large-form-coefficient-above-limit",
                header
                    + BidBits(
                        f,
                        0,
                        bias,
                        BigInteger.Max(Big.Pow2(f.SmallCoefficientBits) + 1, limit + 5),
                        true
                    ),
                "non-canonical",
                R("OT-WIRE-301")
            ),
            b.RefuseMp(
                kind,
                "timestamp-ext",
                "d6ff00000000",
                "ext-mismatch",
                R("OT-WIRE-007", "OT-WIRE-010", "OT-WIRE-012")
            ),
            b.RefuseMp(
                kind,
                "coefficient-10e" + f.Digits + "-plus-one",
                header
                    + BidBits(
                        f,
                        0,
                        bias,
                        limit + 1,
                        !(limit + 1 < Big.Pow2(f.SmallCoefficientBits))
                    ),
                "non-canonical",
                R("OT-WIRE-301")
            ),
            b.RefuseMp(kind, "str-family", "a3312e35", "wrong-type", R("OT-WIRE-002")),
            b.RefuseMp(
                kind,
                "binary64-marker",
                "cb3ff8000000000000",
                "wrong-type",
                R("OT-WIRE-002")
            ),
            b.RefuseMp(
                kind,
                "bin-family",
                "c4" + Hex.Encode([(byte)width]) + one,
                "wrong-type",
                R("OT-WIRE-002")
            ),
        };
        var take = kind switch
        {
            "decimal32" => 18,
            "decimal64" => 20,
            _ => 26,
        };
        cases.AddRange(list.Take(take));
    }

    private static void Writes(Builder b, List<Case> cases, DecimalFormat f)
    {
        var kind = f.Kind;
        var foldRules = R("OT-WIRE-305");
        // negative zero folds to positive zero with the same exponent
        var folds = new List<(string Name, int Exponent)>
        {
            ("negative-zero", -2),
            ("negative-zero-exponent-0", 0),
            ("negative-zero-exponent-plus-3", 3),
        };
        var foldCount = kind == "decimal128" ? 3 : 2;
        foreach (var (name, exponent) in folds.Take(foldCount))
        {
            cases.Add(
                b.WriteFold(
                    kind,
                    name,
                    D(1, "0", exponent),
                    D(0, "0", exponent),
                    foldRules,
                    NegativeZeroGroup
                )
            );
        }

        var nanBits = new string('0', f.Bytes * 2 - 2);
        cases.Add(
            kind == "decimal128"
                ? b.WriteRefuse(
                    kind,
                    "nan",
                    Bits("fc" + nanBits),
                    "non-finite",
                    R("OT-WIRE-302"),
                    NonFiniteGroup
                )
                : b.WriteRefuse(
                    kind,
                    "nan",
                    Bits("7c" + nanBits),
                    "non-finite",
                    R("OT-WIRE-006", "OT-WIRE-302"),
                    NonFiniteGroup
                )
        );
        cases.Add(
            b.WriteRefuse(
                kind,
                "positive-infinity",
                Bits("78" + nanBits),
                "non-finite",
                R("OT-WIRE-006", "OT-WIRE-302"),
                NonFiniteGroup
            )
        );
        cases.Add(
            b.WriteRefuse(
                kind,
                "negative-infinity",
                Bits("f8" + nanBits),
                "non-finite",
                R("OT-WIRE-006", "OT-WIRE-302"),
                NonFiniteGroup
            )
        );
    }
}
