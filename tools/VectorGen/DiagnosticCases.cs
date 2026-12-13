// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace VectorGen;

/// <summary>generator-diagnostics.json: what a generator or a catalog reader refuses when it builds a catalog (OT-WIRE-523, 524, 527; a union case id follows OT-WIRE-527).</summary>
internal static class DiagnosticCases
{
    /// <summary>One case: a type list, the diagnostic expected (null when the catalog is accepted) and, for an accepted one, the positions.</summary>
    internal sealed record Diagnostic(
        string Id,
        string[] Rules,
        string? Expected,
        IReadOnlyList<TypeDef> Types,
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, int>>? DeclaredPositions = null,
        string? PositionsOf = null
    );

    private static ObjectDef Obj(string name, string? parent, params Member[] members) =>
        new(name, parent, [], members);

    private static Member M(string name, int? order = null) => new(name, "int32", order);

    private static Member MT(string name, string type) => new(name, type, null);

    private static UnionDef Union(string name, params string[] ids) =>
        new(name, [.. ids.Select(id => new UnionCase(id, "A"))]);

    private static readonly string[] Order = ["OT-WIRE-523"];
    private static readonly string[] Names = ["OT-WIRE-527"];
    private static readonly string[] Position = ["OT-WIRE-524"];
    private static readonly string[] Both = ["OT-WIRE-523", "OT-WIRE-524"];
    private static readonly string[] MapKey = ["OT-WIRE-514"];

    public static readonly IReadOnlyList<Diagnostic> All =
    [
        new(
            "duplicate-order.same-level",
            Order,
            "duplicate-order",
            [Obj("A", null, M("a", 1), M("b", 1))]
        ),
        new(
            "duplicate-order.three-members",
            Order,
            "duplicate-order",
            [Obj("A", null, M("a", 1), M("b", 2), M("c", 1))]
        ),
        new("negative-order.minus-one", Order, "negative-order", [Obj("A", null, M("a", -1))]),
        new(
            "duplicate-member-name.same-level",
            Order,
            "duplicate-member-name",
            [Obj("A", null, M("a"), M("a"))]
        ),
        new(
            "duplicate-member-name.hiding-base-member",
            Order,
            "duplicate-member-name",
            [Obj("A", null, M("a")), Obj("B", "A", M("a"))]
        ),
        new(
            "duplicate-member-name.grandparent",
            Order,
            "duplicate-member-name",
            [Obj("A", null, M("a")), Obj("B", "A", M("b")), Obj("C", "B", M("a"))]
        ),
        new(
            "invalid-member-name.uppercase-first-letter",
            Names,
            "invalid-member-name",
            [Obj("A", null, M("Alpha"))]
        ),
        new(
            "invalid-member-name.non-ascii",
            Names,
            "invalid-member-name",
            [Obj("A", null, M("élan"))]
        ),
        new(
            "invalid-member-name.underscore",
            Names,
            "invalid-member-name",
            [Obj("A", null, M("a_b"))]
        ),
        new(
            "invalid-member-name.leading-digit",
            Names,
            "invalid-member-name",
            [Obj("A", null, M("1a"))]
        ),
        new(
            "invalid-case-id.uppercase-first-letter",
            Names,
            "invalid-case-id",
            [Obj("A", null, M("a")), Union("U", "circle", "Square")]
        ),
        new(
            "invalid-case-id.non-ascii",
            Names,
            "invalid-case-id",
            [Obj("A", null, M("a")), Union("U", "\u00e9lan")]
        ),
        new(
            "invalid-case-id.underscore",
            Names,
            "invalid-case-id",
            [Obj("A", null, M("a")), Union("U", "a_b")]
        ),
        new(
            "invalid-case-id.leading-digit",
            Names,
            "invalid-case-id",
            [Obj("A", null, M("a")), Union("U", "1a")]
        ),
        new(
            "invalid-case-id.empty",
            Names,
            "invalid-case-id",
            [Obj("A", null, M("a")), Union("U", "")]
        ),
        new(
            "invalid-position.catalog-positions-differ-from-ranks",
            Position,
            "invalid-position",
            [Obj("A", null, M("a"), M("b"))],
            new Dictionary<string, IReadOnlyDictionary<string, int>>
            {
                ["A"] = new Dictionary<string, int> { ["a"] = 1, ["b"] = 0 },
            }
        ),
        new(
            "invalid-position.positions-leave-a-gap",
            Position,
            "invalid-position",
            [Obj("A", null, M("a"), M("b"))],
            new Dictionary<string, IReadOnlyDictionary<string, int>>
            {
                ["A"] = new Dictionary<string, int> { ["a"] = 0, ["b"] = 2 },
            }
        ),
        new(
            "accept.skipped-and-partial-orders",
            Both,
            null,
            [Obj("Sparse", null, M("z"), M("c", 3), M("b"), M("a", 1))],
            null,
            "Sparse"
        ),
        new(
            "accept.same-order-at-different-levels",
            Both,
            null,
            [Obj("A", null, M("x", 1)), Obj("B", "A", M("y", 1))],
            null,
            "B"
        ),
        new(
            "accept.order-is-a-sort-key-not-an-index",
            Both,
            null,
            [Obj("A", null, M("only", 5))],
            null,
            "A"
        ),
        new(
            "accept.names-by-bytes-not-by-case",
            Both,
            null,
            [Obj("A", null, M("alpha"), M("aB"), M("ab"), M("b"))],
            null,
            "A"
        ),
        new(
            "invalid-map-key.integer",
            MapKey,
            "invalid-map-key",
            [Obj("A", null, MT("a", "map<int32,string>"))]
        ),
        new(
            "invalid-map-key.bytes",
            MapKey,
            "invalid-map-key",
            [Obj("A", null, MT("a", "map<bytes,string>"))]
        ),
        new(
            "invalid-map-key.json",
            MapKey,
            "invalid-map-key",
            [Obj("A", null, MT("a", "map<json,string>"))]
        ),
        new(
            "invalid-map-key.nullable-uuid",
            MapKey,
            "invalid-map-key",
            [Obj("A", null, MT("a", "map<nullable<uuid>,int32>"))]
        ),
        new(
            "invalid-map-key.list",
            MapKey,
            "invalid-map-key",
            [Obj("A", null, MT("a", "map<list<string>,int32>"))]
        ),
        new(
            "invalid-map-key.object-type",
            MapKey,
            "invalid-map-key",
            [Obj("A", null, M("a")), Obj("B", null, MT("b", "map<A,int32>"))]
        ),
        new(
            "invalid-map-key.inside-a-list",
            MapKey,
            "invalid-map-key",
            [Obj("A", null, MT("a", "list<map<datetime,string>>"))]
        ),
        new(
            "invalid-map-key.inside-a-map-value",
            MapKey,
            "invalid-map-key",
            [Obj("A", null, MT("a", "map<uuid,map<int64,string>>"))]
        ),
        new(
            "invalid-map-key.type-parameter",
            MapKey,
            "invalid-map-key",
            [new ObjectDef("Page", null, ["T"], [MT("byKey", "map<T,int32>")])]
        ),
        new(
            "invalid-map-key.type-parameter-closed-with-uuid",
            MapKey,
            "invalid-map-key",
            [
                new ObjectDef("Page", null, ["T"], [MT("byKey", "map<T,int32>")]),
                Obj("A", null, MT("page", "Page<uuid>")),
            ]
        ),
        new(
            "invalid-map-key.closed-generic",
            MapKey,
            "invalid-map-key",
            [
                new ObjectDef("Page", null, ["T"], [MT("item", "T")]),
                Obj("A", null, MT("a", "map<Page<string>,int32>")),
            ]
        ),
        new(
            "accept.type-parameter-as-a-map-value",
            MapKey,
            null,
            [
                new ObjectDef("Page", null, ["T"], [MT("byId", "map<uuid,T>")]),
                Obj("A", null, MT("page", "Page<uuid>")),
            ],
            null,
            "A"
        ),
        new(
            "accept.map-keys-string-and-uuid",
            MapKey,
            null,
            [
                Obj(
                    "A",
                    null,
                    MT("byName", "map<int32>"),
                    MT("byId", "map<uuid,int32>"),
                    MT("nested", "map<uuid,map<uuid,string>>"),
                    MT("listed", "list<map<uuid,string>>")
                ),
            ],
            null,
            "A"
        ),
    ];

    /// <summary>Checks every case against the reference implementation of the rules; returns the problems.</summary>
    public static List<string> Verify()
    {
        var problems = new List<string>();
        foreach (var d in All)
        {
            var actual = Catalog.Diagnose(d.Types, d.DeclaredPositions);
            if (actual != d.Expected)
            {
                problems.Add(
                    $"{d.Id}: expected {d.Expected ?? "accept"}, the reference says {actual ?? "accept"}"
                );
            }
        }

        return problems;
    }

    public static string Render()
    {
        using var stream = new MemoryStream();
        using (var w = CaseJson.Writer(stream))
        {
            w.WriteStartObject();
            w.WriteString("$schema", "./generator-diagnostics.schema.json");
            w.WriteString("spec", "opentransport-generator-diagnostics/1");
            w.WriteString("file", "generator-diagnostics.json");
            w.WriteStartArray("cases");
            foreach (var d in All)
            {
                w.WriteStartObject();
                w.WriteString("id", d.Id);
                w.WriteString("expect", d.Expected is null ? "accept" : "refuse");
                w.WriteStartArray("rules");
                foreach (var rule in d.Rules)
                {
                    w.WriteStringValue(rule);
                }

                w.WriteEndArray();
                if (d.Expected is not null)
                {
                    w.WriteString("diagnostic", d.Expected);
                }

                w.WriteStartArray("types");
                foreach (var type in d.Types)
                {
                    if (type is UnionDef union)
                    {
                        WriteUnion(w, union);
                    }
                    else
                    {
                        WriteType(w, (ObjectDef)type, d.DeclaredPositions);
                    }
                }

                w.WriteEndArray();
                if (d.PositionsOf is { } name)
                {
                    var catalog = new Catalog(d.Types);
                    w.WriteString("positionsOf", name);
                    w.WriteStartArray("positions");
                    foreach (var member in catalog.MemberOrder((ObjectDef)catalog.Find(name), []))
                    {
                        w.WriteStringValue(member.Name);
                    }

                    w.WriteEndArray();
                }

                w.WriteEndObject();
            }

            w.WriteEndArray();
            w.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray()) + "\n";
    }

    private static void WriteUnion(Utf8JsonWriter w, UnionDef union)
    {
        w.WriteStartObject();
        w.WriteString("name", union.Name);
        w.WriteString("entry", "union");
        w.WriteStartArray("cases");
        foreach (var unionCase in union.Cases)
        {
            w.WriteStartObject();
            w.WriteString("id", unionCase.Id);
            w.WriteString("type", unionCase.Type);
            w.WriteEndObject();
        }

        w.WriteEndArray();
        w.WriteEndObject();
    }

    private static void WriteType(
        Utf8JsonWriter w,
        ObjectDef type,
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, int>>? declared
    )
    {
        w.WriteStartObject();
        w.WriteString("name", type.Name);
        if (type.Base is not null)
        {
            w.WriteString("parent", type.Base);
        }

        if (type.Parameters.Count > 0)
        {
            w.WriteStartArray("parameters");
            foreach (var parameter in type.Parameters)
            {
                w.WriteStringValue(parameter);
            }

            w.WriteEndArray();
        }

        w.WriteStartArray("members");
        foreach (var member in type.Members)
        {
            w.WriteStartObject();
            w.WriteString("name", member.Name);
            w.WriteString("type", member.Type);
            if (member.Order is { } order)
            {
                w.WriteNumber("order", order);
            }

            if (declared is not null && declared.TryGetValue(type.Name, out var positions))
            {
                w.WriteNumber("position", positions[member.Name]);
            }

            w.WriteEndObject();
        }

        w.WriteEndArray();
        w.WriteEndObject();
    }
}
