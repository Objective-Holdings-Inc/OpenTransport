using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace OpenTransport.Validation;

/// <summary>
/// Gives each finding the 1-based line and column of its JSON pointer in the original UTF-8 text.
/// </summary>
internal static class JsonTextLocator
{
    /// <summary>Attaches line and column to each finding whose pointer names a value of the document.</summary>
    /// <remarks>
    /// The text has passed <see cref="DocumentGate"/> at <paramref name="maxDepth"/>, so the reader walks all of it.
    /// The position of a pointer is where its value starts (a property name only says which member the value is).
    /// Only the pointers of the findings are followed: a subtree no finding points into is skipped, and no pointer
    /// text is built for a node.
    /// </remarks>
    public static IReadOnlyList<Finding> Locate(
        string text,
        IReadOnlyList<Finding> findings,
        int maxDepth = DocumentGate.DEFAULT_MAX_DEPTH
    )
    {
        var root = new Wanted();
        var wanted = new Wanted?[findings.Count];
        for (var i = 0; i < findings.Count; i++)
        {
            wanted[i] = Add(root, findings[i].Path);
        }

        if (root.Children is null)
        {
            // Only the root is named, and it starts after the white space before it: none of the document is read.
            var start = 0;
            while (start < text.Length && text[start] is ' ' or '\t' or '\r' or '\n')
            {
                start++;
            }

            var before = text.AsSpan(0, start);
            var at = (Line: before.Count('\n') + 1, Column: start - before.LastIndexOf('\n'));
            var rootOnly = new Finding[findings.Count];
            for (var i = 0; i < findings.Count; i++)
            {
                rootOnly[i] =
                    wanted[i] == root ? findings[i].WithLocation(at.Line, at.Column) : findings[i];
            }

            return rootOnly;
        }

        var bytes = Encoding.UTF8.GetBytes(text);
        Find(bytes, root, maxDepth);

        var lines = wanted.Any(w => w is { Offset: >= 0 }) ? LineStarts(bytes) : [];
        var located = new Finding[findings.Count];
        for (var i = 0; i < findings.Count; i++)
        {
            if (wanted[i] is { Offset: >= 0 } at)
            {
                var (line, column) = FromOffset(at.Offset, lines);
                located[i] = findings[i].WithLocation(line, column);
            }
            else
            {
                located[i] = findings[i];
            }
        }

        return located;
    }

    // The node of the trie of wanted pointers that a pointer ends at, or null for text that is no pointer.
    private static Wanted? Add(Wanted root, string pointer)
    {
        if (pointer.Length == 0)
        {
            return root;
        }

        if (pointer[0] != '/')
        {
            return null;
        }

        var node = root;
        foreach (var segment in pointer[1..].Split('/'))
        {
            node.Children ??= new Dictionary<string, Wanted>(StringComparer.Ordinal);
            if (!node.Children.TryGetValue(segment, out var child))
            {
                child = new Wanted();
                node.Children[segment] = child;
            }

            node = child;
        }

        return node;
    }

    // Reads the document once and records, on each node of the trie that the document has a value for, the offset at
    // which the value starts.
    private static void Find(byte[] bytes, Wanted root, int maxDepth)
    {
        var reader = new Utf8JsonReader(bytes, new JsonReaderOptions { MaxDepth = maxDepth });
        var frames = new List<Frame>();
        while (reader.Read())
        {
            switch (reader.TokenType)
            {
                case JsonTokenType.EndObject:
                case JsonTokenType.EndArray:
                    frames.RemoveAt(frames.Count - 1);
                    Finish(frames);
                    break;
                case JsonTokenType.PropertyName:
                    var top = frames[^1];
                    top.Member =
                        top.Node.Children is { } members
                        && reader.GetString() is { } name
                        && members.TryGetValue(CatalogChecker.Escape(name), out var member)
                            ? member
                            : null;
                    break;
                default:
                    var node = ValueNode(frames, root);
                    if (node is not null)
                    {
                        node.Offset = checked((int)reader.TokenStartIndex);
                    }

                    if (reader.TokenType is JsonTokenType.StartObject or JsonTokenType.StartArray)
                    {
                        if (node?.Children is null)
                        {
                            // no finding points into this value
                            reader.Skip();
                            Finish(frames);
                        }
                        else
                        {
                            frames.Add(
                                new Frame(node, reader.TokenType == JsonTokenType.StartArray)
                            );
                        }
                    }
                    else
                    {
                        Finish(frames);
                    }

                    break;
            }
        }
    }

    // The node of the value the reader is at, or null when no finding points to it or into it.
    private static Wanted? ValueNode(List<Frame> frames, Wanted root)
    {
        if (frames.Count == 0)
        {
            return root;
        }

        var top = frames[^1];
        if (!top.IsArray)
        {
            return top.Member;
        }

        return
            top.Node.Children is { } elements
            && elements.TryGetValue(
                top.Index.ToString(CultureInfo.InvariantCulture),
                out var element
            )
            ? element
            : null;
    }

    // A value has ended: the next element of an array is the next index.
    private static void Finish(List<Frame> frames)
    {
        if (frames.Count > 0 && frames[^1].IsArray)
        {
            frames[^1].Index++;
        }
    }

    private static List<int> LineStarts(byte[] bytes)
    {
        var starts = new List<int> { 0 };
        var from = 0;
        while (from < bytes.Length)
        {
            var feed = bytes.AsSpan(from).IndexOf((byte)'\n');
            if (feed < 0)
            {
                break;
            }

            from += feed + 1;
            starts.Add(from);
        }

        return starts;
    }

    private static (int Line, int Column) FromOffset(int offset, List<int> lineStarts)
    {
        var lo = 0;
        var hi = lineStarts.Count - 1;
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

    /// <summary>A pointer some finding names, and the pointers below it that a finding names.</summary>
    private sealed class Wanted
    {
        public Dictionary<string, Wanted>? Children { get; set; }

        /// <summary>Where the value starts, or -1 when the document has no value at this pointer.</summary>
        public int Offset { get; set; } = -1;
    }

    /// <summary>A container the reader is inside, which a finding points into.</summary>
    private sealed class Frame(Wanted node, bool isArray)
    {
        public Wanted Node { get; } = node;

        public bool IsArray { get; } = isArray;

        /// <summary>The index of the next element of an array.</summary>
        public int Index { get; set; }

        /// <summary>The node of the member whose value comes next, null when no finding names that member.</summary>
        public Wanted? Member { get; set; }
    }
}
