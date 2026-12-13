// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Collections.Generic;
using System.Linq;
using static VectorGen.Builder;

namespace VectorGen;

/// <summary>wire.json: the non-numeric scalars, dates and times, collections and nullable.</summary>
internal static class WireCases
{
    public static List<Case> Build(Builder b)
    {
        var cases = new List<Case>();
        Booleans(b, cases);
        Strings(b, cases);
        Bytes(b, cases);
        Uuids(b, cases);
        UriCases.Add(b, cases);
        DateTimes(b, cases);
        Dates(b, cases);
        Times(b, cases);
        Lists(b, cases);
        Maps(b, cases);
        UuidKeyedMaps(b, cases);
        HeaderBoundaryCases.Add(b, cases);
        Nullables(b, cases);
        DepthCases.AddWire(b, cases);
        DepthCases.AddWireWriters(b, cases);
        ReaderRuleCases.AddWire(b, cases);
        return cases;
    }

    private static VText T(string text) => new(text);

    private static void Booleans(Builder b, List<Case> cases)
    {
        cases.Add(b.Golden("boolean", "true", new VBool(true), R("OT-WIRE-001", "OT-WIRE-400")));
        cases.Add(b.Golden("boolean", "false", new VBool(false), R("OT-WIRE-400")));
        cases.Add(
            b.RefuseMp("boolean", "int-family", "01", "wrong-type", R("OT-WIRE-002", "OT-WIRE-400"))
        );
        cases.Add(
            b.RefuseJs(
                "boolean",
                "quoted",
                "\"true\"",
                "wrong-type",
                R("OT-WIRE-002", "OT-WIRE-400")
            )
        );
        cases.Add(b.RefuseMp("boolean", "never-used-marker-c1", "c1", "syntax", R("OT-WIRE-010")));
    }

    private static void Strings(Builder b, List<Case> cases)
    {
        var plain = R("OT-WIRE-401");
        var json = R("OT-WIRE-022", "OT-WIRE-401");
        var utf8 = R("OT-WIRE-014", "OT-WIRE-401");
        var header = R("OT-WIRE-011", "OT-WIRE-401");
        cases.Add(b.Golden("string", "empty", T(string.Empty), plain));
        cases.Add(b.Golden("string", "ascii", T("hello"), plain));
        cases.Add(b.Golden("string", "quote-and-backslash", T("a\"b\\c"), json));
        cases.Add(b.Golden("string", "named-control-escapes", T("\b\t\n\f\r"), json));
        cases.Add(b.Golden("string", "control-u001f", T("\u001f\u0000"), json));
        cases.Add(b.Golden("string", "delete-and-solidus-raw", T("\u007f/"), json));
        cases.Add(b.Golden("string", "latin-accent", T("h\u00e9llo"), utf8));
        cases.Add(b.Golden("string", "supplementary-plane", T("\ud83d\ude00"), utf8));
        cases.Add(b.Golden("string", "line-separator-raw", T("\u2028"), utf8));
        cases.Add(b.Golden("string", "fixstr-maximum-31-bytes", T(new string('a', 31)), header));
        cases.Add(b.Golden("string", "str8-32-bytes", T(new string('b', 32)), header));
        cases.Add(b.Golden("string", "str16-256-bytes", T(new string('c', 256)), header));

        cases.Add(
            b.RefuseMp(
                "string",
                "non-shortest-str8-header",
                "d90568656c6c6f",
                "non-shortest",
                R("OT-WIRE-011")
            )
        );
        cases.Add(
            b.RefuseMp(
                "string",
                "bin-family",
                "c40161",
                "wrong-type",
                R("OT-WIRE-002", "OT-WIRE-401")
            )
        );
        cases.Add(
            b.RefuseMp("string", "overlong-utf8", "a2c080", "invalid-utf8", R("OT-WIRE-014"))
        );
        cases.Add(
            b.RefuseMp("string", "encoded-surrogate", "a3eda080", "invalid-utf8", R("OT-WIRE-014"))
        );
        cases.Add(
            b.RefuseMp("string", "above-u10ffff", "a4f4908080", "invalid-utf8", R("OT-WIRE-014"))
        );
        cases.Add(
            b.RefuseMp("string", "truncated-sequence", "a2e282", "invalid-utf8", R("OT-WIRE-014"))
        );
        cases.Add(
            b.RefuseMp(
                "string",
                "declared-longer-than-body",
                "a5616263",
                "under-read",
                R("OT-WIRE-003", "OT-WIRE-601")
            )
        );
        cases.Add(
            b.RefuseMp(
                "string",
                "trailing-bytes",
                "a16100",
                "trailing-bytes",
                R("OT-WIRE-004", "OT-WIRE-005")
            )
        );
        cases.Add(
            b.RefuseJs(
                "string",
                "escaped-solidus",
                "\"a\\/b\"",
                "non-canonical-text",
                R("OT-WIRE-022")
            )
        );
        cases.Add(
            b.RefuseJs(
                "string",
                "needless-unicode-escape",
                "\"\\u0041\"",
                "non-canonical-text",
                R("OT-WIRE-022")
            )
        );
        cases.Add(
            b.RefuseJs(
                "string",
                "uppercase-hex-escape",
                "\"\\u001F\"",
                "non-canonical-text",
                R("OT-WIRE-022")
            )
        );
        cases.Add(
            b.RefuseJs(
                "string",
                "escaped-surrogate",
                "\"\\ud800\"",
                "non-canonical-text",
                R("OT-WIRE-022", "OT-WIRE-024")
            )
        );
        cases.Add(
            b.RefuseJs("string", "raw-control-character", "\"a\nb\"", "syntax", R("OT-WIRE-022"))
        );
        cases.Add(
            b.RefuseJs("string", "byte-order-mark", "\ufeff\"a\"", "syntax", R("OT-WIRE-020"))
        );
        cases.Add(
            b.RefuseJsBytes(
                "string",
                "invalid-utf8-bytes",
                "22ff22",
                "invalid-utf8",
                R("OT-WIRE-014", "OT-WIRE-024")
            )
        );
        cases.Add(
            b.RefuseJs("string", "number", "1", "wrong-type", R("OT-WIRE-002", "OT-WIRE-401"))
        );
        cases.Add(
            b.WriteRefuse(
                "string",
                "unpaired-surrogate",
                T("\ud800"),
                "unpaired-surrogate",
                R("OT-WIRE-006", "OT-WIRE-024")
            )
        );
    }

    private static void Bytes(Builder b, List<Case> cases)
    {
        var rules = R("OT-WIRE-402", "OT-WIRE-403");
        cases.Add(b.Golden("bytes", "empty", new VBytes([]), rules));
        cases.Add(b.Golden("bytes", "one-byte", new VBytes([0x41]), rules));
        cases.Add(b.Golden("bytes", "two-bytes", new VBytes([0x41, 0x42]), rules));
        cases.Add(b.Golden("bytes", "three-bytes", new VBytes([0x41, 0x42, 0x43]), rules));
        cases.Add(
            b.Golden(
                "bytes",
                "all-alphabet-characters",
                new VBytes([0xfb, 0xff, 0xbf, 0x00, 0xff]),
                rules
            )
        );
        cases.Add(
            b.Golden(
                "bytes",
                "bin16-256-bytes",
                new VBytes([.. Enumerable.Range(0, 256).Select(i => (byte)i)]),
                R("OT-WIRE-011", "OT-WIRE-402", "OT-WIRE-403")
            )
        );
        cases.Add(
            b.RefuseMp("bytes", "str-family", "a141", "wrong-type", R("OT-WIRE-002", "OT-WIRE-402"))
        );
        cases.Add(
            b.RefuseMp(
                "bytes",
                "array-of-integers-msgpack",
                "9141",
                "wrong-type",
                R("OT-WIRE-002", "OT-WIRE-402")
            )
        );
        cases.Add(
            b.RefuseMp("bytes", "non-shortest-bin16", "c5000141", "non-shortest", R("OT-WIRE-011"))
        );
        cases.Add(
            b.RefuseMp(
                "bytes",
                "declared-longer-than-body",
                "c40341",
                "under-read",
                R("OT-WIRE-003", "OT-WIRE-601")
            )
        );
        cases.Add(
            b.RefuseJs("bytes", "unpadded", "\"QQ\"", "non-canonical-text", R("OT-WIRE-403"))
        );
        cases.Add(
            b.RefuseJs(
                "bytes",
                "url-safe-alphabet",
                "\"-_8=\"",
                "non-canonical-text",
                R("OT-WIRE-403")
            )
        );
        cases.Add(
            b.RefuseJs("bytes", "whitespace", "\"QQ ==\"", "non-canonical-text", R("OT-WIRE-403"))
        );
        cases.Add(
            b.RefuseJs(
                "bytes",
                "nonzero-unused-bits",
                "\"QR==\"",
                "non-canonical-text",
                R("OT-WIRE-403")
            )
        );
        cases.Add(
            b.RefuseJs(
                "bytes",
                "array-of-integers-json",
                "[65]",
                "wrong-type",
                R("OT-WIRE-002", "OT-WIRE-402")
            )
        );
    }

    private static void Uuids(Builder b, List<Case> cases)
    {
        var rules = R("OT-WIRE-012", "OT-WIRE-404", "OT-WIRE-405");
        cases.Add(b.Golden("uuid", "nil", T("00000000-0000-0000-0000-000000000000"), rules));
        cases.Add(b.Golden("uuid", "max", T("ffffffff-ffff-ffff-ffff-ffffffffffff"), rules));
        cases.Add(b.Golden("uuid", "version-4", T("123e4567-e89b-42d3-a456-426614174000"), rules));
        cases.Add(b.Golden("uuid", "version-7", T("01934f3c-8a2b-7c4d-9e1f-0a1b2c3d4e5f"), rules));
        cases.Add(
            b.Golden("uuid", "byte-order-check", T("00010203-0405-0607-0809-0a0b0c0d0e0f"), rules)
        );
        var zero16 = new string('0', 32);
        cases.Add(
            b.RefuseMp(
                "uuid",
                "string-form",
                "d924" + Hex.OfText("123e4567-e89b-42d3-a456-426614174000"),
                "wrong-type",
                R("OT-WIRE-002", "OT-WIRE-404")
            )
        );
        cases.Add(
            b.RefuseMp("uuid", "other-ext-code", "d812" + zero16, "ext-mismatch", R("OT-WIRE-012"))
        );
        cases.Add(
            b.RefuseMp(
                "uuid",
                "retired-ext-code",
                "d810" + zero16,
                "ext-mismatch",
                R("OT-WIRE-012", "OT-WIRE-013")
            )
        );
        cases.Add(
            b.RefuseMp(
                "uuid",
                "fixext-8-width",
                "d711" + new string('0', 16),
                "length",
                R("OT-WIRE-012")
            )
        );
        cases.Add(
            b.RefuseMp(
                "uuid",
                "under-read",
                "d811" + new string('0', 30),
                "under-read",
                R("OT-WIRE-003")
            )
        );
        cases.Add(
            b.RefuseJs(
                "uuid",
                "uppercase",
                "\"123E4567-E89B-42D3-A456-426614174000\"",
                "non-canonical-text",
                R("OT-WIRE-405")
            )
        );
        cases.Add(
            b.RefuseJs(
                "uuid",
                "braces",
                "\"{123e4567-e89b-42d3-a456-426614174000}\"",
                "non-canonical-text",
                R("OT-WIRE-405")
            )
        );
        cases.Add(
            b.RefuseJs(
                "uuid",
                "no-hyphens",
                "\"123e4567e89b42d3a456426614174000\"",
                "non-canonical-text",
                R("OT-WIRE-405")
            )
        );
        cases.Add(
            b.RefuseJs(
                "uuid",
                "urn-prefix",
                "\"urn:uuid:123e4567-e89b-42d3-a456-426614174000\"",
                "non-canonical-text",
                R("OT-WIRE-405")
            )
        );
        cases.Add(
            b.RefuseJs(
                "uuid",
                "hyphens-misplaced",
                "\"123e45-67e89b-42d3-a456-426614174000\"",
                "non-canonical-text",
                R("OT-WIRE-405")
            )
        );
        (string Name, string Text)[] spellings =
        [
            ("non-hex-character-g", "123e4567-e89b-42d3-a456-42661417400g"),
            ("thirty-five-characters", "123e4567-e89b-42d3-a456-42661417400"),
            ("thirty-seven-characters", "123e4567-e89b-42d3-a456-4266141740000"),
            ("one-uppercase-hex-digit", "123e4567-e89b-42d3-a456-42661417400A"),
        ];
        foreach (var (name, text) in spellings)
        {
            cases.Add(
                b.RefuseJs("uuid", name, "\"" + text + "\"", "non-canonical-text", R("OT-WIRE-405"))
            );
        }
    }

    private static void DateTimes(Builder b, List<Case> cases)
    {
        var rules = R("OT-WIRE-410");
        (string, string)[] golden =
        [
            ("utc", "2026-11-15T14:30:00.000000Z"),
            ("offset-plus-05-30", "2026-11-15T14:30:00.123456+05:30"),
            ("offset-minus-05", "2026-11-15T09:30:00.000000-05:00"),
            ("offset-plus-14", "2026-11-15T14:30:00.000000+14:00"),
            ("offset-minus-14", "2026-11-15T14:30:00.000000-14:00"),
            ("year-1-minimum", "0001-01-01T00:00:00.000000Z"),
            ("year-9999-maximum", "9999-12-31T23:59:59.999999Z"),
            ("leap-day", "2024-02-29T12:00:00.000000Z"),
            ("leap-day-2000", "2000-02-29T12:00:00.000000Z"),
            ("offset-minus-12", "2026-11-15T14:30:00.000000-12:00"),
            ("year-1-instant-edge-offset-plus-14", "0001-01-01T14:00:00.000000+14:00"),
            ("year-9999-instant-edge-offset-minus-14", "9999-12-31T09:59:59.999999-14:00"),
        ];
        foreach (var (name, text) in golden)
        {
            cases.Add(
                b.Golden(
                    "datetime",
                    name,
                    T(text),
                    name.StartsWith("year-", System.StringComparison.Ordinal)
                        ? R("OT-WIRE-410", "OT-WIRE-411")
                        : rules
                )
            );
        }

        (string, string)[] refuse =
        [
            ("missing-offset", "2026-11-15T14:30:00.000000"),
            ("plus-zero-offset", "2026-11-15T14:30:00.000000+00:00"),
            ("minus-zero-offset", "2026-11-15T14:30:00.000000-00:00"),
            ("offset-beyond-14", "2026-11-15T14:30:00.000000+14:01"),
            ("no-fraction", "2026-11-15T14:30:00Z"),
            ("seven-fraction-digits", "2026-11-15T14:30:00.0000000Z"),
            ("lowercase-t", "2026-11-15t14:30:00.000000Z"),
            ("lowercase-z", "2026-11-15T14:30:00.000000z"),
            ("space-separator", "2026-11-15 14:30:00.000000Z"),
            ("hour-24", "2026-11-15T24:00:00.000000Z"),
            ("second-60", "2026-11-15T23:59:60.000000Z"),
            ("basic-form", "20261115T143000.000000Z"),
            ("week-date", "2026-W46-7T14:30:00.000000Z"),
            ("ordinal-date", "2026-319T14:30:00.000000Z"),
            ("nonexistent-date", "2026-02-29T14:30:00.000000Z"),
            ("century-not-leap-1900-02-29", "1900-02-29T00:00:00.000000Z"),
            ("offset-plus-14-30", "2026-11-15T14:30:00.000000+14:30"),
            ("offset-minus-14-01", "2026-11-15T14:30:00.000000-14:01"),
            ("offset-minute-60", "2026-11-15T14:30:00.000000+05:60"),
        ];
        foreach (var (name, text) in refuse)
        {
            cases.Add(
                b.RefuseJs("datetime", name, "\"" + text + "\"", "non-canonical-text", rules)
            );
        }

        // the text is well formed and its offset is legal; the instant in UTC leaves years 0001 to 9999 (OT-WIRE-411)
        (string, string)[] outOfRange =
        [
            ("instant-before-year-1", "0001-01-01T00:00:00.000000+01:00"),
            ("instant-before-year-1-one-microsecond", "0001-01-01T13:59:59.999999+14:00"),
            ("instant-before-year-1-offset-plus-00-01", "0001-01-01T00:00:00.000000+00:01"),
            ("instant-after-year-9999-offset-minus-14", "9999-12-31T10:00:00.000000-14:00"),
            ("instant-after-year-9999-offset-minus-00-01", "9999-12-31T23:59:59.999999-00:01"),
        ];
        foreach (var (name, text) in outOfRange)
        {
            cases.Add(b.RefuseJs("datetime", name, "\"" + text + "\"", "range", R("OT-WIRE-411")));
        }
        cases.Add(
            b.RefuseMp(
                "datetime",
                "integer-ticks",
                "cf0000000000000000",
                "wrong-type",
                R("OT-WIRE-002", "OT-WIRE-414")
            )
        );
        cases.Add(
            b.RefuseMp(
                "datetime",
                "timestamp-extension",
                "d6ff00000000",
                "wrong-type",
                R("OT-WIRE-414")
            )
        );
        cases.Add(
            b.WriteRefuse(
                "datetime",
                "sub-microsecond",
                T("2026-11-15T14:30:00.0000005Z"),
                "sub-microsecond",
                R("OT-WIRE-415")
            )
        );
    }

    private static void Dates(Builder b, List<Case> cases)
    {
        var rules = R("OT-WIRE-412");
        foreach (
            var (name, text) in new[]
            {
                ("year-1-minimum", "0001-01-01"),
                ("year-9999-maximum", "9999-12-31"),
                ("leap-day", "2024-02-29"),
                ("leap-day-2000", "2000-02-29"),
                ("ordinary", "2026-11-15"),
            }
        )
        {
            cases.Add(b.Golden("date", name, T(text), rules));
        }

        foreach (
            var (name, text) in new[]
            {
                ("with-time", "2026-11-15T00:00:00.000000Z"),
                ("with-offset", "2026-11-15Z"),
                ("february-29-not-leap", "2026-02-29"),
                ("century-not-leap-1900-02-29", "1900-02-29"),
                ("month-13", "2026-13-01"),
                ("november-31", "2026-11-31"),
                ("year-zero", "0000-01-01"),
                ("basic-form", "20261115"),
            }
        )
        {
            cases.Add(b.RefuseJs("date", name, "\"" + text + "\"", "non-canonical-text", rules));
        }

        cases.Add(
            b.RefuseMp(
                "date",
                "day-number-integer",
                "ce000b4a5e",
                "wrong-type",
                R("OT-WIRE-002", "OT-WIRE-414")
            )
        );
    }

    private static void Times(Builder b, List<Case> cases)
    {
        var rules = R("OT-WIRE-413");
        foreach (
            var (name, text) in new[]
            {
                ("midnight", "00:00:00.000000"),
                ("last-microsecond", "23:59:59.999999"),
                ("half-past-nine", "09:30:00.000000"),
                ("with-fraction", "12:34:56.789012"),
            }
        )
        {
            cases.Add(b.Golden("time", name, T(text), rules));
        }

        foreach (
            var (name, text) in new[]
            {
                ("offset", "09:30:00.000000Z"),
                ("no-fraction", "09:30:00"),
                ("seven-fraction-digits", "09:30:00.0000000"),
                ("hour-24", "24:00:00.000000"),
                ("second-60", "23:59:60.000000"),
                ("minute-60", "09:60:00.000000"),
            }
        )
        {
            cases.Add(b.RefuseJs("time", name, "\"" + text + "\"", "non-canonical-text", rules));
        }

        cases.Add(
            b.RefuseMp(
                "time",
                "tick-count-integer",
                "cf0000000000000000",
                "wrong-type",
                R("OT-WIRE-002", "OT-WIRE-414")
            )
        );
        cases.Add(
            b.WriteRefuse(
                "time",
                "sub-microsecond",
                T("09:30:00.0000005"),
                "sub-microsecond",
                R("OT-WIRE-415")
            )
        );
    }

    private static V NestedJson(int depth)
    {
        V value = Items();
        for (var i = 1; i < depth; i++)
        {
            value = Items(value);
        }

        return value;
    }

    private static void Lists(Builder b, List<Case> cases)
    {
        var rules = R("OT-WIRE-510");
        cases.Add(b.Golden("list", "empty", Items(), rules, slot: "list<int32>"));
        cases.Add(
            b.Golden(
                "list",
                "strings-in-order",
                Items(T("b"), T("a"), T("b")),
                rules,
                slot: "list<string>"
            )
        );
        cases.Add(
            b.Golden(
                "list",
                "array16-header-16-items",
                Items([.. Enumerable.Range(0, 16).Select(i => Int(i))]),
                R("OT-WIRE-011", "OT-WIRE-510"),
                slot: "list<int32>"
            )
        );
        cases.Add(
            b.Golden(
                "list",
                "depth-64",
                Items(NestedJson(63)),
                R("OT-WIRE-510", "OT-WIRE-600"),
                slot: "list<json>"
            )
        );
        cases.Add(
            b.RefuseJs(
                "list",
                "object-for-array",
                "{}",
                "wrong-type",
                R("OT-WIRE-002", "OT-WIRE-510"),
                slot: "list<int32>"
            )
        );
        cases.Add(
            b.RefuseMp(
                "list",
                "non-shortest-array16-header",
                "dc00020102",
                "non-shortest",
                R("OT-WIRE-011"),
                slot: "list<int32>"
            )
        );
        cases.Add(
            b.RefuseMp(
                "list",
                "declared-more-items-than-bytes",
                "9301",
                "under-read",
                R("OT-WIRE-003", "OT-WIRE-601"),
                slot: "list<int32>"
            )
        );
        cases.Add(
            b.RefuseMp(
                "list",
                "depth-65",
                "91" + string.Concat(Enumerable.Repeat("91", 63)) + "90" + string.Empty,
                "depth",
                R("OT-WIRE-600"),
                slot: "list<json>"
            )
        );
        cases.Add(
            b.RefuseMp(
                "list",
                "array32-count-exceeds-body",
                "ddffffffff01",
                "under-read",
                R("OT-WIRE-601"),
                slot: "list<int32>"
            )
        );
    }

    private static void Maps(Builder b, List<Case> cases)
    {
        var rules = R("OT-WIRE-511");
        cases.Add(b.Golden("map", "empty", Members(), rules, slot: "map<int32>"));
        cases.Add(
            b.Golden(
                "map",
                "two-keys",
                Members(("a", Int(1)), ("b", Int(2))),
                rules,
                slot: "map<int32>"
            )
        );
        cases.Add(
            b.Golden(
                "map",
                "keys-in-utf8-byte-order",
                Members(("B", Int(1)), ("a", Int(2)), ("\uff21", Int(3)), ("\ud801\udc00", Int(4))),
                rules,
                slot: "map<int32>"
            )
        );
        cases.Add(
            b.Golden(
                "map",
                "map16-header-16-entries",
                Members([
                    .. Enumerable
                        .Range(0, 16)
                        .Select(i =>
                            (
                                "k"
                                    + i.ToString(
                                        "00",
                                        System.Globalization.CultureInfo.InvariantCulture
                                    ),
                                (V)Int(i)
                            )
                        ),
                ]),
                R("OT-WIRE-011", "OT-WIRE-511"),
                slot: "map<int32>"
            )
        );
        cases.Add(
            b.RefuseMp(
                "map",
                "duplicate-key-msgpack",
                "82a16101a16102",
                "duplicate-key",
                R("OT-WIRE-021", "OT-WIRE-511"),
                slot: "map<int32>"
            )
        );
        cases.Add(
            b.RefuseJs(
                "map",
                "duplicate-key-json",
                "{\"a\":1,\"a\":2}",
                "duplicate-key",
                R("OT-WIRE-021", "OT-WIRE-511"),
                slot: "map<int32>"
            )
        );
        cases.Add(
            b.RefuseMp(
                "map",
                "keys-out-of-order",
                "82a16201a16102",
                "unsorted-key",
                R("OT-WIRE-511"),
                slot: "map<int32>"
            )
        );
        cases.Add(
            b.RefuseJs(
                "map",
                "utf16-order-not-utf8-order",
                "{\"\ud801\udc00\":1,\"\uff21\":2}",
                "unsorted-key",
                R("OT-WIRE-511"),
                slot: "map<int32>"
            )
        );
        cases.Add(
            b.RefuseMp(
                "map",
                "integer-key",
                "810101",
                "wrong-type",
                R("OT-WIRE-002", "OT-WIRE-511"),
                slot: "map<int32>"
            )
        );
        cases.Add(
            b.RefuseJs(
                "map",
                "array-for-object",
                "[]",
                "wrong-type",
                R("OT-WIRE-002", "OT-WIRE-511"),
                slot: "map<int32>"
            )
        );
        cases.Add(
            b.RefuseMp(
                "map",
                "map32-count-exceeds-body",
                "df007ffffb",
                "under-read",
                R("OT-WIRE-003", "OT-WIRE-601"),
                slot: "map<int32>"
            )
        );
        cases.Add(
            b.RefuseJs(
                "map",
                "key-out-of-order-before-the-colon-json",
                "{\"b\":1,\"a\"}",
                "unsorted-key",
                R("OT-WIRE-007", "OT-WIRE-512"),
                slot: "map<int32>"
            )
        );
        cases.Add(
            b.RefuseJs(
                "map",
                "key-repeated-before-the-colon-json",
                "{\"a\":1,\"a\"}",
                "duplicate-key",
                R("OT-WIRE-007", "OT-WIRE-512"),
                slot: "map<int32>"
            )
        );
    }

    /// <summary>
    /// OT-WIRE-513: a map whose keys are uuids. MessagePack keys are fixext 16 code 0x11, JSON keys the canonical
    /// text, and the entries are strictly ascending by the 16 bytes, which is also the order of the canonical texts.
    /// </summary>
    private static void UuidKeyedMaps(Builder b, List<Case> cases)
    {
        const string SLOT = "map<uuid,int32>";
        const string NIL = "00000000-0000-0000-0000-000000000000";
        const string ONE = "00000000-0000-0000-0000-000000000001";
        const string V7 = "01934f3c-8a2b-7c4d-9e1f-0a1b2c3d4e5f";
        const string V4 = "123e4567-e89b-42d3-a456-426614174000";
        const string MAX_SIGNED = "7fffffff-ffff-ffff-ffff-ffffffffffff";
        const string MIN_NEGATIVE = "80000000-0000-0000-0000-000000000000";
        const string MAX = "ffffffff-ffff-ffff-ffff-ffffffffffff";
        var golden = R("OT-WIRE-404", "OT-WIRE-405", "OT-WIRE-513");
        var order = R("OT-WIRE-512", "OT-WIRE-513");
        string Key(string uuid) =>
            "d811" + uuid.Replace("-", string.Empty, System.StringComparison.Ordinal);
        var zero16 = new string('0', 32);

        cases.Add(b.Golden("map", "uuid-keys-empty", Members(), golden, slot: SLOT));
        cases.Add(
            b.Golden(
                "map",
                "uuid-keys-two",
                Members((NIL, Int(1)), (V4, Int(2))),
                golden,
                slot: SLOT
            )
        );
        cases.Add(
            b.Golden(
                "map",
                "uuid-keys-bytes-above-0x7f-sort-last",
                Members(
                    (NIL, Int(1)),
                    (ONE, Int(2)),
                    (V7, Int(3)),
                    (V4, Int(4)),
                    (MAX_SIGNED, Int(5)),
                    (MIN_NEGATIVE, Int(6)),
                    (MAX, Int(7))
                ),
                order,
                slot: SLOT
            )
        );
        cases.Add(
            b.Golden(
                "map",
                "uuid-keys-digit-before-letter",
                Members(
                    ("00000000-0000-0000-0000-000000000009", Int(1)),
                    ("00000000-0000-0000-0000-00000000000a", Int(2)),
                    ("00000000-0000-0000-0000-000000000010", Int(3))
                ),
                order,
                slot: SLOT
            )
        );
        cases.Add(
            b.Golden(
                "map",
                "uuid-keys-map16-header-16-entries",
                Members([
                    .. Enumerable
                        .Range(0, 16)
                        .Select(i =>
                            (
                                "00000000-0000-0000-0000-0000000000"
                                    + i.ToString(
                                        "x2",
                                        System.Globalization.CultureInfo.InvariantCulture
                                    ),
                                (V)Int(i)
                            )
                        ),
                ]),
                R("OT-WIRE-011", "OT-WIRE-513"),
                slot: SLOT
            )
        );
        cases.Add(
            b.Golden(
                "map",
                "uuid-keys-and-uuid-values",
                Members((NIL, T(V4)), (V4, T(NIL))),
                golden,
                slot: "map<uuid,uuid>"
            )
        );
        cases.Add(
            b.Golden(
                "map",
                "uuid-keys-nested-map",
                Members((NIL, Members((ONE, Int(1)))), (V4, Members())),
                golden,
                slot: "map<uuid,map<uuid,int32>>"
            )
        );
        cases.Add(
            b.Golden(
                "map",
                "uuid-keys-in-list",
                Items(Members((V4, T("a"))), Members()),
                golden,
                slot: "list<map<uuid,string>>"
            )
        );
        cases.Add(
            b.Golden(
                "map",
                "string-keys-hold-uppercase-uuid-text-as-plain-text",
                Members(("123E4567-E89B-42D3-A456-426614174000", Int(1))),
                R("OT-WIRE-511"),
                slot: "map<int32>"
            )
        );

        // MessagePack: the key token
        cases.Add(
            b.RefuseMp(
                "map",
                "uuid-key-str-form",
                "81d924" + Hex.OfText(V4) + "01",
                "wrong-type",
                R("OT-WIRE-002", "OT-WIRE-404", "OT-WIRE-513"),
                slot: SLOT
            )
        );
        cases.Add(
            b.RefuseMp(
                "map",
                "uuid-key-other-ext-code",
                "81d812" + zero16 + "01",
                "ext-mismatch",
                R("OT-WIRE-012", "OT-WIRE-513"),
                slot: SLOT
            )
        );
        cases.Add(
            b.RefuseMp(
                "map",
                "uuid-key-retired-ext-code",
                "81d810" + zero16 + "01",
                "ext-mismatch",
                R("OT-WIRE-012", "OT-WIRE-013", "OT-WIRE-513"),
                slot: SLOT
            )
        );
        cases.Add(
            b.RefuseMp(
                "map",
                "uuid-key-fixext-8-width",
                "81d711" + new string('0', 16) + "01",
                "length",
                R("OT-WIRE-012", "OT-WIRE-513"),
                slot: SLOT
            )
        );
        cases.Add(
            b.RefuseMp(
                "map",
                "uuid-key-timestamp-ext",
                "81d6ff00000000" + "01",
                "ext-mismatch",
                R("OT-WIRE-010", "OT-WIRE-513"),
                slot: SLOT
            )
        );
        cases.Add(
            b.RefuseMp(
                "map",
                "uuid-key-ext8-format",
                "81c71011" + zero16 + "01",
                "ext-mismatch",
                R("OT-WIRE-010", "OT-WIRE-513"),
                slot: SLOT
            )
        );
        cases.Add(
            b.RefuseMp(
                "map",
                "uuid-key-fixext-1-format",
                "81d411" + "00" + "01",
                "ext-mismatch",
                R("OT-WIRE-010", "OT-WIRE-513"),
                slot: SLOT
            )
        );
        cases.Add(
            b.RefuseMp(
                "map",
                "uuid-key-ext16-format",
                "81c8001011" + zero16 + "01",
                "ext-mismatch",
                R("OT-WIRE-010", "OT-WIRE-513"),
                slot: SLOT
            )
        );
        cases.Add(
            b.RefuseMp(
                "map",
                "uuid-key-ext32-format",
                "81c900000010" + "11" + zero16 + "01",
                "ext-mismatch",
                R("OT-WIRE-010", "OT-WIRE-513"),
                slot: SLOT
            )
        );
        cases.Add(
            b.RefuseMp(
                "map",
                "uuid-keys-map32-count-exceeds-body",
                "df007ffffb",
                "under-read",
                R("OT-WIRE-003", "OT-WIRE-601"),
                slot: SLOT
            )
        );
        cases.Add(
            b.RefuseMp(
                "map",
                "uuid-keys-count-passes-two-bytes-per-entry",
                "84d4110001d4110001",
                "ext-mismatch",
                R("OT-WIRE-010", "OT-WIRE-513", "OT-WIRE-601"),
                slot: SLOT
            )
        );
        cases.Add(
            b.RefuseMp(
                "map",
                "uuid-keys-count-above-two-bytes-per-entry",
                "84d4110001d41100",
                "under-read",
                R("OT-WIRE-003", "OT-WIRE-513", "OT-WIRE-601"),
                slot: SLOT
            )
        );
        cases.Add(
            b.RefuseMp(
                "map",
                "uuid-key-under-read",
                "81d811" + new string('0', 30),
                "under-read",
                R("OT-WIRE-003", "OT-WIRE-513"),
                slot: SLOT
            )
        );
        cases.Add(
            b.RefuseMp(
                "map",
                "uuid-key-integer",
                "810101",
                "wrong-type",
                R("OT-WIRE-002", "OT-WIRE-513"),
                slot: SLOT
            )
        );
        cases.Add(
            b.RefuseMp(
                "map",
                "uuid-key-nil",
                "81c001",
                "null-not-allowed",
                R("OT-WIRE-007", "OT-WIRE-512", "OT-WIRE-513"),
                slot: SLOT
            )
        );
        cases.Add(
            b.RefuseMp(
                "map",
                "uuid-key-bin",
                "81c410" + zero16 + "01",
                "wrong-type",
                R("OT-WIRE-002", "OT-WIRE-513"),
                slot: SLOT
            )
        );
        cases.Add(
            b.RefuseMp(
                "map",
                "uuid-ext-key-in-a-string-keyed-map",
                "81d811" + zero16 + "01",
                "wrong-type",
                R("OT-WIRE-002", "OT-WIRE-511"),
                slot: "map<int32>"
            )
        );
        cases.Add(
            b.RefuseMp(
                "map",
                "uuid-keyed-array-for-map",
                "90",
                "wrong-type",
                R("OT-WIRE-002", "OT-WIRE-513"),
                slot: SLOT
            )
        );
        cases.Add(
            b.RefuseMp(
                "map",
                "uuid-keys-map16-header-for-one-entry",
                "de0001" + Key(V4) + "01",
                "non-shortest",
                R("OT-WIRE-011", "OT-WIRE-513"),
                slot: SLOT
            )
        );

        // MessagePack: the order of the keys
        cases.Add(
            b.RefuseMp(
                "map",
                "uuid-keys-duplicate-msgpack",
                "82" + Key(V4) + "01" + Key(V4) + "02",
                "duplicate-key",
                R("OT-WIRE-021", "OT-WIRE-512", "OT-WIRE-513"),
                slot: SLOT
            )
        );
        cases.Add(
            b.RefuseMp(
                "map",
                "uuid-keys-out-of-order-msgpack",
                "82" + Key(V4) + "01" + Key(NIL) + "02",
                "unsorted-key",
                order,
                slot: SLOT
            )
        );
        cases.Add(
            b.RefuseMp(
                "map",
                "uuid-keys-repeated-not-adjacent-msgpack",
                "83" + Key(NIL) + "01" + Key(V4) + "02" + Key(NIL) + "03",
                "unsorted-key",
                order,
                slot: SLOT
            )
        );
        cases.Add(
            b.RefuseMp(
                "map",
                "uuid-keys-byte-above-0x7f-before-below-msgpack",
                "82" + Key(MIN_NEGATIVE) + "01" + Key(MAX_SIGNED) + "02",
                "unsorted-key",
                order,
                slot: SLOT
            )
        );

        // JSON: the key text
        (string Name, string Text)[] spellings =
        [
            ("uppercase", "123E4567-E89B-42D3-A456-426614174000"),
            ("braces", "{123e4567-e89b-42d3-a456-426614174000}"),
            ("no-hyphens", "123e4567e89b42d3a456426614174000"),
            ("urn-prefix", "urn:uuid:123e4567-e89b-42d3-a456-426614174000"),
            ("hyphens-misplaced", "123e45-67e89b-42d3-a456-426614174000"),
            ("non-hex-character-g", "123e4567-e89b-42d3-a456-42661417400g"),
            ("thirty-five-characters", "123e4567-e89b-42d3-a456-42661417400"),
            ("thirty-seven-characters", "123e4567-e89b-42d3-a456-4266141740000"),
            ("one-uppercase-hex-digit", "123e4567-e89b-42d3-a456-42661417400A"),
            ("empty", string.Empty),
        ];
        foreach (var (name, text) in spellings)
        {
            cases.Add(
                b.RefuseJs(
                    "map",
                    "uuid-key-" + name,
                    "{\"" + text + "\":1}",
                    "non-canonical-text",
                    R("OT-WIRE-405", "OT-WIRE-513"),
                    slot: SLOT
                )
            );
        }

        cases.Add(
            b.RefuseJs(
                "map",
                "uuid-key-escape-in-text",
                "{\"123e4567-e89b-42d3-a456-42661417400\\u0030\":1}",
                "non-canonical-text",
                R("OT-WIRE-028", "OT-WIRE-513"),
                slot: SLOT
            )
        );
        cases.Add(
            b.RefuseJs(
                "map",
                "uuid-key-judged-before-its-order",
                "{\"" + MAX + "\":1,\"00000000-0000-0000-0000-00000000000A\":2}",
                "non-canonical-text",
                R("OT-WIRE-405", "OT-WIRE-512", "OT-WIRE-513"),
                slot: SLOT
            )
        );
        cases.Add(
            b.RefuseJs(
                "map",
                "uuid-key-out-of-order-before-the-colon-json",
                "{\"" + MAX + "\":1,\"" + NIL + "\"}",
                "unsorted-key",
                R("OT-WIRE-007", "OT-WIRE-512", "OT-WIRE-513"),
                slot: SLOT
            )
        );
        cases.Add(
            b.RefuseJs(
                "map",
                "uuid-key-repeated-before-the-colon-json",
                "{\"" + V4 + "\":1,\"" + V4 + "\"}",
                "duplicate-key",
                R("OT-WIRE-007", "OT-WIRE-512", "OT-WIRE-513"),
                slot: SLOT
            )
        );
        cases.Add(
            b.RefuseJs(
                "map",
                "uuid-key-not-canonical-before-the-colon-json",
                "{\"123E4567-E89B-42D3-A456-426614174000\"}",
                "non-canonical-text",
                R("OT-WIRE-007", "OT-WIRE-405", "OT-WIRE-512", "OT-WIRE-513"),
                slot: SLOT
            )
        );
        cases.Add(
            b.RefuseJs(
                "map",
                "uuid-key-integer-json",
                "{1:2}",
                "syntax",
                R("OT-WIRE-512", "OT-WIRE-513"),
                slot: SLOT
            )
        );
        cases.Add(
            b.RefuseJs(
                "map",
                "uuid-key-null-json",
                "{null:1}",
                "syntax",
                R("OT-WIRE-512", "OT-WIRE-513"),
                slot: SLOT
            )
        );
        cases.Add(
            b.RefuseJs(
                "map",
                "uuid-keyed-array-for-object",
                "[]",
                "wrong-type",
                R("OT-WIRE-002", "OT-WIRE-513"),
                slot: SLOT
            )
        );

        // JSON: the order of the keys
        cases.Add(
            b.RefuseJs(
                "map",
                "uuid-keys-duplicate-json",
                "{\"" + V4 + "\":1,\"" + V4 + "\":2}",
                "duplicate-key",
                R("OT-WIRE-021", "OT-WIRE-512", "OT-WIRE-513"),
                slot: SLOT
            )
        );
        cases.Add(
            b.RefuseJs(
                "map",
                "uuid-keys-out-of-order-json",
                "{\"" + V4 + "\":1,\"" + NIL + "\":2}",
                "unsorted-key",
                order,
                slot: SLOT
            )
        );
        cases.Add(
            b.RefuseJs(
                "map",
                "uuid-keys-repeated-not-adjacent-json",
                "{\"" + NIL + "\":1,\"" + V4 + "\":2,\"" + NIL + "\":3}",
                "unsorted-key",
                order,
                slot: SLOT
            )
        );
        cases.Add(
            b.RefuseJs(
                "map",
                "uuid-keys-byte-above-0x7f-before-below-json",
                "{\"" + MIN_NEGATIVE + "\":1,\"" + MAX_SIGNED + "\":2}",
                "unsorted-key",
                order,
                slot: SLOT
            )
        );
    }

    private static void Nullables(Builder b, List<Case> cases)
    {
        cases.Add(
            b.Golden(
                "nullable",
                "string-null",
                new VNull(),
                R("OT-WIRE-550"),
                slot: "nullable<string>"
            )
        );
        cases.Add(
            b.Golden(
                "nullable",
                "string-present",
                T("x"),
                R("OT-WIRE-550"),
                slot: "nullable<string>"
            )
        );
        cases.Add(
            b.RefuseMp(
                "nullable",
                "int-for-string",
                "01",
                "wrong-type",
                R("OT-WIRE-002", "OT-WIRE-550"),
                slot: "nullable<string>"
            )
        );
        cases.Add(
            b.RefuseJs(
                "nullable",
                "number-for-boolean",
                "0",
                "wrong-type",
                R("OT-WIRE-002", "OT-WIRE-550"),
                slot: "nullable<boolean>"
            )
        );
    }
}
