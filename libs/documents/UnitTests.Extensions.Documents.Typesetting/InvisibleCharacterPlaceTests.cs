using Ave.Extensions.Documents.TestSupport;
using Ave.Extensions.Documents.Typesetting;

namespace UnitTests.Extensions.Documents.Typesetting;

/// <summary>
/// THE RULE FOR A CHARACTER WITHOUT WIDTH (<c>LineEndRules.HasNoPlace</c>): a zero width or formatting character is not
/// white space. It keeps its place in the line: alone it makes a line, a space after it at a line's start stays, a space
/// before it at a line's end stays, and a line may end before it where a space allows it. As in Chromium's print (cases
/// <c>ws-invisible-alone</c>, <c>ws-invisible-line-start</c>, <c>ws-invisible-line-end</c>). Lato at 10 pt.
/// </summary>
public class InvisibleCharacterPlaceTests
{
    private static ShapedGlyph[] Shape(string text) => [.. Shaper.Shape(text, TestFonts.Regular, 10).Value];

    private static double Width(string text) => Shape(text).Sum(glyph => glyph.Advance);

    private static string Text(TextLine line) => string.Concat(line.Segments.SelectMany(segment => segment.Glyphs).Select(glyph => glyph.Text));

    [Theory]
    [InlineData("\u200B")]
    [InlineData("\u200C")]
    [InlineData("\u200D")]
    [InlineData("\u2060")]
    [InlineData("\u00AD")]
    [InlineData("\uFEFF")]
    [InlineData("\u200E")]
    [InlineData("\u202A")]
    [InlineData("\u202D")]
    [InlineData("\u2066")]
    [InlineData("\u2068")]
    [InlineData("\u202C")]
    [InlineData("\u2069")]
    [InlineData(" \u200B\u2069 ")]
    public void A_paragraph_of_only_such_characters_and_spaces_has_one_line(string text)
    {
        var lines = GreedyLineBreaker.BreakLines([[.. Shape(text)]], availableWidth: 100);

        lines.Should().ContainSingle().Which.Width.Should().Be(0);
        Text(lines[0]).Should().Be(text.Trim());
    }

    [Fact]
    public void A_paragraph_of_only_collapsible_spaces_has_no_line() =>
        GreedyLineBreaker.BreakLines([[.. Shape("   ")]], availableWidth: 100).Should().BeEmpty();

    [Theory]
    [InlineData("\u200B abc", "\u200B abc")]
    [InlineData(" \u2060 abc", "\u2060 abc")]
    [InlineData(" \u200Eabc", "\u200Eabc")]
    public void A_space_after_such_a_character_at_a_line_start_stays_and_a_space_before_it_goes(string text, string line)
    {
        var lines = GreedyLineBreaker.BreakLines([[.. Shape(text)]], availableWidth: 100);

        Text(lines.Should().ContainSingle().Which).Should().Be(line);
        lines[0].Width.Should().BeApproximately(Width(line), 1e-9);
    }

    [Theory]
    [InlineData("abc \u200B", "abc \u200B")]
    [InlineData("abc \u2060 ", "abc \u2060")]
    [InlineData("abc\u202C ", "abc\u202C")]
    public void A_space_before_such_a_character_at_a_line_end_stays_and_a_space_after_it_goes(string text, string line)
    {
        var lines = GreedyLineBreaker.BreakLines([[.. Shape(text)]], availableWidth: 100);

        Text(lines.Should().ContainSingle().Which).Should().Be(line);
        lines[0].Width.Should().BeApproximately(Width(line), 1e-9);
    }

    [Fact]
    public void After_a_soft_wrap_the_next_line_starts_with_such_a_character_and_the_space_after_it()
    {
        // "mmmmmm" overflows the line: a line may end after the space before U+200D (UAX #14 treats a joiner after a space
        // as a letter), and the segment of U+200D and the space after it is not white space alone, so the line ends there and
        // the next one starts with the joiner and keeps the space after it (case ws-invisible-line-start).
        var lines = GreedyLineBreaker.BreakLines([[.. Shape("mmmmmm \u200D abc")]], availableWidth: Width("mmm"));

        lines.Select(Text).Should().Equal("mmmmmm", "\u200D abc");
    }
}
