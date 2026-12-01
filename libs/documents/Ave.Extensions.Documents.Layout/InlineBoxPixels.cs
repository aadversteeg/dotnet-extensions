using System.Collections.Generic;
using System.Linq;
using Ave.Extensions.Documents.Core;
using Ave.Extensions.Documents.DocumentModel;
using Ave.Extensions.ErrorPaths;
using Ave.Extensions.Functional;

namespace Ave.Extensions.Documents.Layout;

/// <summary>
/// Puts the inline boxes of a page on whole pixels of the page (<see cref="InlineBoxSnapping.WholePixels"/>), and the
/// bullets of its list items (<see cref="MarkerSnapping.WholePixels"/>), and cuts the gaps of its underlines and overlines
/// around the ink again with the band at the line's unrounded place (<see cref="InkGapBand.AtUnroundedLine"/>), once the
/// page is laid out: layout builds a line before it knows where the line lies on its page (a paragraph in a table cell is
/// placed only after the cell is laid out), so it keeps each box and each bullet exact (<see cref="LineGroupPart.Box"/>,
/// <see cref="ListItemLayout"/>) and cuts the gaps as if the line's top were on a whole pixel, and this pass, which walks
/// the page with every fragment's place on it, rounds them and cuts again where the line's top is not. It walks into the
/// inline-blocks on a line as into any box, so their lines and bullets are put on the page's pixels as well (case
/// <c>iblk-inside</c>: a list inside an inline-block has its bullets on whole pixels).
/// </summary>
/// <remarks>
/// THE RULE FOR AN INLINE BOX ON WHOLE PIXELS: each edge of the box's border box lies on the nearest whole pixel of the page,
/// and the text inside the innermost box is drawn from that box's top rounded so, where the text outside the box is drawn
/// from the line's top rounded so. The engine draws the text of a line at its exact place (a reader rounds the line's top as
/// Chromium does), so the text inside the box is moved by the difference of the two roundings: a box whose top lies 0.53 px
/// above the line's top moves its text up by 0.47 px where the line's top is on a whole pixel and down by 0.53 px where
/// it lies a third of a pixel below one. Measured against Chromium's print (<c>tools/reference/chromium</c>): a page margin
/// of 10 pt puts the page area at 13 px, so the page's pixels and the page area's are the same; with a body margin, a
/// paragraph margin and padding in points the line starts at 26.3125 px, and a box from 120.75 px is painted from 121 px
/// (in the line's own pixels: 120.3125; case <c>ib-origin-margin</c>); the same in a table cell with padding in points
/// (<c>ib-origin-cell</c>); on the second page, whose page area starts at 13 px again, a line whose top lies at 37.56 px
/// draws the text of a box 1.453 px taller than its font from the box's top at 36 px, not at 37 (<c>ib-origin-page</c>).
/// <para>THE RULE FOR A LINE INSIDE AN INLINE-BLOCK: Chromium draws the text of every line from that line's own top rounded
/// to the nearest whole pixel of the page, a line inside an inline-block as well, so the text inside an inline-block whose
/// line top lies at another fraction of a pixel than the top of the line around it is drawn up to a pixel above or below
/// that line's text (measured with vertical padding of 0.1 to 7.56 px on an inline-block in paragraphs at fractional
/// places: the inner text always on a whole pixel, the line's text at the line's rounded top plus the padding; case
/// <c>bri-iblk</c>: 1 mm of padding puts the badge's text 0.23 px below the line's, 2 mm and a 2 px border 0.55 px above
/// it). The engine draws a line's text at its exact place (the comparison rounds each line's top), so a line inside an
/// inline-block is moved by its own rounding less the rounding of the line around it, and its text then lies where
/// Chromium draws it relative to the line around it.</para>
/// </remarks>
internal static class InlineBoxPixels
{
    /// <summary>One fragment on the way down: its place on the page, the children it holds, how many of them are done, and
    /// the children rebuilt so far.</summary>
    private sealed class Frame(PlacedFragment placed, Point origin, IReadOnlyList<PlacedFragment> children, double? lineRounding = null)
    {
        public PlacedFragment Placed { get; } = placed;

        /// <summary>For a fragment inside a line (an inline-block and what it holds): how far the nearest line around it
        /// moves when its top is put on the nearest whole pixel of the page, in points; null outside every line.</summary>
        public double? LineRounding { get; } = lineRounding;

        public Point Origin { get; } = origin;

        public IReadOnlyList<PlacedFragment> Children { get; } = children;

        public List<PlacedFragment> Done { get; } = [];

        public bool Changed { get; set; }

        /// <summary>How far the first line among the children moved onto the grid (<see cref="Policies.Grid"/>); the later
        /// lines of the same paragraph move as far.</summary>
        public Point? GridShift { get; set; }
    }

    /// <summary>The policies the pass follows: which of its four jobs it does.</summary>
    /// <param name="Boxes">Inline boxes go on whole pixels (<see cref="InlineBoxSnapping.WholePixels"/>).</param>
    /// <param name="Bullets">Bullets go on whole pixels (<see cref="MarkerSnapping.WholePixels"/>).</param>
    /// <param name="Gaps">Gaps around the ink are cut at the line's unrounded place (<see cref="InkGapBand.AtUnroundedLine"/>).</param>
    /// <param name="Grid">The start and the baseline of every line go on the grid of a thousandth of an inch
    /// (<see cref="LengthRounding.ThousandthInches"/>, THE RULE FOR A LINE ON THE GRID).</param>
    public readonly record struct Policies(bool Boxes, bool Bullets, bool Gaps, bool Grid = false)
    {
        /// <summary>The policies of a profile.</summary>
        /// <param name="profile">The document's profile.</param>
        /// <returns>The policies.</returns>
        public static Policies Of(LayoutProfile profile) => new(
            profile.InlineBoxSnapping == InlineBoxSnapping.WholePixels,
            profile.MarkerSnapping == MarkerSnapping.WholePixels,
            profile.InkGapBand == InkGapBand.AtUnroundedLine,
            profile.LengthRounding == LengthRounding.ThousandthInches);

        /// <summary>True when the pass has nothing to do.</summary>
        public bool None => !Boxes && !Bullets && !Gaps && !Grid;
    }

    /// <summary>A fragment of a page with every inline box in it on whole pixels of the page, every bullet, and the gaps of
    /// every underline and overline cut at its line's place on the page, each as the policies ask.</summary>
    /// <param name="placed">The fragment, its offset relative to the page's top-left corner.</param>
    /// <param name="policies">What the pass does.</param>
    /// <param name="grid">Where the grid of a thousandth of an inch starts on the page: the top left corner of the area the
    /// fragment is drawn in (<see cref="Policies.Grid"/>).</param>
    /// <returns>The fragment with its lines and its bullets rebuilt where they change, the same fragment where nothing
    /// does; or the error of a glyph outline that cannot be decoded.</returns>
    public static Result<PlacedFragment, Error> Snap(PlacedFragment placed, Policies policies, Point grid = default)
    {
        if (placed.Fragment is LineFragment top)
        {
            return Line(top, placed.Offset, policies, grid).OnSuccessMap(line => ReferenceEquals(line, top) ? placed : placed with { Fragment = line });
        }

        // Without recursion: fragments nest as deep as the document's boxes.
        var pending = new Stack<Frame>();
        pending.Push(new Frame(placed, placed.Offset, ChildrenOf(placed.Fragment)));
        while (true)
        {
            var frame = pending.Peek();
            if (frame.Done.Count < frame.Children.Count)
            {
                var child = frame.Children[frame.Done.Count];
                var at = frame.Origin + child.Offset;
                if (child.Fragment is LineFragment line)
                {
                    // THE RULE FOR A LINE INSIDE AN INLINE-BLOCK (below): the line moves by the difference of its own rounding
                    // and the rounding of the line around it.
                    var shift = policies.Boxes && frame.LineRounding is { } around ? CssPixels.Round(at.Y) - at.Y - around : 0;
                    if (shift != 0)
                    {
                        child = child with { Offset = child.Offset + new Point(0, shift) };
                        at += new Point(0, shift);
                        frame.Changed = true;
                    }

                    if (policies.Grid)
                    {
                        // THE RULE FOR A LINE ON THE GRID: the paragraph's first line goes on the grid, its later lines move
                        // as far, so they stay a whole number of line heights below it.
                        frame.GridShift ??= GridShift(line, at, grid);
                        if (frame.GridShift is { } by && by != new Point(0, 0))
                        {
                            child = child with { Offset = child.Offset + by };
                            at += by;
                            frame.Changed = true;
                        }
                    }

                    var rebuilt = Line(line, at, policies with { Grid = false }, grid);
                    if (rebuilt.IsFailure)
                    {
                        return Result<PlacedFragment, Error>.Failure(rebuilt.Error);
                    }

                    var snapped = rebuilt.Value;
                    var placedLine = ReferenceEquals(snapped, line) ? child : child with { Fragment = snapped };
                    if (snapped.Children.Any(piece => piece.Fragment is BoxFragment))
                    {
                        // An inline-block on the line holds lines and bullets of its own, which go on the page's pixels too.
                        pending.Push(new Frame(placedLine, at, snapped.Children, CssPixels.Round(at.Y) - at.Y) { Changed = !ReferenceEquals(snapped, line) || shift != 0 });
                        continue;
                    }

                    frame.Changed |= !ReferenceEquals(snapped, line);
                    frame.Done.Add(placedLine);
                }
                else if (policies.Bullets && child.Fragment is BoxFragment { Box.Role: SemanticRole.ListLabelRole, Children: [{ Fragment: MarkerFragment }] })
                {
                    // THE RULE FOR A BULLET ON WHOLE PIXELS (MarkerSnapping.WholePixels): its box's left and top edges on
                    // the nearest whole pixel of the page; its size is whole pixels already (ListItemLayout).
                    var shift = new Point(CssPixels.Round(at.X) - at.X, CssPixels.Round(at.Y) - at.Y);
                    frame.Changed |= shift != new Point(0, 0);
                    frame.Done.Add(shift == new Point(0, 0) ? child : child with { Offset = child.Offset + shift });
                }
                else if (ChildrenOf(child.Fragment) is { Count: > 0 } children)
                {
                    pending.Push(new Frame(child, at, children, frame.LineRounding));
                }
                else
                {
                    frame.Done.Add(child);
                }

                continue;
            }

            pending.Pop();
            var done = !frame.Changed ? frame.Placed : frame.Placed with
            {
                Fragment = frame.Placed.Fragment switch
                {
                    BoxFragment box => box with { Children = [.. frame.Done] },
                    LineFragment line => line with { Children = [.. frame.Done] },
                    SliceFragment slice => slice with { Content = frame.Done[0] },
                    var other => other,
                },
            };
            if (pending.Count == 0)
            {
                return Result<PlacedFragment, Error>.Success(done);
            }

            pending.Peek().Done.Add(done);
            pending.Peek().Changed |= frame.Changed;
        }
    }

    /// <summary>
    /// The first inline group whose box reaches above <paramref name="top"/> on a page, or null. THE RULE FOR AN INLINE BOX
    /// OVER A PAGE BREAK: a box broken between two of its lines is two parts on two pages, each painted on its own page (case
    /// <c>ib-break-page</c>); a box on a line that starts a later page and whose top lies above that page's area is refused,
    /// since Chromium paints it there and also paints the part above the page area at the bottom of the page before, in
    /// its place in the continuous flow (measured: a box 31 px high whose line moved to page 2 shows a strip at page 1's end).
    /// </summary>
    /// <param name="placed">A page's body, its offset relative to the page's top-left corner.</param>
    /// <param name="top">The top of the page area, in points from the page's top.</param>
    /// <returns>The group, or null.</returns>
    public static InlineGroup? AboveArea(PlacedFragment placed, double top)
    {
        var pending = new Stack<(Fragment Fragment, Point Origin)>();
        pending.Push((placed.Fragment, placed.Offset));
        while (pending.Count > 0)
        {
            var (fragment, origin) = pending.Pop();
            if (fragment is LineFragment line)
            {
                if (line.Groups.FirstOrDefault(part => part.Box is { } box && origin.Y + box.Origin.Y < top - 1e-9) is { } above)
                {
                    return above.Group;
                }

                continue;
            }

            foreach (var child in ChildrenOf(fragment))
            {
                pending.Push((child.Fragment, origin + child.Offset));
            }
        }

        return null;
    }

    private static IReadOnlyList<PlacedFragment> ChildrenOf(Fragment fragment) => fragment switch
    {
        BoxFragment box => box.Children,
        SliceFragment slice => [slice.Content],
        _ => [],
    };

    /// <summary>A line at <paramref name="origin"/> on the page with its boxes on whole pixels of the page and the text
    /// inside each moved with it (THE RULE FOR AN INLINE BOX ON WHOLE PIXELS), and the gaps of its underlines and overlines
    /// cut again at the line's place on the page (<see cref="InkGapBand.AtUnroundedLine"/>), as the policies ask; the same
    /// line when neither changes it.</summary>
    private static Result<LineFragment, Error> Line(LineFragment line, Point origin, Policies policies, Point grid)
    {
        if (policies.Grid)
        {
            line = OnGrid(line, origin, grid);
        }

        var boxes = policies.Boxes && line.Groups.Any(part => part.Box is not null);
        var rounding = CssPixels.Round(origin.Y) - origin.Y;
        var gaps = policies.Gaps && line.InkCuts.Count > 0;
        if (!boxes && !gaps)
        {
            return Result<LineFragment, Error>.Success(line);
        }

        // How far the text of each child is moved down from where the line was built: by the rounding of its box's top.
        var shifts = new double[line.Children.Count];
        if (boxes)
        {
            for (var index = 0; index < shifts.Length; index++)
            {
                if (line.Children[index].Fragment is TextFragment && Innermost(line.Groups, index) is { } box)
                {
                    var top = box.Origin.Y;
                    shifts[index] = CssPixels.Round(origin.Y + top) - CssPixels.Round(origin.Y) - top;
                }
            }
        }

        var children = line.Children.Select((child, index) => shifts[index] == 0 ? child : child with { Offset = child.Offset + new Point(0, shifts[index]) }).ToList();
        var groups = boxes ? [.. line.Groups.Select(part => part.Box is { } box ? part with { Box = OnPixels(box, origin) } : part)] : line.Groups;
        if (!gaps)
        {
            return Result<LineFragment, Error>.Success(line with { Children = [.. children], Groups = groups });
        }

        return Recut(children, groups, line.InkCuts, shifts, rounding).OnSuccessMap(recut => line with { Children = recut.Children, Groups = recut.Groups });
    }

    /// <summary>
    /// THE RULE FOR A LINE ON THE GRID (<see cref="LengthRounding.ThousandthInches"/>), as ReportViewer places text: the start
    /// of a line's first text and its baseline on the nearest point of the grid of a thousandth of an inch that starts at
    /// the top left corner of the area the line is drawn in; the rest of the line moves with it (case <c>t4-box</c>: content
    /// left at 22, 152, 282 and 412 pt starts the text at 22.016, 151.976, 282.008 and 411.968 pt). Layout puts the line's
    /// start in its box and its baseline below the line's top on whole thousandths already (THE RULE FOR A LINE'S START ON
    /// THE GRID, <see cref="FontMetricRounding.WindowsThousandthInches"/>), so this puts the box's content edge on the grid.
    /// A line without text stays.
    /// </summary>
    private static LineFragment OnGrid(LineFragment line, Point origin, Point grid) =>
        GridShift(line, origin, grid) is { } by && by != new Point(0, 0) ? line with { Children = [.. line.Children.Select(child => child with { Offset = child.Offset + by })] } : line;

    /// <summary>How far a line at <paramref name="origin"/> moves onto the grid (THE RULE FOR A LINE ON THE GRID), or null
    /// for a line without text.</summary>
    private static Point? GridShift(LineFragment line, Point origin, Point grid)
    {
        if (line.Children.FirstOrDefault(child => child.Fragment is TextFragment) is not { Fragment: TextFragment text } first)
        {
            return null;
        }

        var (x, baseline) = (origin.X + first.Offset.X, origin.Y + first.Offset.Y + text.Ascent);
        return new Point(ThousandthInches.OnGrid(x, grid.X) - x, ThousandthInches.OnGrid(baseline, grid.Y) - baseline);
    }

    /// <summary>
    /// THE RULE FOR THE GAPS ON THE PAGE (<see cref="InkGapBand.AtUnroundedLine"/>): the text of a line is drawn from the
    /// line's top rounded to the nearest whole pixel of the page (a reader of the engine's print rounds it so; the text of an
    /// inline box from its box's rounded top, <see cref="Line"/>) and its underlines and overlines painted from there, but the
    /// gaps are cut with the band at the line's unrounded place. So each decorated piece's lines are cut again with the band
    /// moved up by the line top's rounding and by the shift of the piece's text; its rectangles take the place of the ones cut
    /// when the line was built, and the parts of the inline groups are counted again over the new children. A line whose
    /// top lies on a whole pixel, and whose text is not moved, keeps its rectangles.
    /// </summary>
    private static Result<(ValueList<PlacedFragment> Children, ValueList<LineGroupPart> Groups), Error> Recut(
        List<PlacedFragment> children, ValueList<LineGroupPart> groups, ValueList<TextDecorations.Cut> cuts, double[] shifts, double rounding)
    {
        // The new index of every old child, and of the end: a piece's old lines all map to where its new ones start.
        var starts = new int[children.Count + 1];
        var rebuilt = new List<PlacedFragment>(children.Count);
        var next = 0;
        for (var index = 0; index < children.Count;)
        {
            if (next < cuts.Count && cuts[next].Text - cuts[next].Before == index)
            {
                var cut = cuts[next++];
                var band = -(rounding + shifts[cut.Text]);
                if (System.Math.Abs(band) > 1e-9)
                {
                    var again = cut.Again(band);
                    if (again.IsFailure)
                    {
                        return Result<(ValueList<PlacedFragment>, ValueList<LineGroupPart>), Error>.Failure(again.Error);
                    }

                    for (; index < cut.Text; index++)
                    {
                        starts[index] = rebuilt.Count;
                    }

                    rebuilt.AddRange(again.Value);
                    continue;
                }
            }

            starts[index] = rebuilt.Count;
            rebuilt.Add(children[index]);
            index++;
        }

        starts[children.Count] = rebuilt.Count;
        return Result<(ValueList<PlacedFragment>, ValueList<LineGroupPart>), Error>.Success(
            ([.. rebuilt], [.. groups.Select(part => part with { First = starts[part.First], Count = starts[part.First + part.Count] - starts[part.First] })]));
    }

    /// <summary>The exact border box of the innermost part with a box that holds the line's child <paramref name="index"/>:
    /// parts come outer first, so the last that holds it.</summary>
    private static Rect? Innermost(IReadOnlyList<LineGroupPart> parts, int index)
    {
        Rect? found = null;
        foreach (var part in parts)
        {
            if (part.Box is { } box && part.First <= index && index < part.First + part.Count)
            {
                found = box;
            }
        }

        return found;
    }

    /// <summary>A rectangle relative to a line at <paramref name="origin"/>, each edge moved to the nearest whole pixel of
    /// the page.</summary>
    private static Rect OnPixels(Rect box, Point origin)
    {
        var (left, top) = (CssPixels.Round(origin.X + box.Origin.X) - origin.X, CssPixels.Round(origin.Y + box.Origin.Y) - origin.Y);
        var (right, bottom) = (CssPixels.Round(origin.X + box.Origin.X + box.Size.Width) - origin.X, CssPixels.Round(origin.Y + box.Origin.Y + box.Size.Height) - origin.Y);
        return new Rect(new Point(left, top), new Size(right - left, bottom - top));
    }
}
