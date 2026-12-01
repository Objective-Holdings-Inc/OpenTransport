using System.Collections.Generic;
using System.Linq;
using static VectorGen.Builder;

namespace VectorGen;

/// <summary>
/// Refusals that settle the order and text rules the first implementation had to choose: the precedence of
/// reasons (OT-WIRE-007), JSON text that is cut or followed by bytes (OT-WIRE-026), ext tokens in slots that are
/// not ext slots (OT-WIRE-015), malformed and non-canonical escapes (OT-WIRE-022, 026, 027), strict base64
/// (OT-WIRE-406) and the key rules of maps (OT-WIRE-512).
/// </summary>
internal static class ReaderRuleCases
{
    private static string Zeros(int bytes) => new('0', bytes * 2);

    /// <summary>wire.json.</summary>
    public static void AddWire(Builder b, List<Case> cases)
    {
        Literals(b, cases);
        ExtTokens(b, cases);
        Strings(b, cases);
        Bytes(b, cases);
        KindText(b, cases);
        Lists(b, cases);
        Maps(b, cases);
    }

    /// <summary>json-numbers.json: a number token is syntax before it is too long.</summary>
    public static void AddJsonNumbers(Builder b, List<Case> cases)
    {
        cases.Add(
            b.RefuseJs(
                "int8",
                "text.syntax-before-length",
                "+11111",
                "syntax",
                R("OT-WIRE-007", "OT-WIRE-103")
            )
        );
        cases.Add(
            b.RefuseJs(
                "decimal32",
                "text.syntax-before-length",
                "0123456789012345",
                "syntax",
                R("OT-WIRE-007", "OT-WIRE-308")
            )
        );
        cases.Add(
            b.RefuseJs("int32", "text.minus-only", "-", "syntax", R("OT-WIRE-007", "OT-WIRE-102"))
        );
    }

    /// <summary>ieee.json: an ext token in a numeric slot that is not an ext slot is wrong-type.</summary>
    public static void AddIeee(Builder b, List<Case> cases)
    {
        cases.Add(
            b.RefuseMp(
                "int32",
                "ext-token-fixext-16",
                "d811" + Zeros(16),
                "wrong-type",
                R("OT-WIRE-002", "OT-WIRE-015")
            )
        );
        cases.Add(
            b.RefuseMp(
                "binary64",
                "ext-token-binary16",
                "d5183c00",
                "wrong-type",
                R("OT-WIRE-002", "OT-WIRE-015")
            )
        );
    }

    private static void Literals(Builder b, List<Case> cases)
    {
        cases.Add(b.RefuseJs("boolean", "json-cut-literal", "tru", "under-read", R("OT-WIRE-026")));
        cases.Add(
            b.RefuseJs("boolean", "json-misspelt-literal", "trux", "syntax", R("OT-WIRE-026"))
        );
    }

    /// <summary>OT-WIRE-015: every ext token is another format in a slot that is not an ext slot.</summary>
    private static void ExtTokens(Builder b, List<Case> cases)
    {
        var rules = R("OT-WIRE-002", "OT-WIRE-015");
        cases.Add(
            b.RefuseMp("boolean", "ext-token-fixext-16", "d811" + Zeros(16), "wrong-type", rules)
        );
        cases.Add(b.RefuseMp("boolean", "ext-token-ext-8", "c7011100", "wrong-type", rules));
        cases.Add(b.RefuseMp("boolean", "ext-token-fixext-1", "d41100", "wrong-type", rules));
    }

    private static void Strings(Builder b, List<Case> cases)
    {
        var cut = R("OT-WIRE-026");
        cases.Add(
            b.RefuseJs(
                "string",
                "json-empty-input",
                string.Empty,
                "under-read",
                R("OT-WIRE-003", "OT-WIRE-026")
            )
        );
        cases.Add(
            b.RefuseMp(
                "string",
                "msgpack-empty-input",
                string.Empty,
                "under-read",
                R("OT-WIRE-003")
            )
        );
        cases.Add(b.RefuseJs("string", "json-cut-inside-string", "\"abc", "under-read", cut));
        cases.Add(
            b.RefuseJs(
                "string",
                "json-cut-after-backslash",
                "\"ab\\",
                "under-read",
                R("OT-WIRE-026", "OT-WIRE-027")
            )
        );
        cases.Add(
            b.RefuseJs(
                "string",
                "json-cut-inside-unicode-escape",
                "\"\\u00",
                "under-read",
                R("OT-WIRE-026", "OT-WIRE-027")
            )
        );
        cases.Add(
            b.RefuseJs(
                "string",
                "json-cut-after-escape",
                "\"a\\n",
                "under-read",
                R("OT-WIRE-026", "OT-WIRE-022")
            )
        );
        cases.Add(
            b.RefuseJsBytes(
                "string",
                "json-cut-inside-utf8-sequence",
                "22e282",
                "under-read",
                R("OT-WIRE-026", "OT-WIRE-014")
            )
        );

        var malformed = R("OT-WIRE-027");
        cases.Add(b.RefuseJs("string", "json-escape-x", "\"\\x\"", "syntax", malformed));
        cases.Add(
            b.RefuseJs("string", "json-escape-u-two-digits", "\"\\u12\"", "syntax", malformed)
        );
        cases.Add(
            b.RefuseJs("string", "json-escape-u-non-hex", "\"\\u12G4\"", "syntax", malformed)
        );
        cases.Add(
            b.RefuseJs("string", "json-escape-capital-u", "\"\\U0041\"", "syntax", malformed)
        );
        cases.Add(b.RefuseJs("string", "json-escape-apostrophe", "\"\\'\"", "syntax", malformed));

        var canonical = R("OT-WIRE-022");
        (string Name, string Text)[] needless =
        [
            ("json-escaped-e-acute-lowercase-hex", "\"\\u00e9\""),
            ("json-escaped-e-acute-uppercase-hex", "\"\\u00E9\""),
            ("json-backspace-as-unicode-escape", "\"\\u0008\""),
            ("json-newline-as-unicode-escape", "\"\\u000a\""),
            ("json-quote-as-unicode-escape", "\"\\u0022\""),
            ("json-backslash-as-unicode-escape", "\"\\u005c\""),
            ("json-delete-as-unicode-escape", "\"\\u007f\""),
        ];
        foreach (var (name, text) in needless)
        {
            cases.Add(b.RefuseJs("string", name, text, "non-canonical-text", canonical));
        }

        cases.Add(
            b.RefuseJs(
                "string",
                "json-escaped-low-surrogate",
                "\"\\udc00\"",
                "non-canonical-text",
                R("OT-WIRE-022", "OT-WIRE-024")
            )
        );
        cases.Add(
            b.RefuseJs(
                "string",
                "json-escaped-surrogate-pair",
                "\"\\ud83d\\ude00\"",
                "non-canonical-text",
                R("OT-WIRE-022", "OT-WIRE-024")
            )
        );

        cases.Add(b.RefuseJs("string", "json-bytes-after-value", "\"a\"x", "syntax", cut));
        cases.Add(b.RefuseJs("string", "json-two-values", "\"a\"\"b\"", "syntax", cut));
        cases.Add(
            b.RefuseJs(
                "string",
                "json-whitespace-after-value",
                "\"a\" ",
                "syntax",
                R("OT-WIRE-026", "OT-WIRE-020")
            )
        );
    }

    /// <summary>OT-WIRE-403 and 406: the text of bytes is the one text the writer writes.</summary>
    private static void Bytes(Builder b, List<Case> cases)
    {
        var rules = R("OT-WIRE-403", "OT-WIRE-406");
        (string Name, string Text)[] refused =
        [
            ("nonzero-unused-bits-one-padding", "\"QUJ=\""),
            ("nonzero-unused-bits-after-slash", "\"/x==\""),
            ("one-of-two-padding-characters", "\"QQ=\""),
            ("three-characters-without-padding", "\"QUI\""),
            ("three-padding-characters", "\"QQ===\""),
            ("padding-only-group", "\"====\""),
            ("one-data-character-and-three-padding", "\"Q===\""),
            ("padding-in-a-group-before-the-last", "\"QQ==QUJD\""),
            ("data-after-padding", "\"QQ=Q\""),
            ("line-break-escape-after-text", "\"QQ==\\n\""),
            ("carriage-return-line-feed", "\"QUJD\\r\\n\""),
            ("leading-space", "\" QQ==\""),
            ("url-safe-underscore", "\"_w==\""),
            ("character-outside-the-alphabet", "\"QQ!=\""),
        ];
        foreach (var (name, text) in refused)
        {
            cases.Add(b.RefuseJs("bytes", name, text, "non-canonical-text", rules));
        }
    }

    /// <summary>OT-WIRE-028: a JSON string that carries the text of bytes, uuid, date or time holds no escape.</summary>
    private static void KindText(Builder b, List<Case> cases)
    {
        cases.Add(
            b.RefuseJs(
                "bytes",
                "escape-in-text",
                "\"QQ\\u003d\\u003d\"",
                "non-canonical-text",
                R("OT-WIRE-028", "OT-WIRE-403")
            )
        );
        cases.Add(
            b.RefuseJs(
                "uuid",
                "escape-in-text",
                "\"123e4567-e89b-42d3-a456-42661417400\\u0030\"",
                "non-canonical-text",
                R("OT-WIRE-028", "OT-WIRE-405")
            )
        );
        cases.Add(
            b.RefuseJs(
                "date",
                "escape-in-text",
                "\"2026-11-15\\n\"",
                "non-canonical-text",
                R("OT-WIRE-028", "OT-WIRE-412")
            )
        );
    }

    private static void Lists(Builder b, List<Case> cases)
    {
        cases.Add(
            b.RefuseJs(
                "list",
                "json-cut-array",
                "[1,2",
                "under-read",
                R("OT-WIRE-026"),
                slot: "list<int32>"
            )
        );
        cases.Add(
            b.RefuseJs(
                "list",
                "json-bytes-after-value",
                "[1],",
                "syntax",
                R("OT-WIRE-026"),
                slot: "list<int32>"
            )
        );
    }

    private static void Maps(Builder b, List<Case> cases)
    {
        const string slot = "map<int32>";
        var rules = R("OT-WIRE-021", "OT-WIRE-512");
        cases.Add(
            b.RefuseMp(
                "map",
                "repeated-key-not-adjacent-msgpack",
                "83a16101a16202a16103",
                "unsorted-key",
                rules,
                slot: slot
            )
        );
        cases.Add(
            b.RefuseJs(
                "map",
                "repeated-key-not-adjacent-json",
                "{\"a\":1,\"b\":2,\"a\":3}",
                "unsorted-key",
                rules,
                slot: slot
            )
        );
        cases.Add(
            b.RefuseJs("map", "json-integer-key", "{1:2}", "syntax", R("OT-WIRE-512"), slot: slot)
        );
        cases.Add(
            b.RefuseJs("map", "json-null-key", "{null:1}", "syntax", R("OT-WIRE-512"), slot: slot)
        );
        cases.Add(
            b.RefuseMp(
                "map",
                "msgpack-bool-key",
                "81c301",
                "wrong-type",
                R("OT-WIRE-002", "OT-WIRE-512"),
                slot: slot
            )
        );
        cases.Add(
            b.RefuseMp(
                "map",
                "msgpack-bin-key",
                "81c4016101",
                "wrong-type",
                R("OT-WIRE-002", "OT-WIRE-512"),
                slot: slot
            )
        );
        cases.Add(
            b.RefuseMp(
                "map",
                "msgpack-nil-key",
                "81c001",
                "null-not-allowed",
                R("OT-WIRE-512", "OT-WIRE-550"),
                slot: slot
            )
        );
        cases.Add(
            b.RefuseJs(
                "map",
                "json-cut-object",
                "{\"a\":1",
                "under-read",
                R("OT-WIRE-026"),
                slot: slot
            )
        );
    }

    /// <summary>objects.json: the same key rule on a json tree.</summary>
    public static void AddJson(Builder b, List<Case> cases)
    {
        var rules = R("OT-WIRE-021", "OT-WIRE-512");
        cases.Add(
            b.RefuseMp(
                "json",
                "repeated-key-not-adjacent-msgpack",
                "83a16101a16202a16103",
                "unsorted-key",
                rules
            )
        );
        cases.Add(
            b.RefuseJs(
                "json",
                "repeated-key-not-adjacent-json",
                "{\"a\":1,\"b\":2,\"a\":3}",
                "unsorted-key",
                rules
            )
        );
    }
}
