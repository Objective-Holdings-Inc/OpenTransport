using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace ValidatorWeb.Tests;

/// <summary>Serves a published Blazor WASM folder over HTTP on loopback.</summary>
internal sealed class StaticSite : IAsyncDisposable
{
    private readonly HttpListener _listener;
    private readonly string _root;
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _loop;

    private StaticSite(HttpListener listener, string root, int port)
    {
        _listener = listener;
        _root = root;
        Port = port;
        Origin =
            "http://127.0.0.1:" + port.ToString(System.Globalization.CultureInfo.InvariantCulture);
        _loop = ServeAsync(_stop.Token);
    }

    public int Port { get; }

    public string Origin { get; }

    public static StaticSite Start(string root)
    {
        ArgumentNullException.ThrowIfNull(root);
        if (!Directory.Exists(root))
        {
            throw new DirectoryNotFoundException("published site was not found at " + root);
        }

        var port = FreePort();
        var listener = new HttpListener();
        listener.Prefixes.Add(
            "http://127.0.0.1:"
                + port.ToString(System.Globalization.CultureInfo.InvariantCulture)
                + "/"
        );
        listener.Start();
        return new StaticSite(listener, Path.GetFullPath(root), port);
    }

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        _listener.Close();
        try
        {
            await _loop.ConfigureAwait(false);
        }
        catch (Exception e)
            when (e is HttpListenerException or ObjectDisposedException or TaskCanceledException)
        {
            // the listener is closed
        }

        _stop.Dispose();
    }

    private async Task ServeAsync(CancellationToken cancellation)
    {
        while (!cancellation.IsCancellationRequested)
        {
            HttpListenerContext context;
            try
            {
                context = await _listener.GetContextAsync().WaitAsync(cancellation);
            }
            catch (Exception e)
                when (e
                        is HttpListenerException
                            or ObjectDisposedException
                            or OperationCanceledException
                )
            {
                return;
            }

            _ = Task.Run(() => Write(context), cancellation);
        }
    }

    private void Write(HttpListenerContext context)
    {
        var relative = Uri.UnescapeDataString(context.Request.Url!.AbsolutePath.TrimStart('/'));
        if (string.IsNullOrEmpty(relative) || relative[^1] == '/')
        {
            relative += "index.html";
        }

        var full = Path.GetFullPath(
            Path.Combine(_root, relative.Replace('/', Path.DirectorySeparatorChar))
        );
        var root =
            _root.Length > 0 && _root[^1] == Path.DirectorySeparatorChar
                ? _root
                : _root + Path.DirectorySeparatorChar;
        if (!full.StartsWith(root, StringComparison.Ordinal) || !File.Exists(full))
        {
            context.Response.StatusCode = 404;
            context.Response.Close();
            return;
        }

        var info = new FileInfo(full);
        context.Response.ContentType = Mime(full);
        context.Response.ContentLength64 = info.Length;
        context.Response.StatusCode = 200;
        using var output = context.Response.OutputStream;
        using var input = info.OpenRead();
        input.CopyTo(output);
    }

    private static string Mime(string path)
    {
        var ext = Path.GetExtension(path);
        return ext switch
        {
            ".html" => "text/html; charset=utf-8",
            ".js" => "text/javascript",
            ".css" => "text/css; charset=utf-8",
            ".json" => "application/json",
            ".wasm" => "application/wasm",
            ".png" => "image/png",
            ".svg" => "image/svg+xml",
            ".woff" => "font/woff",
            ".woff2" => "font/woff2",
            ".dat" => "application/octet-stream",
            ".blat" => "application/octet-stream",
            ".dll" => "application/octet-stream",
            ".pdb" => "application/octet-stream",
            ".webcil" => "application/octet-stream",
            _ => "application/octet-stream",
        };
    }

    private static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }
}
