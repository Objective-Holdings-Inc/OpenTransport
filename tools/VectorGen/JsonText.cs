// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Buffers;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace VectorGen;

/// <summary>
/// A parsed JSON token tree that keeps number tokens and string bytes exactly as written. A token whose own bytes
/// are faulty carries the reason in <see cref="Fault"/>; the tree stops at the first fault, so a typed reader that
/// walks it in text order meets the first faulty token of the body first (OT-WIRE-007, point P20).
/// </summary>
internal abstract record JNode
{
    /// <summary>The reason the bytes of this token are faulty (the first fault in text order), or null.</summary>
    public string? Fault { get; init; }
}

/// <summary>A position where no token can start, or where the text ends: it has no kind, so it fits no slot.</summary>
internal sealed record JFault : JNode;

internal sealed record JNull : JNode;

internal sealed record JBool(bool Value) : JNode;

/// <summary>A number token, as the exact text of the input.</summary>
internal sealed record JNumber(string Raw) : JNode;

/// <summary>A string token: the bytes between the quotes (valid UTF-8 and valid escape syntax up to <see cref="JNode.Fault"/>).</summary>
internal sealed record JString(byte[] Raw) : JNode
{
    public bool HasEscape => Array.IndexOf(Raw, (byte)'\\') >= 0;

    public bool Equals(JString? other) =>
        other is not null && Raw.AsSpan().SequenceEqual(other.Raw);

    public override int GetHashCode() => Raw.Length;
}

/// <summary>An array: the items before the first fault, and the fault of the array itself (a cut or a bad separator, or <c>depth</c>).</summary>
internal sealed record JArray(IReadOnlyList<JNode> Items) : JNode;

internal sealed record JObject(IReadOnlyList<KeyValuePair<JString, JNode>> Members) : JNode;

/// <summary>A strict RFC 8259 parser with the restrictions of OT-WIRE-020: no whitespace, no BOM. It never throws: it stops at the first fault.</summary>
internal sealed class JsonParser
{
    public const int MAX_DEPTH = 64;

    private readonly byte[] _data;
    private int _position;
    private bool _faulted;

    private JsonParser(byte[] data)
    {
        _data = data;
    }

    /// <summary>The root token, and whether bytes follow a complete value (OT-WIRE-026: judged after the value, as <c>syntax</c>).</summary>
    public static (JNode Root, bool Trailing) Parse(byte[] data)
    {
        var parser = new JsonParser(data);
        var root = parser.Value(0);
        return (root, !parser._faulted && parser._position < data.Length);
    }

    private T Mark<T>(T node)
        where T : JNode
    {
        _faulted |= node.Fault is not null;
        return node;
    }

    private JFault Stop(string reason) => Mark(new JFault { Fault = reason });

    private JNode Value(int depth)
    {
        if (_position >= _data.Length)
        {
            return Stop("under-read");
        }

        var c = _data[_position];
        switch (c)
        {
            case (byte)'{':
                return Object(depth + 1);
            case (byte)'[':
                return Array(depth + 1);
            case (byte)'"':
                return String();
            case (byte)'t':
                return Mark(new JBool(true) { Fault = Literal("true") });
            case (byte)'f':
                return Mark(new JBool(false) { Fault = Literal("false") });
            case (byte)'n':
                return Mark(new JNull { Fault = Literal("null") });
            case (byte)'-' or (>= (byte)'0' and <= (byte)'9'):
                return Number();
            default:
                return Stop("syntax");
        }
    }

    /// <summary>The fault of a cut or misspelt literal, or null.</summary>
    private string? Literal(string text)
    {
        foreach (var expected in text)
        {
            if (_position >= _data.Length)
            {
                return "under-read";
            }

            if (_data[_position++] != expected)
            {
                return "syntax";
            }
        }

        return null;
    }

    private JNumber Number()
    {
        var start = _position;
        var fault = ScanNumber();
        return Mark(
            new JNumber(
                fault is null
                    ? Encoding.ASCII.GetString(_data, start, _position - start)
                    : string.Empty
            )
            {
                Fault = fault,
            }
        );
    }

    /// <summary>OT-WIRE-007: a number token is judged on its own bytes, so a cut one is syntax.</summary>
    private string? ScanNumber()
    {
        Accept((byte)'-');
        if (_position >= _data.Length)
        {
            return "syntax";
        }

        if (_data[_position] == '0')
        {
            _position++;
            if (_position < _data.Length && _data[_position] is >= (byte)'0' and <= (byte)'9')
            {
                return "syntax";
            }
        }
        else if (_data[_position] is >= (byte)'1' and <= (byte)'9')
        {
            Digits();
        }
        else
        {
            return "syntax";
        }

        if (Accept((byte)'.') && Digits() == 0)
        {
            return "syntax";
        }

        if (Accept((byte)'e') || Accept((byte)'E'))
        {
            if (!Accept((byte)'+'))
            {
                Accept((byte)'-');
            }

            if (Digits() == 0)
            {
                return "syntax";
            }
        }

        return null;
    }

    private int Digits()
    {
        var count = 0;
        while (_position < _data.Length && _data[_position] is >= (byte)'0' and <= (byte)'9')
        {
            _position++;
            count++;
        }

        return count;
    }

    private bool Accept(byte c)
    {
        if (_position < _data.Length && _data[_position] == c)
        {
            _position++;
            return true;
        }

        return false;
    }

    /// <summary>
    /// A string token. The literal bytes between two escapes are checked as UTF-8 where the next escape, the end or
    /// the closing quote is met, so the first fault in text order wins; the raw bytes kept are the valid ones before it.
    /// </summary>
    private JString String()
    {
        _position++; // opening quote
        var start = _position;
        var segment = start;
        var valid = start;
        string? fault = null;
        while (true)
        {
            var atEnd = _position >= _data.Length;
            var c = atEnd ? (byte)0 : _data[_position];
            if (!atEnd && c != '"' && c >= 0x20 && c != '\\')
            {
                _position++;
                continue;
            }

            var (consumed, bad) = Utf8Prefix(_data.AsSpan(segment.._position), atEnd);
            valid = segment + consumed;
            if (bad)
            {
                fault = "invalid-utf8";
            }
            else if (atEnd)
            {
                fault = "under-read";
            }
            else if (c == '"')
            {
                break;
            }
            else if (c < 0x20)
            {
                fault = "syntax";
            }
            else
            {
                fault = Escape();
            }

            if (fault is not null)
            {
                break;
            }

            segment = _position;
            valid = _position;
        }

        var raw = _data[start..valid];
        if (fault is null)
        {
            _position++; // closing quote
        }

        return Mark(new JString(raw) { Fault = fault });
    }

    /// <summary>The bytes that decode, and whether the next ones are invalid (a sequence cut by the end of the text is not invalid).</summary>
    private static (int Consumed, bool Bad) Utf8Prefix(ReadOnlySpan<byte> span, bool atEnd)
    {
        var consumed = 0;
        while (consumed < span.Length)
        {
            var status = Rune.DecodeFromUtf8(span[consumed..], out _, out var used);
            if (status != OperationStatus.Done)
            {
                return (consumed, status == OperationStatus.InvalidData || !atEnd);
            }

            consumed += used;
        }

        return (consumed, false);
    }

    /// <summary>The fault of a malformed or cut escape (OT-WIRE-027), or null; the position moves past it.</summary>
    private string? Escape()
    {
        _position++; // backslash
        if (_position >= _data.Length)
        {
            return "under-read";
        }

        var e = _data[_position++];
        if (e == 'u')
        {
            for (var i = 0; i < 4; i++)
            {
                if (_position >= _data.Length)
                {
                    return "under-read";
                }

                var h = _data[_position++];
                if (
                    !(
                        h
                        is >= (byte)'0'
                            and <= (byte)'9'
                            or >= (byte)'a'
                            and <= (byte)'f'
                            or >= (byte)'A'
                            and <= (byte)'F'
                    )
                )
                {
                    return "syntax";
                }
            }

            return null;
        }

        return
            e
                is (byte)'"'
                    or (byte)'\\'
                    or (byte)'/'
                    or (byte)'b'
                    or (byte)'f'
                    or (byte)'n'
                    or (byte)'r'
                    or (byte)'t'
            ? null
            : "syntax";
    }

    private JArray Array(int depth)
    {
        if (depth > MAX_DEPTH)
        {
            return Mark(new JArray([]) { Fault = "depth" });
        }

        _position++;
        var items = new List<JNode>();
        if (Accept((byte)']'))
        {
            return new JArray(items);
        }

        while (true)
        {
            items.Add(Value(depth));
            if (_faulted || Accept((byte)']'))
            {
                return new JArray(items);
            }

            if (Expect((byte)',') is { } fault)
            {
                return Mark(new JArray(items) { Fault = fault });
            }
        }
    }

    private JObject Object(int depth)
    {
        if (depth > MAX_DEPTH)
        {
            return Mark(new JObject([]) { Fault = "depth" });
        }

        _position++;
        var members = new List<KeyValuePair<JString, JNode>>();
        if (Accept((byte)'}'))
        {
            return new JObject(members);
        }

        while (true)
        {
            if (_position >= _data.Length)
            {
                return Mark(new JObject(members) { Fault = "under-read" });
            }

            if (_data[_position] != '"')
            {
                return Mark(new JObject(members) { Fault = "syntax" });
            }

            var name = String();
            if (_faulted)
            {
                members.Add(new(name, new JFault { Fault = name.Fault }));
                return new JObject(members);
            }

            if (Expect((byte)':') is { } missing)
            {
                members.Add(new(name, Stop(missing)));
                return new JObject(members);
            }

            members.Add(new(name, Value(depth)));
            if (_faulted || Accept((byte)'}'))
            {
                return new JObject(members);
            }

            if (Expect((byte)',') is { } fault)
            {
                return Mark(new JObject(members) { Fault = fault });
            }
        }
    }

    /// <summary>The fault of a missing separator, or null.</summary>
    private string? Expect(byte c)
    {
        if (_position >= _data.Length)
        {
            return "under-read";
        }

        return _data[_position++] == c ? null : "syntax";
    }
}

/// <summary>Canonical JSON string text (OT-WIRE-022) and its strict reader.</summary>
internal static class JsonStrings
{
    public static string Write(string text)
    {
        var builder = new StringBuilder("\"");
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                builder.Append(c).Append(text[++i]);
                continue;
            }

            if (char.IsSurrogate(c))
            {
                throw new Refusal("unpaired-surrogate");
            }

            switch (c)
            {
                case '"':
                    builder.Append("\\\"");
                    break;
                case '\\':
                    builder.Append("\\\\");
                    break;
                case '\b':
                    builder.Append("\\b");
                    break;
                case '\t':
                    builder.Append("\\t");
                    break;
                case '\n':
                    builder.Append("\\n");
                    break;
                case '\f':
                    builder.Append("\\f");
                    break;
                case '\r':
                    builder.Append("\\r");
                    break;
                case < ' ':
                    builder
                        .Append("\\u00")
                        .Append(((int)c).ToString("x2", CultureInfo.InvariantCulture));
                    break;
                default:
                    builder.Append(c);
                    break;
            }
        }

        return builder.Append('"').ToString();
    }

    /// <summary>
    /// Decodes a string token that must hold canonical escapes only. A non-canonical escape before the fault of the
    /// token is refused first; then the fault itself (text order, OT-WIRE-007).
    /// </summary>
    public static string Read(JString token)
    {
        var text = Decode(token);
        return token.Fault is null ? text : throw new Refusal(token.Fault);
    }

    private static string Decode(JString token)
    {
        var raw = token.Raw;
        if (!token.HasEscape)
        {
            return Utf8.Strict.GetString(raw);
        }

        var builder = new StringBuilder();
        var literal = new List<byte>();
        for (var i = 0; i < raw.Length; i++)
        {
            if (raw[i] != '\\')
            {
                literal.Add(raw[i]);
                continue;
            }

            builder.Append(Utf8.Strict.GetString([.. literal]));
            literal.Clear();
            var e = raw[i + 1];
            switch (e)
            {
                case (byte)'"':
                    builder.Append('"');
                    i += 1;
                    break;
                case (byte)'\\':
                    builder.Append('\\');
                    i += 1;
                    break;
                case (byte)'b':
                    builder.Append('\b');
                    i += 1;
                    break;
                case (byte)'t':
                    builder.Append('\t');
                    i += 1;
                    break;
                case (byte)'n':
                    builder.Append('\n');
                    i += 1;
                    break;
                case (byte)'f':
                    builder.Append('\f');
                    i += 1;
                    break;
                case (byte)'r':
                    builder.Append('\r');
                    i += 1;
                    break;
                case (byte)'u':
                    builder.Append(CanonicalUnicodeEscape(raw, i));
                    i += 5;
                    break;
                default:
                    // "\/" is valid JSON but not canonical
                    throw new Refusal("non-canonical-text");
            }
        }

        builder.Append(Utf8.Strict.GetString([.. literal]));
        return builder.ToString();
    }

    private static char CanonicalUnicodeEscape(byte[] raw, int slashIndex)
    {
        var hex = Encoding.ASCII.GetString(raw, slashIndex + 2, 4);
        var code = int.Parse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        var canonical =
            code < 0x20
            && code is not (0x08 or 0x09 or 0x0a or 0x0c or 0x0d)
            && hex == code.ToString("x4", CultureInfo.InvariantCulture);
        return canonical ? (char)code : throw new Refusal("non-canonical-text");
    }
}
