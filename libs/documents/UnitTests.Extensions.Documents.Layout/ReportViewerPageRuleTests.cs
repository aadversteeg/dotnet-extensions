using System.Diagnostics;
using Ave.Extensions.Documents.Core;
using Ave.Extensions.Documents.DocumentModel;
using Ave.Extensions.Documents.Layout;
using Ave.Extensions.Documents.PageModel;
using Ave.Extensions.Documents.TestSupport;

namespace UnitTests.Extensions.Documents.Layout;

/// <summary>
/// The placed algorithm over pages and the drift, against the reference's rules (tools/reference/reportviewer/README.md,
/// "How the reference breaks pages" and "Growing and pushing", the drift), one test per sentence with the numbers of its
/// case. The designs are those of the page cases: a page of 300 × 200 pt with margins of 20 pt (H = 160), the body from
/// the top left of the page area; every item has a background of its own, so its box on each page is found by its colour.
/// A box that grows holds a block as high as the case's lines, so no test depends on text, except where a test is about
/// lines.
/// </summary>
public class ReportViewerPageRuleTests
{
    private const double Place = 0.002;

    /// <summary>The height of a box of n lines of Lato 10 pt with padding 2 (README, "The cases": 4 + n × 14.184).</summary>
    private static double Grown(int lines) => 4 + (lines * 14.184);

    private sealed class Scene
    {
        private int _next = 10;
        private int _colour = 1;

        public NodeId Next() => new(_next++);

        public Color Colour() => new((byte)(_colour % 256), (byte)(_colour++ / 256), 199);

        /// <summary>A textbox: a box with a placement holding a block as high as its lines.</summary>
        public Box Text(double left, double top, double width = 100, double height = 20, int lines = 1, bool grows = true, double? content = null) =>
            new(Next(), SemanticRole.Generic, LayoutAlgorithmId.Flow, Style(left, top, width, height, grows),
                [new Box(Next(), SemanticRole.Generic, LayoutAlgorithmId.Flow, BoxStyle.Initial with { SpecifiedHeight = (content ?? Grown(lines)).Pt() }, [], Models.At(0))], Models.At(0));

        public Box Rect(double left, double top, double width, double height, PlacedGrowth growth, params Box[] children) =>
            new(Next(), SemanticRole.Generic, LayoutAlgorithmId.Placed, Style(left, top, width, height, false) with { PlacedGrowth = growth }, [.. children], Models.At(0));

        public BoxStyle Style(double left, double top, double width, double height, bool grows) =>
            BoxStyle.Initial with
            {
                Background = Colour(),
                Placement = new Placement(left.Pt(), top.Pt(), width.Pt(), height.Pt()) { Grows = grows },
            };
    }

    /// <summary>A body of placed items in a flow root, on the given page, under the given profile.</summary>
    private static StyledDocument Report(LayoutProfile profile, double pageWidth, double pageHeight, params Box[] items) =>
        new(new DocumentMetadata("Test", null), new PageStyle(pageWidth.Pt(), pageHeight.Pt(), Edges.All(20.Pt())),
            new Box(new NodeId(1), SemanticRole.Generic, LayoutAlgorithmId.Flow, BoxStyle.Initial,
                [new Box(new NodeId(2), SemanticRole.Generic, LayoutAlgorithmId.Placed, BoxStyle.Initial, [.. items], Models.At(0))], Models.At(0)))
        { Profile = profile };

    private static IReadOnlyList<Page> Painted(StyledDocument document)
    {
        var pages = Paginator.Paginate(LayoutEnvironment.Create(TestFonts.Set), document);
        pages.IsSuccess.Should().BeTrue(pages.IsFailure ? pages.Error.ToString() : string.Empty);
        return PagePainter.Paint(document.Metadata, pages.Value).Pages;
    }

    private static List<Rect> Fills(Page page, Color colour) =>
        [.. page.Items.OfType<FillRectangle>().Where(fill => fill.Color == colour).Select(fill => fill.Area)];

    // The drift.

    private static readonly LayoutProfile Drifting = new() { GrowthDrift = GrowthDrift.TenThousandthMillimetre };

    /// <summary><c>drift-10-none</c>: in a chain of boxes designed exactly one line high (18.184 pt, 2 pt apart), each box
    /// lies 0.0001 mm (0.000283 pt) lower per box above it: after 299 boxes 0.085 pt.</summary>
    [Fact]
    public void Each_box_of_a_chain_designed_one_line_high_lies_a_tenth_micrometre_lower_per_box_above_it()
    {
        var s = new Scene();
        var boxes = Enumerable.Range(0, 300).Select(index => s.Text(0, index * 20.184, height: 18.184, lines: 1)).ToArray();
        var page = Painted(Report(Drifting, 595.276, 7000, boxes)).Single();
        var drift = 0.0001 * 72 / 25.4;
        drift.Should().BeApproximately(0.000283, 0.0000005);
        for (var index = 0; index < 300; index += 37)
        {
            Fills(page, boxes[index].Style.Background!.Value).Single().Origin.Y.Should().BeApproximately(20 + (index * 20.184) + (index * drift), 1e-6);
        }

        Fills(page, boxes[299].Style.Background!.Value).Single().Origin.Y.Should().BeApproximately(20 + (299 * 20.184) + 0.0846, 0.0005);
    }

    /// <summary><c>drift-10-two</c>: a box that grows to two lines adds the drift too, on top of its growth.</summary>
    [Fact]
    public void A_box_that_grows_past_its_designed_height_adds_the_drift_to_its_growth()
    {
        var s = new Scene();
        var (a, b) = (s.Text(0, 0, height: 18.184, lines: 2), s.Text(0, 20.184, height: 18.184));
        var page = Painted(Report(Drifting, 300, 200, a, b)).Single();
        Fills(page, b.Style.Background!.Value).Single().Origin.Y.Should().BeApproximately(20 + 20.184 + 14.184 + (0.0001 * 72 / 25.4), 1e-6);
    }

    /// <summary><c>drift-tall</c>, <c>drift-fixed</c>, <c>drift-empty</c>: boxes that keep their designed height do not drift
    /// (20 high for one line of 18.184; one line without growing; an empty value, 4 pt of content).</summary>
    [Theory]
    [InlineData(20.0, true, 18.184)]
    [InlineData(18.184, false, 18.184)]
    [InlineData(18.184, true, 4.0)]
    public void A_box_that_keeps_its_designed_height_does_not_drift(double height, bool grows, double content)
    {
        var s = new Scene();
        var boxes = Enumerable.Range(0, 200).Select(index => s.Text(0, index * (height + 2), height: height, grows: grows, content: content)).ToArray();
        var page = Painted(Report(Drifting, 595.276, 5000, boxes)).Single();
        Fills(page, boxes[199].Style.Background!.Value).Single().Origin.Y.Should().BeApproximately(20 + (199 * (height + 2)), 1e-6);
    }

    /// <summary>Under the default profile a box that grows is exactly as high as its content: nothing drifts.</summary>
    [Fact]
    public void Without_the_drift_a_box_is_as_high_as_its_content()
    {
        var s = new Scene();
        var boxes = Enumerable.Range(0, 100).Select(index => s.Text(0, index * 20.184, height: 18.184)).ToArray();
        var page = Painted(Report(LayoutProfile.Default, 595.276, 2500, boxes)).Single();
        Fills(page, boxes[99].Style.Background!.Value).Single().Origin.Y.Should().BeApproximately(20 + (99 * 20.184), 1e-9);
    }

    /// <summary>The drift follows the push, not the neighbours (<c>drift-two-columns</c>): a column beside a longer column
    /// drifts by its own boxes only.</summary>
    [Fact]
    public void The_drift_of_a_column_counts_its_own_boxes_only()
    {
        var s = new Scene();
        var left = Enumerable.Range(0, 60).Select(index => s.Text(0, index * 20.184, height: 18.184)).ToArray();
        var right = Enumerable.Range(0, 200).Select(index => s.Text(150, index * 20.184, height: 18.184)).ToArray();
        var page = Painted(Report(Drifting, 595.276, 5000, [.. left, .. right])).Single();
        var drift = 0.0001 * 72 / 25.4;
        Fills(page, left[59].Style.Background!.Value).Single().Origin.Y.Should().BeApproximately(20 + (59 * 20.184) + (59 * drift), 1e-6);
        Fills(page, right[199].Style.Background!.Value).Single().Origin.Y.Should().BeApproximately(20 + (199 * 20.184) + (199 * drift), 1e-6);
    }

    // A long table.

    private static readonly LayoutProfile Sheets = new() { PlacedOverflow = PlacedOverflow.SheetCutIntoPages };

    /// <summary>A placed table of <paramref name="rows"/> rows of 18 pt, one cell each with a centred border, on pages of
    /// 300 × 200 pt.</summary>
    private static StyledDocument LongTable(int rows)
    {
        var next = 10;
        Box Cell() => new(new NodeId(next++), SemanticRole.TableCell, LayoutAlgorithmId.Flow,
            BoxStyle.Initial with { BorderPlacement = BorderPlacement.CentredCutByContainer, Border = Border.All(new BorderSide(1.Pt(), Color.Black)), TableHeight = 18.Pt() }, [], Models.At(0));
        var body = Enumerable.Range(0, rows).Select(_ => new Box(new NodeId(next++), SemanticRole.TableRow, LayoutAlgorithmId.Tracks, BoxStyle.Initial with { TableDisplay = TableDisplay.Row, TableHeight = 18.Pt() }, [Cell()], Models.At(0))).ToArray();
        var table = new Box(new NodeId(next++), SemanticRole.Table, LayoutAlgorithmId.Tracks,
            BoxStyle.Initial with { Columns = [(TrackSize)100.Pt()], Placement = new Placement(0.Pt(), 0.Pt(), 100.Pt(), 18.Pt()) { Grows = true } },
            [new Box(new NodeId(next++), SemanticRole.TableBody, LayoutAlgorithmId.Tracks, BoxStyle.Initial with { TableDisplay = TableDisplay.RowGroup }, [.. body], Models.At(0))], Models.At(0));
        return Report(Sheets, 300, 200, table);
    }

    /// <summary>A table over pages costs time linear in its rows: its layout (one grid line's group found without a walk back
    /// over the group, each row's cells and lines found once per page) and its pages (each page finds the rows and lines
    /// it shows without a walk over all of them). Four times the rows take less than eight times as long, best of three
    /// (a quadratic cost takes sixteen times as long: 8,000 rows took 6.4 s and 16,000 rows 26 s before).</summary>
    [Fact]
    public void A_table_over_pages_takes_time_linear_in_its_rows()
    {
        static double Seconds(int rows)
        {
            var document = LongTable(rows);
            var best = double.PositiveInfinity;
            for (var run = 0; run < 3; run++)
            {
                var watch = Stopwatch.StartNew();
                var pages = Paginator.Paginate(LayoutEnvironment.Create(TestFonts.Set) with { MaxPages = 10_000 }, document);
                watch.Stop();
                pages.IsSuccess.Should().BeTrue(pages.IsFailure ? pages.Error.ToString() : string.Empty);
                pages.Value.Count.Should().Be((int)Math.Ceiling(rows * 18 / 160.0 - 1e-9));
                best = Math.Min(best, watch.Elapsed.TotalSeconds);
            }

            return best;
        }

        Seconds(500);
        var (small, large) = (Seconds(3_000), Seconds(12_000));
        large.Should().BeLessThan(8 * small, "{0} rows took {1:F3} s and {2} rows {3:F3} s", 3_000, small, 12_000, large);
    }

    // The sheet and its pages (README, "The page and the body"). Page 300 × 200 pt, margins 20: H = 160.

    private static readonly LayoutProfile Paged = new() { PlacedOverflow = PlacedOverflow.SheetCutIntoPages, PageEndLines = PageEndLines.MovedPastHalfThousandthInch, BodyClip = BodyClip.BodyArea };

    private static List<Rect> Fill(IReadOnlyList<Page> pages, int page, Box item) => Fills(pages[page - 1], item.Style.Background!.Value);

    /// <summary><c>page-free-below</c>: page n shows the part of the body from (n − 1) × H to n × H at the top of the body
    /// area: B at 170 prints on page 2 at 10 below the area's top, C at 330 on page 3 at 10, D at 500 on page 4 at 20; four
    /// pages, each with the body area's clip.</summary>
    [Fact]
    public void Page_n_shows_the_part_of_the_sheet_from_n_minus_one_page_heights()
    {
        var s = new Scene();
        var (a, b, c, d) = (s.Text(0, 0), s.Text(0, 170), s.Text(0, 330), s.Text(0, 500));
        var pages = Painted(Report(Paged, 300, 200, a, b, c, d));
        pages.Should().HaveCount(4);
        Fill(pages, 2, b).Single().Origin.Y.Should().BeApproximately(30, Place);
        Fill(pages, 3, c).Single().Origin.Y.Should().BeApproximately(30, Place);
        Fill(pages, 4, d).Single().Origin.Y.Should().BeApproximately(40, Place);
        Fill(pages, 1, b).Should().BeEmpty();
        pages.Should().OnlyContain(page => page.Items.OfType<ClipStart>().First().Area == new Rect(new Point(20, 20), new Size(260, 160)));
    }

    /// <summary><c>page-body-space</c>: the body's fill fills the body area on every page and its centred border is four
    /// lines 0.5 pt wide, 0.25 pt inside the area's edges, the bottom one included, on every page; three pages for a body
    /// 400 high.</summary>
    [Fact]
    public void The_body_s_fill_and_border_are_on_every_page()
    {
        var s = new Scene();
        var fill = new Color(0xe0, 0xe0, 0xa0);
        var body = s.Rect(0, 0, 260, 400, PlacedGrowth.FillsFreeSpace, s.Text(0, 0));
        var document = new StyledDocument(new DocumentMetadata("Test", null), new PageStyle(300.Pt(), 200.Pt(), Edges.All(20.Pt())),
            new Box(new NodeId(1), SemanticRole.Generic, LayoutAlgorithmId.Flow, BoxStyle.Initial,
                [new Box(new NodeId(2), SemanticRole.Generic, LayoutAlgorithmId.Placed,
                    BoxStyle.Initial with { Background = fill, Border = Border.All(new BorderSide(1.Pt(), Color.Black)), BorderPlacement = BorderPlacement.CentredCutByContainer },
                    [body], Models.At(0))], Models.At(0)))
        { Profile = Paged };
        var pages = Painted(document);
        pages.Should().HaveCount(3);
        foreach (var page in pages)
        {
            Fills(page, fill).Should().Equal(new Rect(new Point(20, 20), new Size(260, 160)));
            var lines = Fills(page, Color.Black);
            lines.Should().HaveCount(4);
            lines.Should().Contain(line => Math.Abs(line.Origin.Y - 179.5) < Place && Math.Abs(line.Size.Height - 0.5) < Place, "the bottom line, 0.25 pt inside the area's bottom edge");
        }
    }

    /// <summary><c>page-free-cross</c>: an item that crosses a page end is not moved: X from 140 to 180 is drawn on page 1
    /// from 160 to 200 on the page and on page 2 from 0 to 40 (the clip cuts it); Y, 10 under X, prints at 30 on page 2.</summary>
    [Fact]
    public void An_item_that_crosses_a_page_end_is_drawn_on_both_pages()
    {
        var s = new Scene();
        var (x, y) = (s.Text(0, 140, height: 40, grows: false), s.Text(0, 190, grows: false));
        var pages = Painted(Report(Paged, 300, 200, x, y));
        Fill(pages, 1, x).Single().Should().Be(new Rect(new Point(20, 160), new Size(100, 40)));
        Fill(pages, 2, x).Single().Should().Be(new Rect(new Point(20, 0), new Size(100, 40)));
        Fill(pages, 2, y).Single().Origin.Y.Should().BeApproximately(50, Place);
    }

    /// <summary><c>page-free-cross-keep</c>, <c>page-keep-limit-h</c>, <c>-over</c>, <c>page-keep-limit-rect-*</c>: an item
    /// kept whole that crosses a page end and is not higher than H plus 0.01 mm (0.028 pt) starts at that page end and the
    /// items under it move with it (X, 40 high, 140 → 160; Y 190 → 210); boxes 160 and 160.028 high move, 160.029 and
    /// 160.5 do not.</summary>
    [Theory]
    [InlineData(40, true)]
    [InlineData(160, true)]
    [InlineData(160.028, true)]
    [InlineData(160.029, false)]
    [InlineData(160.5, false)]
    public void An_item_kept_whole_starts_at_the_page_end_it_crosses_when_it_fits_a_page(double height, bool moves)
    {
        var s = new Scene();
        var x = s.Text(0, 140, height: height, grows: false);
        x = new Box(x.Id, x.Role, x.Layout, x.Style with { BreakInside = BreakInside.Avoid }, x.Children, x.Source);
        var y = s.Text(0, 140 + height + 30, grows: false);
        var pages = Painted(Report(Paged, 300, 200, x, y));
        var top = pages.Select((page, index) => (index, fills: Fills(page, x.Style.Background!.Value))).First(entry => entry.fills.Count > 0);
        (top.index, top.fills[0].Origin.Y).Should().Be(moves ? (1, 20.0) : (0, 160.0));
        var under = pages.SelectMany((page, index) => Fills(page, y.Style.Background!.Value).Select(fill => index * 160 + fill.Origin.Y - 20)).Min();
        under.Should().BeApproximately(moves ? 160 + height + 30 : 140 + height + 30, Place);
    }

    /// <summary><c>page-keep-beside</c>: what moves at a page end moves the other items by the rule of one page: B beside the
    /// kept X (its top above X's designed bottom) stays at 145, C under X's designed bottom in another column moves from 190
    /// to 210.</summary>
    [Fact]
    public void A_move_at_a_page_end_pushes_by_the_rule_of_one_page()
    {
        var s = new Scene();
        var x = s.Text(0, 140, height: 40, grows: false);
        x = new Box(x.Id, x.Role, x.Layout, x.Style with { BreakInside = BreakInside.Avoid }, x.Children, x.Source);
        var (b, c) = (s.Text(120, 145, height: 10, grows: false), s.Text(120, 190, grows: false));
        var pages = Painted(Report(Paged, 300, 200, x, b, c));
        Fill(pages, 1, b).Single().Origin.Y.Should().BeApproximately(165, Place);
        Fill(pages, 2, c).Single().Origin.Y.Should().BeApproximately(20 + 50, Place);
    }

    /// <summary>Under the default profile a placed body taller than its page is refused as before.</summary>
    [Fact]
    public void Without_the_sheet_a_placed_body_taller_than_its_page_is_refused()
    {
        var s = new Scene();
        var pages = Paginator.Paginate(LayoutEnvironment.Create(TestFonts.Set), Report(LayoutProfile.Default, 300, 200, s.Text(0, 170)));
        pages.Error.Code.Should().Be(LayoutErrorCodes.DoesNotFit);
    }

    // Text lines move (README, "Text lines move").

    /// <summary>A box holding one paragraph of <paramref name="count"/> lines (14.184 pt each, Lato 10 pt, unless
    /// <paramref name="line"/> says otherwise) from 2 pt down (padding 2).</summary>
    private static BoxFragment Lines(int count, double line = 14.184)
    {
        var paragraph = new Box(new NodeId(3), SemanticRole.Paragraph, LayoutAlgorithmId.Inline, BoxStyle.Initial, [], Models.At(0));
        var box = new Box(new NodeId(4), SemanticRole.Generic, LayoutAlgorithmId.Flow, BoxStyle.Initial, [paragraph], Models.At(0));
        var lines = Enumerable.Range(0, count).Select(index => new PlacedFragment(new Point(0, index * line), new LineFragment(new Size(96, line), []))).ToArray();
        return new BoxFragment(box, new Size(100, 4 + (count * line)), [new PlacedFragment(new Point(2, 2), new BoxFragment(paragraph, new Size(96, count * line), [.. lines]))]);
    }

    private static List<double> LineTops(BoxFragment box) =>
        [.. box.Children.SelectMany(paragraph => ((BoxFragment)paragraph.Fragment).Children.Select(line => paragraph.Offset.Y + line.Offset.Y))];

    /// <summary><c>page-line-end-fine</c>: a line whose bottom passes the page end by 0.035 pt stays, by 0.036 pt it starts
    /// at the page end (the box at 160 − 2 − 14.184 + passing).</summary>
    [Theory]
    [InlineData(0.035, false)]
    [InlineData(0.036, true)]
    [InlineData(0.04, true)]
    public void A_line_moves_when_its_bottom_passes_the_page_end_by_half_a_thousandth_of_an_inch(double passing, bool moves)
    {
        var at = 160 - 2 - 14.184 + passing;
        var (box, moved) = PlacedPages.MoveLines(Lines(1), new PageEnds(160, 160), at);
        moved.Should().BeApproximately(moves ? 160 - (at + 2) : 0, 1e-9);
        LineTops(box).Single().Should().BeApproximately(moves ? 160 - at : 2, 1e-9);
        box.Size.Height.Should().BeApproximately(18.184 + moved, 1e-9);
    }

    /// <summary><c>page-tall-text</c>: 20 lines from 22 pt: the tenth moves by 10.344 to the page end and the lines after it
    /// follow it; <c>page-tall-text-low</c>: from 102 pt the moves are 1.264 at the first page end and 3.976 at the second.</summary>
    [Fact]
    public void The_lines_after_a_moved_line_follow_it_and_each_page_end_moves_its_own_line()
    {
        var ends = new PageEnds(160, 160);
        var (tall, moved) = PlacedPages.MoveLines(Lines(20), ends, 20);
        moved.Should().BeApproximately(10.344, 1e-6);
        LineTops(tall)[9].Should().BeApproximately(140, 1e-6);
        LineTops(tall)[10].Should().BeApproximately(140 + 14.184, 1e-6);

        var moves = new List<(int Page, double Distance)>();
        PlacedPages.MoveLines(Lines(20), ends, 100, moves);
        moves.Select(move => move.Page).Should().Equal(0, 1);
        moves[0].Distance.Should().BeApproximately(1.264, 1e-6);
        moves[1].Distance.Should().BeApproximately(3.976, 1e-6);
    }

    /// <summary>A line higher than a page is not moved.</summary>
    [Fact]
    public void A_line_higher_than_a_page_stays()
    {
        var (_, moved) = PlacedPages.MoveLines(Lines(1, line: 170), new PageEnds(160, 160), 10);
        moved.Should().Be(0);
    }

    // Tables over a page end (README, "Tables over a page end"): rows of fixed heights, no text.

    private static Box Row(Scene s, double height, BreakBetween after = BreakBetween.Auto, BreakInside inside = BreakInside.Auto) =>
        new(s.Next(), SemanticRole.TableRow, LayoutAlgorithmId.Tracks, BoxStyle.Initial with { TableDisplay = TableDisplay.Row, TableHeight = height.Pt(), BreakAfter = after, BreakInside = inside },
            [new Box(s.Next(), SemanticRole.TableCell, LayoutAlgorithmId.Flow, BoxStyle.Initial with { Background = s.Colour(), BorderPlacement = BorderPlacement.CentredCutByContainer, TableHeight = height.Pt() }, [], Models.At(0))], Models.At(0));

    private static Box Table(Scene s, double top, params Box[] rows) =>
        new(s.Next(), SemanticRole.Table, LayoutAlgorithmId.Tracks,
            BoxStyle.Initial with { Background = s.Colour(), Columns = [(TrackSize)180.Pt()], Placement = new Placement(0.Pt(), top.Pt(), 180.Pt(), rows.Sum(row => row.Style.TableHeight!.Value.Points).Pt()) { Grows = true } },
            [new Box(s.Next(), SemanticRole.TableBody, LayoutAlgorithmId.Tracks, BoxStyle.Initial with { TableDisplay = TableDisplay.RowGroup }, [.. rows], Models.At(0))], Models.At(0));

    /// <summary>The top on the sheet (page × 160 + place on the page − 20) of the first fill of a row's cell.</summary>
    private static double SheetTop(IReadOnlyList<Page> pages, Box row) =>
        pages.SelectMany((page, index) => Fills(page, ((Box)row.Children[0]).Style.Background!.Value).Select(fill => (index * 160) + fill.Origin.Y - 20)).Max();

    /// <summary><c>page-table-header-end-keep</c>: a header row kept with the next at 130 and a first detail row that crosses
    /// the page end: together 40 pt, so the header row starts at the page end, the detail row after it.</summary>
    [Fact]
    public void A_run_kept_with_the_next_row_starts_at_the_page_end_with_it()
    {
        var s = new Scene();
        var (header, detail) = (Row(s, 20, BreakBetween.Avoid), Row(s, 20));
        var pages = Painted(Report(Sheets, 300, 200, Table(s, 130, header, detail, Row(s, 20))));
        SheetTop(pages, header).Should().BeApproximately(160, Place);
        SheetTop(pages, detail).Should().BeApproximately(180, Place);
    }

    /// <summary><c>page-table-header-tall-keep</c>: a header row at 100 and a detail row of 145.84, together higher than a
    /// page: the header row stays, the detail row starts at the page end.</summary>
    [Fact]
    public void A_run_too_high_with_its_next_row_stays_and_the_next_row_starts_at_the_page_end()
    {
        var s = new Scene();
        var (header, detail) = (Row(s, 20, BreakBetween.Avoid), Row(s, 145.84));
        var pages = Painted(Report(Sheets, 300, 200, Table(s, 100, header, detail)));
        SheetTop(pages, header).Should().BeApproximately(100, Place);
        SheetTop(pages, detail).Should().BeApproximately(160, Place);
    }

    /// <summary><c>page-table-keep-details-cross</c>: rows of 20 from 130 kept whole: the second crosses the page end and,
    /// with the four after it (100 pt), fits a page, so it starts there; the first stays on page 1, and the table's fill on
    /// page 1 ends below it.</summary>
    [Fact]
    public void A_row_kept_whole_starts_at_the_page_end_when_it_and_the_kept_rows_after_it_fit_a_page()
    {
        var s = new Scene();
        var rows = Enumerable.Range(0, 6).Select(_ => Row(s, 20, inside: BreakInside.Avoid)).ToArray();
        var table = Table(s, 130, rows);
        var pages = Painted(Report(Sheets, 300, 200, table));
        SheetTop(pages, rows[0]).Should().BeApproximately(130, Place);
        SheetTop(pages, rows[1]).Should().BeApproximately(160, Place);
        Fills(pages[0], table.Style.Background!.Value).Single().Should().Be(new Rect(new Point(20, 150), new Size(180, 20)));
    }

    /// <summary>A table over pages without a keep: rows of 20 from 130, the second crosses the page end and is cut and drawn
    /// in the table's part on both pages; each page's part runs from its first to its last row there.</summary>
    [Fact]
    public void A_table_is_drawn_in_one_part_per_page()
    {
        var s = new Scene();
        var rows = Enumerable.Range(0, 3).Select(_ => Row(s, 20)).ToArray();
        var table = Table(s, 130, rows);
        var pages = Painted(Report(Sheets, 300, 200, table));
        Fills(pages[0], table.Style.Background!.Value).Single().Should().Be(new Rect(new Point(20, 150), new Size(180, 40)), "rows 130 to 170 show on page 1");
        Fills(pages[1], table.Style.Background!.Value).Single().Should().Be(new Rect(new Point(20, 10), new Size(180, 40)), "rows 150 to 190 show on page 2");
    }

    // Kept cells, counted work and the rules the case table showed first.

    private static Box KeptCellRow(Scene s, double height)
    {
        var row = Row(s, height);
        var cell = (Box)row.Children[0];
        return row with { Children = [cell with { Style = cell.Style with { BreakInside = BreakInside.Avoid } }] };
    }

    /// <summary>A row with a cell kept whole (a cell's textbox with <c>KeepTogether</c>, shown by <c>data-edges</c> and
    /// <c>data-table-groups-subset</c>, not measured apart) that crosses a page end starts at it when it fits a page: rows
    /// of 20 from 130, the second (150 to 170) moves to 160; one higher than a page splits as any row.</summary>
    [Theory]
    [InlineData(20, 160)]
    [InlineData(170, 150)]
    public void A_row_with_a_kept_cell_moves_whole_when_it_fits_a_page(double height, double top)
    {
        var s = new Scene();
        var (first, kept) = (Row(s, 20), KeptCellRow(s, height));
        var pages = Painted(Report(Sheets, 300, 200, Table(s, 130, first, kept, Row(s, 20))));
        SheetTop(pages, first).Should().BeApproximately(130, Place);
        pages.SelectMany((page, index) => Fills(page, ((Box)kept.Children[0]).Style.Background!.Value).Select(fill => (index * 160) + fill.Origin.Y - 20)).Min().Should().BeApproximately(top, Place);
    }

    /// <summary><c>page-table-keep-details-cross</c>, the other branch: a row kept whole that crosses a page end stays and
    /// splits when it and the kept rows after it are higher than a page (ten rows of 20 from 130: the second and the eight
    /// after it are 180 pt).</summary>
    [Fact]
    public void A_kept_row_whose_kept_rows_after_it_pass_a_page_stays()
    {
        var s = new Scene();
        var rows = Enumerable.Range(0, 10).Select(_ => Row(s, 20, inside: BreakInside.Avoid)).ToArray();
        var pages = Painted(Report(Sheets, 300, 200, Table(s, 130, rows)));
        Fills(pages[0], ((Box)rows[1].Children[0]).Style.Background!.Value).Single().Origin.Y.Should().BeApproximately(170, Place);
    }

    /// <summary>Each page of a table touches only the rows it shows and the first one past them: 3,000 rows of 18 pt over
    /// 338 pages visit fewer than two rows per row and two per page (pages × rows before).</summary>
    [Fact]
    public void Each_page_of_a_table_touches_only_the_rows_it_shows()
    {
        PlacedPages.RowsVisited = 0;
        var pages = Paginator.Paginate(LayoutEnvironment.Create(TestFonts.Set) with { MaxPages = 10_000 }, LongTable(3_000));
        pages.IsSuccess.Should().BeTrue();
        PlacedPages.RowsVisited.Should().BeLessThan((2 * 3_000) + (2 * pages.Value.Count));
    }

    /// <summary>Each page of a sheet finds the fragments it shows without a walk over all of them: a box holding 6,000
    /// blocks of 10 pt over 375 pages visits fewer than two fragments per fragment and ten per page.</summary>
    [Fact]
    public void Each_page_of_a_sheet_walks_only_the_fragments_it_shows()
    {
        var s = new Scene();
        var blocks = Enumerable.Range(0, 6_000).Select(_ => new Box(s.Next(), SemanticRole.Generic, LayoutAlgorithmId.Flow, BoxStyle.Initial with { SpecifiedHeight = 10.Pt(), Background = Color.Black }, [], Models.At(0)));
        var tall = new Box(s.Next(), SemanticRole.Generic, LayoutAlgorithmId.Flow, s.Style(0, 0, 100, 20, true), [.. blocks], Models.At(0));
        PlacedPages.ChildrenVisited = 0;
        var pages = Paginator.Paginate(LayoutEnvironment.Create(TestFonts.Set) with { MaxPages = 10_000 }, Report(Sheets, 300, 200, tall));
        pages.IsSuccess.Should().BeTrue(pages.IsFailure ? pages.Error.ToString() : string.Empty);
        pages.Value.Count.Should().Be(375);
        PlacedPages.ChildrenVisited.Should().BeLessThan((2 * 6_000) + (10 * pages.Value.Count));
    }

    /// <summary><c>page-image-cross</c>: an image is kept whole by itself: 80 × 40 from 140 starts at the page end, B from
    /// 190 to 210.</summary>
    [Fact]
    public void An_image_that_crosses_a_page_end_starts_at_it()
    {
        var s = new Scene();
        var image = new Box(s.Next(), SemanticRole.Figure("A test image"), LayoutAlgorithmId.Image, s.Style(0, 140, 80, 40, false),
            [new ImageNode(s.Next(), TestImages.Load("baseline-rgb.jpg"), 80.Pt(), 40.Pt(), Models.At(0))], Models.At(0));
        var b = s.Text(0, 190, grows: false);
        var pages = Painted(Report(Paged, 300, 200, image, b));
        Fill(pages, 1, image).Should().BeEmpty();
        Fill(pages, 2, image).Single().Origin.Y.Should().BeApproximately(20, Place);
        Fill(pages, 2, b).Single().Origin.Y.Should().BeApproximately(70, Place);
    }

    /// <summary><c>page-rect-cross-keep</c>: a box's border is drawn with the box: a kept box moved to page 2 draws no line on
    /// page 1, though its top line reaches 0.5 pt above the page end; on page 2 its four lines.</summary>
    [Fact]
    public void A_box_s_border_lines_are_drawn_on_the_pages_of_the_box()
    {
        var s = new Scene();
        var x = s.Text(0, 140, height: 40, grows: false);
        x = x with { Style = x.Style with { BreakInside = BreakInside.Avoid, Border = Border.All(new BorderSide(1.Pt(), Color.Black)), BorderPlacement = BorderPlacement.CentredCutByContainer } };
        var pages = Painted(Report(Paged, 300, 200, x));
        Fills(pages[0], Color.Black).Should().BeEmpty();
        Fills(pages[1], Color.Black).Should().HaveCount(4);
    }

    /// <summary>A textbox of real lines (Lato 10 pt by the Windows metrics, 14.184 pt a line, padding 2) in a box 20 pt wide,
    /// one word a line.</summary>
    private static Box Words(Scene s, double top, int words, bool grows, double height = 20) =>
        new(s.Next(), SemanticRole.Generic, LayoutAlgorithmId.Flow, s.Style(0, top, 40, height, grows) with { Padding = Edges.All(2.Pt()) },
            [Models.Paragraph(9000 + s.Next().Value, Models.Words(words))], Models.At(0));

    private static readonly LayoutProfile PagedText = Paged with { FontMetricRounding = FontMetricRounding.WindowsThousandthInches };

    /// <summary><c>page-tall-text</c>: T at 20, twenty lines from 22 pt: the tenth moves by 10.344 pt and T grows by it to
    /// 298.024 pt, drawn at that height on both pages; U at 50 under it moves to 328.024. <c>page-no-grow-cut</c>: the same
    /// box without growing keeps its 20 pt and U stays.</summary>
    [Theory]
    [InlineData(true, 298.024, 328.024)]
    [InlineData(false, 20, 50)]
    public void A_growing_box_grows_by_the_distance_its_lines_moved(bool grows, double height, double under)
    {
        var s = new Scene();
        var (t, u) = (Words(s, 20, 20, grows), s.Text(60, 50, grows: false));
        var pages = Painted(Report(PagedText, 300, 200, t, u));
        double SheetBottom(Box item) => pages.SelectMany((page, index) => Fills(page, item.Style.Background!.Value).Select(fill => (index * 160) + fill.Origin.Y + fill.Size.Height - 20)).Max();
        double SheetTopOf(Box item) => pages.SelectMany((page, index) => Fills(page, item.Style.Background!.Value).Select(fill => (index * 160) + fill.Origin.Y - 20)).Min();
        (SheetBottom(t) - 20).Should().BeApproximately(height, 0.002);
        Fill(pages, 1, t).Single().Size.Height.Should().BeApproximately(height, 0.002, "a box cut once is drawn at its final height on every page");
        SheetTopOf(u).Should().BeApproximately(under, 0.002);
    }

    /// <summary><c>page-tall-text-low</c>: a box at 100 cut by two page ends is drawn on page 1 at its height so far, the
    /// first move only (1.264 pt), and on the later pages at its height with both moves (3.976 more).</summary>
    [Fact]
    public void A_box_cut_twice_is_drawn_at_its_height_so_far()
    {
        var s = new Scene();
        var t = Words(s, 100, 20, true);
        var pages = Painted(Report(PagedText, 300, 200, t));
        var full = 4 + (20 * 14.184);
        Fill(pages, 1, t).Single().Size.Height.Should().BeApproximately(full + 1.264, 0.002);
        Fill(pages, 2, t).Single().Size.Height.Should().BeApproximately(full + 1.264 + 3.976, 0.002);
    }

    // Page header and footer (README, "Page header and footer"): a header of 30 and a footer of 25 on the page of the page
    // cases, so the body area is 50 to 155 and H = 105.

    private static readonly LayoutProfile Sections = PagedText with
    {
        LengthRounding = LengthRounding.ThousandthInches,
        PageAreaOverflow = PageAreaOverflow.CutAtAreaEdge,
        PageAreaPaintOrder = PageAreaPaintOrder.BodyFooterHeader,
    };

    private static readonly Border Green = Border.All(new BorderSide(1.Pt(), new Color(0, 0x80, 0)));

    /// <summary>A header or footer area of the given height: a placed box with a fill and a green border, its items.</summary>
    private static PageArea Section(Scene s, double height, params Box[] items) =>
        new(new Box(s.Next(), SemanticRole.Generic, LayoutAlgorithmId.Placed,
            BoxStyle.Initial with { Background = s.Colour(), Border = Green, BorderPlacement = BorderPlacement.CentredCutByContainer }, [.. items], Models.At(0)), height.Pt());

    private static PageArea Empty(Scene s, double height) => new(new Box(s.Next(), SemanticRole.Generic, LayoutAlgorithmId.Placed, BoxStyle.Initial, [], Models.At(0)), height.Pt());

    private static StyledDocument WithSections(StyledDocument report, PageArea header, PageArea footer, PageTemplate? first = null, PageTemplate? last = null, PageTemplate? only = null) =>
        report with { Page = report.Page with { Template = new PageTemplate(header, footer), FirstPage = first, LastPage = last, OnlyPage = only } };

    private static IReadOnlyList<Page> PaintedUnder(StyledDocument document)
    {
        var pages = Paginator.Paginate(LayoutEnvironment.Create(TestFonts.Set), document);
        pages.IsSuccess.Should().BeTrue(pages.IsFailure ? pages.Error.ToString() : string.Empty);
        return PagePainter.Paint(document.Metadata, pages.Value, document.Profile!).Pages;
    }

    private static Color FillOf(PageArea area) => area.Content.Style.Background!.Value;

    /// <summary><c>page-hf-3</c>, <c>page-hf-flow</c>: the header lies at the top margin (20 to 50), the footer ends at the
    /// bottom margin (155 to 180), the body area lies between them on every page and H = 105: an item at 133 prints on page 2
    /// at 28 below the area's top; on a last page the body does not fill, the footer still lies at the bottom
    /// (<c>page-hf-1</c>).</summary>
    [Fact]
    public void The_body_area_lies_between_header_and_footer_on_every_page()
    {
        var s = new Scene();
        var (a, b, c) = (s.Text(0, 0), s.Text(0, 133), s.Text(0, 230));
        var (header, footer) = (Section(s, 30), Section(s, 25));
        var pages = PaintedUnder(WithSections(Report(Sections, 300, 200, a, b, c), header, footer));
        pages.Should().HaveCount(3, "the sheet's lowest bottom is 250: three pages of 105");
        Fill(pages, 2, b).Single().Origin.Y.Should().BeApproximately(50 + 28, Place);
        Fill(pages, 3, c).Single().Origin.Y.Should().BeApproximately(50 + 20, Place);
        foreach (var page in pages)
        {
            Fills(page, FillOf(header)).Should().Equal(new Rect(new Point(20, 20), new Size(260, 30)));
            Fills(page, FillOf(footer)).Should().Equal(new Rect(new Point(20, 155), new Size(260, 25)));
        }
    }

    /// <summary><c>page-hf-1</c>: each page draws the body first, then the footer, then the header, each under a clip to its
    /// own area (the body area 20,50–280,155, the footer 20,155–280,180, the header 20,20–280,50); the header's and the
    /// footer's border is four lines 0.5 pt wide, 0.25 pt inside their edges, drawn after their items.</summary>
    [Fact]
    public void Each_page_draws_the_body_then_the_footer_then_the_header_each_under_its_own_clip()
    {
        var s = new Scene();
        var (header, footer) = (Section(s, 30, s.Text(10, 5, width: 150)), Section(s, 25, s.Text(10, 2, width: 150)));
        var page = PaintedUnder(WithSections(Report(Sections, 300, 200, s.Text(0, 0)), header, footer)).Single();
        var areas = new[] { new Rect(new Point(20, 50), new Size(260, 105)), new Rect(new Point(20, 155), new Size(260, 25)), new Rect(new Point(20, 20), new Size(260, 30)) };
        page.Items.OfType<ClipStart>().Select(clip => clip.Area).Where(areas.Contains).Should().Equal(areas);
        var items = page.Items.ToList();
        int IndexOf(Color colour) => items.FindIndex(item => item is FillRectangle fill && fill.Color == colour);
        IndexOf(FillOf(footer)).Should().BeGreaterThan(IndexOf(page.Items.OfType<FillRectangle>().First().Color));
        IndexOf(FillOf(header)).Should().BeGreaterThan(IndexOf(FillOf(footer)));
        var lines = Fills(page, Green.Top.Color);
        lines.Should().HaveCount(8);
        lines.Should().Contain(new Rect(new Point(20.25, 49.5), new Size(259.5, 0.5)), "the header's bottom line, 0.25 pt inside its edge (the print's stroke from 20.25 to 279.75 at 49.75)");
        lines.Should().Contain(new Rect(new Point(20.25, 155), new Size(259.5, 0.5)), "the footer's top line (the print's stroke at 155.25)");
        var headerItem = header.Content.Children.OfType<Box>().Single().Style.Background!.Value;
        items.FindLastIndex(item => item is FillRectangle fill && fill.Color == Green.Top.Color).Should().BeGreaterThan(IndexOf(headerItem), "the border after the items");
    }

    /// <summary><c>page-hf-content</c>: a box of three lines that grows in a header of 30 grows to 46.552 pt and is cut at the
    /// header's bottom (50): the header keeps its height, the body does not move, and the third line, whose top lies below
    /// the header, is not drawn.</summary>
    [Fact]
    public void Content_past_a_fixed_header_is_cut_at_its_edge_and_does_not_move_the_body()
    {
        var s = new Scene();
        var grows = Words(s, 0, 3, grows: true);
        var body = s.Text(0, 0);
        var header = Section(s, 30, grows);
        var page = PaintedUnder(WithSections(Report(Sections, 300, 200, body), header, Empty(s, 25))).Single();
        var box = Fills(page, grows.Style.Background!.Value).Single();
        box.Origin.Y.Should().BeApproximately(20, Place);
        box.Size.Height.Should().BeApproximately(Grown(3), Place, "the box grows as in a body: 46.552");
        Fills(page, body.Style.Background!.Value).Single().Origin.Y.Should().BeApproximately(50, Place, "the body stays under the header's 30");
        var items = page.Items.ToList();
        var clip = items.FindIndex(item => item is ClipStart { Area: var area } && area == new Rect(new Point(20, 20), new Size(260, 30)));
        clip.Should().BeLessThan(items.FindIndex(item => item is FillRectangle fill && fill.Color == grows.Style.Background!.Value), "the box is drawn under the header's clip");
        page.Items.OfType<GlyphRun>().Should().HaveCount(2, "two lines start inside the header; the third starts at 50.368, below it");
    }

    /// <summary>Without the policy, the same content is refused: an area never cuts its content.</summary>
    [Fact]
    public void Without_the_cut_content_past_a_fixed_header_is_refused()
    {
        var s = new Scene();
        var document = WithSections(Report(Sections with { PageAreaOverflow = PageAreaOverflow.Refuse }, 300, 200, s.Text(0, 0)), Section(s, 30, Words(s, 0, 3, grows: true)), Empty(s, 25));
        Paginator.Paginate(LayoutEnvironment.Create(TestFonts.Set), document).Error.Code.Should().Be(LayoutErrorCodes.DoesNotFit);
    }

    /// <summary>Under the cut, content whose margins leave it less than no room in its area is refused as without the cut
    /// (a header of 10 whose content has margins of 20); margins that fill the area exactly leave content of no height,
    /// and nothing of a negative size reaches the page.</summary>
    [Theory]
    [InlineData(10, true)]
    [InlineData(5, false)]
    [InlineData(4, false)]
    public void Under_the_cut_margins_larger_than_the_area_are_refused(double margin, bool refused)
    {
        var s = new Scene();
        var header = Section(s, 10, s.Text(0, 0));
        header = header with { Content = header.Content with { Style = header.Content.Style with { Margin = new Edges(margin.Pt(), 0.Pt(), margin.Pt(), 0.Pt()) } } };
        var document = WithSections(Report(Sections, 300, 200, s.Text(0, 0)), header, Empty(s, 25));
        var pages = Paginator.Paginate(LayoutEnvironment.Create(TestFonts.Set), document);
        if (refused)
        {
            pages.Error.Code.Should().Be(LayoutErrorCodes.DoesNotFit);
            return;
        }

        var page = PagePainter.Paint(document.Metadata, pages.Value, document.Profile!).Pages.Single();
        page.Items.OfType<ClipStart>().Should().OnlyContain(clip => clip.Area.Size.Width >= 0 && clip.Area.Size.Height >= 0);
        page.Items.OfType<FillRectangle>().Should().OnlyContain(fill => fill.Area.Size.Width >= 0 && fill.Area.Size.Height >= 0);
    }

    /// <summary><c>page-hf-1</c>: the mil grid of an area's text starts at its own top left corner: a box at 2 in the footer
    /// (top 155) with padding 2 has its baseline at 170.192, 15.192 below the footer's top.</summary>
    [Fact]
    public void An_area_s_text_lies_on_a_grid_from_its_own_corner()
    {
        var s = new Scene();
        var footer = Section(s, 25, Words(s, 2, 1, grows: true));
        var page = PaintedUnder(WithSections(Report(Sections, 300, 200, s.Text(0, 0)), Empty(s, 30), footer)).Single();
        page.Items.OfType<GlyphRun>().Single().Origin.Y.Should().BeApproximately(170.192, 0.0005);
    }

    /// <summary><c>page-hf-none-3</c>, <c>page-hf-split-3</c>: an area that does not print on a page keeps its height there:
    /// the body area is 50 to 155 on every page, and the header prints on the pages its templates give it (here the first
    /// and last page show none).</summary>
    [Fact]
    public void An_area_that_does_not_print_keeps_its_height()
    {
        var s = new Scene();
        var b = s.Text(0, 133);
        var (header, footer) = (Section(s, 30), Section(s, 25));
        var none = new PageTemplate(Empty(s, 30), Empty(s, 25));
        var pages = PaintedUnder(WithSections(Report(Sections, 300, 200, s.Text(0, 0), b, s.Text(0, 230)), header, footer, first: none, last: none, only: none));
        pages.Should().HaveCount(3);
        Fill(pages, 2, b).Single().Origin.Y.Should().BeApproximately(78, Place);
        pages.Select(page => Fills(page, FillOf(header)).Count).Should().Equal(0, 1, 0);
        pages.Select(page => page.Items.OfType<ClipStart>().First().Area).Should().OnlyContain(area => area == new Rect(new Point(20, 50), new Size(260, 105)));
    }

    // The table and page cases (README: "KeepTogether on the textbox of a cell", the limit H plus 0.01 mm, cells in a grown
    // row, "Between table rows", "Page header and footer").

    /// <summary><c>page-keep-limit-rect-028</c>: a kept box 160.028 high that moved to the page end passes the next page end
    /// by 0.028: it is drawn on its own page only, and Y under it moves by its full height (to 330.028 on the sheet).</summary>
    [Fact]
    public void A_kept_item_that_passes_the_next_page_end_by_the_allowance_is_drawn_on_its_page_only()
    {
        var s = new Scene();
        var x = s.Text(0, 100, height: 160.028, grows: false);
        x = x with { Style = x.Style with { BreakInside = BreakInside.Avoid } };
        var y = s.Text(0, 270.028, grows: false);
        var pages = Painted(Report(Paged, 300, 200, x, y));
        Fill(pages, 2, x).Single().Origin.Y.Should().BeApproximately(20, Place);
        Fill(pages, 3, x).Should().BeEmpty("the 0.028 past the page end is not drawn on page 3");
        Fill(pages, 3, y).Single().Origin.Y.Should().BeApproximately(20 + 10.028, Place);
    }

    private static Box KeptRow(Scene s, double height) => Row(s, height) with { Children = [((Box)Row(s, height).Children[0]) with { Style = ((Box)Row(s, height).Children[0]).Style with { BreakInside = BreakInside.Avoid, Background = s.Colour() } }] };

    /// <summary><c>page-cell-keep-limit-*</c>: a row with a kept cell at 120 moves to the page end up to 160.028 high and
    /// splits from 160.029; <c>page-cell-keep-limit-028</c>: two such rows of 160.028 lie at the tops of pages 2 and 3 (the
    /// second does not move again from a page top), and the row after them starts at the top of page 4, not 0.028 below it.</summary>
    [Theory]
    [InlineData(160.028, 160, 320, 480)]
    [InlineData(160.029, 120, 280.029, 440.058)]
    public void A_row_with_a_kept_cell_moves_up_to_a_page_plus_the_allowance_and_its_overhang_does_not_push(double height, double first, double second, double after)
    {
        var s = new Scene();
        var (one, two, three) = (KeptRow(s, height), KeptRow(s, height), Row(s, 20));
        var pages = Painted(Report(Sheets, 300, 200, Table(s, 120, one, two, three)));
        double Top(Box row) => pages.SelectMany((page, index) => Fills(page, ((Box)row.Children[0]).Style.Background!.Value).Select(fill => (index * 160) + fill.Origin.Y - 20)).Min();
        Top(one).Should().BeApproximately(first, Place);
        Top(two).Should().BeApproximately(second, Place);
        Top(three).Should().BeApproximately(after, Place);
    }

    /// <summary><c>page-cell-keep-header</c>, <c>-header-after</c>: a run kept with the next row whose next row is too high
    /// for a page with it: the next row moves only to the page end the run crosses, not to a later one it crosses after the
    /// run split (a header row of 46.552 from 120, a detail row of 158 from 166.552 crossing 320 stays).</summary>
    [Fact]
    public void The_row_after_a_run_moves_only_to_the_page_end_the_run_crosses()
    {
        var s = new Scene();
        var (header, detail) = (Row(s, 46.552, BreakBetween.Avoid), Row(s, 158));
        var pages = Painted(Report(Sheets, 300, 200, Table(s, 120, header, detail)));
        pages.SelectMany((page, index) => Fills(page, ((Box)detail.Children[0]).Style.Background!.Value).Select(fill => (index * 160) + fill.Origin.Y - 20)).Min()
            .Should().BeApproximately(166.552, Place);
    }

    private static Box TextCell(Scene s, int words, BreakInside inside = BreakInside.Auto, double padding = 2) =>
        new(s.Next(), SemanticRole.TableCell, LayoutAlgorithmId.Flow, BoxStyle.Initial with { Background = s.Colour(), BorderPlacement = BorderPlacement.CentredCutByContainer, Padding = Edges.All(padding.Pt()), BreakInside = inside },
            [Models.Paragraph(9000 + s.Next().Value, Models.Words(words))], Models.At(0));

    private static Box TextRow(Scene s, double height, params Box[] cells) =>
        new(s.Next(), SemanticRole.TableRow, LayoutAlgorithmId.Tracks, BoxStyle.Initial with { TableDisplay = TableDisplay.Row, TableHeight = height.Pt() }, [.. cells], Models.At(0));

    private static Box TextTable(Scene s, double top, double[] columns, params Box[] rows) =>
        new(s.Next(), SemanticRole.Table, LayoutAlgorithmId.Tracks,
            BoxStyle.Initial with { Columns = [.. columns.Select(width => (TrackSize)width.Pt())], Placement = new Placement(0.Pt(), top.Pt(), columns.Sum().Pt(), rows.Sum(row => row.Style.TableHeight!.Value.Points).Pt()) { Grows = true } },
            [new Box(s.Next(), SemanticRole.TableBody, LayoutAlgorithmId.Tracks, BoxStyle.Initial with { TableDisplay = TableDisplay.RowGroup }, [.. rows], Models.At(0))], Models.At(0));

    private static readonly LayoutProfile PagedCells = PagedText with { TextClip = TextClip.ContentBox };

    /// <summary><c>table-cell-grown</c>, <c>page-cell-grown</c>: a rectangle in a cell beside a cell that makes the row
    /// higher takes the row's height, on one page (20 → 46.552) and, over a page end, on the page after too (a row from 130
    /// whose rectangle, 20 high as designed, lies wholly on page 1, is drawn on page 2 down to the row's bottom).</summary>
    [Theory]
    [InlineData(20, 1)]
    [InlineData(130, 2)]
    public void A_rectangle_in_a_cell_takes_the_height_of_its_grown_row(double top, int pagesWithIt)
    {
        var s = new Scene();
        var block = s.Rect(0, 0, 40, 20, PlacedGrowth.GrowsWithChildren);
        var holder = new Box(s.Next(), SemanticRole.Generic, LayoutAlgorithmId.Placed, BoxStyle.Initial, [block], Models.At(0));
        var rectangleCell = new Box(s.Next(), SemanticRole.TableCell, LayoutAlgorithmId.Flow, BoxStyle.Initial with { BorderPlacement = BorderPlacement.CentredCutByContainer }, [holder], Models.At(0));
        var row = TextRow(s, 20, TextCell(s, 3), rectangleCell);
        var pages = Painted(Report(PagedCells, 300, 200, TextTable(s, top, [40, 40], row)));
        var fills = pages.Select(page => Fills(page, block.Style.Background!.Value)).ToList();
        fills.Count(list => list.Count > 0).Should().Be(pagesWithIt);
        fills[0].Single().Size.Height.Should().BeApproximately(Grown(3), Place, "the row's height before any split: three lines");
    }

    /// <summary><c>page-cell-keep-tall</c>: a row cut by two page ends is drawn on the middle page at its height before the
    /// move at that page's end: fifteen lines from 150 move 8 at 160 and 3.976 at 320, so page 2 draws the row 3.976 lower
    /// than page 3.</summary>
    [Fact]
    public void A_row_cut_by_two_page_ends_is_drawn_on_the_middle_page_at_its_height_so_far()
    {
        var s = new Scene();
        var cell = TextCell(s, 15);
        var pages = Painted(Report(PagedText, 300, 200, TextTable(s, 150, [40], TextRow(s, 20, cell))));
        var colour = cell.Style.Background!.Value;
        (Fills(pages[2], colour).Single().Size.Height - Fills(pages[1], colour).Single().Size.Height).Should().BeApproximately(3.976, Place);
    }

    /// <summary><c>page-cell-keep-header-after</c>: a row whose last line passes the page end by 0.024 pt (three lines from
    /// 117.472), too little to move, is drawn on the next page with all its lines (outside the body area); a row of which no line passes the page
    /// end draws no line there (<c>page-cell-keep-box-none</c>).</summary>
    [Theory]
    [InlineData(115.472, 3)]
    [InlineData(100, 0)]
    public void A_row_whose_line_passes_a_page_end_unmoved_is_drawn_with_all_its_lines_on_the_next_page(double top, int lines)
    {
        var s = new Scene();
        var pages = Painted(Report(PagedText, 300, 200, TextTable(s, top, [40], TextRow(s, 70, TextCell(s, 3)))));
        pages.Should().HaveCount(2, "the row reaches past the page end");
        pages[1].Items.OfType<GlyphRun>().Should().HaveCount(lines);
    }

    /// <summary><c>page-cell-keep-list-none</c>: in a list's block (a cell holding a placed box) a textbox grows by the
    /// moves of its lines at a page end, but its rectangle does not: a rectangle of 60 from 120 holding a textbox of three
    /// lines at 10 grows by the text's 26.552 only, while the textbox, whose second line moves by 13.816, is 60.368 high.</summary>
    [Fact]
    public void In_a_list_s_block_the_growth_by_moved_lines_stays_in_the_textbox()
    {
        var s = new Scene();
        var text = Words(s, 10, 3, grows: true);
        var rectangle = s.Rect(0, 0, 40, 60, PlacedGrowth.GrowsWithChildren, text);
        var holder = new Box(s.Next(), SemanticRole.Generic, LayoutAlgorithmId.Placed, BoxStyle.Initial, [rectangle], Models.At(0));
        var cell = new Box(s.Next(), SemanticRole.TableCell, LayoutAlgorithmId.Flow, BoxStyle.Initial with { BorderPlacement = BorderPlacement.CentredCutByContainer }, [holder], Models.At(0));
        var pages = Painted(Report(PagedText, 300, 200, TextTable(s, 120, [40], TextRow(s, 60, cell))));
        double Height(Box item) => pages.SelectMany((page, index) => Fills(page, item.Style.Background!.Value).Select(fill => (index * 160) + fill.Origin.Y + fill.Size.Height - 20)).Max()
            - pages.SelectMany((page, index) => Fills(page, item.Style.Background!.Value).Select(fill => (index * 160) + fill.Origin.Y - 20)).Min();
        Height(text).Should().BeApproximately(Grown(3) + 13.816, Place);
        Height(rectangle).Should().BeApproximately(60 + Grown(3) - 20, Place);
    }

    /// <summary><c>page-hf-push</c>, <c>-partial</c>, <c>-to-*</c>: an item pushed by a growing item in a header of 40 is
    /// drawn, cut, when its new top lies more than 0.01 mm (0.0283 pt) above the header's bottom (two lines push by 12.368:
    /// from 22 to 34.368, from 27.602 to 39.97) and left out otherwise (to 39.9725; three lines: to 48.552).</summary>
    [Theory]
    [InlineData(2, 22, 1)]
    [InlineData(2, 27.602, 1)]
    [InlineData(2, 27.6045, 0)]
    [InlineData(3, 22, 0)]
    public void An_item_pushed_to_a_header_s_bottom_or_below_is_left_out(int lines, double top, int drawn)
    {
        var s = new Scene();
        var under = s.Text(10, top, grows: false);
        var header = Section(s, 40, Words(s, 0, lines, grows: true), under);
        var page = PaintedUnder(WithSections(Report(Sections, 300, 200, s.Text(0, 0)), header, Empty(s, 25))).Single();
        Fills(page, under.Style.Background!.Value).Should().HaveCount(drawn);
    }

    /// <summary><c>drift-table-*</c>: under the drift the rows of a table are drawn at their tops as a sum in single-precision
    /// millimetres from the table's top, each row adding its height and 0.0001 mm when its text needs its designed height
    /// (one line in rows of 18.184: every row); the item under the table moves by the same sum in double precision.
    /// Without the drift the rows lie at multiples of their height.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Table_rows_are_drawn_at_a_single_precision_sum_of_millimetres(bool drifting)
    {
        var s = new Scene();
        var cells = Enumerable.Range(0, 300).Select(_ => TextCell(s, 1)).ToArray();
        var under = s.Text(0, (300 * 18.184) + 2, grows: false);
        var profile = PagedText with { GrowthDrift = drifting ? GrowthDrift.TenThousandthMillimetre : GrowthDrift.None };
        var page = Painted(Report(profile, 300, 9000, TextTable(s, 0, [40], [.. cells.Select(cell => TextRow(s, 18.184, cell))]), under)).Single();
        var millimetre = 25.4 / 72;
        var (sum, exact) = (0f, 0.0);
        for (var index = 0; index < cells.Length; index++)
        {
            Fills(page, cells[index].Style.Background!.Value).Single().Origin.Y.Should().BeApproximately(20 + (drifting ? sum / millimetre : index * 18.184), 0.0002, $"row {index}");
            sum += (float)((18.184 * millimetre) + (drifting ? 0.0001 : 0));
            exact += 18.184 + (drifting ? 0.0001 / millimetre : 0);
        }

        Fills(page, under.Style.Background!.Value).Single().Origin.Y.Should().BeApproximately(20 + exact + 2, 0.0002);
    }

    /// <summary>A table pushed by growing textboxes above it carries their drift (0.000283 pt each); its rows are drawn and
    /// their lines moved at one position, so a line moved to a page end is drawn on the page after it, inside the body
    /// area (the third job's reproduction: four textboxes of two lines at 0, 22, 44 and 66, then a table at 89 whose row
    /// holds three lines: line 1 moves to the page end and prints at the top of page 2; a chain of twelve the same).</summary>
    [Theory]
    [InlineData(4)]
    [InlineData(12)]
    public void A_drifted_table_draws_its_moved_lines_on_the_page_they_moved_to(int boxes)
    {
        var s = new Scene();
        var items = Enumerable.Range(0, boxes).Select(index => Words(s, index * 22, 2, grows: true)).ToList();
        var designedTop = (boxes * 22) + 1;
        var cell = TextCell(s, 3);
        items.Add(TextTable(s, designedTop, [40], TextRow(s, 20, cell)));
        var profile = PagedText with { GrowthDrift = GrowthDrift.TenThousandthMillimetre };
        var pages = Painted(Report(profile, 300, 200, [.. items]));
        pages.SelectMany(page => page.Items.OfType<GlyphRun>()).Should().HaveCount((boxes * 2) + 3, "every line is drawn once");
        foreach (var page in pages)
        {
            page.Items.OfType<GlyphRun>().Should().OnlyContain(run => run.Origin.Y > 20 && run.Origin.Y < 180, "a line lies inside the body area of its page");
        }
    }

    /// <summary>Pages are counted without the drift of table rows, as their page ends are found: 104 and 200 rows of
    /// 18.184 pt that need their height, on pages that hold 8 (H = 145.472), print on 13 and 25 pages, though their drift
    /// (0.0294 and 0.0566 pt) passes the last page end.</summary>
    [Theory]
    [InlineData(104, 13)]
    [InlineData(200, 25)]
    public void The_drift_of_table_rows_adds_no_page(int rows, int count)
    {
        var s = new Scene();
        var profile = PagedText with { GrowthDrift = GrowthDrift.TenThousandthMillimetre };
        var table = TextTable(s, 0, [40], [.. Enumerable.Range(0, rows).Select(_ => TextRow(s, 18.184, TextCell(s, 1)))]);
        Painted(Report(profile, 300, 185.472, table)).Should().HaveCount(count);
    }

    /// <summary>A sheet that ends 0.02 pt before the end of a tall page without the drift prints on that page alone: 200
    /// rows, and 199 rows with a box of 18.184 under the table, which the drift of the rows pushes 0.056 pt down, 0.036
    /// past the page end (no page for that sliver).</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_sheet_that_ends_before_a_page_end_without_the_drift_takes_no_page_more(bool under)
    {
        var s = new Scene();
        var profile = PagedText with { GrowthDrift = GrowthDrift.TenThousandthMillimetre };
        var rows = under ? 199 : 200;
        Box[] items = [TextTable(s, 0, [40], [.. Enumerable.Range(0, rows).Select(_ => TextRow(s, 18.184, TextCell(s, 1)))])];
        if (under)
        {
            items = [.. items, s.Text(0, 199 * 18.184, height: 18.184, grows: false)];
        }

        Painted(Report(profile, 300, (200 * 18.184) + 0.02 + 40, items)).Should().ContainSingle();
    }

    /// <summary>A kept item a little higher than a page (160.02, inside the allowance) that starts at a page top stays
    /// there: moving it to the next page end gains nothing (at the body's top it prints on page 1, at 160 on page 2). Not
    /// measured: its 0.02 past the next page end, which it did not move to, is cut there on a page of its own.</summary>
    [Theory]
    [InlineData(0, 1)]
    [InlineData(160, 2)]
    public void A_kept_item_a_little_higher_than_a_page_that_starts_at_a_page_top_stays(double top, int page)
    {
        var s = new Scene();
        var x = s.Text(0, top, height: 160.02, grows: false);
        x = x with { Style = x.Style with { BreakInside = BreakInside.Avoid } };
        var pages = Painted(Report(Paged, 300, 200, x));
        Fill(pages, page, x).Single().Origin.Y.Should().BeApproximately(20, Place);
        pages.Take(page - 1).Where(earlier => Fills(earlier, x.Style.Background!.Value).Count > 0).Should().BeEmpty();
    }

    /// <summary>A kept item that moved to a page end and passes the next one by no more than the allowance ends the sheet
    /// at that page end: a kept growing textbox of three lines (46.552 pt and its drift of 0.00028) on a page area of
    /// 46.552 moves to page 2 and the report has two pages; a kept box of H + 0.02 the same. An item under it is pushed by
    /// its full height (<c>page-keep-limit-rect-028</c>): it starts at the next page end, 0.00028 below it, on page 3.</summary>
    [Theory]
    [InlineData(false, false, 2)]
    [InlineData(false, true, 3)]
    [InlineData(true, false, 2)]
    public void A_kept_item_that_passes_the_next_page_end_by_the_allowance_adds_no_page(bool fixedBox, bool under, int count)
    {
        var s = new Scene();
        var kept = fixedBox ? s.Text(0, 30, height: 46.552 + 0.02, grows: false) : Words(s, 30, 3, grows: true);
        kept = kept with { Style = kept.Style with { BreakInside = BreakInside.Avoid } };
        Box[] items = [kept];
        Box? box = null;
        if (under)
        {
            box = s.Text(0, 50, grows: false);
            items = [kept, box];
        }

        var profile = PagedText with { GrowthDrift = GrowthDrift.TenThousandthMillimetre };
        var pages = Painted(Report(profile, 300, 86.552, items));
        pages.Should().HaveCount(count);
        Fill(pages, 2, kept).Single().Origin.Y.Should().BeApproximately(20, Place);
        if (box is not null)
        {
            Fill(pages, 3, box).Single().Origin.Y.Should().BeApproximately(20, Place);
        }
    }

    /// <summary>Not measured: rows that fill their pages exactly. Line moves follow the drawn, drifted top of a row, while
    /// row moves and the page count do not, so after about 128 grown rows the drift carries a line past the page end and
    /// the report gets a page more: rows of one line without padding (14.184 pt), eight to a page, print 128 rows on 17
    /// pages and 200 on 26 (16 and 25 without the drift). The reference case for it is not made yet.</summary>
    [Theory]
    [InlineData(64, 8)]
    [InlineData(128, 17)]
    [InlineData(200, 26)]
    public void Not_measured_rows_that_fill_their_pages_exactly_get_a_page_more_from_the_drift(int rows, int count)
    {
        var s = new Scene();
        var profile = PagedText with { GrowthDrift = GrowthDrift.TenThousandthMillimetre };
        var table = TextTable(s, 0, [40], [.. Enumerable.Range(0, rows).Select(_ => TextRow(s, 14.184, TextCell(s, 1, padding: 0)))]);
        Painted(Report(profile, 300, (8 * 14.184) + 40, table)).Should().HaveCount(count);
    }

    /// <summary><c>sub-empty-list</c>: a list block laid out lower than designed (an item of no height, a subreport without
    /// rows, moves the box under it up) is drawn at its laid height in a row that takes no designed height: a block of 90
    /// holding a box at 0, an item of no height at 30 and a box at 70 is 60 high, and so is its fill. In a row designed 90
    /// it takes the row's height, as a rectangle in a cell does.</summary>
    [Theory]
    [InlineData(null, 60)]
    [InlineData(90.0, 90)]
    public void A_list_block_laid_out_lower_than_designed_is_drawn_at_its_laid_height(double? designed, double drawn)
    {
        var s = new Scene();
        var empty = new Box(s.Next(), SemanticRole.Generic, LayoutAlgorithmId.Flow, BoxStyle.Initial with { Placement = new Placement(0.Pt(), 30.Pt(), 40.Pt(), 30.Pt()) { Hiding = PlacedHiding.NoHeight } }, [], Models.At(0));
        var under = s.Text(0, 70, width: 40);
        var block = s.Rect(0, 0, 40, 90, PlacedGrowth.FillsFreeSpace, s.Text(0, 0, width: 40), empty, under);
        var holder = new Box(s.Next(), SemanticRole.Generic, LayoutAlgorithmId.Placed, BoxStyle.Initial, [block], Models.At(0));
        var cell = new Box(s.Next(), SemanticRole.TableCell, LayoutAlgorithmId.Flow, BoxStyle.Initial with { BorderPlacement = BorderPlacement.CentredCutByContainer }, [holder], Models.At(0));
        var row = new Box(s.Next(), SemanticRole.TableRow, LayoutAlgorithmId.Tracks, BoxStyle.Initial with { TableDisplay = TableDisplay.Row, TableHeight = designed is { } height ? height.Pt() : null }, [cell], Models.At(0));
        var table = new Box(s.Next(), SemanticRole.Table, LayoutAlgorithmId.Tracks,
            BoxStyle.Initial with { Columns = [(TrackSize)40.Pt()], Placement = new Placement(0.Pt(), 0.Pt(), 40.Pt(), 90.Pt()) { Grows = true } },
            [new Box(s.Next(), SemanticRole.TableBody, LayoutAlgorithmId.Tracks, BoxStyle.Initial with { TableDisplay = TableDisplay.RowGroup }, [row], Models.At(0))], Models.At(0));

        var page = Painted(Report(PagedCells, 300, 200, table)).Single();

        Fills(page, block.Style.Background!.Value).Single().Size.Height.Should().BeApproximately(drawn, Place);
        Fills(page, under.Style.Background!.Value).Single().Origin.Y.Should().BeApproximately(20 + 40, Place, "the box under the item of no height moves up by its 30");
    }
}
