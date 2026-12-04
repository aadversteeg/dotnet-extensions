using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Ave.Extensions.Documents.Core;

namespace Ave.Extensions.Documents.Typesetting.LineBreaking;

/// <summary>
/// A paragraph's shaped glyphs with the place of each in the paragraph's text, and the pieces of the text between break
/// opportunities: the "items" any line breaker chooses from. The greedy breaker (<see cref="GreedyLineBreaker"/>) uses
/// them; they hold what an optimal breaker (Knuth–Plass) would need as well.
/// </summary>
/// <remarks>
/// Everything is found in passes over the text and the glyphs that each look at every item once, so preparing a
/// paragraph costs work in proportion to its length; the lookups the breaker makes afterwards (<see cref="Paragraph"/>)
/// take one step each.
/// </remarks>
internal static class BreakableSegments
{
    /// <summary>A glyph with the index of the run it came from.</summary>
    public sealed record RunGlyph(int Run, ShapedGlyph Glyph);

    /// <summary>A glyph of the paragraph with the place of its cluster in the paragraph's text.</summary>
    /// <param name="Run">The run it came from.</param>
    /// <param name="Glyph">The glyph.</param>
    /// <param name="Start">The offset of its cluster's first character in the paragraph's text.</param>
    /// <param name="End">The offset after its cluster's last character (the later glyphs of a cluster share it).</param>
    public sealed record Placed(int Run, ShapedGlyph Glyph, int Start, int End);

    /// <summary>How the glyphs of each run behave at a line's ends, from the runs' white-space properties
    /// (<see cref="RunWhiteSpace"/>; a run without an entry has the initial values).</summary>
    /// <param name="modes">The white-space properties of each run, in order.</param>
    public sealed class LineEndRules(IReadOnlyList<RunWhiteSpace> modes)
    {
        private RunWhiteSpace Of(int run) => run < modes.Count ? modes[run] : RunWhiteSpace.Initial;

        /// <summary>True for a collapsible space: a space of a run whose spaces are not preserved.</summary>
        public bool IsCollapsibleSpace(int run, ShapedGlyph glyph) => glyph.IsSpace && !Of(run).PreservesSpaces;

        /// <summary>True for a space that hangs at a line's end (CSS Text 3 §4.1.2): a preserved space of a run that wraps. A
        /// preserved space of a run that does not wrap (<c>white-space: pre</c>) does not hang: it takes its room as any glyph
        /// (Chromium, <c>LineInfo::ComputeTrailingSpaceWidth</c>, line_info.cc: "We don't hang"; case <c>ws-hang-pre</c>: "aa" and four spaces
        /// right-aligned end the spaces' width before the edge). A space of <c>break-spaces</c> does not hang either (CSS Text 3
        /// §4.1.2: such spaces "cannot hang nor have their advance width collapsed"; case <c>ws-hang-break-spaces</c>).</summary>
        public bool Hangs(int run, ShapedGlyph glyph) => glyph.IsSpace && Of(run).PreservesSpaces && !Of(run).BreaksSpaces && Of(run).Wraps;

        /// <summary>True for a space after which a line may break whatever follows: a space of <c>break-spaces</c> (CSS Text 3
        /// §3, the value <c>break-spaces</c>), also between two spaces, where UAX #14 has an opportunity only after the last
        /// (LB18). Chromium breaks so (case <c>ws-hang-break-spaces</c>: a line starts with the spaces that no longer fit on the
        /// one before, and the min-content width of "aa" and four spaces is "aa" and one space, case <c>ws-table</c>).</summary>
        public bool BreaksAfter(int run, ShapedGlyph glyph) => glyph.IsSpace && Of(run).BreaksSpaces;

        /// <summary>True when a line may break at a soft wrap opportunity after a character of <paramref name="run"/>: the run
        /// wraps (THE RULE FOR NOWRAP, <see cref="Split"/>).</summary>
        public bool Wraps(int run) => Of(run).Wraps;

        /// <summary>True when a word of the run that fits no line may be cut between two clusters: the run wraps and its
        /// <c>overflow-wrap</c> is <see cref="OverflowWrap.Anywhere"/> (<see cref="RunWhiteSpace.OverflowWrap"/>).</summary>
        internal bool BreaksAnywhere(int run) => Of(run).Wraps && Of(run).OverflowWrap == OverflowWrap.Anywhere;

        /// <summary>
        /// THE RULE FOR A CHARACTER WITHOUT WIDTH: true for a glyph that has no place of its own at a line's start or end, so
        /// that the collapsible spaces beside it are removed there (CSS Text 3 §4.1.2) and a line of nothing else is no line: a
        /// collapsible space, a forced break, or the edge of an inline box (<see cref="ShapedGlyph.Edge"/>; it keeps no space at
        /// a line's ends and stays on the line with its width). An invisible character (<see cref="ShapedGlyph.IsInvisible"/>:
        /// a zero width space, a zero width non-joiner or joiner, a word joiner, a soft hyphen, U+FEFF, a left-to-right
        /// formatting character) is not white space and keeps its place: alone it makes a line of the line height, a space
        /// after it at a line's start stays, and a space before it at a line's end stays, as in Chromium's print (cases
        /// <c>ws-invisible-alone</c>, <c>ws-invisible-line-start</c>, <c>ws-invisible-line-end</c>; the same for all thirteen
        /// characters, alone in a block, a table cell, a list item and an inline box, after a forced break, under
        /// <c>pre-wrap</c> and <c>nowrap</c>). A preserved space has a place too: it stays at a line's start, and it makes a line
        /// of its own (case <c>ws-lead</c>).
        /// </summary>
        public bool HasNoPlace(int run, ShapedGlyph glyph) => IsCollapsibleSpace(run, glyph) || glyph.IsLineBreak || glyph.Edge != InlineBoxEdge.None;

        /// <summary>THE RULE FOR AN EMPTY INLINE BOX: true for the edge of an inline box that takes room in the line, a border,
        /// padding or margin of non-zero width on its side (<see cref="ShapedGlyph.Advance"/>). Such an edge has no place at a
        /// line's ends, as any edge (<see cref="HasNoPlace"/>), but an empty box with one, after a forced break, makes a line of
        /// the box's own line height where nothing else would (<see cref="GreedyLineBreaker"/>), as one alone in a block does
        /// (<c>InlineLayout</c>); an empty box with only a background, or with nothing, makes none. Chromium prints so: an empty
        /// <c>span</c> with a border, a padding or a margin in the inline direction, also on one side only, after a
        /// <c>&lt;br&gt;</c>, between two, before the end of a block, of a table cell or of a list item, and with a line height
        /// or font size of its own (case <c>ib-empty-after-break</c>).</summary>
        public static bool TakesRoom(ShapedGlyph glyph) => glyph.Edge != InlineBoxEdge.None && glyph.Advance > 0;

        /// <summary>True for a glyph that has no place at a line's end: one that has none at either end (<see cref="HasNoPlace"/>),
        /// or a space that hangs there.</summary>
        public bool HasNoPlaceAtEnd(int run, ShapedGlyph glyph) => HasNoPlace(run, glyph) || Hangs(run, glyph);
    }

    /// <summary>The text between two break opportunities.</summary>
    /// <param name="Start">The offset of its first character in the paragraph's text.</param>
    /// <param name="End">The offset after its last character: the opportunity that ends it.</param>
    /// <param name="EndsWithMandatoryBreak">True when a line must end after this segment (UAX #14 "!").</param>
    /// <param name="IsBlank">True when the segment holds nothing that has a place at a line's end: its glyphs are spaces, edges
    /// of inline boxes and a forced break (<see cref="LineEndRules.HasNoPlaceAtEnd"/>; an invisible character has a place),
    /// and it does not start inside another cluster.</param>
    /// <param name="HasGlyphsBesideSpaces">True when something of the segment stays at the start of a line: a glyph that
    /// is not a collapsible space (a preserved space is one), or a part of a cluster.</param>
    public sealed record Segment(int Start, int End, bool EndsWithMandatoryBreak, bool IsBlank, bool HasGlyphsBesideSpaces);

    /// <summary>A paragraph prepared for line breaking, with the lookups the breaker needs, each answered in one step.</summary>
    public sealed class Paragraph
    {
        private readonly int[] _firstEndingAfter;
        private readonly int[] _firstStartingAt;
        private readonly double[] _pens;
        private readonly double[] _spacePens;
        private readonly int[] _spaces;
        private readonly int[] _nextShowing;
        private readonly int[] _previousShowing;
        private readonly bool[] _safe;
        private readonly int[] _nextSafe;
        private readonly int[] _previousSafe;
        private readonly int[] _runOf;
        private readonly ShapedGlyph?[] _hyphens;

        /// <summary>Prepares the lookups: one pass over the glyphs or over the text for each.</summary>
        /// <param name="text">The paragraph's text: the glyphs' texts joined, which is the white-space-collapsed text.</param>
        /// <param name="glyphs">Every glyph, in order, with its place.</param>
        /// <param name="runStarts">The offset of every run's first character, and the text's length at the end.</param>
        /// <param name="segments">The segments, in order; empty for an empty paragraph.</param>
        /// <param name="rules">How the glyphs of each run behave at a line's ends.</param>
        public Paragraph(string text, ImmutableArray<Placed> glyphs, ImmutableArray<int> runStarts, ImmutableArray<Segment> segments, LineEndRules rules)
        {
            (Text, Glyphs, RunStarts, Segments, Rules) = (text, glyphs, runStarts, segments, rules);
            var length = text.Length;
            var count = glyphs.Length;
            (_firstEndingAfter, _firstStartingAt) = (new int[length + 1], new int[length + 1]);
            var (ending, starting) = (0, 0);
            for (var offset = 0; offset <= length; offset++)
            {
                // Starts and ends never decrease along the glyphs, so one pointer each walks them once.
                while (ending < count && glyphs[ending].End <= offset)
                {
                    ending++;
                }

                while (starting < count && glyphs[starting].Start < offset)
                {
                    starting++;
                }

                (_firstEndingAfter[offset], _firstStartingAt[offset]) = (ending, starting);
            }

            (_pens, _spacePens, _spaces) = (new double[count + 1], new double[count + 1], new int[count + 1]);
            for (var index = 0; index < count; index++)
            {
                var (runOfGlyph, glyph) = (glyphs[index].Run, glyphs[index].Glyph);
                var collapsible = rules.IsCollapsibleSpace(runOfGlyph, glyph);
                _pens[index + 1] = _pens[index] + glyph.Advance;
                _spacePens[index + 1] = _spacePens[index] + (collapsible || rules.Hangs(runOfGlyph, glyph) ? glyph.Advance : 0);
                _spaces[index + 1] = _spaces[index] + (collapsible ? 1 : 0);
            }

            (_nextShowing, _previousShowing) = (new int[count + 1], new int[count + 1]);
            _nextShowing[count] = count;
            for (var index = count - 1; index >= 0; index--)
            {
                _nextShowing[index] = rules.HasNoPlace(glyphs[index].Run, glyphs[index].Glyph) ? _nextShowing[index + 1] : index;
            }

            // _previousShowing[i]: the last glyph before i that has a place at a line's end, -1 for none.
            _previousShowing[0] = -1;
            for (var index = 0; index < count; index++)
            {
                _previousShowing[index + 1] = rules.HasNoPlaceAtEnd(glyphs[index].Run, glyphs[index].Glyph) ? _previousShowing[index] : index;
            }

            // A safe place: the start of a cluster none of whose glyphs the shaper marked unsafe to break (HarfBuzz marks
            // every glyph of a cluster alike; a lookup marks the clusters after its first glyph's own). The start of a run
            // that was shaped with the run before it is safe only so; that of a run shaped on its own is never marked.
            var safe = new bool[length + 1];
            for (var index = 0; index < count;)
            {
                var start = glyphs[index].Start;
                var marked = false;
                for (; index < count && glyphs[index].Start == start; index++)
                {
                    marked |= glyphs[index].Glyph.UnsafeToBreak;
                }

                safe[start] = !marked;
            }

            safe[0] = safe[length] = true;
            _safe = safe;

            // A stretch shaped again ends at a safe place or at a run boundary, whichever comes first: it never crosses into
            // another run.
            var stop = (bool[])safe.Clone();
            foreach (var start in runStarts)
            {
                stop[start] = true;
            }

            (_nextSafe, _previousSafe) = (new int[length + 1], new int[length + 1]);
            _nextSafe[length] = length;
            for (var offset = length - 1; offset >= 0; offset--)
            {
                _nextSafe[offset] = stop[offset + 1] ? offset + 1 : _nextSafe[offset + 1];
            }

            for (var offset = 1; offset <= length; offset++)
            {
                _previousSafe[offset] = stop[offset - 1] ? offset - 1 : _previousSafe[offset - 1];
            }

            _runOf = new int[length + 1];
            var run = 0;
            for (var offset = 0; offset <= length; offset++)
            {
                while (run + 2 < runStarts.Length && runStarts[run + 1] <= offset)
                {
                    run++;
                }

                _runOf[offset] = run;
            }

            _hyphens = new ShapedGlyph?[Math.Max(0, runStarts.Length - 1)];
            foreach (var glyph in glyphs)
            {
                _hyphens[glyph.Run] ??= glyph.Glyph.BreakHyphen;
            }

            // The first glyph of every run: the glyphs come run by run.
            _firstGlyphOfRun = new int[runStarts.Length];
            var at = 0;
            for (var owner = 0; owner < runStarts.Length; owner++)
            {
                while (at < count && glyphs[at].Run < owner)
                {
                    at++;
                }

                _firstGlyphOfRun[owner] = at;
            }
        }

        private readonly int[] _firstGlyphOfRun;

        /// <summary>The edges of inline boxes (<see cref="ShapedGlyph.Edge"/>) that <paramref name="run"/> holds and whose cluster
        /// starts from <paramref name="from"/> up to before <paramref name="to"/>: what a stretch of text shaped again keeps of a
        /// run without text.</summary>
        public IEnumerable<RunGlyph> EdgesOf(int run, int from, int to)
        {
            for (var index = _firstGlyphOfRun[run]; index < Glyphs.Length && Glyphs[index].Run == run; index++)
            {
                if (Glyphs[index].Glyph.Edge != InlineBoxEdge.None && Glyphs[index].Start >= from && Glyphs[index].Start < to)
                {
                    yield return new RunGlyph(run, Glyphs[index].Glyph);
                }
            }
        }

        /// <summary>The paragraph's text: the glyphs' texts joined, which is the white-space-collapsed text.</summary>
        public string Text { get; }

        /// <summary>Every glyph, in order, with its place.</summary>
        public ImmutableArray<Placed> Glyphs { get; }

        /// <summary>The offset of every run's first character, and the text's length at the end.</summary>
        public ImmutableArray<int> RunStarts { get; }

        /// <summary>The segments, in order; empty for an empty paragraph.</summary>
        public ImmutableArray<Segment> Segments { get; }

        /// <summary>How the glyphs of each run behave at a line's ends.</summary>
        public LineEndRules Rules { get; }

        /// <summary>The first glyph whose cluster ends after <paramref name="offset"/>: the first glyph of a line that
        /// starts there, also when the line starts inside a cluster.</summary>
        public int FirstEndingAfter(int offset) => _firstEndingAfter[offset];

        /// <summary>The first glyph whose cluster starts at or after <paramref name="offset"/>: the end, exclusive, of the
        /// glyphs of a line that ends there.</summary>
        public int FirstStartingAt(int offset) => _firstStartingAt[offset];

        /// <summary>The sum of the advances of the glyphs from <paramref name="from"/> to <paramref name="to"/>, exclusive.</summary>
        public double Width(int from, int to) => _pens[to] - _pens[from];

        /// <summary>The index of the segment that holds the character at <paramref name="offset"/> (a binary search).</summary>
        internal int SegmentAt(int offset)
        {
            var (low, high) = (0, Segments.Length - 1);
            while (low < high)
            {
                var middle = (low + high + 1) / 2;
                if (Segments[middle].Start <= offset)
                {
                    low = middle;
                }
                else
                {
                    high = middle - 1;
                }
            }

            return low;
        }

        /// <summary>The same without the collapsible spaces and the spaces that hang at a line's end: the width of the glyphs at a
        /// line's start or end that count there.</summary>
        public double WidthWithoutSpaces(int from, int to) => Width(from, to) - (_spacePens[to] - _spacePens[from]);

        /// <summary>True when a collapsible space is among the glyphs from <paramref name="from"/> to <paramref name="to"/>.</summary>
        public bool HasSpace(int from, int to) => _spaces[to] > _spaces[from];

        /// <summary>The first glyph at or after <paramref name="index"/> that has a place at a line's start
        /// (<see cref="LineEndRules.HasNoPlace"/>), or the glyph count.</summary>
        public int NextShowing(int index) => _nextShowing[index];

        /// <summary>The last glyph before <paramref name="index"/> that has a place at a line's end
        /// (<see cref="LineEndRules.HasNoPlaceAtEnd"/>), or -1.</summary>
        public int PreviousShowing(int index) => _previousShowing[index];

        /// <summary>True when the text may be broken at <paramref name="offset"/> without shaping either side again: the start
        /// or end of the text, or the start of a cluster none of whose glyphs the shaper marked <see cref="ShapedGlyph.UnsafeToBreak"/>.
        /// A run boundary is no exception: where two runs were shaped as one text, the glyph after the boundary carries the
        /// shaper's mark like any other, as Chromium asks the item's own result whether its start is safe to break
        /// (<c>ShapingLineBreaker::ShapeLine</c>, <c>IsStartSafeToBreak</c>, shaping_line_breaker.cc).</summary>
        public bool IsSafe(int offset) => _safe[offset];

        /// <summary>The first safe place or run boundary after <paramref name="offset"/> (the text's length when there is none):
        /// where a stretch shaped again from <paramref name="offset"/> ends.</summary>
        public int NextSafe(int offset) => _nextSafe[offset];

        /// <summary>The last safe place or run boundary before <paramref name="offset"/> (0 is one): where a stretch shaped
        /// again up to <paramref name="offset"/> starts.</summary>
        public int PreviousSafe(int offset) => _previousSafe[offset];

        /// <summary>The hyphen a soft hyphen of <paramref name="run"/> shows (shaped alone), or null when the run has no soft
        /// hyphen of its own (one inside a ligature has none) or its font no hyphen.</summary>
        public ShapedGlyph? HyphenOf(int run) => _hyphens[run];

        /// <summary>The run of the character at <paramref name="offset"/> (at the text's end, the last run).</summary>
        public int RunOf(int offset) => _runOf[offset];
    }

    /// <summary>
    /// Prepares a paragraph: places every glyph in the text and splits the text at its break opportunities, found on the
    /// paragraph's whole text by <see cref="UnicodeLineBreaking"/>, or by <see cref="ChromiumLineBreaking"/> or
    /// <see cref="ReportViewerLineBreaking"/> as <paramref name="tailoring"/> says. The glyphs' texts are the text in its order: a
    /// ligature shows its components and the glyphs it skipped (<c>GlyphSubstitution</c>), the later glyphs of a cluster
    /// show nothing. An opportunity inside a cluster — at a soft hyphen a ligature skipped — is used only when
    /// <paramref name="canShapeAgain"/>, since a line can end there only if both sides are shaped again; without it, as
    /// before the later glyphs of one character (a one-to-many substitution), the opportunity is not used.
    /// </summary>
    /// <param name="runs">The shaped glyphs of each run, in order.</param>
    /// <param name="modes">The white-space properties of each run, in order.</param>
    /// <param name="canShapeAgain">Whether the breaker may shape pieces of the text again.</param>
    /// <param name="tailoring">Which rules find the break opportunities.</param>
    /// <returns>The paragraph.</returns>
    public static Paragraph Split(IReadOnlyList<ValueList<ShapedGlyph>> runs, IReadOnlyList<RunWhiteSpace> modes, bool canShapeAgain, LineBreakTailoring tailoring = LineBreakTailoring.None)
    {
        var rules = new LineEndRules(modes);
        var glyphs = ImmutableArray.CreateBuilder<Placed>();
        var runStarts = ImmutableArray.CreateBuilder<int>();
        var offset = 0;
        for (var run = 0; run < runs.Count; run++)
        {
            runStarts.Add(offset);
            var glyphsOfRun = runs[run];
            for (var index = 0; index < glyphsOfRun.Count; index++)
            {
                // A cluster: one glyph with text, and the glyphs after it that have none.
                var length = glyphsOfRun[index].Text.Length;
                var last = index;
                while (last + 1 < glyphsOfRun.Count && glyphsOfRun[last + 1].Text.Length == 0)
                {
                    last++;
                }

                for (var member = index; member <= last; member++)
                {
                    glyphs.Add(new Placed(run, glyphsOfRun[member], offset, offset + length));
                }

                offset += length;
                index = last;
            }
        }

        runStarts.Add(offset);
        var placed = GluedEdges(glyphs);
        var text = string.Concat(placed.Select(glyph => glyph.Glyph.Text));
        var clusterStarts = new bool[text.Length + 1];
        foreach (var glyph in placed)
        {
            clusterStarts[glyph.Start] = true;
        }

        // The run of every character, for THE RULE FOR NOWRAP: one pass, as the run starts only grow.
        var runOfCharacter = new int[text.Length];
        for (var (position, owner) = (0, 0); position < text.Length; position++)
        {
            while (owner + 1 < runs.Count && runStarts[owner + 1] <= position)
            {
                owner++;
            }

            runOfCharacter[position] = owner;
        }

        var segments = ImmutableArray.CreateBuilder<Segment>();
        var start = 0;
        var cursor = 0;
        var found = tailoring switch
        {
            LineBreakTailoring.Chromium => ChromiumLineBreaking.Find(text),
            LineBreakTailoring.ReportViewer => ReportViewerLineBreaking.Find(text),
            _ => UnicodeLineBreaking.Find(text),
        };
        foreach (var opportunity in WithAtomicInlines(found, placed, text.Length, rules))
        {
            // THE RULE FOR NOWRAP: a soft wrap opportunity belongs to the run of the character before it, and is not taken when
            // that run does not wrap (CSS Text 4 §5.1, text-wrap-mode; forced breaks break "regardless of the text-wrap-mode
            // value"). For the opportunity after a space that is the space's run, as CSS Text 3 §5.5 says: "For soft wrap
            // opportunities created by characters that disappear at the line break (e.g. U+0020 SPACE), properties on the box
            // directly containing that character control the line breaking at that opportunity" (case ws-border: "aa" and a
            // nowrap " bb" stay on one line, a nowrap "aa" and " bb" break). Between two other characters §5.5 asks for "the
            // white-space property on the nearest common ancestor of the two characters", which runs do not know; Chromium
            // decides by its element's tags there (Blink LineBreaker::HandleOpenTag, HandleCloseTag, line_breaker.cc), the engine by the
            // character before. THE RULE FOR THE END OF A NOWRAP ELEMENT, with Chromium's rules (the HTML profile): where
            // elements end between the two characters and none starts, the opportunity is also taken when the character after
            // wraps, as Chromium decides at a closing tag by the element the text goes on in (case ws-nowrap-span-end:
            // "<span nowrap>ab-</span>cd" breaks after the hyphen, and so after a slash, a dash or any character before which
            // the line may break, also at the end of a pre element). An opportunity after a space stays the space's run's. A
            // run without glyphs is an element's start, as the HTML front-end writes one where a plain element opens; runs
            // built in code mark no start, so there the rule is not used. Where an element starts between them too, the
            // engine cannot see the mode of the element around both (listed in docs/architecture.md, case
            // ws-nowrap-span-end-adjacent). An atomic inline has the mode of the element it lies in (InlineLayout).
            if (!opportunity.IsMandatory && !rules.Wraps(runOfCharacter[opportunity.Offset - 1])
                && !(tailoring == LineBreakTailoring.Chromium && opportunity.Offset < text.Length && text[opportunity.Offset - 1] != ' '
                    && rules.Wraps(runOfCharacter[opportunity.Offset]) && OnlyEndsBetween(runs, runOfCharacter[opportunity.Offset - 1], runOfCharacter[opportunity.Offset])))
            {
                continue;
            }

            var usable = opportunity.Offset < text.Length && (clusterStarts[opportunity.Offset] || canShapeAgain);
            if (opportunity.Offset > start && usable)
            {
                segments.Add(SegmentOf(placed, rules, ref cursor, start, opportunity.Offset, opportunity.IsMandatory));
                start = opportunity.Offset;
            }
        }

        // The end of the text is always an opportunity (UAX #14 LB3); a mandatory break there ends nothing.
        if (start < text.Length)
        {
            segments.Add(SegmentOf(placed, rules, ref cursor, start, text.Length, false));
        }

        return new Paragraph(text, placed, runStarts.ToImmutable(), segments.ToImmutable(), rules);
    }

    /// <summary>True when the runs <paramref name="before"/> and <paramref name="after"/> are different runs and every run
    /// between them holds only end edges of inline boxes (<see cref="InlineBoxEdge.End"/>): elements end between them and
    /// none starts. A run without glyphs starts an element (the HTML front-end gives a plain inline element one where it
    /// opens), as does a start edge.</summary>
    private static bool OnlyEndsBetween(IReadOnlyList<ValueList<ShapedGlyph>> runs, int before, int after)
    {
        if (after == before)
        {
            return false;
        }

        for (var run = before + 1; run < after; run++)
        {
            if (runs[run].Count == 0 || runs[run].Any(glyph => glyph.Edge != InlineBoxEdge.End))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// The paragraph's glyphs with every edge of an inline box (<see cref="ShapedGlyph.Edge"/>) placed in the cluster it stays
    /// with (THE RULE FOR AN INLINE BOX'S EDGES IN A LINE): a start edge in the next cluster with text, an end edge in the
    /// cluster before it. A start edge with no text before the next end edge (an empty box) stays with the cluster before it
    /// as well, so the places never go back; an edge with no cluster on its side takes the other side's. An edge of an empty
    /// box whose cluster before is a forced break takes the next cluster's place instead, when there is one: the box lies on
    /// the line after the break (THE RULE FOR AN EMPTY INLINE BOX; case <c>ib-empty-after-break</c>); the end edge of a box
    /// with content stays on the line of its last content, also where that is a forced break (THE RULE FOR AN ELEMENT'S
    /// START AT A BREAK; case <c>ib-start-at-break</c>: <c>&lt;span style="padding: 0 3pt"&gt;a&lt;br&gt;&lt;/span&gt;b</c>
    /// puts the padding on the first line, as Chromium does). Two passes over the glyphs.
    /// </summary>
    private static ImmutableArray<Placed> GluedEdges(ImmutableArray<Placed>.Builder glyphs)
    {
        if (!glyphs.Any(glyph => glyph.Glyph.Edge != InlineBoxEdge.None))
        {
            return glyphs.ToImmutable();
        }

        var forward = new bool[glyphs.Count];
        var following = new (int Start, int End)?[glyphs.Count];
        (int Start, int End)? next = null;
        (int Start, int End)? nextCluster = null;
        for (var index = glyphs.Count - 1; index >= 0; index--)
        {
            var glyph = glyphs[index];
            following[index] = nextCluster;
            if (glyph.Glyph.Edge == InlineBoxEdge.None)
            {
                nextCluster = (glyph.Start, glyph.End);
            }

            switch (glyph.Glyph.Edge)
            {
                case InlineBoxEdge.End:
                    next = null;
                    break;
                case InlineBoxEdge.Start when next is { } cluster:
                    glyphs[index] = glyph with { Start = cluster.Start, End = cluster.End };
                    forward[index] = true;
                    break;
                case InlineBoxEdge.None:
                    next = (glyph.Start, glyph.End);
                    break;
            }
        }

        (int Start, int End)? previous = null;
        var afterBreak = false;
        var open = new Stack<bool>();
        for (var index = 0; index < glyphs.Count; index++)
        {
            var glyph = glyphs[index];
            var ended = false;
            switch (glyph.Glyph.Edge)
            {
                case InlineBoxEdge.None:
                    previous = (glyph.Start, glyph.End);
                    afterBreak = glyph.Glyph.IsLineBreak;
                    if (open.Count > 0 && !open.Peek())
                    {
                        open.Pop();
                        open.Push(true);
                    }

                    continue;
                case InlineBoxEdge.Start:
                    open.Push(false);
                    break;
                case InlineBoxEdge.End when open.Count > 0:
                    ended = open.Pop();
                    if (ended && open.Count > 0 && !open.Peek())
                    {
                        open.Pop();
                        open.Push(true);
                    }

                    break;
            }

            // The end edge of a box with content stays with its last content, also a forced break.
            if (!forward[index] && afterBreak && !ended && following[index] is { } later)
            {
                glyphs[index] = glyph with { Start = later.Start, End = later.End };
            }
            else if (!forward[index] && previous is { } cluster)
            {
                glyphs[index] = glyph with { Start = cluster.Start, End = cluster.End };
            }
            else if (!forward[index])
            {
                // No cluster before: the edge stays with the first cluster after it, or at the start of an empty text.
                var after = glyphs.Skip(index).FirstOrDefault(other => other.Glyph.Edge == InlineBoxEdge.None);
                glyphs[index] = after is null ? glyph : glyph with { Start = after.Start, End = after.End };
            }
        }

        return glyphs.ToImmutable();
    }

    /// <summary>
    /// THE RULE FOR BREAKING AT AN ATOMIC INLINE: the opportunities of UAX #14, plus one before and one after every atomic
    /// inline (<see cref="ShapedGlyph.IsAtomicInline"/>), whatever is beside it. CSS Text 3 §5.5: "For Web-compatibility
    /// there is a soft wrap opportunity before and after each replaced element or other atomic inline, even when adjacent
    /// to a character that would normally suppress them, including U+00A0 NO-BREAK SPACE." As Chromium breaks there (Blink
    /// <c>LineBreaker::CanBreakAfterAtomicInline</c> and <c>LineBreaker::CanBreakAfter</c>, core/layout/inline/line_breaker.cc:
    /// "Atomic inlines have break opportunities before and after, even when the adjacent character is U+00A0 NO-BREAK SPACE
    /// character"), also between letters and before closing punctuation, where UAX #14 alone has none for U+FFFC (LB12 GL ×,
    /// LB13 × CL; case <c>ii-breaks</c>). Also beside a character of the classes GL, WJ and ZWJ, where the same section goes on
    /// "with the exception of U+00A0 NO-BREAK SPACE, there must be no soft wrap opportunity between atomic inlines and
    /// adjacent characters belonging to the Unicode GL, WJ, or ZWJ line breaking classes": Chromium breaks there (case
    /// <c>ii-joiners</c>), a deliberate deviation (docs/architecture.md). One pass over the text.
    /// </summary>
    /// <param name="opportunities">The UAX #14 opportunities, in text order.</param>
    /// <param name="glyphs">The paragraph's glyphs with their places.</param>
    /// <param name="length">The text's length.</param>
    /// <param name="rules">The runs' rules, for the opportunities after the spaces of <c>break-spaces</c>.</param>
    /// <returns>All opportunities, in text order, each once.</returns>
    private static IEnumerable<BreakOpportunity> WithAtomicInlines(ImmutableArray<BreakOpportunity> opportunities, ImmutableArray<Placed> glyphs, int length, LineEndRules rules)
    {
        var mandatory = new bool?[length + 1];
        foreach (var opportunity in opportunities)
        {
            mandatory[opportunity.Offset] = opportunity.IsMandatory;
        }

        foreach (var glyph in glyphs.Where(glyph => glyph.Glyph.IsAtomicInline))
        {
            mandatory[glyph.Start] ??= false;
            mandatory[glyph.End] ??= false;
        }

        // The same pass adds the opportunity after every space of break-spaces (LineEndRules.BreaksAfter).
        foreach (var glyph in glyphs.Where(glyph => rules.BreaksAfter(glyph.Run, glyph.Glyph)))
        {
            mandatory[glyph.End] ??= false;
        }

        // The start of the text is never an opportunity (UAX #14 LB2).
        for (var offset = 1; offset <= length; offset++)
        {
            if (mandatory[offset] is { } isMandatory)
            {
                yield return new BreakOpportunity(offset, isMandatory);
            }
        }
    }

    /// <summary>The segment from <paramref name="start"/> to <paramref name="end"/>. The segments come in order, so
    /// <paramref name="cursor"/> — the first glyph whose cluster starts at or after the segment's start — only moves
    /// forward, and every glyph is looked at once over all segments. A segment of spaces that hang shows nothing: a line never
    /// ends before it (case <c>ws-image</c>: the preserved spaces after an image stay on its line, as after a word).</summary>
    private static Segment SegmentOf(ImmutableArray<Placed> glyphs, LineEndRules rules, ref int cursor, int start, int end, bool mandatory)
    {
        while (cursor < glyphs.Length && glyphs[cursor].Start < start)
        {
            cursor++;
        }

        // A cluster that starts before the segment and reaches into it: the glyph before the cursor.
        var startsInsideCluster = cursor > 0 && glyphs[cursor - 1].End > start;
        var (allBlank, beside) = (true, false);
        for (var index = cursor; index < glyphs.Length && glyphs[index].Start < end; index++)
        {
            allBlank &= rules.HasNoPlaceAtEnd(glyphs[index].Run, glyphs[index].Glyph);
            beside |= !rules.IsCollapsibleSpace(glyphs[index].Run, glyphs[index].Glyph);
        }

        return new Segment(start, end, mandatory, IsBlank: !startsInsideCluster && allBlank, HasGlyphsBesideSpaces: startsInsideCluster || beside);
    }
}
