// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace OpenTransport.Validation;

/// <summary>
/// Classifies a JSON document as an OpenTransport catalog or an OpenAPI 3.2 document and runs the matching
/// rules. Input is a string, UTF-8 bytes or a stream; output is a deterministic list of findings. Every input
/// first passes one strict well-formedness check (<see cref="DocumentGate"/>); a document that fails it is one
/// <c>schema</c> finding and nothing throws.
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
            return TooLarge(Encoding.UTF8.GetByteCount(text));
        }

        // an unpaired surrogate in a string value is the catalog's own rule, so this gate lets it through
        return
            DocumentGate.Check(text, DocumentGate.DepthOf(_options), DocumentGateMode.Catalog)
                is { } fault
            ? Refused(fault)
            : ValidateWellFormed(text);
    }

    /// <summary>Validates UTF-8 bytes.</summary>
    public ValidationResult Validate(ReadOnlySpan<byte> utf8)
    {
        if (_options.MaxDocumentBytes > 0 && utf8.Length > _options.MaxDocumentBytes)
        {
            return TooLarge(utf8.Length);
        }

        return
            DocumentGate.Check(utf8, DocumentGate.DepthOf(_options), DocumentGateMode.Catalog)
                is { } fault
            ? Refused(fault)
            : ValidateWellFormed(Encoding.UTF8.GetString(utf8));
    }

    /// <summary>Validates a stream. The stream is consumed.</summary>
    public ValidationResult Validate(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        using var buffer = new MemoryStream();
        if (_options.MaxDocumentBytes > 0)
        {
            // read at most one byte past the limit: enough to know the document is too large
            var chunk = new byte[(int)Math.Min(81_920, _options.MaxDocumentBytes + 1L)];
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
                    return Refused(
                        $"the document is more than {_options.MaxDocumentBytes.ToString(CultureInfo.InvariantCulture)} bytes and the limit is {_options.MaxDocumentBytes.ToString(CultureInfo.InvariantCulture)}"
                    );
                }
            }
        }
        else
        {
            stream.CopyTo(buffer);
        }

        return Validate(buffer.GetBuffer().AsSpan(0, (int)buffer.Length));
    }

    /// <summary>
    /// Classifies the document: a catalog has <c>format</c> of 1.x; OpenAPI 3.2 has <c>openapi</c> matching
    /// 3.2.x; a merged OpenAPI document is still OpenAPI 3.2 unless <see cref="ValidationOptions.Kind"/> is
    /// <see cref="DocumentKind.Merged"/>. A text that is not well-formed JSON is <see cref="DocumentKind.Unknown"/>.
    /// </summary>
    public static DocumentKind Detect(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return
            DocumentGate.Check(text, DocumentGate.DEFAULT_MAX_DEPTH, DocumentGateMode.Catalog)
                is null
            ? DetectWellFormed(text, DocumentGate.DEFAULT_MAX_DEPTH)
            : DocumentKind.Unknown;
    }

    private static ValidationResult Refused(string fault) =>
        new(DocumentKind.Unknown, [new Finding("schema", string.Empty, fault)]);

    private ValidationResult TooLarge(int bytes) =>
        Refused(
            $"the document is {bytes.ToString(CultureInfo.InvariantCulture)} bytes and the limit is {_options.MaxDocumentBytes.ToString(CultureInfo.InvariantCulture)}"
        );

    private ValidationResult ValidateWellFormed(string text)
    {
        var depth = DocumentGate.DepthOf(_options);
        var kind =
            _options.Kind == DocumentKind.Unknown ? DetectWellFormed(text, depth) : _options.Kind;
        IReadOnlyList<Finding> findings = kind switch
        {
            DocumentKind.Catalog => _catalog.CheckWellFormed(text),
            DocumentKind.OpenApi32 => _openApi.Check(text),
            DocumentKind.Merged => Merge(text, depth),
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
            findings = JsonTextLocator.Locate(text, findings, depth);
        }

        return new ValidationResult(kind, findings);
    }

    // the text has passed the gate, so it parses; a string that holds an unpaired surrogate escape is no version
    private static DocumentKind DetectWellFormed(string text, int maxDepth)
    {
        using var document = JsonDocument.Parse(
            text,
            new JsonDocumentOptions { AllowDuplicateProperties = false, MaxDepth = maxDepth }
        );
        if (document.RootElement.ValueKind != JsonValueKind.Object)
        {
            return DocumentKind.Unknown;
        }

        if (
            document.RootElement.TryGetProperty("format"u8, out var format)
            && ReadableString(format) is { } version
            && version.StartsWith("1.", StringComparison.Ordinal)
        )
        {
            return DocumentKind.Catalog;
        }

        if (
            document.RootElement.TryGetProperty("openapi"u8, out var openapi)
            && ReadableString(openapi) is { } spec
            && spec.StartsWith("3.2.", StringComparison.Ordinal)
        )
        {
            return DocumentKind.OpenApi32;
        }

        return DocumentKind.Unknown;
    }

    private static string? ReadableString(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        var raw = element.GetRawText();
        return
            raw.Contains('\\', StringComparison.Ordinal)
            && DocumentGate.HasUnpairedSurrogateEscape(Encoding.UTF8.GetBytes(raw))
            ? null
            : element.GetString();
    }

    private IReadOnlyList<Finding> Merge(string text, int depth)
    {
        if (DetectWellFormed(text, depth) == DocumentKind.Catalog)
        {
            return _catalog.CheckWellFormed(text);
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
