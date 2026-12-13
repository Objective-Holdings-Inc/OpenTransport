// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Collections.Generic;
using System.Numerics;

namespace VectorGen;

/// <summary>Per-kind facts the reference codec needs (a hand-written mirror of the slot table for the numeric kinds).</summary>
internal static class Kinds
{
    private static readonly Dictionary<
        string,
        (BigInteger Min, BigInteger Max, int MaxText)
    > IntegerKinds = new(StringComparer.Ordinal)
    {
        ["int8"] = (-128, 127, 4),
        ["int16"] = (-32768, 32767, 6),
        ["int32"] = (int.MinValue, int.MaxValue, 11),
        ["int64"] = (long.MinValue, long.MaxValue, 20),
        ["uint8"] = (0, 255, 3),
        ["uint16"] = (0, 65535, 5),
        ["uint32"] = (0, uint.MaxValue, 10),
        ["uint64"] = (0, ulong.MaxValue, 20),
        ["duration"] = (long.MinValue, long.MaxValue, 20),
        ["int128"] = (-Big.Pow2(127), Big.Pow2(127) - 1, 40),
        ["uint128"] = (0, Big.Pow2(128) - 1, 39),
    };

    public static bool IsInteger(string kind) => IntegerKinds.ContainsKey(kind);

    public static bool IsWideInteger(string kind) => kind is "int128" or "uint128";

    public static bool IsFloat(string kind) => kind.StartsWith("binary", StringComparison.Ordinal);

    public static bool IsDecimal(string kind) =>
        kind.StartsWith("decimal", StringComparison.Ordinal);

    public static BigInteger Min(string kind) => IntegerKinds[kind].Min;

    public static BigInteger Max(string kind) => IntegerKinds[kind].Max;

    public static int MaxText(string kind) => IntegerKinds[kind].MaxText;

    public static int ExtCode(string kind) =>
        kind switch
        {
            "uuid" => 0x11,
            "decimal128" => 0x12,
            "decimal64" => 0x13,
            "decimal32" => 0x14,
            "int128" => 0x15,
            "uint128" => 0x16,
            "binary128" => 0x17,
            "binary16" => 0x18,
            _ => throw new ArgumentException("kind has no ext code: " + kind, nameof(kind)),
        };

    /// <summary>The fixext marker of a kind: d5 (2 bytes), d6 (4), d7 (8) or d8 (16).</summary>
    public static byte ExtMarker(string kind) =>
        kind switch
        {
            "binary16" => 0xd5,
            "decimal32" => 0xd6,
            "decimal64" => 0xd7,
            _ => 0xd8,
        };
}
