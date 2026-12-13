// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace DraftCapture;

/// <summary>
/// Turns on QUIC datagram receive (the <c>max_datagram_frame_size</c> transport parameter) for every
/// connection the process accepts, through msquic's public C API. System.Net.Quic has no public
/// datagram surface, and some clients (Firefox) refuse a WebTransport session when the server does not
/// advertise QUIC datagrams. Struct layout and constants come from <c>msquic.h</c> (release 2.6).
/// </summary>
[SupportedOSPlatform("linux")]
internal static unsafe partial class MsQuicDatagrams
{
    private const string LIBRARY = "libmsquic.so.2";
    private const uint QUIC_API_VERSION_2 = 2;
    private const uint QUIC_PARAM_GLOBAL_SETTINGS = 0x01000005;

    // Index of SetParam in QUIC_API_TABLE: SetContext, GetContext, SetCallbackHandler, SetParam.
    private const int SET_PARAM_SLOT = 3;

    // Bit position of DatagramReceiveEnabled in QUIC_SETTINGS.IsSet.
    private const int DATAGRAM_RECEIVE_ENABLED_IS_SET_BIT = 27;

    // Bit position of DatagramReceiveEnabled in the byte bit-field that follows MaximumMtu.
    private const byte DATAGRAM_RECEIVE_ENABLED_FIELD_BIT = 1 << 3;

    [StructLayout(LayoutKind.Sequential)]
    private struct QuicSettings
    {
        public ulong IsSetFlags;
        public ulong MaxBytesPerKey;
        public ulong HandshakeIdleTimeoutMs;
        public ulong IdleTimeoutMs;
        public ulong MtuDiscoverySearchCompleteTimeoutUs;
        public uint TlsClientMaxSendBuffer;
        public uint TlsServerMaxSendBuffer;
        public uint StreamRecvWindowDefault;
        public uint StreamRecvBufferDefault;
        public uint ConnFlowControlWindow;
        public uint MaxWorkerQueueDelayUs;
        public uint MaxStatelessOperations;
        public uint InitialWindowPackets;
        public uint SendIdleTimeoutMs;
        public uint InitialRttMs;
        public uint MaxAckDelayMs;
        public uint DisconnectTimeoutMs;
        public uint KeepAliveIntervalMs;
        public ushort CongestionControlAlgorithm;
        public ushort PeerBidiStreamCount;
        public ushort PeerUnidiStreamCount;
        public ushort MaxBindingStatelessOperations;
        public ushort StatelessOperationExpirationMs;
        public ushort MinimumMtu;
        public ushort MaximumMtu;
        public byte FieldBits;
        public byte MaxOperationsPerDrain;
        public byte MtuDiscoveryMissingProbeCount;
        public uint DestCidUpdateIdleTimeoutMs;
        public ulong Flags;
        public uint StreamRecvWindowBidiLocalDefault;
        public uint StreamRecvWindowBidiRemoteDefault;
        public uint StreamRecvWindowUnidiDefault;
    }

    [LibraryImport(LIBRARY)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static partial uint MsQuicOpenVersion(uint version, out nint api);

    /// <summary>Sets the process-wide default so connections created afterwards advertise datagram support.</summary>
    public static void EnableReceiveByDefault()
    {
        var status = MsQuicOpenVersion(QUIC_API_VERSION_2, out var api);
        if (status != 0)
        {
            throw new InvalidOperationException(
                $"MsQuicOpenVersion failed with status 0x{status:x}."
            );
        }

        // The function table is deliberately never closed: closing the last reference would uninitialize
        // msquic and drop the setting before System.Net.Quic opens its own reference.
        var setParam = ((delegate* unmanaged[Cdecl]<nint, uint, uint, void*, uint>*)api)[
            SET_PARAM_SLOT
        ];
        var settings = new QuicSettings
        {
            IsSetFlags = 1UL << DATAGRAM_RECEIVE_ENABLED_IS_SET_BIT,
            FieldBits = DATAGRAM_RECEIVE_ENABLED_FIELD_BIT,
        };
        var result = setParam(0, QUIC_PARAM_GLOBAL_SETTINGS, (uint)sizeof(QuicSettings), &settings);
        if (result != 0)
        {
            throw new InvalidOperationException(
                $"msquic refused the global datagram setting with status 0x{result:x}."
            );
        }
    }
}
