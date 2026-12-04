using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace OpenTransport.Validation;

/// <summary>
/// Classifies a JSON document as an OpenTransport catalog or an OpenAPI 3.2 document and runs the matching
/// rules. Input is a string, UTF-8 bytes or a stream; output is a deterministic list of findings.
/// </summary>
public sealed class SpecValidator
{
    private readonly ValidationOptions _options;
    private readonly CatalogChecker _catalog;
    private readonly OpenApiValidator _openApi;

    /// <summary>Creates a validator with the spec defaults.</summary>
    public SpecValidator()
        : this(ValidationOptions.Default) { }

    /// <summary>Creates a validator with the given limits.</summary>
    public SpecValidator(ValidationOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _options = options;
        _catalog = new CatalogChecker(options);
        _openApi = new OpenApiValidator(options);
    }

    /// <summary>Validates the document text.</summary>
    public ValidationResult Validate(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (
            _options.MaxDocumentBytes > 0
            && Encoding.UTF8.GetByteCount(text) > _options.MaxDocumentBytes
        )
        {
            return new ValidationResult(
                DocumentKind.Unknown,
                [
                    new Finding(
                        "schema",
                        string.Empty,
                        $"the document is {Encoding.UTF8.GetByteCount(text).ToString(System.Globalization.CultureInfo.InvariantCulture)} bytes and the limit is {_options.MaxDocumentBytes.ToString(System.Globalization.CultureInfo.InvariantCulture)}"
                    ),
                ]
            );
        }

        var kind = _options.Kind == DocumentKind.Unknown ? Detect(text) : _options.Kind;
        IReadOnlyList<Finding> findings = kind switch
        {
            DocumentKind.Catalog => _catalog.Check(text),
            DocumentKind.OpenApi32 => _openApi.Check(text),
            DocumentKind.Merged => Merge(text),
            _ =>
            [
                new Finding(
                    "unknown-document",
                    string.Empty,
                    "the document is not an OpenTransport catalog (format 1.x) and not OpenAPI 3.2"
                ),
            ],
        };
        if (_options.IncludeLineColumn && findings.Count > 0)
        {
            findings = JsonTextLocator.Locate(text, findings);
        }

        return new ValidationResult(kind, findings);
    }

    /// <summary>Validates UTF-8 bytes.</summary>
    public ValidationResult Validate(ReadOnlySpan<byte> utf8) =>
        Validate(Encoding.UTF8.GetString(utf8));

    /// <summary>Validates a stream. The stream is consumed.</summary>
    public ValidationResult Validate(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        using var buffer = new MemoryStream();
        if (_options.MaxDocumentBytes > 0)
        {
            // read at most one byte past the limit: enough to know the document is too large
            var chunk = new byte[Math.Min(81_920, _options.MaxDocumentBytes + 1)];
            int read;
            while (
                (
                    read = stream.Read(
                        chunk,
                        0,
                        (int)Math.Min(chunk.Length, _options.MaxDocumentBytes + 1L - buffer.Length)
                    )
                ) > 0
            )
            {
                buffer.Write(chunk, 0, read);
                if (buffer.Length > _options.MaxDocumentBytes)
                {
                    return new ValidationResult(
                        DocumentKind.Unknown,
                        [
                            new Finding(
                                "schema",
                                string.Empty,
                                $"the document is more than {_options.MaxDocumentBytes.ToString(System.Globalization.CultureInfo.InvariantCulture)} bytes and the limit is {_options.MaxDocumentBytes.ToString(System.Globalization.CultureInfo.InvariantCulture)}"
                            ),
                        ]
                    );
                }
            }
        }
        else
        {
            stream.CopyTo(buffer);
        }

        return Validate(Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length));
    }

    /// <summary>
    /// Classifies the document: a catalog has <c>format</c> of 1.x; OpenAPI 3.2 has <c>openapi</c> matching
    /// 3.2.x; a merged OpenAPI document is still OpenAPI 3.2 unless <see cref="ValidationOptions.Kind"/> is
    /// <see cref="DocumentKind.Merged"/>.
    /// </summary>
    public static DocumentKind Detect(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(
                text,
                new JsonDocumentOptions { AllowDuplicateProperties = false, MaxDepth = 256 }
            );
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException)
        {
            return DocumentKind.Unknown;
        }

        using (document)
        {
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return DocumentKind.Unknown;
            }

            if (
                document.RootElement.TryGetProperty("format", out var format)
                && format.ValueKind == JsonValueKind.String
                && format.GetString() is { } version
                && version.StartsWith("1.", StringComparison.Ordinal)
            )
            {
                return DocumentKind.Catalog;
            }

            if (
                document.RootElement.TryGetProperty("openapi", out var openapi)
                && openapi.ValueKind == JsonValueKind.String
                && openapi.GetString() is { } spec
                && spec.StartsWith("3.2.", StringComparison.Ordinal)
            )
            {
                return DocumentKind.OpenApi32;
            }

            return DocumentKind.Unknown;
        }
    }

    private IReadOnlyList<Finding> Merge(string text)
    {
        var kind = Detect(text);
        if (kind == DocumentKind.Catalog)
        {
            return _catalog.Check(text);
        }

        var openApi = _openApi.Check(text);
        var merged = MergedDocumentRules.CheckMergedOpenApi(text);
        return
        [
            .. openApi
                .Concat(merged)
                .OrderBy(f => f.Path, StringComparer.Ordinal)
                .ThenBy(f => f.Code, StringComparer.Ordinal)
                .ThenBy(f => f.Message, StringComparer.Ordinal),
        ];
    }
}
