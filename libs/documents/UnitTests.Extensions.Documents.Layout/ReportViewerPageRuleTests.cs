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
}
