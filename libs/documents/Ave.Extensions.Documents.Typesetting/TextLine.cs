using System;
using System.Linq;
using Ave.Extensions.Documents.Core;

namespace Ave.Extensions.Documents.Typesetting;

/// <summary>One line of a paragraph, as produced by line breaking: consecutive pieces of the input runs.</summary>
/// <param name="Segments">The pieces, left to right.</param>
/// <param name="EndsWithForcedBreak">True when the line ends at a mandatory break (UAX #14 "!") inside the
/// paragraph; such a line is not justified (CSS Text 3 §6.3, <c>text-align-last</c>).</param>
public sealed record TextLine(ValueList<LineSegment> Segments, bool EndsWithForcedBreak = false)
{
    /// <summary>The width of the line's content, in points.</summary>
    public double Width => Segments.Sum(segment => segment.Width);

    /// <summary>
    /// True when the line ends at a word break and a later line of the paragraph holds drawn text. THE RULE FOR A WORD
    /// BREAK AT A LINE'S END: a line ends at a word break when its text ends with a white-space character or a forced
    /// break that the break consumed there (a space removed at the line's end or hanging there, or a forced break), and a
    /// later line of the paragraph holds drawn text (a glyph that is not white space, a forced break, an invisible
    /// character, an atomic inline or the edge of an inline box). So a break at a soft hyphen that shows its hyphen, after
    /// a hyphen or a slash, at a zero width space, between two ideographs, or after a space the line draws as its last
    /// glyph (<c>white-space: break-spaces</c>) is not one; nor is the paragraph's last line, or a line followed only by
    /// empty lines (<c>bb&lt;br&gt;&lt;br&gt;</c>). A reader of the text needs a space between such a line and the text
    /// that follows (ISO 32000-1 §14.8.2.5, "Identifying Word Breaks"), which nothing drawn holds.
    /// </summary>
    public bool EndsAtWordBreak { get; init; }
}

/// <summary>Consecutive glyphs of one input run on one line.</summary>
/// <param name="Run">The index of the run in the list passed to line breaking.</param>
/// <param name="Glyphs">The glyphs, left to right.</param>
/// <param name="Step">The step the segment's width is rounded up to, in points; 0 (the default) keeps the width as the
/// glyphs' advances sum (<see cref="GreedyLineBreaker"/>, the text item width).</param>
public sealed record LineSegment(int Run, ValueList<ShapedGlyph> Glyphs, double Step = 0)
{
    /// <summary>The width of the segment, in points: its glyphs' advances, rounded up to <see cref="Step"/> when it is
    /// positive.</summary>
    public double Width => RoundedUp(Glyphs.Sum(glyph => glyph.Advance), Step);

    /// <summary>
    /// A width rounded up to a step (none when the step is not positive). A width within a millionth of a step above a
    /// whole number of steps stays on that step: the advances are summed in double precision from values that are whole
    /// steps or single-precision sums, and their last bits must not add a step.
    /// </summary>
    /// <param name="width">The width, in points.</param>
    /// <param name="step">The step, in points.</param>
    /// <returns>The width on the step.</returns>
    public static double RoundedUp(double width, double step) =>
        step > 0 ? Math.Ceiling((width / step) - 1e-6) * step : width;
}
