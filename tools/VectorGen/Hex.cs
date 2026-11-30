using System;
using System.Globalization;
using System.Text;

namespace VectorGen;

/// <summary>Lowercase hex helpers.</summary>
internal static class Hex
{
    public static string Encode(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(bytes);

    public static byte[] Decode(string hex)
    {
        ArgumentNullException.ThrowIfNull(hex);
        return Convert.FromHexString(hex);
    }

    public static string OfText(string text) => Encode(Utf8.Strict.GetBytes(text));

    public static string Num(int value) => value.ToString(CultureInfo.InvariantCulture);
}

/// <summary>UTF-8 encodings.</summary>
internal static class Utf8
{
    public static readonly UTF8Encoding Strict = new(false, true);
}
