using System;
using System.Linq;
using Ave.Extensions.Documents.Core;
using Ave.Extensions.Documents.Typesetting;

namespace Ave.Extensions.Documents.Layout;

/// <summary>
/// What a fragment draws on its page, read from the fragment tree the way <see cref="PagePainter"/> paints it. A
/// fragment draws something when it holds a visible glyph, an image, a rule, a list item's bullet, or a box with a
/// background or a visible border side — each with an area that is not empty (an image or a rule of no width has no height either, as an
/// image keeps its ratio and a table draws no rule of no width). Layout asks this where a decision depends on whether placed
/// content shows anything: a row cut by a page break (<see cref="TableBreaks"/>).
/// </summary>
internal static class DrawnContent
{
    /// <summary>
    /// True when <paramref name="fragment"/> draws something below <paramref name="y"/> (in the fragment's own
    /// coordinates, y down): some drawn area of it has a part lower than <paramref name="y"/>.
    /// </summary>
    /// <param name="fragment">The fragment, as placed on its page.</param>
    /// <param name="y">The height, from the fragment's top edge; may be negative.</param>
    /// <returns>Whether anything it draws reaches below that height.</returns>
    public static bool DrawsBelow(Fragment fragment, double y) => fragment switch
    {
        BoxFragment box => DecorationBelow(box, y) || ChildrenDrawBelow(box.Children, y),
        LineFragment line => ChildrenDrawBelow(line.Children, y),
        TextFragment text => text.Glyphs.Any(IsVisible) && AreaBelow(0, text.Size.Height, y),
        ImageFragment or RuleFragment => AreaBelow(0, fragment.Size.Height, y),
        // A bullet is drawn in its box (PagePainter.Bullet); one of no width draws nothing. The answer decides no cut in
        // the documents measured: a bullet stands beside the first line of its item, which answers the same, and the
        // bullet of an empty last item that goes on alone to the next page sits in a row taller than a page, which is cut
        // either way. The arm is here so that a cut of a cell with a list asks without throwing (cases tb-list-in-cell*).
        MarkerFragment marker => marker.Size.Width > 0 && AreaBelow(0, marker.Size.Height, y),
        // A slice draws its content clipped to its own height (counted as the content's areas are: a line by its box).
        SliceFragment slice => AreaBelow(0, slice.Size.Height, y) && DrawsBelow(slice.Content.Fragment, y - slice.Content.Offset.Y),
        _ => throw new InvalidOperationException($"Unknown fragment type {fragment.GetType().Name}."),
    };

    /// <summary>True when <paramref name="fragment"/> draws something that is not part of a slice of content taller than
    /// the page (<see cref="SliceFragment"/>): a page that only goes on slicing an earlier piece shows nothing else.</summary>
    /// <param name="fragment">The fragment, as placed on its page.</param>
    /// <returns>Whether it draws anything outside its slices.</returns>
    public static bool DrawsOutsideSlices(Fragment fragment) => fragment switch
    {
        SliceFragment => false,
        BoxFragment box => DecorationBelow(box, double.NegativeInfinity) || box.Children.Any(child => DrawsOutsideSlices(child.Fragment)),
        LineFragment line => line.Children.Any(child => DrawsOutsideSlices(child.Fragment)),
        _ => DrawsBelow(fragment, double.NegativeInfinity),
    };

    /// <summary>True when the children of a box or line draw something below <paramref name="y"/>.</summary>
    public static bool ChildrenDrawBelow(ValueList<PlacedFragment> children, double y) =>
        children.Any(child => DrawsBelow(child.Fragment, y - child.Offset.Y));

    /// <summary>
    /// A box's own decoration below <paramref name="y"/>: its background fills its whole border box; each visible
    /// border side is a band along its edge (as <see cref="PagePainter"/> draws them: the top and bottom sides over the
    /// full width, the left and right sides between them).
    /// </summary>
    private static bool DecorationBelow(BoxFragment box, double y)
    {
        var (border, height) = (box.Border, box.Size.Height);
        var (top, bottom) = (border.Top.Width.Points, border.Bottom.Width.Points);
        return box.Size.Width > 0 && (
            (box.Box.Style.Background is not null && AreaBelow(0, height, y))
            || (border.Top.IsVisible && AreaBelow(0, top, y))
            || (border.Bottom.IsVisible && AreaBelow(height - bottom, height, y))
            || ((border.Left.IsVisible || border.Right.IsVisible) && AreaBelow(top, height - bottom, y)));
    }

    /// <summary>True when the band from <paramref name="top"/> to <paramref name="bottom"/> is not empty and reaches
    /// below <paramref name="y"/>.</summary>
    private static bool AreaBelow(double top, double bottom, double y) =>
        bottom - top > Fitting.TolerancePoints && bottom > y + Fitting.TolerancePoints;

    /// <summary>
    /// A glyph that leaves ink. The painter skips the invisible ones (default-ignorable characters and forced line
    /// breaks, <see cref="ShapedGlyph.IsInvisible"/>); a glyph of white space, such as a no-break space, is painted but
    /// shows nothing. The later glyphs of a one-to-many substitution have no text of their own and do show.
    /// </summary>
    private static bool IsVisible(ShapedGlyph glyph) =>
        !glyph.IsInvisible && !(glyph.Text.Length > 0 && glyph.Text.All(char.IsWhiteSpace));
}
