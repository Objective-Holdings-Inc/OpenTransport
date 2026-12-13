// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace DraftCapture;

internal sealed class SettingRecord
{
    public required long Id { get; init; }
    public required string Hex { get; init; }
    public required long Value { get; init; }
    public string? KnownName { get; init; }

    public static SettingRecord From(Setting setting) =>
        new()
        {
            Id = setting.Id,
            Hex = "0x" + setting.Id.ToString("x", CultureInfo.InvariantCulture),
            Value = setting.Value,
            KnownName = Http3.GetSettingName(setting.Id),
        };
}

internal sealed class HeaderRecord
{
    public required string Name { get; init; }
    public required string Value { get; init; }
}

internal sealed class StreamRecord
{
    /// <summary>"uni" or "bidi".</summary>
    public required string Direction { get; init; }

    /// <summary>What the stream turned out to be, for example "control", "qpack-encoder", "request", "wt-bidi", "wt-uni".</summary>
    public required string Kind { get; set; }

    public string? TypeOrSignalHex { get; set; }
    public long? SessionId { get; set; }

    /// <summary>First payload bytes after the WebTransport stream header, as lowercase hex.</summary>
    public string? FirstBytesHex { get; set; }

    public List<string> FrameTypes { get; } = [];
    public List<string> CapsuleTypes { get; } = [];
    public bool? PeerFinished { get; set; }
    public string? Error { get; set; }
}

/// <summary>Everything one QUIC connection told us. One JSON file per connection.</summary>
internal sealed class ConnectionCapture
{
    public int Schema { get; init; } = 1;
    public required string ClientLabel { get; init; }
    public required string ClientVersion { get; init; }
    public required string CapturedAt { get; init; }
    public string? QuicVersion { get; set; }
    public string? Alpn { get; set; }

    /// <summary>Whether this server advertised the QUIC max_datagram_frame_size transport parameter.</summary>
    public bool QuicDatagramsAdvertised { get; init; }
    public string? RemoteEndPoint { get; set; }
    public required string ServerProfile { get; init; }
    public required List<SettingRecord> ServerSettingsSent { get; init; }
    public List<SettingRecord> PeerSettings { get; } = [];

    /// <summary>The peer's SETTINGS frame payload exactly as received, lowercase hex.</summary>
    public string? PeerSettingsPayloadHex { get; set; }
    public List<HeaderRecord> RequestHeaders { get; } = [];

    /// <summary>The first request's QPACK encoded field section exactly as received, lowercase hex.</summary>
    public string? RequestFieldSectionHex { get; set; }
    public string? ResponseSent { get; set; }
    public List<StreamRecord> StreamsSeen { get; } = [];
    public long DatagramsSeen { get; set; }
    public string? ConnectionEnd { get; set; }
    public JsonElement? ClientReport { get; set; }
    public List<string> Notes { get; } = [];
}

internal sealed class ReadyInfo
{
    public required int QuicPort { get; init; }
    public required int HttpPort { get; init; }
    public required string PageScheme { get; init; }
    public required string CertSha256Hex { get; init; }
    public required string CertSha256Base64 { get; init; }
    public required string SpkiSha256Base64 { get; init; }
    public required string CertPemPath { get; init; }

    /// <summary>
    /// Writes the file under a pending name and renames it, so a reader that sees <paramref name="path"/> always sees
    /// all of it (the capture window reads the bound ports from it the moment it appears).
    /// </summary>
    public async Task WriteAsync(string path)
    {
        var pending = path + ".pending";
        await File.WriteAllTextAsync(
                pending,
                JsonSerializer.Serialize(this, CaptureJsonContext.Create().ReadyInfo)
            )
            .ConfigureAwait(false);
        File.Move(pending, path, overwrite: true);
    }
}

[JsonSerializable(typeof(ConnectionCapture))]
[JsonSerializable(typeof(ReadyInfo))]
internal sealed partial class CaptureJsonContext : JsonSerializerContext
{
    /// <summary>The one form every capture and ready file is written in.</summary>
    public static CaptureJsonContext Create() =>
        new(
            new JsonSerializerOptions
            {
                WriteIndented = true,
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
                Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            }
        );
}
