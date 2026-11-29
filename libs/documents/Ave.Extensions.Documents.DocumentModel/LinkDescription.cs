using System.Text;
using Ave.Extensions.Documents.Core;

namespace Ave.Extensions.Documents.DocumentModel;

/// <summary>
/// THE RULE FOR A LINK'S DESCRIPTION (<see cref="SemanticRole.LinkRole.Description"/>), for every front-end: a link
/// annotation always carries a description, which PDF/UA-1 requires (ISO 14289-1 §7.18.5; veraPDF rule 7.18.5-2, "Links
/// shall contain an alternate description via their Contents key") and which is harmless in every other profile. The
/// first of these that is not blank, with its white space collapsed and without the characters that have no width (the
/// default-ignorable code points of Unicode, DerivedCoreProperties.txt: the soft hyphen U+00AD, the zero width space
/// U+200B, the joiners, the word joiner U+2060, U+FEFF, the variation selectors and the others; a reader would speak or
/// show what the page does not): the element's title, the link's text, the alternative text of an image inside it; else
/// the URI itself, so a description is never blank. A front-end gives as the link's text all of the link's content in
/// reading order, with the alternative text of each image in its place, so a link of text and an image is described by both.
/// </summary>
public static class LinkDescription
{
    /// <summary>The description by the rule.</summary>
    /// <param name="title">The element's title, or null.</param>
    /// <param name="text">The link's text in reading order, with the alternative text of each image in its place, or null.</param>
    /// <param name="alternativeText">The alternative text of an image inside the link, or null.</param>
    /// <param name="uri">The URI.</param>
    /// <returns>The description.</returns>
    public static string Of(string? title, string? text, string? alternativeText, string uri)
    {
        foreach (var candidate in new[] { title, text, alternativeText })
        {
            if (Collapsed(candidate) is { Length: > 0 } description)
            {
                return description;
            }
        }

        return uri;
    }

    /// <summary>The text with every stretch of white space one space, none at either end, and no character without width;
    /// one pass.</summary>
    private static string Collapsed(string? text)
    {
        if (text is null)
        {
            return string.Empty;
        }

        var builder = new StringBuilder(text.Length);
        var space = false;
        foreach (var character in text.EnumerateRunes())
        {
            if (Rune.IsWhiteSpace(character))
            {
                space = builder.Length > 0;
                continue;
            }

            if (IsWithoutWidth(character.Value))
            {
                continue;
            }

            if (space)
            {
                builder.Append(' ');
                space = false;
            }

            builder.Append(character.ToString());
        }

        return builder.ToString();
    }

    /// <summary>Whether a code point is default-ignorable (Default_Ignorable_Code_Point, DerivedCoreProperties.txt of
    /// the Unicode Character Database 18.0.0, the ranges the shaper hides): it is drawn with no glyph and no width.</summary>
    private static bool IsWithoutWidth(int value) => value switch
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
