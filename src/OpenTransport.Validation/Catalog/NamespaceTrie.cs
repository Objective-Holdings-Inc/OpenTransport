namespace OpenTransport.Validation;

/// <summary>
/// The namespaces and namespace prefixes of types, found without regard to case (OT-CAT-097). A node is one segment
/// below its parent, so what is stored grows with the text of the namespaces and never with the number of their
/// prefixes times their length. A node keeps the first spelling of its whole prefix as the namespace that wrote it and
/// the length of the prefix in it, and who wrote it (<c>owner</c>).
/// </summary>
internal sealed class NamespaceTrie
{
    private const int ROOT = 0;

    /// <summary>The node of a segment below a node, without regard to case; a node id is its index in <see cref="_nodes"/> plus one.</summary>
    private readonly Dictionary<(int Parent, string Segment), int> _folded = [with(new FoldedSegment())];

    /// <summary>The id of every exact spelling of a prefix: two prefixes have one id exactly when they are equal ordinally.</summary>
    private readonly Dictionary<(int Parent, string Segment), int> _exact = [];

    private readonly List<(int Spelling, string Source, int Length, int Owner)> _nodes = [];
    private readonly HashSet<int> _clashing = [];

    /// <summary>
    /// Records every prefix of <paramref name="space"/>. A clashing spelling, one that differs from the first spelling of
    /// its prefix only in case, is returned by the first call that meets it and by no later one; a call returns its
    /// shortest such prefix and records the longer ones too.
    /// </summary>
    public (string Prefix, string First, int Owner)? Add(string space, int owner)
    {
        (string Prefix, string First, int Owner)? clash = null;
        var folded = ROOT;
        var exact = ROOT;
        var start = 0;
        while (true)
        {
            var dot = space.IndexOf('.', start);
            var end = dot < 0 ? space.Length : dot;
            var segment = space[start..end];
            if (!_exact.TryGetValue((exact, segment), out var spelling))
            {
                spelling = _exact.Count + 1;
                _exact.Add((exact, segment), spelling);
            }

            if (_folded.TryGetValue((folded, segment), out var node))
            {
                var (firstSpelling, firstSource, firstLength, firstOwner) = _nodes[node - 1];
                if (firstSpelling != spelling && _clashing.Add(spelling))
                {
                    clash ??= (space[..end], firstSource[..firstLength], firstOwner);
                }
            }
            else
            {
                _nodes.Add((spelling, space, end, owner));
                node = _nodes.Count;
                _folded.Add((folded, segment), node);
            }

            if (dot < 0)
            {
                return clash;
            }

            folded = node;
            exact = spelling;
            start = dot + 1;
        }
    }

    /// <summary>The first spelling of the recorded namespace or prefix that <paramref name="name"/> equals without regard to case.</summary>
    public (string First, int Owner)? Find(string name)
    {
        var node = ROOT;
        var start = 0;
        while (true)
        {
            var dot = name.IndexOf('.', start);
            var end = dot < 0 ? name.Length : dot;
            if (!_folded.TryGetValue((node, name[start..end]), out node))
            {
                return null;
            }

            if (dot < 0)
            {
                var (_, firstSource, firstLength, firstOwner) = _nodes[node - 1];
                return (firstSource[..firstLength], firstOwner);
            }

            start = dot + 1;
        }
    }

    private sealed class FoldedSegment : IEqualityComparer<(int Parent, string Segment)>
    {
        public bool Equals((int Parent, string Segment) x, (int Parent, string Segment) y) =>
            x.Parent == y.Parent && string.Equals(x.Segment, y.Segment, StringComparison.OrdinalIgnoreCase);

        public int GetHashCode((int Parent, string Segment) obj) =>
            HashCode.Combine(obj.Parent, StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Segment));
    }
}
