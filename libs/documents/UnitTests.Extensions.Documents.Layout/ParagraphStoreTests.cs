using Ave.Extensions.Documents.Core;
using Ave.Extensions.Documents.DocumentModel;
using Ave.Extensions.Documents.Fonts;
using Ave.Extensions.Documents.Layout;
using Ave.Extensions.Documents.TestSupport;
using static UnitTests.Extensions.Documents.Layout.Models;

namespace UnitTests.Extensions.Documents.Layout;

/// <summary>
/// A pagination keeps the shaped runs and lines of a paragraph it cut until the paragraph ends (<see cref="ParagraphStore"/>):
/// a paragraph over many pages is shaped once, the lines a later page takes are the lines a layout without the store
/// gives at that page's width, and a paragraph that ends lets go of them. A paragraph whose lines depend on the page (a
/// page counter) is shaped on every page.
/// </summary>
public class ParagraphStoreTests
{
    private static readonly LayoutEnvironment Fresh = LayoutEnvironment.Create(TestFonts.Set);

    private static LayoutEnvironment Keeping() => Fresh with { Paragraphs = new ParagraphStore() };

    private static LayoutResult.Placed Placed(LayoutEnvironment environment, Box box, ConstraintSpace space, BreakToken? incoming)
    {
        var result = InlineLayout.Layout(environment, box, space, incoming);
        result.IsSuccess.Should().BeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        return result.Value.Should().BeOfType<LayoutResult.Placed>().Subject;
    }

    private static int Lines(LayoutResult.Placed placed) => placed.Fragment.Children.Count(child => child.Fragment is LineFragment);

    [Theory]
    [InlineData(90)]
    [InlineData(60)]
    [InlineData(400)]
    public void A_paragraph_continued_at_another_width_is_broken_for_that_width(double width)
    {
        var box = Paragraph(1, Words(60));
        var environment = Keeping();
        var first = Placed(environment, box, new ConstraintSpace(180, 40, IsAtPageStart: true), null);
        first.Continuation.Should().NotBeNull("the paragraph is cut on the first page");
        environment.Paragraphs.Count.Should().Be(1, "a cut paragraph keeps its lines");

        var next = new ConstraintSpace(width, 1000, IsAtPageStart: true);
        var continued = Placed(environment, box, next, first.Continuation);
        var expected = Placed(Fresh, box, next, first.Continuation);
        var atFirstWidth = Placed(Fresh, box, new ConstraintSpace(180, 1000, IsAtPageStart: true), first.Continuation);

        Lines(expected).Should().NotBe(Lines(atFirstWidth), "the test needs a width that breaks the rest into other lines");
        continued.Should().Be(expected, "the lines kept for 180 pt are not the lines at another width");
    }

    [Fact]
    public void A_paragraph_continued_at_the_same_width_takes_the_kept_lines_and_is_laid_out_as_without_them()
    {
        var box = Paragraph(1, Words(60));
        var environment = Keeping();
        var space = new ConstraintSpace(180, 40, IsAtPageStart: true);
        var shaped = InlineLayout.ParagraphsShaped;
        var first = Placed(environment, box, space, null);
        var second = Placed(environment, box, space, first.Continuation);

        InlineLayout.ParagraphsShaped.Should().Be(shaped + 1, "the second page takes the runs the first shaped");
        second.Should().Be(Placed(Fresh, box, space, first.Continuation));
    }

    [Fact]
    public void A_paragraph_over_many_pages_is_shaped_once()
    {
        var document = Document(Paragraph(1, Words(400)));
        var shaped = InlineLayout.ParagraphsShaped;
        var pagination = Paginator.Paginated(Fresh, document).Value;

        pagination.Pages.Count.Should().BeGreaterThan(10);
        (InlineLayout.ParagraphsShaped - shaped).Should().Be(1, $"one paragraph over {pagination.Pages.Count} pages");
    }

    [Fact]
    public void A_paragraph_that_ends_lets_go_of_its_lines()
    {
        var document = Document([.. Enumerable.Range(1, 6).Select(index => (Node)Paragraph(index * 2, Words(80)))]);
        var pagination = Paginator.Paginated(Fresh, document).Value;

        pagination.Pages.Count.Should().BeGreaterThan(6, "every paragraph is cut");
        pagination.Paragraphs.Keeps.Should().BeTrue();
        pagination.Paragraphs.Peak.Should().Be(1, "one paragraph is in flight at a time");
        pagination.Paragraphs.Count.Should().Be(0, "every paragraph has ended");
    }

    [Fact]
    public void A_paragraph_with_a_page_counter_is_shaped_on_every_page()
    {
        var paragraph = new Box(new NodeId(1), SemanticRole.Paragraph, LayoutAlgorithmId.Inline, BoxStyle.Initial,
            [new CounterRun(new NodeId(2), PageCounter.PageNumber, Text(), At(0)), new TextRun(new NodeId(3), " " + Words(200), Text(), At(0))], At(0));
        var shaped = InlineLayout.ParagraphsShaped;
        var pagination = Paginator.Paginated(Fresh, Document(paragraph)).Value;

        (InlineLayout.ParagraphsShaped - shaped).Should().Be(pagination.Pages.Count, "each page shows its own number");
        pagination.Paragraphs.Peak.Should().Be(0);
    }

    [Fact]
    public void A_paragraph_with_a_page_counter_inside_a_span_is_shaped_on_every_page()
    {
        var span = new InlineGroup(new NodeId(4), SemanticRole.Span, Text(), [new CounterRun(new NodeId(5), PageCounter.PageNumber, Text(), At(0))], At(0));
        var paragraph = new Box(new NodeId(1), SemanticRole.Paragraph, LayoutAlgorithmId.Inline, BoxStyle.Initial,
            [new TextRun(new NodeId(2), Words(200) + " ", Text(), At(0)), span], At(0));
        var shaped = InlineLayout.ParagraphsShaped;
        var pagination = Paginator.Paginated(Fresh, Document(paragraph)).Value;

        pagination.Pages.Count.Should().BeGreaterThan(5);
        (InlineLayout.ParagraphsShaped - shaped).Should().BeGreaterThanOrEqualTo(pagination.Pages.Count, "each page shapes the paragraph again");
        pagination.Paragraphs.Peak.Should().Be(0, "a page counter in a span makes the paragraph depend on the page");
    }

    [Fact]
    public void A_paragraph_with_a_page_counter_inside_an_inline_block_is_shaped_on_every_page()
    {
        // The counter is in a paragraph inside an inline-block at the end: the outer paragraph's lines hold the block's
        // layout, which shows the page's number, so the outer paragraph is not kept either.
        var counter = new Box(new NodeId(4), SemanticRole.Paragraph, LayoutAlgorithmId.Inline, BoxStyle.Initial,
            [new CounterRun(new NodeId(5), PageCounter.PageNumber, Text(), At(0))], At(0));
        var paragraph = new Box(new NodeId(1), SemanticRole.Paragraph, LayoutAlgorithmId.Inline, BoxStyle.Initial,
            [new TextRun(new NodeId(2), Words(200) + " ", Text(), At(0)), Flow(3, [counter])], At(0));
        var shaped = InlineLayout.ParagraphsShaped;
        var pagination = Paginator.Paginated(Fresh, Document(paragraph)).Value;

        pagination.Pages.Count.Should().BeGreaterThan(5);
        (InlineLayout.ParagraphsShaped - shaped).Should().BeGreaterThanOrEqualTo(pagination.Pages.Count, "each page shapes the paragraph again");
        pagination.Paragraphs.Peak.Should().Be(0, "a page counter in an inline-block makes the paragraph depend on the page");
    }

    [Fact]
    public void A_paragraph_continued_under_another_font_set_is_shaped_again()
    {
        // A store goes with every environment made from its environment by "with", so a kept paragraph can be asked for
        // under another font set. No layout inside one pagination changes the fonts today; the fonts in the key keep the
        // kept runs from being used if one does. They are compared by reference: another set is shaped again, even one of
        // the same fonts.
        var box = Paragraph(1, Words(60));
        var environment = Keeping();
        var first = Placed(environment, box, new ConstraintSpace(180, 40, IsAtPageStart: true), null);
        environment.Paragraphs.Count.Should().Be(1);
        var other = environment with { Fonts = new FontSet([TestFonts.Regular, TestFonts.Bold]) };

        var next = new ConstraintSpace(180, 1000, IsAtPageStart: true);
        var shaped = InlineLayout.ParagraphsShaped;
        var continued = Placed(other, box, next, first.Continuation);

        InlineLayout.ParagraphsShaped.Should().Be(shaped + 1, "the kept runs were shaped in another font set");
        continued.Should().Be(Placed(Fresh, box, next, first.Continuation));
    }

    [Fact]
    public void Environments_are_equal_whatever_their_stores_keep()
    {
        var keeping = Keeping();
        Placed(keeping, Paragraph(1, Words(60)), new ConstraintSpace(180, 40, IsAtPageStart: true), null);

        keeping.Should().Be(Fresh);
        keeping.GetHashCode().Should().Be(Keeping().GetHashCode());
    }
}
