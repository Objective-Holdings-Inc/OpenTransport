using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace OpenTransport.Validation;

/// <summary>
/// Visits every value of a JSON document in document order, parents before children, with no recursion and no
/// pointer text for a value nobody asks about. The checks that read a whole document use it: the depth of a document
/// is bounded by <see cref="ValidationOptions.MaxJsonDepth"/>, which a small stack must not decide, and a pointer is
/// needed only for a value with a finding.
/// </summary>
internal sealed class ElementWalk
{
    private readonly List<Frame> _frames = [];

    /// <summary>The member name of the value being visited, null for the root and for an array element.</summary>
    public string? Key { get; private set; }

    /// <summary>The number of containers around the value being visited: 0 for the root.</summary>
    public int Depth => _frames.Count;

    /// <summary>The member name that the container at <paramref name="level"/> (0 is the root) is at, null for an array.</summary>
    public string? NameAt(int level) => _frames[level].Name;

    /// <summary>The length of <see cref="Pointer"/>, known without building it.</summary>
    public int PointerLength => _frames.Count == 0 ? 0 : _frames[^1].PointerEnd;

    /// <summary>The JSON pointer of the value being visited.</summary>
    public string Pointer()
    {
        var text = new StringBuilder(PointerLength);
        foreach (var frame in _frames)
        {
            text.Append('/');
            text.Append(
                frame.Name is { } name
                    ? CatalogChecker.Escape(name)
                    : frame.Index.ToString(CultureInfo.InvariantCulture)
            );
        }

        return text.ToString();
    }

    /// <summary>Every value of the document, the root first. <see cref="Key"/> and <see cref="Pointer"/> describe the value just returned.</summary>
    public IEnumerable<JsonElement> Values(JsonElement root)
    {
        _frames.Clear();
        Key = null;
        yield return root;
        if (IsContainer(root))
        {
            _frames.Add(new Frame(root));
        }

        while (_frames.Count > 0)
        {
            var top = _frames[^1];
            if (!top.MoveNext())
            {
                _frames.RemoveAt(_frames.Count - 1);
                continue;
            }

            top.PointerEnd = (_frames.Count > 1 ? _frames[^2].PointerEnd : 0) + top.SegmentLength();
            Key = top.IsArray ? null : top.Name;
            var value = top.Value;
            yield return value;
            if (IsContainer(value))
            {
                _frames.Add(new Frame(value));
            }
        }
    }

    private static bool IsContainer(JsonElement element) =>
        element.ValueKind is JsonValueKind.Object or JsonValueKind.Array;

    /// <summary>A container whose members are being visited.</summary>
    private sealed class Frame
    {
        private JsonElement.ObjectEnumerator _object;
        private JsonElement.ArrayEnumerator _array;

        public Frame(JsonElement container)
        {
            IsArray = container.ValueKind == JsonValueKind.Array;
            if (IsArray)
            {
                _array = container.EnumerateArray();
            }
            else
            {
                _object = container.EnumerateObject();
            }
        }

        public bool IsArray { get; }

        /// <summary>The index of the element visited last, -1 before the first.</summary>
        public int Index { get; private set; } = -1;

        /// <summary>The name of the member visited last, null for an array.</summary>
        public string? Name { get; private set; }

        public JsonElement Value { get; private set; }

        /// <summary>The length of the pointer up to and including the member visited last.</summary>
        public int PointerEnd { get; set; }

        /// <summary>The length of the slash and the escaped name or index of the member visited last.</summary>
        public int SegmentLength() =>
            Name is { } name ? NodeWalk.SegmentLength(name) : 1 + NodeWalk.DigitsOf(Index);

        public bool MoveNext()
        {
            if (IsArray)
            {
                if (!_array.MoveNext())
                {
                    return false;
                }

                Index++;
                Value = _array.Current;
                return true;
            }

            if (!_object.MoveNext())
            {
                return false;
            }

            Name = _object.Current.Name;
            Value = _object.Current.Value;
            return true;
        }
    }
}
