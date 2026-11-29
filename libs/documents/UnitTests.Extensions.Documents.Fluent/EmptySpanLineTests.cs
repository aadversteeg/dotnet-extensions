using Ave.Extensions.Documents.Core;
using Ave.Extensions.Documents.Fluent;
using Ave.Extensions.Documents.Layout;
using Ave.Extensions.Documents.TestSupport;
using Ave.Extensions.Functional;
using static Ave.Extensions.Documents.Fluent.Elements;

namespace UnitTests.Extensions.Documents.Fluent;

/// <summary>
/// An empty span (<c>Text("")</c>) with a line height of its own, where the line breaks (THE RULE FOR AN ELEMENT'S START AT
/// A BREAK): it is an element that ends where it starts, so it lies with what stands before it, as an empty element in
/// HTML does in Chromium (<c>aaaa &lt;span style="line-height: 30pt"&gt;&lt;/span&gt;&lt;span style="line-height:
/// 30pt"&gt;bbb&lt;/span&gt;</c> wrapped before "bbb" raises the first line). Lato 10.5 pt on lines of 15 pt, 40 pt wide.
/// </summary>
public class EmptySpanLineTests
{
    private static double Baseline(ParagraphElement paragraph, string word)
    {
        var model = DocumentTranslator.ToModel(Document([paragraph], Page(64.Pt(), 400.Pt()).Margin(12.Pt()), title: "T", language: "en")
            .FontFamily("Lato").FontSize(10.5.Pt()).LineHeight(15.Pt()));
        var pages = model.OnSuccessBind(laid => DocumentLayout.Run(laid, TestFonts.SetWithItalic)).OnSuccessMap(PrintedPages.Engine);
        pages.IsSuccess.Should().BeTrue(pages.IsFailure ? pages.Error.ToString() : string.Empty);
        return pages.Value.Pages[0].Words.Single(found => found.Text == word).Baseline;
    }

    [Fact]
    public void An_empty_span_before_a_span_in_its_style_lies_with_what_stands_before_it()
    {
        var plain = Baseline(Paragraph([Text("aaaa "), Text("bbb").LineHeight(30.Pt())]), "aaaa");

        Baseline(Paragraph([Text("aaaa "), Text("").LineHeight(30.Pt()), Text("bbb").LineHeight(30.Pt())]), "aaaa")
            .Should().BeApproximately(plain + 7.5, 0.001, "the empty span's 30 pt line height counts on the first line");
    }

    [Fact]
    public void An_empty_span_after_the_last_line_break_counts_on_no_line()
    {
        var plain = Baseline(Paragraph([Text("a"), LineBreak(), Text("b")]), "b");

        Baseline(Paragraph([Text("a"), LineBreak(), Text("b"), LineBreak(), Text("").LineHeight(30.Pt())]), "b")
            .Should().BeApproximately(plain, 0.001, "no line follows the last break");
    }
}
