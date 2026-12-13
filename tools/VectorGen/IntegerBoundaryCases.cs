// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using static VectorGen.Builder;

namespace VectorGen;

/// <summary>
/// ieee.json: the refusals that sit on the edges of the integer formats. A value is non-shortest when a
/// wider format holds it (OT-WIRE-101), and a reader that is off by one at an edge accepts exactly the
/// values on the edge, so every edge carries one refusal: the largest and the smallest value of each
/// format written in the next wider unsigned format and in the narrowest signed format that holds it.
/// </summary>
internal static class IntegerBoundaryCases
{
    private static readonly byte[] UnsignedMarkers = [0xcc, 0xcd, 0xce, 0xcf];
    private static readonly byte[] SignedMarkers = [0xd0, 0xd1, 0xd2, 0xd3];
    private static readonly int[] Widths = [1, 2, 4, 8];

    private static readonly BigInteger[] NonNegative =
    [
        0,
        127,
        128,
        255,
        256,
        32767,
        32768,
        65535,
        65536,
        int.MaxValue,
        (BigInteger)int.MaxValue + 1,
        uint.MaxValue,
        (BigInteger)uint.MaxValue + 1,
        long.MaxValue,
    ];

    private static readonly BigInteger[] Negative =
    [
        -1,
        -32,
        -33,
        -128,
        -129,
        -32768,
        -32769,
        int.MinValue,
    ];

    /// <summary>The eight int-family kinds.</summary>
    public static void Integers(Builder b, List<Case> cases)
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
            }
        )
        {
            Add(b, cases, kind, R("OT-WIRE-101"));
        }
    }

    public static void Duration(Builder b, List<Case> cases) =>
        Add(b, cases, "duration", R("OT-WIRE-101", "OT-WIRE-416"));

    private static void Add(Builder b, List<Case> cases, string kind, string[] rules)
    {
        var seen = cases
            .Where(c => c.Kind == kind && c.Input is not null)
            .Select(c => c.Input!)
            .ToHashSet();
        foreach (
            var value in NonNegative
                .Concat(Negative)
                .Where(v => v >= Kinds.Min(kind) && v <= Kinds.Max(kind))
        )
        {
            foreach (var (format, hex) in NonShortestForms(value))
            {
                if (!seen.Add(hex))
                {
                    continue;
                }

                cases.Add(
                    b.RefuseMp(
                        kind,
                        $"non-shortest-{Name(value)}-in-{format}-format",
                        hex,
                        "non-shortest",
                        rules
                    )
                );
            }
        }
    }

    /// <summary>The 128-bit kinds take no int-family token at all (OT-WIRE-104), and no ext 8, 16 or 32, fixext 1 or timestamp (OT-WIRE-010).</summary>
    public static void Wide(Builder b, List<Case> cases)
    {
        var intFamily = new (string Name, string Hex, bool Signed)[]
        {
            ("positive-fixint-max", "7f", false),
            ("uint8-format-max", "ccff", false),
            ("uint16-format-max", "cdffff", false),
            ("uint32-format-max", "ceffffffff", false),
            ("uint64-format-max", "cfffffffffffffffff", false),
            ("negative-fixint-min", "e0", true),
            ("negative-fixint-max", "ff", true),
            ("int8-format-min", "d080", true),
            ("int16-format-min", "d18000", true),
            ("int32-format-min", "d280000000", true),
            ("int64-format-min", "d38000000000000000", true),
        };
        var payload = new string('0', 30) + "05";
        foreach (var kind in new[] { "int128", "uint128" })
        {
            foreach (var (name, hex, _) in intFamily.Where(f => kind == "int128" || !f.Signed))
            {
                cases.Add(
                    b.RefuseMp(
                        kind,
                        "int-family-" + name,
                        hex,
                        "wrong-type",
                        R("OT-WIRE-002", "OT-WIRE-104")
                    )
                );
            }

            var code = kind == "int128" ? "15" : "16";
            var ext = new (string Name, string Hex, string[] Rules)[]
            {
                ("ext8-format", "c710" + code + payload, R("OT-WIRE-010", "OT-WIRE-012")),
                ("ext16-format", "c80010" + code + payload, R("OT-WIRE-010", "OT-WIRE-012")),
                ("ext32-format", "c900000010" + code + payload, R("OT-WIRE-010", "OT-WIRE-012")),
                ("fixext1-format", "d4" + code + "00", R("OT-WIRE-010")),
                ("timestamp-ext", "d6ff00000000", R("OT-WIRE-010", "OT-WIRE-012")),
            };
            foreach (var (name, hex, rules) in ext)
            {
                cases.Add(b.RefuseMp(kind, name, hex, "ext-mismatch", rules));
            }
        }
    }

    /// <summary>The encodings of a value that are longer than OT-WIRE-101 allows, at the edge of its shortest format.</summary>
    private static IEnumerable<(string Format, string Hex)> NonShortestForms(BigInteger value)
    {
        if (value.Sign >= 0)
        {
            var shortest =
                value <= 127
                    ? -1
                    : Enumerable.Range(0, 4).First(i => value < Big.Pow2(8 * Widths[i]));
            if (shortest + 1 < UnsignedMarkers.Length)
            {
                var i = shortest + 1;
                yield return ($"uint{8 * Widths[i]}", Encode(UnsignedMarkers[i], Widths[i], value));
            }

            var narrowest = Enumerable.Range(0, 4).First(i => value < Big.Pow2(8 * Widths[i] - 1));
            yield return (
                $"int{8 * Widths[narrowest]}",
                Encode(SignedMarkers[narrowest], Widths[narrowest], value)
            );
            yield break;
        }

        var current =
            value >= -32
                ? -1
                : Enumerable.Range(0, 4).First(i => value >= -Big.Pow2(8 * Widths[i] - 1));
        if (current + 1 < SignedMarkers.Length)
        {
            var i = current + 1;
            yield return ($"int{8 * Widths[i]}", Encode(SignedMarkers[i], Widths[i], value));
        }
    }

    private static string Encode(byte marker, int width, BigInteger value)
    {
        var modulus = Big.Pow2(8 * width);
        var raw = value.Sign < 0 ? value + modulus : value;
        var bytes = raw.ToByteArray(isUnsigned: true, isBigEndian: true);
        var padded = new byte[width];
        bytes.CopyTo(padded, width - bytes.Length);
        return Hex.Encode([marker]) + Hex.Encode(padded);
    }

    private static string Name(BigInteger value) =>
        value.IsZero
            ? "zero"
            : (value.Sign < 0 ? "minus-" : "plus-") + Big.Str(BigInteger.Abs(value));
}
