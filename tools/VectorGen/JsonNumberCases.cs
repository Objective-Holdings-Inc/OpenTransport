// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using static VectorGen.Builder;

namespace VectorGen;

/// <summary>json-numbers.json: refusals of number texts for every numeric kind.</summary>
internal static class JsonNumberCases
{
    private static readonly string[] DecimalText = ["decimal-text"];
    private static readonly string[] Whitespace = ["refuse-whitespace"];

    public static List<Case> Build(Builder b)
    {
        var cases = new List<Case>();
        Integers(b, cases);
        Floats(b, cases);
        foreach (
            var f in new[]
            {
                DecimalFormat.Decimal32,
                DecimalFormat.Decimal64,
                DecimalFormat.Decimal128,
            }
        )
        {
            Decimals(b, cases, f);
        }

        cases.Add(
            b.RefuseJs("duration", "text.fraction", "1.5", "non-canonical-text", R("OT-WIRE-416"))
        );
        cases.Add(
            b.RefuseJs("duration", "text.exponent", "1e3", "non-canonical-text", R("OT-WIRE-416"))
        );
        cases.Add(
            b.RefuseJs("duration", "text.iso-text", "\"PT1S\"", "wrong-type", R("OT-WIRE-416"))
        );
        cases.Add(
            b.RefuseJs(
                "duration",
                "text.clock-text",
                "\"00:00:01\"",
                "wrong-type",
                R("OT-WIRE-416")
            )
        );
        cases.Add(
            b.RefuseJs(
                "duration",
                "text.above-int64",
                "9223372036854775808",
                "range",
                R("OT-WIRE-416")
            )
        );
        cases.Add(
            b.RefuseJs(
                "duration",
                "text.trailing-space",
                "1 ",
                "syntax",
                R("OT-WIRE-020"),
                Whitespace,
                status: "decided",
                openPoint: "P3"
            )
        );

        // whitespace outside strings (design lock D16)
        cases.Add(
            b.RefuseJs(
                "int32",
                "text.leading-space",
                " 1",
                "syntax",
                R("OT-WIRE-020"),
                Whitespace,
                status: "decided",
                openPoint: "P3"
            )
        );
        cases.Add(
            b.RefuseJs(
                "int32",
                "text.trailing-newline",
                "1\n",
                "syntax",
                R("OT-WIRE-020"),
                Whitespace,
                status: "decided",
                openPoint: "P3"
            )
        );
        cases.Add(
            b.RefuseJs(
                "uint64",
                "text.leading-tab",
                "\t1",
                "syntax",
                R("OT-WIRE-020"),
                Whitespace,
                status: "decided",
                openPoint: "P3"
            )
        );
        cases.Add(
            b.RefuseJs(
                "binary64",
                "text.trailing-space",
                "1.5 ",
                "syntax",
                R("OT-WIRE-020"),
                Whitespace,
                status: "decided",
                openPoint: "P3"
            )
        );
        cases.Add(
            b.RefuseJs(
                "decimal128",
                "text.leading-space",
                " 1.50",
                "syntax",
                R("OT-WIRE-020"),
                Whitespace.Concat(DecimalText).ToArray(),
                status: "decided",
                openPoint: "P3"
            )
        );
        ReaderRuleCases.AddJsonNumbers(b, cases);
        return cases;
    }

    private static void Integers(Builder b, List<Case> cases)
    {
        foreach (
            var kind in new[]
            {
                "int8",
                "int16",
                "int32",
                "int64",
                "uint8",
                "uint16",
                "uint32",
                "uint64",
                "int128",
                "uint128",
            }
        )
        {
            var unsigned = kind.StartsWith('u');
            var above = Big.Str(Kinds.Max(kind) + 1);
            var rangeRule = Kinds.IsWideInteger(kind) ? "OT-WIRE-105" : "OT-WIRE-100";
            cases.Add(
                b.RefuseJs(kind, "text.negative-zero", "-0", "non-canonical-text", R("OT-WIRE-102"))
            );
            cases.Add(
                b.RefuseJs(
                    kind,
                    "text.fraction-zero",
                    "1.0",
                    "non-canonical-text",
                    R("OT-WIRE-102")
                )
            );
            cases.Add(
                b.RefuseJs(kind, "text.exponent", "1e3", "non-canonical-text", R("OT-WIRE-102"))
            );
            cases.Add(b.RefuseJs(kind, "text.quoted", "\"1\"", "wrong-type", R("OT-WIRE-102")));
            cases.Add(
                unsigned
                    ? b.RefuseJs(
                        kind,
                        "text.leading-zero",
                        "01",
                        "syntax",
                        R("OT-WIRE-020", "OT-WIRE-102")
                    )
                    : b.RefuseJs(
                        kind,
                        "text.plus-sign",
                        "+1",
                        "syntax",
                        R("OT-WIRE-020", "OT-WIRE-102")
                    )
            );
            cases.Add(
                b.RefuseJs(kind, "text.above-max", above, "range", R("OT-WIRE-102", rangeRule))
            );
            cases.Add(
                b.RefuseJs(
                    kind,
                    "text.too-long",
                    new string('1', Kinds.MaxText(kind) + 1),
                    "too-long",
                    R("OT-WIRE-103")
                )
            );
        }
    }

    private static void Floats(Builder b, List<Case> cases)
    {
        cases.Add(
            b.RefuseJs(
                "binary16",
                "text.max-not-shortest",
                "65504",
                "non-canonical-text",
                R("OT-WIRE-203")
            )
        );
        cases.Add(b.RefuseJs("binary16", "text.overflow", "65520", "range", R("OT-WIRE-204")));
        cases.Add(
            b.RefuseJs(
                "binary16",
                "text.fraction-zero",
                "1.0",
                "non-canonical-text",
                R("OT-WIRE-203")
            )
        );
        cases.Add(b.RefuseJs("binary16", "text.nan", "NaN", "syntax", R("OT-WIRE-020")));
        cases.Add(
            b.RefuseJs("binary16", "text.too-long", "0.0000012345", "too-long", R("OT-WIRE-206"))
        );

        cases.Add(
            b.RefuseJs(
                "binary32",
                "text.double-digits",
                "0.10000000149011612",
                "non-canonical-text",
                R("OT-WIRE-203")
            )
        );
        cases.Add(
            b.RefuseJs(
                "binary32",
                "text.rounds-to-neighbour",
                "16777217",
                "non-canonical-text",
                R("OT-WIRE-203")
            )
        );
        cases.Add(b.RefuseJs("binary32", "text.overflow", "1e+39", "range", R("OT-WIRE-204")));
        cases.Add(b.RefuseJs("binary32", "text.infinity", "Infinity", "syntax", R("OT-WIRE-020")));
        cases.Add(
            b.RefuseJs(
                "binary32",
                "text.too-long",
                new string('1', 23),
                "too-long",
                R("OT-WIRE-206")
            )
        );

        cases.Add(
            b.RefuseJs(
                "binary64",
                "text.dotnet-exponent-layout",
                "1E+21",
                "non-canonical-text",
                R("OT-WIRE-203")
            )
        );
        cases.Add(
            b.RefuseJs(
                "binary64",
                "text.fraction-zero",
                "1.0",
                "non-canonical-text",
                R("OT-WIRE-203")
            )
        );
        cases.Add(
            b.RefuseJs(
                "binary64",
                "text.exponent-without-sign",
                "1e21",
                "non-canonical-text",
                R("OT-WIRE-203")
            )
        );
        cases.Add(b.RefuseJs("binary64", "text.overflow", "1e+309", "range", R("OT-WIRE-204")));
        cases.Add(
            b.RefuseJs(
                "binary64",
                "text.underflow-to-zero",
                "1e-400",
                "non-canonical-text",
                R("OT-WIRE-203")
            )
        );
        cases.Add(
            b.RefuseJs(
                "binary64",
                "text.above-2e53-odd",
                "9007199254740993",
                "non-canonical-text",
                R("OT-WIRE-203", "OT-WIRE-025")
            )
        );
        cases.Add(
            b.RefuseJs(
                "binary64",
                "text.too-long",
                new string('1', 26),
                "too-long",
                R("OT-WIRE-206")
            )
        );

        cases.Add(
            b.RefuseJs(
                "binary128",
                "text.more-digits-than-shortest",
                "0.10000000000000000000000000000000000001",
                "non-canonical-text",
                R("OT-WIRE-203")
            )
        );
        cases.Add(b.RefuseJs("binary128", "text.overflow", "1e+4933", "range", R("OT-WIRE-204")));
        cases.Add(
            b.RefuseJs(
                "binary128",
                "text.fraction-zero",
                "1.0",
                "non-canonical-text",
                R("OT-WIRE-203")
            )
        );
        cases.Add(b.RefuseJs("binary128", "text.nan", "NaN", "syntax", R("OT-WIRE-020")));
        cases.Add(
            b.RefuseJs(
                "binary128",
                "text.too-long",
                new string('1', 45),
                "too-long",
                R("OT-WIRE-206")
            )
        );
    }

    /// <summary>The id of the text one digit over the precision: decimal32 holds 7 digits, decimal64 16 and decimal128 34.</summary>
    private static string DigitName(int digits) =>
        digits switch
        {
            8 => "eight-digits",
            17 => "seventeen-digits",
            35 => "thirty-five-digits",
            _ => throw new System.InvalidOperationException($"no id for a {digits}-digit text"),
        };

    private static void Decimals(Builder b, List<Case> cases, DecimalFormat f)
    {
        var kind = f.Kind;
        var p = f.Digits;
        var adjustedMax = f.MaxExponent + p - 1;
        var seedKind = kind == "decimal128";
        var tooMany = seedKind
            ? "12345678901234567890123456789012345"
            : new string('1', p + 1).Replace("11", "12", System.StringComparison.Ordinal);
        var list = new List<(
            string Name,
            string Text,
            string Reason,
            string[] Rules,
            string[] Groups
        )>
        {
            ("lowercase-e", "1e+3", "non-canonical-text", R("OT-WIRE-306"), DecimalText),
            ("exponent-leading-zero", "1E+03", "non-canonical-text", R("OT-WIRE-306"), DecimalText),
            (
                "negative-zero",
                "-0",
                "negative-zero",
                R("OT-WIRE-304"),
                ["decimal-text", "negative-zero"]
            ),
            (
                "plain-below-threshold",
                "0.0000001",
                "non-canonical-text",
                R("OT-WIRE-306"),
                DecimalText
            ),
            (
                "exponent-above-max",
                "1E+" + (adjustedMax + 1),
                "range",
                R("OT-WIRE-307"),
                DecimalText
            ),
            (DigitName(tooMany.Length), tooMany, "range", R("OT-WIRE-307"), DecimalText),
            (
                "uppercase-e-without-sign",
                "1E3",
                "non-canonical-text",
                R("OT-WIRE-306"),
                DecimalText
            ),
            ("leading-zero", "01", "syntax", R("OT-WIRE-020"), DecimalText),
            ("plus-sign", "+1", "syntax", R("OT-WIRE-020"), DecimalText),
            (
                "negative-zero-two-places",
                "-0.00",
                "negative-zero",
                R("OT-WIRE-304"),
                ["decimal-text", "negative-zero"]
            ),
            (
                "negative-zero-exponent",
                "-0E+3",
                "negative-zero",
                R("OT-WIRE-304"),
                ["decimal-text", "negative-zero"]
            ),
            ("clamp-exponent", "1.5E+" + adjustedMax, "range", R("OT-WIRE-307"), DecimalText),
            (
                "exponent-below-min",
                "1E-" + (-f.MinExponent + 1),
                "range",
                R("OT-WIRE-307"),
                DecimalText
            ),
            (
                "trailing-zero-coefficient",
                "1000E+0",
                "non-canonical-text",
                R("OT-WIRE-306"),
                DecimalText
            ),
            (
                "redundant-fraction-zero",
                "1.0E+0",
                "non-canonical-text",
                R("OT-WIRE-306"),
                DecimalText
            ),
            ("quoted", "\"1.5\"", "wrong-type", R("OT-WIRE-002"), DecimalText),
            (
                "too-long",
                new string('1', f.LongestText + 1),
                "too-long",
                R("OT-WIRE-308"),
                DecimalText
            ),
            (
                "power-of-ten-digits",
                "1" + new string('0', p),
                "range",
                R("OT-WIRE-307"),
                DecimalText
            ),
            (
                "zero-with-large-exponent",
                "0E+" + (f.MaxExponent + 1),
                "range",
                R("OT-WIRE-307"),
                DecimalText
            ),
            ("nan", "NaN", "syntax", R("OT-WIRE-020"), DecimalText),
            ("exponent-without-digits", "1E+", "syntax", R("OT-WIRE-020"), DecimalText),
            ("array", "[1]", "wrong-type", R("OT-WIRE-002"), DecimalText),
            ("infinity", "Infinity", "syntax", R("OT-WIRE-020"), DecimalText),
            ("leading-dot", ".5", "syntax", R("OT-WIRE-020"), DecimalText),
            ("trailing-dot", "1.", "syntax", R("OT-WIRE-020"), DecimalText),
            ("boolean", "true", "wrong-type", R("OT-WIRE-002"), DecimalText),
        };
        var take = kind switch
        {
            "decimal32" => 18,
            "decimal64" => 20,
            _ => 26,
        };
        var drop = new[]
        {
            "boolean",
            "trailing-dot",
            "leading-dot",
            "infinity",
            "array",
            "exponent-without-digits",
            "nan",
            "zero-with-large-exponent",
        };
        var chosen = list.Where(c => seedKind || !drop.Take(list.Count - take).Contains(c.Name))
            .Take(take);
        foreach (var (name, text, reason, rules, groups) in chosen)
        {
            cases.Add(b.RefuseJs(kind, "text." + name, text, reason, rules, groups));
        }
    }
}
