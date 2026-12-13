// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Text;

namespace VectorGen;

/// <summary>Checks cases against the .NET types (Int128, Half, float, double, Decimal32/64/128, Guid, Convert, DateTimeOffset) and BinaryPrimitives.</summary>
internal static class DotnetOracle
{
    private static readonly CultureInfo Ci = CultureInfo.InvariantCulture;

    /// <summary>Returns a message when a .NET type contradicts the case; null when it agrees or cannot judge.</summary>
    public static string? Check(Case c, out bool judged)
    {
        judged = false;
        if (c.Arith is { } arith)
        {
            judged = true;
            return CheckArithmetic(c, arith);
        }

        var kind = c.Kind;
        if (c.Slot is not null)
        {
            if (
                c.Expect == "golden"
                && c.Value is VMembers keyed
                && TypeRef.Parse(c.Slot) is MapRef { HasUuidKeys: true }
            )
            {
                judged = true;
                return UuidKeyedMap(c, keyed);
            }

            return null;
        }

        string? result = null;
        if (Kinds.IsInteger(kind))
        {
            result = Ints(c, out judged);
        }
        else if (kind is "binary16" or "binary32" or "binary64")
        {
            result = Floats(c, out judged);
        }
        else if (Kinds.IsDecimal(kind))
        {
            result = Decimals(c, out judged);
        }
        else if (kind is "uuid" or "bytes" or "uri" or "datetime" or "date" or "time")
        {
            result = Scalar(c, out judged);
        }

        return result;
    }

    // ---- integers -------------------------------------------------------------------------------------------

    private static byte[] IntBytes(string kind, BigInteger v)
    {
        if (Kinds.IsWideInteger(kind))
        {
            var buffer = new byte[18];
            buffer[0] = 0xd8;
            buffer[1] = (byte)(kind == "int128" ? 0x15 : 0x16);
            if (kind == "int128")
            {
                BinaryPrimitives.WriteInt128BigEndian(buffer.AsSpan(2), (Int128)v);
            }
            else
            {
                BinaryPrimitives.WriteUInt128BigEndian(buffer.AsSpan(2), (UInt128)v);
            }

            return buffer;
        }

        if (v >= 0)
        {
            var u = (ulong)v;
            if (u <= 127)
            {
                return [(byte)u];
            }

            if (u <= byte.MaxValue)
            {
                return [0xcc, (byte)u];
            }

            if (u <= ushort.MaxValue)
            {
                var b = new byte[3];
                b[0] = 0xcd;
                BinaryPrimitives.WriteUInt16BigEndian(b.AsSpan(1), (ushort)u);
                return b;
            }

            if (u <= uint.MaxValue)
            {
                var b = new byte[5];
                b[0] = 0xce;
                BinaryPrimitives.WriteUInt32BigEndian(b.AsSpan(1), (uint)u);
                return b;
            }

            var eight = new byte[9];
            eight[0] = 0xcf;
            BinaryPrimitives.WriteUInt64BigEndian(eight.AsSpan(1), u);
            return eight;
        }

        var s = (long)v;
        if (s >= -32)
        {
            return [(byte)(sbyte)s];
        }

        if (s >= sbyte.MinValue)
        {
            return [0xd0, (byte)(sbyte)s];
        }

        if (s >= short.MinValue)
        {
            var b = new byte[3];
            b[0] = 0xd1;
            BinaryPrimitives.WriteInt16BigEndian(b.AsSpan(1), (short)s);
            return b;
        }

        if (s >= int.MinValue)
        {
            var b = new byte[5];
            b[0] = 0xd2;
            BinaryPrimitives.WriteInt32BigEndian(b.AsSpan(1), (int)s);
            return b;
        }

        var last = new byte[9];
        last[0] = 0xd3;
        BinaryPrimitives.WriteInt64BigEndian(last.AsSpan(1), s);
        return last;
    }

    private static string IntText(string kind, BigInteger v) =>
        kind switch
        {
            "int8" => ((sbyte)v).ToString(Ci),
            "int16" => ((short)v).ToString(Ci),
            "int32" => ((int)v).ToString(Ci),
            "int64" or "duration" => ((long)v).ToString(Ci),
            "uint8" => ((byte)v).ToString(Ci),
            "uint16" => ((ushort)v).ToString(Ci),
            "uint32" => ((uint)v).ToString(Ci),
            "uint64" => ((ulong)v).ToString(Ci),
            "int128" => ((Int128)v).ToString(Ci),
            _ => ((UInt128)v).ToString(Ci),
        };

    /// <summary>Does the token parse into the .NET type of the kind?</summary>
    private static bool FitsType(string kind, string token) =>
        kind switch
        {
            "int8" => sbyte.TryParse(token, NumberStyles.AllowLeadingSign, Ci, out _),
            "int16" => short.TryParse(token, NumberStyles.AllowLeadingSign, Ci, out _),
            "int32" => int.TryParse(token, NumberStyles.AllowLeadingSign, Ci, out _),
            "int64" or "duration" => long.TryParse(token, NumberStyles.AllowLeadingSign, Ci, out _),
            "uint8" => byte.TryParse(token, NumberStyles.None, Ci, out _),
            "uint16" => ushort.TryParse(token, NumberStyles.None, Ci, out _),
            "uint32" => uint.TryParse(token, NumberStyles.None, Ci, out _),
            "uint64" => ulong.TryParse(token, NumberStyles.None, Ci, out _),
            "int128" => Int128.TryParse(token, NumberStyles.AllowLeadingSign, Ci, out _),
            _ => UInt128.TryParse(token, NumberStyles.None, Ci, out _),
        };

    private static string? Ints(Case c, out bool judged)
    {
        judged = true;
        var kind = c.Kind;
        if (c.Expect == "golden")
        {
            var v = ((VInt)c.Value!).Value;
            if (c.MsgPack is not null && Hex.Encode(IntBytes(kind, v)) != c.MsgPack)
            {
                return $"msgpack {c.MsgPack} but BinaryPrimitives gives {Hex.Encode(IntBytes(kind, v))}";
            }

            return c.Json is not null && IntText(kind, v) != c.Json
                ? $"json {c.Json} but ToString gives {IntText(kind, v)}"
                : null;
        }

        if (c.Expect != "refuse")
        {
            judged = false;
            return null;
        }

        if (c.Wire == "json")
        {
            // a token the type parses must not be a range refusal; a token it refuses must not be fine
            var token = c.Input!;
            var parsesAsInteger =
                BigInteger.TryParse(token, NumberStyles.AllowLeadingSign, Ci, out var big)
                && Big.Str(big) == token;
            if (c.Reason == "range")
            {
                return parsesAsInteger && !FitsType(kind, token)
                    ? null
                    : $"range refusal {token}: the .NET type {(FitsType(kind, token) ? "holds" : "cannot parse")} it";
            }

            if (c.Reason == "non-canonical-text" && parsesAsInteger)
            {
                return $"{token} is the canonical text of {big}";
            }

            judged = c.Reason is "range" or "non-canonical-text";
            return null;
        }

        if (c.Wire == "msgpack" && c.Reason is "non-shortest" or "range")
        {
            // decode with BinaryPrimitives: the value the bytes hold and the shortest encoding of it
            var input = Hex.Decode(c.Input!);
            var held = DecodeInt(input);
            if (held is null)
            {
                return "the input is not an int-family value";
            }

            var canonical = Hex.Encode(IntBytes(held.Value >= 0 ? "uint64" : "int64", held.Value));
            if (c.Reason == "non-shortest")
            {
                return Hex.Encode(input) != canonical
                    ? null
                    : "the bytes are the shortest encoding";
            }

            return FitsKind(kind, held.Value) ? "the value fits the kind" : null;
        }

        judged = false;
        return null;
    }

    private static bool FitsKind(string kind, BigInteger v) =>
        v >= Kinds.Min(kind) && v <= Kinds.Max(kind);

    private static BigInteger? DecodeInt(byte[] b)
    {
        if (b.Length == 0)
        {
            return null;
        }

        var m = b[0];
        return m switch
        {
            <= 0x7f => m,
            >= 0xe0 => (sbyte)m,
            0xcc when b.Length == 2 => b[1],
            0xcd when b.Length == 3 => BinaryPrimitives.ReadUInt16BigEndian(b.AsSpan(1)),
            0xce when b.Length == 5 => BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(1)),
            0xcf when b.Length == 9 => BinaryPrimitives.ReadUInt64BigEndian(b.AsSpan(1)),
            0xd0 when b.Length == 2 => (sbyte)b[1],
            0xd1 when b.Length == 3 => BinaryPrimitives.ReadInt16BigEndian(b.AsSpan(1)),
            0xd2 when b.Length == 5 => BinaryPrimitives.ReadInt32BigEndian(b.AsSpan(1)),
            0xd3 when b.Length == 9 => BinaryPrimitives.ReadInt64BigEndian(b.AsSpan(1)),
            _ => null,
        };
    }

    // ---- floats ---------------------------------------------------------------------------------------------

    private static (string Digits, int N) Digits(string roundTrip)
    {
        // "R" gives forms such as 1E+21, 1.5, 0.0001 and 1.7976931348623157E+308
        var t = roundTrip.TrimStart('-');
        var e = 0;
        var idx = t.IndexOf('E', StringComparison.Ordinal);
        if (idx >= 0)
        {
            e = int.Parse(t[(idx + 1)..], NumberStyles.AllowLeadingSign, Ci);
            t = t[..idx];
        }

        var dot = t.IndexOf('.', StringComparison.Ordinal);
        var integer = dot < 0 ? t : t[..dot];
        var fraction = dot < 0 ? string.Empty : t[(dot + 1)..];
        var all = integer + fraction;
        var point = integer.Length + e;
        var lead = all.Length - all.TrimStart('0').Length;
        all = all[lead..].TrimEnd('0');
        return (all, point - lead);
    }

    private static string FloatText(string kind, byte[] bits)
    {
        string round;
        bool negative;
        bool zero;
        switch (kind)
        {
            case "binary16":
                var h = BitConverter.UInt16BitsToHalf(BinaryPrimitives.ReadUInt16BigEndian(bits));
                (round, negative, zero) = (h.ToString("R", Ci), Half.IsNegative(h), h == Half.Zero);
                break;
            case "binary32":
                var f = BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32BigEndian(bits));
                (round, negative, zero) = (f.ToString("R", Ci), float.IsNegative(f), f == 0);
                break;
            default:
                var d = BitConverter.Int64BitsToDouble(BinaryPrimitives.ReadInt64BigEndian(bits));
                (round, negative, zero) = (d.ToString("R", Ci), double.IsNegative(d), d == 0);
                break;
        }

        if (zero)
        {
            return negative ? "-0" : "0";
        }

        var (digits, n) = Digits(round);
        return (negative ? "-" : string.Empty) + FloatFormat.Layout(digits, n);
    }

    private static string? Floats(Case c, out bool judged)
    {
        judged = true;
        var kind = c.Kind;
        if (c.Expect == "golden")
        {
            var bits = ((VBits)c.Value!).Bytes;
            var marker = kind switch
            {
                "binary16" => "d518",
                "binary32" => "ca",
                _ => "cb",
            };
            if (c.MsgPack != marker + Hex.Encode(bits))
            {
                return $"msgpack {c.MsgPack} is not {marker}{Hex.Encode(bits)}";
            }

            var text = FloatText(kind, bits);
            return text == c.Json ? null : $"json {c.Json} but the .NET shortest text is {text}";
        }

        if (c.Expect == "refuse" && c.Wire == "json" && c.Reason is "range" or "non-canonical-text")
        {
            var token = c.Input!;
            byte[] parsed;
            switch (kind)
            {
                case "binary16":
                    var h = Half.Parse(token, Ci);
                    if (Half.IsInfinity(h))
                    {
                        return c.Reason == "range"
                            ? null
                            : "the .NET type rounds the text to infinity";
                    }

                    parsed = BitConverter.GetBytes(BitConverter.HalfToUInt16Bits(h));
                    Array.Reverse(parsed);
                    break;
                case "binary32":
                    var f = float.Parse(token, Ci);
                    if (float.IsInfinity(f))
                    {
                        return c.Reason == "range"
                            ? null
                            : "the .NET type rounds the text to infinity";
                    }

                    parsed = BitConverter.GetBytes(f);
                    Array.Reverse(parsed);
                    break;
                default:
                    var d = double.Parse(token, Ci);
                    if (double.IsInfinity(d))
                    {
                        return c.Reason == "range"
                            ? null
                            : "the .NET type rounds the text to infinity";
                    }

                    parsed = BitConverter.GetBytes(d);
                    Array.Reverse(parsed);
                    break;
            }

            return c.Reason == "range" ? "the .NET type holds the text as a finite value"
                : FloatText(kind, parsed) != token ? null
                : "the text is the .NET shortest text";
        }

        if (c.Expect == "refuse" && c.Wire == "msgpack" && c.Reason == "non-finite")
        {
            var input = Hex.Decode(c.Input!);
            var nonFinite = kind switch
            {
                "binary16" => Half.IsNaN(
                    BitConverter.UInt16BitsToHalf(
                        BinaryPrimitives.ReadUInt16BigEndian(input.AsSpan(2))
                    )
                )
                    || Half.IsInfinity(
                        BitConverter.UInt16BitsToHalf(
                            BinaryPrimitives.ReadUInt16BigEndian(input.AsSpan(2))
                        )
                    ),
                "binary32" => !float.IsFinite(
                    BitConverter.Int32BitsToSingle(
                        BinaryPrimitives.ReadInt32BigEndian(input.AsSpan(1))
                    )
                ),
                _ => !double.IsFinite(
                    BitConverter.Int64BitsToDouble(
                        BinaryPrimitives.ReadInt64BigEndian(input.AsSpan(1))
                    )
                ),
            };
            return nonFinite ? null : "the .NET type holds a finite value";
        }

        judged = false;
        return null;
    }

    // ---- decimals -------------------------------------------------------------------------------------------

    private static string? Decimals(Case c, out bool judged)
    {
        judged = true;
        var kind = c.Kind;
        if (c.Expect == "golden" && c.Value is VDec datum && c.Json is not null)
        {
            var bits = DecimalBits(kind, c.Json);
            var payload = c.MsgPack![4..];
            return bits == payload
                ? null
                : $"Parse({c.Json}) encodes to {bits}, the case has {payload}";
        }

        if (
            c.Expect == "refuse"
            && c.Wire == "msgpack"
            && c.Reason is "non-finite" or "negative-zero"
        )
        {
            var payload = Hex.Decode(c.Input!)[2..];
            return DecimalVerdict(kind, payload) == c.Reason
                ? null
                : $".NET says {DecimalVerdict(kind, payload)}";
        }

        if (c.Expect == "refuse" && c.Wire == "json" && c.Reason == "negative-zero")
        {
            var zero = Hex.Decode(DecimalBits(kind, c.Input!));
            return DecimalVerdict(kind, zero) == "negative-zero"
                ? null
                : "Parse does not give a negative zero";
        }

        judged = false;
        return null;
    }

    private static string DecimalBits(string kind, string text) =>
        kind switch
        {
            "decimal32" => Hex.Encode(
                BitConverter.GetBytes(
                    BinaryPrimitives.ReverseEndianness(
                        Decimal32.EncodeBinary(Decimal32.Parse(text, NumberStyles.Float, Ci))
                    )
                )
            ),
            "decimal64" => Hex.Encode(
                BitConverter.GetBytes(
                    BinaryPrimitives.ReverseEndianness(
                        Decimal64.EncodeBinary(Decimal64.Parse(text, NumberStyles.Float, Ci))
                    )
                )
            ),
            _ => Hex.Encode(
                Big.ToBytes(
                    (BigInteger)
                        Decimal128.EncodeBinary(Decimal128.Parse(text, NumberStyles.Float, Ci)),
                    16
                )
            ),
        };

    private static string DecimalVerdict(string kind, byte[] payload)
    {
        switch (kind)
        {
            case "decimal32":
                var v32 = Decimal32.DecodeBinary(BinaryPrimitives.ReadUInt32BigEndian(payload));
                return Decimal32.IsNaN(v32) || Decimal32.IsInfinity(v32) ? "non-finite"
                    : Decimal32.IsNegative(v32) && v32 == Decimal32.Zero ? "negative-zero"
                    : Decimal32.EncodeBinary(v32) != BinaryPrimitives.ReadUInt32BigEndian(payload)
                        ? "non-canonical"
                    : "ok";
            case "decimal64":
                var v64 = Decimal64.DecodeBinary(BinaryPrimitives.ReadUInt64BigEndian(payload));
                return Decimal64.IsNaN(v64) || Decimal64.IsInfinity(v64) ? "non-finite"
                    : Decimal64.IsNegative(v64) && v64 == Decimal64.Zero ? "negative-zero"
                    : Decimal64.EncodeBinary(v64) != BinaryPrimitives.ReadUInt64BigEndian(payload)
                        ? "non-canonical"
                    : "ok";
            default:
                var raw = BinaryPrimitives.ReadUInt128BigEndian(payload);
                var v = Decimal128.DecodeBinary(raw);
                return Decimal128.IsNaN(v) || Decimal128.IsInfinity(v) ? "non-finite"
                    : Decimal128.IsNegative(v) && v == Decimal128.Zero ? "negative-zero"
                    : Decimal128.EncodeBinary(v) != raw ? "non-canonical"
                    : "ok";
        }
    }

    // ---- uuid-keyed maps --------------------------------------------------------------------------------------

    /// <summary>
    /// OT-WIRE-513: every key parses as a <see cref="Guid"/>, the keys ascend by the big-endian bytes <see cref="Guid"/>
    /// writes, that order equals the ordinal order of the texts, and
    /// the MessagePack bytes start with the keys as fixext 16 code 0x11 in that order.
    /// </summary>
    private static string? UuidKeyedMap(Case c, VMembers map)
    {
        if (
            c.MsgPack is { } mp
            && map.Members.Count <= 15
            && !mp.StartsWith("8" + map.Members.Count.ToString("x", Ci), StringComparison.Ordinal)
        )
        {
            return "the fixmap header does not hold the entry count";
        }

        byte[]? previous = null;
        string? previousText = null;
        foreach (var (text, _) in map.Members)
        {
            var guid = Guid.ParseExact(text, "D");
            var bytes = new byte[16];
            guid.TryWriteBytes(bytes, bigEndian: true, out _);
            if (guid.ToString("D", Ci) != text)
            {
                return $"{text} is not the canonical text of its Guid";
            }

            if (
                previous is not null
                && (
                    previous.AsSpan().SequenceCompareTo(bytes) >= 0
                    || string.CompareOrdinal(previousText, text) >= 0
                )
            )
            {
                return "the keys do not ascend by their bytes and by their text";
            }

            if (
                c.MsgPack is not null
                && !c.MsgPack.Contains("d811" + Hex.Encode(bytes), StringComparison.Ordinal)
            )
            {
                return $"{text} is not a fixext 16 key in the MessagePack bytes";
            }

            if (
                c.Json is not null
                && !c.Json.Contains("\"" + text + "\":", StringComparison.Ordinal)
            )
            {
                return $"{text} is not a key in the JSON text";
            }

            (previous, previousText) = (bytes, text);
        }

        return null;
    }

    // ---- scalars --------------------------------------------------------------------------------------------

    private static string? Scalar(Case c, out bool judged)
    {
        if (c is { Kind: "datetime", Expect: "refuse", Reason: "range", Input: { } input })
        {
            // OT-WIRE-411: .NET cannot hold an instant outside years 0001 to 9999 either
            judged = true;
            return DateTimeOffset.TryParseExact(
                input[1..^1],
                "yyyy-MM-dd'T'HH:mm:ss.ffffffK",
                Ci,
                DateTimeStyles.None,
                out _
            )
                ? $"{input} parses as a .NET DateTimeOffset"
                : null;
        }

        judged = c.Expect == "golden";
        if (!judged || c.Value is null)
        {
            return null;
        }

        switch (c.Kind)
        {
            case "uuid":
                var guid = Guid.ParseExact(((VText)c.Value).Text, "D");
                var bytes = new byte[16];
                guid.TryWriteBytes(bytes, bigEndian: true, out _);
                return
                    c.MsgPack == "d811" + Hex.Encode(bytes)
                    && c.Json == "\"" + guid.ToString("D", Ci) + "\""
                    ? null
                    : "uuid bytes or text differ from Guid";
            case "uri":
                // .NET is lenient (it accepts a space and non-ASCII) and normalizes, so it can only confirm a golden: .NET must hold
                // the text as an absolute URI and its original string must be the text (every golden is held: number-text.md section 9)
                var uriText = ((VText)c.Value).Text;
                if (!Uri.TryCreate(uriText, UriKind.Absolute, out var uri))
                {
                    return $"{uriText} is not held by .NET as an absolute Uri";
                }

                return uri.OriginalString == uriText
                    ? null
                    : $"{uriText} is held by .NET as {uri.OriginalString}";
            case "bytes":
                var data = ((VBytes)c.Value).Bytes;
                return c.Json == "\"" + Convert.ToBase64String(data) + "\""
                    ? null
                    : "base64 differs from Convert";
            default:
                var text = ((VText)c.Value).Text;
                var ok = c.Kind switch
                {
                    "datetime" => DateTimeOffset.TryParseExact(
                        text,
                        "yyyy-MM-dd'T'HH:mm:ss.ffffffK",
                        Ci,
                        DateTimeStyles.None,
                        out _
                    ),
                    "date" => DateOnly.TryParseExact(
                        text,
                        "yyyy-MM-dd",
                        Ci,
                        DateTimeStyles.None,
                        out _
                    ),
                    _ => TimeOnly.TryParseExact(
                        text,
                        "HH:mm:ss.ffffff",
                        Ci,
                        DateTimeStyles.None,
                        out _
                    ),
                };
                return ok ? null : $"{text} does not parse as a .NET {c.Kind}";
        }
    }

    // ---- arithmetic -----------------------------------------------------------------------------------------

    /// <summary>Rounds to the given exponent; a positive exponent is left to Quantize (which rounds half-even).</summary>
    private static Decimal128 RoundTo(Decimal128 x, int exponent, MidpointRounding mode) =>
        exponent > 0 ? x : Decimal128.Round(x, -exponent, mode);

    private static Decimal128 D(VDec d) =>
        Decimal128.Parse(DecimalFormat.Text(d), NumberStyles.Float, Ci);

    /// <summary>A conversion is exact when converting back gives the same value and the same quantum; the built-in conversions round silently.</summary>
    private static string? CheckConversion(Case c, Arithmetic a)
    {
        var golden = c.Expect == "golden";
        bool exact;
        switch (a.From, a.To)
        {
            case ("decimal128", "decimal64"):
                var x64 = D((VDec)a.Operands[0]);
                var back64 = (Decimal128)(Decimal64)x64;
                exact = back64 == x64 && Decimal128.HaveSameQuantum(back64, x64);
                break;
            case ("decimal128", "decimal32"):
                var x32 = D((VDec)a.Operands[0]);
                var back32 = (Decimal128)(Decimal32)x32;
                exact = back32 == x32 && Decimal128.HaveSameQuantum(back32, x32);
                break;
            case ("decimal128", "fixed96"):
                var x = D((VDec)a.Operands[0]);
                try
                {
                    var back = (Decimal128)(decimal)x;
                    exact = back == x && Decimal128.HaveSameQuantum(back, x);
                }
                catch (OverflowException)
                {
                    exact = false;
                }

                break;
            case ("decimal64", "decimal128"):
                exact =
                    Decimal128.EncodeBinary(
                        (Decimal128)
                            Decimal64.Parse(
                                DecimalFormat.Text((VDec)a.Operands[0]),
                                NumberStyles.Float,
                                Ci
                            )
                    ) == BidBits((VDec)a.Result!);
                break;
            case ("decimal32", "decimal128"):
                exact =
                    Decimal128.EncodeBinary(
                        (Decimal128)
                            Decimal32.Parse(
                                DecimalFormat.Text((VDec)a.Operands[0]),
                                NumberStyles.Float,
                                Ci
                            )
                    ) == BidBits((VDec)a.Result!);
                break;
            case ("fixed96", "decimal128"):
                var d = (VDec)a.Operands[0];
                var words = Big.ToBytes(d.Coefficient, 12);
                var scaled = new decimal(
                    BinaryPrimitives.ReadInt32BigEndian(words.AsSpan(8)),
                    BinaryPrimitives.ReadInt32BigEndian(words.AsSpan(4)),
                    BinaryPrimitives.ReadInt32BigEndian(words),
                    d.Sign == 1,
                    (byte)-d.Exponent
                );
                exact = Decimal128.EncodeBinary((Decimal128)scaled) == BidBits((VDec)a.Result!);
                break;
            case ("int128", "decimal128"):
                var big = ((VInt)a.Operands[0]).Value;
                var converted = Decimal128.CreateTruncating((Int128)big);
                exact =
                    BigInteger.TryParse(
                        converted.ToString("F0", Ci),
                        NumberStyles.AllowLeadingSign,
                        Ci,
                        out var text
                    )
                    && text == big
                    && Big.Digits(BigInteger.Abs(big)) <= 34;
                break;
            default:
                return null;
        }

        return golden == exact
            ? null
            : $".NET says the conversion is {(exact ? "exact" : "lossy")}";
    }

    private static string? CheckArithmetic(Case c, Arithmetic a)
    {
        if (a.Op == "convert")
        {
            return CheckConversion(c, a);
        }

        var o = a.Operands;
        Decimal128 x = D((VDec)o[0]);
        MidpointRounding Mode() =>
            a.Mode switch
            {
                "ToEven" => MidpointRounding.ToEven,
                "AwayFromZero" => MidpointRounding.AwayFromZero,
                "ToZero" => MidpointRounding.ToZero,
                "ToPositiveInfinity" => MidpointRounding.ToPositiveInfinity,
                _ => MidpointRounding.ToNegativeInfinity,
            };

        if (a.Op == "compare")
        {
            return Math.Sign(x.CompareTo(D((VDec)o[1]))) == (int)((VInt)a.Result!).Value
                ? null
                : ".NET CompareTo differs";
        }

        Decimal128 result;
        switch (a.Op)
        {
            case "add":
                result = x + D((VDec)o[1]);
                break;
            case "subtract":
                result = x - D((VDec)o[1]);
                break;
            case "multiply":
                result = x * D((VDec)o[1]);
                break;
            case "divide":
                if (((VDec)o[2]).Exponent > 0 && a.Mode != "ToEven")
                {
                    return null; // Decimal128.Round takes no negative digit count and Quantize rounds half-even only
                }

                result = Decimal128.Quantize(
                    RoundTo(x / D((VDec)o[1]), ((VDec)o[2]).Exponent, Mode()),
                    D((VDec)o[2])
                );
                break;
            case "quantize":
                if (((VDec)o[1]).Exponent > 0 && a.Mode != "ToEven")
                {
                    return null;
                }

                result = Decimal128.Quantize(
                    RoundTo(x, ((VDec)o[1]).Exponent, Mode()),
                    D((VDec)o[1])
                );
                break;
            default:
                result = Decimal128.Round(x, (int)((VInt)o[1]).Value, Mode());
                break;
        }

        if (c.Expect == "golden")
        {
            var expected = (VDec)a.Result!;
            var bits = Decimal128.EncodeBinary(result);
            var want = BidBits(expected);
            return bits == want
                ? null
                : $".NET gives {result.ToString(Ci)} (bits {bits:x32}), the case has {DecimalFormat.Text(expected)}";
        }

        // a refusal: .NET gives infinity, NaN or a rounded value (it has no inexact flag)
        // "range" results have no BCL witness: .NET gives a rounded value or NaN and has no inexact flag
        return c.Reason == "non-finite" && Decimal128.IsFinite(result)
            ? $".NET gives the finite {result.ToString(Ci)}"
            : null;
    }

    private static UInt128 BidBits(VDec d) =>
        BinaryPrimitives.ReadUInt128BigEndian(
            DecimalFormat.Decimal128.Encode(d.Sign, d.Coefficient, d.Exponent)
        );
}
