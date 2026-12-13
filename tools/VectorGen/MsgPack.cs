// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Collections.Generic;
using System.Numerics;

namespace VectorGen;

/// <summary>MessagePack writer limited to the formats of OT-WIRE-010, each in its shortest form.</summary>
internal sealed class MpWriter
{
    private readonly List<byte> _bytes = [];

    public void Raw(params byte[] bytes) => _bytes.AddRange(bytes);

    public void Nil() => _bytes.Add(0xc0);

    public void Bool(bool value) => _bytes.Add(value ? (byte)0xc3 : (byte)0xc2);

    public void Int(BigInteger value)
    {
        if (value >= 0)
        {
            if (value <= 127)
            {
                _bytes.Add((byte)value);
            }
            else if (value <= byte.MaxValue)
            {
                Raw(0xcc, (byte)value);
            }
            else if (value <= ushort.MaxValue)
            {
                Raw(0xcd);
                _bytes.AddRange(Big.ToBytes(value, 2));
            }
            else if (value <= uint.MaxValue)
            {
                Raw(0xce);
                _bytes.AddRange(Big.ToBytes(value, 4));
            }
            else if (value <= ulong.MaxValue)
            {
                Raw(0xcf);
                _bytes.AddRange(Big.ToBytes(value, 8));
            }
            else
            {
                throw new Refusal("range");
            }

            return;
        }

        if (value >= -32)
        {
            _bytes.Add((byte)(sbyte)(int)value);
        }
        else if (value >= sbyte.MinValue)
        {
            Raw(0xd0, (byte)(sbyte)(int)value);
        }
        else if (value >= short.MinValue)
        {
            Raw(0xd1);
            _bytes.AddRange(Big.ToBytes(value + Big.Pow2(16), 2));
        }
        else if (value >= int.MinValue)
        {
            Raw(0xd2);
            _bytes.AddRange(Big.ToBytes(value + Big.Pow2(32), 4));
        }
        else if (value >= long.MinValue)
        {
            Raw(0xd3);
            _bytes.AddRange(Big.ToBytes(value + Big.Pow2(64), 8));
        }
        else
        {
            throw new Refusal("range");
        }
    }

    public void Fixext(int code, byte[] payload)
    {
        var marker = payload.Length switch
        {
            2 => (byte)0xd5,
            4 => (byte)0xd6,
            8 => (byte)0xd7,
            16 => (byte)0xd8,
            _ => throw new ArgumentException("not a fixext width", nameof(payload)),
        };
        Raw(marker, (byte)code);
        _bytes.AddRange(payload);
    }

    public void Float(byte[] bits) => Raw(bits.Length == 4 ? (byte)0xca : (byte)0xcb);

    public void FloatWithPayload(byte[] bits)
    {
        Float(bits);
        _bytes.AddRange(bits);
    }

    public void Str(string text)
    {
        byte[] utf8;
        try
        {
            utf8 = Utf8.Strict.GetBytes(text);
        }
        catch (System.Text.EncoderFallbackException e)
        {
            throw new Refusal("unpaired-surrogate", e);
        }

        StrBytes(utf8);
    }

    public void StrBytes(byte[] utf8)
    {
        var n = utf8.Length;
        if (n <= 31)
        {
            _bytes.Add((byte)(0xa0 | n));
        }
        else if (n <= byte.MaxValue)
        {
            Raw(0xd9, (byte)n);
        }
        else if (n <= ushort.MaxValue)
        {
            Raw(0xda);
            _bytes.AddRange(Big.ToBytes(n, 2));
        }
        else
        {
            Raw(0xdb);
            _bytes.AddRange(Big.ToBytes(n, 4));
        }

        _bytes.AddRange(utf8);
    }

    public void Bin(byte[] data)
    {
        var n = data.Length;
        if (n <= byte.MaxValue)
        {
            Raw(0xc4, (byte)n);
        }
        else if (n <= ushort.MaxValue)
        {
            Raw(0xc5);
            _bytes.AddRange(Big.ToBytes(n, 2));
        }
        else
        {
            Raw(0xc6);
            _bytes.AddRange(Big.ToBytes(n, 4));
        }

        _bytes.AddRange(data);
    }

    public void ArrayHeader(int n)
    {
        if (n <= 15)
        {
            _bytes.Add((byte)(0x90 | n));
        }
        else if (n <= ushort.MaxValue)
        {
            Raw(0xdc);
            _bytes.AddRange(Big.ToBytes(n, 2));
        }
        else
        {
            Raw(0xdd);
            _bytes.AddRange(Big.ToBytes(n, 4));
        }
    }

    public void MapHeader(int n)
    {
        if (n <= 15)
        {
            _bytes.Add((byte)(0x80 | n));
        }
        else if (n <= ushort.MaxValue)
        {
            Raw(0xde);
            _bytes.AddRange(Big.ToBytes(n, 2));
        }
        else
        {
            Raw(0xdf);
            _bytes.AddRange(Big.ToBytes(n, 4));
        }
    }

    public byte[] ToArray() => [.. _bytes];
}

/// <summary>The family a MessagePack marker byte belongs to.</summary>
internal enum MpFamily
{
    Int,
    Nil,
    Bool,
    Float32,
    Float64,
    Str,
    Bin,
    Array,
    Map,
    Fixext,
    OtherExt,
    Invalid,
}

/// <summary>A cursor over a MessagePack body.</summary>
internal sealed class MpReader
{
    private readonly byte[] _data;

    public MpReader(byte[] data)
    {
        _data = data;
    }

    public int Position { get; private set; }

    public int Remaining => _data.Length - Position;

    public static MpFamily Classify(byte marker) =>
        marker switch
        {
            <= 0x7f or >= 0xe0 or (>= 0xcc and <= 0xd3) => MpFamily.Int,
            <= 0x8f => MpFamily.Map,
            <= 0x9f => MpFamily.Array,
            <= 0xbf => MpFamily.Str,
            0xc0 => MpFamily.Nil,
            0xc1 => MpFamily.Invalid,
            0xc2 or 0xc3 => MpFamily.Bool,
            0xc4 or 0xc5 or 0xc6 => MpFamily.Bin,
            0xc7 or 0xc8 or 0xc9 or 0xd4 => MpFamily.OtherExt,
            0xca => MpFamily.Float32,
            0xcb => MpFamily.Float64,
            0xd5 or 0xd6 or 0xd7 or 0xd8 => MpFamily.Fixext,
            0xd9 or 0xda or 0xdb => MpFamily.Str,
            0xdc or 0xdd => MpFamily.Array,
            _ => MpFamily.Map,
        };

    public byte Peek()
    {
        if (Remaining < 1)
        {
            throw new Refusal("under-read");
        }

        return _data[Position];
    }

    public byte ReadByte()
    {
        var value = Peek();
        Position++;
        return value;
    }

    public byte[] Read(int count)
    {
        if (count < 0 || Remaining < count)
        {
            throw new Refusal("under-read");
        }

        var slice = _data[Position..(Position + count)];
        Position += count;
        return slice;
    }

    /// <summary>Reads an int-family value in full and checks it is the shortest encoding (OT-WIRE-101).</summary>
    public BigInteger ReadInt()
    {
        var marker = ReadByte();
        if (marker <= 0x7f)
        {
            return marker;
        }

        if (marker >= 0xe0)
        {
            return (sbyte)marker;
        }

        switch (marker)
        {
            case 0xcc:
                return Unsigned(Read(1), 127, "non-shortest");
            case 0xcd:
                return Unsigned(Read(2), byte.MaxValue, "non-shortest");
            case 0xce:
                return Unsigned(Read(4), ushort.MaxValue, "non-shortest");
            case 0xcf:
                return Unsigned(Read(8), uint.MaxValue, "non-shortest");
            case 0xd0:
                return Signed(Read(1), -32);
            case 0xd1:
                return Signed(Read(2), sbyte.MinValue);
            case 0xd2:
                return Signed(Read(4), short.MinValue);
            case 0xd3:
                return Signed(Read(8), int.MinValue);
            default:
                throw new Refusal("wrong-type");
        }
    }

    /// <summary>Reads a str, bin, array or map header, checking it is the shortest and the body can hold the contents.</summary>
    public int ReadLength(MpFamily family)
    {
        var marker = ReadByte();
        int length;
        int minimum;
        var itemBytes = 1;
        switch (family)
        {
            case MpFamily.Str:
                (length, minimum) = marker <= 0xbf ? (marker & 0x1f, -1) : (marker - 0xd9, 31);
                break;
            case MpFamily.Bin:
                (length, minimum) = (marker - 0xc4, 0);
                break;
            case MpFamily.Array:
                (length, minimum) = marker <= 0x9f ? (marker & 0x0f, -1) : (marker - 0xdc, 15);
                break;
            case MpFamily.Map:
                itemBytes = 2;
                (length, minimum) = marker <= 0x8f ? (marker & 0x0f, -1) : (marker - 0xde, 15);
                break;
            default:
                throw new ArgumentException("not a length family", nameof(family));
        }

        if (minimum == -1)
        {
            return CheckRemaining(length, itemBytes);
        }

        // the explicit-width formats: str 8/16/32 (width 1, 2, 4), bin 8/16/32, array 16/32, map 16/32
        var widthBytes = family is MpFamily.Array or MpFamily.Map ? 2 << length : 1 << length;
        var declared = (long)Big.FromBytes(Read(widthBytes));
        if (declared <= LimitFor(family, length))
        {
            throw new Refusal("non-shortest");
        }

        return CheckRemaining(declared, itemBytes);
    }

    /// <summary>The largest length the previous (shorter) format of the family can hold.</summary>
    private static long LimitFor(MpFamily family, int widthIndex) =>
        family switch
        {
            MpFamily.Str => widthIndex switch
            {
                0 => 31,
                1 => byte.MaxValue,
                _ => ushort.MaxValue,
            },
            MpFamily.Bin => widthIndex switch
            {
                0 => -1,
                1 => byte.MaxValue,
                _ => ushort.MaxValue,
            },
            _ => widthIndex == 0 ? 15 : ushort.MaxValue,
        };

    private int CheckRemaining(long length, int itemBytes)
    {
        if (length * itemBytes > Remaining)
        {
            throw new Refusal("under-read");
        }

        return (int)length;
    }

    private static BigInteger Unsigned(byte[] payload, long shorterMax, string reason)
    {
        var value = Big.FromBytes(payload);
        return value <= shorterMax ? throw new Refusal(reason) : value;
    }

    private static BigInteger Signed(byte[] payload, long shorterMin)
    {
        var width = payload.Length * 8;
        var raw = Big.FromBytes(payload);
        var value = raw >= Big.Pow2(width - 1) ? raw - Big.Pow2(width) : raw;
        return value >= shorterMin ? throw new Refusal("non-shortest") : value;
    }
}
