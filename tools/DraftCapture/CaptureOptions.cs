// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;

namespace DraftCapture;

/// <summary>Command-line options. Every value has an explicit flag; nothing is hard-coded to a port or path.</summary>
internal sealed class CaptureOptions
{
    public string Label { get; private set; } = "unlabeled";
    public string ClientVersion { get; private set; } = "unknown";
    public string OutDirectory { get; private set; } = "captures";
    public string ReadyFile { get; private set; } = "ready.json";
    public string Profile { get; private set; } = "all";
    public IReadOnlyList<Setting>? CustomSettings { get; private set; }
    public bool NoBase { get; private set; }
    public long MaxSessions { get; private set; } = 1;
    public long InitialMaxStreams { get; private set; } = 100;
    public long InitialMaxData { get; private set; } = 1 << 20;
    public bool Draft02ResponseHeader { get; private set; } = true;
    public bool EchoWtProtocol { get; private set; } = true;
    public bool QuicDatagrams { get; private set; } = true;
    public int QuicPort { get; private set; }
    public int HttpPort { get; private set; }
    public string PageAddress { get; private set; } = "127.0.0.1";
    public bool PageHttps { get; private set; }
    public IList<string> SubjectAlternativeNames { get; } = [];
    public int ExitAfterConnections { get; private set; }
    public bool ExitAfterReport { get; private set; }
    public TimeSpan MaxRuntime { get; private set; } = TimeSpan.FromSeconds(60);
    public TimeSpan Linger { get; private set; } = TimeSpan.FromSeconds(3);
    public bool PrintProfiles { get; private set; }
    public string? CertificatePath { get; private set; }
    public string? KeyPath { get; private set; }
    public string? WriteCertDirectory { get; private set; }
    public IPAddress? QuicAddress { get; private set; }

    public static CaptureOptions Parse(string[] args)
    {
        var options = new CaptureOptions();
        for (var i = 0; i < args.Length; i++)
        {
            var name = args[i];
            switch (name)
            {
                case "--no-base":
                    options.NoBase = true;
                    break;
                case "--no-draft02-response-header":
                    options.Draft02ResponseHeader = false;
                    break;
                case "--page-https":
                    options.PageHttps = true;
                    break;
                case "--no-quic-datagrams":
                    options.QuicDatagrams = false;
                    break;
                case "--no-echo-wt-protocol":
                    options.EchoWtProtocol = false;
                    break;
                case "--exit-after-report":
                    options.ExitAfterReport = true;
                    break;
                case "--list-profiles":
                    options.PrintProfiles = true;
                    break;
                default:
                    var value =
                        i + 1 < args.Length
                            ? args[++i]
                            : throw new ArgumentException($"Option {name} needs a value.");
                    options.Apply(name, value);
                    break;
            }
        }

        return options;
    }

    private void Apply(string name, string value)
    {
        switch (name)
        {
            case "--label":
                Label = value;
                break;
            case "--client-version":
                ClientVersion = value;
                break;
            case "--san":
                SubjectAlternativeNames.Add(value);
                break;
            case "--quic-port":
                QuicPort = int.Parse(value, CultureInfo.InvariantCulture);
                break;
            case "--http-port":
                HttpPort = int.Parse(value, CultureInfo.InvariantCulture);
                break;
            case "--cert":
                CertificatePath = value;
                break;
            case "--key":
                KeyPath = value;
                break;
            case "--write-cert":
                WriteCertDirectory = value;
                break;
            case "--quic-address":
                QuicAddress = IPAddress.Parse(value);
                break;
            case "--page-address":
                PageAddress = value;
                break;
            case "--out":
                OutDirectory = value;
                break;
            case "--ready-file":
                ReadyFile = value;
                break;
            case "--profile":
                Profile = value;
                break;
            case "--settings":
                CustomSettings = DraftProfiles.ParseSettingsList(value);
                Profile = "custom";
                break;
            case "--wt-max-sessions":
                MaxSessions = long.Parse(value, System.Globalization.CultureInfo.InvariantCulture);
                break;
            case "--wt-initial-max-streams":
                InitialMaxStreams = long.Parse(
                    value,
                    System.Globalization.CultureInfo.InvariantCulture
                );
                break;
            case "--wt-initial-max-data":
                InitialMaxData = long.Parse(
                    value,
                    System.Globalization.CultureInfo.InvariantCulture
                );
                break;
            case "--exit-after-connections":
                ExitAfterConnections = int.Parse(
                    value,
                    System.Globalization.CultureInfo.InvariantCulture
                );
                break;
            case "--max-seconds":
                MaxRuntime = TimeSpan.FromSeconds(
                    double.Parse(value, System.Globalization.CultureInfo.InvariantCulture)
                );
                break;
            case "--linger-seconds":
                Linger = TimeSpan.FromSeconds(
                    double.Parse(value, System.Globalization.CultureInfo.InvariantCulture)
                );
                break;
            default:
                throw new ArgumentException($"Unknown option {name}.");
        }
    }
}
