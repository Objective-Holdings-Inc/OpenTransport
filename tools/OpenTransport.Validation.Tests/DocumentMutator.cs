// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace OpenTransport.Validation.Tests;

/// <summary>
/// Makes a malformed or hostile variant of a seed document from a seeded random source: the same seed gives the
/// same document, so a failure is reproduced by its index. The variants are whole-document faults (empty,
/// truncated, trailing text, bytes that are not UTF-8) and one to three edits of a node of the parsed seed
/// (a swapped type, a repeated key, a very deep value, an unrepresentable number, an unpaired surrogate in a
/// value or a member name, a removed node), with an optional byte order mark.
/// </summary>
internal static class DocumentMutator
{
    private static readonly string[] Scalars =
    [
        "\"s\"",
        "0",
        "-1.5",
        "true",
        "false",
        "null",
        "[]",
        "{}",
        "[1,\"a\",null]",
        "{\"k\":1}",
        "\"\"",
        "[[[]]]",
        "{\"$ref\":5}",
    ];

    private static readonly string[] HugeNumbers =
    [
        "1e999999",
        "-1e999999",
        "1.5e-999999",
        "123456789012345678901234567890123456789",
        "-0",
        "1E+400",
        "0.000000000000000000000000000000000000000000001",
    ];

    private static readonly string[] RankKeys = ["position", "order", "tag"];

    private static readonly string[] RankNumbers =
    [
        "2147483647",
        "2147483648",
        "4294967296",
        "18446744073709551616",
        "170141183460469231731687303715884105727",
    ];

    private static readonly string[] LoneSurrogates =
    [
        "\"\\ud800\"",
        "\"a\\udfffb\"",
        "\"raw\ud800\"",
        "\"\udc00\"",
    ];

    /// <summary>The document as text and as UTF-8 bytes (the bytes differ from the text when the text is not UTF-8).</summary>
    public static (string Text, byte[] Bytes) Mutate(string seed, SeededSource random)
    {
        switch (random.Next(40))
        {
            case 0:
                return ("", []);
            case 1:
                return (" \t\r\n ", Encoding.UTF8.GetBytes(" \t\r\n "));
            case 2:
                var cut = seed[..random.Next(seed.Length)];
                return (cut, Encoding.UTF8.GetBytes(cut));
            case 3:
                var trailing = seed + " }x";
                return (trailing, Encoding.UTF8.GetBytes(trailing));
            case 4:
                var good = Encoding.UTF8.GetBytes(seed);
                var at = good.AsSpan().IndexOf((byte)'"') + 1;
                var bad = good[..at]
                    .Concat(new byte[] { 0xED, 0xA0, 0x80, 0xC3 })
                    .Concat(good[at..])
                    .ToArray();
                return (Encoding.UTF8.GetString(bad), bad);
            default:
                break;
        }

        var root = Node.From(JsonElement.Parse(seed));
        for (var edits = 1 + random.Next(3); edits > 0; edits--)
        {
            Edit(root, random);
        }

        var text = root.Write();
        if (random.Next(8) == 0)
        {
            text = "\uFEFF" + text;
        }

        return (text, Encoding.UTF8.GetBytes(text));
    }

    private static void Edit(Node root, SeededSource random)
    {
        var all = new List<(Node Parent, int Index)>();
        root.Collect(all);
        var (parent, index) = all[random.Next(all.Count)];
        var objects = new List<Node>();
        root.Objects(objects);
        var target = objects[random.Next(objects.Count)];
        switch (random.Next(13))
        {
            case 0:
            case 1:
                parent.Set(index, Node.Raw(Scalars[random.Next(Scalars.Length)]));
                break;
            case 2 when target.Props!.Count > 0:
                var repeated = target.Props[random.Next(target.Props.Count)];
                target.Props.Insert(random.Next(target.Props.Count + 1), repeated);
                break;
            case 3:
                parent.Set(
                    index,
                    Node.Raw(
                        random.Next(2) == 0
                            ? new string('[', 10_000) + new string(']', 10_000)
                            : string.Concat(Enumerable.Repeat("{\"a\":", 10_000))
                                + "1"
                                + new string('}', 10_000)
                    )
                );
                break;
            case 4:
                parent.Set(index, Node.Raw(HugeNumbers[random.Next(HugeNumbers.Length)]));
                break;
            case 5:
                parent.Set(index, Node.Raw(LoneSurrogates[random.Next(LoneSurrogates.Length)]));
                break;
            case 6:
                target.Props!.Insert(
                    random.Next(target.Props.Count + 1),
                    (random.Next(2) == 0 ? "\\ud800" : "x\\udc00", Node.Raw("1"))
                );
                break;
            case 7 when target.Props!.Count > 0:
                var j = random.Next(target.Props.Count);
                target.Props[j] = (target.Props[j].Key + "\\ud83d", target.Props[j].Value);
                break;
            case 10 or 11 when target.Props!.Any(p => RankKeys.Contains(p.Key)):
                // an integer wider than int32 where the catalog states a rank or a sort key
                var props = target.Props!;
                var ranked = props.FindIndex(p => RankKeys.Contains(p.Key));
                props[ranked] = (
                    props[ranked].Key,
                    Node.Raw(RankNumbers[random.Next(RankNumbers.Length)])
                );
                break;
            case 8 or 9 when parent.Items is not null:
                // a repeated entry of an array: a type, a parameter or a member declared twice
                parent.Items.Insert(index, parent.Items[index]);
                break;
            default:
                parent.Remove(index);
                break;
        }
    }

    private sealed class Node
    {
        public List<(string Key, Node Value)>? Props { get; private init; }

        public List<Node>? Items { get; private init; }

        private string? Token { get; init; }

        public static Node Raw(string token) => new() { Token = token };

        public static Node From(JsonElement element) =>
            element.ValueKind switch
            {
                JsonValueKind.Object => new Node
                {
                    Props =
                    [
                        .. element.EnumerateObject().Select(p => (Escape(p.Name), From(p.Value))),
                    ],
                },
                JsonValueKind.Array => new Node
                {
                    Items = [.. element.EnumerateArray().Select(From)],
                },
                _ => Raw(element.GetRawText()),
            };

        public void Collect(List<(Node Parent, int Index)> into)
        {
            for (var i = 0; i < (Props?.Count ?? Items?.Count ?? 0); i++)
            {
                into.Add((this, i));
                (Props is not null ? Props[i].Value : Items![i]).Collect(into);
            }
        }

        public void Objects(List<Node> into)
        {
            if (Props is not null)
            {
                into.Add(this);
            }

            foreach (var child in Props?.Select(p => p.Value) ?? Items ?? [])
            {
                child.Objects(into);
            }
        }

        public void Set(int index, Node value)
        {
            if (Props is not null)
            {
                Props[index] = (Props[index].Key, value);
            }
            else
            {
                Items![index] = value;
            }
        }

        public void Remove(int index)
        {
            if (Props is not null)
            {
                Props.RemoveAt(index);
            }
            else
            {
                Items!.RemoveAt(index);
            }
        }

        public string Write()
        {
            var text = new StringBuilder();
            WriteTo(text);
            return text.ToString();
        }

        private static string Escape(string name) => JsonSerializer.Serialize(name)[1..^1];

        private void WriteTo(StringBuilder text)
        {
            if (Token is not null)
            {
                text.Append(Token);
            }
            else if (Props is not null)
            {
                text.Append('{');
                for (var i = 0; i < Props.Count; i++)
                {
                    text.Append(i > 0 ? "," : "").Append('"').Append(Props[i].Key).Append("\":");
                    Props[i].Value.WriteTo(text);
                }

                text.Append('}');
            }
            else
            {
                text.Append('[');
                for (var i = 0; i < Items!.Count; i++)
                {
                    text.Append(i > 0 ? "," : "");
                    Items[i].WriteTo(text);
                }

                text.Append(']');
            }
        }
    }
}
