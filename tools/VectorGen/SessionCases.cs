// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Text;
using System.Text.Json;

namespace VectorGen;

/// <summary>One case of vectors/session.json.</summary>
internal sealed record SessionCase(
    string Id,
    string Expect,
    IReadOnlyList<string> Rules,
    string Transport,
    string? Codec,
    ulong? Stream,
    long? Limit,
    string? FrameJson,
    string Hex,
    string? Reason,
    string? Payload = null
);

/// <summary>The golden and refusal vectors of the session frame codec (spec/session.md sections 3 and 11).</summary>
internal static class SessionCases
{
    private const string ITEM_ID = "0b9e3f2a-4c1d-4e8f-9a7b-1c2d3e4f5a6b";
    private const string BOARD_ID = "5f0c8a1e-2b3d-4c5e-8f9a-0b1c2d3e4f50";
    private const string PROBLEMS = "https://opentransport.dev/problems/";
    private const string WT = "webtransport";
    private const string WS = "websocket";
    private const string FILE_HEAD = "fileHead";
    private const string FILE_DATA = "fileData";

    /// <summary>Builds every case.</summary>
    public static List<SessionCase> Build()
    {
        var cases = new List<SessionCase>();
        foreach (var codec in new[] { "msgpack", "json" })
        {
            foreach (var (name, type, value, rules) in Payloads())
            {
                cases.Add(Golden($"frame.golden.{name}.{codec}", rules, WT, codec, null, type, value));
            }
        }

        cases.Add(Golden("frame.golden.drain", ["OT-SES-103", "OT-SES-230"], WT, null, null, FrameType.DRAIN, null));
        cases.Add(Golden("frame.golden.end", ["OT-SES-103", "OT-SES-330"], WT, null, null, FrameType.END, null));
        foreach (var length in new[] { 63, 64, 16383, 16384 })
        {
            cases.Add(
                new SessionCase(
                    $"frame.golden.length-{length}",
                    "golden",
                    ["OT-SES-100"],
                    WT,
                    null,
                    null,
                    null,
                    $"{{\"type\":\"message\",\"payloadLength\":{length}}}",
                    Hex.Encode(SessionFrames.Write(FrameType.MESSAGE, new byte[length])),
                    null
                )
            );
        }

        cases.Add(
            Golden(
                "websocket.golden.hello-stream-0.msgpack",
                ["OT-SES-900", "OT-SES-200"],
                WS,
                "msgpack",
                0,
                FrameType.HELLO,
                SessionValues.Obj(("version", new SStr("2.1")))
            )
        );
        cases.Add(
            Golden(
                "websocket.golden.open-stream-1.msgpack",
                ["OT-SES-900", "OT-SES-901"],
                WS,
                "msgpack",
                1,
                FrameType.OPEN,
                Open("v1/items/get/{id}", ("id", new SUuid(ITEM_ID)))
            )
        );
        cases.Add(Golden("websocket.golden.end-stream-64", ["OT-SES-900"], WS, null, 64, FrameType.END, null));
        cases.Add(
            new SessionCase(
                "websocket.golden.reset-cancel-stream-3",
                "golden",
                ["OT-SES-900", "OT-SES-920"],
                WS,
                null,
                3,
                null,
                "{\"type\":\"reset\",\"code\":\"cancel\"}",
                Hex.Encode(SessionFrames.WebSocketMessage(3, SessionFrames.Write(FrameType.RESET, [0]))),
                null
            )
        );

        // A frame the reader refuses: one frame on a WebTransport stream that ends after the bytes.
        foreach (var type in new byte[] { 0x00, 0x07, 0x16, 0x21, 0xff })
        {
            cases.Add(
                Refuse($"frame.refuse.unknown-type-{type:x2}", ["OT-SES-104"], WT, null, [type, 0x00], "unknown-frame")
            );
        }

        cases.Add(
            Refuse("frame.refuse.reset-on-webtransport", ["OT-SES-105"], WT, null, [0x20, 0x01, 0x00], "frame-order")
        );
        cases.Add(
            Refuse(
                "frame.refuse.non-shortest-2-byte-length",
                ["OT-SES-100"],
                WT,
                null,
                [0x11, 0x40, 0x02, 0x91, 0x01],
                "non-shortest"
            )
        );
        cases.Add(
            Refuse(
                "frame.refuse.non-shortest-4-byte-length",
                ["OT-SES-100"],
                WT,
                null,
                [0x11, 0x80, 0x00, 0x00, 0x02, 0x91, 0x01],
                "non-shortest"
            )
        );
        cases.Add(
            Refuse(
                "frame.refuse.non-shortest-8-byte-length",
                ["OT-SES-100"],
                WT,
                null,
                [0x11, 0xc0, 0, 0, 0, 0, 0, 0, 0x02, 0x91, 0x01],
                "non-shortest"
            )
        );
        cases.Add(
            Refuse(
                "frame.refuse.non-shortest-before-frame-length",
                ["OT-SES-100", "OT-SES-106"],
                WT,
                null,
                [0x12, 0x40, 0x00],
                "non-shortest"
            )
        );
        cases.Add(Refuse("frame.refuse.under-read-no-length", ["OT-SES-102"], WT, null, [0x11], "under-read"));
        cases.Add(
            Refuse("frame.refuse.under-read-cut-2-byte-length", ["OT-SES-102"], WT, null, [0x11, 0x40], "under-read")
        );
        cases.Add(
            Refuse(
                "frame.refuse.under-read-cut-4-byte-length",
                ["OT-SES-102"],
                WT,
                null,
                [0x11, 0x80, 0x00],
                "under-read"
            )
        );
        cases.Add(
            Refuse(
                "frame.refuse.under-read-cut-payload",
                ["OT-SES-102"],
                WT,
                null,
                [0x11, 0x05, 0x91, 0xa3],
                "under-read"
            )
        );
        cases.Add(
            Refuse("frame.refuse.end-with-payload", ["OT-SES-103"], WT, null, [0x12, 0x01, 0x00], "frame-length")
        );
        cases.Add(
            Refuse(
                "frame.refuse.end-length-before-payload",
                ["OT-SES-103", "OT-SES-106"],
                WT,
                null,
                [0x12, 0x3f],
                "frame-length"
            )
        );
        cases.Add(
            Refuse("frame.refuse.drain-with-payload", ["OT-SES-103"], WT, null, [0x04, 0x01, 0x00], "frame-length")
        );
        cases.Add(
            Refuse(
                "frame.refuse.message-over-operation-limit",
                ["OT-SES-101"],
                WT,
                4L * 1024 * 1024,
                [0x11, 0x80, 0x40, 0x00, 0x01],
                "frame-too-large"
            )
        );
        cases.Add(
            Refuse(
                "frame.refuse.message-over-ceiling",
                ["OT-SES-101"],
                WT,
                null,
                [0x11, 0x81, 0x00, 0x00, 0x01],
                "frame-too-large"
            )
        );
        cases.Add(
            Refuse(
                "frame.refuse.message-8-byte-length-over-ceiling",
                ["OT-SES-101"],
                WT,
                null,
                [0x11, 0xc0, 0, 0, 0, 0x40, 0, 0, 0],
                "frame-too-large"
            )
        );
        cases.Add(
            Refuse(
                "frame.refuse.open-over-16-kib",
                ["OT-SES-101"],
                WT,
                null,
                [0x10, 0x80, 0x00, 0x40, 0x01],
                "frame-too-large"
            )
        );
        cases.Add(
            Refuse(
                "frame.refuse.hello-over-16-kib",
                ["OT-SES-101"],
                WT,
                null,
                [0x01, 0x80, 0x00, 0x40, 0x01],
                "frame-too-large"
            )
        );
        cases.Add(
            Refuse(
                "frame.refuse.problem-over-64-kib",
                ["OT-SES-101"],
                WT,
                null,
                [0x13, 0x80, 0x01, 0x00, 0x01],
                "frame-too-large"
            )
        );
        cases.Add(
            Refuse(
                "frame.refuse.unknown-type-before-length",
                ["OT-SES-104", "OT-SES-106"],
                WT,
                null,
                [0x07, 0x40],
                "unknown-frame"
            )
        );

        // A WebSocket message the reader refuses.
        cases.Add(Refuse("websocket.refuse.empty-message", ["OT-SES-900"], WS, null, [], "under-read"));
        cases.Add(Refuse("websocket.refuse.stream-id-only", ["OT-SES-900"], WS, null, [0x05], "under-read"));
        cases.Add(
            Refuse(
                "websocket.refuse.non-shortest-stream-id",
                ["OT-SES-900"],
                WS,
                null,
                [0x40, 0x01, 0x12, 0x00],
                "non-shortest"
            )
        );
        cases.Add(
            Refuse(
                "websocket.refuse.two-frames",
                ["OT-SES-900"],
                WS,
                null,
                [0x01, 0x12, 0x00, 0x12, 0x00],
                "frame-length"
            )
        );
        cases.Add(
            Refuse(
                "websocket.refuse.byte-after-frame",
                ["OT-SES-900"],
                WS,
                null,
                [0x01, 0x12, 0x00, 0x00],
                "frame-length"
            )
        );
        cases.Add(
            Refuse(
                "websocket.refuse.reset-without-code",
                ["OT-SES-103", "OT-SES-920"],
                WS,
                null,
                [0x03, 0x20, 0x00],
                "frame-length"
            )
        );
        cases.Add(
            Refuse(
                "websocket.refuse.reset-two-bytes",
                ["OT-SES-103", "OT-SES-920"],
                WS,
                null,
                [0x03, 0x20, 0x02, 0x00, 0x00],
                "frame-length"
            )
        );
        cases.AddRange(FileHeads());
        cases.AddRange(FileData());
        return cases;
    }

    /// <summary>The <c>MESSAGE</c> frames that hold the head of a file (OT-SES-113).</summary>
    private static IEnumerable<SessionCase> FileHeads()
    {
        var pdf = new SStr("application/pdf");
        foreach (var codec in new[] { "msgpack", "json" })
        {
            foreach (
                var (name, value) in new (string, SV)[]
                {
                    ("file-head", Head(new SInt(5), pdf, new SStr("a.pdf"))),
                    ("file-head-unnamed", Head(new SNull(), pdf, new SNull())),
                }
            )
            {
                yield return Golden(
                    $"frame.golden.{name}.{codec}",
                    ["OT-SES-113", "OT-SES-322"],
                    WT,
                    codec,
                    null,
                    FrameType.MESSAGE,
                    value
                ) with
                {
                    Payload = FILE_HEAD,
                };
            }

            var tagged = SessionValues.Case(
                1,
                "head",
                ("contentLength", new SInt(5)),
                ("contentType", pdf),
                ("fileName", new SStr("a.pdf"))
            );
            var withoutName = SessionValues.Obj(("contentLength", new SInt(5)), ("contentType", pdf));
            yield return RefuseHead("file-head-tagged", codec, tagged, "unknown-member");
            yield return RefuseHead("file-head-missing-member", codec, withoutName, "missing-member");
            yield return RefuseHead(
                "file-head-negative-length",
                codec,
                Head(new SInt(-1), pdf, new SNull()),
                "negative-length"
            );
        }

        foreach (
            var (name, fileName, reason) in new[]
            {
                ("empty", "", "file-name-length"),
                ("256-bytes", new string('a', 256), "file-name-length"),
                ("258-utf8-bytes", new string('\u20ac', 86), "file-name-length"),
                ("c1-control", "a\u0085b", "file-name-character"),
                ("slash", "a/b", "file-name-character"),
                ("backslash", "a\\b", "file-name-character"),
                ("control", "a\u0001b", "file-name-character"),
                ("bidi", "a\u202eb", "file-name-character"),
                ("dot", ".", "file-name-reserved"),
                ("dot-dot", "..", "file-name-reserved"),
            }
        )
        {
            var head = Head(new SNull(), pdf, new SStr(fileName));
            yield return RefuseHead($"file-name-{name}", "msgpack", head, reason);
        }

        yield return Golden(
            "frame.golden.file-name-255-bytes.msgpack",
            ["OT-SES-113"],
            WT,
            "msgpack",
            null,
            FrameType.MESSAGE,
            Head(new SNull(), pdf, new SStr(new string('a', 255)))
        ) with
        {
            Payload = FILE_HEAD,
        };
    }

    /// <summary>The <c>DATA</c> frames of a file (OT-SES-114): raw bytes, so no codec.</summary>
    private static IEnumerable<SessionCase> FileData()
    {
        var bytes = "%PDF-"u8.ToArray();
        var description = $"{{\"type\":\"data\",\"data\":\"{Convert.ToBase64String(bytes)}\"}}";
        var frame = SessionFrames.Write(FrameType.DATA, bytes);
        yield return new SessionCase(
            "frame.golden.file-data",
            "golden",
            ["OT-SES-114"],
            WT,
            null,
            null,
            null,
            description,
            Hex.Encode(frame),
            null,
            FILE_DATA
        );
        yield return new SessionCase(
            "websocket.golden.file-data",
            "golden",
            ["OT-SES-114", "OT-SES-900"],
            WS,
            null,
            1,
            null,
            description,
            Hex.Encode(SessionFrames.WebSocketMessage(1, frame)),
            null,
            FILE_DATA
        );
        yield return Refuse(
            "frame.refuse.file-data-empty",
            ["OT-SES-114"],
            WT,
            null,
            SessionFrames.Write(FrameType.DATA, []),
            "empty-data"
        ) with
        {
            Payload = FILE_DATA,
        };
        yield return Refuse(
            "frame.refuse.file-data-over-limit",
            ["OT-SES-101", "OT-SES-114"],
            WT,
            4,
            frame,
            "frame-too-large"
        );
    }

    private static SObj Head(SV contentLength, SV contentType, SV fileName) =>
        SessionValues.Obj(("contentLength", contentLength), ("contentType", contentType), ("fileName", fileName));

    private static SessionCase RefuseHead(string name, string codec, SV value, string reason)
    {
        var payload =
            codec == "json" ? Encoding.UTF8.GetBytes(SessionValues.Json(value)) : SessionValues.MsgPack(value);
        var bytes = SessionFrames.Write(FrameType.MESSAGE, payload);
        return new SessionCase(
            $"frame.refuse.{name}.{codec}",
            "refuse",
            ["OT-SES-113"],
            WT,
            codec,
            null,
            null,
            null,
            Hex.Encode(bytes),
            reason,
            FILE_HEAD
        );
    }

    /// <summary>Reads every case back with the reference reader; a disagreement is a finding.</summary>
    public static List<string> Verify(IReadOnlyList<SessionCase> cases)
    {
        var findings = new List<string>();
        foreach (var c in cases)
        {
            var bytes = Convert.FromHexString(c.Hex);
            try
            {
                SessionFrame frame;
                if (c.Transport == WS)
                {
                    var (stream, read) = SessionFrames.ReadWebSocketMessage(bytes, c.Limit);
                    if (c.Stream != stream)
                    {
                        findings.Add($"session {c.Id}: stream {stream}, expected {c.Stream}");
                    }

                    frame = read;
                }
                else
                {
                    var frames = SessionFrames.ReadStream(bytes, c.Limit);
                    if (frames.Count != 1)
                    {
                        findings.Add($"session {c.Id}: {frames.Count} frames");
                        continue;
                    }

                    frame = frames[0];
                }

                if (c.Payload == FILE_HEAD)
                {
                    FileHeadCodec.Check(c.Codec == "msgpack", frame.Payload);
                }

                if (c.Payload == FILE_DATA && frame.Payload.Length == 0)
                {
                    throw new Refusal("empty-data");
                }

                if (c.Expect != "golden")
                {
                    findings.Add($"session {c.Id}: read, expected the refusal {c.Reason}");
                    continue;
                }

                using var description = JsonDocument.Parse(c.FrameJson!);
                var name = description.RootElement.GetProperty("type").GetString();
                if (name != FrameType.Name(frame.Type))
                {
                    findings.Add($"session {c.Id}: type {FrameType.Name(frame.Type)}, expected {name}");
                }

                if (
                    c.Payload == FILE_DATA
                    && !description.RootElement.GetProperty("data").GetBytesFromBase64().SequenceEqual(frame.Payload)
                )
                {
                    findings.Add($"session {c.Id}: the payload is not the data of the frame");
                }

                if (c.Codec == "json" && frame.Payload.Length > 0)
                {
                    var text = Encoding.UTF8.GetString(frame.Payload);
                    var value = description.RootElement.GetProperty("value").GetRawText();
                    if (text != value)
                    {
                        findings.Add($"session {c.Id}: JSON payload {text}, expected {value}");
                    }
                }
            }
            catch (Refusal refusal)
            {
                if (c.Expect != "refuse" || refusal.Reason != c.Reason)
                {
                    findings.Add($"session {c.Id}: refused {refusal.Reason}, expected {c.Expect} {c.Reason}");
                }
            }
        }

        foreach (var group in cases.GroupBy(c => c.Id, StringComparer.Ordinal).Where(g => g.Count() > 1))
        {
            findings.Add($"session case id {group.Key} is used {group.Count()} times");
        }

        return findings;
    }

    /// <summary>The file vectors/session.json.</summary>
    public static string Render(IReadOnlyList<SessionCase> cases)
    {
        using var stream = new MemoryStream();
        using (var w = CaseJson.Writer(stream))
        {
            w.WriteStartObject();
            w.WriteString("$schema", "./session.schema.json");
            w.WriteString("spec", "opentransport-session-vectors/1");
            w.WriteString("file", "session.json");
            w.WriteStartArray("cases");
            foreach (var c in cases)
            {
                w.WriteStartObject();
                w.WriteString("id", c.Id);
                w.WriteString("expect", c.Expect);
                w.WriteStartArray("rules");
                foreach (var rule in c.Rules)
                {
                    w.WriteStringValue(rule);
                }

                w.WriteEndArray();
                w.WriteString("transport", c.Transport);
                if (c.Codec is not null)
                {
                    w.WriteString("codec", c.Codec);
                }

                if (c.Stream is { } id)
                {
                    w.WriteNumber("stream", id);
                }

                if (c.Limit is { } limit)
                {
                    w.WriteNumber("limit", limit);
                }

                if (c.FrameJson is not null)
                {
                    w.WritePropertyName("frame");
                    using var frame = JsonDocument.Parse(c.FrameJson);
                    frame.RootElement.WriteTo(w);
                }

                if (c.Payload is not null)
                {
                    w.WriteString("payload", c.Payload);
                }

                w.WriteString("hex", c.Hex);
                if (c.Reason is not null)
                {
                    w.WriteString("reason", c.Reason);
                }

                w.WriteEndObject();
            }

            w.WriteEndArray();
            w.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray()) + "\n";
    }

    private static IEnumerable<(string Name, byte Type, SV Value, string[] Rules)> Payloads()
    {
        yield return (
            "hello",
            FrameType.HELLO,
            SessionValues.Obj(("version", new SStr("3.2"))),
            ["OT-SES-110", "OT-SES-111", "OT-SES-210"]
        );
        yield return (
            "authenticate",
            FrameType.AUTHENTICATE,
            SessionValues.Obj(("token", new SStr("abc"))),
            ["OT-SES-111", "OT-SES-220"]
        );
        yield return (
            "authenticated",
            FrameType.AUTHENTICATED,
            SessionValues.Obj(("expiresIn", new SInt(300_000_000))),
            ["OT-SES-221", "OT-SES-224"]
        );
        yield return (
            "authenticated-at-the-ceiling",
            FrameType.AUTHENTICATED,
            SessionValues.Obj(("expiresIn", new SInt(86_400_000_000))),
            ["OT-SES-111", "OT-SES-224"]
        );
        yield return (
            "refresh",
            FrameType.REFRESH,
            SessionValues.Obj(("token", new SStr("abc"))),
            ["OT-SES-111", "OT-SES-250"]
        );
        yield return (
            "refreshed",
            FrameType.REFRESHED,
            SessionValues.Obj(("expiresIn", new SInt(300_000_000))),
            ["OT-SES-251", "OT-SES-253"]
        );
        yield return (
            "open-uuid-parameter",
            FrameType.OPEN,
            Open("v1/items/get/{id}", ("id", new SUuid(ITEM_ID))),
            ["OT-SES-110", "OT-SES-300"]
        );
        yield return (
            "open-two-parameters",
            FrameType.OPEN,
            Open("v1/items/at/{index}/{day}", ("index", new SInt(7)), ("day", new SDate("2026-12-02"))),
            ["OT-SES-110", "OT-SES-300"]
        );
        yield return ("open-no-parameters", FrameType.OPEN, Open("v1/items"), ["OT-SES-110", "OT-SES-300"]);
        yield return ("open-client-channel", FrameType.OPEN, Open("v1/items/client"), ["OT-SES-110", "OT-SES-610"]);
        yield return (
            "authenticate-anonymous",
            FrameType.AUTHENTICATE,
            SessionValues.Obj(("token", new SNull())),
            ["OT-SES-111", "OT-SES-226"]
        );
        yield return (
            "open-record-create",
            FrameType.OPEN,
            Open("v1/boards/open/{id}", ("id", new SNull())),
            ["OT-SES-110", "OT-SES-700", "OT-SES-706"]
        );
        yield return (
            "open-record-existing",
            FrameType.OPEN,
            Open("v1/boards/open/{id}", ("id", new SUuid(BOARD_ID))),
            ["OT-SES-110", "OT-SES-700"]
        );
        yield return (
            "message-object",
            FrameType.MESSAGE,
            SessionValues.Obj(("id", new SUuid(ITEM_ID)), ("text", new SStr("first"))),
            ["OT-SES-322"]
        );
        yield return ("message-empty-object", FrameType.MESSAGE, SessionValues.Obj(), ["OT-SES-322"]);
        yield return (
            "message-record",
            FrameType.MESSAGE,
            SessionValues.Case(
                0,
                "board",
                ("id", new SUuid(BOARD_ID)),
                ("title", new SStr("Plan")),
                ("votes", new SInt(0))
            ),
            ["OT-SES-322", "OT-SES-700"]
        );
        yield return (
            "message-patch",
            FrameType.MESSAGE,
            SessionValues.Case(1, "boardPatch", ("title", new SStr("Plan B")), ("votes", new SNull())),
            ["OT-SES-322", "OT-SES-702"]
        );
        yield return (
            "problem-protocol",
            FrameType.PROBLEM,
            Problem(404, "unknown-operation", null, []),
            ["OT-SES-400", "OT-SES-401"]
        );
        yield return (
            "problem-invalid-data",
            FrameType.PROBLEM,
            Problem(400, "invalid-data", "wrong-type", []),
            ["OT-SES-400", "OT-SES-341"]
        );
        yield return (
            "problem-validation",
            FrameType.PROBLEM,
            Problem(422, "validation", null, [("The text is required.", "/text")]),
            ["OT-SES-400", "OT-SES-315"]
        );
        yield return (
            "push",
            FrameType.PUSH,
            SessionValues.Obj(
                ("operation", new SStr("v1/items/notify")),
                ("value", SessionValues.Obj(("count", new SInt(1))))
            ),
            ["OT-SES-611"]
        );
    }

    private static SObj Open(string operation, params (string Name, SV Value)[] parameters) =>
        SessionValues.Obj(("operation", new SStr(operation)), ("parameters", SessionValues.Obj(parameters)));

    private static SObj Problem(int status, string code, string? detail, (string Message, string Path)[] errors) =>
        SessionValues.Obj(
            ("detail", detail is null ? new SNull() : new SStr(detail)),
            (
                "errors",
                new SList([
                    .. errors.Select(e =>
                        (SV)SessionValues.Obj(("message", new SStr(e.Message)), ("path", new SStr(e.Path)))
                    ),
                ])
            ),
            ("status", new SInt(status)),
            ("title", new SStr(code)),
            ("type", new SStr(PROBLEMS + code))
        );

    private static SessionCase Golden(
        string id,
        string[] rules,
        string transport,
        string? codec,
        ulong? stream,
        byte type,
        SV? value
    )
    {
        var payload =
            value is null ? []
            : codec == "json" ? Encoding.UTF8.GetBytes(SessionValues.Json(value))
            : SessionValues.MsgPack(value);
        var frame = SessionFrames.Write(type, payload);
        var bytes = transport == WS ? SessionFrames.WebSocketMessage(stream ?? 0, frame) : frame;
        var description = value is null
            ? $"{{\"type\":\"{FrameType.Name(type)}\"}}"
            : $"{{\"type\":\"{FrameType.Name(type)}\",\"value\":{SessionValues.Json(value)}}}";
        return new SessionCase(
            id,
            "golden",
            rules,
            transport,
            codec,
            stream,
            null,
            description,
            Hex.Encode(bytes),
            null
        );
    }

    private static SessionCase Refuse(
        string id,
        string[] rules,
        string transport,
        long? limit,
        byte[] bytes,
        string reason
    ) => new(id, "refuse", rules, transport, null, null, limit, null, Hex.Encode(bytes), reason);
}
