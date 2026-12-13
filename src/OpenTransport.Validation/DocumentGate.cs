// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Buffers;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Unicode;

namespace OpenTransport.Validation;

/// <summary>
/// The one strict well-formedness pre-pass that every entry point runs first, and the single place that
/// refuses text that is not one strict JSON form. It enforces the specification's one-wire-form rule: valid
/// UTF-8, within the depth limit, no repeated member name, no member name with an unpaired surrogate, no
/// unpaired surrogate in a string value outside the catalog's own rule, and every number representable as a
/// finite double and as a decimal (the catalog has no number that is not, and one strict form is the rule).
/// A document that passes is JSON that every reader of this library, the JSON Schema evaluator included,
/// reads without throwing; a document that fails is refused with the text of a finding.
/// </summary>
/// <remarks>
/// The catalog entry points use <see cref="DocumentGateMode.Catalog"/>, because the catalog has two rules of its
/// own that a stricter gate would pre-empt: an unpaired surrogate escape in a string VALUE is <c>invalid-text</c> at
/// its pointer (spec/catalog.md OT-CAT-011), and the <c>clientDefault</c> of an <c>int128</c> or <c>uint128</c> member
/// is any integer of that kind, past what a decimal holds (OT-CAT-110). Every other entry point is strict.
/// </remarks>
internal static class DocumentGate
{
    /// <summary>The depth of a document when the caller sets none (spec/catalog.md).</summary>
    public const int DEFAULT_MAX_DEPTH = 256;

    /// <summary>The deepest limit an option may ask for: the checks recurse, so the stack bounds the depth.</summary>
    public const int MAX_SUPPORTED_DEPTH = 1024;

    /// <summary>The refusal of a document given as text, or null when it is well formed.</summary>
    public static string? Check(string text, int maxDepth, DocumentGateMode mode)
    {
        ArgumentNullException.ThrowIfNull(text);
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                i++;
            }
            else if (char.IsSurrogate(c))
            {
                return $"not JSON text: the text has an unpaired surrogate (U+{((int)c).ToString("X4", CultureInfo.InvariantCulture)}) at UTF-16 index {i.ToString(CultureInfo.InvariantCulture)}";
            }
        }

        return Check(Encoding.UTF8.GetBytes(text), maxDepth, mode);
    }

    /// <summary>The refusal of a document given as UTF-8 bytes, or null when it is well formed.</summary>
    public static string? Check(ReadOnlySpan<byte> utf8, int maxDepth, DocumentGateMode mode)
    {
        // the reader checks the structure and the escapes, not the UTF-8 inside a string, so the bytes are checked first
        if (!Utf8.IsValid(utf8))
        {
            return $"not JSON text: the bytes are not valid UTF-8 (first invalid byte at offset {FirstInvalidByte(utf8).ToString(CultureInfo.InvariantCulture)})";
        }

        var reader = new Utf8JsonReader(utf8, new JsonReaderOptions { MaxDepth = maxDepth });
        var path = new List<(bool IsArray, Key Name)>();
        try
        {
            while (reader.Read())
            {
                var fault = TokenFault(
                    ref reader,
                    mode,
                    wideIntegerAllowed: mode.HasFlag(DocumentGateMode.WideClientDefault)
                        && reader.TokenType == JsonTokenType.Number
                        && IsMemberClientDefault(path)
                );
                if (fault is not null)
                {
                    return fault;
                }

                // follow where the reader is: the names were checked just above, so they can be compared
                switch (reader.TokenType)
                {
                    case JsonTokenType.StartObject:
                    case JsonTokenType.StartArray:
                        path.Add((reader.TokenType == JsonTokenType.StartArray, Key.Other));
                        break;
                    case JsonTokenType.EndObject:
                    case JsonTokenType.EndArray:
                        path.RemoveAt(path.Count - 1);
                        break;
                    case JsonTokenType.PropertyName:
                        path[^1] = (false, KeyOf(ref reader));
                        break;
                    default:
                        break;
                }
            }
        }
        catch (JsonException e)
        {
            return "not JSON: " + e.Message;
        }

        // the member names are text now, so the parser can compare them to find a repeated one
        try
        {
            using var document = JsonDocument.Parse(
                utf8.ToArray(),
                new JsonDocumentOptions { AllowDuplicateProperties = false, MaxDepth = maxDepth }
            );
        }
        catch (JsonException e)
        {
            return "not JSON: " + e.Message;
        }

        return null;
    }

    /// <summary>The names of the members the path to a catalog <c>clientDefault</c> goes through.</summary>
    private enum Key : byte
    {
        Other,
        Types,
        Members,
        ClientDefault,
    }

    private static Key KeyOf(ref Utf8JsonReader reader) =>
        reader.ValueTextEquals("types"u8) ? Key.Types
        : reader.ValueTextEquals("members"u8) ? Key.Members
        : reader.ValueTextEquals("clientDefault"u8) ? Key.ClientDefault
        : Key.Other;

    /// <summary>
    /// True when the reader is at the value of <c>clientDefault</c> of a member of a type of the document:
    /// <c>/types/N/members/M/clientDefault</c> and no other place (OT-CAT-110).
    /// </summary>
    private static bool IsMemberClientDefault(List<(bool IsArray, Key Name)> path) =>
        path.Count == 5
        && path[0] is (false, Key.Types)
        && path[1].IsArray
        && path[2] is (false, Key.Members)
        && path[3].IsArray
        && path[4] is (false, Key.ClientDefault);

    private static int FirstInvalidByte(ReadOnlySpan<byte> utf8)
    {
        var offset = 0;
        while (offset < utf8.Length)
        {
            if (
                Rune.DecodeFromUtf8(utf8[offset..], out _, out var consumed) != OperationStatus.Done
            )
            {
                return offset;
            }

            offset += consumed;
        }

        return offset;
    }

    /// <summary>The depth limit the options ask for.</summary>
    public static int DepthOf(ValidationOptions options) =>
        options.MaxJsonDepth > 0 ? options.MaxJsonDepth : DEFAULT_MAX_DEPTH;

    /// <summary>True when a string of the document, read as raw JSON text, holds a surrogate escape with no partner.</summary>
    public static bool HasUnpairedSurrogateEscape(ReadOnlySpan<byte> raw)
    {
        var i = 0;
        while (i < raw.Length)
        {
            if (raw[i] != (byte)'\\' || i + 1 >= raw.Length)
            {
                i++;
                continue;
            }

            if (raw[i + 1] != (byte)'u')
            {
                i += 2;
                continue;
            }

            var unit = Unit(raw, i);
            i += 6;
            if (unit is >= 0xDC00 and <= 0xDFFF)
            {
                return true;
            }

            if (unit is >= 0xD800 and <= 0xDBFF)
            {
                if (
                    i + 5 < raw.Length
                    && raw[i] == (byte)'\\'
                    && raw[i + 1] == (byte)'u'
                    && Unit(raw, i) is >= 0xDC00 and <= 0xDFFF
                )
                {
                    i += 6;
                }
                else
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static string? TokenFault(
        ref Utf8JsonReader reader,
        DocumentGateMode mode,
        bool wideIntegerAllowed
    )
    {
        switch (reader.TokenType)
        {
            case JsonTokenType.PropertyName
                when reader.ValueIsEscaped && HasUnpairedSurrogateEscape(reader.ValueSpan):
                return $"not JSON text: a member name has an unpaired surrogate escape at byte offset {At(ref reader)}";
            case JsonTokenType.String
                when !mode.HasFlag(DocumentGateMode.SurrogateValues)
                    && reader.ValueIsEscaped
                    && HasUnpairedSurrogateEscape(reader.ValueSpan):
                return $"not JSON text: a string has an unpaired surrogate escape at byte offset {At(ref reader)}";
            case JsonTokenType.Number
                when !reader.TryGetDouble(out var number)
                    || !double.IsFinite(number)
                    || (
                        !reader.TryGetDecimal(out _)
                        && !(wideIntegerAllowed && IsInteger(reader.ValueSpan))
                    ):
                return $"not JSON text: the number at byte offset {At(ref reader)} is not representable as a finite double and a decimal";
            default:
                return null;
        }
    }

    // digits with an optional minus: no fraction, no exponent
    private static bool IsInteger(ReadOnlySpan<byte> number)
    {
        var digits = number.Length > 0 && number[0] == (byte)'-' ? number[1..] : number;
        return digits.Length > 0 && digits.IndexOfAnyExceptInRange((byte)'0', (byte)'9') < 0;
    }

    private static string At(ref Utf8JsonReader reader) =>
        reader.TokenStartIndex.ToString(CultureInfo.InvariantCulture);

    // the four hex digits after \u, which the reader has already checked are hex digits
    private static int Unit(ReadOnlySpan<byte> raw, int backslash)
    {
        if (backslash + 5 >= raw.Length)
        {
            return -1;
        }

        var value = 0;
        for (var k = 2; k < 6; k++)
        {
            value = (value << 4) | HexValue((char)raw[backslash + k]);
        }

        return value;
    }

    private static int HexValue(char c) =>
        c switch
        {
            >= '0' and <= '9' => c - '0',
            >= 'a' and <= 'f' => c - 'a' + 10,
            >= 'A' and <= 'F' => c - 'A' + 10,
            _ => 0,
        };
}

/// <summary>What <see cref="DocumentGate"/> leaves to the catalog's own rules.</summary>
[Flags]
internal enum DocumentGateMode
{
    /// <summary>The document is not a catalog: nothing past the gate's checks is allowed.</summary>
    Strict = 0,

    /// <summary>An unpaired surrogate escape in a string value: the catalog reports it as <c>invalid-text</c> (OT-CAT-011).</summary>
    SurrogateValues = 1,

    /// <summary>An integer past a decimal as the <c>clientDefault</c> of a member of a type, and nowhere else (OT-CAT-110).</summary>
    WideClientDefault = 2,

    /// <summary>A catalog read by the catalog checker: both of its own rules.</summary>
    Catalog = SurrogateValues | WideClientDefault,
}
