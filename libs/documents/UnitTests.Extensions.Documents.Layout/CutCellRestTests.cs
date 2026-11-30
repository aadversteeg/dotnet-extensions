using Ave.Extensions.Documents.Core;
using Ave.Extensions.Documents.DocumentModel;
using Ave.Extensions.Documents.Layout;
using Ave.Extensions.Documents.TestSupport;

namespace UnitTests.Extensions.Documents.Layout;

/// <summary>
/// A cut inside a row asks whether the rest of a cut cell draws anything on the next page (<c>TableBreaks</c>, CutShows;
/// <see cref="TableSegments.RestDraws"/>). The rest is laid out one page area at a time and the answer is taken at the
/// first piece that draws, so a cell cut over many pages lays out about one page of its rest per cut, not all of it. The
/// answer is the one the rest laid out at unlimited height gives: where the rest draws only after more than a page of
/// content that draws nothing, the cut is a breakpoint; where it draws nothing at all, the row moves whole. Page area
/// 260 × 100 pt, 10 pt text.
/// </summary>
public class CutCellRestTests
{
    private static List<PageFragment> Paginate(StyledDocument document)
    {
        var pages = Paginator.Paginate(LayoutEnvironment.Create(TestFonts.Set), document);
        pages.IsSuccess.Should().BeTrue(pages.IsFailure ? pages.Error.ToString() : string.Empty);
        return [.. pages.Value];
    }

    private static IEnumerable<string> Words(Fragment fragment) => fragment switch
    {
        BoxFragment box => box.Children.SelectMany(child => Words(child.Fragment)),
        LineFragment line => line.Children.SelectMany(child => Words(child.Fragment)),
        TextFragment text => [string.Concat(text.Glyphs.Select(glyph => glyph.Text)).Trim()],
        _ => [],
    };

    private static string PageText(PageFragment page) => string.Join(" ", Words(page.Root.Fragment).Where(word => word.Length > 0));

    private static Box Paragraph(TableModels t, string text) =>
        new(t.Next(), SemanticRole.Paragraph, LayoutAlgorithmId.Inline, BoxStyle.Initial, [new TextRun(t.Next(), text, Models.Text(), Models.At(0))], Models.At(0));

    /// <summary>Empty blocks with 3 pt padding: 6 pt each that draw nothing.</summary>
    private static IEnumerable<Node> Blank(TableModels t, int count) =>
        Enumerable.Range(0, count).Select(_ => (Node)new Box(t.Next(), SemanticRole.Generic, LayoutAlgorithmId.Flow, BoxStyle.Initial with { Padding = Edges.All(3.Pt()) }, [], Models.At(0)));

    /// <summary>"before", a row of "x" beside a cell of <paramref name="content"/>, "after".</summary>
    private static StyledDocument Between(TableModels t, params Node[] content) =>
        TableModels.Page(260, 100, t.Table([new TrackSize.Fill(1), new TrackSize.Fill(1)], t.Body(
            t.Row(t.Cell("before"), t.Cell("b")),
            t.Row(t.Cell("x"), new Box(t.Next(), SemanticRole.TableCell, LayoutAlgorithmId.Flow, TableModels.ReferenceCell, [.. content], Models.At(0))),
            t.Row(t.Cell("after"), t.Cell("a")))));

    [Fact]
    public void A_cut_whose_rest_draws_only_after_more_than_a_page_of_blank_content_is_a_breakpoint()
    {
        // "top", 40 blank blocks (240 pt, more than two page areas) and "end": the rest after "top" draws only in its third
        // piece, so the cut below "top" shows something on both sides and page 1 is cut there.
        var t = new TableModels();
        var pages = Paginate(Between(t, [Paragraph(t, "top"), .. Blank(t, 40), Paragraph(t, "end")]));

        PageText(pages[0]).Should().Be("before b x top");
        PageText(pages[2]).Should().Be("end");
    }

    [Fact]
    public void A_row_whose_rest_draws_nothing_over_more_than_a_page_moves_whole()
    {
        // "top" and 40 blank blocks: the rest after "top" draws nothing in any piece, so the cut below "top" is a last
        // resort and the row moves to page 2 whole.
        var t = new TableModels();
        var pages = Paginate(Between(t, [Paragraph(t, "top"), .. Blank(t, 40)]));

        PageText(pages[0]).Should().Be("before b");
        PageText(pages[1]).Should().Be("x top");
    }

    [Fact]
    public void A_cut_whose_first_rest_draws_nothing_and_whose_second_does_is_a_breakpoint()
    {
        // The row's first cell holds "top" and 40 blank blocks, its second 20 lines: the first rest draws nothing, the
        // second does, so the cut below "top" shows something on both sides and page 1 is cut there.
        var t = new TableModels();
        var lines = t.Lines([.. Enumerable.Range(0, 20).Select(index => $"q{index}")]);
        var first = new Box(t.Next(), SemanticRole.TableCell, LayoutAlgorithmId.Flow, TableModels.ReferenceCell, [Paragraph(t, "top"), .. Blank(t, 40)], Models.At(0));
        var pages = Paginate(TableModels.Page(260, 100, t.Table([new TrackSize.Fill(1), new TrackSize.Fill(1)], t.Body(
            t.Row(t.Cell("before"), t.Cell("b")), t.Row(first, lines), t.Row(t.Cell("after"), t.Cell("a"))))));

        PageText(pages[0]).Should().StartWith("before b top q0");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void A_cell_cut_over_many_pages_lays_out_one_piece_of_its_rest_per_cut(int depth)
    {
        // One cell (inside depth - 1 more one-cell tables) of 300 paragraphs: every page cuts it, and the rest after each
        // cut draws in its first piece. Laying out the whole rest at every cut would cost pages × content. A cell that holds
        // a table lays its rest out whole: a table in a piece would measure its own cut cell to its end.
        var t = new TableModels();
        Box content = t.Lines([.. Enumerable.Range(0, 300).Select(index => $"p{index}")]);
        for (var level = 1; level < depth; level++)
        {
            content = new Box(t.Next(), SemanticRole.TableCell, LayoutAlgorithmId.Flow, TableModels.ReferenceCell,
                [t.Table([new TrackSize.Fill(1)], t.Body(t.Row(content)))], Models.At(0));
        }

        var (pieces, whole) = (TableSegments.RestPieces, TableSegments.WholeRests);
        var pages = Paginate(TableModels.Page(260, 100, t.Table([new TrackSize.Fill(1)], t.Body(t.Row(content)))));

        pages.Count.Should().BeGreaterThan(30);
        string.Join(" ", pages.Select(PageText)).Should().Be(string.Join(" ", Enumerable.Range(0, 300).Select(index => $"p{index}")));
        // A cell that holds a table lays its rest out whole; the innermost cell holds none.
        (TableSegments.WholeRests - whole).Should().BeLessThanOrEqualTo((depth - 1) * pages.Count, "only the cells that hold a table lay their rest out whole");
        (TableSegments.RestPieces - pieces).Should().BeGreaterThan(0).And.BeLessThanOrEqualTo(2 * pages.Count, "one piece per cut, not the whole rest");
    }
}
