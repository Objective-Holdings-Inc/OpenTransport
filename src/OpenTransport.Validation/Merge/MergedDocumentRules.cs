// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace OpenTransport.Validation;

/// <summary>
/// Rules of a merged document: no duplicate DTO names with different shapes, every in-document
/// <c>$ref</c> resolves, and no dangling sub-path section. Also OT-CAT-090 (merge of catalogs) and
/// OT-CAT-100 (drift within a major).
/// </summary>
public static partial class MergedDocumentRules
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
    internal static IReadOnlyList<Finding> CheckMergedOpenApi(string text, FindingBudget budget, bool checkReferences)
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
    /// OT-CAT-090: the fragments have the same format; a type that occurs in two fragments, found by its namespace
    /// and name, has identical content; two fragments do not declare the same service id or composed path unless
    /// the services are identical. Between fragments it also refuses the four cross-fragment name collisions listed
    /// by OT-CAT-090; any other collision two valid fragments can form together (such as OT-CAT-091) is caught by
    /// the required catalog check of the merged result.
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
        var budget = FindingBudget.For(ValidationOptions.Default, fragments.Sum(f => (long)f.Length));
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

            findings.AddRange(NumberFaults(fragments[i], "/" + i.ToString(CultureInfo.InvariantCulture), budget));
            findings.AddRange(PatternFaults(fragment, "/" + i.ToString(CultureInfo.InvariantCulture)));
            parsed.Add(fragment);
        }

        if (findings.Count > 0 || budget.Exhausted)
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

        Dictionary<string, MergeEntry> types = [with(StringComparer.Ordinal)];
        for (var i = 0; i < parsed.Count; i++)
        {
            if (parsed[i]["types"] is not JsonArray array)
            {
                continue;
            }

            for (var k = 0; k < array.Count; k++)
            {
                if (array[k] is not JsonObject type || IdentityOf(type, "name") is not { } name)
                {
                    continue;
                }

                if (!types.TryGetValue(name, out var previous))
                {
                    types.Add(name, new MergeEntry(i, name, type));
                }
                else if (!previous.Digest().AsSpan().SequenceEqual(CanonicalDigest(type, [], stripText: false)))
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
            }
        }

        CheckNamesAcrossFragments(parsed, findings, budget);

        Dictionary<string, MergeEntry> services = [with(StringComparer.Ordinal)];
        // the service that has each composed path first, compared without regard to case: by the node of the path in one trie
        var routes = new RouteTrie();
        var paths = new Dictionary<int, MergeEntry>();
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
                if (!services.TryGetValue(id, out var previous))
                {
                    services.Add(id, new MergeEntry(i, id, service));
                }
                else if (!previous.Digest().AsSpan().SequenceEqual(CanonicalDigest(service, [], stripText: false)))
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

                // one entry for each id, so an owner is compared by reference and never by a text that every operation has
                var entry = services[id];
                foreach (var (node, composed) in ComposedPaths(service, routes))
                {
                    if (!paths.TryAdd(node, entry) && !ReferenceEquals(paths[node], entry))
                    {
                        AddWithin(
                            budget,
                            findings,
                            new Finding(
                                "merge-path-conflict",
                                pointer,
                                $"composed path '{composed.Quoted}' of service '{CatalogSchema.Quoted(id)}' in fragment {i.ToString(CultureInfo.InvariantCulture)} is already used by '{CatalogSchema.Quoted(paths[node].Name)}' (OT-CAT-090)"
                            )
                        );
                    }
                }
            }
        }

        return Finished(findings, budget);
    }

    /// <summary>
    /// OT-CAT-090: the four cross-fragment name collisions. A namespace or a prefix of one that differs only in case
    /// from the spelling another fragment wrote first, a type whose simple name differs only in case from the first
    /// spelling in the same namespace (in format 1.0, in the catalog) written by another fragment, a type with the
    /// qualified name (in any case) of a namespace another fragment wrote first, and a type parameter with the simple
    /// name of a type that only other fragments declare. A collision inside one fragment is that fragment's own fault,
    /// which the catalog check reports. A type that several fragments declare is judged at the first of them.
    /// </summary>
    private static void CheckNamesAcrossFragments(
        List<JsonObject> fragments,
        List<Finding> findings,
        FindingBudget budget
    )
    {
        var types = new List<(int Fragment, string Pointer, string? Space, string Name, JsonObject Entry)>();
        for (var i = 0; i < fragments.Count; i++)
        {
            if (fragments[i]["types"] is not JsonArray array)
            {
                continue;
            }

            for (var k = 0; k < array.Count; k++)
            {
                if (array[k] is JsonObject type && StringOf(type["name"]) is { } name)
                {
                    var pointer =
                        $"/{i.ToString(CultureInfo.InvariantCulture)}/types/{k.ToString(CultureInfo.InvariantCulture)}";
                    types.Add((i, pointer, StringOf(type["namespace"]), name, type));
                }
            }
        }

        var namespaces = new NamespaceTrie();
        var walked = new HashSet<string>(StringComparer.Ordinal);
        var declared = new HashSet<string>(StringComparer.Ordinal);
        var declaredBy = new HashSet<(int Fragment, string Name)>();
        foreach (var (fragment, pointer, space, name, _) in types)
        {
            declared.Add(name);
            declaredBy.Add((fragment, name));
            if (
                space is not null
                && walked.Add(space)
                && namespaces.Add(space, fragment) is { } clash
                && clash.Owner != fragment
            )
            {
                AddWithin(
                    budget,
                    findings,
                    new Finding(
                        "name-case-collision",
                        pointer + "/namespace",
                        $"the namespace '{CatalogSchema.Quoted(clash.Prefix)}' differs from '{CatalogSchema.Quoted(clash.First)}' of fragment {clash.Owner.ToString(CultureInfo.InvariantCulture)} only in case (OT-CAT-090, OT-CAT-097)"
                    )
                );
            }
        }

        var judged = new HashSet<string>(StringComparer.Ordinal);
        Dictionary<(string Space, string Name), (int Owner, string First)> foldedTypes = [with(new FoldedTypeName())];
        foreach (var (fragment, pointer, space, name, entry) in types)
        {
            var qualified = QualifiedName.Of(space, name);
            if (!judged.Add(qualified))
            {
                continue;
            }

            var typeKey = (space ?? string.Empty, name);
            if (foldedTypes.TryGetValue(typeKey, out var existing))
            {
                var (existingOwner, existingFirst) = existing;
                if (existingOwner != fragment)
                {
                    AddWithin(
                        budget,
                        findings,
                        new Finding(
                            "name-case-collision",
                            pointer + "/name",
                            $"the type name '{CatalogSchema.Quoted(qualified)}' differs from '{CatalogSchema.Quoted(existingFirst)}' of fragment {existingOwner.ToString(CultureInfo.InvariantCulture)} only in case (OT-CAT-010, OT-CAT-090)"
                        )
                    );
                }
            }
            else
            {
                foldedTypes.Add(typeKey, (fragment, qualified));
            }

            if (space is not null && namespaces.Find(qualified) is { } found && found.Owner != fragment)
            {
                AddWithin(
                    budget,
                    findings,
                    new Finding(
                        "generated-name-collision",
                        pointer + "/name",
                        $"the type '{CatalogSchema.Quoted(qualified)}' has the name (in any case) of the namespace '{CatalogSchema.Quoted(found.First)}' of fragment {found.Owner.ToString(CultureInfo.InvariantCulture)} (OT-CAT-090, OT-CAT-097)"
                    )
                );
            }

            foreach (var node in entry["parameters"] as JsonArray ?? [])
            {
                if (
                    StringOf(node) is { } parameter
                    && declared.Contains(parameter)
                    && !declaredBy.Contains((fragment, parameter))
                )
                {
                    AddWithin(
                        budget,
                        findings,
                        new Finding(
                            "parameter-shadows-type",
                            pointer + "/parameters",
                            $"the type parameter '{CatalogSchema.Quoted(parameter)}' has the name of a type that another fragment declares (OT-CAT-090)"
                        )
                    );
                }
            }
        }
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
        var budget = FindingBudget.For(ValidationOptions.Default, (long)previous.Length + current.Length);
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

        if (older is null || newer is null || findings.Count > 0 || budget.Exhausted)
        {
            return Finished(findings, budget);
        }

        var oldMajor = Major(StringOf((older["info"] as JsonObject)?["version"]));
        var newMajor = Major(StringOf((newer["info"] as JsonObject)?["version"]));
        if (oldMajor is null || newMajor is null || oldMajor != newMajor)
        {
            return findings;
        }

        // OT-CAT-097: a release that moves format 1.0 to 1.1 adds the namespaces, so it is compared without them
        if (StringOf(older["format"]) == "1.0" && StringOf(newer["format"]) == "1.1")
        {
            newer = WithoutNamespaces(newer);
            older = WithoutAmbiguousNames(older, newer, findings);
            StateDenyAll(older, newer);
        }

        var driftCache = new DriftCache();

        CheckTypesNotRemovedOrChanged(older, newer, findings, driftCache);
        CheckServicesNotRemovedOrChanged(older, newer, findings, driftCache);
        return Finished(findings, budget);
    }

    private static void CheckDuplicateDtoShapes(JsonObject document, List<Finding> findings, FindingBudget budget)
    {
        if (document["components"] is not JsonObject components || components["schemas"] is not JsonObject schemas)
        {
            return;
        }

        // the first schema of each DTO name: its pointer is built only for a finding
        var byName = new Dictionary<string, (string Name, byte[] Shape)>(StringComparer.Ordinal);
        // that pointer as a message quotes it, built once however many schemas differ from the first
        var quoted = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (name, schema) in schemas)
        {
            var shape = CanonicalDigest(schema, SchemaExcludedKeys, stripText: false);
            var key = name;
            if (schema is JsonObject obj && StringOf(obj["title"]) is { } title)
            {
                key = title;
            }

            if (!byName.TryGetValue(key, out var previous) || previous.Shape.AsSpan().SequenceEqual(shape))
            {
                byName.TryAdd(key, (name, shape));
                continue;
            }

            const string PREFIX = "/components/schemas/";
            if (!budget.TryTake(PREFIX.Length + NodeWalk.SegmentLength(name) - 1))
            {
                return;
            }

            if (!quoted.TryGetValue(key, out var first))
            {
                quoted[key] = first = CatalogSchema.Quoted(PREFIX + CatalogChecker.Escape(previous.Name));
            }

            var pointer = PREFIX + CatalogChecker.Escape(name);
            findings.Add(
                new Finding(
                    "duplicate-dto-shape",
                    pointer,
                    $"DTO '{CatalogSchema.Quoted(key)}' at {CatalogSchema.Quoted(pointer)} has a different shape than {first} (OT-OAS-020)"
                )
            );
        }
    }

    internal static void CheckRefs(JsonObject document, List<Finding> findings, FindingBudget budget)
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

    private static void CheckDanglingSections(JsonObject document, List<Finding> findings, FindingBudget budget)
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
                p.Key is "get" or "put" or "post" or "delete" or "options" or "head" or "patch" or "trace" or "query"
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
            var key = segment.Replace("~1", "/", StringComparison.Ordinal).Replace("~0", "~", StringComparison.Ordinal);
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
            new JsonDocumentOptions { AllowDuplicateProperties = false, MaxDepth = DocumentGate.DEFAULT_MAX_DEPTH }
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
            new JsonDocumentOptions { AllowDuplicateProperties = false, MaxDepth = DocumentGate.DEFAULT_MAX_DEPTH }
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

    /// <summary>The composed path of every operation of a service: its node in the trie of the folded paths, and its text for a message.</summary>
    private static IEnumerable<(int Node, TextHead Text)> ComposedPaths(JsonObject service, RouteTrie routes)
    {
        var servicePattern = StringOf(service["pattern"]);
        var serviceRoute = Below(default, servicePattern);
        var serviceText = TextHead.Empty.Append("/", servicePattern);
        foreach (var path in Operations(service["operations"], serviceRoute, serviceText))
        {
            yield return path;
        }

        foreach (var hub in service["hubs"] as JsonArray ?? [])
        {
            if (hub is not JsonObject h)
            {
                continue;
            }

            var hubPattern = StringOf(h["pattern"]);
            foreach (
                var path in Operations(
                    h["operations"],
                    Below(serviceRoute, hubPattern),
                    serviceText.Append("/", hubPattern)
                )
            )
            {
                yield return path;
            }
        }

        RoutePoint Below(RoutePoint parent, string? pattern) =>
            routes.Append(parent, RouteKey.Fold(pattern ?? string.Empty));

        IEnumerable<(int Node, TextHead Text)> Operations(JsonNode? operations, RoutePoint parent, TextHead text)
        {
            foreach (var operation in operations as JsonArray ?? [])
            {
                if (operation is JsonObject op)
                {
                    var pattern = StringOf(op["pattern"]);
                    yield return (Below(parent, pattern).Node, text.Append("/", pattern));
                }
            }
        }
    }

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
        List<Finding> findings,
        DriftCache cache
    ) =>
        Compare(
            "type",
            "name",
            "/types",
            older["types"] as JsonArray,
            newer["types"] as JsonArray,
            findings,
            cache,
            [],
            null
        );

    private static void CheckServicesNotRemovedOrChanged(
        JsonObject older,
        JsonObject newer,
        List<Finding> findings,
        DriftCache cache
    )
    {
        // once for each newer service: an older catalog that repeats an id must not rescan it
        var checkedForNullRoles = new HashSet<JsonObject>();
        Compare(
            "service",
            "id",
            "/services",
            older["services"] as JsonArray,
            newer["services"] as JsonArray,
            findings,
            cache,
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
                    cache,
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
                    cache,
                    ["operations"],
                    (oldHub, newHub, oldHubPointer, newHubPointer) =>
                        Compare(
                            "operation",
                            "name",
                            oldHubPointer + "/operations",
                            oldHub["operations"] as JsonArray,
                            newHub["operations"] as JsonArray,
                            findings,
                            cache,
                            [],
                            null,
                            newHubPointer + "/operations"
                        ),
                    newPointer + "/hubs"
                );
                if (checkedForNullRoles.Add(after))
                {
                    CheckAddedUnderNullRoles(before, after, newPointer, findings);
                }
            }
        );
    }

    /// <summary>
    /// OT-CAT-100: format <c>1.0</c> reads an omitted <c>service.security</c> as <c>[]</c> and format <c>1.1</c> may
    /// have to state it (OT-CAT-121), so in that move stating <c>[]</c> changes nothing.
    /// </summary>
    private static void StateDenyAll(JsonObject older, JsonObject newer)
    {
        var stated = new HashSet<string>(StringComparer.Ordinal);
        foreach (var service in (newer["services"] as JsonArray)?.OfType<JsonObject>() ?? [])
        {
            if (StringOf(service["id"]) is { } id && StatesDenyAll(service))
            {
                stated.Add(id);
            }
        }

        foreach (var service in (older["services"] as JsonArray)?.OfType<JsonObject>() ?? [])
        {
            if (!service.ContainsKey("security") && StringOf(service["id"]) is { } id && stated.Contains(id))
            {
                service["security"] = new JsonObject { ["roles"] = new JsonArray() };
            }
        }
    }

    private static bool StatesDenyAll(JsonObject service) =>
        service["security"] is JsonObject { Count: 1 } security && security["roles"] is JsonArray { Count: 0 };

    /// <summary>
    /// OT-CAT-100: an operation that a minor adds where it would inherit <c>roles: null</c>, from a hub the older
    /// catalog has or from its service, states its own roles.
    /// </summary>
    private static void CheckAddedUnderNullRoles(
        JsonObject oldService,
        JsonObject newService,
        string pointer,
        List<Finding> findings
    )
    {
        var nullService = ServiceRules.HasNullRoles(newService);
        if (nullService)
        {
            CheckAddedOperations(
                oldService["operations"] as JsonArray,
                newService["operations"] as JsonArray,
                pointer + "/operations",
                findings
            );
        }

        var oldHubs = new Dictionary<string, JsonObject>(StringComparer.Ordinal);
        foreach (var hub in (oldService["hubs"] as JsonArray)?.OfType<JsonObject>() ?? [])
        {
            if (StringOf(hub["id"]) is { } id)
            {
                oldHubs.TryAdd(id, hub);
            }
        }

        var newHubs = newService["hubs"] as JsonArray;
        for (var h = 0; newHubs is not null && h < newHubs.Count; h++)
        {
            if (newHubs[h] is not JsonObject hub || StringOf(hub["id"]) is not { } id)
            {
                continue;
            }

            // a new hub that states null itself has its author's word for what it holds
            var existed = oldHubs.TryGetValue(id, out var oldHub);
            if (hub.ContainsKey("security") ? existed && ServiceRules.HasNullRoles(hub) : nullService)
            {
                CheckAddedOperations(
                    oldHub?["operations"] as JsonArray,
                    hub["operations"] as JsonArray,
                    $"{pointer}/hubs/{h.ToString(CultureInfo.InvariantCulture)}/operations",
                    findings
                );
            }
        }
    }

    private static void CheckAddedOperations(
        JsonArray? before,
        JsonArray? after,
        string pointer,
        List<Finding> findings
    )
    {
        var old = new HashSet<string>(StringComparer.Ordinal);
        foreach (var operation in before?.OfType<JsonObject>() ?? [])
        {
            if (StringOf(operation["name"]) is { } name)
            {
                old.Add(name);
            }
        }

        for (var j = 0; after is not null && j < after.Count; j++)
        {
            if (
                after[j] is JsonObject operation
                && StringOf(operation["name"]) is { } name
                && !old.Contains(name)
                && !operation.ContainsKey("security")
            )
            {
                findings.Add(
                    new Finding(
                        "roles-missing",
                        $"{pointer}/{j.ToString(CultureInfo.InvariantCulture)}",
                        $"operation '{CatalogSchema.Quoted(name)}' was added where it would be anonymous by inheritance: state its roles, an array or null (OT-CAT-100)"
                    )
                );
            }
        }
    }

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
        DriftCache cache,
        string[] collections,
        Action<JsonObject, JsonObject, string, string>? descend,
        string? newPointer = null
    )
    {
        newPointer ??= oldPointer;
        var afterIndex = after is not null ? cache.For(after, key) : null;
        for (var k = 0; before is not null && k < before.Count; k++)
        {
            if (before[k] is not JsonObject oldEntry || IdentityOf(oldEntry, key) is not { } name)
            {
                continue;
            }

            var oldElement = $"{oldPointer}/{k.ToString(CultureInfo.InvariantCulture)}";
            if (afterIndex is null || !afterIndex.Index.TryGetValue(name, out var current))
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
            if (!afterIndex.Frozen.TryGetValue(current.Index, out var frozenCurrent))
            {
                frozenCurrent = CanonicalDigest(current.Entry, collections, stripText: true);
                afterIndex.Frozen.Add(current.Index, frozenCurrent);
            }

            if (!CanonicalDigest(oldEntry, collections, stripText: true).AsSpan().SequenceEqual(frozenCurrent))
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

    /// <summary>
    /// What an element is found by: its <paramref name="key"/>, and for a type of format 1.1, which alone has a
    /// <c>namespace</c>, the qualified name (OT-CAT-097).
    /// </summary>
    private static string? IdentityOf(JsonObject element, string key) =>
        StringOf(element[key]) is { } value ? QualifiedName.Of(StringOf(element["namespace"]), value) : null;

    [GeneratedRegex(@"[A-Za-z0-9]*\.", RegexOptions.CultureInvariant)]
    private static partial Regex NamespaceSegment();

    /// <summary>A copy of a format 1.1 catalog with no <c>namespace</c> and every type expression unqualified.</summary>
    private static JsonObject WithoutNamespaces(JsonObject catalog)
    {
        var copy = catalog.DeepClone().AsObject();

        static void Unqualify(JsonNode? owner, string key)
        {
            if (owner is JsonObject element && StringOf(element[key]) is { } text)
            {
                element[key] = NamespaceSegment().Replace(text, string.Empty);
            }
        }

        static IEnumerable<JsonObject> Objects(JsonNode? array) => (array as JsonArray)?.OfType<JsonObject>() ?? [];

        foreach (var type in Objects(copy["types"]))
        {
            type.Remove("namespace");
            Unqualify(type, "parent");
            foreach (var element in Objects(type["members"]).Concat(Objects(type["cases"])))
            {
                Unqualify(element, "type");
            }
        }

        foreach (var service in Objects(copy["services"]))
        {
            var hubs = Objects(service["hubs"]).ToList();
            foreach (var hub in hubs)
            {
                Unqualify(hub["record"], "type");
                Unqualify(hub["record"], "patch");
            }

            foreach (
                var operation in Objects(service["operations"]).Concat(hubs.SelectMany(h => Objects(h["operations"])))
            )
            {
                Unqualify(operation, "request");
                Unqualify(operation, "response");
                foreach (var parameter in Objects(operation["parameters"]))
                {
                    Unqualify(parameter, "type");
                }
            }
        }

        return copy;
    }

    /// <summary>
    /// A type of the format 1.0 catalog whose name several entries of the 1.1 catalog have cannot be matched to one of
    /// them: each of those entries is reported as changed, once for the name however many old entries have it, and no old
    /// entry of the name is compared again. Returns the old catalog without the names of those types; the indexes stay.
    /// </summary>
    private static JsonObject WithoutAmbiguousNames(JsonObject older, JsonObject newer, List<Finding> findings)
    {
        var copy = older.DeepClone().AsObject();
        var entries = new Dictionary<string, List<int>>(StringComparer.Ordinal);
        for (var k = 0; newer["types"] is JsonArray types && k < types.Count; k++)
        {
            if (types[k] is JsonObject type && StringOf(type["name"]) is { } name)
            {
                if (!entries.TryGetValue(name, out var indexes))
                {
                    entries[name] = indexes = [];
                }

                indexes.Add(k);
            }
        }

        var reported = new HashSet<string>(StringComparer.Ordinal);
        foreach (var type in (copy["types"] as JsonArray)?.OfType<JsonObject>() ?? [])
        {
            if (StringOf(type["name"]) is { } name && entries.TryGetValue(name, out var indexes) && indexes.Count > 1)
            {
                // reported once for the name: repeated old entries must not multiply the findings by the new ones
                if (reported.Add(name))
                {
                    foreach (var index in indexes)
                    {
                        findings.Add(
                            new Finding(
                                "changed-type",
                                "/types/" + index.ToString(CultureInfo.InvariantCulture),
                                $"type '{CatalogSchema.Quoted(name)}' cannot be matched to one type of format 1.1: several namespaces declare the name (OT-CAT-100)"
                            )
                        );
                    }
                }

                type.Remove("name");
            }
        }

        return copy;
    }

    private static readonly string[] SchemaExcludedKeys =
    [
        "description",
        "title",
        "example",
        "examples",
        "externalDocs",
    ];

    /// <summary>SHA-256 digest of the canonical JSON structure for linear-time comparison with no JSON writer token limit.</summary>
    private static byte[] CanonicalDigest(JsonNode? node, ReadOnlySpan<string> excludedKeys, bool stripText)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        HashCanonical(hash, node, excludedKeys, stripText);
        return hash.GetHashAndReset();
    }

    private static void HashCanonical(
        IncrementalHash hash,
        JsonNode? node,
        ReadOnlySpan<string> excludedKeys,
        bool stripText
    )
    {
        switch (node)
        {
            case null:
                AppendTag(hash, (byte)'N');
                break;
            case JsonObject obj:
                AppendTag(hash, (byte)'{');
                foreach (var (key, value) in obj.OrderBy(p => p.Key, StringComparer.Ordinal))
                {
                    if ((stripText && key is "description" or "summary" or "obsolete") || excludedKeys.Contains(key))
                    {
                        continue;
                    }

                    AppendTag(hash, (byte)'K');
                    AppendText(hash, key);
                    HashCanonical(hash, value, [], stripText);
                }

                AppendTag(hash, (byte)'}');
                break;
            case JsonArray array:
                AppendTag(hash, (byte)'[');
                foreach (var item in array)
                {
                    HashCanonical(hash, item, [], stripText);
                }

                AppendTag(hash, (byte)']');
                break;
            case JsonValue value:
                switch (value.GetValueKind())
                {
                    case JsonValueKind.Null:
                        AppendTag(hash, (byte)'N');
                        break;
                    case JsonValueKind.False:
                        AppendTag(hash, (byte)'F');
                        break;
                    case JsonValueKind.True:
                        AppendTag(hash, (byte)'T');
                        break;
                    case JsonValueKind.String:
                        AppendTag(hash, (byte)'S');
                        AppendText(hash, value.GetValue<string>());
                        break;
                    case JsonValueKind.Number:
                        AppendTag(hash, (byte)'D');
                        AppendText(
                            hash,
                            value.TryGetValue<JsonElement>(out var element)
                                ? element.GetRawText()
                                : value.ToJsonString()
                        );
                        break;
                    default:
                        throw new InvalidOperationException($"unexpected JSON value kind {value.GetValueKind()}");
                }

                break;
            default:
                throw new InvalidOperationException($"unexpected JSON node kind {node.GetType().Name}");
        }
    }

    private static void AppendTag(IncrementalHash hash, byte tag)
    {
        ReadOnlySpan<byte> bytes = [tag];
        hash.AppendData(bytes);
    }

    private static void AppendText(IncrementalHash hash, string text)
    {
        Span<byte> length = stackalloc byte[sizeof(int)];
        BinaryPrimitives.WriteInt32LittleEndian(length, text.Length);
        hash.AppendData(length);

        const int CHUNK_CHARS = 1_048_576;
        var remaining = text.AsSpan();
        while (!remaining.IsEmpty)
        {
            var take = Math.Min(remaining.Length, CHUNK_CHARS);
            hash.AppendData(MemoryMarshal.AsBytes(remaining[..take]));
            remaining = remaining[take..];
        }
    }

    private sealed class MergeEntry(int index, string name, JsonObject entry)
    {
        private byte[]? _digest;

        public int Index { get; } = index;

        public string Name { get; } = name;

        public byte[] Digest() => _digest ??= CanonicalDigest(entry, [], stripText: false);
    }

    private sealed class FoldedTypeName : IEqualityComparer<(string Space, string Name)>
    {
        public bool Equals((string Space, string Name) x, (string Space, string Name) y) =>
            string.Equals(x.Space, y.Space, StringComparison.Ordinal)
            && string.Equals(x.Name, y.Name, StringComparison.OrdinalIgnoreCase);

        public int GetHashCode((string Space, string Name) obj) =>
            HashCode.Combine(
                StringComparer.Ordinal.GetHashCode(obj.Space),
                StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Name)
            );
    }

    private sealed class AfterArrayIndex(Dictionary<string, (int Index, JsonObject Entry)> index)
    {
        public Dictionary<string, (int Index, JsonObject Entry)> Index { get; } = index;
        public Dictionary<int, byte[]> Frozen { get; } = [];
    }

    private sealed class DriftCache
    {
        private readonly Dictionary<JsonArray, AfterArrayIndex> _arrays = [with(ReferenceEqualityComparer.Instance)];

        public AfterArrayIndex For(JsonArray after, string key)
        {
            if (_arrays.TryGetValue(after, out var cached))
            {
                return cached;
            }

            Dictionary<string, (int Index, JsonObject Entry)> index = [with(StringComparer.Ordinal)];
            for (var k = 0; k < after.Count; k++)
            {
                if (after[k] is JsonObject entry && IdentityOf(entry, key) is { } name)
                {
                    index.TryAdd(name, (k, entry));
                }
            }

            cached = new AfterArrayIndex(index);
            _arrays.Add(after, cached);
            return cached;
        }
    }
}
