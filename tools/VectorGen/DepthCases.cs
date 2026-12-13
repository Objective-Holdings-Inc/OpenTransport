// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Collections.Generic;
using System.Linq;
using System.Text;
using static VectorGen.Builder;

namespace VectorGen;

/// <summary>
/// The depth limit (OT-WIRE-600, 603): 64 levels are read, a 65th is refused, whether the container is empty or
/// holds a value, for lists, maps, objects and the two mixed orders, on both wires. The refusals are raw input
/// because the reference writer does not refuse a deeper value.
/// </summary>
internal static class DepthCases
{
    private const int LIMIT = 64;

    /// <summary>The shapes of a nested chain with the words the ids use.</summary>
    private static readonly (string Shape, string Name)[] Shapes =
    [
        ("list", "arrays"),
        ("map", "objects"),
        ("list-map", "arrays-first-mixed"),
        ("map-list", "objects-first-mixed"),
    ];

    /// <summary>wire.json: the slots a runner without json trees can run (list&lt;json&gt; with arrays only, and a typed map nest).</summary>
    public static void AddWire(Builder b, List<Case> cases)
    {
        var rules = R("OT-WIRE-600", "OT-WIRE-603");
        const string slot = "list<json>";
        cases.Add(
            b.RefuseJs(
                "list",
                "depth-65-json",
                Rep("[", 65) + Rep("]", 65),
                "depth",
                rules,
                slot: slot
            )
        );
        cases.Add(
            b.RefuseMp(
                "list",
                "depth-65-holding-a-value-msgpack",
                Rep("91", 65) + "00",
                "depth",
                rules,
                slot: slot
            )
        );
        cases.Add(
            b.RefuseJs(
                "list",
                "depth-65-holding-a-value-json",
                Rep("[", 65) + "0" + Rep("]", 65),
                "depth",
                rules,
                slot: slot
            )
        );
        cases.Add(
            b.RefuseJs(
                "list",
                "depth-65-bracket-only-json",
                Rep("[", 65),
                "depth",
                rules,
                slot: slot
            )
        );
        cases.Add(
            b.RefuseMp(
                "list",
                "depth-65-header-cut",
                Rep("91", 65),
                "under-read",
                R("OT-WIRE-007", "OT-WIRE-601", "OT-WIRE-603"),
                slot: slot
            )
        );
        cases.Add(
            b.RefuseMp(
                "list",
                "depth-65-non-shortest-header",
                Rep("91", 64) + "dc0000",
                "non-shortest",
                R("OT-WIRE-007", "OT-WIRE-011", "OT-WIRE-603"),
                slot: slot
            )
        );

        var maps = Rep("map<", 65) + "int32" + Rep(">", 65);
        cases.Add(
            b.RefuseMp(
                "map",
                "depth-65-holding-a-value-msgpack",
                Rep("81a161", 65) + "00",
                "depth",
                rules,
                slot: maps
            )
        );
        cases.Add(
            b.RefuseMp(
                "map",
                "depth-65-empty-innermost-msgpack",
                Rep("81a161", 64) + "80",
                "depth",
                rules,
                slot: maps
            )
        );
        cases.Add(
            b.RefuseJs(
                "map",
                "depth-65-holding-a-value-json",
                Rep("{\"a\":", 65) + "0" + Rep("}", 65),
                "depth",
                rules,
                slot: maps
            )
        );
        cases.Add(
            b.RefuseJs(
                "map",
                "depth-65-empty-innermost-json",
                Rep("{\"a\":", 64) + "{}" + Rep("}", 64),
                "depth",
                rules,
                slot: maps
            )
        );
    }

    /// <summary>
    /// wire.json: a writer refuses a 65th level (OT-WIRE-604, point P22) in typed lists and maps, in the two mixed
    /// orders and in a json tree under a typed container; the typed boundary at 64 levels is written and read back.
    /// </summary>
    public static void AddWireWriters(Builder b, List<Case> cases)
    {
        cases.Add(
            b.Golden(
                "list",
                "depth-64-typed-arrays",
                ValueJson.BuildChain(LIMIT, "list", Int(0)),
                R("OT-WIRE-510", "OT-WIRE-600"),
                slot: TypedSlot("list", LIMIT, "int32")
            )
        );
        cases.Add(
            b.Golden(
                "map",
                "depth-64-typed-objects",
                ValueJson.BuildChain(LIMIT, "map", Int(0)),
                R("OT-WIRE-511", "OT-WIRE-600"),
                slot: TypedSlot("map", LIMIT, "int32")
            )
        );

        var rules = R("OT-WIRE-600", "OT-WIRE-604");
        var deep = LIMIT + 1;
        cases.Add(
            b.WriteRefuse(
                "list",
                "depth-65-typed-arrays",
                ValueJson.BuildChain(deep, "list", Int(0)),
                "depth",
                rules,
                slot: TypedSlot("list", deep, "int32")
            )
        );
        cases.Add(
            b.WriteRefuse(
                "list",
                "depth-65-arrays-in-json-tree",
                ValueJson.BuildChain(deep, "list", null),
                "depth",
                rules,
                slot: "list<json>"
            )
        );
        cases.Add(
            b.WriteRefuse(
                "list",
                "depth-65-typed-arrays-first-mixed",
                ValueJson.BuildChain(deep, "list-map", Int(0)),
                "depth",
                rules,
                slot: TypedSlot("list-map", deep, "int32")
            )
        );
        cases.Add(
            b.WriteRefuse(
                "map",
                "depth-65-typed-objects",
                ValueJson.BuildChain(deep, "map", Int(0)),
                "depth",
                rules,
                slot: TypedSlot("map", deep, "int32")
            )
        );
        cases.Add(
            b.WriteRefuse(
                "map",
                "depth-65-objects-in-json-tree",
                ValueJson.BuildChain(deep, "map", null),
                "depth",
                rules,
                slot: "map<json>"
            )
        );
        cases.Add(
            b.WriteRefuse(
                "map",
                "depth-65-typed-objects-first-mixed",
                ValueJson.BuildChain(deep, "map-list", Int(0)),
                "depth",
                rules,
                slot: TypedSlot("map-list", deep, "int32")
            )
        );
    }

    /// <summary>objects.json: json trees of every shape on both wires, and object and union nesting (typed readers and writers).</summary>
    public static void AddJson(Builder b, List<Case> cases)
    {
        var rules = R("OT-WIRE-540", "OT-WIRE-600", "OT-WIRE-603");
        foreach (var (shape, name) in Shapes)
        {
            foreach (var leaf in new[] { false, true })
            {
                var holds = leaf ? "holding-a-value" : "empty-innermost";
                cases.Add(
                    b.Golden(
                        "json",
                        $"depth-64-{name}-{holds}",
                        ValueJson.BuildChain(LIMIT, shape, leaf ? Int(0) : null),
                        rules
                    )
                );
                if (!(shape == "list" && !leaf))
                {
                    // the empty-arrays refusal on MessagePack is the seed case json.refuse.depth-65
                    cases.Add(
                        b.RefuseMp(
                            "json",
                            $"depth-65-{name}-{holds}-msgpack",
                            MsgPackChain(shape, LIMIT + 1, leaf),
                            "depth",
                            rules
                        )
                    );
                }

                cases.Add(
                    b.RefuseJs(
                        "json",
                        $"depth-65-{name}-{holds}-json",
                        JsonChain(shape, LIMIT + 1, leaf),
                        "depth",
                        rules
                    )
                );
                cases.Add(
                    b.WriteRefuse(
                        "json",
                        $"depth-65-{name}-{holds}",
                        ValueJson.BuildChain(LIMIT + 1, shape, leaf ? Int(0) : null),
                        "depth",
                        R("OT-WIRE-540", "OT-WIRE-600", "OT-WIRE-604")
                    )
                );
            }
        }

        AddObjects(b, cases);
    }

    /// <summary>
    /// Objects and unions count as levels like arrays: an object or a union under 64 lists is the 65th level, refused
    /// when it opens by readers on both wires and by the writer, and an object at the 64th level is read and written.
    /// </summary>
    private static void AddObjects(Builder b, List<Case> cases)
    {
        var flat = Members(
            ("alpha", Int(7)),
            ("beta", new VNull()),
            ("delta", Bits("3c00")),
            ("epsilon", new VNull()),
            ("gamma", Text("g"))
        );
        var shape = Members(("$type", Text("circle")), ("label", new VNull()), ("radius", Int(1)));
        cases.Add(
            b.Golden(
                "ref",
                "depth-64-object-in-63-lists",
                ValueJson.BuildChain(LIMIT - 1, "list", flat),
                R("OT-WIRE-520", "OT-WIRE-525", "OT-WIRE-600"),
                slot: TypedSlot("list", LIMIT - 1, "Flat5")
            )
        );
        cases.Add(
            b.RefuseMp(
                "ref",
                "depth-65-object-in-64-lists-msgpack",
                Rep("91", LIMIT) + "950000000000",
                "depth",
                R("OT-WIRE-600", "OT-WIRE-603"),
                slot: TypedSlot("list", LIMIT, "Flat5")
            )
        );
        cases.Add(
            b.RefuseJs(
                "ref",
                "depth-65-object-in-64-lists-json",
                Rep("[", LIMIT) + "{",
                "depth",
                R("OT-WIRE-600", "OT-WIRE-603"),
                slot: TypedSlot("list", LIMIT, "Flat5")
            )
        );
        cases.Add(
            b.WriteRefuse(
                "ref",
                "depth-65-object-in-64-lists",
                ValueJson.BuildChain(LIMIT, "list", flat),
                "depth",
                R("OT-WIRE-600", "OT-WIRE-604"),
                slot: TypedSlot("list", LIMIT, "Flat5")
            )
        );
        cases.Add(
            b.WriteRefuse(
                "union",
                "depth-65-in-64-lists",
                ValueJson.BuildChain(LIMIT, "list", shape),
                "depth",
                R("OT-WIRE-530", "OT-WIRE-600", "OT-WIRE-604"),
                slot: TypedSlot("list", LIMIT, "Shape")
            )
        );
    }

    /// <summary>The type expression of <paramref name="depth"/> nested containers of the shape around <paramref name="inner"/>.</summary>
    private static string TypedSlot(string shape, int depth, string inner)
    {
        var slot = new StringBuilder();
        for (var level = 1; level <= depth; level++)
        {
            slot.Append(ValueJson.IsList(shape, level) ? "list<" : "map<");
        }

        return slot.Append(inner).Append('>', depth).ToString();
    }

    private static string Rep(string text, int count) =>
        string.Concat(Enumerable.Repeat(text, count));

    /// <summary>The MessagePack bytes (hex) of a chain: a one-item array is <c>91</c>, a one-entry map with the key <c>a</c> is <c>81a161</c>.</summary>
    private static string MsgPackChain(string shape, int depth, bool leaf)
    {
        var hex = new StringBuilder();
        for (var level = 1; level <= depth; level++)
        {
            var list = ValueJson.IsList(shape, level);
            if (level == depth && !leaf)
            {
                hex.Append(list ? "90" : "80");
            }
            else
            {
                hex.Append(list ? "91" : "81a161");
            }
        }

        return hex.Append(leaf ? "00" : string.Empty).ToString();
    }

    /// <summary>The JSON text of a chain: <c>[</c> or <c>{"a":</c> per level, the innermost empty or holding 0.</summary>
    private static string JsonChain(string shape, int depth, bool leaf)
    {
        var text = new StringBuilder();
        for (var level = 1; level < depth; level++)
        {
            text.Append(ValueJson.IsList(shape, level) ? "[" : "{\"a\":");
        }

        var innermostList = ValueJson.IsList(shape, depth);
        text.Append(
            (innermostList, leaf) switch
            {
                (true, true) => "[0]",
                (true, false) => "[]",
                (false, true) => "{\"a\":0}",
                (false, false) => "{}",
            }
        );
        for (var level = depth - 1; level >= 1; level--)
        {
            text.Append(ValueJson.IsList(shape, level) ? "]" : "}");
        }

        return text.ToString();
    }
}
