using System.Collections.Immutable;
using System.Linq;
using Ave.Extensions.Documents.Core;

namespace Ave.Extensions.Documents.Typesetting;

/// <summary>
/// Places a line between the edges of its line box: alignment and inter-word justification (CSS Text 3 §6.1
/// <c>text-align</c>, §6.4 <c>text-justify</c>).
/// </summary>
public static class LineJustification
{
    /// <summary>
    /// The word-separator characters, the justification opportunities of <c>text-justify: inter-word</c> (CSS
    /// Text 3 §7.1, which lists among the word-separator characters the space U+0020, the no-break space U+00A0, the
    /// Ethiopic word space U+1361, the Aegean word separators U+10100 and U+10101, the Ugaritic word divider U+1039F and
    /// the Phoenician word separator U+1091F).
    /// </summary>
    private static readonly ImmutableHashSet<string> WordSeparators =
    [
        " ", char.ConvertFromUtf32(0x00A0), char.ConvertFromUtf32(0x1361), char.ConvertFromUtf32(0x10100),
        char.ConvertFromUtf32(0x10101), char.ConvertFromUtf32(0x1039F), char.ConvertFromUtf32(0x1091F),
    ];

    /// <summary>
    /// Places one line. Returns the line to draw (for <see cref="TextAlign.Justify"/> with wider word separators)
    /// and how far right of the line box's left edge it starts.
    /// </summary>
    /// <remarks>
    /// <list type="bullet">
    /// <item>Left, right, centre: the line moves; nothing inside it changes (§6.1).</item>
    /// <item>Justify: the free space is shared equally by the word separators inside the line (<c>text-justify:
    /// inter-word</c>, §6.4; the word-separator characters are listed with <c>word-spacing</c>, §7.1); the collapsible spaces at the
    /// line's ends were removed by line breaking, and a space kept before a character without width at the line's end has no
    /// share, also with spaces hanging or an inline box ending after it (THE RULE FOR THE SPACES OF A JUSTIFIED LINE, <see cref="Justify"/>). The last line of the paragraph and a line that ends in a forced break are
    /// not justified but start-aligned (<c>text-align-last: auto</c>, §6.3). A line without a word separator cannot
    /// be justified inter-word and is start-aligned too.</item>
    /// <item>A line wider than its box is start-aligned: "If … the inline contents of a line box are too long to
    /// fit within it, then the contents are start-aligned" (§6.1).</item>
    /// </list>
    /// </remarks>
    /// <param name="line">The line, as broken.</param>
    /// <param name="width">The width of the line box.</param>
    /// <param name="align">The paragraph's text-align.</param>
    /// <param name="isLastLine">True for the paragraph's last line.</param>
    /// <returns>The line to draw and its left offset.</returns>
    public static (TextLine Line, double Offset) Place(TextLine line, double width, TextAlign align, bool isLastLine)
    {
        var free = width - line.Width;
        if (free <= Fitting.TolerancePoints)
        {
            return (line, 0);
        }

        return align switch
        {
            TextAlign.Right => (line, free),
            TextAlign.Center => (line, free / 2),
            TextAlign.Justify when !isLastLine && !line.EndsWithForcedBreak => (Justify(line, free), 0),
            _ => (line, 0),
        };
    }

    /// <summary>Widens every word separator of the line by an equal share of <paramref name="free"/>, except a separator that
    /// is the line's last glyph: nothing follows it to move, and Chromium gives it no share (case <c>ws-hang-break-spaces</c>,
    /// justified lines of <c>break-spaces</c>, whose spaces stay at a line's end: "aa bb" and three spaces share the free space
    /// three ways; case <c>ws-justify</c>), nor to a no-break space that ends a line (case <c>ws-justify-nbsp</c>: with one
    /// no-break space at the end the space before it takes all the free space, with two the first of them shares it).
    /// Collapsible spaces never end a line (they are removed there), and preserved ones that hang have no share either.
    /// THE RULE FOR THE SPACES OF A JUSTIFIED LINE: the line's last glyph is its last glyph that is not a character without width
    /// (<see cref="ShapedGlyph.IsInvisible"/>), not a space that hangs (<see cref="ShapedGlyph.Hangs"/>) and not the edge of an
    /// inline box (<see cref="ShapedGlyph.Edge"/>, with or without a background, padding or border, nested or not), so a space
    /// kept before such a character at the line's end gets no share, also under <c>pre-wrap</c> with spaces hanging after it and
    /// where an inline box ends after it or between the space and it, while a space kept after one at the line's start, and the
    /// spaces on both sides of one inside the line, widen as any space. A soft hyphen that shows its hyphen is visible, so the
    /// space before it widens. Chromium 159 prints it so for U+200B, U+2060, U+200E and U+00AD (cases
    /// <c>ws-invisible-justify</c>, <c>ws-invisible-justify-sides</c>, <c>ws-invisible-justify-ends</c>).</summary>
    private static TextLine Justify(TextLine line, double free)
    {
        var (lastSegment, lastGlyph) = LastVisible(line);
        bool Widens(int segment, int glyph, ShapedGlyph shaped) => IsWordSeparator(shaped) && !(segment == lastSegment && glyph == lastGlyph);
        var separators = line.Segments.Select((segment, index) => segment.Glyphs.Where((glyph, at) => Widens(index, at, glyph)).Count()).Sum();
        if (separators == 0)
        {
            return line;
        }

        var share = free / separators;
        return line with
        {
            Segments = [.. line.Segments.Select((segment, index) => segment with
            {
                Glyphs = [.. segment.Glyphs.Select((glyph, at) => Widens(index, at, glyph) ? glyph with { Advance = glyph.Advance + share } : glyph)],
            })],
        };
    }

    /// <summary>The place of the line's last glyph that is not a character without width, a space that hangs or the edge of an
    /// inline box (THE RULE FOR THE SPACES OF A JUSTIFIED LINE), or (count - 1, -1) for a line of none.</summary>
    private static (int Segment, int Glyph) LastVisible(TextLine line)
    {
        for (var segment = line.Segments.Count - 1; segment >= 0; segment--)
        {
            var glyphs = line.Segments[segment].Glyphs;
            for (var glyph = glyphs.Count - 1; glyph >= 0; glyph--)
            {
                if (!PassedOver(glyphs[glyph]))
                {
                    return (segment, glyph);
                }
            }
        }

        return (line.Segments.Count - 1, -1);
    }

    private static bool PassedOver(ShapedGlyph glyph) => glyph.IsInvisible || glyph.Hangs || glyph.Edge != InlineBoxEdge.None;

    /// <summary>A word separator that does not hang at the line's end (<see cref="ShapedGlyph.Hangs"/>): a hanging space is
    /// outside the line, so it does not widen (case <c>ws-hang-pre-wrap</c>, justified lines: the word before it ends at
    /// the right edge). A preserved space inside the line widens as any space (case
    /// <c>ws-justify</c>: both spaces of a double space widen).</summary>
    private static bool IsWordSeparator(ShapedGlyph glyph) => !glyph.Hangs && WordSeparators.Contains(glyph.Text);
}
