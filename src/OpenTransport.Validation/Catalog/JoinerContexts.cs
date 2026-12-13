using System;
using System.Buffers;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace OpenTransport.Validation;

/// <summary>
/// OT-CAT-011: where the zero-width non-joiner (U+200C) and the zero-width joiner (U+200D) may occur in a free text.
/// They are format characters, which a free text refuses, except in the places where a script needs them: a
/// non-joiner after a virama or between two Arabic-script letters that join, a joiner after a virama or inside an
/// emoji sequence. The sets are those of <c>spec/free-text-joiners.json</c>, packed in this assembly.
/// </summary>
internal sealed class JoinerContexts
{
    /// <summary>The name of the packed copy of <c>spec/free-text-joiners.json</c>.</summary>
    internal const string RESOURCE_NAME = "OpenTransport.Validation.Spec.free-text-joiners.json";

    /// <summary>U+200C, the zero-width non-joiner.</summary>
    internal const int NON_JOINER = 0x200C;

    /// <summary>U+200D, the zero-width joiner.</summary>
    internal const int JOINER = 0x200D;

    private readonly (int First, int Last)[] _virama;
    private readonly (int First, int Last)[] _joinsToNext;
    private readonly (int First, int Last)[] _joinsToPrevious;
    private readonly (int First, int Last)[] _pictographic;
    private readonly (int First, int Last)[] _modifiers;
    private readonly int _presentationSelector;

    private JoinerContexts(JsonElement root)
    {
        _virama = Ranges(root, "virama");
        _joinsToNext = Ranges(root, "joinsToNext");
        _joinsToPrevious = Ranges(root, "joinsToPrevious");
        _pictographic = Ranges(root, "pictographic");
        _modifiers = Ranges(root, "emojiModifiers");
        _presentationSelector = int.Parse(
            root.GetProperty("emojiPresentationSelector"u8).GetString()!,
            NumberStyles.AllowHexSpecifier,
            CultureInfo.InvariantCulture
        );
    }

    /// <summary>The sets of the packed file.</summary>
    internal static JoinerContexts Instance { get; } = Load();

    /// <summary>Whether the joiner at <paramref name="index"/> of <paramref name="text"/> is in a place where it is allowed.</summary>
    internal bool IsAllowed(string text, int index)
    {
        var joiner = text[index];
        var before = text.AsSpan(0, index);
        var after = text.AsSpan(index + 1);
        var previous =
            Rune.DecodeLastFromUtf16(before, out var previousRune, out _) == OperationStatus.Done
                ? previousRune.Value
                : -1;
        var next =
            Rune.DecodeFromUtf16(after, out var nextRune, out _) == OperationStatus.Done
                ? nextRune.Value
                : -1;
        if (previous >= 0 && Contains(_virama, previous))
        {
            return true;
        }

        return joiner == NON_JOINER
            ? previous >= 0
                && next >= 0
                && Contains(_joinsToNext, previous)
                && Contains(_joinsToPrevious, next)
            : next >= 0 && Contains(_pictographic, next) && EmojiBefore(before);
    }

    /// <summary>An emoji, then any number of emoji modifiers and variation selectors 16 (UAX 29 rule GB11).</summary>
    private bool EmojiBefore(ReadOnlySpan<char> before)
    {
        while (
            Rune.DecodeLastFromUtf16(before, out var rune, out var consumed) == OperationStatus.Done
        )
        {
            if (Contains(_pictographic, rune.Value))
            {
                return true;
            }

            if (rune.Value != _presentationSelector && !Contains(_modifiers, rune.Value))
            {
                return false;
            }

            before = before[..^consumed];
        }

        return false;
    }

    private static bool Contains((int First, int Last)[] ranges, int codePoint)
    {
        var low = 0;
        var high = ranges.Length - 1;
        while (low <= high)
        {
            var middle = (low + high) >>> 1;
            if (codePoint < ranges[middle].First)
            {
                high = middle - 1;
            }
            else if (codePoint > ranges[middle].Last)
            {
                low = middle + 1;
            }
            else
            {
                return true;
            }
        }

        return false;
    }

    private static (int First, int Last)[] Ranges(JsonElement root, string name)
    {
        var list = new List<(int First, int Last)>();
        foreach (var item in root.GetProperty(name).EnumerateArray())
        {
            var text = item.GetString()!;
            var dots = text.IndexOf("..", StringComparison.Ordinal);
            var first = int.Parse(
                dots < 0 ? text : text[..dots],
                NumberStyles.AllowHexSpecifier,
                CultureInfo.InvariantCulture
            );
            var last =
                dots < 0
                    ? first
                    : int.Parse(
                        text[(dots + 2)..],
                        NumberStyles.AllowHexSpecifier,
                        CultureInfo.InvariantCulture
                    );
            list.Add((first, last));
        }

        return [.. list];
    }

    private static JoinerContexts Load()
    {
        using var document = JsonDocument.Parse(EmbeddedSchemas.Load(RESOURCE_NAME));
        return new JoinerContexts(document.RootElement);
    }
}
