// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;

namespace OpenTransport.Validation;

/// <summary>A parsed type expression (spec/catalog.md section 5).</summary>
internal abstract record TypeExpr
{
    private static readonly ConditionalWeakTable<TypeExpr, string> Texts = [];

    /// <summary>The canonical text of the expression, built once per node.</summary>
    public string Text => Texts.GetValue(this, static e => e.BuildText());

    /// <summary>Builds the canonical text from the text of the children.</summary>
    protected abstract string BuildText();
}

/// <summary>One of the 27 leaf kinds, such as <c>int32</c> or <c>uuid</c>.</summary>
internal sealed record KindExpr(string Kind) : TypeExpr
{
    /// <inheritdoc/>
    protected override string BuildText() => Kind;
}

/// <summary><c>list&lt;T&gt;</c>.</summary>
internal sealed record ListExpr(TypeExpr Item) : TypeExpr
{
    /// <inheritdoc/>
    protected override string BuildText() => "list<" + Item.Text + ">";
}

/// <summary><c>map&lt;V&gt;</c> (string keys) or <c>map&lt;uuid,V&gt;</c> (<paramref name="UuidKeys"/>).</summary>
internal sealed record MapExpr(bool UuidKeys, TypeExpr Value) : TypeExpr
{
    /// <inheritdoc/>
    protected override string BuildText() => UuidKeys ? "map<uuid," + Value.Text + ">" : "map<" + Value.Text + ">";
}

/// <summary><c>nullable&lt;T&gt;</c>.</summary>
internal sealed record NullableExpr(TypeExpr Inner) : TypeExpr
{
    /// <inheritdoc/>
    protected override string BuildText() => "nullable<" + Inner.Text + ">";
}

/// <summary>A declared type or a type parameter, with the arguments of a closed generic.</summary>
internal sealed record NamedExpr(string Name, IReadOnlyList<TypeExpr> Args) : TypeExpr
{
    /// <inheritdoc/>
    protected override string BuildText() =>
        Args.Count == 0 ? Name : Name + "<" + string.Join(",", Args.Select(a => a.Text)) + ">";
}

/// <summary>
/// Gives every type expression an integer by its structure, so that two expressions are equal exactly when their texts
/// are, and a set or a table of closed uses is keyed by integers and never by a text that a hostile catalog makes
/// millions of characters long (OT-CAT-022). The key of a node is made of the ids of its children, so it is as long as
/// the node has children, never as long as the text.
/// </summary>
internal sealed class TypeInterner
{
    private readonly Dictionary<TypeExpr, int> _byNode = [with(ReferenceEqualityComparer.Instance)];
    private readonly Dictionary<string, int> _byKey = [with(StringComparer.Ordinal)];

    /// <summary>The id of <paramref name="expression"/>; equal for equal texts, computed once per node, with no recursion.</summary>
    public int Id(TypeExpr expression)
    {
        ArgumentNullException.ThrowIfNull(expression);
        if (_byNode.TryGetValue(expression, out var known))
        {
            return known;
        }

        var stack = new Stack<(TypeExpr Node, bool ChildrenDone)>();
        stack.Push((expression, false));
        while (stack.Count > 0)
        {
            var (node, childrenDone) = stack.Pop();
            if (_byNode.ContainsKey(node))
            {
                continue;
            }

            if (!childrenDone)
            {
                stack.Push((node, true));
                foreach (var child in Children(node))
                {
                    if (!_byNode.ContainsKey(child))
                    {
                        stack.Push((child, false));
                    }
                }

                continue;
            }

            var key = KeyOf(node);
            if (!_byKey.TryGetValue(key, out var id))
            {
                id = _byKey.Count;
                _byKey[key] = id;
            }

            _byNode[node] = id;
        }

        return _byNode[expression];
    }

    private string KeyOf(TypeExpr node)
    {
        switch (node)
        {
            case KindExpr kind:
                return "k" + kind.Kind;
            case ListExpr list:
                return "l" + Id(list.Item).ToString(CultureInfo.InvariantCulture);
            case MapExpr map:
                return (map.UuidKeys ? "u" : "m") + Id(map.Value).ToString(CultureInfo.InvariantCulture);
            case NullableExpr nullable:
                return "n" + Id(nullable.Inner).ToString(CultureInfo.InvariantCulture);
            case NamedExpr named:
                var key = new StringBuilder("N").Append(named.Name).Append('(');
                foreach (var argument in named.Args)
                {
                    key.Append(Id(argument).ToString(CultureInfo.InvariantCulture)).Append(',');
                }

                return key.Append(')').ToString();
            default:
                throw new InvalidOperationException("an unknown type expression");
        }
    }

    internal static IEnumerable<TypeExpr> Children(TypeExpr expression) =>
        expression switch
        {
            ListExpr list => [list.Item],
            MapExpr map => [map.Value],
            NullableExpr nullable => [nullable.Inner],
            NamedExpr named => named.Args,
            _ => [],
        };

    /// <summary>
    /// The text of <paramref name="expression"/> cut at <paramref name="maxLength"/> characters, for a message: a closed use
    /// can have a text of millions of characters, and a message never needs more than where it is.
    /// </summary>
    public static string Describe(TypeExpr expression, int maxLength = 160)
    {
        ArgumentNullException.ThrowIfNull(expression);
        var text = new StringBuilder();
        var work = new Stack<object>();
        work.Push(expression);
        while (work.Count > 0 && text.Length <= maxLength)
        {
            switch (work.Pop())
            {
                case string literal:
                    text.Append(literal);
                    break;
                case KindExpr kind:
                    text.Append(kind.Kind);
                    break;
                case ListExpr list:
                    text.Append("list<");
                    work.Push(">");
                    work.Push(list.Item);
                    break;
                case MapExpr map:
                    text.Append(map.UuidKeys ? "map<uuid," : "map<");
                    work.Push(">");
                    work.Push(map.Value);
                    break;
                case NullableExpr nullable:
                    text.Append("nullable<");
                    work.Push(">");
                    work.Push(nullable.Inner);
                    break;
                case NamedExpr named:
                    text.Append(named.Name);
                    if (named.Args.Count > 0)
                    {
                        text.Append('<');
                        work.Push(">");
                        for (var i = named.Args.Count - 1; i >= 0; i--)
                        {
                            work.Push(named.Args[i]);
                            if (i > 0)
                            {
                                work.Push(",");
                            }
                        }
                    }

                    break;
                default:
                    break;
            }
        }

        return text.Length > maxLength ? text.ToString(0, maxLength) + "..." : text.ToString();
    }
}

/// <summary>A fault of a type expression: the catalog code and the message.</summary>
/// <param name="Code">The code of spec/catalog.md section 12.</param>
/// <param name="Message">What is wrong.</param>
internal sealed record ExpressionFault(string Code, string Message);

/// <summary>The grammar of spec/catalog.md section 5.</summary>
internal static class TypeExpressions
{
    /// <summary>The 27 leaf kinds of the slot table that a type expression names.</summary>
    public static readonly IReadOnlySet<string> LeafKinds = new HashSet<string>(StringComparer.Ordinal)
    {
        "int8",
        "int16",
        "int32",
        "int64",
        "int128",
        "uint8",
        "uint16",
        "uint32",
        "uint64",
        "uint128",
        "binary16",
        "binary32",
        "binary64",
        "binary128",
        "decimal32",
        "decimal64",
        "decimal128",
        "boolean",
        "string",
        "bytes",
        "uuid",
        "uri",
        "datetime",
        "date",
        "time",
        "duration",
        "json",
    };

    /// <summary>The kinds of a path parameter that need no declared type (OT-CAT-062).</summary>
    public static readonly IReadOnlySet<string> PathKinds = new HashSet<string>(StringComparer.Ordinal)
    {
        "int8",
        "int16",
        "int32",
        "int64",
        "int128",
        "uint8",
        "uint16",
        "uint32",
        "uint64",
        "uint128",
        "boolean",
        "string",
        "uuid",
        "date",
        "time",
        "datetime",
    };

    /// <summary>CLR-only and legacy kind names, each with the name that replaces it (OT-CAT-050).</summary>
    public static readonly IReadOnlyDictionary<string, string> BannedKinds = new Dictionary<string, string>(
        StringComparer.Ordinal
    )
    {
        ["money"] = "decimal128",
        ["decimal"] = "decimal128",
        ["Decimal"] = "decimal128",
        ["f16"] = "binary16",
        ["f32"] = "binary32",
        ["f64"] = "binary64",
        ["f128"] = "binary128",
        ["set"] = "list<T>",
        ["integer"] = "a sized integer kind such as int32",
        ["number"] = "a sized integer or binary float kind",
        ["int"] = "int32",
        ["long"] = "int64",
        ["short"] = "int16",
        ["byte"] = "uint8",
        ["bool"] = "boolean",
        ["float"] = "binary32",
        ["double"] = "binary64",
        ["char"] = "string",
        ["object"] = "json or a union",
        ["dynamic"] = "json or a union",
        ["Guid"] = "uuid",
        ["DateTime"] = "datetime",
        ["DateTimeOffset"] = "datetime",
        ["TimeSpan"] = "duration",
    };

    /// <summary>
    /// OT-CAT-096: the name of an expression that an emitter or a merge writes where a closed generic needs one:
    /// the name of a declared type, the name of the template followed by <c>_</c> and the name of each argument, a kind
    /// as the catalog spells it (a type name begins with a capital letter, so it never equals a kind), and
    /// <c>Nullable_</c> before the name of what a <c>nullable</c> wraps.
    /// </summary>
    /// <exception cref="ArgumentException">The expression is a <c>list</c> or a <c>map</c>, which is never an argument (OT-CAT-054).</exception>
    public static string DerivedName(TypeExpr expression)
    {
        ArgumentNullException.ThrowIfNull(expression);
        return expression switch
        {
            KindExpr kind => kind.Kind,
            NamedExpr named => named.Name + string.Concat(named.Args.Select(argument => "_" + DerivedName(argument))),
            NullableExpr nullable => "Nullable_" + DerivedName(nullable.Inner),
            _ => throw new ArgumentException(
                $"'{TypeInterner.Describe(expression)}' is a collection, which is never a closed-generic argument and has no derived name (OT-CAT-054)",
                nameof(expression)
            ),
        };
    }

    /// <summary>
    /// The nesting of an expression (OT-CAT-053): each <c>list</c>, each <c>map</c> and each closed generic adds one
    /// level to the deepest of its arguments; <c>nullable</c>, a kind and a bare name add none. It never counts more
    /// levels than a value of the type needs, so a fault is a type that no value can fill to its innermost slot.
    /// </summary>
    public static int Depth(TypeExpr expression)
    {
        ArgumentNullException.ThrowIfNull(expression);
        var deepest = 0;
        var stack = new Stack<(TypeExpr Node, int Depth)>();
        stack.Push((expression, 0));
        while (stack.Count > 0)
        {
            var (node, depth) = stack.Pop();
            deepest = Math.Max(deepest, depth);
            switch (node)
            {
                case ListExpr list:
                    stack.Push((list.Item, depth + 1));
                    break;
                case MapExpr map:
                    stack.Push((map.Value, depth + 1));
                    break;
                case NullableExpr nullable:
                    stack.Push((nullable.Inner, depth));
                    break;
                case NamedExpr { Args.Count: > 0 } named:
                    foreach (var argument in named.Args)
                    {
                        stack.Push((argument, depth + 1));
                    }

                    break;
                default:
                    break;
            }
        }

        return deepest;
    }

    /// <summary>Parses <paramref name="text"/>; on a fault returns null and sets <paramref name="fault"/>.</summary>
    public static TypeExpr? TryParse(string text, out ExpressionFault? fault)
    {
        ArgumentNullException.ThrowIfNull(text);
        var parser = new Parser(text);
        var expression = parser.ParseExpression();
        if (expression is null)
        {
            fault = parser.Fault;
            return null;
        }

        if (parser.Position != text.Length)
        {
            fault = new ExpressionFault(
                "invalid-type-expression",
                $"'{text}' has text after the type at position {parser.Position}"
            );
            return null;
        }

        fault = null;
        return expression;
    }

    private sealed class Parser(string text)
    {
        public int Position { get; private set; }

        public ExpressionFault? Fault { get; private set; }

        private int _depth;

        /// <summary>The most syntactic levels the parser follows: 64 levels that count, a <c>nullable</c> around each of them and around the kind, 64 + 65 + 1 (OT-CAT-022, OT-CAT-053).</summary>
        private const int MAX_PARSE_DEPTH = 130;

        public TypeExpr? ParseExpression()
        {
            if (++_depth > MAX_PARSE_DEPTH)
            {
                return Fail(
                    "type-nesting-too-deep",
                    $"the type expression nests more than {MAX_PARSE_DEPTH.ToString(System.Globalization.CultureInfo.InvariantCulture)} syntactic levels, the most a valid expression has (OT-CAT-022, OT-CAT-053)"
                );
            }

            try
            {
                return ParseLevel();
            }
            finally
            {
                _depth--;
            }
        }

        private TypeExpr? ParseLevel()
        {
            var start = Position;
            while (Position < text.Length && (char.IsAsciiLetterOrDigit(text[Position]) || text[Position] == '.'))
            {
                Position++;
            }

            var name = text[start..Position];
            if (name.Length == 0)
            {
                return Fail("invalid-type-expression", $"'{text}' needs a name at position {start}");
            }

            // a qualified name (format 1.1) is segments that each begin with a capital letter (OT-CAT-097); no kind, constructor
            // or banned name holds a dot, so those are judged on undotted names only
            if (
                name.Contains('.', StringComparison.Ordinal)
                && !name.Split('.').All(segment => segment.Length > 0 && char.IsAsciiLetterUpper(segment[0]))
            )
            {
                return Fail(
                    "invalid-type-expression",
                    $"'{text}' has a name at position {start} that is not segments joined by dots, each beginning with a capital letter (OT-CAT-097)"
                );
            }

            var arguments = new List<TypeExpr>();
            if (Position < text.Length && text[Position] == '<')
            {
                Position++;
                while (true)
                {
                    var argument = ParseExpression();
                    if (argument is null)
                    {
                        return null;
                    }

                    arguments.Add(argument);
                    if (Position < text.Length && text[Position] == ',')
                    {
                        Position++;
                        continue;
                    }

                    break;
                }

                if (Position >= text.Length || text[Position] != '>')
                {
                    return Fail("invalid-type-expression", $"'{text}' has an unclosed '<' at position {Position}");
                }

                Position++;
            }

            return Build(name, arguments);
        }

        private TypeExpr? Build(string name, List<TypeExpr> arguments)
        {
            switch (name)
            {
                case "list":
                    return arguments.Count == 1
                        ? new ListExpr(arguments[0])
                        : Fail("arity-mismatch", $"'list' takes one type argument, '{text}' gives {arguments.Count}");
                case "nullable":
                    return arguments.Count == 1
                        ? new NullableExpr(arguments[0])
                        : Fail(
                            "arity-mismatch",
                            $"'nullable' takes one type argument, '{text}' gives {arguments.Count}"
                        );
                case "map":
                    return BuildMap(arguments);
            }

            if (LeafKinds.Contains(name))
            {
                return arguments.Count == 0
                    ? new KindExpr(name)
                    : Fail("arity-mismatch", $"the kind '{name}' takes no type argument");
            }

            if (BannedKinds.TryGetValue(name, out var replacement))
            {
                return Fail("banned-kind", $"'{name}' is not a kind of the catalog; use {replacement}");
            }

            return new NamedExpr(name, arguments);
        }

        private TypeExpr? BuildMap(List<TypeExpr> arguments)
        {
            if (arguments.Count == 1)
            {
                return new MapExpr(false, arguments[0]);
            }

            if (arguments.Count != 2)
            {
                return Fail(
                    "arity-mismatch",
                    $"'map' takes a value type, or a key kind and a value type, '{text}' gives {arguments.Count}"
                );
            }

            return arguments[0] switch
            {
                KindExpr { Kind: "uuid" } => new MapExpr(true, arguments[1]),
                KindExpr { Kind: "string" } => Fail(
                    "non-canonical-type-expression",
                    "a map with string keys is written map<V>, not map<string,V>"
                ),
                _ => Fail("invalid-map-key", $"a map key is string or uuid, not '{arguments[0].Text}' (OT-WIRE-514)"),
            };
        }

        private TypeExpr? Fail(string code, string message)
        {
            Fault ??= new ExpressionFault(code, message);
            return null;
        }
    }
}
