// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using OpenTransport.Validation;

namespace CatalogCheck;

/// <summary>
/// Turns a case of <c>vectors/generator-diagnostics.json</c> (types without an entry kind, positions or tags)
/// into a whole catalog, so that the catalog check can be held to the same diagnostics as a generator.
/// </summary>
internal static class DiagnosticsAdapter
{
    /// <summary>The catalog text of a diagnostics case: the case's types with every missing piece supplied.</summary>
    public static string ToCatalog(JsonElement diagnostic)
    {
        var types = JsonNode.Parse(diagnostic.GetProperty("types"u8).GetRawText())!.AsArray();
        var objects = types
            .Select(t => t!.AsObject())
            .Where(t => t["cases"] is null && t["underlying"] is null)
            .ToDictionary(t => (string)t["name"]!, StringComparer.Ordinal);
        var parents = types
            .Select(t => (string?)t!["parent"])
            .Where(p => p is not null)
            .ToHashSet(StringComparer.Ordinal);
        foreach (var type in types.Select(t => t!.AsObject()))
        {
            if (parents.Contains((string)type["name"]!))
            {
                type["abstract"] = true; // a type named as a parent is abstract (OT-CAT-021)
            }

            if (type["entry"] is null)
            {
                type["entry"] = type["cases"] is null ? "object" : "union";
            }

            if ((string)type["entry"]! == "object")
            {
                FillPositions(type, objects);
            }
            else if ((string)type["entry"]! == "union")
            {
                FillTags(type);
            }
        }

        var catalog = new JsonObject
        {
            ["format"] = "1.0",
            ["info"] = new JsonObject { ["title"] = "Diagnostics", ["version"] = "1.0" },
            ["types"] = types.DeepClone(),
            ["services"] = new JsonArray(),
        };
        return catalog.ToJsonString();
    }

    private static void FillPositions(JsonObject type, Dictionary<string, JsonObject> objects)
    {
        var chain = new List<JsonObject>();
        JsonObject? current = type;
        while (current is not null && chain.Count <= objects.Count)
        {
            chain.Insert(0, current);
            var parentName = (string?)current["parent"];
            current =
                parentName is not null && objects.TryGetValue(parentName, out var next)
                    ? next
                    : null;
        }

        var levels = chain
            .Select(level =>
                (IReadOnlyList<(string, int?)>)
                    [
                        .. level["members"]!
                            .AsArray()
                            .Select(m => ((string)m!["name"]!, (int?)m["order"])),
                    ]
            )
            .ToList();
        var ranked = MemberOrder.Rank(levels).ToList();
        var ownLevel = chain.Count - 1;
        var members = type["members"]!.AsArray();
        for (var i = 0; i < members.Count; i++)
        {
            members[i]!["position"] ??= ranked.IndexOf((ownLevel, i));
        }
    }

    private static void FillTags(JsonObject type)
    {
        var cases = type["cases"]!.AsArray();
        var byRank = cases
            .Select(c => (string)c!["id"]!)
            .OrderBy(id => id, Comparer<string>.Create(MemberOrder.CompareBytes))
            .ToList();
        foreach (var c in cases)
        {
            c!["tag"] ??= byRank.IndexOf((string)c["id"]!);
        }
    }
}
