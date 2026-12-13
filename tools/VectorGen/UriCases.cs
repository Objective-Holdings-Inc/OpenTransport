// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Collections.Generic;
using static VectorGen.Builder;

namespace VectorGen;

/// <summary>wire.json: the <c>uri</c> kind (OT-WIRE-420 to 422, number-text.md section 9).</summary>
internal static class UriCases
{
    private const string LIMIT_PREFIX = "https://example.com/";

    public static void Add(Builder b, List<Case> cases)
    {
        Goldens(b, cases);
        Slots(b, cases);
        MessagePackRefusals(b, cases);
        TypeRefusals(b, cases);
        GrammarRefusals(b, cases);
        Limits(b, cases);
        WriteRefusals(b, cases);
    }

    private static VText T(string text) => new(text);

    /// <summary>The MessagePack bytes of a str with the shortest header (up to 65,535 bytes).</summary>
    private static string Mp(string text)
    {
        var bytes = Utf8.Strict.GetBytes(text);
        var header = bytes.Length switch
        {
            <= 31 => Hex.Encode([(byte)(0xa0 | bytes.Length)]),
            <= 255 => "d9"
                + bytes.Length.ToString("x2", System.Globalization.CultureInfo.InvariantCulture),
            _ => "da"
                + bytes.Length.ToString("x4", System.Globalization.CultureInfo.InvariantCulture),
        };
        return header + Hex.Encode(bytes);
    }

    private static string Json(string text) => "\"" + text + "\"";

    private static void Goldens(Builder b, List<Case> cases)
    {
        var rules = R("OT-WIRE-420");
        cases.Add(
            b.Golden(
                "uri",
                "scheme-and-path",
                T("https://example.com/a/b"),
                R("OT-WIRE-001", "OT-WIRE-420")
            )
        );
        (string Name, string Text)[] golden =
        [
            ("query-and-fragment", "https://example.com/search?q=a%20b&lang=en#results"),
            ("no-path-no-slash-added", "https://example.com"),
            ("empty-path-with-query", "https://example.com?x=1"),
            ("ssh-with-a-port", "ssh://example.com:22/repo.git"),
            ("ipv6-host-and-port", "http://[2001:db8::1]:8080/p"),
            ("ipv6-with-ipv4-tail", "http://[::ffff:192.0.2.1]/"),
            ("ipv6-unspecified", "http://[::]/"),
            ("ipv6-seven-groups-then-compression", "http://[1:2:3:4:5:6:7::]/"),
            ("ipv6-compression-then-seven-groups", "http://[::1:2:3:4:5:6:7]/"),
            ("websocket-ipv6", "ws://[::1]:1/"),
            ("port-zero", "http://example.com:0/"),
            ("port-maximum", "http://example.com:65535/"),
            ("port-with-leading-zeros", "http://example.com:0000065535/"),
            ("dot-segments-kept", "http://example.com/a/./b/../c"),
            ("scheme-and-host-case-kept", "HTTP://EXAMPLE.com/Path"),
            ("scheme-with-plus-minus-dot-digit", "a1+b-c.d://example.com/"),
            ("scheme-of-64-characters", new string('a', 64) + "://example.com/"),
            ("scheme-starts-with-mailto", "mailtos://example.com/"),
            ("scheme-starts-with-news", "newsgroup://example.com/g"),
            ("scheme-starts-with-uuid", "uuids://example.com"),
            ("scheme-starts-with-vsmacros", "vsmacrosx://example.com:1/"),
            ("scheme-contains-file", "myfile://example.com/"),
            ("scheme-starts-with-file", "files://example.com/"),
            ("percent-hex-lowercase-kept", "https://example.com/%7e"),
            ("percent-hex-uppercase-kept", "https://example.com/%7E"),
            ("percent-encoded-unreserved-kept", "https://example.com/%41"),
            ("percent-encoded-non-ascii", "https://example.com/%C3%A9"),
            ("empty-path-fragment-only", "https://example.com#top"),
            (
                "query-and-fragment-characters",
                "https://example.com/?!$&'()*+,;=:@/?#!$&'()*+,;=:@/?"
            ),
            ("hostname-with-hyphens-and-digits", "https://a-b.c-1.example/"),
            ("hostname-single-label", "http://localhost/"),
            ("punycode-hostname", "https://xn--bcher-kva.example/"),
            ("minimal", "ab://b"),
            ("ipv6-eight-groups", "http://[1:2:3:4:5:6:7:8]/"),
            ("ipv6-six-groups-and-an-ipv4-tail", "http://[1:2:3:4:5:6:1.2.3.4]/"),
            ("ipv6-uppercase-hex", "http://[ABCD:EF01::2345]/"),
            ("empty-query", "http://example.com/?"),
            ("empty-fragment", "http://example.com/#"),
            ("scheme-starts-with-data", "database://example.com/"),
            ("scheme-ends-with-data", "metadata://example.com/"),
            ("scheme-starts-with-net-pipe", "net.pipes://example.com:80/"),
            (
                "port-of-thousands-of-leading-zeros",
                "http://example.com:" + new string('0', 3000) + "80/"
            ),
            ("hostname-label-of-63-bytes", "https://" + new string('a', 63) + ".example/"),
            // accepted by design: the check is of syntax only (OT-WIRE-420), and a runner must not start refusing these
            ("encoded-nul-and-line-break", "http://a/%00%0d%0a"),
            ("host-that-reads-as-an-address", "http://127.1/"),
            ("host-in-hexadecimal-notation", "http://0x7f.1/"),
            ("host-of-digits-above-the-address-range", "http://999.999.999.999/"),
            ("host-of-one-large-number", "http://4294967296/"),
            ("scheme-javascript-with-an-authority", "javascript://example.com/%0aalert(1)"),
            ("path-looks-like-another-authority", "http://example.com//evil.example/"),
        ];
        foreach (var (name, text) in golden)
        {
            cases.Add(b.Golden("uri", name, T(text), rules));
        }

        var host253 = string.Join(
            '.',
            new[]
            {
                new string('a', 63),
                new string('b', 63),
                new string('c', 63),
                new string('d', 61),
            }
        );
        cases.Add(b.Golden("uri", "hostname-of-253-bytes", T("https://" + host253 + "/"), rules));
        cases.Add(
            b.Golden(
                "uri",
                "at-the-limit-8192-bytes",
                T(LIMIT_PREFIX + new string('a', 8192 - LIMIT_PREFIX.Length)),
                R("OT-WIRE-420", "OT-WIRE-421")
            )
        );
    }

    /// <summary>A uri is a slot like a string: a list item, a map value, the inner kind of a nullable.</summary>
    private static void Slots(Builder b, List<Case> cases)
    {
        cases.Add(
            b.Golden(
                "list",
                "uris",
                Items(T("https://example.com/a"), T("wss://example.com:8443/b")),
                R("OT-WIRE-420", "OT-WIRE-510"),
                slot: "list<uri>"
            )
        );
        cases.Add(
            b.Golden(
                "map",
                "uri-values",
                Members(
                    ("home", T("https://example.com/")),
                    ("mail", T("https://mail.example.com/inbox"))
                ),
                R("OT-WIRE-420", "OT-WIRE-511"),
                slot: "map<uri>"
            )
        );
        cases.Add(
            b.Golden(
                "nullable",
                "uri-null",
                new VNull(),
                R("OT-WIRE-420", "OT-WIRE-550"),
                slot: "nullable<uri>"
            )
        );
        cases.Add(
            b.Golden(
                "nullable",
                "uri-present",
                T("https://example.com/"),
                R("OT-WIRE-420", "OT-WIRE-550"),
                slot: "nullable<uri>"
            )
        );
        cases.Add(
            b.RefuseJs(
                "list",
                "uri-item-relative-reference",
                "[\"https://example.com/a\",\"/b\"]",
                "non-canonical-text",
                R("OT-WIRE-421", "OT-WIRE-510"),
                slot: "list<uri>"
            )
        );
        cases.Add(
            b.RefuseJs(
                "map",
                "uri-value-with-a-space",
                "{\"a\":\"https://example.com/a b\"}",
                "non-canonical-text",
                R("OT-WIRE-421", "OT-WIRE-511"),
                slot: "map<uri>"
            )
        );
        cases.Add(
            b.RefuseMp(
                "nullable",
                "uri-empty-string",
                "a0",
                "non-canonical-text",
                R("OT-WIRE-421", "OT-WIRE-550"),
                slot: "nullable<uri>"
            )
        );
    }

    /// <summary>The MessagePack envelope: the header rules of OT-WIRE-007 and 011 and the UTF-8 rule of 014, in a uri slot.</summary>
    private static void MessagePackRefusals(Builder b, List<Case> cases)
    {
        cases.Add(
            b.RefuseMp("uri", "integer-token", "01", "wrong-type", R("OT-WIRE-002", "OT-WIRE-421"))
        );
        cases.Add(
            b.RefuseMp(
                "uri",
                "bin-family",
                "c4033a6162",
                "wrong-type",
                R("OT-WIRE-002", "OT-WIRE-421")
            )
        );
        cases.Add(
            b.RefuseMp(
                "uri",
                "timestamp-extension",
                "d6ff00000000",
                "wrong-type",
                R("OT-WIRE-015", "OT-WIRE-421")
            )
        );
        cases.Add(
            b.RefuseMp("uri", "nil", "c0", "null-not-allowed", R("OT-WIRE-007", "OT-WIRE-421"))
        );
        cases.Add(
            b.RefuseMp(
                "uri",
                "non-shortest-str8-header",
                "d90661623a2f2f62",
                "non-shortest",
                R("OT-WIRE-011")
            )
        );
        cases.Add(
            b.RefuseMp(
                "uri",
                "declared-longer-than-body",
                "a861623a2f2f62",
                "under-read",
                R("OT-WIRE-003", "OT-WIRE-601")
            )
        );
        cases.Add(
            b.RefuseMp(
                "uri",
                "trailing-bytes",
                "a661623a2f2f6200",
                "trailing-bytes",
                R("OT-WIRE-004")
            )
        );
        cases.Add(
            b.RefuseMp(
                "uri",
                "invalid-utf8",
                "a4613aff62",
                "invalid-utf8",
                R("OT-WIRE-014", "OT-WIRE-421")
            )
        );
        cases.Add(
            b.RefuseMp(
                "uri",
                "overlong-utf8-before-the-grammar",
                "a5613a2fc080",
                "invalid-utf8",
                R("OT-WIRE-014", "OT-WIRE-421")
            )
        );
    }

    private static void TypeRefusals(Builder b, List<Case> cases)
    {
        var rules = R("OT-WIRE-002", "OT-WIRE-421");
        cases.Add(b.RefuseJs("uri", "number-token", "7", "wrong-type", rules));
        cases.Add(b.RefuseJs("uri", "boolean-token", "true", "wrong-type", rules));
        cases.Add(b.RefuseJs("uri", "array-token", "[\"a:b\"]", "wrong-type", rules));
        cases.Add(
            b.RefuseJs(
                "uri",
                "null-token",
                "null",
                "null-not-allowed",
                R("OT-WIRE-007", "OT-WIRE-421")
            )
        );
    }

    /// <summary>OT-WIRE-420 and 421 and number-text.md section 9: every text outside the grammar, on both wires for the main ones.</summary>
    private static void GrammarRefusals(Builder b, List<Case> cases)
    {
        var rules = R("OT-WIRE-421");
        (string Name, string Text)[] bothWires =
        [
            ("empty-string", string.Empty),
            ("relative-absolute-path", "/a/b"),
            ("relative-network-path", "//example.com/a"),
            ("relative-rootless-path", "a/b"),
            ("relative-query-only", "?q=1"),
            ("relative-fragment-only", "#top"),
            ("scheme-starts-with-digit", "1a:b"),
            ("empty-scheme", ":b"),
            ("space-in-path", "https://example.com/a b"),
            ("leading-space", " https://example.com/"),
            ("trailing-space", "https://example.com/ "),
            ("non-ascii-in-path", "https://example.com/é"),
            ("non-ascii-in-host", "https://éxample.com/"),
            ("supplementary-plane-character", "https://example.com/😀"),
            ("percent-without-digits", "https://example.com/%zz"),
            ("percent-with-one-digit", "https://example.com/%4"),
            ("percent-at-the-end", "https://example.com/%"),
            ("ipv6-literal-not-closed", "http://[::1"),
            ("port-with-a-letter", "http://example.com:80x/"),
            ("delete-character", "https://example.com/a\u007fb"),
        ];
        foreach (var (name, text) in bothWires)
        {
            cases.Add(b.RefuseJs("uri", name, Json(text), "non-canonical-text", rules));
            cases.Add(b.RefuseMp("uri", name + "-msgpack", Mp(text), "non-canonical-text", rules));
        }

        // the narrowing of P82: an absolute URI with an authority that every platform URI type holds
        var label64 = new string('a', 64);
        var host254 = string.Join(
            '.',
            new[]
            {
                new string('a', 63),
                new string('b', 63),
                new string('c', 63),
                new string('d', 62),
            }
        );
        (string Name, string Text)[] narrowed =
        [
            ("scheme-only", "a:"),
            ("urn", "urn:isbn:0451450523"),
            ("mailto", "mailto:user@example.com"),
            ("data", "data:text/plain;base64,SGVsbG8="),
            ("javascript-without-an-authority", "javascript:void(0)"),
            ("single-slash-after-the-scheme", "http:/a/b"),
            ("rootless-path-after-the-scheme", "http:a/b"),
            ("empty-authority", "http:///"),
            ("file-with-an-empty-authority", "file:///tmp/a"),
            ("scheme-file", "file://example.com/p"),
            ("scheme-file-uppercase", "FILE://example.com/p"),
            ("scheme-file-mixed-case", "File://example.com"),
            ("scheme-net-pipe", "net.pipe://example.com/p"),
            ("scheme-net-pipe-uppercase", "NET.PIPE://example.com/p"),
            ("scheme-data", "data://example.com/"),
            ("scheme-vsmacros", "vsmacros://example.com/"),
            ("scheme-vsmacros-uppercase", "VSMACROS://example.com:1/"),
            ("scheme-mailto", "mailto://example.com/"),
            ("scheme-mailto-uppercase", "MAILTO://example.com:1/"),
            ("scheme-news", "news://example.com/g"),
            ("scheme-news-mixed-case", "News://example.com/g"),
            ("scheme-uuid", "uuid://example.com"),
            ("scheme-uuid-uppercase", "UUID://example.com"),
            ("scheme-net-pipe-mixed-case", "Net.Pipe://example.com:1/p"),
            ("scheme-of-one-character", "a://b"),
            ("scheme-of-one-character-with-a-port", "x://example.com:1/p"),
            ("scheme-of-65-characters", new string('a', 65) + "://example.com/"),
            ("scheme-of-1025-characters", new string('a', 1025) + "://example.com/"),
            ("empty-port", "http://example.com:/"),
            ("empty-port-after-a-one-label-host", "ab://h:/"),
            ("empty-port-after-a-bracketed-host", "http://[::1]:/"),
            ("scheme-data-uppercase", "DATA://example.com/"),
            ("scheme-data-mixed-case", "Data://h"),
            ("port-after-a-bracketed-host-above-65535", "http://[::1]:65536/"),
            ("port-after-a-bracketed-host-with-a-letter", "http://[::1]:8x/"),
            ("userinfo", "https://user@example.com/"),
            ("userinfo-before-another-host", "https://good.example@evil.example/"),
            ("userinfo-and-password", "http://u:p@example.com/"),
            ("empty-userinfo", "http://@example.com/"),
            ("empty-host", "http://:80/"),
            ("empty-host-and-userinfo", "http://@/"),
            ("port-65536", "http://example.com:65536/"),
            ("port-99999", "http://example.com:99999/"),
            ("port-with-leading-zeros-above-the-maximum", "http://example.com:0065536/"),
            ("port-of-six-digits", "http://example.com:100000/"),
            ("port-negative", "http://example.com:-1/"),
            ("host-with-a-percent-encoding", "http://a%41/"),
            ("host-that-is-only-a-percent-encoding", "http://%41/"),
            ("javascript-with-an-encoded-host", "javascript://%0aalert(1)"),
            ("host-with-an-underscore", "http://a_b.example/"),
            ("host-with-a-tilde", "http://a~b/"),
            ("host-with-an-exclamation-mark", "http://a!b/"),
            ("host-with-an-equals-sign", "http://a=b/"),
            ("host-starts-with-a-hyphen", "http://-a.example/"),
            ("host-ends-with-a-hyphen", "http://a-.example/"),
            ("host-with-an-empty-label", "http://a..b/"),
            ("host-starts-with-a-dot", "http://.a/"),
            ("host-ends-with-a-dot", "http://a./"),
            ("host-label-of-64-bytes", "https://" + label64 + ".example/"),
            ("host-of-254-bytes", "https://" + host254 + "/"),
            ("ipvfuture-host", "http://[v1.x]/"),
            ("ipvfuture-host-uppercase-v", "http://[V1.x]/"),
            ("hostname-in-brackets", "http://[example.com]/"),
            ("ipv4-in-brackets", "http://[1.2.3.4]/"),
            ("ipv6-without-brackets", "http://::1/"),
        ];
        foreach (var (name, text) in narrowed)
        {
            cases.Add(b.RefuseJs("uri", name, Json(text), "non-canonical-text", rules));
            cases.Add(b.RefuseMp("uri", name + "-msgpack", Mp(text), "non-canonical-text", rules));
        }

        (string Name, string Text)[] furtherGrammar =
        [
            ("scheme-with-a-space", "ht tp://example.com/"),
            ("scheme-with-a-non-ascii-letter", "é:b"),
            ("scheme-starts-with-plus", "+a:b"),
            ("less-than", "https://example.com/<"),
            ("greater-than", "https://example.com/>"),
            ("caret", "https://example.com/^"),
            ("backtick", "https://example.com/`"),
            ("left-brace", "https://example.com/{"),
            ("vertical-bar", "https://example.com/|"),
            ("right-brace", "https://example.com/}"),
            ("second-fragment-delimiter", "https://example.com/#a#b"),
            ("two-at-signs-in-authority", "http://a@b@c/"),
            ("left-bracket-in-userinfo", "http://us[er@example.com/"),
            ("right-bracket-in-path", "https://example.com/]"),
            ("percent-encoded-with-a-non-hex-letter", "https://example.com/%g1"),
            ("negative-port", "http://example.com:-1/"),
            ("ipv6-nine-groups", "http://[1:2:3:4:5:6:7:8:9]/"),
            ("ipv6-seven-groups-without-compression", "http://[1:2:3:4:5:6:7]/"),
            ("ipv6-two-compressions", "http://[1::2::3]/"),
            ("ipv6-five-hex-digits-in-a-group", "http://[12345::1]/"),
            ("ipv6-non-hex-digit", "http://[g::1]/"),
            ("ipv6-three-colons", "http://[:::1]/"),
            ("ipv6-leading-single-colon", "http://[:1:2:3:4:5:6:7]/"),
            ("ipv6-ipv4-tail-with-three-octets", "http://[::1.2.3]/"),
            ("ipv6-ipv4-tail-octet-256", "http://[::256.1.1.1]/"),
            ("ipv6-ipv4-tail-leading-zero", "http://[::01.1.1.1]/"),
            ("ipv6-compression-with-eight-groups", "http://[1:2:3:4:5:6:7::8]/"),
            ("ipvfuture-without-hex-digits", "http://[v.x]/"),
            ("ipvfuture-without-characters-after-the-dot", "http://[v1.]/"),
            ("text-after-the-ip-literal", "http://[::1]x/"),
            ("ipv6-zone-identifier", "http://[fe80::1%25eth0]/"),
        ];
        foreach (var (name, text) in furtherGrammar)
        {
            cases.Add(b.RefuseJs("uri", name, Json(text), "non-canonical-text", rules));
            cases.Add(b.RefuseMp("uri", name + "-msgpack", Mp(text), "non-canonical-text", rules));
        }

        // a quote and a backslash are raw bytes on MessagePack (on JSON they are escapes, OT-WIRE-028)
        cases.Add(
            b.RefuseMp(
                "uri",
                "double-quote-msgpack",
                Mp("https://example.com/a\"b"),
                "non-canonical-text",
                rules
            )
        );
        cases.Add(
            b.RefuseMp(
                "uri",
                "backslash-msgpack",
                Mp("https://example.com/a\\b"),
                "non-canonical-text",
                rules
            )
        );

        // a raw control character in a JSON string is a fault of the bytes (OT-WIRE-022); on MessagePack it is a character outside the grammar
        cases.Add(
            b.RefuseJs(
                "uri",
                "raw-control-character-json",
                "\"https://example.com/a\u0001b\"",
                "syntax",
                R("OT-WIRE-022")
            )
        );
        cases.Add(
            b.RefuseMp(
                "uri",
                "control-character-msgpack",
                Mp("https://example.com/a\u0001b"),
                "non-canonical-text",
                rules
            )
        );
        cases.Add(
            b.RefuseMp(
                "uri",
                "line-feed-at-the-end-msgpack",
                Mp("ab://b\n"),
                "non-canonical-text",
                rules
            )
        );
        cases.Add(
            b.RefuseMp(
                "uri",
                "line-feed-after-a-path-msgpack",
                Mp("ab://b/p\n"),
                "non-canonical-text",
                rules
            )
        );
        cases.Add(
            b.RefuseMp(
                "uri",
                "nul-character-msgpack",
                Mp("ab://b\u0000"),
                "non-canonical-text",
                rules
            )
        );

        // OT-WIRE-028: a JSON string that carries the text of a uri holds no escape, whatever it decodes to
        var escapes = R("OT-WIRE-028", "OT-WIRE-421");
        (string Name, string Text)[] escaped =
        [
            ("escaped-solidus", "\"https:\\/\\/example.com/\""),
            ("escaped-letter", "\"https://example.com/\\u0061\""),
            ("escaped-tab", "\"https://example.com/a\\tb\""),
            ("escaped-quote", "\"https://example.com/\\\"\""),
            ("escaped-backslash", "\"https://example.com/\\\\\""),
            ("escaped-newline-after-text", "\"https://example.com/\\n\""),
        ];
        foreach (var (name, text) in escaped)
        {
            cases.Add(b.RefuseJs("uri", name, text, "non-canonical-text", escapes));
        }

        cases.Add(
            b.RefuseJsBytes(
                "uri",
                "invalid-utf8-json",
                Hex.OfText("\"a:") + "ff" + Hex.OfText("b\""),
                "invalid-utf8",
                R("OT-WIRE-024", "OT-WIRE-421")
            )
        );
        cases.Add(b.RefuseJs("uri", "string-not-closed", "\"a:b", "under-read", R("OT-WIRE-026")));
    }

    /// <summary>The bound of 8,192 bytes: a longer text is too-long before the grammar is applied (OT-WIRE-421).</summary>
    private static void Limits(Builder b, List<Case> cases)
    {
        var rules = R("OT-WIRE-421");
        var over = LIMIT_PREFIX + new string('a', 8193 - LIMIT_PREFIX.Length);
        cases.Add(b.RefuseJs("uri", "over-the-limit-8193-bytes", Json(over), "too-long", rules));
        cases.Add(
            b.RefuseMp("uri", "over-the-limit-8193-bytes-msgpack", Mp(over), "too-long", rules)
        );
        cases.Add(
            b.RefuseJs(
                "uri",
                "over-the-limit-and-outside-the-grammar",
                Json(over[..^1] + " "),
                "too-long",
                rules
            )
        );
        var overMultiByte = LIMIT_PREFIX + new string('a', 8192 - LIMIT_PREFIX.Length - 1) + "é";
        cases.Add(
            b.RefuseJs(
                "uri",
                "over-the-limit-counted-in-bytes-not-characters",
                Json(overMultiByte),
                "too-long",
                rules
            )
        );
        cases.Add(
            b.RefuseMp(
                "uri",
                "over-the-limit-counted-in-bytes-not-characters-msgpack",
                Mp(overMultiByte),
                "too-long",
                rules
            )
        );

        // the order of OT-WIRE-421: on MessagePack the header checks, then the declared length, before any payload byte
        var ascii = LIMIT_PREFIX + new string('a', 8192 - LIMIT_PREFIX.Length);
        cases.Add(
            b.RefuseMp(
                "uri",
                "over-the-limit-before-invalid-utf8-msgpack",
                "da2001" + Hex.OfText(ascii) + "ff",
                "too-long",
                rules
            )
        );
        cases.Add(
            b.RefuseMp(
                "uri",
                "over-the-limit-and-outside-the-grammar-msgpack",
                Mp(over[..^1] + " "),
                "too-long",
                rules
            )
        );
        cases.Add(
            b.RefuseMp(
                "uri",
                "declared-over-the-limit-with-a-short-body-msgpack",
                "da2001" + Hex.OfText("https://exam"),
                "under-read",
                R("OT-WIRE-003", "OT-WIRE-421", "OT-WIRE-601")
            )
        );

        // on JSON the faults inside the string come before the bound, which is judged on the whole text at the closing quote
        cases.Add(
            b.RefuseJs(
                "uri",
                "over-the-limit-with-an-escape",
                "\"" + ascii + "\\n\"",
                "non-canonical-text",
                R("OT-WIRE-028", "OT-WIRE-421")
            )
        );
        cases.Add(
            b.RefuseJs(
                "uri",
                "over-the-limit-with-a-raw-control-character",
                "\"" + ascii + "\u0001\"",
                "syntax",
                R("OT-WIRE-022", "OT-WIRE-421")
            )
        );
        // the first fault in the bytes of the string decides (OT-WIRE-007): a non-canonical escape comes before a later fault,
        // a canonical escape is judged after the faults of the bytes
        cases.Add(
            b.RefuseJs(
                "uri",
                "non-canonical-escape-before-a-raw-control-character",
                "\"a:\\/\u0001\"",
                "non-canonical-text",
                R("OT-WIRE-007", "OT-WIRE-022", "OT-WIRE-028", "OT-WIRE-421")
            )
        );
        cases.Add(
            b.RefuseJsBytes(
                "uri",
                "non-canonical-escape-before-invalid-utf8-json",
                Hex.OfText("\"a:\\u0061") + "ff" + Hex.OfText("\""),
                "non-canonical-text",
                R("OT-WIRE-007", "OT-WIRE-022", "OT-WIRE-028", "OT-WIRE-421")
            )
        );
        cases.Add(
            b.RefuseJs(
                "uri",
                "canonical-escape-before-a-raw-control-character",
                "\"a:\\n\u0001\"",
                "syntax",
                R("OT-WIRE-007", "OT-WIRE-022", "OT-WIRE-421")
            )
        );
        cases.Add(
            b.RefuseJsBytes(
                "uri",
                "over-the-limit-with-invalid-utf8-json",
                Hex.OfText("\"" + ascii) + "ff" + Hex.OfText("\""),
                "invalid-utf8",
                R("OT-WIRE-024", "OT-WIRE-421")
            )
        );
    }

    private static void WriteRefusals(Builder b, List<Case> cases)
    {
        var rules = R("OT-WIRE-006", "OT-WIRE-422");
        (string Name, string Text)[] refused =
        [
            ("empty-string", string.Empty),
            ("relative-reference", "/a/b"),
            ("space", "https://example.com/a b"),
            ("non-ascii-not-percent-encoded", "https://example.com/é"),
            ("percent-without-digits", "https://example.com/%zz"),
            ("control-character", "ab://b\u0001"),
            ("no-authority", "mailto:a@b"),
            ("scheme-file", "file://example.com/p"),
            ("scheme-data", "data://example.com/"),
            ("scheme-vsmacros", "vsmacros://example.com/"),
            ("scheme-mailto", "mailto://example.com/"),
            ("scheme-news", "news://example.com/g"),
            ("scheme-uuid", "uuid://example.com"),
            ("scheme-net-pipe", "net.pipe://example.com/p"),
            ("scheme-of-one-character", "a://b"),
            ("scheme-of-65-characters", new string('a', 65) + "://example.com/"),
            ("scheme-of-1025-characters", new string('a', 1025) + "://example.com/"),
            ("empty-port", "http://example.com:/"),
            ("userinfo", "https://user@example.com/"),
            ("port-above-65535", "http://example.com:65536/"),
            ("host-with-an-underscore", "http://a_b.example/"),
        ];
        foreach (var (name, text) in refused)
        {
            cases.Add(b.WriteRefuse("uri", name, T(text), "non-canonical-text", rules));
        }

        cases.Add(
            b.WriteRefuse(
                "uri",
                "unpaired-surrogate",
                T("ab://b\ud800"),
                "unpaired-surrogate",
                R("OT-WIRE-006", "OT-WIRE-024", "OT-WIRE-422")
            )
        );
        cases.Add(
            b.WriteRefuse(
                "uri",
                "over-the-limit-8193-bytes",
                T(LIMIT_PREFIX + new string('a', 8193 - LIMIT_PREFIX.Length)),
                "too-long",
                rules
            )
        );
    }
}
