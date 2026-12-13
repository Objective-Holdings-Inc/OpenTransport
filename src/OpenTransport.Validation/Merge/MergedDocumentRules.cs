using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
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
        var budget = FindingBudget.For(ValidationOptions.Default, text.Length);
        var findings = CheckMergedOpenApi(text, budget, checkReferences: true);
        return [.. findings, .. CatalogChecker.Summary(budget)];
    }

    /// <summary>The faults of a merged OpenAPI document that fit the budget, without the finding that says the rest are not listed.</summary>
    internal static IReadOnlyList<Finding> CheckMergedOpenApi(
        string text,
        FindingBudget budget,
        bool checkReferences
    )
    {
        ArgumentNullException.ThrowIfNull(text);
        var findings = new List<Finding>();
        var document = ParseObject(text, DocumentGateMode.Strict, out var fault);
        if (document is null)
        {
            return [NotAnObject(string.Empty, "the document", fault, "OT-OAS-001")];
        }

        CheckDuplicateDtoShapes(document, findings, budget);
        CheckDanglingSections(document, findings, budget);
        if (checkReferences)
        {
            CheckRefs(document, findings, budget);
        }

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
        // one budget for the call: the number faults of every fragment share it, and its summary is one finding at the document
        var budget = FindingBudget.For(ValidationOptions.Default, fragments.Sum(f => f.Length));
        var parsed = new List<JsonObject>();
        for (var i = 0; i < fragments.Count; i++)
        {
            var fragment = ParseObject(fragments[i], CATALOG_FRAGMENT, out var fault);
            if (fragment is null)
            {
                findings.Add(
                    NotAnObject(
                        "/" + i.ToString(CultureInfo.InvariantCulture),
                        $"fragment {i.ToString(CultureInfo.InvariantCulture)}",
                        fault,
                        "OT-CAT-090"
                    )
                );
                continue;
            }

            findings.AddRange(
                NumberFaults(fragments[i], "/" + i.ToString(CultureInfo.InvariantCulture), budget)
            );
            findings.AddRange(
                PatternFaults(fragment, "/" + i.ToString(CultureInfo.InvariantCulture))
            );
            parsed.Add(fragment);
        }

        if (findings.Count > 0)
        {
            return Finished(findings, budget);
        }

        var format = StringOf(parsed[0]["format"]);
        for (var i = 1; i < parsed.Count; i++)
        {
            var other = StringOf(parsed[i]["format"]);
            if (other != format)
            {
                AddWithin(
                    budget,
                    findings,
                    new Finding(
                        "merge-format",
                        $"/{i.ToString(CultureInfo.InvariantCulture)}/format",
                        $"fragment {i.ToString(CultureInfo.InvariantCulture)} has format '{CatalogSchema.Quoted(other ?? string.Empty)}' and fragment 0 has '{CatalogSchema.Quoted(format ?? string.Empty)}' (OT-CAT-090)"
                    )
                );
            }
        }

        var types = new Dictionary<string, (int Index, JsonObject Entry)>(StringComparer.Ordinal);
        for (var i = 0; i < parsed.Count; i++)
        {
            if (parsed[i]["types"] is not JsonArray array)
            {
                continue;
            }

            for (var k = 0; k < array.Count; k++)
            {
                if (array[k] is not JsonObject type || StringOf(type["name"]) is not { } name)
                {
                    continue;
                }

                if (
                    types.TryGetValue(name, out var previous)
                    && !JsonNode.DeepEquals(previous.Entry, type)
                )
                {
                    AddWithin(
                        budget,
                        findings,
                        new Finding(
                            "merge-type-conflict",
                            $"/{i.ToString(CultureInfo.InvariantCulture)}/types/{k.ToString(CultureInfo.InvariantCulture)}",
                            $"type '{CatalogSchema.Quoted(name)}' in fragment {i.ToString(CultureInfo.InvariantCulture)} differs from fragment {previous.Index.ToString(CultureInfo.InvariantCulture)} (OT-CAT-090)"
                        )
                    );
                }
                else
                {
                    types.TryAdd(name, (i, type));
                }
            }
        }

        var services = new Dictionary<string, (int Index, JsonObject Entry)>(
            StringComparer.Ordinal
        );
        var paths = new Dictionary<string, (int Index, string Service)>(StringComparer.Ordinal);
        for (var i = 0; i < parsed.Count; i++)
        {
            if (parsed[i]["services"] is not JsonArray array)
            {
                continue;
            }

            for (var k = 0; k < array.Count; k++)
            {
                if (array[k] is not JsonObject service || StringOf(service["id"]) is not { } id)
                {
                    continue;
                }

                var pointer =
                    $"/{i.ToString(CultureInfo.InvariantCulture)}/services/{k.ToString(CultureInfo.InvariantCulture)}";
                if (
                    services.TryGetValue(id, out var previous)
                    && !JsonNode.DeepEquals(previous.Entry, service)
                )
                {
                    AddWithin(
                        budget,
                        findings,
                        new Finding(
                            "merge-service-conflict",
                            pointer,
                            $"service '{CatalogSchema.Quoted(id)}' in fragment {i.ToString(CultureInfo.InvariantCulture)} differs from fragment {previous.Index.ToString(CultureInfo.InvariantCulture)} (OT-CAT-090)"
                        )
                    );
                }
                else
                {
                    services.TryAdd(id, (i, service));
                }

                foreach (var composed in ComposedPaths(service))
                {
                    // the key is the hash of the folded path: a path of 24,000 characters is not kept for each operation of each fragment
                    var key = Convert.ToHexString(
                        SHA256.HashData(Encoding.UTF8.GetBytes(RouteKey.Fold(composed)))
                    );
                    if (paths.TryGetValue(key, out var owner) && owner.Service != id)
                    {
                        AddWithin(
                            budget,
                            findings,
                            new Finding(
                                "merge-path-conflict",
                                pointer,
                                $"composed path '{CatalogSchema.Quoted(composed)}' of service '{CatalogSchema.Quoted(id)}' in fragment {i.ToString(CultureInfo.InvariantCulture)} is already used by '{CatalogSchema.Quoted(owner.Service)}' (OT-CAT-090)"
                            )
                        );
                    }
                    else
                    {
                        paths.TryAdd(key, (i, id));
                    }
                }
            }
        }

        return Finished(findings, budget);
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
        var budget = FindingBudget.For(ValidationOptions.Default, previous.Length + current.Length);
        var older = ParseObject(previous, CATALOG_FRAGMENT, out var previousFault);
        if (older is null)
        {
            findings.Add(NotAnObject("/previous", "previous", previousFault, "OT-CAT-100"));
        }
        else
        {
            findings.AddRange(NumberFaults(previous, "/previous", budget));
        }

        var newer = ParseObject(current, CATALOG_FRAGMENT, out var currentFault);
        if (newer is null)
        {
            findings.Add(NotAnObject("/current", "current", currentFault, "OT-CAT-100"));
        }
        else
        {
            findings.AddRange(NumberFaults(current, "/current", budget));
        }

        if (older is null || newer is null || findings.Count > 0)
        {
            return Finished(findings, budget);
        }

        var oldMajor = Major(StringOf((older["info"] as JsonObject)?["version"]));
        var newMajor = Major(StringOf((newer["info"] as JsonObject)?["version"]));
        if (oldMajor is null || newMajor is null || oldMajor != newMajor)
        {
            return findings;
        }

        CheckTypesNotRemovedOrChanged(older, newer, findings);
        CheckServicesNotRemovedOrChanged(older, newer, findings);
        return Finished(findings, budget);
    }

    private static void CheckDuplicateDtoShapes(
        JsonObject document,
        List<Finding> findings,
        FindingBudget budget
    )
    {
        if (
            document["components"] is not JsonObject components
            || components["schemas"] is not JsonObject schemas
        )
        {
            return;
        }

        // the first schema of each DTO name: its pointer is built only for a finding
        var byName = new Dictionary<string, (string Name, string Shape)>(StringComparer.Ordinal);
        foreach (var (name, schema) in schemas)
        {
            var shape = ShapeOf(schema);
            var key = name;
            if (schema is JsonObject obj && StringOf(obj["title"]) is { } title)
            {
                key = title;
            }

            if (!byName.TryGetValue(key, out var previous) || previous.Shape == shape)
            {
                byName.TryAdd(key, (name, shape));
                continue;
            }

            const string PREFIX = "/components/schemas/";
            if (!budget.TryTake(PREFIX.Length + NodeWalk.SegmentLength(name) - 1))
            {
                return;
            }

            var pointer = PREFIX + CatalogChecker.Escape(name);
            findings.Add(
                new Finding(
                    "duplicate-dto-shape",
                    pointer,
                    $"DTO '{CatalogSchema.Quoted(key)}' at {CatalogSchema.Quoted(pointer)} has a different shape than {CatalogSchema.Quoted(PREFIX + CatalogChecker.Escape(previous.Name))} (OT-OAS-020)"
                )
            );
        }
    }

    internal static void CheckRefs(
        JsonObject document,
        List<Finding> findings,
        FindingBudget budget
    )
    {
        var walk = new NodeWalk();
        foreach (var node in walk.Nodes(document))
        {
            if (
                node is JsonObject obj
                && StringOf(obj["$ref"]) is { } target
                && target.StartsWith('#')
                && Resolve(document, target) is null
            )
            {
                if (!budget.TryTake(walk.PointerLength + "/$ref".Length))
                {
                    return;
                }

                findings.Add(
                    new Finding(
                        "unresolved-ref",
                        walk.Pointer() + "/$ref",
                        $"$ref '{CatalogSchema.Quoted(target)}' does not resolve inside the document (OT-OAS-003)"
                    )
                );
            }
        }
    }

    private static void CheckDanglingSections(
        JsonObject document,
        List<Finding> findings,
        FindingBudget budget
    )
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
                if (!budget.TryTake("/paths".Length + NodeWalk.SegmentLength(template)))
                {
                    return;
                }

                findings.Add(
                    new Finding(
                        "dangling-sub-path",
                        "/paths/" + CatalogChecker.Escape(template),
                        $"path '{CatalogSchema.Quoted(template)}' is a section with no operation and no $ref (OT-OAS-021)"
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

    private static Finding NotAnObject(string path, string subject, string fault, string rule) =>
        new("schema", path, $"{subject} is not a JSON object: {fault} ({rule})");

    /// <summary>
    /// OT-CAT-071: the <c>pattern</c> of a service, a hub and an operation of a fragment has at most
    /// <see cref="CatalogSchema.MAX_PATTERN_LENGTH"/> characters, so that the merge never composes a longer one.
    /// </summary>
    private static List<Finding> PatternFaults(JsonObject fragment, string prefix)
    {
        var found = new List<Finding>();

        void Check(JsonObject owner, string path)
        {
            // the schema counts characters (code points), so a text of at most that many code units is never over
            if (
                StringOf(owner["pattern"]) is { Length: > CatalogSchema.MAX_PATTERN_LENGTH } pattern
                && pattern.EnumerateRunes().Count() is var characters
                && characters > CatalogSchema.MAX_PATTERN_LENGTH
            )
            {
                found.Add(
                    new Finding(
                        "schema",
                        path + "/pattern",
                        $"the pattern has {characters.ToString(CultureInfo.InvariantCulture)} characters and the most is {CatalogSchema.MAX_PATTERN_LENGTH.ToString(CultureInfo.InvariantCulture)} (OT-CAT-071)"
                    )
                );
            }
        }

        void Operations(JsonNode? operations, string path)
        {
            if (operations is not JsonArray array)
            {
                return;
            }

            for (var j = 0; j < array.Count; j++)
            {
                if (array[j] is JsonObject operation)
                {
                    Check(operation, $"{path}/{j.ToString(CultureInfo.InvariantCulture)}");
                }
            }
        }

        if (fragment["services"] is not JsonArray services)
        {
            return found;
        }

        for (var k = 0; k < services.Count; k++)
        {
            if (services[k] is not JsonObject service)
            {
                continue;
            }

            var servicePath = $"{prefix}/services/{k.ToString(CultureInfo.InvariantCulture)}";
            Check(service, servicePath);
            Operations(service["operations"], servicePath + "/operations");
            if (service["hubs"] is not JsonArray hubs)
            {
                continue;
            }

            for (var h = 0; h < hubs.Count; h++)
            {
                if (hubs[h] is JsonObject hub)
                {
                    var hubPath = $"{servicePath}/hubs/{h.ToString(CultureInfo.InvariantCulture)}";
                    Check(hub, hubPath);
                    Operations(hub["operations"], hubPath + "/operations");
                }
            }
        }

        return found;
    }

    /// <summary>OT-CAT-001: the numbers of a catalog are integers in canonical text of at most 40 characters, in a fragment too.</summary>
    private static List<Finding> NumberFaults(string text, string prefix, FindingBudget budget)
    {
        var found = new List<Finding>();
        using var document = JsonDocument.Parse(
            text,
            new JsonDocumentOptions
            {
                AllowDuplicateProperties = false,
                MaxDepth = DocumentGate.DEFAULT_MAX_DEPTH,
            }
        );
        CatalogChecker.CheckNumbers(document.RootElement, prefix, found, budget);
        return found;
    }

    /// <summary>Adds the finding when the budget has room for it; once there is none, no later finding is added.</summary>
    private static void AddWithin(FindingBudget budget, List<Finding> findings, Finding finding)
    {
        if (budget.TryTake(finding.Path.Length))
        {
            findings.Add(finding);
        }
    }

    /// <summary>The findings in order, and the one that says the rest are not listed when the budget ran out.</summary>
    private static IReadOnlyList<Finding> Finished(List<Finding> findings, FindingBudget budget) =>
        [.. Sorted(findings), .. CatalogChecker.Summary(budget)];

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
    ) =>
        Compare(
            "type",
            "name",
            "/types",
            older["types"] as JsonArray,
            newer["types"] as JsonArray,
            findings,
            [],
            null
        );

    private static void CheckServicesNotRemovedOrChanged(
        JsonObject older,
        JsonObject newer,
        List<Finding> findings
    ) =>
        Compare(
            "service",
            "id",
            "/services",
            older["services"] as JsonArray,
            newer["services"] as JsonArray,
            findings,
            ["operations", "hubs"],
            (before, after, oldPointer, newPointer) =>
            {
                Compare(
                    "operation",
                    "name",
                    oldPointer + "/operations",
                    before["operations"] as JsonArray,
                    after["operations"] as JsonArray,
                    findings,
                    [],
                    null,
                    newPointer + "/operations"
                );
                Compare(
                    "hub",
                    "id",
                    oldPointer + "/hubs",
                    before["hubs"] as JsonArray,
                    after["hubs"] as JsonArray,
                    findings,
                    ["operations"],
                    (oldHub, newHub, oldHubPointer, newHubPointer) =>
                        Compare(
                            "operation",
                            "name",
                            oldHubPointer + "/operations",
                            oldHub["operations"] as JsonArray,
                            newHub["operations"] as JsonArray,
                            findings,
                            [],
                            null,
                            newHubPointer + "/operations"
                        ),
                    newPointer + "/hubs"
                );
            }
        );

    /// <summary>
    /// OT-CAT-100: the elements of <paramref name="before"/> (found by <paramref name="key"/>) are all in
    /// <paramref name="after"/> (removed: the pointer of the old element) and each has the same content but for the texts
    /// and the collections that are compared one level down (changed: the pointer of the new element); what only
    /// <paramref name="after"/> has is an addition and is never a finding.
    /// </summary>
    private static void Compare(
        string kind,
        string key,
        string oldPointer,
        JsonArray? before,
        JsonArray? after,
        List<Finding> findings,
        string[] collections,
        Action<JsonObject, JsonObject, string, string>? descend,
        string? newPointer = null
    )
    {
        newPointer ??= oldPointer;
        var index = new Dictionary<string, (int Index, JsonObject Entry)>(StringComparer.Ordinal);
        for (var k = 0; after is not null && k < after.Count; k++)
        {
            if (after[k] is JsonObject entry && StringOf(entry[key]) is { } name)
            {
                index.TryAdd(name, (k, entry));
            }
        }

        for (var k = 0; before is not null && k < before.Count; k++)
        {
            if (before[k] is not JsonObject oldEntry || StringOf(oldEntry[key]) is not { } name)
            {
                continue;
            }

            var oldElement = $"{oldPointer}/{k.ToString(CultureInfo.InvariantCulture)}";
            if (!index.TryGetValue(name, out var current))
            {
                findings.Add(
                    new Finding(
                        $"removed-{kind}",
                        oldElement,
                        $"{kind} '{CatalogSchema.Quoted(name)}' was removed within a major (OT-CAT-100)"
                    )
                );
                continue;
            }

            var newElement = $"{newPointer}/{current.Index.ToString(CultureInfo.InvariantCulture)}";
            if (
                !JsonNode.DeepEquals(
                    Frozen(oldEntry, collections),
                    Frozen(current.Entry, collections)
                )
            )
            {
                findings.Add(
                    new Finding(
                        $"changed-{kind}",
                        newElement,
                        $"{kind} '{CatalogSchema.Quoted(name)}' changed something that is frozen within a major (OT-CAT-100)"
                    )
                );
            }

            descend?.Invoke(oldEntry, current.Entry, oldElement, newElement);
        }
    }

    /// <summary>A copy of the element without the texts for people and without the collections compared one level down.</summary>
    private static JsonObject Frozen(JsonObject element, string[] collections)
    {
        var copy = element.DeepClone().AsObject();
        foreach (var collection in collections)
        {
            copy.Remove(collection);
        }

        StripText(copy);
        return copy;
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
