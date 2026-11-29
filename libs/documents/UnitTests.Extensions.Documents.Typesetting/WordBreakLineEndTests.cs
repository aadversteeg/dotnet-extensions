using Ave.Extensions.Documents.Core;
using Ave.Extensions.Documents.Fonts;
using Ave.Extensions.Documents.TestSupport;
using Ave.Extensions.Documents.Typesetting;
using Ave.Extensions.Functional;

namespace UnitTests.Extensions.Documents.Typesetting;

/// <summary>
/// THE RULE FOR A WORD BREAK AT A LINE'S END (<see cref="TextLine.EndsAtWordBreak"/>): a line ends at a word break when a
/// space it ends with is removed or hangs there, or a forced break ends it, and a later line holds drawn text; a break inside a
/// word, after a hyphen, at a zero width space or between ideographs is none.
/// </summary>
public class WordBreakLineEndTests
{
    /// <summary>Glyphs with an advance of exactly 1 point per character (U+2028 a forced break of no width).</summary>
    private static ValueList<ShapedGlyph> Unit(string text) =>
        [.. text.Select(character => character == '\u2028'
            ? new ShapedGlyph(new GlyphId(0), 0, character.ToString()) { IsLineBreak = true, IsInvisible = true }
            : new ShapedGlyph(new GlyphId(1), 1, character.ToString()))];

    private static ValueList<TextLine> Break(string text, double width, RunWhiteSpace mode) =>
        GreedyLineBreaker.BreakLines([Unit(text)], [mode], width, (_, piece, _, _) => Result<ValueList<ShapedGlyph>, Ave.Extensions.ErrorPaths.Error>.Success(Unit(piece)), LineEndShaping.KeepParagraphGlyphs).Value;

    private static string Texts(ValueList<TextLine> lines) =>
        string.Join("|", lines.Select(line => string.Concat(line.Segments.SelectMany(segment => segment.Glyphs).Select(glyph => glyph.Text))));

    private static readonly RunWhiteSpace Wrapping = new(WhiteSpaceCollapse.Preserve);

    private static readonly RunWhiteSpace BreakingSpaces = new(WhiteSpaceCollapse.BreakSpaces);

    [Theory]
    [InlineData("aa bb", 3, "aa|bb", "true false")]
    [InlineData("aa bb cc", 3, "aa|bb|cc", "true true false")]
    [InlineData("aa\u2028bb", 100, "aa\u2028|bb", "true false")]
    [InlineData("aa \u2028bb", 100, "aa\u2028|bb", "true false")]
    [InlineData("aa\u2028", 100, "aa\u2028", "false")]
    [InlineData("aa-bb", 3, "aa-|bb", "false false")]
    [InlineData("aa/bb", 3, "aa/|bb", "false false")]
    [InlineData("aa\u00ADbb", 3, "aa\u00AD|bb", "false false")]
    [InlineData("aa\u200Bbb", 3, "aa\u200B|bb", "false false")]
    [InlineData("漢字漢字", 2, "漢字|漢字", "false false")]
    [InlineData("aa", 100, "aa", "false")]
    [InlineData("aa \u2028", 100, "aa\u2028", "false")]
    [InlineData("aa\u2028 ", 100, "aa\u2028", "false")]
    [InlineData("aa bb\u2028 ", 3, "aa|bb\u2028", "true false")]
    [InlineData("aa bb\u2028cc", 3, "aa|bb\u2028|cc", "true true false")]
    [InlineData("bb\u2028\u2028", 100, "bb\u2028|\u2028", "false false")]
    [InlineData("bb\u2028\u2028cc", 100, "bb\u2028|\u2028|cc", "true true false")]
    [InlineData("bb\u2028 \u2028 ", 100, "bb\u2028|\u2028", "false false")]
    public void A_line_ends_at_a_word_break_where_a_space_or_a_forced_break_ends_it_and_a_later_line_holds_drawn_text(string text, double width, string lines, string flags)
    {
        var broken = Break(text, width, RunWhiteSpace.Initial);

        Texts(broken).Should().Be(lines);
        broken.Select(line => line.EndsAtWordBreak).Should().Equal(flags.Split(' ').Select(bool.Parse));
    }

    [Fact]
    public void Preserved_spaces_that_hang_at_a_soft_wrap_are_a_word_break()
    {
        var broken = Break("ab    cd", 3, Wrapping);

        Texts(broken).Should().Be("ab    |cd");
        broken.Select(line => line.EndsAtWordBreak).Should().Equal(true, false);
    }

    [Fact]
    public void A_space_of_break_spaces_drawn_at_the_line_end_is_no_word_break_the_break_consumed()
    {
        var broken = Break("ab    cd", 4, BreakingSpaces);

        Texts(broken).Should().Be("ab  |  cd");
        broken.Select(line => line.EndsAtWordBreak).Should().Equal(false, false);
    }

    [Fact]
    public void A_shown_soft_hyphen_is_no_word_break_and_a_shown_hyphen_before_spaces_is_one()
    {
        // Shaped with the font: the soft hyphen shows a hyphen at the break; "abc&shy; def" broken before "def" ends with
        // the hyphen and the space after it.
        var width = Shaper.Shape("abc-", TestFonts.Regular, 10).Value.Sum(glyph => glyph.Advance) + 0.5;
        var inWord = GreedyLineBreaker.BreakLines([[.. Shaper.Shape("abc\u00ADdef", TestFonts.Regular, 10).Value]], width);
        var beforeSpace = GreedyLineBreaker.BreakLines([[.. Shaper.Shape("abc\u00AD def", TestFonts.Regular, 10).Value]], width);

        inWord.Select(line => line.EndsAtWordBreak).Should().Equal(false, false);
        beforeSpace.Select(line => line.EndsAtWordBreak).Should().Equal(true, false);
    }

    [Fact]
    public void A_justified_line_keeps_its_word_break()
    {
        var broken = Break("aa bb cc", 6, RunWhiteSpace.Initial);

        var (placed, _) = LineJustification.Place(broken[0], 6, TextAlign.Justify, isLastLine: false);

        Texts(broken).Should().Be("aa bb|cc");
        placed.EndsAtWordBreak.Should().BeTrue();
    }
}
