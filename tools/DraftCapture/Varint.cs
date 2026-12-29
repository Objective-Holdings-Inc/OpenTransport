// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Collections.Generic;

namespace DraftCapture;

/// <summary>QUIC variable-length integers (RFC 9000 section 16), also used for HTTP/3 frames and settings.</summary>
internal static class Varint
{
    public const long MAX_VALUE = (1L << 62) - 1;

    public static int GetLength(long value) =>
        value switch
        {
            < 0 or > MAX_VALUE => throw new ArgumentOutOfRangeException(nameof(value)),
            <= 63 => 1,
            <= 16_383 => 2,
            <= 1_073_741_823 => 4,
            _ => 8,
        };

    public static int Write(Span<byte> destination, long value)
    {
        var length = GetLength(value);
        var prefix = length switch
        {
            1 => 0x00,
            2 => 0x40,
            4 => 0x80,
            _ => 0xC0,
        };
        for (var i = length - 1; i >= 0; i--)
        {
            destination[i] = (byte)value;
            value >>= 8;
        }

        destination[0] |= (byte)prefix;
        return length;
    }

    public static void Write(ICollection<byte> destination, long value)
    {
        Span<byte> scratch = stackalloc byte[8];
        var length = Write(scratch, value);
        foreach (var b in scratch[..length])
        {
            destination.Add(b);
        }
    }

    /// <summary>The encoded length announced by the first byte.</summary>
    public static int LengthFromFirstByte(byte first) => 1 << (first >> 6);

    /// <summary>Reads one varint; returns false when the span is too short.</summary>
    public static bool TryRead(ReadOnlySpan<byte> source, out long value, out int consumed)
    {
        value = 0;
        consumed = 0;
        if (source.IsEmpty)
        {
            return false;
        }

        var length = LengthFromFirstByte(source[0]);
        if (source.Length < length)
        {
            return false;
        }

        long result = source[0] & 0x3F;
        for (var i = 1; i < length; i++)
        {
            result = (result << 8) | source[i];
        }

        value = result;
        consumed = length;
        return true;
    }
}
