using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Json.Schema;

namespace OpenTransport.Validation;

/// <summary>
/// Structural validation of an OpenAPI 3.2 document against the official schema, plus the semantic rules
/// that are cheap to check: unique operationIds, in-document <c>$ref</c> resolution, component name
/// uniqueness, path-template parameters declared, and media-type keys.
/// </summary>
internal sealed partial class OpenApiValidator
{
    private readonly JsonSchema _schema;
    private readonly ValidationOptions _options;
    private readonly JsonDocumentOptions _documentOptions;

    public OpenApiValidator(ValidationOptions? options = null)
    {
        _options = options ?? ValidationOptions.Default;
        _schema = JsonSchema.FromText(
            EmbeddedSchemas.OpenApi32,
            new BuildOptions { SchemaRegistry = new SchemaRegistry() }
        );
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
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(text, _documentOptions);
        }
        catch (JsonException e)
        {
            return [new Finding("schema", string.Empty, $"not JSON: {e.Message} (OT-OAS-001)")];
        }
        catch (InvalidOperationException e)
        {
            return
            [
                new Finding("schema", string.Empty, $"not JSON text: {e.Message} (OT-OAS-001)"),
            ];
        }

        using (document)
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
            var openapi = document.RootElement.TryGetProperty("openapi", out var version)
                ? version.GetString()
                : null;
            if (openapi is null || !OpenApi32().IsMatch(openapi))
            {
                findings.Add(
                    new Finding(
                        "unsupported-openapi",
                        "/openapi",
                        $"'{openapi}' is not OpenAPI 3.2 (OT-OAS-010)"
                    )
                );
            }

            var node = JsonNode.Parse(text, documentOptions: _documentOptions)!.AsObject();
            CheckOperationIds(node, findings);
            CheckComponentNames(node, findings);
            CheckRefs(node, findings);
            CheckPathParameters(node, findings);
            CheckMediaTypes(node, findings);
            return
            [
                .. findings
                    .OrderBy(f => f.Path, StringComparer.Ordinal)
                    .ThenBy(f => f.Code, StringComparer.Ordinal)
                    .ThenBy(f => f.Message, StringComparer.Ordinal),
            ];
        }
    }

    private List<Finding> SchemaFindings(JsonElement catalog)
    {
        var results = _schema.Evaluate(
            catalog,
            new EvaluationOptions { OutputFormat = OutputFormat.List }
        );
        if (results.IsValid)
        {
            return [];
        }

        var findings = new List<Finding>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var detail in results.Details ?? [])
        {
            if (detail.IsValid || detail.Errors is null)
            {
                continue;
            }

            var path = detail.EvaluationPath.ToString();
            if (
                path.Contains("/if/", StringComparison.Ordinal)
                || path.EndsWith("/if", StringComparison.Ordinal)
            )
            {
                continue;
            }

            foreach (var (keyword, message) in detail.Errors)
            {
                var instance = detail.InstanceLocation.ToString();
                var text = $"{keyword}: {message} (OT-OAS-001)";
                if (seen.Add($"{instance}|{text}"))
                {
                    findings.Add(new Finding("schema", instance, text));
                }
            }
        }

        return findings;
    }

    private static void CheckOperationIds(JsonObject document, List<Finding> findings)
    {
        var seen = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (pointer, operation) in Operations(document))
        {
            if (operation["operationId"] is not JsonValue idValue)
            {
                continue;
            }

            var id = idValue.GetValue<string>();
            var at = pointer + "/operationId";
            if (!seen.TryAdd(id, at))
            {
                findings.Add(
                    new Finding(
                        "duplicate-operation-id",
                        at,
                        $"the operationId '{id}' is already used at {seen[id]} (OT-OAS-002)"
                    )
                );
            }
        }
    }

    private static void CheckComponentNames(JsonObject document, List<Finding> findings)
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

            var folded = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var name in names.Select(p => p.Key))
            {
                var pointer =
                    "/components/"
                    + CatalogChecker.Escape(bucket)
                    + "/"
                    + CatalogChecker.Escape(name);
                var key = name.ToLowerInvariant();
                if (!folded.TryAdd(key, pointer))
                {
                    findings.Add(
                        new Finding(
                            "duplicate-component-name",
                            pointer,
                            $"the component name '{name}' collides under ASCII case folding with {folded[key]} (OT-OAS-004)"
                        )
                    );
                }
            }
        }
    }

    private static void CheckRefs(JsonObject document, List<Finding> findings)
    {
        WalkRefs(document, string.Empty, document, findings, 0);
    }

    private static void WalkRefs(
        JsonNode? node,
        string path,
        JsonObject root,
        List<Finding> findings,
        int depth
    )
    {
        if (node is null || depth > 256)
        {
            return;
        }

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
                    WalkRefs(
                        child,
                        path + "/" + CatalogChecker.Escape(key),
                        root,
                        findings,
                        depth + 1
                    );
                }

                break;
            case JsonArray array:
                var index = 0;
                foreach (var child in array)
                {
                    WalkRefs(
                        child,
                        path + "/" + index.ToString(CultureInfo.InvariantCulture),
                        root,
                        findings,
                        depth + 1
                    );
                    index++;
                }

                break;
            default:
                break;
        }
    }

    private static JsonNode? Resolve(JsonObject root, string pointer)
    {
        if (pointer.Length == 0 || pointer == "#")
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

    private static void CheckPathParameters(JsonObject document, List<Finding> findings)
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
            var names = PathParameter().Matches(template).Select(m => m.Groups[1].Value).ToList();
            foreach (var (method, operation) in pathItem)
            {
                if (operation is not JsonObject op || !IsMethod(method))
                {
                    continue;
                }

                var local = new HashSet<string>(declared, StringComparer.Ordinal);
                CollectParameters(op["parameters"] as JsonArray, local);
                foreach (var name in names)
                {
                    if (!local.Contains(name))
                    {
                        findings.Add(
                            new Finding(
                                "undeclared-path-parameter",
                                "/paths/" + CatalogChecker.Escape(template) + "/" + method,
                                $"path parameter '{{{name}}}' is not declared (OT-OAS-005)"
                            )
                        );
                    }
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
                && obj["in"] is JsonValue loc
                && loc.GetValue<string>() == "path"
                && obj["name"] is JsonValue name
            )
            {
                names.Add(name.GetValue<string>());
            }
        }
    }

    private static void CheckMediaTypes(JsonObject document, List<Finding> findings)
    {
        WalkMedia(document, string.Empty, findings);
    }

    private static void WalkMedia(JsonNode? node, string path, List<Finding> findings)
    {
        if (node is JsonObject obj)
        {
            if (obj["content"] is JsonObject content)
            {
                foreach (var type in content.Select(p => p.Key))
                {
                    if (!MediaType().IsMatch(type) && type != "*/*")
                    {
                        findings.Add(
                            new Finding(
                                "invalid-media-type",
                                path + "/content/" + CatalogChecker.Escape(type),
                                $"'{type}' is not a media type (OT-OAS-006)"
                            )
                        );
                    }
                }
            }

            foreach (var (key, child) in obj)
            {
                WalkMedia(child, path + "/" + CatalogChecker.Escape(key), findings);
            }
        }
        else if (node is JsonArray array)
        {
            var index = 0;
            foreach (var child in array)
            {
                WalkMedia(
                    child,
                    path + "/" + index.ToString(CultureInfo.InvariantCulture),
                    findings
                );
                index++;
            }
        }
    }

    private static IEnumerable<(string Pointer, JsonObject Operation)> Operations(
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
                        yield return (
                            "/paths/" + CatalogChecker.Escape(template) + "/" + method,
                            op
                        );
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
                        yield return (
                            "/webhooks/" + CatalogChecker.Escape(name) + "/" + method,
                            op
                        );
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

    [GeneratedRegex(@"^3\.2\.\d+(-.+)?$", RegexOptions.CultureInvariant)]
    private static partial Regex OpenApi32();

    [GeneratedRegex(@"\{([A-Za-z0-9._-]+)\}", RegexOptions.CultureInvariant)]
    private static partial Regex PathParameter();

    [GeneratedRegex(
        @"^[A-Za-z0-9][A-Za-z0-9!#$&^_.+-]*/[A-Za-z0-9][A-Za-z0-9!#$&^_.+-]*(;.+)?$",
        RegexOptions.CultureInvariant
    )]
    private static partial Regex MediaType();
}
