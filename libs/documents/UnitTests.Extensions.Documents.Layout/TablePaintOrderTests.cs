using Ave.Extensions.Documents.Core;
using Ave.Extensions.Documents.DocumentModel;
using Ave.Extensions.Documents.Layout;
using Ave.Extensions.Documents.PageModel;
using Ave.Extensions.Documents.TestSupport;

namespace UnitTests.Extensions.Documents.Layout;

/// <summary>
/// The order in which a table is painted (<see cref="PagePainter"/>, THE RULE FOR PAINTING A TABLE): the backgrounds and
/// borders of its boxes in tree order, then its grid lines, then its content, as Chromium 159 prints it (cases
/// <c>a4-header-image-228</c>, <c>tp-order-*</c> in <c>tools/reference/chromium/cases</c>). The rule is the model's, so a
/// table built in code is painted in the same order as one from HTML; what is not painted, the structure markers, keeps
/// the order of the walk in document order.
/// </summary>
public class TablePaintOrderTests
{
    private static readonly Color Grey = new(0xc0, 0xc0, 0xc0);
    private static readonly Color Pink = new(0xe0, 0xb0, 0xb0);
    private static readonly Color Blue = new(0x30, 0x50, 0xc0);

    /// <summary>A collapsed table of a header row and two body rows: the header cell and a body cell with a background, a
    /// body cell holding a box with a background and a blue border around a paragraph.</summary>
    private static (StyledDocument Document, Box Table) Document()
    {
        var t = new TableModels();
        var boxed = t.Cell("inside");
        var box = new Box(t.Next(), SemanticRole.Generic, LayoutAlgorithmId.Flow,
            BoxStyle.Initial with { Background = Pink, Border = Border.All(new BorderSide(3.Pt(), Blue)) }, boxed.Children, Models.At(0));
        var table = t.Table([TrackSize.Auto.Instance, TrackSize.Auto.Instance],
            t.Head(t.Row(t.Cell("head", TableModels.ReferenceCell with { Background = Grey }), t.Cell("side"))),
            t.Body(
                t.Row(t.Cell("one"), boxed with { Children = [box] }),
                t.Row(t.Cell("two", TableModels.ReferenceCell with { Background = Grey }), t.Cell("three"))));
        return (TableModels.Page(276, 216, table), table);
    }

    private static Page Painted(StyledDocument document)
    {
        var pages = Paginator.Paginate(LayoutEnvironment.Create(TestFonts.Set), document);
        pages.IsSuccess.Should().BeTrue(pages.IsFailure ? pages.Error.ToString() : string.Empty);
        return PagePainter.Paint(document.Metadata, pages.Value).Pages.Single();
    }

    [Fact]
    public void A_table_paints_the_backgrounds_and_borders_of_its_boxes_then_its_grid_lines_then_its_content()
    {
        var items = Painted(Document().Document).Items;
        var indexed = items.Select((item, index) => (Item: item, Index: index)).ToList();
        var backgrounds = indexed.Where(entry => entry.Item is FillRectangle fill && fill.Color != Color.Black).Select(entry => entry.Index).ToList();
        var lines = indexed.Where(entry => entry.Item is FillRectangle { Color: var color } && color == Color.Black).Select(entry => entry.Index).ToList();
        var text = indexed.Where(entry => entry.Item is GlyphRun).Select(entry => entry.Index).ToList();

        backgrounds.Should().HaveCount(2 + 1 + 4, "two cell backgrounds, the box's background and its four border sides");
        lines.Should().NotBeEmpty();
        text.Should().HaveCount(6);
        backgrounds.Max().Should().BeLessThan(lines.Min(), "every background and border of a box inside the table before the grid lines");
        lines.Max().Should().BeLessThan(text.Min(), "every grid line before the content");
        indexed.Where(entry => entry.Item is FillRectangle fill && fill.Color != Color.Black).Select(entry => ((FillRectangle)entry.Item).Color)
            .Should().Equal([Grey, Pink, Blue, Blue, Blue, Blue, Grey], "in tree order: the header cell, the box (background, then border), the second row's cell");
    }

    [Fact]
    public void The_structure_markers_keep_the_order_of_the_document_and_hold_each_cell_s_text()
    {
        var (document, _) = Document();
        var items = Painted(document).Items;

        var expected = new List<NodeId>();
        var pending = new Stack<Node>([document.Root]);
        while (pending.Count > 0)
        {
            if (pending.Pop() is Box box)
            {
                expected.Add(box.Id);
                foreach (var child in box.Children.Reverse())
                {
                    pending.Push(child);
                }
            }
        }

        items.OfType<StructureStart>().Select(start => start.Node).Should().Equal(expected, "every box opens once, in document order");
        var open = new Stack<NodeId>();
        foreach (var item in items)
        {
            switch (item)
            {
                case StructureStart start:
                    open.Push(start.Node);
                    break;
                case StructureEnd:
                    open.Pop();
                    break;
                case GlyphRun:
                    open.Should().NotBeEmpty("text is content of the paragraph around it");
                    break;
            }
        }
    }
}
