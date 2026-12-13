using System;
using System.Linq;
using System.Threading.Tasks;
using TUnit.Assertions;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace CaptureWindow.Tests;

internal sealed class PortOptionTests
{
    // 192.0.2.0/24 is the documentation range: Parse only reads it and nothing here binds it.
    private static readonly string[] _required =
    [
        "--address",
        "192.0.2.10",
        "--capture-dll",
        "capture.dll",
        "--cert",
        "cert.pem",
        "--key",
        "cert.key",
        "--out",
        "out",
    ];

    [Test]
    public async Task WithoutPortFlagsEveryPortIsZeroSoTheOperatingSystemPicksIt()
    {
        var options = WindowOptions.Parse(_required);

        await Assert.That(options.QuicPort).IsEqualTo(0);
        await Assert.That(options.PagePort).IsEqualTo(0);
        await Assert.That(options.ControlPort).IsEqualTo(0);
    }

    [Test]
    public async Task APortFlagStillOverridesItsPortAndOnlyThatPort()
    {
        var options = WindowOptions.Parse([.. _required, "--quic-port", "50111"]);
        await Assert.That(options.QuicPort).IsEqualTo(50111);
        await Assert.That(options.PagePort).IsEqualTo(0);
        await Assert.That(options.ControlPort).IsEqualTo(0);

        options = WindowOptions.Parse([
            .. _required,
            "--page-port",
            "50112",
            "--control-port",
            "50113",
        ]);
        await Assert.That(options.QuicPort).IsEqualTo(0);
        await Assert.That(options.PagePort).IsEqualTo(50112);
        await Assert.That(options.ControlPort).IsEqualTo(50113);
    }

    private static string[] WithAddress(string address) =>
        [.. _required.Select(a => a == "192.0.2.10" ? address : a)];

    [Test]
    [Arguments("127.0.0.1")]
    [Arguments("::1")]
    [Arguments("0.0.0.0")]
    [Arguments("::")]
    [Arguments("::%1")]
    [Arguments("::ffff:0.0.0.0")]
    [Arguments("::ffff:127.0.0.1")]
    [Arguments("255.255.255.255")]
    [Arguments("224.0.0.251")]
    [Arguments("239.255.255.250")]
    [Arguments("ff02::1")]
    public async Task AnAddressThatIsNotOneConcreteAddressOfTheMachineIsRefused(string address)
    {
        await Assert
            .That(() => WindowOptions.Parse(WithAddress(address)))
            .Throws<ArgumentException>()
            .WithMessageContaining(
                "--address must be one concrete address",
                StringComparison.Ordinal
            );
    }

    [Test]
    [Arguments("192.0.2.10")]
    [Arguments("2001:db8::10")]
    [Arguments("::ffff:192.0.2.10")]
    public async Task AConcreteAddressIsKeptAsWritten(string address)
    {
        var options = WindowOptions.Parse(WithAddress(address));

        await Assert.That(options.Address).IsEqualTo(System.Net.IPAddress.Parse(address));
    }
}
