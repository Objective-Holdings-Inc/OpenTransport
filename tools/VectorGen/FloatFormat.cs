// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Globalization;
using System.Numerics;
using System.Text;

namespace VectorGen;

/// <summary>An IEEE 754 binary interchange format with exact shortest-digit text (number-text.md section 3).</summary>
internal sealed class FloatFormat
{
    public static readonly FloatFormat Binary16 = new("binary16", 2, 11, 5, 11);
    public static readonly FloatFormat Binary32 = new("binary32", 4, 24, 8, 22);
    public static readonly FloatFormat Binary64 = new("binary64", 8, 53, 11, 25);
    public static readonly FloatFormat Binary128 = new("binary128", 16, 113, 15, 44);

    private FloatFormat(string kind, int bytes, int precision, int exponentBits, int longestText)
    {
        Kind = kind;
        Bytes = bytes;
        Precision = precision;
        ExponentBits = exponentBits;
        LongestText = longestText;
        Bias = (1 << (exponentBits - 1)) - 1;
    }

    public string Kind { get; }

    public int Bytes { get; }

    /// <summary>P, the precision in bits including the hidden bit.</summary>
    public int Precision { get; }

    public int ExponentBits { get; }

    public int LongestText { get; }

    public int Bias { get; }

    public int MaxExponent => Bias;

    public int MinExponent => 1 - Bias;

    public static FloatFormat ForKind(string kind) =>
        kind switch
        {
            "binary16" => Binary16,
            "binary32" => Binary32,
            "binary64" => Binary64,
            "binary128" => Binary128,
            _ => throw new ArgumentException("not a binary float kind: " + kind, nameof(kind)),
        };

    public static BigInteger Bits(byte[] bytes) => Big.FromBytes(bytes);

    public static bool IsNegative(byte[] bytes) => (bytes[0] & 0x80) != 0;

    public BigInteger ExponentField(byte[] bytes) =>
        (Bits(bytes) >> (Precision - 1)) & (Big.Pow2(ExponentBits) - 1);

    public bool IsNonFinite(byte[] bytes) => ExponentField(bytes) == Big.Pow2(ExponentBits) - 1;

    /// <summary>The magnitude of a finite value as m * 2^e, m an integer.</summary>
    public (BigInteger M, int E) Magnitude(byte[] bytes)
    {
        var bits = Bits(bytes);
        var fraction = bits & (Big.Pow2(Precision - 1) - 1);
        var field = (int)ExponentField(bytes);
        return field == 0
            ? (fraction, MinExponent - (Precision - 1))
            : (fraction + Big.Pow2(Precision - 1), field - Bias - (Precision - 1));
    }

    /// <summary>The bits of the largest finite value.</summary>
    public byte[] MaxFinite()
    {
        var exponent = Big.Pow2(ExponentBits) - 2;
        return Big.ToBytes((exponent << (Precision - 1)) | (Big.Pow2(Precision - 1) - 1), Bytes);
    }

    /// <summary>Builds bits from sign, biased exponent field and fraction.</summary>
    public byte[] Assemble(bool negative, BigInteger exponentField, BigInteger fraction)
    {
        var bits = (exponentField << (Precision - 1)) | fraction;
        if (negative)
        {
            bits |= Big.Pow2(Bytes * 8 - 1);
        }

        return Big.ToBytes(bits, Bytes);
    }

    /// <summary>The canonical JSON text of a finite value.</summary>
    public string Text(byte[] bytes)
    {
        var negative = IsNegative(bytes);
        var (m, e) = Magnitude(bytes);
        if (m.IsZero)
        {
            return negative ? "-0" : "0";
        }

        var (digits, n) = Shortest(m, e, ExponentField(bytes));
        return (negative ? "-" : string.Empty) + Layout(digits, n);
    }

    /// <summary>Rounds the exact positive value num/den to the nearest even value; null when it rounds to infinity.</summary>
    public byte[]? FromRational(bool negative, BigInteger num, BigInteger den)
    {
        if (num.IsZero)
        {
            return Assemble(negative, 0, 0);
        }

        // e2 = floor(log2(num/den))
        var e2 = (int)(num.GetBitLength() - den.GetBitLength());
        if ((num << Math.Max(0, -e2)).CompareTo(den << Math.Max(0, e2)) < 0)
        {
            e2--;
        }

        if (e2 < MinExponent)
        {
            e2 = MinExponent;
        }

        var shift = e2 - (Precision - 1);
        var significand = RoundDivide(num << Math.Max(0, -shift), den << Math.Max(0, shift));
        if (significand >= Big.Pow2(Precision))
        {
            significand >>= 1;
            e2++;
        }

        if (e2 > MaxExponent)
        {
            return null;
        }

        return significand < Big.Pow2(Precision - 1)
            ? Assemble(negative, 0, significand)
            : Assemble(negative, e2 + Bias, significand - Big.Pow2(Precision - 1));
    }

    /// <summary>The shortest digits and decimal point position n of m * 2^e (x = 0.d1..dk * 10^n).</summary>
    public (string Digits, int N) Shortest(BigInteger m, int e, BigInteger exponentField)
    {
        // In units of 2^(e-2): x = 4m, low = 4m - 2 (or 4m - 1 at a binade boundary), high = 4m + 2.
        var k = e - 2;
        var boundary = m == Big.Pow2(Precision - 1) && exponentField > 1;
        var low = 4 * m - (boundary ? 1 : 2);
        var high = 4 * m + 2;
        var closed = m.IsEven;

        var decimalExponent = FloorLog10(m, e);
        for (var digits = 1; ; digits++)
        {
            var t = decimalExponent - digits + 1;
            BigInteger num = e >= 0 ? m << e : m;
            BigInteger den = e >= 0 ? BigInteger.One : Big.Pow2(-e);
            if (t >= 0)
            {
                den *= Big.Pow10(t);
            }
            else
            {
                num *= Big.Pow10(-t);
            }

            var floor = BigInteger.DivRem(num, den, out var remainder);
            BigInteger? best = null;
            var candidates = remainder.IsZero ? new[] { floor } : new[] { floor, floor + 1 };
            foreach (var s in candidates)
            {
                var aboveLow = Big.CompareScaled(s, t, low, k);
                var belowHigh = Big.CompareScaled(s, t, high, k);
                var inside =
                    (closed ? aboveLow >= 0 : aboveLow > 0)
                    && (closed ? belowHigh <= 0 : belowHigh < 0);
                if (!inside)
                {
                    continue;
                }

                if (best is null)
                {
                    best = s;
                }
                else
                {
                    // two candidates: floor and floor + 1; pick the closer to x, the even one on a tie
                    var cmp = Big.CompareScaled(floor + (floor + 1), t, 2 * m, e);
                    best =
                        cmp < 0 ? floor + 1
                        : cmp > 0 ? floor
                        : floor.IsEven ? floor
                        : floor + 1;
                }
            }

            if (best is { } chosen)
            {
                var text = Big.Str(chosen);
                var n = t + text.Length;
                return (text.TrimEnd('0'), n);
            }
        }
    }

    public static string Layout(string digits, int n)
    {
        var k = digits.Length;
        if (k <= n && n <= 21)
        {
            return digits + new string('0', n - k);
        }

        if (0 < n && n <= 21)
        {
            return digits[..n] + "." + digits[n..];
        }

        if (-6 < n && n <= 0)
        {
            return "0." + new string('0', -n) + digits;
        }

        var builder = new StringBuilder();
        builder.Append(digits[0]);
        if (k > 1)
        {
            builder.Append('.').Append(digits.AsSpan(1));
        }

        var exponent = n - 1;
        builder.Append('e').Append(exponent < 0 ? '-' : '+');
        builder.Append(Math.Abs(exponent).ToString(CultureInfo.InvariantCulture));
        return builder.ToString();
    }

    private static int FloorLog10(BigInteger m, int e)
    {
        // estimate from the bit length, then correct with exact comparisons
        var bits = (int)m.GetBitLength() + e - 1;
        var estimate = (int)Math.Floor(bits * 0.30102999566398114);
        while (Big.CompareScaled(1, estimate, m, e) > 0)
        {
            estimate--;
        }

        while (Big.CompareScaled(1, estimate + 1, m, e) <= 0)
        {
            estimate++;
        }

        return estimate;
    }

    /// <summary>num/den rounded to the nearest integer, ties to even.</summary>
    private static BigInteger RoundDivide(BigInteger num, BigInteger den)
    {
        var quotient = BigInteger.DivRem(num, den, out var remainder);
        var twice = remainder * 2;
        var cmp = twice.CompareTo(den);
        return cmp > 0 || (cmp == 0 && !quotient.IsEven) ? quotient + 1 : quotient;
    }
}
