using System.Text;
using Ave.Extensions.Documents.Core;
using Ave.Extensions.Documents.PageModel;

namespace Ave.Extensions.Documents.Render.Pdf;

/// <summary>
/// The glyphs the PDF back-end writes for a glyph run: the run's own, and after the last of them the font's space glyph
/// where the run ends at a word break (<see cref="GlyphRun.EndsAtWordBreak"/>). ISO 32000-1 §14.8.2.5 ("Identifying Word
/// Breaks"): in tagged PDF "space characters shall be represented explicitly", also where a line wraps; a reader of the
/// text otherwise joins the last word of a line to the first of the next. The space glyph has no outline, so it draws
/// nothing; it stands where the pen is after the last glyph, so it extends the run's last text-showing operator, or, after
/// a glyph shown with replacement text, shows on its own after it. No space is added where the run's text already ends
/// with white space (a preserved space that hangs is drawn), nor where the font has no glyph for U+0020.
/// </summary>
internal static class WordBreakSpace
{
    /// <summary>The glyphs to write for a run, with the space glyph after the last when the run needs it.</summary>
    /// <param name="run">The glyph run.</param>
    /// <returns>The run's glyphs, and the space glyph after them when the run ends at a word break.</returns>
    public static ValueList<PositionedGlyph> Glyphs(GlyphRun run)
    {
        if (!run.EndsAtWordBreak || run.Glyphs.Count == 0 || EndsWithWhiteSpace(run.Glyphs)
            || run.Font.GlyphFor(new Rune(' ')) is not { HasValue: true } space || space.Value.Value == 0)
        {
            return run.Glyphs;
        }

        var last = run.Glyphs[^1];
        var pen = last.X + (FontEmbedding.GlyphSpace(run.Font, run.Font.AdvanceWidth(last.Glyph)) / 1000 * run.FontSize);
        return run.Glyphs.Items.Add(new PositionedGlyph(space.Value, pen, " ", last.Y));
    }

    /// <summary>True when the text of the glyphs ends with white space: the last glyph with text ends with it.</summary>
    private static bool EndsWithWhiteSpace(ValueList<PositionedGlyph> glyphs)
    {
        for (var index = glyphs.Count - 1; index >= 0; index--)
        {
            if (glyphs[index].Text.Length > 0)
            {
                return char.IsWhiteSpace(glyphs[index].Text[^1]);
            }
        }

        return false;
    }
}
