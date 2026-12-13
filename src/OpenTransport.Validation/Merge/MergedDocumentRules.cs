// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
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
        var document = ParseObject(text, DocumentGateMode.Strict, out var fault);
        if (document is null)
        {
            return [NotAnObject("the document", fault, "OT-OAS-001")];
        }

        CheckDuplicateDtoShapes(document, findings);
        CheckRefs(document, findings);
        CheckDanglingSections(document, findings);
        return Sorted(findings);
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
        for (var i = 0; i < fragments.Count; i++)
        {
            var fragment = ParseObject(fragments[i], CATALOG_FRAGMENT, out var fault);
            if (fragment is null)
            {
                findings.Add(
                    NotAnObject(
                        $"fragment {i.ToString(CultureInfo.InvariantCulture)}",
                        fault,
                        "OT-CAT-090"
                    )
                );
                continue;
            }

            parsed.Add(fragment);
        }

        if (findings.Count > 0)
        {
            return Sorted(findings);
        }

        var format = StringOf(parsed[0]["format"]);
        for (var i = 1; i < parsed.Count; i++)
        {
            var other = StringOf(parsed[i]["format"]);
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
            if (parsed[i]["types"] is not JsonArray array)
            {
                continue;
            }

            foreach (var entry in array)
            {
                if (entry is not JsonObject type)
                {
                    continue;
                }

                var name = StringOf(type["name"]);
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
            if (parsed[i]["services"] is not JsonArray array)
            {
                continue;
            }

            foreach (var entry in array)
            {
                if (entry is not JsonObject service)
                {
                    continue;
                }

                var id = StringOf(service["id"]);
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

        return Sorted(findings);
    }

    /// <summary>
    /// OT-CAT-100: within a major of <c>info.version</c>, existing members, enum values, union cases and
    /// operation signatures MUST NOT change, and nothing is removed.
    /// </summary>
    public static IReadOnlyList<Finding> CheckCatalogDrift(string previous, string current)
    {
        ArgumentNullException.ThrowIfNull(previous);
        ArgumentNullException.ThrowIfNull(current);
        var findings = new List<Finding>();
        var older = ParseObject(previous, CATALOG_FRAGMENT, out var previousFault);
        if (older is null)
        {
            findings.Add(NotAnObject("previous", previousFault, "OT-CAT-100"));
        }

        var newer = ParseObject(current, CATALOG_FRAGMENT, out var currentFault);
        if (newer is null)
        {
            findings.Add(NotAnObject("current", currentFault, "OT-CAT-100"));
        }

        if (older is null || newer is null)
        {
            return Sorted(findings);
        }

        var oldMajor = Major(StringOf((older["info"] as JsonObject)?["version"]));
        var newMajor = Major(StringOf((newer["info"] as JsonObject)?["version"]));
        if (oldMajor is null || newMajor is null || oldMajor != newMajor)
        {
            return findings;
        }

        CheckTypesNotRemovedOrChanged(older, newer, findings);
        CheckServicesNotRemovedOrChanged(older, newer, findings);
        return Sorted(findings);
    }

    private static void CheckDuplicateDtoShapes(JsonObject document, List<Finding> findings)
    {
        if (
            document["components"] is not JsonObject components
            || components["schemas"] is not JsonObject schemas
        )
        {
            return;
        }

        var byName = new Dictionary<string, (string Pointer, string Shape)>(StringComparer.Ordinal);
        foreach (var (name, schema) in schemas)
        {
            var pointer = "/components/schemas/" + CatalogChecker.Escape(name);
            var shape = ShapeOf(schema);
            var key = name;
            if (schema is JsonObject obj && StringOf(obj["title"]) is { } title)
            {
                key = title;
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
                if (StringOf(obj["$ref"]) is { } target)
                {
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
        return Canonical(copy)!.ToJsonString();
    }

    /// <summary>A copy with the properties of every object in ordinal key order, so member order is not shape.</summary>
    private static JsonNode? Canonical(JsonNode? node) =>
        node switch
        {
            JsonObject obj => new JsonObject(
                obj.OrderBy(p => p.Key, StringComparer.Ordinal)
                    .Select(p => KeyValuePair.Create(p.Key, Canonical(p.Value)))
            ),
            JsonArray array => new JsonArray(array.Select(Canonical).ToArray()),
            JsonValue value => value.DeepClone(),
            _ => null,
        };

    internal static string? StringOf(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    /// <summary>
    /// A catalog that is compared, not judged: a client default may be an integer past a decimal, but these rules
    /// never read a lone surrogate as text, so one is refused here.
    /// </summary>
    private const DocumentGateMode CATALOG_FRAGMENT = DocumentGateMode.WideClientDefault;

    private static JsonObject? ParseObject(string text, DocumentGateMode mode, out string fault)
    {
        // these rules compare documents and never read a lone surrogate as text, so one is refused here too
        var refusal = DocumentGate.Check(text, DocumentGate.DEFAULT_MAX_DEPTH, mode);
        if (refusal is not null)
        {
            fault = refusal;
            return null;
        }

        var node = JsonNode.Parse(
            text,
            nodeOptions: null,
            new JsonDocumentOptions
            {
                AllowDuplicateProperties = false,
                MaxDepth = DocumentGate.DEFAULT_MAX_DEPTH,
            }
        );
        fault = node is null ? "the document is null" : "the document is not a JSON object";
        return node as JsonObject;
    }

    private static Finding NotAnObject(string subject, string fault, string rule) =>
        new("schema", string.Empty, $"{subject} is not a JSON object: {fault} ({rule})");

    private static IReadOnlyList<Finding> Sorted(List<Finding> findings) =>
        [
            .. findings
                .OrderBy(f => f.Path, StringComparer.Ordinal)
                .ThenBy(f => f.Code, StringComparer.Ordinal)
                .ThenBy(f => f.Message, StringComparer.Ordinal),
        ];

    private static IEnumerable<string> ComposedPaths(JsonObject service)
    {
        var servicePattern = StringOf(service["pattern"]);
        if (service["operations"] is JsonArray operations)
        {
            foreach (var operation in operations)
            {
                if (operation is JsonObject op)
                {
                    yield return Join(servicePattern, StringOf(op["pattern"]));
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

                var hubPattern = Join(servicePattern, StringOf(h["pattern"]));
                if (h["operations"] is not JsonArray hops)
                {
                    continue;
                }

                foreach (var operation in hops)
                {
                    if (operation is JsonObject op)
                    {
                        yield return Join(hubPattern, StringOf(op["pattern"]));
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
            if (entry is JsonObject obj && StringOf(obj["name"]) is { } name)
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
            if (entry is JsonObject obj && StringOf(obj[key]) is { } id)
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
