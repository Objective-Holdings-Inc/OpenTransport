// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace DraftCapture;

internal readonly record struct HeaderField(string Name, string Value);

/// <summary>
/// Decodes a QPACK encoded field section (RFC 9204 section 4.5) for a peer that was told the
/// dynamic table capacity is 0: static references, literals and Huffman strings only.
/// </summary>
internal static class QpackDecoder
{
    public static List<HeaderField> Decode(ReadOnlySpan<byte> section)
    {
        var reader = new SectionReader(section);
        var requiredInsertCount = reader.ReadPrefixedInteger(8);
        _ = reader.ReadPrefixedInteger(7);
        if (requiredInsertCount != 0)
        {
            throw new InvalidDataException(
                "Field section needs the dynamic table, which this server advertised as capacity 0."
            );
        }

        var fields = new List<HeaderField>();
        while (!reader.End)
        {
            var first = reader.Peek();
            if ((first & 0x80) != 0)
            {
                var isStatic = (first & 0x40) != 0;
                var index = reader.ReadPrefixedInteger(6);
                fields.Add(GetStatic(isStatic, index));
            }
            else if ((first & 0x40) != 0)
            {
                var isStatic = (first & 0x10) != 0;
                var index = reader.ReadPrefixedInteger(4);
                var name = GetStatic(isStatic, index).Name;
                fields.Add(new HeaderField(name, reader.ReadString(7)));
            }
            else if ((first & 0x20) != 0)
            {
                var name = reader.ReadString(3);
                fields.Add(new HeaderField(name, reader.ReadString(7)));
            }
            else
            {
                throw new InvalidDataException("Field section uses a post-base reference.");
            }
        }

        return fields;
    }

    private static HeaderField GetStatic(bool isStatic, int index)
    {
        if (!isStatic)
        {
            throw new InvalidDataException("Field section references the dynamic table.");
        }

        if (index >= QpackTables.Static.Length)
        {
            throw new InvalidDataException($"Static table index {index} is out of range.");
        }

        var (name, value) = QpackTables.Static[index];
        return new HeaderField(name, value);
    }

    private ref struct SectionReader
    {
        private ReadOnlySpan<byte> _remaining;

        public SectionReader(ReadOnlySpan<byte> source)
        {
            _remaining = source;
        }

        public readonly bool End => _remaining.IsEmpty;

        public readonly byte Peek() => _remaining[0];

        public int ReadPrefixedInteger(int prefixBits)
        {
            if (_remaining.IsEmpty)
            {
                throw new InvalidDataException("Truncated QPACK integer.");
            }

            var max = (1 << prefixBits) - 1;
            long value = _remaining[0] & max;
            _remaining = _remaining[1..];
            if (value < max)
            {
                return (int)value;
            }

            var shift = 0;
            while (true)
            {
                if (_remaining.IsEmpty)
                {
                    throw new InvalidDataException("Truncated QPACK integer.");
                }

                var next = _remaining[0];
                _remaining = _remaining[1..];
                value += (long)(next & 0x7F) << shift;
                if (value > int.MaxValue)
                {
                    throw new InvalidDataException("QPACK integer is too large.");
                }

                if ((next & 0x80) == 0)
                {
                    return (int)value;
                }

                shift += 7;
                if (shift > 28)
                {
                    throw new InvalidDataException("QPACK integer is too large.");
                }
            }
        }

        public string ReadString(int prefixBits)
        {
            if (_remaining.IsEmpty)
            {
                throw new InvalidDataException("Truncated QPACK string.");
            }

            var huffman = (_remaining[0] & (1 << prefixBits)) != 0;
            var length = ReadPrefixedInteger(prefixBits);
            if (length > _remaining.Length)
            {
                throw new InvalidDataException("QPACK string literal is truncated.");
            }

            var raw = _remaining[..length];
            _remaining = _remaining[length..];
            return Encoding.Latin1.GetString(huffman ? Huffman.Decode(raw) : raw);
        }
    }
}
