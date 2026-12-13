using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;

namespace OpenTransport.Validation;

/// <summary>
/// Visits every node of a parsed JSON document in document order, parents before children, with no recursion and no
/// pointer text for a node nobody asks about: the walk of <see cref="ElementWalk"/> over <see cref="JsonNode"/>s.
/// </summary>
internal sealed class NodeWalk
{
    // the member names (null for an array element) and the indexes from the root to the node being visited
    private readonly List<string?> _names = [];
    private readonly List<int> _indexes = [];

    // the length of the pointer up to and including each of those segments
    private readonly List<int> _ends = [];

    /// <summary>The number of segments of the pointer of the node being visited: 0 for the root.</summary>
    public int Depth { get; private set; }

    /// <summary>The length of <see cref="Pointer"/>, known without building it.</summary>
    public int PointerLength => Depth == 0 ? 0 : _ends[Depth - 1];

    /// <summary>The JSON pointer of the node being visited.</summary>
    public string Pointer()
    {
        var text = new StringBuilder(PointerLength);
        for (var i = 0; i < Depth; i++)
        {
            text.Append('/');
            text.Append(
                _names[i] is { } name
                    ? CatalogChecker.Escape(name)
                    : _indexes[i].ToString(CultureInfo.InvariantCulture)
            );
        }

        return text.ToString();
    }

    /// <summary>The length of a slash and a member name written as a segment of a pointer.</summary>
    public static int SegmentLength(string name)
    {
        var length = 1 + name.Length;
        foreach (var c in name)
        {
            if (c is '~' or '/')
            {
                length++;
            }
        }

        return length;
    }

    /// <summary>Every node of the document, the root first. <see cref="Pointer"/> describes the node just returned.</summary>
    public IEnumerable<JsonNode?> Nodes(JsonNode? root)
    {
        _names.Clear();
        _indexes.Clear();
        _ends.Clear();
        Depth = 0;
        var pending = new Stack<(JsonNode? Node, int Depth, string? Name, int Index)>();
        pending.Push((root, 0, null, 0));
        while (pending.Count > 0)
        {
            var (node, depth, name, index) = pending.Pop();
            if (depth > 0)
            {
                // back to the parent, then one segment down
                Truncate(depth - 1);
                _names.Add(name);
                _indexes.Add(index);
                _ends.Add(
                    (depth > 1 ? _ends[depth - 2] : 0)
                        + (name is null ? 1 + DigitsOf(index) : SegmentLength(name))
                );
            }

            Depth = depth;
            yield return node;

            // pushed last to first, so the first member is visited first
            if (node is JsonObject obj)
            {
                foreach (var (key, child) in obj.Reverse())
                {
                    pending.Push((child, depth + 1, key, 0));
                }
            }
            else if (node is JsonArray array)
            {
                for (var i = array.Count - 1; i >= 0; i--)
                {
                    pending.Push((array[i], depth + 1, null, i));
                }
            }
        }
    }

    private void Truncate(int length)
    {
        _names.RemoveRange(length, _names.Count - length);
        _indexes.RemoveRange(length, _indexes.Count - length);
        _ends.RemoveRange(length, _ends.Count - length);
    }

    /// <summary>The digits of a non-negative number written in decimal.</summary>
    internal static int DigitsOf(int number)
    {
        var digits = 1;
        for (; number >= 10; number /= 10)
        {
            digits++;
        }

        return digits;
    }
}
