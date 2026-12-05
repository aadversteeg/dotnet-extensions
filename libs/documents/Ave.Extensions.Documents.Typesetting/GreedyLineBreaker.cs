using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Ave.Extensions.Documents.Core;
using Ave.Extensions.Documents.Typesetting.LineBreaking;
using Ave.Extensions.ErrorPaths;
using Ave.Extensions.Functional;

namespace Ave.Extensions.Documents.Typesetting;

/// <summary>
/// Shapes a piece of one run's text as a line shows it, for the line breaker (<see cref="GreedyLineBreaker"/>): the run's
/// font and size, the piece alone, and — where the line breaks at a soft hyphen the piece ends with — the hyphen that shows
/// there (<see cref="Shaper.ShapeLinePiece(string, Fonts.TrueTypeFont, double, bool, LineShapingBudget)"/>).
/// </summary>
/// <remarks>
/// All pieces of one paragraph draw on ONE <paramref name="budget"/>, which the breaker makes for the paragraph and hands
/// to every call: a reshaper must pass it on to the shaper, as the layout does. A reshaper that shapes with a budget of its
/// own per piece gives up the bound on the paragraph's work.
/// </remarks>
/// <param name="run">The run's index.</param>
/// <param name="text">The piece of the run's text.</param>
/// <param name="showsHyphen">True when the piece ends with a soft hyphen where the line breaks, which shows as a hyphen.</param>
/// <param name="budget">The budget of the paragraph the piece belongs to.</param>
/// <returns>The piece's glyphs, or a shaping error (also when the budget is spent).</returns>
public delegate Result<ValueList<ShapedGlyph>, Error> LineShaper(int run, string text, bool showsHyphen, LineShapingBudget budget);

/// <summary>
/// Breaks a paragraph into lines with the greedy ("first fit") method browsers use for CSS text: fill each
/// line with as many pieces as fit, then start the next line. The places where a line may end are the break
/// opportunities of the Unicode Line Breaking Algorithm (<see cref="UnicodeLineBreaking"/>, UAX #14).
/// </summary>
/// <remarks>
/// The function works on a whole paragraph — the pieces come from <see cref="BreakableSegments"/> — and decides each
/// line from the lines before it only; it does not weigh the paragraph as a whole as an optimal (Knuth–Plass) breaker
/// does.
/// </remarks>
public static class GreedyLineBreaker
{
    /// <summary>The soft hyphen U+00AD.</summary>
    private const char SoftHyphen = '­';

    /// <summary>
    /// How many earlier break opportunities of one line are tried with the line shaped as it is, after the line measured with
    /// the paragraph's glyphs stopped fitting. Shaping a line's ends again changes its width by a kerning pair or a ligature,
    /// so in real text the first or the second opportunity fits; past this number the line takes its first opportunity,
    /// which always may hold its first piece. It bounds the work of one line by a fixed multiple of its length.
    /// </summary>
    public const int MaxEarlierBreaksTried = 4;

    /// <summary>The glyphs put on the lines the breaker built on this thread, each line it tried counted, for the tests of
    /// bounded work.</summary>
    [ThreadStatic]
    internal static long GlyphsLaid;

    /// <summary>The places a cut measured on this thread (THE RULE FOR A CUT WORD), for the tests of bounded work.</summary>
    [ThreadStatic]
    internal static long PlacesMeasured;

    /// <summary>
    /// Breaks the shaped runs of one paragraph into lines no wider than <paramref name="availableWidth"/>, without
    /// shaping anything again: a line end inside a cluster is not used, and the glyphs at a line's ends are the
    /// paragraph's (for glyphs made by hand, which have no font to shape with). Otherwise as
    /// <see cref="BreakLines(IReadOnlyList{ValueList{ShapedGlyph}}, double, LineShaper)"/>.
    /// </summary>
    /// <param name="runs">The shaped glyphs of each run, in order, after white-space collapsing.</param>
    /// <param name="availableWidth">The width of the line box, in points.</param>
    /// <returns>The lines, top to bottom; empty when the paragraph has no visible text.</returns>
    public static ValueList<TextLine> BreakLines(IReadOnlyList<ValueList<ShapedGlyph>> runs, double availableWidth) =>
        Break(runs, [], availableWidth, reshape: null, _ => LineEndShaping.KeepParagraphGlyphs).Value;

    /// <summary>
    /// Breaks the shaped runs of one paragraph into lines no wider than <paramref name="availableWidth"/>.
    /// </summary>
    /// <remarks>
    /// The rules applied, in CSS terms:
    /// <list type="bullet">
    /// <item>A line ends where the next piece would not fit (<see cref="Fitting.Fits"/>), not counting the spaces at
    /// the piece's end, which would hang at the end of the line. A piece that shows nothing (spaces, invisible
    /// characters, a forced break) never widens the line, so it never ends one: it stays on the line, even on a line
    /// that already overflows with a piece wider than the line.</item>
    /// <item>Spaces at the start and at the end of a line are removed (CSS Text 3 §4.1.2, "Phase II: Trimming and
    /// Positioning"); UAX #14 puts the opportunity AFTER a run of spaces (LB18), so they end the line before.
    /// Invisible characters among those spaces (a soft hyphen, a zero width space, a word joiner) do not keep them, at
    /// either end: the spaces go, the invisible characters stay as text without width, and no line is made of invisible
    /// characters alone. So the lines are the same as without them.</item>
    /// <item>A line always ends after a mandatory break (UAX #14 "!"); an empty line is not made.</item>
    /// <item>A line that breaks after a soft hyphen shows a hyphen there (UAX #14 §5.4; CSS Text 3 §5.3, <c>hyphens: manual</c>).
    /// A segment that ends in a soft hyphen goes on the line only when it fits with that hyphen — LIMIT: so a line may
    /// end one segment earlier than it would if the segment after it also fitted, which would make the hyphen
    /// unnecessary.</item>
    /// <item>An atomic inline (<see cref="ShapedGlyph.IsAtomicInline"/>, an image in the line) is a piece of its own: a line
    /// may break before and after it (<see cref="LineBreaking.BreakableSegments.Split"/>), it is never shaped again, and it
    /// is wider than nothing only by its own advance.</item>
    /// <item>A piece wider than the whole line is put on a line of its own and overflows it: there is no break
    /// opportunity inside it, and <c>overflow-wrap: normal</c> does not break words (CSS Text 3 §5.4).</item>
    /// <item>THE RULE FOR SHAPING AT A BREAK, Chromium's (Blink <c>ShapingLineBreaker::ShapeLine</c>, shaping_line_breaker.cc: "Unless the break
    /// opportunity is at a safe-to-break boundary (as identified by HarfBuzz) the beginning and/or end of the line is
    /// reshaped to account for differences caused by breaking"): the paragraph is shaped once, and a line keeps the
    /// paragraph's glyphs except at an end that is not safe to break — a place the shaper marked
    /// (<see cref="ShapedGlyph.UnsafeToBreak"/>: a kerning pair, a mark on its base, as HarfBuzz marks them,
    /// hb-buffer.h <c>HB_GLYPH_FLAG_UNSAFE_TO_BREAK</c>) or a place inside a cluster (a ligature across a soft hyphen or a
    /// zero width space); the start of a run that the paragraph shaped with the run before it is such a place when the
    /// shaper marked it. There the text from that end to the nearest safe place, or to the run's own border, is shaped
    /// again on its own, with
    /// <paramref name="reshape"/>: the start of a wrapped line without what went before, the end of a line without what
    /// follows. So a line can differ from shaping its text alone: the middle keeps the paragraph's glyphs, and the half of a
    /// ligature cut at the end is shaped without the rest. At a collapsible space the end is kept or shaped again before
    /// the space as <see cref="LineEndShaping"/> says. The hyphen shown at a soft hyphen is shaped alone and put after
    /// the line (<see cref="ShapedGlyph.BreakHyphen"/>; Blink <c>HyphenResult::Shape</c>, hyphen_result.cc): it is never kerned with the
    /// letter before it.</item>
    /// <item>WHERE THE LINE ENDS: the breaker measures each candidate line with the paragraph's glyphs (a running sum,
    /// so one step per candidate; a ligature cut by the break counts for its share of characters, the hyphen not at all)
    /// and finds the first piece that no longer fits. The line before that piece is then shaped as it is, with its hyphen;
    /// when that makes it too wide, the break opportunity before it is tried, up to <see cref="MaxEarlierBreaksTried"/> of
    /// them, as Chromium's line breaker steps back from the place the paragraph's glyphs give when the line's own shaping
    /// does not fit (<c>ShapingLineBreaker::ShapeLine</c>). A line before a forced break is checked the same way.</item>
    /// </list>
    /// <para>BOUNDED WORK: preparing the paragraph is a fixed number of passes over its glyphs; each candidate costs one
    /// step; each line shapes its ends again for at most <see cref="MaxEarlierBreaksTried"/> + 2 candidates, each time
    /// at most the line's own text. All pieces of the paragraph are shaped under one <see cref="LineShapingBudget"/>,
    /// which the breaker makes for this call and hands to <paramref name="reshape"/>; when it is spent, the paragraph is
    /// refused with its error.</para>
    /// </remarks>
    /// <param name="runs">The shaped glyphs of each run, in order, after white-space collapsing.</param>
    /// <param name="availableWidth">The width of the line box, in points.</param>
    /// <param name="reshape">Shapes a piece of a run again as a line shows it.</param>
    /// <returns>The lines, top to bottom (empty when the paragraph has no visible text), or a shaping error.</returns>
    public static Result<ValueList<TextLine>, Error> BreakLines(IReadOnlyList<ValueList<ShapedGlyph>> runs, double availableWidth, LineShaper reshape) =>
        Break(runs, [], availableWidth, reshape, _ => LineEndShaping.KeepParagraphGlyphs);

    /// <summary>
    /// Breaks the shaped runs of one paragraph into lines no wider than <paramref name="availableWidth"/>, doing
    /// <paramref name="atSpace"/> at the end of a line that ends at a collapsible space; otherwise as
    /// <see cref="BreakLines(IReadOnlyList{ValueList{ShapedGlyph}}, double, LineShaper)"/>, which keeps the paragraph's
    /// glyphs there, as for start-aligned text.
    /// </summary>
    /// <param name="runs">The shaped glyphs of each run, in order, after white-space collapsing.</param>
    /// <param name="availableWidth">The width of the line box, in points.</param>
    /// <param name="reshape">Shapes a piece of a run again as a line shows it.</param>
    /// <param name="atSpace">What is done at a line end at a collapsible space.</param>
    /// <returns>The lines, top to bottom (empty when the paragraph has no visible text), or a shaping error.</returns>
    public static Result<ValueList<TextLine>, Error> BreakLines(
        IReadOnlyList<ValueList<ShapedGlyph>> runs, double availableWidth, LineShaper reshape, LineEndShaping atSpace) =>
        Break(runs, [], availableWidth, reshape, _ => atSpace);

    /// <summary>
    /// Breaks the shaped runs of one paragraph into lines no wider than <paramref name="availableWidth"/>, each run by its
    /// white-space properties (<paramref name="modes"/>); otherwise as
    /// <see cref="BreakLines(IReadOnlyList{ValueList{ShapedGlyph}}, double, LineShaper, LineEndShaping)"/>, which breaks
    /// every run with the initial values.
    /// </summary>
    /// <remarks>
    /// THE RULE FOR PRESERVED SPACES AT A LINE'S ENDS (CSS Text 3 §4.1.2, "Phase II: Trimming and Positioning": "the UA must
    /// (unconditionally) hang this sequence, unless the sequence is followed by a forced line break, in which case it must
    /// conditionally hang the sequence instead"; §8.2, a glyph that conditionally hangs "is not considered when measuring the
    /// line's contents for fit; however, any part of it that does not fit is considered to hang"), as Chromium
    /// does it (Blink <c>LineInfo::ComputeTrailingSpaceWidth</c>, core/layout/inline/line_info.cc): a preserved space is not
    /// removed at the start of a line (case <c>ws-pre-wrap</c>: "   lead" starts three spaces in; <c>ws-lead</c>: spaces alone
    /// before a soft wrap make a line of their own). At the end of a line the preserved spaces hang (<see cref="ShapedGlyph.Hangs"/>):
    /// they are not measured for fit, and their advance is only the part that stays inside the line. At a soft wrap that is
    /// nothing, they hang whole ("unconditional"; <c>ws-hang-pre-wrap</c>: right-aligned and justified lines end with the
    /// word before them at the edge). Before a forced break and at the paragraph's end they hang only as far as they do not
    /// fit ("conditional", Chromium: "only the part of the trailing spaces that overflow the line actually hang"; cases
    /// <c>ws-hang-pre-wrap</c> and <c>ws-forced</c>: "aa" and four spaces right-aligned in a wide line ends the spaces' width
    /// before the edge, with twenty spaces in a 40pt line "aa" starts at the left edge). So the min-content width does not
    /// count them and the max-content width does (§8.2: "not taken into account when computing min-content sizes …, but they
    /// are taken into account for max-content sizes"; case <c>ws-intrinsic</c>).
    /// </remarks>
    /// <param name="runs">The shaped glyphs of each run, in order, after white-space collapsing.</param>
    /// <param name="modes">The white-space properties of each run, in order (a run without an entry has the initial values).</param>
    /// <param name="availableWidth">The width of the line box, in points.</param>
    /// <param name="reshape">Shapes a piece of a run again as a line shows it.</param>
    /// <param name="atSpace">What is done at a line end at a collapsible space.</param>
    /// <returns>The lines, top to bottom (empty when the paragraph has no visible text), or a shaping error.</returns>
    public static Result<ValueList<TextLine>, Error> BreakLines(
        IReadOnlyList<ValueList<ShapedGlyph>> runs, IReadOnlyList<RunWhiteSpace> modes, double availableWidth, LineShaper reshape, LineEndShaping atSpace) =>
        Break(runs, modes, availableWidth, reshape, _ => atSpace);

    /// <summary>
    /// Breaks the shaped runs of one paragraph into lines as
    /// <see cref="BreakLines(IReadOnlyList{ValueList{ShapedGlyph}}, IReadOnlyList{RunWhiteSpace}, double, LineShaper, LineEndShaping)"/>,
    /// with what is done at a line end at a collapsible space given per run (<paramref name="atSpace"/>): the run of that
    /// space decides, as Chromium asks the item the line ends in whether it needs an accurate end position (Blink
    /// <c>NeedsAccurateEndPosition(const InlineItem&amp;)</c>, core/layout/inline/line_breaker.cc: an item with a text
    /// decoration does).
    /// </summary>
    /// <param name="runs">The shaped glyphs of each run, in order, after white-space collapsing.</param>
    /// <param name="modes">The white-space properties of each run, in order (a run without an entry has the initial values).</param>
    /// <param name="availableWidth">The width of the line box, in points.</param>
    /// <param name="reshape">Shapes a piece of a run again as a line shows it.</param>
    /// <param name="atSpace">What is done at a line end at a collapsible space, per run, in order (a run without an entry
    /// keeps the paragraph's glyphs).</param>
    /// <param name="textItemStep">The step each text item's width is rounded up to, in points; 0 (the default) keeps the
    /// widths exact. THE RULE FOR THE TEXT ITEM WIDTH: a text item is the part of one run that lies on one line, its
    /// <see cref="LineSegment"/>; with a positive step its width is its glyphs' advances rounded up to the step
    /// (<see cref="LineSegment.Width"/>), and a line fits when the sum of its items' widths fits in the line's room, the
    /// available width and one step (THE RULE FOR THE ROOM OF A LINE, <see cref="RoomOf"/>), as Blink's line breaker
    /// sums each item's <c>ShapeResult::SnappedWidth</c> (shape_result.h; <c>LayoutUnit::FromFloatCeil</c>, layout_unit.h, 1/64 px;
    /// <c>core/layout/inline/line_breaker.cc</c>, <c>LineBreaker::HandleText</c>). An atomic inline is not a text item: its
    /// width stays as it is. The running sum that finds the first piece that no longer fits stays exact; the line it
    /// finds is checked with the rounded widths, and an earlier break is tried when that does not fit (WHERE THE LINE
    /// ENDS). Cases <c>ta-items</c>, <c>ta-items-right</c> and <c>ta-items-fit</c> of <c>tools/reference/chromium</c>.</param>
    /// <param name="tailoring">Which rules find the places where a line may end: the standard's (the default), those of
    /// Chromium's print (<see cref="LineBreaking.ChromiumLineBreaking"/>) or ReportViewer's table
    /// (<see cref="LineBreaking.ReportViewerLineBreaking"/>).</param>
    /// <returns>The lines, top to bottom (empty when the paragraph has no visible text), or a shaping error.</returns>
    public static Result<ValueList<TextLine>, Error> BreakLines(
        IReadOnlyList<ValueList<ShapedGlyph>> runs, IReadOnlyList<RunWhiteSpace> modes, double availableWidth, LineShaper reshape, IReadOnlyList<LineEndShaping> atSpace,
        double textItemStep = 0, LineBreakTailoring tailoring = LineBreakTailoring.None) =>
        Break(runs, modes, availableWidth, reshape, run => run < atSpace.Count ? atSpace[run] : LineEndShaping.KeepParagraphGlyphs, textItemStep, tailoring);

    private static Result<ValueList<TextLine>, Error> Break(
        IReadOnlyList<ValueList<ShapedGlyph>> runs, IReadOnlyList<RunWhiteSpace> modes, double availableWidth, LineShaper? reshape, Func<int, LineEndShaping> atSpace,
        double textItemStep = 0, LineBreakTailoring tailoring = LineBreakTailoring.None)
    {
        var paragraph = BreakableSegments.Split(runs, modes, canShapeAgain: reshape is not null, tailoring);
        var shaping = new LineEnds(paragraph, reshape, reshape is null ? null : new LineShapingBudget(paragraph.Text.Length), atSpace, availableWidth, tailoring);
        var room = RoomOf(availableWidth, textItemStep);
        var lines = ImmutableArray.CreateBuilder<TextLine>();
        var segments = paragraph.Segments;
        var candidates = new List<int>();
        var lineStart = 0;
        var occupied = false;
        var index = 0;

        // THE RULE FOR A CUT WORD: the line ends inside its first word; the rest of that word starts the next line, whose
        // candidates (in the last line's loop) all lie after the cut.
        void TakeCut(CutLine piece, bool keepCandidates = false, bool wordBreak = false)
        {
            Add(lines, paragraph.Rules, piece.Glyphs, forced: false, textItemStep, wordBreak);
            (lineStart, occupied, index) = (piece.Offset, false, paragraph.SegmentAt(piece.Offset));
            if (!keepCandidates)
            {
                candidates.Clear();
            }
        }

        var spacesChecked = -1;
        while (index < segments.Length)
        {
            // A line that starts with more spaces than it holds (THE RULE FOR A LINE OF SPACES).
            if (!occupied && candidates.Count == 0 && lineStart != spacesChecked)
            {
                spacesChecked = lineStart;
                var spacesOnly = shaping.SpacesOnly(lineStart);
                if (spacesOnly.IsFailure)
                {
                    return Result<ValueList<TextLine>, Error>.Failure(spacesOnly.Error);
                }

                if (spacesOnly.Value is { } spacesLine)
                {
                    TakeCut(spacesLine, wordBreak: true);
                    continue;
                }
            }

            var segment = segments[index];

            // A segment of nothing with a place — spaces, edges of inline boxes, no visible glyph and no invisible character
            // (THE RULE FOR A CHARACTER WITHOUT WIDTH) — never ends a line.
            if (occupied && !segment.IsBlank)
            {
                candidates.Add(index);
                if (!Fitting.Fits(shaping.Width(lineStart, segment.End), room))
                {
                    var early = shaping.CutBefore(lineStart, segments[candidates[0]].Start, room, textItemStep);
                    if (early.IsFailure)
                    {
                        return Result<ValueList<TextLine>, Error>.Failure(early.Error);
                    }

                    if (early.Value is { } earlyPiece)
                    {
                        TakeCut(earlyPiece);
                        continue;
                    }

                    var taken = shaping.LineBefore(lineStart, candidates, room, textItemStep);
                    if (taken.IsFailure)
                    {
                        return Result<ValueList<TextLine>, Error>.Failure(taken.Error);
                    }

                    var cut = shaping.CutIfOverflowing(lineStart, taken.Value, candidates[0], room, textItemStep);
                    if (cut.IsFailure)
                    {
                        return Result<ValueList<TextLine>, Error>.Failure(cut.Error);
                    }

                    if (cut.Value is { } piece)
                    {
                        TakeCut(piece);
                        continue;
                    }

                    var spaces = shaping.SpacesAtWrap(lineStart, taken.Value.Segment);
                    if (spaces.IsFailure)
                    {
                        return Result<ValueList<TextLine>, Error>.Failure(spaces.Error);
                    }

                    if (spaces.Value is { } spacesPiece)
                    {
                        TakeCut(spacesPiece, wordBreak: true);
                        continue;
                    }

                    Add(lines, paragraph.Rules, taken.Value.Glyphs, forced: false, textItemStep, shaping.EndsAtWordBreak(lineStart, segments[taken.Value.Segment].Start));
                    lineStart = segments[taken.Value.Segment].Start;
                    occupied = false;
                    candidates.Clear();

                    // The pieces from the break on start the next line.
                    index = taken.Value.Segment;
                    continue;
                }
            }

            // A new line does not start with spaces: a segment of spaces alone leaves it empty.
            occupied = occupied || segment.HasGlyphsBesideSpaces;
            if (segment.EndsWithMandatoryBreak)
            {
                // A line before a forced break that is one word too wide for it is cut, by the paragraph's widths before it is
                // shaped as a line and by the line's own after.
                var alone = candidates.Count == 0 || candidates[^1] != index;
                var early = alone ? shaping.CutBefore(lineStart, segment.End, room, textItemStep) : Result<CutLine?, Error>.Success(null);
                if (early.IsFailure)
                {
                    return Result<ValueList<TextLine>, Error>.Failure(early.Error);
                }

                if (early.Value is { } earlyPiece)
                {
                    TakeCut(earlyPiece);
                    continue;
                }

                var line = shaping.Line(lineStart, segment.End, breaksHere: true);
                if (line.IsFailure)
                {
                    return Result<ValueList<TextLine>, Error>.Failure(line.Error);
                }

                if (alone && !Fitting.Fits(shaping.LineWidth(line.Value, textItemStep, lineStart), room))
                {
                    var shaped = shaping.Cut(lineStart, segment.End, room, textItemStep);
                    if (shaped.IsFailure)
                    {
                        return Result<ValueList<TextLine>, Error>.Failure(shaped.Error);
                    }

                    if (shaped.Value is { } shapedPiece)
                    {
                        TakeCut(shapedPiece);
                        continue;
                    }
                }

                // The line before a forced break, shaped as it is, may not fit where its glyphs in the paragraph did: then it
                // breaks before one of its pieces, as any other line.
                if (candidates.Count > 0 && candidates[^1] == index && !Fitting.Fits(shaping.LineWidth(line.Value, textItemStep, lineStart), room))
                {
                    var taken = shaping.LineBefore(lineStart, candidates, room, textItemStep);
                    if (taken.IsFailure)
                    {
                        return Result<ValueList<TextLine>, Error>.Failure(taken.Error);
                    }

                    var cut = shaping.CutIfOverflowing(lineStart, taken.Value, candidates[0], room, textItemStep);
                    if (cut.IsFailure)
                    {
                        return Result<ValueList<TextLine>, Error>.Failure(cut.Error);
                    }

                    if (cut.Value is { } piece)
                    {
                        TakeCut(piece);
                        continue;
                    }

                    var spaces = shaping.SpacesAtWrap(lineStart, taken.Value.Segment);
                    if (spaces.IsFailure)
                    {
                        return Result<ValueList<TextLine>, Error>.Failure(spaces.Error);
                    }

                    if (spaces.Value is { } spacesPiece)
                    {
                        TakeCut(spacesPiece, wordBreak: true);
                        continue;
                    }

                    Add(lines, paragraph.Rules, taken.Value.Glyphs, forced: false, textItemStep, shaping.EndsAtWordBreak(lineStart, segments[taken.Value.Segment].Start));
                    lineStart = segments[taken.Value.Segment].Start;
                    occupied = false;
                    candidates.Clear();
                    index = taken.Value.Segment;
                    continue;
                }

                Add(lines, paragraph.Rules, line.Value, forced: true, textItemStep, wordBreak: true);
                lineStart = segment.End;
                occupied = false;
                candidates.Clear();
            }

            index++;
        }

        // The last line, checked as the line before a forced break: its end is shaped again before a space it ends with.
        while (true)
        {
            if (lineStart != spacesChecked)
            {
                spacesChecked = lineStart;
                var spacesOnly = shaping.SpacesOnly(lineStart);
                if (spacesOnly.IsFailure)
                {
                    return Result<ValueList<TextLine>, Error>.Failure(spacesOnly.Error);
                }

                if (spacesOnly.Value is { } spacesLine)
                {
                    TakeCut(spacesLine, keepCandidates: true, wordBreak: true);
                    candidates.RemoveAll(candidate => segments[candidate].Start <= lineStart);
                    continue;
                }
            }

            // A first word too wide for the line is cut before it is shaped as a line (THE RULE FOR A CUT WORD).
            var early = shaping.CutBefore(lineStart, candidates.Count == 0 ? paragraph.Text.Length : segments[candidates[0]].Start, room, textItemStep);
            if (early.IsFailure)
            {
                return Result<ValueList<TextLine>, Error>.Failure(early.Error);
            }

            if (early.Value is { } earlyPiece)
            {
                TakeCut(earlyPiece, keepCandidates: true);
                continue;
            }

            var last = shaping.Line(lineStart, paragraph.Text.Length, breaksHere: false);
            if (last.IsFailure)
            {
                return Result<ValueList<TextLine>, Error>.Failure(last.Error);
            }

            var fits = Fitting.Fits(shaping.LineWidth(last.Value, textItemStep, lineStart), room);
            if (!fits && candidates.Count == 0)
            {
                // One word too wide for the line as it is shaped: cut, or it overflows.
                var alone = shaping.Cut(lineStart, paragraph.Text.Length, room, textItemStep);
                if (alone.IsFailure)
                {
                    return Result<ValueList<TextLine>, Error>.Failure(alone.Error);
                }

                if (alone.Value is { } piece)
                {
                    TakeCut(piece, keepCandidates: true);
                    continue;
                }
            }

            if (candidates.Count == 0 || fits)
            {
                AddLast(lines, paragraph.Rules, last.Value, textItemStep);

                // A line ends at a word break only when a later line of the paragraph holds drawn text: not the paragraph's
                // last line, also where it ends with a forced break, nor a line followed only by lines without drawn text
                // (THE RULE FOR A WORD BREAK AT A LINE'S END).
                var drawnTextLater = false;
                for (var at = lines.Count - 1; at >= 0; at--)
                {
                    if (!drawnTextLater && lines[at].EndsAtWordBreak)
                    {
                        lines[at] = lines[at] with { EndsAtWordBreak = false };
                    }

                    drawnTextLater = drawnTextLater || lines[at].Segments.Any(segment => segment.Glyphs.Any(HoldsDrawnText));
                }

                return Result<ValueList<TextLine>, Error>.Success(lines.ToImmutable());
            }

            // Too wide: break before one of its pieces, and lay out the rest as the last line again.
            var taken = shaping.LineBefore(lineStart, candidates, room, textItemStep);
            if (taken.IsFailure)
            {
                return Result<ValueList<TextLine>, Error>.Failure(taken.Error);
            }

            var cutLast = shaping.CutIfOverflowing(lineStart, taken.Value, candidates[0], room, textItemStep);
            if (cutLast.IsFailure)
            {
                return Result<ValueList<TextLine>, Error>.Failure(cutLast.Error);
            }

            if (cutLast.Value is { } pieceOfLast)
            {
                TakeCut(pieceOfLast, keepCandidates: true);
                continue;
            }

            var spacesOfLast = shaping.SpacesAtWrap(lineStart, taken.Value.Segment);
            if (spacesOfLast.IsFailure)
            {
                return Result<ValueList<TextLine>, Error>.Failure(spacesOfLast.Error);
            }

            if (spacesOfLast.Value is { } spacesPieceOfLast)
            {
                // The next line starts at a space before the break: the places from the break on stay places.
                TakeCut(spacesPieceOfLast, keepCandidates: true, wordBreak: true);
                candidates.RemoveAll(candidate => candidate < taken.Value.Segment);
                continue;
            }

            Add(lines, paragraph.Rules, taken.Value.Glyphs, forced: false, textItemStep, shaping.EndsAtWordBreak(lineStart, segments[taken.Value.Segment].Start));
            var restart = taken.Value.Segment;
            lineStart = segments[restart].Start;
            candidates.RemoveAll(candidate => candidate <= restart);
        }
    }

    /// <summary>The width a line may take (THE RULE FOR THE ROOM OF A LINE): the available width, and with a positive
    /// <paramref name="textItemStep"/> one step more. Chromium's print keeps a line on which the text items' widths, each
    /// rounded up to 1/64 CSS pixel (THE RULE FOR THE TEXT ITEM WIDTH), add up to one 1/64 pixel more than the line box,
    /// whose width is cut to 1/64 pixel (<c>LengthRounding.SixtyFourthPixels</c>), and wraps one that is two over, as Blink's
    /// line breaker fits a line to <c>AvailableWidthToFit()</c>, the available width plus one layout unit
    /// (<c>AvailableWidth().AddEpsilon()</c>, <c>core/layout/inline/line_breaker.h</c>, <c>LineBreaker::CanFitOnLine</c>).
    /// Measured on Chromium 159's print: case <c>ta-fit-room</c> of <c>tools/reference/chromium</c>, from a sweep of eight
    /// texts at 8 to 16pt, left-aligned and justified, the box width in steps of 0.002pt around the line's width.</summary>
    private static double RoomOf(double availableWidth, double textItemStep) => textItemStep > 0 ? availableWidth + textItemStep : availableWidth;

    private static bool EndsWithSoftHyphen(BreakableSegments.Paragraph paragraph, int end) => end > 0 && paragraph.Text[end - 1] == SoftHyphen;

    /// <summary>The width of a line's glyphs: per consecutive stretch of one run (a text item) its advances, rounded up to
    /// <paramref name="textItemStep"/> unless it is an atomic inline (THE RULE FOR THE TEXT ITEM WIDTH), as
    /// <see cref="Add"/> makes its segments.</summary>
    private static double WidthOf(List<BreakableSegments.RunGlyph> line, double textItemStep)
    {
        if (textItemStep <= 0)
        {
            return line.Sum(glyph => glyph.Glyph.Advance);
        }

        var (width, item, first) = (0.0, 0.0, 0);
        for (var index = 0; index < line.Count; index++)
        {
            item += line[index].Glyph.Advance;
            if (index == line.Count - 1 || line[index + 1].Run != line[first].Run)
            {
                width += LineSegment.RoundedUp(item, StepOf(line, first, index + 1, textItemStep));
                (item, first) = (0, index + 1);
            }
        }

        return width;
    }

    /// <summary>The step of the stretch of one run from <paramref name="from"/> to <paramref name="to"/>: none for an atomic
    /// inline or the edge of an inline box (<see cref="ShapedGlyph.Edge"/>, an item of its own), else <paramref name="textItemStep"/>.</summary>
    private static double StepOf(List<BreakableSegments.RunGlyph> line, int from, int to, double textItemStep)
    {
        for (var index = from; index < to; index++)
        {
            if (line[index].Glyph.IsAtomicInline || line[index].Glyph.Edge != InlineBoxEdge.None)
            {
                return 0;
            }
        }

        return textItemStep;
    }

    /// <summary>Adds the paragraph's last line (<see cref="Add"/>). THE RULE FOR AN EMPTY INLINE BOX: after a forced break,
    /// a line of nothing with a place is a line when the edge of an inline box on it takes room
    /// (<see cref="BreakableSegments.LineEndRules.TakesRoom"/>); so the edges after the paragraph's last forced break, when
    /// one of them takes room, are a line of their own after the line of the break, and the line the spaces and edges after
    /// a forced break make is kept. Edges without width stay where they are and make no line.</summary>
    private static void AddLast(ImmutableArray<TextLine>.Builder lines, BreakableSegments.LineEndRules rules, List<BreakableSegments.RunGlyph> all, double textItemStep)
    {
        var lastBreak = all.FindLastIndex(glyph => glyph.Glyph.IsLineBreak);
        var after = all.GetRange(lastBreak + 1, lastBreak < 0 ? 0 : all.Count - lastBreak - 1);
        if (after.Count > 0 && after.TrueForAll(glyph => glyph.Glyph.Edge != InlineBoxEdge.None) && after.Exists(glyph => BreakableSegments.LineEndRules.TakesRoom(glyph.Glyph)))
        {
            Add(lines, rules, all.GetRange(0, lastBreak + 1), forced: true, textItemStep, wordBreak: true);
            Add(lines, rules, after, forced: false, textItemStep, wordBreak: false, afterForcedBreak: true);
            return;
        }

        Add(lines, rules, all, forced: false, textItemStep, wordBreak: false, afterForcedBreak: lines.Count > 0 && lines[^1].EndsWithForcedBreak);
    }

    /// <summary>Adds a line, one segment per consecutive stretch of the same run, unless nothing with a place of its own
    /// (a visible glyph, an invisible character, a preserved space; THE RULE FOR A CHARACTER WITHOUT WIDTH) and no forced
    /// break is on it, and, <paramref name="afterForcedBreak"/>, no edge of an inline box that takes room (THE RULE FOR AN
    /// EMPTY INLINE BOX); each segment of text gets <paramref name="textItemStep"/> (THE RULE FOR THE TEXT ITEM
    /// WIDTH), and the line <paramref name="wordBreak"/> as <see cref="TextLine.EndsAtWordBreak"/>.</summary>
    private static void Add(ImmutableArray<TextLine>.Builder lines, BreakableSegments.LineEndRules rules, List<BreakableSegments.RunGlyph> all, bool forced, double textItemStep, bool wordBreak, bool afterForcedBreak = false)
    {
        if (!all.Exists(glyph => glyph.Glyph.IsLineBreak || !rules.HasNoPlace(glyph.Run, glyph.Glyph) || (afterForcedBreak && BreakableSegments.LineEndRules.TakesRoom(glyph.Glyph))))
        {
            return;
        }

        var segments = ImmutableArray.CreateBuilder<LineSegment>();
        var first = 0;
        for (var index = 1; index <= all.Count; index++)
        {
            if (index == all.Count || all[index].Run != all[first].Run)
            {
                segments.Add(new LineSegment(all[first].Run, [.. all.Skip(first).Take(index - first).Select(placed => placed.Glyph)], StepOf(all, first, index, textItemStep)));
                first = index;
            }
        }

        lines.Add(new TextLine(segments.ToImmutable(), forced) { EndsAtWordBreak = wordBreak });
    }

    /// <summary>True for a glyph that draws text: not white space, a forced break, an invisible character, an atomic inline
    /// or the edge of an inline box.</summary>
    private static bool HoldsDrawnText(ShapedGlyph glyph) =>
        !glyph.IsInvisible && !glyph.IsLineBreak && !glyph.IsAtomicInline && glyph.Edge == InlineBoxEdge.None && !string.IsNullOrWhiteSpace(glyph.Text);

    /// <summary>The line that is taken, and the segment the next line starts with.</summary>
    private sealed record Taken(List<BreakableSegments.RunGlyph> Glyphs, int Segment);

    /// <summary>The line that ends inside a word (THE RULE FOR A CUT WORD), and the offset in the text the next line starts at.</summary>
    private sealed record CutLine(List<BreakableSegments.RunGlyph> Glyphs, int Offset);

    /// <summary>One line of the paragraph from a start to an end: its glyphs in parts that the paragraph's lookups find in
    /// one step each.</summary>
    /// <param name="First">The first glyph whose cluster lies on the line, wholly or (at a break inside a cluster) in part.</param>
    /// <param name="LeadingEnd">After the spaces the line starts with (THE RULE FOR A CHARACTER WITHOUT WIDTH).</param>
    /// <param name="TrailingStart">The first of the spaces the line ends with (THE RULE FOR A CHARACTER WITHOUT WIDTH).</param>
    /// <param name="BodyEnd">Before the forced breaks the line ends with.</param>
    /// <param name="Last">After the line's last glyph.</param>
    /// <param name="Hyphen">True when the line shows a hyphen at the soft hyphen it ends with.</param>
    /// <param name="UnshownHyphen">The width of the hyphen the line does not show but must have room for (THE RULE FOR A
    /// SHOWN HYPHEN), 0 for none.</param>
    private readonly record struct Parts(int First, int LeadingEnd, int TrailingStart, int BodyEnd, int Last, bool Hyphen, double UnshownHyphen = 0);

    /// <summary>The lines of one paragraph: their widths measured with the paragraph's glyphs, and their glyphs with the
    /// ends shaped again (THE RULE FOR SHAPING AT A BREAK).</summary>
    private sealed class LineEnds(BreakableSegments.Paragraph paragraph, LineShaper? reshape, LineShapingBudget? budget, Func<int, LineEndShaping> atSpace, double availableWidth, LineBreakTailoring tailoring)
    {
        private readonly ImmutableArray<BreakableSegments.Placed> _glyphs = paragraph.Glyphs;

        // THE RULE FOR THE PIECES OF A LINE (LineBreakTailoring.ReportViewer): per stretch of glyphs of one run (a piece),
        // its index, its first glyph, after its last; the sum of the pieces before each, each to the nearest thousandth of
        // an inch; the sum of the glyphs before each, each to the nearest thousandth; whether a piece is a number.
        private int[]? _pieceOf;
        private int[] _pieceStart = [];
        private int[] _pieceEnd = [];
        private double[] _piecesBefore = [];
        private double[] _glyphsBefore = [];
        private bool[] _isNumber = [];
        private bool? _broken;

        /// <summary>True when THE RULE FOR THE PIECES OF A LINE applies: under <see cref="LineBreakTailoring.ReportViewer"/>,
        /// in a text that holds a forced break (README of <c>tools/reference/reportviewer</c>: only a value that holds a line
        /// break is laid out in pieces); a text of several runs without one keeps every other rule.</summary>
        private bool InPieces => tailoring == LineBreakTailoring.ReportViewer && (_broken ??= _glyphs.Any(placed => placed.Glyph.IsLineBreak));

        /// <summary>
        /// The width of the glyphs <paramref name="from"/> to <paramref name="to"/> for whether a line fits: under every
        /// tailoring but <see cref="LineBreakTailoring.ReportViewer"/>, and for glyphs of one run, their advances. Under
        /// ReportViewer's, THE RULE FOR THE PIECES OF A LINE: a line of several runs (the RDL front-end writes each number
        /// and each text between numbers of a value that holds a line break as a run of its own) is the sum of its pieces,
        /// each to the nearest thousandth of an inch, where a last piece that is a number after a space counts each glyph to
        /// the nearest thousandth (README of <c>tools/reference/reportviewer</c>, "Lines of a value that holds a line break":
        /// <c>text-break-fit-10</c>, <c>-digit-space-end-*</c>). Each step in one lookup.
        /// </summary>
        private double PiecesWidth(int from, int to)
        {
            if (!InPieces || to - from < 1)
            {
                return paragraph.Width(from, to);
            }

            var pieceOf = PieceIndex();
            var (first, last) = (pieceOf[from], pieceOf[to - 1]);
            if (first == last)
            {
                return paragraph.Width(from, to);
            }

            // The glyph-by-glyph width of a last number after a space is counted in one place, the line's measure
            // (LineWidth), which decides every line that ends with one.
            var lastStart = _pieceStart[last];
            return ThousandthInches.Nearest(paragraph.Width(from, _pieceEnd[first]))
                + (_piecesBefore[last] - _piecesBefore[first + 1])
                + ThousandthInches.Nearest(paragraph.Width(lastStart, to));
        }

        /// <summary>The width of a line's glyphs for whether it fits (THE RULE FOR THE TEXT ITEM WIDTH; under
        /// <see cref="LineBreakTailoring.ReportViewer"/> THE RULE FOR THE PIECES OF A LINE, the spaces that hang at its end
        /// counted as they are).</summary>
        public double LineWidth(List<BreakableSegments.RunGlyph> line, double textItemStep, int start)
        {
            if (!InPieces)
            {
                return WidthOf(line, textItemStep);
            }

            var end = line.Count;
            while (end > 0 && line[end - 1].Glyph.Hangs)
            {
                end--;
            }

            var hanging = 0.0;
            for (var index = end; index < line.Count; index++)
            {
                hanging += line[index].Glyph.Advance;
            }

            var pieces = new List<(int From, int To)>();
            for (var index = 0; index < end; index++)
            {
                if (index == 0 || line[index].Run != line[index - 1].Run)
                {
                    pieces.Add((index, index + 1));
                }
                else
                {
                    pieces[^1] = (pieces[^1].From, index + 1);
                }
            }

            if (pieces.Count < 2)
            {
                return line.Sum(glyph => glyph.Glyph.Advance);
            }

            var width = hanging;
            for (var piece = 0; piece < pieces.Count; piece++)
            {
                var (from, to) = pieces[piece];
                var glyphByGlyph = piece == pieces.Count - 1 && StartsValueLine(start) && line[from - 1].Glyph.IsSpace && IsNumber(line, from, to);
                width += glyphByGlyph
                    ? Enumerable.Range(from, to - from).Sum(index => ThousandthInches.Nearest(line[index].Glyph.Advance))
                    : ThousandthInches.Nearest(Enumerable.Range(from, to - from).Sum(index => line[index].Glyph.Advance));
            }

            return width;
        }

        /// <summary>True when the glyph at <paramref name="index"/> lies in a piece that is a number (THE RULE FOR THE PIECES OF
        /// A LINE).</summary>
        private bool IsNumberAt(int index)
        {
            if (index >= _glyphs.Length)
            {
                return false;
            }

            var piece = PieceIndex()[index];
            return _isNumber[piece];
        }

        /// <summary>True when a line from <paramref name="start"/> starts a line of the text: at its start or after a forced
        /// break, not after a wrap.</summary>
        private bool StartsValueLine(int start) => start == 0 || paragraph.Text[start - 1] is '\n' or '\r' or '\u2028' or '\u2029' or '\u0085' or '\v' or '\f';

        /// <summary>A number of THE RULE FOR THE PIECES OF A LINE: a digit first, then digits, full stops, slashes and a
        /// percent sign.</summary>
        private static bool IsNumber(List<BreakableSegments.RunGlyph> line, int from, int to) =>
            from < to && line[from].Glyph.Text is { Length: > 0 } text && (char.IsDigit(text[0]) || IsSign(text[0]))
            && Enumerable.Range(from, to - from).All(index => line[index].Glyph.Text.All(InNumber));

        /// <summary>A character a number of THE RULE FOR THE PIECES OF A LINE may hold: a digit, a separator between two
        /// digits (full stop, comma, slash, colon, hyphen, no-break space) or a sign before or after them.</summary>
        private static bool InNumber(char character) => char.IsDigit(character) || character is '.' or ',' or '/' or ':' or '-' or '\u00A0' || IsSign(character);

        /// <summary>A sign a number takes before or after its digits: <c>#</c>, <c>$</c>, <c>%</c>, the euro sign.</summary>
        private static bool IsSign(char character) => character is '#' or '$' or '%' or '\u20AC';

        /// <summary>True for a glyph that ends a number: a digit or a percent sign.</summary>
        private static bool EndsNumber(ShapedGlyph glyph) => glyph.Text is { Length: > 0 } text && (char.IsDigit(text[^1]) || IsSign(text[^1]));

        /// <summary>The pieces of the paragraph (THE RULE FOR THE PIECES OF A LINE), found once, in one pass.</summary>
        private int[] PieceIndex()
        {
            if (_pieceOf is { } known)
            {
                return known;
            }

            var count = _glyphs.Length;
            var pieceOf = new int[count];
            var (starts, ends, numbers) = (new List<int>(), new List<int>(), new List<bool>());
            _glyphsBefore = new double[count + 1];
            for (var index = 0; index < count; index++)
            {
                if (index == 0 || _glyphs[index].Run != _glyphs[index - 1].Run)
                {
                    starts.Add(index);
                    ends.Add(index);
                    numbers.Add(_glyphs[index].Glyph.Text is { Length: > 0 } text && (char.IsDigit(text[0]) || IsSign(text[0])));
                }

                pieceOf[index] = starts.Count - 1;
                ends[^1] = index + 1;
                numbers[^1] = numbers[^1] && _glyphs[index].Glyph.Text.All(InNumber);
                _glyphsBefore[index + 1] = _glyphsBefore[index] + ThousandthInches.Nearest(_glyphs[index].Glyph.Advance);
            }

            _piecesBefore = new double[starts.Count + 1];
            for (var piece = 0; piece < starts.Count; piece++)
            {
                _piecesBefore[piece + 1] = _piecesBefore[piece] + ThousandthInches.Nearest(paragraph.Width(starts[piece], ends[piece]));
            }

            (_pieceStart, _pieceEnd, _isNumber) = ([.. starts], [.. ends], [.. numbers]);
            _pieceOf = pieceOf;
            return pieceOf;
        }

        /// <summary>The parts of the line from <paramref name="start"/> to <paramref name="end"/> in the paragraph's text:
        /// without the spaces at its start and end (an invisible character ends them: THE RULE FOR A CHARACTER WITHOUT WIDTH), with a
        /// hyphen where it breaks at a soft hyphen (<paramref name="breaksHere"/>; not before a forced break, which stays
        /// the line's last glyph).</summary>
        private Parts PartsOf(int start, int end, bool breaksHere)
        {
            var first = paragraph.FirstEndingAfter(start);
            var last = paragraph.FirstStartingAt(end);
            var bodyEnd = last;
            while (bodyEnd > first && _glyphs[bodyEnd - 1].Glyph.IsLineBreak)
            {
                bodyEnd--;
            }

            // THE RULE FOR A SHOWN HYPHEN: a soft hyphen shows its hyphen when the line breaks at it, or at the spaces after it
            // (the soft hyphen is the last glyph with a place on the line), and not before a forced break. Chromium's print
            // shows it so: "abc&shy; def" and "abc &shy; def" broken before "def" end with "abc-" and "abc -" (case
            // ws-invisible-soft-hyphen). Broken at a later word, the soft hyphen stays invisible. A shown hyphen is visible,
            // so the spaces before it stay. At the spaces after it the hyphen shows only when the soft hyphen, the spaces and
            // the next line's first glyph lie in one run (for HTML: one text node). The edge of an inline box, also of a plain
            // span, or another text node between them hides it: Chromium prints "<span>abc&shy;</span> def",
            // "<span>abc&shy; </span>def", "abc&shy;<span> def</span>" and "abc&shy;<!-- --> def" without a hyphen. Where the
            // soft hyphen ends its run, the line must still have room for the hyphen it does not show: Chromium moves "abc" of
            // "<span>abc&shy;</span> def" to the next line where "abc" fits and "abc-" does not (case
            // ws-invisible-soft-hyphen-box).
            var atSoftHyphen = breaksHere && bodyEnd == last && bodyEnd > first && EndsWithSoftHyphen(paragraph, end);
            var leadingEnd = first < bodyEnd && _glyphs[first].Start >= start ? Math.Min(paragraph.NextShowing(first), bodyEnd) : first;
            var trailingStart = atSoftHyphen || bodyEnd == leadingEnd || _glyphs[bodyEnd - 1].End > end
                ? bodyEnd
                : Math.Max(leadingEnd, paragraph.PreviousShowing(bodyEnd) + 1);
            var atSpacesAfter = breaksHere && bodyEnd == last && trailingStart > leadingEnd && trailingStart < bodyEnd
                && EndsWithSoftHyphen(paragraph, _glyphs[trailingStart - 1].End);
            var softHyphen = trailingStart - 1;
            var beforeSpaces = atSpacesAfter && last < _glyphs.Length && _glyphs[last].Run == _glyphs[softHyphen].Run;
            var unshown = atSpacesAfter && !beforeSpaces && _glyphs[trailingStart].Run != _glyphs[softHyphen].Run
                ? _glyphs[softHyphen].Glyph.BreakHyphen?.Advance ?? 0
                : 0;
            return new Parts(first, leadingEnd, trailingStart, bodyEnd, last, atSoftHyphen || beforeSpaces, unshown);
        }

        /// <summary>True when the line from <paramref name="start"/> to <paramref name="end"/>, broken there, ends at a word
        /// break (THE RULE FOR A WORD BREAK AT A LINE'S END, <see cref="TextLine.EndsAtWordBreak"/>): it ends with forced
        /// breaks, or a space is among the glyphs it ends with that are removed or hang.</summary>
        public bool EndsAtWordBreak(int start, int end)
        {
            var parts = PartsOf(start, end, breaksHere: true);
            if (parts.BodyEnd < parts.Last)
            {
                return true;
            }

            for (var index = parts.TrailingStart; index < parts.BodyEnd; index++)
            {
                if (_glyphs[index].Glyph.IsSpace)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Where the line from <paramref name="start"/> to <paramref name="end"/> ends with the paragraph's glyphs: the
        /// width of its glyphs without the spaces at its ends, in one step. A cluster cut by the start or the end counts
        /// for the share of its characters that lies on the line, as Chromium finds a position inside a ligature
        /// (<c>ShapeResult::OffsetForPosition</c>, shape_result.cc). The hyphen a soft hyphen would show is not counted: it is added when
        /// the line is shaped as it is (Blink <c>LineBreaker::BreakText</c>, line_breaker.cc, adds the hyphen to the line it found).
        /// </summary>
        public double Width(int start, int end)
        {
            var parts = PartsOf(start, end, breaksHere: false);
            var width = paragraph.WidthWithoutSpaces(parts.First, parts.LeadingEnd)
                + PiecesWidth(parts.LeadingEnd, parts.TrailingStart)
                + paragraph.WidthWithoutSpaces(parts.TrailingStart, parts.Last);
            if (parts.Last > parts.First && _glyphs[parts.Last - 1].End > end)
            {
                width -= Outside(paragraph.FirstStartingAt(_glyphs[parts.Last - 1].Start), parts.Last, end, fromStart: false);
            }

            if (parts.First < parts.Last && _glyphs[parts.First].Start < start)
            {
                width -= Outside(parts.First, paragraph.FirstStartingAt(_glyphs[parts.First].End), start, fromStart: true);
            }

            return width;
        }

        /// <summary>The share of the cluster of glyphs <paramref name="from"/> to <paramref name="to"/> that lies off the line
        /// cut at <paramref name="cut"/>: before the cut when <paramref name="fromStart"/>, else after it.</summary>
        private double Outside(int from, int to, int cut, bool fromStart)
        {
            var (clusterStart, clusterEnd) = (_glyphs[from].Start, _glyphs[from].End);
            var off = fromStart ? cut - clusterStart : clusterEnd - cut;
            return paragraph.Width(from, to) * off / (clusterEnd - clusterStart);
        }

        /// <summary>
        /// The line that ends before one of <paramref name="candidates"/> (segment indices, in order, the last being the
        /// piece that no longer fits): the latest whose line, shaped as it is and with room for a hyphen it does not show
        /// (<see cref="Parts.UnshownHyphen"/>), fits, trying at most
        /// <see cref="MaxEarlierBreaksTried"/> after the first; otherwise the first, which always may hold the line's
        /// first piece.
        /// </summary>
        public Result<Taken, Error> LineBefore(int start, List<int> candidates, double room, double textItemStep)
        {
            var tried = 0;
            for (var position = candidates.Count - 1; position > 0 && tried <= MaxEarlierBreaksTried; position--, tried++)
            {
                var end = paragraph.Segments[candidates[position]].Start;
                var line = Line(start, end, breaksHere: true);
                if (line.IsFailure)
                {
                    return Result<Taken, Error>.Failure(line.Error);
                }

                if (Fitting.Fits(LineWidth(line.Value, textItemStep, start) + PartsOf(start, end, breaksHere: true).UnshownHyphen, room))
                {
                    return Result<Taken, Error>.Success(new Taken(line.Value, candidates[position]));
                }
            }

            return Line(start, paragraph.Segments[candidates[0]].Start, breaksHere: true)
                .OnSuccessMap(line => new Taken(line, candidates[0]));
        }

        /// <summary>
        /// THE RULE FOR SPACES AT A WRAP (<see cref="LineBreakTailoring.ReportViewer"/>): of the spaces a line ends with at a
        /// soft wrap before segment <paramref name="segment"/>, the first stays at the end of the line, also where the line
        /// has no room for it; each further one stays there only when it starts inside the line's width; the first that does
        /// not starts the next line, with the spaces after it. The spaces that stay hang (THE RULE FOR PRESERVED SPACES AT A
        /// LINE'S ENDS). Measured on ReportViewer's print (README of <c>tools/reference/reportviewer</c>, "A space at a wrap":
        /// <c>text-digit-space</c>, <c>item 12  boxes</c> with 0.05 pt to spare wraps as <c>item 12 </c> and <c> boxes</c>, with
        /// 4 pt as <c>item 12  </c> and <c>boxes</c>; after a digit and after a letter alike). Null when every space stays: under
        /// every other tailoring, and where the line ends with a forced break.
        /// </summary>
        public Result<CutLine?, Error> SpacesAtWrap(int start, int segment)
        {
            var end = paragraph.Segments[segment].Start;
            if (tailoring != LineBreakTailoring.ReportViewer)
            {
                return Result<CutLine?, Error>.Success(null);
            }

            var parts = PartsOf(start, end, breaksHere: true);
            if (parts.BodyEnd < parts.Last)
            {
                return Result<CutLine?, Error>.Success(null);
            }

            var pen = Width(start, end);
            var first = parts.TrailingStart;
            if (InPieces && first > parts.LeadingEnd && first < parts.BodyEnd && _glyphs[first - 1].Start >= start && _glyphs[first].Glyph.IsSpace && _glyphs[first].Run != _glyphs[first - 1].Run && EndsNumber(_glyphs[first - 1].Glyph))
            {
                // THE RULE FOR SPACES AFTER A NUMBER: the spaces start a piece of their own after the number's; when the
                // first does not fit, all start the next line; when it fits, it stays and the further ones follow the rule
                // of spaces at a wrap (text-break-space-further).
                if (!Fitting.Fits(ThousandthInches.Nearest(pen) + ThousandthInches.Nearest(_glyphs[first].Glyph.Advance), availableWidth))
                {

                // The number lies on this line (the guard above), so the cut advances; were it not to, the rule is not
                // taken, so the breaker can never cut at the same place twice.
                var after = _glyphs[first].Start;
                return after <= start
                    ? Result<CutLine?, Error>.Success(null)
                    : Line(start, after, breaksHere: true).OnSuccessMap(line => (CutLine?)new CutLine(line, after));
                }
            }

            for (var index = parts.TrailingStart; index < parts.BodyEnd && _glyphs[index].Glyph.IsSpace; index++)
            {
                if (index > parts.TrailingStart && !Fitting.Fits(pen, availableWidth))
                {
                    var at = _glyphs[index].Start;
                    return Line(start, at, breaksHere: true).OnSuccessMap(line => (CutLine?)new CutLine(line, at));
                }

                pen += _glyphs[index].Glyph.Advance;
            }

            return Result<CutLine?, Error>.Success(null);
        }

        /// <summary>
        /// THE RULE FOR A LINE OF SPACES (<see cref="LineBreakTailoring.ReportViewer"/>): a line that starts with a run of
        /// spaces wraps it space by space, each space staying while it starts inside the line's width, none dropped
        /// (README of <c>tools/reference/reportviewer</c>, "A space at a wrap": <c>text-space-only-lines</c>, 38 spaces of
        /// 2.56 pt per line in an inner width of 96). Null when the run ends first (at a word, a break or the text's end):
        /// that line goes on by the other rules. BOUNDED WORK: one pass over the spaces of the line it cuts.
        /// </summary>
        public Result<CutLine?, Error> SpacesOnly(int start)
        {
            if (tailoring != LineBreakTailoring.ReportViewer || start >= paragraph.Text.Length)
            {
                return Result<CutLine?, Error>.Success(null);
            }

            var pen = 0.0;
            for (var index = paragraph.FirstEndingAfter(start); index < _glyphs.Length && _glyphs[index].Glyph.IsSpace && paragraph.Rules.Hangs(_glyphs[index].Run, _glyphs[index].Glyph); index++)
            {
                if (_glyphs[index].Start > start && !Fitting.Fits(pen, availableWidth))
                {
                    var at = _glyphs[index].Start;
                    return Line(start, at, breaksHere: true).OnSuccessMap(line => (CutLine?)new CutLine(line, at));
                }

                pen += _glyphs[index].Glyph.Advance;
            }

            return Result<CutLine?, Error>.Success(null);
        }

        /// <summary>The cut of the line from <paramref name="start"/> when its first word, up to <paramref name="end"/>, does not
        /// fit by the paragraph's widths (THE RULE FOR A CUT WORD), asked for before that word is shaped as a line; null when
        /// it fits or cannot be cut.</summary>
        public Result<CutLine?, Error> CutBefore(int start, int end, double room, double textItemStep) =>
            Fitting.Fits(Width(start, end), room) ? Result<CutLine?, Error>.Success(null) : Cut(start, end, room, textItemStep);

        /// <summary>The cut of the line from <paramref name="start"/> when the line <paramref name="taken"/> from it is the one
        /// before its first candidate (<paramref name="first"/>, the segment after its first word) and does not fit: the line
        /// has no other place to end (THE RULE FOR A CUT WORD). Null when it fits, ends later, or cannot be cut.</summary>
        public Result<CutLine?, Error> CutIfOverflowing(int start, Taken taken, int first, double room, double textItemStep)
        {
            var end = paragraph.Segments[first].Start;
            return taken.Segment != first || Fitting.Fits(LineWidth(taken.Glyphs, textItemStep, start) + PartsOf(start, end, breaksHere: true).UnshownHyphen, room)
                ? Result<CutLine?, Error>.Success(null)
                : Cut(start, end, room, textItemStep);
        }

        /// <summary>
        /// THE RULE FOR A CUT WORD (<c>overflow-wrap: anywhere</c>, CSS Text 3 §5.5): a line from <paramref name="start"/>
        /// whose first word, up to <paramref name="end"/>, fits no line, is cut between two glyph clusters: after the most
        /// clusters that fit, shaped as the line shows them, and after one cluster when none fits. A place is a cut only
        /// where the character before it lies in a run that breaks anywhere (<see cref="BreakableSegments.LineEndRules.BreaksAnywhere"/>),
        /// with drawn text before it and drawn text or a space after it: no forced break or edge of an inline box on either
        /// side, and no ASCII white space before it. Not measured: a no-break space or other white space outside ASCII is
        /// drawn text here, so a word is cut beside it as beside any other character. So a word whose first character alone is wider than the line keeps that character on the line and the
        /// space after it starts the next one, where it would hang after a character that fits (<c>t2-digits-8</c>: the
        /// narrowest boxes print <c>1</c>, <c>2</c>, a space, <c>3</c>, <c>4</c> where wider ones print <c>1</c>, <c>2 </c>,
        /// <c>3</c>, <c>4</c>). The line ends at no word break and shows no hyphen. Measured on ReportViewer's print (README of <c>tools/reference/reportviewer</c>,
        /// Break places per character): cases <c>breaks-letters</c>, <c>breaks-digits</c>, <c>breaks-long-words</c>,
        /// <c>breaks-soft-hyphen-widths</c>, <c>t2-digits-8</c>. Null when the word has no such place.
        /// </summary>
        /// <remarks>BOUNDED WORK: one pass over the line's glyphs up to the first place that no longer fits (or, where no
        /// place lies before it, up to the first place), each measured with the paragraph's widths in one step, then at most
        /// <see cref="MaxEarlierBreaksTried"/> + 1 lines shaped as they are; the breaker asks for a cut before it shapes the
        /// whole word (<see cref="CutBefore"/>), so a word cut into many lines costs work in proportion to its length.</remarks>
        public Result<CutLine?, Error> Cut(int start, int end, double room, double textItemStep)
        {
            var text = paragraph.Text;
            var fitting = new List<int>();
            int? first = null;
            var wordEnd = end;
            while (wordEnd > start && text[wordEnd - 1] == ' ')
            {
                wordEnd--;
            }

            var inPieces = InPieces && wordEnd > start && paragraph.RunOf(start) != paragraph.RunOf(wordEnd - 1);

            // A number alone (a piece of its own, in a text with a line break) is cut after the most characters whose glyph
            // widths, each to the nearest thousandth of an inch, and kerning fit (text-break-digit-space-end-10).
            var numberAlone = InPieces && !inPieces && wordEnd > start && IsNumberAt(paragraph.FirstEndingAfter(start));

            // Not measured: a word whose first piece alone is wider than the line is cut between characters, as a word of a
            // value without a break is.
            var scan = true;
            while (scan)
            {
                scan = false;
                fitting.Clear();
                first = null;
                for (var index = paragraph.FirstEndingAfter(start); index < _glyphs.Length && _glyphs[index].Start < end; index++)
                {
                    var place = _glyphs[index].Start;
                    if (place <= start || (index > 0 && _glyphs[index - 1].Start == place))
                    {
                        continue;
                    }

                    PlacesMeasured++;

                    var fits = Fitting.Fits(numberAlone ? _glyphsBefore[paragraph.FirstStartingAt(place)] - _glyphsBefore[paragraph.FirstEndingAfter(start)] : Width(start, place), room);
                    if (IsDrawn(place - 1) && (IsDrawn(place) || text[place] == ' ') && paragraph.Rules.BreaksAnywhere(paragraph.RunOf(place - 1))
                        && (!inPieces || paragraph.RunOf(place - 1) != paragraph.RunOf(place)))
                    {
                        first ??= place;
                        if (fits)
                        {
                            fitting.Add(place);
                        }
                    }

                    // Among pieces the scan ends at the first place that no longer fits, a piece end or not: a piece wider than
                    // the line is then cut by characters up to there, so a long piece costs work in proportion to its line.
                    if (!fits && (first is not null || inPieces))
                    {
                        break;
                    }
                }

                if (inPieces && fitting.Count == 0)
                {
                    (inPieces, scan) = (false, true);
                }
            }

            if (first is not { } firstPlace)
            {
                return Result<CutLine?, Error>.Success(null);
            }

            for (var (at, tried) = (fitting.Count - 1, 0); at >= 0 && tried <= MaxEarlierBreaksTried; at--, tried++)
            {
                var line = Line(start, fitting[at], breaksHere: true);
                if (line.IsFailure)
                {
                    return Result<CutLine?, Error>.Failure(line.Error);
                }

                if (at == 0 || numberAlone || Fitting.Fits(LineWidth(line.Value, textItemStep, start), room))
                {
                    return Result<CutLine?, Error>.Success(new CutLine(line.Value, fitting[at]));
                }
            }

            return Line(start, firstPlace, breaksHere: true).OnSuccessMap(line => (CutLine?)new CutLine(line, firstPlace));

            // Not measured: white space outside ASCII (a no-break space, a narrow no-break space, the other spaces of class
            // Zs) is cut beside like any other character where the line is full; only the ASCII white space and the line
            // separators are not drawn text.
            bool IsDrawn(int offset) => text[offset] is not (' ' or '\t' or '\n' or '\v' or '\f' or '\r' or '\u0085' or '\u2028' or '\u2029')
                && _glyphs[paragraph.FirstEndingAfter(offset)].Glyph.Edge == InlineBoxEdge.None;
        }

        /// <summary>The glyphs of the line from <paramref name="start"/> to <paramref name="end"/>: its parts, its content
        /// with the ends shaped again where they are not safe to break.</summary>
        public Result<List<BreakableSegments.RunGlyph>, Error> Line(int start, int end, bool breaksHere)
        {
            var parts = PartsOf(start, end, breaksHere);
            GlyphsLaid += parts.Last - parts.First;
            return Content(parts, start, end).OnSuccessMap(middle =>
            {
                var line = new List<BreakableSegments.RunGlyph>(parts.Last - parts.First);
                AddWithoutSpaces(line, parts.First, parts.LeadingEnd);
                line.AddRange(middle);
                var trailing = line.Count;
                AddWithoutSpaces(line, parts.TrailingStart, parts.Last);
                Hang(line, trailing, conditionally: parts.BodyEnd < parts.Last || end == paragraph.Text.Length);
                return line;
            });
        }

        /// <summary>The preserved spaces among the line's trailing glyphs (from <paramref name="trailing"/> on) hang: at a soft
        /// wrap their advance is 0; before a forced break or at the paragraph's end (<paramref name="conditionally"/>) they keep
        /// the part of their advance that still fits in the line (THE RULE FOR PRESERVED SPACES AT A LINE'S ENDS).</summary>
        private void Hang(List<BreakableSegments.RunGlyph> line, int trailing, bool conditionally)
        {
            var rules = paragraph.Rules;
            if (!line.Skip(trailing).Any(glyph => rules.Hangs(glyph.Run, glyph.Glyph)))
            {
                return;
            }

            var room = availableWidth - line.Take(trailing).Sum(glyph => glyph.Glyph.Advance);
            for (var index = trailing; index < line.Count; index++)
            {
                var (run, glyph) = (line[index].Run, line[index].Glyph);
                if (!rules.Hangs(run, glyph))
                {
                    room -= glyph.Advance;
                    continue;
                }

                var kept = conditionally ? Math.Clamp(room, 0, glyph.Advance) : 0;
                room -= kept;
                line[index] = line[index] with { Glyph = glyph with { Advance = kept, Hangs = true, Overhang = glyph.Advance - kept } };
            }
        }

        private void AddWithoutSpaces(List<BreakableSegments.RunGlyph> line, int from, int to)
        {
            for (var index = from; index < to; index++)
            {
                if (!paragraph.Rules.IsCollapsibleSpace(_glyphs[index].Run, _glyphs[index].Glyph))
                {
                    line.Add(Plain(_glyphs[index]));
                }
            }
        }

        private static BreakableSegments.RunGlyph Plain(BreakableSegments.Placed glyph) => new(glyph.Run, glyph.Glyph);

        /// <summary>
        /// The glyphs of a line's content (its first to its last glyph that is not trimmed): the paragraph's glyphs, with the
        /// stretch at each end shaped again where that end is not safe to break, from the end to the nearest safe place (a run
        /// boundary, or a cluster none of whose glyphs the shaper marked, <see cref="BreakableSegments.Paragraph.IsSafe"/>).
        /// Without a shaper the paragraph's glyphs are used as they are, and a soft hyphen that ends the line becomes its
        /// hyphen glyph (<see cref="ShapedGlyph.BreakHyphen"/>).
        /// </summary>
        private Result<IEnumerable<BreakableSegments.RunGlyph>, Error> Content(Parts parts, int start, int end)
        {
            var (first, last) = (parts.LeadingEnd, parts.TrailingStart);
            if (first == last)
            {
                return Result<IEnumerable<BreakableSegments.RunGlyph>, Error>.Success([]);
            }

            if (reshape is null || budget is null)
            {
                var glyphs = new List<BreakableSegments.RunGlyph>(last - first);
                for (var index = first; index < last; index++)
                {
                    glyphs.Add(Plain(_glyphs[index]));
                }

                return Result<IEnumerable<BreakableSegments.RunGlyph>, Error>.Success(WithHyphen(glyphs, parts.Hyphen));
            }

            var from = Math.Max(start, _glyphs[first].Start);
            var to = Math.Min(end, _glyphs[last - 1].End);
            var reshapeLeft = _glyphs[first].Start < start || !paragraph.IsSafe(from);
            var reshapeRight = _glyphs[last - 1].End > end || (!KeepsEnd(parts, end) && !paragraph.IsSafe(to));
            if (!reshapeLeft && !reshapeRight)
            {
                return Result<IEnumerable<BreakableSegments.RunGlyph>, Error>.Success(WithHyphen(Range(first, last), parts.Hyphen));
            }

            // The stretches to shape again: [from, left) at the start and [right, to) at the end; the paragraph's glyphs between,
            // within the content: an edge at the line's start or end that shares the content's first or last cluster is one of
            // the leading or trailing glyphs, added once (THE RULE FOR AN ELEMENT'S START AT A BREAK).
            var left = reshapeLeft ? Math.Min(paragraph.NextSafe(from), to) : from;
            var right = reshapeRight ? Math.Max(paragraph.PreviousSafe(to), from) : to;
            if (right <= left)
            {
                // The two ends meet: the whole content is shaped again.
                return Pieces(from, to, parts.Hyphen);
            }

            var middle = Range(Math.Max(first, paragraph.FirstStartingAt(left)), Math.Min(last, paragraph.FirstStartingAt(right)));
            if (right == to)
            {
                // Only the start is shaped again; the paragraph's soft hyphen at the end becomes the hyphen.
                return Pieces(from, left, hyphen: false).OnSuccessMap(head => head.Concat(WithHyphen(middle, parts.Hyphen)));
            }

            return Pieces(from, left, hyphen: false).OnSuccessBind(head =>
                Pieces(right, to, parts.Hyphen).OnSuccessMap(tail => head.Concat(middle).Concat(tail)));
        }

        /// <summary>The glyphs with the soft hyphen they end with drawn as its hyphen (<see cref="ShapedGlyph.BreakHyphen"/>,
        /// shaped alone), when <paramref name="hyphen"/>.</summary>
        private static List<BreakableSegments.RunGlyph> WithHyphen(List<BreakableSegments.RunGlyph> glyphs, bool hyphen)
        {
            if (hyphen && glyphs.Count > 0 && glyphs[^1].Glyph.BreakHyphen is { } shown)
            {
                glyphs[^1] = glyphs[^1] with { Glyph = shown };
            }

            return glyphs;
        }

        /// <summary>True when the line keeps the paragraph's glyphs at its end although that place is not safe to break: it
        /// ends at a collapsible space whose run has <see cref="LineEndShaping.KeepParagraphGlyphs"/>, and not before a forced break
        /// or at the paragraph's end (<see cref="LineEndShaping"/>).</summary>
        private bool KeepsEnd(Parts parts, int end) =>
            parts.BodyEnd == parts.Last
            && end < paragraph.Text.Length
            && paragraph.HasSpace(parts.TrailingStart, parts.BodyEnd)
            && atSpace(_glyphs[parts.TrailingStart].Run) == LineEndShaping.KeepParagraphGlyphs;

        private List<BreakableSegments.RunGlyph> Range(int from, int to)
        {
            var glyphs = new List<BreakableSegments.RunGlyph>(to - from);
            for (var index = from; index < to; index++)
            {
                glyphs.Add(Plain(_glyphs[index]));
            }

            return glyphs;
        }

        /// <summary>The text from <paramref name="from"/> to <paramref name="to"/> shaped again, one piece per run it crosses:
        /// the end of a line is shaped again within its run, also where the paragraph shaped that run with the run before or
        /// after it, as Chromium shapes a line's end again within one item's result (<c>ShapingLineBreaker::ShapeLine</c>, shaping_line_breaker.cc;
        /// case <c>sr-line-left</c>: a wrapped line's first "T" is shaped without the "o" of the next run). The last piece
        /// shows the hyphen when <paramref name="hyphen"/>. Every character handed to the reshaper is charged to the
        /// paragraph's budget first.</summary>
        private Result<IEnumerable<BreakableSegments.RunGlyph>, Error> Pieces(int from, int to, bool hyphen)
        {
            if (!budget!.SpendCharacters(to - from))
            {
                return Result<IEnumerable<BreakableSegments.RunGlyph>, Error>.Failure(budget.CharactersSpent());
            }

            var pieces = new List<BreakableSegments.RunGlyph>();
            var runStarts = paragraph.RunStarts;
            var first = paragraph.RunOf(from);
            while (first > 0 && runStarts[first - 1] == runStarts[first])
            {
                first--;
            }

            for (var run = first; run < runStarts.Length - 1 && (runStarts[run] < to || runStarts[run + 1] == to); run++)
            {
                var (pieceStart, pieceEnd) = (Math.Max(from, runStarts[run]), Math.Min(to, runStarts[run + 1]));
                if (runStarts[run] == runStarts[run + 1])
                {
                    // A run without text shapes nothing; the edge of an inline box it holds stays where its cluster lies.
                    pieces.AddRange(paragraph.EdgesOf(run, from, to));
                    continue;
                }

                if (pieceStart >= pieceEnd)
                {
                    continue;
                }

                var shaped = reshape!(run, paragraph.Text[pieceStart..pieceEnd], hyphen && pieceEnd == to, budget);
                if (shaped.IsFailure)
                {
                    return Result<IEnumerable<BreakableSegments.RunGlyph>, Error>.Failure(shaped.Error);
                }

                foreach (var glyph in shaped.Value)
                {
                    pieces.Add(new BreakableSegments.RunGlyph(run, glyph));
                }
            }

            return Result<IEnumerable<BreakableSegments.RunGlyph>, Error>.Success(pieces);
        }
    }
}
