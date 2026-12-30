// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace OpenTransport.Validation;

/// <summary>
/// Checks one catalog document: JSON well-formedness, the schema, then the cross rules of
/// spec/catalog.md that a schema cannot express. Every fault is a <see cref="Finding"/> with a code of the
/// closed list of section 12.
/// </summary>
public sealed partial class CatalogChecker
{
    private const string SUPPORTED_MAJOR = "1";
    private const int SUPPORTED_MINOR = 1;

    /// <summary>JSON parser maximum depth of the catalog specification.</summary>
    public const int DEFAULT_MAX_JSON_DEPTH = 256;

    private readonly CatalogSchema _schema;

    // The packed schema, kept beside a schema the caller supplied. The rules after the schema read what the packed
    // schema guarantees (a format, the types, the services, each in its shape); a schema that accepts more than that
    // would give them a document they cannot read. Null when the checker's schema is the packed one.
    private readonly CatalogSchema? _packedShape;
    private readonly ValidationOptions _options;
    private readonly JsonDocumentOptions _documentOptions;

    /// <summary>Creates a checker over the schema text of <c>spec/catalog.schema.json</c>.</summary>
    /// <remarks>
    /// The rules after the schema are written against the packed schema. A document the given schema accepts and the
    /// packed schema refuses is reported with the findings of the packed schema, and the rules do not read it. The
    /// schema text is judged before the engine reads it (<see cref="SuppliedSchema"/>): its size, its one strict JSON
    /// form, the longest chain of its subschemas and the number of subschemas its references expand to, so that no
    /// schema text takes the stack, the memory or the time of the process out of proportion to its size.
    /// </remarks>
    /// <exception cref="ArgumentException">The schema text does not compile (not JSON, nested deeper than 64 levels, longer than 48 KiB of UTF-8, an unpaired surrogate escape, a chain of subschemas or an expansion over the limit, a reference that leaves the text or is not followed, an unresolvable reference, an invalid pattern).</exception>
    public CatalogChecker(string schemaText)
        : this(schemaText, ValidationOptions.Default) { }

    /// <summary>Creates a checker over the packed catalog schema.</summary>
    public CatalogChecker()
        : this(EmbeddedSchemas.Catalog, ValidationOptions.Default) { }

    /// <summary>Creates a checker over the packed catalog schema with the given limits.</summary>
    public CatalogChecker(ValidationOptions options)
        : this(EmbeddedSchemas.Catalog, options) { }

    /// <summary>Creates a checker over the schema text with the given limits.</summary>
    /// <remarks>
    /// The rules after the schema are written against the packed schema. A document the given schema accepts and the
    /// packed schema refuses is reported with the findings of the packed schema, and the rules do not read it. The
    /// schema text is judged before the engine reads it (<see cref="SuppliedSchema"/>): its size, its one strict JSON
    /// form, the longest chain of its subschemas and the number of subschemas its references expand to, so that no
    /// schema text takes the stack, the memory or the time of the process out of proportion to its size.
    /// </remarks>
    /// <exception cref="ArgumentException">The schema text does not compile (not JSON, nested deeper than 64 levels, longer than 48 KiB of UTF-8, an unpaired surrogate escape, a chain of subschemas or an expansion over the limit, a reference that leaves the text or is not followed, an unresolvable reference, an invalid pattern).</exception>
    public CatalogChecker(string schemaText, ValidationOptions options)
    {
        ArgumentNullException.ThrowIfNull(schemaText);
        ArgumentNullException.ThrowIfNull(options);
        _schema = new CatalogSchema(schemaText);
        var packed = EmbeddedSchemas.Catalog;
        _packedShape = string.Equals(schemaText, packed, StringComparison.Ordinal) ? null : new CatalogSchema(packed);
        _options = options;
        _documentOptions = new JsonDocumentOptions
        {
            AllowDuplicateProperties = false,
            MaxDepth = options.MaxJsonDepth > 0 ? options.MaxJsonDepth : DEFAULT_MAX_JSON_DEPTH,
        };
    }

    /// <summary>The faults of a catalog document, empty when it conforms.</summary>
    /// <exception cref="InvalidOperationException">The checker was given a schema text the engine compiles but cannot evaluate, for example a pattern of the schema that does not finish matching in time.</exception>
    public IReadOnlyList<Finding> Check(string catalogText)
    {
        ArgumentNullException.ThrowIfNull(catalogText);
        if (
            _options.MaxDocumentBytes > 0
            && DocumentGate.Utf8Length(catalogText) is var bytes
            && bytes > _options.MaxDocumentBytes
        )
        {
            return
            [
                new Finding(
                    "schema",
                    string.Empty,
                    $"the document is {bytes.ToString(CultureInfo.InvariantCulture)} bytes and the limit is {_options.MaxDocumentBytes.ToString(CultureInfo.InvariantCulture)}"
                ),
            ];
        }

        // an unpaired surrogate in a string value is the catalog's own rule (invalid-text, OT-CAT-011), not a refusal here
        if (DocumentGate.Check(catalogText, _documentOptions.MaxDepth, DocumentGateMode.Catalog) is { } fault)
        {
            return [new Finding("schema", string.Empty, fault)];
        }

        return CheckWellFormed(catalogText);
    }

    /// <summary>The checks after <see cref="DocumentGate"/> has passed the text.</summary>
    internal IReadOnlyList<Finding> CheckWellFormed(string catalogText)
    {
        var budget = FindingBudget.For(_options, catalogText.Length);
        using (var document = JsonDocument.Parse(catalogText, _documentOptions))
        {
            var numbers = new List<Finding>();
            CheckNumbers(document.RootElement, string.Empty, numbers, budget);
            var texts = new List<Finding>();
            var readable = TextRules.Check(document.RootElement, texts, budget);
            // the schema is read when the document is readable and the findings so far left room for its findings
            var schemaRuns = readable && !budget.Exhausted;
            var shape = schemaRuns ? _schema.Validate(document.RootElement, _documentOptions.MaxDepth) : [];
            if (schemaRuns && shape.Count == 0 && _packedShape is not null)
            {
                shape = _packedShape.Validate(document.RootElement, _documentOptions.MaxDepth);
            }

            shape = budget.Take(shape);
            if (numbers.Count > 0 || texts.Count > 0 || shape.Count > 0 || budget.Exhausted)
            {
                var early = numbers
                    .Concat(texts)
                    .Concat(shape)
                    .OrderBy(f => f.Path, StringComparer.Ordinal)
                    .ThenBy(f => f.Code, StringComparer.Ordinal)
                    .ThenBy(f => f.Message, StringComparer.Ordinal)
                    .ToList();
                early.AddRange(Summary(budget));
                return early;
            }
        }

        var catalog = JsonNode.Parse(catalogText, documentOptions: _documentOptions)!.AsObject();
        var version = (string)catalog["format"]!;
        if (!IsSupported(version, out var minor))
        {
            return
            [
                new Finding(
                    "unsupported-format",
                    "/format",
                    $"'{CatalogSchema.Quoted(version)}' is not a catalog format this specification reads: the major is {SUPPORTED_MAJOR} and the highest minor is {SUPPORTED_MINOR.ToString(CultureInfo.InvariantCulture)} (OT-CAT-002)"
                ),
            ];
        }

        var findings = new List<Finding>();
        var types = new TypeRules(CatalogModel.Read(catalog), findings, minor);
        types.Run();
        new ServiceRules(catalog, types, findings, minor).Run();
        types.CheckClosedUses(
            [.. (catalog["closedUses"]?.AsArray() ?? []).Select(u => (string)u!)],
            ServiceExpressions(catalog)
        );
        ClientDefaultRules.Check(catalog, findings, types);
        var sorted = budget.Take(
            findings
                .OrderBy(f => f.Path, StringComparer.Ordinal)
                .ThenBy(f => f.Code, StringComparer.Ordinal)
                .ThenBy(f => f.Message, StringComparer.Ordinal)
        );
        sorted.AddRange(Summary(budget));
        return sorted;
    }

    /// <summary>The one finding that says the rest are not listed, or none.</summary>
    internal static IEnumerable<Finding> Summary(FindingBudget budget) =>
        budget.Summary() is { } summary ? [summary] : [];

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
                    // a file-download has no response
                    new[] { (string?)o!["request"], (string?)o["response"] }.Concat(
                        o["parameters"]!.AsArray().Select(p => (string?)p!["type"])
                    )
                )
                .OfType<string>(),
        ];

    [GeneratedRegex(@"^(0|-?[1-9][0-9]*)\z", RegexOptions.CultureInvariant)]
    private static partial Regex CanonicalInteger();

    private static bool IsSupported(string version, out int minor)
    {
        minor = 0;
        var parts = version.Split('.');
        return parts[0] == SUPPORTED_MAJOR
            && int.TryParse(parts[1], CultureInfo.InvariantCulture, out minor)
            && minor <= SUPPORTED_MINOR;
    }

    /// <summary>The most characters of an integer token, sign included: <c>-170141183460469231731687303715884105728</c>, the minimum of an <c>int128</c>.</summary>
    internal const int MAX_INTEGER_CHARACTERS = 40;

    /// <summary>A catalog holds integers only, written without a fraction, an exponent or a leading zero.</summary>
    /// <param name="root">The document, or the catalog inside one.</param>
    /// <param name="prefix">The pointer of <paramref name="root"/> in the document the findings are given for.</param>
    /// <param name="findings">Where the findings go.</param>
    /// <param name="budget">What a finding takes before its pointer is built.</param>
    internal static void CheckNumbers(JsonElement root, string prefix, List<Finding> findings, FindingBudget budget)
    {
        var walk = new ElementWalk();
        foreach (var element in walk.Values(root))
        {
            if (element.ValueKind != JsonValueKind.Number)
            {
                continue;
            }

            var raw = element.GetRawText();
            var tooLong = raw.Length > MAX_INTEGER_CHARACTERS;
            if (!tooLong && CanonicalInteger().IsMatch(raw))
            {
                continue;
            }

            if (!budget.TryTake(prefix.Length + walk.PointerLength))
            {
                return;
            }

            findings.Add(
                new Finding(
                    "schema",
                    prefix + walk.Pointer(),
                    tooLong
                        ? $"the number '{CatalogSchema.Quoted(raw)}' has {raw.Length.ToString(CultureInfo.InvariantCulture)} characters and the most is {MAX_INTEGER_CHARACTERS.ToString(CultureInfo.InvariantCulture)}: the widest value a catalog holds is the minimum of an int128 (OT-CAT-001)"
                        : $"the number '{raw}' is not an integer in canonical text: a catalog holds no fraction, exponent or leading zero (OT-CAT-001)"
                )
            );
        }
    }

    /// <summary>The faults of a catalog document given as UTF-8 bytes.</summary>
    /// <exception cref="InvalidOperationException">The checker was given a schema text the engine compiles but cannot evaluate, for example a pattern of the schema that does not finish matching in time.</exception>
    public IReadOnlyList<Finding> Check(ReadOnlySpan<byte> utf8)
    {
        if (_options.MaxDocumentBytes > 0 && utf8.Length > _options.MaxDocumentBytes)
        {
            return
            [
                new Finding(
                    "schema",
                    string.Empty,
                    $"the document is {utf8.Length.ToString(CultureInfo.InvariantCulture)} bytes and the limit is {_options.MaxDocumentBytes.ToString(CultureInfo.InvariantCulture)}"
                ),
            ];
        }

        if (DocumentGate.Check(utf8, _documentOptions.MaxDepth, DocumentGateMode.Catalog) is { } fault)
        {
            return [new Finding("schema", string.Empty, fault)];
        }

        return CheckWellFormed(Encoding.UTF8.GetString(utf8));
    }

    /// <summary>The faults of a catalog document read from a stream. The stream is consumed.</summary>
    /// <exception cref="InvalidOperationException">The checker was given a schema text the engine compiles but cannot evaluate, for example a pattern of the schema that does not finish matching in time.</exception>
    public IReadOnlyList<Finding> Check(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        var limit = DocumentGate.ReadLimit(_options.MaxDocumentBytes);
        return DocumentGate.ReadAtMost(stream, limit) is { } bytes
            ? Check(bytes.AsSpan())
            :
            [
                new Finding(
                    "schema",
                    string.Empty,
                    $"the document is more than {limit.ToString(CultureInfo.InvariantCulture)} bytes and the limit is {limit.ToString(CultureInfo.InvariantCulture)}"
                ),
            ];
    }

    /// <summary>A member name as a segment of a JSON pointer.</summary>
    internal static string Escape(string key) =>
        key.Replace("~", "~0", StringComparison.Ordinal).Replace("/", "~1", StringComparison.Ordinal);
}
