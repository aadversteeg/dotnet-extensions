using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Ave.Extensions.Documents.Core;
using Ave.Extensions.Documents.DocumentModel;

namespace Ave.Extensions.Documents.Layout;

/// <summary>
/// THE RULE FOR A SHEET OVER PAGES (<see cref="PlacedOverflow.SheetCutIntoPages"/>, the reference's "How the reference
/// breaks pages"): a placed box without a placement is laid out once, as one sheet; page n shows the part of it from the
/// (n − 1)th page end to the nth, at the top of its room on that page. The first page end lies at the height the box has on
/// its first page, every next one a page (<see cref="ConstraintSpace.FragmentainerBlockSize"/>) lower. The box prints on
/// the smallest number of pages whose ends hold its height. Each page is a fragment of the box as high as the page's part,
/// so the box's own background fills it, its centred border is cut by it (all four sides on every page), and it holds the
/// sheet's fragments that show in that part: a line of text when its top lies in it, any other fragment when some of it
/// does (by more than <see cref="Fitting.TolerancePoints"/>), at its place less the part's top. What reaches past the part
/// is cut by the body's clip (<see cref="BodyClip.BodyArea"/>), as the reference cuts it.
/// </summary>
/// <remarks>Bounded work: the sheet is laid out once; each page walks the sheet's fragments once, so a report of n pages
/// costs n walks of its fragments, as many pages of a flow walk theirs.</remarks>
internal static class PlacedPages
{
    /// <summary>Half a thousandth of an inch in points: a line whose bottom passes a page end by this much or more moves
    /// (<see cref="PageEndLines.MovedPastHalfThousandthInch"/>).</summary>
    internal const double HalfThousandthInch = 0.036;

    /// <summary>0.01 mm in points: an item or a row kept whole moves to the page end it crosses when it is not higher than a
    /// page plus this much (the reference's "KeepTogether true on a textbox": 160.028 pt moves on a page of 160, 160.029 does
    /// not; <c>page-keep-limit-rect-*</c>, <c>page-cell-keep-limit-*</c>). A fixed allowance, the same at every page
    /// height: H + 0.028 moves and H + 0.0285 does not at H = 105, 160 and 800 (<c>page-keep-limit-hf-*</c>,
    /// <c>page-keep-limit-tall-*</c>), which rules out a tolerance relative to H and 0.0004 inch; whether exactly H + 0.01 mm
    /// moves is not shown. Every keep test of the sheet takes it from here (<see cref="KeepFits"/>), and so does the cut of
    /// a pushed item in a page header or footer (<see cref="PlacedLayout.InArea"/>).</summary>
    internal const double KeepAllowance = 0.01 * 72 / 25.4;

    /// <summary>True when an item or a run of rows <paramref name="height"/> high fits a page as far as keeping it whole goes:
    /// not higher than a page plus <see cref="KeepAllowance"/>.</summary>
    internal static bool KeepFits(double height, PageEnds ends) => Fitting.Fits(height, ends.Step + KeepAllowance);

    /// <summary>True when an item <paramref name="height"/> high that starts at a page end passes the next page end by no
    /// more than <see cref="KeepAllowance"/>: it is drawn on its own page only, and the row after it starts at that next
    /// page end (<c>page-cell-keep-lines-eleven</c>, <c>page-cell-keep-limit-028</c>). Measured for kept rows that moved
    /// there; the table applies it to every row that starts at a page end, kept or not (not measured: no case has such a
    /// row unkept); a placed item only when it moved there.</summary>
    internal static bool Overhangs(double height, PageEnds ends) => height > ends.Step + Fitting.TolerancePoints && KeepFits(height, ends);

    /// <summary>Draws <paramref name="fragment"/> on page <paramref name="page"/> only.</summary>
    internal static void OnPageOnly(BoxFragment fragment, int page) => OnlyOnPage.AddOrUpdate(fragment, new Bound(page, page, false));

    /// <summary>The sheet of a placed box: its children placed over the page ends, as drawn, and the number of pages.</summary>
    internal static PlacedSheet Sheet(Box box, PlacedLayout.Laid laid, double width, PageEnds ends)
    {
        var pages = ends.PagesFor(laid.Height - laid.Carried);
        var container = new Rect(new Point(0, 0), new Size(width, Math.Max(laid.Height, ends.Start(pages))));
        return new PlacedSheet(box, [.. PlacedLayout.Painted(laid.Items, laid.Origin, container)], width, ends, pages);
    }

    /// <summary>Page <paramref name="page"/> (from 0) of a sheet, and the token of the next page, if there is one.</summary>
    internal static Ave.Extensions.Functional.Result<LayoutResult, Ave.Extensions.ErrorPaths.Error> Page(PlacedSheet sheet, int page)
    {
        var (top, bottom) = (sheet.Ends.Start(page), sheet.Ends.Start(page + 1));
        var area = new Rect(new Point(0, 0), new Size(sheet.Width, bottom - top));
        var shown = Window(sheet.Painted, 0, sheet.Ends, page, placed: true).Select(child => child with { Offset = new Point(child.Offset.X, child.Offset.Y - top) });
        var fragment = new BoxFragment(sheet.Box, area.Size, [.. shown, .. PlacedLayout.OwnBorder(sheet.Box, area)]);
        return LayoutResult.Place(fragment, page + 1 < sheet.Pages ? new PlacedBreakToken(page + 1) { Sheet = sheet } : null);
    }

    /// <summary>The fragments that show on page <paramref name="page"/> of the sheet, at any depth: a line when its top
    /// lies on it, any other fragment when some of it does; <paramref name="y"/> is the top of the fragments' parent on the
    /// sheet. Among the children of a placed box (<paramref name="placed"/>) the lines of a child's centred border follow
    /// the child: they are drawn on every page that shows the child and on no other, as the reference draws a border with
    /// its box (<c>page-rect-cross-keep</c>: a box moved to the next page draws no line on the page before, though its top
    /// line reaches 0.5 pt above the page end). The rows, cells and cell borders of a part of a table drawn on one page only
    /// (<see cref="Table"/>) are drawn whole there (<paramref name="whole"/>), the content of each cell as anywhere: the
    /// reference draws the cells and their borders of a split row as far as the page knows them, past the page end
    /// (<c>page-table-rows</c>), and not the items of a list's block that lie wholly on another page
    /// (<c>page-list-tall</c>).</summary>
    private static IEnumerable<PlacedFragment> Window(ValueList<PlacedFragment> children, double y, PageEnds ends, int page, bool placed, bool whole = false, bool deep = false)
    {
        var (top, bottom) = whole ? (double.NegativeInfinity, double.PositiveInfinity) : (ends.Start(page), ends.Start(page + 1));
        var (lineTop, lineBottom) = (ends.Start(page), ends.Start(page + 1));
        bool? last = null;
        foreach (var index in whole ? Enumerable.Range(0, children.Count) : Pages.Of(children, y, ends, placed).On(page))
        {
            ChildrenVisited++;
            var child = children[index];
            var at = y + child.Offset.Y;
            switch (child.Fragment)
            {
                case LineFragment:
                    if (deep || (at >= lineTop - Fitting.TolerancePoints && at < lineBottom - Fitting.TolerancePoints))
                    {
                        yield return child;
                    }

                    break;
                case BoxFragment box:
                    var bound = OnlyOnPage.TryGetValue(box, out var pages) ? pages : null;
                    last = bound is { } range ? page >= range.From && page <= range.To : Shows(at, box.Size.Height, top, bottom);
                    if (last == true)
                    {
                        var all = deep || bound?.Deep == true;
                        yield return child with { Fragment = box with { Children = [.. Window(box.Children, at, ends, page, box.Box.Layout == LayoutAlgorithmId.Placed, all || bound?.Whole == true || (whole && box.Box.Style.TableDisplay != TableDisplay.None), all)] } };
                    }

                    break;
                case RuleFragment rule when placed && last is { } shown:
                    if (shown)
                    {
                        yield return child;
                    }

                    break;
                case var other when Shows(at, other.Size.Height, top, bottom):
                    yield return child;
                    break;
            }
        }
    }

    /// <summary>
    /// The pages each child of one fragment reaches, so a page finds its children without a walk over all of them on every
    /// page (a table's rows and grid lines, a paragraph's lines, the parts of a table over many pages): each child is
    /// listed under every page from the one that holds its top to the one that holds its bottom, in the children's own
    /// order, the drawing order; among the children of a placed box a child's border lines are listed on the child's
    /// pages, as they are drawn with it. The lists cost one entry per child and page it reaches, as drawing them does.
    /// Made once per list of children and kept with it.
    /// </summary>
    private sealed class Pages
    {
        private static readonly ConditionalWeakTable<PlacedFragment[], Pages> Made = new();
        private readonly Dictionary<int, List<int>> _onPage = [];
        private readonly double _y;

        private Pages(double y) => _y = y;

        public static Pages Of(ValueList<PlacedFragment> children, double y, PageEnds ends, bool placed)
        {
            var items = System.Runtime.InteropServices.ImmutableCollectionsMarshal.AsArray(children.Items)!;
            if (Made.TryGetValue(items, out var made) && made._y == y)
            {
                return made;
            }

            var pages = new Pages(y);
            var (from, to) = (0, -1);
            for (var index = 0; index < items.Length; index++)
            {
                var top = y + items[index].Offset.Y;
                var height = items[index].Fragment is LineFragment ? 0 : items[index].Fragment.Size.Height;
                // Among the children of a placed box a child's border lines follow it: they are listed on its pages.
                if (!(placed && items[index].Fragment is RuleFragment && index > 0))
                {
                    (from, to) = (ends.PageOf(top), ends.PageOf(Math.Max(top, top + height - Fitting.TolerancePoints)));
                }

                for (var page = from; page <= to; page++)
                {
                    (pages._onPage.TryGetValue(page, out var list) ? list : pages._onPage[page] = []).Add(index);
                }
            }

            Made.AddOrUpdate(items, pages);
            return pages;
        }

        /// <summary>The children that reach page <paramref name="page"/>, in their own order.</summary>
        public IReadOnlyList<int> On(int page) => _onPage.TryGetValue(page, out var list) ? list : [];
    }

    private static bool Shows(double at, double height, double top, double bottom) =>
        Math.Min(at + height, bottom) - Math.Max(at, top) > Fitting.TolerancePoints;

    /// <summary>
    /// The lines of a box's paragraphs moved at the page ends (<see cref="PageEndLines.MovedPastHalfThousandthInch"/>): a line
    /// whose bottom would pass a page end by <see cref="HalfThousandthInch"/> or more starts at that page end and the lines
    /// and paragraphs after it follow it; a line higher than a page stays. Returns the box with its lines moved, as much
    /// higher as they moved, and that distance.
    /// </summary>
    /// <param name="box">The box as laid out without page ends.</param>
    /// <param name="ends">The page ends of the sheet.</param>
    /// <param name="at">The box's top on the sheet.</param>
    internal static (BoxFragment Box, double Moved) MoveLines(BoxFragment box, PageEnds ends, double at) => MoveLines(box, ends, at, null);

    /// <summary><see cref="MoveLines(BoxFragment, PageEnds, double)"/>, each move added to <paramref name="moves"/> with the
    /// page (from 0) whose end it is at.</summary>
    internal static (BoxFragment Box, double Moved) MoveLines(BoxFragment box, PageEnds ends, double at, List<(int Page, double Distance)>? moves)
    {
        var moved = 0.0;
        var children = new List<PlacedFragment>(box.Children.Count);
        foreach (var child in box.Children)
        {
            if (child.Fragment is not BoxFragment { Box.Layout: var layout } paragraph || layout != LayoutAlgorithmId.Inline)
            {
                children.Add(Down(child, moved));
                continue;
            }

            var before = moved;
            var lines = new List<PlacedFragment>(paragraph.Children.Count);
            foreach (var line in paragraph.Children)
            {
                if (line.Fragment is LineFragment { Size.Height: var height })
                {
                    var top = at + child.Offset.Y + line.Offset.Y + moved;
                    var end = ends.EndAfter(top);
                    if (top + height - end >= HalfThousandthInch - Fitting.TolerancePoints && Fitting.Fits(height, ends.Step))
                    {
                        moved += end - top;
                        moves?.Add((ends.PageOf(end) - 1, end - top));
                    }
                }

                lines.Add(Down(line, moved - before));
            }

            children.Add(new PlacedFragment(new Point(child.Offset.X, child.Offset.Y + before),
                new BoxFragment(paragraph.Box, new Size(paragraph.Size.Width, paragraph.Size.Height + moved - before), [.. lines], paragraph.Border, paragraph.IsRepeated)));
        }

        return moved == 0 ? (box, 0) : (new BoxFragment(box.Box, new Size(box.Size.Width, box.Size.Height + moved), [.. children], box.Border, box.IsRepeated), moved);
    }

    /// <summary>
    /// THE RULE FOR A TABLE OVER PAGE ENDS (the reference's "Tables over a page end"), on a sheet: no row moves to the next
    /// page by itself; a row that crosses a page end is split as its cells' lines are (<see cref="MoveLines(BoxFragment, PageEnds, double)"/>; a cell that
    /// holds placed items places them on the sheet), and takes the largest growth of its cells: each cell needs the larger
    /// of the row's least height (<see cref="BoxStyle.TableHeight"/>) and its own content, plus the distance its content
    /// moved; the rows under it move by its growth (<c>page-table-rows</c>, <c>page-table-grow</c>). Rows move to a page end
    /// only so:
    /// <list type="bullet">
    /// <item>A run of rows kept with the next (<see cref="BoxStyle.BreakAfter"/> <see cref="BreakBetween.Avoid"/>, RDL's
    /// <c>KeepWithGroup</c> <c>After</c>) and the row after it, as they would lie without page ends, cross a page end: the
    /// run starts at it when together they are not higher than a page; higher, the run stays and the row after it starts at
    /// that page end when it crosses that same page end and is not higher than a page (<c>page-table-header-*</c>), not at
    /// a later one it crosses after the run split or moved (<c>page-cell-keep-header</c>, <c>-header-after</c>).</item>
    /// <item>A row kept whole (<see cref="BoxStyle.BreakInside"/> <see cref="BreakInside.Avoid"/>, RDL's <c>KeepTogether</c>
    /// on the detail member) that crosses a page end starts at it when it and the later rows kept so are together not
    /// higher than a page (<c>page-table-keep-details-cross</c>, <c>page-list-tall-keep-member</c>).</item>
    /// <item>A row with a cell kept whole (a cell's textbox with <c>KeepTogether</c>) or holding a placed item kept whole (a
    /// list's block with <c>KeepTogether</c>, <c>page-list-tall-keep-block</c>) starts at the page end its box, as laid out
    /// without page ends, crosses when it is not higher than a page; higher, it splits as any row
    /// (<see cref="KeepsRowWhole"/>). The box decides, not the kept cell's lines: whichever cell is kept, whether its lines
    /// cross or not (<c>page-cell-keep-one</c>, <c>-other</c>, <c>-other-short</c>, <c>-box</c>, <c>-growth</c>); a header
    /// row and a group header row alike (<c>page-cell-keep-header-alone</c>, <c>-group</c>).</item>
    /// </list>
    /// "Not higher than a page" is not higher than a page plus <see cref="KeepAllowance"/> for every one of them; a row that
    /// starts at a page end and passes the next one by no more than that is drawn on its page only, and the row after it
    /// starts at that next page end (<c>page-cell-keep-lines-eleven</c>: measured for kept rows that moved there, not for
    /// unkept rows); a row that starts at a page end does not move.
    /// Under <see cref="GrowthDrift.TenThousandthMillimetre"/> the rows are drawn at their tops as a sum in
    /// single-precision millimetres from the table's top, each row adding its height and 0.0001 mm when its text needs its
    /// designed height or more, and the table pushes what lies under it by the same sum in double precision (the
    /// reference's "Between table rows": <c>drift-table-*</c>, <c>drift-list</c>).
    /// The header rows are not repeated. The table is drawn in one part per page it reaches: the rows that show on that
    /// page, the part's box from the top of the first of them to the bottom of the last, which is where the table's own
    /// background and border and its cells' borders are drawn (<c>page-table-rows</c>: at a split row the outer sides fall
    /// past the body area, <c>page-table-keep-details-cross</c>: the background ends at the last row the page shows).
    /// Each part draws a row that starts on its page at the height the row had before it was split, as the reference draws
    /// it there (<c>page-table-rows</c>: the split row 20 pt high on page 1, 28 on page 2; what lies past the page end is
    /// cut). Returns the table as one fragment, as high as its rows, with its parts. <paramref name="laidOut"/> is the table
    /// as its cells were laid out, which knows their borders (<see cref="CentredBorders.WithCellBorders"/>).
    /// </summary>
    internal static BoxFragment Table(LayoutEnvironment environment, BoxFragment table, Box laidOut, PageEnds ends, double at)
    {
        var rows = new List<(PlacedFragment Group, BoxFragment GroupBox, PlacedFragment Row, BoxFragment Box)>();
        foreach (var group in table.Children)
        {
            if (group.Fragment is BoxFragment { Box.Style.TableDisplay: TableDisplay.RowGroup or TableDisplay.HeaderGroup } groupBox)
            {
                rows.AddRange(groupBox.Children.Where(row => row.Fragment is BoxFragment { Box.Style.TableDisplay: TableDisplay.Row })
                    .Select(row => (group, groupBox, row, (BoxFragment)row.Fragment)));
            }
        }

        if (rows.Count == 0)
        {
            return table;
        }

        var natural = rows.Select(row => row.Box.Size.Height).ToArray();
        bool KeptWithNext(int index) => rows[index].Box.Box.Style.BreakAfter == BreakBetween.Avoid;
        var keptRest = new double[rows.Count + 1];
        for (var index = rows.Count - 1; index >= 0; index--)
        {
            keptRest[index] = keptRest[index + 1] + (rows[index].Box.Box.Style.BreakInside == BreakInside.Avoid ? natural[index] : 0);
        }

        var placed = new List<(double Top, BoxFragment Row)>(rows.Count);
        var tops = new List<double>(rows.Count);
        var heights = new List<Func<int, double>>(rows.Count);
        var cutRows = new List<bool>(rows.Count);
        var before = new List<BoxFragment>(rows.Count);
        var (y, held, heldEnd) = (rows[0].Group.Offset.Y + rows[0].Row.Offset.Y, -1, 0.0);
        var clipsText = environment.Profile.TextClip == TextClip.ContentBox;
        var overhangs = new HashSet<int>();
        // The drift between rows (GrowthDrift.TenThousandthMillimetre): each row adds its height and 0.0001 mm when its
        // text needs its designed height or more. The rows are drawn at their tops as a sum in single-precision
        // millimetres from the top of the first row (or of the last row that moved to a page end); the table's own
        // height, which pushes what lies under it, is the same sum in double precision (y plus extra). Not measured: the
        // page ends are found without the drift (y), as before it, so that it never carries a row across one.
        var drift = environment.Profile.GrowthDrift == GrowthDrift.TenThousandthMillimetre;
        var (origin, sum, extra) = (y, 0f, 0.0);
        for (var index = 0; index < rows.Count; index++)
        {
            var box = rows[index].Box;
            var was = y;
            if (KeptWithNext(index) && !(index > 0 && KeptWithNext(index - 1)))
            {
                var last = index;
                while (last + 1 < rows.Count && KeptWithNext(last + 1))
                {
                    last++;
                }

                if (last + 1 < rows.Count)
                {
                    var together = natural[index..(last + 2)].Sum();
                    if (ends.Crosses(at + y, together))
                    {
                        if (KeepFits(together, ends))
                        {
                            y = ends.EndAfter(at + y) - at;
                        }
                        else if (KeepFits(natural[last + 1], ends))
                        {
                            (held, heldEnd) = (last + 1, ends.EndAfter(at + y));
                        }
                    }
                }
            }

            // The row after a run kept with it moves only to the page end the run crosses (page-cell-keep-header,
            // -header-after: not to the next one, which it crosses after the run was split or moved).
            var crosses = ends.Crosses(at + y, natural[index]) && !ends.IsStart(at + y);
            if (crosses && ((held == index && Math.Abs(ends.EndAfter(at + y) - heldEnd) <= Fitting.TolerancePoints)
                || (box.Box.Style.BreakInside == BreakInside.Avoid && KeepFits(keptRest[index], ends))
                || (KeepsRowWhole(box) && KeepFits(natural[index], ends))))
            {
                y = ends.EndAfter(at + y) - at;
            }

            if (y != was)
            {
                (origin, sum, extra) = (y, 0f, 0.0);
            }

            // The row's lines move at the page ends from the top it is drawn at, so a line moved to a page end is drawn
            // there, whatever drift the table's own top carries.
            var drawnTop = drift ? Drifted(at, origin, sum) : y;
            var (row, byLines, heightOn) = Row(environment, box, ends, at + drawnTop);
            heights.Add(heightOn);
            cutRows.Add(!byLines && LineCrosses(row, ends, at + drawnTop));
            placed.Add((drawnTop, row));
            tops.Add(y);
            before.Add(byLines && row.Size.Height > box.Size.Height ? Stretched(row, box.Size.Height, clipsText) : row);
            if (ends.IsStart(at + y) && Overhangs(row.Size.Height, ends))
            {
                overhangs.Add(index);
                y = ends.EndAfter(at + y) - at;
                (origin, sum, extra) = (y, 0f, 0.0);
            }
            else
            {
                var needs = drift && NeedsDesignedHeight(box);
                sum += (float)((row.Size.Height * MillimetresPerPoint) + (needs ? 0.0001 : 0));
                extra += needs ? PlacedLayout.Drift : 0;
                y += row.Size.Height;
            }
        }

        var top = tops[0];
        var whole = new BoxFragment(table.Box, new Size(table.Size.Width, y + extra), [.. Groups(rows, index => placed[index], 0, rows.Count, 0)], table.Border, table.IsRepeated);
        var parts = new List<(double Top, BoxFragment Part)>();

        // The rows lie in top order and the pages follow each other, so each page starts where the rows of the page before
        // end and touches only the rows it shows (and the first one past it): linear in the rows, not pages × rows.
        var next = 0;
        for (var page = ends.PageOf(at + top); page <= ends.PageOf(Math.Max(at + top, at + y - Fitting.TolerancePoints)); page++)
        {
            var (start, end) = (ends.Start(page) - at, ends.Start(page + 1) - at);
            while (next < rows.Count && tops[next] + placed[next].Row.Size.Height <= start + Fitting.TolerancePoints)
            {
                RowsVisited++;
                next++;
            }

            var (first, last) = (-1, -1);
            for (var index = next; index < rows.Count && tops[index] < end - Fitting.TolerancePoints; index++)
            {
                RowsVisited++;
                if (Shows(tops[index], placed[index].Row.Size.Height, start, end) && !(overhangs.Contains(index) && ends.PageOf(at + tops[index]) != page))
                {
                    (first, last) = (first < 0 ? index : first, index);
                }
            }

            if (first < 0)
            {
                continue;
            }

            var shownPage = page;
            (double Top, BoxFragment Row) Drawn(int index)
            {
                var (from, to) = (ends.PageOf(at + tops[index]), ends.PageOf(Math.Max(at + tops[index], at + tops[index] + placed[index].Row.Size.Height - Fitting.TolerancePoints)));
                if (shownPage != from && cutRows[index])
                {
                    // A row whose line passes a page end without moving (by less than half a thousandth of an inch) is
                    // drawn whole, every line of it, on the page after it (page-cell-keep-header-after: the ten-line
                    // row's last line passes 320 by 0.024, and page 3 draws the row with all its lines, outside the body
                    // area); a row cut only by its box or padding draws there no line (page-cell-keep-box-none). Shown by
                    // that one case: no case has a split row with such a line at a later page end.
                    var whole = placed[index].Row with { };
                    OnlyOnPage.AddOrUpdate(whole, new Bound(shownPage, shownPage, true) { Deep = true });
                    return (placed[index].Top, whole);
                }

                return shownPage == from ? (placed[index].Top, before[index])
                    : shownPage < to && heights[index](shownPage) < placed[index].Row.Size.Height - Fitting.TolerancePoints ? (placed[index].Top, Stretched(placed[index].Row, heights[index](shownPage), clipsText))
                    : placed[index];
            }

            var partTop = Drawn(first).Top;
            var partBottom = Drawn(last).Top + Drawn(last).Row.Size.Height;
            var cut = CentredBorders.WithCellBorders(
                new BoxFragment(laidOut, new Size(table.Size.Width, partBottom - partTop), [.. Groups(rows, Drawn, first, last + 1, partTop)], table.Border, table.IsRepeated), laidOut);
            var part = new BoxFragment(table.Box, cut.Size, cut.Children, cut.Border, cut.IsRepeated);
            OnlyOnPage.AddOrUpdate(part, new Bound(page, page, true));
            parts.Add((partTop, part));
        }

        Parts.AddOrUpdate(whole, parts);
        if (extra > 0)
        {
            PlacedLayout.DriftCarried.AddOrUpdate(whole, new StrongBox<double>(extra));
        }

        return whole;
    }

    /// <summary>The rows the parts of tables touched on this thread (<see cref="Table"/>), for the tests of bounded work.</summary>
    [ThreadStatic]
    internal static long RowsVisited;

    /// <summary>The children the pages of sheets walked on this thread (<see cref="Window"/>), for the tests of bounded
    /// work.</summary>
    [ThreadStatic]
    internal static long ChildrenVisited;

    /// <summary>The parts of a table drawn one per page (<see cref="Table"/>), by its whole fragment.</summary>
    internal static readonly ConditionalWeakTable<BoxFragment, List<(double Top, BoxFragment Part)>> Parts = new();

    /// <summary>The pages a part of an item is drawn on, and on no other (a split row lies in the parts of both pages), and
    /// whether its rows and cells are drawn whole there.</summary>
    private static readonly ConditionalWeakTable<BoxFragment, Bound> OnlyOnPage = new();

    private sealed record Bound(int From, int To, bool Whole)
    {
        /// <summary>True when everything in it is drawn on its pages, every line included, wherever it lies.</summary>
        public bool Deep { get; init; }
    }

    /// <summary>
    /// What each page draws of a growing item that crosses a page end, as far as that page knows it (the reference's "The
    /// page and the body"), which differs only past the cut: a textbox knows the moves of its lines at the page ends down
    /// to the end of the page it is drawn on, so one cut by two page ends or more is drawn on each page at its height so
    /// far (<c>page-tall-text-low</c>: 288.944 pt on page 1, then its final height), and one cut once at its final height
    /// on both (<c>page-tall-text</c>); a rectangle and a table row are drawn on the page they start on at their height
    /// before the lines in them moved at its end (<c>page-rect-cross-consume-false</c>: 120 pt on page 1, 128 on page 2;
    /// <c>page-table-rows</c>), on the pages after at their final height; what a kept item's move adds is known there
    /// (<c>page-image-list-cross</c>: the block is drawn 60 pt high on both pages). Returns the parts of the item, each with the
    /// pages it is drawn on, or none when every page draws it as it is.
    /// </summary>
    /// <param name="fragment">The item as laid out, at its final height.</param>
    /// <param name="ends">The page ends.</param>
    /// <param name="at">The item's top on the sheet.</param>
    /// <param name="heights">The height the item has on each page it reaches, from the first.</param>
    internal static void AsFarAsKnown(BoxFragment fragment, PageEnds ends, double at, IReadOnlyList<double> heights)
    {
        var first = ends.PageOf(at);
        if (heights.All(height => Math.Abs(height - fragment.Size.Height) <= Fitting.TolerancePoints))
        {
            return;
        }

        var parts = new List<(double Top, BoxFragment Part)>();
        for (var index = 0; index < heights.Count; index++)
        {
            var part = new BoxFragment(fragment.Box, new Size(fragment.Size.Width, heights[index]), fragment.Children, fragment.Border, fragment.IsRepeated);
            var last = index == heights.Count - 1 ? int.MaxValue : first + index;
            OnlyOnPage.AddOrUpdate(part, new Bound(first + index, last, false));
            parts.Add((0, part));
        }

        Parts.AddOrUpdate(fragment, parts);
    }

    /// <summary>The rows <paramref name="first"/> to <paramref name="end"/> (exclusive) in their row groups, from
    /// <paramref name="top"/>: each run of rows of one group in one group fragment.</summary>
    private static IEnumerable<PlacedFragment> Groups(
        List<(PlacedFragment Group, BoxFragment GroupBox, PlacedFragment Row, BoxFragment Box)> rows, Func<int, (double Top, BoxFragment Row)> placed, int first, int end, double top)
    {
        var index = first;
        while (index < end)
        {
            var group = rows[index].GroupBox;
            var run = index;
            while (run < end && ReferenceEquals(rows[run].GroupBox, group))
            {
                run++;
            }

            var groupTop = placed(index).Top;
            var groupBottom = placed(run - 1).Top + placed(run - 1).Row.Size.Height;
            yield return new PlacedFragment(new Point(rows[index].Group.Offset.X, groupTop - top),
                new BoxFragment(group.Box, new Size(group.Size.Width, groupBottom - groupTop),
                    [.. Enumerable.Range(index, run - index).Select(at => new PlacedFragment(new Point(rows[at].Row.Offset.X, placed(at).Top - groupTop), placed(at).Row))],
                    group.Border, group.IsRepeated));
            index = run;
        }
    }

    /// <summary>True when a line in a cell of the row at <paramref name="at"/> on the sheet passes the page end below its
    /// top.</summary>
    private static bool LineCrosses(BoxFragment row, PageEnds ends, double at)
    {
        bool Crosses(BoxFragment box, double y) => box.Children.Any(child => child.Fragment switch
        {
            LineFragment line => ends.Crosses(y + child.Offset.Y, line.Size.Height),
            BoxFragment inner => Crosses(inner, y + child.Offset.Y),
            _ => false,
        });
        return Crosses(row, at);
    }

    /// <summary>Millimetres in a point.</summary>
    private const double MillimetresPerPoint = 25.4 / 72;

    /// <summary>The top at which a row is drawn: <paramref name="sum"/> single-precision millimetres below
    /// <paramref name="origin"/>, its place on the sheet to the ten-thousandth of a point, so the rounding of a
    /// single-precision number of millimetres (some hundred-thousandths of a point after a few rows) does not put a line
    /// that moved to a page end on the page before it.</summary>
    private static double Drifted(double at, double origin, float sum) => Math.Round(at + origin + (sum / MillimetresPerPoint), 4) - at;


    /// <summary>True when the text of a cell of the row needs the row's least height (<see cref="BoxStyle.TableHeight"/>)
    /// or more, within <see cref="Fitting.TolerancePoints"/>, so a row of exactly its text counts (<c>drift-table-exact-rows</c>:
    /// rows designed 18.184 holding one line, whose 4 + 14.184 comes out just under 18.184 in floating point): such a row
    /// adds 0.0001 mm to the drift (<see cref="GrowthDrift.TenThousandthMillimetre"/>). A cell that
    /// holds a placed box (a list's block, a textbox without <c>CanGrow</c>, a picture) does not count: the boxes in a
    /// block carry their own drift.</summary>
    private static bool NeedsDesignedHeight(BoxFragment row)
    {
        var least = row.Box.Style.TableHeight?.Points ?? 0;
        return row.Children.Any(cell => cell.Fragment is BoxFragment { Children: var inside } box
            && inside.Count > 0 && inside.All(child => child.Fragment is BoxFragment { Box.Layout: var layout } && layout == LayoutAlgorithmId.Inline)
            && inside.Max(child => child.Offset.Y + child.Fragment.Size.Height) + box.Box.Style.Padding.Bottom.Points >= least - Fitting.TolerancePoints);
    }

    /// <summary>True when a cell of the row is kept whole (<see cref="BoxStyle.BreakInside"/> <see cref="BreakInside.Avoid"/>:
    /// a cell's textbox with <c>KeepTogether</c>) or holds a placed item kept whole (a list's block with
    /// <c>KeepTogether</c>, <c>page-list-tall-keep-block</c>). One kept cell keeps the whole row, whichever it is: a row
    /// moves only whole (<c>page-cell-keep-one</c>, <c>-all</c>, <c>-other</c>).</summary>
    private static bool KeepsRowWhole(BoxFragment row) =>
        row.Children.Any(cell => cell.Fragment is BoxFragment { Children: var inside } cellBox
            && (cellBox.Box.Style.BreakInside == BreakInside.Avoid || inside.Any(child => child.Fragment is BoxFragment { Box: { Layout: var layout } wrapper } && layout == LayoutAlgorithmId.Placed
                && wrapper.Children.OfType<Box>().Any(item => item.Style.BreakInside == BreakInside.Avoid))));

    /// <summary>A row at <paramref name="at"/> on the sheet: each cell's lines moved at the page ends, or its placed items
    /// placed on the sheet, and the row as high as its cells then need, every cell as high as the row.</summary>
    private static (BoxFragment Row, bool ByLines, Func<int, double> HeightOn) Row(LayoutEnvironment environment, BoxFragment row, PageEnds ends, double at)
    {
        var known = new List<(double Base, List<(int Page, double Distance)> Moves)>();
        var least = row.Box.Style.TableHeight?.Points ?? 0;
        var height = row.Size.Height;
        var byLines = false;
        var cells = new List<PlacedFragment>(row.Children.Count);
        foreach (var child in row.Children)
        {
            if (child.Fragment is not BoxFragment cell)
            {
                cells.Add(child);
                continue;
            }

            var own = cell.Children.Select(inside => inside.Offset.Y + inside.Fragment.Size.Height).DefaultIfEmpty(0).Max() + cell.Box.Style.Padding.Bottom.Points;
            var moves = new List<(int Page, double Distance)>();
            var (moved, distance, lines) = Cell(environment, cell, ends, at + child.Offset.Y, moves);
            if (distance > 0)
            {
                known.Add((Math.Max(least, own), moves));
            }

            height = distance > 0 ? Math.Max(height, Math.Max(least, own) + distance) : height;
            byLines |= lines && distance > 0;
            cells.Add(child with { Fragment = moved });
        }

        // On page p the row is as high as the moves of its lines at the ends of the pages before p make it (the moves at
        // its own page's end and later are not known there).
        double HeightOn(int page) => Math.Max(row.Size.Height, known.Select(cell => cell.Base + cell.Moves.Where(move => move.Page < page).Sum(move => move.Distance)).DefaultIfEmpty(0).Max());
        return (Stretched(new BoxFragment(row.Box, row.Size, [.. cells], row.Border, row.IsRepeated), height, environment.Profile.TextClip == TextClip.ContentBox), byLines, HeightOn);
    }

    /// <summary>A row drawn at <paramref name="height"/>, every cell as high; under <see cref="TextClip.ContentBox"/> the
    /// placed box of text that does not grow and the rectangle in a cell as high as their cell
    /// (<see cref="PagePainter.AtCellHeight"/>), so a page after the row's start shows them where the row reaches it
    /// (<c>page-cell-grown</c>: both drawn on page 2 down to the bottom of the row, the text box with its two lines that
    /// moved there).</summary>
    private static BoxFragment Stretched(BoxFragment row, double height, bool clipsText) =>
        new(row.Box, new Size(row.Size.Width, height),
            [.. row.Children.Select(cell => cell.Fragment is BoxFragment box ? cell with { Fragment = AtHeight(new BoxFragment(box.Box, new Size(box.Size.Width, height), box.Children, box.Border, box.IsRepeated), clipsText) } : cell)],
            row.Border, row.IsRepeated);

    private static BoxFragment AtHeight(BoxFragment cell, bool clipsText) => clipsText && cell.Box.Role == SemanticRole.TableCell ? PagePainter.AtCellHeight(cell) : cell;

    /// <summary>A cell at <paramref name="at"/> on the sheet: a placed box in it (the block of a list, the box of a picture)
    /// places its items on the sheet; otherwise its lines move (<see cref="LayoutProfile.PageEndLines"/>). Returns the cell
    /// and how much more room its content takes.</summary>
    private static (BoxFragment Cell, double Moved, bool ByLines) Cell(LayoutEnvironment environment, BoxFragment cell, PageEnds ends, double at, List<(int Page, double Distance)> moves)
    {
        var children = new List<PlacedFragment>(cell.Children.Count);
        var (grown, placedAgain) = (0.0, false);
        foreach (var child in cell.Children)
        {
            if (child.Fragment is BoxFragment { Box: { Layout: var layout, Style.Placement: null } wrapper } placed && layout == LayoutAlgorithmId.Placed)
            {
                var again = PlacedLayout.LaidOnSheet(environment, wrapper, placed.Size.Width, ends, at + child.Offset.Y + grown);
                if (again is { } fragment)
                {
                    children.Add(new PlacedFragment(new Point(child.Offset.X, child.Offset.Y + grown), fragment));
                    grown += fragment.Size.Height - placed.Size.Height;
                    placedAgain = true;
                    continue;
                }
            }

            children.Add(Down(child, grown));
        }

        if (placedAgain)
        {
            return (new BoxFragment(cell.Box, new Size(cell.Size.Width, cell.Size.Height + grown), [.. children], cell.Border, cell.IsRepeated), grown, false);
        }

        if (environment.Profile.PageEndLines != PageEndLines.MovedPastHalfThousandthInch)
        {
            return (cell, 0, false);
        }

        var (lines, distance) = MoveLines(cell, ends, at, moves);
        return (lines, distance, true);
    }

    private static PlacedFragment Down(PlacedFragment child, double by) =>
        by == 0 ? child : child with { Offset = new Point(child.Offset.X, child.Offset.Y + by) };
}

/// <summary>The page ends of a sheet: the first at <paramref name="First"/> below its top, then one every
/// <paramref name="Step"/>.</summary>
internal sealed record PageEnds(double First, double Step)
{
    /// <summary>True inside a list's block laid out on the sheet (<see cref="PlacedLayout.LaidOnSheet"/>): a textbox there
    /// grows by the moves of its lines at the page ends, but that growth reaches neither its rectangle nor the block nor
    /// what lies under the list (<c>page-cell-keep-list-none</c>: the textbox grows to 60.368, the rectangle ends at
    /// 176.552 and the block at 180 as without a page end); a kept item's move there does reach them
    /// (<c>page-cell-keep-list</c>).</summary>
    public bool LinesMoveAlone { get; init; }

    /// <summary>The top of page <paramref name="page"/> (from 0) on the sheet: 0, then the page ends.</summary>
    public double Start(int page) => page == 0 ? 0 : First + ((page - 1) * Step);

    /// <summary>The first page end below <paramref name="y"/>; the next one when <paramref name="y"/> is a page end.</summary>
    public double EndAfter(double y) =>
        y < First - Fitting.TolerancePoints ? First : First + ((Math.Floor(((y - First) / Step) + 1e-9) + 1) * Step);

    /// <summary>True when <paramref name="y"/> is the top of a page: moving what starts there to the next page end gains
    /// nothing, so it stays (<c>page-cell-keep-limit-028</c>: a kept row 160.028 high right under another stays at the top
    /// of its page).</summary>
    public bool IsStart(double y) => Math.Abs(Start(PageOf(y)) - y) <= Fitting.TolerancePoints;

    /// <summary>The page (from 0) that holds <paramref name="y"/>; a page end starts the page after it.</summary>
    public int PageOf(double y) =>
        y < First - Fitting.TolerancePoints ? 0 : 1 + (int)Math.Floor(((y - First) / Step) + 1e-9);

    /// <summary>True when a part from <paramref name="top"/>, <paramref name="height"/> high, reaches past the page end
    /// below its top.</summary>
    public bool Crosses(double top, double height) => top + height > EndAfter(top) + Fitting.TolerancePoints;

    /// <summary>The number of pages a sheet <paramref name="height"/> high takes: the smallest whose last end holds it.
    /// The drift of table rows is not in that height (<see cref="PlacedLayout.DriftCarried"/>), nor the overhang of a kept
    /// item drawn on its own page only.</summary>
    public int PagesFor(double height) =>
        height <= First + Fitting.TolerancePoints ? 1 : 1 + (int)Math.Ceiling(((height - First) / Step) - 1e-9);
}

/// <summary>A placed box laid out as one sheet: its fragments as drawn, on the sheet, its width, its page ends and the
/// number of its pages.</summary>
internal sealed record PlacedSheet(Box Box, ValueList<PlacedFragment> Painted, double Width, PageEnds Ends, int Pages);

/// <summary>Where a placed box laid out as one sheet goes on: the page to show next (<see cref="PlacedPages"/>).</summary>
internal sealed record PlacedBreakToken(int Page) : BreakToken
{
    /// <summary>The sheet, laid out once on the first page.</summary>
    internal PlacedSheet? Sheet { get; init; }
}
