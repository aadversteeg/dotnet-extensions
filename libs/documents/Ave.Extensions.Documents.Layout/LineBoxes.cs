using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Ave.Extensions.Documents.Core;
using Ave.Extensions.Documents.Fonts;
using Ave.Extensions.Documents.DocumentModel;
using Ave.Extensions.Documents.Typesetting;
using Ave.Extensions.ErrorPaths;
using Ave.Extensions.Functional;

namespace Ave.Extensions.Documents.Layout;

/// <summary>Builds line boxes from broken lines (CSS 2.1 §10.8 "Line height calculations").</summary>
internal static class LineBoxes
{
    /// <summary>An item of a paragraph's lines: an inline run with its glyphs (<see cref="ShapedRun"/>) or an atomic inline
    /// (<see cref="AtomicInline"/>).</summary>
    public abstract record Item
    {
        /// <summary>The inline groups the item lies in, outermost first, each with its font resolved; empty outside every
        /// group (<see cref="InlineGroup"/>, which layout reads through: <c>InlineLayout.Leaves</c>).</summary>
        public ValueList<Group> Groups { get; init; } = [];
    }

    /// <summary>An inline group with its own font, which gives the height of its area on each line.</summary>
    /// <param name="Node">The group.</param>
    /// <param name="Font">The font its text properties resolve to.</param>
    public sealed record Group(InlineGroup Node, TrueTypeFont Font);

    /// <summary>An inline run with its resolved font and shaped glyphs.</summary>
    public sealed record ShapedRun(InlineRun Run, TrueTypeFont Font, ValueList<ShapedGlyph> Glyphs) : Item
    {
        /// <summary>The run's decorations with their decorating fonts resolved, in order (<see cref="TextStyle.Decorations"/>);
        /// empty until layout resolves them.</summary>
        public ValueList<TextDecorations.Resolved> Decorations { get; init; } = [];
    }

    /// <summary>
    /// An atomic inline (CSS Display 3, Appendix A): a child box of the paragraph laid out by its own algorithm, one item of
    /// the line that is never broken. On the line it is its margin box (CSS 2.1 §10.8: "For replaced elements, inline-block
    /// elements, and inline-table elements, this is the height of their margin box").
    /// </summary>
    /// <param name="Box">The child box.</param>
    /// <param name="Fragment">Its fragment, once laid out at the paragraph's width; null while only measured.</param>
    /// <param name="Width">The width of its margin box, in points: its advance on the line.</param>
    public sealed record AtomicInline(Box Box, BoxFragment? Fragment, double Width) : Item
    {
        /// <summary>Its horizontal margins, in points.</summary>
        public double Margins => Box.Style.Margin.Horizontal.Points;

        /// <summary>
        /// Where its baseline lies below the top of its border box, in points, or null when it has none and its bottom margin
        /// edge sits on the line's baseline instead (CSS 2.1 §10.8.1, <c>vertical-align: baseline</c>). An image has none. A
        /// box laid out by another algorithm (an inline-block) has the baseline of its LAST line box (CSS 2.1 §10.8.1, the
        /// baseline of an inline-block; one with an <c>overflow</c> other than visible is refused by the front-end), found in its fragment through every block
        /// box and list item inside it, in normal flow: not inside a table, an image or another atomic inline, which have
        /// formatting contexts of their own; one without such a line has none (cases <c>iblk-badge</c>, <c>iblk-wrap</c>: the
        /// last of two and three lines; <c>iblk-inside</c>: the last item of a list counts, and a box holding only a table
        /// sits with its bottom margin edge on the baseline, the table's text above it; <c>iblk-swatch</c>: an empty one).
        /// The walk has its own stack, so a fragment tree of any depth costs no call frames.
        /// </summary>
        public double? Baseline => Box.Layout == LayoutAlgorithmId.Image || Fragment is null ? null : LastBaseline(Fragment);

        private static double? LastBaseline(BoxFragment fragment)
        {
            double? last = null;
            var pending = new Stack<(Fragment Fragment, double Top)>();
            pending.Push((fragment, 0));
            while (pending.Count > 0)
            {
                var (current, top) = pending.Pop();
                switch (current)
                {
                    case LineFragment line:
                        // The lines are met in document order, so the last one met is the last line.
                        last = top + line.Baseline;
                        break;
                    case BoxFragment box when box.Box.Layout == LayoutAlgorithmId.Flow || box.Box.Layout == LayoutAlgorithmId.Inline || box.Box.Layout == LayoutAlgorithmId.ListItem:
                        for (var index = box.Children.Count - 1; index >= 0; index--)
                        {
                            pending.Push((box.Children[index].Fragment, top + box.Children[index].Offset.Y));
                        }

                        break;
                }
            }

            return last;
        }
    }

    /// <summary>
    /// An edge of an inline group's box (<see cref="InlineGroup.Box"/>): the room its margin, border and padding take on one
    /// side, an item of the line of its own that the line breaker keeps with the group's first or last character
    /// (<see cref="ShapedGlyph.Edge"/>). It draws nothing and has no height: the group's part on the line paints the box.
    /// </summary>
    /// <param name="Group">The group.</param>
    /// <param name="Side">Which edge.</param>
    /// <param name="Width">The room it takes, in points.</param>
    public sealed record Edge(InlineGroup Group, InlineBoxEdge Side, double Width) : Item;

    /// <summary>The glyphs an item puts on the line breaker's runs: a run's own glyphs, for an atomic inline one glyph
    /// as wide as its margin box (<see cref="ShapedGlyph.AtomicInline"/>), for an edge of an inline box its stand-in
    /// (<see cref="ShapedGlyph.BoxEdge"/>).</summary>
    /// <param name="item">The item.</param>
    /// <returns>Its glyphs.</returns>
    public static ValueList<ShapedGlyph> GlyphsOf(Item item) => item switch
    {
        ShapedRun run => run.Glyphs,
        AtomicInline atomic => [ShapedGlyph.AtomicInline(atomic.Width)],
        Edge edge => [ShapedGlyph.BoxEdge(edge.Width, edge.Side)],
        _ => throw new InvalidOperationException($"Unknown line item {item.GetType().Name}."),
    };

    /// <summary>The strut of a paragraph's lines (CSS 2.1 §10.8.1): the paragraph's own font, resolved, and its text
    /// properties (font size and line height).</summary>
    /// <param name="Font">The paragraph's font.</param>
    /// <param name="Style">The paragraph's computed text properties.</param>
    public sealed record Strut(TrueTypeFont Font, TextStyle Style);

    /// <summary>
    /// The vertical extent of one inline box around the baseline (CSS 2.1 §10.8.1, "Leading and half-leading"; CSS
    /// Inline 3 §5.3). A is the font's ascent and D its descent, from its line metrics (<see cref="Fonts.FontMetrics.Line"/>:
    /// 'OS/2' typographic or 'hhea', as Chromium chooses), at the box's font size; the leading L is added
    /// half above A and half below D. With <c>line-height: normal</c> (the initial value) L is the font's line gap, so
    /// the box is ascent + descent + line gap high (Inline 3 §5.3: "the font's line gap metric may also be incorporated
    /// into A and D by adding half to each side as half-leading"); with any other value "L = 'line-height' - AD" (CSS 2.1
    /// §10.8.1), so the box is exactly the line height high ("Note. L may be negative."). Under
    /// <see cref="FontMetricRounding.WholePixels"/> A, D and the line gap are each rounded to whole pixels and the half
    /// above is floored to a whole pixel, the rest of L going below, as Chromium does.
    /// </summary>
    internal sealed record InlineExtent(double Ascent, double Descent, double LeadingAbove, double LeadingBelow)
    {
        /// <summary>How far the box's baseline lies above the line's baseline (<see cref="TextStyle.BaselineShift"/>).</summary>
        public double Shift { get; init; }

        public double Above => Ascent + LeadingAbove + Shift;
        public double Below => Descent + LeadingBelow - Shift;

        public static InlineExtent Of(TrueTypeFont font, double fontSize, LineHeight lineHeight, FontMetricRounding rounding)
        {
            if (rounding == FontMetricRounding.WindowsThousandthInches)
            {
                // THE RULE FOR A LINE BY THE WINDOWS METRICS: usWinAscent and usWinDescent each to the nearest thousandth of an
                // inch on its own, no line gap (FontMetricRounding.WindowsThousandthInches, case t2-wrap-7.5).
                var (winAscent, winDescent) = ThousandthInches.WindowsAscentDescent(font);
                var up = ThousandthInches.Nearest(font.Metrics.ToPoints(winAscent, fontSize));
                var down = ThousandthInches.Nearest(font.Metrics.ToPoints(winDescent, fontSize));
                var given = lineHeight.HeightFor(fontSize) is { } explicitHeight ? explicitHeight - (up + down) : 0;
                return new InlineExtent(up, down, given / 2, given - (given / 2));
            }

            var whole = rounding == FontMetricRounding.WholePixels;
            double Metric(int designUnits) =>
                whole ? CssPixels.Round(font.Metrics.ToPoints(designUnits, fontSize)) : font.Metrics.ToPoints(designUnits, fontSize);
            var metrics = font.Metrics.Line;
            var ascent = Metric(metrics.Ascender);
            var descent = Metric(-metrics.Descender);
            var leading = lineHeight.HeightFor(fontSize) is { } height ? height - (ascent + descent) : Metric(metrics.LineGap);
            var above = whole ? CssPixels.Floor(leading / 2) : leading / 2;
            return new InlineExtent(ascent, descent, above, leading - above);
        }

        /// <summary>The extent of a run's inline box, shifted by the run's <see cref="TextStyle.BaselineShift"/> (<see cref="Build"/>,
        /// THE RULE FOR A SHIFTED RUN ON THE LINE).</summary>
        public static InlineExtent OfRun(ShapedRun run, FontMetricRounding rounding) =>
            Of(run.Font, run.Run.Style.FontSize.Points, run.Run.Style.LineHeight, rounding) with { Shift = run.Run.Style.BaselineShift.Points };

        /// <summary>The extent of an atomic inline's margin box: above the baseline its top margin and its border box down to
        /// its baseline, below it the rest and its bottom margin; all of it above the baseline when it has no baseline
        /// (<see cref="AtomicInline.Baseline"/>; <see cref="Build"/>, THE RULE FOR AN ATOMIC INLINE ON THE LINE).</summary>
        public static InlineExtent OfMarginBox(AtomicInline atomic)
        {
            var (margin, height) = (atomic.Box.Style.Margin, atomic.Fragment?.Size.Height ?? 0);
            return atomic.Baseline is { } baseline
                ? new(margin.Top.Points + baseline, height - baseline + margin.Bottom.Points, 0, 0)
                : new(margin.Vertical.Points + height, 0, 0, 0);
        }
    }

    /// <summary>
    /// Builds the line box for one line. All inline boxes sit on one baseline (<c>vertical-align: baseline</c>);
    /// the line box reaches from the highest top to the lowest bottom among them (CSS 2.1 §10.8: "the line box
    /// height is the distance between the uppermost box top and the lowermost box bottom. (This includes the strut,
    /// as explained under 'line-height' below.)"): every line starts with the paragraph's strut, a box of no width with
    /// the paragraph's own font and line height, so no line is lower than the paragraph's line height.
    /// </summary>
    /// <remarks>
    /// Horizontally the line is placed by its paragraph's <c>text-align</c> (<see cref="LineJustification.Place"/>):
    /// moved right or to the centre, or justified by widening its word separators; an atomic inline is none (case
    /// <c>ii-align</c>: in "one", image, "two" the justified line widens only the space after "two").
    /// <para>THE RULE FOR AN ATOMIC INLINE ON THE LINE: its margin box sits with its bottom on the baseline and reaches as
    /// high above it as it is tall (CSS 2.1 §10.8, the margin box; §10.8.1, 'vertical-align': "baseline: Align the baseline
    /// of the box with the baseline of the parent box. If the box does not have a baseline, align the bottom margin edge
    /// with the parent's baseline"), as Chromium synthesizes the baseline of an image off its margin box's bottom edge (Blink
    /// <c>LogicalBoxFragment::BaselineMetrics</c>, core/layout/logical_box_fragment.cc). So it makes the line taller when it
    /// is taller than the strut's part above the baseline, never below it; its margins count above, below and beside it
    /// (case <c>ii-baseline</c>). An inline-block with a line inside has its last line's baseline on the line's baseline
    /// instead (<see cref="AtomicInline.Baseline"/>): its top margin and its border box down to that baseline count above
    /// the line's baseline, the rest of its border box and its bottom margin below it (case <c>iblk-badge</c>: a box of
    /// 29 px with 2 px border and 4 px padding around a 17 px line reaches 20 px above and 9 px below; the next line follows
    /// its bottom; <c>iblk-margin</c>: its vertical margins count on both sides).</para>
    /// <para>THE RULE FOR A SHIFTED RUN ON THE LINE: a run with a <see cref="TextStyle.BaselineShift"/> s has its own baseline s
    /// above the line's baseline (CSS 2.1 §10.8.1, <c>vertical-align</c>: the box is raised or lowered), and its inline box,
    /// the same extent as unshifted (its ascent and descent, and under a line height other than <c>normal</c> its
    /// half-leadings), moves with it: it reaches s further above the baseline and s less below it. The line box reaches from
    /// the highest top to the lowest bottom of all its boxes, the strut's among them, as for runs that are not shifted. So a
    /// raised run makes the line taller above its baseline, a lowered one below it, and only by what its own box passes the
    /// others'. Measured in Chromium 159 under a line height of 18pt (cases <c>va-shift</c>, <c>va-length</c>: 10.5 pt text
    /// raised 5.656 px is a line of 17 + 5.656 px above the baseline and 7 px below, 22.242 pt, where the strut alone is
    /// 18 pt; lowered 3.797 px, 17 px above and 10.797 px below) and under <c>normal</c> (cases <c>va-shift</c>,
    /// <c>va-elements</c>, <c>va-sizes</c>: 14 + 5.656 px above and 3 px below; a smaller sup's own box of 12 + 2 px raised
    /// 5.656 px reaches 17.656 px above). The run's glyphs and its decorations are drawn on its own baseline
    /// (<see cref="TextDecorations"/>: the underline of a <c>sup</c> lies under the raised text, case <c>va-decorated</c>).
    /// Its place on the line, its width and every break stay as they are (case <c>va-decorated</c>: a raised span at a
    /// line's start and across a soft wrap is raised on both lines).</para>
    /// </remarks>
    /// <param name="broken">The broken line.</param>
    /// <param name="runs">The paragraph's runs; <see cref="LineSegment.Run"/> indexes into it.</param>
    /// <param name="width">The width of the line box (the paragraph's content width).</param>
    /// <param name="align">The paragraph's text-align.</param>
    /// <param name="isLastLine">True for the paragraph's last line, which is never justified.</param>
    /// <param name="strut">The paragraph's strut, or null when the model gives the paragraph no text properties.</param>
    /// <param name="rounding">How the fonts' metrics are taken (the document's profile).</param>
    /// <para>A run's decorations are filled rectangles (<see cref="RuleFragment"/>) among the line's children, around the piece
    /// they decorate in painting order (<see cref="TextDecorations"/>, THE RULE FOR TEXT DECORATION LINES); they change neither
    /// the line's height nor its width.</para>
    /// <param name="empty">The paragraph's runs that put no glyph on any line and lie on this one (<see cref="EmptyRunsByLine"/>):
    /// their inline boxes count for the line's height all the same.</param>
    /// <param name="outlines">The glyph outlines decoded for the paragraph, for the gaps a decoration leaves around ink.</param>
    /// <returns>The line fragment with its text fragments, or the error of a glyph outline a decoration cannot read.</returns>
    /// <param name="advances">The advances the glyphs are drawn with (THE RULE FOR DRAWING WITHOUT KERNING).</param>
    /// <param name="lengths">Whether the line is placed on the grid of a thousandth of an inch (THE RULE FOR A LINE'S START ON
    /// THE GRID).</param>
    public static Result<LineFragment, Error> Build(
        TextLine broken, IReadOnlyList<Item> runs, double width, TextAlign align, bool isLastLine, Strut? strut, FontMetricRounding rounding, InkOutlines outlines, IReadOnlyList<ShapedRun>? empty = null,
        LengthRounding lengths = LengthRounding.Exact, TextAdvances advances = TextAdvances.Shaped)
    {
        var (line, offset) = LineJustification.Place(broken, width, align, isLastLine);
        if (lengths == LengthRounding.ThousandthInches && align is TextAlign.Right or TextAlign.Center)
        {
            // THE RULE FOR A LINE'S START ON THE GRID (LengthRounding.ThousandthInches, cases t1-width-*, t2-wrap-*, t4-box):
            // the line's width measured on its own, each run to the nearest thousandth of an inch (MeasuredAlone); aligned right, the content width to the nearest thousandth less it;
            // centred, half the free width to the nearest thousandth. The content left is put on the grid with the line once
            // the page is known (InlineBoxPixels).
            var measured = ThousandthInches.Nearest(MeasuredAlone(broken, runs, advances));
            offset = align == TextAlign.Right ? ThousandthInches.Nearest(width) - measured : ThousandthInches.Nearest((width - measured) / 2);
        }

        var pieces = line.Segments
            .Select(segment => (Segment: segment, Run: runs[segment.Run]))
            .Select(piece => (piece.Segment, piece.Run, Extent: piece.Run switch
            {
                ShapedRun run => InlineExtent.OfRun(run, rounding),
                AtomicInline atomic => InlineExtent.OfMarginBox(atomic),

                // An edge of an inline box has no height of its own (THE INLINE BOX STYLE).
                Edge => null,
                _ => throw new InvalidOperationException($"Unknown line item {piece.Run.GetType().Name}."),
            }))
            .ToImmutableArray();
        ImmutableArray<InlineExtent> extents = [.. pieces.Where(piece => piece.Extent is not null).Select(piece => piece.Extent!),
            .. (empty ?? []).Select(run => InlineExtent.OfRun(run, rounding)),
            .. strut is { } own ? [InlineExtent.Of(own.Font, own.Style.FontSize.Points, own.Style.LineHeight, rounding)] : Array.Empty<InlineExtent>()];
        if (pieces.Length > 0 && pieces.All(piece => piece.Run is Edge))
        {
            // A line of empty inline boxes alone (InlineLayout.OnlyEdges): "Empty inline elements generate empty inline boxes,
            // but these boxes still have margins, padding, borders and a line height, and thus influence the line box height
            // calculation" (CSS 2.1 §10.8). Measured only with the paragraph's own font (case ib-empty-alone), where the strut
            // gives the line its height; a paragraph without text properties has no strut and takes the boxes' own.
            var boxes = pieces.Select(piece => piece.Run.Groups[^1]).Select(group => (group.Node, Extent: InlineExtent.Of(group.Font, group.Node.Style.FontSize.Points, group.Node.Style.LineHeight, rounding))).ToList();
            if (extents.Length == 0)
            {
                extents = [.. boxes.Select(box => box.Extent)];
            }
            else if (boxes.FirstOrDefault(box => box.Extent.Above > extents.Max(extent => extent.Above) + 1e-9 || box.Extent.Below > extents.Max(extent => extent.Below) + 1e-9) is { Node: { } taller })
            {
                return Result<LineFragment, Error>.Failure(LayoutErrors.InlineBox(taller, "an empty inline box alone on a line, with a font or line height that reaches above or below the paragraph's, is not drawn in this version; give it the paragraph's font size, or put text beside it"));
            }
        }


        var above = extents.Max(extent => extent.Above);
        var below = extents.Max(extent => extent.Below);
        var children = ImmutableArray.CreateBuilder<PlacedFragment>(pieces.Length);
        var groups = new LineGroups(above, rounding);
        var cuts = ImmutableArray.CreateBuilder<TextDecorations.Cut>();
        var x = offset;

        // The line's last piece of drawn text carries the word break the line ends at (TextLine.EndsAtWordBreak), for a
        // back-end that writes the text as well as the glyphs.
        var wordBreakAt = broken.EndsAtWordBreak ? pieces.ToList().FindLastIndex(piece => piece.Run is ShapedRun && piece.Segment.Glyphs.Any(glyph => !glyph.IsInvisible)) : -1;
        var at = -1;
        foreach (var (segment, item, extent) in pieces)
        {
            at++;
            var firstChild = children.Count;
            if (item is Edge edge)
            {
                // The edge's margin lies outside the box: the part's area starts after the start margin and ends before the end
                // margin.
                var box = edge.Group.Box!;
                var (left, right) = edge.Side == InlineBoxEdge.Start ? (x + box.MarginLeft.Points, x + segment.Width) : (x, x + segment.Width - box.MarginRight.Points);
                groups.Piece(item.Groups, firstChild, firstChild, left, right);
                groups.Edge(edge);
                x += segment.Width;
                continue;
            }

            // The baseline lies `above` below the line's top, a run's own baseline its shift above that; the piece's top edge
            // is its ascent above its own baseline. An atomic inline's border box lies inside its margin box, whose bottom is
            // on the baseline. Text inside an inline box is moved to whole pixels of the page only once the page is known
            // (InlineBoxPixels).
            children.Add(item switch
            {
                AtomicInline { Fragment: { } fragment } atomic => new PlacedFragment(
                    new Point(x + atomic.Box.Style.Margin.Left.Points, above - (extent!.Above - atomic.Box.Style.Margin.Top.Points)), fragment),
                ShapedRun run => new PlacedFragment(
                    new Point(x, above - extent!.Shift - extent.Ascent), new TextFragment(run.Run, run.Font, extent.Ascent, advances == TextAdvances.MeasuredKernedDrawnPlain ? Drawn(segment.Glyphs, run.Font, run.Run.Style.FontSize.Points) : segment.Glyphs, new Size(segment.Width, extent.Ascent + extent.Descent)) { EndsAtWordBreak = at == wordBreakAt }),
                _ => throw new InvalidOperationException("An atomic inline is placed on a line only once it is laid out."),
            });
            if (item is ShapedRun { Decorations.Count: > 0 } decorated)
            {
                // The piece's text was added last: its underlines and overlines go before it, its line-throughs after it.
                var ink = new TextDecorations.Ink(decorated.Font, decorated.Run.Style.FontSize.Points, decorated.Run.Style.DecorationSkipInk, outlines);
                var lines = TextDecorations.Of(decorated.Decorations, x, segment, above - extent!.Shift, extent.Ascent, rounding, ink);
                if (lines.IsFailure)
                {
                    return Result<LineFragment, Error>.Failure(lines.Error.WithSource(decorated.Run.Source));
                }

                children.InsertRange(children.Count - 1, lines.Value.Before);
                if (ink.SkipInk == TextDecorationSkipInk.Auto && decorated.Decorations.Any(resolved => resolved.Decoration.Line != TextDecorationLine.LineThrough))
                {
                    cuts.Add(new TextDecorations.Cut(children.Count - 1, lines.Value.Before.Count, decorated.Decorations, x, segment, above - extent.Shift, extent.Ascent, rounding, ink));
                }

                children.AddRange(lines.Value.After);
            }

            groups.Piece(item.Groups, firstChild, children.Count, x, x + segment.Width);
            x += segment.Width;
        }

        var parts = groups.End();

        // THE RULE FOR AN INLINE BOX OVER LINES, its limit, measured against Chromium's print: a line that ends at a shown soft
        // hyphen inside a box is shaped again here without its hyphen.
        if (pieces.FirstOrDefault(piece => piece.Run is ShapedRun && piece.Segment.Glyphs.Count > 0 && piece.Segment.Glyphs[^1].Text.EndsWith('\u00AD') && piece.Run.Groups.Any(group => group.Node.Box is not null)) is { Run: { } hyphenated })
        {
            return Result<LineFragment, Error>.Failure(LayoutErrors.InlineBox(hyphenated.Groups.Last(group => group.Node.Box is not null).Node, "it breaks over two lines at a soft hyphen, which this version does not draw; leave out the soft hyphen or keep the word on one line"));
        }

        return Result<LineFragment, Error>.Success(new LineFragment(new Size(x, above + below), children.ToImmutable()) { Baseline = above, Groups = parts, InkCuts = cuts.ToImmutable() });
    }

    /// <summary>
    /// THE RULE FOR A LINE MEASURED ON ITS OWN (<see cref="LengthRounding.ThousandthInches"/>): a line's width for its alignment
    /// is the width of its own text shaped alone, the spaces that hang at its end included (README of the reference,
    /// "Spaces"): the pairs between its own glyphs count, the pair of its last letter and the space after it too, and none
    /// with the first glyph of the next line. The paragraph's glyphs do not give that at a soft wrap: the last glyph carries
    /// its pair with the next line's first, and the line breaker shapes a line's end again without the space after it.
    /// So each piece of a run on the line is shaped again here, at the run's size; a font with a <c>kern</c> table is taken at
    /// its glyphs' own advances (<see cref="TextAdvances.MeasuredKernedDrawnPlain"/>). Cases <c>t2-wrap-sentences-*</c>, the
    /// wrapped right-aligned first lines: <c>Award Vote Yearly </c> at 8 pt is 911 thousandths with the pair of <c>y</c>
    /// and the space (913 without it), <c>AVAVAV WAVE </c> at 9 pt 891 (886 with its space kerned with the next line's
    /// <c>A</c>). Kerning stops at a run: a line of several runs is the sum of its pieces, each measured on its own to the
    /// nearest thousandth of an inch, also when the runs have one font (case <c>text-kern-runs</c>: <c>AV</c> at 14 pt as
    /// one run 18.216, as two runs 19.008, which is <c>A</c> and <c>V</c> each to the nearest thousandth).
    /// </summary>
    private static double MeasuredAlone(TextLine line, IReadOnlyList<Item> runs, TextAdvances advances)
    {
        var width = 0.0;
        foreach (var segment in line.Segments)
        {
            var text = string.Concat(segment.Glyphs.Where(glyph => !glyph.IsLineBreak).Select(glyph => glyph.Text));
            if (runs[segment.Run] is not ShapedRun run || text.Length == 0)
            {
                width += segment.Width + segment.Glyphs.Sum(glyph => glyph.Overhang);
                continue;
            }

            var size = run.Run.Style.FontSize.Points;
            var shaped = Shaper.Shape(text, run.Font, ShapingSize.Exact(size), ShapingFeatures.Default);
            width += ThousandthInches.Nearest(shaped.IsFailure ? segment.Width + segment.Glyphs.Sum(glyph => glyph.Overhang)
                : advances == TextAdvances.MeasuredKernedDrawnPlain && run.Font.Layout.Kerning.Subtables.Count > 0
                    ? shaped.Value.Sum(glyph => run.Font.Metrics.ToPoints(run.Font.AdvanceWidth(glyph.Glyph), size))
                    : shaped.Value.Sum(glyph => glyph.Advance));
        }

        return width;
    }

    /// <summary>
    /// THE RULE FOR DRAWING WITHOUT KERNING (<see cref="TextAdvances.MeasuredKernedDrawnPlain"/>, as ReportViewer draws a
    /// line): every glyph at its own advance width in thousandths of an em cut to a whole number, without kerning, so a
    /// kerned line is drawn wider than it was measured (case <c>t1-width-14</c>: <c>AVAVAV</c> measured 53.064 pt, drawn
    /// 56.864 pt). A forced break and an invisible character keep their advance.
    /// </summary>
    private static ValueList<ShapedGlyph> Drawn(ValueList<ShapedGlyph> glyphs, TrueTypeFont font, double fontSize) =>
        [.. glyphs.Select(glyph => glyph.IsLineBreak || glyph.IsInvisible || glyph.IsAtomicInline || glyph.Edge != InlineBoxEdge.None
            ? glyph
            : glyph with { Advance = Math.Truncate((font.AdvanceWidth(glyph.Glyph) * 1000.0 / font.Metrics.UnitsPerEm) + 1e-9) * fontSize / 1000 })];

    /// <summary>
    /// The parts of the inline groups on one line (<see cref="LineGroupPart"/>), built in one pass over the line's pieces:
    /// a group's part opens at the first piece in it and closes before the first piece outside it, so the parts nest as
    /// the groups do. THE RULE FOR A LINK'S AREA (as Chromium 159's print writes a link: one rectangle per line part of
    /// it): in the inline direction from the start of the group's first piece on the line
    /// to the end of its last, so a space removed at the line's end is outside it and a space between two of its pieces
    /// inside it; in the block direction from the ascent of the group's own font above the group's own baseline to its
    /// descent below it, at the group's font size and under the profile's font metric rounding, whatever the sizes of the
    /// runs inside it (Chromium: a 14 pt run inside a link of 10.5 pt text does not make its rectangle taller), and over
    /// the border box of every box inside it on the line: one area per line part, the link being one thing to click,
    /// where Chromium writes one rectangle before the box, one at its border box and one after it (case
    /// <c>ib-link-span-inside</c>, a listed difference; ISO 32000-1 §12.5.6.5 lets a <c>/Rect</c> be any rectangle). A
    /// link with a box of its own has the box's border box on the line as its area, as Chromium writes a link styled as a
    /// button (cases <c>ib-link-button</c>, <c>ib-link-button-break</c>, <c>ib-link-cell</c>). The group's own baseline is
    /// the line's, raised or lowered by the group's baseline shift: a link inside a <c>sup</c> or a <c>sub</c>, or itself
    /// raised, has its area around its shifted text, as Chromium writes its rectangle (cases <c>va-link</c>, <c>va-sub</c>,
    /// <c>va-decorated</c>), and so has the border box of an inline box on a raised element (<c>va-box</c>). The edges are
    /// exact, not rounded to whole pixels as Chromium writes them: they are not printed.
    /// <para>THE RULE FOR AN INLINE BOX OVER LINES (<c>box-decoration-break: slice</c>, CSS Fragmentation 3 §5.4): a group with a
    /// box has a part on each line it lies on, its border box from its first to its last piece there; the start edge (left
    /// margin, border and padding) lies in the first part only and the end edge in the last only, each where the line
    /// breaker put it (THE RULE FOR AN INLINE BOX'S EDGES IN A LINE), and the top and bottom padding and border on every
    /// part. As Chromium prints it: a box from "aa" to "ff" over two lines paints 54..98.25 pt and 18..73.5 pt, a box inside
    /// it its own parts over them (case <c>ib-break-nested</c>); a box whose first character is a space at the end of a line
    /// paints its start padding alone on that line, 82.5..87 pt after the word, and its text from the next line's start;
    /// one whose last character is a space there ends its background 3 pt (its padding) after the last glyph, the space
    /// carrying none (<c>ib-break-space</c>); centred and right-aligned lines place each part with the line
    /// (<c>ib-break-align</c>) and a justified line a box goes on from is widened by its room as any justified line, its
    /// edges no expansion opportunity (<c>ib-justify-padding</c>, <c>ib-justify-two</c>, <c>ib-justify-place</c>; where a box
    /// ends 1/64 px past the page area Chromium shrinks the page: <c>ib-break-justify</c>, listed); a fractional top padding moves the text of every part by its own rounding
    /// (<c>ib-break-fraction</c>); between two lines over a page break, a part on each page (<c>ib-break-page</c>).</para>
    /// </summary>
    private sealed class LineGroups(double baseline, FontMetricRounding rounding)
    {
        /// <summary>The open parts, outermost first: the group, its first child, its left and right edges, where it stands in
        /// <see cref="parts"/>, and whether its start and end edge lie on this line.</summary>
        private readonly List<(Group Group, int First, double Left, double Right, int Part, bool Start, bool End)> open = [];
        private readonly List<LineGroupPart> parts = [];

        /// <summary>The end (exclusive) of the children of the last piece.</summary>
        private int lastEnd;

        /// <summary>A piece of the line: its groups, its children <paramref name="first"/> up to before <paramref name="end"/>,
        /// and its left and right edges.</summary>
        public void Piece(ValueList<Group> groups, int first, int end, double left, double right)
        {
            var common = 0;
            while (common < open.Count && common < groups.Count && open[common].Group.Node.Id == groups[common].Node.Id)
            {
                common++;
            }

            Close(common);
            for (var index = open.Count; index < groups.Count; index++)
            {
                // A part is added when it opens, so outer parts come before the parts inside them; its area and count are set
                // when it closes.
                open.Add((groups[index], first, left, right, parts.Count, false, false));
                parts.Add(new LineGroupPart(groups[index].Node, default, first, 0));
            }

            for (var index = 0; index < open.Count; index++)
            {
                open[index] = open[index] with { Right = right };
            }

            lastEnd = end;
        }

        /// <summary>The edge of an inline box, just passed to <see cref="Piece"/>: its group is the innermost open part.</summary>
        public void Edge(Edge edge) =>
            open[^1] = edge.Side == InlineBoxEdge.Start ? open[^1] with { Start = true } : open[^1] with { End = true };

        /// <summary>The group's own baseline below the line's top: the line's baseline, raised or lowered by the group's
        /// <see cref="TextStyle.BaselineShift"/> (THE RULE FOR A SHIFTED RUN ON THE LINE). A group on a raised or lowered
        /// element, or inside one, has the element's shift in its style, as its text has.</summary>
        private double BaselineOf(Group group) => baseline - group.Node.Style.BaselineShift.Points;

        /// <summary>The top of a group's border box below the line's top: its font's ascent above its own baseline, then its
        /// top padding and border.</summary>
        private double BorderTop(Group group)
        {
            var (style, box) = (group.Node.Style, group.Node.Box!);
            var extent = InlineExtent.Of(group.Font, style.FontSize.Points, style.LineHeight, rounding);
            return BaselineOf(group) - extent.Ascent - box.Padding.Top.Points - box.Border.Top.Width.Points;
        }

        /// <summary>Closes every part still open after the last piece.</summary>
        public ValueList<LineGroupPart> End()
        {
            Close(0);
            return [.. parts];
        }

        private void Close(int keep)
        {
            while (open.Count > keep)
            {
                var (group, first, left, right, part, start, end) = open[^1];
                open.RemoveAt(open.Count - 1);
                var style = group.Node.Style;
                var extent = InlineExtent.Of(group.Font, style.FontSize.Points, style.LineHeight, rounding);
                Rect? own = group.Node.Box is { } box ? BorderBox(group, box, left, right, extent) : null;
                parts[part] = new LineGroupPart(group.Node, own ?? Area(group, part, left, right, extent), first, lastEnd - first)
                {
                    Box = own,
                    HoldsStart = start,
                    HoldsEnd = end,
                };
            }
        }

        /// <summary>The area of the part of a group without a box of its own (THE RULE FOR A LINK'S AREA): from its first to
        /// its last piece, from its font's ascent above its own baseline to its descent below it, and in the block direction also over the border box of every
        /// box inside it on the line, the parts after <paramref name="part"/> (they close before it).</summary>
        private Rect Area(Group group, int part, double left, double right, InlineExtent extent)
        {
            var (top, bottom) = (BaselineOf(group) - extent.Ascent, BaselineOf(group) + extent.Descent);
            for (var inner = part + 1; inner < parts.Count; inner++)
            {
                if (parts[inner].Box is { } box)
                {
                    (top, bottom) = (Math.Min(top, box.Origin.Y), Math.Max(bottom, box.Origin.Y + box.Size.Height));
                }
            }

            return new Rect(new Point(left, top), new Size(right - left, bottom - top));
        }

        /// <summary>
        /// The border box of a group's box on the line (THE RULE FOR AN INLINE BOX OVER LINES): in the inline direction from
        /// after its start margin, or from its first piece on the line where its start edge lies on an earlier line, to before
        /// its end margin, or to the end of its last piece where its end edge lies on a later line, in the block direction from its top border and padding above its font's ascent to its bottom
        /// padding and border below its descent (CSS 2.1 §10.6.1: the height of an inline box's content area is that of its
        /// font, and its vertical padding, border and margin start from it), exact: under
        /// <see cref="InlineBoxSnapping.WholePixels"/> its edges are put on whole pixels of the page once the page is known
        /// (<see cref="InlineBoxPixels"/>).
        /// </summary>
        private Rect BorderBox(Group group, InlineBoxStyle box, double left, double right, InlineExtent extent)
        {
            var top = BorderTop(group);
            var bottom = BaselineOf(group) + extent.Descent + box.Padding.Bottom.Points + box.Border.Bottom.Width.Points;
            return new Rect(new Point(left, top), new Size(right - left, bottom - top));
        }
    }

    /// <summary>
    /// The runs that put no glyph on any line, each with the line it lies on (THE RULE FOR AN ELEMENT'S START AT A BREAK).
    /// The HTML front-end writes a run without glyphs where an inline element opens, in the element's style, as the model has
    /// no inline box: "Empty inline elements generate empty inline boxes, but these boxes still have margins, padding, borders
    /// and a line height, and thus influence the line box height calculation just like elements with content" (CSS 2.1
    /// §10.8). Such a start lies on the line of the element's first content, as Chromium breaks a line after an element's end
    /// but never after its start (Blink <c>LineBreaker::HandleOpenTag</c>, measured on Chromium 159): in <c>aaaa &lt;span
    /// style="line-height: 30pt"&gt;bbb&lt;/span&gt;</c> wrapped before "bbb" the first line keeps its own height (case
    /// <c>ib-start-at-break</c>). Its content is the item after it when that item is a run in its style or in a group it does not
    /// lie in, the start of another element (a run without glyphs or a start edge, taken as one nested in it) or an atomic
    /// inline, whatever its style (the image that starts an underlined element has none of its decoration); a collapsible
    /// space that ends the line before puts the start on that line (<c>aaaa&lt;span style="line-height: 30pt"&gt;
    /// bbb&lt;/span&gt;</c> raises both lines). An element without content (the front-ends give it a group of its own, so
    /// what follows does not lie in it) lies with what stands before it in its parent, and where it stands first in its
    /// parent, where its parent starts; after a forced break on the line after the break; after a paragraph's last forced break, where
    /// no line follows, on none (<c>a&lt;br&gt;&lt;span style="line-height: 30pt"&gt;&lt;/span&gt;</c> is one line of its own
    /// height). A run whose glyphs all collapse at a line edge (a span of one space) lies with what stands before it. Edges of
    /// inline boxes are placed by the line breaker (<c>BreakableSegments</c>, THE RULE FOR AN INLINE BOX'S EDGES IN A LINE)
    /// and count here only as an element's start.
    /// </summary>
    /// <param name="lines">The paragraph's lines.</param>
    /// <param name="runs">The paragraph's runs.</param>
    /// <returns>Per line, the runs without glyphs that lie on it.</returns>
    public static IReadOnlyList<IReadOnlyList<ShapedRun>> EmptyRunsByLine(IReadOnlyList<TextLine> lines, IReadOnlyList<Item> runs)
    {
        // One pass over the segments and one over the runs (each chain of starts looked ahead once): linear in the paragraph.
        var firstLineOf = new int?[runs.Count];
        var lastLineOf = new int?[runs.Count];
        var startsWithSpace = new bool[runs.Count];
        for (var line = 0; line < lines.Count; line++)
        {
            foreach (var segment in lines[line].Segments)
            {
                if (firstLineOf[segment.Run] is null)
                {
                    firstLineOf[segment.Run] = line;
                    startsWithSpace[segment.Run] = segment.Glyphs is [{ Text: " " }, ..];
                }

                lastLineOf[segment.Run] = line;
            }
        }

        var byLine = Enumerable.Range(0, lines.Count).Select(_ => new List<ShapedRun>()).ToList();
        var (current, afterBreak) = (0, false);
        for (var run = 0; run < runs.Count && lines.Count > 0; run++)
        {
            if (runs[run] is Edge)
            {
                continue;
            }

            if (lastLineOf[run] is { } line)
            {
                // A run on several lines: what stands after it stands on its last line, or on the next after a forced break.
                current = line;
                afterBreak = runs[run] is ShapedRun { Glyphs: [.., { IsLineBreak: true }] };
                continue;
            }

            if (runs[run] is not ShapedRun empty)
            {
                continue;
            }

            if (empty.Glyphs.Count > 0)
            {
                Place(empty, null);
                continue;
            }

            if (Ended(run, out var after))
            {
                // An element without content, with what stands before it; so are the elements without content inside it.
                for (; run < after; run++)
                {
                    Place((ShapedRun)runs[run], null);
                }

                run--;
                continue;
            }

            // A chain of starts shares the line of the content after its last start; an element without content inside the
            // chain lies there too, with the start before it (its parent's, or that of an element without content before it).
            var (last, next) = (run, run + 1);
            while (next < runs.Count && runs[next] is ShapedRun { Glyphs.Count: 0 } && Inside(runs[last], runs[next]))
            {
                if (Ended(next, out after))
                {
                    next = after;
                }
                else
                {
                    last = next++;
                }
            }

            var content = next < runs.Count ? ContentLine(runs[last], next) : null;
            for (; run < next; run++)
            {
                Place((ShapedRun)runs[run], content);
            }

            run--;
        }

        return byLine;

        void Place(ShapedRun empty, int? content)
        {
            var line = content ?? (afterBreak ? current + 1 : current);
            if (line < lines.Count)
            {
                byLine[line].Add(empty);
            }
        }

        // The line of the content that the start before the item opens, or null when that element has none. The item lies
        // in the start's groups: a start whose element ends before it is one without content (Ended).
        int? ContentLine(Item start, int item)
        {
            var opens = runs[item] switch
            {
                Edge edge => edge.Side == InlineBoxEdge.Start,
                ShapedRun text => text.Groups.Count > start.Groups.Count || text.Run.Style == ((ShapedRun)start).Run.Style,
                AtomicInline => true,
                _ => false,
            };
            if (!opens)
            {
                return null;
            }

            if (afterBreak)
            {
                return current + 1;
            }

            var spaceEnds = runs[item] is ShapedRun { Glyphs: [{ Text: " " }, ..] } && !startsWithSpace[item];
            return firstLineOf[item] is { } first && !(spaceEnds && first > current) ? first : current;
        }

        // Whether the start is that of an element without content that ends before the item after it, with the index of
        // that item: its run lies in a group (the front-end gives such an element one of its own) that holds runs without
        // glyphs only.
        bool Ended(int start, out int after)
        {
            after = start + 1;
            while (after < runs.Count && runs[after] is ShapedRun { Glyphs.Count: 0 } && Inside(runs[start], runs[after]))
            {
                after++;
            }

            return runs[start].Groups.Count > 0 && (after == runs.Count || !Inside(runs[start], runs[after]));
        }

        static bool Inside(Item start, Item item) =>
            item.Groups.Count >= start.Groups.Count && Enumerable.Range(0, start.Groups.Count).All(index => item.Groups[index].Node == start.Groups[index].Node);
    }
}

/// <summary>
/// The CSS pixel, 1/96 inch = 0.75 pt (CSS Values 4 §6.2), and rounding lengths in points to whole pixels, as Chromium
/// does where it keeps whole pixels (<see cref="FontMetricRounding.WholePixels"/>).
/// </summary>
internal static class CssPixels
{
    /// <summary>Points per CSS pixel.</summary>
    public const double Points = 0.75;

    /// <summary>A length rounded to the nearest whole pixel, half away from zero (C's <c>lroundf</c>, which Chromium
    /// uses).</summary>
    /// <param name="points">The length in points.</param>
    /// <returns>The rounded length in points.</returns>
    public static double Round(double points) => Math.Round(points / Points, MidpointRounding.AwayFromZero) * Points;

    /// <summary>A length floored to a whole pixel (<c>LayoutUnit::Floor</c>, layout_unit.h). A length a hair below a whole pixel only
    /// because points do not hold every pixel value exactly counts as that pixel.</summary>
    /// <param name="points">The length in points.</param>
    /// <returns>The floored length in points.</returns>
    public static double Floor(double points) => Math.Floor(points / Points + 1e-9) * Points;
}
