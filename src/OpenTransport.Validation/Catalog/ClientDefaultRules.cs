using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace OpenTransport.Validation;

/// <summary>
/// OT-CAT-110 and OT-CAT-111. <c>clientDefault</c> is a constant on a member whose type is reachable from a
/// request and not from a read. The wire is unchanged: this check never makes a member optional.
/// </summary>
internal static class ClientDefaultRules
{
    private static readonly HashSet<string> IntegerKinds = new(StringComparer.Ordinal)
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
    };

    private static readonly Dictionary<string, (BigInteger Min, BigInteger Max)> Ranges = new(
        StringComparer.Ordinal
    )
    {
        ["int8"] = (sbyte.MinValue, sbyte.MaxValue),
        ["int16"] = (short.MinValue, short.MaxValue),
        ["int32"] = (int.MinValue, int.MaxValue),
        ["int64"] = (long.MinValue, long.MaxValue),
        ["int128"] = (-(BigInteger.One << 127), (BigInteger.One << 127) - 1),
        ["uint8"] = (0, byte.MaxValue),
        ["uint16"] = (0, ushort.MaxValue),
        ["uint32"] = (0, uint.MaxValue),
        ["uint64"] = (0, ulong.MaxValue),
        ["uint128"] = (0, (BigInteger.One << 128) - 1),
    };

    /// <summary>Reports every <c>clientDefault</c> fault of a schema-valid catalog.</summary>
    internal static void Check(JsonObject catalog, List<Finding> findings, TypeRules types)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(findings);
        ArgumentNullException.ThrowIfNull(types);
        var model = CatalogModel.Read(catalog);
        var marked = MarkedMembers(model);
        if (marked.Count == 0)
        {
            return;
        }

        var objects = new Dictionary<string, ObjectDecl>(StringComparer.Ordinal);
        var enums = new Dictionary<string, EnumDecl>(StringComparer.Ordinal);
        var unions = new Dictionary<string, UnionDecl>(StringComparer.Ordinal);
        foreach (var o in model.Objects)
        {
            objects.TryAdd(o.Name, o);
        }

        foreach (var e in model.Enums)
        {
            enums.TryAdd(e.Name, e);
        }

        foreach (var u in model.Unions)
        {
            unions.TryAdd(u.Name, u);
        }

        var unionNames = new HashSet<string>(unions.Keys, StringComparer.Ordinal);
        var caseNames = new HashSet<string>(StringComparer.Ordinal);
        foreach (var union in unions.Values)
        {
            foreach (var one in union.Cases)
            {
                caseNames.Add(one.Type);
            }
        }

        foreach (var member in marked)
        {
            CheckValue(member, enums, unionNames, caseNames, findings);
        }

        var walk = new Walker(objects, enums, unions, types);
        walk.Run(catalog);
        if (walk.Limited)
        {
            // the walk reached a closed use that OT-CAT-022 refuses (the one finding of that rule is its own): it stops, and
            // every clientDefault is treated as reachable from a read, which fails closed
            foreach (var name in objects.Keys)
            {
                walk.ReadNames.Add(name);
            }

            foreach (var name in unions.Keys)
            {
                walk.ReadNames.Add(name);
            }
        }

        foreach (var member in marked)
        {
            CheckReach(member, walk, findings);
        }
    }

    private static List<Marked> MarkedMembers(CatalogModel model)
    {
        var marked = new List<Marked>();
        foreach (var o in model.Objects)
        {
            foreach (var member in o.Members)
            {
                if (member.HasClientDefault)
                {
                    marked.Add(new Marked(o.Index, o.Name, o.Parameters, member));
                }
            }
        }

        foreach (var u in model.Unions)
        {
            foreach (var member in u.Members)
            {
                if (member.HasClientDefault)
                {
                    marked.Add(new Marked(u.Index, u.Name, [], member));
                }
            }
        }

        return marked;
    }

    private static void CheckValue(
        Marked marked,
        Dictionary<string, EnumDecl> enums,
        HashSet<string> unionNames,
        HashSet<string> caseNames,
        List<Finding> findings
    )
    {
        if (unionNames.Contains(marked.TypeName) || caseNames.Contains(marked.TypeName))
        {
            findings.Add(
                new Finding(
                    "client-default-ineligible",
                    PathOf(marked),
                    $"'{CatalogSchema.Quoted(marked.TypeName)}.{CatalogSchema.Quoted(marked.Member.Name)}' is a member of a union or of a union case, and a client default stops at the case constructor, so it is not eligible in v1 (OT-CAT-110)"
                )
            );
            return;
        }

        var slot = Classify(marked.Member.Type, marked.Parameters, enums);
        if (slot is IneligibleSlot)
        {
            findings.Add(
                new Finding(
                    "client-default-ineligible",
                    PathOf(marked),
                    $"'{CatalogSchema.Quoted(marked.TypeName)}.{CatalogSchema.Quoted(marked.Member.Name)}' is not a slot a client default can carry: clientDefault is a boolean, an integer, a plain enum integer, a string, or null of one of those, and not a flags member (OT-CAT-110)"
                )
            );
            return;
        }

        var core = slot;
        var nullAllowed = false;
        if (slot is NullableSlot nullable)
        {
            nullAllowed = true;
            core = nullable.Inner;
        }

        var node = marked.Member.ClientDefault;
        if (node is JsonArray or JsonObject)
        {
            findings.Add(
                new Finding(
                    "client-default-not-constant",
                    PathOf(marked),
                    $"'{CatalogSchema.Quoted(marked.TypeName)}.{CatalogSchema.Quoted(marked.Member.Name)}' clientDefault is a collection or an object, not a constant of the slot (OT-CAT-110)"
                )
            );
            return;
        }

        if (node is null)
        {
            if (!nullAllowed)
            {
                findings.Add(
                    new Finding(
                        "client-default-missing",
                        PathOf(marked),
                        $"'{CatalogSchema.Quoted(marked.TypeName)}.{CatalogSchema.Quoted(marked.Member.Name)}' is marked with clientDefault and the value is null, and the member is not nullable, so there is no constant default (OT-CAT-110)"
                    )
                );
            }

            return;
        }

        switch (core)
        {
            case BoolSlot:
                if (!IsBoolean(node))
                {
                    Kind(marked, node, "a boolean", findings);
                }

                return;
            case IntSlot integer:
                CheckInteger(marked, integer.Kind, node, findings);
                return;
            case StringSlot:
                if (!IsString(node))
                {
                    Kind(marked, node, "a string", findings);
                }

                return;
            case EnumSlot enumerated:
                CheckEnum(marked, enumerated.Decl, node, findings);
                return;
            default:
                return;
        }
    }

    private static void CheckInteger(
        Marked marked,
        string kind,
        JsonNode node,
        List<Finding> findings
    )
    {
        if (!IsNumber(node))
        {
            Kind(marked, node, Article(kind) + " " + kind, findings);
            return;
        }

        var value = ReadInteger(node);
        var (min, max) = Ranges[kind];
        if (value < min || value > max)
        {
            findings.Add(
                new Finding(
                    "client-default-range",
                    PathOf(marked),
                    $"'{CatalogSchema.Quoted(marked.TypeName)}.{CatalogSchema.Quoted(marked.Member.Name)}' clientDefault {Text(value)} is outside the range of {kind} ({Text(min)} to {Text(max)}) (OT-CAT-110)"
                )
            );
        }
    }

    private static void CheckEnum(
        Marked marked,
        EnumDecl decl,
        JsonNode node,
        List<Finding> findings
    )
    {
        if (!IsNumber(node))
        {
            Kind(marked, node, "an integer of " + decl.Name, findings);
            return;
        }

        var value = ReadInteger(node);
        var (min, max) = Ranges[decl.Underlying];
        if (value < min || value > max)
        {
            findings.Add(
                new Finding(
                    "client-default-range",
                    PathOf(marked),
                    $"'{CatalogSchema.Quoted(marked.TypeName)}.{CatalogSchema.Quoted(marked.Member.Name)}' clientDefault {Text(value)} is outside the range of {CatalogSchema.Quoted(decl.Underlying)} ({Text(min)} to {Text(max)}) (OT-CAT-110)"
                )
            );
            return;
        }

        foreach (var member in decl.Members)
        {
            if (member.Value == value)
            {
                return;
            }
        }

        findings.Add(
            new Finding(
                "client-default-undeclared",
                PathOf(marked),
                $"'{CatalogSchema.Quoted(marked.TypeName)}.{CatalogSchema.Quoted(marked.Member.Name)}' clientDefault {Text(value)} is not a declared value of {CatalogSchema.Quoted(decl.Name)} (OT-CAT-110)"
            )
        );
    }

    private static void CheckReach(Marked marked, Walker walk, List<Finding> findings)
    {
        if (walk.ReadNames.Contains(marked.TypeName))
        {
            findings.Add(
                new Finding(
                    "client-default-on-read",
                    PathOf(marked),
                    $"'{CatalogSchema.Quoted(marked.TypeName)}.{CatalogSchema.Quoted(marked.Member.Name)}' has a clientDefault and '{CatalogSchema.Quoted(marked.TypeName)}' is reachable from a response, a push, a record, or a closed use, so a generated client would hide a missing member (OT-CAT-111)"
                )
            );
            return;
        }

        if (walk.RequestNames.Contains(marked.TypeName))
        {
            return;
        }

        findings.Add(
            new Finding(
                "client-default-not-request",
                PathOf(marked),
                $"'{CatalogSchema.Quoted(marked.TypeName)}.{CatalogSchema.Quoted(marked.Member.Name)}' has a clientDefault and '{CatalogSchema.Quoted(marked.TypeName)}' is not reachable from a request or a parameter (OT-CAT-111)"
            )
        );
    }

    private static Slot Classify(
        string typeText,
        IReadOnlyList<string> parameters,
        Dictionary<string, EnumDecl> enums
    )
    {
        var expression = TypeExpressions.TryParse(typeText, out _);
        if (expression is null)
        {
            return IneligibleSlot.Instance;
        }

        return Classify(expression, parameters, enums);
    }

    private static Slot Classify(
        TypeExpr expression,
        IReadOnlyList<string> parameters,
        Dictionary<string, EnumDecl> enums
    )
    {
        switch (expression)
        {
            case NullableExpr nullable:
                if (nullable.Inner is NullableExpr)
                {
                    return IneligibleSlot.Instance;
                }

                var inner = Classify(nullable.Inner, parameters, enums);
                return inner is IneligibleSlot ? inner : new NullableSlot(inner);
            case KindExpr kind when kind.Kind == "boolean":
                return BoolSlot.Instance;
            case KindExpr kind when IntegerKinds.Contains(kind.Kind):
                return new IntSlot(kind.Kind);
            case KindExpr kind when kind.Kind == "string":
                return StringSlot.Instance;
            case NamedExpr named when named.Args.Count == 0 && Contains(parameters, named.Name):
                return IneligibleSlot.Instance;
            case NamedExpr named
                when named.Args.Count == 0 && enums.TryGetValue(named.Name, out var decl):
                return decl.Flags ? IneligibleSlot.Instance : new EnumSlot(decl);
            default:
                return IneligibleSlot.Instance;
        }
    }

    private static bool Contains(IReadOnlyList<string> parameters, string name)
    {
        foreach (var parameter in parameters)
        {
            if (parameter == name)
            {
                return true;
            }
        }

        return false;
    }

    private static void Kind(
        Marked marked,
        JsonNode node,
        string expected,
        List<Finding> findings
    ) =>
        findings.Add(
            new Finding(
                "client-default-kind",
                PathOf(marked),
                $"'{CatalogSchema.Quoted(marked.TypeName)}.{CatalogSchema.Quoted(marked.Member.Name)}' clientDefault is a {Shape(node)}, not {expected} (OT-CAT-110)"
            )
        );

    private static string Shape(JsonNode node) =>
        node switch
        {
            JsonValue value
                when value.GetValueKind() is JsonValueKind.True or JsonValueKind.False => "boolean",
            JsonValue value when value.GetValueKind() == JsonValueKind.Number => "number",
            JsonValue value when value.GetValueKind() == JsonValueKind.String => "string",
            _ => "value",
        };

    private static bool IsBoolean(JsonNode node) =>
        node is JsonValue value
        && value.GetValueKind() is JsonValueKind.True or JsonValueKind.False;

    private static bool IsNumber(JsonNode node) =>
        node is JsonValue value && value.GetValueKind() == JsonValueKind.Number;

    private static bool IsString(JsonNode node) =>
        node is JsonValue value && value.GetValueKind() == JsonValueKind.String;

    private static BigInteger ReadInteger(JsonNode node) =>
        BigInteger.Parse(node.ToJsonString(), CultureInfo.InvariantCulture);

    private static string Text(BigInteger value) => value.ToString(CultureInfo.InvariantCulture);

    private static string Article(string word) => "aeiouAEIOU".Contains(word[0]) ? "an" : "a";

    private static string PathOf(Marked marked) =>
        "/types/"
        + marked.TypeIndex.ToString(CultureInfo.InvariantCulture)
        + "/members/"
        + marked.Member.Index.ToString(CultureInfo.InvariantCulture)
        + "/clientDefault";

    private readonly record struct Marked(
        int TypeIndex,
        string TypeName,
        IReadOnlyList<string> Parameters,
        MemberDecl Member
    );

    private abstract record Slot;

    private sealed record IneligibleSlot : Slot
    {
        public static readonly IneligibleSlot Instance = new();
    }

    private sealed record BoolSlot : Slot
    {
        public static readonly BoolSlot Instance = new();
    }

    private sealed record IntSlot(string Kind) : Slot;

    private sealed record StringSlot : Slot
    {
        public static readonly StringSlot Instance = new();
    }

    private sealed record EnumSlot(EnumDecl Decl) : Slot;

    private sealed record NullableSlot(Slot Inner) : Slot;

    /// <summary>
    /// The two reachability sets. A union reached as a parent does not pull its cases; a union reached as a
    /// value does. The expanded keys are split so the parent walk cannot hide the later value walk.
    /// </summary>
    private sealed class Walker
    {
        private readonly Dictionary<string, ObjectDecl> _objects;
        private readonly Dictionary<string, EnumDecl> _enums;
        private readonly Dictionary<string, UnionDecl> _unions;
        private readonly HashSet<string> _expanded = new(StringComparer.Ordinal);
        private readonly TypeRules _types;

        public Walker(
            Dictionary<string, ObjectDecl> objects,
            Dictionary<string, EnumDecl> enums,
            Dictionary<string, UnionDecl> unions,
            TypeRules types
        )
        {
            _objects = objects;
            _enums = enums;
            _unions = unions;
            _types = types;
        }

        public HashSet<string> RequestNames { get; } = new(StringComparer.Ordinal);

        public HashSet<string> ReadNames { get; } = new(StringComparer.Ordinal);

        public bool Limited { get; private set; }

        public void Run(JsonObject catalog)
        {
            foreach (var service in catalog["services"]!.AsArray())
            {
                var serviceObject = service!.AsObject();
                foreach (var operation in serviceObject["operations"]!.AsArray())
                {
                    Consider(operation!.AsObject());
                }

                foreach (var hub in serviceObject["hubs"]!.AsArray())
                {
                    var hubObject = hub!.AsObject();
                    if (hubObject["record"] is JsonObject record)
                    {
                        Root((string?)record["patch"], request: true);
                        Root((string?)record["type"], request: false);
                    }

                    foreach (var operation in hubObject["operations"]!.AsArray())
                    {
                        Consider(operation!.AsObject());
                    }
                }
            }

            if (catalog["closedUses"] is JsonArray uses)
            {
                foreach (var use in uses)
                {
                    Root((string)use!, request: false);
                }
            }
        }

        private void Consider(JsonObject operation)
        {
            var push = (string)operation["shape"]! == "push";
            Root((string)operation["response"]!, request: false);
            Root((string?)operation["request"], request: !push);
            foreach (var parameter in operation["parameters"]!.AsArray())
            {
                Root((string)parameter!["type"]!, request: !push);
            }
        }

        private void Root(string? text, bool request)
        {
            if (text is null || Limited)
            {
                return;
            }

            var expression = TypeExpressions.TryParse(text, out _);
            if (expression is not null)
            {
                Walk(expression, asValue: true, request);
                Drain();
            }
        }

        private readonly Stack<(TypeExpr Expression, bool AsValue, bool Request)> _work = new();
        private readonly Dictionary<string, TypeExpr?> _parsed = new(StringComparer.Ordinal);

        private TypeExpr? Parse(string text)
        {
            if (!_parsed.TryGetValue(text, out var expression))
            {
                _parsed[text] = expression = TypeExpressions.TryParse(text, out _);
            }

            return expression;
        }

        /// <summary>The walk has an explicit work list: how deep the types nest costs no stack.</summary>
        private void Drain()
        {
            while (_work.Count > 0 && !Limited)
            {
                var (expression, asValue, request) = _work.Pop();
                Process(expression, asValue, request);
            }

            _work.Clear();
        }

        private void Walk(TypeExpr expression, bool asValue, bool request)
        {
            if (!Limited)
            {
                _work.Push((expression, asValue, request));
            }
        }

        private void Process(TypeExpr expression, bool asValue, bool request)
        {
            switch (expression)
            {
                case ListExpr list:
                    Walk(list.Item, asValue: true, request);
                    return;
                case MapExpr map:
                    Walk(map.Value, asValue: true, request);
                    return;
                case NullableExpr nullable:
                    Walk(nullable.Inner, asValue: true, request);
                    return;
                case KindExpr:
                    return;
                case NamedExpr named:
                    WalkNamed(named, asValue, request);
                    return;
                default:
                    return;
            }
        }

        private void WalkNamed(NamedExpr named, bool asValue, bool request)
        {
            if (_enums.ContainsKey(named.Name))
            {
                return;
            }

            if (_unions.TryGetValue(named.Name, out var union))
            {
                if (named.Args.Count == 0)
                {
                    WalkUnion(union, asValue, request);
                }

                return;
            }

            if (_objects.TryGetValue(named.Name, out var obj))
            {
                WalkObject(obj, named, request);
            }
        }

        private void WalkObject(ObjectDecl obj, NamedExpr named, bool request)
        {
            if (obj.Parameters.Count != named.Args.Count)
            {
                return;
            }

            if (
                !_expanded.Add(
                    Side(request)
                        + "obj:"
                        + _types.IdOf(named).ToString(CultureInfo.InvariantCulture)
                )
            )
            {
                return;
            }

            Names(request).Add(obj.Name);
            if (obj.Parameters.Count == 0)
            {
                foreach (var member in obj.Members)
                {
                    if (Parse(member.Type) is { } parsed)
                    {
                        Walk(parsed, asValue: true, request);
                    }
                }

                if (obj.Parent is not null && Parse(obj.Parent) is { } parent)
                {
                    Walk(parent, asValue: false, request);
                }

                return;
            }

            // a use that names a type that is not declared is no closed use, as an unknown name: the other rules report it
            if (_types.HasFreeName(named))
            {
                return;
            }

            // the closed members of a closed use are made once for the catalog, under the limits of OT-CAT-022; a use that
            // closing refused, or did not reach, stops the walk
            if (_types.ClosedMembersOf(named) is not { } members)
            {
                Limited = true;
                return;
            }

            foreach (var member in members)
            {
                Walk(member.Closed, asValue: member.Path != "/parent", request);
            }
        }

        private void WalkUnion(UnionDecl union, bool asValue, bool request)
        {
            var side = Side(request);
            if (asValue)
            {
                if (!_expanded.Add(side + "uval:" + union.Name))
                {
                    return;
                }

                Names(request).Add(union.Name);
                WalkUnionMembers(union, request);
                foreach (var c in union.Cases)
                {
                    Walk(new NamedExpr(c.Type, []), asValue: true, request);
                    if (Limited)
                    {
                        return;
                    }
                }

                return;
            }

            if (!_expanded.Add(side + "upar:" + union.Name))
            {
                return;
            }

            Names(request).Add(union.Name);
            WalkUnionMembers(union, request);
        }

        private void WalkUnionMembers(UnionDecl union, bool request)
        {
            if (!_expanded.Add(Side(request) + "umem:" + union.Name))
            {
                return;
            }

            foreach (var member in union.Members)
            {
                var parsed = TypeExpressions.TryParse(member.Type, out _);
                if (parsed is null)
                {
                    continue;
                }

                Walk(parsed, asValue: true, request);
                if (Limited)
                {
                    return;
                }
            }
        }

        private HashSet<string> Names(bool request) => request ? RequestNames : ReadNames;

        private static string Side(bool request) => request ? "req:" : "read:";
    }
}
