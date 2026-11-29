using Ave.Extensions.Documents.Core;
using Ave.Extensions.Documents.Fonts;
using Ave.Extensions.Documents.Typesetting;

namespace UnitTests.Extensions.Documents.Typesetting;

/// <summary>text-align and inter-word justification (CSS Text 3 §6.1, §6.4) on lines of 1-point-wide glyphs.</summary>
public class LineJustificationTests
{
    /// <summary>A line of 1-point-wide glyphs, where a character without width (U+200B, U+2060, U+200E, U+00AD) is an invisible
    /// glyph of no width, as the shaper makes it, '~' a space that hangs (no width inside the line, as line breaking makes it at a
    /// soft wrap), and '[' and ']' the start and end edge of an inline box, 1 point wide.</summary>
    private static TextLine Line(string text, bool forcedBreak = false) =>
        new([new LineSegment(0, [.. text.Select(Glyph)])], forcedBreak);

    private static ShapedGlyph Glyph(char character) => character switch
    {
        '\u200B' or '\u2060' or '\u200E' or '\u00AD' => new ShapedGlyph(new GlyphId(0), 0, character.ToString()) { IsInvisible = true },
        '~' => new ShapedGlyph(new GlyphId(2), 0, " ") { Hangs = true },
        '[' => ShapedGlyph.BoxEdge(1, InlineBoxEdge.Start),
        ']' => ShapedGlyph.BoxEdge(1, InlineBoxEdge.End),
        _ => new ShapedGlyph(new GlyphId(1), 1, character.ToString()),
    };

    [Theory]
    [InlineData(TextAlign.Left, 0)]
    [InlineData(TextAlign.Right, 6)]
    [InlineData(TextAlign.Center, 3)]
    public void Left_right_and_centre_move_the_line_without_changing_it(TextAlign align, double offset)
    {
        var line = Line("ab cd");

        var (placed, at) = LineJustification.Place(line, width: 11, align, isLastLine: false);

        at.Should().Be(offset);
        placed.Should().Be(line);
    }

    [Fact]
    public void Justify_shares_the_free_space_equally_among_the_word_separators()
    {
        var (placed, at) = LineJustification.Place(Line($"a b{char.ConvertFromUtf32(0x00A0)}c"), width: 11, TextAlign.Justify, isLastLine: false);

        at.Should().Be(0);
        placed.Width.Should().Be(11);
        placed.Segments[0].Glyphs.Select(glyph => glyph.Advance).Should().Equal(new double[] { 1, 4, 1, 4, 1 }, "6 points of free space over a space and a no-break space");
    }

    [Theory]
    [InlineData("ab cd \u200B", new double[] { 1, 1, 7, 1, 1, 1, 0 })]
    [InlineData("ab cd \u2060", new double[] { 1, 1, 7, 1, 1, 1, 0 })]
    [InlineData("ab cd \u200E", new double[] { 1, 1, 7, 1, 1, 1, 0 })]
    [InlineData("ab cd \u00AD", new double[] { 1, 1, 7, 1, 1, 1, 0 })]
    [InlineData("ab cd \u200B\u2060", new double[] { 1, 1, 7, 1, 1, 1, 0, 0 })]
    [InlineData("\u200B ab cd", new double[] { 0, 4, 1, 1, 4, 1, 1 })]
    [InlineData("\u00AD ab cd", new double[] { 0, 4, 1, 1, 4, 1, 1 })]
    [InlineData("ab \u200B cd", new double[] { 1, 1, 4, 0, 4, 1, 1 })]
    [InlineData("ab \u2060 cd", new double[] { 1, 1, 4, 0, 4, 1, 1 })]
    [InlineData("\u200E ab cd \u200E", new double[] { 0, 3.5, 1, 1, 3.5, 1, 1, 1, 0 })]
    public void A_space_kept_before_a_character_without_width_at_the_line_end_does_not_widen_and_every_other_space_does(string text, double[] advances)
    {
        var (placed, _) = LineJustification.Place(Line(text), width: 12, TextAlign.Justify, isLastLine: false);

        placed.Segments[0].Glyphs.Select(glyph => glyph.Advance).Should().Equal(advances);
    }

    [Theory]
    [InlineData("ab cd \u200B~", new double[] { 1, 1, 7, 1, 1, 1, 0, 0 })]
    [InlineData("ab cd \u2060~~", new double[] { 1, 1, 7, 1, 1, 1, 0, 0, 0 })]
    [InlineData("ab cd \u00AD~", new double[] { 1, 1, 7, 1, 1, 1, 0, 0 })]
    [InlineData("ab [cd \u200B]", new double[] { 1, 1, 5, 1, 1, 1, 1, 0, 1 })]
    [InlineData("ab cd [\u2060]", new double[] { 1, 1, 5, 1, 1, 1, 1, 0, 1 })]
    [InlineData("ab [cd ]\u200B", new double[] { 1, 1, 5, 1, 1, 1, 1, 1, 0 })]
    [InlineData("ab [[cd \u200B]]", new double[] { 1, 1, 3, 1, 1, 1, 1, 1, 0, 1, 1 })]
    [InlineData("ab [[cd ]]\u2060~", new double[] { 1, 1, 3, 1, 1, 1, 1, 1, 1, 1, 0, 0 })]
    public void Hanging_spaces_and_the_edges_of_inline_boxes_after_the_character_do_not_make_the_space_before_it_widen(string text, double[] advances)
    {
        var (placed, _) = LineJustification.Place(Line(text), width: 12, TextAlign.Justify, isLastLine: false);

        placed.Segments[0].Glyphs.Select(glyph => glyph.Advance).Should().Equal(advances);
    }

    [Fact]
    public void The_last_line_and_a_line_before_a_forced_break_are_not_justified()
    {
        LineJustification.Place(Line("a b"), 10, TextAlign.Justify, isLastLine: true).Line.Width.Should().Be(3);
        LineJustification.Place(Line("a b", forcedBreak: true), 10, TextAlign.Justify, isLastLine: false).Line.Width.Should().Be(3);
    }

    [Fact]
    public void A_line_without_word_separators_cannot_be_justified_inter_word()
    {
        LineJustification.Place(Line("abc"), 10, TextAlign.Justify, isLastLine: false).Should().Be((Line("abc"), 0.0));
    }

    [Fact]
    public void A_line_wider_than_its_box_is_start_aligned()
    {
        LineJustification.Place(Line("abcdef"), 4, TextAlign.Right, isLastLine: false).Offset.Should().Be(0);
    }
}
