// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
namespace OpenTransport.Validation.Tests;

/// <summary>
/// <see cref="RouteTrie"/> against the texts it stands for, and <see cref="TextHead"/> against the text it is the head of.
/// </summary>
internal sealed class RouteTrieTests
{
    private static readonly string[] Parts =
    [
        "",
        "a",
        "a/",
        "/a",
        "a//b",
        "ab",
        "abc",
        "b",
        "client",
        "clients",
        "a/client",
        "client/b",
        "{}",
    ];

    private static readonly string[] ReservedRoutes = ["client", "a/client", "a/client/client", "ab/b/client"];

    /// <summary>Every split of a route into three parts, with the text the parts compose.</summary>
    private static IEnumerable<(string Service, string Hub, string Operation, string Text)> Routes() =>
        from service in Parts
        from hub in Parts
        from operation in Parts
        select (service, hub, operation, Composed(service, hub, operation));

    private static string Composed(params string[] parts) => string.Join('/', parts.Where(p => p.Length > 0));

    [Test]
    public async Task TwoRoutesHaveOneNodeExactlyWhenTheirTextsAreEqual()
    {
        var trie = new RouteTrie();
        var nodes = new Dictionary<string, int>(StringComparer.Ordinal);
        var moved = new List<string>();
        // the second round adds nothing: a node that a later split had moved would be another one
        for (var round = 0; round < 2; round++)
        {
            foreach (var (service, hub, operation, text) in Routes())
            {
                var node = trie.Append(trie.Append(trie.Append(default, service), hub), operation).Node;
                if (!nodes.TryAdd(text, node) && nodes[text] != node)
                {
                    moved.Add(text);
                }
            }
        }

        await Assert.That(string.Join("\n", moved)).IsEqualTo(string.Empty);
        await Assert.That(nodes.Values.Distinct().Count()).IsEqualTo(nodes.Count);
    }

    [Test]
    public async Task ARouteIsReservedExactlyWhenAPrefixOfItThatEndsASegmentIsAReservedRoute()
    {
        var trie = new RouteTrie();
        foreach (var reserved in ReservedRoutes)
        {
            trie.Reserve(trie.Append(default, reserved));
        }

        var wrong = new List<string>();
        foreach (var (service, hub, operation, text) in Routes())
        {
            var route = trie.Append(trie.Append(trie.Append(default, service), hub), operation);
            var isReserved = ReservedRoutes.Contains(text, StringComparer.Ordinal);
            var isBelow = ReservedRoutes.Any(r => text.StartsWith(r + "/", StringComparison.Ordinal));
            if (trie.IsReserved(route) != isReserved || route.IsAtOrBelowReserved != (isReserved || isBelow))
            {
                wrong.Add($"{service}|{hub}|{operation}");
            }
        }

        await Assert.That(string.Join("\n", wrong)).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task AHeadJoinedFromPartsIsQuotedAsTheWholeTextIs()
    {
        // each length puts the surrogate pair, the separator or the end of a part at another place around the cut at 64
        var wrong = new List<string>();
        for (var length = 0; length <= 70; length++)
        {
            var first = new string('a', length);
            foreach (var second in Parts.Append("\ud83d\ude00tail").Append(new string('b', 200)))
            {
                var head = TextHead.Empty.Append("/", first).Append("/", second).Append("/", "end");
                if (head.Quoted != CatalogSchema.Quoted(Composed(first, second, "end")))
                {
                    wrong.Add($"{first}|{second}");
                }
            }
        }

        await Assert.That(string.Join("\n", wrong)).IsEqualTo(string.Empty);
    }
}
