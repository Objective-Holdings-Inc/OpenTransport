// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace CatalogCheck;

/// <summary>
/// Compares the stand-in fixture of the object vectors (<c>vectors/fixture.opentransport.json</c>) with its
/// catalog form: the same types, members, orders, positions, enum values and union cases. The only difference
/// that may remain is the form the catalog needs: an enum value is a JSON number there and text in the stand-in, and the catalog marks a type that is named as a parent <c>abstract</c> (OT-CAT-021) and derives every case from its union (OT-CAT-040), which the stand-in has no key for.
/// </summary>
internal static class FixtureParity
{
    /// <summary>The differences, empty when both files describe the same types.</summary>
    public static IReadOnlyList<string> Compare(string legacyText, string catalogText)
    {
        var legacy = Describe(legacyText);
        var catalog = Describe(catalogText);
        var differences = new List<string>();
        foreach (
            var name in legacy
                .Keys.Except(catalog.Keys, StringComparer.Ordinal)
                .Order(StringComparer.Ordinal)
        )
        {
            differences.Add($"the type '{name}' of the fixture is missing here");
        }

        foreach (
            var name in catalog
                .Keys.Except(legacy.Keys, StringComparer.Ordinal)
                .Order(StringComparer.Ordinal)
        )
        {
            differences.Add($"the type '{name}' is not in the fixture");
        }

        foreach (
            var name in legacy
                .Keys.Intersect(catalog.Keys, StringComparer.Ordinal)
                .Order(StringComparer.Ordinal)
        )
        {
            if (legacy[name] != catalog[name])
            {
                differences.Add(
                    $"the type '{name}' differs from the fixture: '{legacy[name]}' against '{catalog[name]}'"
                );
            }
        }

        return differences;
    }

    /// <summary>One line per type: everything the object vectors read of it, in a fixed order.</summary>
    private static SortedDictionary<string, string> Describe(string text)
    {
        var result = new SortedDictionary<string, string>(StringComparer.Ordinal);
        var entries = JsonNode.Parse(text)!["types"]!.AsArray().Select(t => t!.AsObject()).ToList();
        var unions = entries
            .Where(t => (string)t["entry"]! == "union")
            .Select(t => (string)t["name"]!)
            .ToHashSet(StringComparer.Ordinal);
        foreach (var entry in entries)
        {
            var name = (string)entry["name"]!;
            result[name] = (string)entry["entry"]! switch
            {
                "object" => DescribeObject(entry, unions),
                "enum" => DescribeEnum(entry),
                _ => DescribeUnion(entry),
            };
        }

        return result;
    }

    private static string DescribeObject(JsonObject entry, HashSet<string> unions)
    {
        var members = entry["members"]!
            .AsArray()
            .Select(m =>
                $"{(string)m!["name"]!}:{(string)m["type"]!}:{m["order"]?.ToString()}:{(int)m["position"]!}"
            )
            .Order(StringComparer.Ordinal);
        var parameters = string.Join(
            ",",
            (entry["parameters"]?.AsArray() ?? []).Select(p => (string)p!)
        );
        var parent = (string?)entry["parent"];
        if (parent is not null && unions.Contains(parent))
        {
            parent = null; // the catalog form derives a case from its union, which the stand-in has no key for
        }

        return $"object parent={parent} parameters=[{parameters}] members=[{string.Join(";", members)}]";
    }

    private static string DescribeEnum(JsonObject entry)
    {
        var members = entry["members"]!
            .AsArray()
            .Select(m => $"{(string)m!["name"]!}={ValueText(m["value"]!)}")
            .Order(StringComparer.Ordinal);
        return $"enum underlying={(string)entry["underlying"]!} flags={(entry["flags"] is not null).ToString()} members=[{string.Join(";", members)}]";
    }

    private static string DescribeUnion(JsonObject entry)
    {
        var cases = entry["cases"]!
            .AsArray()
            .Select(c => $"{(string)c!["id"]!}:{(string)c["type"]!}:{(int)c["tag"]!}")
            .Order(StringComparer.Ordinal);
        return $"union cases=[{string.Join(";", cases)}]";
    }

    /// <summary>The integer of an enum value, whether the file writes it as a number or as text.</summary>
    private static string ValueText(JsonNode value) =>
        BigInteger
            .Parse(
                value is JsonValue v && v.TryGetValue<string>(out var text)
                    ? text
                    : value.ToJsonString(),
                CultureInfo.InvariantCulture
            )
            .ToString(CultureInfo.InvariantCulture);
}
