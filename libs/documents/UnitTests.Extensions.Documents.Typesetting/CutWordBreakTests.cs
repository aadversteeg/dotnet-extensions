using Ave.Extensions.Documents.Core;
using Ave.Extensions.Documents.Fonts;
using Ave.Extensions.Documents.Typesetting;
using Ave.Extensions.Documents.Typesetting.LineBreaking;
using Ave.Extensions.Functional;

namespace UnitTests.Extensions.Documents.Typesetting;

/// <summary>THE RULE FOR A CUT WORD (<see cref="OverflowWrap.Anywhere"/>, CSS Text 3 §5.5) in the line breaker: a word that
/// fits no line is cut between two clusters where the line is full, when the line has no other place to end.</summary>
public class CutWordBreakTests
{
    /// <summary>Glyphs with an advance of exactly 1 point per character (U+2028 a forced break of no width).</summary>
    private static ValueList<ShapedGlyph> Unit(string text) =>
        [.. text.Select(character => character == '\u2028'
            ? new ShapedGlyph(new GlyphId(0), 0, character.ToString()) { IsLineBreak = true, IsInvisible = true }
            : new ShapedGlyph(new GlyphId(1), 1, character.ToString()))];

    private static readonly RunWhiteSpace Anywhere = RunWhiteSpace.Initial with { OverflowWrap = OverflowWrap.Anywhere };
    private static readonly RunWhiteSpace Normal = RunWhiteSpace.Initial;

    private static List<string> Lines(double width, LineBreakTailoring tailoring, params (string Text, RunWhiteSpace Mode)[] runs) =>
        [.. GreedyLineBreaker.BreakLines([.. runs.Select(run => Unit(run.Text))], [.. runs.Select(run => run.Mode)], width,
                (index, piece, _, _) => Result<ValueList<ShapedGlyph>, Ave.Extensions.ErrorPaths.Error>.Success(Unit(piece)), [], 0, tailoring).Value
            .Select(line => string.Concat(line.Segments.SelectMany(segment => segment.Glyphs).Select(glyph => glyph.Text)))];

    private static List<string> Lines(double width, params (string Text, RunWhiteSpace Mode)[] runs) => Lines(width, LineBreakTailoring.None, runs);

    [Fact]
    public void A_word_wider_than_the_line_is_cut_where_the_line_is_full() =>
        Lines(3, ("abcdefgh", Anywhere)).Should().Equal("abc", "def", "gh");

    [Fact]
    public void Without_anywhere_or_in_text_that_does_not_wrap_the_word_overflows()
    {
        Lines(3, ("abcdefgh", Normal)).Should().Equal("abcdefgh");
        Lines(3, ("abcdefgh", Anywhere with { Wrap = TextWrapMode.NoWrap })).Should().Equal("abcdefgh");
    }

    [Fact]
    public void A_word_after_another_moves_to_the_next_line_before_it_is_cut() =>
        Lines(3, ("ab cdefgh", Anywhere)).Should().Equal("ab", "cde", "fgh");

    [Fact]
    public void A_place_where_the_line_may_end_inside_the_word_comes_before_the_cut()
    {
        Lines(3, ("a-bcdef", Anywhere)).Should().Equal("a-", "bcd", "ef");
        Lines(3, LineBreakTailoring.ReportViewer, ("a-bcdef", Anywhere)).Should().Equal("a-", "bcd", "ef");
        Lines(3, LineBreakTailoring.ReportViewer, ("a/bcdef", Anywhere)).Should().Equal("a/b", "cde", "f");
    }

    [Fact]
    public void A_line_narrower_than_one_character_holds_one_character()
    {
        Lines(0.5, ("abc", Anywhere)).Should().Equal("a", "b", "c");
        Lines(0.5, LineBreakTailoring.ReportViewer, ("ab cd", Anywhere with { Collapse = WhiteSpaceCollapse.Preserve })).Should().Equal("a", "b", " ", "c", "d");
    }

    [Fact]
    public void The_run_of_the_character_before_the_cut_decides() =>
        Lines(2, ("abc", Normal), ("def", Anywhere)).Should().Equal("abcd", "ef");

    [Fact]
    public void A_forced_break_ends_a_cut_word() =>
        Lines(4, ("abcdef\u2028gh", Anywhere)).Should().Equal("abcd", "ef\u2028", "gh");

    [Fact]
    public void A_cut_line_ends_at_no_word_break()
    {
        var lines = GreedyLineBreaker.BreakLines([Unit("abcdef gh")], [Anywhere], 4,
            (index, piece, _, _) => Result<ValueList<ShapedGlyph>, Ave.Extensions.ErrorPaths.Error>.Success(Unit(piece)), [], 0, LineBreakTailoring.None).Value;
        lines.Select(line => line.EndsAtWordBreak).Should().Equal(false, true, false);
    }

    /// <summary>BOUNDED WORK: a word of 40,000 characters in a line one character wide is 40,000 lines, each found by a pass
    /// over that line's glyphs and at most a few lines shaped as they are: a quarter of a second alone, where work that grows
    /// with the square of the length takes half a minute.</summary>
    [Fact]
    public void A_very_long_word_is_cut_in_bounded_work()
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        Lines(1, ("x" + new string('y', 39_999), Anywhere)).Should().HaveCount(40_000);
        watch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(15), "cut in work that grows with the square of the length, this takes half a minute");
    }
}
