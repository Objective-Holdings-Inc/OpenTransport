// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Globalization;
using System.Numerics;
using System.Text;

namespace VectorGen;

/// <summary>An IEEE 754-2008 decimal interchange format in BID encoding (number-text.md sections 4 and 5).</summary>
internal sealed class DecimalFormat
{
    public static readonly DecimalFormat Decimal32 = new("decimal32", 4, 7, 8, 101, 15);
    public static readonly DecimalFormat Decimal64 = new("decimal64", 8, 16, 10, 398, 24);
    public static readonly DecimalFormat Decimal128 = new("decimal128", 16, 34, 14, 6176, 42);

    private DecimalFormat(
        string kind,
        int bytes,
        int digits,
        int exponentBits,
        int bias,
        int longestText
    )
    {
        Kind = kind;
        Bytes = bytes;
        Digits = digits;
        ExponentBits = exponentBits;
        Bias = bias;
        LongestText = longestText;
        SmallCoefficientBits = bytes * 8 - 1 - exponentBits;
    }

    public string Kind { get; }

    public int Bytes { get; }

    /// <summary>p, the number of decimal digits.</summary>
    public int Digits { get; }

    public int ExponentBits { get; }

    public int Bias { get; }

    public int LongestText { get; }

    /// <summary>t, the width of the small-form coefficient.</summary>
    public int SmallCoefficientBits { get; }

    public int MinExponent => -Bias;

    public int MaxExponent => 3 * (1 << (ExponentBits - 2)) - 1 - Bias;

    public BigInteger CoefficientLimit => Big.Pow10(Digits);

    public static DecimalFormat ForKind(string kind) =>
        kind switch
        {
            "decimal32" => Decimal32,
            "decimal64" => Decimal64,
            "decimal128" => Decimal128,
            _ => throw new ArgumentException("not a decimal kind: " + kind, nameof(kind)),
        };

    /// <summary>The BID payload of a datum (the small form below 2^t, the large form above).</summary>
    public byte[] Encode(int sign, BigInteger coefficient, int exponent)
    {
        if (coefficient >= CoefficientLimit || exponent < MinExponent || exponent > MaxExponent)
        {
            throw new ArgumentOutOfRangeException(nameof(coefficient));
        }

        var n = Bytes * 8;
        var t = SmallCoefficientBits;
        var biased = new BigInteger(exponent + Bias);
        BigInteger bits;
        if (coefficient < Big.Pow2(t))
        {
            bits = (biased << t) | coefficient;
        }
        else
        {
            bits =
                (new BigInteger(3) << (n - 3)) | (biased << (t - 2)) | (coefficient - Big.Pow2(t));
        }

        if (sign == 1)
        {
            bits |= Big.Pow2(n - 1);
        }

        return Big.ToBytes(bits, Bytes);
    }

    /// <summary>The five bits after the sign.</summary>
    public int Combination(byte[] payload) =>
        (int)((Big.FromBytes(payload) >> (Bytes * 8 - 6)) & 31);

    /// <summary>Decodes a payload that is neither NaN nor infinity; the coefficient may be 10^p or more.</summary>
    public (int Sign, BigInteger Coefficient, int Exponent) Decode(byte[] payload)
    {
        var n = Bytes * 8;
        var t = SmallCoefficientBits;
        var bits = Big.FromBytes(payload);
        var sign = (bits >> (n - 1)).IsZero ? 0 : 1;
        var large = ((bits >> (n - 3)) & 3) == 3;
        if (large)
        {
            var biased = (int)((bits >> (t - 2)) & (Big.Pow2(ExponentBits) - 1));
            var trailing = bits & (Big.Pow2(t - 2) - 1);
            return (sign, Big.Pow2(t) + trailing, biased - Bias);
        }

        var smallBiased = (int)((bits >> t) & (Big.Pow2(ExponentBits) - 1));
        return (sign, bits & (Big.Pow2(t) - 1), smallBiased - Bias);
    }

    /// <summary>The to-scientific-string text of a datum with negative zero already folded.</summary>
    public static string Text(int sign, BigInteger coefficient, int exponent)
    {
        var digits = Big.Str(coefficient);
        var adjusted = exponent + (digits.Length - 1);
        var builder = new StringBuilder();
        if (sign == 1)
        {
            builder.Append('-');
        }

        if (exponent <= 0 && adjusted >= -6)
        {
            if (exponent == 0)
            {
                builder.Append(digits);
            }
            else
            {
                var before = digits.Length + exponent;
                if (before > 0)
                {
                    builder
                        .Append(digits.AsSpan(0, before))
                        .Append('.')
                        .Append(digits.AsSpan(before));
                }
                else
                {
                    builder.Append("0.").Append('0', -before).Append(digits);
                }
            }

            return builder.ToString();
        }

        builder.Append(digits[0]);
        if (digits.Length > 1)
        {
            builder.Append('.').Append(digits.AsSpan(1));
        }

        builder.Append('E').Append(adjusted >= 0 ? '+' : '-');
        builder.Append(Math.Abs(adjusted).ToString(CultureInfo.InvariantCulture));
        return builder.ToString();
    }

    public static string Text(VDec datum) => Text(datum.Sign, datum.Coefficient, datum.Exponent);
}
