// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace VectorGen;

/// <summary>The frame types of spec/session.md section 3.2.</summary>
internal static class FrameType
{
    public const byte HELLO = 0x01;
    public const byte AUTHENTICATE = 0x02;
    public const byte AUTHENTICATED = 0x03;
    public const byte DRAIN = 0x04;
    public const byte REFRESH = 0x05;
    public const byte REFRESHED = 0x06;
    public const byte OPEN = 0x10;
    public const byte MESSAGE = 0x11;
    public const byte END = 0x12;
    public const byte PROBLEM = 0x13;
    public const byte PUSH = 0x14;
    public const byte RESET = 0x20;

    private static readonly Dictionary<byte, string> Names = new()
    {
        [HELLO] = "hello",
        [AUTHENTICATE] = "authenticate",
        [AUTHENTICATED] = "authenticated",
        [DRAIN] = "drain",
        [REFRESH] = "refresh",
        [REFRESHED] = "refreshed",
        [OPEN] = "open",
        [MESSAGE] = "message",
        [END] = "end",
        [PROBLEM] = "problem",
        [PUSH] = "push",
        [RESET] = "reset",
    };

    public static bool IsDefined(byte type) => Names.ContainsKey(type);

    public static string Name(byte type) => Names[type];

    /// <summary>The payload limit of a frame type (spec/session.md section 12): control frames and OPEN 16 KiB, PROBLEM 64 KiB, the rest the 16 MiB ceiling.</summary>
    public static long DefaultLimit(byte type) =>
        type switch
        {
            HELLO or AUTHENTICATE or AUTHENTICATED or REFRESH or REFRESHED or OPEN => 16 * 1024,
            PROBLEM => 64 * 1024,
            _ => SessionFrames.CEILING,
        };
}

/// <summary>QUIC variable-length integers (RFC 9000 section 16), shortest form only (OT-SES-100).</summary>
internal static class Varint
{
    public const ulong MAX = (1UL << 62) - 1;

    public static byte[] Write(ulong value)
    {
        if (value <= 63)
        {
            return [(byte)value];
        }

        if (value <= 16383)
        {
            return [(byte)(0x40 | (value >> 8)), (byte)value];
        }

        if (value <= 1073741823)
        {
            return [(byte)(0x80 | (value >> 24)), (byte)(value >> 16), (byte)(value >> 8), (byte)value];
        }

        ArgumentOutOfRangeException.ThrowIfGreaterThan(value, MAX);

        var bytes = new byte[8];
        for (var i = 0; i < 8; i++)
        {
            bytes[i] = (byte)(value >> (56 - (8 * i)));
        }

        bytes[0] |= 0xc0;
        return bytes;
    }

    /// <summary>Reads one varint at <paramref name="position"/>; refuses a cut one (under-read) and a longer form than the value needs (non-shortest).</summary>
    public static ulong Read(byte[] data, ref int position)
    {
        if (position >= data.Length)
        {
            throw new Refusal("under-read");
        }

        var width = 1 << (data[position] >> 6);
        if (position + width > data.Length)
        {
            throw new Refusal("under-read");
        }

        var value = (ulong)(data[position] & 0x3f);
        for (var i = 1; i < width; i++)
        {
            value = (value << 8) | data[position + i];
        }

        if (Write(value).Length != width)
        {
            throw new Refusal("non-shortest");
        }

        position += width;
        return value;
    }
}

/// <summary>One frame as a reader returns it.</summary>
internal sealed record SessionFrame(byte Type, byte[] Payload);

/// <summary>The reference frame codec of spec/session.md sections 3 and 11.</summary>
internal static class SessionFrames
{
    public const long CEILING = 16L * 1024 * 1024;

    public static byte[] Write(byte type, byte[] payload) => [type, .. Varint.Write((ulong)payload.Length), .. payload];

    public static byte[] WebSocketMessage(ulong stream, byte[] frame) => [.. Varint.Write(stream), .. frame];

    /// <summary>
    /// Reads one frame at <paramref name="position"/> in the order of OT-SES-106: the type (unknown-frame; RESET on
    /// WebTransport is frame-order), the length (under-read, non-shortest), the fixed length of END, DRAIN and RESET
    /// (frame-length), the limit (frame-too-large), the payload (under-read).
    /// </summary>
    public static SessionFrame Read(byte[] data, ref int position, bool webSocket, long? limit)
    {
        if (position >= data.Length)
        {
            throw new Refusal("under-read");
        }

        var type = data[position];
        if (!FrameType.IsDefined(type))
        {
            throw new Refusal("unknown-frame");
        }

        if (type == FrameType.RESET && !webSocket)
        {
            throw new Refusal("frame-order");
        }

        position++;
        var length = Varint.Read(data, ref position);
        var fixedLength = type switch
        {
            FrameType.END or FrameType.DRAIN => 0UL,
            FrameType.RESET => 1UL,
            _ => (ulong?)null,
        };
        if (fixedLength is { } expected && length != expected)
        {
            throw new Refusal("frame-length");
        }

        if (length > (ulong)(limit ?? FrameType.DefaultLimit(type)))
        {
            throw new Refusal("frame-too-large");
        }

        if ((ulong)(data.Length - position) < length)
        {
            throw new Refusal("under-read");
        }

        var payload = data.AsSpan(position, (int)length).ToArray();
        position += (int)length;
        return new SessionFrame(type, payload);
    }

    /// <summary>Reads the frames of one direction of a WebTransport stream that ends after <paramref name="data"/>.</summary>
    public static List<SessionFrame> ReadStream(byte[] data, long? limit)
    {
        var frames = new List<SessionFrame>();
        var position = 0;
        while (position < data.Length)
        {
            frames.Add(Read(data, ref position, webSocket: false, limit));
        }

        return frames;
    }

    /// <summary>Reads one WebSocket message: a stream id and exactly one frame (OT-SES-900).</summary>
    public static (ulong Stream, SessionFrame Frame) ReadWebSocketMessage(byte[] message, long? limit)
    {
        var position = 0;
        var stream = Varint.Read(message, ref position);
        var frame = Read(message, ref position, webSocket: true, limit);
        if (position != message.Length)
        {
            throw new Refusal("frame-length");
        }

        return (stream, frame);
    }
}

/// <summary>A value of a protocol object or of a scenario type, enough for the session vectors.</summary>
internal abstract record SV;

/// <summary>A <c>string</c>.</summary>
internal sealed record SStr(string Text) : SV;

/// <summary>A <c>uuid</c>, as its canonical text.</summary>
internal sealed record SUuid(string Text) : SV;

/// <summary>A <c>date</c>, <c>time</c> or <c>datetime</c>, as its canonical text.</summary>
internal sealed record SDate(string Text) : SV;

/// <summary>An integer kind or a <c>duration</c>.</summary>
internal sealed record SInt(long Value) : SV;

/// <summary>A <c>bytes</c> value.</summary>
internal sealed record SBytes(byte[] Data) : SV;

/// <summary>Null.</summary>
internal sealed record SNull : SV;

/// <summary>A boolean (in a <c>json</c> value).</summary>
internal sealed record SBool(bool Value) : SV;

/// <summary>A list.</summary>
internal sealed record SList(IReadOnlyList<SV> Items) : SV;

/// <summary>An object: its members in position order.</summary>
internal sealed record SObj(IReadOnlyList<KeyValuePair<string, SV>> Members) : SV;

/// <summary>A case of a union: the tag, the case id and the case's members in position order.</summary>
internal sealed record SUnion(int Tag, string Id, IReadOnlyList<KeyValuePair<string, SV>> Members) : SV;

/// <summary>Writes an <see cref="SV"/> in the forms of protocol.md section 4.</summary>
internal static class SessionValues
{
    public static SObj Obj(params (string Name, SV Value)[] members) =>
        new([.. members.Select(m => new KeyValuePair<string, SV>(m.Name, m.Value))]);

    public static SUnion Case(int tag, string id, params (string Name, SV Value)[] members) =>
        new(tag, id, [.. members.Select(m => new KeyValuePair<string, SV>(m.Name, m.Value))]);

    public static byte[] MsgPack(SV value)
    {
        var w = new MpWriter();
        WriteMp(w, value);
        return w.ToArray();
    }

    public static string Json(SV value)
    {
        var b = new StringBuilder();
        WriteJson(b, value);
        return b.ToString();
    }

    private static void WriteMp(MpWriter w, SV value)
    {
        switch (value)
        {
            case SStr s:
                w.Str(s.Text);
                break;
            case SDate d:
                w.Str(d.Text);
                break;
            case SUuid u:
                w.Fixext(0x11, Convert.FromHexString(u.Text.Replace("-", "", StringComparison.Ordinal)));
                break;
            case SInt i:
                w.Int(i.Value);
                break;
            case SBytes bytes:
                w.Bin(bytes.Data);
                break;
            case SNull:
                w.Nil();
                break;
            case SBool b:
                w.Bool(b.Value);
                break;
            case SList l:
                w.ArrayHeader(l.Items.Count);
                foreach (var item in l.Items)
                {
                    WriteMp(w, item);
                }

                break;
            case SObj o:
                w.ArrayHeader(o.Members.Count);
                foreach (var member in o.Members)
                {
                    WriteMp(w, member.Value);
                }

                break;
            case SUnion u:
                w.ArrayHeader(1 + u.Members.Count);
                w.Int(u.Tag);
                foreach (var member in u.Members)
                {
                    WriteMp(w, member.Value);
                }

                break;
            default:
                throw new ArgumentException("unknown value", nameof(value));
        }
    }

    private static void WriteJson(StringBuilder b, SV value)
    {
        switch (value)
        {
            case SStr s:
                b.Append(JsonStrings.Write(s.Text));
                break;
            case SDate d:
                b.Append('"').Append(d.Text).Append('"');
                break;
            case SUuid u:
                b.Append('"').Append(u.Text).Append('"');
                break;
            case SInt i:
                b.Append(i.Value.ToString(CultureInfo.InvariantCulture));
                break;
            case SBytes bytes:
                b.Append('"').Append(Convert.ToBase64String(bytes.Data)).Append('"');
                break;
            case SNull:
                b.Append("null");
                break;
            case SBool bo:
                b.Append(bo.Value ? "true" : "false");
                break;
            case SList l:
                b.Append('[');
                for (var i = 0; i < l.Items.Count; i++)
                {
                    b.Append(i == 0 ? "" : ",");
                    WriteJson(b, l.Items[i]);
                }

                b.Append(']');
                break;
            case SObj o:
                Members(b, o.Members, null);
                break;
            case SUnion u:
                Members(b, u.Members, u.Id);
                break;
            default:
                throw new ArgumentException("unknown value", nameof(value));
        }
    }

    private static void Members(StringBuilder b, IReadOnlyList<KeyValuePair<string, SV>> members, string? caseId)
    {
        b.Append('{');
        var first = true;
        if (caseId is not null)
        {
            b.Append("\"$type\":").Append(JsonStrings.Write(caseId));
            first = false;
        }

        foreach (var member in members)
        {
            b.Append(first ? "" : ",").Append(JsonStrings.Write(member.Key)).Append(':');
            WriteJson(b, member.Value);
            first = false;
        }

        b.Append('}');
    }
}

/// <summary>The reader of the protocol union <c>FilePart</c> (spec/session.md OT-SES-113).</summary>
internal static class FilePartCodec
{
    private static readonly Codec Reader = new(
        new Catalog([
            new ObjectDef("FileChunk", null, [], [new Member("data", "bytes", null)]),
            new ObjectDef(
                "FileHead",
                null,
                [],
                [
                    new Member("contentLength", "nullable<int64>", null),
                    new Member("contentType", "string", null),
                    new Member("fileName", "nullable<string>", null),
                ]
            ),
            new UnionDef("FilePart", [new UnionCase("chunk", "FileChunk"), new UnionCase("head", "FileHead")]),
        ])
    );

    /// <summary>Reads one <c>MESSAGE</c> payload; throws <see cref="Refusal"/> for a value OT-SES-113 refuses.</summary>
    public static void Check(bool msgpack, byte[] payload)
    {
        var type = TypeRef.Parse("FilePart");
        var value = msgpack ? Reader.ReadMsgPack(type, payload) : Reader.ReadJson(type, payload);
        var members = ((VMembers)value).Members.ToDictionary(m => m.Key, m => m.Value, StringComparer.Ordinal);
        if (members.TryGetValue("data", out var data))
        {
            if (((VBytes)data).Bytes.Length == 0)
            {
                throw new Refusal("file-chunk");
            }

            return;
        }

        if (members["contentLength"] is VInt length && length.Value < 0)
        {
            throw new Refusal("file-length");
        }

        if (members["fileName"] is VText name && !IsFileName(name.Text))
        {
            throw new Refusal("file-name");
        }
    }

    /// <summary>1 to 255 bytes of UTF-8, no separator, no control or bidirectional control character, not a dot name.</summary>
    private static bool IsFileName(string name) =>
        Encoding.UTF8.GetByteCount(name) is >= 1 and <= 255
        && name is not ("." or "..")
        && !name.Any(c => c is '/' or '\\' || char.IsControl(c) || IsBidiControl(c));

    private static bool IsBidiControl(char c) =>
        c is '\u061c' or '\u200e' or '\u200f' or (>= '\u202a' and <= '\u202e') or (>= '\u2066' and <= '\u2069');
}
