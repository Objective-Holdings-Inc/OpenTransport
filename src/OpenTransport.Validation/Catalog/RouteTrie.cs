// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Collections.Generic;

namespace OpenTransport.Validation;

/// <summary>
/// Gives each route text a number, its node: two routes have one node exactly when their texts are equal, however they
/// are split between a service, a hub and an operation. It is a path-compressed trie over characters. An edge is a slice
/// of a text that was added, and a text makes at most two nodes (a leaf, and the point where an edge splits), so what is
/// kept grows with the number of the texts and with their length, never with the number of their segments. A route is
/// added from the node of its prefix, and so costs the length of its own part and not that of the prefix.
/// </summary>
internal sealed class RouteTrie
{
    private const int ROOT = 0;

    /// <summary>The node below a node whose edge starts with a character: no two edges of one node start with the same one.</summary>
    private readonly Dictionary<(int Parent, char First), int> _children = [];

    private readonly List<Node> _nodes = [new(ReadOnlyMemory<char>.Empty, IsReserved: false)];

    /// <summary>
    /// Adds a part below a route, joined with <c>/</c>, or gives the point it has already. An empty part is the route
    /// itself, and a part below the empty route has no <c>/</c> before it.
    /// </summary>
    public RoutePoint Append(RoutePoint route, string? part)
    {
        if (string.IsNullOrEmpty(part))
        {
            return route;
        }

        return Walk(route.Node == ROOT ? route : Walk(route, "/"), part);
    }

    /// <summary>
    /// Reserves a route and every route below it. It holds for the points that <see cref="Append"/> gives afterwards, so
    /// the reserved routes are added before the routes that are judged.
    /// </summary>
    public void Reserve(RoutePoint route) => _nodes[route.Node] = _nodes[route.Node] with { IsReserved = true };

    /// <summary>True when the route is a reserved one itself, and not only below one.</summary>
    public bool IsReserved(RoutePoint route) => _nodes[route.Node].IsReserved;

    private RoutePoint Walk(RoutePoint start, string text)
    {
        var (at, isAtOrBelowReserved) = start;
        var position = 0;
        while (position < text.Length)
        {
            if (!_children.TryGetValue((at, text[position]), out var child))
            {
                child = _nodes.Count;
                _nodes.Add(new Node(text.AsMemory(position), IsReserved: false));
                _children.Add((at, text[position]), child);
                return new RoutePoint(child, isAtOrBelowReserved);
            }

            var edge = _nodes[child].Edge;
            var shared = edge.Span.CommonPrefixLength(text.AsSpan(position));
            at = shared == edge.Length ? child : Split(at, child, shared);
            position += shared;
            // a reserved route is matched where a segment ends: a part ends one, and no reserved route ends with '/'
            isAtOrBelowReserved |= _nodes[at].IsReserved && (position == text.Length || text[position] == '/');
        }

        return new RoutePoint(at, isAtOrBelowReserved);
    }

    /// <summary>Puts a node into the edge of a child, above the child, which stays the node of its text.</summary>
    private int Split(int parent, int child, int length)
    {
        var node = _nodes[child];
        var middle = _nodes.Count;
        _nodes.Add(new Node(node.Edge[..length], IsReserved: false));
        _nodes[child] = node with { Edge = node.Edge[length..] };
        _children[(parent, node.Edge.Span[0])] = middle;
        _children.Add((middle, node.Edge.Span[length]), child);
        return middle;
    }

    private readonly record struct Node(ReadOnlyMemory<char> Edge, bool IsReserved);
}

/// <summary>
/// A route of a <see cref="RouteTrie"/>: its node, and whether it is a reserved route or below one. The default is the
/// empty route.
/// </summary>
internal readonly record struct RoutePoint(int Node, bool IsAtOrBelowReserved);
