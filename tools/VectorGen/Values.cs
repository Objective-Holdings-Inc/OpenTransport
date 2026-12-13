// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Collections.Generic;
using System.Numerics;

namespace VectorGen;

/// <summary>A language-neutral typed value, as a vector file holds it.</summary>
internal abstract record V;

/// <summary>An integer kind, duration, enum or flags value.</summary>
internal sealed record VInt(BigInteger Value) : V;

/// <summary>A binary float, as its IEEE bits, big-endian.</summary>
internal sealed record VBits(byte[] Bytes) : V
{
    public bool Equals(VBits? other) =>
        other is not null && Bytes.AsSpan().SequenceEqual(other.Bytes);

    public override int GetHashCode() =>
        System.HashCode.Combine(Bytes.Length, Bytes.Length > 0 ? Bytes[0] : 0);
}

/// <summary>A decimal datum (sign, coefficient, exponent).</summary>
internal sealed record VDec(int Sign, BigInteger Coefficient, int Exponent) : V;

/// <summary>A text value: string, uri, datetime, date, time or uuid.</summary>
internal sealed record VText(string Text) : V;

/// <summary>A bytes value.</summary>
internal sealed record VBytes(byte[] Bytes) : V
{
    public bool Equals(VBytes? other) =>
        other is not null && Bytes.AsSpan().SequenceEqual(other.Bytes);

    public override int GetHashCode() => System.HashCode.Combine(Bytes.Length);
}

/// <summary>A boolean.</summary>
internal sealed record VBool(bool Value) : V;

/// <summary>Null.</summary>
internal sealed record VNull : V;

/// <summary>A duration or time value finer than a microsecond, in whole nanoseconds (write refusals only).</summary>
internal sealed record VNanos(BigInteger Nanoseconds) : V;

/// <summary>A list.</summary>
internal sealed record VItems(IReadOnlyList<V> Items) : V;

/// <summary>A map, object or union value: members in wire order.</summary>
internal sealed record VMembers(IReadOnlyList<KeyValuePair<string, V>> Members) : V;
