using System;
using System.Buffers;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace OpenTransport.Validation;

/// <summary>
/// OT-CAT-011: the free text of a catalog (<c>info.title</c>, <c>$schema</c>, and every <c>description</c>,
/// <c>summary</c> and <c>obsolete</c>) is text for people that generators write into comments. It may not hold a
/// character that ends a line, hides text or is not text, and it has a length limit.
/// </summary>
internal static class TextRules
{
    /// <summary>The most UTF-16 code units of a <c>description</c> or an <c>obsolete</c> message.</summary>
    public const int MAX_DESCRIPTION_LENGTH = 4096;

    /// <summary>The most UTF-16 code units of a <c>title</c>, a <c>summary</c> and the <c>$schema</c> URI.</summary>
    public const int MAX_TITLE_LENGTH = 256;

    /// <summary>
    /// The code points of the general category Cf (format characters) of Unicode 17.0, as inclusive ranges: the
    /// soft hyphen, the Arabic and other number signs, the zero-width, directional and bidirectional controls, the
    /// byte order mark, the interlinear annotation marks, the musical and shorthand format controls and the tag characters.
    /// </summary>
    public static readonly IReadOnlyList<(int First, int Last)> FormatCharacters =
    [
        (0x00AD, 0x00AD),
        (0x0600, 0x0605),
        (0x061C, 0x061C),
        (0x06DD, 0x06DD),
        (0x070F, 0x070F),
        (0x0890, 0x0891),
        (0x08E2, 0x08E2),
        (0x180E, 0x180E),
        (0x200B, 0x200F),
        (0x202A, 0x202E),
        (0x2060, 0x2064),
        (0x2066, 0x206F),
        (0xFEFF, 0xFEFF),
        (0xFFF9, 0xFFFB),
        (0x110BD, 0x110BD),
        (0x110CD, 0x110CD),
        (0x13430, 0x1343F),
        (0x1BCA0, 0x1BCA3),
        (0x1D173, 0x1D17A),
        (0xE0001, 0xE0001),
        (0xE0020, 0xE007F),
    ];

    /// <summary>
    /// Walks a catalog document: every string is read, and every free-text field is checked. Returns false when a
    /// string holds a surrogate escape with no partner, which no reader can turn into text (the rest of the document
    /// cannot be read safely then).
    /// </summary>
    public static bool Check(JsonElement root, List<Finding> findings, FindingBudget budget)
    {
        ArgumentNullException.ThrowIfNull(findings);
        ArgumentNullException.ThrowIfNull(budget);
        var walk = new ElementWalk();
        var readable = true;
        foreach (var element in walk.Values(root))
        {
            if (element.ValueKind != JsonValueKind.String)
            {
                continue;
            }

            if (!CheckString(element, walk, findings, budget, out var stopped))
            {
                readable = false;
            }

            if (stopped)
            {
                // the rest of the document is not read, so it is not known to be readable: the schema does not read it either
                return false;
            }
        }

        return readable;
    }

    /// <summary>
    /// The fault of a free text, or null when it conforms. <paramref name="singleLine"/> also refuses a line feed.
    /// <paramref name="refuseEveryControl"/> refuses tab and line feed too, which a string <c>clientDefault</c> does.
    /// </summary>
    public static string? Fault(
        string text,
        int maxLength,
        bool singleLine,
        bool refuseEveryControl = false
    )
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.Length > maxLength)
        {
            return $"is {text.Length.ToString(CultureInfo.InvariantCulture)} UTF-16 code units long and the limit is {maxLength.ToString(CultureInfo.InvariantCulture)} (OT-CAT-011)";
        }

        var index = 0;
        while (index < text.Length)
        {
            if (
                Rune.DecodeFromUtf16(text.AsSpan(index), out var rune, out var consumed)
                != OperationStatus.Done
            )
            {
                return $"has a lone surrogate at index {index.ToString(CultureInfo.InvariantCulture)} (OT-CAT-011)";
            }

            if (
                Refusal(rune.Value, singleLine, refuseEveryControl) is { } reason
                && !(
                    rune.Value is JoinerContexts.NON_JOINER or JoinerContexts.JOINER
                    && JoinerContexts.Instance.IsAllowed(text, index)
                )
            )
            {
                return $"has U+{rune.Value.ToString("X4", CultureInfo.InvariantCulture)} at index {index.ToString(CultureInfo.InvariantCulture)}, {reason} (OT-CAT-011)";
            }

            index += consumed;
        }

        return null;
    }

    /// <summary>
    /// Why a code point may not occur in a free text, or null when it may. U+200C and U+200D are refused here as any
    /// format character is: <see cref="Fault"/> lets them stand where <see cref="JoinerContexts"/> allows them.
    /// </summary>
    public static string? Refusal(
        int codePoint,
        bool singleLine,
        bool refuseEveryControl = false
    ) =>
        codePoint switch
        {
            0x09 => refuseEveryControl ? "a control character" : null,
            0x0A => refuseEveryControl ? "a control character"
            : singleLine ? "a line feed in a field of one line"
            : null,
            < 0x20 or (>= 0x7F and <= 0x9F) => "a control character",
            0x2028 or 0x2029 => "a line or paragraph separator",
            (>= 0xE000 and <= 0xF8FF)
            or (>= 0xF0000 and <= 0xFFFFD)
            or (>= 0x100000 and <= 0x10FFFD) => "a private-use character",
            >= 0xFDD0 and <= 0xFDEF => "a noncharacter",
            _ when (codePoint & 0xFFFE) == 0xFFFE => "a noncharacter",
            _ when IsFormat(codePoint) => "a format character (invisible or bidirectional control)",
            _ => null,
        };

    private static bool IsFormat(int codePoint)
    {
        foreach (var (first, last) in FormatCharacters)
        {
            if (codePoint >= first && codePoint <= last)
            {
                return true;
            }
        }

        return false;
    }

    // False when the string holds a surrogate escape with no partner. `stopped` is true when a finding did not fit the budget.
    private static bool CheckString(
        JsonElement element,
        ElementWalk walk,
        List<Finding> findings,
        FindingBudget budget,
        out bool stopped
    )
    {
        stopped = false;
        string text;
        try
        {
            text = element.GetString()!;
        }
        catch (InvalidOperationException)
        {
            if (budget.TryTake(walk.PointerLength))
            {
                findings.Add(
                    new Finding(
                        "invalid-text",
                        walk.Pointer(),
                        "holds a surrogate escape with no partner: a catalog string is well-formed UTF-16 (OT-CAT-011)"
                    )
                );
            }
            else
            {
                stopped = true;
            }

            return false;
        }

        (int Max, bool SingleLine, bool RefuseEveryControl)? limit = walk.Key switch
        {
            "description" or "obsolete" => (MAX_DESCRIPTION_LENGTH, false, false),
            "summary" => (MAX_TITLE_LENGTH, true, false),
            // /info/title and /$schema: the member of the root's member info, and a member of the root
            "title" when walk.Depth == 2 && walk.NameAt(0) == "info" => (
                MAX_TITLE_LENGTH,
                true,
                false
            ),
            "$schema" when walk.Depth == 1 => (MAX_TITLE_LENGTH, true, false),
            // A string clientDefault is one literal. The cap is the one-line cap, and every control is refused.
            "clientDefault" => (MAX_TITLE_LENGTH, true, true),
            _ => null,
        };
        if (
            limit is { } rule
            && Fault(text, rule.Max, rule.SingleLine, rule.RefuseEveryControl) is { } fault
        )
        {
            if (budget.TryTake(walk.PointerLength))
            {
                findings.Add(new Finding("invalid-text", walk.Pointer(), fault));
            }
            else
            {
                stopped = true;
            }
        }

        return true;
    }
}
