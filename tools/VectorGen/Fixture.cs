// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text.Json;

namespace VectorGen;

/// <summary>The fixture catalog the objects vectors use (vectors/fixture.opentransport.json).</summary>
internal static class Fixture
{
    public static readonly Catalog Catalog = new([
        Obj(
            "Flat5",
            null,
            [],
            M("gamma", "string"),
            M("epsilon", "nullable<int32>"),
            M("delta", "binary16"),
            M("beta", "nullable<string>"),
            M("alpha", "int32")
        ),
        Obj(
            "Ordered",
            null,
            [],
            M("zeta", "int32", 2),
            M("beta", "string", 0),
            M("alpha", "int32"),
            M("mid", "nullable<string>"),
            M("aB", "boolean")
        ),
        Obj("Root", null, [], M("kind", "string"), M("id", "uuid", 1)),
        Obj("Mid", "Root", [], M("createdAt", "datetime")),
        Obj(
            "Leaf",
            "Mid",
            [],
            M("title", "string"),
            M("zoom", "nullable<int32>", 1),
            M("note", "nullable<string>")
        ),
        Obj(
            "Holder",
            null,
            [],
            M("rows", "list<Flat5>"),
            M("leaf", "nullable<Leaf>"),
            M("flat", "Flat5")
        ),
        Obj(
            "Page",
            null,
            ["T"],
            M("total", "int32"),
            M("next", "nullable<string>"),
            M("items", "list<T>")
        ),
        Obj("Pair2", null, [], M("second", "string"), M("first", "string")),
        Obj("Registry", null, [], M("size", "int32"), M("byId", "map<uuid,string>")),
        Obj("Wide16", null, [], Wide(16)),
        Obj("Wide15", null, [], Wide(15)),
        Obj("Empty", null, []),
        Obj("Circle", null, [], M("radius", "int32"), M("label", "nullable<string>")),
        Obj("Square", null, [], M("side", "int32")),
        new UnionDef(
            "Shape",
            [new UnionCase("circle", "Circle"), new UnionCase("square", "Square")]
        ),
        new EnumDef(
            "Color",
            "int32",
            false,
            [new EnumMember("red", 1), new EnumMember("green", 2), new EnumMember("blue", 5)]
        ),
        new EnumDef(
            "Level",
            "int8",
            false,
            [new EnumMember("low", -1), new EnumMember("normal", 0), new EnumMember("high", 5)]
        ),
        new EnumDef(
            "Permission",
            "uint8",
            true,
            [new EnumMember("read", 1), new EnumMember("write", 2), new EnumMember("execute", 4)]
        ),
        new EnumDef(
            "Access",
            "uint8",
            true,
            [new EnumMember("none", 0), new EnumMember("view", 1), new EnumMember("manage", 12)]
        ),
        new EnumDef(
            "Mask8",
            "int8",
            true,
            [new EnumMember("low", 1), new EnumMember("mid", 2), new EnumMember("high", 64)]
        ),
        new EnumDef(
            "Mask64",
            "uint64",
            true,
            [new EnumMember("low", 1), new EnumMember("high", System.Numerics.BigInteger.One << 63)]
        ),
    ]);

    /// <summary>Reads a fixture catalog file back (what a language runner does with it).</summary>
    public static Catalog Parse(string json)
    {
        var types = new List<TypeDef>();
        foreach (var node in System.Text.Json.Nodes.JsonNode.Parse(json)!["types"]!.AsArray())
        {
            var name = (string)node!["name"]!;
            switch ((string)node["entry"]!)
            {
                case "object":
                    types.Add(
                        new ObjectDef(
                            name,
                            (string?)node["parent"],
                            [.. (node["parameters"]?.AsArray() ?? []).Select(p => (string)p!)],
                            [
                                .. node["members"]!
                                    .AsArray()
                                    .Select(m => new Member(
                                        (string)m!["name"]!,
                                        (string)m["type"]!,
                                        (int?)m["order"]
                                    )),
                            ]
                        )
                    );
                    break;
                case "enum":
                    types.Add(
                        new EnumDef(
                            name,
                            (string)node["underlying"]!,
                            node["flags"] is not null,
                            [
                                .. node["members"]!
                                    .AsArray()
                                    .Select(m => new EnumMember(
                                        (string)m!["name"]!,
                                        Big.Parse((string)m["value"]!)
                                    )),
                            ]
                        )
                    );
                    break;
                default:
                    types.Add(
                        new UnionDef(
                            name,
                            [
                                .. node["cases"]!
                                    .AsArray()
                                    .Select(c => new UnionCase(
                                        (string)c!["id"]!,
                                        (string)c["type"]!
                                    )),
                            ]
                        )
                    );
                    break;
            }
        }

        return new Catalog(types);
    }

    private static Member[] Wide(int count) =>
        [
            .. Enumerable
                .Range(0, count)
                .Select(i => new Member(
                    "m" + i.ToString("00", System.Globalization.CultureInfo.InvariantCulture),
                    "int8",
                    null
                ))
                .Reverse(),
        ];

    private static Member M(string name, string type, int? order = null) => new(name, type, order);

    private static ObjectDef Obj(
        string name,
        string? parent,
        string[] parameters,
        params Member[] members
    ) => new(name, parent, parameters, members);

    /// <summary>The catalog file: each type with its members, their orders and their positions.</summary>
    public static string ToJson()
    {
        using var stream = new System.IO.MemoryStream();
        using (var w = CaseJson.Writer(stream))
        {
            w.WriteStartObject();
            w.WriteString("spec", "opentransport-fixture/1");
            w.WriteStartArray("types");
            foreach (var type in Catalog.Types)
            {
                WriteType(w, type);
            }

            w.WriteEndArray();
            w.WriteEndObject();
        }

        return System.Text.Encoding.UTF8.GetString(stream.ToArray()) + "\n";
    }

    /// <summary>
    /// The same types as <see cref="ToJson"/> in the catalog format of spec/catalog.md: a catalog document with
    /// <c>version</c>, <c>info</c> and no services, types ascending by name bytes, members ascending by position, enum
    /// values as JSON numbers and union cases ascending by tag. The runners still read the stand-in file; this is the
    /// one format the generators read, and <c>tools/CatalogCheck</c> proves the two describe the same types.
    /// </summary>
    public static string ToCatalogJson(IReadOnlyList<string> closedUses)
    {
        using var stream = new System.IO.MemoryStream();
        using (var w = CaseJson.Writer(stream))
        {
            w.WriteStartObject();
            w.WriteString("$schema", "../../spec/catalog.schema.json");
            w.WriteString("format", "1.0");
            w.WriteStartObject("info");
            w.WriteString("title", "Fixture of the object vectors");
            w.WriteString("version", "1.0");
            w.WriteEndObject();
            w.WriteStartArray("types");
            foreach (var type in Catalog.Types.OrderBy(t => t.Name, StringComparer.Ordinal))
            {
                WriteCatalogType(w, type);
            }

            w.WriteEndArray();
            w.WriteStartArray("services");
            w.WriteEndArray();
            if (closedUses.Count > 0)
            {
                w.WriteStartArray("closedUses");
                foreach (var use in closedUses)
                {
                    w.WriteStringValue(use);
                }

                w.WriteEndArray();
            }

            w.WriteEndObject();
        }

        return System.Text.Encoding.UTF8.GetString(stream.ToArray()) + "\n";
    }

    /// <summary>
    /// The closed uses of a template that the cases of a vector file name and nothing else in the fixture names or reaches
    /// (OT-CAT-004, the minimal set): no member or parent holds it, closing a template for one of those does not make it,
    /// and no other entry holds it or closes to it (of two that reach each other the later is dropped). Each is a root a
    /// generator must emit codecs for, ascending by the bytes of the text.
    /// </summary>
    public static IReadOnlyList<string> ClosedUsesOf(IEnumerable<Case> cases)
    {
        var templates = Catalog
            .Types.OfType<ObjectDef>()
            .Where(t => t.Parameters.Count > 0)
            .ToDictionary(t => t.Name, StringComparer.Ordinal);
        var named = Reached(
            Catalog.Types.OfType<ObjectDef>().SelectMany(t => Expressions(t)),
            templates
        );
        var candidates = cases
            .Where(c => c.Slot is not null)
            .SelectMany(c => Uses(c.Type, templates))
            .Select(u => u.Text)
            .Distinct(StringComparer.Ordinal)
            .Where(use => !named.Contains(use))
            .Order(StringComparer.Ordinal)
            .ToList();
        var reached = candidates.ToDictionary(
            c => c,
            c => Reached([TypeRef.Parse(c)], templates),
            StringComparer.Ordinal
        );
        return
        [
            .. candidates.Where(
                (use, index) =>
                    !candidates
                        .Where((other, j) => j != index)
                        .Any(other =>
                            reached[other].Contains(use)
                            && (candidates.IndexOf(other) < index || !reached[use].Contains(other))
                        )
            ),
        ];
    }

    private static IEnumerable<TypeRef> Expressions(ObjectDef type) =>
        type
            .Members.Select(m => TypeRef.Parse(m.Type))
            .Concat(type.Base is null ? [] : [TypeRef.Parse(type.Base)]);

    /// <summary>The closed uses in the expressions, and those that closing each of them leads to.</summary>
    private static HashSet<string> Reached(
        IEnumerable<TypeRef> expressions,
        Dictionary<string, ObjectDef> templates
    )
    {
        var reached = new HashSet<string>(StringComparer.Ordinal);
        var pending = new Stack<NamedRef>();
        void Add(TypeRef expression)
        {
            foreach (var use in Uses(expression, templates).Where(u => reached.Add(u.Text)))
            {
                pending.Push(use);
            }
        }

        foreach (var expression in expressions)
        {
            Add(expression);
        }

        while (pending.Count > 0)
        {
            var use = pending.Pop();
            var template = templates[use.Name];
            var bindings = template
                .Parameters.Zip(use.Arguments)
                .ToDictionary(p => p.First, p => p.Second, StringComparer.Ordinal);
            foreach (var expression in Expressions(template))
            {
                Add(Substitute(expression, bindings));
            }
        }

        return reached;
    }

    private static TypeRef Substitute(
        TypeRef type,
        IReadOnlyDictionary<string, TypeRef> bindings
    ) =>
        type switch
        {
            NamedRef { Arguments.Count: 0 } named
                when bindings.TryGetValue(named.Name, out var bound) => bound,
            NamedRef named => named with
            {
                Arguments = [.. named.Arguments.Select(a => Substitute(a, bindings))],
            },
            ListRef list => list with { Item = Substitute(list.Item, bindings) },
            MapRef map => map with { Value = Substitute(map.Value, bindings) },
            NullableRef nullable => nullable with { Inner = Substitute(nullable.Inner, bindings) },
            _ => type,
        };

    private static IEnumerable<NamedRef> Uses(TypeRef type, Dictionary<string, ObjectDef> templates)
    {
        switch (type)
        {
            case NamedRef named:
                if (named.Arguments.Count > 0 && templates.ContainsKey(named.Name))
                {
                    yield return named;
                }

                foreach (var use in named.Arguments.SelectMany(a => Uses(a, templates)))
                {
                    yield return use;
                }

                break;
            case ListRef list:
                foreach (var use in Uses(list.Item, templates))
                {
                    yield return use;
                }

                break;
            case MapRef map:
                foreach (var use in Uses(map.Value, templates))
                {
                    yield return use;
                }

                break;
            case NullableRef nullable:
                foreach (var use in Uses(nullable.Inner, templates))
                {
                    yield return use;
                }

                break;
            default:
                break;
        }
    }

    private static void WriteCatalogType(Utf8JsonWriter w, TypeDef type)
    {
        w.WriteStartObject();
        w.WriteString("name", type.Name);
        switch (type)
        {
            case ObjectDef def:
                w.WriteString("entry", "object");
                if (Catalog.Types.OfType<ObjectDef>().Any(t => t.Base == def.Name))
                {
                    w.WriteBoolean("abstract", true); // a type named as a parent is abstract (OT-CAT-021)
                }

                // a union is the abstract base of its cases: a case that has no other base derives from it (OT-CAT-040)
                var parent =
                    def.Base
                    ?? Catalog
                        .Types.OfType<UnionDef>()
                        .FirstOrDefault(u => u.Cases.Any(c => c.Type == def.Name))
                        ?.Name;
                if (parent is not null)
                {
                    w.WriteString("parent", parent);
                }

                if (def.Parameters.Count > 0)
                {
                    w.WriteStartArray("parameters");
                    foreach (var parameter in def.Parameters)
                    {
                        w.WriteStringValue(parameter);
                    }

                    w.WriteEndArray();
                }

                var positions = Catalog.Positions(def);
                w.WriteStartArray("members");
                foreach (var member in def.Members.OrderBy(m => positions[m.Name]))
                {
                    w.WriteStartObject();
                    w.WriteString("name", member.Name);
                    w.WriteString("type", member.Type);
                    if (member.Order is { } order)
                    {
                        w.WriteNumber("order", order);
                    }

                    w.WriteNumber("position", positions[member.Name]);
                    w.WriteEndObject();
                }

                w.WriteEndArray();
                break;
            case EnumDef def:
                w.WriteString("entry", "enum");
                w.WriteString("underlying", def.Underlying);
                if (def.Flags)
                {
                    w.WriteBoolean("flags", true);
                }

                w.WriteStartArray("members");
                foreach (
                    var member in def
                        .Members.OrderBy(m => m.Value)
                        .ThenBy(m => m.Name, StringComparer.Ordinal)
                )
                {
                    w.WriteStartObject();
                    w.WriteString("name", member.Name);
                    w.WritePropertyName("value");
                    w.WriteRawValue(Big.Str(member.Value));
                    w.WriteEndObject();
                }

                w.WriteEndArray();
                break;
            case UnionDef def:
                w.WriteString("entry", "union");
                w.WriteStartArray("cases");
                foreach (var c in def.Cases.OrderBy(c => Catalog.CaseTag(def, c.Id)))
                {
                    w.WriteStartObject();
                    w.WriteString("id", c.Id);
                    w.WriteString("type", c.Type);
                    w.WriteNumber("tag", Catalog.CaseTag(def, c.Id));
                    w.WriteEndObject();
                }

                w.WriteEndArray();
                break;
        }

        w.WriteEndObject();
    }

    private static void WriteType(Utf8JsonWriter w, TypeDef type)
    {
        w.WriteStartObject();
        w.WriteString("name", type.Name);
        switch (type)
        {
            case ObjectDef def:
                w.WriteString("entry", "object");
                if (def.Base is not null)
                {
                    w.WriteString("parent", def.Base);
                }

                if (def.Parameters.Count > 0)
                {
                    w.WriteStartArray("parameters");
                    foreach (var parameter in def.Parameters)
                    {
                        w.WriteStringValue(parameter);
                    }

                    w.WriteEndArray();
                }

                var positions = Catalog.Positions(def);
                w.WriteStartArray("members");
                foreach (var member in def.Members)
                {
                    w.WriteStartObject();
                    w.WriteString("name", member.Name);
                    w.WriteString("type", member.Type);
                    if (member.Order is { } order)
                    {
                        w.WriteNumber("order", order);
                    }

                    w.WriteNumber("position", positions[member.Name]);
                    w.WriteEndObject();
                }

                w.WriteEndArray();
                break;
            case EnumDef def:
                w.WriteString("entry", "enum");
                w.WriteString("underlying", def.Underlying);
                if (def.Flags)
                {
                    w.WriteBoolean("flags", true);
                }

                w.WriteStartArray("members");
                foreach (var member in def.Members)
                {
                    w.WriteStartObject();
                    w.WriteString("name", member.Name);
                    w.WriteString("value", Big.Str(member.Value));
                    w.WriteEndObject();
                }

                w.WriteEndArray();
                break;
            case UnionDef def:
                w.WriteString("entry", "union");
                w.WriteStartArray("cases");
                foreach (var c in def.Cases)
                {
                    w.WriteStartObject();
                    w.WriteString("id", c.Id);
                    w.WriteString("type", c.Type);
                    w.WriteNumber("tag", Catalog.CaseTag(def, c.Id));
                    w.WriteEndObject();
                }

                w.WriteEndArray();
                break;
        }

        w.WriteEndObject();
    }
}
