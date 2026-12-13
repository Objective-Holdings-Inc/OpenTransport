// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Globalization;
using System.Linq;
using System.Text;

namespace VectorGen;

/// <summary>Strict text forms of bytes, uuid, datetime, date and time (OT-WIRE-403, 405, 410 to 413).</summary>
internal static class Scalars
{
    private const string BASE64_ALPHABET =
        "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/";

    public static string Base64Write(byte[] data)
    {
        var builder = new StringBuilder();
        for (var i = 0; i < data.Length; i += 3)
        {
            var chunk = Math.Min(3, data.Length - i);
            var value = 0;
            for (var j = 0; j < 3; j++)
            {
                value = (value << 8) | (j < chunk ? data[i + j] : 0);
            }

            for (var j = 0; j < 4; j++)
            {
                builder.Append(j <= chunk ? BASE64_ALPHABET[(value >> (18 - 6 * j)) & 63] : '=');
            }
        }

        return builder.ToString();
    }

    public static byte[] Base64Read(string text)
    {
        if (text.Length % 4 != 0)
        {
            throw new Refusal("non-canonical-text");
        }

        var bytes = new System.Collections.Generic.List<byte>();
        for (var i = 0; i < text.Length; i += 4)
        {
            var padding = 0;
            var value = 0;
            for (var j = 0; j < 4; j++)
            {
                var c = text[i + j];
                int digit;
                if (c == '=')
                {
                    // padding only at the end of the text, at most two
                    if (i + 4 != text.Length || j < 2 || (j == 2 && text[i + 3] != '='))
                    {
                        throw new Refusal("non-canonical-text");
                    }

                    padding++;
                    digit = 0;
                }
                else if (
                    padding > 0
                    || (digit = BASE64_ALPHABET.IndexOf(c, StringComparison.Ordinal)) < 0
                )
                {
                    throw new Refusal("non-canonical-text");
                }

                value = (value << 6) | digit;
            }

            var count = 3 - padding;
            if ((value & ((1 << (8 * padding)) - 1)) != 0)
            {
                throw new Refusal("non-canonical-text"); // non-zero unused bits
            }

            for (var j = 0; j < count; j++)
            {
                bytes.Add((byte)((value >> (16 - 8 * j)) & 0xff));
            }
        }

        return [.. bytes];
    }

    public static string UuidText(byte[] bytes)
    {
        var hex = Hex.Encode(bytes);
        return string.Join('-', hex[..8], hex[8..12], hex[12..16], hex[16..20], hex[20..]);
    }

    public static byte[] UuidRead(string text)
    {
        if (text.Length != 36)
        {
            throw new Refusal("non-canonical-text");
        }

        var hex = new StringBuilder();
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (i is 8 or 13 or 18 or 23)
            {
                if (c != '-')
                {
                    throw new Refusal("non-canonical-text");
                }
            }
            else if (!(c is >= '0' and <= '9' or >= 'a' and <= 'f'))
            {
                throw new Refusal("non-canonical-text");
            }
            else
            {
                hex.Append(c);
            }
        }

        return Hex.Decode(hex.ToString());
    }

    /// <summary>The parsed fields of a date, time or datetime text.</summary>
    internal readonly record struct Parts(
        int Year,
        int Month,
        int Day,
        int Hour,
        int Minute,
        int Second,
        int Micros,
        int OffsetMinutes
    );

    /// <summary>Checks a text of the kind (datetime, date or time) against number-text.md section 7.</summary>
    public static Parts ReadTimeText(string kind, string text)
    {
        var position = 0;
        int year = 0,
            month = 0,
            day = 0,
            hour = 0,
            minute = 0,
            second = 0,
            micros = 0,
            offset = 0;
        if (kind is "date" or "datetime")
        {
            year = Fixed(text, ref position, 4);
            Literal(text, ref position, '-');
            month = Fixed(text, ref position, 2);
            Literal(text, ref position, '-');
            day = Fixed(text, ref position, 2);
            if (year < 1 || month is < 1 or > 12 || day < 1 || day > DaysInMonth(year, month))
            {
                throw new Refusal("non-canonical-text");
            }
        }

        if (kind == "datetime")
        {
            Literal(text, ref position, 'T');
        }

        if (kind is "time" or "datetime")
        {
            hour = Fixed(text, ref position, 2);
            Literal(text, ref position, ':');
            minute = Fixed(text, ref position, 2);
            Literal(text, ref position, ':');
            second = Fixed(text, ref position, 2);
            Literal(text, ref position, '.');
            micros = Fixed(text, ref position, 6);
            if (hour > 23 || minute > 59 || second > 59)
            {
                throw new Refusal("non-canonical-text");
            }
        }

        if (kind == "datetime")
        {
            if (position < text.Length && text[position] == 'Z')
            {
                position++;
            }
            else
            {
                if (position >= text.Length || text[position] is not ('+' or '-'))
                {
                    throw new Refusal("non-canonical-text");
                }

                var sign = text[position++] == '-' ? -1 : 1;
                var offsetHour = Fixed(text, ref position, 2);
                Literal(text, ref position, ':');
                var offsetMinute = Fixed(text, ref position, 2);
                if (offsetHour > 14 || offsetMinute > 59 || (offsetHour == 14 && offsetMinute != 0))
                {
                    throw new Refusal("non-canonical-text");
                }

                offset = sign * (offsetHour * 60 + offsetMinute);
                if (offset == 0)
                {
                    throw new Refusal("non-canonical-text"); // +00:00 and -00:00 are written Z
                }
            }
        }

        if (position != text.Length)
        {
            throw new Refusal("non-canonical-text");
        }

        var parts = new Parts(year, month, day, hour, minute, second, micros, offset);
        if (kind == "datetime" && !InstantInRange(parts))
        {
            throw new Refusal("range");
        }

        return parts;
    }

    private static bool InstantInRange(Parts p)
    {
        var seconds =
            DaysFromCivil(p.Year, p.Month, p.Day) * 86400L
            + p.Hour * 3600L
            + p.Minute * 60L
            + p.Second
            - p.OffsetMinutes * 60L;
        var first = DaysFromCivil(1, 1, 1) * 86400L;
        var last = DaysFromCivil(9999, 12, 31) * 86400L + 86399;
        return seconds >= first && seconds <= last;
    }

    /// <summary>Days since 1970-01-01 in the proleptic Gregorian calendar.</summary>
    public static long DaysFromCivil(int year, int month, int day)
    {
        var y = month <= 2 ? year - 1 : year;
        var era = (y >= 0 ? y : y - 399) / 400;
        var yoe = y - era * 400;
        var doy = (153 * (month + (month > 2 ? -3 : 9)) + 2) / 5 + day - 1;
        var doe = yoe * 365 + yoe / 4 - yoe / 100 + doy;
        return era * 146097L + doe - 719468;
    }

    public static int DaysInMonth(int year, int month) =>
        month switch
        {
            2 => year % 4 == 0 && (year % 100 != 0 || year % 400 == 0) ? 29 : 28,
            4 or 6 or 9 or 11 => 30,
            _ => 31,
        };

    /// <summary>The canonical text of a writer value; refuses a sub-microsecond part (OT-WIRE-415).</summary>
    public static string WriterText(string kind, string text)
    {
        var dot = text.IndexOf('.', StringComparison.Ordinal);
        if (dot >= 0)
        {
            var end = dot + 1;
            while (end < text.Length && char.IsAsciiDigit(text[end]))
            {
                end++;
            }

            var fraction = text[(dot + 1)..end];
            if (fraction.Length > 6)
            {
                if (fraction[6..].Any(c => c != '0'))
                {
                    throw new Refusal("sub-microsecond");
                }

                text = text[..(dot + 7)] + text[end..];
            }
        }

        ReadTimeText(kind, text);
        return text;
    }

    private static int Fixed(string text, ref int position, int digits)
    {
        if (position + digits > text.Length)
        {
            throw new Refusal("non-canonical-text");
        }

        var value = 0;
        for (var i = 0; i < digits; i++)
        {
            var c = text[position + i];
            if (!char.IsAsciiDigit(c))
            {
                throw new Refusal("non-canonical-text");
            }

            value = value * 10 + (c - '0');
        }

        position += digits;
        return value;
    }

    private static void Literal(string text, ref int position, char expected)
    {
        if (position >= text.Length || text[position] != expected)
        {
            throw new Refusal("non-canonical-text");
        }

        position++;
    }
}
