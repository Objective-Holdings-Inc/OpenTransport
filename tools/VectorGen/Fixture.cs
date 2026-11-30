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
    ]);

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
