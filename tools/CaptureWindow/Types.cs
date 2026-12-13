using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

internal enum RunStateKind
{
    Pending,
    Starting,
    Ready,
    Done,
    TimedOut,
    Failed,
}

internal sealed record ProfileSpec(string Name, string Argument, string Value);

/// <summary>The ports one DraftCapture run bound, as it wrote them to its ready file.</summary>
internal readonly record struct RunPorts(int Quic, int Page)
{
    /// <summary>
    /// Reads both ports. A ready file that is not JSON, or lacks a port, or holds a port that is not a number, is a
    /// fault with its reason, never a zero.
    /// </summary>
    public static bool TryRead(string readyFile, out RunPorts ports, out string fault)
    {
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(readyFile));
            var root = document.RootElement;
            ports = new RunPorts(
                root.GetProperty("quicPort").GetInt32(),
                root.GetProperty("httpPort").GetInt32()
            );
            fault = string.Empty;
            return true;
        }
        catch (Exception e)
            when (e
                    is JsonException
                        or KeyNotFoundException
                        or InvalidOperationException
                        or FormatException
                        or IOException
                        or UnauthorizedAccessException
            )
        {
            ports = default;
            fault = e.Message;
            return false;
        }
    }
}

internal sealed class RunState(string label, string client, ProfileSpec profile)
{
    public string Label { get; } = label;
    public string Client { get; } = client;
    public ProfileSpec Profile { get; } = profile;
    public RunStateKind State { get; set; }

    /// <summary>The ports the run's server bound; null until the run is ready.</summary>
    public RunPorts? Ports { get; set; }
    public string? ClientResult { get; set; }
    public TaskCompletionSource Done { get; } =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
}

internal readonly record struct CertificateHash(string Hex, string Base64);

internal sealed class WindowOptions
{
    public required IPAddress Address { get; init; }
    public required string CaptureDll { get; init; }
    public required string CertificatePath { get; init; }
    public required string KeyPath { get; init; }
    public required string OutDirectory { get; init; }

    // Port 0: the operating system picks a free port and the window reports it. Two windows on one machine, in two
    // checkouts, never collide. A flag pins a port for a person who needs a stable one on a LAN.
    public int QuicPort { get; init; }
    public int PagePort { get; init; }
    public int ControlPort { get; init; }
    public bool ControlHttps { get; init; }
    public string LabelPrefix { get; init; } = "mac";
    public IReadOnlyList<string> Clients { get; init; } = ["rust", "dart"];
    public IReadOnlyList<ProfileSpec> Profiles { get; init; } = DefaultProfiles;
    public TimeSpan RunTimeout { get; init; } = TimeSpan.FromSeconds(120);
    public TimeSpan WindowTimeout { get; init; } = TimeSpan.FromMinutes(60);

    public static IReadOnlyList<ProfileSpec> DefaultProfiles { get; } =
    [
        new("all", "--profile", "all"),
        new("draft02", "--profile", "draft02"),
        new("draft07", "--profile", "draft07"),
        new("draft13", "--profile", "draft13"),
        new("draft15", "--profile", "draft15"),
        new("draft17", "--profile", "draft17"),
        new("none", "--profile", "none"),
        new("0xc671706a", "--settings", "0xc671706a=1"),
        new("0x14e9cd29", "--settings", "0x14e9cd29=1"),
    ];

    // "name=0xA=1,0xB=1;name2=0xC=1": each entry is one run with exactly that SETTINGS list.
    private static List<ProfileSpec> ParseProfiles(string text)
    {
        var list = new List<ProfileSpec>();
        foreach (
            var entry in text.Split(
                ';',
                StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries
            )
        )
        {
            var split = entry.IndexOf('=', StringComparison.Ordinal);
            list.Add(new ProfileSpec(entry[..split], "--settings", entry[(split + 1)..]));
        }

        return list;
    }

    public static WindowOptions Parse(string[] args)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var i = 0; i < args.Length; i += 2)
        {
            if (!args[i].StartsWith("--", StringComparison.Ordinal) || i + 1 >= args.Length)
            {
                throw new ArgumentException($"Option {args[i]} needs a value.");
            }

            values[args[i]] = args[i + 1];
        }

        string Required(string name) =>
            values.TryGetValue(name, out var value)
                ? value
                : throw new ArgumentException($"{name} is required.");
        int Int(string name, int fallback) =>
            values.TryGetValue(name, out var value)
                ? int.Parse(value, CultureInfo.InvariantCulture)
                : fallback;

        // The checks read the address without its scope id (`::%1` is a wildcard) and an IPv4 address written as an IPv6 one
        // (`::ffff:0.0.0.0`) as the IPv4 one: a socket bound to either wildcard listens on every interface. The window binds the
        // address as it was written.
        var address = IPAddress.Parse(Required("--address"));
        var compared = new IPAddress(address.GetAddressBytes());
        if (compared.IsIPv4MappedToIPv6)
        {
            compared = compared.MapToIPv4();
        }

        if (
            IPAddress.IsLoopback(compared)
            || compared.Equals(IPAddress.Any)
            || compared.Equals(IPAddress.IPv6Any)
            || compared.Equals(IPAddress.Broadcast)
            || compared.IsIPv6Multicast
            || (
                compared.AddressFamily == AddressFamily.InterNetwork
                && compared.GetAddressBytes()[0] is >= 224 and <= 239
            )
        )
        {
            throw new ArgumentException(
                "--address must be one concrete address of this machine, not loopback, a wildcard, the limited broadcast address or a multicast address."
            );
        }

        return new WindowOptions
        {
            Address = address,
            CaptureDll = Required("--capture-dll"),
            CertificatePath = Required("--cert"),
            KeyPath = Required("--key"),
            OutDirectory = Required("--out"),
            QuicPort = Int("--quic-port", 0),
            PagePort = Int("--page-port", 0),
            ControlPort = Int("--control-port", 0),
            ControlHttps = values.GetValueOrDefault("--control-https", "false") == "true",
            LabelPrefix = values.GetValueOrDefault("--label-prefix", "mac"),
            Profiles = values.TryGetValue("--profiles-only", out var only)
                ? ParseProfiles(only)
                : DefaultProfiles,
            Clients = values.TryGetValue("--clients", out var clients)
                ? clients.Split(
                    ',',
                    StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries
                )
                : ["rust", "dart"],
            RunTimeout = TimeSpan.FromSeconds(Int("--run-timeout-seconds", 120)),
            WindowTimeout = TimeSpan.FromMinutes(Int("--window-timeout-minutes", 60)),
        };
    }
}

/// <summary>Starts one DraftCapture server for one run and waits for the client's done signal.</summary>
internal sealed class DraftCaptureRun(WindowOptions options, RunState run)
{
    /// <summary>
    /// The certificate of a PEM file as a PEM text of the certificate alone: a file that also holds the private key (a combined
    /// PEM) is read for its certificate, and the key never reaches a text the window serves.
    /// </summary>
    public static string PublicPemOf(string pem)
    {
        using var certificate = X509Certificate2.CreateFromPem(pem);
        return certificate.ExportCertificatePem();
    }

    public static CertificateHash HashOf(string certificatePem)
    {
        using var certificate = X509Certificate2.CreateFromPem(certificatePem);
        var bytes = certificate.GetCertHash(HashAlgorithmName.SHA256);
        return new CertificateHash(Convert.ToHexStringLower(bytes), Convert.ToBase64String(bytes));
    }

    public async Task ExecuteAsync(Lock gate, CancellationToken windowToken)
    {
        var readyFile = Path.Combine(options.OutDirectory, $"{run.Label}-ready.json");
        File.Delete(readyFile);
        var info = new ProcessStartInfo("dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        List<string> arguments =
        [
            options.CaptureDll,
            "--label",
            run.Label,
            "--client-version",
            "see-client-capture",
            run.Profile.Argument,
            run.Profile.Value,
            "--cert",
            options.CertificatePath,
            "--key",
            options.KeyPath,
            "--quic-address",
            options.Address.ToString(),
            "--quic-port",
            options.QuicPort.ToString(CultureInfo.InvariantCulture),
            "--http-port",
            options.PagePort.ToString(CultureInfo.InvariantCulture),
            "--page-address",
            options.Address.ToString(),
            "--page-https",
            "--out",
            options.OutDirectory,
            "--ready-file",
            readyFile,
            "--max-seconds",
            options.RunTimeout.TotalSeconds.ToString(CultureInfo.InvariantCulture),
        ];
        if (run.Client != "safari")
        {
            // A native client connects once per run. A browser page ends its run through the control API instead.
            arguments.AddRange(["--exit-after-connections", "1"]);
        }

        foreach (var argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        SetState(gate, RunStateKind.Starting);
        using var child =
            Process.Start(info)
            ?? throw new InvalidOperationException("DraftCapture did not start.");
        var drained = Task.WhenAll(
            child.StandardOutput.ReadToEndAsync(CancellationToken.None),
            child.StandardError.ReadToEndAsync(CancellationToken.None)
        );
        try
        {
            using var runLimit = CancellationTokenSource.CreateLinkedTokenSource(windowToken);
            runLimit.CancelAfter(options.RunTimeout + TimeSpan.FromSeconds(30));
            while (!File.Exists(readyFile) && !child.HasExited)
            {
                await Task.Delay(100, runLimit.Token).ConfigureAwait(false);
            }

            if (!File.Exists(readyFile))
            {
                SetState(gate, RunStateKind.Failed);
                return;
            }

            if (!RunPorts.TryRead(readyFile, out var ports, out var fault))
            {
                Console.WriteLine($"failed {run.Label}: the ready file cannot be read: {fault}");
                SetState(gate, RunStateKind.Failed);
                return;
            }

            lock (gate)
            {
                run.Ports = ports;
                run.State = RunStateKind.Ready;
            }

            Console.WriteLine(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"ready {run.Label} quic-udp={ports.Quic} page-tcp={ports.Page} url=https://{options.Address}:{ports.Quic}/capture"
                )
            );
            var exited = child.WaitForExitAsync(runLimit.Token);
            await Task.WhenAny(run.Done.Task, exited).ConfigureAwait(false);
            SetState(
                gate,
                run.Done.Task.IsCompleted || (child.HasExited && run.Client != "safari")
                    ? RunStateKind.Done
                    : RunStateKind.TimedOut
            );
            if (!child.HasExited)
            {
                // The server ends itself after one connection; give it time to write the capture, then stop it.
                await Task.WhenAny(
                        exited,
                        Task.Delay(
                            TimeSpan.FromSeconds(run.Client == "safari" ? 28 : 10),
                            runLimit.Token
                        )
                    )
                    .ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            SetState(gate, RunStateKind.TimedOut);
            if (windowToken.IsCancellationRequested)
            {
                throw;
            }
        }
        finally
        {
            if (!child.HasExited)
            {
                child.Kill(entireProcessTree: true);
                await child.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
            }

            await drained.ConfigureAwait(false);
            Console.WriteLine($"finished {run.Label}: {run.State}");
        }
    }

    private void SetState(Lock gate, RunStateKind state)
    {
        lock (gate)
        {
            run.State = state;
        }
    }
}
