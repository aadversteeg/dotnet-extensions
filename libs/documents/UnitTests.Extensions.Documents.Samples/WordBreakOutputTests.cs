using Ave.Extensions.Documents;
using Ave.Extensions.Documents.PageModel;
using Ave.Extensions.Documents.Samples;
using Ave.Extensions.Documents.TestSupport;

namespace UnitTests.Extensions.Documents.Samples;

/// <summary>
/// Lines that end at a word break, from HTML to the tagged PDF: the page model marks the last run of drawn text of each
/// such line (<see cref="GlyphRun.EndsAtWordBreak"/>), and the PDF's structure text holds a space there, so the words of
/// two lines are not joined (ISO 32000-1 §14.8.2.5). No space is added where the line's text already ends with one, and
/// none at a paragraph's end, also where only empty lines follow.
/// </summary>
public class WordBreakOutputTests
{
    private static readonly HtmlRenderOptions Options = new() { Fonts = TestFonts.Set, SourceName = "doc.html" };

    private static string Document(string body, string style = "") =>
        "<!doctype html><html lang=\"en\"><head><title>Word breaks</title><style>@page { size: 200pt 300pt; margin: 10pt } "
        + $"body {{ margin: 0; font-family: Lato; font-size: 10pt }} {style}</style></head><body>{body}</body></html>";

    private static PageDocument Pages(string html) => HtmlRendering.ToPages(html, Options).Value.Output;

    private static string Structure(PageDocument pages) =>
        PdfStructureReadBack.Outline(PdfStructureReadBack.Read(pages.ToPdf(SampleOutput.Options).Value));

    private static List<GlyphRun> Runs(PageDocument pages) => [.. pages.Pages.SelectMany(page => page.Items.OfType<GlyphRun>())];

    [Fact]
    public void Each_wrapped_line_s_last_run_ends_at_a_word_break_and_the_structure_text_has_its_space()
    {
        const string text = "alpha bravo charlie delta echo foxtrot golf hotel india juliett kilo lima";
        var pages = Pages(Document("<p>alpha bravo charlie delta <b>echo foxtrot</b> golf hotel india juliett kilo lima</p>", "p { width: 100pt }"));

        var runs = Runs(pages);
        var lines = runs.GroupBy(run => run.Origin.Y).ToList();
        lines.Should().HaveCountGreaterThan(2, "the case needs wrapped lines");
        lines.SkipLast(1).Select(line => line.Count(run => run.EndsAtWordBreak)).Should().OnlyContain(count => count == 1);
        lines.SkipLast(1).Should().OnlyContain(line => line.Last().EndsAtWordBreak, "the mark is on the line's last run");
        lines[^1].Should().OnlyContain(run => !run.EndsAtWordBreak, "no line follows the paragraph's last");
        Structure(pages).Should().Contain($"P \"{text}\"\n");
    }

    [Fact]
    public void A_forced_break_is_a_word_break_and_one_at_the_paragraph_s_end_is_not()
    {
        var pages = Pages(Document("<p>one<br>two<br></p>"));

        Runs(pages).Select(run => run.EndsAtWordBreak).Should().Equal(true, false);
        Structure(pages).Should().Contain("P \"one two\"\n");
    }

    [Theory]
    [InlineData("<p>aa<br> </p>", "P \"aa\"\n")]
    [InlineData("<p style=\"width: 60pt\">alpha bravo charlie delta<br> </p>", "P \"alpha bravo charlie delta\"\n")]
    [InlineData("<p>bb<br><br></p>", "P \"bb\"\n")]
    [InlineData("<p>bb<br><br>cc</p>", "P \"bb cc\"\n")]
    public void A_paragraph_s_text_ends_without_a_space_and_holds_one_before_later_text(string body, string paragraph)
    {
        Structure(Pages(Document(body))).Should().Contain(paragraph);
    }

    [Fact]
    public void Preserved_spaces_drawn_at_a_wrapped_line_s_end_get_no_second_space()
    {
        const string text = "aaaa   bbbb   cccc   dddd   eeee   ffff   gggg   hhhh   iiii";
        var pages = Pages(Document($"<p style=\"white-space: pre-wrap\">{text}</p>"));

        Runs(pages).GroupBy(run => run.Origin.Y).Should().HaveCountGreaterThan(1, "the case needs wrapped lines");
        Structure(pages).Should().Contain($"P \"{text}\"\n", "the hanging spaces are drawn, so the text is the source's");
    }

    [Fact]
    public void A_break_at_a_shown_soft_hyphen_or_after_a_hyphen_is_no_word_break()
    {
        var pages = Pages(Document(
            "<p>extra&shy;ordinarily extra&shy;ordinarily extra&shy;ordinarily extra&shy;ordinarily</p><p>well-known well-known well-known well-known well-known</p>",
            "p { width: 60pt }"));

        Runs(pages).GroupBy(run => run.Origin.Y).Should().HaveCountGreaterThan(4, "the case needs lines that wrap at hyphens");
        Runs(pages).Where(run => run.EndsAtWordBreak).Select(run => string.Concat(run.Glyphs.Select(glyph => glyph.Text)))
            .Should().OnlyContain(text => !text.EndsWith('\u00AD') && !text.EndsWith('-'), "a break inside a word is no word break");
    }
}
