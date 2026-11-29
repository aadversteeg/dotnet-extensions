using Ave.Extensions.Documents.Core;
using Ave.Extensions.Documents.DocumentModel;
using Ave.Extensions.Documents.Layout;
using Ave.Extensions.Documents.TestSupport;
using Ave.Extensions.ErrorPaths;
using Ave.Extensions.Functional;

namespace UnitTests.Extensions.Documents.Layout;

/// <summary>The tracks algorithm on its own: collapsed borders, spans, alignment, keep rules, errors and termination.</summary>
public class TracksLayoutTests
{
    private static readonly Color Grey = new(0xD3, 0xD3, 0xD3);
    private static readonly Color Red = new(0xFF, 0, 0);

    private static Result<ValueList<PageFragment>, Error> Paginate(StyledDocument document) =>
        Paginator.Paginate(LayoutEnvironment.Create(TestFonts.Set), document);

    private static BoxFragment TableOn(PageFragment page) => (BoxFragment)((BoxFragment)page.Root.Fragment).Children[0].Fragment;

    private static IEnumerable<(Rect Area, Color Color)> Rules(BoxFragment table) =>
        table.Children.Where(child => child.Fragment is RuleFragment).Select(child => (new Rect(child.Offset, child.Fragment.Size), ((RuleFragment)child.Fragment).Color));

    private static IEnumerable<BoxFragment> Cells(BoxFragment table) =>
        table.Children.Select(child => child.Fragment).OfType<BoxFragment>()
            .SelectMany(group => group.Children.Select(row => (BoxFragment)row.Fragment))
            .SelectMany(row => row.Children.Select(cell => (BoxFragment)cell.Fragment));

    private static BoxStyle Lines(double width, Color color) =>
        BoxStyle.Initial with { Border = Border.All(new BorderSide(width.Pt(), color)), Padding = new Edges(2.Pt(), 4.Pt(), 2.Pt(), 4.Pt()) };

    [Fact]
    public void Two_adjacent_cells_share_one_grid_line_centred_between_them()
    {
        var t = new TableModels();
        var grid = Lines(1, Grey);
        var table = t.Table([new TrackSize.Fixed(50.Pt()), new TrackSize.Fixed(50.Pt())], t.Body(t.Row(t.Cell("a", grid), t.Cell("b", grid))));

        var fragment = TableOn(Paginate(TableModels.Page(300, 300, table)).Value.Single());

        fragment.Size.Width.Should().Be(100 + 1, "two 50 pt columns plus half of each outer line (CSS 2.1 §17.6.2)");
        var vertical = Rules(fragment).Where(rule => rule.Area.Size.Width == 1).Select(rule => rule.Area.Origin.X);
        vertical.Should().Equal([0, 50, 100], "one line per column boundary, centred on it (x = 0.5, 50.5, 100.5 minus half the width)");
        Cells(fragment).Select(cell => cell.Border).Should().AllBeEquivalentTo(Border.None, "in the collapsing model the table paints the lines, not the cells");
    }

    [Fact]
    public void Border_conflicts_resolve_by_width_then_origin_then_position()
    {
        // §17.6.2.1: wider wins; equal width: cell over row; two cells: the upper (or left) one wins.
        var t = new TableModels();
        var thin = Lines(1, Grey);
        var red = Lines(1, Red);
        var wide = Lines(2, Color.Black);
        var table = t.Table(
            [new TrackSize.Fixed(50.Pt()), new TrackSize.Fixed(50.Pt())],
            t.Body(t.Row(t.Cell("a", thin), t.Cell("b", thin)), t.Row(t.Cell("c", red), t.Cell("d", wide))));

        var rules = Rules(TableOn(Paginate(TableModels.Page(300, 300, table)).Value.Single())).ToArray();

        // The line between the rows: over column 1 grey (upper cell wins over the equally wide red one), over column 2
        // black (2 pt beats 1 pt).
        rules.Where(rule => rule.Area.Size.Height == 1 && rule.Area.Origin.Y > 1 && rule.Area.Origin.Y < 20).Select(rule => rule.Color).Should().Equal(Grey);
        rules.Should().Contain(rule => rule.Color == Color.Black && rule.Area.Size.Height == 2);
    }

    /// <summary>THE RULE FOR A SPANNING CELL TALLER THAN ITS ROWS, on a cell of five lines (60 pt) over two rows of 12 pt
    /// lines: the rows with content and no height of their own share what it asks in proportion (rows of one and three
    /// lines: 12 + 3 and 36 + 9); a row with a height of its own keeps it; where every row has one, they share it in
    /// proportion.</summary>
    [Theory]
    [InlineData(1, null, null, 30, 30)]
    [InlineData(3, null, null, 15, 45)]
    [InlineData(1, null, 20.0, 40, 20)]
    [InlineData(1, 20.0, 30.0, 24, 36)]
    public void A_cell_spanning_two_rows_shares_what_it_asks_beyond_them_over_its_rows(int secondLines, double? firstHeight, double? secondHeight, double first, double second)
    {
        var t = new TableModels();
        var plain = BoxStyle.Initial;
        var tall = t.Lines(["1", "2", "3", "4", "5"]) with { Style = plain with { Span = new CellSpan(1, 2) } };
        BoxStyle? Height(double? points) => points is { } value ? plain with { TableHeight = value.Pt() } : null;
        var table = t.Table(
            [new TrackSize.Fixed(50.Pt()), new TrackSize.Fixed(50.Pt())],
            t.Body(t.Row(Height(firstHeight), tall, t.Cell("a", plain)), t.Row(Height(secondHeight), t.Lines([.. Enumerable.Range(1, secondLines).Select(line => $"b{line}")]) with { Style = plain })));

        var fragment = TableOn(Paginate(TableModels.Page(300, 300, table)).Value.Single());

        var rows = ((BoxFragment)fragment.Children[0].Fragment).Children.Select(row => row.Fragment.Size.Height);
        rows.Should().Equal([first, second]);
        Cells(fragment).First().Size.Height.Should().Be(60);
    }

    /// <summary>THE RULE under rounding to 1/64 px (the HTML profile), on a cell with a height of its own over three rows of
    /// one 12 pt line: each part is floored to 1/64 px and the last receiving row takes what is left; the parts are in
    /// proportion to the receiving rows alone. A cell of 37.5 pt: 0.5 pt each, floored to 0.492 pt, the last row 0.516 pt.
    /// A cell of 72 pt beside a middle row of 19.5 pt of its own and a last row of two lines: rows 1 and 3 share the 16.5 pt
    /// by their 12 and 24 pt, not by all 55.5 pt (5.496 pt and 11.004 pt).</summary>
    [Theory]
    [InlineData(37.5, null, 1, 12.4921875, 12.4921875, 12.515625)]
    [InlineData(72.0, 19.5, 2, 17.49609375, 19.5, 35.00390625)]
    public void A_cell_spanning_rows_floors_each_part_to_the_layout_s_step_and_gives_the_rest_to_the_last_receiving_row(double height, double? middle, int lastLines, double first, double second, double third)
    {
        var t = new TableModels();
        var plain = BoxStyle.Initial;
        var tall = t.Cell("s", plain with { Span = new CellSpan(1, 3), TableHeight = height.Pt() });
        var table = t.Table(
            [new TrackSize.Fixed(50.Pt()), new TrackSize.Fixed(50.Pt())],
            t.Body(
                t.Row(tall, t.Cell("a", plain)),
                t.Row(middle is { } points ? plain with { TableHeight = points.Pt() } : null, t.Cell("b", plain)),
                t.Row(t.Lines([.. Enumerable.Range(1, lastLines).Select(line => $"c{line}")]) with { Style = plain })));
        var document = TableModels.Page(300, 300, table) with { Profile = LayoutProfile.Default with { LengthRounding = LengthRounding.SixtyFourthPixels } };

        var fragment = TableOn(Paginator.Paginate(LayoutEnvironment.Create(TestFonts.Set), document).Value.Single());

        var rows = ((BoxFragment)fragment.Children[0].Fragment).Children.Select(row => row.Fragment.Size.Height);
        rows.Should().Equal([first, second, third]);
        Cells(fragment).First().Size.Height.Should().Be(height);
    }

    /// <summary>THE RULE FOR A ROW OF CELLS ALIGNED ON THE BASELINE, on cells of 10 pt Lato lines (ascent 9.87 pt, line 12 pt)
    /// without border: a cell with a top padding of 10 pt (first baseline 19.87 pt below its top) beside a cell of two lines
    /// (14.13 pt below its first baseline) makes a row of 34 pt, where the taller cell is 24 pt; the content of both stays at
    /// their top. An empty cell takes no part, nor does a cell aligned at the top; a cell over two rows gives the first row
    /// only the part above its first baseline.</summary>
    [Theory]
    [InlineData("padded", 34.0, 12.0)]
    [InlineData("empty", 24.0, 12.0)]
    [InlineData("top", 24.0, 12.0)]
    [InlineData("spanning", 34.0, 12.0)]
    public void A_row_of_cells_aligned_on_the_baseline_is_as_tall_as_the_cells_with_their_first_baselines_on_one_line(string kind, double first, double second)
    {
        var t = new TableModels();
        var baseline = BoxStyle.Initial with { VerticalAlign = VerticalAlign.Baseline };
        var padded = baseline with { Padding = new Edges(10.Pt(), 0.Pt(), 0.Pt(), 0.Pt()) };
        var a = kind switch
        {
            "empty" => t.Empty("no children", padded),
            "top" => t.Cell("a", padded with { VerticalAlign = VerticalAlign.Top }),
            "spanning" => t.Cell("a", padded with { Span = new CellSpan(1, 2) }),
            _ => t.Cell("a", padded),
        };
        var lines = t.Lines(["b1", "b2"]) with { Style = baseline };
        var table = t.Table(
            [new TrackSize.Fixed(50.Pt()), new TrackSize.Fixed(50.Pt())],
            t.Body(t.Row(a, lines), kind == "spanning" ? t.Row(t.Cell("c", BoxStyle.Initial)) : t.Row(t.Cell("c", BoxStyle.Initial), t.Cell("d", BoxStyle.Initial))));

        var fragment = TableOn(Paginate(TableModels.Page(300, 300, table)).Value.Single());

        var rows = ((BoxFragment)fragment.Children[0].Fragment).Children.Select(row => row.Fragment.Size.Height).ToList();
        rows.Should().HaveCount(2);
        rows[0].Should().BeApproximately(first, 1e-6);
        rows[1].Should().BeApproximately(second, 1e-6);
        var cells = Cells(fragment).ToList();
        static double FirstLine(BoxFragment cell) => cell.Children.Count == 0 ? 0 : cell.Children[0].Offset.Y;
        FirstLine(cells[1]).Should().Be(0, "the content of a cell aligned on the baseline stays at its top");
        if (kind != "empty")
        {
            FirstLine(cells[0]).Should().Be(10);
        }
    }

    /// <summary>Two spanning cells that start in the same row and end in different rows are not cells over the same rows:
    /// each shares what it asks. The cell of 60 pt over rows 1–2 gives 18 pt to each (rows of 30 pt); then the cell of 100 pt
    /// over rows 1–3 shares its 28 pt by 30, 30 and 12 pt (41.667, 41.667, 16.667 pt). Shared once by the taller alone,
    /// the rows would be 33.333 pt each.</summary>
    [Fact]
    public void Two_cells_spanning_rows_from_the_same_row_to_different_rows_each_share_what_they_ask()
    {
        var t = new TableModels();
        var plain = BoxStyle.Initial;
        var table = t.Table(
            [new TrackSize.Fixed(50.Pt()), new TrackSize.Fixed(50.Pt()), new TrackSize.Fixed(50.Pt())],
            t.Body(
                t.Row(t.Cell("s", plain with { Span = new CellSpan(1, 2), TableHeight = 60.Pt() }), t.Cell("u", plain with { Span = new CellSpan(1, 3), TableHeight = 100.Pt() }), t.Cell("a", plain)),
                t.Row(t.Cell("b", plain)),
                t.Row(t.Cell("d", plain), t.Cell("c", plain))));

        var fragment = TableOn(Paginate(TableModels.Page(300, 300, table)).Value.Single());

        var rows = ((BoxFragment)fragment.Children[0].Fragment).Children.Select(row => row.Fragment.Size.Height).ToList();
        rows.Should().HaveCount(3);
        rows[0].Should().BeApproximately(41.666667, 1e-5);
        rows[1].Should().BeApproximately(41.666667, 1e-5);
        rows[2].Should().BeApproximately(16.666667, 1e-5);
    }

    [Fact]
    public void A_cell_spanning_two_rows_gives_what_it_asks_beyond_them_to_a_row_in_which_another_spanning_cell_starts()
    {
        var t = new TableModels();
        var plain = BoxStyle.Initial;
        var span = plain with { Span = new CellSpan(1, 2) };
        var table = t.Table(
            [new TrackSize.Fixed(50.Pt()), new TrackSize.Fixed(50.Pt()), new TrackSize.Fixed(50.Pt())],
            t.Body(
                t.Row(t.Lines(["1", "2", "3", "4", "5"]) with { Style = span }, t.Cell("a", plain), t.Cell("x", plain)),
                t.Row(t.Lines(["6", "7", "8", "9", "10"]) with { Style = span }, t.Cell("y", plain)),
                t.Row(t.Cell("c", plain), t.Cell("z", plain))));

        var fragment = TableOn(Paginate(TableModels.Page(300, 300, table)).Value.Single());

        var rows = ((BoxFragment)fragment.Children[0].Fragment).Children.Select(row => row.Fragment.Size.Height);
        rows.Should().Equal([12, 48, 12], "the first spanning cell's 36 pt go to row 2, where the second starts; that one then fits");
    }

    [Theory]
    [InlineData(VerticalAlign.Top, 0)]
    [InlineData(VerticalAlign.Middle, 18)]
    [InlineData(VerticalAlign.Bottom, 36)]
    public void A_short_cell_places_its_content_by_vertical_align(VerticalAlign align, double shift)
    {
        var t = new TableModels();
        var plain = BoxStyle.Initial;
        var table = t.Table(
            [new TrackSize.Fixed(50.Pt()), new TrackSize.Fixed(50.Pt())],
            t.Body(t.Row(t.Lines(["1", "2", "3", "4"]) with { Style = plain }, t.Cell("short", plain with { VerticalAlign = align }))));

        var cell = Cells(TableOn(Paginate(TableModels.Page(300, 300, table)).Value.Single())).Last();

        cell.Size.Height.Should().Be(48, "a cell is as tall as its row");
        cell.Children[0].Offset.Y.Should().Be(shift, "CSS 2.1 §17.5.3");
    }

    [Fact]
    public void Columns_that_cannot_fit_are_an_error_at_the_table_s_source_line()
    {
        var t = new TableModels();
        var table = t.Table([new TrackSize.Fixed(200.Pt()), TrackSize.Auto.Instance], t.Body(t.Row(t.Cell("a"), t.Cell("Supercalifragilistic"))));

        var error = Paginate(TableModels.Page(250, 300, table)).Error;

        error.Code.Should().Be(LayoutErrorCodes.ColumnsDoNotFit);
        error.Metadata![ErrorMetadataKeys.Node].Should().Be(table.Id.ToString());
        error.Metadata!.Should().ContainKey(ErrorMetadataKeys.SourceLine);
    }

    [Fact]
    public void A_row_group_kept_together_but_taller_than_a_page_breaks_anyway_and_ends()
    {
        // Ten 16.75 pt rows in one kept group on a page area 100 pt high: it moves off page 1 (after the first row)
        // and then breaks by the appeal rule — never an endless loop.
        var t = new TableModels();
        var kept = BoxStyle.Initial with { BreakInside = BreakInside.Avoid };
        var table = t.Table(
            [new TrackSize.Fixed(80.Pt())],
            t.Body(t.Row(t.Cell("first"))),
            t.Body(kept, [.. Enumerable.Range(1, 10).Select(i => t.Row(t.Cell($"k{i}")))]));

        var pages = Paginate(TableModels.Page(200, 100, table)).Value;

        pages.Select(page => Cells(TableOn(page)).Count()).Should().Equal(1, 5, 5);
    }

    [Fact]
    public void A_header_too_tall_to_repeat_is_left_out_on_later_pages_so_the_table_ends()
    {
        // The header is 76.75 pt (six lines): under it a later page (80 pt high) has no room for even one body line, so
        // page 1 holds the header alone (the start of an empty page) and later pages go on without it.
        var t = new TableModels();
        var table = t.Table(
            [new TrackSize.Fixed(80.Pt())],
            t.Head(t.Row(t.Lines(["h1", "h2", "h3", "h4", "h5", "h6"]))),
            t.Body([.. Enumerable.Range(1, 4).Select(i => t.Row(t.Lines(["a", "b", "c", "d", "e"])))]));

        var pages = Paginate(TableModels.Page(200, 80, table));

        pages.IsSuccess.Should().BeTrue(pages.IsFailure ? pages.Error.ToString() : string.Empty);
        pages.Value.Should().HaveCount(5, "the header page, then the four body rows one per page");
        pages.Value.Skip(1).SelectMany(page => TableOn(page).Children.Select(child => child.Fragment).OfType<BoxFragment>())
            .Should().NotContain(group => group.IsRepeated);
    }

    [Fact]
    public void A_spanning_cell_cut_by_the_page_end_continues_on_the_next_page()
    {
        // The date-and-hours shape of the timesheet, taller than a page: rows 1 and 2 are joined by a cell spanning
        // both; at the start of a page the unit must break inside, and the spanning cell continues.
        var t = new TableModels();
        var span = TableModels.ReferenceCell with { Span = new CellSpan(1, 2) };
        var table = t.Table(
            [new TrackSize.Fixed(40.Pt()), new TrackSize.Fixed(80.Pt())],
            t.Body(t.Row(t.Cell("date", span), t.Lines([.. Enumerable.Range(1, 8).Select(i => $"x{i}")])), t.Row(t.Lines([.. Enumerable.Range(1, 8).Select(i => $"y{i}")]))));

        var pages = Paginate(TableModels.Page(200, 100, table)).Value;

        pages.Count.Should().BeGreaterThan(1);
        pages.All(page => Cells(TableOn(page)).Any()).Should().BeTrue("every page shows a part of the unit");
    }

    [Fact]
    public void A_forced_page_break_inside_a_cell_is_invalid_content()
    {
        var t = new TableModels();
        var inner = Models.Paragraph(900, "after", BoxStyle.Initial with { BreakBefore = BreakBetween.Page });
        var cell = t.Cell("before") with { Children = [Models.Paragraph(901, "before"), inner] };
        var table = t.Table([new TrackSize.Fixed(80.Pt())], t.Body(t.Row(cell)));

        Paginate(TableModels.Page(200, 100, table)).Error.Code.Should().Be(LayoutErrorCodes.InvalidContent);
    }

    [Theory]
    [InlineData(3, 1, "does not fit in the table's 2 columns")]
    [InlineData(1, 2, "runs past the end of its row group")]
    public void A_cell_that_does_not_fit_the_grid_is_invalid_content(int columnSpan, int rowSpan, string message)
    {
        var t = new TableModels();
        var cell = t.Cell("x", TableModels.ReferenceCell with { Span = new CellSpan(columnSpan, rowSpan) });
        var table = t.Table([new TrackSize.Fixed(40.Pt()), new TrackSize.Fixed(40.Pt())], t.Body(t.Row(cell)));

        var error = Paginate(TableModels.Page(200, 100, table)).Error;

        error.Code.Should().Be(LayoutErrorCodes.InvalidContent);
        error.Message.Should().Contain(message);
    }

    [Fact]
    public void A_table_in_an_auto_column_is_measured_by_its_columns()
    {
        // Nested tables fall out of the design: a tracks box is measured like any box (min = sum of column minimums).
        var t = new TableModels();
        var plain = BoxStyle.Initial;
        var inner = t.Table([new TrackSize.Fixed(30.Pt()), new TrackSize.Fixed(20.Pt())], t.Body(t.Row(t.Cell("a", plain), t.Cell("b", plain))));
        var holder = t.Cell("unused", plain) with { Children = [inner] };
        var outer = t.Table([TrackSize.Auto.Instance, new TrackSize.Fill(1)], t.Body(t.Row(holder, t.Cell("rest", plain))));

        var cells = Cells(TableOn(Paginate(TableModels.Page(300, 300, outer)).Value.Single())).ToArray();

        cells[0].Size.Width.Should().Be(50);
        cells[^1].Size.Width.Should().Be(250);
    }
}
