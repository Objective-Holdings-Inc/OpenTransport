// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;

namespace OpenTransport.Validation;

/// <summary>
/// Maps a JSON pointer to the 1-based line and column of that node in the original UTF-8 text.
/// </summary>
internal static class JsonTextLocator
{
    /// <summary>Attaches line and column to each finding that has a mapped pointer.</summary>
    /// <remarks>The text has passed <see cref="DocumentGate"/> at <paramref name="maxDepth"/>, so the reader walks all of it.</remarks>
    public static IReadOnlyList<Finding> Locate(
        string text,
        IReadOnlyList<Finding> findings,
        int maxDepth = DocumentGate.DEFAULT_MAX_DEPTH
    )
    {
        var map = Map(text, maxDepth);

        var located = new Finding[findings.Count];
        for (var i = 0; i < findings.Count; i++)
        {
            var finding = findings[i];
            located[i] = map.TryGetValue(finding.Path, out var at)
                ? finding.WithLocation(at.Line, at.Column)
                : finding;
        }

        return located;
    }

    /// <summary>Line and column of each pointer that occurs as a value or a property in the document.</summary>
    public static Dictionary<string, (int Line, int Column)> Map(
        string text,
        int maxDepth = DocumentGate.DEFAULT_MAX_DEPTH
    )
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        var lines = LineStarts(bytes);
        var map = new Dictionary<string, (int Line, int Column)>(StringComparer.Ordinal)
        {
            [string.Empty] = FromOffset(0, lines),
        };
        var reader = new Utf8JsonReader(bytes, new JsonReaderOptions { MaxDepth = maxDepth });
        var frames = new List<Frame>();
        while (reader.Read())
        {
            var at = FromOffset(checked((int)reader.TokenStartIndex), lines);
            switch (reader.TokenType)
            {
                case JsonTokenType.StartObject:
                case JsonTokenType.StartArray:
                    map[Pointer(frames)] = at;
                    frames.Add(new Frame { Array = reader.TokenType == JsonTokenType.StartArray });
                    break;
                case JsonTokenType.EndObject:
                case JsonTokenType.EndArray:
                    if (frames.Count > 0)
                    {
                        frames.RemoveAt(frames.Count - 1);
                    }

                    FinishValue(frames);
                    break;
                case JsonTokenType.PropertyName:
                    frames[^1].Property = reader.GetString();
                    map[Pointer(frames)] = at;
                    break;
                case JsonTokenType.String:
                case JsonTokenType.Number:
                case JsonTokenType.True:
                case JsonTokenType.False:
                case JsonTokenType.Null:
                    map[Pointer(frames)] = at;
                    FinishValue(frames);
                    break;
                default:
                    break;
            }
        }

        return map;
    }

    private static void FinishValue(List<Frame> frames)
    {
        if (frames.Count == 0)
        {
            return;
        }

        var top = frames[^1];
        if (top.Array)
        {
            top.Index++;
        }
        else
        {
            top.Property = null;
        }
    }

    private static string Pointer(List<Frame> frames)
    {
        if (frames.Count == 0)
        {
            return string.Empty;
        }

        var text = new StringBuilder();
        foreach (var frame in frames)
        {
            if (frame.Array)
            {
                text.Append('/').Append(frame.Index);
            }
            else if (frame.Property is { } name)
            {
                text.Append('/').Append(CatalogChecker.Escape(name));
            }
        }

        return text.ToString();
    }

    private static int[] LineStarts(byte[] bytes)
    {
        var starts = new List<int> { 0 };
        for (var i = 0; i < bytes.Length; i++)
        {
            if (bytes[i] == (byte)'\n')
            {
                starts.Add(i + 1);
            }
        }

        return [.. starts];
    }

    private static (int Line, int Column) FromOffset(int offset, int[] lineStarts)
    {
        var lo = 0;
        var hi = lineStarts.Length - 1;
        while (lo < hi)
        {
            var mid = (lo + hi + 1) / 2;
            if (lineStarts[mid] <= offset)
            {
                lo = mid;
            }
            else
            {
                hi = mid - 1;
            }
        }

        return (lo + 1, offset - lineStarts[lo] + 1);
    }

    private sealed class Frame
    {
        public bool Array { get; init; }

        public int Index { get; set; }

        public string? Property { get; set; }
    }
}
