using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace VectorGen;

/// <summary>A parsed JSON token tree that keeps number tokens and string bytes exactly as written.</summary>
internal abstract record JNode;

internal sealed record JNull : JNode;

internal sealed record JBool(bool Value) : JNode;

/// <summary>A number token, as the exact text of the input.</summary>
internal sealed record JNumber(string Raw) : JNode;

/// <summary>A string token: the bytes between the quotes (validated UTF-8, valid escape syntax).</summary>
internal sealed record JString(byte[] Raw) : JNode
{
    public bool HasEscape => Array.IndexOf(Raw, (byte)'\\') >= 0;

    public bool Equals(JString? other) =>
        other is not null && Raw.AsSpan().SequenceEqual(other.Raw);

    public override int GetHashCode() => Raw.Length;
}

internal sealed record JArray(IReadOnlyList<JNode> Items) : JNode;

internal sealed record JObject(IReadOnlyList<KeyValuePair<JString, JNode>> Members) : JNode;

/// <summary>A strict RFC 8259 parser with the restrictions of OT-WIRE-020: no whitespace, no BOM.</summary>
internal sealed class JsonParser
{
    public const int MAX_DEPTH = 64;

    private readonly byte[] _data;
    private int _position;

    private JsonParser(byte[] data)
    {
        _data = data;
    }

    public static JNode Parse(byte[] data)
    {
        var parser = new JsonParser(data);
        var node = parser.Value(0);
        if (parser._position < data.Length)
        {
            // OT-WIRE-026: bytes after the value are not JSON text, never trailing-bytes
            throw new Refusal("syntax");
        }

        return node;
    }

    private JNode Value(int depth)
    {
        if (_position >= _data.Length)
        {
            throw new Refusal("under-read");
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
                Literal("true");
                return new JBool(true);
            case (byte)'f':
                Literal("false");
                return new JBool(false);
            case (byte)'n':
                Literal("null");
                return new JNull();
            default:
                return Number();
        }
    }

    private void Literal(string text)
    {
        foreach (var expected in text)
        {
            if (_position >= _data.Length)
            {
                throw new Refusal("under-read");
            }

            if (_data[_position++] != expected)
            {
                throw new Refusal("syntax");
            }
        }
    }

    private JNumber Number()
    {
        var start = _position;
        Accept((byte)'-');
        if (_position >= _data.Length)
        {
            // OT-WIRE-007: a number token is judged on its own bytes, so a cut one is syntax
            throw new Refusal("syntax");
        }

        if (_data[_position] == '0')
        {
            _position++;
            if (_position < _data.Length && _data[_position] is >= (byte)'0' and <= (byte)'9')
            {
                throw new Refusal("syntax");
            }
        }
        else if (_data[_position] is >= (byte)'1' and <= (byte)'9')
        {
            Digits();
        }
        else
        {
            throw new Refusal("syntax");
        }

        if (Accept((byte)'.'))
        {
            if (Digits() == 0)
            {
                throw new Refusal("syntax");
            }
        }

        if (Accept((byte)'e') || Accept((byte)'E'))
        {
            if (!Accept((byte)'+'))
            {
                Accept((byte)'-');
            }

            if (Digits() == 0)
            {
                throw new Refusal("syntax");
            }
        }

        return new JNumber(Encoding.ASCII.GetString(_data, start, _position - start));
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

    private JString String()
    {
        _position++; // opening quote
        var start = _position;
        while (true)
        {
            if (_position >= _data.Length)
            {
                throw new Refusal("under-read");
            }

            var c = _data[_position];
            if (c == '"')
            {
                break;
            }

            if (c < 0x20)
            {
                throw new Refusal("syntax");
            }

            if (c == '\\')
            {
                Escape();
            }
            else
            {
                _position++;
            }
        }

        var raw = _data[start.._position];
        _position++;
        try
        {
            _ = Utf8.Strict.GetString(StripEscapes(raw));
        }
        catch (DecoderFallbackException e)
        {
            throw new Refusal("invalid-utf8", e);
        }

        return new JString(raw);
    }

    private void Escape()
    {
        _position++; // backslash
        if (_position >= _data.Length)
        {
            throw new Refusal("under-read");
        }

        var e = _data[_position++];
        if (e == 'u')
        {
            for (var i = 0; i < 4; i++)
            {
                if (_position >= _data.Length)
                {
                    throw new Refusal("under-read");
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
                    throw new Refusal("syntax");
                }
            }
        }
        else if (
            e
            is not (
                (byte)'"'
                or (byte)'\\'
                or (byte)'/'
                or (byte)'b'
                or (byte)'f'
                or (byte)'n'
                or (byte)'r'
                or (byte)'t'
            )
        )
        {
            throw new Refusal("syntax");
        }
    }

    /// <summary>The raw bytes with escape sequences removed, for the UTF-8 check of the literal bytes.</summary>
    private static byte[] StripEscapes(byte[] raw)
    {
        var kept = new List<byte>(raw.Length);
        for (var i = 0; i < raw.Length; i++)
        {
            if (raw[i] == '\\')
            {
                i += raw[i + 1] == 'u' ? 5 : 1;
            }
            else
            {
                kept.Add(raw[i]);
            }
        }

        return [.. kept];
    }

    private JArray Array(int depth)
    {
        if (depth > MAX_DEPTH)
        {
            throw new Refusal("depth");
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
            if (Accept((byte)']'))
            {
                return new JArray(items);
            }

            Expect((byte)',');
        }
    }

    private JObject Object(int depth)
    {
        if (depth > MAX_DEPTH)
        {
            throw new Refusal("depth");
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
                throw new Refusal("under-read");
            }

            if (_data[_position] != '"')
            {
                throw new Refusal("syntax");
            }

            var name = String();
            Expect((byte)':');
            members.Add(new(name, Value(depth)));
            if (Accept((byte)'}'))
            {
                return new JObject(members);
            }

            Expect((byte)',');
        }
    }

    private void Expect(byte c)
    {
        if (_position >= _data.Length)
        {
            throw new Refusal("under-read");
        }

        if (_data[_position++] != c)
        {
            throw new Refusal("syntax");
        }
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

    /// <summary>Decodes a string token that must hold canonical escapes only.</summary>
    public static string Read(JString token)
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
