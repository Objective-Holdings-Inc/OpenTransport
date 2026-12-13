// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.IO;
using OpenTransport.Validation;

namespace OpenTransport.Validation.Testing;

/// <summary>
/// Framework-free assertions over <see cref="SpecValidator"/>. Usable from TUnit, xunit, NUnit or a
/// console: there is no test-framework dependency.
/// </summary>
public static class SpecAssert
{
    /// <summary>
    /// Validates a file path or a JSON document. A string that starts with <c>{</c> or <c>[</c> (after
    /// whitespace) is JSON; any other string is a path, resolved against the current directory.
    /// </summary>
    /// <exception cref="SpecValidationException">The document has findings.</exception>
    /// <exception cref="FileNotFoundException">The path is not JSON and the file does not exist.</exception>
    public static void IsValid(string pathOrJson) => IsValid(pathOrJson, ValidationOptions.Default);

    /// <summary>Validates a file path or a JSON document with the given options.</summary>
    public static void IsValid(string pathOrJson, ValidationOptions options)
    {
        ArgumentNullException.ThrowIfNull(pathOrJson);
        ArgumentNullException.ThrowIfNull(options);
        if (LooksLikeDocument(pathOrJson))
        {
            Check(new SpecValidator(options).Validate(pathOrJson), "document");
            return;
        }

        var full = Path.GetFullPath(pathOrJson);
        if (!File.Exists(full))
        {
            throw new FileNotFoundException(
                "spec file '" + pathOrJson + "' was not found",
                pathOrJson
            );
        }

        // the bytes of the file, so a file that is not valid UTF-8 is refused instead of read with replacement characters
        Check(new SpecValidator(options).Validate(File.ReadAllBytes(full)), pathOrJson);
    }

    /// <summary>Validates a stream. The stream is consumed.</summary>
    /// <exception cref="SpecValidationException">The document has findings.</exception>
    public static void IsValid(Stream stream) => IsValid(stream, ValidationOptions.Default);

    /// <summary>Validates a stream with the given options. The stream is consumed.</summary>
    public static void IsValid(Stream stream, ValidationOptions options)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(options);
        var result = new SpecValidator(options).Validate(stream);
        if (!result.IsValid)
        {
            throw new SpecValidationException("stream", result.Findings);
        }
    }

    /// <summary>Validates UTF-8 bytes.</summary>
    /// <exception cref="SpecValidationException">The document has findings.</exception>
    public static void IsValid(ReadOnlySpan<byte> utf8) => IsValid(utf8, ValidationOptions.Default);

    /// <summary>Validates UTF-8 bytes with the given options.</summary>
    public static void IsValid(ReadOnlySpan<byte> utf8, ValidationOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var result = new SpecValidator(options).Validate(utf8);
        if (!result.IsValid)
        {
            throw new SpecValidationException("bytes", result.Findings);
        }
    }

    private static void Check(ValidationResult result, string label)
    {
        if (!result.IsValid)
        {
            throw new SpecValidationException(label, result.Findings);
        }
    }

    private static bool LooksLikeDocument(string text)
    {
        var i = 0;
        while (i < text.Length && char.IsWhiteSpace(text[i]))
        {
            i++;
        }

        return i < text.Length && text[i] is '{' or '[';
    }
}
