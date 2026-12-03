using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace CatalogCheck;

/// <summary>
/// Checks one catalog document: JSON well-formedness, the schema, then the cross rules of
/// spec/catalog.md that a schema cannot express. Every fault is a <see cref="Finding"/> with a code of the
/// closed list of section 12.
/// </summary>
internal sealed partial class CatalogChecker
{
    private const string SUPPORTED_MAJOR = "1";
    private const int SUPPORTED_MINOR = 0;
    private const int MAX_DEPTH = 256;

    private static readonly JsonDocumentOptions DocumentOptions = new()
    {
        AllowDuplicateProperties = false,
        MaxDepth = MAX_DEPTH,
    };

    private readonly CatalogSchema _schema;

    /// <summary>Creates a checker over the schema text of <c>spec/catalog.schema.json</c>.</summary>
    public CatalogChecker(string schemaText) => _schema = new CatalogSchema(schemaText);

    /// <summary>The faults of a catalog document, empty when it conforms.</summary>
    public IReadOnlyList<Finding> Check(string catalogText)
    {
        ArgumentNullException.ThrowIfNull(catalogText);
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(catalogText, DocumentOptions);
        }
        catch (JsonException e)
        {
            return [new Finding("schema", string.Empty, $"not JSON: {e.Message}")];
        }
        catch (InvalidOperationException e)
        {
            // the parser reads the member names to find a repeated one, and a name with an unpaired surrogate escape is not text
            return [new Finding("schema", string.Empty, $"not JSON text: {e.Message}")];
        }

        using (document)
        {
            var numbers = new List<Finding>();
            CheckNumbers(document.RootElement, string.Empty, numbers);
            var texts = new List<Finding>();
            var readable = TextRules.Check(document.RootElement, texts);
            IReadOnlyList<Finding> shape = readable ? _schema.Validate(document.RootElement) : [];
            if (numbers.Count > 0 || texts.Count > 0 || shape.Count > 0)
            {
                return
                [
                    .. numbers
                        .Concat(texts)
                        .Concat(shape)
                        .OrderBy(f => f.Path, StringComparer.Ordinal),
                ];
            }
        }

        var catalog = JsonNode.Parse(catalogText, documentOptions: DocumentOptions)!.AsObject();
        var version = (string)catalog["format"]!;
        if (!IsSupported(version))
        {
            return
            [
                new Finding(
                    "unsupported-format",
                    "/format",
                    $"'{version}' is not a catalog format this specification reads: the major is {SUPPORTED_MAJOR} and the highest minor is {SUPPORTED_MINOR.ToString(CultureInfo.InvariantCulture)} (OT-CAT-002)"
                ),
            ];
        }

        var findings = new List<Finding>();
        var types = new TypeRules(CatalogModel.Read(catalog), findings);
        types.Run();
        new ServiceRules(catalog, types, findings).Run();
        types.CheckClosedUses(
            [.. (catalog["closedUses"]?.AsArray() ?? []).Select(u => (string)u!)],
            ServiceExpressions(catalog)
        );
        ClientDefaultRules.Check(catalog, findings);
        return
        [
            .. findings
                .OrderBy(f => f.Path, StringComparer.Ordinal)
                .ThenBy(f => f.Code, StringComparer.Ordinal)
                .ThenBy(f => f.Message, StringComparer.Ordinal),
        ];
    }

    /// <summary>The parameter, request and response types of every operation of every service and hub.</summary>
    private static List<string> ServiceExpressions(JsonObject catalog) =>
        [
            .. catalog["services"]!
                .AsArray()
                .SelectMany(s =>
                    s!["operations"]!
                        .AsArray()
                        .Concat(s["hubs"]!.AsArray().SelectMany(h => h!["operations"]!.AsArray()))
                )
                .SelectMany(o =>
                    new[] { (string?)o!["request"], (string?)o["response"] }.Concat(
                        o["parameters"]!.AsArray().Select(p => (string?)p!["type"])
                    )
                )
                .OfType<string>(),
        ];

    [GeneratedRegex("^(0|-?[1-9][0-9]*)$", RegexOptions.CultureInvariant)]
    private static partial Regex CanonicalInteger();

    private static bool IsSupported(string version)
    {
        var parts = version.Split('.');
        return parts[0] == SUPPORTED_MAJOR
            && int.TryParse(parts[1], CultureInfo.InvariantCulture, out var minor)
            && minor <= SUPPORTED_MINOR;
    }

    /// <summary>A catalog holds integers only, written without a fraction, an exponent or a leading zero.</summary>
    private static void CheckNumbers(JsonElement element, string path, List<Finding> findings)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Number:
                if (!CanonicalInteger().IsMatch(element.GetRawText()))
                {
                    findings.Add(
                        new Finding(
                            "schema",
                            path,
                            $"the number '{element.GetRawText()}' is not an integer in canonical text: a catalog holds no fraction, exponent or leading zero (OT-CAT-001)"
                        )
                    );
                }

                break;
            case JsonValueKind.Object:
                foreach (var property in element.EnumerateObject())
                {
                    CheckNumbers(property.Value, path + "/" + Escape(property.Name), findings);
                }

                break;
            case JsonValueKind.Array:
                var index = 0;
                foreach (var item in element.EnumerateArray())
                {
                    CheckNumbers(
                        item,
                        path + "/" + (index++).ToString(CultureInfo.InvariantCulture),
                        findings
                    );
                }

                break;
            default:
                break;
        }
    }

    /// <summary>A member name as a segment of a JSON pointer.</summary>
    internal static string Escape(string key) =>
        key.Replace("~", "~0", StringComparison.Ordinal)
            .Replace("/", "~1", StringComparison.Ordinal);
}
