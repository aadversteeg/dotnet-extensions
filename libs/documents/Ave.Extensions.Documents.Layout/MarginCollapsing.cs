using System;
using System.Linq;
using Ave.Extensions.Documents.DocumentModel;

namespace Ave.Extensions.Documents.Layout;

/// <summary>
/// Collapsing margins of block flow, CSS 2.1 §8.3.1: "adjoining margins of two or more boxes … can combine to
/// form a single margin". Pure functions of the document model; <see cref="FlowLayout"/> uses them while it
/// stacks children, so the collapsing happens inside the flow algorithm itself (architecture: it interacts with
/// fragmentation, so it cannot be a separate policy).
/// </summary>
/// <remarks>
/// <para>Which margins adjoin (§8.3.1, "Two margins are adjoining if and only if …"), in the terms of this model:</para>
/// <list type="bullet">
/// <item>the bottom margin of a box and the top margin of its next sibling;</item>
/// <item>the top margin of a flow box and the top margin of its first child, when no top padding and no top border
/// separate them ("no line boxes, no clearance, no padding and no border separate them");</item>
/// <item>the bottom margin of the last child and the bottom margin of its flow parent, when no bottom padding and no
/// bottom border separate them, the parent has no height (<see cref="BoxStyle.SpecifiedHeight"/>) and its minimum and
/// maximum height leave it as tall as its content (<see cref="HeightIsContent"/>);</item>
/// <item>the top and bottom margins of an EMPTY box (<see cref="IsEmpty"/>), which therefore collapse "through" it
/// with whatever adjoins either side.</item>
/// </list>
/// <para>Adjoining is transitive, so each function below folds a whole chain of adjoining margins into one value.</para>
/// <para>LIMITS of this version, each an explicit rule rather than an omission: margins are never negative (the
/// front-ends refuse them, error <c>Documents.Input.Unsupported.NegativeMargin</c>), so "the maximum of the
/// collapsing margins' widths" (§8.3.1) is the whole rule and the negative-margin arithmetic of §8.3.1 is not needed. Borders are
/// checked like padding (a border of zero width is no border). The model has no floats and therefore no clearance, so
/// the conditions of §8.3.1 that mention them always hold; when they arrive, their condition belongs in
/// <see cref="TopAdjoinsChildren"/>, <see cref="BottomAdjoinsChildren"/> and <see cref="IsEmpty"/>.</para>
/// <para>Boxes laid out by an algorithm other than Flow or Inline are treated like boxes that establish their own
/// formatting context: their margins collapse with their siblings', never with their content's, and they are
/// never empty (§8.3.1: "Margins of elements that establish new block formatting contexts … do not collapse with
/// their in-flow children").</para>
/// </remarks>
internal static class MarginCollapsing
{
    /// <summary>How far a height may lie from a minimum or maximum height and still count as equal to it.</summary>
    private const double Tolerance = 1e-6;

    /// <summary>
    /// Combines two adjoining margins. "When two or more margins collapse, the resulting margin width is the
    /// maximum of the collapsing margins' widths" (§8.3.1), which holds because margins are never negative here.
    /// </summary>
    public static double Collapse(double first, double second) => Math.Max(first, second);

    /// <summary>
    /// The top margin of a box as its parent sees it: the box's own top margin collapsed with every margin that
    /// adjoins it from the inside (its first child's top margin, through any empty children before it).
    /// </summary>
    public static double Top(Box box) =>
        IsEmpty(box)
            ? All(box)
            : Collapse(box.Style.Margin.Top.Points, TopAdjoinsChildren(box) ? Leading(box) : 0);

    /// <summary>
    /// The bottom margin of a box as its parent sees it: its own bottom margin collapsed with the last child's
    /// bottom margin (through any empty children after it) when they adjoin.
    /// </summary>
    public static double Bottom(Box box) =>
        IsEmpty(box)
            ? All(box)
            : Collapse(box.Style.Margin.Bottom.Points, BottomAdjoinsChildren(box) ? Trailing(box) : 0);

    /// <summary>
    /// True when the box's top margin adjoins its first child's (§8.3.1, "top margin of a box and top margin of
    /// its first in-flow child"): a flow box without top padding and top border. The caller adds the one exception
    /// the box cannot know itself: a box that establishes a new formatting context, such as the root
    /// (<see cref="ConstraintSpace.IsNewFormattingContext"/>).
    /// </summary>
    public static bool TopAdjoinsChildren(Box box) =>
        box.Layout == LayoutAlgorithmId.Flow && box.Style.Padding.Top.Points == 0 && !box.Style.Border.Top.IsVisible;

    /// <summary>True when the box's bottom margin adjoins its last child's (§8.3.1, "bottom margin of a last in-flow
    /// child and bottom margin of its parent if the parent has 'auto' computed height"): a flow box without
    /// bottom padding, bottom border and height (<see cref="BoxStyle.SpecifiedHeight"/>).</summary>
    public static bool BottomAdjoinsChildren(Box box) =>
        box.Layout == LayoutAlgorithmId.Flow && box.Style.Padding.Bottom.Points == 0 && !box.Style.Border.Bottom.IsVisible && box.Style.SpecifiedHeight is null;

    /// <summary>
    /// THE RULE FOR THE LAST CHILD'S BOTTOM MARGIN IN A BOX WITH A MINIMUM OR MAXIMUM HEIGHT: the margin leaves the box
    /// through its bottom edge only where the box is as tall as its content without that margin. Where
    /// <see cref="BoxStyle.MinHeight"/> makes the box taller, or <see cref="BoxStyle.MaxHeight"/> makes it shorter, the
    /// margin is dropped: it does not leave the box and does not add to its height, so the box after it starts right
    /// below the box. Chromium 159 compares the box's height with its content's, not the properties: measured on a line of
    /// 12.75pt with a bottom margin of 9pt, a <c>min-height</c> of 30pt, 21.75pt or 15pt gives a box of that height with
    /// the next line right below it, and one of 5pt, 12pt or 12.75pt lets the margin pass; a <c>max-height</c> of 5pt or
    /// 10pt drops it, and one of 15pt or 100pt lets it pass; the same for such a box inside a box without a height, two
    /// levels down (cases <c>sz-min-height-margin</c>, <c>sz-max-height-margin</c>, <c>sz-height-margin-nested</c>).
    /// A box that a page break cuts is compared whole, on the page where it ends: the height the pages before showed and
    /// this page's part, against the same with this page's content. Measured on boxes of 30 and 60 lines on pages of
    /// 364pt, directly in the body and inside one and two boxes without a height: a <c>min-height</c> of 700pt or 1000pt
    /// drops the margin on the second or third page, one of 100pt or 500pt lets it pass, and so does a <c>max-height</c>
    /// of 600pt (cases <c>sz-height-margin-pages</c>, <c>sz-height-margin-pages-content</c>,
    /// <c>sz-height-margin-pages-deep</c>). The first child's top margin is not affected.
    /// </summary>
    /// <param name="style">The box's style.</param>
    /// <param name="natural">The height of the box's border box on this page without the margin: its insets and its
    /// content.</param>
    /// <param name="consumed">The height of the box the pages before showed.</param>
    /// <returns>True when the minimum and maximum height leave the box at <paramref name="natural"/>.</returns>
    public static bool HeightIsContent(BoxStyle style, double natural, double consumed)
    {
        if (BlockSizes.Of(style) is not { } sizes)
        {
            return true;
        }

        var (low, high) = sizes.Rest(consumed);
        return natural >= low - Tolerance && natural <= high + Tolerance;
    }

    /// <summary>
    /// The bottom margin of a placed box as its parent sees it: <see cref="Bottom(Box)"/>, where a box, or a box inside it
    /// at its end, whose minimum or maximum height made it another height than its content drops its last child's margin
    /// (<see cref="HeightIsContent"/>).
    /// </summary>
    /// <param name="box">The box.</param>
    /// <param name="fragment">Its fragment on this page.</param>
    /// <param name="incoming">Where the box resumed on this page, or null on its first page: its token holds the height
    /// the pages before showed (<see cref="SlicedBox.Consumed"/>), and the token of the child it resumed in.</param>
    /// <returns>The margin, in points.</returns>
    public static double Bottom(Box box, BoxFragment fragment, BreakToken? incoming) =>
        IsEmpty(box)
            ? All(box)
            : Collapse(box.Style.Margin.Bottom.Points, BottomAdjoinsChildren(box) && HeightIsContent(box.Style, ContentBottom(fragment), SlicedBox.Consumed(incoming)) ? Trailing(box, fragment, incoming) : 0);

    /// <summary>
    /// True when the box's own top and bottom margins adjoin (§8.3.1, last case: a box with "zero or 'auto'
    /// computed 'height', and no in-flow children", and a zero 'min-height'): no vertical padding or border, no height
    /// or minimum height above 0 (<see cref="BoxStyle.SpecifiedHeight"/>, <see cref="BoxStyle.MinHeight"/>), and either a flow box whose
    /// children are all empty, or an inline box that makes no line boxes (CSS 2.1 §9.4.2: such line boxes "must be
    /// treated as zero-height line boxes for the purposes of determining the positions of any elements inside of them
    /// … and must be treated as not existing for any other purpose", margin collapsing included).
    /// </summary>
    public static bool IsEmpty(Box box) =>
        box.Style.Padding.Top.Points == 0
        && box.Style.Padding.Bottom.Points == 0
        && !box.Style.Border.Top.IsVisible
        && !box.Style.Border.Bottom.IsVisible
        && !(box.Style.SpecifiedHeight?.Points > 0)
        && !(box.Style.MinHeight?.Points > 0)
        && (box.Layout == LayoutAlgorithmId.Flow ? box.Children.All(child => child is Box inner && IsEmpty(inner))
            : box.Layout == LayoutAlgorithmId.Inline && !InlineLayout.HasLineBoxes(box));

    /// <summary>Every margin of an empty box and of its (empty) descendants: they all adjoin one another.</summary>
    public static double All(Box box) =>
        box.Children.OfType<Box>().Select(All)
            .Aggregate(Collapse(box.Style.Margin.Top.Points, box.Style.Margin.Bottom.Points), Collapse);

    /// <summary>The margins at the start of a flow box's content: empty children's margins up to and including
    /// the first non-empty child's top margin.</summary>
    private static double Leading(Box box)
    {
        var margin = 0.0;
        foreach (var child in box.Children.OfType<Box>())
        {
            if (!IsEmpty(child))
            {
                return Collapse(margin, Top(child));
            }

            margin = Collapse(margin, All(child));
        }

        return margin;
    }

    /// <summary>The margins at the end of a flow box's content as <see cref="Trailing(Box)"/>, with the last non-empty
    /// child's bottom margin taken from its fragment (<see cref="Bottom(Box, BoxFragment, BreakToken)"/>): from its start,
    /// or, where the child continues from an earlier page, from the token the box resumed in it with, which holds the
    /// height of the child the pages before showed.</summary>
    private static double Trailing(Box box, BoxFragment fragment, BreakToken? incoming)
    {
        var margin = 0.0;
        var children = box.Children.OfType<Box>().ToArray();
        for (var index = children.Length - 1; index >= 0; index--)
        {
            var child = children[index];
            if (!IsEmpty(child))
            {
                var placed = fragment.Children.Select(item => item.Fragment).OfType<BoxFragment>().LastOrDefault(item => ReferenceEquals(item.Box, child));
                return Collapse(margin, placed switch
                {
                    { ContinuesBefore: false } => Bottom(child, placed, null),
                    { } resumed when incoming is FlowBreakToken { ChildToken: { } inside } flow && flow.ChildIndex == index => Bottom(child, resumed, inside),
                    _ => Bottom(child),
                });
            }

            margin = Collapse(margin, All(child));
        }

        return margin;
    }

    /// <summary>Where a fragment's content ends, from the top of its border box: the bottom of its last child's fragment,
    /// or its top inset when it has none. A margin after the last child is no fragment, so it is not part of it; nor is an
    /// empty child (<see cref="IsEmpty"/>), whose fragment stands after the margins that collapse through it: Chromium
    /// measured, a box of <c>min-height: 15pt</c> holding a line of 12.75pt with a bottom margin of 9pt and then an empty
    /// box, with or without margins of its own, or two of them, drops the margin as it does without the empty box (case
    /// <c>sz-height-margin-empty</c>).</summary>
    private static double ContentBottom(BoxFragment fragment) =>
        fragment.Children.Where(item => item.Fragment is not BoxFragment { Box: var child } || !IsEmpty(child))
            .Select(item => item.Offset.Y + item.Fragment.Size.Height)
            .DefaultIfEmpty(fragment.ContinuesBefore ? 0 : SlicedBox.TopInset(fragment.Box.Style, null))
            .Max();

    /// <summary>The margins at the end of a flow box's content: the last non-empty child's bottom margin and the
    /// margins of the empty children after it.</summary>
    private static double Trailing(Box box)
    {
        var margin = 0.0;
        foreach (var child in box.Children.OfType<Box>().Reverse())
        {
            if (!IsEmpty(child))
            {
                return Collapse(margin, Bottom(child));
            }

            margin = Collapse(margin, All(child));
        }

        return margin;
    }
}
