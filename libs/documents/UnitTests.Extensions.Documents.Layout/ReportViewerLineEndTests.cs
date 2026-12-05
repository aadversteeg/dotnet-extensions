using Ave.Extensions.Documents.Core;
using Ave.Extensions.Documents.DocumentModel;
using Ave.Extensions.Documents.Fonts;
using Ave.Extensions.Documents.Layout;
using Ave.Extensions.Documents.TestSupport;
using Ave.Extensions.Documents.Typesetting;

namespace UnitTests.Extensions.Documents.Layout;

/// <summary>
/// Where ReportViewer ends a line (<see cref="LineBreakRules.ReportViewer"/>), how it cuts a word wider than its box
/// (<see cref="OverflowWrap.Anywhere"/>) and how it draws a soft hyphen, with the numbers of the reference's cases
/// (tools/reference/reportviewer, README, Break places per character): Lato at 10 pt, the content widths of the cases.
/// </summary>
public class ReportViewerLineEndTests
{
    private const string SoftHyphen = "\u00AD";

    private static readonly LayoutProfile ReportViewer = new()
    {
        FontMetricRounding = FontMetricRounding.WindowsThousandthInches,
        LengthRounding = LengthRounding.ThousandthInches,
        TextAdvances = TextAdvances.MeasuredKernedDrawnPlain,
        TextClip = TextClip.ContentBox,
        LineBreakRules = LineBreakRules.ReportViewer,
    };

    /// <summary>The lines of one paragraph of <paramref name="text"/>, <paramref name="width"/> wide, each as its glyphs.</summary>
    private static List<LineFragment> Lines(string text, double width, LayoutProfile? profile = null, OverflowWrap overflow = OverflowWrap.Anywhere, TextWrapMode wrap = TextWrapMode.Wrap, double size = 10, string[]? runs = null)
    {
        var style = new TextStyle(TestFonts.Regular.Names.Family, size.Pt(), FontWeight.Regular, Color.Black)
        {
            WhiteSpaceCollapse = WhiteSpaceCollapse.Preserve,
            OverflowWrap = overflow,
            TextWrapMode = wrap,
        };
        var paragraph = new Box(new NodeId(2), SemanticRole.Paragraph, LayoutAlgorithmId.Inline,
            BoxStyle.Initial with { Text = style, Margin = new Edges(2.Pt(), 0.Pt(), 0.Pt(), 2.Pt()), SpecifiedWidth = new SizeValue.Fixed(width.Pt()) },
            [.. (runs ?? [text]).Select((run, index) => new TextRun(new NodeId(3 + index), run, style, Models.At(0)))], Models.At(0));
        var document = new StyledDocument(new DocumentMetadata("Test", null), new PageStyle(600.Pt(), 800.Pt(), Edges.All(20.Pt())), Models.Flow(1, [paragraph]))
        {
            Profile = profile ?? ReportViewer,
        };

        var page = Paginator.Paginate(LayoutEnvironment.Create(new FontSet([TestFonts.Regular])), document).Value.Single();
        var found = new List<(LineFragment Line, double Y)>();
        var pending = new Stack<(Fragment Fragment, double Y)>([(page.Root.Fragment, page.Root.Offset.Y)]);
        while (pending.Count > 0)
        {
            var (fragment, y) = pending.Pop();
            if (fragment is LineFragment line)
            {
                found.Add((line, y));
            }
            else if (fragment is BoxFragment box)
            {
                foreach (var child in box.Children)
                {
                    pending.Push((child.Fragment, y + child.Offset.Y));
                }
            }
        }

        return [.. found.OrderBy(entry => entry.Y).Select(entry => entry.Line)];
    }

    private static IEnumerable<ShapedGlyph> GlyphsOf(LineFragment line) =>
        line.Children.Select(child => child.Fragment).OfType<TextFragment>().SelectMany(text => text.Glyphs);

    private static string TextOf(LineFragment line) => string.Concat(GlyphsOf(line).Select(glyph => glyph.Text));

    private static List<string> Texts(string text, double width, LayoutProfile? profile = null, OverflowWrap overflow = OverflowWrap.Anywhere, TextWrapMode wrap = TextWrapMode.Wrap, double size = 10) =>
        [.. Lines(text, width, profile, overflow, wrap, size).Select(TextOf)];

    /// <summary><c>breaks-soft-hyphen-widths</c>: <c>Extraordinary</c> is 59.33 wide, with the hyphen 63.045, so at inner
    /// widths 60, 61.5 and 63 the word is cut before the soft hyphen, which starts the next line; at 64.5 the line ends at
    /// it. <c>Extra-ordinary-</c> needs 66.76: at 64 and 65.5 the line ends at the first soft hyphen, at 67.5 at the second.</summary>
    [Theory]
    [InlineData(60)]
    [InlineData(61.5)]
    [InlineData(63)]
    public void A_soft_hyphen_counts_its_hyphen_so_a_word_is_cut_before_it_when_the_hyphen_does_not_fit(double width) =>
        Texts("Extraordinary" + SoftHyphen + "wordlength", width).Should().Equal("Extraordinary", SoftHyphen + "wordlength");

    [Fact]
    public void A_line_ends_at_a_soft_hyphen_when_the_text_up_to_it_and_a_hyphen_fit() =>
        Texts("Extraordinary" + SoftHyphen + "wordlength", 64.5).Should().Equal("Extraordinary" + SoftHyphen, "wordlength");

    [Theory]
    [InlineData(64, "Extra" + SoftHyphen, "ordinary" + SoftHyphen)]
    [InlineData(65.5, "Extra" + SoftHyphen, "ordinary" + SoftHyphen)]
    [InlineData(67.5, "Extra" + SoftHyphen + "ordinary" + SoftHyphen, "wordlength")]
    public void Of_two_soft_hyphens_the_line_ends_at_the_last_whose_line_fits(double width, string first, string second) =>
        Texts("Extra" + SoftHyphen + "ordinary" + SoftHyphen + "wordlength", width).Take(2).Should().Equal(first, second);

    /// <summary><c>breaks-long-words</c> in 60 pt: <c>Extra-|ordinaryword|length</c> and <c>Extra-|ordinary-|wordlength</c>
    /// (soft hyphens): a hyphen or a soft hyphen inside the word ends the line before the cut does.</summary>
    [Fact]
    public void A_word_wider_than_its_box_ends_a_line_at_its_hyphen_first_and_is_cut_where_the_line_is_full_after_it()
    {
        Texts("Extra-ordinarywordlength", 60).Should().Equal("Extra-", "ordinaryword", "length");
        Texts("Extra" + SoftHyphen + "ordinary" + SoftHyphen + "wordlength", 60).Should().Equal("Extra" + SoftHyphen, "ordinary" + SoftHyphen, "wordlength");
    }

    /// <summary><c>t2-breaks</c>: a word that does not fit after other words first moves to a new line, and is cut there
    /// (README, Break places); <c>breaks-*</c>: the cut fills the line.</summary>
    [Fact]
    public void A_long_word_after_a_short_one_moves_to_the_next_line_and_is_cut_there_filling_each_line()
    {
        Texts("ab Extraordinarywordlength", 60).Should().Equal("ab ", "Extraordinary", "wordlength");

        var lines = Lines("Extraordinarywordlength", 60);
        lines.Select(TextOf).Should().Equal("Extraordinary", "wordlength");
        Lines("Extraordinaryw", 1000).Single().Size.Width.Should().BeGreaterThan(60, "one character more does not fit");
    }

    /// <summary><c>t2-digits-8</c> and the letter pairs after it (8 pt): in a box narrower than the second character with its
    /// space, the character keeps the line and the space starts the next one; where the character fits, the space hangs
    /// after it. A character alone wider than the box stays one on a line.</summary>
    [Fact]
    public void In_a_box_narrower_than_one_character_each_character_and_the_space_take_a_line()
    {
        Texts("ab cd", 2, size: 8).Should().Equal("a", "b", " ", "c", "d");
        Texts("ab cd", 5, size: 8).Should().Equal("a", "b ", "c", "d");
    }

    /// <summary>The 19 digits of <c>data-group-key-*</c> in a box narrower than them are cut between digits, each line full.</summary>
    [Fact]
    public void A_number_wider_than_its_box_is_cut_between_digits()
    {
        var lines = Texts("9223372036854775807", 40);
        string.Concat(lines).Should().Be("9223372036854775807");
        lines.Should().HaveCountGreaterThan(1);
        lines.SkipLast(1).Should().OnlyContain(line => line.Length == lines[0].Length);
    }

    /// <summary><c>text-soft-hyphen-inside</c>: <c>Extra</c> soft hyphen <c>ordinary</c> on one line is drawn with the hyphen
    /// glyph, as wide as <c>Extra-ordinary</c>; the glyph keeps the soft hyphen as its text.</summary>
    [Fact]
    public void A_soft_hyphen_inside_a_line_is_drawn_as_a_hyphen_and_keeps_its_text()
    {
        var soft = GlyphsOf(Lines("Extra" + SoftHyphen + "ordinary", 200).Single()).ToList();
        var hard = GlyphsOf(Lines("Extra-ordinary", 200).Single()).ToList();

        soft.Select(glyph => (glyph.Glyph, glyph.Advance)).Should().Equal(hard.Select(glyph => (glyph.Glyph, glyph.Advance)));
        soft[5].Text.Should().Be(SoftHyphen);
        soft[5].IsInvisible.Should().BeFalse();
    }

    [Fact]
    public void Under_the_standard_rules_a_soft_hyphen_inside_a_line_stays_invisible() =>
        GlyphsOf(Lines("Extra" + SoftHyphen + "ordinary", 200, LayoutProfile.Default).Single()).Single(glyph => glyph.Text == SoftHyphen).IsInvisible.Should().BeTrue();

    /// <summary>The cut is <c>overflow-wrap</c>'s, not the rules': with <see cref="OverflowWrap.Normal"/> a word wider than
    /// its box overflows its one line, under ReportViewer's rules too; with <see cref="OverflowWrap.Anywhere"/> it is cut
    /// under the standard rules too, after the standard's own places; text that does not wrap is never cut.</summary>
    [Fact]
    public void The_cut_belongs_to_overflow_wrap_and_only_to_text_that_wraps()
    {
        Texts("Extraordinarywordlength", 60, overflow: OverflowWrap.Normal).Should().Equal("Extraordinarywordlength");
        Texts("Extra-ordinarywordlength", 60, LayoutProfile.Default).Should().Equal("Extra-", "ordinaryword", "length");
        Texts("Extraordinarywordlength", 60, LayoutProfile.Default, overflow: OverflowWrap.Normal).Should().Equal("Extraordinarywordlength");
        Texts("Extraordinarywordlength", 60, wrap: TextWrapMode.NoWrap).Should().Equal("Extraordinarywordlength");
    }

    /// <summary><c>breaks-letters</c>: in a box that holds <c>aaaa$bb</c> the line ends before the dollar sign, as the
    /// reference's table says; Chromium's table and the standard have no place there and would cut the word after
    /// <c>aaaa$bb</c>. After <c>!</c> the line ends too, where Chromium's table has no place.</summary>
    [Fact]
    public void The_layout_reads_ReportViewer_s_table_before_a_dollar_sign_and_after_an_exclamation_mark()
    {
        var width = Lines("aaaa$bb", 1000).Single().Size.Width + 0.5;
        Texts("aaaa$bbbb", width).Should().Equal("aaaa", "$bbbb");
        Texts("aaaa!bbbb", Lines("aaaa!bb", 1000).Single().Size.Width + 0.5).Should().Equal("aaaa!", "bbbb");
    }

    /// <summary>A cut never follows ASCII white space: a combining mark after a space stays with it, so a word too wide for
    /// its box is cut before the space and the mark never starts a line.</summary>
    [Fact]
    public void A_cut_never_follows_a_space_so_a_mark_after_it_never_starts_a_line()
    {
        var width = Lines("abcd", 1000).Single().Size.Width + 0.5;
        Texts("abcd \u0301xyz", width).Should().NotContain(line => line.StartsWith('\u0301')).And.HaveElementAt(0, "abcd");
    }

    /// <summary>Not measured: a no-break space is cut beside like any other character where the line is full.</summary>
    [Fact]
    public void Not_measured_a_word_with_a_no_break_space_is_cut_beside_it()
    {
        var width = Lines("ab\u00A0", 1000).Single().Size.Width + 0.2;
        Texts("ab\u00A0cdefg", width)[0].Should().Be("ab\u00A0");
    }

    /// <summary>A line feed ends a line inside a cut word; the cut word before it is cut as any other.</summary>
    [Fact]
    public void A_forced_break_after_a_word_wider_than_its_box_ends_the_cut_word()
    {
        var lines = Texts("Extraordinarywordlength\u2028ab", 60);
        lines[0].Should().Be("Extraordinary");
        lines[1].Should().StartWith("wordlength");
        lines[^1].Should().Be("ab");
    }

    /// <summary>The width of the glyphs of <paramref name="text"/> on one line, as the line breaker measures them.</summary>
    private static double WidthOf(string text) => GlyphsOf(Lines(text, 400).Single()).Sum(glyph => glyph.Advance);

    /// <summary><c>text-digit-space</c> (README, "A space at a wrap"): of the spaces at a wrap the first stays at the end of
    /// the line, the second only when it starts inside the line's width, else it starts the next line: <c>item 12  boxes</c>
    /// with 0.05 pt to spare after <c>item 12</c> wraps as <c>item 12 </c> and <c> boxes</c>, with 4 pt as <c>item 12  </c>
    /// and <c>boxes</c>; after a letter alike. Under the standard tailoring both spaces stay.</summary>
    [Theory]
    [InlineData("item 12", "boxes", 0.05, "item 12 ", " boxes")]
    [InlineData("item 12", "boxes", 4, "item 12  ", "boxes")]
    [InlineData("item boxes", "twelve", 0.05, "item boxes ", " twelve")]
    [InlineData("item boxes", "twelve", 4, "item boxes  ", "twelve")]
    public void A_further_space_at_a_wrap_that_starts_past_the_line_s_width_starts_the_next_line(string first, string next, double spare, string line1, string line2)
    {
        var width = WidthOf(first) + spare;
        Texts(first + "  " + next, width).Should().Equal(line1, line2);
        Texts(first + "  " + next, width, ReportViewer with { LineBreakRules = LineBreakRules.Standard }).Should().Equal(first + "  ", next);
    }

    /// <summary><c>text-digit-space</c>: the first space stays at the end of the line though the line has no room for it, and
    /// the spaces after a further one that starts the next line go with it.</summary>
    [Fact]
    public void The_first_space_at_a_wrap_stays_and_the_spaces_after_the_first_that_leaves_go_with_it()
    {
        var width = WidthOf("item 12") + 0.05;
        Texts("item 12 boxes", width).Should().Equal("item 12 ", "boxes");
        Texts("item 12    boxes", width).Should().Equal("item 12 ", "   boxes");
    }

    // Lines of pieces (README, "Lines of a value that holds a line break"): the RDL front-end writes every number and every
    // text between numbers of such a value as a run of its own.

    /// <summary>The lines of runs after a line feed (the rules of pieces hold only in a text with a forced break), the empty
    /// first line left out.</summary>
    private static List<string> PieceTexts(double width, params string[] runs) =>
        [.. Lines("\n" + string.Concat(runs), width, runs: ["\n", .. runs]).Skip(1).Select(line => string.Concat(GlyphsOf(line).Where(glyph => !glyph.IsLineBreak).Select(glyph => glyph.Text)))];

    private static double PieceWidth(string text) => ThousandthInchesOf(WidthOf(text));

    private static double ThousandthInchesOf(double points) => Math.Floor((points / 0.072) + 0.5 + 1e-6) * 0.072;

    /// <summary><c>text-break-digit-space-end-10</c>: the spaces after a number start a piece of their own; all stay at the
    /// line's end when the first fits (the line's width and the space's, each to the nearest thousandth, within the inner
    /// width), else the line ends after the number and the next starts with them. One run (a value without a break)
    /// keeps the rule of a space at a wrap: the first space stays.</summary>
    [Fact]
    public void The_spaces_after_a_number_piece_go_to_the_next_line_when_the_first_does_not_fit()
    {
        string[] pieces = ["AB", "12", "CD", "3456", "  boxes"];
        var word = new[] { "AB", "12", "CD", "3456" }.Sum(PieceWidth);
        PieceTexts(word + 0.5, pieces).Should().Equal("AB12CD3456", "  boxes");
        PieceTexts(word + 3, pieces).Should().Equal("AB12CD3456  ", "boxes");
        PieceTexts(word + 0.5, "AB12CD3456  boxes").Should().Equal("AB12CD3456 ", " boxes");
    }

    /// <summary><c>text-break-fit-10</c>: a line of pieces keeps its last word when the inner width holds the sum of its
    /// pieces' widths, each to the nearest thousandth, a last number after a space glyph by glyph: <c>item 12</c> from
    /// 33.696 (one run, a value without a break: from 33.624); <c>AB12CD3456</c> from 62.280, the sum of its pieces.</summary>
    [Theory]
    [InlineData(33.624, false)]
    [InlineData(33.696, true)]
    public void A_line_of_pieces_fits_by_its_pieces_and_a_last_number_after_a_space_glyph_by_glyph(double inner, bool kept)
    {
        PieceTexts(inner, "item ", "12", " boxes")[0].TrimEnd().Should().Be(kept ? "item 12" : "item");
        Texts("item 12 boxes", 33.624)[0].TrimEnd().Should().Be("item 12");
        PieceTexts(62.28, "AB", "12", "CD", "3456", " boxes")[0].TrimEnd().Should().Be("AB12CD3456");
        PieceTexts(62.208, "AB", "12", "CD", "3456", " boxes")[0].TrimEnd().Should().Be("AB12CD");
    }

    /// <summary><c>text-break-digit-space</c>: the glyph-by-glyph width of a last number holds on the line that starts the
    /// value's line only; a later line of the same pieces fits by its pieces (<c>34 56</c> after <c>12 </c>, kept at an inner
    /// width of 25.776 where glyph by glyph it would need 25.848).</summary>
    [Fact]
    public void A_wrapped_line_of_pieces_fits_by_its_pieces_alone()
    {
        PieceTexts(25.81, "12", " ", "34", " ", "56").Should().Equal("12 ", "34 56");
    }

    /// <summary><c>text-break-digit-space-end-*</c>: a word of several pieces that does not fit is cut where a piece ends
    /// (<c>AB12CD</c> and <c>3456 boxes</c>); a number alone between characters (<c>123456789</c> and <c>0 boxes</c>).</summary>
    [Fact]
    public void A_word_of_pieces_is_cut_where_a_piece_ends_and_a_number_alone_between_characters()
    {
        PieceTexts(56, "AB", "12", "CD", "3456", " boxes").Should().Equal("AB12CD", "3456 boxes");
        PieceTexts(56, "1234567890", " boxes").Should().Equal("123456789", "0 boxes");
    }

    /// <summary><c>text-break-digit-space-places</c>: <c>item twelve AB12CD3456 boxes</c> after a line feed, after
    /// <c>head</c> and one, and as the first line of a value with a later break, in a box where the space after the number
    /// does not fit: the next line starts with it; in a box where it fits it stays.</summary>
    [Theory]
    [InlineData("\n")]
    [InlineData("head\n")]
    [InlineData("")]
    public void The_space_after_a_number_moves_wherever_the_break_stands(string front)
    {
        string[] pieces = front.Length > 0 ? [front + "item twelve AB", "12", "CD", "3456", " boxes"] : ["item twelve AB", "12", "CD", "3456", " boxes\n", "last"];
        var line = new[] { "item twelve AB", "12", "CD", "3456" }.Sum(PieceWidth);
        var next = PieceTexts(line + 1, pieces).Where(text => text.Length > 0 && text != "head" && text != "last").ToList();
        next.Should().Equal("item twelve AB12CD3456", " boxes");
        PieceTexts(line + 3, pieces).Where(text => text.Length > 0 && text != "head" && text != "last").Should().Equal("item twelve AB12CD3456 ", "boxes");
    }

    /// <summary>The spaces after a number that start the next line, where that line is too narrow for them and the word
    /// after them: the next line holds the spaces alone (a line of spaces is outside the rules of spaces), the word the line
    /// after; the breaker never cuts at the place where a line starts (it ends at once, without the guard of the rule it
    /// would cut there for ever).</summary>
    [Fact]
    public void Spaces_after_a_number_on_a_line_too_narrow_for_them_end_at_once()
    {
        var number = PieceWidth("3456");
        PieceTexts(number + 0.5, "\n", "3456", "      ", "ab").Where(text => text.Length > 0).Should().Equal("3456", "      ", "ab");
    }
}
