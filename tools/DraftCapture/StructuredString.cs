// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Text;

namespace DraftCapture;

/// <summary>
/// Reads the first sf-string of an HTTP structured field list (RFC 8941 section 3.3.3), which is how
/// WT-Available-Protocols carries its offers, and writes a single sf-string for WT-Protocol.
/// </summary>
internal static class StructuredString
{
    public static bool TryReadFirst(string fieldValue, out string value)
    {
        value = string.Empty;
        var text = fieldValue.AsSpan().TrimStart(' ');
        if (text.IsEmpty || text[0] != '"')
        {
            return false;
        }

        var builder = new StringBuilder();
        for (var i = 1; i < text.Length; i++)
        {
            var c = text[i];
            switch (c)
            {
                case '\\':
                    if (i + 1 >= text.Length || (text[i + 1] != '"' && text[i + 1] != '\\'))
                    {
                        return false;
                    }

                    builder.Append(text[++i]);
                    break;
                case '"':
                    value = builder.ToString();
                    return true;
                default:
                    builder.Append(c);
                    break;
            }
        }

        return false;
    }

    public static string Quote(string value) =>
        "\""
        + value
            .Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("\"", "\\\"", StringComparison.Ordinal)
        + "\"";
}
