// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Collections.Generic;
using System.Linq;
using static VectorGen.Builder;

namespace VectorGen;

/// <summary>objects.json: DTO-level cases against vectors/fixture.opentransport.json.</summary>
internal static class ObjectsCases
{
    private static readonly string[] Positional = ["positional"];
    private static readonly string[] OrderAndPositional = ["member-order", "positional"];
    private static readonly string[] OrderGroup = ["member-order"];
    private static readonly string[] KeyOrder = ["json-value-key-order"];

    private const string UUID = "123e4567-e89b-42d3-a456-426614174000";
    private const string TIME = "2026-11-15T14:30:00.000000Z";

    public static List<Case> Build(Builder b)
    {
        var cases = new List<Case>();
        Enums(b, cases);
        Refs(b, cases);
        UuidKeyedMembers(b, cases);
        Generics(b, cases);
        Unions(b, cases);
        Json(b, cases);
        JsonGaps(b, cases);
        Nullables(b, cases);
        FlagsCases.Add(b, cases);
        DepthCases.AddJson(b, cases);
        ReaderRuleCases.AddJson(b, cases);
        return cases;
    }

    private static V N => new VNull();

    private static VText T(string text) => new(text);

    private static VMembers Flat5(
        int alpha,
        string? beta,
        string delta,
        int? epsilon,
        string gamma
    ) =>
        Members(
            ("alpha", Int(alpha)),
            ("beta", beta is null ? N : T(beta)),
            ("delta", Bits(delta)),
            ("epsilon", epsilon is null ? N : Int(epsilon.Value)),
            ("gamma", T(gamma))
        );

    private static VMembers LeafValue(int? zoom, string? note) =>
        Members(
            ("id", T(UUID)),
            ("kind", T("doc")),
            ("createdAt", T(TIME)),
            ("zoom", zoom is null ? N : Int(zoom.Value)),
            ("note", note is null ? N : T(note)),
            ("title", T("t"))
        );

    /// <summary>OT-WIRE-513: an object member of type <c>map&lt;uuid,string&gt;</c> holds uuid keys in both forms.</summary>
    private static void UuidKeyedMembers(Builder b, List<Case> cases)
    {
        const string NIL = "00000000-0000-0000-0000-000000000000";
        var rules = R("OT-WIRE-513", "OT-WIRE-520", "OT-WIRE-524", "OT-WIRE-525");
        cases.Add(
            b.Golden(
                "ref",
                "registry-uuid-keyed-map",
                Members(("byId", Members((NIL, T("zero")), (UUID, T("v4")))), ("size", Int(2))),
                rules,
                null,
                "Registry"
            )
        );
        var keyNil = "d811" + NIL.Replace("-", string.Empty, System.StringComparison.Ordinal);
        var keyV4 = "d811" + UUID.Replace("-", string.Empty, System.StringComparison.Ordinal);
        cases.Add(
            b.RefuseMp(
                "ref",
                "registry-keys-out-of-order",
                "92" + "82" + keyV4 + "a176" + keyNil + "a17a" + "02",
                "unsorted-key",
                R("OT-WIRE-512", "OT-WIRE-513", "OT-WIRE-520"),
                null,
                "Registry"
            )
        );
        cases.Add(
            b.RefuseMp(
                "ref",
                "registry-text-key",
                "92" + "81" + "d924" + Hex.OfText(UUID) + "a176" + "01",
                "wrong-type",
                R("OT-WIRE-002", "OT-WIRE-513", "OT-WIRE-520"),
                null,
                "Registry"
            )
        );
        cases.Add(
            b.RefuseJs(
                "ref",
                "registry-uppercase-key",
                $"{{\"byId\":{{\"{UUID.ToUpperInvariant()}\":\"v\"}},\"size\":1}}",
                "non-canonical-text",
                R("OT-WIRE-513", "OT-WIRE-525"),
                null,
                "Registry"
            )
        );
    }

    private static void Enums(Builder b, List<Case> cases)
    {
        var rules = R("OT-WIRE-500");
        cases.Add(b.Golden("enum", "color-red", Int(1), rules, slot: "Color"));
        cases.Add(b.Golden("enum", "color-blue", Int(5), rules, slot: "Color"));
        cases.Add(b.Golden("enum", "level-low-negative", Int(-1), rules, slot: "Level"));
        cases.Add(
            b.RefuseMp(
                "enum",
                "undeclared-value-msgpack",
                "03",
                "undeclared-enum",
                rules,
                slot: "Color"
            )
        );
        cases.Add(
            b.RefuseJs(
                "enum",
                "undeclared-value-json",
                "3",
                "undeclared-enum",
                rules,
                slot: "Color"
            )
        );
        cases.Add(
            b.RefuseJs("enum", "member-name-as-text", "\"red\"", "wrong-type", rules, slot: "Color")
        );
        cases.Add(
            b.WriteRefuse(
                "enum",
                "undeclared-value",
                Int(3),
                "undeclared-enum",
                R("OT-WIRE-006", "OT-WIRE-500"),
                slot: "Color"
            )
        );

        var flags = R("OT-WIRE-501");
        cases.Add(b.Golden("flags", "none", Int(0), flags, slot: "Permission"));
        cases.Add(b.Golden("flags", "read-execute", Int(5), flags, slot: "Permission"));
        cases.Add(b.Golden("flags", "all", Int(7), flags, slot: "Permission"));
        cases.Add(
            b.RefuseMp(
                "flags",
                "bit-outside-mask-msgpack",
                "08",
                "flags-mask",
                flags,
                slot: "Permission"
            )
        );
        cases.Add(
            b.RefuseJs(
                "flags",
                "bit-outside-mask-json",
                "9",
                "flags-mask",
                flags,
                slot: "Permission"
            )
        );
        cases.Add(
            b.RefuseJs(
                "flags",
                "member-name-as-text",
                "\"read\"",
                "wrong-type",
                flags,
                slot: "Permission"
            )
        );
    }

    private static void Refs(Builder b, List<Case> cases)
    {
        var rules = R("OT-WIRE-520", "OT-WIRE-523", "OT-WIRE-524", "OT-WIRE-525");
        var nulls = R("OT-WIRE-520", "OT-WIRE-523", "OT-WIRE-524", "OT-WIRE-525", "OT-WIRE-551");
        var defaults = R("OT-WIRE-520", "OT-WIRE-524", "OT-WIRE-525", "OT-WIRE-551", "OT-WIRE-552");
        Case Ref(string name, V value, string slot, string[] r, string[] g) =>
            b.Golden("ref", name, value, r, g, slot);

        cases.Add(
            Ref("flat5-all-set", Flat5(7, "x", "3c00", 5, "g"), "Flat5", rules, OrderAndPositional)
        );
        cases.Add(
            Ref(
                "flat5-nulls-and-empty-string",
                Flat5(0, null, "0000", null, string.Empty),
                "Flat5",
                defaults,
                Positional
            )
        );
        cases.Add(
            Ref(
                "ordered",
                Members(
                    ("beta", T("b")),
                    ("zeta", Int(2)),
                    ("aB", new VBool(true)),
                    ("alpha", Int(1)),
                    ("mid", N)
                ),
                "Ordered",
                nulls,
                OrderAndPositional
            )
        );
        cases.Add(Ref("leaf-three-levels", LeafValue(3, "n"), "Leaf", rules, OrderAndPositional));
        cases.Add(
            Ref(
                "holder-two-rows",
                Members(
                    ("flat", Flat5(1, "x", "3c00", 5, "g")),
                    ("leaf", LeafValue(null, null)),
                    (
                        "rows",
                        Items(Flat5(2, null, "0000", null, "a"), Flat5(3, "y", "bc00", 6, "b"))
                    )
                ),
                "Holder",
                nulls,
                Positional
            )
        );
        cases.Add(
            Ref(
                "pair2-adjacent-strings",
                Members(("first", T("one")), ("second", T("two"))),
                "Pair2",
                rules,
                OrderAndPositional
            )
        );
        cases.Add(Ref("wide15", Wide(15), "Wide15", rules, Positional));
        cases.Add(Ref("wide16", Wide(16), "Wide16", rules, Positional));
        cases.Add(Ref("empty", Members(), "Empty", defaults, Positional));
        cases.Add(Ref("leaf-nullables-null", LeafValue(null, null), "Leaf", nulls, Positional));
        cases.Add(
            Ref(
                "holder-empty-rows-null-leaf",
                Members(("flat", Flat5(1, "x", "3c00", 5, "g")), ("leaf", N), ("rows", Items())),
                "Holder",
                defaults,
                Positional
            )
        );
        cases.Add(
            Ref(
                "holder-leaf-present",
                Members(
                    ("flat", Flat5(1, null, "0000", null, "g")),
                    ("leaf", LeafValue(9, "n")),
                    ("rows", Items())
                ),
                "Holder",
                nulls,
                Positional
            )
        );
        var flatItems = new[] { "01", "c0", "d5183c00", "c0", "a167" }; // alpha 1, beta null, delta 1.0, epsilon null, gamma "g"
        string Array(params string[] items) =>
            Hex.Encode(new[] { (byte)(0x90 | items.Length) }) + string.Concat(items);
        var rules521 = R("OT-WIRE-521");

        cases.Add(
            b.RefuseMp(
                "ref",
                "map-form-with-names",
                FlatMap(),
                "wrong-type",
                rules521,
                Positional,
                "Flat5"
            )
        );
        cases.Add(
            b.RefuseMp(
                "ref",
                "array-short-by-one",
                Array(flatItems[..4]),
                "missing-member",
                rules521,
                Positional,
                "Flat5"
            )
        );
        cases.Add(
            b.RefuseMp("ref", "empty-array", "90", "missing-member", rules521, Positional, "Flat5")
        );
        cases.Add(
            b.RefuseMp(
                "ref",
                "array-long-by-one",
                Array([.. flatItems, "00"]),
                "unknown-member",
                rules521,
                Positional,
                "Flat5"
            )
        );
        cases.Add(
            b.RefuseMp(
                "ref",
                "array16-header-for-five",
                "dc0005" + string.Concat(flatItems),
                "non-shortest",
                R("OT-WIRE-011", "OT-WIRE-521"),
                Positional,
                "Flat5"
            )
        );
        cases.Add(
            b.RefuseMp(
                "ref",
                "nil-at-non-nullable",
                Array("c0", "c0", "d5183c00", "c0", "a167"),
                "null-not-allowed",
                rules521,
                Positional,
                "Flat5"
            )
        );
        cases.Add(
            b.RefuseMp(
                "ref",
                "str-at-int-position",
                Array("a131", "c0", "d5183c00", "c0", "a167"),
                "wrong-type",
                R("OT-WIRE-002", "OT-WIRE-521"),
                Positional,
                "Flat5"
            )
        );
        cases.Add(
            b.RefuseMp(
                "ref",
                "nested-object-short",
                Array(Array(flatItems[..4]), "c0", "90"),
                "missing-member",
                rules521,
                Positional,
                "Holder"
            )
        );
        cases.Add(
            b.RefuseMp(
                "ref",
                "nested-object-as-map",
                Array(FlatMap(), "c0", "90"),
                "wrong-type",
                rules521,
                Positional,
                "Holder"
            )
        );
        cases.Add(
            b.RefuseMp(
                "ref",
                "hole-marker-ext",
                Array("01", "c0", "d5190000", "c0", "a167"),
                "ext-mismatch",
                R("OT-WIRE-012", "OT-WIRE-521"),
                Positional,
                "Flat5"
            )
        );
        cases.Add(
            b.RefuseMp(
                "ref",
                "header-counts-more-than-remain",
                "95" + string.Concat(flatItems[..4]),
                "under-read",
                R("OT-WIRE-003", "OT-WIRE-601"),
                Positional,
                "Flat5"
            )
        );
        cases.Add(
            b.RefuseMp(
                "ref",
                "array32-header-exceeds-body",
                "ddffffffff010203",
                "under-read",
                R("OT-WIRE-601"),
                Positional,
                "Flat5"
            )
        );
        cases.Add(
            b.RefuseMp(
                "ref",
                "leaf-blocks-swapped",
                Array(
                    "a3646f63",
                    "d811" + UUID.Replace("-", string.Empty, System.StringComparison.Ordinal),
                    "c0",
                    "c0",
                    "c0",
                    "a174"
                ),
                "wrong-type",
                R("OT-WIRE-002", "OT-WIRE-521"),
                Positional,
                "Leaf"
            )
        );

        // JSON refusals
        var rules526 = R("OT-WIRE-526");
        cases.Add(
            b.RefuseJs(
                "ref",
                "json-array-of-values",
                "[7,\"x\",1,5,\"g\"]",
                "wrong-type",
                rules526,
                OrderGroup,
                "Flat5"
            )
        );
        cases.Add(
            b.RefuseJs(
                "ref",
                "json-keys-in-declaration-order",
                "{\"gamma\":\"g\",\"epsilon\":5,\"delta\":1,\"beta\":\"x\",\"alpha\":7}",
                "member-order",
                R("OT-WIRE-523", "OT-WIRE-526"),
                OrderGroup,
                "Flat5"
            )
        );
        cases.Add(
            b.RefuseJs(
                "ref",
                "json-base-keys-last",
                $"{{\"zoom\":3,\"note\":\"n\",\"title\":\"t\",\"id\":\"{UUID}\",\"kind\":\"doc\",\"createdAt\":\"{TIME}\"}}",
                "member-order",
                R("OT-WIRE-523", "OT-WIRE-526"),
                OrderGroup,
                "Leaf"
            )
        );
        cases.Add(
            b.RefuseJs(
                "ref",
                "json-unknown-member",
                "{\"alpha\":7,\"beta\":\"x\",\"delta\":1,\"epsilon\":5,\"gamma\":\"g\",\"zeta\":0}",
                "unknown-member",
                rules526,
                null,
                "Flat5"
            )
        );
        cases.Add(
            b.RefuseJs(
                "ref",
                "json-case-variant-name",
                "{\"Alpha\":7,\"beta\":\"x\",\"delta\":1,\"epsilon\":5,\"gamma\":\"g\"}",
                "unknown-member",
                rules526,
                null,
                "Flat5"
            )
        );
        cases.Add(
            b.RefuseJs(
                "ref",
                "json-missing-last-member",
                "{\"alpha\":7,\"beta\":\"x\",\"delta\":1,\"epsilon\":5}",
                "missing-member",
                R("OT-WIRE-526", "OT-WIRE-551"),
                null,
                "Flat5"
            )
        );
        cases.Add(
            b.RefuseJs(
                "ref",
                "json-duplicate-member",
                "{\"alpha\":7,\"alpha\":7,\"beta\":\"x\",\"delta\":1,\"epsilon\":5,\"gamma\":\"g\"}",
                "duplicate-key",
                R("OT-WIRE-021", "OT-WIRE-526"),
                null,
                "Flat5"
            )
        );
        cases.Add(
            b.RefuseJs(
                "ref",
                "json-escaped-member-name",
                "{\"\\u0061lpha\":7,\"beta\":\"x\",\"delta\":1,\"epsilon\":5,\"gamma\":\"g\"}",
                "escaped-name",
                R("OT-WIRE-023", "OT-WIRE-526"),
                null,
                "Flat5"
            )
        );
        cases.Add(
            b.RefuseJs(
                "ref",
                "json-null-at-non-nullable",
                "{\"alpha\":null,\"beta\":\"x\",\"delta\":1,\"epsilon\":5,\"gamma\":\"g\"}",
                "null-not-allowed",
                R("OT-WIRE-526", "OT-WIRE-550"),
                null,
                "Flat5"
            )
        );

        cases.Add(
            b.WriteRefuse(
                "ref",
                "null-in-non-nullable",
                Members(
                    ("alpha", N),
                    ("beta", N),
                    ("delta", Bits("0000")),
                    ("epsilon", N),
                    ("gamma", T("g"))
                ),
                "null-not-allowed",
                R("OT-WIRE-006", "OT-WIRE-551"),
                null,
                "Flat5"
            )
        );
    }

    private static string FlatMap()
    {
        var w = new MpWriter();
        w.MapHeader(5);
        w.Str("alpha");
        w.Int(1);
        w.Str("beta");
        w.Nil();
        w.Str("delta");
        w.Fixext(0x18, Hex.Decode("3c00"));
        w.Str("epsilon");
        w.Nil();
        w.Str("gamma");
        w.Str("g");
        return Hex.Encode(w.ToArray());
    }

    private static string ShapeMap()
    {
        var w = new MpWriter();
        w.MapHeader(2);
        w.Str("$type");
        w.Str("square");
        w.Str("side");
        w.Int(1);
        return Hex.Encode(w.ToArray());
    }

    private static VMembers Wide(int count) =>
        new([
            .. Enumerable
                .Range(0, count)
                .Select(i => new KeyValuePair<string, V>(
                    "m" + i.ToString("00", System.Globalization.CultureInfo.InvariantCulture),
                    Int(i)
                )),
        ]);

    private static void Generics(Builder b, List<Case> cases)
    {
        var rules = R("OT-WIRE-520", "OT-WIRE-522", "OT-WIRE-523", "OT-WIRE-525");
        Case G(string name, V value, string slot) =>
            b.Golden("generic", name, value, rules, Positional, slot);
        cases.Add(
            G(
                "page-int32",
                Members(("items", Items(Int(1), Int(2))), ("next", N), ("total", Int(2))),
                "Page<int32>"
            )
        );
        cases.Add(
            G(
                "page-string",
                Members(("items", Items(T("a"))), ("next", T("n")), ("total", Int(1))),
                "Page<string>"
            )
        );
        cases.Add(
            G(
                "page-of-flat5",
                Members(
                    ("items", Items(Flat5(1, null, "0000", null, "g"))),
                    ("next", N),
                    ("total", Int(1))
                ),
                "Page<Flat5>"
            )
        );
        cases.Add(
            G(
                "page-empty-items",
                Members(("items", Items()), ("next", N), ("total", Int(0))),
                "Page<int32>"
            )
        );
        cases.Add(
            b.RefuseMp(
                "generic",
                "page-int32-bytes-as-page-string",
                "93920102c002",
                "wrong-type",
                R("OT-WIRE-002", "OT-WIRE-522"),
                Positional,
                "Page<string>"
            )
        );
        cases.Add(
            b.RefuseMp(
                "generic",
                "short-array",
                "92" + "90c0",
                "missing-member",
                R("OT-WIRE-521", "OT-WIRE-522"),
                Positional,
                "Page<int32>"
            )
        );
        cases.Add(
            b.RefuseJs(
                "generic",
                "json-keys-in-declaration-order",
                "{\"total\":2,\"next\":null,\"items\":[1,2]}",
                "member-order",
                R("OT-WIRE-523", "OT-WIRE-526"),
                OrderGroup,
                "Page<int32>"
            )
        );
    }

    private static void Unions(Builder b, List<Case> cases)
    {
        var rules = R("OT-WIRE-523", "OT-WIRE-525", "OT-WIRE-530");
        VMembers Circle(int radius, string? label) =>
            Members(
                ("$type", T("circle")),
                ("label", label is null ? N : T(label)),
                ("radius", Int(radius))
            );
        VMembers Square(int side) => Members(("$type", T("square")), ("side", Int(side)));
        Case U(string name, V value, string slot) =>
            b.Golden("union", name, value, rules, Positional, slot);
        cases.Add(U("circle", Circle(5, "c"), "Shape"));
        cases.Add(U("square", Square(3), "Shape"));
        cases.Add(U("shapes-in-list", Items(Circle(1, null), Square(2)), "list<Shape>"));
        cases.Add(U("nullable-shape-null", N, "nullable<Shape>"));
        cases.Add(U("shape-in-map", Members(("a", Square(4))), "map<Shape>"));
        var r531 = R("OT-WIRE-531");
        cases.Add(b.RefuseMp("union", "empty-array", "90", "union-tag", r531, Positional, "Shape"));
        cases.Add(
            b.RefuseMp(
                "union",
                "string-tag",
                "92a6636972636c6501",
                "union-tag",
                r531,
                Positional,
                "Shape"
            )
        );
        cases.Add(
            b.RefuseMp(
                "union",
                "undeclared-tag",
                "9202" + "01",
                "union-tag",
                r531,
                Positional,
                "Shape"
            )
        );
        cases.Add(
            b.RefuseMp(
                "union",
                "case-array-short",
                "9200c0",
                "missing-member",
                R("OT-WIRE-521", "OT-WIRE-531"),
                Positional,
                "Shape"
            )
        );
        cases.Add(
            b.RefuseMp(
                "union",
                "case-array-long",
                "94" + "01" + "03" + "01" + "01",
                "unknown-member",
                R("OT-WIRE-521", "OT-WIRE-531"),
                Positional,
                "Shape"
            )
        );
        cases.Add(
            b.RefuseMp(
                "union",
                "type-tag-map-form",
                ShapeMap(),
                "wrong-type",
                r531,
                Positional,
                "Shape"
            )
        );
        cases.Add(
            b.RefuseJs(
                "union",
                "json-type-not-first",
                "{\"side\":3,\"$type\":\"square\"}",
                "union-tag",
                r531,
                null,
                "Shape"
            )
        );
        cases.Add(
            b.RefuseJs(
                "union",
                "json-type-absent",
                "{\"side\":3}",
                "union-tag",
                r531,
                null,
                "Shape"
            )
        );
        cases.Add(
            b.RefuseJs(
                "union",
                "json-undeclared-case",
                "{\"$type\":\"triangle\",\"side\":3}",
                "union-tag",
                r531,
                null,
                "Shape"
            )
        );
    }

    private static void Json(Builder b, List<Case> cases)
    {
        var rules = R("OT-WIRE-540");
        cases.Add(b.Golden("json", "null", N, rules));
        cases.Add(b.Golden("json", "boolean-true", new VBool(true), rules));
        cases.Add(b.Golden("json", "negative-integer", Int(-5), R("OT-WIRE-540", "OT-WIRE-541")));
        cases.Add(
            b.Golden(
                "json",
                "non-integral-float",
                Bits("3fe0000000000000"),
                R("OT-WIRE-540", "OT-WIRE-541")
            )
        );
        cases.Add(b.Golden("json", "string-with-escapes", T("a\"b\\c\n"), rules));
        cases.Add(
            b.Golden(
                "json",
                "mixed-array",
                Items(Int(1), T("a"), N, new VBool(true), Bits("3fe0000000000000")),
                rules
            )
        );
        cases.Add(
            b.Golden(
                "json",
                "object-integer-like-keys",
                Members(("10", Int(1)), ("9", Int(2)), ("a", Items(new VBool(false)))),
                R("OT-WIRE-540", "OT-WIRE-511"),
                KeyOrder,
                status: "decided",
                openPoint: "P4"
            )
        );
        cases.Add(
            b.Golden(
                "json",
                "object-keys-by-utf8-bytes",
                Members(("B", Int(1)), ("a", Members(("x", N))), ("\u00e9", Int(3))),
                R("OT-WIRE-540", "OT-WIRE-511"),
                KeyOrder,
                status: "decided",
                openPoint: "P4"
            )
        );

        cases.Add(
            b.RefuseMp(
                "json",
                "integral-double",
                "cb3ff0000000000000",
                "integral-double",
                R("OT-WIRE-541")
            )
        );
        cases.Add(
            b.RefuseMp(
                "json",
                "integer-above-int64",
                "cf8000000000000000",
                "range",
                R("OT-WIRE-541")
            )
        );
        cases.Add(
            b.RefuseMp(
                "json",
                "nan",
                "cb7ff8000000000000",
                "non-finite",
                R("OT-WIRE-540", "OT-WIRE-201")
            )
        );
        cases.Add(b.RefuseMp("json", "bin", "c40100", "wrong-type", R("OT-WIRE-541")));
        cases.Add(
            b.RefuseMp(
                "json",
                "duplicate-key-msgpack",
                "82a16101a16102",
                "duplicate-key",
                R("OT-WIRE-021", "OT-WIRE-540")
            )
        );
        cases.Add(
            b.RefuseMp(
                "json",
                "unsorted-key-msgpack",
                "82a16201a16102",
                "unsorted-key",
                R("OT-WIRE-540"),
                KeyOrder,
                null,
                "decided",
                "P4"
            )
        );
        cases.Add(
            b.RefuseMp(
                "json",
                "depth-65",
                string.Concat(Enumerable.Repeat("91", 64)) + "90",
                "depth",
                R("OT-WIRE-600")
            )
        );
        cases.Add(
            b.RefuseJs(
                "json",
                "non-canonical-float-text",
                "1.50",
                "non-canonical-text",
                R("OT-WIRE-540")
            )
        );
        cases.Add(
            b.RefuseJs(
                "json",
                "unsorted-key-json",
                "{\"b\":1,\"a\":2}",
                "unsorted-key",
                R("OT-WIRE-540"),
                KeyOrder,
                null,
                "decided",
                "P4"
            )
        );
        cases.Add(
            b.RefuseJs(
                "json",
                "duplicate-key-json",
                "{\"a\":1,\"a\":2}",
                "duplicate-key",
                R("OT-WIRE-021", "OT-WIRE-540")
            )
        );

        cases.Add(
            b.WriteRefuse(
                "json",
                "integral-double",
                Bits("3ff0000000000000"),
                "integral-double",
                R("OT-WIRE-006", "OT-WIRE-541")
            )
        );
        cases.Add(
            b.WriteRefuse(
                "json",
                "nan",
                Bits("7ff8000000000000"),
                "non-finite",
                R("OT-WIRE-006", "OT-WIRE-540")
            )
        );
    }

    /// <summary>
    /// The gaps the two implementations found in the JSON side of objects, unions and trees: points P25 (a whole number
    /// of 2^63 or more has no round trip), P26 (the tag of a union) and P27 (member names, separators).
    /// </summary>
    private static void JsonGaps(Builder b, List<Case> cases)
    {
        const string flat = "Flat5";
        const string tail = ":7,\"beta\":\"x\",\"delta\":1,\"epsilon\":5,\"gamma\":\"g\"}";
        var names = R("OT-WIRE-023", "OT-WIRE-027", "OT-WIRE-526");
        void Name(string id, string nameText, string reason, string[] rules) =>
            cases.Add(
                b.RefuseJs("ref", id, "{\"" + nameText + "\"" + tail, reason, rules, null, flat)
            );
        Name("json-escaped-name-canonical-newline", "al\\npha", "escaped-name", names);
        Name("json-escaped-name-solidus", "al\\/pha", "escaped-name", names);
        Name("json-escaped-name-quote", "al\\\"pha", "escaped-name", names);
        Name("json-escaped-name-in-the-middle", "al\\u0070ha", "escaped-name", names);
        Name("json-escaped-name-uppercase-hex", "\\u0041lpha", "escaped-name", names);
        Name("json-escaped-name-lone-surrogate", "\\ud800", "escaped-name", names);
        Name("json-malformed-escape-in-name", "al\\xpha", "syntax", names);
        Name("json-short-unicode-escape-in-name", "al\\u12pha", "syntax", names);
        var syntax = R("OT-WIRE-020", "OT-WIRE-526");
        cases.Add(
            b.RefuseJs("ref", "json-name-is-a-number", "{1" + tail, "syntax", syntax, null, flat)
        );
        cases.Add(
            b.RefuseJs("ref", "json-name-is-null", "{null" + tail, "syntax", syntax, null, flat)
        );
        cases.Add(
            b.RefuseJs(
                "ref",
                "json-name-is-not-quoted",
                "{alpha" + tail,
                "syntax",
                syntax,
                null,
                flat
            )
        );
        cases.Add(
            b.RefuseJs(
                "ref",
                "json-trailing-comma",
                "{\"alpha\":7,\"beta\":\"x\",\"delta\":1,\"epsilon\":5,\"gamma\":\"g\",}",
                "syntax",
                syntax,
                null,
                flat
            )
        );

        // P26: the tag of a union is a string slot named $type, and its value is a case id (OT-WIRE-527, 531)
        var tag = R("OT-WIRE-007", "OT-WIRE-531");
        void Tag(string id, string text, string reason, string[] rules) =>
            cases.Add(b.RefuseJs("union", id, text, reason, rules, null, "Shape"));
        Tag("json-type-is-a-number", "{\"$type\":1,\"side\":3}", "wrong-type", tag);
        Tag("json-type-is-true", "{\"$type\":true,\"side\":3}", "wrong-type", tag);
        Tag("json-type-is-an-array", "{\"$type\":[\"square\"],\"side\":3}", "wrong-type", tag);
        Tag("json-type-is-an-object", "{\"$type\":{},\"side\":3}", "wrong-type", tag);
        Tag("json-type-is-null", "{\"$type\":null,\"side\":3}", "null-not-allowed", tag);
        Tag(
            "json-type-is-not-a-case-id",
            "{\"$type\":\"Square\",\"side\":3}",
            "union-tag",
            R("OT-WIRE-527", "OT-WIRE-531")
        );
        Tag(
            "json-type-is-empty",
            "{\"$type\":\"\",\"side\":3}",
            "union-tag",
            R("OT-WIRE-527", "OT-WIRE-531")
        );
        Tag("json-empty-object", "{}", "union-tag", R("OT-WIRE-531"));
        Tag(
            "json-first-key-escaped",
            "{\"\\u0024type\":\"square\",\"side\":3}",
            "escaped-name",
            R("OT-WIRE-023", "OT-WIRE-531")
        );
        Tag(
            "json-first-key-is-a-number",
            "{1:\"square\"}",
            "syntax",
            R("OT-WIRE-020", "OT-WIRE-531")
        );
        Tag(
            "json-second-type-key",
            "{\"$type\":\"square\",\"$type\":\"square\",\"side\":3}",
            "unknown-member",
            R("OT-WIRE-526", "OT-WIRE-531")
        );

        // P25: a whole number of 2^63 or more has plain-digit text up to 1e21 that no reader takes for a float
        var range = R("OT-WIRE-541");
        void Read(string id, string text, string reason, string[] rules) =>
            cases.Add(b.RefuseJs("json", id, text, reason, rules));
        Read("integer-above-int64-json", "9223372036854775808", "range", range);
        Read("integer-below-int64-json", "-9223372036854775809", "range", range);
        Read("integer-above-int64-in-array-json", "[1,9223372036854775808]", "range", range);
        Read(
            "integer-too-long-json",
            "100000000000000000000",
            "too-long",
            R("OT-WIRE-103", "OT-WIRE-541")
        );
        // P25: a reader refuses the numbers a writer refuses (OT-WIRE-542, OT-WIRE-001): a whole binary64 of 2^63 or more
        var whole = R("OT-WIRE-541", "OT-WIRE-542");
        Read("whole-1e21-json", "1e+21", "range", whole);
        Read("whole-minus-1e21-json", "-1e+21", "range", whole);
        Read("whole-largest-finite-json", "1.7976931348623157e+308", "range", whole);
        void ReadMp(string id, string hex, string reason) =>
            cases.Add(b.RefuseMp("json", id, hex, reason, whole));
        ReadMp("whole-2-pow-63-msgpack", "cb43e0000000000000", "range");
        ReadMp("whole-minus-2-pow-63-msgpack", "cbc3e0000000000000", "integral-double");
        ReadMp("whole-below-minus-2-pow-63-msgpack", "cbc3e0000000000001", "range");
        ReadMp("whole-1e20-msgpack", "cb4415af1d78b58c40", "range");
        ReadMp("whole-1e21-msgpack", "cb444b1ae4d6e2ef50", "range");
        ReadMp("whole-largest-finite-msgpack", "cb7fefffffffffffff", "range");
        Read("trailing-comma-array-json", "[1,]", "syntax", syntax);
        Read("trailing-comma-object-json", "{\"a\":1,}", "syntax", syntax);
        Read("name-is-a-number-json", "{1:2}", "syntax", R("OT-WIRE-512", "OT-WIRE-020"));
        Read("name-is-not-quoted-json", "{a:1}", "syntax", R("OT-WIRE-512", "OT-WIRE-020"));
        cases.Add(
            b.Golden(
                "json",
                "largest-non-integral-float",
                Bits("432fffffffffffff"),
                R("OT-WIRE-540", "OT-WIRE-541", "OT-WIRE-542")
            )
        );
        var write = R("OT-WIRE-006", "OT-WIRE-542");
        void Refuse(string id, V value, string reason) =>
            cases.Add(b.WriteRefuse("json", id, value, reason, write));
        Refuse("integral-just-below-2-pow-63", Bits("43dfffffffffffff"), "integral-double");
        Refuse("integral-minus-2-pow-63", Bits("c3e0000000000000"), "integral-double");
        Refuse("integral-2-pow-63", Bits("43e0000000000000"), "range");
        Refuse("integral-below-minus-2-pow-63", Bits("c3e0000000000001"), "range");
        Refuse("integral-1e20-plain-digit-text", Bits("4415af1d78b58c40"), "range");
        Refuse("integral-1e21-first-exponent-text", Bits("444b1ae4d6e2ef50"), "range");
        Refuse("integral-largest-finite", Bits("7fefffffffffffff"), "range");
        Refuse("integral-in-array", Items(Int(1), Bits("43e0000000000000")), "range");
    }

    private static void Nullables(Builder b, List<Case> cases)
    {
        cases.Add(b.Golden("nullable", "int32-null", N, R("OT-WIRE-550"), slot: "nullable<int32>"));
        cases.Add(
            b.Golden("nullable", "int32-present", Int(5), R("OT-WIRE-550"), slot: "nullable<int32>")
        );
        cases.Add(
            b.Golden(
                "nullable",
                "empty-list-is-not-null",
                Items(),
                R("OT-WIRE-550", "OT-WIRE-552"),
                slot: "nullable<list<int32>>"
            )
        );
        cases.Add(b.Golden("nullable", "level-null", N, R("OT-WIRE-550"), slot: "nullable<Level>"));
        cases.Add(
            b.RefuseMp(
                "nullable",
                "str-for-int32",
                "a131",
                "wrong-type",
                R("OT-WIRE-002", "OT-WIRE-550"),
                slot: "nullable<int32>"
            )
        );
        cases.Add(
            b.RefuseJs(
                "nullable",
                "quoted-int32",
                "\"1\"",
                "wrong-type",
                R("OT-WIRE-002", "OT-WIRE-550"),
                slot: "nullable<int32>"
            )
        );
        cases.Add(
            b.RefuseJs(
                "nullable",
                "absent-nullable-member",
                "{\"beta\":\"b\",\"zeta\":2,\"aB\":true,\"alpha\":1}",
                "missing-member",
                R("OT-WIRE-551"),
                slot: "Ordered"
            )
        );
        cases.Add(
            b.RefuseMp(
                "nullable",
                "absent-nullable-item",
                "94a16202c301",
                "missing-member",
                R("OT-WIRE-551"),
                Positional,
                "Ordered"
            )
        );
    }
}
