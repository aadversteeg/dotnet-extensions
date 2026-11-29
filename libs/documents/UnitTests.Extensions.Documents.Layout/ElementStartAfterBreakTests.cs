using Ave.Extensions.Documents.Core;
using Ave.Extensions.Documents.DocumentModel;
using Ave.Extensions.Documents.Layout;
using Ave.Extensions.Documents.PageModel;
using Ave.Extensions.Documents.TestSupport;
using static UnitTests.Extensions.Documents.Layout.Models;

namespace UnitTests.Extensions.Documents.Layout;

/// <summary>
/// The line height of an element that starts right after a forced break (THE RULE FOR AN ELEMENT'S START AFTER A FORCED
/// BREAK, <see cref="LineBoxes.EmptyRunsByLine"/>): the empty run that carries it lies on the line after the break, so it
/// counts there only; one before the break stays on the line before. Lato at 10 pt on lines of 12 pt (<see cref="Models"/>).
/// </summary>
public class ElementStartAfterBreakTests
{
    private static TextRun Run(int id, string text, TextStyle? style = null) => new(new NodeId(id), text, style ?? Text(), At(0));

    private static TextRun Tall(int id) => Run(id, string.Empty, Text() with { LineHeight = new LineHeight.Fixed(30.Pt()) });

    private static Page Laid(params Node[] runs)
    {
        var laid = DocumentLayout.Run(Document(new Box(new NodeId(1), SemanticRole.Paragraph, LayoutAlgorithmId.Inline, BoxStyle.Initial, [.. runs], At(0))), TestFonts.Set);
        laid.IsSuccess.Should().BeTrue(laid.IsFailure ? laid.Error.ToString() : string.Empty);
        return laid.Value.Pages[0];
    }

    private static double Baseline(Page page, string text) =>
        page.Items.OfType<GlyphRun>().Single(run => string.Concat(run.Glyphs.Select(glyph => glyph.Text)) == text).Origin.Y;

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
}
