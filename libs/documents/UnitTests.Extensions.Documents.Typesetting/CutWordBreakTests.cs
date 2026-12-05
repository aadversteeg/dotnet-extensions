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

    /// <summary>Not measured: a no-break space is cut beside like any other character where the line is full, and so is a
    /// run of no-break spaces.</summary>
    [Fact]
    public void Not_measured_a_word_with_a_no_break_space_is_cut_beside_it_where_the_line_is_full()
    {
        Lines(3, LineBreakTailoring.ReportViewer, ("ab\u00A0cdefg", Anywhere)).Should().Equal("ab\u00A0", "cde", "fg");
        Lines(2, LineBreakTailoring.ReportViewer, ("\u00A0\u00A0\u00A0\u00A0\u00A0", Anywhere)).Should().Equal("\u00A0\u00A0", "\u00A0\u00A0", "\u00A0");
        Lines(3, LineBreakTailoring.ReportViewer, ("1\u202F234\u202F567", Anywhere)).Should().Equal("1\u202F2", "34\u202F", "567");
    }

    /// <summary>A cut never follows ASCII white space: a combining mark after a space stays with that space (no line ends
    /// before a mark), so the word is cut before the space, and the mark does not start a line.</summary>
    [Fact]
    public void A_cut_never_follows_an_ascii_space() =>
        Lines(4, LineBreakTailoring.ReportViewer, ("abcd \u0301xyz", Anywhere with { Collapse = WhiteSpaceCollapse.Preserve })).Should().Equal("abcd", " \u0301", "xyz");

    /// <summary>The breaker reads ReportViewer's table, not Chromium's or the standard's: between letters a line may end
    /// before <c>$</c> and after <c>!</c> (case <c>breaks-letters</c>), where Chromium's table has neither and the standard
    /// has no place before <c>$</c>.</summary>
    [Fact]
    public void Under_ReportViewer_s_rules_the_breaker_reads_ReportViewer_s_table()
    {
        Lines(3, LineBreakTailoring.ReportViewer, ("ab$cdef", Anywhere)).Should().Equal("ab", "$cd", "ef");
        Lines(3, LineBreakTailoring.Chromium, ("ab$cdef", Anywhere)).Should().Equal("ab$", "cde", "f");
        Lines(4, LineBreakTailoring.ReportViewer, ("ab!cdef", Anywhere)).Should().Equal("ab!", "cdef");
        Lines(4, LineBreakTailoring.Chromium, ("ab!cdef", Anywhere)).Should().Equal("ab!c", "def");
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

    private static readonly RunWhiteSpace Preserved = Anywhere with { Collapse = WhiteSpaceCollapse.Preserve };

    /// <summary>THE RULE FOR SPACES AT A WRAP (ReportViewer's tailoring): the first space after the line's last word stays,
    /// a further one only when it starts inside the line's width, the first that does not starts the next line (each glyph
    /// 1 pt: the second space of <c>ab  c</c> starts at 3). Under the standard tailoring both stay.</summary>
    [Fact]
    public void A_further_space_stays_at_a_wrap_only_when_it_starts_inside_the_line()
    {
        Lines(2.5, LineBreakTailoring.ReportViewer, ("ab  c", Preserved)).Should().Equal("ab ", " c");
        Lines(3, LineBreakTailoring.ReportViewer, ("ab  c", Preserved)).Should().Equal("ab  ", "c");
        Lines(2.5, ("ab  c", Preserved)).Should().Equal("ab  ", "c");
    }

    /// <summary>THE RULE FOR A LINE OF SPACES: a run of spaces after a word wraps space by space, each staying while it
    /// starts inside the line (each glyph 1 pt, width 40: <c>a</c> and 40 spaces, then 41 spaces per line, the last line
    /// the rest and <c>b</c>; nothing dropped), at work in proportion to its length: four times the spaces, at most about
    /// four times the glyphs laid on the lines tried.</summary>
    [Fact]
    public void A_long_run_of_spaces_wraps_space_by_space_at_work_in_proportion_to_its_length()
    {
        long Laid(int spaces, out List<string> lines)
        {
            GreedyLineBreaker.GlyphsLaid = 0;
            lines = Lines(40, LineBreakTailoring.ReportViewer, ("a" + new string(' ', spaces) + "b", Preserved));
            return GreedyLineBreaker.GlyphsLaid;
        }

        var small = Laid(10_000, out var smallLines);
        var large = Laid(40_000, out var largeLines);
        foreach (var (lines, spaces) in new[] { (smallLines, 10_000), (largeLines, 40_000) })
        {
            lines.Should().HaveCount(1 + ((spaces - 40) / 41) + 1);
            lines[0].Should().Be("a" + new string(' ', 40));
            lines.Skip(1).SkipLast(1).Should().OnlyContain(line => line == new string(' ', 41));
            lines[^1].Should().Be(new string(' ', (spaces - 40) % 41) + "b");
        }

        large.Should().BeLessThan(5 * small);
    }

    /// <summary>THE RULE FOR SPACES AFTER A NUMBER (a value with a line break, each piece a run; each glyph 1 pt, each piece's
    /// width to the nearest thousandth of an inch): only the first space decides; when it fits, each further one stays
    /// while it starts inside the line (<c>text-break-space-further</c>): in 5.5 two of three stay, the third starts the next
    /// line; in 4.5 the first does not fit and all three start it.</summary>
    [Fact]
    public void Only_the_first_space_after_a_number_follows_the_number_rule()
    {
        Lines(5.5, LineBreakTailoring.ReportViewer, ("x\u2028", Preserved), ("ab", Preserved), ("12", Preserved), ("   c", Preserved)).Skip(1).Should().Equal("ab12  ", " c");
        Lines(4.5, LineBreakTailoring.ReportViewer, ("x\u2028", Preserved), ("ab", Preserved), ("12", Preserved), ("   c", Preserved)).Skip(1).Should().Equal("ab12", "   c");
    }

    /// <summary>Where a word of a value with a line break is cut (each glyph 1 pt, 1.008 to the nearest thousandth of an
    /// inch): a number alone after the most characters whose glyph widths, each to the nearest thousandth, fit (in 5.03 four
    /// digits, 4.032, where their width would allow five); a word of several pieces after the most pieces whose widths,
    /// each to the nearest thousandth, fit (in 4.5 <c>AB12</c>, 4.032).</summary>
    [Fact]
    public void A_number_alone_is_cut_by_its_glyphs_and_a_word_of_pieces_at_a_piece_end()
    {
        Lines(5.03, LineBreakTailoring.ReportViewer, ("x\u2028", Preserved), ("123456789", Preserved), (" a", Preserved))[1].Should().Be("1234");
        Lines(4.5, LineBreakTailoring.ReportViewer, ("x\u2028", Preserved), ("AB", Preserved), ("12", Preserved), ("CD", Preserved), (" e", Preserved))[1].Should().Be("AB12");
    }

    /// <summary>The rules of pieces hold only in a text that holds a forced break: runs without one break as one run does
    /// (a word of two runs cut between characters; the first space after <c>total 1250.50</c> stays at the line's end),
    /// with a break the space after the number starts the next line (each piece to the nearest thousandth of an inch:
    /// 13.104 and a space 1.008 pass 13.5).</summary>
    [Fact]
    public void The_rules_of_pieces_hold_only_in_a_text_with_a_forced_break()
    {
        Lines(9, LineBreakTailoring.ReportViewer, ("REFERENCEABCDEFGHIJ", Preserved), ("KLMNOP", Preserved))
            .Should().Equal(Lines(9, LineBreakTailoring.ReportViewer, ("REFERENCEABCDEFGHIJKLMNOP", Preserved)));
        Lines(13.5, LineBreakTailoring.ReportViewer, ("total ", Preserved), ("1250.50", Preserved), (" kg", Preserved)).Should().Equal("total 1250.50 ", "kg");
        Lines(13.5, LineBreakTailoring.ReportViewer, ("x\u2028", Preserved), ("total ", Preserved), ("1250.50", Preserved), (" kg", Preserved)).Should().Equal("x\u2028", "total 1250.50", " kg");
    }

    /// <summary>Not measured: a word of a text with a forced break whose first piece alone is wider than the line is cut
    /// between characters, as in a text without a break (<c>REFERENCE</c> in 9), and so is a piece of no-break spaces.</summary>
    [Fact]
    public void A_piece_wider_than_the_line_is_cut_between_characters()
    {
        var lines = Lines(9, LineBreakTailoring.ReportViewer, ("x\u2028", Preserved), ("REFERENCEABCDEFGHIJKLMNOP", Preserved), ("7", Preserved));
        lines[1].Should().Be("REFERENCE");
        lines.Should().OnlyContain(line => line.Length <= 9);
        Lines(10, LineBreakTailoring.ReportViewer, ("x\u2028", Preserved), ("1", Preserved), (new string('\u00A0', 60), Preserved), ("2", Preserved), (" b", Preserved))
            .Should().OnlyContain(line => line.TrimEnd().Length <= 10);
    }

    /// <summary>A piece wider than the line, cut by characters, costs work in proportion to its length: four times the
    /// no-break spaces, at most about four times the places a cut measures.</summary>
    [Fact]
    public void A_long_piece_cut_by_characters_takes_work_in_proportion_to_its_length()
    {
        long Measured(int spaces)
        {
            GreedyLineBreaker.PlacesMeasured = 0;
            Lines(10, LineBreakTailoring.ReportViewer, ("x\u2028", Preserved), ("1", Preserved), (new string('\u00A0', spaces), Preserved), ("2", Preserved)).Should().OnlyContain(line => line.Length <= 10);
            return GreedyLineBreaker.PlacesMeasured;
        }

        Measured(40_000).Should().BeLessThan(5 * Measured(10_000));
    }
}
