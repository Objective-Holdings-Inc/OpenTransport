// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Numerics;

namespace VectorGen;

/// <summary>Exact decimal128 arithmetic on data (sign, coefficient, exponent), written from decimal.md section 4 with big integers.</summary>
internal static class Arith
{
    private static readonly DecimalFormat D = DecimalFormat.Decimal128;

    /// <summary>The datum of an exact result N * 10^q: the preferred exponent q when it fits, else the exact datum nearest to it, else a refusal.</summary>
    public static VDec Exact(BigInteger signed, int q)
    {
        var sign = signed.Sign < 0 ? 1 : 0;
        var c = BigInteger.Abs(signed);
        if (c.IsZero)
        {
            return new VDec(0, 0, Math.Clamp(q, D.MinExponent, D.MaxExponent));
        }

        var digits = Big.Digits(c);
        if (q + digits - 1 > D.MaxExponent + D.Digits - 1)
        {
            throw new Refusal("non-finite"); // the value is above the largest finite value
        }

        if (digits > D.Digits)
        {
            var k = digits - D.Digits;
            if (!(c % Big.Pow10(k)).IsZero)
            {
                throw new Refusal("range");
            }

            c /= Big.Pow10(k);
            q += k;
        }

        if (q < D.MinExponent)
        {
            var k = D.MinExponent - q;
            if (!(c % Big.Pow10(k)).IsZero)
            {
                throw new Refusal("range");
            }

            c /= Big.Pow10(k);
            q = D.MinExponent;
        }

        if (q > D.MaxExponent)
        {
            var scaled = c * Big.Pow10(q - D.MaxExponent);
            if (scaled >= D.CoefficientLimit)
            {
                throw new Refusal("non-finite");
            }

            c = scaled;
            q = D.MaxExponent;
        }

        return new VDec(sign, c, q);
    }

    private static BigInteger Signed(VDec v) => v.Sign == 1 ? -v.Coefficient : v.Coefficient;

    public static VDec Add(VDec a, VDec b)
    {
        var q = Math.Min(a.Exponent, b.Exponent);
        return Exact(
            Signed(a) * Big.Pow10(a.Exponent - q) + Signed(b) * Big.Pow10(b.Exponent - q),
            q
        );
    }

    public static VDec Subtract(VDec a, VDec b) => Add(a, b with { Sign = 1 - b.Sign });

    public static VDec Multiply(VDec a, VDec b) =>
        Exact(Signed(a) * Signed(b), a.Exponent + b.Exponent);

    /// <summary>The sign of a - b by value.</summary>
    public static int Compare(VDec a, VDec b)
    {
        var q = Math.Min(a.Exponent, b.Exponent);
        return (Signed(a) * Big.Pow10(a.Exponent - q)).CompareTo(
            Signed(b) * Big.Pow10(b.Exponent - q)
        );
    }

    /// <summary>a / b rounded once, directly, to the exponent of the quantum.</summary>
    public static VDec Divide(VDec a, VDec b, int quantumExponent, string mode)
    {
        if (b.Coefficient.IsZero)
        {
            throw new Refusal("non-finite");
        }

        // a/b = (Sa * 10^(qa - qb - qq)) / Sb  in units of 10^qq
        var shift = a.Exponent - b.Exponent - quantumExponent;
        var numerator = Signed(a) * (shift >= 0 ? Big.Pow10(shift) : 1);
        var denominator = Signed(b) * (shift < 0 ? Big.Pow10(-shift) : 1);
        return Finish(RoundQuotient(numerator, denominator, mode), quantumExponent);
    }

    /// <summary>The value at the exponent of the quantum, rounded by the mode (IEEE quantize, which extends with zeros).</summary>
    public static VDec Quantize(VDec x, int quantumExponent, string mode)
    {
        var shift = x.Exponent - quantumExponent;
        var value = Signed(x);
        var rounded =
            shift >= 0 ? value * Big.Pow10(shift) : RoundQuotient(value, Big.Pow10(-shift), mode);
        return Finish(rounded, quantumExponent);
    }

    /// <summary>Keeps at most the given number of fraction digits and never extends (a value with fewer is returned as it is).</summary>
    public static VDec Round(VDec x, int digits, string mode) =>
        x.Exponent >= -digits ? x : Quantize(x, -digits, mode);

    private static VDec Finish(BigInteger signed, int q)
    {
        if (BigInteger.Abs(signed) >= D.CoefficientLimit)
        {
            throw new Refusal("range");
        }

        return new VDec(signed.Sign < 0 ? 1 : 0, BigInteger.Abs(signed), q);
    }

    /// <summary>n/d rounded to an integer by the mode.</summary>
    public static BigInteger RoundQuotient(BigInteger n, BigInteger d, string mode)
    {
        if (d.Sign < 0)
        {
            (n, d) = (-n, -d);
        }

        var q = BigInteger.DivRem(n, d, out var r);
        if (r.IsZero)
        {
            return q;
        }

        var negative = n.Sign < 0;
        var twice = BigInteger.Abs(r) * 2;
        var cmp = twice.CompareTo(d);
        var awayStep = negative ? -1 : 1;
        return mode switch
        {
            "ToZero" => q,
            "ToPositiveInfinity" => negative ? q : q + 1,
            "ToNegativeInfinity" => negative ? q - 1 : q,
            "AwayFromZero" => cmp >= 0 ? q + awayStep : q,
            "ToEven" => cmp > 0 || (cmp == 0 && !q.IsEven) ? q + awayStep : q,
            _ => throw new ArgumentException("unknown mode " + mode, nameof(mode)),
        };
    }
}
