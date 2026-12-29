// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace OpenTransport.Validation;

/// <summary>The parent chains of the object types (OT-CAT-021), judged once for the whole catalog.</summary>
internal sealed partial class TypeRules
{
    /// <summary>What the parent chain of one object type is, from its root down to the type itself.</summary>
    private sealed class ChainInfo
    {
        /// <summary>False when the chain meets a name twice, or leads into such a chain (a loop of parents).</summary>
        public bool Valid { get; init; }

        /// <summary>The first class of the chain, the one without a parent that resolves.</summary>
        public required ObjectDecl Root { get; init; }

        /// <summary>True when the root names a parent that is no declared type.</summary>
        public bool RootHasParent { get; init; }

        /// <summary>True when the type, or a type above it, declares a wire name or an order twice.</summary>
        public bool FaultAtOrAbove { get; init; }

        /// <summary>The members of all the levels above the type itself: the position of its first member.</summary>
        public int AncestorMembers { get; init; }

        /// <summary>The number of ancestors the type has: 0 for a root.</summary>
        public int Depth { get; init; }

        /// <summary>The members the level of the type itself declares.</summary>
        public int LevelMembers { get; init; }

        /// <summary>The members that carry the wire name of a member of a level above, with the first such level.</summary>
        public List<(MemberDecl Member, string Level)> Hidden { get; } = [];
    }

    private readonly Dictionary<ObjectDecl, ChainInfo> _chains = [with(ReferenceEqualityComparer.Instance)];

    /// <summary>The most ancestors a type has (OT-CAT-021): the depth limit of OT-CAT-053 and of a value.</summary>
    private const int MAX_PARENT_CHAIN = 64;

    /// <summary>The most names a message about a loop of parents lists.</summary>
    private const int MAX_LOOP_NAMES = 16;

    private ChainInfo? ChainOf(ObjectDecl o) => _chains.GetValueOrDefault(o);

    /// <summary>The root of the parent chain of <paramref name="o"/>, or null when the chain has a loop or a parent that does not resolve.</summary>
    public ObjectDecl? RootOf(ObjectDecl o) =>
        ChainOf(o) is { Valid: true, RootHasParent: false } info ? info.Root : null;

    /// <summary>The object type that <paramref name="o"/> names as its parent, or null.</summary>
    private ObjectDecl? ParentOf(ObjectDecl o)
    {
        if (o.Parent is null)
        {
            return null;
        }

        return TypeExpressions.TryParse(o.Parent, out _) is NamedExpr named
            ? _objects.GetValueOrDefault(named.Name)
            : null;
    }

    /// <summary>
    /// Walks the forest of the parent links once, from each root down, with an explicit stack, so that a chain of any depth
    /// costs its length once and no stack: for each type, whether its chain is a loop, where it starts, what the levels
    /// above it declare and how many members they have. A type that no walk from a root reaches is in a loop of parents or
    /// below one.
    /// </summary>
    private void BuildChains()
    {
        var universe = new List<ObjectDecl>(_model.Objects);
        universe.AddRange(_unionBases.Select(name => _objects[name]));
        var children = new Dictionary<ObjectDecl, List<ObjectDecl>>(ReferenceEqualityComparer.Instance);
        var roots = new List<ObjectDecl>();
        foreach (var o in universe)
        {
            if (ParentOf(o) is { } parent)
            {
                if (!children.TryGetValue(parent, out var list))
                {
                    children[parent] = list = [];
                }

                list.Add(o);
            }
            else
            {
                roots.Add(o);
            }
        }

        var onPath = new Dictionary<string, int>(StringComparer.Ordinal);
        var declarers = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        var stack = new Stack<(ObjectDecl Node, ChainInfo? Above, bool Leaving)>();
        foreach (var root in roots)
        {
            stack.Push((root, null, false));
        }

        while (stack.Count > 0)
        {
            var (node, above, leaving) = stack.Pop();
            if (leaving)
            {
                if (--onPath[node.Name] == 0)
                {
                    onPath.Remove(node.Name);
                }

                if (above!.Valid)
                {
                    foreach (var m in node.Members)
                    {
                        declarers[m.Name].RemoveAt(declarers[m.Name].Count - 1);
                    }
                }

                continue;
            }

            var valid = (above is null || above.Valid) && !onPath.ContainsKey(node.Name);
            var info = new ChainInfo
            {
                Valid = valid,
                Root = above?.Root ?? node,
                RootHasParent = above?.RootHasParent ?? (node.Parent is not null),
                FaultAtOrAbove = (above?.FaultAtOrAbove ?? false) || HasLocalFault(node),
                AncestorMembers = above is null ? 0 : above.AncestorMembers + above.LevelMembers,
                LevelMembers = node.Members.Count,
                Depth = above is null ? 0 : above.Depth + 1,
            };
            if (valid)
            {
                foreach (var m in node.Members)
                {
                    if (declarers.TryGetValue(m.Name, out var levels) && levels.Count > 0)
                    {
                        info.Hidden.Add((m, levels[0]));
                    }
                }

                foreach (var m in node.Members)
                {
                    if (!declarers.TryGetValue(m.Name, out var levels))
                    {
                        declarers[m.Name] = levels = [];
                    }

                    levels.Add(node.Name);
                }
            }

            _chains[node] = info;
            onPath[node.Name] = onPath.GetValueOrDefault(node.Name) + 1;
            stack.Push((node, info, true));
            if (children.TryGetValue(node, out var below))
            {
                foreach (var child in below)
                {
                    stack.Push((child, info, false));
                }
            }
        }
    }

    /// <summary>The names of the chain from a type upward, stopping when a name repeats or after <see cref="MAX_LOOP_NAMES"/>.</summary>
    private List<string> WalkNames(ObjectDecl o)
    {
        var names = new List<string>();
        for (var current = o; current is not null; current = ParentOf(current))
        {
            var repeats = names.Contains(current.Name);
            names.Add(current.Name);
            if (repeats)
            {
                break;
            }

            if (names.Count >= MAX_LOOP_NAMES)
            {
                names.Add("...");
                break;
            }
        }

        return names;
    }

    /// <summary>Reports the members that hide a member of a level above, and the positions that are not the ranks of OT-WIRE-524.</summary>
    private void CheckChain(ObjectDecl o, ChainInfo info, string path)
    {
        if (info.Depth == MAX_PARENT_CHAIN + 1)
        {
            _findings.Add(
                new Finding(
                    "parent-chain-too-deep",
                    path + "/parent",
                    $"'{o.Name}' has {Ordinal(info.Depth)} ancestors and the most is {Ordinal(MAX_PARENT_CHAIN)}: a generator writes the members of the whole chain into every leaf type (OT-CAT-021)"
                )
            );
        }

        foreach (var (m, level) in info.Hidden)
        {
            _findings.Add(
                new Finding(
                    "duplicate-member-name",
                    $"{path}/members/{Ordinal(m.Index)}/name",
                    $"'{CatalogSchema.Quoted(o.Name)}.{CatalogSchema.Quoted(m.Name)}' hides the member of '{CatalogSchema.Quoted(level)}': a wire name occurs once in a chain (OT-WIRE-523)"
                )
            );
        }

        if (info.Hidden.Count > 0 || info.RootHasParent || info.FaultAtOrAbove)
        {
            // a fault is already reported, or the chain ends at a parent that does not resolve
            return;
        }

        // the key puts the level first, so the rank of a member is the members of the levels above plus its rank in its own level
        var ranked = MemberOrder.Rank([
            (IReadOnlyList<(string, BigInteger?)>)[.. o.Members.Select(m => (m.Name, m.Order))],
        ]);
        var rankOf = new int[o.Members.Count];
        for (var k = 0; k < ranked.Count; k++)
        {
            rankOf[ranked[k].Index] = info.AncestorMembers + k;
        }

        for (var i = 0; i < o.Members.Count; i++)
        {
            var m = o.Members[i];
            if (m.Position != rankOf[i])
            {
                _findings.Add(
                    new Finding(
                        "invalid-position",
                        $"{path}/members/{Ordinal(m.Index)}/position",
                        $"'{CatalogSchema.Quoted(o.Name)}.{CatalogSchema.Quoted(m.Name)}' has the position {m.Position}, its rank under OT-WIRE-523 is {rankOf[i]}"
                    )
                );
            }
        }
    }

    private static bool HasLocalFault(ObjectDecl level)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        var orders = new HashSet<BigInteger>();
        foreach (var m in level.Members)
        {
            if (!names.Add(m.Name) || (m.Order is { } order && !orders.Add(order)))
            {
                return true;
            }
        }

        return false;
    }
}
