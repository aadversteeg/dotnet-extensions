using Ave.Extensions.Documents.Core;
using Ave.Extensions.Documents.DocumentModel;
using Ave.Extensions.Documents.Fonts;
using Ave.Extensions.Documents.Layout;
using Ave.Extensions.Documents.TestSupport;

namespace UnitTests.Extensions.Documents.Layout;

/// <summary>
/// ReportViewer's text rules as profile values (<see cref="FontMetricRounding.WindowsThousandthInches"/>,
/// <see cref="LengthRounding.ThousandthInches"/>, <see cref="TextAdvances.MeasuredKernedDrawnPlain"/>), with the numbers of
/// the reference's cases (tools/reference/reportviewer, README, "What the reference does"): Lato, a page margin of 20 pt, so
/// the grid of a thousandth of an inch (0.072 pt) starts at 20 pt.
/// </summary>
public class ReportViewerTextRuleTests
{
    private static readonly LayoutProfile ReportViewer = new()
    {
        FontMetricRounding = FontMetricRounding.WindowsThousandthInches,
        LengthRounding = LengthRounding.ThousandthInches,
        TextAdvances = TextAdvances.MeasuredKernedDrawnPlain,
        TextClip = TextClip.ContentBox,
    };

    private static TextStyle Text(double size, LineHeight? lineHeight = null) =>
        new TextStyle(TestFonts.Regular.Names.Family, size.Pt(), FontWeight.Regular, Color.Black) { WhiteSpaceCollapse = WhiteSpaceCollapse.Preserve, LineHeight = lineHeight ?? LineHeight.Normal.Instance };

    /// <summary>One paragraph of <paramref name="text"/> in a box at (<paramref name="left"/>, <paramref name="top"/>) below
    /// the page area's corner, <paramref name="width"/> wide; its lines with their places on the page.</summary>
    private static List<(LineFragment Line, Point At)> Lines(string text, double size, double left, double top, double width, TextAlign align = TextAlign.Left, LayoutProfile? profile = null, LineHeight? lineHeight = null)
    {
        var style = Text(size, lineHeight);
        var paragraph = new Box(new NodeId(2), SemanticRole.Paragraph, LayoutAlgorithmId.Inline,
            BoxStyle.Initial with { Text = style, TextAlign = align, Margin = new Edges(top.Pt(), 0.Pt(), 0.Pt(), left.Pt()), SpecifiedWidth = new SizeValue.Fixed(width.Pt()) },
            [new TextRun(new NodeId(3), text, style, Models.At(0))], Models.At(0));
        var document = new StyledDocument(new DocumentMetadata("Test", null), new PageStyle(600.Pt(), 400.Pt(), Edges.All(20.Pt())), Models.Flow(1, [paragraph]))
        {
            Profile = profile ?? ReportViewer,
        };

        var page = Paginator.Paginate(LayoutEnvironment.Create(new FontSet([TestFonts.Regular])), document).Value.Single();
        var found = new List<(LineFragment, Point)>();
        var pending = new Stack<(Fragment Fragment, Point At)>([(page.Root.Fragment, page.Root.Offset)]);
        while (pending.Count > 0)
        {
            var (fragment, at) = pending.Pop();
            if (fragment is LineFragment line)
            {
                found.Add((line, at));
            }
            else if (fragment is BoxFragment box)
            {
                foreach (var child in box.Children)
                {
                    pending.Push((child.Fragment, at + child.Offset));
                }
            }
        }

        return [.. found.OrderBy(entry => entry.Item2.Y)];
    }

    /// <summary>The start of the one line of a right-aligned paragraph of the given runs at 14 pt, its content from 192 pt
    /// to 348 pt (on the grid 192.008 and 156.024 wide).</summary>
    private static double RightAlignedStart(params string[] runs)
    {
        var style = Text(14);
        var paragraph = new Box(new NodeId(2), SemanticRole.Paragraph, LayoutAlgorithmId.Inline,
            BoxStyle.Initial with { Text = style, TextAlign = TextAlign.Right, Margin = new Edges(2.Pt(), 0.Pt(), 0.Pt(), 172.Pt()), SpecifiedWidth = new SizeValue.Fixed(156.Pt()) },
            [.. runs.Select((run, index) => (Node)new TextRun(new NodeId(3 + index), run, style, Models.At(0)))], Models.At(0));
        var document = new StyledDocument(new DocumentMetadata("Test", null), new PageStyle(600.Pt(), 400.Pt(), Edges.All(20.Pt())), Models.Flow(1, [paragraph])) { Profile = ReportViewer };
        var page = Paginator.Paginate(LayoutEnvironment.Create(new FontSet([TestFonts.Regular])), document).Value.Single();
        var pending = new Stack<(Fragment Fragment, Point At)>([(page.Root.Fragment, page.Root.Offset)]);
        while (pending.Count > 0)
        {
            var (fragment, at) = pending.Pop();
            if (fragment is LineFragment line)
            {
                return Origin((line, at)).Start;
            }

            foreach (var child in (fragment as BoxFragment)?.Children ?? [])
            {
                pending.Push((child.Fragment, at + child.Offset));
            }
        }

        throw new InvalidOperationException("no line");
    }

    [Fact]
    public void Kerning_stops_at_a_run_and_each_run_is_measured_to_the_nearest_thousandth_on_its_own()
    {
        // text-kern-runs: AV at 14 pt as one run is 18.216 pt (kerned), as two runs 19.008 pt: A and V each measured on its
        // own to the nearest thousandth, the pair not taken, also in one font and style.
        var right = 192.008 + 156.024;
        (right - RightAlignedStart("AV")).Should().BeApproximately(18.216, 1e-9);
        (right - RightAlignedStart("A", "V")).Should().BeApproximately(19.008, 1e-9);
    }

    private static (double Start, double Baseline) Origin((LineFragment Line, Point At) line)
    {
        var first = line.Line.Children.First(child => child.Fragment is TextFragment);
        return (line.At.X + first.Offset.X, line.At.Y + first.Offset.Y + ((TextFragment)first.Fragment).Ascent);
    }

    [Theory]
    // t3-lines: Lato at 8, 9, 10, 12 and 14 pt; t2-wrap-7.5: each part to the nearest thousandth on its own (116 + 31).
    [InlineData(8, 11.304)]
    [InlineData(9, 12.744)]
    [InlineData(10, 14.184)]
    [InlineData(12, 16.992)]
    [InlineData(14, 19.8)]
    [InlineData(7.5, 10.584)]
    public void A_line_is_the_Windows_ascent_and_descent_each_to_the_nearest_thousandth_of_an_inch(double size, double height)
    {
        var lines = Lines("Line1 Hxg\nLine2 Hxg", size, 2, 2, 200);

        lines.Should().HaveCount(2);
        lines[0].Line.Size.Height.Should().BeApproximately(height, 1e-9);
        (Origin(lines[1]).Baseline - Origin(lines[0]).Baseline).Should().BeApproximately(height, 1e-9, "baselines are a line apart");
    }

    [Theory]
    // t4-box: content left at 22, 152, 282 and 412 pt starts the text at 22.016, 151.976, 282.008 and 411.968 pt; the first
    // baseline is the content top (22) plus the ascent at 10 pt (11.16) put on the grid: 33.176.
    [InlineData(2, 22.016)]
    [InlineData(132, 151.976)]
    [InlineData(262, 282.008)]
    [InlineData(392, 411.968)]
    public void A_line_starts_and_stands_on_the_grid_of_a_thousandth_of_an_inch_from_the_page_area_s_corner(double left, double start)
    {
        var origin = Origin(Lines("Mid Text", 10, left, 2, 120)[0]);

        origin.Start.Should().BeApproximately(start, 1e-9);
        origin.Baseline.Should().BeApproximately(33.176, 1e-9);
    }

    [Fact]
    public void The_default_profile_keeps_the_exact_places()
    {
        var origin = Origin(Lines("Mid Text", 10, 132, 2, 120, profile: LayoutProfile.Default)[0]);

        origin.Start.Should().BeApproximately(152, 1e-9);
    }

    [Fact]
    public void A_right_aligned_kerned_line_is_placed_by_its_measured_width_and_drawn_without_kerning()
    {
        // t1-width-14: AVAVAV measured 53.064 pt (kerned, to the nearest thousandth), drawn wider (advances in whole
        // thousandths of an em, no kerning); it starts its measured width before the content right edge on the grid.
        var line = Lines("AVAVAV", 14, 172, 2, 156, TextAlign.Right)[0];
        var text = (TextFragment)line.Line.Children.First(child => child.Fragment is TextFragment).Fragment;

        Math.Round(text.Size.Width / 0.072).Should().Be(737, "53.064 pt is 737 thousandths");
        // 4,062 thousandths of an em at 14 pt; the print writes the size as 13.999 pt and so draws 56.864 pt.
        text.Glyphs.Sum(glyph => glyph.Advance).Should().BeApproximately(4.062 * 14, 1e-9);
        // The content left 192 is 192.008 on the grid, the content width 156 is 156.024 to the nearest thousandth.
        (192.008 + 156.024 - Origin(line).Start).Should().BeApproximately(53.064, 1e-9);
    }

    [Fact]
    public void A_centred_line_starts_half_its_free_width_to_the_nearest_thousandth_after_the_content_left()
    {
        var line = Lines("AVAVAV", 14, 342, 2, 156, TextAlign.Center)[0];
        var measured = Math.Round(((TextFragment)line.Line.Children.First(child => child.Fragment is TextFragment).Fragment).Size.Width / 0.072) * 0.072;

        var free = (156 - measured) / 2;
        Origin(line).Start.Should().BeApproximately(362 + (Math.Floor((free / 0.072) + 0.5) * 0.072), 1e-9);
    }

    [Theory]
    // A box whose content width lies exactly on half a thousandth below the line's width on the grid is, to the nearest
    // thousandth (a half goes away from zero), as wide as the line: the line keeps its last word; a hair narrower wraps it.
    // In doubles such a width falls a hair below the half for about one width in eleven: the sweep of sizes meets some.
    [InlineData("The quick brown fox jumps", 6)]
    [InlineData("The quick brown fox jumps", 6.25)]
    [InlineData("The quick brown fox jumps", 6.5)]
    [InlineData("The quick brown fox jumps", 6.75)]
    [InlineData("The quick brown fox jumps", 7)]
    [InlineData("The quick brown fox jumps", 7.25)]
    [InlineData("The quick brown fox jumps", 7.5)]
    [InlineData("The quick brown fox jumps", 7.75)]
    [InlineData("The quick brown fox jumps", 8)]
    [InlineData("The quick brown fox jumps", 8.25)]
    [InlineData("The quick brown fox jumps", 8.5)]
    [InlineData("The quick brown fox jumps", 8.75)]
    [InlineData("The quick brown fox jumps", 9)]
    [InlineData("The quick brown fox jumps", 9.25)]
    [InlineData("The quick brown fox jumps", 9.5)]
    [InlineData("The quick brown fox jumps", 9.75)]
    [InlineData("The quick brown fox jumps", 10)]
    [InlineData("The quick brown fox jumps", 10.25)]
    [InlineData("The quick brown fox jumps", 10.5)]
    [InlineData("The quick brown fox jumps", 10.75)]
    [InlineData("The quick brown fox jumps", 11)]
    [InlineData("The quick brown fox jumps", 11.25)]
    [InlineData("The quick brown fox jumps", 11.5)]
    [InlineData("The quick brown fox jumps", 11.75)]
    [InlineData("The quick brown fox jumps", 12)]
    [InlineData("The quick brown fox jumps", 12.25)]
    [InlineData("The quick brown fox jumps", 12.5)]
    [InlineData("The quick brown fox jumps", 12.75)]
    [InlineData("The quick brown fox jumps", 13)]
    [InlineData("The quick brown fox jumps", 13.25)]
    [InlineData("The quick brown fox jumps", 13.5)]
    [InlineData("The quick brown fox jumps", 13.75)]
    [InlineData("The quick brown fox jumps", 14)]
    [InlineData("Seven wide words cover it", 7.5)]
    [InlineData("Totals and Values at Year end", 9)]
    [InlineData("WWWW MMMM", 14)]
    public void At_a_tie_of_the_wrap_rule_the_content_width_goes_up_and_the_line_keeps_its_last_word(string text, double size)
    {
        var one = Lines(text, size, 2, 2, 400)[0];
        var width = Math.Floor((((TextFragment)one.Line.Children.First(child => child.Fragment is TextFragment).Fragment).Size.Width / 0.072) + 0.5) * 0.072;

        Lines(text, size, 2, 2, width - 0.036).Should().HaveCount(1, "{0} thousandths less a half is {0} to the nearest", Math.Round(width / 0.072));
        Lines(text, size, 2, 2, width - 0.0361).Should().HaveCount(2);
    }

    [Fact]
    public void A_centred_line_off_the_grid_puts_its_content_left_and_its_half_free_width_on_the_grid_apart()
    {
        // Content left 362.0432 pt (4,750.6 thousandths from the page area: 4,751 on the grid), AVAVAV at 14 pt measured 737
        // thousandths in 156 pt: half the free width 51.468 pt is 715 thousandths, 51.48 pt. The start is 362.072 + 51.48;
        // the sum put on the grid at once would give 413.48.
        var line = Lines("AVAVAV", 14, 342.0432, 2, 156, TextAlign.Center)[0];

        Origin(line).Start.Should().BeApproximately(362.072 + 51.48, 1e-9);
    }

    [Fact]
    public void A_glyph_is_drawn_at_its_advance_in_thousandths_of_an_em_cut_not_to_the_nearest()
    {
        // Lato's N is 1,527 of 2,000 units, 763.5 thousandths of an em: drawn at 763 (cut), so NNN at 10 pt is 22.89 pt,
        // where the nearest thousandth would give 22.92.
        var line = Lines("NNN", 10, 2, 2, 200)[0];
        var text = (TextFragment)line.Line.Children.First(child => child.Fragment is TextFragment).Fragment;

        TestFonts.Regular.AdvanceWidth(TestFonts.Regular.GlyphFor(new System.Text.Rune('N')).Value).Should().Be(1527);
        text.Glyphs.Sum(glyph => glyph.Advance).Should().BeApproximately(3 * 0.763 * 10, 1e-9);
    }

    [Fact]
    public void A_line_keeps_its_last_word_while_the_content_width_to_the_nearest_thousandth_is_at_least_its_width()
    {
        // The plain rule (README, "Wrapping"): the content width on the grid against the line's width on the grid.
        var one = Lines("The quick brown fox jumps", 10, 2, 2, 400)[0];
        var width = Math.Floor((((TextFragment)one.Line.Children.First(child => child.Fragment is TextFragment).Fragment).Size.Width / 0.072) + 0.5) * 0.072;

        Lines("The quick brown fox jumps", 10, 2, 2, width - 0.035).Should().HaveCount(1, "a box half a thousandth narrower is the same width to the nearest thousandth");
        Lines("The quick brown fox jumps", 10, 2, 2, width - 0.072).Should().HaveCount(2, "a box a thousandth narrower wraps the last word");
    }

    [Fact]
    public void A_space_at_the_end_of_a_wrapped_line_hangs_for_the_fit_and_counts_for_the_alignment()
    {
        // t2-wrap-sentences-*: a right-aligned first line with its space starts left of the content box, by the space.
        var lines = Lines("aaaa bbbb", 10, 2, 2, 25, TextAlign.Right);
        var first = (TextFragment)lines[0].Line.Children.First(child => child.Fragment is TextFragment).Fragment;
        var withSpace = first.Glyphs.Count;

        lines.Should().HaveCount(2);
        withSpace.Should().Be(5, "the space stays at the end of the first line");
        var space = TestFonts.Regular.Metrics.ToPoints(TestFonts.Regular.AdvanceWidth(TestFonts.Regular.GlyphFor(new System.Text.Rune(' ')).Value), 10);
        var aaaa = TestFonts.Regular.Metrics.ToPoints(4 * TestFonts.Regular.AdvanceWidth(TestFonts.Regular.GlyphFor(new System.Text.Rune('a')).Value), 10);
        var measured = Math.Floor(((aaaa + space) / 0.072) + 0.5) * 0.072;
        Origin(lines[0]).Start.Should().BeApproximately(22.016 + 24.984 - measured, 1e-9, "the content left 22 is 22.016 on the grid, the content width 25 is 24.984 to the nearest thousandth");
    }

    /// <summary>A placed box at (2, 2) in the page area, 120 pt wide, with padding 2 on every side, holding four lines of
    /// 10 pt; painted.</summary>
    private static List<Ave.Extensions.Documents.PageModel.DrawItem> Painted(double height, bool grows, LayoutProfile profile)
    {
        var style = Text(10);
        var paragraph = new Box(new NodeId(3), SemanticRole.Paragraph, LayoutAlgorithmId.Inline, BoxStyle.Initial with { Text = style },
            [new TextRun(new NodeId(4), "Row1\nRow2\nRow3\nRow4", style, Models.At(0))], Models.At(0));
        var textbox = new Box(new NodeId(2), SemanticRole.Generic, LayoutAlgorithmId.Flow,
            BoxStyle.Initial with { Placement = new Placement(2.Pt(), 2.Pt(), 120.Pt(), height.Pt()) { Grows = grows }, Padding = Edges.All(2.Pt()) },
            [paragraph], Models.At(0));
        var area = new Box(new NodeId(1), SemanticRole.Generic, LayoutAlgorithmId.Placed, BoxStyle.Initial, [textbox], Models.At(0));
        var document = new StyledDocument(new DocumentMetadata("Test", null), new PageStyle(600.Pt(), 400.Pt(), Edges.All(20.Pt())), Models.Flow(5, [area]))
        {
            Profile = profile,
        };

        return [.. DocumentLayout.Run(document, LayoutEnvironment.Create(new FontSet([TestFonts.Regular]))).Value.Pages.Single().Items];
    }

    [Theory]
    // t4-box: content boxes 8, 14, 18 and 26 pt high (boxes 12, 18, 22 and 30 with padding 2) draw 1, 1, 2 and 2 lines of
    // 14.184 pt: a line is drawn when its top lies inside the content box.
    [InlineData(12, 1)]
    [InlineData(18, 1)]
    [InlineData(22, 2)]
    [InlineData(30, 2)]
    public void A_box_that_does_not_grow_draws_the_lines_whose_top_lies_inside_its_content_box_under_a_clip_to_it(double height, int lines)
    {
        var items = Painted(height, grows: false, ReportViewer);

        items.OfType<Ave.Extensions.Documents.PageModel.GlyphRun>().Should().HaveCount(lines);
        var clip = items.OfType<Ave.Extensions.Documents.PageModel.ClipStart>().Single().Area;
        clip.Should().Be(new Rect(new Point(24, 24), new Size(116, height - 4)), "the clip is the content box: the box less its padding");
    }

    [Fact]
    public void A_box_that_grows_draws_every_line_under_its_clip_and_the_default_profile_draws_every_line_without_one()
    {
        Painted(12, grows: true, ReportViewer).OfType<Ave.Extensions.Documents.PageModel.GlyphRun>().Should().HaveCount(4);
        var plain = Painted(12, grows: false, LayoutProfile.Default);
        plain.OfType<Ave.Extensions.Documents.PageModel.GlyphRun>().Should().HaveCount(4);
        plain.OfType<Ave.Extensions.Documents.PageModel.ClipStart>().Should().BeEmpty();
    }

    /// <summary>The width a paragraph of <paramref name="text"/> in <paramref name="font"/> at 10 pt is measured with: its line's
    /// text fragment, as wide as its measured advances.</summary>
    private static double MeasuredWidth(TrueTypeFont font, string text, LayoutProfile profile)
    {
        var style = new TextStyle(font.Names.Family, 10.Pt(), FontWeight.Regular, Color.Black);
        var paragraph = new Box(new NodeId(2), SemanticRole.Paragraph, LayoutAlgorithmId.Inline, BoxStyle.Initial with { Text = style },
            [new TextRun(new NodeId(3), text, style, Models.At(0))], Models.At(0));
        var document = new StyledDocument(new DocumentMetadata("Test", null), new PageStyle(600.Pt(), 400.Pt(), Edges.All(20.Pt())), Models.Flow(1, [paragraph])) { Profile = profile };
        var page = Paginator.Paginate(LayoutEnvironment.Create(new FontSet([font])), document).Value.Single();
        var line = (LineFragment)((BoxFragment)((BoxFragment)page.Root.Fragment).Children[0].Fragment).Children[0].Fragment;
        return line.Children.Select(child => child.Fragment).OfType<TextFragment>().Sum(fragment => fragment.Size.Width);
    }

    [Fact]
    public void A_font_with_a_kern_table_is_measured_without_kerning_also_where_it_has_GPOS_kerning()
    {
        // Kerning by font, measured once outside the reference folder's cases: Theano Didot has a 'kern' table and GPOS
        // kerning; the shaper kerns "AV" by its GPOS pair, the ReportViewer value measures the plain advances.
        var font = TestFonts.TheanoDidot;
        var plain = font.Metrics.ToPoints(font.AdvanceWidth(font.GlyphFor(new System.Text.Rune('A')).Value) + font.AdvanceWidth(font.GlyphFor(new System.Text.Rune('V')).Value), 10);

        MeasuredWidth(font, "AV", ReportViewer).Should().BeApproximately(plain, 1e-9);
        MeasuredWidth(font, "AV", LayoutProfile.Default).Should().BeLessThan(plain - 0.5, "the shaper kerns the pair");
    }

    [Fact]
    public void A_font_without_a_kern_table_is_measured_with_its_GPOS_kern_pairs()
    {
        var font = TestFonts.Regular;
        font.Layout.Kerning.Subtables.Should().BeEmpty("Lato has no 'kern' table");
        MeasuredWidth(font, "AVAVAV", ReportViewer).Should().BeApproximately(MeasuredWidth(font, "AVAVAV", LayoutProfile.Default), 1e-9);
    }

    [Theory]
    // t2-wrap-sentences-9-2: AVAVAV WAVE before AVAVAV at 9 pt, right-aligned in 62.817 pt: the first line measured on its
    // own is 64.1205 pt, 891 thousandths, so it starts at 22.016 + 62.784 - 64.152 = 20.648 (the print); its space kerned
    // with the next line's A would give 20.936 + ... = 21.008. t2-wrap-sentences-8-1: Award Vote Yearly before Tower at 8 pt
    // in 64.716 pt counts the pair of y and the space: 911 thousandths, a start of 21.152 (the print), not 21.008.
    [InlineData("AVAVAV WAVE AVAVAV", 9, 62.817, 20.648)]
    [InlineData("Award Vote Yearly Tower", 8, 64.716, 21.152)]
    public void A_wrapped_right_aligned_line_is_measured_on_its_own_with_the_space_at_its_end(string text, double size, double width, double start)
    {
        var lines = Lines(text, size, 2, 2, width, TextAlign.Right);

        lines.Should().HaveCount(2);
        Origin(lines[0]).Start.Should().BeApproximately(start, 1e-9);
    }

    [Fact]
    public void Every_line_s_baseline_lies_on_the_grid_also_where_the_lines_are_not_a_whole_number_of_thousandths_apart()
    {
        // README, "Places": the origin of every text lies on the grid. Lines 15 pt apart (208.33 thousandths) each go to the
        // nearest point of the grid; moved as far as the first line, the second would lie a third of a thousandth off it.
        var lines = Lines("a\nb\nc\nd", 10, 2, 2, 200, lineHeight: new LineHeight.Fixed(15.Pt()));

        lines.Should().HaveCount(4);
        foreach (var line in lines)
        {
            var units = (Origin(line).Baseline - 20) / 0.072;
            units.Should().BeApproximately(Math.Round(units), 1e-6, "every baseline lies on the grid");
        }

        (Origin(lines[1]).Baseline - Origin(lines[0]).Baseline).Should().NotBeApproximately(15, 1e-6);
    }
}
