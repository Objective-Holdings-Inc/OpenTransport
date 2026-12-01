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

    /// <summary>objects.json: json trees of every shape on both wires.</summary>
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
            }
        }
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
