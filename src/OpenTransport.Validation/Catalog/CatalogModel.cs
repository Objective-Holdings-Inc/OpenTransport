// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;

namespace OpenTransport.Validation;

/// <summary>
/// The name of a type entry (OT-CAT-097). The name the rules key on is the qualified name, the namespace, a dot and the
/// simple name; in format 1.0 an entry has no namespace and the two names are one.
/// </summary>
internal static class QualifiedName
{
    /// <summary>The qualified name of a type entry: its <c>name</c>, after its <c>namespace</c> when it has one.</summary>
    public static string Of(string? space, string name) => space is null ? name : space + "." + name;

    /// <summary>The simple name: the text after the last dot.</summary>
    public static string Simple(string name) => name[(name.LastIndexOf('.') + 1)..];

    /// <summary>The namespace, or null when the name has none.</summary>
    public static string? Namespace(string name) => name.LastIndexOf('.') is var dot && dot < 0 ? null : name[..dot];
}

/// <summary>A member of an object entry, as stated.</summary>
internal sealed record MemberDecl(
    int Index,
    string Name,
    string Type,
    BigInteger? Order,
    BigInteger Position,
    bool HasClientDefault,
    JsonNode? ClientDefault
);

/// <summary>An object entry: its own members, its parent expression and its type parameters.</summary>
internal sealed record ObjectDecl(
    int Index,
    string Name,
    string? Parent,
    IReadOnlyList<string> Parameters,
    bool Abstract,
    IReadOnlyList<MemberDecl> Members
);

/// <summary>A declared value of an enum entry.</summary>
internal sealed record EnumValueDecl(int Index, string Name, BigInteger Value);

/// <summary>An enum entry.</summary>
internal sealed record EnumDecl(
    int Index,
    string Name,
    string Underlying,
    bool Flags,
    IReadOnlyList<EnumValueDecl> Members
);

/// <summary>A case of a union entry.</summary>
internal sealed record CaseDecl(int Index, string Id, string Type, BigInteger Tag);

/// <summary>A union entry.</summary>
internal sealed record UnionDecl(
    int Index,
    string Name,
    IReadOnlyList<CaseDecl> Cases,
    IReadOnlyList<MemberDecl> Members
);

/// <summary>The type entries of a schema-valid catalog.</summary>
internal sealed class CatalogModel
{
    private CatalogModel(
        IReadOnlyList<ObjectDecl> objects,
        IReadOnlyList<EnumDecl> enums,
        IReadOnlyList<UnionDecl> unions
    )
    {
        Objects = objects;
        Enums = enums;
        Unions = unions;
    }

    /// <summary>The object entries, in document order.</summary>
    public IReadOnlyList<ObjectDecl> Objects { get; }

    /// <summary>The enum entries, in document order.</summary>
    public IReadOnlyList<EnumDecl> Enums { get; }

    /// <summary>The union entries, in document order.</summary>
    public IReadOnlyList<UnionDecl> Unions { get; }

    /// <summary>Reads the type entries of a catalog that conforms to the schema.</summary>
    public static CatalogModel Read(JsonObject catalog)
    {
        var objects = new List<ObjectDecl>();
        var enums = new List<EnumDecl>();
        var unions = new List<UnionDecl>();
        var types = catalog["types"]!.AsArray();
        for (var i = 0; i < types.Count; i++)
        {
            var entry = types[i]!.AsObject();
            var name = QualifiedName.Of((string?)entry["namespace"], (string)entry["name"]!);
            switch ((string)entry["entry"]!)
            {
                case "object":
                    objects.Add(
                        new ObjectDecl(
                            i,
                            name,
                            (string?)entry["parent"],
                            [.. (entry["parameters"]?.AsArray() ?? []).Select(p => (string)p!)],
                            entry["abstract"] is not null,
                            ReadMembers(entry)
                        )
                    );
                    break;
                case "enum":
                    enums.Add(
                        new EnumDecl(
                            i,
                            name,
                            (string)entry["underlying"]!,
                            entry["flags"] is not null,
                            [
                                .. entry["members"]!
                                    .AsArray()
                                    .Select(
                                        (m, j) =>
                                            new EnumValueDecl(
                                                j,
                                                (string)m!["name"]!,
                                                BigInteger.Parse(
                                                    m["value"]!.ToJsonString(),
                                                    System.Globalization.CultureInfo.InvariantCulture
                                                )
                                            )
                                    ),
                            ]
                        )
                    );
                    break;
                default:
                    unions.Add(
                        new UnionDecl(
                            i,
                            name,
                            [
                                .. entry["cases"]!
                                    .AsArray()
                                    .Select(
                                        (c, j) =>
                                            new CaseDecl(
                                                j,
                                                (string)c!["id"]!,
                                                (string)c["type"]!,
                                                ReadInteger(c["tag"]!)
                                            )
                                    ),
                            ],
                            ReadMembers(entry)
                        )
                    );
                    break;
            }
        }

        return new CatalogModel(objects, enums, unions);
    }

    /// <summary>
    /// A number of the catalog read as it was written: the schema says integer and at least 0 and says no more, so
    /// it may be wider than any machine integer, and a rank or a tag that is not the one the rules compute is a
    /// finding of its own (invalid-position, invalid-tag), never a failed cast.
    /// </summary>
    private static BigInteger ReadInteger(JsonNode node) =>
        BigInteger.Parse(node.ToJsonString(), CultureInfo.InvariantCulture);

    private static List<MemberDecl> ReadMembers(JsonObject entry)
    {
        var members = entry["members"]?.AsArray();
        var read = new List<MemberDecl>();
        if (members is null)
        {
            return read;
        }

        for (var j = 0; j < members.Count; j++)
        {
            var member = members[j]!.AsObject();
            var marked = member.ContainsKey("clientDefault");
            read.Add(
                new MemberDecl(
                    j,
                    (string)member["name"]!,
                    (string)member["type"]!,
                    member["order"] is { } order ? ReadInteger(order) : null,
                    ReadInteger(member["position"]!),
                    marked,
                    marked ? member["clientDefault"] : null
                )
            );
        }

        return read;
    }
}
