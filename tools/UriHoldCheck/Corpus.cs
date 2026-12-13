// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using VectorGen;

namespace UriHoldCheck;

/// <summary>Texts of the grammar of number-text.md section 9 (the reference parser <see cref="UriText"/> decides what is one).</summary>
internal static class Corpus
{
    /// <summary>Scheme names the platforms parse specially (the .NET registered parsers and the names the reviews found).</summary>
    private static readonly string[] SpecialSchemes =
    [
        "http",
        "https",
        "ftp",
        "file",
        "gopher",
        "ldap",
        "news",
        "nntp",
        "telnet",
        "mailto",
        "net.tcp",
        "net.pipe",
        "vsmacros",
        "ws",
        "wss",
        "uuid",
        "urn",
        "data",
        "about",
        "javascript",
        "blob",
        "jar",
        "resource",
        "view-source",
    ];

    private static readonly string[] Hosts =
    [
        "h",
        "example.com",
        "a-b.c",
        "a.b.c.d",
        "EXAMPLE.COM",
        "xn--bcher-kva.example",
        "1.2.3.4",
        "127.1",
        "0x7f.1",
        "4294967296",
        "a.1",
        "0",
        "999.999.999.999",
        "localhost",
        "[::1]",
        "[::]",
        "[2001:db8::1]",
        "[::ffff:192.0.2.1]",
        "[1:2:3:4:5:6:7:8]",
        "[1:2:3:4:5:6:1.2.3.4]",
        "[ABCD:EF01::2345]",
        "[1:2:3:4:5:6:7::]",
        "[::1:2:3:4:5:6:7]",
    ];

    /// <summary>The longest hostname (253 bytes) and the longest label (63 bytes).</summary>
    private static readonly string[] LongHosts =
    [
        string.Join(
            '.',
            new string('a', 63),
            new string('b', 63),
            new string('c', 63),
            new string('d', 61)
        ),
        new string('a', 63) + ".example",
        new string('9', 63),
    ];

    private static readonly string[] Ports =
    [
        "",
        ":",
        ":0",
        ":1",
        ":80",
        ":443",
        ":65535",
        ":00080",
    ];

    private static readonly string[] Tails =
    [
        "",
        "/",
        "/p",
        "/a/b?q=1#f",
        "//x",
        "?q",
        "#f",
        "/%2e%2e/x",
        "/a%20b",
        "/?",
        "/#",
        "/:@",
    ];

    /// <summary>The scheme names to test: the IANA list, the special names, and the shapes (lengths 2 and 64).</summary>
    public static IReadOnlyList<string> SchemeNames(string root)
    {
        var path = Path.Combine(root, "tools", "UriHoldCheck", "iana-uri-schemes.txt");
        var names = File.ReadAllLines(path)
            .Where(l => l.Length > 0 && l[0] != '#')
            .Concat(SpecialSchemes)
            .Concat(["ab", new string('a', 64), new string('z', 2), "a1", "a+b", "a-b", "a.b"])
            .Concat(SpecialSchemes.Select(n => n.ToUpperInvariant()))
            .Concat(SpecialSchemes.Select(n => char.ToUpperInvariant(n[0]) + n[1..]))
            .Distinct(StringComparer.Ordinal)
            .ToList();
        return names;
    }

    /// <summary>
    /// Every scheme name with every combination of host, port and tail (some of the combinations), then random texts up
    /// to <paramref name="count"/>; every text is of the grammar. Deterministic for a seed.
    /// </summary>
    public static List<string> Build(string root, int count, int seed)
    {
        var random = new Prng(seed);
        var texts = new HashSet<string>(StringComparer.Ordinal);
        var names = SchemeNames(root);
        foreach (var name in names)
        {
            foreach (var host in Hosts.Concat(LongHosts))
            {
                foreach (var port in Ports)
                {
                    Add(texts, name + "://" + host + port + Tails[random.Next(Tails.Length)]);
                }
            }
        }

        while (texts.Count < count)
        {
            var scheme =
                random.Next(3) == 0 ? RandomScheme(random) : names[random.Next(names.Count)];
            Add(
                texts,
                scheme + "://" + RandomHost(random) + RandomPort(random) + RandomTail(random)
            );
        }

        return [.. texts.Order(StringComparer.Ordinal)];
    }

    private static void Add(HashSet<string> texts, string text)
    {
        if (UriText.IsUri(text))
        {
            texts.Add(text);
        }
    }

    private static string Pick(Prng random, string alphabet, int min, int max)
    {
        var length = random.Next(min, max + 1);
        return string.Create(
            length,
            (random, alphabet),
            static (span, state) =>
            {
                for (var i = 0; i < span.Length; i++)
                {
                    span[i] = state.alphabet[state.random.Next(state.alphabet.Length)];
                }
            }
        );
    }

    private static string RandomScheme(Prng random)
    {
        var first = Pick(random, "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ", 1, 1);
        var length = random.Next(8) == 0 ? random.Next(1, 63) : random.Next(1, 8);
        return first
            + Pick(
                random,
                "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789+-.",
                length,
                length
            );
    }

    private static string RandomLabel(Prng random)
    {
        var length = random.Next(20) == 0 ? random.Next(1, 63) : random.Next(1, 8);
        var label = Pick(
            random,
            "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789-",
            length,
            length
        );
        return label.Trim('-') is { Length: > 0 } trimmed ? trimmed : "h";
    }

    private static string RandomHost(Prng random)
    {
        var kind = random.Next(10);
        if (kind < 2)
        {
            return "[" + Hosts[random.Next(14, Hosts.Length)].Trim('[', ']') + "]";
        }

        if (kind < 4)
        {
            return string.Join(
                '.',
                Enumerable
                    .Range(0, random.Next(1, 5))
                    .Select(_ =>
                        random
                            .Next(0, 1000000)
                            .ToString(System.Globalization.CultureInfo.InvariantCulture)
                    )
            );
        }

        if (kind == 4)
        {
            return string.Join('.', Enumerable.Range(0, random.Next(30, 60)).Select(_ => "a"));
        }

        return string.Join(
            '.',
            Enumerable.Range(0, random.Next(1, 5)).Select(_ => RandomLabel(random))
        );
    }

    private static string RandomPort(Prng random)
    {
        var kind = random.Next(10);
        return kind switch
        {
            < 5 => string.Empty,
            5 => ":",
            6 => ":"
                + new string('0', random.Next(1, 4000))
                + random.Next(0, 65536).ToString(System.Globalization.CultureInfo.InvariantCulture),
            _ => ":"
                + random.Next(0, 65536).ToString(System.Globalization.CultureInfo.InvariantCulture),
        };
    }

    private static string RandomTail(Prng random)
    {
        var tail = new System.Text.StringBuilder();
        for (var i = random.Next(4); i > 0; i--)
        {
            tail.Append('/').Append(Pick(random, "abcXYZ019-._~!$&'()*+,;=:@", 0, 6));
            if (random.Next(8) == 0)
            {
                tail.Append("%2e%2E%00%0d%0a".AsSpan(random.Next(0, 5) * 3, 3));
            }
        }

        if (random.Next(3) == 0)
        {
            tail.Append('?').Append(Pick(random, "abc019-._~!$&'()*+,;=:@/?", 0, 8));
        }

        if (random.Next(3) == 0)
        {
            tail.Append('#').Append(Pick(random, "abc019-._~!$&'()*+,;=:@/?", 0, 8));
        }

        return tail.ToString();
    }
}

/// <summary>A small deterministic generator (SplitMix64), so a seed gives the same corpus on every machine and runtime.</summary>
internal sealed class Prng(int seed)
{
    private ulong _state = (ulong)(uint)seed;

    private ulong NextBits()
    {
        _state += 0x9E3779B97F4A7C15UL;
        var z = _state;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }

    /// <summary>A value in [0, max).</summary>
    public int Next(int max) => (int)(NextBits() % (ulong)max);

    /// <summary>A value in [min, max).</summary>
    public int Next(int min, int max) => min + Next(max - min);
}
