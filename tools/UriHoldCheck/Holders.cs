// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;

namespace UriHoldCheck;

/// <summary>What a platform holds for one text. <paramref name="Extra"/> is the fact a rule needs: the .NET host name type, the Java raw authority.</summary>
internal sealed record Held(
    bool Built,
    bool RoundTrip,
    string Scheme,
    string Host,
    string Port,
    string Query,
    string Fragment,
    string Extra
);

/// <summary>The components of a text as the grammar reads them. A probe text (outside the grammar) is read the same way.</summary>
internal sealed record Expected(
    string Scheme,
    string Authority,
    string Host,
    bool Ipv6,
    int? Port,
    string Query,
    string Fragment
)
{
    public static Expected Of(string text)
    {
        var scheme = text[..text.IndexOf("://", StringComparison.Ordinal)];
        var rest = text[(scheme.Length + 3)..];
        var fragment = string.Empty;
        var hash = rest.IndexOf('#', StringComparison.Ordinal);
        if (hash >= 0)
        {
            fragment = rest[(hash + 1)..];
            rest = rest[..hash];
        }

        var query = string.Empty;
        var question = rest.IndexOf('?', StringComparison.Ordinal);
        if (question >= 0)
        {
            query = rest[(question + 1)..];
            rest = rest[..question];
        }

        var slash = rest.IndexOf('/', StringComparison.Ordinal);
        var authority = slash < 0 ? rest : rest[..slash];
        var hostAndPort = authority[(authority.LastIndexOf('@') + 1)..];
        string host;
        string port;
        if (hostAndPort.StartsWith('['))
        {
            var close = hostAndPort.IndexOf(']', StringComparison.Ordinal);
            host = hostAndPort[1..close];
            port = hostAndPort[(close + 1)..].TrimStart(':');
        }
        else
        {
            var colon = hostAndPort.IndexOf(':', StringComparison.Ordinal);
            host = colon < 0 ? hostAndPort : hostAndPort[..colon];
            port = colon < 0 ? string.Empty : hostAndPort[(colon + 1)..];
        }

        var significant = port.TrimStart('0');
        int? value =
            port.Length == 0 ? null
            : significant.Length == 0 ? 0
            : significant.Length > 6 ? int.MaxValue
            : int.Parse(significant, CultureInfo.InvariantCulture);
        return new Expected(
            scheme,
            authority,
            host,
            hostAndPort.StartsWith('['),
            value,
            query,
            fragment
        );
    }
}

/// <summary>The three platforms: .NET in this process, Java and Dart as one run of a script over the whole input.</summary>
internal static class Holders
{
    private const string NONE = "<null>";

    /// <summary>Marks a query that .NET holds in the path (the first "?" of the text is "%3F" there).</summary>
    private const string PATH_MARK = "\u0001";

    public static IReadOnlyList<Held> Dotnet(IReadOnlyList<string> texts)
    {
        var result = new List<Held>(texts.Count);
        foreach (var text in texts)
        {
            if (!Uri.TryCreate(text, UriKind.Absolute, out var uri))
            {
                result.Add(
                    new Held(
                        false,
                        false,
                        string.Empty,
                        NONE,
                        "-1",
                        string.Empty,
                        string.Empty,
                        string.Empty
                    )
                );
                continue;
            }

            result.Add(
                new Held(
                    true,
                    uri.OriginalString == text,
                    uri.Scheme,
                    uri.Host,
                    uri.Port.ToString(CultureInfo.InvariantCulture),
                    DotnetQuery(uri),
                    uri.Fragment.Length > 0 ? uri.Fragment[1..] : string.Empty,
                    uri.HostNameType.ToString()
                )
            );
        }

        return result;
    }

    /// <summary>
    /// The query. The .NET parsers of ftp, gopher, telnet and nntp have no query: the text from the first "?" is in the path as
    /// "%3F...", dot segments removed (a documented difference, vectors/README.md); the query is then only marked.
    /// </summary>
    private static string DotnetQuery(Uri uri)
    {
        if (uri.Query.Length > 0)
        {
            return uri.Query[1..];
        }

        var marker = uri.PathAndQuery.IndexOf("%3F", StringComparison.Ordinal);
        return marker < 0 ? string.Empty : PATH_MARK;
    }

    /// <summary>The version a tool prints (the given line of its output, or of its error output), for the result file.</summary>
    public static string VersionOf(string file, string[] arguments, int line)
    {
        var info = new ProcessStartInfo(file)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        using var process =
            Process.Start(info) ?? throw new InvalidOperationException("cannot start " + file);
        var text = process.StandardOutput.ReadToEnd() + process.StandardError.ReadToEnd();
        process.WaitForExit();
        return text.Split('\n', StringSplitOptions.RemoveEmptyEntries)[line].Trim();
    }

    public static IReadOnlyList<Held> Java(string root, string work, IReadOnlyList<string> texts) =>
        Script(
            "java",
            [Path.Combine(root, "tools", "UriHoldCheck", "platforms", "Hold.java")],
            work,
            "java",
            texts
        );

    public static IReadOnlyList<Held> Dart(string root, string work, IReadOnlyList<string> texts) =>
        Script(
            "dart",
            ["run", Path.Combine(root, "tools", "UriHoldCheck", "platforms", "hold.dart")],
            work,
            "dart",
            texts
        );

    private static List<Held> Script(
        string file,
        string[] leading,
        string work,
        string name,
        IReadOnlyList<string> texts
    )
    {
        Directory.CreateDirectory(work);
        var input = Path.Combine(work, name + "-in.tsv");
        var output = Path.Combine(work, name + "-out.tsv");
        File.WriteAllLines(
            input,
            texts.Select((t, i) => i.ToString(CultureInfo.InvariantCulture) + "\t" + t)
        );
        var info = new ProcessStartInfo(file)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var argument in leading.Append(input).Append(output))
        {
            info.ArgumentList.Add(argument);
        }

        using var process =
            Process.Start(info) ?? throw new InvalidOperationException("cannot start " + file);
        var error = process.StandardError.ReadToEndAsync();
        _ = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException(
                $"{file} failed with exit code {process.ExitCode}: {error.Result}"
            );
        }

        var held = new List<Held>(texts.Count);
        foreach (var line in File.ReadLines(output))
        {
            var f = line.Split('\t');
            held.Add(new Held(f[1] == "1", f[2] == "1", f[3], f[4], f[5], f[6], f[7], f[8]));
        }

        return held.Count == texts.Count
            ? held
            : throw new InvalidOperationException(
                $"{file} answered {held.Count} of {texts.Count} lines"
            );
    }

    /// <summary>
    /// The pass test (vectors/README.md): null when the platform holds the text as the grammar reads it, else the reason.
    /// The path is not compared: the platforms remove dot segments and change the case of percent-encodings in it.
    /// </summary>
    public static string? Verdict(string platform, Expected e, Held h)
    {
        if (!h.Built)
        {
            return "not built";
        }

        var reasons = new List<string>();
        if (platform != "dart" && !h.RoundTrip)
        {
            reasons.Add("original text not given back");
        }

        if (!string.Equals(h.Scheme, e.Scheme, StringComparison.OrdinalIgnoreCase))
        {
            reasons.Add($"scheme is '{h.Scheme}'");
        }

        // the host: .NET reads an IPv4-like name as the address, Java finds no host where it reads a registry-based authority
        var javaNoHost = platform == "java" && h.Host == NONE;
        var dotnetAddress = platform == "dotnet" && h.Extra == nameof(UriHostNameType.IPv4);
        if (javaNoHost)
        {
            if (!string.Equals(h.Extra, e.Authority, StringComparison.OrdinalIgnoreCase))
            {
                reasons.Add($"no host, and the authority is '{h.Extra}'");
            }
        }
        else if (!dotnetAddress && !SameHost(e, h.Host))
        {
            reasons.Add($"host is '{h.Host}'");
        }

        if (
            !javaNoHost
            && e.Port is { } port
            && h.Port != port.ToString(CultureInfo.InvariantCulture)
        )
        {
            reasons.Add($"port is {h.Port}");
        }

        // .NET holds the query of ftp, gopher, telnet and nntp in the path (and removes its dot segments): not compared
        var inPath = h.Query.StartsWith(PATH_MARK, StringComparison.Ordinal);
        if (!inPath && e.Query.Length > 0 && Normalize(h.Query) != Normalize(e.Query))
        {
            reasons.Add($"query is '{h.Query}'");
        }

        if (e.Fragment.Length > 0 && Normalize(h.Fragment) != Normalize(e.Fragment))
        {
            reasons.Add($"fragment is '{h.Fragment}'");
        }

        return reasons.Count == 0 ? null : string.Join("; ", reasons);
    }

    private static bool SameHost(Expected e, string held)
    {
        if (!e.Ipv6)
        {
            return string.Equals(held, e.Host, StringComparison.OrdinalIgnoreCase);
        }

        return IPAddress.TryParse(held.Trim('[', ']'), out var a)
            && IPAddress.TryParse(e.Host, out var b)
            && a.Equals(b);
    }

    /// <summary>The percent-encodings as RFC 3986 section 6.2.2 normalizes them: hex digits in upper case, unreserved characters decoded.</summary>
    private static string Normalize(string text)
    {
        var result = new StringBuilder(text.Length);
        for (var i = 0; i < text.Length; i++)
        {
            if (
                text[i] == '%'
                && i + 2 < text.Length
                && int.TryParse(
                    text.AsSpan(i + 1, 2),
                    NumberStyles.AllowHexSpecifier,
                    CultureInfo.InvariantCulture,
                    out var value
                )
            )
            {
                var c = (char)value;
                if (char.IsAsciiLetterOrDigit(c) || c is '-' or '.' or '_' or '~')
                {
                    result.Append(c);
                }
                else
                {
                    result.Append('%').Append(value.ToString("X2", CultureInfo.InvariantCulture));
                }

                i += 2;
            }
            else
            {
                result.Append(text[i]);
            }
        }

        return result.ToString();
    }
}
