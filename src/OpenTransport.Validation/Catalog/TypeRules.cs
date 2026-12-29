// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;

namespace OpenTransport.Validation;

/// <summary>
/// The rules of spec/catalog.md sections 3 and 4 that a schema cannot express: declared types, type
/// expressions, member order and position, inheritance, enums, unions and finite values.
/// </summary>
internal sealed partial class TypeRules
{
    private static readonly Dictionary<string, (BigInteger Min, BigInteger Max)> Ranges = new(StringComparer.Ordinal)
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
    private readonly Dictionary<string, ObjectDecl> _objects = [with(StringComparer.Ordinal)];
    private readonly Dictionary<string, EnumDecl> _enums = [with(StringComparer.Ordinal)];
    private readonly Dictionary<string, UnionDecl> _unions = [with(StringComparer.Ordinal)];
    private readonly HashSet<string> _declared = [with(StringComparer.Ordinal)];

    /// <summary>The simple names of the declared types, whatever their namespace (OT-CAT-097).</summary>
    private readonly HashSet<string> _simpleNames = [with(StringComparer.Ordinal)];
    private readonly HashSet<string> _unionBases = [with(StringComparer.Ordinal)];
    private readonly HashSet<string> _nonRegular = [with(StringComparer.Ordinal)];
    private readonly Dictionary<string, string> _caseOwner = [with(StringComparer.Ordinal)];
    private readonly HashSet<string> _closureRefused = [with(StringComparer.Ordinal)];
    private bool _limitReported;

    /// <summary>The minor of the format of the catalog; 1 and above escapes Dart identifiers (OT-CAT-098).</summary>
    private readonly int _minor;

    /// <summary>The distinct closed uses of the catalog, each counted once wherever it is written or reached (OT-CAT-022).</summary>
    private readonly HashSet<int> _closedUses = [];

    /// <summary>The id of every type expression by its structure: the key of every table of closed uses (OT-CAT-022).</summary>
    private readonly TypeInterner _interner = new();

    /// <summary>The members of each object parsed once, by the index of the entry.</summary>
    private readonly Dictionary<int, IReadOnlyList<(string Path, string Name, TypeExpr Expression)>> _parsedMembers =
    [];

    /// <summary>The closed members of each closed use, by its id; null once the use is refused.</summary>
    private readonly Dictionary<int, IReadOnlyList<ClosedMember>?> _closedMembers = [];

    /// <summary>The parts of every closed member made so far, all closed uses together (OT-CAT-022).</summary>
    private int _parts;

    /// <summary>True once the catalog has passed the 16,384 closed uses: nothing is closed any more (OT-CAT-022).</summary>
    private bool _countLimitReached;

    /// <summary>The closed uses one closing of a closed use reaches, computed once per closed use.</summary>
    private readonly Dictionary<int, IReadOnlyList<NamedExpr>> _expansions = [];

    /// <summary>The distinct closed uses counted so far.</summary>
    public int ClosedUseCount => _closedUses.Count;

    /// <summary>The most nodes one closed expression may have (OT-CAT-022).</summary>
    internal const int MAX_NODES = 1024;

    /// <summary>The most distinct closed uses a catalog may have, all roots together (OT-CAT-022).</summary>
    public const int MAX_CLOSED_USES = 16384;

    /// <summary>The most parts all the closed members of a catalog may have together (OT-CAT-022).</summary>
    public const int MAX_PARTS = 1_048_576;

    /// <summary>The most levels a type expression may nest: the depth limit of a value, OT-WIRE-600 (OT-CAT-053).</summary>
    public const int MAX_NESTING = 64;

    private static readonly IReadOnlySet<string> NoParameters = new HashSet<string>(StringComparer.Ordinal);

    /// <summary>Names that shadow a core type of C# or Dart in generated code (OT-CAT-091).</summary>
    public static readonly IReadOnlySet<string> CoreTypeNames = new HashSet<string>(StringComparer.Ordinal)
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
    public static readonly IReadOnlySet<string> DartCoreTypeIdentifiers = new HashSet<string>(StringComparer.Ordinal)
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
    public static readonly IReadOnlySet<string> DartReservedWords = new HashSet<string>(StringComparer.Ordinal)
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
    public static readonly IReadOnlySet<string> DartBuiltInTypeNames = new HashSet<string>(StringComparer.Ordinal)
    {
        "Function",
    };

    /// <summary>
    /// The keywords of C# (the language reference, "C# keywords"). A wire name that is one is written with the <c>@</c> prefix
    /// where a generator uses it as an identifier (<c>@class</c>); the contextual keywords need none. Not a refusal: C#
    /// has an escape (OT-CAT-093).
    /// </summary>
    public static readonly IReadOnlySet<string> CSharpKeywords = new HashSet<string>(StringComparer.Ordinal)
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
    public static readonly IReadOnlySet<string> ReservedMemberNames = new HashSet<string>(StringComparer.Ordinal)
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
    public static readonly IReadOnlySet<string> ReservedEnumMemberNames = new HashSet<string>(StringComparer.Ordinal)
    {
        "values",
        "index",
        "name",
        "hashCode",
        "toString",
        "runtimeType",
        "noSuchMethod",
    };

    /// <summary>
    /// The enum and flags constants that take a <c>$</c> and that format 1.0 does not refuse for it: the members of the
    /// wire enum interface of a Dart runtime (OT-CAT-098).
    /// </summary>
    private static readonly HashSet<string> DartWireEnumMemberNames =
    [
        with(StringComparer.Ordinal),
        "wireValue",
        "wireName",
    ];

    /// <summary>
    /// OT-CAT-098: the Dart identifier of a member, an enum or flags constant, an operation or a path parameter: the name
    /// with its first letter lowered, and one <c>$</c> after it when that is in the table of the rule. No catalog name
    /// holds a <c>$</c>, so an escaped identifier never equals the identifier of another name.
    /// </summary>
    public static string DartIdentifier(string name, bool enumConstant)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        var lowered = LowerFirst(name);
        return
            DartReservedWords.Contains(lowered)
            || DartCoreTypeIdentifiers.Contains(lowered)
            || (
                enumConstant && (ReservedEnumMemberNames.Contains(lowered) || DartWireEnumMemberNames.Contains(lowered))
            )
            ? lowered + "$"
            : lowered;
    }

    private static string LowerFirst(string name) => char.ToLowerInvariant(name[0]) + name[1..];

    /// <summary>
    /// Creates the rules over a model; faults are added to <paramref name="findings"/>. <paramref name="minor"/> is the
    /// minor of the format of the catalog, whose rules apply.
    /// </summary>
    public TypeRules(CatalogModel model, List<Finding> findings, int minor = 0)
    {
        _model = model;
        _findings = findings;
        _minor = minor;
    }

    /// <summary>True from format 1.1: a Dart identifier that collides is escaped, not refused (OT-CAT-098).</summary>
    public bool EscapesDartIdentifiers => _minor >= 1;

    /// <summary>The object entry named <paramref name="name"/>, or null.</summary>
    public ObjectDecl? FindObject(string name) => _objects.GetValueOrDefault(name);

    /// <summary>The names of the declared types.</summary>
    public IReadOnlySet<string> DeclaredNames => _declared;

    /// <summary>The case types of the union <paramref name="union"/>; empty when it names no union.</summary>
    private IEnumerable<string> CaseTypes(string union) =>
        _unions.TryGetValue(union, out var u) ? u.Cases.Select(c => c.Type) : [];

    private readonly Dictionary<string, HashSet<string>> _caseTypeSets = [with(StringComparer.Ordinal)];

    /// <summary>The case types of the union <paramref name="union"/> as a set, built once.</summary>
    public HashSet<string> CaseTypesOf(string union)
    {
        if (!_caseTypeSets.TryGetValue(union, out var set))
        {
            _caseTypeSets[union] = set = new HashSet<string>(CaseTypes(union), StringComparer.Ordinal);
        }

        return set;
    }

    /// <summary>True when <paramref name="name"/> names an enum entry.</summary>
    public bool IsEnum(string name) => _enums.ContainsKey(name);

    /// <summary>Runs every type rule.</summary>
    public void Run()
    {
        Declare();
        BuildChains();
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

        if (uses.Zip(uses.Skip(1)).Any(pair => MemberOrder.CompareBytes(pair.First, pair.Second) > 0))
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
    /// refused; of two entries that reach each other, the later one is. The reach of an entry is walked over the
    /// memoised expansions with integer ids and one stamp per entry, so no set of texts is built per entry.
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

        var named = new HashSet<int>();
        var expanded = new HashSet<int>();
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

        var ids = new Dictionary<int, int>();
        var byId = new List<NamedExpr>();
        var edges = new List<int[]?>();
        var stamps = new List<int>();
        int IdOf(NamedExpr use)
        {
            var key = _interner.Id(use);
            if (!ids.TryGetValue(key, out var id))
            {
                id = byId.Count;
                ids[key] = id;
                byId.Add(use);
                edges.Add(null);
                stamps.Add(0);
            }

            return id;
        }

        var entriesOfId = new Dictionary<int, List<int>>();
        for (var k = 0; k < usable.Count; k++)
        {
            var id = IdOf(usable[k].Use);
            if (!entriesOfId.TryGetValue(id, out var list))
            {
                entriesOfId[id] = list = [];
            }

            list.Add(k);
        }

        var reachedEntries = new HashSet<int>[usable.Count];
        for (var k = 0; k < usable.Count; k++)
        {
            var reached = reachedEntries[k] = [];
            var stack = new Stack<int>();
            foreach (var use in DirectUses(usable[k].Use, NoParameters))
            {
                var id = IdOf(use);
                if (stamps[id] != k + 1)
                {
                    stamps[id] = k + 1;
                    stack.Push(id);
                }
            }

            while (stack.Count > 0)
            {
                var id = stack.Pop();
                if (entriesOfId.TryGetValue(id, out var entries))
                {
                    foreach (var entry in entries.Where(e => e != k))
                    {
                        reached.Add(entry);
                    }
                }

                var children = edges[id] ??= [.. Expansions(byId[id]).Select(IdOf)];
                foreach (var child in children)
                {
                    if (stamps[child] != k + 1)
                    {
                        stamps[child] = k + 1;
                        stack.Push(child);
                    }
                }
            }
        }

        for (var k = 0; k < usable.Count; k++)
        {
            var (index, use) = usable[k];
            var path = "/closedUses/" + Ordinal(index);
            if (named.Contains(_interner.Id(use)))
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

            var otherAt = -1;
            for (var j = 0; j < usable.Count && otherAt < 0; j++)
            {
                if (
                    j != k
                    && reachedEntries[j].Contains(k)
                    && (usable[j].Index < index || !reachedEntries[k].Contains(j))
                )
                {
                    otherAt = j;
                }
            }

            if (otherAt >= 0)
            {
                _findings.Add(
                    new Finding(
                        "redundant-closed-use",
                        path,
                        $"'{use.Text}' is named or reached by the entry '{uses[usable[otherAt].Index]}': closedUses lists only the closed uses nothing else names (OT-CAT-004)"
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
    /// What one closing of a use reaches is computed once for the catalog (<see cref="Expansions"/>) and the walk is
    /// explicit, so the cost of many roots is the size of what they reach and a chain of templates uses no stack.
    /// </summary>
    private void CollectUses(
        TypeExpr expression,
        IReadOnlySet<string> parameters,
        HashSet<int> reached,
        HashSet<int> expanded
    )
    {
        var pending = new Stack<NamedExpr>();
        void Visit(NamedExpr use)
        {
            var id = _interner.Id(use);
            reached.Add(id);
            if (expanded.Add(id))
            {
                pending.Push(use);
            }
        }

        foreach (var use in DirectUses(expression, parameters))
        {
            Visit(use);
        }

        while (pending.Count > 0)
        {
            foreach (var use in Expansions(pending.Pop()))
            {
                Visit(use);
            }
        }
    }

    /// <summary>The closed uses of <paramref name="expression"/> that mention none of <paramref name="parameters"/>.</summary>
    private IEnumerable<NamedExpr> DirectUses(TypeExpr expression, IReadOnlySet<string> parameters) =>
        NamedUses(expression)
            .Where(n => n.Args.Count > 0 && IsTemplate(n.Name, n.Args.Count) && !Mentions(n, parameters));

    /// <summary>
    /// The closed uses that closing <paramref name="use"/> once reaches, none for a use that is refused or too large. It is
    /// computed once per closed use of the catalog from <see cref="ClosedMembers"/> and has each reached use once.
    /// </summary>
    private IReadOnlyList<NamedExpr> Expansions(NamedExpr use)
    {
        var useId = _interner.Id(use);
        if (_expansions.TryGetValue(useId, out var known))
        {
            return known;
        }

        List<NamedExpr> reached = [];
        _expansions[useId] = reached;
        if (
            _countLimitReached
            || _nonRegular.Contains(use.Name)
            || _closureRefused.Contains(use.Name)
            || Size(use) > MAX_NODES
        )
        {
            return reached;
        }

        var members = ClosedMembers(_objects[use.Name], use, "/closedUses");
        if (members is null)
        {
            return reached;
        }

        var seen = new HashSet<int>();
        foreach (var member in members)
        {
            foreach (var inner in DirectUses(member.Closed, NoParameters))
            {
                if (seen.Add(_interner.Id(inner)))
                {
                    reached.Add(inner);
                }
            }
        }

        return reached;
    }

    /// <summary>The id of <paramref name="expression"/> by its structure: equal for equal texts (OT-CAT-022).</summary>
    internal int IdOf(TypeExpr expression) => _interner.Id(expression);

    /// <summary>
    /// The closed members of a closed use that the check of OT-CAT-022 made, or null when it refused the use or did not
    /// reach it, which a reader of the catalog takes as a stop of its own walk.
    /// </summary>
    internal IReadOnlyList<ClosedMember>? ClosedMembersOf(NamedExpr use) =>
        _closedMembers.GetValueOrDefault(_interner.Id(use));

    /// <summary>One member (or the parent) of a template, as written and as closed by a use.</summary>
    internal sealed record ClosedMember(string Path, string Name, TypeExpr Expression, TypeExpr Closed);

    /// <summary>
    /// The members and the parent of the template of <paramref name="use"/> with the arguments of the use substituted,
    /// computed once per closed use and charged to the parts budget of the catalog (OT-CAT-022). It is null, with the
    /// one <c>generic-instantiation-limit</c> reported at <paramref name="path"/>, when a closed member would have more
    /// than <see cref="MAX_NODES"/> parts (the size is counted before anything is built) or the budget is spent.
    /// </summary>
    private IReadOnlyList<ClosedMember>? ClosedMembers(ObjectDecl template, NamedExpr use, string path)
    {
        var useId = _interner.Id(use);
        if (_closedMembers.TryGetValue(useId, out var known))
        {
            return known;
        }

        _closedMembers[useId] = null;
        var bindings = BindingsOf(template, use);
        if (bindings.Count == 0)
        {
            // a type that is no template closes to itself: nothing is substituted and nothing is charged
            var own = MembersOf(template)
                .Select(m => new ClosedMember(m.Path, m.Name, m.Expression, m.Expression))
                .ToList();
            _closedMembers[useId] = own;
            return own;
        }

        var sizes = bindings.ToDictionary(b => b.Key, b => Size(b.Value), StringComparer.Ordinal);
        var members = new List<ClosedMember>();
        foreach (var (memberPath, name, expression) in MembersOf(template))
        {
            if (SubstitutedSize(expression, sizes) > MAX_NODES)
            {
                _closureRefused.Add(template.Name);
                ReportLimit(
                    path,
                    $"closing '{template.Name}' leads to an expression of more than {MAX_NODES.ToString(CultureInfo.InvariantCulture)} parts: the check stops here (OT-CAT-022)"
                );
                return null;
            }

            var closed = Substitute(expression, bindings);
            if (template.Parameters.Count > 0)
            {
                _parts += Size(closed);
            }

            if (_parts > MAX_PARTS)
            {
                _countLimitReached = true;
                ReportLimit(
                    path,
                    $"the closed members of the catalog have more than {MAX_PARTS.ToString(CultureInfo.InvariantCulture)} parts in all: the check stops here (OT-CAT-022)"
                );
                return null;
            }

            members.Add(new ClosedMember(memberPath, name, expression, closed));
        }

        _closedMembers[useId] = members;
        return members;
    }

    /// <summary>The members and the parent of an object, parsed once.</summary>
    private IReadOnlyList<(string Path, string Name, TypeExpr Expression)> MembersOf(ObjectDecl o)
    {
        if (_parsedMembers.TryGetValue(o.Index, out var known))
        {
            return known;
        }

        var list = new List<(string, string, TypeExpr)>();
        foreach (var m in o.Members)
        {
            if (TypeExpressions.TryParse(m.Type, out _) is { } expression)
            {
                list.Add(($"/members/{Ordinal(m.Index)}/type", m.Name, expression));
            }
        }

        if (o.Parent is not null && TypeExpressions.TryParse(o.Parent, out _) is { } parent)
        {
            list.Add(("/parent", "parent", parent));
        }

        _parsedMembers[o.Index] = list;
        return list;
    }

    /// <summary>The parsed member types and parent of an object with their JSON paths relative to the entry.</summary>
    private IEnumerable<(string Path, TypeExpr Expression)> TemplateExpressions(ObjectDecl o) =>
        MembersOf(o).Select(m => (m.Path, m.Expression));

    private static bool Mentions(TypeExpr expression, IReadOnlySet<string> parameters)
    {
        var stack = new Stack<TypeExpr>();
        stack.Push(expression);
        while (stack.Count > 0)
        {
            var next = stack.Pop();
            if (next is NamedExpr { Args.Count: 0 } named && parameters.Contains(named.Name))
            {
                return true;
            }

            foreach (var child in Children(next))
            {
                stack.Push(child);
            }
        }

        return false;
    }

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
                        $"the type name '{CatalogSchema.Quoted(name)}' is already declared at {CatalogSchema.Quoted(firstPath[name])}"
                    )
                );
                return;
            }

            // names that differ only in case are one file or one identifier inside one namespace; namespaces that differ
            // only in case are judged by CheckNamespaces
            var simple = QualifiedName.Simple(name);
            var scoped = QualifiedName.Of(QualifiedName.Namespace(name), simple.ToLowerInvariant());
            if (!folded.TryAdd(scoped, name))
            {
                _findings.Add(
                    new Finding(
                        "name-case-collision",
                        path + "/name",
                        $"the type name '{CatalogSchema.Quoted(name)}' differs from '{CatalogSchema.Quoted(folded[scoped])}' only in case: both would be one file or one identifier in generated code (OT-CAT-010)"
                    )
                );
            }

            if (DartBuiltInTypeNames.Contains(simple))
            {
                _findings.Add(
                    new Finding(
                        "reserved-word",
                        path + "/name",
                        $"'{CatalogSchema.Quoted(name)}' is a built-in identifier of Dart and cannot be declared as a type (OT-CAT-093)"
                    )
                );
            }

            if (CoreTypeNames.Contains(simple))
            {
                _findings.Add(
                    new Finding(
                        "reserved-type-name",
                        path + "/name",
                        $"'{CatalogSchema.Quoted(name)}' shadows a core type of C# or Dart in generated code (OT-CAT-091)"
                    )
                );
            }

            _declared.Add(name);
            _simpleNames.Add(simple);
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

        CheckNamespaces();
    }

    /// <summary>
    /// OT-CAT-097: two namespaces, or two prefixes of namespaces, that differ only in ASCII case are refused at the
    /// later <c>namespace</c> in document order, and a type whose qualified name is a namespace or a prefix of one,
    /// ignoring case, is refused at its <c>name</c>. A clashing spelling is reported once, at the first entry that has
    /// it, and an entry is reported once, at its shortest clashing prefix; every prefix is still recorded. An entry of
    /// format 1.0 has no namespace and is not judged.
    /// </summary>
    private void CheckNamespaces()
    {
        var entries = _model
            .Objects.Select(o => (o.Index, o.Name))
            .Concat(_model.Enums.Select(e => (e.Index, e.Name)))
            .Concat(_model.Unions.Select(u => (u.Index, u.Name)))
            .OrderBy(e => e.Index)
            .ToList();
        var namespaces = new NamespaceTrie();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (index, name) in entries)
        {
            // a namespace that was walked in this spelling adds nothing; the first entry of a clashing one reports it
            if (QualifiedName.Namespace(name) is not { } space || !seen.Add(space))
            {
                continue;
            }

            if (namespaces.Add(space, index) is { } clash)
            {
                _findings.Add(
                    new Finding(
                        "name-case-collision",
                        "/types/" + Ordinal(index) + "/namespace",
                        $"the namespace '{CatalogSchema.Quoted(clash.Prefix)}' differs from '{CatalogSchema.Quoted(clash.First)}' only in case: both would be one folder in generated code (OT-CAT-097)"
                    )
                );
            }
        }

        foreach (var (index, name) in entries)
        {
            if (QualifiedName.Namespace(name) is not null && namespaces.Find(name) is { } found)
            {
                _findings.Add(
                    new Finding(
                        "generated-name-collision",
                        "/types/" + Ordinal(index) + "/name",
                        $"the type '{CatalogSchema.Quoted(name)}' has the name (in any case) of the namespace '{CatalogSchema.Quoted(found.First)}' (OT-CAT-097)"
                    )
                );
            }
        }
    }

    /// <summary>A union is the abstract base of its cases (OT-CAT-040): its own members are the first level of every case.</summary>
    private static ObjectDecl UnionBase(UnionDecl u) => new(u.Index, u.Name, null, [], true, u.Members);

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
                Resolve(nullable.Inner, path, parameters, allowAbstract: false, insideNullable: true);
                break;
            case NamedExpr named:
                ResolveNamed(named, path, parameters, allowAbstract);
                break;
            default:
                break;
        }
    }

    private void CheckNullable(NullableExpr nullable, string path, IReadOnlySet<string> parameters, bool insideNullable)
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

    private void ResolveNamed(NamedExpr named, string path, IReadOnlySet<string> parameters, bool allowAbstract)
    {
        foreach (var argument in named.Args)
        {
            if (IsCollection(argument))
            {
                _findings.Add(
                    new Finding(
                        "generic-argument-is-collection",
                        path,
                        $"'{argument.Text}' is a collection and cannot be an argument of '{CatalogSchema.Quoted(named.Name)}': a generated DTO owns and freezes its collections, which it cannot do for a member typed by a type parameter; wrap the collection in an object type (OT-CAT-054)"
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
                        $"the type parameter '{CatalogSchema.Quoted(named.Name)}' takes no type argument"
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
                        $"'{CatalogSchema.Quoted(obj.Name)}' takes {obj.Parameters.Count} type argument(s), '{named.Text}' gives {named.Args.Count}"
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
                        $"'{CatalogSchema.Quoted(obj.Name)}' is abstract and may only be named as a parent"
                    )
                );
            }

            if (obj.Parameters.Count > 0)
            {
                CheckClosure(obj, named, path);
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
                        $"'{CatalogSchema.Quoted(named.Name)}' takes no type argument, '{named.Text}' gives {named.Args.Count}"
                    )
                );
            }

            return;
        }

        _findings.Add(
            new Finding(
                "unknown-type",
                path,
                $"'{CatalogSchema.Quoted(named.Name)}' is not a kind, a declared type or a type parameter here"
            )
        );
    }

    /// <summary>
    /// Substitutes the arguments of a closed generic into its member types and parent and checks them, then does the same
    /// for every closed use that closing reaches, depth first in member order. Each closed use is closed once for the whole
    /// catalog (OT-CAT-022): a use that is already counted adds nothing and reports nothing. A use that still names a
    /// type parameter is not closed here: the template that holds it is checked as it is declared, and it is closed when a
    /// closed use of that template is. The work list is explicit, so the depth of a chain of templates does not use the stack.
    /// </summary>
    private void CheckClosure(ObjectDecl template, NamedExpr use, string path)
    {
        var pending = new Stack<(ObjectDecl Template, NamedExpr Use)>();
        pending.Push((template, use));
        while (pending.Count > 0 && !_countLimitReached)
        {
            var (current, currentUse) = pending.Pop();
            if (HasFreeName(currentUse))
            {
                continue;
            }

            if (_nonRegular.Contains(current.Name) || !_closedUses.Add(_interner.Id(currentUse)))
            {
                continue;
            }

            if (_closedUses.Count > MAX_CLOSED_USES)
            {
                _closureRefused.Add(current.Name);
                _countLimitReached = true;
                ReportLimit(
                    path,
                    $"the catalog has more than {MAX_CLOSED_USES.ToString(CultureInfo.InvariantCulture)} distinct closed uses: the check stops here (OT-CAT-022)"
                );
                break;
            }

            if (Size(currentUse) > MAX_NODES)
            {
                _closureRefused.Add(current.Name);
                ReportLimit(
                    path,
                    $"closing '{current.Name}' leads to an expression of more than {MAX_NODES.ToString(CultureInfo.InvariantCulture)} parts: the check stops here (OT-CAT-022)"
                );
                continue;
            }

            var members = ClosedMembers(current, currentUse, path);
            if (members is null)
            {
                continue;
            }

            var inners = new List<(ObjectDecl Template, NamedExpr Use)>();
            foreach (var member in members)
            {
                if (
                    TypeExpressions.Depth(member.Closed) is var depth
                    && depth > MAX_NESTING
                    && TypeExpressions.Depth(member.Expression) <= MAX_NESTING
                    && TypeExpressions.Depth(currentUse) <= MAX_NESTING
                )
                {
                    _findings.Add(
                        new Finding(
                            "type-nesting-too-deep",
                            path,
                            $"closing '{TypeInterner.Describe(currentUse)}' makes '{CatalogSchema.Quoted(current.Name)}.{CatalogSchema.Quoted(member.Name)}' nest {depth.ToString(CultureInfo.InvariantCulture)} levels and the most is {MAX_NESTING.ToString(CultureInfo.InvariantCulture)} (OT-CAT-053)"
                        )
                    );
                }

                foreach (var inner in NamedUses(member.Closed).Where(n => n.Args.Count > 0))
                {
                    if (
                        _objects.TryGetValue(inner.Name, out var innerTemplate)
                        && innerTemplate.Parameters.Count == inner.Args.Count
                    )
                    {
                        inners.Add((innerTemplate, inner));
                    }
                }
            }

            // the stack pops the last pushed first: push in reverse so the first use of the first member is closed first
            for (var i = inners.Count - 1; i >= 0; i--)
            {
                pending.Push(inners[i]);
            }
        }
    }

    /// <summary>True when the expression names something that is no declared type and no kind: a type parameter of a template.</summary>
    internal bool HasFreeName(TypeExpr expression)
    {
        var stack = new Stack<TypeExpr>();
        stack.Push(expression);
        while (stack.Count > 0)
        {
            var next = stack.Pop();
            if (next is NamedExpr { Args.Count: 0 } named && !_declared.Contains(named.Name))
            {
                return true;
            }

            foreach (var child in Children(next))
            {
                stack.Push(child);
            }
        }

        return false;
    }

    /// <summary>Reports the one <c>generic-instantiation-limit</c> of a catalog (OT-CAT-022), at the first place that reaches a limit.</summary>
    private void ReportLimit(string path, string message)
    {
        if (_limitReported)
        {
            return;
        }

        _limitReported = true;
        _findings.Add(new Finding("generic-instantiation-limit", path, message));
    }

    /// <summary>A list, a map or <c>bytes</c>, or a nullable of one (OT-CAT-054).</summary>
    private static bool IsCollection(TypeExpr expression) =>
        expression switch
        {
            ListExpr or MapExpr or KindExpr { Kind: "bytes" } => true,
            NullableExpr nullable => IsCollection(nullable.Inner),
            _ => false,
        };

    /// <summary>The parts of an expression, counted no further than <see cref="MAX_NODES"/> + 1.</summary>
    internal static int Size(TypeExpr expression)
    {
        var count = 0;
        var stack = new Stack<TypeExpr>();
        stack.Push(expression);
        while (stack.Count > 0 && count <= MAX_NODES)
        {
            count++;
            foreach (var child in Children(stack.Pop()))
            {
                stack.Push(child);
            }
        }

        return count;
    }

    /// <summary>
    /// The parts <paramref name="expression"/> has once each bare type parameter is replaced by an argument of the size the
    /// binding gives, counted without building it and no further than <see cref="MAX_NODES"/> + 1.
    /// </summary>
    internal static int SubstitutedSize(TypeExpr expression, Dictionary<string, int> sizes)
    {
        var count = 0;
        var stack = new Stack<TypeExpr>();
        stack.Push(expression);
        while (stack.Count > 0 && count <= MAX_NODES)
        {
            var next = stack.Pop();
            if (next is NamedExpr { Args.Count: 0 } named && sizes.TryGetValue(named.Name, out var size))
            {
                count += size;
                continue;
            }

            count++;
            foreach (var child in Children(next))
            {
                stack.Push(child);
            }
        }

        return count;
    }

    private static IEnumerable<TypeExpr> Children(TypeExpr expression) =>
        expression switch
        {
            ListExpr list => [list.Item],
            MapExpr map => [map.Value],
            NullableExpr nullable => [nullable.Inner],
            NamedExpr named => named.Args,
            _ => [],
        };

    /// <summary>Every named expression in <paramref name="expression"/>, outer before inner, in the order a reader finds them.</summary>
    private static IEnumerable<NamedExpr> NamedUses(TypeExpr expression)
    {
        var stack = new Stack<TypeExpr>();
        stack.Push(expression);
        while (stack.Count > 0)
        {
            var next = stack.Pop();
            if (next is NamedExpr named)
            {
                yield return named;
            }

            var children = Children(next).ToList();
            for (var i = children.Count - 1; i >= 0; i--)
            {
                stack.Push(children[i]);
            }
        }
    }

    private static TypeExpr Substitute(TypeExpr expression, Dictionary<string, TypeExpr> bindings) =>
        expression switch
        {
            NamedExpr { Args.Count: 0 } named when bindings.TryGetValue(named.Name, out var bound) => bound,
            NamedExpr named => named with { Args = [.. named.Args.Select(a => Substitute(a, bindings))] },
            ListExpr list => list with { Item = Substitute(list.Item, bindings) },
            MapExpr map => map with { Value = Substitute(map.Value, bindings) },
            NullableExpr nullable => nullable with { Inner = Substitute(nullable.Inner, bindings) },
            _ => expression,
        };

    private void CheckObject(ObjectDecl o)
    {
        var path = "/types/" + Ordinal(o.Index);
        var parameters = new HashSet<string>(o.Parameters, StringComparer.Ordinal);
        foreach (var parameter in o.Parameters.Where(_simpleNames.Contains))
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
            if (CoreTypeNames.Contains(o.Parameters[k]) || DartBuiltInTypeNames.Contains(o.Parameters[k]))
            {
                _findings.Add(
                    new Finding(
                        "reserved-type-parameter-name",
                        $"{path}/parameters/{Ordinal(k)}",
                        $"the type parameter '{CatalogSchema.Quoted(o.Parameters[k])}' has the name of a type that generated code uses unqualified, so inside the generic it would stand for the parameter and not for that type (OT-CAT-094)"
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
        var chain = ChainOf(o);
        if (chain is not { Valid: true })
        {
            _findings.Add(
                new Finding(
                    "parent-cycle",
                    path + "/parent",
                    $"the parent chain of '{CatalogSchema.Quoted(o.Name)}' loops: {string.Join(" > ", WalkNames(o))}"
                )
            );
            return;
        }

        CheckChain(o, chain, path);
        if (!o.Abstract)
        {
            // a union is the abstract base of its cases and has no parent, so it is the root of any chain it is in
            if (
                chain.Root != o
                && _unionBases.Contains(chain.Root.Name)
                && _objects[chain.Root.Name] == chain.Root
                && !CaseTypesOf(chain.Root.Name).Contains(o.Name)
            )
            {
                _findings.Add(
                    new Finding(
                        "union-subtype-not-case",
                        path + "/parent",
                        $"'{CatalogSchema.Quoted(o.Name)}' derives from the union '{CatalogSchema.Quoted(chain.Root.Name)}' and is not one of its cases: a slot of the union that holds it has no tag to write (OT-CAT-040)"
                    )
                );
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
                            $"'{CatalogSchema.Quoted(baseType.Name)}' is named as the parent of '{CatalogSchema.Quoted(o.Name)}' and is not abstract: a slot of the base type would drop the members of the subtype (OT-CAT-021)"
                        )
                    );
                }

                return;
            case NamedExpr named when !_declared.Contains(named.Name) && !parameters.Contains(named.Name):
                // an undeclared name: CheckExpression has reported it as unknown-type
                return;
            default:
                _findings.Add(new Finding("parent-not-object", path, $"'{parent.Text}' does not name an object type"));
                return;
        }
    }

    private void CheckOwnMembers(ObjectDecl o, string path)
    {
        var names = new Dictionary<string, int>(StringComparer.Ordinal);
        var orders = new Dictionary<BigInteger, string>();
        var loweredParameters = new HashSet<string>(
            o.Parameters.Select(p => char.ToLowerInvariant(p[0]) + p[1..]),
            StringComparer.Ordinal
        );
        var loweredName = LowerFirst(QualifiedName.Simple(o.Name));
        foreach (var m in o.Members)
        {
            var memberPath = $"{path}/members/{Ordinal(m.Index)}";
            if (!names.TryAdd(m.Name, m.Index))
            {
                _findings.Add(
                    new Finding(
                        "duplicate-member-name",
                        memberPath + "/name",
                        $"'{CatalogSchema.Quoted(o.Name)}' declares the wire name '{CatalogSchema.Quoted(m.Name)}' twice"
                    )
                );
            }

            if (!EscapesDartIdentifiers && DartReservedWords.Contains(m.Name))
            {
                _findings.Add(
                    new Finding(
                        "reserved-word",
                        memberPath + "/name",
                        $"'{CatalogSchema.Quoted(o.Name)}.{CatalogSchema.Quoted(m.Name)}' is a reserved word of Dart, which has no escape (C# writes @{CatalogSchema.Quoted(m.Name)}) (OT-CAT-093)"
                    )
                );
            }
            else if (!EscapesDartIdentifiers && DartCoreTypeIdentifiers.Contains(m.Name))
            {
                _findings.Add(
                    new Finding(
                        "reserved-word",
                        memberPath + "/name",
                        $"'{CatalogSchema.Quoted(o.Name)}.{CatalogSchema.Quoted(m.Name)}' has the name of a core type of Dart, which a field of that name hides inside its class: final {CatalogSchema.Quoted(m.Name)} {CatalogSchema.Quoted(m.Name)}; does not compile, and Dart has no escape (OT-CAT-093)"
                    )
                );
            }
            else if (loweredParameters.Contains(m.Name))
            {
                _findings.Add(
                    new Finding(
                        "member-named-as-type-parameter",
                        memberPath + "/name",
                        $"'{CatalogSchema.Quoted(o.Name)}.{CatalogSchema.Quoted(m.Name)}' has the name of a type parameter of '{CatalogSchema.Quoted(o.Name)}' in another first-letter case: a C# member cannot (CS0102) (OT-CAT-092)"
                    )
                );
            }
            else if (ReservedMemberNames.Contains(m.Name))
            {
                _findings.Add(
                    new Finding(
                        "reserved-member-name",
                        memberPath + "/name",
                        $"'{CatalogSchema.Quoted(o.Name)}.{CatalogSchema.Quoted(m.Name)}' is a member that C# or Dart defines on every object: a generated member of that name would not compile (OT-CAT-092)"
                    )
                );
            }
            else if (m.Name == loweredName)
            {
                _findings.Add(
                    new Finding(
                        "member-named-as-its-type",
                        memberPath + "/name",
                        $"'{CatalogSchema.Quoted(o.Name)}.{CatalogSchema.Quoted(m.Name)}' has the name of its enclosing type in another first-letter case: a C# member cannot (CS0542) (OT-CAT-092)"
                    )
                );
            }

            if (m.Order is { } order && !orders.TryAdd(order, m.Name))
            {
                _findings.Add(
                    new Finding(
                        "duplicate-order",
                        memberPath + "/order",
                        $"'{CatalogSchema.Quoted(o.Name)}.{CatalogSchema.Quoted(m.Name)}' has the order {order} of '{CatalogSchema.Quoted(orders[order])}' in one level (OT-WIRE-523)"
                    )
                );
            }
        }
    }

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
                        $"'{CatalogSchema.Quoted(e.Name)}' declares the member '{CatalogSchema.Quoted(m.Name)}' twice"
                    )
                );
            }
            else if (!EscapesDartIdentifiers && DartReservedWords.Contains(LowerFirst(m.Name)))
            {
                _findings.Add(
                    new Finding(
                        "reserved-word",
                        memberPath + "/name",
                        $"'{CatalogSchema.Quoted(e.Name)}.{CatalogSchema.Quoted(m.Name)}' is, with its first letter lowered, a reserved word of Dart (OT-CAT-093)"
                    )
                );
            }
            else if (!EscapesDartIdentifiers && DartCoreTypeIdentifiers.Contains(LowerFirst(m.Name)))
            {
                _findings.Add(
                    new Finding(
                        "reserved-word",
                        memberPath + "/name",
                        $"'{CatalogSchema.Quoted(e.Name)}.{CatalogSchema.Quoted(m.Name)}' is, with its first letter lowered, the name of a core type of Dart, which a constant of that name hides inside the enum (OT-CAT-093)"
                    )
                );
            }
            else if (!EscapesDartIdentifiers && ReservedEnumMemberNames.Contains(LowerFirst(m.Name)))
            {
                _findings.Add(
                    new Finding(
                        "reserved-member-name",
                        memberPath + "/name",
                        $"'{CatalogSchema.Quoted(e.Name)}.{CatalogSchema.Quoted(m.Name)}' is a member that a Dart enum defines itself (values, index, name, hashCode, toString, runtimeType, noSuchMethod) (OT-CAT-092)"
                    )
                );
            }
            else if (!folded.TryAdd(m.Name.ToLowerInvariant(), m.Name))
            {
                _findings.Add(
                    new Finding(
                        "name-case-collision",
                        memberPath + "/name",
                        $"'{CatalogSchema.Quoted(e.Name)}.{CatalogSchema.Quoted(m.Name)}' differs from '{CatalogSchema.Quoted(folded[m.Name.ToLowerInvariant()])}' only in case: both would be one identifier in generated code (OT-CAT-010)"
                    )
                );
            }

            if (!values.TryAdd(m.Value, m.Name))
            {
                _findings.Add(
                    new Finding(
                        "duplicate-enum-value",
                        memberPath + "/value",
                        $"'{CatalogSchema.Quoted(e.Name)}.{CatalogSchema.Quoted(m.Name)}' has the value {m.Value} of '{CatalogSchema.Quoted(values[m.Value])}'"
                    )
                );
            }

            if (m.Value < min || m.Value > max)
            {
                _findings.Add(
                    new Finding(
                        "enum-value-range",
                        memberPath + "/value",
                        $"'{CatalogSchema.Quoted(e.Name)}.{CatalogSchema.Quoted(m.Name)}' = {m.Value} is outside the range of {CatalogSchema.Quoted(e.Underlying)} ({min} to {max})"
                    )
                );
            }
            else if (e.Flags && m.Value < 0)
            {
                _findings.Add(
                    new Finding(
                        "flags-negative-value",
                        memberPath + "/value",
                        $"'{CatalogSchema.Quoted(e.Name)}.{CatalogSchema.Quoted(m.Name)}' = {m.Value} is negative: a flags value is a set of bits"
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
                        $"'{CatalogSchema.Quoted(u.Name)}' declares the case id '{CatalogSchema.Quoted(c.Id)}' twice"
                    )
                );
            }

            if (_caseOwner.TryGetValue(c.Type, out var owner) && owner != u.Name)
            {
                _findings.Add(
                    new Finding(
                        "case-of-two-unions",
                        casePath + "/type",
                        $"'{CatalogSchema.Quoted(c.Type)}' is a case of '{CatalogSchema.Quoted(owner)}' and of '{CatalogSchema.Quoted(u.Name)}': a type has one parent, so it derives from one union only (OT-CAT-040)"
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
                        $"'{CatalogSchema.Quoted(u.Name)}' has the case type '{CatalogSchema.Quoted(c.Type)}' for '{CatalogSchema.Quoted(c.Id)}' and '{CatalogSchema.Quoted(caseTypes[c.Type])}'"
                    )
                );
            }

            if (c.Id != LowerFirst(QualifiedName.Simple(c.Type)))
            {
                _findings.Add(
                    new Finding(
                        "case-id-not-type-name",
                        casePath + "/id",
                        $"the case id '{CatalogSchema.Quoted(c.Id)}' of '{CatalogSchema.Quoted(u.Name)}' is not its case type '{CatalogSchema.Quoted(c.Type)}' with the first letter lowered: a C# generator derives the id from the type (OT-CAT-040)"
                    )
                );
            }

            CheckCaseType(u, c, casePath + "/type");
        }

        if (duplicated)
        {
            return;
        }

        var rankOf = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (
            var id in u.Cases.Select(c => c.Id).OrderBy(id => id, Comparer<string>.Create(MemberOrder.CompareBytes))
        )
        {
            rankOf[id] = rankOf.Count;
        }

        foreach (var c in u.Cases.Where(c => c.Tag != rankOf[c.Id]))
        {
            _findings.Add(
                new Finding(
                    "union-tag",
                    $"{path}/cases/{Ordinal(c.Index)}/tag",
                    $"'{CatalogSchema.Quoted(u.Name)}.{CatalogSchema.Quoted(c.Id)}' has the tag {c.Tag}, the rank of its id by UTF-8 bytes is {rankOf[c.Id]} (OT-WIRE-530)"
                )
            );
        }

        if (u.Cases.Zip(u.Cases.Skip(1)).Any(p => p.First.Tag > p.Second.Tag))
        {
            _findings.Add(
                new Finding(
                    "case-order",
                    path + "/cases",
                    $"the cases of '{CatalogSchema.Quoted(u.Name)}' are not listed ascending by tag"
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
                        $"the case type '{CatalogSchema.Quoted(c.Type)}' of '{CatalogSchema.Quoted(u.Name)}.{CatalogSchema.Quoted(c.Id)}' must be a concrete, non-generic object type"
                    )
                );
            }
            else if (ChainOf(obj) is { Valid: true } chain && chain.Root.Name != u.Name)
            {
                _findings.Add(
                    new Finding(
                        "union-case-not-derived",
                        path,
                        $"the case type '{CatalogSchema.Quoted(c.Type)}' of '{CatalogSchema.Quoted(u.Name)}.{CatalogSchema.Quoted(c.Id)}' must have the union '{CatalogSchema.Quoted(u.Name)}' in its parent chain: a union is the abstract base of its cases (OT-CAT-040)"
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
                    $"the case type '{CatalogSchema.Quoted(c.Type)}' of '{CatalogSchema.Quoted(u.Name)}.{CatalogSchema.Quoted(c.Id)}' is not an object type"
                )
            );
        }
        else
        {
            _findings.Add(
                new Finding(
                    "unknown-type",
                    path,
                    $"the case type '{CatalogSchema.Quoted(c.Type)}' of '{CatalogSchema.Quoted(u.Name)}.{CatalogSchema.Quoted(c.Id)}' is not declared"
                )
            );
        }
    }
}
