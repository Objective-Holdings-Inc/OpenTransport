// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Quic;
using System.Net.Security;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace DraftCapture;

/// <summary>
/// A QUIC listener that speaks just enough HTTP/3 to record what a WebTransport client sends:
/// its SETTINGS, its first request's header section, the streams it opens and the capsules it sends.
/// </summary>
internal sealed class CaptureServer : IAsyncDisposable
{
    private const int MAX_FRAME_PAYLOAD = 64 * 1024;
    private const int FIRST_BYTES_LIMIT = 32;

    private readonly CaptureOptions _options;
    private readonly TestCertificate _certificate;
    private readonly IReadOnlyList<Setting> _serverSettings;
    private readonly string _profileName;
    private readonly TimeProvider _time;
    private readonly List<ConnectionCapture> _captures = [];
    private readonly object _gate = new();
    private readonly TaskCompletionSource _exitRequested = new(
        TaskCreationOptions.RunContinuationsAsynchronously
    );
    private readonly CaptureJsonContext _jsonContext = CaptureJsonContext.Create();
    private JsonElement? _clientReport;
    private int _finishedConnections;
    private QuicListener? _listener;

    public CaptureServer(
        CaptureOptions options,
        TestCertificate certificate,
        IReadOnlyList<Setting> serverSettings,
        string profileName,
        TimeProvider time
    )
    {
        _options = options;
        _certificate = certificate;
        _serverSettings = serverSettings;
        _profileName = profileName;
        _time = time;
    }

    public Task ExitRequested => _exitRequested.Task;

    public void RequestExit() => _exitRequested.TrySetResult();

    public int Port =>
        (
            (IPEndPoint)
                (_listener ?? throw new InvalidOperationException("Not started.")).LocalEndPoint
        ).Port;

    public async Task StartAsync()
    {
        if (!QuicListener.IsSupported)
        {
            throw new PlatformNotSupportedException(
                "System.Net.Quic is not supported here: libmsquic could not be loaded."
            );
        }

        _listener = await QuicListener
            .ListenAsync(
                new QuicListenerOptions
                {
                    ListenEndPoint = new IPEndPoint(
                        _options.QuicAddress ?? IPAddress.IPv6Any,
                        _options.QuicPort
                    ),
                    ApplicationProtocols = [SslApplicationProtocol.Http3],
                    ConnectionOptionsCallback = (_, _, _) =>
                        ValueTask.FromResult(
                            new QuicServerConnectionOptions
                            {
                                DefaultStreamErrorCode = Http3.H3_REQUEST_CANCELLED,
                                DefaultCloseErrorCode = Http3.H3_NO_ERROR,
                                MaxInboundBidirectionalStreams = 100,
                                MaxInboundUnidirectionalStreams = 100,
                                IdleTimeout = TimeSpan.FromSeconds(20),
                                ServerAuthenticationOptions = new SslServerAuthenticationOptions
                                {
                                    ApplicationProtocols = [SslApplicationProtocol.Http3],
                                    ServerCertificate = _certificate.Certificate,
                                },
                            }
                        ),
                }
            )
            .ConfigureAwait(false);
    }

    public async Task AcceptLoopAsync(CancellationToken cancellationToken)
    {
        var listener = _listener ?? throw new InvalidOperationException("Not started.");
        var handlers = new List<Task>();
        try
        {
            while (true)
            {
                var connection = await listener
                    .AcceptConnectionAsync(cancellationToken)
                    .ConfigureAwait(false);
                handlers.Add(HandleConnectionAsync(connection, cancellationToken));
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Shutdown requested; the handlers below record how their connections ended.
        }

        await Task.WhenAll(handlers).ConfigureAwait(false);
    }

    public void AttachReport(JsonElement report)
    {
        lock (_gate)
        {
            _clientReport = report.Clone();
        }

        if (_options.ExitAfterReport)
        {
            _exitRequested.TrySetResult();
        }
    }

    /// <summary>
    /// Writes the final JSON file per connection, with the page's report attached to the connection that
    /// carried a request (or to the last one). A run that never connected gets one file holding only the report.
    /// Call it once every connection handler has finished.
    /// </summary>
    public void Flush()
    {
        lock (_gate)
        {
            var captures = _captures.ToList();
            if (captures.Count == 0 && _clientReport is not null)
            {
                captures.Add(NewCapture("no QUIC connection reached the server; see clientReport"));
            }

            var reportTarget =
                captures.FindLast(c => c.RequestHeaders.Count > 0) ?? captures.LastOrDefault();
            for (var i = 0; i < captures.Count; i++)
            {
                captures[i].ClientReport = ReferenceEquals(captures[i], reportTarget)
                    ? _clientReport
                    : null;
                WriteCapture(captures[i], i + 1);
            }
        }
    }

    private void WriteCapture(ConnectionCapture capture, int number)
    {
        Directory.CreateDirectory(_options.OutDirectory);
        var path = Path.Combine(
            _options.OutDirectory,
            string.Create(CultureInfo.InvariantCulture, $"{_options.Label}-{number}.json")
        );
        File.WriteAllText(path, JsonSerializer.Serialize(capture, _jsonContext.ConnectionCapture));
    }

    private ConnectionCapture NewCapture(string? note = null)
    {
        var capture = new ConnectionCapture
        {
            ClientLabel = _options.Label,
            ClientVersion = _options.ClientVersion,
            QuicDatagramsAdvertised = _options.QuicDatagrams,
            CapturedAt = _time
                .GetUtcNow()
                .ToString("yyyy-MM-ddTHH:mm:ss.ffffffZ", CultureInfo.InvariantCulture),
            ServerProfile = _profileName,
            ServerSettingsSent = [.. _serverSettings.Select(SettingRecord.From)],
        };
        if (note is not null)
        {
            capture.Notes.Add(note);
        }

        return capture;
    }

    private async Task HandleConnectionAsync(
        QuicConnection connection,
        CancellationToken cancellationToken
    )
    {
        ConnectionCapture capture;
        lock (_gate)
        {
            capture = NewCapture();
            capture.Alpn = connection.NegotiatedApplicationProtocol.ToString();
            capture.RemoteEndPoint = connection.RemoteEndPoint.ToString();
            capture.Notes.Add(
                "quicVersion is null: System.Net.Quic does not expose the negotiated QUIC version."
            );
            capture.Notes.Add(
                _options.QuicDatagrams
                    ? "datagramsSeen stays 0 by construction: max_datagram_frame_size is advertised through msquic, "
                        + "but System.Net.Quic has no datagram surface, so received datagrams cannot be counted."
                    : "datagramsSeen stays 0 by construction: this run did not advertise max_datagram_frame_size, "
                        + "so no QUIC datagram can arrive."
            );
            _captures.Add(capture);
        }

        var streamTasks = new List<Task>();
        var ownStreams = new List<QuicStream>();
        try
        {
            await OpenServerStreamsAsync(connection, capture, ownStreams, cancellationToken)
                .ConfigureAwait(false);
            while (true)
            {
                var stream = await connection
                    .AcceptInboundStreamAsync(cancellationToken)
                    .ConfigureAwait(false);
                streamTasks.Add(HandleStreamAsync(stream, capture, cancellationToken));
            }
        }
        catch (QuicException ex)
        {
            Record(
                capture,
                c =>
                    c.ConnectionEnd =
                        $"{ex.QuicError}; application error code {(ex.ApplicationErrorCode is { } code ? "0x" + code.ToString("x", CultureInfo.InvariantCulture) : "none")}; {ex.Message}"
            );
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            Record(capture, c => c.ConnectionEnd = "server shutdown");
        }
        finally
        {
            await Task.WhenAll(streamTasks).ConfigureAwait(false);
            foreach (var own in ownStreams)
            {
                await own.DisposeAsync().ConfigureAwait(false);
            }

            await connection.DisposeAsync().ConfigureAwait(false);
            lock (_gate)
            {
                WriteCapture(capture, _captures.IndexOf(capture) + 1);
            }

            var finished = Interlocked.Increment(ref _finishedConnections);
            if (_options.ExitAfterConnections > 0 && finished >= _options.ExitAfterConnections)
            {
                _exitRequested.TrySetResult();
            }
        }
    }

    private async Task OpenServerStreamsAsync(
        QuicConnection connection,
        ConnectionCapture capture,
        List<QuicStream> ownStreams,
        CancellationToken cancellationToken
    )
    {
        var control = await connection
            .OpenOutboundStreamAsync(QuicStreamType.Unidirectional, cancellationToken)
            .ConfigureAwait(false);
        ownStreams.Add(control);
        await control
            .WriteAsync(
                SettingsFrame.BuildControlStreamPreamble(_serverSettings),
                cancellationToken
            )
            .ConfigureAwait(false);

        foreach (
            var type in new[] { Http3.QPACK_ENCODER_STREAM_TYPE, Http3.QPACK_DECODER_STREAM_TYPE }
        )
        {
            var qpack = await connection
                .OpenOutboundStreamAsync(QuicStreamType.Unidirectional, cancellationToken)
                .ConfigureAwait(false);
            ownStreams.Add(qpack);
            var preamble = new List<byte>();
            Varint.Write(preamble, type);
            await qpack.WriteAsync(preamble.ToArray(), cancellationToken).ConfigureAwait(false);
        }

        Record(
            capture,
            c => c.Notes.Add("server opened control, QPACK encoder and QPACK decoder streams")
        );
    }

    private async Task HandleStreamAsync(
        QuicStream stream,
        ConnectionCapture capture,
        CancellationToken cancellationToken
    )
    {
        await using var _ = stream.ConfigureAwait(false);
        var isUni = stream.Type == QuicStreamType.Unidirectional;
        var record = new StreamRecord { Direction = isUni ? "uni" : "bidi", Kind = "unidentified" };
        Record(capture, c => c.StreamsSeen.Add(record));
        try
        {
            var reader = new WireReader(stream);
            var first = await reader.ReadVarIntAsync(cancellationToken).ConfigureAwait(false);
            if (first is null)
            {
                record.Kind = "empty";
                record.PeerFinished = true;
                return;
            }

            record.TypeOrSignalHex = Hex(first.Value);
            if (isUni)
            {
                await HandleUniStreamAsync(first.Value, reader, record, capture, cancellationToken)
                    .ConfigureAwait(false);
            }
            else if (first.Value == Http3.WEB_TRANSPORT_BIDI_SIGNAL)
            {
                record.Kind = "wt-bidi";
                record.SessionId = await reader
                    .ReadVarIntAsync(cancellationToken)
                    .ConfigureAwait(false);
                await RecordFirstBytesAsync(reader, record, cancellationToken)
                    .ConfigureAwait(false);
            }
            else
            {
                record.Kind = "request";
                await HandleRequestStreamAsync(
                        first.Value,
                        stream,
                        reader,
                        record,
                        capture,
                        cancellationToken
                    )
                    .ConfigureAwait(false);
            }
        }
        catch (Exception ex)
            when (ex is QuicException or EndOfStreamException or InvalidDataException)
        {
            record.Error = ex.Message;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            record.Error = "server shutdown";
        }
    }

    private async Task HandleUniStreamAsync(
        long streamType,
        WireReader reader,
        StreamRecord record,
        ConnectionCapture capture,
        CancellationToken cancellationToken
    )
    {
        switch (streamType)
        {
            case Http3.CONTROL_STREAM_TYPE:
                record.Kind = "control";
                await ReadControlStreamAsync(reader, record, capture, cancellationToken)
                    .ConfigureAwait(false);
                break;
            case Http3.QPACK_ENCODER_STREAM_TYPE:
                record.Kind = "qpack-encoder";
                await DrainAsync(reader, record, cancellationToken).ConfigureAwait(false);
                break;
            case Http3.QPACK_DECODER_STREAM_TYPE:
                record.Kind = "qpack-decoder";
                await DrainAsync(reader, record, cancellationToken).ConfigureAwait(false);
                break;
            case Http3.WEB_TRANSPORT_UNI_STREAM_TYPE:
                record.Kind = "wt-uni";
                record.SessionId = await reader
                    .ReadVarIntAsync(cancellationToken)
                    .ConfigureAwait(false);
                await RecordFirstBytesAsync(reader, record, cancellationToken)
                    .ConfigureAwait(false);
                break;
            default:
                record.Kind = "unknown-uni";
                await RecordFirstBytesAsync(reader, record, cancellationToken)
                    .ConfigureAwait(false);
                break;
        }
    }

    private async Task ReadControlStreamAsync(
        WireReader reader,
        StreamRecord record,
        ConnectionCapture capture,
        CancellationToken cancellationToken
    )
    {
        var seenSettings = false;
        while (await reader.ReadVarIntAsync(cancellationToken).ConfigureAwait(false) is { } type)
        {
            var length =
                await reader.ReadVarIntAsync(cancellationToken).ConfigureAwait(false)
                ?? throw new EndOfStreamException("Control stream frame has no length.");
            if (length > MAX_FRAME_PAYLOAD)
            {
                throw new InvalidDataException(
                    $"Control frame 0x{type:x} is {length} bytes; limit {MAX_FRAME_PAYLOAD}."
                );
            }

            var payload = await reader
                .ReadExactAsync((int)length, cancellationToken)
                .ConfigureAwait(false);
            record.FrameTypes.Add(Hex(type));
            if (type != Http3.SETTINGS_FRAME)
            {
                continue;
            }

            if (seenSettings)
            {
                Record(capture, c => c.Notes.Add("peer sent a second SETTINGS frame"));
                continue;
            }

            seenSettings = true;
            var settings = SettingsFrame.Parse(payload);
            Record(
                capture,
                c =>
                {
                    c.PeerSettingsPayloadHex = Convert.ToHexString(payload).ToLowerInvariant();
                    c.PeerSettings.AddRange(settings.Select(SettingRecord.From));
                    foreach (var duplicate in settings.GroupBy(s => s.Id).Where(g => g.Count() > 1))
                    {
                        c.Notes.Add(
                            $"peer sent setting 0x{duplicate.Key:x} {duplicate.Count()} times"
                        );
                    }
                }
            );
        }

        record.PeerFinished = true;
    }

    private async Task HandleRequestStreamAsync(
        long firstFrameType,
        QuicStream stream,
        WireReader reader,
        StreamRecord record,
        ConnectionCapture capture,
        CancellationToken cancellationToken
    )
    {
        var sawHeaders = false;
        long? frameType = firstFrameType;
        while (frameType is { } type)
        {
            var length =
                await reader.ReadVarIntAsync(cancellationToken).ConfigureAwait(false)
                ?? throw new EndOfStreamException("Request stream frame has no length.");
            if (length > MAX_FRAME_PAYLOAD)
            {
                throw new InvalidDataException(
                    $"Frame 0x{type:x} is {length} bytes; limit {MAX_FRAME_PAYLOAD}."
                );
            }

            var payload = await reader
                .ReadExactAsync((int)length, cancellationToken)
                .ConfigureAwait(false);
            record.FrameTypes.Add(Hex(type));
            if (type == Http3.HEADERS_FRAME && !sawHeaders)
            {
                sawHeaders = true;
                await AnswerRequestAsync(stream, payload, capture, cancellationToken)
                    .ConfigureAwait(false);
            }
            else if (type == Http3.DATA_FRAME)
            {
                RecordCapsules(payload, record);
            }

            frameType = await reader.ReadVarIntAsync(cancellationToken).ConfigureAwait(false);
        }

        record.PeerFinished = true;
    }

    private async Task AnswerRequestAsync(
        QuicStream stream,
        byte[] headerSection,
        ConnectionCapture capture,
        CancellationToken cancellationToken
    )
    {
        List<HeaderField> fields;
        try
        {
            fields = QpackDecoder.Decode(headerSection);
        }
        catch (InvalidDataException ex)
        {
            Record(
                capture,
                c =>
                {
                    c.Notes.Add($"request field section could not be decoded: {ex.Message}");
                    c.Notes.Add(
                        "raw field section hex: "
                            + Convert.ToHexString(headerSection).ToLowerInvariant()
                    );
                }
            );
            stream.Abort(QuicAbortDirection.Both, 0x200);
            return;
        }

        Record(
            capture,
            c =>
            {
                c.RequestFieldSectionHex = Convert.ToHexString(headerSection).ToLowerInvariant();
                c.RequestHeaders.AddRange(
                    fields.Select(f => new HeaderRecord { Name = f.Name, Value = f.Value })
                );
            }
        );

        var isConnect = fields.Any(f => f.Name == ":method" && f.Value == "CONNECT");
        var hasProtocol = fields.Any(f => f.Name == ":protocol");
        var extra = new List<HeaderField>();
        var status = 200;
        if (!isConnect || !hasProtocol)
        {
            status = 400;
        }
        else
        {
            if (
                _options.Draft02ResponseHeader
                && fields.Any(f => f.Name == Http3.DRAFT02_REQUEST_HEADER)
            )
            {
                extra.Add(new HeaderField(Http3.DRAFT02_RESPONSE_HEADER, "draft02"));
            }

            var offered = fields.FirstOrDefault(f => f.Name == "wt-available-protocols");
            if (
                _options.EchoWtProtocol
                && offered.Name is not null
                && StructuredString.TryReadFirst(offered.Value, out var chosen)
            )
            {
                extra.Add(new HeaderField("wt-protocol", StructuredString.Quote(chosen)));
            }
        }

        var section = QpackEncoder.EncodeResponse(status, extra);
        var frame = SettingsFrame.BuildFrame(Http3.HEADERS_FRAME, section);
        await stream.WriteAsync(frame, cancellationToken).ConfigureAwait(false);
        Record(
            capture,
            c =>
                c.ResponseSent =
                    status.ToString(CultureInfo.InvariantCulture)
                    + (
                        extra.Count == 0
                            ? ""
                            : " + " + string.Join(", ", extra.Select(f => $"{f.Name}: {f.Value}"))
                    )
        );
    }

    private static void RecordCapsules(byte[] payload, StreamRecord record)
    {
        var rest = payload.AsSpan();
        while (Varint.TryRead(rest, out var capsuleType, out var typeLength))
        {
            rest = rest[typeLength..];
            if (!Varint.TryRead(rest, out var capsuleLength, out var lengthLength))
            {
                record.CapsuleTypes.Add(Hex(capsuleType) + " (truncated)");
                return;
            }

            rest = rest[lengthLength..];
            record.CapsuleTypes.Add(Hex(capsuleType));
            if (capsuleLength > rest.Length)
            {
                return;
            }

            rest = rest[(int)capsuleLength..];
        }
    }

    private static async Task RecordFirstBytesAsync(
        WireReader reader,
        StreamRecord record,
        CancellationToken cancellationToken
    )
    {
        var bytes = await reader
            .ReadSomeAsync(FIRST_BYTES_LIMIT, cancellationToken)
            .ConfigureAwait(false);
        record.FirstBytesHex = Convert.ToHexString(bytes).ToLowerInvariant();
        if (bytes.Length == 0)
        {
            record.PeerFinished = true;
        }
    }

    private static async Task DrainAsync(
        WireReader reader,
        StreamRecord record,
        CancellationToken cancellationToken
    )
    {
        while (
            (await reader.ReadSomeAsync(4096, cancellationToken).ConfigureAwait(false)).Length > 0
        ) { }

        record.PeerFinished = true;
    }

    private void Record(ConnectionCapture capture, Action<ConnectionCapture> change)
    {
        lock (_gate)
        {
            change(capture);
        }
    }

    private static string Hex(long value) =>
        "0x" + value.ToString("x", CultureInfo.InvariantCulture);

    public async ValueTask DisposeAsync()
    {
        if (_listener is not null)
        {
            await _listener.DisposeAsync().ConfigureAwait(false);
        }
    }
}
