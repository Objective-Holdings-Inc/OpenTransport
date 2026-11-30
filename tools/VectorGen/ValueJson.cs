using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace VectorGen;

/// <summary>The vector-file form of a <see cref="V"/>.</summary>
internal static class ValueJson
{
    public static void Write(Utf8JsonWriter w, V value)
    {
        w.WriteStartObject();
        switch (value)
        {
            case VInt i:
                w.WriteString("int", Big.Str(i.Value));
                break;
            case VBits b:
                w.WriteString("bits", Hex.Encode(b.Bytes));
                break;
            case VDec d:
                w.WriteNumber("sign", d.Sign);
                w.WriteString("coefficient", Big.Str(d.Coefficient));
                w.WriteNumber("exponent", d.Exponent);
                break;
            case VText t when HasLoneSurrogate(t.Text):
                w.WriteString(
                    "utf16",
                    Hex.Encode([
                        .. t.Text.SelectMany(c => new[] { (byte)(c >> 8), (byte)(c & 0xff) }),
                    ])
                );
                break;
            case VText t:
                w.WriteString("text", t.Text);
                break;
            case VBytes b:
                w.WriteString("bytes", Hex.Encode(b.Bytes));
                break;
            case VBool b:
                w.WriteBoolean("bool", b.Value);
                break;
            case VNull:
                w.WriteBoolean("null", true);
                break;
            case VNanos n:
                w.WriteString("nanoseconds", Big.Str(n.Nanoseconds));
                break;
            case VItems list when NestedDepth(list) is var depth and > 8:
                w.WriteNumber("nested", depth);
                break;
            case VItems list:
                w.WriteStartArray("items");
                foreach (var item in list.Items)
                {
                    Write(w, item);
                }

                w.WriteEndArray();
                break;
            case VMembers members:
                w.WriteStartArray("members");
                foreach (var (name, v) in members.Members)
                {
                    w.WriteStartObject();
                    w.WriteString("name", name);
                    w.WritePropertyName("value");
                    Write(w, v);
                    w.WriteEndObject();
                }

                w.WriteEndArray();
                break;
            default:
                throw new NotSupportedException(value.GetType().Name);
        }

        w.WriteEndObject();
    }

    public static V Parse(JsonNode node)
    {
        var o = node.AsObject();
        if (o.ContainsKey("int"))
        {
            return new VInt(Big.Parse((string)o["int"]!));
        }

        if (o.ContainsKey("bits") && o.Count == 1)
        {
            return new VBits(Hex.Decode((string)o["bits"]!));
        }

        if (o.ContainsKey("sign"))
        {
            return new VDec(
                (int)o["sign"]!,
                Big.Parse((string)o["coefficient"]!),
                (int)o["exponent"]!
            );
        }

        if (o.ContainsKey("text"))
        {
            return new VText((string)o["text"]!);
        }

        if (o.ContainsKey("utf16"))
        {
            var units = Hex.Decode((string)o["utf16"]!);
            return new VText(
                new string([
                    .. Enumerable
                        .Range(0, units.Length / 2)
                        .Select(i => (char)((units[2 * i] << 8) | units[2 * i + 1])),
                ])
            );
        }

        if (o.ContainsKey("bytes"))
        {
            return new VBytes(Hex.Decode((string)o["bytes"]!));
        }

        if (o.ContainsKey("bool"))
        {
            return new VBool((bool)o["bool"]!);
        }

        if (o.ContainsKey("null"))
        {
            return new VNull();
        }

        if (o.ContainsKey("nanoseconds"))
        {
            return new VNanos(Big.Parse((string)o["nanoseconds"]!));
        }

        if (o.ContainsKey("nested"))
        {
            V chain = new VItems([]);
            for (var i = 1; i < (int)o["nested"]!; i++)
            {
                chain = new VItems([chain]);
            }

            return chain;
        }

        if (o.ContainsKey("items"))
        {
            return new VItems([.. o["items"]!.AsArray().Select(n => Parse(n!))]);
        }

        if (o.ContainsKey("members"))
        {
            return new VMembers([
                .. o["members"]!
                    .AsArray()
                    .Select(m => new KeyValuePair<string, V>(
                        (string)m!["name"]!,
                        Parse(m["value"]!)
                    )),
            ]);
        }

        throw new FormatException("unknown value form: " + node.ToJsonString());
    }

    /// <summary>A canonical string of a value, for equality.</summary>
    public static string Canonical(V value)
    {
        using var stream = new System.IO.MemoryStream();
        using (var w = new Utf8JsonWriter(stream))
        {
            Write(w, value);
        }

        return System.Text.Encoding.UTF8.GetString(stream.ToArray());
    }

    /// <summary>The depth of a list that holds one list that holds one list ... down to an empty list; 0 for any other value.</summary>
    private static int NestedDepth(VItems list)
    {
        var depth = 1;
        V current = list;
        while (current is VItems { Items.Count: 1 } one && one.Items[0] is VItems inner)
        {
            depth++;
            current = inner;
        }

        return current is VItems { Items.Count: 0 } ? depth : 0;
    }

    private static bool HasLoneSurrogate(string text)
    {
        for (var i = 0; i < text.Length; i++)
        {
            if (
                char.IsHighSurrogate(text[i])
                && i + 1 < text.Length
                && char.IsLowSurrogate(text[i + 1])
            )
            {
                i++;
            }
            else if (char.IsSurrogate(text[i]))
            {
                return true;
            }
        }

        return false;
    }
}
