using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Ave.Extensions.Documents.Core;
using Ave.Extensions.Documents.DocumentModel;
using Ave.Extensions.ErrorPaths;
using Ave.Extensions.Functional;

namespace Ave.Extensions.Documents.Layout;

/// <summary>
/// The Placed algorithm: items at fixed places that push each other down when they grow, as report definitions place them
/// (the reference's "How the reference places things": "Growing and pushing", "Rectangles and
/// <c>ConsumeContainerWhitespace</c>", "Drawing order"). Each child is a box with a <see cref="BoxStyle.Placement"/>: its
/// designed place and size in this box's content box. Each child is laid out by its own algorithm at the width of its
/// place (a placed child, a rectangle, by this algorithm again), and placed by THE RULE FOR PUSHING
/// (<see cref="Place"/>). The box never breaks: a box taller than the room it has moves to the next page, and at the top
/// of a page it is refused (<c>Documents.Layout.DoesNotFit</c>, <see cref="LayoutResult.NothingFits"/>), as a box that
/// cannot break is, whatever the profile's <see cref="MonolithicOverflow"/>.
/// </summary>
/// <remarks>
/// <para>The height of the box: a placed box that is a child of another (it has a placement) by THE RULE FOR A PLACED
/// CONTAINER (<see cref="ContainerHeight"/>); one without a placement (the root of a body) is as high as its content needs:
/// its top padding and border, the lowest new bottom of its children (0 without children), its bottom padding and border.
/// It is as wide as the width it is given.</para>
/// <para>The children are drawn by <see cref="Placement.Order"/>, then by their designed top, then by their designed left,
/// never in the order of the model (the reference's "Drawing order": <c>overlap-order</c>, <c>overlap-kinds</c>). Not
/// measured, the engine's choice: the designed top and left decide, not the places after pushing; an order of 0 is drawn
/// as an item without a <c>ZIndex</c>, and a negative order before it (the reference tried neither 0 nor negative values,
/// and refuses a negative <c>ZIndex</c> in the definition; the model takes any order). Each
/// child's centred border (<see cref="BorderPlacement.CentredCutByContainer"/>, <see cref="CentredBorders"/>) right after
/// the child, so a box draws its fill, its content, then its border, and a placed child its fill, its children, then its
/// border (<c>border-solid</c>).</para>
/// <para>Internal in this version: boxes name it by its id (<see cref="LayoutAlgorithmId.Placed"/>), and the engine's
/// table of algorithms holds it (<see cref="LayoutEnvironment.Create"/>).</para>
/// <para>Bounded work: each child is laid out once; the pushing sorts the children by their designed tops and keeps the
/// children above the next one in a heap ordered by their designed bottoms, so it is O(n log n) in the children.</para>
/// </remarks>
internal static class PlacedLayout
{
    /// <summary>The Placed algorithm; see <see cref="LayoutAlgorithm"/> for the contract.</summary>
    /// <param name="environment">The fonts, algorithms and current page.</param>
    /// <param name="box">A box whose children are boxes with a placement each.</param>
    /// <param name="space">The space on the current page; a placed child gets unlimited height.</param>
    /// <param name="incoming">Null: a placed box never breaks.</param>
    /// <returns>The fragment, NoRoom, or an error.</returns>
    internal static Result<LayoutResult, Error> Layout(LayoutEnvironment environment, Box box, ConstraintSpace space, BreakToken? incoming)
    {
        var sheets = box.Style.Placement is null && environment.Profile.PlacedOverflow == PlacedOverflow.SheetCutIntoPages && double.IsFinite(space.AvailableHeight);
        if (sheets && incoming is PlacedBreakToken { Sheet: { } laid } token && ReferenceEquals(laid.Box, box) && token.Page > 0 && token.Page < laid.Pages)
        {
            return PlacedPages.Page(laid, token.Page);
        }

        if (incoming is not null)
        {
            return Result<LayoutResult, Error>.Failure(LayoutErrors.InvalidBreakToken(box, incoming, sheets ? "it is not a page of this box's sheet" : "a placed box never breaks in this version"));
        }

        if (sheets)
        {
            var step = space.FragmentainerBlockSize > 0 ? space.FragmentainerBlockSize : space.AvailableHeight;
            if (!(space.AvailableHeight > Fitting.TolerancePoints) || !(step > Fitting.TolerancePoints))
            {
                return LayoutResult.NothingFits(box, space);
            }

            var ends = new PageEnds(space.AvailableHeight, step);
            return LayChildren(environment, box, space.AvailableWidth, ends, 0).OnSuccessBind(laid => PlacedPages.Page(PlacedPages.Sheet(box, laid, space.AvailableWidth, ends), 0));
        }

        return LayChildren(environment, box, space.AvailableWidth, null, 0).OnSuccessBind(laid =>
        {
            if (!Fitting.Fits(laid.Height, space.AvailableHeight))
            {
                return LayoutResult.NothingFits(box, space);
            }

            // The box of the container that cuts its children's centred borders: this box; the root's reaches down to the
            // end of the room it has, as a body's reaches to the end of the page area (border-solid: its bottom edge does
            // not show on one page).
            var cutHeight = box.Style.Placement is null && double.IsFinite(space.AvailableHeight) ? Math.Max(laid.Height, space.AvailableHeight) : laid.Height;
            var size = new Size(space.AvailableWidth, laid.Height);
            var painted = Painted(laid.Items, laid.Origin, new Rect(new Point(0, 0), new Size(space.AvailableWidth, cutHeight)));
            return box.Style.Placement is null
                ? LayoutResult.Place(new BoxFragment(box, size, [.. painted, .. OwnBorder(box, new Rect(new Point(0, 0), new Size(space.AvailableWidth, cutHeight)))]), null)
                : LayoutResult.Place(new BoxFragment(box, size, [.. painted], box.Style.Border), null);
        });
    }

    /// <summary>
    /// The content of a page header or footer cut at its edge (<see cref="PageAreaOverflow.CutAtAreaEdge"/>): a placed box
    /// without a placement whose children are placed by the rules of one page, without page ends and without a limit on
    /// their height, in a fragment as large as the area, whatever they need. The box's own centred border and its
    /// children's are cut by the area, as a body's are by the body area; what passes the area is drawn and clipped by the
    /// page (<see cref="PagePainter"/>). An item whose top, after the pushing, does not lie more than
    /// <see cref="PlacedPages.KeepAllowance"/> above the area's bottom is left out (the reference's "Page header and
    /// footer": in an area of 40 an item pushed to 39.97 is drawn, cut at 40, one pushed to 39.9725, 40 or 48.552 is not,
    /// header and footer alike: <c>page-hf-push</c>, <c>-partial</c>, <c>-edge</c>, <c>-at</c>, <c>-to-*</c>).
    /// </summary>
    /// <param name="environment">The fonts, algorithms and current page.</param>
    /// <param name="box">The area's content.</param>
    /// <param name="area">The size of the area.</param>
    /// <returns>The fragment, or an error.</returns>
    internal static Result<BoxFragment, Error> InArea(LayoutEnvironment environment, Box box, Size area) =>
        LayChildren(environment, box, area.Width, null, 0).OnSuccessMap(laid =>
        {
            var rect = new Rect(new Point(0, 0), area);
            var shown = laid.Items.Where(item => laid.Origin.Y + item.Top < area.Height - PlacedPages.KeepAllowance).ToList();
            return new BoxFragment(box, area, [.. Painted(shown, laid.Origin, rect), .. OwnBorder(box, rect)]);
        });

    /// <summary>The children of a placed box placed (on one sheet over the page ends <paramref name="ends"/>, the box's top
    /// at <paramref name="top"/> on that sheet, when they are given), and its height.</summary>
    private static Result<Laid, Error> LayChildren(LayoutEnvironment environment, Box box, double width, PageEnds? ends, double top)
    {
        // A centred border takes no room (a body's, cut by its own box; a child's is taken off before it is laid out).
        var style = box.Style.BorderPlacement == BorderPlacement.CentredCutByContainer ? box.Style with { Border = default } : box.Style;
        var origin = new Point(style.Padding.Left.Points + style.Border.Widths.Left.Points, style.Padding.Top.Points + style.Border.Widths.Top.Points);
        var bottomInset = SlicedBox.BottomInset(style);
        return Children(box).OnSuccessBind(children => Place(environment, children, ends, top + origin.Y).OnSuccessMap(items =>
        {
            double HeightOf(IReadOnlyList<Item> placed)
            {
                var lowest = placed.Count == 0 ? 0 : placed.Max(item => item.NewBottom);
                return style.Placement is { } own
                    ? ContainerHeight(own.Height.Points, style.PlacedGrowth, placed, origin.Y + bottomInset)
                    : origin.Y + Math.Max(0, lowest) + bottomInset;
            }

            // The drift of table rows its height carries (DriftCarried): the same height without it.
            var height = HeightOf(items);
            var carried = items.Any(item => item.Carried > 0 || item.Overhang > 0)
                ? height - HeightOf([.. items.Select(item => item with { NewBottom = item.NewBottom - item.Carried - item.Overhang })])
                : 0;
            return new Laid(items, origin, height, Math.Max(0, carried));
        }));
    }

    /// <summary>The placed children as drawn, by <see cref="Placement.Order"/>, designed top, designed left and the model's
    /// order, each with its centred border cut by <paramref name="container"/> right after it.</summary>
    internal static List<PlacedFragment> Painted(IReadOnlyList<Item> items, Point origin, Rect container)
    {
        var painted = new List<PlacedFragment>(items.Count);
        foreach (var item in items.Where(item => item.Fragment is not null)
                     .OrderBy(item => item.Placement.Order).ThenBy(item => item.Placement.Top.Points).ThenBy(item => item.Placement.Left.Points).ThenBy(item => item.Index))
        {
            var at = origin + new Point(item.Placement.Left.Points, item.Top);
            IEnumerable<(double Top, BoxFragment Part)> parts = PlacedPages.Parts.TryGetValue(item.Fragment!, out var pages) ? pages : [(0, item.Fragment!)];
            foreach (var (top, part) in parts)
            {
                var partAt = at + new Point(0, top);
                painted.Add(new PlacedFragment(partAt, part));
                if (item.Child.Style.BorderPlacement == BorderPlacement.CentredCutByContainer)
                {
                    painted.AddRange(CentredBorders.Lines(item.Child.Style.Border, new Rect(partAt, part.Size), container));
                }
            }
        }

        return painted;
    }

    /// <summary>The centred border of a placed box without a placement, cut by its own box (<paramref name="area"/>): a body's
    /// border on the page area (the reference's <c>border-body</c>: four lines 0.5 pt wide, 0.25 pt inside its edges).</summary>
    internal static IEnumerable<PlacedFragment> OwnBorder(Box box, Rect area) =>
        box.Style.BorderPlacement == BorderPlacement.CentredCutByContainer ? CentredBorders.Lines(box.Style.Border, area, area) : [];

    /// <summary>The intrinsic widths of a placed box: both the right edge of its rightmost child's place, plus its
    /// horizontal padding and border.</summary>
    /// <param name="environment">Not used.</param>
    /// <param name="box">The placed box.</param>
    /// <returns>The widths, or an error for a child without a placement.</returns>
    internal static Result<IntrinsicWidths, Error> Measure(LayoutEnvironment environment, Box box) =>
        Children(box).OnSuccessMap(children =>
        {
            var width = children.Count == 0 ? 0 : children.Max(child => child.Style.Placement!.Left.Points + child.Style.Placement.Width.Points);
            var outer = width + SlicedBox.HorizontalInsets(box.Style);
            return new IntrinsicWidths(outer, outer);
        });

    /// <summary>
    /// THE RULE FOR A PLACED CONTAINER, the reference's rule for a rectangle (cases <c>layout-rect-*</c>, <c>table-list</c>,
    /// <c>table-in-rectangle</c>): let d be how far the lowest bottom of the children moved, their lowest new bottom less their
    /// lowest designed bottom (a child of <see cref="PlacedHiding.NoHeight"/> counts at its top for the first and with its
    /// designed bottom for the second; 0 without children). Under <see cref="PlacedGrowth.GrowsWithChildren"/> the box's
    /// bottom moves by d (<c>ConsumeContainerWhitespace</c> false); under <see cref="PlacedGrowth.FillsFreeSpace"/> its new
    /// bottom is the lower of its designed bottom, moved by d when d is negative, and the lowest new bottom of its children
    /// with the box's bottom padding and border (<c>ConsumeContainerWhitespace</c> true). Never less than 0.
    /// </summary>
    /// <param name="designed">The designed height, <see cref="Placement.Height"/>.</param>
    /// <param name="growth">How the box grows.</param>
    /// <param name="items">The children as placed, in the content box.</param>
    /// <param name="insets">The top inset of the content box plus the bottom padding and border.</param>
    /// <returns>The box's height.</returns>
    internal static double ContainerHeight(double designed, PlacedGrowth growth, IReadOnlyList<Item> items, double insets)
    {
        if (items.Count == 0)
        {
            return designed;
        }

        var lowestNew = items.Max(item => item.NewBottom);
        var moved = lowestNew - items.Max(item => item.DesignedBottom);
        var height = growth == PlacedGrowth.GrowsWithChildren
            ? designed + moved
            : Math.Max(designed + Math.Min(0, moved), lowestNew + insets);
        return Math.Max(0, height);
    }

    /// <summary>
    /// THE RULE FOR PUSHING, the reference's (cases <c>layout-push-*</c>, <c>layout-hidden-*</c>, <c>overlap-push</c>; its
    /// <c>verify.py</c> checks every item of every layout case against it): an item is above another when its designed
    /// bottom is not below the other's designed top, wherever it lies across; an item's top is its designed top plus the
    /// lowest new bottom of the items above it less their lowest designed bottom; with none above it stays. So moves add up
    /// along a chain, an item that does not grow and ends lower takes the growth up, and an item can move up. The items are
    /// taken by their designed tops, then by their designed lefts, then in the model's order, and an item of no height is
    /// above an item that starts at its top only when it comes first so (<c>layout-zero-height</c>: left of it, or at the
    /// same left and before it in the model; one right of it, or after it at the same left, is not above it).
    /// <list type="bullet">
    /// <item>A shown child is as high as its <see cref="Placement.Height"/>, or as its content where it is higher and the
    /// child <see cref="Placement.Grows"/>; a placed child takes the height of THE RULE FOR A PLACED CONTAINER, and a table
    /// (a child laid out by <see cref="LayoutAlgorithmId.Tracks"/>) the height of the rows it prints, lower than its
    /// designed height too (the reference's "Tables": its <c>Height</c> plays no part; <c>table-repeat-0</c>: the item under
    /// a table without data rows moves up by the detail row's 20 pt). Content higher
    /// than a child that does not grow is laid out as it comes; nothing moves for it (<c>layout-push-no-grow</c>). LIMIT: it is
    /// drawn below the child's box, unclipped, over what lies there and past the page area if it reaches that far (the cut
    /// of such text is not built).</item>
    /// <item><see cref="PlacedHiding.KeepsBox"/>: nothing is laid out or drawn; the child keeps its designed height at the top
    /// the rule gives it.</item>
    /// <item><see cref="PlacedHiding.NoHeight"/>: nothing is laid out or drawn; its new bottom is the top the rule gives it,
    /// its designed bottom counts in full.</item>
    /// </list>
    /// </summary>
    private static Result<IReadOnlyList<Item>, Error> Place(LayoutEnvironment environment, IReadOnlyList<Box> children, PageEnds? ends, double offset)
    {
        var items = new Item[children.Count];
        var waiting = new PriorityQueue<int, (double Bottom, int Order)>();
        var (any, lowestNew, lowestDesigned) = (false, double.NegativeInfinity, double.NegativeInfinity);
        var lowestPlain = double.NegativeInfinity;
        // By designed top, then left, then the model's order: an item of no height is above the items at its top that come
        // after it so, and only those (measured, layout-zero-height).
        var order = Enumerable.Range(0, children.Count)
            .OrderBy(i => children[i].Style.Placement!.Top.Points).ThenBy(i => children[i].Style.Placement!.Left.Points).ThenBy(i => i).ToArray();
        for (var rank = 0; rank < order.Length; rank++)
        {
            var index = order[rank];
            var child = children[index];
            var placement = child.Style.Placement!;
            var designedTop = placement.Top.Points;
            while (waiting.TryPeek(out var above, out var key) && Fitting.Fits(key.Bottom, designedTop))
            {
                waiting.Dequeue();
                (any, lowestNew, lowestDesigned) = (true, Math.Max(lowestNew, items[above].NewBottom), Math.Max(lowestDesigned, items[above].DesignedBottom));
                lowestPlain = Math.Max(lowestPlain, items[above].NewBottom - items[above].Carried);
            }

            var top = any ? designedTop + (lowestNew - lowestDesigned) : designedTop;
            // The drift of table rows that the items above carry into this top (DriftCarried).
            var carriedTop = any ? Math.Max(0, lowestNew - lowestPlain) : 0;
            var designedBottom = designedTop + placement.Height.Points;
            if (placement.Hiding != PlacedHiding.Shown)
            {
                var kept = placement.Hiding == PlacedHiding.KeepsBox ? placement.Height.Points : 0;
                items[index] = new Item(child, placement, index, top, top + kept, designedBottom, null) { Carried = carriedTop };
            }
            else
            {
                var laid = LayOutAt(environment, child, placement, ends, offset, top);
                if (laid.IsFailure)
                {
                    return Result<IReadOnlyList<Item>, Error>.Failure(laid.Error);
                }

                // In a list's block the growth of a textbox by the moves of its lines stays in the textbox
                // (PageEnds.LinesMoveAlone).
                var alone = ends is { LinesMoveAlone: true } && MovedAlone.TryGetValue(laid.Value.Fragment, out var distance) ? distance.Value : 0;
                var own = DriftCarried.TryGetValue(laid.Value.Fragment, out var drift) ? drift.Value : 0;
                items[index] = new Item(child, placement, index, laid.Value.Top, laid.Value.Top + laid.Value.Fragment.Size.Height - alone, designedBottom, laid.Value.Fragment)
                {
                    Carried = (laid.Value.Top > top + Fitting.TolerancePoints ? 0 : carriedTop) + own,
                    Overhang = Overhang.TryGetValue(laid.Value.Fragment, out var over) ? over.Value : 0,
                };
            }

            waiting.Enqueue(index, (designedBottom, rank));
        }

        return Result<IReadOnlyList<Item>, Error>.Success(items);
    }

    /// <summary>One shown child at the top <see cref="Place"/> gives it, on one sheet over the page ends when they are given:
    /// a child kept whole (<see cref="BreakInside.Avoid"/>) and an image start at the page end they cross when they are, as
    /// they would be without page ends, not higher than a page plus <see cref="PlacedPages.KeepAllowance"/>
    /// (<see cref="PlacedOverflow.SheetCutIntoPages"/>); one that moved so and passes the next page end by that allowance is
    /// drawn on its own page only (<c>page-keep-limit-rect-028</c>).</summary>
    private static Result<(double Top, BoxFragment Fragment), Error> LayOutAt(LayoutEnvironment environment, Box child, Placement placement, PageEnds? ends, double offset, double top)
    {
        var moved = false;
        if (ends is not null && (child.Style.BreakInside == BreakInside.Avoid || child.Layout == LayoutAlgorithmId.Image))
        {
            var natural = LayOut(environment, child, placement, null, 0);
            if (natural.IsFailure)
            {
                return Result<(double, BoxFragment), Error>.Failure(natural.Error);
            }

            var height = natural.Value.Size.Height;
            if (PlacedPages.KeepFits(height, ends) && ends.Crosses(offset + top, height) && !ends.IsStart(offset + top))
            {
                (top, moved) = (ends.EndAfter(offset + top) - offset, true);
            }
        }

        return LayOut(environment, child, placement, ends, offset + top).OnSuccessMap(fragment =>
        {
            if (moved && PlacedPages.Overhangs(fragment.Size.Height, ends!) && !PlacedPages.Parts.TryGetValue(fragment, out _))
            {
                PlacedPages.OnPageOnly(fragment, ends!.PageOf(offset + top));
                Overhang.AddOrUpdate(fragment, new StrongBox<double>(fragment.Size.Height - ends.Step));
            }

            return (top, fragment);
        });
    }

    /// <summary>One shown child at the width of its place, with unlimited height, without its centred border (which takes no
    /// room), at the height of <see cref="Place"/>: its fragment names the child as the model has it. On a sheet over page
    /// ends (<paramref name="ends"/>, the child's top at <paramref name="at"/> on it) a placed child places its own children
    /// on that sheet, and the lines of any other child move at the page ends by <see cref="LayoutProfile.PageEndLines"/>.</summary>
    private static Result<BoxFragment, Error> LayOut(LayoutEnvironment environment, Box child, Placement placement, PageEnds? ends, double at)
    {
        var unbordered = CentredBorders.WithoutBorder(child);
        var space = new ConstraintSpace(placement.Width.Points, double.PositiveInfinity, false, true);
        var result = ends is not null && child.Layout == LayoutAlgorithmId.Placed
            ? LayChildren(environment, unbordered, placement.Width.Points, ends, at).OnSuccessBind(laid =>
            {
                var container = new Rect(new Point(0, 0), new Size(placement.Width.Points, laid.Height));
                var inner = new BoxFragment(unbordered, new Size(placement.Width.Points, laid.Height), [.. Painted(laid.Items, laid.Origin, container)], unbordered.Style.Border);
                if (laid.Carried > 0)
                {
                    DriftCarried.AddOrUpdate(inner, new StrongBox<double>(laid.Carried));
                }

                return LayoutResult.Place(inner, null);
            })
            : environment.Layout(unbordered, space, null);
        return result.OnSuccessBind(result =>
        {
            if (result is not LayoutResult.Placed { Continuation: null } placed)
            {
                return Result<BoxFragment, Error>.Failure(LayoutErrors.InvalidContent(child, "a child of a placed box cannot hold a page break."));
            }

            var fragment = placed.Fragment;
            var height = child.Layout == LayoutAlgorithmId.Placed || child.Layout == LayoutAlgorithmId.Tracks ? fragment.Size.Height
                : placement.Grows ? Grown(environment.Profile.GrowthDrift, placement.Height.Points, fragment.Size.Height)
                : placement.Height.Points;
            var moves = new List<(int Page, double Distance)>();
            if (ends is not null && environment.Profile.PageEndLines == PageEndLines.MovedPastHalfThousandthInch
                && child.Layout != LayoutAlgorithmId.Placed && child.Layout != LayoutAlgorithmId.Tracks)
            {
                var (moved, distance) = PlacedPages.MoveLines(fragment, ends, at, moves);
                fragment = moved;
                height += placement.Grows ? distance : 0;
            }

            var laid = new BoxFragment(child, new Size(fragment.Size.Width, height), fragment.Children, fragment.Border, fragment.IsRepeated);
            if (DriftCarried.TryGetValue(fragment, out var carried))
            {
                DriftCarried.AddOrUpdate(laid, carried);
            }
            if (ends is { LinesMoveAlone: true } && placement.Grows && moves.Count > 0)
            {
                MovedAlone.AddOrUpdate(laid, new StrongBox<double>(moves.Sum(move => move.Distance)));
            }
            if (ends is null)
            {
                return Result<BoxFragment, Error>.Success(laid);
            }

            if (child.Layout == LayoutAlgorithmId.Tracks)
            {
                return Result<BoxFragment, Error>.Success(PlacedPages.Table(environment, laid, fragment.Box, ends, at));
            }

            // What each page draws of it (PlacedPages.AsFarAsKnown): a growing textbox its height so far, a rectangle that
            // crosses a page end its height without the moves of lines on the page it starts on.
            var pages = ends.PageOf(Math.Max(at, at + height - Fitting.TolerancePoints)) - ends.PageOf(at) + 1;
            if (pages > 1 && placement.Grows && moves.Count > 0)
            {
                var first = ends.PageOf(at);
                PlacedPages.AsFarAsKnown(laid, ends, at, [.. Enumerable.Range(first, pages).Select(page => height - moves.Where(move => move.Page > page).Sum(move => move.Distance))]);
            }
            else if (pages > 1 && child.Layout == LayoutAlgorithmId.Placed && environment.Profile.PageEndLines == PageEndLines.MovedPastHalfThousandthInch)
            {
                // Its children placed on the sheet as before, their lines not moved: what is not known yet on that page.
                var natural = LayOut(environment with { Profile = environment.Profile with { PageEndLines = PageEndLines.Cut } }, child, placement, ends, at);
                if (natural.IsFailure)
                {
                    return natural;
                }

                PlacedPages.AsFarAsKnown(laid, ends, at, [natural.Value.Size.Height, .. Enumerable.Repeat(height, pages - 1)]);
            }

            return Result<BoxFragment, Error>.Success(laid);
        });
    }

    /// <summary>A placed box without a placement (the block in a list's cell) laid out again on a sheet over page ends, its
    /// top at <paramref name="at"/>; null when it fails (its first layout succeeded, so it keeps that one).</summary>
    internal static BoxFragment? LaidOnSheet(LayoutEnvironment environment, Box box, double width, PageEnds ends, double at)
    {
        var laid = LayChildren(environment, box, width, ends with { LinesMoveAlone = true }, at);
        if (laid.IsFailure)
        {
            return null;
        }

        var container = new Rect(new Point(0, 0), new Size(width, laid.Value.Height));
        return new BoxFragment(box, new Size(width, laid.Value.Height), [.. Painted(laid.Value.Items, laid.Value.Origin, container)], box.Style.Border);
    }

    /// <summary>The drift of table rows (<see cref="GrowthDrift.TenThousandthMillimetre"/>) a fragment's height carries: its
    /// own rows' (<see cref="PlacedPages.Table"/>) and what the items above it pushed into it. It pushes what lies under it,
    /// but the pages of a sheet are counted without it, as its row moves are found without it (a table of 104 rows that
    /// need their height on pages of 8 rows prints on 13 pages). Not measured: its lines move from the drawn, drifted top
    /// of each row, so in rows that fill their pages exactly the drift carries a line past a page end after about 128
    /// grown rows, and the report gets a page more.</summary>
    internal static readonly ConditionalWeakTable<BoxFragment, StrongBox<double>> DriftCarried = new();

    /// <summary>How far a kept item that moved to a page end passes the next one (<see cref="PlacedPages.Overhangs"/>, up to
    /// <see cref="PlacedPages.KeepAllowance"/>): drawn on its own page only, it ends the sheet at that page end, so as the
    /// last item it adds no page (a kept textbox of three lines, 46.552 pt and its drift, on a page of 46.552).</summary>
    private static readonly ConditionalWeakTable<BoxFragment, StrongBox<double>> Overhang = new();

    /// <summary>How much a textbox in a list's block grew by the moves of its lines at page ends, which does not reach its
    /// container (<see cref="PageEnds.LinesMoveAlone"/>).</summary>
    private static readonly ConditionalWeakTable<BoxFragment, StrongBox<double>> MovedAlone = new();

    /// <summary>The drift, <see cref="GrowthDrift.TenThousandthMillimetre"/>: 0.0001 mm in points.</summary>
    internal const double Drift = 0.0001 * 72 / 25.4;

    /// <summary>The height of a child that grows: its designed height, or its content where that is higher; under
    /// <see cref="GrowthDrift.TenThousandthMillimetre"/> a content that needs its designed height or more is
    /// <see cref="Drift"/> higher (the reference's drift: <c>drift-*</c>; <c>drift-tall</c>, a box higher than its text, adds
    /// nothing).</summary>
    internal static double Grown(GrowthDrift drift, double designed, double content) =>
        content < designed - Fitting.TolerancePoints ? designed
        : drift == GrowthDrift.TenThousandthMillimetre ? content + Drift
        : Math.Max(designed, content);

    /// <summary>The children of a placed box, each a box with a placement; an error otherwise (a model
    /// <see cref="ModelCheck"/> refuses before layout; this keeps the algorithm safe when it is called directly).</summary>
    private static Result<IReadOnlyList<Box>, Error> Children(Box box)
    {
        var children = new List<Box>(box.Children.Count);
        foreach (var child in box.Children)
        {
            if (child is not Box { Style.Placement: not null } placed)
            {
                return Result<IReadOnlyList<Box>, Error>.Failure(LayoutErrors.InvalidContent(box, "every child of a placed box is a box with a placement."));
            }

            children.Add(placed);
        }

        return Result<IReadOnlyList<Box>, Error>.Success(children);
    }

    /// <summary>A child as placed: its top and new bottom in the content box, its designed bottom, and its fragment (null
    /// for a hidden child).</summary>
    internal sealed record Item(Box Child, Placement Placement, int Index, double Top, double NewBottom, double DesignedBottom, BoxFragment? Fragment)
    {
        /// <summary>The drift of table rows that its new bottom carries (<see cref="DriftCarried"/>).</summary>
        public double Carried { get; init; }

        /// <summary>How far it passes the page end after the one it moved to (<see cref="Overhang"/>); it pushes the items
        /// under it, unlike <see cref="Carried"/> it is not handed on to them.</summary>
        public double Overhang { get; init; }
    }

    /// <summary>The children of a placed box as placed, the corner of its content box, and its height.</summary>
    internal sealed record Laid(IReadOnlyList<Item> Items, Point Origin, double Height, double Carried = 0);
}
