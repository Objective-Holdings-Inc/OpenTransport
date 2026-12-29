// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
// Runs one DraftCapture server per (client, profile) pair, one after the other, on one certificate, and exposes a
// small control API on the LAN address so a client on another machine can learn what to connect to and say when it
// is done. It binds only the capture ports and the control port, on one address. Every port defaults to 0: the
// operating system picks it, so two windows on one machine never collide, and the window prints and serves what was
// bound. A client reads the capture ports from /current for the run that is ready; they differ from run to run.
//
//   GET  /window            window description: control URL, certificate hash, every run, its state and its bound ports
//   GET  /current           the run that is ready now (state "ready", with its bound ports and URL), or {"state":"waiting"}
//   GET  /cert.pem          the PUBLIC certificate (the private key never leaves this host)
//   POST /done/{label}      the client has finished connecting for that run
//   GET  /captures          names of the capture files written so far
//   GET  /captures/{name}   one capture file (JSON only)
//
// Every endpoint of the control API answers anyone who can reach the address, with no token, on purpose: the capture ports
// are open to the same address because the client under test must connect to them, so a token would not make a capture
// trustworthy on a network you do not control. Use a window on a network you control only (tools/DraftCapture/README.md,
// "Trust model of the capture window").
//
// The window ends when every run is finished or the overall time limit passes; every child process is stopped.
var options = WindowOptions.Parse(args);
Directory.CreateDirectory(options.OutDirectory);
var certificatePem = await File.ReadAllTextAsync(options.CertificatePath).ConfigureAwait(false);
var certificateHash = DraftCaptureRun.HashOf(certificatePem);

var runs = new List<RunState>();
foreach (var client in options.Clients)
{
    foreach (var profile in options.Profiles)
    {
        runs.Add(new RunState($"{options.LabelPrefix}-{client}-{profile.Name}", client, profile));
    }
}

var gate = new Lock();
var app = ControlApi.Build(options, runs, certificatePem, certificateHash, gate);

await app.StartAsync().ConfigureAwait(false);
Console.WriteLine($"control {new Uri(ControlApi.BoundAddress(app), "/window")} ; {runs.Count} runs");

using var windowLimit = new CancellationTokenSource(options.WindowTimeout);
try
{
    foreach (var run in runs)
    {
        windowLimit.Token.ThrowIfCancellationRequested();
        await new DraftCaptureRun(options, run).ExecuteAsync(gate, windowLimit.Token).ConfigureAwait(false);
    }

    Console.WriteLine("all runs finished");
    // Keep the control API up a little longer so a page that is still polling can show its final result.
    await Task.Delay(TimeSpan.FromSeconds(60), windowLimit.Token).ConfigureAwait(false);
}
catch (OperationCanceledException)
{
    Console.WriteLine("window time limit reached");
}
finally
{
    await app.StopAsync().ConfigureAwait(false);
}

return 0;
