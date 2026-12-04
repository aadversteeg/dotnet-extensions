using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Ave.Extensions.Documents.Core;
using Ave.Extensions.Documents.DocumentModel;
using Ave.Extensions.Documents.Fonts;
using Ave.Extensions.Documents.Typesetting;
using Ave.Extensions.Documents.Typesetting.LineBreaking;
using Ave.Extensions.ErrorPaths;
using Ave.Extensions.ErrorPaths.Functional;
using Ave.Extensions.Functional;

namespace Ave.Extensions.Documents.Layout;

/// <summary>
/// The inline formatting context: sets a box's inline runs in lines ("boxes are laid out horizontally, one after
/// the other, beginning at the top of a containing block", CSS 2.1 §9.4.2), and splits the paragraph between
/// lines when the page is full.
/// </summary>
public static class InlineLayout
{
    /// <summary>The Inline algorithm; see <see cref="LayoutAlgorithm"/> for the contract.</summary>
    /// <remarks>
    /// Steps: resolve every run to text (a page counter becomes the number of the page being laid out, or the page
    /// count, from <see cref="LayoutEnvironment.Page"/>) → collapse white space by each run's mode (CSS Text 3 §4.1.1) → resolve each run's
    /// font and shape the runs that share a font as one text (<see cref="ShapingGroups"/>) → break into lines (greedy, at UAX #14 opportunities) → stack line boxes from the line the
    /// token names until the next one does not fit. A page break may fall between any two lines (class B
    /// breakpoints, CSS Fragmentation 3 §4.1), under <c>orphans</c> and <c>widows</c> (<see cref="BreakWhereFull"/>).
    /// The token stays a plain number, and the result depends only on the arguments: on the next page the lines are
    /// those of the paragraph at that page's width. Within one pagination a paragraph that is cut keeps its shaped runs
    /// and lines until it ends (<see cref="ParagraphStore"/>), so a paragraph over many pages is shaped and broken once
    /// per width, not once per page. LIMIT: a paragraph that contains a page counter AND breaks
    /// across pages is broken into lines again on the next page with that page's number, so if the number's width
    /// changes the wrapping, a line may repeat or be skipped at the break.
    /// </remarks>
    /// <param name="environment">The fonts, algorithms and current page.</param>
    /// <param name="box">A box whose children are inline runs and atomic inlines (<see cref="LineBoxes.AtomicInline"/>).</param>
    /// <param name="space">The space on the current page.</param>
    /// <param name="incoming">An <see cref="InlineBreakToken"/>, or null to start.</param>
    /// <returns>The fragment and continuation, NoRoom, or an error (missing font or glyph, with the run's location).</returns>
    public static Result<LayoutResult, Error> Layout(LayoutEnvironment environment, Box box, ConstraintSpace space, BreakToken? incoming)
    {
        if (incoming is not null && InvalidToken(incoming) is { } reason)
        {
            return Result<LayoutResult, Error>.Failure(LayoutErrors.InvalidBreakToken(box, incoming, reason));
        }

        var start = (InlineBreakToken?)incoming ?? new InlineBreakToken(0);

        // A first line taller than the page area that starts the page is sliced when the profile says so (MonolithicSlices).
        var atPageStart = SlicedBox.ContentIsAtPageStart(box.Style, space, incoming);
        var slices = MonolithicSlices.Apply(environment, atPageStart);

        // A paragraph the pagination cut on an earlier page gets its shaped runs, and its lines at the same width, from the
        // store (ParagraphStore): the same as shaping and breaking it again.
        var store = environment.Paragraphs;
        var kept = store.Find(box) is { } found && found.ShapedIn(environment) ? found : null;
        ParagraphStore.Paragraph? used = null;
        var result = Shaped(environment, box, kept).OnSuccessBind(shaped =>
            SlicedBox.Layout(box, space, incoming, start, (width, height, breakAt) =>
                Broken(environment, box, shaped.Items, shaped.Strut, kept, width).OnSuccessBind(paragraph =>
                {
                    used = paragraph;
                    return StackLines(paragraph, box, start, slices, atPageStart, environment.Profile, height, breakAt switch
                    {
                        null => null,
                        InlineEarlyBreak line => line,
                        _ => throw new ArgumentException($"Inline received a {breakAt.GetType().Name} it did not report.", nameof(space)),
                    });
                })));

        // A paragraph that ends here lets go of what was kept for it; one that is cut keeps its lines for the next page.
        if (result.IsSuccess && result.Value is LayoutResult.Placed placed)
        {
            if (placed.Continuation is null)
            {
                store.Drop(box);
            }
            else if (used is not null && store.Keeps && (kept is not null || ParagraphStore.CanKeep(environment, box)))
            {
                store.Keep(used);
            }
        }

        return result;
    }

    /// <summary>The paragraphs shaped by <see cref="Layout"/> on this thread: each call that shapes its paragraph rather
    /// than taking it from the store counts one.</summary>
    [ThreadStatic]
    internal static long ParagraphsShaped;

    /// <summary>The paragraph's items with their decoration fonts, and its strut: the kept ones when
    /// <paramref name="kept"/> is given, else shaped.</summary>
    private static Result<(IReadOnlyList<LineBoxes.Item> Items, LineBoxes.Strut? Strut), Error> Shaped(LayoutEnvironment environment, Box box, ParagraphStore.Paragraph? kept)
    {
        if (kept is not null)
        {
            return Result<(IReadOnlyList<LineBoxes.Item> Items, LineBoxes.Strut? Strut), Error>.Success((kept.Items, kept.Strut));
        }

        ParagraphsShaped++;
        return ShapeRuns(environment, box).OnSuccessBind(shaped => WithDecorationFonts(environment, shaped)).OnSuccessBind(items =>
            StrutOf(environment, box).OnSuccessMap(strut => (items, strut)));
    }

    /// <summary>The paragraph laid out at a content width: its atomic inlines laid out, its lines broken and the runs
    /// without glyphs found per line. The kept paragraph when it was broken for this width in this environment.</summary>
    private static Result<ParagraphStore.Paragraph, Error> Broken(
        LayoutEnvironment environment, Box box, IReadOnlyList<LineBoxes.Item> items, LineBoxes.Strut? strut, ParagraphStore.Paragraph? kept, double width) =>
        kept is not null && kept.BrokenFor(environment, width)
            ? Result<ParagraphStore.Paragraph, Error>.Success(kept)
            : LaidOut(environment, items, width).OnSuccessBind(runs => BreakLines(runs, width, box.Style, environment.Profile).OnSuccessMap(lines =>
                new ParagraphStore.Paragraph(box, environment.Fonts, environment.Algorithms, environment.Profile, width, items, strut, runs, lines, LineBoxes.EmptyRunsByLine(lines, runs))));

    /// <summary>Why a paragraph cannot resume from <paramref name="token"/>, or null when it can: a token of another
    /// algorithm, a negative line index, or a height shown that no slices can have shown (negative, not finite, or shown
    /// without a slice). A line index past the last line is a position the paragraph can be given: the next page breaks
    /// its lines again in that page's width, and the paragraph is then complete. A height shown that is the line's whole
    /// height or more is refused where the line is known, by <see cref="MonolithicSlices.Next"/>.</summary>
    private static string? InvalidToken(BreakToken token) => token switch
    {
        not InlineBreakToken => "it is the token of another layout algorithm",
        InlineBreakToken { LineIndex: < 0 } line => $"line {line.LineIndex} is outside the paragraph",
        InlineBreakToken line when !(line.Consumed >= 0 && double.IsFinite(line.Consumed)) => $"a box cannot have shown {InvariantNumber.Format(line.Consumed)}pt of its height",
        InlineBreakToken line when !(line.Shown >= 0 && double.IsFinite(line.Shown)) || line.Slices < 0 || (line.Shown > 0) != (line.Slices > 0) =>
            $"{line.Slices} slices cannot have shown {InvariantNumber.Format(line.Shown)}pt of a line",
        _ => null,
    };

    /// <summary>The paragraph's runs with the fonts of their decorations resolved (<see cref="LineBoxes.ShapedRun.Decorations"/>),
    /// each like a run's own font: a missing font is the error a run would get, at the run's source. Only layout draws the
    /// lines, so measuring does not resolve them.</summary>
    private static Result<IReadOnlyList<LineBoxes.Item>, Error> WithDecorationFonts(LayoutEnvironment environment, IReadOnlyList<LineBoxes.Item> items) =>
        items.TraverseAll(item => item is LineBoxes.ShapedRun { Run.Style.Decorations.Count: > 0 } run
                ? run.Run.Style.Decorations
                    .TraverseAll(decoration => environment.Fonts.Find(decoration.FontFamily, decoration.FontWeight, decoration.FontStyle)
                        .OnSuccessMap(font => new TextDecorations.Resolved(decoration, font))
                        .MapError(error => error.WithSource(run.Run.Source)))
                    .OnSuccessMap(resolved => (LineBoxes.Item)(run with { Decorations = [.. resolved] }))
                : Result<LineBoxes.Item, Error>.Success(item))
            .OnSuccessMap(resolved => (IReadOnlyList<LineBoxes.Item>)[.. resolved]);

    /// <summary>The paragraph's strut (CSS 2.1 §10.8.1), with its font resolved like a run's; null when the model gives
    /// the paragraph no text properties (<see cref="BoxStyle.Text"/>). A missing font is the error a run would get, at the
    /// paragraph's source.</summary>
    private static Result<LineBoxes.Strut?, Error> StrutOf(LayoutEnvironment environment, Box box) =>
        box.Style.Text is not { } text
            ? Result<LineBoxes.Strut?, Error>.Success(null)
            : environment.Fonts.Find(text.FontFamily, text.FontWeight, text.FontStyle)
                .OnSuccessMap(font => (LineBoxes.Strut?)new LineBoxes.Strut(font, text))
                .MapError(error => error.WithSource(box.Source));

    /// <summary>
    /// The intrinsic widths of a paragraph (CSS Sizing 3 §5.1): the min-content inline size, which for text is the
    /// widest piece that cannot be broken, and the max-content inline size, the widest line when the text only breaks
    /// at forced breaks (CSS Sizing 3 §5.2 leaves the details to CSS 2.1). Both come from the same line breaker as layout: break
    /// with no width at all (every break opportunity is taken) and with unlimited width. Border and padding are added. An
    /// atomic inline counts with its margin box at its own min-content width in the first and its max-content width in the
    /// second (its min-content and max-content contributions, CSS Sizing 3 §5.1), measured by its own algorithm once (case
    /// <c>ii-table</c>: an image and its margins widen both widths of a table column).
    /// </summary>
    /// <param name="environment">The fonts, algorithms and current page.</param>
    /// <param name="box">A box whose children are inline runs and atomic inlines.</param>
    /// <returns>The widths, or a font error.</returns>
    public static Result<IntrinsicWidths, Error> Measure(LayoutEnvironment environment, Box box) =>
        ShapeRuns(environment, box).OnSuccessBind(items => Measured(environment, items).OnSuccessBind(sized =>
        {
            Result<double, Error> Widest(IReadOnlyList<LineBoxes.Item> runs, double width) =>
                BreakLines(runs, width, box.Style, environment.Profile).OnSuccessMap(lines => lines.Select(line => line.Width).DefaultIfEmpty(0).Max());
            return Widest(sized.Least, 0).OnSuccessBind(least => Widest(sized.Most, double.PositiveInfinity).OnSuccessMap(most =>
                new IntrinsicWidths(least, most).Plus(SlicedBox.HorizontalInsets(box.Style))));
        }));

    /// <summary>The paragraph's items with every atomic inline at its min-content width (<c>Least</c>) and at its
    /// max-content width (<c>Most</c>), each plus its horizontal margins: one measurement of each atomic inline.</summary>
    private static Result<(IReadOnlyList<LineBoxes.Item> Least, IReadOnlyList<LineBoxes.Item> Most), Error> Measured(LayoutEnvironment environment, IReadOnlyList<LineBoxes.Item> items) =>
        items.TraverseAll(item => item is LineBoxes.AtomicInline atomic
                ? environment.Measure(atomic.Box).OnSuccessMap(widths => (Least: (LineBoxes.Item)(atomic with { Width = Sized(environment, atomic, widths.MinContent) + atomic.Margins }), Most: (LineBoxes.Item)(atomic with { Width = Sized(environment, atomic, widths.MaxContent) + atomic.Margins })))
                : Result<(LineBoxes.Item Least, LineBoxes.Item Most), Error>.Success((item, item)))
            .OnSuccessMap(pairs => ((IReadOnlyList<LineBoxes.Item>)[.. pairs.Select(pair => pair.Least)], (IReadOnlyList<LineBoxes.Item>)[.. pairs.Select(pair => pair.Most)]));

    /// <summary>The width of an atomic inline's border box when its width would be <paramref name="auto"/> at width
    /// <c>auto</c>: an image's own (its algorithm gives its used width); an inline-block's from its block sizes, a length
    /// <c>width</c>, then <c>max-width</c> and <c>min-width</c>, for the box <c>box-sizing</c> names (CSS 2.1 §10.3.9 and
    /// §10.4, as a block box's, <see cref="InFlowChild.Horizontal"/>; case <c>iblk-sizes</c>). A percentage is refused before
    /// layout (<see cref="ModelCheck"/>), so the container's width plays no part.</summary>
    private static double Sized(LayoutEnvironment environment, LineBoxes.AtomicInline atomic, double auto) =>
        atomic.Box.Layout == LayoutAlgorithmId.Image ? auto : InFlowChild.Horizontal(atomic.Box.Style, 0, environment.Profile.LengthRounding, auto).Width;

    /// <summary>
    /// The paragraph's items with every atomic inline laid out by its own algorithm (<see cref="LayoutEnvironment.Layout"/>)
    /// at its shrink-to-fit width, with no limit to its height: it is monolithic, and the line it lands on decides where the
    /// page breaks (CSS Fragmentation 3 §4.1 lists no breakpoint inside an atomic inline). The width is CSS 2.1 §10.3.9's
    /// for an inline-block, "min(max(preferred minimum width, available width), preferred width)", with the content width
    /// less its horizontal margins as the available width; for an image both widths are its used width (§10.3.2: an inline
    /// replaced element is as wide as its image), so an image wider than the line overflows it, as in Chromium (case
    /// <c>ii-wrap</c>). Each atomic inline is measured once and laid out once per layout of the paragraph. One that does not
    /// lay out whole is a bug of its algorithm.
    /// </summary>
    private static Result<IReadOnlyList<LineBoxes.Item>, Error> LaidOut(LayoutEnvironment environment, IReadOnlyList<LineBoxes.Item> items, double contentWidth) =>
        items.TraverseAll(item => item is LineBoxes.AtomicInline atomic
                ? environment.Measure(atomic.Box).OnSuccessBind(widths => environment.Layout(
                    atomic.Box,
                    new ConstraintSpace(Sized(environment, atomic, Math.Min(Math.Max(widths.MinContent, contentWidth - atomic.Margins), widths.MaxContent)), double.PositiveInfinity, IsAtPageStart: true),
                    null))
                    .OnSuccessBind(result => result is LayoutResult.Placed { Continuation: null } placed
                        ? Result<LineBoxes.Item, Error>.Success(atomic with { Fragment = placed.Fragment, Width = placed.Fragment.Size.Width + atomic.Margins })
                        : Result<LineBoxes.Item, Error>.Failure(LayoutErrors.InvalidContent(atomic.Box, "an atomic inline must lay out whole, with no limit to its height.")))
                : Result<LineBoxes.Item, Error>.Success(item))
            .OnSuccessMap(laid => (IReadOnlyList<LineBoxes.Item>)[.. laid]);

    /// <summary>The two sizes a run of <paramref name="fontSize"/> points is shaped at under the profile's
    /// <see cref="FontSizeRounding"/>: the size as it is, or Chromium's (<see cref="ShapingSize.FlooredToPixelFractions"/>).</summary>
    private static ShapingSize ShapingSizeOf(FontSizeRounding sizes, double fontSize) =>
        sizes == FontSizeRounding.FlooredToPixelFractions ? ShapingSize.FlooredToPixelFractions(fontSize) : ShapingSize.Exact(fontSize);

    /// <summary>The paragraph's lines at a width, each shaped as the line it is: where a line ends or starts at a place
    /// that is not safe to break, its end is shaped again with the run's font (<see cref="GreedyLineBreaker"/>, THE RULE
    /// FOR SHAPING AT A BREAK), each text item's width on the step the profile's <see cref="LengthRounding"/> gives
    /// (<see cref="GreedyLineBreaker"/>, THE RULE FOR THE TEXT ITEM WIDTH), its break opportunities by the profile's
    /// <see cref="LineBreakRules"/>. A shaping error names the run.</summary>
    /// <remarks>An atomic inline is one glyph of its margin box's width (<see cref="ShapedGlyph.AtomicInline"/>), never
    /// shaped: both its edges are safe places to break, so the breaker never asks for it again; if it did, it gets the same
    /// glyph.</remarks>
    private static Result<ValueList<TextLine>, Error> BreakLines(IReadOnlyList<LineBoxes.Item> runs, double width, BoxStyle paragraph, LayoutProfile profile) =>
        OnlyEdges(runs) is { } edges ? Result<ValueList<TextLine>, Error>.Success(edges) : GreedyLineBreaker.BreakLines([.. runs.Select(LineBoxes.GlyphsOf)], WhiteSpaceOf(runs, paragraph), RoomOf(width, profile.LengthRounding), (run, text, showsHyphen, budget) => runs[run] switch
            {
                LineBoxes.ShapedRun shaped => Shaper.ShapeLinePiece(ShapedText(text, profile.LineBreakRules), shaped.Font, ShapingSizeOf(profile.FontSizeRounding, shaped.Run.Style.FontSize.Points), showsHyphen, budget, FeaturesOf(shaped.Run.Style))
                    .OnSuccessMap(glyphs => (ValueList<ShapedGlyph>)[.. Spaced(MeasuredAdvances(SoftHyphensShown(glyphs, text, profile.LineBreakRules), shaped.Font, shaped.Run.Style.FontSize.Points, profile.TextAdvances), shaped.Run.Style)])
                    .MapError(error => error.WithSource(shaped.Run.Source)),
                var atomic => Result<ValueList<ShapedGlyph>, Error>.Success(LineBoxes.GlyphsOf(atomic)),
            },
            LineEndAtSpace(runs, paragraph.TextAlign),
            profile.LengthRounding == LengthRounding.SixtyFourthPixels ? SixtyFourthPixel : 0,
            profile.LineBreakRules switch
            {
                LineBreakRules.Chromium => LineBreakTailoring.Chromium,
                LineBreakRules.ReportViewer => LineBreakTailoring.ReportViewer,
                _ => LineBreakTailoring.None,
            });

    /// <summary>
    /// The width the line breaker fits a line to. THE RULE FOR A LINE THAT KEEPS ITS LAST WORD ON THE GRID
    /// (<see cref="LengthRounding.ThousandthInches"/>, ReportViewer's plain rule): a line keeps its last word while the
    /// content width to the nearest thousandth of an inch is at least the line's width to the nearest thousandth, so while
    /// the line is less than half a thousandth wider than that content width on the grid (a line exactly half a thousandth
    /// wider is a thousandth wider to the nearest, a half going away from zero). Cases <c>t2-wrap-*</c> and
    /// <c>t2-wrap-sentences-*</c>, 33 of 51 sweeps; the others are listed differences. Every other value: the width as it is.
    /// </summary>
    private static double RoomOf(double width, LengthRounding lengths) =>
        lengths == LengthRounding.ThousandthInches ? ThousandthInches.Nearest(width) + (ThousandthInches.Points / 2) - (2 * Fitting.TolerancePoints) : width;

    /// <summary>The text handed to the shaper: as it is, and under <see cref="LineBreakRules.ReportViewer"/> each soft hyphen
    /// as a hyphen-minus (THE RULE FOR A SOFT HYPHEN SHOWN EVERYWHERE, <see cref="SoftHyphensShown"/>).</summary>
    private static string ShapedText(string text, LineBreakRules rules) =>
        rules == LineBreakRules.ReportViewer ? text.Replace(SoftHyphen, '-') : text;

    /// <summary>
    /// THE RULE FOR A SOFT HYPHEN SHOWN EVERYWHERE (<see cref="LineBreakRules.ReportViewer"/>): ReportViewer draws a soft
    /// hyphen as a hyphen, inside a line and at its end, and measures it so (README of <c>tools/reference/reportviewer</c>:
    /// <c>text-soft-hyphen-inside</c>, <c>Extra</c> soft hyphen <c>ordinary</c> drawn with the hyphen glyph;
    /// <c>breaks-soft-hyphen-widths</c>, a line ends at a soft hyphen only when the text up to it and a hyphen fit). So the
    /// text is shaped with a hyphen-minus in its place (<see cref="ShapedText"/>), kerned with its neighbours as the
    /// reference measures it, and each glyph shaped from a soft hyphen gets back the soft hyphen as its text, as the
    /// hyphen the shaper shows at a line's end does: a reader gets the word back whole. Under the other rules the glyphs
    /// stay as shaped.
    /// </summary>
    private static IReadOnlyList<ShapedGlyph> SoftHyphensShown(IReadOnlyList<ShapedGlyph> glyphs, string text, LineBreakRules rules)
    {
        if (rules != LineBreakRules.ReportViewer || !text.Contains(SoftHyphen, StringComparison.Ordinal))
        {
            return glyphs;
        }

        var shown = new ShapedGlyph[glyphs.Count];
        var offset = 0;
        for (var index = 0; index < glyphs.Count; index++)
        {
            var glyph = glyphs[index];
            shown[index] = glyph.Text == "-" && offset < text.Length && text[offset] == SoftHyphen ? glyph with { Text = SoftHyphenText } : glyph;
            offset += glyph.Text.Length;
        }

        return shown;
    }

    private const char SoftHyphen = '\u00AD';
    private const string SoftHyphenText = "\u00AD";

    /// <summary>
    /// The glyphs a run is measured with (<see cref="TextAdvances"/>): as shaped, and under
    /// <see cref="TextAdvances.MeasuredKernedDrawnPlain"/> for a font with a <c>kern</c> table each glyph at its own advance
    /// width, without any kerning (THE RULE FOR KERNING BY FONT, measured once outside the reference folder's cases: a font
    /// with a <c>kern</c> table is measured without kerning, also where it has GPOS kerning; one without, as Lato, with
    /// its GPOS <c>kern</c> pairs, which the shaper applies).
    /// </summary>
    private static IReadOnlyList<ShapedGlyph> MeasuredAdvances(IReadOnlyList<ShapedGlyph> glyphs, TrueTypeFont font, double fontSize, TextAdvances advances) =>
        advances == TextAdvances.MeasuredKernedDrawnPlain && font.Layout.Kerning.Subtables.Count > 0
            ? [.. glyphs.Select(glyph => glyph.IsLineBreak || glyph.IsInvisible ? glyph : glyph with { Advance = font.Metrics.ToPoints(font.AdvanceWidth(glyph.Glyph), fontSize) })]
            : glyphs;

    /// <summary>
    /// The lines of a paragraph whose only content is the edges of inline boxes and white space that collapses away (an
    /// empty box alone, <see cref="HasLineBoxes"/>): when one edge takes room, one line with every edge in order, the spaces
    /// gone as at the start of a line (CSS Text 3 §4.1.2), so <c>&lt;p&gt; &lt;span&gt; &lt;/span&gt; &lt;/p&gt;</c> with a
    /// padding on the span is its padding wide (case <c>ib-empty-alone</c>); when none does, no line (a box with a
    /// background alone). The line breaker breaks text, and such a paragraph has none; the line is never broken (a line
    /// too narrow for its edges overflows, not measured). Null for any other paragraph.
    /// </summary>
    private static ValueList<TextLine>? OnlyEdges(IReadOnlyList<LineBoxes.Item> runs)
    {
        static bool CollapsesAway(LineBoxes.ShapedRun run) =>
            WhiteSpaceCollapsing.IsAllCollapsible(string.Concat(run.Glyphs.Select(glyph => glyph.Text)), run.Run.Style.WhiteSpaceCollapse);

        if (!runs.Any(item => item is LineBoxes.Edge) || !runs.All(item => item is LineBoxes.Edge || (item is LineBoxes.ShapedRun run && CollapsesAway(run))))
        {
            return null;
        }

        return runs.Any(item => item is LineBoxes.Edge { Width: > 0 })
            ? [new TextLine([.. runs.Select((item, index) => (Item: item, Index: index)).Where(entry => entry.Item is LineBoxes.Edge).Select(entry => new LineSegment(entry.Index, LineBoxes.GlyphsOf(entry.Item)))])]
            : [];
    }

    /// <summary>Chromium's layout unit, 1/64 CSS pixel, in points (<see cref="LengthRounding.SixtyFourthPixels"/>).</summary>
    private const double SixtyFourthPixel = 0.75 / 64;

    /// <summary>The white-space properties of each item for the line breaker, in one pass: a run's from its style. An atomic inline
    /// has no spaces, and wraps by the mode of the element it lies in, as in Chromium (Blink
    /// <c>LineBreaker::CanBreakAfterAtomicInline</c>, line_breaker.cc, reads the line breaker's current mode, that element's): the image box's own
    /// text style (<see cref="BoxStyle.Text"/>, which the front-end sets to the computed values of that element; an
    /// inline-block's is its own with the wrap mode of that element, case <c>ws-nowrap-span-end</c>), else the
    /// paragraph's, else <see cref="TextWrapMode.Wrap"/>. Case <c>ws-image-border</c>: an image inside a wrapping element of a
    /// nowrap paragraph breaks after itself; in nowrap text it gets no break (<c>ws-image</c>).</summary>
    private static RunWhiteSpace[] WhiteSpaceOf(IReadOnlyList<LineBoxes.Item> runs, BoxStyle paragraph)
    {
        var paragraphWrap = paragraph.Text?.TextWrapMode ?? TextWrapMode.Wrap;
        return [.. runs.Select(item => item switch
        {
            LineBoxes.ShapedRun shaped => new RunWhiteSpace(shaped.Run.Style.WhiteSpaceCollapse, shaped.Run.Style.TextWrapMode) { OverflowWrap = shaped.Run.Style.OverflowWrap },
            LineBoxes.AtomicInline atomic => new RunWhiteSpace(WhiteSpaceCollapse.Collapse, atomic.Box.Style.Text?.TextWrapMode ?? paragraphWrap),
            _ => RunWhiteSpace.Initial,
        })];
    }

    /// <summary>What the line breaker does at a line end at a collapsible space (<see cref="LineEndShaping"/>), per item, as
    /// Chromium decides whether a line "needs an accurate end position": from the paragraph's alignment (Blink
    /// <c>LineInfo::ComputeNeedsAccurateEndPosition</c>, core/layout/inline/line_info.cc): <c>start</c> does not, so the
    /// paragraph's glyphs are kept; <c>end</c>, <c>center</c> and <c>justify</c> do; and from the item the line ends in (Blink
    /// <c>NeedsAccurateEndPosition(const InlineItem&amp;)</c>, core/layout/inline/line_breaker.cc): a run with a text decoration
    /// (<see cref="TextStyle.Decorations"/>) does, since its line ends where its last glyph ends. The run of the space at the line
    /// end decides (<see cref="GreedyLineBreaker"/>), as Chromium's print shows (case <c>dl-end</c>: "xx AV" shaped again when the
    /// space lies in the underlined element, kerned with the space when it lies outside). The engine lays out
    /// left-to-right text only, so <see cref="TextAlign.Left"/> is <c>start</c> here; in right-to-left text it would be
    /// <c>end</c>.</summary>
    private static LineEndShaping[] LineEndAtSpace(IReadOnlyList<LineBoxes.Item> runs, TextAlign align) =>
        [.. runs.Select(item => align == TextAlign.Left && item is not LineBoxes.ShapedRun { Run.Style.Decorations.Count: > 0 }
            ? LineEndShaping.KeepParagraphGlyphs
            : LineEndShaping.ShapeAgainBeforeSpace)];

    /// <summary>
    /// True when the box's text makes at least one line box: some text is left after white-space collapsing.
    /// A paragraph of only collapsible spaces has no line boxes (CSS 2.1 §9.4.2), which makes it an empty box for margin
    /// collapsing (<see cref="MarginCollapsing.IsEmpty"/>). A page counter always shows digits, and an atomic inline always
    /// makes a line (CSS 2.1 §9.4.2: line boxes that contain no "replaced elements" among other content are the ones that
    /// do not exist). So does an inline box whose start or end edge takes room (<see cref="InlineBoxStyle.Start"/>,
    /// <see cref="InlineBoxStyle.End"/>), also an empty one: §9.4.2 names "inline elements with non-zero margins, padding,
    /// or borders" among what makes a line exist, and Chromium's print has such a line, the paragraph's line height high,
    /// for an empty box with padding, with a left border alone and with a left margin alone; for one with a background
    /// alone it has none, and the paragraph's margins collapse through it (case <c>ib-empty-alone</c>).
    /// </summary>
    /// <param name="box">An inline box.</param>
    /// <returns>Whether it has line boxes.</returns>
    public static bool HasLineBoxes(Box box) =>
        Leaves(box).Any(leaf => leaf.Node is CounterRun or Box || (leaf.Node is TextRun text && !WhiteSpaceCollapsing.IsAllCollapsible(text.Text, text.Style.WhiteSpaceCollapse)))
        || Entries(box).Any(entry => entry.EdgeOf?.Box is { } edges && (entry.Edge == InlineBoxEdge.Start ? edges.Start : edges.End) > 0);

    /// <summary>
    /// The content of an inline box read through its inline groups (<see cref="InlineGroup"/>), which are transparent for
    /// layout: every run and image box in document order, each with the groups it lies in, outermost first. One pass with
    /// an explicit stack, so groups nested to any depth cost no call frames (the model check holds them to the nesting
    /// limit).
    /// </summary>
    /// <param name="box">An inline box.</param>
    /// <returns>Its leaves with their groups.</returns>
    internal static IReadOnlyList<(Node Node, ImmutableArray<InlineGroup> Groups)> Leaves(Box box)
    {
        var leaves = new List<(Node, ImmutableArray<InlineGroup>)>(box.Children.Count);
        var pending = new Stack<(Node Node, ImmutableArray<InlineGroup> Groups)>();
        for (var index = box.Children.Count - 1; index >= 0; index--)
        {
            pending.Push((box.Children[index], []));
        }

        while (pending.Count > 0)
        {
            var (node, groups) = pending.Pop();
            if (node is not InlineGroup group)
            {
                leaves.Add((node, groups));
                continue;
            }

            var inner = groups.Add(group);
            for (var index = group.Children.Count - 1; index >= 0; index--)
            {
                pending.Push((group.Children[index], inner));
            }
        }

        return leaves;
    }

    /// <summary>One entry of a paragraph's content read through its inline groups (<see cref="Entries"/>): a leaf (a run or an
    /// image box), or an edge of a group with a box of its own (<see cref="InlineGroup.Box"/>), each with the groups it lies in,
    /// outermost first; an edge lies in its own group.</summary>
    internal readonly record struct Entry(Node? Leaf, InlineGroup? EdgeOf, InlineBoxEdge Edge, ImmutableArray<InlineGroup> Groups);

    /// <summary>
    /// The content of an inline box as <see cref="Leaves"/> reads it, with the start and end edge of every group that has a
    /// box of its own (<see cref="InlineGroup.Box"/>) before and after its content, also for a group without content. A group
    /// without a box gives no entry of its own, so a paragraph without boxed groups has the entries of its leaves only. One
    /// pass with an explicit stack.
    /// </summary>
    internal static IReadOnlyList<Entry> Entries(Box box)
    {
        var entries = new List<Entry>(box.Children.Count);
        var pending = new Stack<(Node? Node, InlineGroup? EndOf, ImmutableArray<InlineGroup> Groups)>();
        for (var index = box.Children.Count - 1; index >= 0; index--)
        {
            pending.Push((box.Children[index], null, []));
        }

        while (pending.Count > 0)
        {
            var (node, endOf, groups) = pending.Pop();
            if (endOf is not null)
            {
                entries.Add(new Entry(null, endOf, InlineBoxEdge.End, groups));
                continue;
            }

            if (node is not InlineGroup group)
            {
                entries.Add(new Entry(node, null, InlineBoxEdge.None, groups));
                continue;
            }

            var inner = groups.Add(group);
            if (group.Box is not null)
            {
                entries.Add(new Entry(null, group, InlineBoxEdge.Start, inner));
                pending.Push((null, group, inner));
            }

            for (var index = group.Children.Count - 1; index >= 0; index--)
            {
                pending.Push((group.Children[index], null, inner));
            }
        }

        return entries;
    }

    /// <summary>
    /// Resolves every run to its text, collapses white space over the whole paragraph, finds each run's font, then shapes
    /// the runs in groups (<see cref="ShapingGroups"/>): the runs of one group as one text, so a kerning pair or a ligature
    /// across the border of two runs is kept, and every run gets its own glyphs back. Errors from all runs are reported
    /// together, each with the location of the run that caused it.
    /// </summary>
    /// <remarks>
    /// THE RULE FOR AN ATOMIC INLINE AMONG THE RUNS: a child box laid out by <see cref="LayoutAlgorithmId.Image"/> (an
    /// image), <see cref="LayoutAlgorithmId.Flow"/> or <see cref="LayoutAlgorithmId.Inline"/> (an inline-block, which holds
    /// its own block formatting context, CSS 2.1 §9.2.4) is an atomic inline (CSS Display 3, Appendix A: "An inline-level box that is replaced (such as an image) or that establishes
    /// a new formatting context (such as an inline-block or inline-table) and cannot split across lines"), one item of the
    /// line (<see cref="LineBoxes.AtomicInline"/>).
    /// For white-space collapsing it is the object replacement character U+FFFC, as in Chromium's inline text (Blink
    /// <c>InlineItemsBuilder::AppendAtomicInline</c>, inline_items_builder.cc): not a space, so a space on each side of it is kept (case
    /// <c>ii-baseline</c>: "ab", a space, the image, a space, "cd"), and a space at a line end next to it goes as at any line
    /// end. It ends the shaping group before it and the text after it starts a new one. Any other box among the runs is
    /// refused (<see cref="ModelCheck"/> refuses it first).
    /// </remarks>
    private static Result<IReadOnlyList<LineBoxes.Item>, Error> ShapeRuns(LayoutEnvironment environment, Box box)
    {
        var leaves = Leaves(box);
        if (leaves.Select(leaf => leaf.Node).FirstOrDefault(child => child is not (TextRun or CounterRun) && !(child is Box atomic && IsAtomicLayout(atomic.Layout))) is { } other)
        {
            return Result<IReadOnlyList<LineBoxes.Item>, Error>.Failure(
                LayoutErrors.InvalidContent(box, other is Box
                    ? "a box among the text runs must be an atomic inline: an image (the image algorithm) or an inline-block (the flow or inline algorithm); other boxes belong in a flow box."
                    : "inline layout needs text runs and atomic inlines as children."));
        }

        var entries = Entries(box);
        // An empty box with a background alone makes no line (HasLineBoxes) and is not painted, as in Chromium's print; one with
        // a vertical padding or border and no room on the line is not measured.
        if (!HasLineBoxes(box) && entries.FirstOrDefault(entry => entry.EdgeOf?.Box is { } edges && (edges.Padding.Top.Points > 0 || edges.Padding.Bottom.Points > 0 || edges.Border.Top.IsVisible || edges.Border.Bottom.IsVisible)).EdgeOf is { } boxed)
        {
            return Result<IReadOnlyList<LineBoxes.Item>, Error>.Failure(LayoutErrors.InlineBox(boxed, "an empty inline box with a vertical padding or border and no left or right margin, border or padding, alone in a paragraph without text, is not drawn in this version; give it a left or right padding, or put text beside it"));
        }

        var groupFonts = GroupFonts(environment, entries);
        if (groupFonts.IsFailure)
        {
            return Result<IReadOnlyList<LineBoxes.Item>, Error>.Failure(groupFonts.Error);
        }

        ValueList<LineBoxes.Group> GroupsOf(ImmutableArray<InlineGroup> groups) =>
            [.. groups.Select(group => new LineBoxes.Group(group, groupFonts.Value[group.Id]))];

        // White-space collapsing sees the leaves only: the edges of inline boxes are transparent to it.
        var collapsed = WhiteSpaceCollapsing.Collapse([.. leaves.Select(leaf => leaf.Node is InlineRun run
            ? (TextOf(run, environment.Page), run.Style.WhiteSpaceCollapse)
            : (ObjectReplacement, WhiteSpaceCollapse.Collapse))]);

        // The paragraph in stretches: the runs between two atomic inlines are shaped in groups, an atomic inline is an item
        // of its own, and so is the edge of an inline box that takes room (THE RULE FOR SHAPING ACROSS RUNS). An edge that
        // takes no room stays among the runs of its stretch, in its place.
        var stretches = new List<Result<IEnumerable<LineBoxes.Item>, Error>>();
        var members = new List<(GroupMember? Member, LineBoxes.Item? Edge)>();
        void EndStretch()
        {
            if (members.Count > 0)
            {
                ImmutableArray<(GroupMember? Member, LineBoxes.Item? Edge)> stretch = [.. members];
                stretches.Add(ShapingGroups([.. stretch.Where(entry => entry.Member is not null).Select(entry => entry.Member!)])
                    .TraverseAll(group => group[0].Font.IsFailure ? Result<IEnumerable<LineBoxes.ShapedRun>, Error>.Failure(group[0].Font.Error) : ShapeGroup(group, environment.Profile.FontSizeRounding, environment.Profile.TextAdvances, environment.Profile.LineBreakRules))
                    .OnSuccessMap(shaped => InPlace(stretch, [.. shaped.SelectMany(group => group)])));
                members.Clear();
            }
        }

        var next = 0;
        foreach (var entry in entries)
        {
            if (entry.EdgeOf is { Box: { } inlineBox } edgeOf)
            {
                var width = entry.Edge == InlineBoxEdge.Start ? inlineBox.Start : inlineBox.End;
                var edge = new LineBoxes.Edge(edgeOf, entry.Edge, width) { Groups = GroupsOf(entry.Groups) };
                if (width == 0)
                {
                    members.Add((null, edge));
                    continue;
                }

                EndStretch();
                stretches.Add(Result<IEnumerable<LineBoxes.Item>, Error>.Success([edge]));
                continue;
            }

            var (child, groups, text) = (entry.Leaf!, entry.Groups, collapsed[next++]);
            if (child is InlineRun run)
            {
                members.Add((new GroupMember(run, text,
                    environment.Fonts.Find(run.Style.FontFamily, run.Style.FontWeight, run.Style.FontStyle).MapError(error => error.WithSource(run.Source)))
                {
                    Groups = GroupsOf(groups),
                }, null));
                continue;
            }

            EndStretch();
            stretches.Add(Result<IEnumerable<LineBoxes.Item>, Error>.Success([new LineBoxes.AtomicInline((Box)child, Fragment: null, Width: 0) { Groups = GroupsOf(groups) }]));
        }

        EndStretch();
        return stretches.TraverseAll(stretch => stretch)
            .OnSuccessMap(items => (IReadOnlyList<LineBoxes.Item>)[.. items.SelectMany(stretch => stretch)]);
    }

    /// <summary>The items of one stretch in their order: each run's shaped run where the run stands (<paramref name="shaped"/>
    /// holds them in the runs' order), each edge that takes no room where it stands.</summary>
    private static IEnumerable<LineBoxes.Item> InPlace(ImmutableArray<(GroupMember? Member, LineBoxes.Item? Edge)> stretch, ImmutableArray<LineBoxes.ShapedRun> shaped)
    {
        var items = new List<LineBoxes.Item>(stretch.Length);
        var next = 0;
        foreach (var (member, edge) in stretch)
        {
            items.Add(member is null ? edge! : shaped[next++]);
        }

        return items;
    }

    /// <summary>The font of every inline group of the paragraph, found as a run's font is: a missing font is the error a run
    /// would get, at the group's source. Each group once.</summary>
    private static Result<Dictionary<NodeId, TrueTypeFont>, Error> GroupFonts(LayoutEnvironment environment, IReadOnlyList<Entry> entries)
    {
        var fonts = new Dictionary<NodeId, TrueTypeFont>();
        foreach (var group in entries.SelectMany(entry => entry.Groups))
        {
            if (fonts.ContainsKey(group.Id))
            {
                continue;
            }

            var font = environment.Fonts.Find(group.Style.FontFamily, group.Style.FontWeight, group.Style.FontStyle);
            if (font.IsFailure)
            {
                return Result<Dictionary<NodeId, TrueTypeFont>, Error>.Failure(font.Error.WithSource(group.Source));
            }

            fonts[group.Id] = font.Value;
        }

        return Result<Dictionary<NodeId, TrueTypeFont>, Error>.Success(fonts);
    }

    /// <summary>True for the algorithms of a box that can be an atomic inline among the runs: an image, and an inline-block
    /// holding blocks (flow) or lines (inline).</summary>
    private static bool IsAtomicLayout(LayoutAlgorithmId layout) =>
        layout == LayoutAlgorithmId.Image || layout == LayoutAlgorithmId.Flow || layout == LayoutAlgorithmId.Inline;

    /// <summary>An atomic inline's text for white-space collapsing: the object replacement character U+FFFC.</summary>
    private static readonly string ObjectReplacement = ShapedGlyph.ObjectReplacementCharacter.ToString();

    /// <summary>A run of the paragraph with its collapsed text and its font, or the error of a font that was not found.</summary>
    private sealed record GroupMember(InlineRun Run, string Text, Result<TrueTypeFont, Error> Font)
    {
        /// <summary>The inline groups the run lies in, outermost first.</summary>
        public ValueList<LineBoxes.Group> Groups { get; init; } = [];
    }

    /// <summary>
    /// THE RULE FOR SHAPING ACROSS RUNS: the groups of the paragraph's runs that are shaped as one text each. A run joins the
    /// group before it when it is set in the same font as the group's first run with text: the same family, size, weight and
    /// style, which choose and size the font. Its colour and its line height do not matter. A run without text joins the
    /// group it lies in. A run in another language than the group's first run with text (an inline group with a language of
    /// its own) starts a new group: Chromium does not kern across that edge (case <c>tt-groups</c>: in "and wo", the "wo" in a
    /// span with <c>lang</c>, the space keeps its whole advance, 2.692 pt at 10.5 pt Lato, where the pair of the space and
    /// "w" takes 0.141 pt off it). CSS Text 3 §7.3, "Shaping Across Element Boundaries": "Text shaping must not be broken across inline
    /// box boundaries when there is no effective change in formatting, or if the only formatting changes do not affect the
    /// glyphs"; it "should not be broken across inline box boundaries otherwise, if it is reasonable and possible", which
    /// leaves a change of font to the user agent. As Chromium does it (Blink <c>InlineNode::ShapeText</c> and
    /// <c>ShouldBreakShapingBeforeText</c>, core/layout/inline/inline_node.cc: adjacent text items are shaped together while
    /// their fonts are equal, an item without text is passed over, and an item that starts with a zero width non-joiner
    /// U+200C starts a new text). Cases <c>sr-same-font</c> and <c>sr-font-changes</c>. Chromium also breaks the text at an
    /// inline box with inline padding, border or margin (<c>ShouldBreakShapingBeforeBox</c>): so does the engine, at every
    /// edge of an inline group's box that takes room (<see cref="ShapeRuns"/>; case <c>ib-kerning</c>: no kerning pair across
    /// a padded edge, the pair kept across the edge of a box with a background only). A run whose font is not found is a
    /// group of its own.
    /// </summary>
    /// <param name="members">The paragraph's runs, in order.</param>
    /// <returns>The groups, in order; together they hold every run once.</returns>
    private static IReadOnlyList<IReadOnlyList<GroupMember>> ShapingGroups(ImmutableArray<GroupMember> members)
    {
        var groups = new List<IReadOnlyList<GroupMember>>();
        var current = new List<GroupMember>();
        GroupMember? first = null;
        foreach (var member in members)
        {
            var joins = current.Count > 0 && member.Font.IsSuccess && current[0].Font.IsSuccess
                && (member.Text.Length == 0 || first is null
                    || (SameFont(first.Run.Style, member.Run.Style) && member.Text[0] != ZeroWidthNonJoiner && string.Equals(LanguageOf(first), LanguageOf(member), StringComparison.OrdinalIgnoreCase)));
            if (!joins && current.Count > 0)
            {
                groups.Add(current);
                (current, first) = ([], null);
            }

            current.Add(member);
            first ??= member.Text.Length > 0 ? member : null;
        }

        if (current.Count > 0)
        {
            groups.Add(current);
        }

        return groups;
    }

    /// <summary>The zero width non-joiner U+200C.</summary>
    private const char ZeroWidthNonJoiner = '\u200C';

    /// <summary>The language a run's text is in where an inline group gives it one (the innermost group with a language of
    /// its own), or null for the paragraph's (<see cref="ShapingGroups"/>).</summary>
    private static string? LanguageOf(GroupMember member)
    {
        for (var index = member.Groups.Count - 1; index >= 0; index--)
        {
            if (member.Groups[index].Node.Language is { } language)
            {
                return language;
            }
        }

        return null;
    }

    /// <summary>True when two runs' text is set in the same font at the same size, with the same spacing and font features
    /// (<see cref="ShapingGroups"/>; Chromium shapes text of another letter or word spacing as another font).</summary>
    private static bool SameFont(TextStyle one, TextStyle other) =>
        string.Equals(one.FontFamily, other.FontFamily, StringComparison.Ordinal)
        && one.FontSize == other.FontSize && one.FontWeight == other.FontWeight && one.FontStyle == other.FontStyle
        && one.LetterSpacing == other.LetterSpacing && one.WordSpacing == other.WordSpacing && one.FontFeatures.Equals(other.FontFeatures);

    /// <summary>The switchable features a run is shaped with: no ligatures where its letter spacing is not zero
    /// (<see cref="ShapingFeatures.Ligatures"/>), and its font features (<see cref="TextStyle.FontFeatures"/>).</summary>
    private static ShapingFeatures FeaturesOf(TextStyle style) => (style.LetterSpacing == Length.Zero, style.FontFeatures.Count) switch
    {
        (true, 0) => ShapingFeatures.Default,
        (false, 0) => NoLigatures,
        var (ligatures, _) => new ShapingFeatures(ligatures) { Enabled = style.FontFeatures },
    };

    private static readonly ShapingFeatures NoLigatures = new(Ligatures: false);

    /// <summary>
    /// THE RULE FOR LETTER AND WORD SPACING (CSS Text 3 §7.2, CSS Text 4 §7.1), as Chromium 159 prints it: the run's
    /// <see cref="TextStyle.LetterSpacing"/> is added to the advance of each glyph that ends a typographic character unit
    /// (the glyph before a glyph with text of its own, and the run's or the piece's last glyph, so also after the last
    /// letter of a line and of an element), spaces included; its <see cref="TextStyle.WordSpacing"/> to each space U+0020
    /// and no-break space U+00A0. Nothing is rounded per glyph (case <c>ls-values</c>: 46 spacings of 0.37pt move the
    /// last word 17.02pt); a text item's width, spacing included, is rounded as any (<see cref="LengthRounding"/>). A
    /// line-break glyph gets none. Marks and invisible characters in letter-spaced text are refused before layout (the
    /// front-end's rule), so a unit is one glyph or a glyph and the glyphs without text that a substitution made after it.
    /// Cases <c>ls-letters</c>, <c>ls-align</c>, <c>ls-word-spacing</c>.
    /// </summary>
    private static IEnumerable<ShapedGlyph> Spaced(IReadOnlyList<ShapedGlyph> glyphs, TextStyle style)
    {
        var (letter, word) = (style.LetterSpacing.Points, style.WordSpacing.Points);
        if (letter == 0 && word == 0)
        {
            return glyphs;
        }

        return glyphs.Select((glyph, index) =>
        {
            if (glyph.IsLineBreak || glyph.IsAtomicInline)
            {
                return glyph;
            }

            var endsUnit = index == glyphs.Count - 1 || glyphs[index + 1].Text.Length > 0;
            var added = (endsUnit ? letter : 0) + (glyph.Text is " " or "\u00A0" ? word : 0);
            return added == 0 ? glyph : glyph with { Advance = glyph.Advance + added };
        });
    }

    /// <summary>
    /// Shapes the runs of one group (<see cref="ShapingGroups"/>) as one text, in the font and size of its first run with
    /// text, and gives every run the glyphs whose cluster starts in its text; every run keeps its own font. A ligature across the border of two runs is kept, by the run with its first character, as
    /// Chromium splits the shared result ("When multiple code units shape to one glyph, such as ligatures, the item that has
    /// its first code unit keeps the glyph", <c>InlineNode::ShapeText</c>, inline_node.cc): it is drawn in that run's colour, its text is
    /// every character it shows, and the next run puts no glyph there (case <c>sr-same-font</c>, "fix" with the i in another
    /// colour). When the group's text cannot be shaped, each run is shaped alone, so that every error names the run that
    /// caused it; an error that only the whole group has (a shaping limit) names the group's first run with text.
    /// </summary>
    /// <param name="group">The runs of one group; every run has a font.</param>
    /// <param name="sizes">The sizes the text is shaped at (<see cref="ShapingSizeOf"/>).</param>
    /// <param name="advances">The advances the text is measured with (<see cref="MeasuredAdvances"/>).</param>
    /// <returns>Every run of the group with its glyphs, or the errors.</returns>
    /// <param name="rules">The line-break rules; under <see cref="LineBreakRules.ReportViewer"/> a soft hyphen is shaped as a
    /// hyphen (<see cref="SoftHyphensShown"/>).</param>
    private static Result<IEnumerable<LineBoxes.ShapedRun>, Error> ShapeGroup(IReadOnlyList<GroupMember> group, FontSizeRounding sizes, TextAdvances advances = TextAdvances.Shaped, LineBreakRules rules = LineBreakRules.Standard)
    {
        // The text is shaped in the font of the first run with text; a run without text keeps its own font, which its empty
        // inline box counts for the line's height with (LineBoxes.Build). A group of runs without text shapes nothing.
        if (group.FirstOrDefault(member => member.Text.Length > 0) is not { } shaping)
        {
            return Result<IEnumerable<LineBoxes.ShapedRun>, Error>.Success([.. group.Select(member => new LineBoxes.ShapedRun(member.Run, member.Font.Value, []) { Groups = member.Groups })]);
        }

        var (font, size) = (shaping.Font.Value, shaping.Run.Style.FontSize.Points);
        Result<IEnumerable<LineBoxes.ShapedRun>, Error> Alone(GroupMember member) =>
            Shaper.Shape(ShapedText(member.Text, rules), member.Font.Value, ShapingSizeOf(sizes, member.Run.Style.FontSize.Points), FeaturesOf(member.Run.Style))
                .OnSuccessMap(glyphs => (IEnumerable<LineBoxes.ShapedRun>)[new LineBoxes.ShapedRun(member.Run, member.Font.Value, [.. Spaced(MeasuredAdvances(SoftHyphensShown(glyphs, member.Text, rules), member.Font.Value, member.Run.Style.FontSize.Points, advances), member.Run.Style)]) { Groups = member.Groups }])
                .MapError(error => error.WithSource(member.Run.Source));
        if (group.Count == 1)
        {
            return Alone(group[0]);
        }

        var whole = string.Concat(group.Select(member => member.Text));
        var shaped = Shaper.Shape(ShapedText(whole, rules), font, ShapingSizeOf(sizes, size), FeaturesOf(shaping.Run.Style)).OnSuccessMap(glyphs => (ImmutableArray<ShapedGlyph>)[.. SoftHyphensShown(glyphs, whole, rules)]);
        if (shaped.IsFailure)
        {
            var alone = group.TraverseAll(Alone);
            return Result<IEnumerable<LineBoxes.ShapedRun>, Error>.Failure(alone.IsFailure ? alone.Error : shaped.Error.WithSource(shaping.Run.Source));
        }

        // One pass over the glyphs. `offset` is where the next glyph's cluster starts; a glyph without text belongs to the
        // cluster before it.
        var glyphs = shaped.Value;
        var runs = new List<LineBoxes.ShapedRun>(group.Count);
        var (next, offset, end) = (0, 0, 0);
        foreach (var member in group)
        {
            end += member.Text.Length;
            var start = next;
            while (next < glyphs.Length && (offset < end || (next > start && glyphs[next].Text.Length == 0)))
            {
                offset += glyphs[next].Text.Length;
                next++;
            }

            runs.Add(new LineBoxes.ShapedRun(member.Run, member.Font.Value, [.. Spaced(MeasuredAdvances(glyphs.Skip(start).Take(next - start).ToList(), font, size, advances), member.Run.Style)]) { Groups = member.Groups });
        }

        return Result<IEnumerable<LineBoxes.ShapedRun>, Error>.Success(runs);
    }

    /// <summary>The text a run shows on the given page.</summary>
    private static string TextOf(InlineRun run, PageContext page) => run switch
    {
        TextRun text => text.Text,
        CounterRun counter => page.Format(counter.Counter),
        _ => throw new InvalidOperationException($"Unknown inline run {run.GetType().Name}; checked before."),
    };

    /// <summary>Stacks the paragraph's lines, broken for the content width (<see cref="Broken"/>), from the line
    /// <paramref name="start"/> names until the next one does not fit, or up to the early break when one is given. None
    /// when not even that first line fits — unless it starts the page and <paramref name="slices"/> is set, or earlier
    /// pages showed slices of it: then this page shows its next slice (<see cref="MonolithicSlices"/>), and the lines
    /// after the last slice follow below it. The breakpoints are the places between two lines (class B, CSS Fragmentation
    /// 3 §4.1), with <c>orphans</c> and <c>widows</c>: where the next line does not fit, <see cref="BreakWhereFull"/>
    /// decides where the page breaks; the best breakpoint of a complete fragment (<see cref="BestBreakInside"/>) is
    /// reported as its early break.</summary>
    private static Result<Maybe<SlicedBox.Content>, Error> StackLines(
        ParagraphStore.Paragraph paragraph, Box box, InlineBreakToken start, bool slices, bool atPageStart, LayoutProfile profile, double contentHeight, InlineEarlyBreak? breakAt)
    {
        var rounding = profile.FontMetricRounding;
        var style = box.Style;
        var firstLine = start.LineIndex;
        var (runs, strut, lines, empty, contentWidth) = (paragraph.Runs, paragraph.Strut, paragraph.Lines, paragraph.Empty, paragraph.Width);
        var outlines = new InkOutlines();
        var placed = ImmutableArray.CreateBuilder<PlacedFragment>();
        var bottom = 0.0;
        for (var index = firstLine; index < lines.Count; index++)
        {
            if (breakAt is { } target && target.LineIndex == index)
            {
                return SlicedBox.Placed(placed.ToImmutable(), bottom, new InlineBreakToken(index), target.Appeal);
            }

            var built = LineBoxes.Build(lines[index], runs, contentWidth, style.TextAlign, isLastLine: index == lines.Count - 1, strut, rounding, outlines, empty[index], profile.LengthRounding, profile.TextAdvances);
            if (built.IsFailure)
            {
                return Result<Maybe<SlicedBox.Content>, Error>.Failure(built.Error);
            }

            var line = built.Value;
            var shown = index == firstLine ? start.Shown : 0;
            // A line taller than the page that starts it is sliced over pages, or does not fit, only for an image: one with an
            // inline-block is refused (case iblk-align, the last paragraph).
            if (shown == 0 && placed.Count == 0 && atPageStart && !Fitting.Fits(line.Size.Height, contentHeight)
                && lines[index].Segments.Select(segment => runs[segment.Run]).OfType<LineBoxes.AtomicInline>().FirstOrDefault(atomic => atomic.Box.Layout != LayoutAlgorithmId.Image) is { } tall)
            {
                return Result<Maybe<SlicedBox.Content>, Error>.Failure(LayoutErrors.InlineBlockTallerThanPage(tall.Box, line.Size.Height, contentHeight));
            }

            if (shown > 0 || (placed.Count == 0 && slices && !Fitting.Fits(line.Size.Height, contentHeight)))
            {

                var sliceCount = index == firstLine ? start.Slices : 0;
                var next = MonolithicSlices.Next(box, start, line, shown, sliceCount, contentHeight);
                if (next.IsFailure || next.Value.HasNoValue)
                {
                    return next.IsFailure ? Result<Maybe<SlicedBox.Content>, Error>.Failure(next.Error) : SlicedBox.NothingFits;
                }

                var (slice, shownAfter) = next.Value.Value;
                placed.Add(new PlacedFragment(new Point(0, bottom), slice));
                bottom += slice.Size.Height;
                if (shownAfter is { } after)
                {
                    return SlicedBox.Placed(placed.ToImmutable(), bottom, new InlineBreakToken(index) { Shown = after, Slices = sliceCount + 1 });
                }

                continue;
            }

            if (!Fitting.Fits(bottom + line.Size.Height, contentHeight))
            {
                if (placed.Count == 0)
                {
                    return SlicedBox.NothingFits;
                }

                var (before, appeal) = BreakWhereFull(style, firstLine, index, lines.Count);
                var kept = placed.Take(before - firstLine).ToImmutableArray();
                var height = kept.Length == 0 ? 0 : kept[^1].Offset.Y + kept[^1].Fragment.Size.Height;
                return SlicedBox.Placed([.. kept], height, new InlineBreakToken(before), appeal);
            }

            placed.Add(new PlacedFragment(new Point(0, bottom), line));
            bottom += line.Size.Height;
        }

        // The best breakpoint of the complete fragment, reported for a parent that may have to break here instead (a
        // break before the fragment's first line is no breakpoint of the fragment).
        return SlicedBox.Placed(placed.ToImmutable(), bottom, null, bestBreak: BestBreakInside(style, firstLine, lines.Count), atEnd: new InlineBreakToken(lines.Count));
    }

    /// <summary>
    /// THE RULE FOR ORPHANS AND WIDOWS where the page is full (CSS Fragmentation 3 §3.3; §4.4 rule 3: "Breaking at a
    /// class B break point is allowed only if the number of line boxes between the break and the start of the enclosing
    /// block box is the value of orphans or more, and the number of line boxes between the break and the end of the box
    /// is the value of widows or more"), as Chromium applies it (<c>third_party/blink/renderer/core/layout/
    /// block_layout_algorithm.cc</c>, read for its rule, which the reference prints): the line <paramref name="full"/> no
    /// longer fits, and this fragment holds the lines from <paramref name="firstLine"/> up to it.
    /// <list type="bullet">
    /// <item>Fewer lines than <c>orphans</c> on the page — on a page that continues the paragraph, fewer than both values
    /// ask for, since its lines follow a break as well ("what was seen as trailing widows in the previous fragment is
    /// essentially orphans for us now") — break there, as a violation: a better break before the paragraph moves it to
    /// the next page whole.</item>
    /// <item>Enough lines follow (<c>widows</c>): break there, a perfect break.</item>
    /// <item>Too few follow: move lines to the next page so that <c>widows</c> follow, but keep at least <c>orphans</c>
    /// on the page — orphans win where the paragraph is too short for both, which is how Chromium breaks a three-line
    /// paragraph with the initial values (case <c>c-few-lines</c>: two lines stay, one moves) — a perfect break.</item>
    /// </list>
    /// </summary>
    /// <param name="style">The paragraph's style.</param>
    /// <param name="firstLine">The first line on this page.</param>
    /// <param name="full">The first line that does not fit.</param>
    /// <param name="lineCount">The paragraph's lines.</param>
    /// <returns>The line the page breaks before, and the appeal of that break.</returns>
    internal static (int Before, BreakAppeal Appeal) BreakWhereFull(BoxStyle style, int firstLine, int full, int lineCount)
    {
        var needed = firstLine == 0 ? style.Orphans : Math.Max(style.Orphans, style.Widows);
        if (full - firstLine < needed)
        {
            return (full, BreakAppeal.ViolatesOrphansWidows);
        }

        if (lineCount - full >= style.Widows)
        {
            return (full, BreakAppeal.Perfect);
        }

        var lines = lineCount - firstLine;
        return (firstLine + Math.Max(lines - style.Widows, Math.Min(lines, style.Orphans)), BreakAppeal.Perfect);
    }

    /// <summary>
    /// The best breakpoint inside a complete fragment, for a parent that may have to break there instead (Chromium's
    /// <c>UpdateEarlyBreakBetweenLines</c>, same file): the latest break that leaves <c>widows</c> lines after it and keeps
    /// <c>orphans</c> before it, a perfect break; where the fragment has too few lines for both, the break before its
    /// last line, a violation of orphans and widows. None for a fragment of one line: a break before its first line is
    /// no breakpoint of the fragment.
    /// </summary>
    /// <param name="style">The paragraph's style.</param>
    /// <param name="firstLine">The first line on this page.</param>
    /// <param name="lineCount">The paragraph's lines.</param>
    /// <returns>The early break, or null.</returns>
    internal static InlineEarlyBreak? BestBreakInside(BoxStyle style, int firstLine, int lineCount)
    {
        var lines = lineCount - firstLine;
        if (lines < 2)
        {
            return null;
        }

        var before = Math.Max(lines - style.Widows, Math.Min(lines - 1, style.Orphans));
        return before < style.Orphans || lines - before < style.Widows
            ? new InlineEarlyBreak(lineCount - 1, BreakAppeal.ViolatesOrphansWidows)
            : new InlineEarlyBreak(firstLine + before, BreakAppeal.Perfect);
    }
}
