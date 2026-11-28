using System;
using System.Globalization;

namespace Ave.Extensions.Documents.Core;

/// <summary>
/// The code points that Unicode has not assigned (General_Category Cn, the Unicode Standard §4.5), which the engine does
/// not lay out: their Bidi_Class and their Line_Break class are not known, and a font may still draw one. Chromium 159
/// reorders such a code point of a right-to-left block where a font draws it, as it would a right-to-left letter
/// (U+07FB and U+07FC, measured with a font that maps them; case <c>bidi-unassigned</c>). Every front-end refuses them as
/// input, whatever the font has. A code point that Unicode 18.0 assigns and the older data of Chromium 159 does not is not
/// refused, and Chromium may lay it out otherwise where a font draws it (U+05C8 and U+05C9, measured; a limit,
/// docs/architecture.md).
/// The noncharacters (U+FDD0 to U+FDEF and the last two code points of every plane, §23.7) are unassigned too, but
/// they are refused as characters text cannot hold before this rule, so they are not in its table. Private-use code
/// points (General_Category Co) are assigned and are not refused here.
/// </summary>
/// <remarks>
/// The table comes from <c>DerivedGeneralCategory.txt</c> of the Unicode Character Database the family ships (generated
/// into <c>UnassignedCharacters.g.cs</c>), the file the line-break classes of the shaper are generated from as well.
/// </remarks>
public static partial class UnassignedCharacters
{
    /// <summary>The first code point of a text that is not assigned, and how many the text holds; null when it holds none.
    /// One pass over the text; half of a surrogate pair alone is assigned (General_Category Cs).</summary>
    /// <param name="text">The text.</param>
    /// <returns>The offset of the first one in UTF-16 code units, its code point, and the number of such code points; or
    /// null.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    public static (int Offset, int CodePoint, int Count)? Find(string text) => CodePointScan.Find(text, Is);

    /// <summary>Whether a code point is not assigned (General_Category Cn) and not a noncharacter.</summary>
    /// <param name="codePoint">The code point.</param>
    /// <returns>True for such a code point.</returns>
    public static bool Is(int codePoint)
    {
        var (low, high) = (0, Ranges.Length - 1);
        while (low <= high)
        {
            var middle = (low + high) >> 1;
            var (first, last) = Ranges[middle];
            if (codePoint < first)
            {
                high = middle - 1;
            }
            else if (codePoint > last)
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

    /// <summary>The message of the refusal of a code point that is not assigned, for every front-end: the code point, the
    /// version of Unicode, why the engine does not lay it out, and what to do.</summary>
    /// <param name="codePoint">A code point for which <see cref="Is"/> is true, such as the one <see cref="Find"/> gives.</param>
    /// <param name="count">How many such code points the text holds, at least 1; more than one is said.</param>
    /// <returns>The message.</returns>
    /// <exception cref="ArgumentException"><paramref name="codePoint"/> is assigned.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="count"/> is less than 1.</exception>
    public static string Message(int codePoint, int count = 1)
    {
        if (!Is(codePoint))
        {
            throw new ArgumentException($"U+{codePoint:X4} is not an unassigned code point.", nameof(codePoint));
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(count, 1);
        var others = count > 1 ? $" ({count.ToString(CultureInfo.InvariantCulture)} such code points in this text)" : string.Empty;
        return $"The code point U+{codePoint:X4} is not assigned in Unicode {UnicodeVersion[..UnicodeVersion.LastIndexOf('.')]}{others}, so its direction and its line breaks are not known: remove it.";
    }
}
