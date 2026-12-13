// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace DraftCapture;

/// <summary>A named set of server SETTINGS entries that advertises one draft family (or all of them).</summary>
internal sealed record DraftProfile(
    string Name,
    string Description,
    IReadOnlyList<Setting> Settings
);

internal static class DraftProfiles
{
    /// <summary>Always sent unless the run asks for none: no QPACK dynamic table and Extended CONNECT enabled.</summary>
    public static IReadOnlyList<Setting> Base { get; } =
    [
        new(Http3.SETTINGS_QPACK_MAX_TABLE_CAPACITY, 0),
        new(Http3.SETTINGS_QPACK_BLOCKED_STREAMS, 0),
        new(Http3.SETTINGS_ENABLE_CONNECT_PROTOCOL, 1),
    ];

    public static IReadOnlyList<DraftProfile> Build(
        long maxSessions,
        long initialMaxStreams,
        long initialMaxData
    )
    {
        DraftProfile draft02 = new(
            "draft02",
            "draft-02..06 line: draft H3_DATAGRAM 0xffd277 and SETTINGS_ENABLE_WEBTRANSPORT 0x2b603742",
            [
                new(Http3.SETTINGS_H3_DATAGRAM_DRAFT, 1),
                new(Http3.SETTINGS_ENABLE_WEB_TRANSPORT_DRAFT02, 1),
            ]
        );
        DraftProfile draft02Rfc9297 = new(
            "draft02-rfc9297",
            "draft-02 WebTransport codepoint with the RFC 9297 H3_DATAGRAM codepoint 0x33",
            [
                new(Http3.SETTINGS_H3_DATAGRAM, 1),
                new(Http3.SETTINGS_ENABLE_WEB_TRANSPORT_DRAFT02, 1),
            ]
        );
        DraftProfile draft07 = new(
            "draft07",
            "draft-07..12 line: SETTINGS_WEBTRANSPORT_MAX_SESSIONS 0xc671706a",
            [
                new(Http3.SETTINGS_H3_DATAGRAM, 1),
                new(Http3.SETTINGS_WEB_TRANSPORT_MAX_SESSIONS_DRAFT07, maxSessions),
            ]
        );
        DraftProfile draft13 = new(
            "draft13",
            "draft-13..14 line: SETTINGS_WT_MAX_SESSIONS 0x14e9cd29",
            [
                new(Http3.SETTINGS_H3_DATAGRAM, 1),
                new(Http3.SETTINGS_WT_MAX_SESSIONS_DRAFT13, maxSessions),
            ]
        );
        DraftProfile draft15 = new(
            "draft15",
            "draft-15..16 line: SETTINGS_WT_ENABLED 0x2c7cf000",
            [new(Http3.SETTINGS_H3_DATAGRAM, 1), new(Http3.SETTINGS_WT_ENABLED_DRAFT15, 1)]
        );
        DraftProfile draft17 = new(
            "draft17",
            "draft-17: SETTINGS_WT_ENABLED 0x20b8933b plus the initial flow-control settings",
            [
                new(Http3.SETTINGS_H3_DATAGRAM, 1),
                new(Http3.SETTINGS_WT_ENABLED_DRAFT17, 1),
                new(Http3.SETTINGS_WT_INITIAL_MAX_STREAMS_UNI, initialMaxStreams),
                new(Http3.SETTINGS_WT_INITIAL_MAX_STREAMS_BIDI, initialMaxStreams),
                new(Http3.SETTINGS_WT_INITIAL_MAX_DATA, initialMaxData),
            ]
        );
        DraftProfile none = new(
            "none",
            "no WebTransport or datagram codepoint (negative control)",
            []
        );

        DraftProfile[] single = [draft02, draft02Rfc9297, draft07, draft13, draft15, draft17];
        var all = new DraftProfile(
            "all",
            "union of every codepoint of the profiles below (draft-02 line first)",
            [
                .. single
                    .Where(p => p.Name != "draft02-rfc9297")
                    .SelectMany(p => p.Settings)
                    .DistinctBy(s => s.Id),
            ]
        );
        return [all, .. single, none];
    }

    /// <summary>Parses "0x2b603742=1,0x33=1" (ids hex with 0x, or decimal) into settings.</summary>
    public static List<Setting> ParseSettingsList(string text)
    {
        var settings = new List<Setting>();
        foreach (
            var pair in text.Split(
                ',',
                StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries
            )
        )
        {
            var parts = pair.Split('=', 2);
            if (parts.Length != 2)
            {
                throw new FormatException($"Setting '{pair}' is not id=value.");
            }

            settings.Add(new Setting(ParseNumber(parts[0]), ParseNumber(parts[1])));
        }

        return settings;
    }

    private static long ParseNumber(string text) =>
        text.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
            ? long.Parse(
                text.AsSpan(2),
                NumberStyles.AllowHexSpecifier,
                CultureInfo.InvariantCulture
            )
            : long.Parse(text, CultureInfo.InvariantCulture);
}
