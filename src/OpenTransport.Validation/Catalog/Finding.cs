// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;

namespace OpenTransport.Validation;

/// <summary>
/// One fault of a document: the closed code, the JSON pointer of the element it concerns, and a message.
/// Catalog codes are the closed list of <c>spec/catalog.md</c> section 12. OpenAPI codes use the OT-OAS ids
/// in the message. Other implementations match the code and the path; the message is the text of this library.
/// </summary>
public sealed class Finding : IEquatable<Finding>
{
    /// <summary>Creates a finding.</summary>
    /// <param name="code">The code, for example <c>invalid-position</c> or <c>duplicate-operation-id</c>.</param>
    /// <param name="path">The JSON pointer of the faulty element, for example <c>/types/3/members/0</c>.</param>
    /// <param name="message">What is wrong, naming the elements.</param>
    public Finding(string code, string path, string message)
    {
        ArgumentNullException.ThrowIfNull(code);
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(message);
        Code = code;
        Path = path;
        Message = Capped(message);
    }

    /// <summary>The most UTF-16 code units of a message: a message quotes values of the document, and a finding never grows with them.</summary>
    internal const int MAX_MESSAGE_LENGTH = 1024;

    private const int KEPT_TAIL = 128;

    private const int KEPT_HEAD = MAX_MESSAGE_LENGTH - KEPT_TAIL - 64;

    /// <summary>
    /// The message that the parts make together, as it is kept: whole up to <see cref="MAX_MESSAGE_LENGTH"/>, else its
    /// head, the whole length and its tail, which holds the rule id (<see cref="RuleId"/>). Neither cut splits a surrogate
    /// pair. The whole text of a longer message is never built, so a rule that quotes the text of another element whole
    /// gives the parts, and a finding costs what it keeps and not the length of that text.
    /// </summary>
    internal static string Capped(params ReadOnlySpan<string> parts)
    {
        var length = 0L;
        foreach (var part in parts)
        {
            length += part.Length;
        }

        if (length <= MAX_MESSAGE_LENGTH)
        {
            return string.Concat(parts);
        }

        Span<char> head = stackalloc char[KEPT_HEAD];
        var filled = 0;
        foreach (var part in parts)
        {
            var taken = Math.Min(part.Length, KEPT_HEAD - filled);
            part.AsSpan(0, taken).CopyTo(head[filled..]);
            filled += taken;
        }

        Span<char> tail = stackalloc char[KEPT_TAIL];
        var free = KEPT_TAIL;
        for (var i = parts.Length - 1; i >= 0; i--)
        {
            var taken = Math.Min(parts[i].Length, free);
            free -= taken;
            parts[i].AsSpan(parts[i].Length - taken).CopyTo(tail[free..]);
        }

        ReadOnlySpan<char> first = char.IsHighSurrogate(head[^1]) ? head[..^1] : head;
        ReadOnlySpan<char> last = char.IsLowSurrogate(tail[0]) ? tail[1..] : tail;
        return $"{first} ... ({length.ToString(System.Globalization.CultureInfo.InvariantCulture)} UTF-16 code units) ... {last}";
    }

    /// <summary>The code, for example <c>invalid-position</c>.</summary>
    public string Code { get; }

    /// <summary>The JSON pointer of the faulty element.</summary>
    public string Path { get; }

    /// <summary>What is wrong, naming the elements.</summary>
    public string Message { get; }

    /// <summary>How serious the fault is. Schema and semantic refusals are errors.</summary>
    public FindingSeverity Severity { get; init; } = FindingSeverity.Error;

    /// <summary>The 1-based line of the pointer in the original text, when the caller asked for locations.</summary>
    public int? Line { get; init; }

    /// <summary>The 1-based column of the pointer in the original text, when the caller asked for locations.</summary>
    public int? Column { get; init; }

    /// <summary>
    /// The OT-CAT or OT-OAS rule id carried in the message, for example <c>OT-CAT-001</c>, or null when the
    /// message has none.
    /// </summary>
    public string? RuleId
    {
        get
        {
            var start = Message.LastIndexOf("(OT-", StringComparison.Ordinal);
            if (start < 0)
            {
                return null;
            }

            var end = Message.IndexOf(')', start);
            return end < 0 ? null : Message[(start + 1)..end];
        }
    }

    /// <summary>A copy with the 1-based line and column of the pointer in the original text.</summary>
    public Finding WithLocation(int line, int column) =>
        new(Code, Path, Message)
        {
            Severity = Severity,
            Line = line,
            Column = column,
        };

    /// <summary>The line the tool prints: path, code, message. Tests and the CatalogCheck console match this.</summary>
    public override string ToString() => $"{Path}: {Code}: {Message}";

    /// <inheritdoc />
    public bool Equals(Finding? other) =>
        other is not null
        && Code == other.Code
        && Path == other.Path
        && Message == other.Message
        && Severity == other.Severity
        && Line == other.Line
        && Column == other.Column;

    /// <inheritdoc />
    public override bool Equals(object? obj) => Equals(obj as Finding);

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(Code, Path, Message, Severity, Line, Column);
}
