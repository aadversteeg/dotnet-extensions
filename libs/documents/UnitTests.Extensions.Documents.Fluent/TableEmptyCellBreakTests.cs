using Ave.Extensions.Documents.Core;
using Ave.Extensions.Documents.DocumentModel;
using Ave.Extensions.Documents.Fluent;
using Ave.Extensions.Functional;
using Ave.Extensions.Documents.Layout;
using Ave.Extensions.Documents.TestSupport;
using UnitTests.Extensions.Documents.Layout;
using static Ave.Extensions.Documents.Fluent.Elements;

namespace UnitTests.Extensions.Documents.Fluent;

/// <summary>
/// A table row with a cell that draws nothing at a page break (spot check of fix round 3, finding SC-1, probes K6 and
/// K7; probe run 35, SP-1). The rule: a row is cut inside itself only when, on this page and below the top of that row,
/// some cell draws something, and something of the row is left for the next page. A cell without content, or with
/// content that draws nothing (invisible characters, an empty block with padding only), never makes that cut; so a row
/// that does not fit moves to the next page whole, and no page shows a strip of a row without text.
/// </summary>
public class TableEmptyCellBreakTests
{
    private const double Epsilon = 1e-6;

    /// <summary>The ways a cell can draw nothing: without content, or with content that draws nothing and makes no line (a
    /// character without width makes a line, THE RULE FOR A CHARACTER WITHOUT WIDTH, so it is not among them).</summary>
    public static TheoryData<string> EmptyCells => new()
    {
        "no children", "empty string", "only spaces", "empty block", "empty paragraph", "padded empty block",
    };

    private static CellElement Empty(string kind) => kind switch
    {
        "no children" => Cell([]),
        "empty string" => Cell(""),
        "only spaces" => Cell("   "),
        "empty block" => Cell([Block([])]),
        "empty paragraph" => Cell([Paragraph("")]),
        "padded empty block" => Cell([Block([]).Padding(3.Pt())]),
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "not a kind of cell that draws nothing"),
    };

    private static ValueList<PageFragment> Paginate(TableElement table, double offset)
    {
        var document = Document([Paragraph("intro").MarginBottom(offset.Pt()), table], Page(300.Pt(), 200.Pt()).Margin(10.Pt()), title: "Title", language: "en").FontFamily("Lato");
        var result = DocumentTranslator.ToModel(document).OnSuccessBind(model => Paginator.Paginate(LayoutEnvironment.Create(TestFonts.SetWithItalic), model));
        result.IsSuccess.Should().BeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        return result.Value;
    }

    private static IEnumerable<(BoxFragment Box, Point At)> Boxes(Fragment fragment, Point at, SemanticRole role) =>
        fragment is BoxFragment box
            ? (box.Box.Role == role ? [(box, at)] : Enumerable.Empty<(BoxFragment, Point)>())
                .Concat(box.Children.SelectMany(child => Boxes(child.Fragment, at + child.Offset, role)))
            : [];

    private static IEnumerable<string> Words(Fragment fragment) => fragment switch
    {
        BoxFragment box => box.Children.SelectMany(child => Words(child.Fragment)),
        LineFragment line => line.Children.SelectMany(child => Words(child.Fragment)),
        TextFragment text => string.Concat(text.Glyphs.Select(glyph => glyph.Text)).Split(' ', StringSplitOptions.RemoveEmptyEntries),
        _ => [],
    };

    private static string Text(int words, string tag) => string.Join(" ", Enumerable.Range(0, words).Select(index => $"{tag}{index:000}"));

    /// <summary>Checks every page of the table: no part of a row without text, and every word of the table once (a cut row shows its short cells before the rest of its long cell).</summary>
    private static void EveryRowPartHoldsText(ValueList<PageFragment> pages, IEnumerable<string> expected, string because)
    {
        var words = new List<string>();
        foreach (var (page, number) in pages.Select((page, index) => (page, index + 1)))
        {
            foreach (var (table, _) in Boxes(page.Root.Fragment, new Point(0, 0), SemanticRole.Table))
            {
                foreach (var (row, rowAt) in Boxes(table, new Point(0, 0), SemanticRole.TableRow).Where(row => row.Box.Size.Height > Epsilon))
                {
                    Words(row).Should().NotBeEmpty(because + $": page {number}, the row part at {rowAt.Y:0.##} ({row.Size.Height:0.##} high) shows text");
                }

                words.AddRange(Words(table));
            }
        }

        words.Should().BeEquivalentTo(expected, because + ": every word once");
        RowParts.EmptyStrips(pages).Should().BeEmpty(because);
    }

    [Theory]
    [MemberData(nameof(EmptyCells))]
    public void K6_a_long_cell_beside_an_empty_one_is_cut_only_where_the_long_cell_goes_on(string empty)
    {
        foreach (var clone in new[] { true, false })
        {
            for (var offset = 100.0; offset < 180; offset += 0.5)
            {
                var table = Table(Columns(Fill(1), Fill(1)), [TableRow([Cell("a"), Cell("b")]), TableRow([Cell(Text(40, "w")), Empty(empty)]), TableRow([Cell("c"), Cell("d")])])
                    .GridLines(2.Pt(), Color.Black);
                var pages = Paginate(clone ? table : table.SplitLinesAtBreaks(), offset);
                EveryRowPartHoldsText(pages, ["a", "b", .. Text(40, "w").Split(' '), "c", "d"], $"{empty}, {(clone ? "clone" : "slice")}, offset {offset}");
            }
        }
    }

    /// <summary>A cell of only a character without width has a line (THE RULE FOR A CHARACTER WITHOUT WIDTH): beside a long
    /// cell it is laid out, cut over a page and painted as a cell of one line of text, "x". Every page holds the same rows
    /// and cells at the same places and of the same sizes as with "x", in both modes and at every offset of the sweep.</summary>
    [Theory]
    [InlineData("\u200B")]
    [InlineData("\u00AD")]
    [InlineData("\u2060")]
    public void A_cell_of_only_a_character_without_width_beside_a_long_cell_breaks_as_a_cell_of_one_line(string character)
    {
        foreach (var clone in new[] { true, false })
        {
            for (var offset = 100.0; offset < 180; offset += 0.5)
            {
                TableElement Table(string text)
                {
                    var table = Elements.Table(Columns(Fill(1), Fill(1)), [TableRow([Cell("a"), Cell("b")]), TableRow([Cell(Text(40, "w")), Cell(text)]), TableRow([Cell("c"), Cell("d")])])
                        .GridLines(2.Pt(), Color.Black);
                    return clone ? table : table.SplitLinesAtBreaks();
                }

                var because = $"{(clone ? "clone" : "slice")}, offset {offset}";
                Geometry(Paginate(Table(character), offset)).Should().Equal(Geometry(Paginate(Table("x"), offset)), because);
                Painted(Table(character), offset).Should().Equal(Painted(Table("x"), offset), because + ": the same lines and fills on every page");
            }
        }
    }

    /// <summary>The same where the cell of only such a character is the only cell with content in its row: 30 rows of it beside
    /// a cell without children, so that cell's one line alone sets the row's height. Every page holds the same rows and cells
    /// at the same places and of the same sizes as with "x", and the same lines and fills, in both modes and at every offset.</summary>
    [Theory]
    [InlineData("\u200B")]
    [InlineData("\u00AD")]
    [InlineData("\u2060")]
    public void A_row_whose_only_content_is_a_character_without_width_breaks_as_a_row_of_one_line(string character)
    {
        foreach (var clone in new[] { true, false })
        {
            for (var offset = 0.0; offset < 30; offset += 0.5)
            {
                TableElement Table(string text)
                {
                    var table = Elements.Table(Columns(Fill(1), Fill(1)), [.. Enumerable.Range(0, 30).Select(_ => TableRow([Cell(text), Empty("no children")]))])
                        .GridLines(1.Pt(), Color.Black);
                    return clone ? table : table.SplitLinesAtBreaks();
                }

                var because = $"{(clone ? "clone" : "slice")}, offset {offset}";
                Geometry(Paginate(Table(character), offset)).Should().Equal(Geometry(Paginate(Table("x"), offset)), because);
                Painted(Table(character), offset).Should().Equal(Painted(Table("x"), offset), because + ": the same lines and fills on every page");
            }
        }
    }

    /// <summary>Per page, every fill and path the painter draws (the grid lines and borders; the glyphs of "x" left out).</summary>
    private static IEnumerable<string> Painted(TableElement table, double offset)
    {
        var document = Document([Paragraph("intro").MarginBottom(offset.Pt()), table], Page(300.Pt(), 200.Pt()).Margin(10.Pt()), title: "Title", language: "en").FontFamily("Lato");
        var result = DocumentTranslator.ToModel(document).OnSuccessBind(model => DocumentLayout.Run(model, TestFonts.SetWithItalic));
        result.IsSuccess.Should().BeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        return result.Value.Pages.SelectMany((page, number) => page.Items.Where(item => item is Ave.Extensions.Documents.PageModel.FillRectangle or Ave.Extensions.Documents.PageModel.FillPath).Select(item => $"{number} {item}"));
    }

    /// <summary>Per page, each row and cell of the table: its role, its place and its size.</summary>
    private static IEnumerable<string> Geometry(ValueList<PageFragment> pages) =>
        pages.SelectMany((page, number) => Boxes(page.Root.Fragment, new Point(0, 0), SemanticRole.TableRow)
            .Concat(Boxes(page.Root.Fragment, new Point(0, 0), SemanticRole.TableCell))
            .Select(box => $"{number} {box.Box.Box.Role} {box.At.X:0.###} {box.At.Y:0.###} {box.Box.Size.Width:0.###} {box.Box.Size.Height:0.###}"));

    /// <summary>The row shapes of probe K7: one-line rows, two-line rows, and three-line text beside an empty and a
    /// short cell; each with the empty cell of the given kind.</summary>
    private static (string Name, ValueList<TrackSize> Columns, Func<int, TableRowElement> Row, Func<int, IEnumerable<string>> Words)[] Shapes(string empty) =>
    [
        ("one-line rows", Columns(Fill(1), Fill(1)), i => TableRow([Cell($"r{i:00}"), Empty(empty)]), i => [$"r{i:00}"]),
        ("two-line rows", Columns(Fill(1), Fill(1)), i => TableRow([Cell([Paragraph($"r{i:00}"), Paragraph($"q{i:00}")]), Empty(empty)]), i => [$"r{i:00}", $"q{i:00}"]),
        ("three-line text beside an empty and a short cell", Columns(100.Pt(), Fill(1), 40.Pt()),
            i => TableRow([Cell($"r{i:00} word word word word word word word word word word word word"), Empty(empty), Cell("x")]),
            i => [$"r{i:00}", .. Enumerable.Repeat("word", 12), "x"]),
    ];

    [Theory]
    [MemberData(nameof(EmptyCells))]
    public void K7_ordinary_rows_with_an_empty_cell_never_leave_an_empty_strip_at_the_page_end(string empty)
    {
        foreach (var (name, columns, row, words) in Shapes(empty))
        {
            foreach (var clone in new[] { true, false })
            {
                foreach (var line in new[] { 0.0, 1.0 })
                {
                    // Half-point steps: nine kinds of cell, three shapes, both modes, with and without lines.
                    for (var offset = 0.0; offset < 30; offset += 0.5)
                    {
                        var table = Table(columns, [.. Enumerable.Range(0, 30).Select(row)]);
                        table = line > 0 ? table.GridLines(line.Pt(), Color.Black) : table;
                        var pages = Paginate(clone ? table : table.SplitLinesAtBreaks(), offset);
                        EveryRowPartHoldsText(pages, [.. Enumerable.Range(0, 30).SelectMany(words)], $"{name}, {empty}, {(clone ? "clone" : "slice")}, line {line}, offset {offset}");
                    }
                }
            }
        }
    }

    [Fact]
    public void Rows_with_text_in_every_cell_still_break_as_before()
    {
        // The control of probe K7: one-line rows with text in both cells never showed a strip; they still do not.
        for (var offset = 0.0; offset < 30; offset += 0.25)
        {
            var table = Table(Columns(Fill(1), Fill(1)), [.. Enumerable.Range(0, 30).Select(i => TableRow([Cell($"r{i:00}"), Cell("v")]))]).GridLines(1.Pt(), Color.Black);
            EveryRowPartHoldsText(Paginate(table, offset), [.. Enumerable.Range(0, 30).SelectMany(i => new[] { $"r{i:00}", "v" })], $"offset {offset}");
        }
    }
}
