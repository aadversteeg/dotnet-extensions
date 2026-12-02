using System;
using System.Collections.Generic;
using System.Linq;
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
        if (incoming is not null)
        {
            return Result<LayoutResult, Error>.Failure(LayoutErrors.InvalidBreakToken(box, incoming, "a placed box never breaks in this version"));
        }

        var style = box.Style;
        var origin = new Point(style.Padding.Left.Points + style.Border.Widths.Left.Points, style.Padding.Top.Points + style.Border.Widths.Top.Points);
        var bottomInset = SlicedBox.BottomInset(style);
        return Children(box).OnSuccessBind(children => Place(environment, children).OnSuccessBind(items =>
        {
            var lowest = items.Count == 0 ? 0 : items.Max(item => item.NewBottom);
            var height = style.Placement is { } own
                ? ContainerHeight(own.Height.Points, style.PlacedGrowth, items, origin.Y + bottomInset)
                : origin.Y + Math.Max(0, lowest) + bottomInset;
            if (!Fitting.Fits(height, space.AvailableHeight))
            {
                return LayoutResult.NothingFits(box, space);
            }

            // The box of the container that cuts its children's centred borders: this box; the root's reaches down to the
            // end of the room it has, as a body's reaches to the end of the page area (border-solid: its bottom edge does
            // not show on one page).
            var cutHeight = style.Placement is null && double.IsFinite(space.AvailableHeight) ? Math.Max(height, space.AvailableHeight) : height;
            var container = new Rect(new Point(0, 0), new Size(space.AvailableWidth, cutHeight));
            var painted = new List<PlacedFragment>(items.Count);
            foreach (var item in items.Where(item => item.Fragment is not null)
                         .OrderBy(item => item.Placement.Order).ThenBy(item => item.Placement.Top.Points).ThenBy(item => item.Placement.Left.Points).ThenBy(item => item.Index))
            {
                var at = origin + new Point(item.Placement.Left.Points, item.Top);
                painted.Add(new PlacedFragment(at, item.Fragment!));
                if (item.Child.Style.BorderPlacement == BorderPlacement.CentredCutByContainer)
                {
                    painted.AddRange(CentredBorders.Lines(item.Child.Style.Border, new Rect(at, item.Fragment!.Size), container));
                }
            }

            return LayoutResult.Place(new BoxFragment(box, new Size(space.AvailableWidth, height), [.. painted], style.Border), null);
        }));
    }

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
    private static Result<IReadOnlyList<Item>, Error> Place(LayoutEnvironment environment, IReadOnlyList<Box> children)
    {
        var items = new Item[children.Count];
        var waiting = new PriorityQueue<int, (double Bottom, int Order)>();
        var (any, lowestNew, lowestDesigned) = (false, double.NegativeInfinity, double.NegativeInfinity);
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
            }

            var top = any ? designedTop + (lowestNew - lowestDesigned) : designedTop;
            var designedBottom = designedTop + placement.Height.Points;
            if (placement.Hiding != PlacedHiding.Shown)
            {
                var kept = placement.Hiding == PlacedHiding.KeepsBox ? placement.Height.Points : 0;
                items[index] = new Item(child, placement, index, top, top + kept, designedBottom, null);
            }
            else
            {
                var laid = LayOut(environment, child, placement);
                if (laid.IsFailure)
                {
                    return Result<IReadOnlyList<Item>, Error>.Failure(laid.Error);
                }

                items[index] = new Item(child, placement, index, top, top + laid.Value.Size.Height, designedBottom, laid.Value);
            }

            waiting.Enqueue(index, (designedBottom, rank));
        }

        return Result<IReadOnlyList<Item>, Error>.Success(items);
    }

    /// <summary>One shown child at the width of its place, with unlimited height, without its centred border (which takes no
    /// room), at the height of <see cref="Place"/>: its fragment names the child as the model has it.</summary>
    private static Result<BoxFragment, Error> LayOut(LayoutEnvironment environment, Box child, Placement placement) =>
        environment.Layout(CentredBorders.WithoutBorder(child), new ConstraintSpace(placement.Width.Points, double.PositiveInfinity, false, true), null).OnSuccessBind(result =>
        {
            if (result is not LayoutResult.Placed { Continuation: null } placed)
            {
                return Result<BoxFragment, Error>.Failure(LayoutErrors.InvalidContent(child, "a child of a placed box cannot hold a page break."));
            }

            var fragment = placed.Fragment;
            var height = child.Layout == LayoutAlgorithmId.Placed || child.Layout == LayoutAlgorithmId.Tracks ? fragment.Size.Height
                : placement.Grows ? Grown(environment.Profile.GrowthDrift, placement.Height.Points, fragment.Size.Height)
                : placement.Height.Points;
            return Result<BoxFragment, Error>.Success(new BoxFragment(child, new Size(fragment.Size.Width, height), fragment.Children, fragment.Border, fragment.IsRepeated));
        });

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
    internal sealed record Item(Box Child, Placement Placement, int Index, double Top, double NewBottom, double DesignedBottom, BoxFragment? Fragment);
}
