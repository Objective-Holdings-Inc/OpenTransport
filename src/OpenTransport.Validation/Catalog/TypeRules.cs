using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text;

namespace OpenTransport.Validation;

/// <summary>
/// The rules of spec/catalog.md sections 3 and 4 that a schema cannot express: declared types, type
/// expressions, member order and position, inheritance, enums, unions and finite values.
/// </summary>
internal sealed class TypeRules
{
    private static readonly Dictionary<string, (BigInteger Min, BigInteger Max)> Ranges = new(
        StringComparer.Ordinal
    )
    {
        ["int8"] = (sbyte.MinValue, sbyte.MaxValue),
        ["int16"] = (short.MinValue, short.MaxValue),
        ["int32"] = (int.MinValue, int.MaxValue),
        ["int64"] = (long.MinValue, long.MaxValue),
        ["uint8"] = (0, byte.MaxValue),
        ["uint16"] = (0, ushort.MaxValue),
        ["uint32"] = (0, uint.MaxValue),
        ["uint64"] = (0, ulong.MaxValue),
    };

    private readonly CatalogModel _model;
    private readonly List<Finding> _findings;
    private readonly Dictionary<string, ObjectDecl> _objects = new(StringComparer.Ordinal);
    private readonly Dictionary<string, EnumDecl> _enums = new(StringComparer.Ordinal);
    private readonly Dictionary<string, UnionDecl> _unions = new(StringComparer.Ordinal);
    private readonly HashSet<string> _declared = new(StringComparer.Ordinal);
    private readonly HashSet<string> _unionBases = new(StringComparer.Ordinal);
    private readonly HashSet<string> _nonRegular = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _caseOwner = new(StringComparer.Ordinal);
    private readonly HashSet<string> _closureRefused = new(StringComparer.Ordinal);
    private bool _limitReported;
    private readonly int _maxWork;
    private bool _workReported;
    private int _reachWork;
    private bool _reachReported;

    /// <summary>The closed uses the finite-value pass visited: its work units, never more than <see cref="MAX_WORK"/>.</summary>
    public int WorkUnits { get; private set; }

    /// <summary>The most distinct closed uses one use site may lead to, and the most nodes one closed expression may have.</summary>
    private const int MAX_INSTANTIATIONS = 512;
    private const int MAX_NODES = 1024;

    /// <summary>The most closed uses the finite-value pass visits in one catalog, all roots together (OT-CAT-022).</summary>
    public const int MAX_WORK = 100_000;

    /// <summary>The most levels a type expression may nest: the depth limit of a value, OT-WIRE-600 (OT-CAT-053).</summary>
    public const int MAX_NESTING = 64;

    private static readonly IReadOnlySet<string> NoParameters = new HashSet<string>(
        StringComparer.Ordinal
    );

    /// <summary>Names that shadow a core type of C# or Dart in generated code (OT-CAT-091).</summary>
    public static readonly IReadOnlySet<string> CoreTypeNames = new HashSet<string>(
        StringComparer.Ordinal
    )
    {
        // every type name of the C# and Dart columns of spec/slots.json (a test keeps this list a superset)
        "System",
        "Numerics",
        "OpenTransport",
        "Serialization",
        "Int128",
        "UInt128",
        "Uint64",
        "Uint128",
        "Half",
        "Binary128",
        "Float16",
        "Float32",
        "Float128",
        "Decimal32",
        "Decimal64",
        "Decimal128",
        "Guid",
        "UuidValue",
        "DateTimeOffset",
        "DateOnly",
        "TimeOnly",
        "TimeSpan",
        "OffsetDateTime",
        "LocalDate",
        "LocalTime",
        "Duration",
        "String",
        "Uint8List",
        "Flags",
        "IReadOnlyList",
        "IReadOnlyDictionary",
        "List",
        "Map",
        "DataContract",
        "KnownType",
        "JsonNode",
        "JsonValue",
        // the other names generated code and the runtime packages use unqualified
        "DataMember",
        "EnumMember",
        "IReadOnlyCollection",
        "IReadOnlySet",
        "MappableClass",
        "MappableEnum",
        "MappableValue",
        "MappableField",
        "OtWriter",
        "OtReader",
        "Set",
        "Dictionary",
        "Array",
        "Object",
        "Uuid",
        "Int",
        "Integer",
        "Double",
        "Bool",
        "Boolean",
        "Dynamic",
        "Void",
        "Type",
        "Enum",
        "Exception",
        "Error",
        "Task",
        "Stream",
        "Future",
        "Iterable",
        "DateTime",
        "Decimal",
        "Uri",
        "Nullable",
        "Null",
        "Never",
        // the other types of dart:core a generated library or client can name: values, interfaces and the errors it throws
        "ArgumentError",
        "BigInt",
        "Comparable",
        "FormatException",
        "Iterator",
        "Pattern",
        "RangeError",
        "Record",
        "StackTrace",
        "StateError",
        "Symbol",
        "TypeError",
        "UnsupportedError",
        // the CLR names of the keyword types of C#, which generated code can write as System.Int32 and a type of the namespace would hide
        "Byte",
        "Char",
        "Int16",
        "Int32",
        "Int64",
        "IntPtr",
        "SByte",
        "Single",
        "UInt16",
        "UInt32",
        "UInt64",
        "UIntPtr",
    };

    /// <summary>
    /// The core types of Dart that are written in lower case: <c>dart:core</c> declares <c>int</c>, <c>double</c>, <c>num</c>
    /// and <c>bool</c>, and <c>dynamic</c> is a built-in type name. A member of one of these names hides the type inside
    /// its class (<c>final int int;</c> does not compile), and Dart has no escape. The three of them the Dart column of
    /// <c>spec/slots.json</c> names (<c>int</c>, <c>double</c>, <c>bool</c>) are the ones generated code uses; the rest are
    /// the other lower-case types of the language (OT-CAT-093). <c>void</c> and <c>null</c> are reserved words.
    /// </summary>
    public static readonly IReadOnlySet<string> DartCoreTypeIdentifiers = new HashSet<string>(
        StringComparer.Ordinal
    )
    {
        "bool",
        "double",
        "dynamic",
        "int",
        "num",
    };

    /// <summary>
    /// The reserved words of Dart (the language specification, "Reserved words"), plus <c>await</c> and <c>yield</c>, which
    /// are reserved inside the async bodies and generators of a generated client. Dart has no escape for an identifier, so a
    /// wire name, an enum member, an operation name (first letter lowered) or a path parameter that is one of these is refused
    /// (OT-CAT-093).
    /// </summary>
    public static readonly IReadOnlySet<string> DartReservedWords = new HashSet<string>(
        StringComparer.Ordinal
    )
    {
        "assert",
        "await",
        "break",
        "case",
        "catch",
        "class",
        "const",
        "continue",
        "default",
        "do",
        "else",
        "enum",
        "extends",
        "false",
        "final",
        "finally",
        "for",
        "if",
        "in",
        "is",
        "new",
        "null",
        "rethrow",
        "return",
        "super",
        "switch",
        "this",
        "throw",
        "true",
        "try",
        "var",
        "void",
        "while",
        "with",
        "yield",
    };

    /// <summary>
    /// The built-in identifiers of Dart that are written with a capital letter and so can be a type name: Dart refuses to
    /// declare a type with one (<c>built_in_identifier_in_declaration</c>). The others are lower case, so no type name is one.
    /// </summary>
    public static readonly IReadOnlySet<string> DartBuiltInTypeNames = new HashSet<string>(
        StringComparer.Ordinal
    )
    {
        "Function",
    };

    /// <summary>
    /// The keywords of C# (the language reference, "C# keywords"). A wire name that is one is written with the <c>@</c> prefix
    /// where a generator uses it as an identifier (<c>@class</c>); the contextual keywords need none. Not a refusal: C#
    /// has an escape (OT-CAT-093).
    /// </summary>
    public static readonly IReadOnlySet<string> CSharpKeywords = new HashSet<string>(
        StringComparer.Ordinal
    )
    {
        "abstract",
        "as",
        "base",
        "bool",
        "break",
        "byte",
        "case",
        "catch",
        "char",
        "checked",
        "class",
        "const",
        "continue",
        "decimal",
        "default",
        "delegate",
        "do",
        "double",
        "else",
        "enum",
        "event",
        "explicit",
        "extern",
        "false",
        "finally",
        "fixed",
        "float",
        "for",
        "foreach",
        "goto",
        "if",
        "implicit",
        "in",
        "int",
        "interface",
        "internal",
        "is",
        "lock",
        "long",
        "namespace",
        "new",
        "null",
        "object",
        "operator",
        "out",
        "override",
        "params",
        "private",
        "protected",
        "public",
        "readonly",
        "ref",
        "return",
        "sbyte",
        "sealed",
        "short",
        "sizeof",
        "stackalloc",
        "static",
        "string",
        "struct",
        "switch",
        "this",
        "throw",
        "true",
        "try",
        "typeof",
        "uint",
        "ulong",
        "unchecked",
        "unsafe",
        "ushort",
        "using",
        "virtual",
        "void",
        "volatile",
        "while",
    };

    /// <summary>
    /// Member identifiers that C# and Dart define on every object or record and that a generated member would clash
    /// with, as wire names (the first letter lowered, which is how a generator changes a wire name): the members of
    /// <c>System.Object</c> and the ones a C# record synthesises, the members of <c>dart:core</c> <c>Object</c>, and
    /// <c>copyWith</c> of dart_mappable (OT-CAT-092).
    /// </summary>
    public static readonly IReadOnlySet<string> ReservedMemberNames = new HashSet<string>(
        StringComparer.Ordinal
    )
    {
        "equals",
        "getHashCode",
        "toString",
        "getType",
        "referenceEquals",
        "memberwiseClone",
        "finalize",
        "equalityContract",
        "deconstruct",
        "printMembers",
        "hashCode",
        "runtimeType",
        "noSuchMethod",
        "copyWith",
        // top-level functions of dart:core that generated code calls unqualified inside the class: a member of the name hides them
        "identical",
        "print",
    };

    /// <summary>The members a Dart <c>enum</c> defines itself (OT-CAT-092), with the first letter lowered.</summary>
    public static readonly IReadOnlySet<string> ReservedEnumMemberNames = new HashSet<string>(
        StringComparer.Ordinal
    )
    {
        "values",
        "index",
        "name",
        "hashCode",
        "toString",
        "runtimeType",
        "noSuchMethod",
    };

    /// <summary>Creates the rules over a model; faults are added to <paramref name="findings"/>.</summary>
    public TypeRules(CatalogModel model, List<Finding> findings, int maxWork = MAX_WORK)
    {
        _maxWork = maxWork;
        _model = model;
        _findings = findings;
    }

    /// <summary>The object entry named <paramref name="name"/>, or null.</summary>
    public ObjectDecl? FindObject(string name) => _objects.GetValueOrDefault(name);

    /// <summary>The names of the declared types.</summary>
    public IReadOnlySet<string> DeclaredNames => _declared;

    /// <summary>The case types of the union <paramref name="union"/>; empty when it names no union.</summary>
    public IEnumerable<string> CaseTypes(string union) =>
        _unions.TryGetValue(union, out var u) ? u.Cases.Select(c => c.Type) : [];

    /// <summary>True when <paramref name="name"/> names an enum entry.</summary>
    public bool IsEnum(string name) => _enums.ContainsKey(name);

    /// <summary>The root of the parent chain of <paramref name="o"/>, or null when the chain has a cycle or a parent that does not resolve.</summary>
    public ObjectDecl? RootOf(ObjectDecl o) =>
        Chain(o) is { } chain && chain[0].Parent is null ? chain[0] : null;

    /// <summary>Runs every type rule.</summary>
    public void Run()
    {
        Declare();
        CheckRegularGenerics();
        foreach (var o in _model.Objects)
        {
            CheckObject(o);
        }

        foreach (var e in _model.Enums)
        {
            CheckEnum(e);
        }

        foreach (var u in _model.Unions)
        {
            CheckUnion(u);
        }

        CheckFiniteValues();
    }

    /// <summary>
    /// Checks one type expression (OT-CAT-050, 051): its grammar, its names and arities, the abstract types it
    /// names, nullability, and the closure of every generic it uses. Returns the parsed expression, or null.
    /// </summary>
    public TypeExpr? CheckExpression(
        string text,
        string path,
        IReadOnlySet<string> parameters,
        bool allowAbstract = false
    )
    {
        var expression = TypeExpressions.TryParse(text, out var fault);
        if (expression is null)
        {
            _findings.Add(new Finding(fault!.Code, path, fault.Message));
            return null;
        }

        var depth = TypeExpressions.Depth(expression);
        if (depth > MAX_NESTING)
        {
            _findings.Add(
                new Finding(
                    "type-nesting-too-deep",
                    path,
                    $"the type expression nests {depth.ToString(CultureInfo.InvariantCulture)} levels and the most is {MAX_NESTING.ToString(CultureInfo.InvariantCulture)}, the depth limit of a value (OT-CAT-053, OT-WIRE-600)"
                )
            );
        }

        Resolve(expression, path, parameters, allowAbstract);
        return expression;
    }

    /// <summary>
    /// Checks the <c>closedUses</c> of a catalog (OT-CAT-004): each is a type expression that closes a declared template,
    /// no other expression of the catalog names or reaches it, and they are ascending by the bytes of their text.
    /// <paramref name="serviceExpressions"/> are the parameter, request and response types of the operations.
    /// </summary>
    public void CheckClosedUses(IReadOnlyList<string> uses, IEnumerable<string> serviceExpressions)
    {
        ArgumentNullException.ThrowIfNull(uses);
        ArgumentNullException.ThrowIfNull(serviceExpressions);
        var usable = new List<(int Index, NamedExpr Use)>();
        for (var i = 0; i < uses.Count; i++)
        {
            var path = "/closedUses/" + Ordinal(i);
            var before = _findings.Count;
            var expression = CheckExpression(uses[i], path, NoParameters);
            if (expression is not null && !IsUseOrReported(expression))
            {
                _findings.Add(
                    new Finding(
                        "invalid-closed-use",
                        path,
                        $"'{expression.Text}' does not close a template: a closed use is the name of a generic type with its arguments, such as Page<int32> (OT-CAT-004)"
                    )
                );
            }

            if (
                _findings.Count == before
                && expression is NamedExpr { Args.Count: > 0 } use
                && IsTemplate(use.Name, use.Args.Count)
            )
            {
                usable.Add((i, use));
            }
        }

        if (
            uses.Zip(uses.Skip(1))
                .Any(pair => MemberOrder.CompareBytes(pair.First, pair.Second) > 0)
        )
        {
            _findings.Add(
                new Finding(
                    "closed-use-order",
                    "/closedUses",
                    "the closed uses are not listed ascending by the UTF-8 bytes of their text (OT-CAT-004)"
                )
            );
        }

        CheckRedundantClosedUses(uses, usable, serviceExpressions);
    }

    /// <summary>
    /// OT-CAT-004: <c>closedUses</c> is the minimal set. An entry that a member, a parent, a parameter, a request or a
    /// response names, that closing a template for one of those reaches, or that another entry names or reaches, is
    /// refused; of two entries that reach each other, the later one is.
    /// </summary>
    private void CheckRedundantClosedUses(
        IReadOnlyList<string> uses,
        List<(int Index, NamedExpr Use)> usable,
        IEnumerable<string> serviceExpressions
    )
    {
        if (usable.Count == 0)
        {
            return;
        }

        var named = new HashSet<string>(StringComparer.Ordinal);
        var expanded = new HashSet<string>(StringComparer.Ordinal);
        foreach (var o in _objects.Values)
        {
            var parameters = new HashSet<string>(o.Parameters, StringComparer.Ordinal);
            foreach (var (_, expression) in TemplateExpressions(o))
            {
                CollectUses(expression, parameters, named, expanded);
            }
        }

        foreach (var text in serviceExpressions)
        {
            if (TypeExpressions.TryParse(text, out _) is { } expression)
            {
                CollectUses(expression, NoParameters, named, expanded);
            }
        }

        var reached = usable.ToDictionary(
            u => u.Index,
            u =>
            {
                var set = new HashSet<string>(StringComparer.Ordinal);
                CollectUses(u.Use, NoParameters, set, new HashSet<string>(StringComparer.Ordinal));
                return set;
            }
        );
        foreach (var (index, use) in usable)
        {
            var path = "/closedUses/" + Ordinal(index);
            if (named.Contains(use.Text))
            {
                _findings.Add(
                    new Finding(
                        "redundant-closed-use",
                        path,
                        $"'{use.Text}' is named by a member, a parent, a parameter, a request or a response, or reached by closing a template one of them names: closedUses lists only the closed uses nothing else names (OT-CAT-004)"
                    )
                );
                continue;
            }

            var other = usable.FirstOrDefault(o =>
                o.Index != index
                && reached[o.Index].Contains(use.Text)
                && (o.Index < index || !reached[index].Contains(o.Use.Text))
            );
            if (other.Use is not null)
            {
                _findings.Add(
                    new Finding(
                        "redundant-closed-use",
                        path,
                        $"'{use.Text}' is named or reached by the entry '{uses[other.Index]}': closedUses lists only the closed uses nothing else names (OT-CAT-004)"
                    )
                );
            }
        }
    }

    private bool IsTemplate(string name, int arity) =>
        _objects.TryGetValue(name, out var obj)
        && !_unionBases.Contains(name)
        && obj.Parameters.Count == arity
        && arity > 0;

    /// <summary>
    /// Adds the closed uses of <paramref name="expression"/> to <paramref name="reached"/> (every closed generic in it that
    /// mentions none of <paramref name="parameters"/>), and those that closing each of them leads to. A use whose closure
    /// the finite-value pass refuses, or an expression of more than <see cref="MAX_NODES"/> parts, is not closed again.
    /// </summary>
    private void CollectUses(
        TypeExpr expression,
        IReadOnlySet<string> parameters,
        HashSet<string> reached,
        HashSet<string> expanded
    )
    {
        foreach (
            var use in NamedUses(expression)
                .Where(n =>
                    n.Args.Count > 0 && IsTemplate(n.Name, n.Args.Count) && !Mentions(n, parameters)
                )
        )
        {
            reached.Add(use.Text);
            if (expanded.Add(use.Text))
            {
                Expand(use, reached, expanded);
            }
        }
    }

    private void Expand(NamedExpr use, HashSet<string> reached, HashSet<string> expanded)
    {
        if (
            _nonRegular.Contains(use.Name)
            || _closureRefused.Contains(use.Name)
            || Size(use) > MAX_NODES
        )
        {
            return;
        }

        if (++_reachWork > _maxWork)
        {
            if (!_reachReported)
            {
                _reachReported = true;
                _findings.Add(
                    new Finding(
                        "generic-instantiation-limit",
                        "/closedUses",
                        $"the check of closedUses has closed {_maxWork.ToString(CultureInfo.InvariantCulture)} closed uses in this catalog and stops: the closures are too many to check (OT-CAT-022)"
                    )
                );
            }

            return;
        }

        var template = _objects[use.Name];
        var bindings = BindingsOf(template, use);
        foreach (var (_, expression) in TemplateExpressions(template))
        {
            CollectUses(Substitute(expression, bindings), NoParameters, reached, expanded);
        }
    }

    private static bool Mentions(TypeExpr expression, IReadOnlySet<string> parameters) =>
        expression is NamedExpr { Args.Count: 0 } named && parameters.Contains(named.Name)
        || Children(expression).Any(c => Mentions(c, parameters));

    /// <summary>
    /// True when the expression names a template with arguments, or is a fault that <see cref="CheckExpression"/> has already
    /// reported: an undeclared name, or a template named without its arguments.
    /// </summary>
    private bool IsUseOrReported(TypeExpr expression) =>
        expression switch
        {
            NamedExpr { Args.Count: > 0 } => true,
            NamedExpr named when !_declared.Contains(named.Name) => true,
            NamedExpr named => _objects.TryGetValue(named.Name, out var obj)
                && !_unionBases.Contains(named.Name)
                && obj.Parameters.Count > 0,
            _ => false,
        };

    private static string Ordinal(int index) => index.ToString(CultureInfo.InvariantCulture);

    private void Declare()
    {
        var firstPath = new Dictionary<string, string>(StringComparer.Ordinal);
        var folded = new Dictionary<string, string>(StringComparer.Ordinal);
        void Add(string name, int index)
        {
            var path = "/types/" + Ordinal(index);
            if (!firstPath.TryAdd(name, path))
            {
                _findings.Add(
                    new Finding(
                        "duplicate-type-name",
                        path + "/name",
                        $"the type name '{name}' is already declared at {firstPath[name]}"
                    )
                );
                return;
            }

            if (!folded.TryAdd(name.ToLowerInvariant(), name))
            {
                _findings.Add(
                    new Finding(
                        "name-case-collision",
                        path + "/name",
                        $"the type name '{name}' differs from '{folded[name.ToLowerInvariant()]}' only in case: both would be one file or one identifier in generated code (OT-CAT-010)"
                    )
                );
            }

            if (DartBuiltInTypeNames.Contains(name))
            {
                _findings.Add(
                    new Finding(
                        "reserved-word",
                        path + "/name",
                        $"'{name}' is a built-in identifier of Dart and cannot be declared as a type (OT-CAT-093)"
                    )
                );
            }

            if (CoreTypeNames.Contains(name))
            {
                _findings.Add(
                    new Finding(
                        "reserved-type-name",
                        path + "/name",
                        $"'{name}' shadows a core type of C# or Dart in generated code (OT-CAT-091)"
                    )
                );
            }

            _declared.Add(name);
        }

        foreach (var o in _model.Objects)
        {
            Add(o.Name, o.Index);
            _objects.TryAdd(o.Name, o);
        }

        foreach (var e in _model.Enums)
        {
            Add(e.Name, e.Index);
            _enums.TryAdd(e.Name, e);
        }

        foreach (var u in _model.Unions)
        {
            Add(u.Name, u.Index);
            if (_unions.TryAdd(u.Name, u) && _objects.TryAdd(u.Name, UnionBase(u)))
            {
                _unionBases.Add(u.Name);
            }
        }
    }

    /// <summary>A union is the abstract base of its cases (OT-CAT-040): its own members are the first level of every case.</summary>
    private static ObjectDecl UnionBase(UnionDecl u) =>
        new(u.Index, u.Name, null, [], true, u.Members);

    /// <summary>
    /// The arguments of a use bound to the parameters of its template. A parameter name that is repeated is
    /// reported by the duplicate-parameter rule; the first binding of a name is the one used here.
    /// </summary>
    private static Dictionary<string, TypeExpr> BindingsOf(ObjectDecl template, NamedExpr use)
    {
        var bindings = new Dictionary<string, TypeExpr>(StringComparer.Ordinal);
        foreach (var (name, argument) in template.Parameters.Zip(use.Args))
        {
            bindings.TryAdd(name, argument);
        }

        return bindings;
    }

    private void CheckRegularGenerics()
    {
        // a name that is declared twice is reported by the duplicate-name rule; the first declaration is the template here
        var templates = _model
            .Objects.Where(o => o.Parameters.Count > 0)
            .DistinctBy(o => o.Name, StringComparer.Ordinal)
            .ToDictionary(o => o.Name, StringComparer.Ordinal);
        var uses = templates.Values.ToDictionary(
            t => t.Name,
            t =>
                TemplateExpressions(t)
                    .SelectMany(e =>
                        NamedUses(e.Expression)
                            .Where(u => templates.ContainsKey(u.Name) && u.Args.Count > 0)
                            .Select(u => (e.Path, Use: u))
                    )
                    .ToList(),
            StringComparer.Ordinal
        );
        bool Reaches(string from, string to)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var stack = new Stack<string>([from]);
            while (stack.Count > 0)
            {
                var current = stack.Pop();
                if (current == to)
                {
                    return true;
                }

                if (seen.Add(current))
                {
                    foreach (var next in uses[current].Select(u => u.Use.Name))
                    {
                        stack.Push(next);
                    }
                }
            }

            return false;
        }

        foreach (var template in templates.Values)
        {
            foreach (var (path, use) in uses[template.Name])
            {
                var own = string.Join(",", template.Parameters);
                if (
                    Reaches(use.Name, template.Name)
                    && string.Join(",", use.Args.Select(a => a.Text)) != own
                )
                {
                    _nonRegular.Add(template.Name);
                    _findings.Add(
                        new Finding(
                            "non-regular-generic",
                            $"/types/{Ordinal(template.Index)}{path}",
                            $"'{template.Name}' names '{use.Text}' on a path back to itself with arguments other than its own parameters <{own}>: closing it would never end (OT-CAT-022)"
                        )
                    );
                }
            }
        }
    }

    /// <summary>The parsed member types and parent of an object with their JSON paths relative to the entry.</summary>
    private static IEnumerable<(string Path, TypeExpr Expression)> TemplateExpressions(ObjectDecl o)
    {
        foreach (var m in o.Members)
        {
            if (TypeExpressions.TryParse(m.Type, out _) is { } expression)
            {
                yield return ($"/members/{Ordinal(m.Index)}/type", expression);
            }
        }

        if (o.Parent is not null && TypeExpressions.TryParse(o.Parent, out _) is { } parent)
        {
            yield return ("/parent", parent);
        }
    }

    private void Resolve(
        TypeExpr expression,
        string path,
        IReadOnlySet<string> parameters,
        bool allowAbstract,
        bool insideNullable = false
    )
    {
        switch (expression)
        {
            case ListExpr list:
                Resolve(list.Item, path, parameters, allowAbstract: false);
                break;
            case MapExpr map:
                Resolve(map.Value, path, parameters, allowAbstract: false);
                break;
            case NullableExpr nullable:
                CheckNullable(nullable, path, parameters, insideNullable);
                Resolve(
                    nullable.Inner,
                    path,
                    parameters,
                    allowAbstract: false,
                    insideNullable: true
                );
                break;
            case NamedExpr named:
                ResolveNamed(named, path, parameters, allowAbstract);
                break;
            default:
                break;
        }
    }

    private void CheckNullable(
        NullableExpr nullable,
        string path,
        IReadOnlySet<string> parameters,
        bool insideNullable
    )
    {
        if (nullable.Inner is NamedExpr { Args.Count: 0 } bare && parameters.Contains(bare.Name))
        {
            _findings.Add(
                new Finding(
                    "nullable-type-parameter",
                    path,
                    $"'{nullable.Text}' makes a type parameter nullable: in C# `T?` on an unconstrained type parameter is not a Nullable<T> and cannot hold null for a value type, so the argument itself must say it is nullable (OT-CAT-055)"
                )
            );
        }

        if (nullable.Inner is NullableExpr)
        {
            // a chain of nullables is one fault at its site, reported at the outermost level, not once per level
            if (!insideNullable)
            {
                _findings.Add(
                    new Finding(
                        "nested-nullable",
                        path,
                        $"'{nullable.Text}' nests nullable: a nullable of a nullable does not exist (OT-WIRE-550)"
                    )
                );
            }
        }
        else if (nullable.Inner is KindExpr { Kind: "json" })
        {
            _findings.Add(
                new Finding(
                    "redundant-nullable",
                    path,
                    $"'{nullable.Text}': a json slot holds null itself, so nullable<json> is a second form"
                )
            );
        }
    }

    private void ResolveNamed(
        NamedExpr named,
        string path,
        IReadOnlySet<string> parameters,
        bool allowAbstract
    )
    {
        foreach (var argument in named.Args)
        {
            if (IsCollection(argument))
            {
                _findings.Add(
                    new Finding(
                        "generic-argument-is-collection",
                        path,
                        $"'{argument.Text}' is a collection and cannot be an argument of '{named.Name}': a generated DTO owns and freezes its collections, which it cannot do for a member typed by a type parameter; wrap the collection in an object type (OT-CAT-054)"
                    )
                );
            }

            Resolve(argument, path, parameters, allowAbstract: false);
        }

        if (parameters.Contains(named.Name))
        {
            if (named.Args.Count > 0)
            {
                _findings.Add(
                    new Finding(
                        "arity-mismatch",
                        path,
                        $"the type parameter '{named.Name}' takes no type argument"
                    )
                );
            }

            return;
        }

        if (_objects.TryGetValue(named.Name, out var obj) && !_unionBases.Contains(named.Name))
        {
            if (obj.Parameters.Count != named.Args.Count)
            {
                _findings.Add(
                    new Finding(
                        "arity-mismatch",
                        path,
                        $"'{obj.Name}' takes {obj.Parameters.Count} type argument(s), '{named.Text}' gives {named.Args.Count}"
                    )
                );
                return;
            }

            if (obj.Abstract && !allowAbstract)
            {
                _findings.Add(
                    new Finding(
                        "abstract-type-used",
                        path,
                        $"'{obj.Name}' is abstract and may only be named as a parent"
                    )
                );
            }

            if (obj.Parameters.Count > 0)
            {
                CheckClosure(obj, named, path, new HashSet<string>(StringComparer.Ordinal));
            }

            return;
        }

        if (_enums.ContainsKey(named.Name) || _unions.ContainsKey(named.Name))
        {
            if (named.Args.Count > 0)
            {
                _findings.Add(
                    new Finding(
                        "arity-mismatch",
                        path,
                        $"'{named.Name}' takes no type argument, '{named.Text}' gives {named.Args.Count}"
                    )
                );
            }

            return;
        }

        _findings.Add(
            new Finding(
                "unknown-type",
                path,
                $"'{named.Name}' is not a kind, a declared type or a type parameter here"
            )
        );
    }

    /// <summary>Substitutes the arguments of a closed generic into its member types and parent and checks them.</summary>
    private void CheckClosure(
        ObjectDecl template,
        NamedExpr use,
        string path,
        HashSet<string> visited
    )
    {
        if (_nonRegular.Contains(template.Name) || !visited.Add(use.Text))
        {
            return;
        }

        if (visited.Count > MAX_INSTANTIATIONS || Size(use) > MAX_NODES)
        {
            _closureRefused.Add(template.Name);
            if (!_limitReported)
            {
                _limitReported = true;
                _findings.Add(
                    new Finding(
                        "generic-instantiation-limit",
                        path,
                        $"closing '{template.Name}' leads to more than {MAX_INSTANTIATIONS} closed types or an expression of more than {MAX_NODES} parts: the check stops here (OT-CAT-022)"
                    )
                );
            }

            return;
        }

        var bindings = BindingsOf(template, use);
        var texts = template.Members.Select(m => (m.Name, m.Type)).ToList();
        if (template.Parent is not null)
        {
            texts.Add(("parent", template.Parent));
        }

        foreach (var (name, text) in texts)
        {
            var expression = TypeExpressions.TryParse(text, out _);
            if (expression is null)
            {
                continue;
            }

            var closed = Substitute(expression, bindings);
            if (
                TypeExpressions.Depth(closed) is var depth
                && depth > MAX_NESTING
                && TypeExpressions.Depth(expression) <= MAX_NESTING
                && TypeExpressions.Depth(use) <= MAX_NESTING
            )
            {
                _findings.Add(
                    new Finding(
                        "type-nesting-too-deep",
                        path,
                        $"closing '{use.Text}' makes '{template.Name}.{name}' nest {depth.ToString(CultureInfo.InvariantCulture)} levels and the most is {MAX_NESTING.ToString(CultureInfo.InvariantCulture)} (OT-CAT-053)"
                    )
                );
            }

            foreach (var inner in NamedUses(closed).Where(n => n.Args.Count > 0))
            {
                if (
                    _objects.TryGetValue(inner.Name, out var innerTemplate)
                    && innerTemplate.Parameters.Count == inner.Args.Count
                )
                {
                    CheckClosure(innerTemplate, inner, path, visited);
                }
            }
        }
    }

    /// <summary>A list, a map or <c>bytes</c>, or a nullable of one (OT-CAT-054).</summary>
    private static bool IsCollection(TypeExpr expression) =>
        expression switch
        {
            ListExpr or MapExpr or KindExpr { Kind: "bytes" } => true,
            NullableExpr nullable => IsCollection(nullable.Inner),
            _ => false,
        };

    private static int Size(TypeExpr expression) => 1 + Children(expression).Sum(Size);

    private static IEnumerable<TypeExpr> Children(TypeExpr expression) =>
        expression switch
        {
            ListExpr list => [list.Item],
            MapExpr map => [map.Value],
            NullableExpr nullable => [nullable.Inner],
            NamedExpr named => named.Args,
            _ => [],
        };

    private static IEnumerable<NamedExpr> NamedUses(TypeExpr expression)
    {
        if (expression is NamedExpr named)
        {
            yield return named;
        }

        foreach (var child in Children(expression))
        {
            foreach (var use in NamedUses(child))
            {
                yield return use;
            }
        }
    }

    private static TypeExpr Substitute(
        TypeExpr expression,
        Dictionary<string, TypeExpr> bindings
    ) =>
        expression switch
        {
            NamedExpr { Args.Count: 0 } named
                when bindings.TryGetValue(named.Name, out var bound) => bound,
            NamedExpr named => named with
            {
                Args = [.. named.Args.Select(a => Substitute(a, bindings))],
            },
            ListExpr list => list with { Item = Substitute(list.Item, bindings) },
            MapExpr map => map with { Value = Substitute(map.Value, bindings) },
            NullableExpr nullable => nullable with { Inner = Substitute(nullable.Inner, bindings) },
            _ => expression,
        };

    private void CheckObject(ObjectDecl o)
    {
        var path = "/types/" + Ordinal(o.Index);
        var parameters = new HashSet<string>(o.Parameters, StringComparer.Ordinal);
        foreach (var parameter in o.Parameters.Where(_declared.Contains))
        {
            _findings.Add(
                new Finding(
                    "parameter-shadows-type",
                    path + "/parameters",
                    $"the type parameter '{parameter}' has the name of a declared type"
                )
            );
        }

        for (var k = 0; k < o.Parameters.Count; k++)
        {
            if (
                CoreTypeNames.Contains(o.Parameters[k])
                || DartBuiltInTypeNames.Contains(o.Parameters[k])
            )
            {
                _findings.Add(
                    new Finding(
                        "reserved-type-parameter-name",
                        $"{path}/parameters/{Ordinal(k)}",
                        $"the type parameter '{o.Parameters[k]}' has the name of a type that generated code uses unqualified, so inside the generic it would stand for the parameter and not for that type (OT-CAT-094)"
                    )
                );
            }
        }

        foreach (var m in o.Members)
        {
            CheckExpression(m.Type, $"{path}/members/{Ordinal(m.Index)}/type", parameters);
        }

        if (o.Parent is not null)
        {
            CheckParent(o, path + "/parent", parameters);
        }

        CheckOwnMembers(o, path);
        var chain = Chain(o);
        if (chain is null)
        {
            _findings.Add(
                new Finding(
                    "parent-cycle",
                    path + "/parent",
                    $"the parent chain of '{o.Name}' loops: {string.Join(" > ", WalkNames(o))}"
                )
            );
            return;
        }

        CheckChain(o, chain, path);
        if (!o.Abstract)
        {
            foreach (var level in chain.Where(l => l != o && _unionBases.Contains(l.Name)))
            {
                if (_unions[level.Name].Cases.All(c => c.Type != o.Name))
                {
                    _findings.Add(
                        new Finding(
                            "union-subtype-not-case",
                            path + "/parent",
                            $"'{o.Name}' derives from the union '{level.Name}' and is not one of its cases: a slot of the union that holds it has no tag to write (OT-CAT-040)"
                        )
                    );
                }
            }
        }
    }

    private void CheckParent(ObjectDecl o, string path, HashSet<string> parameters)
    {
        var parent = CheckExpression(o.Parent!, path, parameters, allowAbstract: true);
        switch (parent)
        {
            case null:
                return;
            case NamedExpr named when _objects.TryGetValue(named.Name, out var baseType):
                if (!baseType.Abstract)
                {
                    _findings.Add(
                        new Finding(
                            "parent-not-abstract",
                            path,
                            $"'{baseType.Name}' is named as the parent of '{o.Name}' and is not abstract: a slot of the base type would drop the members of the subtype (OT-CAT-021)"
                        )
                    );
                }

                return;
            case NamedExpr named
                when !_declared.Contains(named.Name) && !parameters.Contains(named.Name):
                // an undeclared name: CheckExpression has reported it as unknown-type
                return;
            default:
                _findings.Add(
                    new Finding(
                        "parent-not-object",
                        path,
                        $"'{parent.Text}' does not name an object type"
                    )
                );
                return;
        }
    }

    /// <summary>The names of the chain from a type upward, stopping when a name repeats.</summary>
    private List<string> WalkNames(ObjectDecl o)
    {
        var names = new List<string>();
        for (var current = o; current is not null; current = ParentOf(current))
        {
            names.Add(current.Name);
            if (names.Count(n => n == current.Name) > 1)
            {
                break;
            }
        }

        return names;
    }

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

    /// <summary>The chain from the root down to <paramref name="o"/>, or null when it has a cycle.</summary>
    private List<ObjectDecl>? Chain(ObjectDecl o)
    {
        var chain = new List<ObjectDecl>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var current = o; current is not null; current = ParentOf(current))
        {
            if (!seen.Add(current.Name))
            {
                return null;
            }

            chain.Insert(0, current);
        }

        return chain;
    }

    private void CheckOwnMembers(ObjectDecl o, string path)
    {
        var names = new Dictionary<string, int>(StringComparer.Ordinal);
        var orders = new Dictionary<BigInteger, string>();
        foreach (var m in o.Members)
        {
            var memberPath = $"{path}/members/{Ordinal(m.Index)}";
            if (!names.TryAdd(m.Name, m.Index))
            {
                _findings.Add(
                    new Finding(
                        "duplicate-member-name",
                        memberPath + "/name",
                        $"'{o.Name}' declares the wire name '{m.Name}' twice"
                    )
                );
            }

            if (DartReservedWords.Contains(m.Name))
            {
                _findings.Add(
                    new Finding(
                        "reserved-word",
                        memberPath + "/name",
                        $"'{o.Name}.{m.Name}' is a reserved word of Dart, which has no escape (C# writes @{m.Name}) (OT-CAT-093)"
                    )
                );
            }
            else if (DartCoreTypeIdentifiers.Contains(m.Name))
            {
                _findings.Add(
                    new Finding(
                        "reserved-word",
                        memberPath + "/name",
                        $"'{o.Name}.{m.Name}' has the name of a core type of Dart, which a field of that name hides inside its class: final {m.Name} {m.Name}; does not compile, and Dart has no escape (OT-CAT-093)"
                    )
                );
            }
            else if (o.Parameters.Any(p => char.ToLowerInvariant(p[0]) + p[1..] == m.Name))
            {
                _findings.Add(
                    new Finding(
                        "member-named-as-type-parameter",
                        memberPath + "/name",
                        $"'{o.Name}.{m.Name}' has the name of a type parameter of '{o.Name}' in another first-letter case: a C# member cannot (CS0102) (OT-CAT-092)"
                    )
                );
            }
            else if (ReservedMemberNames.Contains(m.Name))
            {
                _findings.Add(
                    new Finding(
                        "reserved-member-name",
                        memberPath + "/name",
                        $"'{o.Name}.{m.Name}' is a member that C# or Dart defines on every object: a generated member of that name would not compile (OT-CAT-092)"
                    )
                );
            }
            else if (m.Name == char.ToLowerInvariant(o.Name[0]) + o.Name[1..])
            {
                _findings.Add(
                    new Finding(
                        "member-named-as-its-type",
                        memberPath + "/name",
                        $"'{o.Name}.{m.Name}' has the name of its enclosing type in another first-letter case: a C# member cannot (CS0542) (OT-CAT-092)"
                    )
                );
            }

            if (m.Order is { } order && !orders.TryAdd(order, m.Name))
            {
                _findings.Add(
                    new Finding(
                        "duplicate-order",
                        memberPath + "/order",
                        $"'{o.Name}.{m.Name}' has the order {order} of '{orders[order]}' in one level (OT-WIRE-523)"
                    )
                );
            }
        }
    }

    private void CheckChain(ObjectDecl o, List<ObjectDecl> chain, string path)
    {
        var inherited = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var level in chain.Take(chain.Count - 1))
        {
            foreach (var m in level.Members)
            {
                inherited.TryAdd(m.Name, level.Name);
            }
        }

        var hidden = false;
        foreach (var m in o.Members.Where(m => inherited.ContainsKey(m.Name)))
        {
            hidden = true;
            _findings.Add(
                new Finding(
                    "duplicate-member-name",
                    $"{path}/members/{Ordinal(m.Index)}/name",
                    $"'{o.Name}.{m.Name}' hides the member of '{inherited[m.Name]}': a wire name occurs once in a chain (OT-WIRE-523)"
                )
            );
        }

        if (hidden || chain[0].Parent is not null || chain.Any(HasLocalFault))
        {
            // a fault is already reported, or the chain ends at a parent that does not resolve
            return;
        }

        var ranked = MemberOrder.Rank([
            .. chain.Select(level =>
                (IReadOnlyList<(string, BigInteger?)>)
                    [.. level.Members.Select(m => (m.Name, m.Order))]
            ),
        ]);
        var ownLevel = chain.Count - 1;
        foreach (var m in o.Members)
        {
            var rank = ranked.ToList().IndexOf((ownLevel, m.Index));
            if (m.Position != rank)
            {
                _findings.Add(
                    new Finding(
                        "invalid-position",
                        $"{path}/members/{Ordinal(m.Index)}/position",
                        $"'{o.Name}.{m.Name}' has the position {m.Position}, its rank under OT-WIRE-523 is {rank}"
                    )
                );
            }
        }
    }

    private static bool HasLocalFault(ObjectDecl level) =>
        level.Members.GroupBy(m => m.Name, StringComparer.Ordinal).Any(g => g.Count() > 1)
        || level
            .Members.Where(m => m.Order is not null)
            .GroupBy(m => m.Order)
            .Any(g => g.Count() > 1);

    private void CheckEnum(EnumDecl e)
    {
        var path = "/types/" + Ordinal(e.Index);
        var names = new HashSet<string>(StringComparer.Ordinal);
        var folded = new Dictionary<string, string>(StringComparer.Ordinal);
        var values = new Dictionary<BigInteger, string>();
        var (min, max) = Ranges[e.Underlying];
        foreach (var m in e.Members)
        {
            var memberPath = $"{path}/members/{Ordinal(m.Index)}";
            if (!names.Add(m.Name))
            {
                _findings.Add(
                    new Finding(
                        "duplicate-enum-name",
                        memberPath + "/name",
                        $"'{e.Name}' declares the member '{m.Name}' twice"
                    )
                );
            }
            else if (DartReservedWords.Contains(char.ToLowerInvariant(m.Name[0]) + m.Name[1..]))
            {
                _findings.Add(
                    new Finding(
                        "reserved-word",
                        memberPath + "/name",
                        $"'{e.Name}.{m.Name}' is, with its first letter lowered, a reserved word of Dart (OT-CAT-093)"
                    )
                );
            }
            else if (
                DartCoreTypeIdentifiers.Contains(char.ToLowerInvariant(m.Name[0]) + m.Name[1..])
            )
            {
                _findings.Add(
                    new Finding(
                        "reserved-word",
                        memberPath + "/name",
                        $"'{e.Name}.{m.Name}' is, with its first letter lowered, the name of a core type of Dart, which a constant of that name hides inside the enum (OT-CAT-093)"
                    )
                );
            }
            else if (
                ReservedEnumMemberNames.Contains(char.ToLowerInvariant(m.Name[0]) + m.Name[1..])
            )
            {
                _findings.Add(
                    new Finding(
                        "reserved-member-name",
                        memberPath + "/name",
                        $"'{e.Name}.{m.Name}' is a member that a Dart enum defines itself (values, index, name, hashCode, toString, runtimeType, noSuchMethod) (OT-CAT-092)"
                    )
                );
            }
            else if (!folded.TryAdd(m.Name.ToLowerInvariant(), m.Name))
            {
                _findings.Add(
                    new Finding(
                        "name-case-collision",
                        memberPath + "/name",
                        $"'{e.Name}.{m.Name}' differs from '{folded[m.Name.ToLowerInvariant()]}' only in case: both would be one identifier in generated code (OT-CAT-010)"
                    )
                );
            }

            if (!values.TryAdd(m.Value, m.Name))
            {
                _findings.Add(
                    new Finding(
                        "duplicate-enum-value",
                        memberPath + "/value",
                        $"'{e.Name}.{m.Name}' has the value {m.Value} of '{values[m.Value]}'"
                    )
                );
            }

            if (m.Value < min || m.Value > max)
            {
                _findings.Add(
                    new Finding(
                        "enum-value-range",
                        memberPath + "/value",
                        $"'{e.Name}.{m.Name}' = {m.Value} is outside the range of {e.Underlying} ({min} to {max})"
                    )
                );
            }
            else if (e.Flags && m.Value < 0)
            {
                _findings.Add(
                    new Finding(
                        "flags-negative-value",
                        memberPath + "/value",
                        $"'{e.Name}.{m.Name}' = {m.Value} is negative: a flags value is a set of bits"
                    )
                );
            }
        }
    }

    private void CheckUnion(UnionDecl u)
    {
        var path = "/types/" + Ordinal(u.Index);
        if (_unionBases.Contains(u.Name) && _objects[u.Name].Index == u.Index)
        {
            CheckObject(_objects[u.Name]);
        }

        var ids = new HashSet<string>(StringComparer.Ordinal);
        var caseTypes = new Dictionary<string, string>(StringComparer.Ordinal);
        var duplicated = false;
        foreach (var c in u.Cases)
        {
            var casePath = $"{path}/cases/{Ordinal(c.Index)}";
            if (!ids.Add(c.Id))
            {
                duplicated = true;
                _findings.Add(
                    new Finding(
                        "duplicate-case-id",
                        casePath + "/id",
                        $"'{u.Name}' declares the case id '{c.Id}' twice"
                    )
                );
            }

            if (_caseOwner.TryGetValue(c.Type, out var owner) && owner != u.Name)
            {
                _findings.Add(
                    new Finding(
                        "case-of-two-unions",
                        casePath + "/type",
                        $"'{c.Type}' is a case of '{owner}' and of '{u.Name}': a type has one parent, so it derives from one union only (OT-CAT-040)"
                    )
                );
            }
            else
            {
                _caseOwner[c.Type] = u.Name;
            }

            if (!caseTypes.TryAdd(c.Type, c.Id))
            {
                _findings.Add(
                    new Finding(
                        "duplicate-case-type",
                        casePath + "/type",
                        $"'{u.Name}' has the case type '{c.Type}' for '{c.Id}' and '{caseTypes[c.Type]}'"
                    )
                );
            }

            if (c.Id != char.ToLowerInvariant(c.Type[0]) + c.Type[1..])
            {
                _findings.Add(
                    new Finding(
                        "case-id-not-type-name",
                        casePath + "/id",
                        $"the case id '{c.Id}' of '{u.Name}' is not its case type '{c.Type}' with the first letter lowered: a C# generator derives the id from the type (OT-CAT-040)"
                    )
                );
            }

            CheckCaseType(u, c, casePath + "/type");
        }

        if (duplicated)
        {
            return;
        }

        var byRank = u
            .Cases.Select(c => c.Id)
            .OrderBy(id => id, Comparer<string>.Create(MemberOrder.CompareBytes))
            .ToList();
        foreach (var c in u.Cases.Where(c => c.Tag != byRank.IndexOf(c.Id)))
        {
            _findings.Add(
                new Finding(
                    "union-tag",
                    $"{path}/cases/{Ordinal(c.Index)}/tag",
                    $"'{u.Name}.{c.Id}' has the tag {c.Tag}, the rank of its id by UTF-8 bytes is {byRank.IndexOf(c.Id)} (OT-WIRE-530)"
                )
            );
        }

        if (u.Cases.Zip(u.Cases.Skip(1)).Any(p => p.First.Tag > p.Second.Tag))
        {
            _findings.Add(
                new Finding(
                    "case-order",
                    path + "/cases",
                    $"the cases of '{u.Name}' are not listed ascending by tag"
                )
            );
        }
    }

    private void CheckCaseType(UnionDecl u, CaseDecl c, string path)
    {
        if (_objects.TryGetValue(c.Type, out var obj) && !_unionBases.Contains(c.Type))
        {
            if (obj.Abstract || obj.Parameters.Count > 0)
            {
                _findings.Add(
                    new Finding(
                        "case-not-object",
                        path,
                        $"the case type '{c.Type}' of '{u.Name}.{c.Id}' must be a concrete, non-generic object type"
                    )
                );
            }
            else if (Chain(obj) is { } chain && chain.All(l => l.Name != u.Name))
            {
                _findings.Add(
                    new Finding(
                        "union-case-not-derived",
                        path,
                        $"the case type '{c.Type}' of '{u.Name}.{c.Id}' must have the union '{u.Name}' in its parent chain: a union is the abstract base of its cases (OT-CAT-040)"
                    )
                );
            }
        }
        else if (_enums.ContainsKey(c.Type) || _unions.ContainsKey(c.Type))
        {
            _findings.Add(
                new Finding(
                    "case-not-object",
                    path,
                    $"the case type '{c.Type}' of '{u.Name}.{c.Id}' is not an object type"
                )
            );
        }
        else
        {
            _findings.Add(
                new Finding(
                    "unknown-type",
                    path,
                    $"the case type '{c.Type}' of '{u.Name}.{c.Id}' is not declared"
                )
            );
        }
    }

    /// <summary>
    /// OT-CAT-023: every type needs a finite value. A node is a declared type or one closed use of a template;
    /// it has a value when everything its required members name has one. A list, a map and a nullable slot can
    /// be empty and need nothing; a union needs one case. The pass has no global cap: the closed uses it visits
    /// are bounded by the regularity rule, and an expression of more than <see cref="MAX_NODES"/> parts is
    /// refused where the pass stops (<c>generic-instantiation-limit</c>), never taken for inhabited.
    /// </summary>
    private void CheckFiniteValues()
    {
        var nodes = new Dictionary<string, (List<string> Needs, bool AnyOf)>(
            StringComparer.Ordinal
        );
        var queue = new Queue<(NamedExpr Use, string Path)>();
        foreach (var o in _model.Objects.Where(o => _objects[o.Name] == o))
        {
            queue.Enqueue(
                (
                    new NamedExpr(
                        o.Name,
                        [.. o.Parameters.Select(p => (TypeExpr)new NamedExpr(p, []))]
                    ),
                    "/types/" + Ordinal(o.Index)
                )
            );
        }

        foreach (var u in _unions.Values)
        {
            queue.Enqueue((new NamedExpr(u.Name, []), "/types/" + Ordinal(u.Index)));
        }

        var stopped = new HashSet<string>(StringComparer.Ordinal);
        while (queue.Count > 0)
        {
            var (use, path) = queue.Dequeue();
            if (nodes.ContainsKey(use.Text))
            {
                continue;
            }

            if (WorkUnits >= _maxWork)
            {
                if (!_workReported)
                {
                    _workReported = true;
                    _findings.Add(
                        new Finding(
                            "generic-instantiation-limit",
                            path,
                            $"the finite-value check has visited {_maxWork} closed uses in this catalog and stops at '{use.Name}': the closures are too many to check (OT-CAT-022)"
                        )
                    );
                }

                break;
            }

            WorkUnits++;
            if (
                Size(use) > MAX_NODES
                || _nonRegular.Contains(use.Name)
                || _closureRefused.Contains(use.Name)
            )
            {
                nodes[use.Text] = ([], false);
                if (Size(use) > MAX_NODES && stopped.Add(path))
                {
                    _findings.Add(
                        new Finding(
                            "generic-instantiation-limit",
                            path,
                            $"the finite-value check stops at '{use.Name}': a closed use of more than {MAX_NODES} parts (OT-CAT-022)"
                        )
                    );
                }

                continue;
            }

            var isBase = use.Name.StartsWith('@');
            var typeName = isBase ? use.Name[1..] : use.Name;
            if (!isBase && _unions.TryGetValue(use.Name, out var union))
            {
                var cases = union.Cases.Select(c => new NamedExpr(c.Type, [])).ToList();
                nodes[use.Text] = ([.. cases.Select(c => c.Text)], true);
                cases.ForEach(c => queue.Enqueue((c, path)));
                continue;
            }

            if (!_objects.TryGetValue(typeName, out var obj) || _enums.ContainsKey(typeName))
            {
                nodes[use.Text] = ([], false);
                continue;
            }

            var bindings = BindingsOf(obj, use);
            var needs = new List<NamedExpr>();
            foreach (var (member, expression) in TemplateExpressions(obj))
            {
                if (Substitute(expression, bindings) is not NamedExpr required)
                {
                    continue;
                }

                if (member == "/parent" && _unionBases.Contains(required.Name))
                {
                    needs.Add(new NamedExpr("@" + required.Name, []));
                }
                else if (_declared.Contains(required.Name))
                {
                    needs.Add(required);
                }
            }

            nodes[use.Text] = ([.. needs.Select(n => n.Text)], false);
            needs.ForEach(n => queue.Enqueue((n, path)));
        }

        var inhabited = Inhabited(nodes);
        foreach (var o in _model.Objects.Where(o => _objects[o.Name] == o && Chain(o) is not null))
        {
            var key = new NamedExpr(
                o.Name,
                [.. o.Parameters.Select(p => (TypeExpr)new NamedExpr(p, []))]
            ).Text;
            if (nodes.ContainsKey(key) && !inhabited.Contains(key))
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
                _unions[u.Name] == u && nodes.ContainsKey(u.Name) && !inhabited.Contains(u.Name)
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
