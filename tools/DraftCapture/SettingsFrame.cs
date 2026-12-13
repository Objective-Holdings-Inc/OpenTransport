// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Collections.Generic;
using System.IO;

namespace DraftCapture;

/// <summary>One id/value pair of an HTTP/3 SETTINGS frame.</summary>
internal readonly record struct Setting(long Id, long Value);

/// <summary>Parses and builds HTTP/3 frames and SETTINGS payloads.</summary>
internal static class SettingsFrame
{
    /// <summary>Parses a SETTINGS payload into every id/value pair in wire order, unknown ids included.</summary>
    public static List<Setting> Parse(ReadOnlySpan<byte> payload)
    {
        var settings = new List<Setting>();
        while (!payload.IsEmpty)
        {
            if (!Varint.TryRead(payload, out var id, out var idLength))
            {
                throw new InvalidDataException("Truncated SETTINGS identifier.");
            }

            payload = payload[idLength..];
            if (!Varint.TryRead(payload, out var value, out var valueLength))
            {
                throw new InvalidDataException(
                    $"Truncated SETTINGS value for identifier 0x{id:x}."
                );
            }

            payload = payload[valueLength..];
            settings.Add(new Setting(id, value));
        }

        return settings;
    }

    public static byte[] BuildPayload(IEnumerable<Setting> settings)
    {
        var bytes = new List<byte>();
        foreach (var setting in settings)
        {
            Varint.Write(bytes, setting.Id);
            Varint.Write(bytes, setting.Value);
        }

        return [.. bytes];
    }

    /// <summary>A complete frame: type varint, length varint, payload.</summary>
    public static byte[] BuildFrame(long frameType, ReadOnlySpan<byte> payload)
    {
        var bytes = new List<byte>();
        Varint.Write(bytes, frameType);
        Varint.Write(bytes, payload.Length);
        foreach (var b in payload)
        {
            bytes.Add(b);
        }

        return [.. bytes];
    }

    /// <summary>The bytes of a control stream's opening: the stream type followed by a SETTINGS frame.</summary>
    public static byte[] BuildControlStreamPreamble(IEnumerable<Setting> settings)
    {
        var bytes = new List<byte>();
        Varint.Write(bytes, Http3.CONTROL_STREAM_TYPE);
        bytes.AddRange(BuildFrame(Http3.SETTINGS_FRAME, BuildPayload(settings)));
        return [.. bytes];
    }

    /// <summary>Reads one frame from the start of a buffer; false when the buffer holds only part of it.</summary>
    public static bool TryReadFrame(
        ReadOnlySpan<byte> source,
        out long frameType,
        out ReadOnlySpan<byte> payload,
        out int consumed
    )
    {
        frameType = 0;
        payload = default;
        consumed = 0;
        if (!Varint.TryRead(source, out var type, out var typeLength))
        {
            return false;
        }

        if (!Varint.TryRead(source[typeLength..], out var length, out var lengthLength))
        {
            return false;
        }

        var start = typeLength + lengthLength;
        if (length > source.Length - start)
        {
            return false;
        }

        frameType = type;
        payload = source.Slice(start, (int)length);
        consumed = start + (int)length;
        return true;
    }
}
