// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Collections.Generic;
using static VectorGen.Builder;

namespace VectorGen;

/// <summary>
/// The wire safety of <c>flags</c> (OT-WIRE-501) on both wires: a flags value is an integer in the form of its
/// underlying kind, a bit outside the union of the declared member values is <c>flags-mask</c>, and nothing else is
/// masked, clipped or coerced. The reason of each refusal follows the order of OT-WIRE-007 for one token: the format
/// of the token, then its shortest form, then the range of the underlying kind, and only then the mask.
/// Types: <c>Permission</c> (uint8; 1, 2, 4), <c>Access</c> (uint8; 0, 1 and the two-bit member 12) and
/// <c>Mask64</c> (uint64; 1 and the top bit).
/// </summary>
internal static class FlagsCases
{
    private static V N => new VNull();

    public static void Add(Builder b, List<Case> cases)
    {
        Permission(b, cases);
        NonIntegers(b, cases);
        Containers(b, cases);
        Access(b, cases);
        Mask64(b, cases);
        Mask8(b, cases);
    }

    /// <summary>
    /// <c>Mask8</c> is an <c>int8</c> flags type that declares 1, 2 and 64, so its mask is 67 and the sign bit is
    /// not in it. An integer is judged as a value of the signed kind first (<c>range</c>), then the mask: a negative
    /// value is in range and has the sign bit, so it is <c>flags-mask</c> (point P52).
    /// </summary>
    private static void Mask8(Builder b, List<Case> cases)
    {
        const string slot = "Mask8";
        var rule = R("OT-WIRE-501");
        cases.Add(b.Golden("flags", "int8-zero", Int(0), rule, slot: slot));
        cases.Add(b.Golden("flags", "int8-low-and-mid", Int(3), rule, slot: slot));
        cases.Add(b.Golden("flags", "int8-every-declared-bit", Int(67), rule, slot: slot));

        var mask = R("OT-WIRE-007", "OT-WIRE-501");
        cases.Add(
            b.RefuseMp("flags", "int8-negative-one-msgpack", "ff", "flags-mask", mask, slot: slot)
        );
        cases.Add(
            b.RefuseJs("flags", "int8-negative-one-json", "-1", "flags-mask", mask, slot: slot)
        );
        cases.Add(
            b.RefuseMp("flags", "int8-minimum-msgpack", "d080", "flags-mask", mask, slot: slot)
        );
        cases.Add(b.RefuseJs("flags", "int8-minimum-json", "-128", "flags-mask", mask, slot: slot));
        cases.Add(
            b.RefuseMp("flags", "int8-maximum-msgpack", "7f", "flags-mask", mask, slot: slot)
        );
        cases.Add(b.RefuseJs("flags", "int8-maximum-json", "127", "flags-mask", mask, slot: slot));
        cases.Add(
            b.RefuseMp("flags", "int8-undeclared-bit-msgpack", "04", "flags-mask", mask, slot: slot)
        );
        cases.Add(
            b.RefuseJs("flags", "int8-undeclared-bit-json", "4", "flags-mask", mask, slot: slot)
        );

        var range = R("OT-WIRE-007", "OT-WIRE-100", "OT-WIRE-501");
        var rangeJson = R("OT-WIRE-007", "OT-WIRE-102", "OT-WIRE-501");
        cases.Add(
            b.RefuseMp("flags", "int8-above-range-128-msgpack", "cc80", "range", range, slot: slot)
        );
        cases.Add(
            b.RefuseJs("flags", "int8-above-range-128-json", "128", "range", rangeJson, slot: slot)
        );
        cases.Add(
            b.RefuseMp("flags", "int8-above-range-200-msgpack", "ccc8", "range", range, slot: slot)
        );
        cases.Add(
            b.RefuseJs("flags", "int8-above-range-200-json", "200", "range", rangeJson, slot: slot)
        );
        cases.Add(
            b.RefuseMp("flags", "int8-below-range-msgpack", "d1ff7f", "range", range, slot: slot)
        );
        cases.Add(
            b.RefuseJs("flags", "int8-below-range-json", "-129", "range", rangeJson, slot: slot)
        );
        cases.Add(
            b.WriteRefuse(
                "flags",
                "int8-negative-one",
                Int(-1),
                "flags-mask",
                R("OT-WIRE-006", "OT-WIRE-501"),
                slot: slot
            )
        );
    }

    private static void Permission(Builder b, List<Case> cases)
    {
        const string slot = "Permission";
        var rule = R("OT-WIRE-501");
        cases.Add(b.Golden("flags", "read-write", Int(3), rule, slot: slot));

        // A bit outside the mask, at the top of the underlying kind and with every bit set.
        cases.Add(b.RefuseMp("flags", "top-bit-msgpack", "cc80", "flags-mask", rule, slot: slot));
        cases.Add(b.RefuseJs("flags", "top-bit-json", "128", "flags-mask", rule, slot: slot));
        cases.Add(b.RefuseMp("flags", "all-bits-msgpack", "ccff", "flags-mask", rule, slot: slot));
        cases.Add(b.RefuseJs("flags", "all-bits-json", "255", "flags-mask", rule, slot: slot));
        cases.Add(
            b.WriteRefuse(
                "flags",
                "bit-outside-mask",
                Int(8),
                "flags-mask",
                R("OT-WIRE-006", "OT-WIRE-501"),
                slot: slot
            )
        );

        // The writer holds a typed value, so 256 is refused for the bits it carries outside the mask, not as range.
        cases.Add(
            b.WriteRefuse(
                "flags",
                "above-range-256",
                Int(256),
                "flags-mask",
                R("OT-WIRE-006", "OT-WIRE-501"),
                slot: slot
            )
        );

        // A negative value is outside the range of an unsigned underlying kind: the integer is refused as a
        // value of the kind (range) before the mask is looked at, although -1 has every mask bit set.
        var negative = R("OT-WIRE-007", "OT-WIRE-100", "OT-WIRE-501");
        var negativeJson = R("OT-WIRE-007", "OT-WIRE-102", "OT-WIRE-501");
        cases.Add(b.RefuseMp("flags", "negative-one-msgpack", "ff", "range", negative, slot: slot));
        cases.Add(
            b.RefuseJs("flags", "negative-one-json", "-1", "range", negativeJson, slot: slot)
        );
        cases.Add(
            b.RefuseMp("flags", "negative-int8-min-msgpack", "d080", "range", negative, slot: slot)
        );
        cases.Add(
            b.RefuseJs(
                "flags",
                "negative-three-digits-json",
                "-99",
                "range",
                negativeJson,
                slot: slot
            )
        );

        // Above the range of the underlying kind (bit 8 and higher are outside the mask too, but range comes first).
        cases.Add(
            b.RefuseMp("flags", "above-range-256-msgpack", "cd0100", "range", negative, slot: slot)
        );
        cases.Add(
            b.RefuseJs("flags", "above-range-256-json", "256", "range", negativeJson, slot: slot)
        );
        cases.Add(
            b.RefuseMp(
                "flags",
                "above-range-uint64-max-msgpack",
                "cfffffffffffffffff",
                "range",
                negative,
                slot: slot
            )
        );
        cases.Add(
            b.RefuseJs(
                "flags",
                "longer-than-the-kind-json",
                "1000",
                "too-long",
                R("OT-WIRE-007", "OT-WIRE-103", "OT-WIRE-501"),
                slot: slot
            )
        );

        // A valid mask in a longer integer format is not shortest, whatever its bits; the shortest form is judged
        // before the mask.
        var shortest = R("OT-WIRE-101", "OT-WIRE-501");
        cases.Add(
            b.RefuseMp(
                "flags",
                "non-shortest-uint8-format",
                "cc05",
                "non-shortest",
                shortest,
                slot: slot
            )
        );
        cases.Add(
            b.RefuseMp(
                "flags",
                "non-shortest-int8-format",
                "d005",
                "non-shortest",
                shortest,
                slot: slot
            )
        );
        cases.Add(
            b.RefuseMp(
                "flags",
                "non-shortest-before-mask",
                "cc08",
                "non-shortest",
                R("OT-WIRE-007", "OT-WIRE-101", "OT-WIRE-501"),
                slot: slot
            )
        );
        cases.Add(
            b.RefuseJs(
                "flags",
                "leading-zero-json",
                "05",
                "syntax",
                R("OT-WIRE-020", "OT-WIRE-102", "OT-WIRE-501"),
                slot: slot
            )
        );
    }

    /// <summary>Every token that is not an integer is refused as it is, never read as the integer it holds.</summary>
    private static void NonIntegers(Builder b, List<Case> cases)
    {
        const string slot = "Permission";
        var wrong = R("OT-WIRE-002", "OT-WIRE-501");
        void Mp(string name, string hex, string reason, string[] rules) =>
            cases.Add(b.RefuseMp("flags", name, hex, reason, rules, slot: slot));
        void Js(string name, string text, string reason, string[] rules) =>
            cases.Add(b.RefuseJs("flags", name, text, reason, rules, slot: slot));

        Mp("float32-holding-3-msgpack", "ca40400000", "wrong-type", wrong);
        Mp("float64-holding-3-msgpack", "cb4008000000000000", "wrong-type", wrong);
        Mp("float64-zero-msgpack", "cb0000000000000000", "wrong-type", wrong);
        Mp("str-3-msgpack", "a133", "wrong-type", wrong);
        Mp("true-msgpack", "c3", "wrong-type", wrong);
        Mp("false-msgpack", "c2", "wrong-type", wrong);
        Mp("bin-msgpack", "c40103", "wrong-type", wrong);
        Mp("array-holding-3-msgpack", "9103", "wrong-type", wrong);
        Mp("fixext-1-msgpack", "d40103", "wrong-type", R("OT-WIRE-015", "OT-WIRE-501"));
        Mp("timestamp-msgpack", "d6ff00000001", "wrong-type", R("OT-WIRE-015", "OT-WIRE-501"));
        Mp("nil-msgpack", "c0", "null-not-allowed", R("OT-WIRE-007", "OT-WIRE-550", "OT-WIRE-501"));

        var text = R("OT-WIRE-102", "OT-WIRE-501");
        Js("fraction-json", "1.5", "non-canonical-text", text);
        Js("exponent-json", "1e0", "non-canonical-text", text);
        Js("fraction-holding-3-json", "3.0", "non-canonical-text", text);
        Js("negative-zero-json", "-0", "non-canonical-text", text);
        Js("quoted-3-json", "\"3\"", "wrong-type", wrong);
        Js("true-json", "true", "wrong-type", wrong);
        Js("false-json", "false", "wrong-type", wrong);
        Js("array-holding-3-json", "[3]", "wrong-type", wrong);
        Js("object-json", "{}", "wrong-type", wrong);
        Js("null-json", "null", "null-not-allowed", R("OT-WIRE-007", "OT-WIRE-550", "OT-WIRE-501"));
    }

    /// <summary>A flags value in a list and in a nullable slot: the same rules per item, and null only where declared.</summary>
    private static void Containers(Builder b, List<Case> cases)
    {
        var list = R("OT-WIRE-501", "OT-WIRE-510");
        var nullable = R("OT-WIRE-501", "OT-WIRE-550");
        cases.Add(
            b.Golden(
                "flags",
                "in-list",
                Items(Int(1), Int(0), Int(7)),
                list,
                slot: "list<Permission>"
            )
        );
        cases.Add(b.Golden("flags", "nullable-null", N, nullable, slot: "nullable<Permission>"));
        cases.Add(
            b.Golden("flags", "nullable-present", Int(5), nullable, slot: "nullable<Permission>")
        );

        const string inList = "list<Permission>";
        cases.Add(
            b.RefuseMp(
                "flags",
                "list-item-bit-outside-mask-msgpack",
                "93010801",
                "flags-mask",
                list,
                slot: inList
            )
        );
        cases.Add(
            b.RefuseJs(
                "flags",
                "list-item-bit-outside-mask-json",
                "[1,8,1]",
                "flags-mask",
                list,
                slot: inList
            )
        );
        cases.Add(
            b.RefuseMp(
                "flags",
                "list-item-negative-msgpack",
                "9201ff",
                "range",
                R("OT-WIRE-100", "OT-WIRE-501", "OT-WIRE-510"),
                slot: inList
            )
        );
        cases.Add(
            b.RefuseJs(
                "flags",
                "list-item-negative-json",
                "[1,-1]",
                "range",
                R("OT-WIRE-102", "OT-WIRE-501", "OT-WIRE-510"),
                slot: inList
            )
        );
        cases.Add(
            b.RefuseMp(
                "flags",
                "list-item-float-msgpack",
                "9201cb3ff8000000000000",
                "wrong-type",
                R("OT-WIRE-002", "OT-WIRE-501", "OT-WIRE-510"),
                slot: inList
            )
        );
        cases.Add(
            b.RefuseJs(
                "flags",
                "list-item-fraction-json",
                "[1,1.5]",
                "non-canonical-text",
                R("OT-WIRE-102", "OT-WIRE-501", "OT-WIRE-510"),
                slot: inList
            )
        );
        cases.Add(
            b.RefuseMp(
                "flags",
                "list-item-nil-msgpack",
                "9201c0",
                "null-not-allowed",
                R("OT-WIRE-007", "OT-WIRE-501", "OT-WIRE-510", "OT-WIRE-550"),
                slot: inList
            )
        );
        cases.Add(
            b.RefuseJs(
                "flags",
                "list-item-null-json",
                "[1,null]",
                "null-not-allowed",
                R("OT-WIRE-007", "OT-WIRE-501", "OT-WIRE-510", "OT-WIRE-550"),
                slot: inList
            )
        );

        const string nullableSlot = "nullable<Permission>";
        cases.Add(
            b.RefuseMp(
                "flags",
                "nullable-bit-outside-mask-msgpack",
                "08",
                "flags-mask",
                nullable,
                slot: nullableSlot
            )
        );
        cases.Add(
            b.RefuseJs(
                "flags",
                "nullable-bit-outside-mask-json",
                "8",
                "flags-mask",
                nullable,
                slot: nullableSlot
            )
        );
        cases.Add(
            b.RefuseMp(
                "flags",
                "nullable-negative-msgpack",
                "ff",
                "range",
                R("OT-WIRE-100", "OT-WIRE-501", "OT-WIRE-550"),
                slot: nullableSlot
            )
        );
        cases.Add(
            b.RefuseJs(
                "flags",
                "nullable-negative-json",
                "-1",
                "range",
                R("OT-WIRE-102", "OT-WIRE-501", "OT-WIRE-550"),
                slot: nullableSlot
            )
        );
        cases.Add(
            b.RefuseMp(
                "flags",
                "nullable-str-3-msgpack",
                "a133",
                "wrong-type",
                R("OT-WIRE-002", "OT-WIRE-501", "OT-WIRE-550"),
                slot: nullableSlot
            )
        );
        cases.Add(
            b.RefuseJs(
                "flags",
                "nullable-quoted-3-json",
                "\"3\"",
                "wrong-type",
                R("OT-WIRE-002", "OT-WIRE-501", "OT-WIRE-550"),
                slot: nullableSlot
            )
        );
    }

    /// <summary>
    /// <c>Access</c> declares 0, 1 and 12 (two bits in one member), so its mask is 13. The mask is the union of the
    /// declared values (OT-CAT-030): a value is judged by its bits alone, so a part of the two-bit member is accepted
    /// and a bit no member declares is refused, whatever the members around it.
    /// </summary>
    private static void Access(Builder b, List<Case> cases)
    {
        const string slot = "Access";
        var rule = R("OT-WIRE-501");
        cases.Add(b.Golden("flags", "declared-zero", Int(0), rule, slot: slot));
        cases.Add(b.Golden("flags", "combined-member-whole", Int(12), rule, slot: slot));
        cases.Add(b.Golden("flags", "combined-member-low-bit-only", Int(4), rule, slot: slot));
        cases.Add(b.Golden("flags", "combined-member-high-bit-only", Int(8), rule, slot: slot));
        cases.Add(b.Golden("flags", "view-and-part-of-combined-member", Int(5), rule, slot: slot));
        cases.Add(b.Golden("flags", "every-declared-bit", Int(13), rule, slot: slot));

        // Bit 1 is declared by no member; it sits between two declared bits.
        cases.Add(
            b.RefuseMp(
                "flags",
                "undeclared-bit-between-msgpack",
                "02",
                "flags-mask",
                rule,
                slot: slot
            )
        );
        cases.Add(
            b.RefuseJs("flags", "undeclared-bit-between-json", "2", "flags-mask", rule, slot: slot)
        );
        cases.Add(
            b.RefuseMp(
                "flags",
                "combined-member-and-undeclared-bit-msgpack",
                "0e",
                "flags-mask",
                rule,
                slot: slot
            )
        );
        cases.Add(
            b.RefuseJs(
                "flags",
                "combined-member-and-undeclared-bit-json",
                "14",
                "flags-mask",
                rule,
                slot: slot
            )
        );
        cases.Add(
            b.WriteRefuse(
                "flags",
                "undeclared-bit-between",
                Int(2),
                "flags-mask",
                R("OT-WIRE-006", "OT-WIRE-501"),
                slot: slot
            )
        );
    }

    /// <summary>
    /// <c>Mask64</c> is a <c>uint64</c> flags type that declares bit 0 and bit 63, so its mask is 2^63 + 1. A runner
    /// that reads the top bit as a sign, or the number through a double, fails here.
    /// </summary>
    private static void Mask64(Builder b, List<Case> cases)
    {
        const string slot = "Mask64";
        var golden = R("OT-WIRE-100", "OT-WIRE-101", "OT-WIRE-102", "OT-WIRE-501");
        cases.Add(b.Golden("flags", "uint64-zero", Int(0), golden, slot: slot));
        cases.Add(b.Golden("flags", "uint64-low-bit", Int(1), golden, slot: slot));
        cases.Add(
            b.Golden("flags", "uint64-top-bit", Int("9223372036854775808"), golden, slot: slot)
        );
        cases.Add(
            b.Golden(
                "flags",
                "uint64-top-and-low-bit",
                Int("9223372036854775809"),
                golden,
                slot: slot
            )
        );

        var mask = R("OT-WIRE-501");
        cases.Add(
            b.RefuseMp(
                "flags",
                "uint64-bit-below-top-msgpack",
                "cf4000000000000000",
                "flags-mask",
                mask,
                slot: slot
            )
        );
        cases.Add(
            b.RefuseJs(
                "flags",
                "uint64-bit-below-top-json",
                "4611686018427387904",
                "flags-mask",
                mask,
                slot: slot
            )
        );
        cases.Add(
            b.RefuseMp(
                "flags",
                "uint64-all-bits-msgpack",
                "cfffffffffffffffff",
                "flags-mask",
                mask,
                slot: slot
            )
        );
        cases.Add(
            b.RefuseJs(
                "flags",
                "uint64-all-bits-json",
                "18446744073709551615",
                "flags-mask",
                mask,
                slot: slot
            )
        );
        cases.Add(
            b.WriteRefuse(
                "flags",
                "uint64-bit-below-top",
                Int("4611686018427387904"),
                "flags-mask",
                R("OT-WIRE-006", "OT-WIRE-501"),
                slot: slot
            )
        );

        var range = R("OT-WIRE-007", "OT-WIRE-100", "OT-WIRE-501");
        var rangeJson = R("OT-WIRE-007", "OT-WIRE-102", "OT-WIRE-501");
        cases.Add(
            b.RefuseJs(
                "flags",
                "uint64-above-range-json",
                "18446744073709551616",
                "range",
                rangeJson,
                slot: slot
            )
        );
        cases.Add(
            b.RefuseMp("flags", "uint64-negative-one-msgpack", "ff", "range", range, slot: slot)
        );
        cases.Add(
            b.RefuseJs("flags", "uint64-negative-one-json", "-1", "range", rangeJson, slot: slot)
        );
        cases.Add(
            b.RefuseMp(
                "flags",
                "uint64-int64-min-msgpack",
                "d38000000000000000",
                "range",
                range,
                slot: slot
            )
        );
        cases.Add(
            b.RefuseJs(
                "flags",
                "uint64-int64-min-json",
                "-9223372036854775808",
                "range",
                rangeJson,
                slot: slot
            )
        );

        var shortest = R("OT-WIRE-101", "OT-WIRE-501");
        cases.Add(
            b.RefuseMp(
                "flags",
                "uint64-non-shortest-uint64-format",
                "cf0000000000000001",
                "non-shortest",
                shortest,
                slot: slot
            )
        );
        cases.Add(
            b.RefuseMp(
                "flags",
                "uint64-non-shortest-int64-format",
                "d30000000000000001",
                "non-shortest",
                shortest,
                slot: slot
            )
        );
        cases.Add(
            b.RefuseMp(
                "flags",
                "uint64-float64-holding-top-bit-msgpack",
                "cb43e0000000000000",
                "wrong-type",
                R("OT-WIRE-002", "OT-WIRE-501"),
                slot: slot
            )
        );
    }
}
