using System;

namespace Ave.Extensions.Documents.Core;

/// <summary>The one pass over a text that the character rules share (<see cref="RightToLeftCharacters"/>,
/// <see cref="UnassignedCharacters"/>): a surrogate pair is one code point, half of one alone is the code unit itself.</summary>
internal static class CodePointScan
{
    /// <summary>The first code point of a text that a rule picks, and how many the text holds; null when it holds none.</summary>
    public static (int Offset, int CodePoint, int Count)? Find(string text, Func<int, bool> picks)
    {
        ArgumentNullException.ThrowIfNull(text);
        var (offset, first, count) = (-1, 0, 0);
        for (var index = 0; index < text.Length; index++)
        {
            var at = index;
            var codePoint = (int)text[index];
            if (char.IsHighSurrogate(text[index]) && index + 1 < text.Length && char.IsLowSurrogate(text[index + 1]))
            {
                codePoint = char.ConvertToUtf32(text[index], text[index + 1]);
                index++;
            }

            if (picks(codePoint))
            {
                (offset, first) = count == 0 ? (at, codePoint) : (offset, first);
                count++;
            }
        }

        return count == 0 ? null : (offset, first, count);
    }
}
