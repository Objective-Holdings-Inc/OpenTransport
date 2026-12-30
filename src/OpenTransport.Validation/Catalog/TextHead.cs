// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;

namespace OpenTransport.Validation;

/// <summary>
/// What a message shows of a text that is joined from parts: its first characters and its length. A part costs at most
/// the characters that a message shows, however long it is, so a finding never composes a whole route.
/// </summary>
internal readonly record struct TextHead(string Head, int Length)
{
    /// <summary>The empty text.</summary>
    public static TextHead Empty { get; } = new(string.Empty, 0);

    /// <summary>The text as a message quotes it (<see cref="CatalogSchema.Quoted(string)"/>).</summary>
    public string Quoted => CatalogSchema.Quoted(Head, Length);

    /// <summary>The text with a part after it; the separator stands between two parts, and an empty part adds nothing.</summary>
    public TextHead Append(string separator, string? part)
    {
        if (string.IsNullOrEmpty(part))
        {
            return this;
        }

        var between = Length == 0 ? string.Empty : separator;
        var length = Length + between.Length + part.Length;
        if (Head.Length == CatalogSchema.MAX_QUOTED_LENGTH)
        {
            return new TextHead(Head, length);
        }

        var shown = part.AsSpan(0, Math.Min(part.Length, CatalogSchema.MAX_QUOTED_LENGTH));
        var head = string.Concat(Head.AsSpan(), between.AsSpan(), shown);
        return new TextHead(head[..Math.Min(head.Length, CatalogSchema.MAX_QUOTED_LENGTH)], length);
    }
}
