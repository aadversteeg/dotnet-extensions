using System.Globalization;
using System.IO;
using Ave.Extensions.Documents.Core;
using Ave.Extensions.Documents.DocumentModel;
using Ave.Extensions.Documents.Layout;
using Ave.Extensions.Documents.PageModel;
using Ave.Extensions.Documents.TestSupport;

namespace UnitTests.Extensions.Documents.Layout;

/// <summary>
/// The placed algorithm (<see cref="PlacedLayout"/>) and the centred border (<see cref="CentredBorders"/>) against the
/// reference's rules (tools/reference/reportviewer/README.md, "How the reference places things"), one test per sentence,
/// each with the numbers of its case. The designs are those of the cases' definitions: an A4 page with margins of 20 pt,
/// a body 480 pt wide from the top left of the page area, every item with a background of its own, so its box is found by
/// its colour in the page model, as the reference's own check finds it. A box that grows holds a block as high as the
/// case's grown box (three lines: 46.552 pt, five: 74.92), so no test depends on text. Places are compared to the
/// reference's three decimals (0.002 pt, as its check compares).
/// </summary>
public class PlacedLayoutTests
{
    private const double Place = 0.002;

    private static readonly Color LightGrey = new(0xd3, 0xd3, 0xd3);
    private static readonly Color Green = new(0, 0x80, 0);
    private static readonly BorderSide SolidBlack = new(1.Pt(), Color.Black);

    /// <summary>The height of a box of n lines of Lato 10 pt with padding 2 (README, "The cases": 4 + n × 14.184).</summary>
    private static double Grown(int lines) => lines == 0 ? 0 : 4 + (lines * 14.184);

    /// <summary>Builds the items of one design, each with a background colour of its own.</summary>
    private sealed class Scene
    {
        private int _next = 10;
        private int _colour = 1;

        public NodeId Next() => new(_next++);

        public Color Colour() => new((byte)_colour++, 99, 199);

        /// <summary>A textbox: a box with a placement holding a block as high as its lines; it grows unless told not to.</summary>
        public Box Text(double left, double top, double width = 100, double height = 20, int lines = 1, bool grows = true,
            PlacedHiding hiding = PlacedHiding.Shown, int order = 0, bool filled = true, Border border = default, double? content = null)
        {
            var block = new Box(Next(), SemanticRole.Generic, LayoutAlgorithmId.Flow, BoxStyle.Initial with { SpecifiedHeight = (content ?? Grown(lines)).Pt() }, [], Models.At(0));
            return new Box(Next(), SemanticRole.Generic, LayoutAlgorithmId.Flow, Style(left, top, width, height, grows, hiding, order, filled, border), [block], Models.At(0));
        }

        /// <summary>A rectangle: a placed box with a placement.</summary>
        public Box Rect(double left, double top, double width, double height, PlacedGrowth growth, Box[] children,
            PlacedHiding hiding = PlacedHiding.Shown, int order = 0, bool filled = true, Border border = default) =>
            new(Next(), SemanticRole.Generic, LayoutAlgorithmId.Placed, Style(left, top, width, height, false, hiding, order, filled, border) with { PlacedGrowth = growth }, [.. children], Models.At(0));

        /// <summary>A table at a place: fixed columns, one row group of rows each with a least height; its designed height
        /// is the sum of its designed rows (README, "Tables": its <c>Height</c> plays no part), given for a table whose
        /// detail row repeats.</summary>
        public Box Table(double left, double top, double[] columns, Box[] rows, int order = 0, Border border = default, double? designed = null) =>
            new(Next(), SemanticRole.Table, LayoutAlgorithmId.Tracks,
                Style(left, top, columns.Sum(), designed ?? rows.Sum(row => row.Style.TableHeight!.Value.Points), true, PlacedHiding.Shown, order, false, border) with { Columns = [.. columns.Select(width => (TrackSize)width.Pt())] },
                [new Box(Next(), SemanticRole.TableBody, LayoutAlgorithmId.Tracks, BoxStyle.Initial with { TableDisplay = TableDisplay.RowGroup }, [.. rows], Models.At(0))], Models.At(0));

        public Box Row(double height, params Box[] cells) =>
            new(Next(), SemanticRole.TableRow, LayoutAlgorithmId.Tracks, BoxStyle.Initial with { TableDisplay = TableDisplay.Row, TableHeight = height.Pt() }, [.. cells], Models.At(0));

        /// <summary>A table cell as high as n lines (its least height), or holding the given content, with a centred border.</summary>
        public Box Cell(int lines = 1, bool filled = true, Border border = default, int span = 1, Box? content = null) =>
            new(Next(), SemanticRole.TableCell, LayoutAlgorithmId.Flow,
                BoxStyle.Initial with
                {
                    Background = filled ? Colour() : null, Border = border, BorderPlacement = BorderPlacement.CentredCutByContainer, Span = new CellSpan(span, 1),
                    TableHeight = content is null ? Grown(lines).Pt() : null,
                },
                content is null ? [] : [content], Models.At(0));

        /// <summary>A placed box without a placement: the content of a cell (a list's block).</summary>
        public Box Block(params Box[] children) =>
            new(Next(), SemanticRole.Generic, LayoutAlgorithmId.Placed, BoxStyle.Initial, [.. children], Models.At(0));

        private BoxStyle Style(double left, double top, double width, double height, bool grows, PlacedHiding hiding, int order, bool filled, Border border) =>
            BoxStyle.Initial with
            {
                Background = filled ? Colour() : null,
                Border = border,
                BorderPlacement = BorderPlacement.CentredCutByContainer,
                Placement = new Placement(left.Pt(), top.Pt(), width.Pt(), height.Pt()) { Grows = grows, Hiding = hiding, Order = order },
            };
    }

    /// <summary>An A4 page with margins of 20 pt whose body is a placed box <paramref name="width"/> wide holding the items.</summary>
    private static StyledDocument Report(double width, params Box[] items) =>
        new(new DocumentMetadata("Test", null), new PageStyle(595.276.Pt(), 841.89.Pt(), Edges.All(20.Pt())),
            new Box(new NodeId(1), SemanticRole.Generic, LayoutAlgorithmId.Flow, BoxStyle.Initial with { Padding = new Edges(0.Pt(), (555.276 - width).Pt(), 0.Pt(), 0.Pt()) },
                [new Box(new NodeId(2), SemanticRole.Generic, LayoutAlgorithmId.Placed, BoxStyle.Initial, [.. items], Models.At(0))], Models.At(0)));

    private static Page Painted(params Box[] items) => Painted(Report(480, items));

    private static Page Painted(StyledDocument document)
    {
        var pages = Paginator.Paginate(LayoutEnvironment.Create(TestFonts.Set), document);
        pages.IsSuccess.Should().BeTrue(pages.IsFailure ? pages.Error.ToString() : string.Empty);
        return PagePainter.Paint(document.Metadata, pages.Value).Pages.Single();
    }

    /// <summary>The box an item draws on the page: the one fill of its background colour, as left, top, right, bottom.</summary>
    private static (double Left, double Top, double Right, double Bottom) BoxOf(Page page, Box item)
    {
        var fills = Fills(page, item.Style.Background!.Value);
        fills.Should().ContainSingle("item {0} draws its background once", item.Id);
        var area = fills[0];
        return (area.Origin.X, area.Origin.Y, area.Origin.X + area.Size.Width, area.Origin.Y + area.Size.Height);
    }

    private static List<Rect> Fills(Page page, Color colour) =>
        [.. page.Items.OfType<FillRectangle>().Where(fill => fill.Color == colour).Select(fill => fill.Area)];

    private static void ShouldBeAt(Page page, Box item, double top, double? bottom = null)
    {
        var box = BoxOf(page, item);
        box.Top.Should().BeApproximately(top, Place, "the top of item {0}", item.Id);
        if (bottom is { } end)
        {
            box.Bottom.Should().BeApproximately(end, Place, "the bottom of item {0}", item.Id);
        }
    }

    // Growing and pushing.

    /// <summary><c>layout-push-gap-*</c>: B keeps its gap to a growing A, whatever the gap: 0, 3 and 37 pt all move B by
    /// 26.552.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    [InlineData(37)]
    public void An_item_under_a_growing_item_keeps_its_gap(double gap)
    {
        var s = new Scene();
        var (a, b) = (s.Text(0, 0, lines: 3), s.Text(0, 20 + gap));
        var page = Painted(a, b);
        ShouldBeAt(page, a, 20, 66.552);
        ShouldBeAt(page, b, 20 + 20 + gap + 26.552);
    }

    /// <summary><c>layout-push-other-column</c>, <c>layout-push-partial</c>: horizontal place plays no part, B under A's
    /// bottom in another column, or overlapping it across by 40 pt, moves by 26.552.</summary>
    [Theory]
    [InlineData(130)]
    [InlineData(60)]
    public void An_item_under_a_growing_item_in_another_column_moves_too(double left)
    {
        var s = new Scene();
        var (a, b) = (s.Text(0, 0, lines: 3), s.Text(left, 30));
        ShouldBeAt(Painted(a, b), b, 76.552);
    }

    /// <summary><c>layout-push-beside</c>, <c>layout-push-overlap</c>: B whose top lies above A's designed bottom, beside A or
    /// overlapping it, does not move.</summary>
    [Theory]
    [InlineData(130)]
    [InlineData(60)]
    public void An_item_whose_top_lies_above_the_designed_bottom_does_not_move(double left)
    {
        var s = new Scene();
        var (a, b) = (s.Text(0, 0, lines: 3), s.Text(left, 10));
        ShouldBeAt(Painted(a, b), b, 30);
    }

    /// <summary><c>layout-push-two-above</c>: under two growing items B moves with the lower new bottom, 54.92, not 26.552.</summary>
    [Fact]
    public void Under_two_growing_items_an_item_moves_with_the_lower_new_bottom()
    {
        var s = new Scene();
        var b = s.Text(0, 40, 180);
        ShouldBeAt(Painted(s.Text(0, 0, 80, lines: 3), s.Text(100, 10, 80, lines: 5), b), b, 20 + 40 + 54.92);
    }

    /// <summary><c>layout-push-above-fixed</c>, <c>-passed</c>: under a growing A (bottom 40 → 66.552 on the page) and a D
    /// that does not grow and ends at 80, B does not move; when A grows to 94.92, B moves by 14.92 to 104.92: it keeps its
    /// gap to the lowest bottom.</summary>
    [Theory]
    [InlineData(3, 90)]
    [InlineData(5, 104.92)]
    public void An_item_keeps_its_gap_to_the_lowest_bottom_above_it(int lines, double top)
    {
        var s = new Scene();
        var b = s.Text(0, 70, 180);
        ShouldBeAt(Painted(s.Text(0, 0, 80, lines: lines), s.Text(100, 0, 80, 60, grows: false), b), b, top);
    }

    /// <summary><c>overlap-push</c>: A grows by 26.552, B overlaps A's designed box; C under both moves by 16.552.</summary>
    [Fact]
    public void An_overlapping_item_above_counts_with_its_own_bottom()
    {
        var s = new Scene();
        var c = s.Text(0, 50, 200);
        ShouldBeAt(Painted(s.Text(0, 0, lines: 3), s.Text(60, 10), c), c, 20 + 50 + 16.552);
    }

    /// <summary><c>layout-push-chain-pure</c>: moves add up along a chain: A moves B by 26.552 and B grows by 26.552 too,
    /// so C under B moves by 53.105 (the print's three decimals; 2 × 26.552 here), and E far below C by the same.</summary>
    [Fact]
    public void Moves_add_up_along_a_chain()
    {
        var s = new Scene();
        var (a, b, c, e) = (s.Text(0, 0, lines: 3), s.Text(0, 30, lines: 3), s.Text(0, 80, 230), s.Text(0, 300, 230));
        var page = Painted(a, b, c, e);
        ShouldBeAt(page, b, 20 + 30 + 26.552, 20 + 30 + 26.552 + 46.552);
        ShouldBeAt(page, c, 20 + 80 + 53.105);
        ShouldBeAt(page, e, 20 + 300 + 53.105);
    }

    /// <summary><c>layout-push-chain</c>: with a box D that does not grow beside B and ends below B's designed bottom, D takes
    /// up part of it: C moves by 33.105, B's new bottom 123.105 less D's bottom 90, and E by the same.</summary>
    [Fact]
    public void An_item_that_does_not_grow_and_ends_lower_takes_the_growth_up()
    {
        var s = new Scene();
        var (c, e) = (s.Text(0, 80, 230), s.Text(0, 300, 230));
        var page = Painted(s.Text(0, 0, lines: 3), s.Text(0, 30, lines: 3), s.Text(130, 0, 100, 70, grows: false), c, e);
        ShouldBeAt(page, c, 20 + 80 + 33.105);
        ShouldBeAt(page, e, 20 + 300 + 33.105);
    }

    /// <summary><c>layout-push-no-grow</c>: a box without <c>CanGrow</c> keeps its height and moves nothing; its content
    /// is drawn below it as it comes.</summary>
    [Fact]
    public void An_item_that_does_not_grow_keeps_its_height_and_moves_nothing()
    {
        var s = new Scene();
        var (a, b) = (s.Text(0, 0, lines: 3, grows: false), s.Text(0, 30));
        var page = Painted(a, b);
        ShouldBeAt(page, a, 20, 40);
        ShouldBeAt(page, b, 50);
    }

    /// <summary><c>layout-empty-values</c>: a box whose content is less than its designed height, also less than one line
    /// (8 pt), keeps its designed height and moves nothing.</summary>
    [Theory]
    [InlineData(8)]
    [InlineData(20)]
    public void An_item_with_less_content_than_its_height_keeps_its_height(double height)
    {
        var s = new Scene();
        var (empty, under) = (s.Text(0, 0, 100, height, lines: 0), s.Text(0, height + 5));
        var page = Painted(empty, under);
        ShouldBeAt(page, empty, 20, 20 + height);
        ShouldBeAt(page, under, 20 + height + 5);
    }

    /// <summary><c>layout-hidden-textbox</c>, <c>-rectangle</c>, <c>-tablix</c> (hidden by the constant): the item draws
    /// nothing and keeps its designed box, so the items under it stay.</summary>
    [Fact]
    public void An_item_that_keeps_its_box_draws_nothing_and_holds_the_items_under_it()
    {
        var s = new Scene();
        var hidden = s.Text(0, 30, 100, 40, hiding: PlacedHiding.KeepsBox);
        var (b, side) = (s.Text(0, 80), s.Text(130, 80));
        var page = Painted(s.Text(0, 0), hidden, b, side);
        Fills(page, hidden.Style.Background!.Value).Should().BeEmpty();
        ShouldBeAt(page, b, 100);
        ShouldBeAt(page, side, 100);
    }

    /// <summary><c>layout-hidden-fixed-constant</c>: a hidden box beside a growing A that ends lower than A holds B as a box
    /// that does not grow would: B stays at 90 while A ends at 66.552. <c>layout-hidden-grow-constant</c>: a hidden box of
    /// five lines stays 20 high and B under it stays.</summary>
    [Fact]
    public void An_item_that_keeps_its_box_does_not_grow()
    {
        var s = new Scene();
        var b = s.Text(0, 70, 180);
        ShouldBeAt(Painted(s.Text(0, 0, 80, lines: 3), s.Text(100, 0, 80, 60, hiding: PlacedHiding.KeepsBox), b), b, 90);
        var under = s.Text(0, 30);
        ShouldBeAt(Painted(s.Text(0, 0, lines: 5, hiding: PlacedHiding.KeepsBox), under), under, 50);
    }

    /// <summary><c>layout-hidden-*-expression</c>, <c>layout-hidden-textbox-true</c>: an item of no height draws nothing and
    /// the items under it move up by its height (40 pt for a textbox and a rectangle); <c>layout-hidden-grow-expression</c>:
    /// a box of five lines grows nothing and B moves up by its 20.</summary>
    [Fact]
    public void The_items_under_an_item_of_no_height_move_up_by_its_height()
    {
        var s = new Scene();
        var hidden = s.Text(0, 30, 100, 40, hiding: PlacedHiding.NoHeight);
        var (b, side) = (s.Text(0, 80), s.Text(130, 80));
        var page = Painted(s.Text(0, 0), hidden, b, side);
        Fills(page, hidden.Style.Background!.Value).Should().BeEmpty();
        ShouldBeAt(page, b, 60);
        ShouldBeAt(page, side, 60);

        var rectangle = s.Rect(0, 30, 120, 40, PlacedGrowth.FillsFreeSpace, [s.Text(10, 10)], hiding: PlacedHiding.NoHeight);
        var underRectangle = s.Text(0, 80);
        ShouldBeAt(Painted(s.Text(0, 0), rectangle, underRectangle), underRectangle, 60);

        var underGrown = s.Text(0, 30);
        ShouldBeAt(Painted(s.Text(0, 0, lines: 5, hiding: PlacedHiding.NoHeight), underGrown), underGrown, 30);
    }

    /// <summary><c>layout-hidden-fixed-expression</c>: beside a growing A, the item of no height counts with its top (20 on
    /// the page): B moves by 66.552 − 80 = −13.448 to 76.552.</summary>
    [Fact]
    public void An_item_of_no_height_counts_with_its_top_and_its_designed_bottom()
    {
        var s = new Scene();
        var b = s.Text(0, 70, 180);
        ShouldBeAt(Painted(s.Text(0, 0, 80, lines: 3), s.Text(100, 0, 80, 60, hiding: PlacedHiding.NoHeight), b), b, 76.552);
    }

    // Rectangles and ConsumeContainerWhitespace.

    /// <summary><c>layout-rect-grow</c>: with free space under its lowest child the rectangle stays 100 high, T2 ends at
    /// 96.552 inside 120 and U stays; <c>-consume-false</c>: the rectangle and U move by 26.552.</summary>
    [Theory]
    [InlineData(PlacedGrowth.FillsFreeSpace, 120, 130)]
    [InlineData(PlacedGrowth.GrowsWithChildren, 146.552, 156.552)]
    public void A_rectangle_grows_with_its_children(PlacedGrowth growth, double bottom, double underTop)
    {
        var s = new Scene();
        var t2 = s.Text(10, 30);
        var r = s.Rect(0, 0, 200, 100, growth, [s.Text(10, 10, lines: 3), t2]);
        var u = s.Text(0, 110, 200);
        var page = Painted(r, u);
        ShouldBeAt(page, t2, 76.552, 96.552);
        ShouldBeAt(page, r, 20, bottom);
        ShouldBeAt(page, u, underTop);
    }

    /// <summary><c>layout-rect-nested</c>: R3 grows by 24.92 to its child's bottom, R2 and R1 keep their size;
    /// <c>-consume-false</c>: all three rectangles and U move by 54.92.</summary>
    [Theory]
    [InlineData(PlacedGrowth.FillsFreeSpace, 124.92, 130, 160, 170)]
    [InlineData(PlacedGrowth.GrowsWithChildren, 154.92, 184.92, 214.92, 224.92)]
    public void Nested_rectangles_grow_by_the_rule_each(PlacedGrowth growth, double r3Bottom, double r2Bottom, double r1Bottom, double underTop)
    {
        var s = new Scene();
        var r3 = s.Rect(10, 10, 240, 60, growth, [s.Text(10, 10, lines: 5)]);
        var r2 = s.Rect(10, 10, 260, 100, growth, [r3]);
        var r1 = s.Rect(0, 0, 280, 140, growth, [r2]);
        var u = s.Text(0, 150, 280);
        var page = Painted(r1, u);
        ShouldBeAt(page, r3, 40, r3Bottom);
        ShouldBeAt(page, r2, 30, r2Bottom);
        ShouldBeAt(page, r1, 20, r1Bottom);
        ShouldBeAt(page, u, underTop);
    }

    /// <summary><c>layout-rect-children-push</c>: inside a rectangle the children push each other as in the body: T3 under
    /// T1 and T2 moves by 26.552; the rectangle keeps its 100 and U stays.</summary>
    [Fact]
    public void Inside_a_rectangle_the_children_push_each_other()
    {
        var s = new Scene();
        var t3 = s.Text(10, 40, 170);
        var r = s.Rect(0, 0, 200, 100, PlacedGrowth.FillsFreeSpace, [s.Text(10, 10, 80, lines: 3), s.Text(100, 10, 80), t3]);
        var u = s.Text(0, 110, 200);
        var page = Painted(r, u);
        ShouldBeAt(page, t3, 86.552);
        ShouldBeAt(page, r, 20, 120);
        ShouldBeAt(page, u, 130);
    }

    /// <summary><c>layout-rect-beside</c>: a rectangle moves like any item: R beside a growing A stays, Q under A in another
    /// column moves by 54.92 with its child.</summary>
    [Fact]
    public void A_rectangle_moves_like_any_item()
    {
        var s = new Scene();
        var (inR, inQ) = (s.Text(10, 10), s.Text(10, 10));
        var r = s.Rect(130, 10, 120, 60, PlacedGrowth.FillsFreeSpace, [inR]);
        var q = s.Rect(270, 30, 120, 60, PlacedGrowth.FillsFreeSpace, [inQ]);
        var page = Painted(s.Text(0, 0, lines: 5), r, q);
        ShouldBeAt(page, r, 30);
        ShouldBeAt(page, inR, 40);
        ShouldBeAt(page, q, 104.92);
        ShouldBeAt(page, inQ, 114.92);
    }

    /// <summary><c>layout-rect-hidden-child-expression</c> (both settings): the lowest bottom of the children moves up by 40,
    /// and the rectangle with it; <c>layout-rect-hidden-child</c>: a child hidden by the constant changes nothing.</summary>
    [Theory]
    [InlineData(PlacedGrowth.FillsFreeSpace, PlacedHiding.NoHeight, 70, 110, 120)]
    [InlineData(PlacedGrowth.GrowsWithChildren, PlacedHiding.NoHeight, 70, 110, 120)]
    [InlineData(PlacedGrowth.FillsFreeSpace, PlacedHiding.KeepsBox, 110, 150, 160)]
    [InlineData(PlacedGrowth.GrowsWithChildren, PlacedHiding.KeepsBox, 110, 150, 160)]
    public void A_hidden_child_of_no_height_shrinks_the_rectangle(PlacedGrowth growth, PlacedHiding hiding, double t3Top, double bottom, double underTop)
    {
        var s = new Scene();
        var t3 = s.Text(10, 90);
        var r = s.Rect(0, 0, 200, 130, growth, [s.Text(10, 10), s.Text(10, 40, 100, 40, hiding: hiding), t3]);
        var u = s.Text(0, 140, 200);
        var page = Painted(r, u);
        ShouldBeAt(page, t3, t3Top);
        ShouldBeAt(page, r, 20, bottom);
        ShouldBeAt(page, u, underTop);
    }

    /// <summary><c>layout-rect-hidden-last</c> (both settings): the hidden child is the lowest itself, so no child moves, but
    /// the lowest bottom does: T1 ends at 50, the hidden T2 counts at its top, 60, against its designed bottom 100; the
    /// rectangle and U move up by 40.</summary>
    [Theory]
    [InlineData(PlacedGrowth.FillsFreeSpace)]
    [InlineData(PlacedGrowth.GrowsWithChildren)]
    public void A_hidden_last_child_counts_at_its_top(PlacedGrowth growth)
    {
        var s = new Scene();
        var r = s.Rect(0, 0, 200, 100, growth, [s.Text(10, 10), s.Text(10, 40, 100, 40, hiding: PlacedHiding.NoHeight)]);
        var u = s.Text(0, 110, 200);
        var page = Painted(r, u);
        ShouldBeAt(page, r, 20, 80);
        ShouldBeAt(page, u, 90);
    }

    /// <summary><c>table-list</c>: a list of one column whose detail row of 60 holds a block with T1 (one line, then three,
    /// then one), T2 beside it and T3 under it: the blocks follow each other, 60, 76.552, 60, a block holding a child that
    /// ends at 76.552 as high as that.</summary>
    [Fact]
    public void A_block_in_a_list_cell_is_as_high_as_its_children_need()
    {
        var s = new Scene();
        Box Block(int lines) => s.Block(s.Text(5, 5, 100, lines: lines), s.Text(120, 5, 100), s.Text(5, 30, 200));
        var cells = new[] { s.Cell(content: Block(1)), s.Cell(content: Block(3)), s.Cell(content: Block(1)) };
        var list = s.Table(0, 0, [240], [.. cells.Select(cell => s.Row(60, cell))], designed: 60);
        var u = s.Text(0, 70, 240);
        var page = Painted(list, u);
        ShouldBeAt(page, cells[0], 20, 80);
        ShouldBeAt(page, cells[1], 80, 156.552);
        ShouldBeAt(page, cells[2], 156.552, 216.552);
        ShouldBeAt(page, u, 20 + 70 + 136.552);
    }

    // Tables.

    /// <summary><c>table-geometry</c>, <c>table-grow</c>, <c>table-spans</c>: a row is as high as its designed height or its
    /// tallest cell, every cell of the row that high (a cell of three lines makes the row 46.552); a cell spanning n columns
    /// is as wide as those n columns; an item under the table moves like an item under any other item.</summary>
    [Fact]
    public void A_row_is_as_high_as_its_tallest_cell_and_a_span_as_wide_as_its_columns()
    {
        var s = new Scene();
        var grown = s.Cell(lines: 3);
        var beside = s.Cell();
        var spanning = s.Cell(span: 2);
        var table = s.Table(0, 0, [60, 100, 140], [s.Row(20, s.Cell(), s.Cell(), s.Cell()), s.Row(20, s.Cell(), grown, beside), s.Row(20, spanning, s.Cell())]);
        var u = s.Text(0, 70, 300);
        var page = Painted(table, u);
        ShouldBeAt(page, grown, 40, 86.552);
        ShouldBeAt(page, beside, 40, 86.552);
        var span = BoxOf(page, spanning);
        (span.Left, span.Right).Should().Be((20, 180));
        ShouldBeAt(page, u, 20 + 70 + 26.552);
    }

    /// <summary><c>table-repeat-0</c>, <c>-1</c>, <c>-4</c>: a table is as high as the rows it prints, its designed height
    /// (the sum of its designed rows, 60) playing no part beyond the pushing: with no data rows only the header and footer
    /// rows print and the item under it moves up by 20; with one as designed; with four 60 pt down.</summary>
    [Theory]
    [InlineData(0, 70)]
    [InlineData(1, 90)]
    [InlineData(4, 150)]
    public void A_table_is_as_high_as_the_rows_it_prints(int dataRows, double underTop)
    {
        var s = new Scene();
        Box[] rows = [s.Row(20, s.Cell(), s.Cell()), .. Enumerable.Range(0, dataRows).Select(_ => s.Row(20, s.Cell(), s.Cell())), s.Row(20, s.Cell(), s.Cell())];
        var u = s.Text(0, 70, 200);
        ShouldBeAt(Painted(s.Table(0, 0, [100, 100], rows, designed: 60), u), u, underTop);
    }

    // Borders and fills: the lines the page model draws against the strokes the reference measured.

    /// <summary>The border lines of every bordered item in a case against the strokes of its <c>shapes.txt</c>: each
    /// stroke of a line is the rectangle a line of its width covers between its ends, a stroked rectangle the ring its width
    /// covers; the page model draws exactly these, as filled rectangles, and no other line.</summary>
    [Theory]
    [InlineData("border-rect-edges")]
    [InlineData("border-rect-edges-plain")]
    [InlineData("border-solid")]
    [InlineData("border-body-right")]
    [InlineData("border-body-right-full")]
    [InlineData("table-borders")]
    [InlineData("table-borders-plain")]
    public void The_border_lines_are_the_measured_strokes(string name)
    {
        var page = Painted(BorderCase(name, new Scene()));
        var drawn = page.Items.OfType<FillRectangle>().Where(fill => fill.Color == Color.Black || fill.Color == Green || fill.Color == LightGrey)
            .Select(fill => (fill.Color, fill.Area.Origin.X, fill.Area.Origin.Y, fill.Area.Origin.X + fill.Area.Size.Width, fill.Area.Origin.Y + fill.Area.Size.Height))
            .OrderBy(r => r.Item2).ThenBy(r => r.Item3).ThenBy(r => r.Item4).ThenBy(r => r.Item5).ToList();
        var measured = MeasuredStrokes(name).OrderBy(r => r.Item2).ThenBy(r => r.Item3).ThenBy(r => r.Item4).ThenBy(r => r.Item5).ToList();
        drawn.Should().HaveCount(measured.Count);
        foreach (var (line, stroke) in drawn.Zip(measured))
        {
            line.Color.Should().Be(stroke.Color);
            new[] { line.Item2, line.Item3, line.Item4, line.Item5 }.Should().Equal(new[] { stroke.Item2, stroke.Item3, stroke.Item4, stroke.Item5 },
                (a, b) => Math.Abs(a - b) <= Place, "the line {0} of {1}", stroke, name);
        }
    }

    /// <summary>The designs of the border cases (the reference's <c>make-layout-cases.py</c>), in a body 480 pt wide (the
    /// printable area's 555.276 for <c>border-body-right-full</c>).</summary>
    private static StyledDocument BorderCase(string name, Scene s)
    {
        var black = Border.All(SolidBlack);
        Box Bordered(double left, double top, double width = 100, double height = 20, int lines = 1, Color? colour = null, bool filled = false) =>
            s.Text(left, top, width, height, lines: lines, filled: filled, border: Border.All(new BorderSide(1.Pt(), colour ?? Color.Black)));
        switch (name)
        {
            case "border-rect-edges" or "border-rect-edges-plain":
                (double, double)[] places = [(0, 60), (90, 0), (180, 60), (90, 120), (0, 0), (180, 120), (90, 60)];
                return Report(480, s.Rect(100, 40, 240, 140, PlacedGrowth.FillsFreeSpace, [.. places.Select(p => Bordered(p.Item1, p.Item2, 60))],
                    filled: false, border: name == "border-rect-edges" ? black : default));
            case "border-solid":
                List<Box> items = [];
                foreach (var (colour, column) in new[] { (LightGrey, 0), (Green, 1), (Color.Black, 2) })
                {
                    items.Add(Bordered(column * 130, 0, colour: colour));
                    items.Add(s.Rect(column * 130, 40, 100, 30, PlacedGrowth.FillsFreeSpace, [], filled: false, border: Border.All(new BorderSide(1.Pt(), colour))));
                }

                items.Add(s.Text(0, 90, filled: false, border: Border.None with { Bottom = SolidBlack }));
                items.Add(Bordered(130, 90));
                items.Add(Bordered(230, 90));
                items.Add(Bordered(0, 130, lines: 3));
                items.Add(Bordered(130, 130, filled: true));
                items.Add(s.Rect(260, 130, 140, 50, PlacedGrowth.FillsFreeSpace, [Bordered(10, 10, colour: Green, filled: true)], border: black));
                return Report(480, [.. items]);
            case "border-body-right":
                return Report(480, Bordered(380, 40));
            case "border-body-right-full":
                return Report(555.276, Bordered(455.276, 40));
            case "table-borders":
                var cell = () => s.Cell(border: black);
                var header = () => s.Cell(filled: false, border: Border.None with { Bottom = SolidBlack });
                return Report(480, s.Table(10, 10, [80, 100], [s.Row(20, header(), header()), s.Row(20, cell(), cell()), s.Row(20, cell(), cell())],
                    border: Border.All(new BorderSide(1.Pt(), Green))));
            default:
                var plain = () => s.Cell(filled: false, border: black);
                return Report(480, s.Table(10, 10, [60, 80, 100], [.. Enumerable.Range(0, 3).Select(_ => s.Row(20, plain(), plain(), plain()))]));
        }
    }

    /// <summary>The strokes of a case's <c>shapes.txt</c> as the rectangles they cover: a line (one coordinate the same at
    /// both ends) as wide as the stroke across it, a rectangle as the four sides of its ring (top, bottom, left, right).</summary>
    private static IEnumerable<(Color Color, double, double, double, double)> MeasuredStrokes(string name)
    {
        var file = Path.Combine(ReferenceFolder(), "measured", name + ".shapes.txt");
        foreach (var line in File.ReadLines(file).Where(line => line.StartsWith("stroke ", StringComparison.Ordinal)))
        {
            var parts = line.Split(' ');
            var (x0, y0, x1, y1) = (Number(parts[2]), Number(parts[3]), Number(parts[4]), Number(parts[5]));
            var colour = new Color(Convert.ToByte(parts[6][1..3], 16), Convert.ToByte(parts[6][3..5], 16), Convert.ToByte(parts[6][5..7], 16));
            var half = Number(parts[7]) / 2;
            if (y0 == y1)
            {
                yield return (colour, x0, y0 - half, x1, y0 + half);
            }
            else if (x0 == x1)
            {
                yield return (colour, x0 - half, y0, x0 + half, y1);
            }
            else
            {
                yield return (colour, x0 - half, y0 - half, x1 + half, y0 + half);
                yield return (colour, x0 - half, y1 - half, x1 + half, y1 + half);
                yield return (colour, x0 - half, y0 + half, x0 + half, y1 - half);
                yield return (colour, x1 - half, y0 + half, x1 + half, y1 - half);
            }
        }
    }

    private static double Number(string text) => double.Parse(text, CultureInfo.InvariantCulture);

    private static string ReferenceFolder()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "extensions.slnx")))
        {
            folder = folder.Parent;
        }

        return Path.Combine(folder!.FullName, "tools", "reference", "reportviewer");
    }

    /// <summary><c>border-solid</c>: a <c>BottomBorder</c> alone is one line along the bottom edge, 1 pt wide, from the left
    /// to the right edge, also on the body's left edge (not cut); a box that grew has its border around its grown box.</summary>
    [Fact]
    public void A_bottom_border_alone_is_one_line_and_a_grown_box_has_its_border_around_it()
    {
        var lines = CentredBorders.Lines(Border.None with { Bottom = SolidBlack }, new Rect(new Point(20, 110), new Size(100, 20)), new Rect(new Point(20, 20), new Size(480, 801.89))).ToList();
        lines.Should().ContainSingle();
        lines[0].Offset.Should().Be(new Point(20, 129.5));
        lines[0].Fragment.Size.Should().Be(new Size(100, 1));

        var s = new Scene();
        var grown = s.Text(0, 130, lines: 3, border: Border.All(SolidBlack));
        var page = Painted(grown);
        page.Items.OfType<FillRectangle>().Should().Contain(fill => fill.Color == Color.Black
            && Math.Abs(fill.Area.Origin.Y - (196.552 - 0.5)) <= Place && Math.Abs(fill.Area.Size.Height - 1) <= Place);
    }

    /// <summary>A centred border takes no room: the content of a bordered box starts at the box's edge plus its padding
    /// (<c>border-solid</c>: <c>TextLightGrey</c> at 0, 0 with padding 2 has its content box at 22, 22 on the page), and a
    /// box of three lines is 46.552 high with its border.</summary>
    [Fact]
    public void A_centred_border_takes_no_room()
    {
        var s = new Scene();
        var item = s.Text(0, 0, lines: 3, border: Border.All(SolidBlack));
        var inner = (Box)item.Children[0];
        var padded = item with { Style = item.Style with { Padding = Edges.All(2.Pt()) }, Children = [inner with { Style = inner.Style with { SpecifiedHeight = 42.552.Pt(), Background = new Color(1, 2, 3) } }] };
        var page = Painted(padded);
        ShouldBeAt(page, padded, 20, 66.552);
        var content = Fills(page, new Color(1, 2, 3)).Single();
        (content.Origin.X, content.Origin.Y).Should().Be((22, 22));
        content.Size.Width.Should().BeApproximately(96, Place);
    }

    // Drawing order.

    /// <summary><c>overlap-order</c>: items are drawn by their order, then their top, then their left; the order of the model
    /// plays no part: of two overlapping boxes the higher one is drawn first, under the lower one, even when the lower one
    /// comes first in the model.</summary>
    [Fact]
    public void Items_are_drawn_by_order_then_top_then_left()
    {
        var s = new Scene();
        Box[] items =
        [
            s.Text(0, 0, 80, 40), s.Text(40, 20, 80, 40),
            s.Text(150, 0, 80, 40, order: 1), s.Text(190, 20, 80, 40, order: 2),
            s.Text(300, 0, 80, 40, order: 2), s.Text(340, 20, 80, 40, order: 1),
            s.Text(0, 120, 80, 40), s.Text(40, 100, 80, 40),
            s.Text(190, 100, 80, 40), s.Text(150, 100, 80, 40),
            s.Text(300, 120, 80, 40, order: 3), s.Text(340, 100, 80, 40, order: 3),
        ];
        var expected = items.OrderBy(item => item.Style.Placement!.Order).ThenBy(item => item.Style.Placement!.Top.Points).ThenBy(item => item.Style.Placement!.Left.Points)
            .Select(item => item.Style.Background!.Value);
        var colours = items.Select(item => item.Style.Background!.Value).ToHashSet();
        Painted(items).Items.OfType<FillRectangle>().Select(fill => fill.Color).Where(colours.Contains).Should().Equal(expected);
    }

    /// <summary><c>overlap-kinds</c>: the rule holds between items of different kinds: a textbox, a rectangle (drawn with
    /// its children before the next item) and a table (with its cells), at one top, are drawn from left to right against
    /// their order in the model, and with an order against their lefts by that order.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Items_of_every_kind_are_drawn_by_the_same_rule(bool ordered)
    {
        var s = new Scene();
        var child = s.Text(5, 5, 60);
        var text = s.Text(120, 0, 80, 60, order: ordered ? 1 : 0);
        var rect = s.Rect(80, 0, 80, 60, PlacedGrowth.FillsFreeSpace, [child], order: ordered ? 2 : 0);
        var cell = s.Cell();
        var table = s.Table(40, 0, [80], [s.Row(20, cell)], order: ordered ? 3 : 0);
        var sequence = Painted(text, rect, table).Items.OfType<FillRectangle>().Select(fill => fill.Color).ToList();
        var owners = new Dictionary<Color, string>
        {
            [text.Style.Background!.Value] = "text", [rect.Style.Background!.Value] = "rect", [child.Style.Background!.Value] = "rect", [cell.Style.Background!.Value] = "table",
        };
        var drawn = sequence.Where(owners.ContainsKey).Select(colour => owners[colour]).Aggregate(new List<string>(), (list, owner) =>
        {
            if (list.Count == 0 || list[^1] != owner)
            {
                list.Add(owner);
            }

            return list;
        });
        drawn.Should().Equal(ordered ? ["text", "rect", "table"] : ["table", "rect", "text"]);
        sequence.IndexOf(rect.Style.Background!.Value).Should().BeLessThan(sequence.IndexOf(child.Style.Background!.Value));
    }

    /// <summary><c>border-solid</c>: a box draws its fill, its content, then its border; a rectangle its fill, its children,
    /// then its border.</summary>
    [Fact]
    public void A_box_draws_its_fill_its_content_then_its_border()
    {
        var s = new Scene();
        var child = s.Text(10, 10, border: Border.All(new BorderSide(1.Pt(), Green)));
        var holder = s.Rect(260, 130, 140, 50, PlacedGrowth.FillsFreeSpace, [child], border: Border.All(SolidBlack));
        var fills = Painted(holder).Items.OfType<FillRectangle>().ToList();
        var holderFill = fills.FindIndex(fill => fill.Color == holder.Style.Background);
        var childFill = fills.FindIndex(fill => fill.Color == child.Style.Background);
        var childLines = fills.Select((fill, index) => (fill, index)).Where(entry => entry.fill.Color == Green).Select(entry => entry.index).ToList();
        var holderLines = fills.Select((fill, index) => (fill, index)).Where(entry => entry.fill.Color == Color.Black).Select(entry => entry.index).ToList();
        childLines.Should().HaveCount(4);
        holderLines.Should().HaveCount(4);
        holderFill.Should().BeLessThan(childFill);
        childLines.Min().Should().BeGreaterThan(childFill);
        holderLines.Min().Should().BeGreaterThan(childLines.Max());
    }

    /// <summary><c>table-borders</c>: a table draws each cell's fill and content, cell by cell, then the borders of all
    /// cells, then its own border.</summary>
    [Fact]
    public void A_table_draws_its_cells_then_their_borders_then_its_own_border()
    {
        var s = new Scene();
        var page = Painted(BorderCase("table-borders", s));
        var fills = page.Items.OfType<FillRectangle>().ToList();
        var cellFills = fills.Select((fill, index) => (fill, index)).Where(entry => entry.fill.Color != Color.Black && entry.fill.Color != Green).Select(entry => entry.index).ToList();
        var cellLines = fills.Select((fill, index) => (fill, index)).Where(entry => entry.fill.Color == Color.Black).Select(entry => entry.index).ToList();
        var tableLines = fills.Select((fill, index) => (fill, index)).Where(entry => entry.fill.Color == Green).Select(entry => entry.index).ToList();
        cellFills.Should().HaveCount(4);
        cellLines.Min().Should().BeGreaterThan(cellFills.Max());
        tableLines.Min().Should().BeGreaterThan(cellLines.Max());
    }

    /// <summary><c>table-borders</c>, <c>order.txt</c>: each cell's fill and text, cell by cell, before the borders of the
    /// cells: the text of the first cell comes before the fill of the second, and every text before the first line.</summary>
    [Fact]
    public void A_table_draws_each_cells_text_with_its_fill_before_the_borders()
    {
        var s = new Scene();
        Box Texted(string text) => s.Cell(border: Border.All(SolidBlack), content: Models.Paragraph(s.Next().Value + 1000, text));
        var (first, second) = (Texted("one"), Texted("two"));
        var items = Painted(s.Table(10, 10, [80, 100], [s.Row(20, first, second)])).Items.ToList();
        var firstFill = items.FindIndex(item => item is FillRectangle fill && fill.Color == first.Style.Background);
        var secondFill = items.FindIndex(item => item is FillRectangle fill && fill.Color == second.Style.Background);
        var glyphs = items.Select((item, index) => (item, index)).Where(entry => entry.item is GlyphRun).Select(entry => entry.index).ToList();
        var lines = items.Select((item, index) => (item, index)).Where(entry => entry.item is FillRectangle { Color: var colour } && colour == Color.Black).Select(entry => entry.index).ToList();
        glyphs.Should().HaveCount(2);
        lines.Should().HaveCount(8);
        firstFill.Should().BeLessThan(glyphs[0]);
        glyphs[0].Should().BeLessThan(secondFill);
        secondFill.Should().BeLessThan(glyphs[1]);
        glyphs[1].Should().BeLessThan(lines.Min());
    }

    /// <summary><c>layout-zero-height</c>: an item of no height at the designed top of another is above it when it comes
    /// first by left, then by the model's order: X (no growth, 20 high) at left 100 and Z (no height, growing to 30) at
    /// top 0, Y under X at 20. Z left of X (Z1, Z5), or at X's left and before it in the model (Z4), moves X to 50 and Y to
    /// 70; Z right of X (Z3, Z6), or at X's left and after it in the model, leaves X, and Y moves by Z's growth only, to 50
    /// (Z's designed bottom is above Y's top in any case).</summary>
    [Theory]
    [InlineData(0, false, true)]
    [InlineData(0, true, true)]
    [InlineData(100, true, true)]
    [InlineData(100, false, false)]
    [InlineData(200, true, false)]
    [InlineData(200, false, false)]
    public void Layout_zero_height_an_item_of_no_height_is_above_the_items_at_its_top_after_it_by_left_then_model_order(double zLeft, bool zFirst, bool above)
    {
        var s = new Scene();
        var x = s.Text(100, 0, grows: false);
        var z = s.Text(zLeft, 0, 100, 0, content: 30);
        var y = s.Text(100, 20, 100, 10, lines: 0);
        var page = zFirst ? Painted(z, x, y) : Painted(x, z, y);
        ShouldBeAt(page, z, 20, 50);
        ShouldBeAt(page, x, above ? 50 : 20, above ? 70 : 40);
        ShouldBeAt(page, y, above ? 70 : 50);
    }

    /// <summary><c>layout-zero-height</c>: of two items of no height at one top, each above the other by the sentence, the
    /// one left of the other is above it, at one left the first in the model; the other moves with its growth, and it does
    /// not move with the other's.</summary>
    [Theory]
    [InlineData(0, 200, false)]
    [InlineData(200, 0, true)]
    [InlineData(0, 0, false)]
    public void Layout_zero_height_of_two_items_of_no_height_at_one_top_the_first_by_left_then_model_order_is_above(double firstLeft, double secondLeft, bool secondAbove)
    {
        var s = new Scene();
        var (first, second) = (s.Text(firstLeft, 0, 100, 0, content: 30), s.Text(secondLeft, 0, 100, 0, content: 10));
        var page = Painted(first, second);
        ShouldBeAt(page, first, secondAbove ? 30 : 20, secondAbove ? 60 : 50);
        ShouldBeAt(page, second, secondAbove ? 20 : 50, secondAbove ? 30 : 60);
    }

    /// <summary>A placed container whose children's lowest bottom moves up by more than its height is 0 high, not less: R,
    /// 10 high, holds a 50 pt child of no height, so its bottom would move up by 50 to −40; it ends at its top, and U under
    /// it moves up by its 10 only.</summary>
    [Fact]
    public void A_container_is_never_less_than_zero_high()
    {
        var s = new Scene();
        var r = s.Rect(0, 0, 100, 10, PlacedGrowth.GrowsWithChildren, [s.Text(0, 0, 100, 50, hiding: PlacedHiding.NoHeight)]);
        var u = s.Text(0, 20);
        ShouldBeAt(Painted(r, u), u, 30);
    }

    /// <summary>A side lies on the container's edge within 0.0015 pt, the reference check's tolerance: a box 0.0005 pt off
    /// the container's left edge is cut there (a line 0.5 pt wide), one 0.01 pt off is not (1 pt).</summary>
    [Theory]
    [InlineData(0.0005, 0.5)]
    [InlineData(0.01, 1)]
    public void A_side_within_the_tolerance_lies_on_the_edge(double off, double width)
    {
        var container = new Rect(new Point(100, 100), new Size(300, 200));
        var lines = CentredBorders.Lines(Border.All(SolidBlack), new Rect(new Point(100 + off, 150), new Size(60, 20)), container).ToList();
        lines.Should().HaveCount(4);
        var left = lines.Where(line => line.Fragment.Size.Height > line.Fragment.Size.Width).MinBy(line => line.Offset.X)!;
        left.Fragment.Size.Width.Should().BeApproximately(width, 1e-9);
    }

    /// <summary>One cell object used twice in a row, and two cells of one id with borders of their own colours: each cell
    /// draws its own border, and nothing throws.</summary>
    [Fact]
    public void Cells_are_paired_with_their_borders_by_place_not_by_id()
    {
        var s = new Scene();
        var twice = s.Cell(border: Border.All(SolidBlack));
        var page = Painted(s.Table(10, 10, [80, 100], [s.Row(20, twice, twice)]));
        page.Items.OfType<FillRectangle>().Count(fill => fill.Color == Color.Black).Should().Be(8);

        var green = s.Cell(border: Border.All(new BorderSide(1.Pt(), Green)));
        var grey = green with { Style = green.Style with { Border = Border.All(new BorderSide(1.Pt(), LightGrey)) } };
        var colours = Painted(s.Table(10, 10, [80, 100], [s.Row(20, green, grey)])).Items.OfType<FillRectangle>().Select(fill => fill.Color).ToList();
        colours.Count(colour => colour == Green).Should().Be(4);
        colours.Count(colour => colour == LightGrey).Should().Be(4);
    }

    /// <summary>A table with centred cells that breaks over pages is prepared once: the cells and cell fragments visited grow
    /// with the rows, so four times the rows cost about four times the work (never sixteen).</summary>
    [Fact]
    public void A_table_with_centred_cells_over_pages_costs_work_in_proportion_to_its_rows()
    {
        long WorkFor(int rows)
        {
            var s = new Scene();
            var table = new Box(s.Next(), SemanticRole.Table, LayoutAlgorithmId.Tracks, BoxStyle.Initial with { Columns = [80.Pt(), 100.Pt()] },
                [new Box(s.Next(), SemanticRole.TableBody, LayoutAlgorithmId.Tracks, BoxStyle.Initial with { TableDisplay = TableDisplay.RowGroup },
                    [.. Enumerable.Range(0, rows).Select(_ => (Node)s.Row(20, s.Cell(border: Border.All(SolidBlack)), s.Cell(border: Border.All(SolidBlack))))], Models.At(0))],
                Models.At(0));
            var document = TableModels.Page(276, 216, table);
            var before = CentredBorders.Work;
            var pages = Paginator.Paginate(LayoutEnvironment.Create(TestFonts.Set), document);
            pages.IsSuccess.Should().BeTrue();
            pages.Value.Count.Should().BeGreaterThan(rows / 20);
            PagePainter.Paint(document.Metadata, pages.Value);
            return CentredBorders.Work - before;
        }

        var (small, large) = (WorkFor(100), WorkFor(400));
        ((double)large / small).Should().BeLessThan(6, "work {0} for 100 rows and {1} for 400", small, large);
    }

    // The rule against an independent statement of it.

    /// <summary>
    /// THE RULE FOR PUSHING against the README's sentence written the slow way, on 300 random designs of up to 14 items
    /// (tops, lefts in four columns, heights, a fifth of them of no height, growth, both kinds of hiding): each item's top is
    /// its designed top plus the lowest new bottom of all
    /// items whose designed bottom is not below its designed top less their lowest designed bottom, found by recursion over
    /// every other item; the algorithm takes the items by their tops with a heap.
    /// </summary>
    [Fact]
    public void The_pushing_rule_equals_the_sentence_written_the_slow_way()
    {
        var random = new Random(20261201);
        for (var design = 0; design < 300; design++)
        {
            var s = new Scene();
            var count = random.Next(1, 15);
            var specs = Enumerable.Range(0, count).Select(_ => (
                Left: random.Next(0, 4) * 100.0, Top: random.Next(0, 60) * 2.5, Height: random.Next(5) == 0 ? 0 : random.Next(1, 20) * 2.5,
                Lines: random.Next(0, 6), Grows: random.Next(3) > 0, Hiding: (PlacedHiding)(random.Next(6) switch { 0 => 1, 1 => 2, _ => 0 }))).ToArray();
            var items = specs.Select(spec => s.Text(spec.Left, spec.Top, 50, spec.Height, spec.Lines, spec.Grows, spec.Hiding)).ToArray();

            var tops = new double?[count];
            double Height(int i) => specs[i].Hiding switch
            {
                PlacedHiding.NoHeight => 0,
                PlacedHiding.KeepsBox => specs[i].Height,
                _ => specs[i].Grows ? Math.Max(specs[i].Height, Grown(specs[i].Lines)) : specs[i].Height,
            };
            double TopOf(int i)
            {
                if (tops[i] is { } known)
                {
                    return known;
                }

                // An item at the same top is above only when it comes first by left, then in the model
                // (layout-zero-height); only an item of no height can be so.
                var above = Enumerable.Range(0, count).Where(j => j != i && specs[j].Top + specs[j].Height <= specs[i].Top
                    && (specs[j].Top < specs[i].Top || specs[j].Left < specs[i].Left || (specs[j].Left == specs[i].Left && j < i))).ToList();
                var top = above.Count == 0 ? specs[i].Top
                    : specs[i].Top + above.Max(j => TopOf(j) + Height(j)) - above.Max(j => specs[j].Top + specs[j].Height);
                tops[i] = top;
                return top;
            }

            var page = Painted(items);
            for (var i = 0; i < count; i++)
            {
                if (specs[i].Hiding == PlacedHiding.Shown)
                {
                    BoxOf(page, items[i]).Top.Should().BeApproximately(20 + TopOf(i), 1e-6, "item {0} of design {1}", i, design);
                }
            }
        }
    }

    // What the algorithm refuses.

    /// <summary>The box never breaks: one taller than the page area is refused at the top of the page
    /// (<c>Documents.Layout.DoesNotFit</c>), as a box that cannot break is.</summary>
    [Fact]
    public void A_placed_box_taller_than_the_page_area_is_refused()
    {
        var s = new Scene();
        var result = DocumentLayout.Run(Report(480, s.Text(0, 0), s.Text(0, 800)), TestFonts.Set);
        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be(LayoutErrorCodes.DoesNotFit);
    }

    /// <summary>A placed box laid out with a break token, a child that holds a forced page break, and a child without a
    /// placement given straight to the algorithm, are errors, never exceptions.</summary>
    [Fact]
    public void A_break_token_a_forced_break_and_a_child_without_a_place_are_errors()
    {
        var environment = LayoutEnvironment.Create(TestFonts.Set);
        var s = new Scene();
        var body = new Box(new NodeId(2), SemanticRole.Generic, LayoutAlgorithmId.Placed, BoxStyle.Initial, [s.Text(0, 0)], Models.At(0));
        var space = new ConstraintSpace(480, 800, true);
        PlacedLayout.Layout(environment, body, space, ImageBreakToken.Instance).Error.Code.Should().Be(LayoutErrorCodes.InvalidBreakToken);

        var breaking = new Box(s.Next(), SemanticRole.Generic, LayoutAlgorithmId.Flow, BoxStyle.Initial with { Placement = new Placement(0.Pt(), 0.Pt(), 100.Pt(), 20.Pt()) },
            [Models.Paragraph(500, "a"), Models.Paragraph(501, "b", BoxStyle.Initial with { BreakBefore = BreakBetween.Page })], Models.At(0));
        PlacedLayout.Layout(environment, body with { Children = [breaking] }, space, null).Error.Code.Should().Be(LayoutErrorCodes.InvalidContent);

        PlacedLayout.Layout(environment, body with { Children = [Models.Paragraph(502, "x")] }, space, null).Error.Code.Should().Be(LayoutErrorCodes.InvalidContent);
    }

    /// <summary>The intrinsic widths of a placed box: the right edge of its rightmost child's place, plus its own horizontal
    /// padding and border.</summary>
    [Fact]
    public void A_placed_box_is_as_wide_as_its_rightmost_child_reaches()
    {
        var s = new Scene();
        var body = new Box(new NodeId(2), SemanticRole.Generic, LayoutAlgorithmId.Placed, BoxStyle.Initial with { Padding = Edges.All(3.Pt()) }, [s.Text(10, 0, 50), s.Text(100, 40, 30)], Models.At(0));
        PlacedLayout.Measure(LayoutEnvironment.Create(TestFonts.Set), body).Value.Should().Be(new IntrinsicWidths(136, 136));
    }

    /// <summary>A placed box without a placement of its own (a body) is as high as its children need: its top padding and
    /// border, the lowest new bottom of its children, its bottom padding and border.</summary>
    [Fact]
    public void A_placed_box_without_a_place_is_as_high_as_its_children_need()
    {
        var s = new Scene();
        var body = new Box(new NodeId(2), SemanticRole.Generic, LayoutAlgorithmId.Placed, BoxStyle.Initial with { Padding = Edges.All(3.Pt()) },
            [s.Text(0, 0, lines: 3), s.Text(0, 30)], Models.At(0));
        var result = PlacedLayout.Layout(LayoutEnvironment.Create(TestFonts.Set), body, new ConstraintSpace(480, 800, true), null).Value;
        var size = ((LayoutResult.Placed)result).Fragment.Size;
        size.Width.Should().Be(480);
        size.Height.Should().BeApproximately(3 + 76.552 + 3, 1e-9);
    }
}
