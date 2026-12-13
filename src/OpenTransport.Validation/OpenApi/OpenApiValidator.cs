using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace OpenTransport.Validation;

/// <summary>
/// Structural validation of an OpenAPI 3.2 document against the official schema, plus the semantic rules
/// that are cheap to check: unique operationIds, in-document <c>$ref</c> resolution, component name
/// uniqueness, path-template parameters declared, and media-type keys.
/// </summary>
internal sealed partial class OpenApiValidator
{
    private readonly CompiledSchema _schema;
    private readonly ValidationOptions _options;
    private readonly JsonDocumentOptions _documentOptions;

    public OpenApiValidator(ValidationOptions? options = null)
    {
        _options = options ?? ValidationOptions.Default;
        _schema = CompiledSchema.FromText(EmbeddedSchemas.OpenApi32);
        _documentOptions = new JsonDocumentOptions
        {
            AllowDuplicateProperties = false,
            MaxDepth =
                _options.MaxJsonDepth > 0
                    ? _options.MaxJsonDepth
                    : CatalogChecker.DefaultMaxJsonDepth,
        };
    }

    /// <summary>The faults of an OpenAPI 3.2 document, empty when it conforms.</summary>
    public IReadOnlyList<Finding> Check(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var budget = FindingBudget.For(_options, text.Length);
        var findings = Check(text, budget);
        return [.. findings, .. CatalogChecker.Summary(budget)];
    }

    /// <summary>The faults of an OpenAPI 3.2 document that fit the budget, without the finding that says the rest are not listed.</summary>
    internal IReadOnlyList<Finding> Check(string text, FindingBudget budget)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (
            DocumentGate.Check(text, _documentOptions.MaxDepth, DocumentGateMode.Strict) is
            { } fault
        )
        {
            return [new Finding("schema", string.Empty, fault + " (OT-OAS-001)")];
        }

        using (var document = JsonDocument.Parse(text, _documentOptions))
        {
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return
                [
                    new Finding(
                        "schema",
                        string.Empty,
                        "an OpenAPI document is a JSON object (OT-OAS-001)"
                    ),
                ];
            }

            var findings = new List<Finding>();
            findings.AddRange(SchemaFindings(document.RootElement));
            var openapi =
                document.RootElement.TryGetProperty("openapi"u8, out var version)
                && version.ValueKind == JsonValueKind.String
                    ? version.GetString()
                    : null;
            if (openapi is null || !OpenApi32().IsMatch(openapi))
            {
                findings.Add(
                    new Finding(
                        "unsupported-openapi",
                        "/openapi",
                        $"'{CatalogSchema.Quoted(openapi ?? string.Empty)}' is not OpenAPI 3.2 (OT-OAS-010)"
                    )
                );
            }

            var node = JsonNode.Parse(text, documentOptions: _documentOptions)!.AsObject();
            // the checks run in this order and each takes room before it builds a pointer
            findings = budget.Take(findings);
            CheckOperationIds(node, findings, budget);
            CheckComponentNames(node, findings, budget);
            CheckPathParameters(node, findings, budget);
            MergedDocumentRules.CheckRefs(node, findings, budget);
            CheckMediaTypes(node, findings, budget);
            return
            [
                .. findings
                    .OrderBy(f => f.Path, StringComparer.Ordinal)
                    .ThenBy(f => f.Code, StringComparer.Ordinal)
                    .ThenBy(f => f.Message, StringComparer.Ordinal),
            ];
        }
    }

    /// <summary>
    /// The keywords that only say that a branch of an applicator failed. Their finding is the summary of the faults below
    /// them (point P95): it is kept only when no other failure is at, or below, the same place of the document.
    /// </summary>
    private static readonly HashSet<string> Applicators = new(StringComparer.Ordinal)
    {
        "allOf",
        "anyOf",
        "oneOf",
        "then",
        "else",
        "not",
    };

    private List<Finding> SchemaFindings(JsonElement document)
    {
        // a result whose location ends at a property or a definition only says that a subschema failed
        var refused = _schema.Failures(document.GetRawText(), _documentOptions.MaxDepth);
        var failures = refused.Where(f => !f.IsCondition && f.Keyword.Length > 0).ToList();

        // the instance locations of the leaf failures under each applicator failure, by the evaluation path of that failure: a
        // trie of the evaluation paths of the applicator failures, and each leaf walks it once, so no prefix of a path is built
        var trie = new PathNode();
        foreach (var failure in failures.Where(f => Applicators.Contains(f.Keyword)))
        {
            var node = trie;
            foreach (var segment in new SegmentWalker(failure.EvaluationPath))
            {
                var below = node.Children.GetAlternateLookup<ReadOnlySpan<char>>();
                if (!below.TryGetValue(segment, out var child))
                {
                    child = new PathNode();
                    node.Children[segment.ToString()] = child;
                }

                node = child;
            }

            node.Leaves ??= [];
        }

        foreach (var leaf in failures.Where(f => !Applicators.Contains(f.Keyword)))
        {
            var node = trie;
            foreach (var segment in new SegmentWalker(leaf.EvaluationPath))
            {
                if (
                    !node
                        .Children.GetAlternateLookup<ReadOnlySpan<char>>()
                        .TryGetValue(segment, out node!)
                )
                {
                    break;
                }

                node.Leaves?.Add(leaf.InstanceLocation);
            }
        }

        trie.SortLeaves();
        var findings = new List<Finding>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var failure in failures)
        {
            if (
                Applicators.Contains(failure.Keyword)
                && NodeOf(trie, failure.EvaluationPath).Leaves is { } leaves
                && HoldsAtOrBelow(leaves, failure.InstanceLocation)
            )
            {
                continue;
            }

            var text = $"{failure.Keyword}: {failure.Message} (OT-OAS-001)";
            if (seen.Add($"{failure.InstanceLocation}|{text}"))
            {
                findings.Add(new Finding("schema", failure.InstanceLocation, text));
            }
        }

        // The schema refuses the document and no failure names a keyword (the results could not describe a member name of
        // it): the document is refused, once, where it failed, and is never reported as valid.
        if (
            findings.Count == 0
            && (
                refused.FirstOrDefault(f => !f.IsCondition)
                ?? (refused.Count > 0 ? refused[0] : null)
            )
                is { } unexplained
        )
        {
            findings.Add(
                new Finding(
                    "schema",
                    refused.FirstOrDefault(f => !f.IsCondition)?.InstanceLocation ?? string.Empty,
                    $"the schema refuses this document: {unexplained.Message} (OT-OAS-001)"
                )
            );
        }

        return findings;
    }

    /// <summary>A place in the trie of the evaluation paths of the applicator failures.</summary>
    private sealed class PathNode
    {
        public Dictionary<string, PathNode> Children { get; } = new(StringComparer.Ordinal);

        /// <summary>The instance locations of the leaf failures under this path; null when no applicator failure has this path.</summary>
        public List<string>? Leaves { get; set; }

        /// <summary>Sorts the leaves of this node and of every node below it, with no recursion.</summary>
        public void SortLeaves()
        {
            var pending = new Stack<PathNode>();
            pending.Push(this);
            while (pending.Count > 0)
            {
                var node = pending.Pop();
                node.Leaves?.Sort(StringComparer.Ordinal);
                foreach (var child in node.Children.Values)
                {
                    pending.Push(child);
                }
            }
        }
    }

    private static PathNode NodeOf(PathNode root, string path)
    {
        var node = root;
        foreach (var segment in new SegmentWalker(path))
        {
            node = node.Children.GetAlternateLookup<ReadOnlySpan<char>>()[segment];
        }

        return node;
    }

    /// <summary>The segments of an evaluation path such as <c>/properties/a/allOf/0</c>, each as a span of it.</summary>
    private ref struct SegmentWalker
    {
        private readonly string _path;
        private int _position;

        public SegmentWalker(string path)
        {
            _path = path;
            _position = path.Length > 0 && path[0] == '/' ? 1 : 0;
            Current = default;
        }

        public ReadOnlySpan<char> Current { get; private set; }

        public readonly SegmentWalker GetEnumerator() => this;

        public bool MoveNext()
        {
            if (_position >= _path.Length)
            {
                return false;
            }

            var end = _path.IndexOf('/', _position);
            end = end < 0 ? _path.Length : end;
            Current = _path.AsSpan(_position, end - _position);
            _position = end + 1;
            return true;
        }
    }

    /// <summary>True when the sorted <paramref name="locations"/> hold <paramref name="place"/> or a location below it.</summary>
    internal static bool HoldsAtOrBelow(List<string> locations, string place)
    {
        if (place.Length == 0)
        {
            return locations.Count > 0;
        }

        if (locations.BinarySearch(place, StringComparer.Ordinal) >= 0)
        {
            return true;
        }

        var below = place + "/";
        var at = locations.BinarySearch(below, StringComparer.Ordinal);
        at = at >= 0 ? at : ~at;
        return at < locations.Count && locations[at].StartsWith(below, StringComparison.Ordinal);
    }

    private static void CheckOperationIds(
        JsonObject document,
        List<Finding> findings,
        FindingBudget budget
    )
    {
        // the places are kept as what they are made of, and a pointer is built for a finding only
        var seen = new Dictionary<string, OperationAt>(StringComparer.Ordinal);
        foreach (var (place, operation) in Operations(document))
        {
            if (MergedDocumentRules.StringOf(operation["operationId"]) is not { } id)
            {
                continue;
            }

            if (seen.TryAdd(id, place))
            {
                continue;
            }

            if (!budget.TryTake(place.PointerLength + "/operationId".Length))
            {
                return;
            }

            findings.Add(
                new Finding(
                    "duplicate-operation-id",
                    place.Pointer() + "/operationId",
                    $"the operationId '{CatalogSchema.Quoted(id)}' is already used at {CatalogSchema.Quoted(seen[id].Pointer() + "/operationId")} (OT-OAS-002)"
                )
            );
        }
    }

    private static void CheckComponentNames(
        JsonObject document,
        List<Finding> findings,
        FindingBudget budget
    )
    {
        if (document["components"] is not JsonObject components)
        {
            return;
        }

        foreach (var (bucket, map) in components)
        {
            if (map is not JsonObject names)
            {
                continue;
            }

            // the first name of each folded name: its pointer is built only for a finding
            var folded = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var name in names.Select(p => p.Key))
            {
                var key = name.ToLowerInvariant();
                if (folded.TryAdd(key, name))
                {
                    continue;
                }

                var prefix = "/components/" + CatalogChecker.Escape(bucket) + "/";
                if (!budget.TryTake(prefix.Length + NodeWalk.SegmentLength(name) - 1))
                {
                    return;
                }

                findings.Add(
                    new Finding(
                        "duplicate-component-name",
                        prefix + CatalogChecker.Escape(name),
                        $"the component name '{CatalogSchema.Quoted(name)}' collides under ASCII case folding with {CatalogSchema.Quoted(prefix + CatalogChecker.Escape(folded[key]))} (OT-OAS-004)"
                    )
                );
            }
        }
    }

    private static void CheckPathParameters(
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
            if (item is not JsonObject pathItem)
            {
                continue;
            }

            var declared = new HashSet<string>(StringComparer.Ordinal);
            CollectParameters(pathItem["parameters"] as JsonArray, declared);
            var names = PathParameter()
                .Matches(template)
                .Select(m => m.Groups[1].Value)
                .Distinct(StringComparer.Ordinal)
                .ToList();
            foreach (var (method, operation) in pathItem)
            {
                if (operation is not JsonObject op || !IsMethod(method))
                {
                    continue;
                }

                var local = new HashSet<string>(declared, StringComparer.Ordinal);
                CollectParameters(op["parameters"] as JsonArray, local);
                string? at = null;
                foreach (var name in names.Where(n => !local.Contains(n)))
                {
                    if (
                        !budget.TryTake(
                            "/paths".Length + NodeWalk.SegmentLength(template) + 1 + method.Length
                        )
                    )
                    {
                        return;
                    }

                    at ??= "/paths/" + CatalogChecker.Escape(template) + "/" + method;
                    findings.Add(
                        new Finding(
                            "undeclared-path-parameter",
                            at,
                            $"path parameter '{{{CatalogSchema.Quoted(name)}}}' is not declared (OT-OAS-005)"
                        )
                    );
                }
            }
        }
    }

    private static void CollectParameters(JsonArray? parameters, HashSet<string> names)
    {
        if (parameters is null)
        {
            return;
        }

        foreach (var parameter in parameters)
        {
            if (
                parameter is JsonObject obj
                && MergedDocumentRules.StringOf(obj["in"]) == "path"
                && MergedDocumentRules.StringOf(obj["name"]) is { } name
            )
            {
                names.Add(name);
            }
        }
    }

    // Every value of the document, parents first and in document order, without recursion: a document is as deep as
    // MaxJsonDepth allows and a small stack must not decide that. The pointer is built only for a finding.
    private static void CheckMediaTypes(
        JsonObject document,
        List<Finding> findings,
        FindingBudget budget
    )
    {
        var walk = new NodeWalk();
        foreach (var node in walk.Nodes(document))
        {
            if (node is not JsonObject { } obj || obj["content"] is not JsonObject content)
            {
                continue;
            }

            foreach (var type in content.Select(p => p.Key))
            {
                if (MediaType().IsMatch(type) || type == "*/*")
                {
                    continue;
                }

                if (
                    !budget.TryTake(
                        walk.PointerLength + "/content".Length + NodeWalk.SegmentLength(type)
                    )
                )
                {
                    return;
                }

                findings.Add(
                    new Finding(
                        "invalid-media-type",
                        walk.Pointer() + "/content/" + CatalogChecker.Escape(type),
                        $"'{CatalogSchema.Quoted(type)}' is not a media type (OT-OAS-006)"
                    )
                );
            }
        }
    }

    /// <summary>The place of an operation: the section (<c>paths</c> or <c>webhooks</c>), the key of the path item and the method.</summary>
    private readonly record struct OperationAt(string Section, string Key, string Method)
    {
        public int PointerLength =>
            1 + Section.Length + NodeWalk.SegmentLength(Key) + 1 + Method.Length;

        public string Pointer() => "/" + Section + "/" + CatalogChecker.Escape(Key) + "/" + Method;
    }

    private static IEnumerable<(OperationAt Place, JsonObject Operation)> Operations(
        JsonObject document
    )
    {
        if (document["paths"] is JsonObject paths)
        {
            foreach (var (template, item) in paths)
            {
                if (item is not JsonObject pathItem)
                {
                    continue;
                }

                foreach (var (method, operation) in pathItem)
                {
                    if (operation is JsonObject op && IsMethod(method))
                    {
                        yield return (new OperationAt("paths", template, method), op);
                    }
                }
            }
        }

        if (document["webhooks"] is JsonObject webhooks)
        {
            foreach (var (name, item) in webhooks)
            {
                if (item is not JsonObject pathItem)
                {
                    continue;
                }

                foreach (var (method, operation) in pathItem)
                {
                    if (operation is JsonObject op && IsMethod(method))
                    {
                        yield return (new OperationAt("webhooks", name, method), op);
                    }
                }
            }
        }
    }

    private static bool IsMethod(string name) =>
        name
            is "get"
                or "put"
                or "post"
                or "delete"
                or "options"
                or "head"
                or "patch"
                or "trace"
                or "query";

    [GeneratedRegex(@"^3\.2\.[0-9]+(-.+)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex OpenApi32();

    [GeneratedRegex(@"\{([A-Za-z0-9._-]+)\}", RegexOptions.CultureInvariant)]
    private static partial Regex PathParameter();

    [GeneratedRegex(
        @"^[A-Za-z0-9][A-Za-z0-9!#$&^_.+-]*/[A-Za-z0-9][A-Za-z0-9!#$&^_.+-]*(;.+)?\z",
        RegexOptions.CultureInvariant
    )]
    private static partial Regex MediaType();
}
