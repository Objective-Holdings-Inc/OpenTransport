// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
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
            case VItems or VMembers when FindChain(value) is { } chain:
                w.WriteNumber("nested", chain.Depth);
                if (chain.Shape != "list")
                {
                    w.WriteString("shape", chain.Shape);
                }

                if (chain.Leaf is not null)
                {
                    w.WritePropertyName("leaf");
                    Write(w, chain.Leaf);
                }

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
            return BuildChain(
                (int)o["nested"]!,
                o["shape"] is { } shape ? (string)shape! : "list",
                o["leaf"] is { } leaf ? Parse(leaf) : null
            );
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

    /// <summary>The shape names of a nested chain: every level a list, every level a map, or the two alternating from the named one.</summary>
    private static readonly string[] Shapes = ["list", "map", "list-map", "map-list"];

    /// <summary>One container per level, each holding the next, down to an empty innermost container or one that holds only the leaf.</summary>
    internal sealed record Chain(int Depth, string Shape, V? Leaf);

    /// <summary>The chain a value is when it nests more than 8 levels the way a depth vector does (see <see cref="BuildChain"/>); null for any other value.</summary>
    private static Chain? FindChain(V value)
    {
        var levels = new List<bool>();
        var current = value;
        V? leaf = null;
        while (IsLevel(current))
        {
            V? child;
            if (current is VItems items)
            {
                levels.Add(true);
                child = items.Items.Count == 1 ? items.Items[0] : null;
            }
            else
            {
                var members = ((VMembers)current).Members;
                levels.Add(false);
                child = members.Count == 1 ? members[0].Value : null;
            }

            if (child is null)
            {
                break;
            }

            if (!IsLevel(child))
            {
                leaf = child; // a scalar, or a container that is more than one level of the chain (an object, a longer list)
                break;
            }

            current = child;
        }

        if (levels.Count <= 8)
        {
            return null;
        }

        var shape = Shapes.FirstOrDefault(s =>
            Enumerable.Range(0, levels.Count).All(i => IsList(s, i + 1) == levels[i])
        );
        return shape is null ? null : new Chain(levels.Count, shape, leaf);
    }

    /// <summary>A container that is one level of a chain: a list of at most one item, or a map with no member or one member named <c>a</c>.</summary>
    private static bool IsLevel(V value) =>
        value is VItems { Items.Count: <= 1 }
        || value is VMembers { Members.Count: 0 }
        || value is VMembers { Members.Count: 1 } one && one.Members[0].Key == "a";

    /// <summary>True when level <paramref name="level"/> (1 is the outermost) of the shape is a list.</summary>
    internal static bool IsList(string shape, int level) =>
        shape switch
        {
            "list" => true,
            "map" => false,
            "list-map" => level % 2 == 1,
            "map-list" => level % 2 == 0,
            _ => throw new FormatException("unknown shape: " + shape),
        };

    /// <summary>
    /// The value of a nested form: <paramref name="depth"/> containers, each holding the next (a map holds one
    /// member named <c>a</c>), the innermost empty or holding only <paramref name="leaf"/>.
    /// </summary>
    internal static V BuildChain(int depth, string shape, V? leaf)
    {
        V? inner = null;
        for (var level = depth; level >= 1; level--)
        {
            var isList = IsList(shape, level);
            var child = inner ?? leaf;
            inner = isList
                ? new VItems(child is null ? [] : [child])
                : new VMembers(child is null ? [] : [new KeyValuePair<string, V>("a", child)]);
        }

        return inner ?? throw new FormatException("a nested value needs a depth of at least 1");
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
