// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text;

namespace VectorGen;

/// <summary>The reference codec: writers and strict readers for both wires, written from the spec.</summary>
internal sealed partial class Codec
{
    private readonly Catalog _catalog;

    public Codec(Catalog catalog)
    {
        _catalog = catalog;
    }

    public byte[] WriteMsgPack(TypeRef type, V value)
    {
        var writer = new MpWriter();
        WriteMp(writer, type, value, 0);
        return writer.ToArray();
    }

    public string WriteJson(TypeRef type, V value)
    {
        var builder = new StringBuilder();
        WriteJs(builder, type, value, 0);
        return builder.ToString();
    }

    private void WriteMp(MpWriter w, TypeRef type, V value, int depth)
    {
        CheckNull(type, value);
        switch (type)
        {
            case KindRef kind:
                WriteMpKind(w, kind.Kind, value, depth);
                break;
            case NullableRef nullable:
                if (value is VNull)
                {
                    w.Nil();
                }
                else
                {
                    WriteMp(w, nullable.Inner, value, depth);
                }

                break;
            case ListRef list:
                CheckDepth(depth);
                var items = ((VItems)value).Items;
                w.ArrayHeader(items.Count);
                foreach (var item in items)
                {
                    WriteMp(w, list.Item, item, depth + 1);
                }

                break;
            case MapRef map:
                CheckDepth(depth);
                var entries = SortedMembers(((VMembers)value).Members, map.HasUuidKeys);
                w.MapHeader(entries.Count);
                foreach (var (key, v) in entries)
                {
                    if (map.HasUuidKeys)
                    {
                        w.Fixext(0x11, Scalars.UuidRead(key));
                    }
                    else
                    {
                        w.Str(key);
                    }

                    WriteMp(w, map.Value, v, depth + 1);
                }

                break;
            case NamedRef named:
                WriteMpNamed(w, named, value, depth);
                break;
            default:
                throw new NotSupportedException(type.Text);
        }
    }

    private static void CheckNull(TypeRef type, V value)
    {
        if (value is VNull && type is not NullableRef and not KindRef { Kind: "json" })
        {
            throw new Refusal("null-not-allowed");
        }
    }

    private void WriteMpNamed(MpWriter w, NamedRef named, V value, int depth)
    {
        switch (_catalog.Find(named.Name))
        {
            case EnumDef def:
                WriteMpKind(
                    w,
                    def.Underlying,
                    new VInt(CheckEnum(def, ((VInt)value).Value)),
                    depth
                );
                break;
            case ObjectDef def:
                CheckDepth(depth);
                var order = _catalog.MemberOrder(def, named.Arguments);
                w.ArrayHeader(order.Count);
                WriteMpMembers(w, order, ((VMembers)value).Members, 0, depth + 1);
                break;
            case UnionDef def:
                CheckDepth(depth);
                var members = ((VMembers)value).Members;
                var id = ((VText)members[0].Value).Text;
                var caseType =
                    def.Cases.FirstOrDefault(c => c.Id == id) ?? throw new Refusal("union-tag");
                var caseOrder = _catalog.MemberOrder((ObjectDef)_catalog.Find(caseType.Type), []);
                w.ArrayHeader(1 + caseOrder.Count);
                w.Int(Catalog.CaseTag(def, id));
                WriteMpMembers(w, caseOrder, members, 1, depth + 1);
                break;
            default:
                throw new NotSupportedException(named.Name);
        }
    }

    private void WriteMpMembers(
        MpWriter w,
        IReadOnlyList<OrderedMember> order,
        IReadOnlyList<KeyValuePair<string, V>> members,
        int skip,
        int depth
    )
    {
        foreach (var member in order)
        {
            var entry = members.Skip(skip).FirstOrDefault(m => m.Key == member.Name);
            if (entry.Key is null)
            {
                throw new Refusal("missing-member");
            }

            WriteMp(w, member.Type, entry.Value, depth);
        }
    }

    private static void WriteMpKind(MpWriter w, string kind, V value, int depth)
    {
        switch (kind)
        {
            case "boolean":
                w.Bool(((VBool)value).Value);
                break;
            case "string":
                w.Str(((VText)value).Text);
                break;
            case "bytes":
                w.Bin(((VBytes)value).Bytes);
                break;
            case "uuid":
                w.Fixext(0x11, Scalars.UuidRead(((VText)value).Text));
                break;
            case "uri":
                UriText.Check(((VText)value).Text);
                w.Str(((VText)value).Text);
                break;
            case "datetime" or "date" or "time":
                w.Str(Scalars.WriterText(kind, ((VText)value).Text));
                break;
            case "duration":
                w.Int(DurationMicroseconds(value));
                break;
            case "json":
                WriteMpJson(w, value, depth);
                break;
            default:
                if (Kinds.IsInteger(kind))
                {
                    var n = CheckInteger(kind, ((VInt)value).Value);
                    if (Kinds.IsWideInteger(kind))
                    {
                        w.Fixext(
                            Kinds.ExtCode(kind),
                            Big.ToBytes(n < 0 ? n + Big.Pow2(128) : n, 16)
                        );
                    }
                    else
                    {
                        w.Int(n);
                    }
                }
                else if (Kinds.IsFloat(kind))
                {
                    var bits = CheckFloat(kind, ((VBits)value).Bytes);
                    switch (kind)
                    {
                        case "binary32" or "binary64":
                            w.FloatWithPayload(bits);
                            break;
                        default:
                            w.Fixext(Kinds.ExtCode(kind), bits);
                            break;
                    }
                }
                else if (Kinds.IsDecimal(kind))
                {
                    w.Fixext(Kinds.ExtCode(kind), DecimalPayload(kind, value));
                }
                else
                {
                    throw new NotSupportedException(kind);
                }

                break;
        }
    }

    private static void WriteMpJson(MpWriter w, V value, int depth)
    {
        switch (value)
        {
            case VNull:
                w.Nil();
                break;
            case VBool b:
                w.Bool(b.Value);
                break;
            case VInt i:
                w.Int(CheckInteger("int64", i.Value));
                break;
            case VBits f:
                w.FloatWithPayload(CheckJsonFloat(f.Bytes));
                break;
            case VText t:
                w.Str(t.Text);
                break;
            case VItems list:
                CheckDepth(depth);
                w.ArrayHeader(list.Items.Count);
                foreach (var item in list.Items)
                {
                    WriteMpJson(w, item, depth + 1);
                }

                break;
            case VMembers members:
                CheckDepth(depth);
                var entries = SortedMembers(members.Members);
                w.MapHeader(entries.Count);
                foreach (var (key, v) in entries)
                {
                    w.Str(key);
                    WriteMpJson(w, v, depth + 1);
                }

                break;
            default:
                throw new NotSupportedException(value.GetType().Name);
        }
    }

    private void WriteJs(StringBuilder b, TypeRef type, V value, int depth)
    {
        CheckNull(type, value);
        switch (type)
        {
            case KindRef kind:
                WriteJsKind(b, kind.Kind, value, depth);
                break;
            case NullableRef nullable:
                if (value is VNull)
                {
                    b.Append("null");
                }
                else
                {
                    WriteJs(b, nullable.Inner, value, depth);
                }

                break;
            case ListRef list:
                CheckDepth(depth);
                b.Append('[');
                var items = ((VItems)value).Items;
                for (var i = 0; i < items.Count; i++)
                {
                    b.Append(i > 0 ? "," : string.Empty);
                    WriteJs(b, list.Item, items[i], depth + 1);
                }

                b.Append(']');
                break;
            case MapRef map:
                CheckDepth(depth);
                b.Append('{');
                var entries = SortedMembers(((VMembers)value).Members, map.HasUuidKeys);
                for (var i = 0; i < entries.Count; i++)
                {
                    b.Append(i > 0 ? "," : string.Empty)
                        .Append(JsonStrings.Write(entries[i].Key))
                        .Append(':');
                    WriteJs(b, map.Value, entries[i].Value, depth + 1);
                }

                b.Append('}');
                break;
            case NamedRef named:
                WriteJsNamed(b, named, value, depth);
                break;
            default:
                throw new NotSupportedException(type.Text);
        }
    }

    private void WriteJsNamed(StringBuilder b, NamedRef named, V value, int depth)
    {
        switch (_catalog.Find(named.Name))
        {
            case EnumDef def:
                WriteJsKind(
                    b,
                    def.Underlying,
                    new VInt(CheckEnum(def, ((VInt)value).Value)),
                    depth
                );
                break;
            case ObjectDef def:
                CheckDepth(depth);
                WriteJsMembers(
                    b,
                    _catalog.MemberOrder(def, named.Arguments),
                    ((VMembers)value).Members,
                    0,
                    depth + 1
                );
                break;
            case UnionDef def:
                CheckDepth(depth);
                var members = ((VMembers)value).Members;
                var id = ((VText)members[0].Value).Text;
                var caseType =
                    def.Cases.FirstOrDefault(c => c.Id == id) ?? throw new Refusal("union-tag");
                var order = _catalog.MemberOrder((ObjectDef)_catalog.Find(caseType.Type), []);
                b.Append("{\"$type\":").Append(JsonStrings.Write(id));
                WriteJsMembers(b, order, members, 1, depth + 1, true);
                break;
            default:
                throw new NotSupportedException(named.Name);
        }
    }

    private void WriteJsMembers(
        StringBuilder b,
        IReadOnlyList<OrderedMember> order,
        IReadOnlyList<KeyValuePair<string, V>> members,
        int skip,
        int depth,
        bool continuation = false
    )
    {
        if (!continuation)
        {
            b.Append('{');
        }

        var first = !continuation;
        foreach (var member in order)
        {
            var entry = members.Skip(skip).FirstOrDefault(m => m.Key == member.Name);
            if (entry.Key is null)
            {
                throw new Refusal("missing-member");
            }

            b.Append(first ? string.Empty : ",").Append(JsonStrings.Write(member.Name)).Append(':');
            first = false;
            WriteJs(b, member.Type, entry.Value, depth);
        }

        b.Append('}');
    }

    private static void WriteJsKind(StringBuilder b, string kind, V value, int depth)
    {
        switch (kind)
        {
            case "boolean":
                b.Append(((VBool)value).Value ? "true" : "false");
                break;
            case "string":
                b.Append(JsonStrings.Write(((VText)value).Text));
                break;
            case "bytes":
                b.Append('"').Append(Scalars.Base64Write(((VBytes)value).Bytes)).Append('"');
                break;
            case "uuid":
                Scalars.UuidRead(((VText)value).Text);
                b.Append('"').Append(((VText)value).Text).Append('"');
                break;
            case "uri":
                UriText.Check(((VText)value).Text);
                b.Append('"').Append(((VText)value).Text).Append('"');
                break;
            case "datetime" or "date" or "time":
                b.Append('"').Append(Scalars.WriterText(kind, ((VText)value).Text)).Append('"');
                break;
            case "duration":
                b.Append(Big.Str(DurationMicroseconds(value)));
                break;
            case "json":
                WriteJsJson(b, value, depth);
                break;
            default:
                if (Kinds.IsInteger(kind))
                {
                    b.Append(Big.Str(CheckInteger(kind, ((VInt)value).Value)));
                }
                else if (Kinds.IsFloat(kind))
                {
                    b.Append(
                        FloatFormat.ForKind(kind).Text(CheckFloat(kind, ((VBits)value).Bytes))
                    );
                }
                else if (Kinds.IsDecimal(kind))
                {
                    var payload = DecimalPayload(kind, value);
                    var (sign, coefficient, exponent) = DecimalFormat.ForKind(kind).Decode(payload);
                    b.Append(DecimalFormat.Text(sign, coefficient, exponent));
                }
                else
                {
                    throw new NotSupportedException(kind);
                }

                break;
        }
    }

    private static void WriteJsJson(StringBuilder b, V value, int depth)
    {
        switch (value)
        {
            case VNull:
                b.Append("null");
                break;
            case VBool v:
                b.Append(v.Value ? "true" : "false");
                break;
            case VInt i:
                b.Append(Big.Str(CheckInteger("int64", i.Value)));
                break;
            case VBits f:
                b.Append(FloatFormat.Binary64.Text(CheckJsonFloat(f.Bytes)));
                break;
            case VText t:
                b.Append(JsonStrings.Write(t.Text));
                break;
            case VItems list:
                CheckDepth(depth);
                b.Append('[');
                for (var i = 0; i < list.Items.Count; i++)
                {
                    b.Append(i > 0 ? "," : string.Empty);
                    WriteJsJson(b, list.Items[i], depth + 1);
                }

                b.Append(']');
                break;
            case VMembers members:
                CheckDepth(depth);
                b.Append('{');
                var entries = SortedMembers(members.Members);
                for (var i = 0; i < entries.Count; i++)
                {
                    b.Append(i > 0 ? "," : string.Empty)
                        .Append(JsonStrings.Write(entries[i].Key))
                        .Append(':');
                    WriteJsJson(b, entries[i].Value, depth + 1);
                }

                b.Append('}');
                break;
            default:
                throw new NotSupportedException(value.GetType().Name);
        }
    }

    /// <summary>
    /// Entries in ascending order of the UTF-8 bytes of their keys, or of the 16 bytes of a uuid key (the canonical
    /// text, which a writer refuses to write otherwise, OT-WIRE-405); a repeated key is refused.
    /// </summary>
    private static List<KeyValuePair<string, V>> SortedMembers(
        IReadOnlyList<KeyValuePair<string, V>> members,
        bool uuidKeys = false
    )
    {
        var sorted = members
            .OrderBy(
                m => uuidKeys ? Scalars.UuidRead(m.Key) : Utf8.Strict.GetBytes(m.Key),
                ByteComparer.Instance
            )
            .ToList();
        for (var i = 1; i < sorted.Count; i++)
        {
            if (sorted[i].Key == sorted[i - 1].Key)
            {
                throw new Refusal("duplicate-key");
            }
        }

        return sorted;
    }

    private static BigInteger CheckInteger(string kind, BigInteger n) =>
        n < Kinds.Min(kind) || n > Kinds.Max(kind) ? throw new Refusal("range") : n;

    private static BigInteger DurationMicroseconds(V value)
    {
        switch (value)
        {
            case VInt i:
                return CheckInteger("duration", i.Value);
            case VNanos nanos:
                if (!(nanos.Nanoseconds % 1000).IsZero)
                {
                    throw new Refusal("sub-microsecond");
                }

                return CheckInteger("duration", nanos.Nanoseconds / 1000);
            default:
                throw new NotSupportedException(value.GetType().Name);
        }
    }

    private static BigInteger CheckEnum(EnumDef def, BigInteger value)
    {
        if (def.Flags)
        {
            var mask = def.Members.Aggregate(BigInteger.Zero, (acc, m) => acc | m.Value);
            if (value < 0 || (value & ~mask) != 0)
            {
                throw new Refusal("flags-mask");
            }
        }
        else if (!def.Members.Any(m => m.Value == value))
        {
            throw new Refusal("undeclared-enum");
        }

        return value;
    }

    private static byte[] CheckFloat(string kind, byte[] bits)
    {
        var format = FloatFormat.ForKind(kind);
        if (bits.Length != format.Bytes)
        {
            throw new ArgumentException("wrong width for " + kind, nameof(bits));
        }

        return format.IsNonFinite(bits) ? throw new Refusal("non-finite") : bits;
    }

    /// <summary>
    /// A binary64 inside a json tree, on read and on write (OT-WIRE-541, 542): finite (<c>non-finite</c>), not an integer
    /// within int64 (<c>integral-double</c>), and not an integer outside int64 either (<c>range</c>), so that every value a
    /// reader accepts is a value a writer writes back.
    /// </summary>
    private static byte[] CheckJsonFloat(byte[] bits)
    {
        CheckFloat("binary64", bits);
        var (m, e) = FloatFormat.Binary64.Magnitude(bits);
        var negative = FloatFormat.IsNegative(bits);
        if (m.IsZero)
        {
            throw new Refusal("integral-double"); // zero, either sign, is the integer 0
        }

        var integral = e >= 0 || (m & (Big.Pow2(-e) - 1)).IsZero;
        if (integral)
        {
            var magnitude = e >= 0 ? m << e : m >> -e;
            var inRange = negative ? magnitude <= Big.Pow2(63) : magnitude < Big.Pow2(63);
            throw new Refusal(inRange ? "integral-double" : "range");
        }

        return bits;
    }

    private static byte[] DecimalPayload(string kind, V value)
    {
        var format = DecimalFormat.ForKind(kind);
        if (value is VBits bits)
        {
            // a value that is not a datum (NaN, infinity): the writer refuses it
            _ = bits;
            throw new Refusal("non-finite");
        }

        var datum = (VDec)value;
        if (
            datum.Coefficient >= format.CoefficientLimit
            || datum.Exponent < format.MinExponent
            || datum.Exponent > format.MaxExponent
        )
        {
            throw new Refusal("range");
        }

        var sign = datum.Sign == 1 && datum.Coefficient.IsZero ? 0 : datum.Sign; // OT-WIRE-305
        return format.Encode(sign, datum.Coefficient, datum.Exponent);
    }
}
