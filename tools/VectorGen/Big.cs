// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Collections.Concurrent;
using System.Globalization;
using System.Numerics;

namespace VectorGen;

/// <summary>Exact integer helpers.</summary>
internal static class Big
{
    // Shared by every generator run in the process; tests run in parallel.
    private static readonly ConcurrentDictionary<int, BigInteger> Pow10Cache = [];

    public static BigInteger Pow10(int n) =>
        Pow10Cache.GetOrAdd(n, static power => BigInteger.Pow(10, power));

    public static BigInteger Pow2(int n) => BigInteger.One << n;

    /// <summary>The number of decimal digits of a non-negative integer (1 for zero).</summary>
    public static int Digits(BigInteger value) =>
        value.ToString(CultureInfo.InvariantCulture).Length;

    public static string Str(BigInteger value) => value.ToString(CultureInfo.InvariantCulture);

    public static BigInteger Parse(string text) =>
        BigInteger.Parse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);

    /// <summary>The big-endian unsigned bytes of a value, left-padded to a width.</summary>
    public static byte[] ToBytes(BigInteger value, int width)
    {
        var raw = value.ToByteArray(isUnsigned: true, isBigEndian: true);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(raw.Length, width);

        var padded = new byte[width];
        raw.CopyTo(padded, width - raw.Length);
        return padded;
    }

    public static BigInteger FromBytes(ReadOnlySpan<byte> bytes) =>
        new(bytes, isUnsigned: true, isBigEndian: true);

    /// <summary>The sign of s*10^t - y*2^k, exactly.</summary>
    public static int CompareScaled(BigInteger s, int t, BigInteger y, int k)
    {
        var left = s * Pow10(Math.Max(t, 0)) * Pow2(Math.Max(-k, 0));
        var right = y * Pow10(Math.Max(-t, 0)) * Pow2(Math.Max(k, 0));
        return left.CompareTo(right);
    }
}
