using Ave.Extensions.Documents.Core;
using Ave.Extensions.Documents.DocumentModel;
using Ave.Extensions.Documents.Layout;
using Ave.Extensions.Documents.PageModel;
using Ave.Extensions.Documents.TestSupport;
using static UnitTests.Extensions.Documents.Layout.Models;

namespace UnitTests.Extensions.Documents.Layout;

/// <summary>
/// The line height of an element whose start meets a line break (THE RULE FOR AN ELEMENT'S START AT A BREAK,
/// <see cref="LineBoxes.EmptyRunsByLine"/>): the empty run that carries it lies on the line of the element's first content,
/// the run after it in its style; one without content lies with what stands before it, after a forced break on the line
/// after it, and after the last forced break on none; the end edge of a box with content stays on the line of its last
/// content (<c>BreakableSegments</c>). Lato at 10 pt on lines of 12 pt (<see cref="Models"/>): a line of
/// 30 pt puts its own baseline 9 pt lower and the lines after it 18 pt lower.
/// </summary>
public class ElementStartAtBreakTests
{
    private static readonly TextStyle TallStyle = Text() with { LineHeight = new LineHeight.Fixed(30.Pt()) };

    private static TextRun Run(int id, string text, TextStyle? style = null) => new(new NodeId(id), text, style ?? Text(), At(0));

    private static TextRun Tall(int id) => Run(id, string.Empty, TallStyle);

    private static Page Laid(params Node[] runs) => LaidIn(null, runs);

    // Lato 10 pt: "aaaa " is about 25 pt wide and "bbb" about 16 pt, so in 30 pt "bbb" goes to the second line.
    private static Page Narrow(params Node[] runs) => LaidIn(30, runs);

    private static Page LaidIn(double? width, Node[] runs)
    {
        var style = width is { } points ? BoxStyle.Initial with { SpecifiedWidth = new SizeValue.Fixed(points.Pt()) } : BoxStyle.Initial;
        var laid = DocumentLayout.Run(Document(new Box(new NodeId(1), SemanticRole.Paragraph, LayoutAlgorithmId.Inline, style, [.. runs], At(0))), TestFonts.Set);
        laid.IsSuccess.Should().BeTrue(laid.IsFailure ? laid.Error.ToString() : string.Empty);
        return laid.Value.Pages[0];
    }

    private static double Baseline(Page page, string text) =>
        page.Items.OfType<GlyphRun>().Single(run => string.Concat(run.Glyphs.Select(glyph => glyph.Text)).Trim() == text).Origin.Y;

    [Fact]
    public void The_line_height_of_an_element_that_starts_after_a_forced_break_counts_on_the_line_after_it()
    {
        var plain = Laid(Run(2, "a\u2028"), Run(3, "b"));
        var page = Laid(Run(2, "a\u2028"), Tall(4), Run(3, "b"));

        Baseline(page, "a").Should().BeApproximately(Baseline(plain, "a"), 1e-9, "the line before the break keeps its own height");
        Baseline(page, "b").Should().BeApproximately(Baseline(plain, "b") + 9, 1e-9, "the line after it is 30 pt high, its baseline 9 pt lower");
    }

    [Fact]
    public void After_two_forced_breaks_the_line_height_counts_on_the_line_after_the_second()
    {
        var plain = Laid(Run(2, "a\u2028"), Run(5, "\u2028"), Run(3, "b"));
        var page = Laid(Run(2, "a\u2028"), Run(5, "\u2028"), Tall(4), Run(3, "b"));

        Baseline(page, "a").Should().BeApproximately(Baseline(plain, "a"), 1e-9);
        Baseline(page, "b").Should().BeApproximately(Baseline(plain, "b") + 9, 1e-9, "the empty line between the breaks keeps its height too");
    }

    [Fact]
    public void The_line_height_of_an_element_that_starts_before_a_forced_break_counts_on_the_line_before_it()
    {
        var plain = Laid(Run(2, "a\u2028"), Run(3, "b"));
        var page = Laid(Tall(4), Run(2, "a\u2028"), Run(3, "b"));

        Baseline(page, "a").Should().BeApproximately(Baseline(plain, "a") + 9, 1e-9);
        Baseline(page, "b").Should().BeApproximately(Baseline(plain, "b") + 18, 1e-9, "the line after the break is 12 pt high again");
    }

    [Fact]
    public void The_line_height_of_an_element_whose_first_word_wraps_counts_on_the_line_of_that_word()
    {
        var plain = Narrow(Run(2, "aaaa "), Run(3, "bbb"));
        var page = Narrow(Run(2, "aaaa "), Tall(4), Run(3, "bbb", TallStyle));

        Baseline(plain, "bbb").Should().BeGreaterThan(Baseline(plain, "aaaa"), "the word wraps");
        Baseline(page, "aaaa").Should().BeApproximately(Baseline(plain, "aaaa"), 1e-9, "the line before the wrap keeps its own height");
        Baseline(page, "bbb").Should().BeApproximately(Baseline(plain, "bbb") + 9, 1e-9);
    }

    [Fact]
    public void An_element_without_content_at_a_soft_wrap_counts_on_the_line_before_it()
    {
        var plain = Narrow(Run(2, "aaaa "), Run(3, "bbb"));
        var page = Narrow(Run(2, "aaaa "), Tall(4), Run(3, "bbb"));

        Baseline(page, "aaaa").Should().BeApproximately(Baseline(plain, "aaaa") + 9, 1e-9, "the run after it is in another style, not its content");
        Baseline(page, "bbb").Should().BeApproximately(Baseline(plain, "bbb") + 18, 1e-9);
    }

    [Fact]
    public void An_element_without_content_in_a_group_of_its_own_before_another_element_counts_on_the_line_before_it()
    {
        // The front-ends give an element without content a span group of its own: what follows it does not lie in it.
        var nested = Narrow(Run(2, "aaaa "), Tall(4), Tall(5), Run(3, "bbb", TallStyle));
        var page = Narrow(Run(2, "aaaa "), Empty(6, Tall(4)), Tall(5), Run(3, "bbb", TallStyle));

        Baseline(nested, "aaaa").Should().BeApproximately(Baseline(Narrow(Run(2, "aaaa "), Run(3, "bbb")), "aaaa"), 1e-9, "a start after a start is taken as nested in it");
        Baseline(page, "aaaa").Should().BeApproximately(Baseline(nested, "aaaa") + 9, 1e-9, "the element has ended: it lies with what stands before it");
        Baseline(page, "bbb").Should().BeApproximately(Baseline(nested, "bbb") + 18, 1e-9, "the next element's start lies with its own content");
    }

    [Fact]
    public void An_element_without_content_first_in_another_counts_on_the_line_of_that_element_s_content()
    {
        var plain = Narrow(Run(2, "aaaa "), Run(3, "bbb"));
        var page = Narrow(Run(2, "aaaa "), Run(5, string.Empty), Empty(6, Tall(4)), Run(3, "bbb"));

        Baseline(page, "aaaa").Should().BeApproximately(Baseline(plain, "aaaa"), 1e-9, "the outer element's start lies with its first content, and the empty element with it");
        Baseline(page, "bbb").Should().BeApproximately(Baseline(plain, "bbb") + 9, 1e-9);
    }

    private static InlineGroup Empty(int id, TextRun run, params TextRun[] more) => new(new NodeId(id), SemanticRole.Span, run.Style, [run, .. more], At(id));

    [Fact]
    public void An_element_without_content_last_in_a_wrapped_paragraph_counts_on_its_last_line()
    {
        var plain = Narrow(Run(2, "aaaa "), Run(3, "bbb "));
        var page = Narrow(Run(2, "aaaa "), Run(3, "bbb "), Empty(6, Tall(4)));

        Baseline(page, "aaaa").Should().BeApproximately(Baseline(plain, "aaaa"), 1e-9, "the element stands after the wrap, with what stands before it");
        Baseline(page, "bbb").Should().BeApproximately(Baseline(plain, "bbb") + 9, 1e-9);
    }

    [Fact]
    public void An_element_of_only_white_space_that_collapses_away_before_another_element_counts_on_the_line_before_it()
    {
        // The HTML front-end puts the element's white space in its group with its empty run (aaaa <i> </i><b>bbb</b>).
        var plain = Narrow(Run(2, "aaaa "), Run(3, "bbb"));
        var page = Narrow(Run(2, "aaaa "), Empty(6, Tall(4), Run(7, " ", TallStyle)), Run(5, string.Empty), Run(3, "bbb"));

        Baseline(page, "aaaa").Should().BeApproximately(Baseline(plain, "aaaa") + 9, 1e-9, "the element has ended: it lies with what stands before it");
        Baseline(page, "bbb").Should().BeApproximately(Baseline(plain, "bbb") + 18, 1e-9, "its white space, which collapses away, carries its line height to no other line");
    }

    [Fact]
    public void An_element_whose_first_space_ends_the_line_before_counts_on_that_line()
    {
        var plain = Narrow(Run(2, "aaaa"), Run(3, " bbb"));
        var page = Narrow(Run(2, "aaaa"), Tall(4), Run(3, " bbb", TallStyle));

        Baseline(page, "aaaa").Should().BeApproximately(Baseline(plain, "aaaa") + 9, 1e-9);
        Baseline(page, "bbb").Should().BeApproximately(Baseline(plain, "bbb") + 27, 1e-9, "both lines are 30 pt high");
    }

    [Fact]
    public void An_element_without_content_after_the_last_forced_break_counts_on_no_line()
    {
        var plain = Laid(Run(2, "a\u2028"), Run(3, "b\u2028"));
        var page = Laid(Run(2, "a\u2028"), Run(3, "b\u2028"), Tall(4));

        Baseline(page, "a").Should().BeApproximately(Baseline(plain, "a"), 1e-9);
        Baseline(page, "b").Should().BeApproximately(Baseline(plain, "b"), 1e-9, "no line follows the last break, and the line before keeps its height");
    }

    [Fact]
    public void An_end_edge_after_a_forced_break_does_not_take_the_place_of_the_break()
    {
        var box = new InlineBoxStyle(Length.Zero, Length.Zero, new Edges(0.Pt(), 2.Pt(), 0.Pt(), 2.Pt()), default, null);
        InlineGroup Boxed(params Node[] children) => new(new NodeId(6), null, Text(), [.. children], At(6)) { Box = box };
        var plain = Laid(Boxed(Run(2, "a\u2028")), Run(3, "b"));
        var page = Laid(Boxed(Run(2, "a\u2028")), Tall(4), Run(3, "b"));

        Baseline(page, "a").Should().BeApproximately(Baseline(plain, "a"), 1e-9, "the box's end edge lies on the break's line, the element after it on the next");
        Baseline(page, "b").Should().BeApproximately(Baseline(plain, "b") + 9, 1e-9);
    }

    [Fact]
    public void An_element_without_content_after_a_box_that_ends_after_the_last_forced_break_counts_on_no_line()
    {
        var box = new InlineBoxStyle(Length.Zero, Length.Zero, default, default, new Color(255, 0, 0));
        InlineGroup Boxed(params Node[] children) => new(new NodeId(6), null, Text(), [.. children], At(6)) { Box = box };
        var plain = Laid(Run(2, "a\u2028"), Boxed(Run(3, "b\u2028")));
        var page = Laid(Run(2, "a\u2028"), Boxed(Run(3, "b\u2028")), Tall(4));

        Baseline(page, "b").Should().BeApproximately(Baseline(plain, "b"), 1e-9, "the box's end edge stays on the break's line, which the empty element after it does not raise");
    }

    [Fact]
    public void A_box_whose_content_ends_in_a_forced_break_keeps_its_end_edge_on_that_line()
    {
        var box = new InlineBoxStyle(Length.Zero, Length.Zero, new Edges(0.Pt(), 3.Pt(), 0.Pt(), 3.Pt()), default, null);
        InlineGroup Boxed(params Node[] children) => new(new NodeId(6), null, Text(), [.. children], At(6)) { Box = box };
        var plain = Laid(Run(2, "a\u2028"), Run(3, "b"));
        var page = Laid(Boxed(Run(2, "a\u2028")), Run(3, "b"));

        X(page, "b").Should().BeApproximately(X(plain, "b"), 1e-9, "the end padding stays after the box's last content, on the line before");
    }

    [Fact]
    public void Nested_boxes_whose_content_ends_in_a_forced_break_keep_both_end_edges_on_that_line()
    {
        var box = new InlineBoxStyle(Length.Zero, Length.Zero, new Edges(0.Pt(), 3.Pt(), 0.Pt(), 0.Pt()), default, null);
        InlineGroup Boxed(int id, params Node[] children) => new(new NodeId(id), null, Text(), [.. children], At(id)) { Box = box };
        var plain = Laid(Run(2, "a\u2028"), Run(3, "b"));
        var page = Laid(Boxed(6, Boxed(7, Run(2, "a\u2028"))), Run(3, "b"));

        X(page, "b").Should().BeApproximately(X(plain, "b"), 1e-9, "the inner box's content is the outer box's too: both end paddings stay on the line before");
    }

    [Fact]
    public void An_element_whose_first_content_is_an_atomic_inline_in_another_style_counts_on_that_inline_s_line()
    {
        var image = new Box(new NodeId(8), SemanticRole.Figure("x"), LayoutAlgorithmId.Image, BoxStyle.Initial with { Text = Text() },
            [new ImageNode(new NodeId(9), TestImages.Load("baseline-rgb.jpg"), 12.Pt(), null, At(0))], At(8));
        var plain = Narrow(Run(2, "aaaa "), image, Run(3, "bbb"));
        var page = Narrow(Run(2, "aaaa "), Tall(4), image, Run(3, "bbb", TallStyle));

        Baseline(page, "aaaa").Should().BeApproximately(Baseline(plain, "aaaa"), 1e-9, "the image is the element's first content, also where its own style differs (an underlined element's image has none)");
    }

    private static double X(Page page, string text) =>
        page.Items.OfType<GlyphRun>().Single(run => string.Concat(run.Glyphs.Select(glyph => glyph.Text)).Trim() == text).Origin.X;
}
