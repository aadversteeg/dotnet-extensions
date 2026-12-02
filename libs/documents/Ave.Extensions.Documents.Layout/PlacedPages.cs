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

    /// <summary>The sheet of a placed box: its children placed over the page ends, as drawn, and the number of pages.</summary>
    internal static PlacedSheet Sheet(Box box, PlacedLayout.Laid laid, double width, PageEnds ends)
    {
        var pages = ends.PagesFor(laid.Height);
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
    /// line reaches 0.5 pt above the page end).</summary>
    private static IEnumerable<PlacedFragment> Window(ValueList<PlacedFragment> children, double y, PageEnds ends, int page, bool placed)
    {
        var (top, bottom) = (ends.Start(page), ends.Start(page + 1));
        bool? last = null;
        foreach (var index in placed ? Enumerable.Range(0, children.Count) : Pages.Of(children, y, ends).On(page))
        {
            var child = children[index];
            var at = y + child.Offset.Y;
            switch (child.Fragment)
            {
                case LineFragment:
                    if (at >= top - Fitting.TolerancePoints && at < bottom - Fitting.TolerancePoints)
                    {
                        yield return child;
                    }

                    break;
                case BoxFragment box:
                    last = Shows(at, box.Size.Height, top, bottom);
                    if (last == true)
                    {
                        yield return child with { Fragment = box with { Children = [.. Window(box.Children, at, ends, page, box.Box.Layout == LayoutAlgorithmId.Placed)] } };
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
    /// page (a table's rows and grid lines, a paragraph's lines): each child is listed under every page from the one that
    /// holds its top to the one that holds its bottom, in the children's own order, the drawing order. The lists cost one
    /// entry per child and page it reaches, as drawing them does. The children of a placed box are few, and a child's
    /// border lines follow it: they are walked whole. Made once per list of children and kept with it.
    /// </summary>
    private sealed class Pages
    {
        private static readonly ConditionalWeakTable<PlacedFragment[], Pages> Made = new();
        private readonly Dictionary<int, List<int>> _onPage = [];
        private readonly double _y;

        private Pages(double y) => _y = y;

        public static Pages Of(ValueList<PlacedFragment> children, double y, PageEnds ends)
        {
            var items = System.Runtime.InteropServices.ImmutableCollectionsMarshal.AsArray(children.Items)!;
            if (Made.TryGetValue(items, out var made) && made._y == y)
            {
                return made;
            }

            var pages = new Pages(y);
            for (var index = 0; index < items.Length; index++)
            {
                var top = y + items[index].Offset.Y;
                var height = items[index].Fragment is LineFragment ? 0 : items[index].Fragment.Size.Height;
                var last = ends.PageOf(Math.Max(top, top + height - Fitting.TolerancePoints));
                for (var page = ends.PageOf(top); page <= last; page++)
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
    internal static (BoxFragment Box, double Moved) MoveLines(BoxFragment box, PageEnds ends, double at)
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
                    }
                }

                lines.Add(Down(line, moved - before));
            }

            children.Add(new PlacedFragment(new Point(child.Offset.X, child.Offset.Y + before),
                new BoxFragment(paragraph.Box, new Size(paragraph.Size.Width, paragraph.Size.Height + moved - before), [.. lines], paragraph.Border, paragraph.IsRepeated)));
        }

        return moved == 0 ? (box, 0) : (new BoxFragment(box.Box, new Size(box.Size.Width, box.Size.Height + moved), [.. children], box.Border, box.IsRepeated), moved);
    }

    private static PlacedFragment Down(PlacedFragment child, double by) =>
        by == 0 ? child : child with { Offset = new Point(child.Offset.X, child.Offset.Y + by) };
}

/// <summary>The page ends of a sheet: the first at <paramref name="First"/> below its top, then one every
/// <paramref name="Step"/>.</summary>
internal sealed record PageEnds(double First, double Step)
{
    /// <summary>The top of page <paramref name="page"/> (from 0) on the sheet: 0, then the page ends.</summary>
    public double Start(int page) => page == 0 ? 0 : First + ((page - 1) * Step);

    /// <summary>The first page end below <paramref name="y"/>; the next one when <paramref name="y"/> is a page end.</summary>
    public double EndAfter(double y) =>
        y < First - Fitting.TolerancePoints ? First : First + ((Math.Floor(((y - First) / Step) + 1e-9) + 1) * Step);

    /// <summary>The page (from 0) that holds <paramref name="y"/>; a page end starts the page after it.</summary>
    public int PageOf(double y) =>
        y < First - Fitting.TolerancePoints ? 0 : 1 + (int)Math.Floor(((y - First) / Step) + 1e-9);

    /// <summary>True when a part from <paramref name="top"/>, <paramref name="height"/> high, reaches past the page end
    /// below its top.</summary>
    public bool Crosses(double top, double height) => top + height > EndAfter(top) + Fitting.TolerancePoints;

    /// <summary>The number of pages a sheet <paramref name="height"/> high takes: the smallest whose last end holds it.</summary>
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
