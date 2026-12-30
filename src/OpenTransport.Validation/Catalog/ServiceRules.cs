// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace OpenTransport.Validation;

/// <summary>
/// The rules of spec/catalog.md sections 7 and 8: paths, shapes, transports, parameters, mounts and record
/// hubs, over the services of a schema-valid catalog.
/// </summary>
internal sealed partial class ServiceRules
{
    private static readonly string[][] TransportSets =
    [
        ["rest"],
        ["rest", "websocket", "webtransport"],
        ["websocket", "webtransport"],
    ];

    /// <summary>OT-CAT-095: the field that a generated Dart client holds, which an operation method must not hide.</summary>
    private const string SESSION_MEMBER = "session";

    /// <summary>OT-CAT-095: the method of a generated client of a hub with a push that opens the client channel.</summary>
    private const string OPEN_CHANNEL_OPERATION = "OpenClientChannel";

    /// <summary>
    /// OT-CAT-095: the parameters that every generated method of an operation adds to its path parameters: the
    /// request body, the cancellation token, the call of a server stub, and the session field that every client method calls.
    /// </summary>
    private static readonly HashSet<string> GeneratedParameters =
    [
        with(StringComparer.Ordinal),
        "request",
        "cancellationToken",
        "call",
        SESSION_MEMBER,
    ];

    private readonly JsonObject _catalog;
    private readonly TypeRules _types;
    private readonly List<Finding> _findings;
    private readonly bool _requiresStatedRoles;
    private readonly RouteTable _composedPaths = new(r => RouteKey.Normalize(Compose(r)));
    private readonly RouteTable _foldedPaths = new(r => RouteKey.Fold(Compose(r)));
    private readonly HashSet<string> _noParameters = [with(StringComparer.Ordinal)];
    private readonly Dictionary<string, string> _mounts = [with(StringComparer.Ordinal)];
    private readonly List<(string Name, string Path)> _clientNames = [];
    private readonly HashSet<string> _serviceIds = [with(StringComparer.Ordinal)];
    private readonly ReservedRoutes _reservedRoutes = new();
    private readonly RouteTable _hubRoots = new(r => RouteKey.Fold(Join(r.Service, r.Hub)));

    /// <summary>Creates the rules over the services of a catalog.</summary>
    public ServiceRules(JsonObject catalog, TypeRules types, List<Finding> findings, int minor)
    {
        _requiresStatedRoles = minor >= 1;
        _catalog = catalog;
        _types = types;
        _findings = findings;
    }

    /// <summary>Runs every service rule.</summary>
    public void Run()
    {
        var services = _catalog["services"]!.AsArray();
        foreach (var service in services.Select(x => x!.AsObject()))
        {
            foreach (var hub in service["hubs"]!.AsArray())
            {
                _reservedRoutes.Add((string?)service["pattern"], (string)hub!["pattern"]!);
            }
        }

        var ids = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var i = 0; i < services.Count; i++)
        {
            var service = services[i]!.AsObject();
            var path = "/services/" + Ordinal(i);
            var id = (string)service["id"]!;
            if (!ids.TryAdd(id, path))
            {
                Add("duplicate-service-id", path + "/id", $"the service id '{id}' is already used at {ids[id]}");
            }

            CheckService(service, path);
        }

        CheckMountsAgainstPaths();
        CheckGeneratedNames();
    }

    /// <summary>A mount, or the mount plus -ws, must not be a REST path (OT-CAT-070).</summary>
    private void CheckMountsAgainstPaths()
    {
        // the routes of the mounts, and the first path that has each: a route is composed again only for the moment it is compared
        var wanted = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var (mount, _) in _mounts)
        {
            wanted.TryAdd(RouteKey.Fold(mount), null);
            wanted.TryAdd(RouteKey.Fold(mount + "-ws"), null);
        }

        foreach (var route in _composedPaths.Routes)
        {
            var folded = RouteKey.Fold(Compose(route));
            if (wanted.TryGetValue(folded, out var owner) && owner is null)
            {
                wanted[folded] = route.Owner;
            }
        }

        foreach (var (mount, path) in _mounts)
        {
            foreach (var route in new[] { mount, mount + "-ws" })
            {
                if (wanted[RouteKey.Fold(route)] is { } restPath)
                {
                    Add(
                        "duplicate-mount",
                        path + "/mount",
                        $"the route '{CatalogSchema.Quoted(route)}' of the session at '{CatalogSchema.Quoted(mount)}' is also the REST path of {restPath}, compared without regard to case (OT-CAT-070)"
                    );
                }
            }
        }
    }

    /// <summary>The names generators derive (section 10) share one namespace with the type names (OT-CAT-091).</summary>
    private void CheckGeneratedNames()
    {
        var seen = new Dictionary<string, string>(StringComparer.Ordinal);
        // a client name shares its namespace with the simple names of the types, which generated code declares (OT-CAT-091)
        foreach (var name in _types.DeclaredNames)
        {
            seen.TryAdd(QualifiedName.Simple(name).ToLowerInvariant(), $"the type '{name}'");
        }

        foreach (var (name, path) in _clientNames)
        {
            if (!seen.TryAdd(name.ToLowerInvariant(), $"the client generated at {path}"))
            {
                Add(
                    "generated-name-collision",
                    path,
                    $"the generated client name '{name}' is already the name (in any case) of {seen[name.ToLowerInvariant()]} (OT-CAT-091)"
                );
            }
        }
    }

    private static string Join(params string?[] segments) =>
        string.Join('/', segments.Where(s => !string.IsNullOrEmpty(s)));

    private static string Pascal(string id) =>
        string.Concat(id.Split('-').Select(part => char.ToUpperInvariant(part[0]) + part[1..]));

    private static string Ordinal(int index) => index.ToString(CultureInfo.InvariantCulture);

    [GeneratedRegex(
        @"^([A-Za-z0-9][A-Za-z0-9._-]*|\{[a-z][A-Za-z0-9]*\})(/([A-Za-z0-9][A-Za-z0-9._-]*|\{[a-z][A-Za-z0-9]*\}))*\z",
        RegexOptions.CultureInvariant
    )]
    private static partial Regex PathPattern();

    [GeneratedRegex(
        @"^\.?[A-Za-z0-9][A-Za-z0-9._-]*(/\.?[A-Za-z0-9][A-Za-z0-9._-]*)*\z",
        RegexOptions.CultureInvariant
    )]
    private static partial Regex MountPattern();

    private void Add(string code, string path, string message) => _findings.Add(new Finding(code, path, message));

    private void CheckService(JsonObject service, string path)
    {
        var id = (string)service["id"]!;
        var servicePattern = (string?)service["pattern"];
        if (servicePattern is not null && !PathPattern().IsMatch(servicePattern))
        {
            Add(
                "invalid-pattern",
                path + "/pattern",
                $"'{CatalogSchema.Quoted(servicePattern)}' is not a path pattern (OT-CAT-070)"
            );
        }

        var mount = (string?)service["mount"];
        if (mount is not null && !MountPattern().IsMatch(mount))
        {
            Add(
                "invalid-pattern",
                path + "/mount",
                $"'{mount}' is not a relative path of literal segments with no leading or trailing '/' (OT-CAT-070)"
            );
        }

        if (mount is not null)
        {
            foreach (var route in new[] { mount, mount + "-ws" })
            {
                var other = _mounts.FirstOrDefault(m =>
                    RouteKey.Fold(m.Key) == RouteKey.Fold(route) || RouteKey.Fold(m.Key + "-ws") == RouteKey.Fold(route)
                );
                if (other.Key is not null && other.Value != path)
                {
                    Add(
                        "duplicate-mount",
                        path + "/mount",
                        $"the mount '{mount}' collides with the mount '{other.Key}' of {other.Value} on the route '{route}', compared without regard to case: the server cannot route two services to one endpoint (OT-CAT-070)"
                    );
                    break;
                }
            }

            _mounts.TryAdd(mount, path);
        }

        if (_serviceIds.Add(id))
        {
            _clientNames.Add((Pascal(id) + "Client", path + "/id"));
        }
        CheckRolesOrder(service, path);
        var sessionOperations = 0;
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        var operations = service["operations"]!.AsArray();
        for (var j = 0; j < operations.Count; j++)
        {
            CheckStatedRoles(operations[j]!.AsObject(), $"{path}/operations/{Ordinal(j)}", service);
            sessionOperations += CheckOperation(
                operations[j]!.AsObject(),
                $"{path}/operations/{Ordinal(j)}",
                servicePattern,
                null,
                inHub: false,
                names,
                Pascal(id) + "Client",
                inRecordHub: false
            );
        }

        var hubIds = new Dictionary<string, string>(StringComparer.Ordinal);
        var hubs = service["hubs"]!.AsArray();
        for (var h = 0; h < hubs.Count; h++)
        {
            var hub = hubs[h]!.AsObject();
            var hubPath = $"{path}/hubs/{Ordinal(h)}";
            var hubId = (string)hub["id"]!;
            if (hubIds.TryAdd(hubId, hubPath))
            {
                _clientNames.Add((Pascal(hubId) + "HubClient", hubPath + "/id"));
            }
            else
            {
                Add(
                    "duplicate-hub-id",
                    hubPath + "/id",
                    $"the hub id '{CatalogSchema.Quoted(hubId)}' is already used at {hubIds[hubId]}"
                );
            }

            var hubPattern = (string)hub["pattern"]!;
            if (_reservedRoutes.Contains(RouteKey.Fold(Join(servicePattern, hubPattern))))
            {
                Add(
                    "reserved-pattern",
                    hubPath + "/pattern",
                    $"the hub root '{CatalogSchema.Quoted(Join(servicePattern, hubPattern))}' is the route of the client channel of another hub, which is reserved (OT-CAT-061)"
                );
            }

            if (!PathPattern().IsMatch(hubPattern))
            {
                Add(
                    "invalid-pattern",
                    hubPath + "/pattern",
                    $"'{CatalogSchema.Quoted(hubPattern)}' is not a path pattern (OT-CAT-070)"
                );
            }
            else if (
                !_hubRoots.TryAdd(
                    RouteKey.Fold(Join(servicePattern, hubPattern)),
                    new Route(servicePattern, hubPattern, null, hubPath),
                    out var sameRoot
                )
            )
            {
                Add(
                    "duplicate-path",
                    hubPath + "/pattern",
                    $"the hub root '{CatalogSchema.Quoted(Join(servicePattern, hubPattern))}' is the root of {sameRoot.Owner}, compared as a route template and without regard to case: a hub is identified by its root path (OT-CAT-070)"
                );
            }

            CheckRolesOrder(hub, hubPath);
            CheckAnonymousHub(hub, service, hubPath, hubId);
            CheckStatedChannelRoles(hub, service, hubPath, hubId);
            var hubNames = new Dictionary<string, string>(StringComparer.Ordinal);
            var hubOperations = hub["operations"]!.AsArray();
            for (var j = 0; j < hubOperations.Count; j++)
            {
                if (hub["security"] is null)
                {
                    CheckStatedRoles(hubOperations[j]!.AsObject(), $"{hubPath}/operations/{Ordinal(j)}", service);
                }

                sessionOperations += CheckOperation(
                    hubOperations[j]!.AsObject(),
                    $"{hubPath}/operations/{Ordinal(j)}",
                    servicePattern,
                    hubPattern,
                    inHub: true,
                    hubNames,
                    Pascal(hubId) + "HubClient",
                    inRecordHub: hub["record"] is not null
                );
            }

            CheckHubClientNames(hubOperations, hubPath);
            if (hub["record"] is JsonObject record)
            {
                CheckRecord(hub, record, hubPath);
            }
        }

        if (sessionOperations > 0 && mount is null)
        {
            Add(
                "mount-required",
                path,
                $"service '{id}' has {sessionOperations} operation(s) on the session transports and declares no mount (OT-CAT-061)"
            );
        }
    }

    /// <summary>Checks one operation and returns 1 when it is served on the session transports, else 0.</summary>
    private int CheckOperation(
        JsonObject operation,
        string path,
        string? servicePattern,
        string? hubPattern,
        bool inHub,
        Dictionary<string, string> names,
        string clientName,
        bool inRecordHub
    )
    {
        var name = (string)operation["name"]!;
        if (names.TryGetValue(name.ToLowerInvariant(), out var sameName))
        {
            Add(
                sameName == name ? "duplicate-operation-name" : "name-case-collision",
                path + "/name",
                sameName == name
                    ? $"the operation name '{name}' is used twice in one scope"
                    : $"the operation name '{name}' differs from '{sameName}' only in case: both would be one method name in generated code (OT-CAT-010)"
            );
        }
        else
        {
            names[name.ToLowerInvariant()] = name;
        }

        CheckOperationName(name, path + "/name", clientName);
        var pattern = (string)operation["pattern"]!;
        if (pattern.Length > 0 && !PathPattern().IsMatch(pattern))
        {
            Add(
                "invalid-pattern",
                path + "/pattern",
                $"'{CatalogSchema.Quoted(pattern)}' is not a path pattern (OT-CAT-070)"
            );
        }

        var composed = string.Join(
            '/',
            new[] { servicePattern, hubPattern, pattern }.Where(s => !string.IsNullOrEmpty(s))
        );
        CheckComposedPath(composed, new Route(servicePattern, hubPattern, pattern, path));
        if (!inHub && (string)operation["shape"]! == "push")
        {
            Add(
                "push-outside-hub",
                path + "/shape",
                $"'{name}' is a push operation of a service: a push travels on the client channel of a hub, so it is declared in a hub (OT-CAT-061)"
            );
        }

        CheckRolesOrder(operation, path);
        CheckAnonymous(operation, path, name, inRecordHub);
        CheckParameters(operation, path, composed);
        CheckFrames(operation, path);
        CheckProblemsOrder(operation["problems"]!.AsArray(), path + "/problems");
        return CheckTransports(operation, path, inHub, name) ? 1 : 0;
    }

    /// <summary>OT-CAT-063: the statuses of <c>problems</c> are unique, so a set, and ascending.</summary>
    private void CheckProblemsOrder(JsonArray problems, string path)
    {
        for (var k = 1; k < problems.Count; k++)
        {
            if ((int)problems[k]! < (int)problems[k - 1]!)
            {
                Add(
                    "problems-order",
                    path,
                    $"the statuses {(int)problems[k - 1]!} and {(int)problems[k]!} are not in ascending order: the array is a set and has one form (OT-CAT-063)"
                );
                return;
            }
        }
    }

    /// <summary>OT-CAT-121 and 122: when <c>roles</c> is an array on a service, a hub or an operation, the names are unique and ascending.</summary>
    private void CheckRolesOrder(JsonObject element, string path)
    {
        if (element["security"]?["roles"] is not JsonArray roles)
        {
            return;
        }

        for (var k = 1; k < roles.Count; k++)
        {
            if (string.CompareOrdinal((string)roles[k]!, (string)roles[k - 1]!) < 0)
            {
                Add(
                    "roles-order",
                    path + "/security/roles",
                    $"the roles '{(string)roles[k - 1]!}' and '{(string)roles[k]!}' are not in ascending order of their UTF-8 bytes: the array is a set and has one form (OT-CAT-122)"
                );
                return;
            }
        }
    }

    /// <summary>True when the element carries <c>security: { "roles": null }</c>; an absent <c>security</c> is not null, it inherits.</summary>
    internal static bool HasNullRoles(JsonObject element) =>
        element["security"] is JsonObject security
        && security.TryGetPropertyValue("roles", out var roles)
        && roles is null;

    /// <summary>OT-CAT-121: in format 1.1, an operation with no <c>security</c> needs one on its hub or service.</summary>
    private void CheckStatedRoles(JsonObject operation, string path, JsonObject service)
    {
        if (_requiresStatedRoles && operation["security"] is null && service["security"] is null)
        {
            Add(
                "roles-missing",
                path,
                "no roles are stated on the operation, its hub or its service: state an array, or null for anonymous (OT-CAT-121)"
            );
        }
    }

    /// <summary>OT-CAT-121: in format 1.1, the client channel of a hub needs roles stated on the hub or its service.</summary>
    private void CheckStatedChannelRoles(JsonObject hub, JsonObject service, string path, string id)
    {
        if (
            _requiresStatedRoles
            && hub["security"] is null
            && service["security"] is null
            && hub["operations"]!.AsArray().Any(o => (string)o!["shape"]! == "push")
        )
        {
            Add(
                "roles-missing",
                path,
                $"the hub '{CatalogSchema.Quoted(id)}' declares a push operation and states no roles for its client channel, and neither does its service (OT-CAT-121)"
            );
        }
    }

    /// <summary>
    /// OT-CAT-120: a hub whose effective <c>security.roles</c> is <c>null</c>, its own or its service's (format 1.1, the
    /// schema refuses both in 1.0), makes the operations that inherit it anonymous, so it holds no push and is no record hub.
    /// </summary>
    private void CheckAnonymousHub(JsonObject hub, JsonObject service, string path, string id)
    {
        var own = HasNullRoles(hub);
        if (!own && !(hub["security"] is null && HasNullRoles(service)))
        {
            return;
        }

        var marker = own ? path + "/security/roles" : path;
        if (hub["operations"]!.AsArray().Any(o => (string)o!["shape"]! == "push"))
        {
            Add(
                "anonymous-on-push",
                marker,
                $"the hub '{CatalogSchema.Quoted(id)}' declares a push operation: its client channel takes the roles of the hub and is never anonymous (OT-CAT-120)"
            );
        }

        if (hub["record"] is not null)
        {
            Add(
                "anonymous-on-record",
                marker,
                $"the hub '{CatalogSchema.Quoted(id)}' is a record hub: every read and write of a record is judged against the principal of the session, which an anonymous caller has none of (OT-CAT-120)"
            );
        }
    }

    /// <summary>OT-CAT-120: an operation with <c>security.roles</c> set to <c>null</c> is anonymous.</summary>
    private void CheckAnonymous(JsonObject operation, string path, string name, bool inRecordHub)
    {
        if (!HasNullRoles(operation))
        {
            return;
        }

        var marker = path + "/security/roles";
        if ((string)operation["shape"]! == "push")
        {
            Add(
                "anonymous-on-push",
                marker,
                $"'{name}' is a push operation: the server calls it, so no caller of it is anonymous (OT-CAT-120)"
            );
        }

        if (inRecordHub)
        {
            Add(
                "anonymous-on-record",
                marker,
                $"'{name}' is an operation of a record hub: every read and write of a record is judged against the principal of the session, which an anonymous caller has none of (OT-CAT-120)"
            );
        }
    }

    /// <summary>OT-CAT-070: routes are compared as templates, ordinally, and a path that differs only in case is refused.</summary>
    private void CheckComposedPath(string composed, Route route)
    {
        var template = RouteKey.Normalize(composed);
        var folded = RouteKey.Fold(composed);
        var path = route.Owner;
        if (IsReserved(folded))
        {
            Add(
                "reserved-pattern",
                path + "/pattern",
                $"the composed path '{CatalogSchema.Quoted(composed)}' is the route of a hub's client channel or below it: the channel is protocol and a server-to-client call is a push operation, compared without regard to case (OT-CAT-061)"
            );
        }

        if (!_composedPaths.TryAdd(template, route, out var sameTemplate))
        {
            Add(
                "duplicate-path",
                path + "/pattern",
                $"the composed path '{CatalogSchema.Quoted(composed)}' is the route '{CatalogSchema.Quoted(template)}' of {sameTemplate.Owner}: parameter names do not tell routes apart (OT-CAT-070)"
            );
        }
        else if (!_foldedPaths.TryAdd(folded, route, out var sameFolded))
        {
            Add(
                "path-case-collision",
                path + "/pattern",
                $"the composed path '{CatalogSchema.Quoted(composed)}' differs from the route '{CatalogSchema.Quoted(RouteKey.Normalize(Compose(sameFolded)))}' only in case: matching is ordinal, but a server that folds case would take them for one route (OT-CAT-070)"
            );
        }
    }

    /// <summary>True when the route is the client channel of a hub or below it.</summary>
    private bool IsReserved(string folded) => _reservedRoutes.IsAtOrBelow(folded);

    /// <summary>The patterns a route is composed of, strings the catalog holds, and what owns it: a route is never kept as its text.</summary>
    private readonly record struct Route(string? Service, string? Hub, string? Operation, string Owner);

    private static string Compose(Route route) => Join(route.Service, route.Hub, route.Operation);

    /// <summary>
    /// The routes of the client channels of the hubs (<c>service/hub/client</c>, folded). A route is at or below one when a
    /// prefix of it that ends at a segment end is one of them: the prefixes are hashed in one pass over the route, with a
    /// base chosen at random for each instance, and the text of a channel route is composed again only to confirm a
    /// match of the hash, so the work for a route is its length, and no text of a hub is kept.
    /// </summary>
    private sealed class ReservedRoutes
    {
        // a polynomial hash modulo the prime 2^61 - 1 with a random base: two different routes collide with a probability of their
        // length over 2^61 whatever they are (a hash modulo 2^64 collides for every base on some pairs of routes)
        private const ulong PRIME = (1UL << 61) - 1;
        private readonly ulong _multiplier =
            2UL + (BitConverter.ToUInt64(RandomNumberGenerator.GetBytes(8)) % (PRIME - 3));
        private readonly Dictionary<ulong, List<(string? Service, string Hub)>> _byHash = [];

        public void Add(string? service, string hub)
        {
            var hash = Hash(Text(service, hub));
            if (!_byHash.TryGetValue(hash, out var bucket))
            {
                _byHash[hash] = bucket = [];
            }

            bucket.Add((service, hub));
        }

        /// <summary>True when the route is the channel route of a hub, as a whole.</summary>
        public bool Contains(string folded) => Matches(Hash(folded), folded);

        /// <summary>True when the route is a channel route, or one below it.</summary>
        public bool IsAtOrBelow(string folded)
        {
            ulong hash = 0;
            for (var i = 0; i < folded.Length; i++)
            {
                hash = Step(hash, folded[i]);
                if (
                    (i + 1 == folded.Length || folded[i + 1] == '/')
                    && _byHash.ContainsKey(hash)
                    && Matches(hash, folded.AsSpan(0, i + 1))
                )
                {
                    return true;
                }
            }

            return false;
        }

        private ulong Step(ulong hash, char c) => (ulong)((((UInt128)hash * _multiplier) + (c + 1UL)) % PRIME);

        private ulong Hash(string text)
        {
            ulong hash = 0;
            foreach (var c in text)
            {
                hash = Step(hash, c);
            }

            return hash;
        }

        private bool Matches(ulong hash, ReadOnlySpan<char> text)
        {
            if (_byHash.TryGetValue(hash, out var bucket))
            {
                foreach (var (service, hub) in bucket)
                {
                    if (text.SequenceEqual(Text(service, hub)))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static string Text(string? service, string hub) => RouteKey.Fold(Join(service, hub, "client"));
    }

    /// <summary>
    /// Routes found by the text they compose. The text of a route is as long as its three patterns together (24,578
    /// characters at the most), and a catalog of 200,000 operations under a service and a hub of 8,192 characters would
    /// hold 13 GB of it: a table keeps the hash of the text and the patterns, and composes the text again to compare two
    /// routes of one hash.
    /// </summary>
    private sealed class RouteTable(Func<Route, string> text)
    {
        private readonly List<Route> _routes = [];
        private readonly Dictionary<int, List<int>> _byHash = [];

        /// <summary>The routes added, in the order they were added.</summary>
        public IReadOnlyList<Route> Routes => _routes;

        /// <summary>Adds the route, or gives the route that has the text already.</summary>
        public bool TryAdd(string key, Route route, out Route existing)
        {
            var at = Find(key);
            if (at >= 0)
            {
                existing = _routes[at];
                return false;
            }

            existing = default;
            _routes.Add(route);
            if (!_byHash.TryGetValue(key.GetHashCode(StringComparison.Ordinal), out var bucket))
            {
                _byHash[key.GetHashCode(StringComparison.Ordinal)] = bucket = [];
            }

            bucket.Add(_routes.Count - 1);
            return true;
        }

        private int Find(string key)
        {
            if (_byHash.TryGetValue(key.GetHashCode(StringComparison.Ordinal), out var bucket))
            {
                foreach (var at in bucket)
                {
                    if (string.Equals(text(_routes[at]), key, StringComparison.Ordinal))
                    {
                        return at;
                    }
                }
            }

            return -1;
        }
    }

    /// <summary>OT-CAT-092 and 093: an operation name becomes a method of the generated client.</summary>
    private void CheckOperationName(string name, string path, string clientName)
    {
        var lowered = char.ToLowerInvariant(name[0]) + name[1..];
        if (!_types.EscapesDartIdentifiers && TypeRules.DartReservedWords.Contains(lowered))
        {
            Add(
                "reserved-word",
                path,
                $"the operation name '{name}' is, with its first letter lowered, a reserved word of Dart: the generated method would not compile (OT-CAT-093)"
            );
        }
        else if (!_types.EscapesDartIdentifiers && TypeRules.DartCoreTypeIdentifiers.Contains(lowered))
        {
            Add(
                "reserved-word",
                path,
                $"the operation name '{name}' is, with its first letter lowered, the name of a core type of Dart, which a method of that name hides inside the generated client (OT-CAT-093)"
            );
        }
        else if (TypeRules.ReservedMemberNames.Contains(lowered))
        {
            Add(
                "reserved-member-name",
                path,
                $"the operation name '{name}' is a member that C# or Dart defines on every object: the generated client method would clash with it (OT-CAT-092)"
            );
        }
        else if (name == clientName)
        {
            Add(
                "member-named-as-its-type",
                path,
                $"the operation name '{name}' is the name of its generated client: a C# method cannot have the name of its class (CS0542) (OT-CAT-092)"
            );
        }
        else if (lowered == SESSION_MEMBER)
        {
            Add(
                "generated-name-collision",
                path,
                $"the operation name '{name}' is, with its first letter lowered, the field '{SESSION_MEMBER}' that a generated Dart client holds (OT-CAT-095)"
            );
        }
    }

    /// <summary>
    /// OT-CAT-095: the client of a hub that has a <c>push</c> operation adds the method that opens the client
    /// channel, and an operation of the hub must not have its name.
    /// </summary>
    private void CheckHubClientNames(JsonArray operations, string hubPath)
    {
        if (!operations.Any(o => (string)o!["shape"]! == "push"))
        {
            return;
        }

        for (var j = 0; j < operations.Count; j++)
        {
            var operation = operations[j]!;
            if ((string)operation["shape"]! != "push" && (string)operation["name"]! == OPEN_CHANNEL_OPERATION)
            {
                Add(
                    "generated-name-collision",
                    $"{hubPath}/operations/{Ordinal(j)}/name",
                    $"the operation name '{OPEN_CHANNEL_OPERATION}' is the method that a generated client of a hub with a push opens the client channel with (OT-CAT-095)"
                );
            }
        }
    }

    private void CheckParameters(JsonObject operation, string path, string composed)
    {
        var upload = (string)operation["shape"]! == "file-upload";
        var braces = RouteKey.Names(composed).ToList();
        var parameters = operation["parameters"]!.AsArray();
        var names = parameters.Select(p => (string)p!["name"]!).ToList();
        if (braces.Distinct(StringComparer.Ordinal).Count() != braces.Count)
        {
            Add(
                "duplicate-path-parameter",
                path + "/parameters",
                $"the path '{CatalogSchema.Quoted(composed)}' names a parameter twice: a generated method would have two parameters of one name (OT-CAT-062)"
            );
        }
        else if (!braces.SequenceEqual(names, StringComparer.Ordinal))
        {
            Add(
                "path-parameter-mismatch",
                path + "/parameters",
                $"the path '{CatalogSchema.Quoted(composed)}' has the braces [{CatalogSchema.Quoted(string.Join(", ", braces))}] and the parameters are [{CatalogSchema.Quoted(string.Join(", ", names))}]: they must match in order (OT-CAT-062)"
            );
        }

        for (var k = 0; k < parameters.Count; k++)
        {
            if (upload && names[k] is "file" or "files")
            {
                Add(
                    "reserved-parameter-name",
                    $"{path}/parameters/{Ordinal(k)}/name",
                    $"the path parameter '{names[k]}' is the parameter that a generated method of a file-upload adds for its files (OT-CAT-095)"
                );
            }
            else if (GeneratedParameters.Contains(names[k]))
            {
                Add(
                    "reserved-parameter-name",
                    $"{path}/parameters/{Ordinal(k)}/name",
                    $"the path parameter '{names[k]}' is a parameter that every generated method of an operation adds itself: the method would have two parameters of one name (OT-CAT-095)"
                );
            }
            else if (!_types.EscapesDartIdentifiers && TypeRules.DartReservedWords.Contains(names[k]))
            {
                Add(
                    "reserved-word",
                    $"{path}/parameters/{Ordinal(k)}/name",
                    $"the path parameter '{names[k]}' is a reserved word of Dart (OT-CAT-093)"
                );
            }
            else if (!_types.EscapesDartIdentifiers && TypeRules.DartCoreTypeIdentifiers.Contains(names[k]))
            {
                Add(
                    "reserved-word",
                    $"{path}/parameters/{Ordinal(k)}/name",
                    $"the path parameter '{names[k]}' has the name of a core type of Dart, which a parameter of that name hides inside the generated method (OT-CAT-093)"
                );
            }

            var typePath = $"{path}/parameters/{Ordinal(k)}/type";
            var expression = _types.CheckExpression((string)parameters[k]!["type"]!, typePath, _noParameters);
            if (expression is null)
            {
                continue;
            }

            var allowed = expression switch
            {
                KindExpr kind => TypeExpressions.PathKinds.Contains(kind.Kind),
                NamedExpr { Args.Count: 0 } named => _types.IsEnum(named.Name),
                _ => false,
            };
            if (!allowed)
            {
                Add(
                    "invalid-parameter-type",
                    typePath,
                    $"'{expression.Text}' has no canonical text in a URL path: use an integer kind, boolean, string, uuid, date, time, datetime or an enum (OT-CAT-062)"
                );
            }
        }
    }

    private void CheckFrames(JsonObject operation, string path)
    {
        var shape = (string)operation["shape"]!;
        var method = (string?)operation["method"];
        var request = (string?)operation["request"];
        var unary = shape == "unary";
        var rest = operation["transports"]!.AsArray().Any(t => (string)t! == "rest");
        if (rest && method is null)
        {
            Add("invalid-method", path, "an operation that lists rest has the HTTP method of its route (OT-CAT-060)");
        }
        else if (!rest && method is not null)
        {
            Add(
                "invalid-method",
                path + "/method",
                $"'{method}' is the HTTP method of a REST route, and the operation lists no rest, so it has none: one operation has one spelling (OT-CAT-060)"
            );
        }

        if (rest && shape == "file-download" && method is "DELETE" or "PATCH")
        {
            Add(
                "invalid-method",
                path + "/method",
                $"a file-download listed on rest uses GET or POST, not {method} (OT-CAT-065)"
            );
        }

        if (rest && shape == "file-upload" && method is "GET" or "DELETE" or "PATCH")
        {
            Add(
                "invalid-method",
                path + "/method",
                $"a file-upload listed on rest uses POST, not {method} (OT-CAT-066)"
            );
        }

        if (rest && shape == "file-download" && method == "GET" && request is not null)
        {
            Add("request-not-allowed", path + "/request", "a GET has no body, so it has no request (OT-CAT-065)");
        }

        if (rest && shape is "server-stream" or "client-stream" && method is "GET" or "DELETE")
        {
            Add(
                "invalid-method",
                path + "/method",
                $"a {shape} operation listed on rest carries a request, and {method} has no body: it uses POST or PATCH (OT-CAT-060)"
            );
        }

        if (rest && unary && method is "GET" or "DELETE" && request is not null)
        {
            Add(
                "request-not-allowed",
                path + "/request",
                $"a unary {method} has no body, so it has no request (OT-CAT-060)"
            );
        }

        if (shape == "push" && request is not null)
        {
            Add(
                "request-not-allowed",
                path + "/request",
                "a push has no request: the server sends the response and the client sends nothing per call (OT-CAT-060)"
            );
        }

        var file = shape is "file-download" or "file-upload";
        if (shape == "file-download" && rest && method == "POST" && request is null)
        {
            Add("request-required", path, "a file-download on POST needs a request body type (OT-CAT-065)");
        }

        if (request is null && shape != "push" && !file && (!unary || (rest && method is "POST" or "PATCH")))
        {
            Add(
                "request-required",
                path,
                unary
                    ? $"a unary {method} needs a request body type (OT-CAT-060)"
                    : $"a {shape} operation needs the frame type the client sends (OT-CAT-060)"
            );
        }

        if (request is not null)
        {
            CheckNotNullable(_types.CheckExpression(request, path + "/request", _noParameters), path + "/request");
        }

        // only a file-download has no response (the schema holds that)
        if ((string?)operation["response"] is { } response)
        {
            CheckNotNullable(_types.CheckExpression(response, path + "/response", _noParameters), path + "/response");
        }

        if (operation["file"] is JsonObject transfer)
        {
            CheckFile(transfer, shape, path + "/file");
        }
    }

    /// <summary>
    /// OT-CAT-067 and 068: the order of the media types, the media types that a download never has and the limits of a
    /// file transfer. The limits are compared as integers of any size: a byte limit reaches the largest int64.
    /// </summary>
    private void CheckFile(JsonObject file, string shape, string path)
    {
        var mediaTypes = file["mediaTypes"]!.AsArray().Select(t => (string)t!).ToList();
        for (var k = 1; k < mediaTypes.Count; k++)
        {
            if (string.CompareOrdinal(mediaTypes[k], mediaTypes[k - 1]) < 0)
            {
                Add(
                    "media-types-order",
                    path + "/mediaTypes",
                    $"the media types '{CatalogSchema.Quoted(mediaTypes[k - 1])}' and '{CatalogSchema.Quoted(mediaTypes[k])}' are not in ascending order of their UTF-8 bytes (OT-CAT-067)"
                );
                break;
            }
        }

        if (shape == "file-download")
        {
            for (var k = 0; k < mediaTypes.Count; k++)
            {
                if (IsActiveMediaType(mediaTypes[k]))
                {
                    Add(
                        "active-media-type",
                        $"{path}/mediaTypes/{Ordinal(k)}",
                        $"'{CatalogSchema.Quoted(mediaTypes[k])}' is a media type that a browser can run, so a file-download never has it (OT-CAT-067)"
                    );
                }
            }

            return;
        }

        if (Integer(file["maxTotalBytes"]!) < Integer(file["maxFileBytes"]!))
        {
            Add(
                "file-limit-range",
                path + "/maxTotalBytes",
                "maxTotalBytes is below maxFileBytes, so a file at the file limit could never be sent (OT-CAT-068)"
            );
        }

        var minFiles = file["minFiles"] is { } min ? Integer(min) : BigInteger.One;
        var maxFiles = file["maxFiles"] is { } max ? Integer(max) : BigInteger.One;
        if (maxFiles < minFiles)
        {
            Add("file-count-range", path, "maxFiles is below minFiles, each 1 when absent (OT-CAT-068)");
        }
    }

    private static BigInteger Integer(JsonNode node) =>
        BigInteger.Parse(node.ToJsonString(), CultureInfo.InvariantCulture);

    private static bool IsActiveMediaType(string mediaType) =>
        mediaType
            is "text/html"
                or "application/xhtml+xml"
                or "image/svg+xml"
                or "application/xml"
                or "text/xml"
                or "text/xsl"
                or "multipart/x-mixed-replace"
                or "application/ecmascript"
                or "application/javascript"
                or "application/x-ecmascript"
                or "application/x-javascript"
                or "text/ecmascript"
                or "text/javascript"
                or "text/javascript1.0"
                or "text/javascript1.1"
                or "text/javascript1.2"
                or "text/javascript1.3"
                or "text/javascript1.4"
                or "text/javascript1.5"
                or "text/jscript"
                or "text/livescript"
                or "text/x-ecmascript"
                or "text/x-javascript"
        || mediaType.EndsWith("+xml", StringComparison.Ordinal);

    /// <summary>OT-CAT-064: the body of an operation and the frame of a stream is never null.</summary>
    private void CheckNotNullable(TypeExpr? expression, string path)
    {
        if (expression is NullableExpr)
        {
            Add(
                "nullable-operation-type",
                path,
                $"'{expression.Text}' is a nullable: the request and the response of an operation, and the frames of a stream, are never null (OT-CAT-064)"
            );
        }
    }

    private bool CheckTransports(JsonObject operation, string path, bool inHub, string name)
    {
        var shape = (string)operation["shape"]!;
        var transports = operation["transports"]!.AsArray().Select(t => (string)t!).ToArray();
        var text = $"[{string.Join(", ", transports)}]";
        var session = transports.Contains("websocket", StringComparer.Ordinal);
        if (!TransportSets.Any(set => set.SequenceEqual(transports, StringComparer.Ordinal)))
        {
            Add(
                "invalid-transports",
                path + "/transports",
                $"'{name}' lists {text}: the list is [rest], [rest, websocket, webtransport] or [websocket, webtransport], in this order (OT-CAT-061)"
            );
            return session;
        }

        var rest = transports.Contains("rest", StringComparer.Ordinal);
        if (shape is "duplex" or "push")
        {
            if (rest || !session)
            {
                Add(
                    "invalid-transports",
                    path + "/transports",
                    $"'{name}' is a {shape} operation: it is served on the session pair only and is not projected to REST, it lists {text} (OT-CAT-061)"
                );
            }
        }
        else if (!rest && !inHub)
        {
            Add(
                "invalid-transports",
                path + "/transports",
                $"'{name}' is a {shape} operation outside a hub: every client-initiated non-duplex operation outside a hub is also exposed as REST (design lock D1), it lists {text} (OT-CAT-061)"
            );
        }

        if (inHub && !session)
        {
            Add(
                "invalid-transports",
                path + "/transports",
                $"'{name}' is in a hub: a hub lives for its session connection, so its operations are on the session pair, it lists {text} (OT-CAT-061)"
            );
        }

        return session;
    }

    private void CheckRecord(JsonObject hub, JsonObject record, string hubPath)
    {
        var typeName = (string)record["type"]!;
        var patchName = (string)record["patch"]!;
        var recordType = _types.FindObject(typeName);
        if (recordType is null)
        {
            Add(
                "unknown-type",
                hubPath + "/record/type",
                $"the record type '{typeName}' is not a declared object type"
            );
        }
        else if (recordType.Abstract || recordType.Parameters.Count > 0)
        {
            Add(
                "invalid-record-type",
                hubPath + "/record/type",
                $"the record type '{typeName}' must be a concrete, non-generic object type (OT-CAT-080)"
            );
        }
        else if (LacksUuidId(recordType))
        {
            Add(
                "invalid-record-type",
                hubPath + "/record/type",
                $"the root ancestor of the record type '{typeName}' declares no member 'id' of type uuid (OT-CAT-080)"
            );
        }

        var patchType = _types.FindObject(patchName);
        if (patchType is null)
        {
            Add(
                "unknown-type",
                hubPath + "/record/patch",
                $"the patch type '{patchName}' is not a declared object type"
            );
        }
        else if (patchType.Abstract || patchType.Parameters.Count > 0)
        {
            Add(
                "invalid-record-type",
                hubPath + "/record/patch",
                $"the patch type '{patchName}' must be a concrete, non-generic object type (OT-CAT-080)"
            );
        }

        if (patchName == typeName)
        {
            Add(
                "invalid-record-type",
                hubPath + "/record/patch",
                $"the patch type '{patchName}' is the record type: a partial update is its own type, never a partly filled record (design lock D19, OT-CAT-080)"
            );
        }

        var open = hub["operations"]!
            .AsArray()
            .FirstOrDefault(o => (string)o!["name"]! == "Open" && (string)o["shape"]! == "duplex");
        if (open is not null)
        {
            CheckOpen(
                open.AsObject(),
                hubPath + "/operations/" + Ordinal(hub["operations"]!.AsArray().IndexOf(open)),
                typeName,
                patchName
            );
        }
        else
        {
            Add(
                "record-operation-missing",
                hubPath + "/operations",
                $"the record hub '{(string)hub["id"]!}' has no operation named Open of shape duplex (OT-CAT-080)"
            );
        }
    }

    // whether the root of a chain declares a member id of type uuid, found once for each root: many record hubs name types of one chain
    private readonly Dictionary<ObjectDecl, bool> _rootsWithUuidId = [with(ReferenceEqualityComparer.Instance)];

    /// <summary>True when the root of the record type is known and declares no member id of type uuid.</summary>
    private bool LacksUuidId(ObjectDecl recordType)
    {
        if (_types.RootOf(recordType) is not { } root)
        {
            return false;
        }

        if (!_rootsWithUuidId.TryGetValue(root, out var declares))
        {
            _rootsWithUuidId[root] = declares = root.Members.Any(m => m.Name == "id" && m.Type == "uuid");
        }

        return !declares;
    }

    /// <summary>OT-CAT-080: Open takes one id parameter of type uuid, receives the patch and answers the record.</summary>
    private void CheckOpen(JsonObject open, string path, string typeName, string patchName)
    {
        var parameters = open["parameters"]!.AsArray();
        if (
            parameters.Count != 1
            || (string)parameters[0]!["name"]! != "id"
            || (string)parameters[0]!["type"]! != "uuid"
        )
        {
            Add(
                "invalid-record-operation",
                path + "/parameters",
                "Open takes exactly one path parameter, id of type uuid (OT-CAT-080)"
            );
        }

        if (!Carries((string?)open["request"], patchName))
        {
            Add(
                "invalid-record-operation",
                path + "/request",
                $"the request of Open is the patch type '{patchName}' or a union with a case of that type (design lock D19, OT-CAT-080)"
            );
        }

        if (!Carries((string?)open["response"], typeName))
        {
            Add(
                "invalid-record-operation",
                path + "/response",
                $"the response of Open is the record type '{typeName}' or a union with a case of that type (OT-CAT-080)"
            );
        }
    }

    /// <summary>True when the expression is the type, or a union with a case of the type.</summary>
    private bool Carries(string? expression, string typeName) =>
        expression == typeName || (expression is not null && _types.CaseTypesOf(expression).Contains(typeName));
}
