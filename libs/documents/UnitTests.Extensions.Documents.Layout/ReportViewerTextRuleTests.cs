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
    };

    private static TextStyle Text(double size) =>
        new TextStyle(TestFonts.Regular.Names.Family, size.Pt(), FontWeight.Regular, Color.Black) { WhiteSpaceCollapse = WhiteSpaceCollapse.Preserve };

    /// <summary>One paragraph of <paramref name="text"/> in a box at (<paramref name="left"/>, <paramref name="top"/>) below
    /// the page area's corner, <paramref name="width"/> wide; its lines with their places on the page.</summary>
    private static List<(LineFragment Line, Point At)> Lines(string text, double size, double left, double top, double width, TextAlign align = TextAlign.Left, LayoutProfile? profile = null)
    {
        var style = Text(size);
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
}
