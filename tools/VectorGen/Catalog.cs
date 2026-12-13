// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text;

namespace VectorGen;

/// <summary>A type expression: a kind, a container, or a named catalog type with arguments.</summary>
internal abstract record TypeRef
{
    public static readonly HashSet<string> LeafKinds = new(StringComparer.Ordinal)
    {
        "int8",
        "int16",
        "int32",
        "int64",
        "int128",
        "uint8",
        "uint16",
        "uint32",
        "uint64",
        "uint128",
        "binary16",
        "binary32",
        "binary64",
        "binary128",
        "decimal32",
        "decimal64",
        "decimal128",
        "boolean",
        "string",
        "bytes",
        "uuid",
        "uri",
        "datetime",
        "date",
        "time",
        "duration",
        "json",
    };

    /// <summary>
    /// Parses an expression such as <c>list&lt;int32&gt;</c>, <c>pair&lt;string,int32&gt;</c>, <c>map&lt;int32&gt;</c> (a
    /// map with <c>string</c> keys) or <c>map&lt;uuid,int32&gt;</c> (a map with the key kind written first, OT-WIRE-513).
    /// </summary>
    public static TypeRef Parse(string text)
    {
        var position = 0;
        var result = ParseAt(text, ref position);
        return position == text.Length
            ? result
            : throw new FormatException("trailing text in type expression: " + text);
    }

    public abstract string Text { get; }

    private static TypeRef ParseAt(string text, ref int position)
    {
        var start = position;
        while (
            position < text.Length
            && (char.IsLetterOrDigit(text[position]) || text[position] == '_')
        )
        {
            position++;
        }

        var name = text[start..position];
        var arguments = new List<TypeRef>();
        if (position < text.Length && text[position] == '<')
        {
            position++;
            while (true)
            {
                arguments.Add(ParseAt(text, ref position));
                if (text[position] == ',')
                {
                    position++;
                    continue;
                }

                if (text[position] == '>')
                {
                    position++;
                    break;
                }

                throw new FormatException("bad type expression: " + text);
            }
        }

        return (name, arguments.Count) switch
        {
            ("list", 1) => new ListRef(arguments[0]),
            ("map", 1) => new MapRef(new KindRef("string"), arguments[0]),
            ("map", 2) when arguments[0] is KindRef { Kind: "string" } => throw new FormatException(
                "a map with string keys is written map<V>, never map<string,V>: " + text
            ),
            ("map", 2) => new MapRef(arguments[0], arguments[1]),
            ("nullable", 1) => new NullableRef(arguments[0]),
            _ when arguments.Count == 0 && LeafKinds.Contains(name) => new KindRef(name),
            _ => new NamedRef(name, arguments),
        };
    }
}

internal sealed record KindRef(string Kind) : TypeRef
{
    public override string Text => Kind;
}

internal sealed record ListRef(TypeRef Item) : TypeRef
{
    public override string Text => "list<" + Item.Text + ">";
}

/// <summary>A map: the key kind (<c>string</c> or <c>uuid</c> are the only legal ones, OT-WIRE-513 and 514) and the value type.</summary>
internal sealed record MapRef(TypeRef Key, TypeRef Value) : TypeRef
{
    public bool HasStringKeys => Key is KindRef { Kind: "string" };

    public bool HasUuidKeys => Key is KindRef { Kind: "uuid" };

    /// <summary>The canonical text: <c>map&lt;V&gt;</c> for string keys, <c>map&lt;K,V&gt;</c> for any other key.</summary>
    public override string Text =>
        HasStringKeys ? "map<" + Value.Text + ">" : "map<" + Key.Text + "," + Value.Text + ">";
}

internal sealed record NullableRef(TypeRef Inner) : TypeRef
{
    public override string Text => "nullable<" + Inner.Text + ">";
}

internal sealed record NamedRef(string Name, IReadOnlyList<TypeRef> Arguments) : TypeRef
{
    public override string Text =>
        Arguments.Count == 0
            ? Name
            : Name + "<" + string.Join(",", Arguments.Select(a => a.Text)) + ">";
}

/// <summary>A member of a contract type: wire name, type expression and an optional order.</summary>
internal sealed record Member(string Name, string Type, int? Order);

internal abstract record TypeDef(string Name);

internal sealed record ObjectDef(
    string Name,
    string? Base,
    IReadOnlyList<string> Parameters,
    IReadOnlyList<Member> Members
) : TypeDef(Name);

internal sealed record EnumMember(string Name, BigInteger Value);

internal sealed record EnumDef(
    string Name,
    string Underlying,
    bool Flags,
    IReadOnlyList<EnumMember> Members
) : TypeDef(Name);

internal sealed record UnionCase(string Id, string Type);

internal sealed record UnionDef(string Name, IReadOnlyList<UnionCase> Cases) : TypeDef(Name);

/// <summary>A catalog member of an object after substitution of type parameters, in member order.</summary>
internal sealed record OrderedMember(string Name, TypeRef Type);

/// <summary>The fixture catalog and the member order of OT-WIRE-523.</summary>
internal sealed class Catalog
{
    private readonly Dictionary<string, TypeDef> _types;

    public Catalog(IEnumerable<TypeDef> types)
    {
        Types = [.. types];
        _types = Types.ToDictionary(t => t.Name, StringComparer.Ordinal);
    }

    public IReadOnlyList<TypeDef> Types { get; }

    public TypeDef Find(string name) =>
        _types.TryGetValue(name, out var def) ? def : throw new KeyNotFoundException(name);

    /// <summary>The generator or catalog diagnostic (OT-WIRE-523, 524, 527; a union case id follows OT-WIRE-527) for a set of types, or null when they are valid.</summary>
    public static string? Diagnose(
        IReadOnlyList<TypeDef> types,
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, int>>? declaredPositions = null
    )
    {
        var byName = types.ToDictionary(t => t.Name, StringComparer.Ordinal);
        foreach (var def in types.OfType<ObjectDef>())
        {
            var seenNames = new HashSet<string>(StringComparer.Ordinal);
            for (
                ObjectDef? level = def;
                level is not null;
                level = level.Base is null ? null : (ObjectDef)byName[level.Base]
            )
            {
                var orders = new HashSet<int>();
                foreach (var member in level.Members)
                {
                    if (!WireName.IsMatch(member.Name))
                    {
                        return "invalid-member-name";
                    }

                    if (member.Order is < 0)
                    {
                        return "negative-order";
                    }

                    if (member.Order is { } order && !orders.Add(order))
                    {
                        return "duplicate-order";
                    }

                    if (!seenNames.Add(member.Name))
                    {
                        return "duplicate-member-name";
                    }

                    if (HasInvalidMapKey(TypeRef.Parse(member.Type)))
                    {
                        return "invalid-map-key";
                    }
                }
            }
        }

        foreach (var union in types.OfType<UnionDef>())
        {
            if (union.Cases.Any(c => !WireName.IsMatch(c.Id)))
            {
                return "invalid-case-id";
            }
        }

        if (declaredPositions is not null)
        {
            var catalog = new Catalog(types);
            foreach (var def in types.OfType<ObjectDef>())
            {
                if (declaredPositions.TryGetValue(def.Name, out var declared))
                {
                    var actual = catalog.Positions(def);
                    if (
                        declared.Count != actual.Count
                        || actual.Any(p => !declared.TryGetValue(p.Key, out var d) || d != p.Value)
                    )
                    {
                        return "invalid-position";
                    }
                }
            }
        }

        return null;
    }

    /// <summary>OT-WIRE-514: a map anywhere in a type expression whose key is not the kind <c>string</c> or <c>uuid</c>.</summary>
    private static bool HasInvalidMapKey(TypeRef type) =>
        type switch
        {
            MapRef map => !(map.HasStringKeys || map.HasUuidKeys) || HasInvalidMapKey(map.Value),
            ListRef list => HasInvalidMapKey(list.Item),
            NullableRef nullable => HasInvalidMapKey(nullable.Inner),
            NamedRef named => named.Arguments.Any(HasInvalidMapKey),
            _ => false,
        };

    private static readonly System.Text.RegularExpressions.Regex WireName = new(
        "^[a-z][A-Za-z0-9]*$",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant
    );

    /// <summary>The absolute position of each of an object type's own members, by name.</summary>
    public Dictionary<string, int> Positions(ObjectDef def)
    {
        var order = MemberOrder(def, []);
        var own = def.Members.Select(m => m.Name).ToHashSet(StringComparer.Ordinal);
        var result = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < order.Count; i++)
        {
            if (own.Contains(order[i].Name))
            {
                result[order[i].Name] = i;
            }
        }

        return result;
    }

    /// <summary>The tag of a union case: its 0-based rank among the case ids by UTF-8 bytes.</summary>
    public static int CaseTag(UnionDef def, string id) =>
        RankedIds(def).ToList().IndexOf(id) is var index and >= 0
            ? index
            : throw new Refusal("union-tag");

    /// <summary>The case id of a tag, or null when no case has it.</summary>
    public static string? CaseId(UnionDef def, BigInteger tag)
    {
        var ids = RankedIds(def).ToList();
        return tag >= 0 && tag < ids.Count ? ids[(int)tag] : null;
    }

    private static IEnumerable<string> RankedIds(UnionDef def) =>
        def
            .Cases.Select(c => c.Id)
            .OrderBy(id => Encoding.UTF8.GetBytes(id), ByteComparer.Instance);

    /// <summary>The members of an object type in position order, with type parameters replaced.</summary>
    public IReadOnlyList<OrderedMember> MemberOrder(ObjectDef def, IReadOnlyList<TypeRef> arguments)
    {
        var chain = new List<ObjectDef>();
        for (
            ObjectDef? level = def;
            level is not null;
            level = level.Base is null ? null : (ObjectDef)Find(level.Base)
        )
        {
            chain.Insert(0, level);
        }

        var substitution = new Dictionary<string, TypeRef>(StringComparer.Ordinal);
        for (var i = 0; i < def.Parameters.Count && i < arguments.Count; i++)
        {
            substitution[def.Parameters[i]] = arguments[i];
        }

        var result = new List<OrderedMember>();
        foreach (var level in chain)
        {
            var ordered = level.Members.Where(m => m.Order is not null).OrderBy(m => m.Order);
            var unordered = level
                .Members.Where(m => m.Order is null)
                .OrderBy(m => Encoding.UTF8.GetBytes(m.Name), ByteComparer.Instance);
            foreach (var member in ordered.Concat(unordered))
            {
                result.Add(
                    new OrderedMember(
                        member.Name,
                        Substitute(TypeRef.Parse(member.Type), substitution)
                    )
                );
            }
        }

        return result;
    }

    private static TypeRef Substitute(TypeRef type, Dictionary<string, TypeRef> substitution) =>
        type switch
        {
            NamedRef { Arguments.Count: 0 } named
                when substitution.TryGetValue(named.Name, out var replacement) => replacement,
            NamedRef named => named with
            {
                Arguments = [.. named.Arguments.Select(a => Substitute(a, substitution))],
            },
            ListRef list => list with { Item = Substitute(list.Item, substitution) },
            MapRef map => map with { Value = Substitute(map.Value, substitution) }, // a key is a kind, never a type parameter (OT-WIRE-514)
            NullableRef nullable => nullable with
            {
                Inner = Substitute(nullable.Inner, substitution),
            },
            _ => type,
        };
}

/// <summary>Unsigned byte-wise comparison.</summary>
internal sealed class ByteComparer : IComparer<byte[]>
{
    public static readonly ByteComparer Instance = new();

    public int Compare(byte[]? x, byte[]? y) => x.AsSpan().SequenceCompareTo(y.AsSpan());
}
