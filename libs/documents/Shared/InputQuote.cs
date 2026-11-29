using System.Text;

namespace Ave.Extensions.Documents;

// One source file, compiled into every library whose messages quote the input, as an internal class of each (a linked
// Compile item in each project file): one rule for the family, and no type shared between the packages.

/// <summary>
/// A value from the input as a diagnostic quotes it: at most <see cref="MaxCharacters"/> characters, and a mark
/// (<c>…</c>) where it was shortened. An attribute value can be megabytes, and the parser shares one value between the
/// copies of an element it opens again, so a message that quoted it whole would grow with elements times its length.
/// In a message (<see cref="Of"/>) a character that is not shown as itself, or that changes how the rest of a line is
/// shown, is written as an escape that names its code point (<c>\u{202E}</c>): the C0 and C1 controls and DEL, the
/// bidirectional controls, the other default-ignorable code points of the Unicode Character Database 18.0.0
/// (Default_Ignorable_Code_Point, DerivedCoreProperties.txt) and the line and paragraph separators. So a message is plain
/// text a log or a screen shows as written; letters of any script stay as they are. A backslash is written twice only
/// where it stands before <c>u{</c> or before a character written as an escape, and so is each backslash of a run that
/// does: other backslashes, such as those of a path or a CSS escape, stay as they are. So before <c>u{</c> in a message an
/// odd number of backslashes ends in an escape the engine wrote, and an even number is text of the input
/// (<c>\\u{202E}</c> is the text <c>\u{202E}</c> as written). Metadata keeps the value as the input has it
/// (<see cref="Data"/>): it is data, not text for a person.
/// </summary>
internal static class InputQuote
{
    /// <summary>The most characters of one input name or value a diagnostic quotes.</summary>
    public const int MaxCharacters = 100;

    /// <summary>The value for a message: <see cref="Data"/>, with each character that is not shown as itself written as
    /// <c>\u{XXXX}</c>, its code point in hexadecimal, and a backslash before <c>u{</c> or before such an escape written
    /// twice.</summary>
    /// <param name="value">The value as the input has it.</param>
    /// <returns>The text to quote.</returns>
    public static string Of(string value)
    {
        var shortened = Data(value);
        var first = 0;
        while (first < shortened.Length && !Escaped(shortened, first, out _) && !Doubled(shortened, first))
        {
            first++;
        }

        if (first == shortened.Length)
        {
            return shortened;
        }

        var builder = new StringBuilder(shortened.Length + 16).Append(shortened, 0, first);
        for (var i = first; i < shortened.Length;)
        {
            if (Escaped(shortened, i, out var codePoint))
            {
                builder.Append("\\u{").Append(codePoint.ToString("X4", System.Globalization.CultureInfo.InvariantCulture)).Append('}');
                i += codePoint > 0xFFFF ? 2 : 1;
            }
            else if (Doubled(shortened, i))
            {
                builder.Append(@"\\");
                i++;
            }
            else
            {
                builder.Append(shortened[i]);
                i++;
            }
        }

        return builder.ToString();
    }

    /// <summary>The value for metadata: itself, or its first <see cref="MaxCharacters"/> characters followed by
    /// <c>…</c>; a cut never splits a surrogate pair.</summary>
    /// <param name="value">The value as the input has it.</param>
    /// <returns>The value to keep.</returns>
    public static string Data(string value)
    {
        if (value.Length <= MaxCharacters)
        {
            return value;
        }

        var length = char.IsHighSurrogate(value[MaxCharacters - 1]) ? MaxCharacters - 1 : MaxCharacters;
        return value.Substring(0, length) + "…";
    }

    /// <summary>Whether the character at an index is a backslash written twice in a message: one of a run of backslashes
    /// that stands before <c>u{</c> or before a character written as an escape.</summary>
    private static bool Doubled(string text, int index)
    {
        if (text[index] != '\\')
        {
            return false;
        }

        var next = index + 1;
        while (next < text.Length && text[next] == '\\')
        {
            next++;
        }

        return next < text.Length
            && ((text[next] == 'u' && next + 1 < text.Length && text[next + 1] == '{') || Escaped(text, next, out _));
    }

    /// <summary>Whether the character at an index is written as an escape in a message, and its code point.</summary>
    private static bool Escaped(string text, int index, out int codePoint)
    {
        var unit = text[index];
        codePoint = char.IsHighSurrogate(unit) && index + 1 < text.Length && char.IsLowSurrogate(text[index + 1])
            ? char.ConvertToUtf32(unit, text[index + 1])
            : unit;
        return codePoint is <= 0x1F or (>= 0x7F and <= 0x9F) or 0x2028 or 0x2029 || IsDefaultIgnorable(codePoint);
    }

    /// <summary>Whether a code point is default-ignorable (Default_Ignorable_Code_Point, DerivedCoreProperties.txt of the
    /// Unicode Character Database 18.0.0); among them the bidirectional controls U+061C, U+200E, U+200F, U+202A to U+202E
    /// and U+2066 to U+2069.</summary>
    private static bool IsDefaultIgnorable(int value) => value switch
    {
        0x00AD or 0x034F or 0x061C or 0x3164 or 0xFEFF or 0xFFA0 => true,
        >= 0x115F and <= 0x1160 => true,
        >= 0x17B4 and <= 0x17B5 => true,
        >= 0x180B and <= 0x180F => true,
        >= 0x200B and <= 0x200F => true,
        >= 0x202A and <= 0x202E => true,
        >= 0x2060 and <= 0x206F => true,
        >= 0xFE00 and <= 0xFE0F => true,
        >= 0xFFF0 and <= 0xFFF8 => true,
        >= 0x1BCA0 and <= 0x1BCA3 => true,
        >= 0x1D173 and <= 0x1D17A => true,
        >= 0xE0000 and <= 0xE0FFF => true,
        _ => false,
    };
}
