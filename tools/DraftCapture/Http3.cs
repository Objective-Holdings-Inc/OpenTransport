// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Collections.Generic;

namespace DraftCapture;

/// <summary>HTTP/3 and WebTransport codepoints used by the capture tool.</summary>
internal static class Http3
{
    public const long CONTROL_STREAM_TYPE = 0x00;
    public const long PUSH_STREAM_TYPE = 0x01;
    public const long QPACK_ENCODER_STREAM_TYPE = 0x02;
    public const long QPACK_DECODER_STREAM_TYPE = 0x03;

    /// <summary>WebTransport unidirectional stream type (draft-02 and later use 0x54).</summary>
    public const long WEB_TRANSPORT_UNI_STREAM_TYPE = 0x54;

    /// <summary>WebTransport bidirectional stream signal value (frame type 0x41).</summary>
    public const long WEB_TRANSPORT_BIDI_SIGNAL = 0x41;

    public const long DATA_FRAME = 0x00;
    public const long HEADERS_FRAME = 0x01;
    public const long SETTINGS_FRAME = 0x04;
    public const long GOAWAY_FRAME = 0x07;

    public const long SETTINGS_QPACK_MAX_TABLE_CAPACITY = 0x01;
    public const long SETTINGS_MAX_FIELD_SECTION_SIZE = 0x06;
    public const long SETTINGS_QPACK_BLOCKED_STREAMS = 0x07;
    public const long SETTINGS_ENABLE_CONNECT_PROTOCOL = 0x08;
    public const long SETTINGS_H3_DATAGRAM = 0x33;
    public const long SETTINGS_H3_DATAGRAM_DRAFT = 0xffd277;
    public const long SETTINGS_ENABLE_WEB_TRANSPORT_DRAFT02 = 0x2b603742;
    public const long SETTINGS_WEB_TRANSPORT_MAX_SESSIONS_DRAFT07 = 0xc671706a;
    public const long SETTINGS_WT_MAX_SESSIONS_DRAFT13 = 0x14e9cd29;
    public const long SETTINGS_WT_ENABLED_DRAFT15 = 0x2c7cf000;
    public const long SETTINGS_WT_ENABLED_DRAFT17 = 0x20b8933b;
    public const long SETTINGS_WT_INITIAL_MAX_STREAMS_UNI = 0x2b64;
    public const long SETTINGS_WT_INITIAL_MAX_STREAMS_BIDI = 0x2b65;
    public const long SETTINGS_WT_INITIAL_MAX_DATA = 0x2b61;

    public const long WT_CLOSE_SESSION_CAPSULE = 0x2843;
    public const long WT_DRAIN_SESSION_CAPSULE = 0x78ae;

    public const long H3_NO_ERROR = 0x100;
    public const long H3_REQUEST_CANCELLED = 0x10c;

    public const string DRAFT02_REQUEST_HEADER = "sec-webtransport-http3-draft02";
    public const string DRAFT02_RESPONSE_HEADER = "sec-webtransport-http3-draft";

    private static readonly Dictionary<long, string> _settingNames = new()
    {
        [SETTINGS_QPACK_MAX_TABLE_CAPACITY] = "SETTINGS_QPACK_MAX_TABLE_CAPACITY",
        [SETTINGS_MAX_FIELD_SECTION_SIZE] = "SETTINGS_MAX_FIELD_SECTION_SIZE",
        [SETTINGS_QPACK_BLOCKED_STREAMS] = "SETTINGS_QPACK_BLOCKED_STREAMS",
        [SETTINGS_ENABLE_CONNECT_PROTOCOL] = "SETTINGS_ENABLE_CONNECT_PROTOCOL",
        [SETTINGS_H3_DATAGRAM] = "SETTINGS_H3_DATAGRAM (RFC 9297)",
        [SETTINGS_H3_DATAGRAM_DRAFT] = "SETTINGS_H3_DATAGRAM (draft codepoint)",
        [SETTINGS_ENABLE_WEB_TRANSPORT_DRAFT02] = "SETTINGS_ENABLE_WEBTRANSPORT (draft-02..06)",
        [SETTINGS_WEB_TRANSPORT_MAX_SESSIONS_DRAFT07] =
            "SETTINGS_WEBTRANSPORT_MAX_SESSIONS (draft-07..12)",
        [SETTINGS_WT_MAX_SESSIONS_DRAFT13] = "SETTINGS_WT_MAX_SESSIONS (draft-13..14)",
        [SETTINGS_WT_ENABLED_DRAFT15] = "SETTINGS_WT_ENABLED (draft-15..16)",
        [SETTINGS_WT_ENABLED_DRAFT17] = "SETTINGS_WT_ENABLED (draft-17)",
        [SETTINGS_WT_INITIAL_MAX_STREAMS_UNI] = "SETTINGS_WT_INITIAL_MAX_STREAMS_UNI",
        [SETTINGS_WT_INITIAL_MAX_STREAMS_BIDI] = "SETTINGS_WT_INITIAL_MAX_STREAMS_BIDI",
        [SETTINGS_WT_INITIAL_MAX_DATA] = "SETTINGS_WT_INITIAL_MAX_DATA",
    };

    /// <summary>The name this tool knows for a setting id, or null for an unknown or reserved id.</summary>
    public static string? GetSettingName(long id) =>
        _settingNames.TryGetValue(id, out var name) ? name
        : IsGrease(id) ? "GREASE (0x1f * N + 0x21)"
        : null;

    /// <summary>Reserved ids of the form 0x1f * N + 0x21 (RFC 9114 section 7.2.8).</summary>
    public static bool IsGrease(long id) => id >= 0x21 && (id - 0x21) % 0x1f == 0;
}
