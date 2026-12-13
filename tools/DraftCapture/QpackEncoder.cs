// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace DraftCapture;

/// <summary>Encodes a response field section with static references and plain (non-Huffman) literals only.</summary>
internal static class QpackEncoder
{
    private const int STATIC_STATUS200 = 25;

    public static byte[] EncodeResponse(int status, IEnumerable<HeaderField> extraFields)
    {
        var bytes = new List<byte> { 0x00, 0x00 };
        if (status == 200)
        {
            WritePrefixedInteger(bytes, 0xC0, 6, STATIC_STATUS200);
        }
        else
        {
            // Literal with static name reference to :status (index 25).
            WritePrefixedInteger(bytes, 0x50, 4, STATIC_STATUS200);
            WriteString(
                bytes,
                0x00,
                7,
                status.ToString(System.Globalization.CultureInfo.InvariantCulture)
            );
        }

        foreach (var field in extraFields)
        {
            WriteString(bytes, 0x20, 3, field.Name);
            WriteString(bytes, 0x00, 7, field.Value);
        }

        return [.. bytes];
    }

    private static void WriteString(List<byte> bytes, byte prefix, int prefixBits, string value)
    {
        var raw = Encoding.Latin1.GetBytes(value);
        WritePrefixedInteger(bytes, prefix, prefixBits, raw.Length);
        bytes.AddRange(raw);
    }

    private static void WritePrefixedInteger(
        List<byte> bytes,
        byte prefix,
        int prefixBits,
        int value
    )
    {
        var max = (1 << prefixBits) - 1;
        if (value < max)
        {
            bytes.Add((byte)(prefix | value));
            return;
        }

        bytes.Add((byte)(prefix | max));
        value -= max;
        while (value >= 0x80)
        {
            bytes.Add((byte)((value & 0x7F) | 0x80));
            value >>= 7;
        }

        bytes.Add((byte)value);
    }
}
