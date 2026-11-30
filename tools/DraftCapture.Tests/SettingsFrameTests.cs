using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using TUnit.Assertions;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace DraftCapture.Tests;

internal sealed class SettingsFrameTests
{
    [Test]
    public async Task ParsesChromeSettingsIncludingTheGreaseEntry()
    {
        var settings = SettingsFrame.Parse(Convert.FromHexString(CapturedVectors.CHROME_SETTINGS));

        await Assert.That(settings.Count).IsEqualTo(7);
        await Assert
            .That(settings[0])
            .IsEqualTo(new Setting(Http3.SettingsQpackMaxTableCapacity, 65_536));
        await Assert
            .That(settings[1])
            .IsEqualTo(new Setting(Http3.SettingsMaxFieldSectionSize, 16_384));
        await Assert
            .That(settings[2])
            .IsEqualTo(new Setting(Http3.SettingsQpackBlockedStreams, 100));
        await Assert.That(settings[3]).IsEqualTo(new Setting(Http3.SettingsH3Datagram, 1));
        await Assert.That(settings[4]).IsEqualTo(new Setting(Http3.SettingsH3DatagramDraft, 1));
        await Assert
            .That(settings[5])
            .IsEqualTo(new Setting(Http3.SettingsEnableWebTransportDraft02, 1));
        await Assert.That(Http3.IsGrease(settings[6].Id)).IsTrue();
        await Assert.That(Http3.GetSettingName(settings[6].Id)).Contains("GREASE");
    }

    [Test]
    public async Task ParsesFirefoxSettings()
    {
        var settings = SettingsFrame.Parse(Convert.FromHexString(CapturedVectors.FIREFOX_SETTINGS));

        await Assert.That(settings.Count).IsEqualTo(6);
        await Assert
            .That(settings[0])
            .IsEqualTo(new Setting(Http3.SettingsQpackMaxTableCapacity, 65_536));
        await Assert
            .That(settings[1])
            .IsEqualTo(new Setting(Http3.SettingsQpackBlockedStreams, 20));
        await Assert
            .That(settings[2])
            .IsEqualTo(new Setting(Http3.SettingsEnableWebTransportDraft02, 1));
        await Assert.That(settings[3]).IsEqualTo(new Setting(Http3.SettingsH3DatagramDraft, 1));
        await Assert.That(settings[4]).IsEqualTo(new Setting(Http3.SettingsH3Datagram, 1));
        await Assert
            .That(settings[5])
            .IsEqualTo(new Setting(Http3.SettingsEnableConnectProtocol, 1));
    }

    [Test]
    public async Task ParsesWtransportSettingsIncludingAnEightByteIdentifier()
    {
        var settings = SettingsFrame.Parse(
            Convert.FromHexString(CapturedVectors.WTRANSPORT_SETTINGS)
        );

        await Assert.That(settings.Count).IsEqualTo(6);
        await Assert
            .That(settings[0])
            .IsEqualTo(new Setting(Http3.SettingsEnableWebTransportDraft02, 1));
        await Assert.That(settings[1]).IsEqualTo(new Setting(Http3.SettingsH3Datagram, 1));
        await Assert
            .That(settings[2])
            .IsEqualTo(new Setting(Http3.SettingsQpackMaxTableCapacity, 0));
        await Assert
            .That(settings[3])
            .IsEqualTo(new Setting(Http3.SettingsWebTransportMaxSessionsDraft07, 1));
        await Assert
            .That(settings[4])
            .IsEqualTo(new Setting(Http3.SettingsEnableConnectProtocol, 1));
        await Assert.That(settings[5]).IsEqualTo(new Setting(Http3.SettingsQpackBlockedStreams, 0));
    }

    [Test]
    [Arguments("01")]
    [Arguments("0180")]
    [Arguments("0100ab6037")]
    public async Task RefusesTruncatedSettings(string hex)
    {
        await Assert
            .That(() => SettingsFrame.Parse(Convert.FromHexString(hex)))
            .Throws<InvalidDataException>();
    }

    [Test]
    public async Task KeepsUnknownIdentifiersAndWireOrder()
    {
        var unknown = new List<Setting>
        {
            new(0x1234, 7),
            new(Http3.SettingsH3Datagram, 1),
            new(0x3fff_ffff_ffff, 99),
        };

        var parsed = SettingsFrame.Parse(SettingsFrame.BuildPayload(unknown));

        await Assert.That(parsed.SequenceEqual(unknown)).IsTrue();
        await Assert.That(Http3.GetSettingName(0x1234)).IsNull();
    }

    [Test]
    public async Task BuildsAControlStreamOpeningWithTheStreamTypeFirst()
    {
        var bytes = SettingsFrame.BuildControlStreamPreamble([
            new Setting(Http3.SettingsH3Datagram, 1),
        ]);

        // stream type 0x00, frame type 0x04, length 2, id 0x33, value 1
        await Assert.That(Convert.ToHexString(bytes)).IsEqualTo("0004023301");
    }

    private static (bool Read, long Type, string PayloadHex, int Consumed) ReadWhole(byte[] frame)
    {
        var read = SettingsFrame.TryReadFrame(
            frame,
            out var type,
            out var payload,
            out var consumed
        );
        return (read, type, Convert.ToHexString(payload), consumed);
    }

    [Test]
    public async Task ReadsOneFrameAndReportsThePartialOne()
    {
        var frame = SettingsFrame.BuildFrame(Http3.SettingsFrame, Convert.FromHexString("3301"));

        var (whole, type, payloadHex, consumed) = ReadWhole(frame);
        var partial = SettingsFrame.TryReadFrame(
            frame.AsSpan(0, frame.Length - 1),
            out _,
            out _,
            out _
        );

        await Assert.That(whole).IsTrue();
        await Assert.That(type).IsEqualTo(Http3.SettingsFrame);
        await Assert.That(payloadHex).IsEqualTo("3301");
        await Assert.That(consumed).IsEqualTo(frame.Length);
        await Assert.That(partial).IsFalse();
    }
}
