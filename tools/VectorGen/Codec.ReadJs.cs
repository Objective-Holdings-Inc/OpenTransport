// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text.RegularExpressions;

namespace VectorGen;

internal sealed partial class Codec
{
    private const int EXPONENT_GUARD = 100000;

    /// <summary>
    /// Reads a whole JSON body of the type; throws <see cref="Refusal"/> with the reason code. The tokens are read in
    /// text order, so the first faulty token decides (OT-WIRE-007, point P20): a token of another kind than the slot's
    /// is <c>wrong-type</c> at its first byte, a fault inside a token is reported where it is met, and bytes after the
    /// value come last.
    /// </summary>
    public V ReadJson(TypeRef type, byte[] input)
    {
        var (root, trailing) = JsonParser.Parse(input);
        var value = ReadJs(root, type);
        return trailing ? throw new Refusal("syntax") : value;
    }

    /// <summary>The fault the parser found inside this token, thrown once the reader has reached it.</summary>
    private static void Unfault(JNode node)
    {
        if (node.Fault is { } reason)
        {
            throw new Refusal(reason);
        }
    }

    private V ReadJs(JNode node, TypeRef type)
    {
        if (node is JFault)
        {
            Unfault(node);
        }

        if (type is NullableRef nullable)
        {
            if (node is not JNull)
            {
                return ReadJs(node, nullable.Inner);
            }

            Unfault(node);
            return new VNull();
        }

        if (node is JNull && type is not KindRef { Kind: "json" })
        {
            throw new Refusal("null-not-allowed");
        }

        switch (type)
        {
            case KindRef kind:
                return ReadJsKind(node, kind.Kind);
            case ListRef list:
                if (node is not JArray array)
                {
                    throw new Refusal("wrong-type");
                }

                var items = new VItems([.. array.Items.Select(item => ReadJs(item, list.Item))]);
                Unfault(array);
                return items;
            case MapRef map:
                return node is JObject obj
                    ? new VMembers(ReadJsMap(obj, map.HasUuidKeys, v => ReadJs(v, map.Value)))
                    : throw new Refusal("wrong-type");
            case NamedRef named:
                return ReadJsNamed(node, named);
            default:
                throw new NotSupportedException(type.Text);
        }
    }

    private V ReadJsNamed(JNode node, NamedRef named)
    {
        switch (_catalog.Find(named.Name))
        {
            case EnumDef def:
                var underlying = ReadJsKind(node, def.Underlying);
                return CheckEnumRead(def, ((VInt)underlying).Value);
            case ObjectDef def:
                return node is JObject obj
                    ? new VMembers(
                        ReadJsMembers(obj, _catalog.MemberOrder(def, named.Arguments), 0)
                    )
                    : throw new Refusal("wrong-type");
            case UnionDef def:
                if (node is not JObject union)
                {
                    throw new Refusal("wrong-type");
                }

                if (union.Members.Count == 0)
                {
                    Unfault(union);
                    throw new Refusal("union-tag");
                }

                var first = union.Members[0].Key;
                if (first.HasEscape)
                {
                    throw new Refusal("escaped-name");
                }

                Unfault(first);
                if (!first.Raw.AsSpan().SequenceEqual("$type"u8))
                {
                    throw new Refusal("union-tag");
                }

                if (union.Members[0].Value is not JString tag)
                {
                    // $type is a string slot (OT-WIRE-007): null is null-not-allowed, any other token wrong-type
                    var value = union.Members[0].Value;
                    Unfault(value);
                    throw new Refusal(value is JNull ? "null-not-allowed" : "wrong-type");
                }

                // a string that is no valid case id (OT-WIRE-527) names no declared case: union-tag
                var id = JsonStrings.Read(tag);
                var caseType =
                    def.Cases.FirstOrDefault(c => c.Id == id) ?? throw new Refusal("union-tag");
                var order = _catalog.MemberOrder((ObjectDef)_catalog.Find(caseType.Type), []);
                var members = new List<KeyValuePair<string, V>> { new("$type", new VText(id)) };
                members.AddRange(ReadJsMembers(union, order, 1));
                return new VMembers(members);
            default:
                throw new NotSupportedException(named.Name);
        }
    }

    /// <summary>The entry-by-entry procedure of OT-WIRE-521.</summary>
    private List<KeyValuePair<string, V>> ReadJsMembers(
        JObject obj,
        IReadOnlyList<OrderedMember> order,
        int firstEntry
    )
    {
        var result = new List<KeyValuePair<string, V>>();
        var expected = 0;
        for (var i = firstEntry; i < obj.Members.Count; i++)
        {
            var (token, value) = (obj.Members[i].Key, obj.Members[i].Value);
            if (token.HasEscape)
            {
                throw new Refusal("escaped-name");
            }

            Unfault(token);
            var name = Utf8.Strict.GetString(token.Raw);
            var index = order.ToList().FindIndex(m => m.Name == name);
            if (index < 0)
            {
                throw new Refusal("unknown-member");
            }

            if (index < expected)
            {
                throw new Refusal("duplicate-key");
            }

            if (index > expected)
            {
                throw new Refusal("member-order");
            }

            result.Add(new(name, ReadJs(value, order[index].Type)));
            expected++;
        }

        Unfault(obj); // an object that is cut has not ended: it is not missing a member yet
        return expected < order.Count ? throw new Refusal("missing-member") : result;
    }

    /// <summary>
    /// A key is judged by itself first (a uuid key holds the canonical text and no escape, OT-WIRE-405 and 028), then
    /// against the key before it only (OT-WIRE-512), as on MessagePack. A uuid key is compared by its 16 bytes.
    /// </summary>
    private static List<KeyValuePair<string, V>> ReadJsMap(
        JObject obj,
        bool uuidKeys,
        Func<JNode, V> readValue
    )
    {
        var entries = new List<KeyValuePair<string, V>>();
        byte[]? previous = null;
        foreach (var (token, value) in obj.Members)
        {
            var key = JsonStrings.Read(token);
            var bytes = uuidKeys ? Scalars.UuidRead(key) : Utf8.Strict.GetBytes(key);
            var order = previous is null ? -1 : ByteComparer.Instance.Compare(previous, bytes);
            if (order == 0)
            {
                throw new Refusal("duplicate-key");
            }

            if (order > 0)
            {
                throw new Refusal("unsorted-key");
            }

            previous = bytes;
            entries.Add(new(key, readValue(value)));
        }

        Unfault(obj);
        return entries;
    }

    private static V ReadJsKind(JNode node, string kind)
    {
        switch (kind)
        {
            case "boolean":
                if (node is not JBool b)
                {
                    throw new Refusal("wrong-type");
                }

                Unfault(b);
                return new VBool(b.Value);
            case "string":
                return node is JString s
                    ? new VText(JsonStrings.Read(s))
                    : throw new Refusal("wrong-type");
            case "bytes":
                return node is JString base64
                    ? new VBytes(Scalars.Base64Read(JsonStrings.Read(base64)))
                    : throw new Refusal("wrong-type");
            case "uuid":
                if (node is not JString uuid)
                {
                    throw new Refusal("wrong-type");
                }

                var text = JsonStrings.Read(uuid);
                Scalars.UuidRead(text);
                return new VText(text);
            case "uri":
                if (node is not JString uri)
                {
                    throw new Refusal("wrong-type");
                }

                // faults inside the string first, then an escape (OT-WIRE-028), then the bound and the grammar
                var uriText = JsonStrings.Read(uri);
                if (uri.HasEscape)
                {
                    throw new Refusal("non-canonical-text");
                }

                UriText.Check(uriText);
                return new VText(uriText);
            case "datetime" or "date" or "time":
                if (node is not JString time)
                {
                    throw new Refusal("wrong-type");
                }

                var timeText = JsonStrings.Read(time);
                Scalars.ReadTimeText(kind, timeText);
                return new VText(timeText);
            case "json":
                return ReadJsJson(node);
            default:
                if (node is not JNumber number)
                {
                    throw new Refusal("wrong-type");
                }

                Unfault(number);
                if (Kinds.IsInteger(kind))
                {
                    return ReadJsInteger(number.Raw, kind);
                }

                return Kinds.IsFloat(kind)
                    ? ReadJsFloat(number.Raw, FloatFormat.ForKind(kind))
                    : ReadJsDecimal(number.Raw, DecimalFormat.ForKind(kind));
        }
    }

    private static VInt ReadJsInteger(string token, string kind)
    {
        if (token.Length > Kinds.MaxText(kind))
        {
            throw new Refusal("too-long");
        }

        if (!IntText().IsMatch(token))
        {
            throw new Refusal("non-canonical-text");
        }

        var value = Big.Parse(token);
        return value < Kinds.Min(kind) || value > Kinds.Max(kind)
            ? throw new Refusal("range")
            : new VInt(value);
    }

    /// <summary>The bits a number token rounds to, without any canonical-text check (generator helper).</summary>
    public static byte[]? RoundedBits(string kind, string token)
    {
        var (negative, num, den) = ExactValue(token);
        return FloatFormat.ForKind(kind).FromRational(negative, num, den);
    }

    private static VBits ReadJsFloat(string token, FloatFormat format)
    {
        if (token.Length > format.LongestText)
        {
            throw new Refusal("too-long");
        }

        if (!FloatText().IsMatch(token))
        {
            throw new Refusal("non-canonical-text");
        }

        var (negative, num, den) = ExactValue(token);
        var bits = format.FromRational(negative, num, den) ?? throw new Refusal("range");
        return format.Text(bits) == token
            ? new VBits(bits)
            : throw new Refusal("non-canonical-text");
    }

    /// <summary>The exact value of a JSON number token as a non-negative rational and a sign.</summary>
    private static (bool Negative, BigInteger Num, BigInteger Den) ExactValue(string token)
    {
        var (negative, digits, exponent) = SplitNumber(token);
        var mantissa = BigInteger.Parse(digits, CultureInfo.InvariantCulture);
        if (mantissa.IsZero)
        {
            return (negative, 0, 1);
        }

        if (exponent > EXPONENT_GUARD)
        {
            return (negative, Big.Pow10(EXPONENT_GUARD), 1);
        }

        if (exponent < -EXPONENT_GUARD)
        {
            return (negative, 1, Big.Pow10(EXPONENT_GUARD));
        }

        return exponent >= 0
            ? (negative, mantissa * Big.Pow10(exponent), 1)
            : (negative, mantissa, Big.Pow10(-exponent));
    }

    /// <summary>Sign, the integer and fraction digits joined (leading zeros kept), and the exponent after the fraction shift.</summary>
    private static (bool Negative, string Digits, int Exponent) SplitNumber(string token)
    {
        var negative = token.StartsWith('-');
        var body = negative ? token[1..] : token;
        var e = body.IndexOfAny(['e', 'E']);
        var exponent =
            e < 0
                ? 0
                : int.Parse(
                    body[(e + 1)..],
                    NumberStyles.AllowLeadingSign,
                    CultureInfo.InvariantCulture
                );
        var mantissa = e < 0 ? body : body[..e];
        var dot = mantissa.IndexOf('.', StringComparison.Ordinal);
        var fraction = dot < 0 ? 0 : mantissa.Length - dot - 1;
        var digits = dot < 0 ? mantissa : mantissa.Remove(dot, 1);
        return (negative, digits, exponent - fraction);
    }

    private static VDec ReadJsDecimal(string token, DecimalFormat format)
    {
        if (token.Length > format.LongestText)
        {
            throw new Refusal("too-long");
        }

        if (!DecimalText().IsMatch(token))
        {
            throw new Refusal("non-canonical-text");
        }

        var (negative, digits, exponent) = SplitNumber(token);
        var coefficient = BigInteger.Parse(digits, CultureInfo.InvariantCulture);
        if (
            (coefficient.IsZero ? 0 : Big.Digits(coefficient)) > format.Digits
            || exponent < format.MinExponent
            || exponent > format.MaxExponent
        )
        {
            throw new Refusal("range");
        }

        var sign = negative ? 1 : 0;
        if (negative && coefficient.IsZero)
        {
            throw new Refusal("negative-zero");
        }

        return DecimalFormat.Text(sign, coefficient, exponent) == token
            ? new VDec(sign, coefficient, exponent)
            : throw new Refusal("non-canonical-text");
    }

    private static V ReadJsJson(JNode node)
    {
        if (node is not (JArray or JObject or JString))
        {
            Unfault(node); // a container or a string reads what precedes its fault first
        }

        switch (node)
        {
            case JNull:
                return new VNull();
            case JBool b:
                return new VBool(b.Value);
            case JString s:
                return new VText(JsonStrings.Read(s));
            case JArray array:
                var items = new VItems([.. array.Items.Select(ReadJsJson)]);
                Unfault(array);
                return items;
            case JObject obj:
                return new VMembers(ReadJsMap(obj, false, ReadJsJson));
            case JNumber number:
                if (number.Raw.AsSpan().IndexOfAny(".eE") < 0)
                {
                    return ReadJsInteger(number.Raw, "int64");
                }

                var value = ReadJsFloat(number.Raw, FloatFormat.Binary64);
                CheckJsonFloat(((VBits)value).Bytes);
                return value;
            default:
                throw new NotSupportedException(node.GetType().Name);
        }
    }

    [GeneratedRegex(@"^(0|-?[1-9][0-9]*)\z")]
    private static partial Regex IntText();

    [GeneratedRegex(
        @"^-?(0|[1-9][0-9]{0,20}|[1-9][0-9]*\.[0-9]*[1-9]|0\.0{0,5}[0-9]*[1-9]|[1-9](\.[0-9]*[1-9])?e[+-](0|[1-9][0-9]*))\z"
    )]
    private static partial Regex FloatText();

    [GeneratedRegex(@"^-?([0-9]+(\.[0-9]+)?|[0-9](\.[0-9]+)?E[+-](0|[1-9][0-9]*))\z")]
    private static partial Regex DecimalText();
}
