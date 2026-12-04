using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;

namespace OpenTransport.Validation;

/// <summary>
/// Rules of a merged document: no duplicate DTO names with different shapes, every in-document
/// <c>$ref</c> resolves, and no dangling sub-path section. Also OT-CAT-090 (merge of catalogs) and
/// OT-CAT-100 (drift within a major).
/// </summary>
public static class MergedDocumentRules
{
    /// <summary>
    /// Checks a single merged OpenAPI 3.2 document (the output of a merge tool) for duplicate DTO
    /// names with different shapes, unresolved <c>$ref</c>s, and dangling sub-path sections.
    /// </summary>
    public static IReadOnlyList<Finding> CheckMergedOpenApi(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var findings = new List<Finding>();
        JsonObject document;
        try
        {
            document = JsonNode.Parse(text)!.AsObject();
        }
        catch (Exception e) when (e is System.Text.Json.JsonException or InvalidOperationException)
        {
            return [new Finding("schema", string.Empty, $"not JSON: {e.Message} (OT-OAS-001)")];
        }

        CheckDuplicateDtoShapes(document, findings);
        CheckRefs(document, findings);
        CheckDanglingSections(document, findings);
        return
        [
            .. findings
                .OrderBy(f => f.Path, StringComparer.Ordinal)
                .ThenBy(f => f.Code, StringComparer.Ordinal)
                .ThenBy(f => f.Message, StringComparer.Ordinal),
        ];
    }

    /// <summary>
    /// OT-CAT-090: the fragments have the same format; a type name that occurs in two fragments has
    /// identical content; two fragments do not declare the same service id or composed path unless
    /// the services are identical.
    /// </summary>
    public static IReadOnlyList<Finding> CheckCatalogMerge(IReadOnlyList<string> fragments)
    {
        ArgumentNullException.ThrowIfNull(fragments);
        if (fragments.Count == 0)
        {
            return [];
        }

        var findings = new List<Finding>();
        var parsed = new List<JsonObject>();
        foreach (var fragment in fragments)
        {
            parsed.Add(JsonNode.Parse(fragment)!.AsObject());
        }

        var format = (string?)parsed[0]["format"];
        for (var i = 1; i < parsed.Count; i++)
        {
            var other = (string?)parsed[i]["format"];
            if (other != format)
            {
                findings.Add(
                    new Finding(
                        "merge-format",
                        "/format",
                        $"fragment {i.ToString(CultureInfo.InvariantCulture)} has format '{other}' and fragment 0 has '{format}' (OT-CAT-090)"
                    )
                );
            }
        }

        var types = new Dictionary<string, (int Index, string Json)>(StringComparer.Ordinal);
        for (var i = 0; i < parsed.Count; i++)
        {
            var array = parsed[i]["types"]?.AsArray();
            if (array is null)
            {
                continue;
            }

            foreach (var entry in array)
            {
                if (entry is not JsonObject type)
                {
                    continue;
                }

                var name = (string?)type["name"];
                if (name is null)
                {
                    continue;
                }

                var json = type.ToJsonString();
                if (types.TryGetValue(name, out var previous) && previous.Json != json)
                {
                    findings.Add(
                        new Finding(
                            "merge-type-conflict",
                            "/types",
                            $"type '{name}' in fragment {i.ToString(CultureInfo.InvariantCulture)} differs from fragment {previous.Index.ToString(CultureInfo.InvariantCulture)} (OT-CAT-090)"
                        )
                    );
                }
                else
                {
                    types.TryAdd(name, (i, json));
                }
            }
        }

        var services = new Dictionary<string, (int Index, string Json)>(StringComparer.Ordinal);
        var paths = new Dictionary<string, (int Index, string Service)>(StringComparer.Ordinal);
        for (var i = 0; i < parsed.Count; i++)
        {
            var array = parsed[i]["services"]?.AsArray();
            if (array is null)
            {
                continue;
            }

            foreach (var entry in array)
            {
                if (entry is not JsonObject service)
                {
                    continue;
                }

                var id = (string?)service["id"];
                if (id is null)
                {
                    continue;
                }

                var json = service.ToJsonString();
                if (services.TryGetValue(id, out var previous) && previous.Json != json)
                {
                    findings.Add(
                        new Finding(
                            "merge-service-conflict",
                            "/services",
                            $"service '{id}' in fragment {i.ToString(CultureInfo.InvariantCulture)} differs from fragment {previous.Index.ToString(CultureInfo.InvariantCulture)} (OT-CAT-090)"
                        )
                    );
                }
                else
                {
                    services.TryAdd(id, (i, json));
                }

                foreach (var composed in ComposedPaths(service))
                {
                    if (paths.TryGetValue(composed, out var owner) && owner.Service != id)
                    {
                        findings.Add(
                            new Finding(
                                "merge-path-conflict",
                                "/services",
                                $"composed path '{composed}' of service '{id}' in fragment {i.ToString(CultureInfo.InvariantCulture)} is already used by '{owner.Service}' (OT-CAT-090)"
                            )
                        );
                    }
                    else
                    {
                        paths.TryAdd(composed, (i, id));
                    }
                }
            }
        }

        return
        [
            .. findings
                .OrderBy(f => f.Path, StringComparer.Ordinal)
                .ThenBy(f => f.Code, StringComparer.Ordinal)
                .ThenBy(f => f.Message, StringComparer.Ordinal),
        ];
    }

    /// <summary>
    /// OT-CAT-100: within a major of <c>info.version</c>, existing members, enum values, union cases and
    /// operation signatures MUST NOT change, and nothing is removed.
    /// </summary>
    public static IReadOnlyList<Finding> CheckCatalogDrift(string previous, string current)
    {
        ArgumentNullException.ThrowIfNull(previous);
        ArgumentNullException.ThrowIfNull(current);
        var older = JsonNode.Parse(previous)!.AsObject();
        var newer = JsonNode.Parse(current)!.AsObject();
        var findings = new List<Finding>();
        var oldMajor = Major((string?)older["info"]?["version"]);
        var newMajor = Major((string?)newer["info"]?["version"]);
        if (oldMajor is null || newMajor is null || oldMajor != newMajor)
        {
            return findings;
        }

        CheckTypesNotRemovedOrChanged(older, newer, findings);
        CheckServicesNotRemovedOrChanged(older, newer, findings);
        return
        [
            .. findings
                .OrderBy(f => f.Path, StringComparer.Ordinal)
                .ThenBy(f => f.Code, StringComparer.Ordinal)
                .ThenBy(f => f.Message, StringComparer.Ordinal),
        ];
    }

    private static void CheckDuplicateDtoShapes(JsonObject document, List<Finding> findings)
    {
        if (document["components"]?["schemas"] is not JsonObject schemas)
        {
            return;
        }

        var byName = new Dictionary<string, (string Pointer, string Shape)>(StringComparer.Ordinal);
        foreach (var (name, schema) in schemas)
        {
            var pointer = "/components/schemas/" + CatalogChecker.Escape(name);
            var shape = ShapeOf(schema);
            var key = name;
            if (schema is JsonObject obj && obj["title"] is JsonValue title)
            {
                key = title.GetValue<string>();
            }

            if (byName.TryGetValue(key, out var previous) && previous.Shape != shape)
            {
                findings.Add(
                    new Finding(
                        "duplicate-dto-shape",
                        pointer,
                        $"DTO '{key}' at {pointer} has a different shape than {previous.Pointer} (OT-OAS-020)"
                    )
                );
            }
            else
            {
                byName.TryAdd(key, (pointer, shape));
            }
        }
    }

    private static void CheckRefs(JsonObject document, List<Finding> findings)
    {
        Walk(document, string.Empty, document, findings);
    }

    private static void Walk(JsonNode? node, string path, JsonObject root, List<Finding> findings)
    {
        switch (node)
        {
            case JsonObject obj:
                if (obj["$ref"] is JsonValue reference)
                {
                    var target = reference.GetValue<string>();
                    if (target.StartsWith('#') && Resolve(root, target) is null)
                    {
                        findings.Add(
                            new Finding(
                                "unresolved-ref",
                                path + "/$ref",
                                $"$ref '{target}' does not resolve inside the document (OT-OAS-003)"
                            )
                        );
                    }
                }

                foreach (var (key, child) in obj)
                {
                    Walk(child, path + "/" + CatalogChecker.Escape(key), root, findings);
                }

                break;
            case JsonArray array:
                var index = 0;
                foreach (var child in array)
                {
                    Walk(
                        child,
                        path + "/" + index.ToString(CultureInfo.InvariantCulture),
                        root,
                        findings
                    );
                    index++;
                }

                break;
            default:
                break;
        }
    }

    private static void CheckDanglingSections(JsonObject document, List<Finding> findings)
    {
        if (document["paths"] is not JsonObject paths)
        {
            return;
        }

        foreach (var (template, item) in paths)
        {
            if (item is not JsonObject obj)
            {
                continue;
            }

            var hasOperation = obj.Any(p =>
                p.Key
                    is "get"
                        or "put"
                        or "post"
                        or "delete"
                        or "options"
                        or "head"
                        or "patch"
                        or "trace"
                        or "query"
            );
            if (!hasOperation && obj["$ref"] is null)
            {
                findings.Add(
                    new Finding(
                        "dangling-sub-path",
                        "/paths/" + CatalogChecker.Escape(template),
                        $"path '{template}' is a section with no operation and no $ref (OT-OAS-021)"
                    )
                );
            }
        }
    }

    private static JsonNode? Resolve(JsonObject root, string pointer)
    {
        if (pointer == "#")
        {
            return root;
        }

        if (!pointer.StartsWith("#/", StringComparison.Ordinal))
        {
            return null;
        }

        JsonNode? current = root;
        foreach (var segment in pointer[2..].Split('/'))
        {
            var key = segment
                .Replace("~1", "/", StringComparison.Ordinal)
                .Replace("~0", "~", StringComparison.Ordinal);
            current = current switch
            {
                JsonObject obj => obj[key],
                JsonArray array
                    when int.TryParse(key, CultureInfo.InvariantCulture, out var index)
                        && index >= 0
                        && index < array.Count => array[index],
                _ => null,
            };
            if (current is null)
            {
                return null;
            }
        }

        return current;
    }

    private static string ShapeOf(JsonNode? schema)
    {
        if (schema is not JsonObject obj)
        {
            return schema?.ToJsonString() ?? "null";
        }

        var copy = obj.DeepClone().AsObject();
        copy.Remove("description");
        copy.Remove("title");
        copy.Remove("example");
        copy.Remove("examples");
        copy.Remove("externalDocs");
        return copy.ToJsonString();
    }

    private static IEnumerable<string> ComposedPaths(JsonObject service)
    {
        var servicePattern = (string?)service["pattern"];
        if (service["operations"] is JsonArray operations)
        {
            foreach (var operation in operations)
            {
                if (operation is JsonObject op)
                {
                    yield return Join(servicePattern, (string?)op["pattern"]);
                }
            }
        }

        if (service["hubs"] is JsonArray hubs)
        {
            foreach (var hub in hubs)
            {
                if (hub is not JsonObject h)
                {
                    continue;
                }

                var hubPattern = Join(servicePattern, (string?)h["pattern"]);
                if (h["operations"] is not JsonArray hops)
                {
                    continue;
                }

                foreach (var operation in hops)
                {
                    if (operation is JsonObject op)
                    {
                        yield return Join(hubPattern, (string?)op["pattern"]);
                    }
                }
            }
        }
    }

    private static string Join(params string?[] segments) =>
        string.Join('/', segments.Where(s => !string.IsNullOrEmpty(s)));

    private static string? Major(string? version)
    {
        if (version is null)
        {
            return null;
        }

        var dot = version.IndexOf('.', StringComparison.Ordinal);
        return dot < 0 ? version : version[..dot];
    }

    private static void CheckTypesNotRemovedOrChanged(
        JsonObject older,
        JsonObject newer,
        List<Finding> findings
    )
    {
        var oldTypes = IndexTypes(older);
        var newTypes = IndexTypes(newer);
        foreach (var (name, oldEntry) in oldTypes)
        {
            if (!newTypes.TryGetValue(name, out var newEntry))
            {
                findings.Add(
                    new Finding(
                        "removed-type",
                        "/types",
                        $"type '{name}' was removed within a major (OT-CAT-100)"
                    )
                );
                continue;
            }

            if (ContractOf(oldEntry) != ContractOf(newEntry))
            {
                findings.Add(
                    new Finding(
                        "changed-type",
                        "/types",
                        $"type '{name}' changed members, values or cases within a major (OT-CAT-100)"
                    )
                );
            }
        }
    }

    private static void CheckServicesNotRemovedOrChanged(
        JsonObject older,
        JsonObject newer,
        List<Finding> findings
    )
    {
        var oldServices = IndexBy(older["services"] as JsonArray, "id");
        var newServices = IndexBy(newer["services"] as JsonArray, "id");
        foreach (var (id, oldService) in oldServices)
        {
            if (!newServices.TryGetValue(id, out var newService))
            {
                findings.Add(
                    new Finding(
                        "removed-service",
                        "/services",
                        $"service '{id}' was removed within a major (OT-CAT-100)"
                    )
                );
                continue;
            }

            if (SignatureOf(oldService) != SignatureOf(newService))
            {
                findings.Add(
                    new Finding(
                        "changed-service",
                        "/services",
                        $"service '{id}' changed an operation signature within a major (OT-CAT-100)"
                    )
                );
            }
        }
    }

    private static Dictionary<string, JsonObject> IndexTypes(JsonObject catalog)
    {
        var map = new Dictionary<string, JsonObject>(StringComparer.Ordinal);
        if (catalog["types"] is not JsonArray array)
        {
            return map;
        }

        foreach (var entry in array)
        {
            if (entry is JsonObject obj && (string?)obj["name"] is { } name)
            {
                map.TryAdd(name, obj);
            }
        }

        return map;
    }

    private static Dictionary<string, JsonObject> IndexBy(JsonArray? array, string key)
    {
        var map = new Dictionary<string, JsonObject>(StringComparer.Ordinal);
        if (array is null)
        {
            return map;
        }

        foreach (var entry in array)
        {
            if (entry is JsonObject obj && (string?)obj[key] is { } id)
            {
                map.TryAdd(id, obj);
            }
        }

        return map;
    }

    private static string ContractOf(JsonObject type)
    {
        var copy = type.DeepClone().AsObject();
        copy.Remove("description");
        copy.Remove("obsolete");
        if (copy["members"] is JsonArray members)
        {
            foreach (var member in members)
            {
                if (member is JsonObject m)
                {
                    m.Remove("description");
                    m.Remove("obsolete");
                }
            }
        }

        return copy.ToJsonString();
    }

    private static string SignatureOf(JsonObject service)
    {
        var copy = service.DeepClone().AsObject();
        StripText(copy);
        return copy.ToJsonString();
    }

    private static void StripText(JsonObject obj)
    {
        obj.Remove("description");
        obj.Remove("summary");
        obj.Remove("obsolete");
        foreach (var key in obj.Select(p => p.Key).ToList())
        {
            switch (obj[key])
            {
                case JsonObject child:
                    StripText(child);
                    break;
                case JsonArray array:
                    foreach (var item in array)
                    {
                        if (item is JsonObject child)
                        {
                            StripText(child);
                        }
                    }

                    break;
                default:
                    break;
            }
        }
    }
}
