using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace VectorGen;

internal sealed partial class Codec
{
    private const int MAX_DEPTH = 64;

    /// <summary>Reads a whole MessagePack body of the type; throws <see cref="Refusal"/> with the reason code.</summary>
    public V ReadMsgPack(TypeRef type, byte[] input)
    {
        var reader = new MpReader(input);
        var value = ReadMp(reader, type, 0);
        return reader.Remaining > 0 ? throw new Refusal("trailing-bytes") : value;
    }

    private V ReadMp(MpReader r, TypeRef type, int depth)
    {
        var marker = r.Peek();
        if (marker == 0xc1)
        {
            throw new Refusal("syntax");
        }

        if (type is NullableRef nullable)
        {
            if (marker == 0xc0)
            {
                r.ReadByte();
                return new VNull();
            }

            return ReadMp(r, nullable.Inner, depth);
        }

        var isJson = type is KindRef { Kind: "json" };
        if (marker == 0xc0 && !isJson)
        {
            throw new Refusal("null-not-allowed");
        }

        switch (type)
        {
            case KindRef kind:
                return ReadMpKind(r, kind.Kind, depth);
            case ListRef list:
                ExpectFamily(r, MpFamily.Array);
                CheckDepth(depth, MpFamily.Array, r);
                var count = r.ReadLength(MpFamily.Array);
                var items = new List<V>();
                for (var i = 0; i < count; i++)
                {
                    items.Add(ReadMp(r, list.Item, depth + 1));
                }

                return new VItems(items);
            case MapRef map:
                ExpectFamily(r, MpFamily.Map);
                CheckDepth(depth, MpFamily.Map, r);
                return new VMembers(ReadMpMap(r, k => ReadMp(r, map.Value, depth + 1)));
            case NamedRef named:
                return ReadMpNamed(r, named, depth);
            default:
                throw new NotSupportedException(type.Text);
        }
    }

    private V ReadMpNamed(MpReader r, NamedRef named, int depth)
    {
        switch (_catalog.Find(named.Name))
        {
            case EnumDef def:
                var underlying = ReadMpKind(r, def.Underlying, depth);
                return CheckEnumRead(def, ((VInt)underlying).Value);
            case ObjectDef def:
                ExpectFamily(r, MpFamily.Array);
                CheckDepth(depth, MpFamily.Array, r);
                var count = r.ReadLength(MpFamily.Array);
                var order = _catalog.MemberOrder(def, named.Arguments);
                CheckCount(count, order.Count);
                return new VMembers(ReadMpMembers(r, order, depth));
            case UnionDef def:
                ExpectFamily(r, MpFamily.Array);
                CheckDepth(depth, MpFamily.Array, r);
                var length = r.ReadLength(MpFamily.Array);
                if (length == 0 || MpReader.Classify(r.Peek()) != MpFamily.Int)
                {
                    throw new Refusal("union-tag");
                }

                var tag = r.ReadInt();
                var id = Catalog.CaseId(def, tag) ?? throw new Refusal("union-tag");
                var caseType = def.Cases.First(c => c.Id == id);
                var caseOrder = _catalog.MemberOrder((ObjectDef)_catalog.Find(caseType.Type), []);
                CheckCount(length - 1, caseOrder.Count);
                var members = new List<KeyValuePair<string, V>> { new("$type", new VText(id)) };
                members.AddRange(ReadMpMembers(r, caseOrder, depth));
                return new VMembers(members);
            default:
                throw new NotSupportedException(named.Name);
        }
    }

    private static void CheckCount(int count, int expected)
    {
        if (count < expected)
        {
            throw new Refusal("missing-member");
        }

        if (count > expected)
        {
            throw new Refusal("unknown-member");
        }
    }

    private List<KeyValuePair<string, V>> ReadMpMembers(
        MpReader r,
        IReadOnlyList<OrderedMember> order,
        int depth
    )
    {
        var result = new List<KeyValuePair<string, V>>();
        foreach (var member in order)
        {
            result.Add(new(member.Name, ReadMp(r, member.Type, depth + 1)));
        }

        return result;
    }

    private static void CheckDepth(int depth, MpFamily expected, MpReader r)
    {
        if (MpReader.Classify(r.Peek()) == expected && depth + 1 > MAX_DEPTH)
        {
            throw new Refusal("depth");
        }
    }

    /// <summary>Reads a map with str keys: unique, ascending by UTF-8 bytes.</summary>
    private static List<KeyValuePair<string, V>> ReadMpMap(MpReader r, Func<string, V> readValue)
    {
        ExpectFamily(r, MpFamily.Map);
        var count = r.ReadLength(MpFamily.Map);
        var entries = new List<KeyValuePair<string, V>>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        byte[]? previous = null;
        for (var i = 0; i < count; i++)
        {
            var key = ReadMpString(r);
            var bytes = Utf8.Strict.GetBytes(key);
            if (!seen.Add(key))
            {
                throw new Refusal("duplicate-key");
            }

            if (previous is not null && ByteComparer.Instance.Compare(previous, bytes) > 0)
            {
                throw new Refusal("unsorted-key");
            }

            previous = bytes;
            entries.Add(new(key, readValue(key)));
        }

        return entries;
    }

    private static void ExpectFamily(MpReader r, MpFamily family)
    {
        if (MpReader.Classify(r.Peek()) != family)
        {
            throw new Refusal("wrong-type");
        }
    }

    private static string ReadMpString(MpReader r)
    {
        ExpectFamily(r, MpFamily.Str);
        var length = r.ReadLength(MpFamily.Str);
        try
        {
            return Utf8.Strict.GetString(r.Read(length));
        }
        catch (System.Text.DecoderFallbackException e)
        {
            throw new Refusal("invalid-utf8", e);
        }
    }

    private static VInt CheckEnumRead(EnumDef def, BigInteger value)
    {
        if (def.Flags)
        {
            var mask = def.Members.Aggregate(BigInteger.Zero, (acc, m) => acc | m.Value);
            if ((value & ~mask) != 0)
            {
                throw new Refusal("flags-mask");
            }
        }
        else if (!def.Members.Any(m => m.Value == value))
        {
            throw new Refusal("undeclared-enum");
        }

        return new VInt(value);
    }

    /// <summary>Reads a fixext slot: the marker and code of the kind; returns the payload.</summary>
    private static byte[] ReadFixext(MpReader r, string kind)
    {
        var marker = r.Peek();
        switch (MpReader.Classify(marker))
        {
            case MpFamily.OtherExt:
                r.ReadByte();
                throw new Refusal("ext-mismatch");
            case MpFamily.Fixext:
                break;
            default:
                throw new Refusal("wrong-type");
        }

        r.ReadByte();
        var code = r.ReadByte();
        if (code != Kinds.ExtCode(kind))
        {
            throw new Refusal("ext-mismatch");
        }

        if (marker != Kinds.ExtMarker(kind))
        {
            throw new Refusal("length");
        }

        return r.Read(
            marker switch
            {
                0xd5 => 2,
                0xd6 => 4,
                0xd7 => 8,
                _ => 16,
            }
        );
    }

    private static V ReadMpKind(MpReader r, string kind, int depth)
    {
        switch (kind)
        {
            case "boolean":
                var marker = r.Peek();
                if (MpReader.Classify(marker) != MpFamily.Bool)
                {
                    throw new Refusal("wrong-type");
                }

                r.ReadByte();
                return new VBool(marker == 0xc3);
            case "string":
                return new VText(ReadMpString(r));
            case "bytes":
                ExpectFamily(r, MpFamily.Bin);
                return new VBytes(r.Read(r.ReadLength(MpFamily.Bin)));
            case "uuid":
                return new VText(Scalars.UuidText(ReadFixext(r, "uuid")));
            case "datetime" or "date" or "time":
                var text = ReadMpString(r);
                Scalars.ReadTimeText(kind, text);
                return new VText(text);
            case "json":
                return ReadMpJson(r, depth);
            default:
                if (Kinds.IsInteger(kind))
                {
                    return ReadMpInteger(r, kind);
                }

                if (Kinds.IsFloat(kind))
                {
                    return ReadMpFloat(r, kind);
                }

                return ReadMpDecimal(r, kind);
        }
    }

    private static VInt ReadMpInteger(MpReader r, string kind)
    {
        if (Kinds.IsWideInteger(kind))
        {
            var raw = Big.FromBytes(ReadFixext(r, kind));
            return new VInt(kind == "int128" && raw >= Big.Pow2(127) ? raw - Big.Pow2(128) : raw);
        }

        if (MpReader.Classify(r.Peek()) != MpFamily.Int)
        {
            throw new Refusal("wrong-type");
        }

        var value = r.ReadInt();
        return value < Kinds.Min(kind) || value > Kinds.Max(kind)
            ? throw new Refusal("range")
            : new VInt(value);
    }

    private static VBits ReadMpFloat(MpReader r, string kind)
    {
        var format = FloatFormat.ForKind(kind);
        byte[] bits;
        if (kind is "binary32" or "binary64")
        {
            var expected = kind == "binary32" ? MpFamily.Float32 : MpFamily.Float64;
            var family = MpReader.Classify(r.Peek());
            if (family != expected)
            {
                throw new Refusal("wrong-type");
            }

            r.ReadByte();
            bits = r.Read(format.Bytes);
        }
        else
        {
            bits = ReadFixext(r, kind);
        }

        return format.IsNonFinite(bits) ? throw new Refusal("non-finite") : new VBits(bits);
    }

    private static VDec ReadMpDecimal(MpReader r, string kind)
    {
        var format = DecimalFormat.ForKind(kind);
        var payload = ReadFixext(r, kind);
        if (format.Combination(payload) >= 30)
        {
            throw new Refusal("non-finite");
        }

        var (sign, coefficient, exponent) = format.Decode(payload);
        if (coefficient >= format.CoefficientLimit)
        {
            throw new Refusal("non-canonical");
        }

        return sign == 1 && coefficient.IsZero
            ? throw new Refusal("negative-zero")
            : new VDec(sign, coefficient, exponent);
    }

    private static V ReadMpJson(MpReader r, int depth)
    {
        var marker = r.Peek();
        switch (MpReader.Classify(marker))
        {
            case MpFamily.Nil:
                r.ReadByte();
                return new VNull();
            case MpFamily.Bool:
                r.ReadByte();
                return new VBool(marker == 0xc3);
            case MpFamily.Int:
                var value = r.ReadInt();
                return value < long.MinValue || value > long.MaxValue
                    ? throw new Refusal("range")
                    : new VInt(value);
            case MpFamily.Float64:
                r.ReadByte();
                var bits = r.Read(8);
                if (FloatFormat.Binary64.IsNonFinite(bits))
                {
                    throw new Refusal("non-finite");
                }

                CheckJsonFloat(bits);
                return new VBits(bits);
            case MpFamily.Str:
                return new VText(ReadMpString(r));
            case MpFamily.Array:
                CheckDepth(depth, MpFamily.Array, r);
                var count = r.ReadLength(MpFamily.Array);
                var items = new List<V>();
                for (var i = 0; i < count; i++)
                {
                    items.Add(ReadMpJson(r, depth + 1));
                }

                return new VItems(items);
            case MpFamily.Map:
                CheckDepth(depth, MpFamily.Map, r);
                return new VMembers(ReadMpMap(r, _ => ReadMpJson(r, depth + 1)));
            default:
                throw new Refusal("wrong-type");
        }
    }
}
