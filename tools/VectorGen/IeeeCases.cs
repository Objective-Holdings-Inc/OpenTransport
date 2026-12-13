// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using static VectorGen.Builder;

namespace VectorGen;

/// <summary>ieee.json: integers, binary floats and duration.</summary>
internal static class IeeeCases
{
    private static readonly string[] WasmGroup = ["dart-wasm-and-native-runner"];

    public static List<Case> Build(Builder b)
    {
        var cases = new List<Case>();
        Integers(b, cases);
        IntegerBoundaryCases.Integers(b, cases);
        Wide(b, cases);
        IntegerBoundaryCases.Wide(b, cases);
        Floats(b, cases);
        Duration(b, cases);
        IntegerBoundaryCases.Duration(b, cases);
        ReaderRuleCases.AddIeee(b, cases);
        return cases;
    }

    private static readonly string[] IntRules = R("OT-WIRE-100", "OT-WIRE-101", "OT-WIRE-102");

    private static void Integers(Builder b, List<Case> cases)
    {
        var golden = new (string Kind, (string Name, string Value)[] Values)[]
        {
            (
                "int8",
                [
                    ("min", "-128"),
                    ("minus-100", "-100"),
                    ("minus-33", "-33"),
                    ("minus-32", "-32"),
                    ("minus-1", "-1"),
                    ("zero", "0"),
                    ("one", "1"),
                    ("plus-100", "100"),
                    ("fixint-max", "127"),
                    ("minus-127", "-127"),
                ]
            ),
            (
                "int16",
                [
                    ("min", "-32768"),
                    ("minus-129", "-129"),
                    ("minus-128", "-128"),
                    ("minus-33", "-33"),
                    ("minus-1", "-1"),
                    ("zero", "0"),
                    ("plus-127", "127"),
                    ("plus-128", "128"),
                    ("plus-256", "256"),
                    ("max", "32767"),
                ]
            ),
            (
                "int32",
                [
                    ("min", "-2147483648"),
                    ("minus-32769", "-32769"),
                    ("minus-32768", "-32768"),
                    ("minus-129", "-129"),
                    ("minus-1", "-1"),
                    ("zero", "0"),
                    ("plus-255", "255"),
                    ("plus-65535", "65535"),
                    ("plus-65536", "65536"),
                    ("max", "2147483647"),
                ]
            ),
            (
                "int64",
                [
                    ("min", "-9223372036854775808"),
                    ("below-int32-min", "-2147483649"),
                    ("int32-min", "-2147483648"),
                    ("minus-1", "-1"),
                    ("zero", "0"),
                    ("uint32-max", "4294967295"),
                    ("above-uint32-max", "4294967296"),
                    ("above-2e53", "9007199254740993"),
                    ("below-max", "9223372036854775806"),
                    ("max", "9223372036854775807"),
                ]
            ),
            (
                "uint8",
                [
                    ("zero", "0"),
                    ("one", "1"),
                    ("fixint-max", "127"),
                    ("plus-128", "128"),
                    ("plus-129", "129"),
                    ("plus-200", "200"),
                    ("plus-254", "254"),
                    ("max", "255"),
                ]
            ),
            (
                "uint16",
                [
                    ("zero", "0"),
                    ("plus-255", "255"),
                    ("plus-256", "256"),
                    ("plus-257", "257"),
                    ("plus-1000", "1000"),
                    ("plus-32768", "32768"),
                    ("below-max", "65534"),
                    ("max", "65535"),
                ]
            ),
            (
                "uint32",
                [
                    ("zero", "0"),
                    ("plus-65535", "65535"),
                    ("plus-65536", "65536"),
                    ("plus-1000000", "1000000"),
                    ("int32-max", "2147483647"),
                    ("above-int32-max", "2147483648"),
                    ("below-max", "4294967294"),
                    ("max", "4294967295"),
                ]
            ),
            (
                "uint64",
                [
                    ("zero", "0"),
                    ("uint32-max", "4294967295"),
                    ("above-uint32-max", "4294967296"),
                    ("2e53", "9007199254740992"),
                    ("above-2e53", "9007199254740993"),
                    ("2e63", "9223372036854775808"),
                    ("below-max", "18446744073709551614"),
                    ("max", "18446744073709551615"),
                ]
            ),
        };
        foreach (var (kind, values) in golden)
        {
            foreach (var (name, value) in values)
            {
                if ((kind, name) is ("int8", "min") or ("uint64", "max"))
                {
                    cases.Add(b.Golden(kind, name, Int(value), IntRules));
                    continue;
                }

                if ((kind, name) == ("int16", "min"))
                {
                    cases.Add(
                        b.Golden(
                            kind,
                            name,
                            Int(value),
                            R("OT-WIRE-001", "OT-WIRE-100", "OT-WIRE-101", "OT-WIRE-102")
                        )
                    );
                    continue;
                }

                var wasm =
                    kind.EndsWith("64", System.StringComparison.Ordinal)
                    && BigInteger.Abs(Big.Parse(value)) >= Big.Pow2(53);
                cases.Add(
                    wasm
                        ? b.Golden(
                            kind,
                            name,
                            Int(value),
                            R("OT-WIRE-100", "OT-WIRE-101", "OT-WIRE-102", "OT-WIRE-701"),
                            WasmGroup
                        )
                        : b.Golden(kind, name, Int(value), IntRules)
                );
            }
        }

        // refusals: non-shortest, range, wrong-type, under-read, trailing-bytes
        var refusals = new (
            string Kind,
            string NonShortest,
            string Range,
            string Under,
            string Trailing
        )[]
        {
            ("int8", "d005", "cc80", "d0", "0500"),
            ("int16", "cd0005", "cd8000", "d1ff", "0500"),
            ("int32", "ce00000005", "ce80000000", "d2ffff", "ff00"),
            ("int64", "cf0000000000000005", "cf8000000000000000", "d3ffffffff", "7f00"),
            ("uint8", "cd0005", "ff", "cc", "0500"),
            ("uint16", "ce00000005", "ff", "cd01", "0500"),
            ("uint32", "cf0000000000000005", "ff", "ce000100", "0500"),
            ("uint64", "d3ffffffffffffffff", "ff", "cf00000000", "0500"),
        };
        foreach (var (kind, nonShortest, range, under, trailing) in refusals)
        {
            var seedName = kind switch
            {
                "int8" => "non-shortest",
                _ => "non-shortest-wider-format",
            };
            cases.Add(
                kind == "uint32"
                    ? b.RefuseMp(
                        "uint32",
                        "int32-format",
                        "d27fffffff",
                        "non-shortest",
                        R("OT-WIRE-101")
                    )
                    : b.RefuseMp(
                        kind,
                        seedName,
                        nonShortest,
                        "non-shortest",
                        kind == "uint64" ? R("OT-WIRE-007", "OT-WIRE-101") : R("OT-WIRE-101")
                    )
            );

            cases.Add(
                b.RefuseMp(
                    kind,
                    kind.StartsWith('u') ? "range-negative" : "range-above-max",
                    range,
                    "range",
                    R("OT-WIRE-100")
                )
            );
            cases.Add(
                b.RefuseMp(
                    kind,
                    "wrong-type-str",
                    "a131",
                    "wrong-type",
                    R("OT-WIRE-002", "OT-WIRE-100")
                )
            );
            cases.Add(b.RefuseMp(kind, "under-read", under, "under-read", R("OT-WIRE-003")));
            cases.Add(
                b.RefuseMp(
                    kind,
                    "trailing-bytes",
                    trailing,
                    "trailing-bytes",
                    R("OT-WIRE-004", "OT-WIRE-005")
                )
            );
        }
    }

    private static void Wide(Builder b, List<Case> cases)
    {
        var two = BigInteger.Pow(2, 64);
        var big = new (string Kind, (string Name, string Value)[] Values)[]
        {
            (
                "int128",
                [
                    ("zero", "0"),
                    ("one", "1"),
                    ("minus-one", "-1"),
                    ("small-still-ext", "5"),
                    ("above-2e53", "9007199254740993"),
                    ("2e63", "9223372036854775808"),
                    ("2e64", Big.Str(two)),
                    ("below-int64-min", "-9223372036854775809"),
                    ("max", "170141183460469231731687303715884105727"),
                    ("min", "-170141183460469231731687303715884105728"),
                ]
            ),
            (
                "uint128",
                [
                    ("zero", "0"),
                    ("one", "1"),
                    ("small-still-ext", "5"),
                    ("above-2e53", "9007199254740993"),
                    ("2e63", "9223372036854775808"),
                    ("uint64-max", "18446744073709551615"),
                    ("2e64", Big.Str(two)),
                    ("2e127", Big.Str(Big.Pow2(127))),
                    ("below-max", "340282366920938463463374607431768211454"),
                    ("max", "340282366920938463463374607431768211455"),
                ]
            ),
        };
        foreach (var (kind, values) in big)
        {
            foreach (var (name, value) in values)
            {
                var id = kind + "." + name;
                if (id is "int128.minus-one" or "uint128.max")
                {
                    cases.Add(b.Golden(kind, name, Int(value), R("OT-WIRE-104", "OT-WIRE-105")));
                    continue;
                }

                cases.Add(
                    b.Golden(
                        kind,
                        name,
                        Int(value),
                        R("OT-WIRE-104", "OT-WIRE-105", "OT-WIRE-700", "OT-WIRE-701"),
                        WasmGroup
                    )
                );
            }
        }

        var zero15 = new string('0', 30);
        var other = new[]
        {
            ("int128", "d816", "d815", "d810"),
            ("uint128", "d815", "d816", "d819"),
        };
        foreach (var (kind, otherCode, _, oddCode) in other)
        {
            var code = kind == "int128" ? "15" : "16";
            cases.Add(
                b.RefuseMp(kind, "int-family", "05", "wrong-type", R("OT-WIRE-002", "OT-WIRE-104"))
            );
            cases.Add(
                b.RefuseMp(
                    kind,
                    "other-assigned-code",
                    otherCode + zero15 + "05",
                    "ext-mismatch",
                    R("OT-WIRE-012")
                )
            );
            cases.Add(
                b.RefuseMp(
                    kind,
                    oddCode == "d810" ? "retired-code-0x10" : "reserved-code-0x19",
                    oddCode + zero15 + "05",
                    "ext-mismatch",
                    R("OT-WIRE-012", "OT-WIRE-013")
                )
            );
            cases.Add(
                b.RefuseMp(
                    kind,
                    "fixext-8",
                    "d7" + code + "0000000000000005",
                    "length",
                    R("OT-WIRE-012")
                )
            );
            cases.Add(
                b.RefuseMp(
                    kind,
                    "under-read",
                    "d8" + code + new string('0', 28),
                    "under-read",
                    R("OT-WIRE-003")
                )
            );
        }
    }

    private static void Floats(Builder b, List<Case> cases)
    {
        var plain = R("OT-WIRE-200", "OT-WIRE-203");
        var sub = R("OT-WIRE-200", "OT-WIRE-203", "OT-WIRE-205");
        var negZero = R("OT-WIRE-200", "OT-WIRE-203", "OT-WIRE-202");
        var ext = R("OT-WIRE-012", "OT-WIRE-200", "OT-WIRE-203");
        var extSub = R("OT-WIRE-012", "OT-WIRE-200", "OT-WIRE-203", "OT-WIRE-205");
        var extNeg = R("OT-WIRE-012", "OT-WIRE-200", "OT-WIRE-203", "OT-WIRE-202");

        // binary16 (14)
        var h = new (string Name, string Bits, string[] Rules)[]
        {
            ("zero", "0000", ext),
            ("minus-one", "bc00", ext),
            ("one", "3c00", ext),
            ("one-tenth", "2e66", ext),
            ("one-half", "3800", ext),
            ("two", "4000", ext),
            ("one-third", "3555", ext),
            ("hundred", "5640", ext),
            ("max-finite", "7bff", ext),
            ("min-normal", "0400", ext),
            ("max-subnormal", "03ff", extSub),
            ("min-subnormal", "0001", extSub),
        };
        cases.Add(b.Golden("binary16", "one-point-five", Bits("3e00"), plain));
        foreach (var (name, bits, rules) in h)
        {
            cases.Add(b.Golden("binary16", name, Bits(bits), rules));
        }

        cases.Add(b.Golden("binary16", "negative-zero", Bits("8000"), extNeg, ["negative-zero"]));

        // binary32 (16)
        cases.Add(b.Golden("binary32", "one-tenth", Bits("3dcccccd"), plain));
        var f = new (string Name, string Bits, string[] Rules)[]
        {
            ("zero", "00000000", plain),
            ("one", "3f800000", plain),
            ("minus-one", "bf800000", plain),
            ("one-point-five", "3fc00000", plain),
            ("one-half", "3f000000", plain),
            ("two", "40000000", plain),
            ("max-finite", "7f7fffff", plain),
            ("min-normal", "00800000", plain),
            ("max-subnormal", "007fffff", sub),
            ("min-subnormal", "00000001", sub),
            ("2e24", "4b800000", plain),
            ("2e24-plus-2", "4b800001", plain),
            ("one-hundred-million", "4cbebc20", plain),
        };
        foreach (var (name, bits, rules) in f)
        {
            cases.Add(b.Golden("binary32", name, Bits(bits), rules));
        }

        cases.Add(
            b.Golden("binary32", "negative-zero", Bits("80000000"), negZero, ["negative-zero"])
        );
        cases.Add(b.Golden("binary32", "1e21-threshold", Float("binary32", "1e+21"), plain));

        // binary64 (24)
        cases.Add(b.Golden("binary64", "one-point-five", Bits("3ff8000000000000"), plain));
        cases.Add(
            b.Golden(
                "binary64",
                "negative-zero",
                Bits("8000000000000000"),
                negZero,
                ["negative-zero"]
            )
        );
        cases.Add(b.Golden("binary64", "1e21-threshold", Bits("444b1ae4d6e2ef50"), plain));
        var d = new (string Name, string Text, string[] Rules)[]
        {
            ("zero", "0", plain),
            ("one", "1", plain),
            ("minus-one", "-1", plain),
            ("one-tenth", "0.1", plain),
            ("min-subnormal", "5e-324", sub),
            ("max-finite", "1.7976931348623157e+308", plain),
            ("min-normal", "2.2250738585072014e-308", plain),
            ("max-subnormal", "2.225073858507201e-308", sub),
            ("last-plain-integer", "100000000000000000000", plain),
            ("n21-k17", "123456789012345680000", plain),
            ("last-plain-fraction", "0.000001", plain),
            ("first-exponent-small", "1e-7", plain),
            ("2e53", "9007199254740992", plain),
            ("four-point-five", "4.5", plain),
            ("two-thousandth", "0.002", plain),
            ("rfc8785-sample", "333333333.3333333", plain),
            ("1e30", "1e+30", plain),
            ("2e63", "9223372036854776000", plain),
            ("three-tenths", "0.3", plain),
            ("point-one-plus-point-two", "0.30000000000000004", plain),
            ("one-third", "0.3333333333333333", plain),
        };
        foreach (var (name, text, rules) in d)
        {
            cases.Add(b.Golden("binary64", name, Float("binary64", text), rules));
        }

        // binary128 (16)
        var q = new (string Name, string Text, string[] Rules)[]
        {
            ("zero", "0", ext),
            ("one", "1", ext),
            ("minus-one", "-1", ext),
            ("one-point-five", "1.5", ext),
            ("one-tenth", "0.1", ext),
            ("min-subnormal", "6e-4966", extSub),
            ("max-finite", "1.189731495357231765085759326628007e+4932", ext),
            ("min-normal", "3.3621031431120935062626778173217526e-4932", ext),
            ("1e20", "100000000000000000000", ext),
            ("1e21-threshold", "1e+21", ext),
            ("last-plain-fraction", "0.000001", ext),
            ("first-exponent-small", "1e-7", ext),
            ("above-2e53", "9007199254740993", ext),
            ("2e113", "1.0384593717069655257060992658440192e+34", ext),
        };
        foreach (var (name, text, rules) in q)
        {
            cases.Add(b.Golden("binary128", name, Float("binary128", text), rules));
        }

        cases.Add(
            b.Golden(
                "binary128",
                "negative-zero",
                Bits("80000000000000000000000000000000"),
                extNeg,
                ["negative-zero"]
            )
        );
        cases.Add(
            b.Golden("binary128", "max-subnormal", Bits("0000ffffffffffffffffffffffffffff"), extSub)
        );

        // refusals
        var nf = new[] { "refuse-nan-infinity" };
        var nonFinite = R("OT-WIRE-201");
        cases.Add(b.RefuseMp("binary16", "quiet-nan", "d5187e00", "non-finite", nonFinite, nf));
        cases.Add(
            b.RefuseMp(
                "binary16",
                "signalling-nan-payload",
                "d5187d01",
                "non-finite",
                nonFinite,
                nf
            )
        );
        cases.Add(
            b.RefuseMp("binary16", "positive-infinity", "d5187c00", "non-finite", nonFinite, nf)
        );
        cases.Add(
            b.RefuseMp("binary16", "negative-infinity", "d518fc00", "non-finite", nonFinite, nf)
        );
        cases.Add(
            b.RefuseMp(
                "binary16",
                "binary32-marker",
                "ca3f800000",
                "wrong-type",
                R("OT-WIRE-002", "OT-WIRE-200")
            )
        );
        cases.Add(
            b.RefuseMp("binary16", "other-ext-code", "d5173c00", "ext-mismatch", R("OT-WIRE-012"))
        );
        cases.Add(
            b.RefuseMp("binary16", "other-fixext-width", "d6183c000000", "length", R("OT-WIRE-012"))
        );

        cases.Add(b.RefuseMp("binary32", "quiet-nan", "ca7fc00000", "non-finite", nonFinite, nf));
        cases.Add(
            b.RefuseMp(
                "binary32",
                "signalling-nan-payload",
                "ca7fa00001",
                "non-finite",
                nonFinite,
                nf
            )
        );
        cases.Add(
            b.RefuseMp("binary32", "positive-infinity", "ca7f800000", "non-finite", nonFinite, nf)
        );
        cases.Add(
            b.RefuseMp("binary32", "negative-infinity", "caff800000", "non-finite", nonFinite, nf)
        );
        cases.Add(
            b.RefuseMp(
                "binary32",
                "binary64-marker",
                "cb3ff8000000000000",
                "wrong-type",
                R("OT-WIRE-002", "OT-WIRE-200")
            )
        );
        cases.Add(
            b.RefuseMp(
                "binary32",
                "int-family",
                "01",
                "wrong-type",
                R("OT-WIRE-002", "OT-WIRE-200")
            )
        );
        cases.Add(b.RefuseMp("binary32", "under-read", "ca3f80", "under-read", R("OT-WIRE-003")));

        cases.Add(
            b.RefuseMp("binary64", "quiet-nan", "cb7ff8000000000000", "non-finite", nonFinite, nf)
        );
        cases.Add(
            b.RefuseMp(
                "binary64",
                "signalling-nan-payload",
                "cb7ff0000000000001",
                "non-finite",
                nonFinite,
                nf
            )
        );
        cases.Add(
            b.RefuseMp(
                "binary64",
                "nan-with-payload",
                "cb7ff8000000000123",
                "non-finite",
                nonFinite,
                nf
            )
        );
        cases.Add(
            b.RefuseMp(
                "binary64",
                "positive-infinity",
                "cb7ff0000000000000",
                "non-finite",
                nonFinite,
                nf
            )
        );
        cases.Add(
            b.RefuseMp(
                "binary64",
                "negative-infinity",
                "cbfff0000000000000",
                "non-finite",
                nonFinite,
                nf
            )
        );
        cases.Add(
            b.RefuseMp(
                "binary64",
                "binary32-marker",
                "ca3f800000",
                "wrong-type",
                R("OT-WIRE-002", "OT-WIRE-200")
            )
        );
        cases.Add(
            b.RefuseMp(
                "binary64",
                "int-family",
                "01",
                "wrong-type",
                R("OT-WIRE-002", "OT-WIRE-200")
            )
        );

        cases.Add(
            b.RefuseMp(
                "binary128",
                "quiet-nan",
                "d8177fff8000" + new string('0', 24),
                "non-finite",
                nonFinite,
                nf
            )
        );
        cases.Add(
            b.RefuseMp(
                "binary128",
                "signalling-nan-payload",
                "d8177fff0000" + new string('0', 23) + "1",
                "non-finite",
                nonFinite,
                nf
            )
        );
        cases.Add(
            b.RefuseMp(
                "binary128",
                "positive-infinity",
                "d8177fff" + new string('0', 28),
                "non-finite",
                nonFinite,
                nf
            )
        );
        cases.Add(
            b.RefuseMp(
                "binary128",
                "negative-infinity",
                "d817ffff" + new string('0', 28),
                "non-finite",
                nonFinite,
                nf
            )
        );
        cases.Add(
            b.RefuseMp(
                "binary128",
                "binary64-marker",
                "cb3ff8000000000000",
                "wrong-type",
                R("OT-WIRE-002", "OT-WIRE-200")
            )
        );
        cases.Add(
            b.RefuseMp(
                "binary128",
                "other-ext-code",
                "d816" + new string('0', 32),
                "ext-mismatch",
                R("OT-WIRE-012")
            )
        );
        cases.Add(
            b.RefuseMp(
                "binary128",
                "other-fixext-width",
                "d717" + new string('0', 16),
                "length",
                R("OT-WIRE-012")
            )
        );

        // writer refusals
        var writeRules = R("OT-WIRE-006", "OT-WIRE-201");
        cases.Add(b.WriteRefuse("binary16", "nan", Bits("7e00"), "non-finite", writeRules, nf));
        cases.Add(
            b.WriteRefuse(
                "binary16",
                "positive-infinity",
                Bits("7c00"),
                "non-finite",
                writeRules,
                nf
            )
        );
        cases.Add(
            b.WriteRefuse(
                "binary16",
                "negative-infinity",
                Bits("fc00"),
                "non-finite",
                writeRules,
                nf
            )
        );
        cases.Add(b.WriteRefuse("binary32", "nan", Bits("7fc00000"), "non-finite", writeRules, nf));
        cases.Add(
            b.WriteRefuse(
                "binary32",
                "positive-infinity",
                Bits("7f800000"),
                "non-finite",
                writeRules,
                nf
            )
        );
        cases.Add(
            b.WriteRefuse(
                "binary32",
                "negative-infinity",
                Bits("ff800000"),
                "non-finite",
                writeRules,
                nf
            )
        );
        cases.Add(
            b.WriteRefuse("binary64", "nan", Bits("7ff8000000000000"), "non-finite", writeRules, nf)
        );
        cases.Add(
            b.WriteRefuse(
                "binary64",
                "positive-infinity",
                Bits("7ff0000000000000"),
                "non-finite",
                writeRules,
                nf
            )
        );
        cases.Add(
            b.WriteRefuse(
                "binary64",
                "negative-infinity",
                Bits("fff0000000000000"),
                "non-finite",
                writeRules,
                nf
            )
        );
        cases.Add(
            b.WriteRefuse(
                "binary128",
                "nan",
                Bits("7fff8000000000000000000000000000"),
                "non-finite",
                writeRules,
                nf
            )
        );
        cases.Add(
            b.WriteRefuse(
                "binary128",
                "positive-infinity",
                Bits("7fff0000000000000000000000000000"),
                "non-finite",
                writeRules,
                nf
            )
        );
        cases.Add(
            b.WriteRefuse(
                "binary128",
                "negative-infinity",
                Bits("ffff0000000000000000000000000000"),
                "non-finite",
                writeRules,
                nf
            )
        );
    }

    private static void Duration(Builder b, List<Case> cases)
    {
        var rules = R("OT-WIRE-101", "OT-WIRE-416");
        var wasm = R("OT-WIRE-101", "OT-WIRE-416", "OT-WIRE-701");
        (string, string)[] values =
        [
            ("zero", "0"),
            ("one-microsecond", "1"),
            ("minus-one-microsecond", "-1"),
            ("one-second", "1000000"),
            ("one-day", "86400000000"),
            ("minus-one-day", "-86400000000"),
        ];
        foreach (var (name, value) in values)
        {
            cases.Add(b.Golden("duration", name, Int(value), rules));
        }

        cases.Add(b.Golden("duration", "max", Int("9223372036854775807"), wasm, WasmGroup));
        cases.Add(b.Golden("duration", "min", Int("-9223372036854775808"), wasm, WasmGroup));
        cases.Add(
            b.RefuseMp(
                "duration",
                "wrong-type-iso-text",
                "a45054315 3".Replace(" ", string.Empty),
                "wrong-type",
                R("OT-WIRE-002", "OT-WIRE-416")
            )
        );
        cases.Add(
            b.RefuseMp(
                "duration",
                "range-above-int64",
                "cf8000000000000000",
                "range",
                R("OT-WIRE-100", "OT-WIRE-416")
            )
        );
        cases.Add(
            b.RefuseMp(
                "duration",
                "non-shortest",
                "d10005",
                "non-shortest",
                R("OT-WIRE-101", "OT-WIRE-416")
            )
        );
        cases.Add(
            b.WriteRefuse(
                "duration",
                "sub-microsecond-ticks",
                new VNanos(1500),
                "sub-microsecond",
                R("OT-WIRE-415")
            )
        );
        cases.Add(
            b.WriteRefuse(
                "duration",
                "sub-microsecond-negative",
                new VNanos(-999),
                "sub-microsecond",
                R("OT-WIRE-415")
            )
        );
    }

    /// <summary>The bits of the value a canonical text denotes, from the reference reader.</summary>
    private static VBits Float(string kind, string text)
    {
        var bits =
            Codec.RoundedBits(kind, text)
            ?? throw new System.InvalidOperationException(kind + " " + text + " overflows");
        var canonical = FloatFormat.ForKind(kind).Text(bits);
        return canonical == text
            ? new VBits(bits)
            : throw new System.InvalidOperationException(
                $"{kind} source text {text} is not canonical; the writer says {canonical}"
            );
    }
}
