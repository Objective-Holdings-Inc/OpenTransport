// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Collections.Generic;
using System.Linq;

namespace OpenTransport.Validation;

/// <summary>The rules of the generic templates that look at the catalog as a whole: regular recursion and finite values.</summary>
internal sealed partial class TypeRules
{
    /// <summary>
    /// OT-CAT-022: a template that names itself, or a template on a path back to it, does so only with its own parameters.
    /// The templates that reach each other are one strongly connected component, found once for the catalog, so a use is
    /// non-regular exactly when it names a template of its own component with arguments other than its parameters.
    /// </summary>
    private void CheckRegularGenerics()
    {
        // a name that is declared twice is reported by the duplicate-name rule; the first declaration is the template here
        var templates = _model
            .Objects.Where(o => o.Parameters.Count > 0)
            .DistinctBy(o => o.Name, StringComparer.Ordinal)
            .ToList();
        var index = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < templates.Count; i++)
        {
            index[templates[i].Name] = i;
        }

        var uses = new List<(string Path, NamedExpr Use)>[templates.Count];
        var edges = new List<int>[templates.Count];
        for (var i = 0; i < templates.Count; i++)
        {
            uses[i] =
            [
                .. TemplateExpressions(templates[i])
                    .SelectMany(e =>
                        NamedUses(e.Expression)
                            .Where(u => index.ContainsKey(u.Name) && u.Args.Count > 0)
                            .Select(u => (e.Path, Use: u))
                    ),
            ];
            edges[i] = [.. uses[i].Select(u => index[u.Use.Name]).Distinct()];
        }

        var component = Components(edges);
        for (var i = 0; i < templates.Count; i++)
        {
            var template = templates[i];
            foreach (var (path, use) in uses[i])
            {
                if (component[index[use.Name]] != component[i] || NamesOwnParameters(template, use))
                {
                    continue;
                }

                _nonRegular.Add(template.Name);
                _findings.Add(
                    new Finding(
                        "non-regular-generic",
                        $"/types/{Ordinal(template.Index)}{path}",
                        $"'{template.Name}' names '{TypeInterner.Describe(use)}' on a path back to itself with arguments other than its own parameters <{string.Join(",", template.Parameters)}>: closing it would never end (OT-CAT-022)"
                    )
                );
            }
        }
    }

    private static bool NamesOwnParameters(ObjectDecl template, NamedExpr use) =>
        use.Args.Count == template.Parameters.Count
        && use.Args.Select(
                (a, k) =>
                    a is NamedExpr { Args.Count: 0 } bare && bare.Name == template.Parameters[k]
            )
            .All(same => same);

    /// <summary>The strongly connected component of every node (Tarjan's algorithm, with an explicit stack).</summary>
    private static int[] Components(List<int>[] edges)
    {
        var n = edges.Length;
        var order = new int[n];
        var low = new int[n];
        var onStack = new bool[n];
        var component = new int[n];
        Array.Fill(order, -1);
        var open = new Stack<int>();
        var work = new Stack<(int Node, int Edge)>();
        var counter = 0;
        var components = 0;
        for (var root = 0; root < n; root++)
        {
            if (order[root] != -1)
            {
                continue;
            }

            work.Push((root, 0));
            while (work.Count > 0)
            {
                var (v, e) = work.Pop();
                if (e == 0)
                {
                    order[v] = low[v] = counter++;
                    open.Push(v);
                    onStack[v] = true;
                }
                else
                {
                    low[v] = Math.Min(low[v], low[edges[v][e - 1]]);
                }

                var descended = false;
                for (; e < edges[v].Count; e++)
                {
                    var w = edges[v][e];
                    if (order[w] == -1)
                    {
                        work.Push((v, e + 1));
                        work.Push((w, 0));
                        descended = true;
                        break;
                    }

                    if (onStack[w])
                    {
                        low[v] = Math.Min(low[v], order[w]);
                    }
                }

                if (descended || low[v] != order[v])
                {
                    continue;
                }

                int member;
                do
                {
                    member = open.Pop();
                    onStack[member] = false;
                    component[member] = components;
                } while (member != v);
                components++;
            }
        }

        return component;
    }

    /// <summary>
    /// A declared type or a union base that the finite-value pass judges: the members and the parent it requires, with the
    /// position of each type parameter it has.
    /// </summary>
    private sealed class Requirer(string key, IReadOnlyDictionary<string, int> parameters)
    {
        public string Key { get; } = key;

        public IReadOnlyDictionary<string, int> Parameters { get; } = parameters;

        /// <summary>The type parameters whose argument must have a finite value for a use of this template to have one.</summary>
        public HashSet<int> Required { get; } = [];

        /// <summary>The uses of this template that the types judged so far require.</summary>
        public List<RequiredUse> Uses { get; } = [];

        public List<string> Needs { get; } = [];

        public HashSet<string> NeedSet { get; } = new(StringComparer.Ordinal);
    }

    /// <summary>A use of a template inside a required member, and the arguments of it that are already required.</summary>
    private sealed record RequiredUse(Requirer Holder, NamedExpr Use)
    {
        public HashSet<int> Arguments { get; } = [];
    }

    /// <summary>
    /// OT-CAT-023: every type needs a finite value. A type has one when everything its required members name has one; a
    /// list, a map and a nullable slot can be empty and need nothing, a union needs one case, and a type parameter stands
    /// for a type that has one. A template is judged once, in its declared form, and a use of it asks for the arguments of
    /// the parameters the template requires, found by one fixed point over the templates, so no use is ever closed: the
    /// pass visits each member and each use written in the catalog a bounded number of times and has no budget of its
    /// own (the budget of OT-CAT-022 is that of closing).
    /// </summary>
    private void CheckFiniteValues()
    {
        var requirers = new Dictionary<string, Requirer>(StringComparer.Ordinal);
        var work =
            new Queue<(Requirer Holder, TypeExpr? Expression, RequiredUse? Use, int Argument)>();
        foreach (var o in _model.Objects.Where(o => _objects[o.Name] == o))
        {
            var parameters = new Dictionary<string, int>(StringComparer.Ordinal);
            for (var k = 0; k < o.Parameters.Count; k++)
            {
                parameters.TryAdd(o.Parameters[k], k);
            }

            requirers[o.Name] = new Requirer(o.Name, parameters);
        }

        foreach (var u in _unions.Values.Where(u => _unionBases.Contains(u.Name)))
        {
            requirers["@" + u.Name] = new Requirer("@" + u.Name, new Dictionary<string, int>());
            requirers[u.Name] = new Requirer(u.Name, new Dictionary<string, int>());
        }

        void Need(Requirer holder, string need)
        {
            if (holder.NeedSet.Add(need))
            {
                holder.Needs.Add(need);
            }
        }

        // a template refused as non-regular is taken to have a value (OT-CAT-023); a limit of closing is no reason, for no use is closed here
        bool Refused(string name) => _nonRegular.Contains(name);

        foreach (var o in _model.Objects.Where(o => _objects[o.Name] == o && !Refused(o.Name)))
        {
            var holder = requirers[o.Name];
            var chainValid = ChainOf(o) is { Valid: true };
            foreach (var (path, _, expression) in MembersOf(o))
            {
                if (path != "/parent")
                {
                    work.Enqueue((holder, expression, null, 0));
                }
                else if (chainValid)
                {
                    // a parent that parent-cycle refuses is not followed; a union as a parent is its base members
                    if (
                        expression is NamedExpr { Args.Count: 0 } named
                        && _unionBases.Contains(named.Name)
                    )
                    {
                        Need(holder, "@" + named.Name);
                    }
                    else
                    {
                        work.Enqueue((holder, expression, null, 0));
                    }
                }
            }
        }

        foreach (var u in _unions.Values.Where(u => _unionBases.Contains(u.Name)))
        {
            var anyOf = requirers[u.Name];
            foreach (var c in u.Cases)
            {
                Need(anyOf, c.Type);
            }

            var members = requirers["@" + u.Name];
            foreach (var m in u.Members)
            {
                if (TypeExpressions.TryParse(m.Type, out _) is { } expression)
                {
                    work.Enqueue((members, expression, null, 0));
                }
            }
        }

        while (work.Count > 0)
        {
            var (holder, expression, use, argument) = work.Dequeue();
            if (use is not null)
            {
                if (use.Arguments.Add(argument))
                {
                    work.Enqueue((use.Holder, use.Use.Args[argument], null, 0));
                }

                continue;
            }

            switch (expression)
            {
                case NamedExpr { Args.Count: 0 } named:
                    if (holder.Parameters.TryGetValue(named.Name, out var position))
                    {
                        if (holder.Required.Add(position))
                        {
                            foreach (var user in holder.Uses)
                            {
                                work.Enqueue((holder, null, user, position));
                            }
                        }
                    }
                    else if (
                        requirers.ContainsKey(named.Name)
                        && _objects[named.Name].Parameters.Count == 0
                    )
                    {
                        Need(holder, named.Name);
                    }

                    break;
                case NamedExpr named
                    when requirers.TryGetValue(named.Name, out var callee)
                        && IsTemplate(named.Name, named.Args.Count)
                        && !Refused(named.Name):
                    var required = new RequiredUse(holder, named);
                    callee.Uses.Add(required);
                    Need(holder, named.Name);
                    foreach (var position2 in callee.Required.ToList())
                    {
                        work.Enqueue((holder, null, required, position2));
                    }

                    break;
                default:
                    break;
            }
        }

        var nodes = requirers.ToDictionary(
            r => r.Key,
            r => (r.Value.Needs, AnyOf: !r.Key.StartsWith('@') && _unionBases.Contains(r.Key)),
            StringComparer.Ordinal
        );
        var inhabited = Inhabited(nodes);
        foreach (
            var o in _model.Objects.Where(o =>
                _objects[o.Name] == o && ChainOf(o) is { Valid: true }
            )
        )
        {
            if (!inhabited.Contains(o.Name))
            {
                _findings.Add(
                    new Finding(
                        "uninhabitable-type",
                        "/types/" + Ordinal(o.Index),
                        $"'{o.Name}' has no finite value: its required members lead back to itself"
                    )
                );
            }
        }

        foreach (
            var u in _model.Unions.Where(u =>
                _unionBases.Contains(u.Name) && _unions[u.Name] == u && !inhabited.Contains(u.Name)
            )
        )
        {
            _findings.Add(
                new Finding(
                    "uninhabitable-type",
                    "/types/" + Ordinal(u.Index),
                    $"'{u.Name}' has no finite value: none of its cases has one"
                )
            );
        }
    }

    /// <summary>The nodes that have a value: a worklist over the reverse edges, linear in nodes and edges.</summary>
    private HashSet<string> Inhabited(Dictionary<string, (List<string> Needs, bool AnyOf)> nodes)
    {
        bool Trivial(string need) => !nodes.ContainsKey(need) || _enums.ContainsKey(need);
        var pending = new Dictionary<string, int>(StringComparer.Ordinal);
        var reverse = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        var inhabited = new HashSet<string>(StringComparer.Ordinal);
        var queue = new Queue<string>();
        foreach (var (key, (needs, anyOf)) in nodes)
        {
            pending[key] = anyOf
                ? (needs.Count == 0 || needs.Any(Trivial) ? 0 : 1)
                : needs.Count(n => !Trivial(n));
            foreach (var need in needs.Where(n => !Trivial(n)))
            {
                if (!reverse.TryGetValue(need, out var list))
                {
                    reverse[need] = list = [];
                }

                list.Add(key);
            }

            if (pending[key] == 0 && inhabited.Add(key))
            {
                queue.Enqueue(key);
            }
        }

        while (queue.Count > 0)
        {
            var done = queue.Dequeue();
            foreach (var dependent in reverse.GetValueOrDefault(done) ?? [])
            {
                if (!inhabited.Contains(dependent) && --pending[dependent] == 0)
                {
                    inhabited.Add(dependent);
                    queue.Enqueue(dependent);
                }
            }
        }

        return inhabited;
    }
}
