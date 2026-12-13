// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Linq;
using System.Text;

namespace VectorGen;

/// <summary>The text of a <c>uri</c> (OT-WIRE-420 to 422, number-text.md section 9): an RFC 3986 URI with an authority, narrowed to what the platform URI types hold.</summary>
internal static class UriText
{
    /// <summary>The longest text of a uri in bytes.</summary>
    public const int MAX_BYTES = 8192;

    /// <summary>Refuses a text longer than the bound (<c>too-long</c>) or outside the grammar (<c>non-canonical-text</c>).</summary>
    public static void Check(string text)
    {
        int bytes;
        try
        {
            bytes = Utf8.Strict.GetByteCount(text);
        }
        catch (EncoderFallbackException e)
        {
            throw new Refusal("unpaired-surrogate", e);
        }

        if (bytes > MAX_BYTES)
        {
            throw new Refusal("too-long");
        }

        CheckGrammar(text);
    }

    /// <summary>Refuses a text outside the grammar of number-text.md section 9.</summary>
    public static void CheckGrammar(string text)
    {
        if (!IsUri(text))
        {
            throw new Refusal("non-canonical-text");
        }
    }

    public static bool IsUri(string text)
    {
        foreach (var c in text)
        {
            if (c is < '\u0021' or > '\u007e')
            {
                return false;
            }
        }

        var colon = text.IndexOf(':', StringComparison.Ordinal);
        if (
            colon <= 0
            || !IsScheme(text[..colon])
            || !text.AsSpan(colon).StartsWith("://", StringComparison.Ordinal)
        )
        {
            return false;
        }

        var rest = text[(colon + 3)..];
        var hash = rest.IndexOf('#', StringComparison.Ordinal);
        if (hash >= 0)
        {
            if (!Run(rest[(hash + 1)..], QueryChar))
            {
                return false;
            }

            rest = rest[..hash];
        }

        var question = rest.IndexOf('?', StringComparison.Ordinal);
        if (question >= 0)
        {
            if (!Run(rest[(question + 1)..], QueryChar))
            {
                return false;
            }

            rest = rest[..question];
        }

        var slash = rest.IndexOf('/', StringComparison.Ordinal);
        var authority = slash < 0 ? rest : rest[..slash];
        var path = slash < 0 ? string.Empty : rest[slash..];
        return IsAuthority(authority) && Run(path, PathChar);
    }

    /// <summary>The scheme names that a platform parses specially and then cannot hold (P82); each has its evidence line in the harness output.</summary>
    internal static readonly string[] ExcludedSchemes =
    [
        "data",
        "file",
        "mailto",
        "net.pipe",
        "news",
        "uuid",
        "vsmacros",
    ];

    /// <summary>The longest scheme: .NET refuses one of more than 1,024 characters, and no scheme needs more than 64.</summary>
    internal const int MAX_SCHEME = 64;

    /// <summary>
    /// A scheme of 2 to 64 characters (.NET reads a one-letter scheme as a DOS drive), alpha then alpha, digit, "+", "-" or ".",
    /// and not one of <see cref="ExcludedSchemes"/> in any case.
    /// </summary>
    private static bool IsScheme(string scheme)
    {
        if (
            scheme.Length is < 2 or > MAX_SCHEME
            || !IsAlpha(scheme[0])
            || ExcludedSchemes.Any(name => scheme.Equals(name, StringComparison.OrdinalIgnoreCase))
        )
        {
            return false;
        }

        foreach (var c in scheme)
        {
            if (!(IsAlpha(c) || IsDigit(c) || c is '+' or '-' or '.'))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>authority = host [ ":" port ], with no userinfo; host is an IPv6 literal or a hostname.</summary>
    private static bool IsAuthority(string authority)
    {
        if (authority.StartsWith('['))
        {
            var close = authority.IndexOf(']', StringComparison.Ordinal);
            if (close < 0 || !IsIpv6(authority[1..close]))
            {
                return false;
            }

            var after = authority[(close + 1)..];
            return after.Length == 0 || (after[0] == ':' && IsPort(after[1..]));
        }

        var portColon = authority.IndexOf(':', StringComparison.Ordinal);
        return portColon < 0
            ? IsHostName(authority)
            : IsHostName(authority[..portColon]) && IsPort(authority[(portColon + 1)..]);
    }

    /// <summary>The digits of a port, at least one, of the value 0 to 65535 (leading zeros are digits; .NET reads an empty port after a one-label host as a path).</summary>
    private static bool IsPort(string port)
    {
        if (port.Length == 0)
        {
            return false;
        }

        foreach (var c in port)
        {
            if (!IsDigit(c))
            {
                return false;
            }
        }

        var significant = port.TrimStart('0');
        return significant.Length < 5
            || (significant.Length == 5 && string.CompareOrdinal(significant, "65535") <= 0);
    }

    /// <summary>hostname = label *( "." label ), at most 253 bytes; label = 1 to 63 of alnum and "-", not starting or ending with "-".</summary>
    private static bool IsHostName(string host)
    {
        if (host.Length is 0 or > 253)
        {
            return false;
        }

        foreach (var label in host.Split('.'))
        {
            if (label.Length is 0 or > 63 || label[0] == '-' || label[^1] == '-')
            {
                return false;
            }

            foreach (var c in label)
            {
                if (!(IsAlpha(c) || IsDigit(c) || c == '-'))
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>
    /// The nine alternatives of ipv6address say: eight groups of 16 bits without "::", or at most seven with it, the
    /// last two groups being an ipv4address when the text ends with one.
    /// </summary>
    private static bool IsIpv6(string text)
    {
        var compressed = text.IndexOf("::", StringComparison.Ordinal);
        if (compressed >= 0 && text.IndexOf("::", compressed + 1, StringComparison.Ordinal) >= 0)
        {
            return false;
        }

        if (compressed < 0)
        {
            return Groups(text, allowIpv4: true) == 8;
        }

        var left = Groups(text[..compressed], allowIpv4: false);
        var right = Groups(text[(compressed + 2)..], allowIpv4: true);
        return left >= 0 && right >= 0 && left + right <= 7;
    }

    /// <summary>The number of 16-bit groups of a colon-separated text (an ipv4address ends it and counts 2), or -1.</summary>
    private static int Groups(string text, bool allowIpv4)
    {
        if (text.Length == 0)
        {
            return 0;
        }

        var parts = text.Split(':');
        var count = 0;
        for (var i = 0; i < parts.Length; i++)
        {
            if (
                allowIpv4
                && i == parts.Length - 1
                && parts[i].Contains('.', StringComparison.Ordinal)
            )
            {
                if (!IsIpv4(parts[i]))
                {
                    return -1;
                }

                count += 2;
            }
            else if (IsGroup(parts[i]))
            {
                count++;
            }
            else
            {
                return -1;
            }
        }

        return count;
    }

    private static bool IsGroup(string text)
    {
        if (text.Length is < 1 or > 4)
        {
            return false;
        }

        foreach (var c in text)
        {
            if (!IsHex(c))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsIpv4(string text)
    {
        var parts = text.Split('.');
        if (parts.Length != 4)
        {
            return false;
        }

        foreach (var part in parts)
        {
            if (part.Length is < 1 or > 3 || (part.Length > 1 && part[0] == '0'))
            {
                return false;
            }

            var value = 0;
            foreach (var c in part)
            {
                if (!IsDigit(c))
                {
                    return false;
                }

                value = value * 10 + (c - '0');
            }

            if (value > 255)
            {
                return false;
            }
        }

        return true;
    }

    private static bool PathChar(char c) => PChar(c) || c == '/';

    private static bool QueryChar(char c) => PChar(c) || c is '/' or '?';

    private static bool PChar(char c) => IsUnreserved(c) || IsSubDelim(c) || c is ':' or '@';

    /// <summary>Every character is allowed by the set, or is a pct-encoded of a percent sign and two hex digits of either case.</summary>
    private static bool Run(string text, Func<char, bool> allowed)
    {
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == '%')
            {
                if (i + 2 >= text.Length || !IsHex(text[i + 1]) || !IsHex(text[i + 2]))
                {
                    return false;
                }

                i += 2;
            }
            else if (!allowed(text[i]))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsUnreserved(char c) =>
        IsAlpha(c) || IsDigit(c) || c is '-' or '.' or '_' or '~';

    private static bool IsSubDelim(char c) =>
        c is '!' or '$' or '&' or '\'' or '(' or ')' or '*' or '+' or ',' or ';' or '=';

    private static bool IsAlpha(char c) => c is >= 'A' and <= 'Z' or >= 'a' and <= 'z';

    private static bool IsDigit(char c) => c is >= '0' and <= '9';

    private static bool IsHex(char c) => IsDigit(c) || c is >= 'A' and <= 'F' or >= 'a' and <= 'f';
}
