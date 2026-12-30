// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Collections.Generic;
using System.Linq;

namespace OpenTransport.Validation;

/// <summary>
/// The names of the path parameters of a service, a hub or an operation (OT-CAT-062). It holds the names of its own
/// pattern and points to those of the pattern around it, so the names of a service are kept once and not again for each
/// hub and each operation.
/// </summary>
internal sealed class PathParameters
{
    private readonly PathParameters? _outer;
    private readonly IReadOnlyList<string> _names;
    private readonly HashSet<string> _distinct = [with(StringComparer.Ordinal)];

    /// <summary>Reads the names of a pattern that stands below the pattern of <paramref name="outer"/>.</summary>
    public PathParameters(PathParameters? outer, string? pattern)
    {
        _outer = outer;
        _names = RouteKey.Names(pattern ?? string.Empty);
        Count = (outer?.Count ?? 0) + _names.Count;
        HasRepeatedName = outer is { HasRepeatedName: true };
        Text = outer?.Text ?? TextHead.Empty;
        foreach (var name in _names)
        {
            HasRepeatedName |= !_distinct.Add(name) || (outer is not null && outer.Contains(name));
            Text = Text.Append(", ", name);
        }
    }

    /// <summary>The number of names of the whole path.</summary>
    public int Count { get; }

    /// <summary>True when the whole path names a parameter twice.</summary>
    public bool HasRepeatedName { get; }

    /// <summary>The names of the whole path in order, as a message lists them.</summary>
    public TextHead Text { get; }

    /// <summary>The names of the whole path in order.</summary>
    private IEnumerable<string> InOrder => _outer is null ? _names : _outer.InOrder.Concat(_names);

    /// <summary>True when the names of the whole path are these, in this order. The names are read only when their number is right.</summary>
    public bool AreExactly(List<string> names) =>
        names.Count == Count && InOrder.SequenceEqual(names, StringComparer.Ordinal);

    private bool Contains(string name) => _distinct.Contains(name) || (_outer is not null && _outer.Contains(name));
}
