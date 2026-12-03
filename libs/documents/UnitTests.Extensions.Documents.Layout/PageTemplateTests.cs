using Ave.Extensions.Documents.Core;
using Ave.Extensions.Documents.DocumentModel;
using Ave.Extensions.Documents.Layout;
using Ave.Extensions.Documents.TestSupport;
using Ave.Extensions.ErrorPaths;
using Ave.Extensions.Functional;
using static UnitTests.Extensions.Documents.Layout.Models;

namespace UnitTests.Extensions.Documents.Layout;

/// <summary>
/// Page templates (header and footer areas, a different first page) and the page counters with the whole-document
/// fixpoint. Pages are 200 × 100 pt with 10 pt margins (a 180 × 80 page area); body words are 12 pt lines.
/// </summary>
public class PageTemplateTests
{
    // One word per line; orphans and widows 1, so where a page breaks depends only on the rules these tests are about.
    private static readonly BoxStyle Narrow = BoxStyle.Initial with { Margin = new Edges(0.Pt(), 160.Pt(), 0.Pt(), 0.Pt()), Orphans = 1, Widows = 1 };

    private static Result<ValueList<PageFragment>, Error> Paginate(StyledDocument document, LayoutEnvironment? environment = null) =>
        Paginator.Paginate(environment ?? LayoutEnvironment.Create(TestFonts.Set), document);

    private static StyledDocument WithTemplate(StyledDocument document, PageTemplate template, PageTemplate? first = null) =>
        document with { Page = document.Page with { Template = template, FirstPage = first } };

    private static Box Line(int id, params InlineRun[] runs) =>
        new(new NodeId(id), SemanticRole.Paragraph, LayoutAlgorithmId.Inline, BoxStyle.Initial, [.. runs], At(0));

    private static TextRun Text(int id, string text) => new(new NodeId(id), text, Models.Text(), At(0));

    private static CounterRun Counter(int id, PageCounter counter, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0) =>
        new(new NodeId(id), counter, Models.Text(), At(line));

    private static Box Area(int id, params Node[] content) => Flow(id, [.. content]);

    private static string TextOf(Fragment fragment) => fragment switch
    {
        BoxFragment box => string.Join(box.Children.All(child => child.Fragment is LineFragment) ? " " : string.Empty, box.Children.Select(child => TextOf(child.Fragment))),
        LineFragment line => string.Concat(line.Children.Select(child => TextOf(child.Fragment))),
        TextFragment text => string.Concat(text.Glyphs.Select(glyph => glyph.Text)),
        _ => string.Empty,
    };

    private static int LinesIn(PageFragment page) => ((BoxFragment)page.Root.Fragment).Children.Sum(child => ((BoxFragment)child.Fragment).Children.Count);

    [Fact]
    public void Header_and_footer_take_their_height_from_the_page_area_and_the_body_gets_the_rest()
    {
        var document = WithTemplate(Document(Paragraph(1, Words(14), Narrow)),
            new PageTemplate(new PageArea(Area(50, Line(51, Text(52, "Head"))), null), new PageArea(Area(60, Line(61, Text(62, "Foot"))), null)));

        var pages = Paginate(document).Value;

        pages.Select(LinesIn).Should().Equal([4, 4, 4, 2], "the body area is 80 - 12 - 12 = 56 pt: 4 lines");
        pages[0].Header!.Offset.Should().Be(new Point(10, 10));
        pages[0].Root.Offset.Should().Be(new Point(10, 22), "the body starts below the header");
        pages[0].Footer!.Offset.Should().Be(new Point(10, 78), "the footer ends at the bottom of the page area (90 - 12)");
    }

    [Fact]
    public void A_fixed_height_area_takes_exactly_that_height_and_content_taller_than_it_is_an_error()
    {
        var fixedHeader = new PageTemplate(new PageArea(Area(50, Line(51, Text(52, "Head"))), 30.Pt()), null);
        var tooSmall = new PageTemplate(new PageArea(Area(50, Line(51, Text(52, "Head"))), 5.Pt()), null);

        Paginate(WithTemplate(Document(Paragraph(1, "Body")), fixedHeader)).Value[0].Root.Offset.Y.Should().Be(10 + 30);
        var error = Paginate(WithTemplate(Document(Paragraph(1, "Body")), tooSmall)).Error;
        error.Code.Should().Be(LayoutErrorCodes.DoesNotFit);
        error.Metadata![ErrorMetadataKeys.Node].Should().Be("#51", "the area's paragraph is what does not fit");
    }

    [Fact]
    public void A_header_and_footer_that_leave_no_room_for_the_body_are_an_error()
    {
        var full = new PageTemplate(new PageArea(Area(50), 40.Pt()), new PageArea(Area(60), 40.Pt()));

        Paginate(WithTemplate(Document(Paragraph(1, "Body")), full)).Error.Code.Should().Be(LayoutErrorCodes.DoesNotFit);
    }

    [Fact]
    public void The_first_page_can_have_its_own_template()
    {
        var normal = new PageTemplate(new PageArea(Area(50, Line(51, Text(52, "Every"))), null), null);
        var first = new PageTemplate(new PageArea(Area(60, Line(61, Text(62, "First"))), 24.Pt()), null);

        var pages = Paginate(WithTemplate(Document(Paragraph(1, Words(10), Narrow)), normal, first)).Value;

        pages.Select(page => TextOf(page.Header!.Fragment)).Should().Equal("First", "Every", "Every");
        pages.Select(LinesIn).Should().Equal(4, 5, 1);
    }

    [Fact]
    public void Page_number_and_page_count_show_in_every_footer()
    {
        var footer = new PageTemplate(null, new PageArea(Area(60, Line(61, Text(62, "Page "), Counter(63, PageCounter.PageNumber), Text(64, " of "), Counter(65, PageCounter.PageCount))), null));

        var pages = Paginate(WithTemplate(Document(Paragraph(1, Words(14), Narrow)), footer)).Value;

        pages.Select(page => TextOf(page.Footer!.Fragment)).Should().Equal("Page 1 of 3", "Page 2 of 3", "Page 3 of 3");
    }

    [Fact]
    public void A_page_count_only_in_the_first_page_s_template_shows_the_real_count()
    {
        // The count is looked for in both templates: here only page 1's header shows it, and it still needs the
        // passes until the count settles.
        var normal = new PageTemplate(new PageArea(Area(50, Line(51, Text(52, "Every"))), null), null);
        var first = new PageTemplate(new PageArea(Area(60, Line(61, Text(62, "of "), Counter(63, PageCounter.PageCount))), 24.Pt()), null);

        var pages = Paginate(WithTemplate(Document(Paragraph(1, Words(10), Narrow)), normal, first)).Value;

        pages.Select(page => TextOf(page.Header!.Fragment)).Should().Equal("of 3", "Every", "Every");
    }

    [Fact]
    public void A_page_count_whose_digits_change_the_wrapping_still_settles()
    {
        // The footer box is wide enough for "of 9" but not for "of 10", which wraps to two lines and leaves the body
        // one line less per page. 48 body lines: assumed count 1 → 10 pages; count 10 → two-line footers → 12 pages;
        // count 12 → 12 pages: settled, and every footer shows the real count.
        var environment = LayoutEnvironment.Create(TestFonts.Set);
        var nine = environment.Measure(Line(1, Text(2, "of 9"))).Value.MaxContent;
        var ten = environment.Measure(Line(1, Text(2, "of 10"))).Value.MaxContent;
        var width = (nine + ten) / 2;
        var footerStyle = BoxStyle.Initial with { Margin = new Edges(0.Pt(), (180 - width).Pt(), 0.Pt(), 0.Pt()) };
        var footer = new PageTemplate(null, new PageArea(Area(60, Line(61, Text(62, "of "), Counter(63, PageCounter.PageCount)) with { Style = footerStyle }), null));

        var pages = Paginate(WithTemplate(Document(Paragraph(1, Words(48), Narrow)), footer), environment).Value;

        pages.Should().HaveCount(12);
        pages.Select(page => TextOf(page.Footer!.Fragment)).Should().AllBe("of 12", "lines are joined with a space here");
        pages.Select(page => page.Footer!.Fragment.Size.Height).Should().AllBeEquivalentTo(2 * LineBoxHeight, "\"of 12\" wraps to two lines");
    }

    [Fact]
    public void A_page_count_that_never_settles_is_an_error_at_the_count_s_source_line()
    {
        // A test algorithm whose number of pages depends on the page count: 2 pages when told 1 or 3, 3 pages when
        // told 2. Pass by pass: 1 → 2 → 3 → 2 → 3: no pass ever produces the count it assumed.
        LayoutAlgorithm flip = (environment, box, space, incoming) =>
        {
            var produced = incoming is FlipToken token ? token.Pages + 1 : 1;
            var wanted = environment.Page.Count == 2 ? 3 : 2;
            return LayoutResult.Place(new BoxFragment(box, new Size(10, 10), []), produced < wanted ? new FlipToken(produced) : null);
        };
        var environment = LayoutEnvironment.Create(TestFonts.Set).WithAlgorithm(new LayoutAlgorithmId("flip"), flip);
        var line = CurrentLine() + 1;
        var footer = new PageTemplate(null, new PageArea(Area(60, Line(61, Counter(62, PageCounter.PageCount))), null));
        var document = WithTemplate(Document(Flow(1, []) with { Layout = new LayoutAlgorithmId("flip") }), footer);

        var error = Paginate(document, environment).Error;

        error.Code.Should().Be(LayoutErrorCodes.NotConverging);
        error.Metadata![ErrorMetadataKeys.Value].Should().Be("2,3,2,3,2");
        error.Metadata![ErrorMetadataKeys.SourceLine].Should().Be(line);
        error.Metadata![ErrorMetadataKeys.Node].Should().Be("#62");
    }

    [Fact]
    public void A_one_page_document_settles_in_one_pass_and_its_count_is_one()
    {
        var footer = new PageTemplate(null, new PageArea(Area(60, Line(61, Counter(62, PageCounter.PageNumber), Text(63, "/"), Counter(64, PageCounter.PageCount))), null));

        TextOf(Paginate(WithTemplate(Document(Paragraph(1, "Body")), footer)).Value.Single().Footer!.Fragment).Should().Be("1/1");
    }

    [Fact]
    public void A_page_count_only_in_a_fixed_height_footer_lays_the_body_out_once()
    {
        // 50 one-word lines, 5 a page above a 20 pt footer: the first pass, told 1 page, makes 10. "of 10" is wider than
        // "of 1", but the footer's height is fixed, so the body keeps the same room on every page and only the footers
        // are laid out again. The body is the one a document without a page count gets.
        var footer = new PageTemplate(null, new PageArea(Area(60, Line(61, Text(62, "Page "), Counter(63, PageCounter.PageNumber), Text(64, " of "), Counter(65, PageCounter.PageCount))), 20.Pt()));
        var plain = new PageTemplate(null, new PageArea(Area(60, Line(61, Text(62, "Page"))), 20.Pt()));
        var body = Document(Paragraph(1, Words(50), Narrow));

        var pagination = Paginator.Paginated(LayoutEnvironment.Create(TestFonts.Set), WithTemplate(body, footer)).Value;
        var withoutCount = Paginate(WithTemplate(body, plain)).Value;

        pagination.BodyPasses.Should().Be(1);
        pagination.Pages.Select(page => TextOf(page.Footer!.Fragment)).Should().Equal(Enumerable.Range(1, 10).Select(number => $"Page {number} of 10"));
        pagination.Pages.Select(page => page.Root).Should().Equal(withoutCount.Select(page => page.Root));
    }

    [Fact]
    public void A_page_count_in_a_row_of_page_margin_boxes_that_reaches_three_digits_lays_the_body_out_once()
    {
        // 500 one-word lines on 100 pages; the bottom row's end box shows "Page x of y", whose count grows from one
        // digit (the first pass) to three. A row of margin boxes has a fixed height, so the body is laid out once.
        var marginBox = BoxStyle.Initial with { MarginBoxPlace = MarginBoxPlace.End, TextAlign = TextAlign.Right, Text = Models.Text() };
        var end = new Box(new NodeId(61), SemanticRole.Generic, LayoutAlgorithmId.Inline, marginBox,
            [Text(62, "Page "), Counter(63, PageCounter.PageNumber), Text(64, " of "), Counter(65, PageCounter.PageCount)], At(0));
        var row = new Box(new NodeId(60), SemanticRole.Generic, LayoutAlgorithmId.MarginBoxes, BoxStyle.Initial, [end], At(0));
        var document = WithTemplate(Document(Paragraph(1, Words(500), Narrow)), new PageTemplate(null, new PageArea(row, 20.Pt())));

        var pagination = Paginator.Paginated(LayoutEnvironment.Create(TestFonts.Set), document).Value;

        pagination.BodyPasses.Should().Be(1);
        pagination.Pages.Should().HaveCount(100);
        TextOf(pagination.Pages[8].Footer!.Fragment).Should().Be("Page 9 of 100");
        TextOf(pagination.Pages[99].Footer!.Fragment).Should().Be("Page 100 of 100");
    }

    [Fact]
    public void A_page_count_in_the_body_still_lays_the_body_out_again()
    {
        // The count's digits are in the body itself, so the body of the first pass (told 1 page) is not the final one.
        var count = Line(90, Text(91, "Pages: "), Counter(92, PageCounter.PageCount));
        var pagination = Paginator.Paginated(LayoutEnvironment.Create(TestFonts.Set), Document(count, Paragraph(1, Words(10), Narrow))).Value;

        pagination.BodyPasses.Should().Be(2);
        pagination.Pages.Should().HaveCount(2);
        TextOf(((BoxFragment)pagination.Pages[0].Root.Fragment).Children[0].Fragment).Should().Be("Pages: 2");
    }

    [Fact]
    public void A_footer_that_a_wider_count_makes_taller_lays_the_body_out_again()
    {
        // The footer of the wrapping test above, without a fixed height: "of 10" wraps, the footer grows, and the body gets
        // less room, so laying out only the footers again is not enough. The second pass gives 12 pages; told 12, the
        // footers keep their two-line height, so that pass's body is final: two body passes, not three.
        var environment = LayoutEnvironment.Create(TestFonts.Set);
        var nine = environment.Measure(Line(1, Text(2, "of 9"))).Value.MaxContent;
        var ten = environment.Measure(Line(1, Text(2, "of 10"))).Value.MaxContent;
        var footerStyle = BoxStyle.Initial with { Margin = new Edges(0.Pt(), (180 - (nine + ten) / 2).Pt(), 0.Pt(), 0.Pt()) };
        var footer = new PageTemplate(null, new PageArea(Area(60, Line(61, Text(62, "of "), Counter(63, PageCounter.PageCount)) with { Style = footerStyle }), null));

        var pagination = Paginator.Paginated(environment, WithTemplate(Document(Paragraph(1, Words(48), Narrow)), footer)).Value;

        pagination.BodyPasses.Should().Be(2);
        pagination.Pages.Should().HaveCount(12);
        pagination.Pages.Select(page => TextOf(page.Footer!.Fragment)).Should().AllBe("of 12", "lines are joined with a space here");
    }

    [Fact]
    public void A_test_algorithm_in_the_body_keeps_every_pass()
    {
        // An algorithm the engine does not ship may read the page count itself, so its body is laid out in every pass.
        var counting = 0;
        var flow = LayoutEnvironment.Create(TestFonts.Set).Algorithms[LayoutAlgorithmId.Flow];
        var environment = LayoutEnvironment.Create(TestFonts.Set).WithAlgorithm(
            LayoutAlgorithmId.Flow, (env, box, space, incoming) => { counting++; return flow.Layout(env, box, space, incoming); }, flow.Measure);
        var footer = new PageTemplate(null, new PageArea(Area(60, Line(61, Counter(62, PageCounter.PageCount))), 20.Pt()));

        var pagination = Paginator.Paginated(environment, WithTemplate(Document(Paragraph(1, Words(10), Narrow)), footer)).Value;

        pagination.BodyPasses.Should().Be(2);
        pagination.Pages.Select(page => TextOf(page.Footer!.Fragment)).Should().AllBe("2");
        counting.Should().BeGreaterThan(0);
    }

    private static int CurrentLine([System.Runtime.CompilerServices.CallerLineNumber] int line = 0) => line;

    private sealed record FlipToken(int Pages) : BreakToken;

    // The templates of the first, the last and the only page (PageStyle.LastPage, OnlyPage). Every header is 12 pt high, so
    // the body area is 68 pt: five lines a page.

    private static PageArea Header(int id, string text) => new(Area(id, Line(id + 1, Text(id + 2, text))), 12.Pt());

    private static StyledDocument WithAll(StyledDocument document, PageTemplate? first, PageTemplate? last, PageTemplate? only) =>
        document with { Page = document.Page with { Template = new PageTemplate(Header(50, "Every"), null), FirstPage = first, LastPage = last, OnlyPage = only } };

    private static readonly PageTemplate First = new(Header(60, "First"), null);
    private static readonly PageTemplate Last = new(Header(70, "Last"), null);
    private static readonly PageTemplate Only = new(Header(80, "Only"), null);

    [Theory]
    [InlineData(3, new[] { "Only" })]
    [InlineData(8, new[] { "First", "Last" })]
    [InlineData(13, new[] { "First", "Every", "Last" })]
    [InlineData(18, new[] { "First", "Every", "Every", "Last" })]
    public void Each_page_gets_the_template_of_its_place_in_the_document(int words, string[] headers)
    {
        var pages = Paginate(WithAll(Document(Paragraph(1, Words(words), Narrow)), First, Last, Only)).Value;

        pages.Select(page => TextOf(page.Header!.Fragment)).Should().Equal(headers);
        pages.Select(LinesIn).Sum().Should().Be(words);
        pages.Should().OnlyContain(page => page.Root.Offset.Y == 10 + 12, "every header takes 12 pt");
    }

    [Theory]
    [InlineData(3, true, false, false, new[] { "First" })]
    [InlineData(3, false, false, false, new[] { "Every" })]
    [InlineData(3, true, false, true, new[] { "First" })]
    [InlineData(8, true, false, true, new[] { "First", "Last" })]
    [InlineData(8, false, false, true, new[] { "Every", "Last" })]
    [InlineData(13, true, false, false, new[] { "First", "Every", "Every" })]
    [InlineData(13, false, true, true, new[] { "Every", "Every", "Last" })]
    public void A_template_that_is_not_set_falls_back_as_the_first_page_s_does(int words, bool first, bool only, bool last, string[] headers)
    {
        // Without OnlyPage a document of one page takes FirstPage, without both Template; without LastPage the last page
        // takes Template; OnlyPage and LastPage play no part on the pages they do not name.
        var pages = Paginate(WithAll(Document(Paragraph(1, Words(words), Narrow)), first ? First : null, last ? Last : null, only ? Only : null)).Value;

        pages.Select(page => TextOf(page.Header!.Fragment)).Should().Equal(headers);
    }

    [Fact]
    public void Template_for_a_page_knows_the_last_one()
    {
        var page = new PageStyle(200.Pt(), 100.Pt(), Edges.All(10.Pt())) { Template = PageTemplate.Empty, FirstPage = First, LastPage = Last, OnlyPage = Only };

        page.TemplateFor(1, isLastPage: true).Should().BeSameAs(Only);
        page.TemplateFor(1, isLastPage: false).Should().BeSameAs(First);
        page.TemplateFor(2, isLastPage: true).Should().BeSameAs(Last);
        page.TemplateFor(2, isLastPage: false).Should().BeSameAs(PageTemplate.Empty);
        page.TemplateFor(1).Should().BeSameAs(First, "the template of a page not known to be the last is as before");
        page.TemplateFor(5).Should().BeSameAs(PageTemplate.Empty);
        (page with { OnlyPage = null }).TemplateFor(1, isLastPage: true).Should().BeSameAs(First);
        (page with { OnlyPage = null, FirstPage = null }).TemplateFor(1, isLastPage: true).Should().BeSameAs(PageTemplate.Empty);
        (page with { LastPage = null }).TemplateFor(3, isLastPage: true).Should().BeSameAs(PageTemplate.Empty);
    }

    [Fact]
    public void A_page_count_in_the_last_page_s_footer_shows_the_real_count_and_lays_the_body_out_once()
    {
        var plain = new PageArea(Area(90, Line(91, Text(92, "Page"))), 20.Pt());
        var count = new PageArea(Area(95, Line(96, Text(97, "of "), Counter(98, PageCounter.PageCount))), 20.Pt());
        var document = Document(Paragraph(1, Words(13), Narrow));
        document = document with { Page = document.Page with { Template = new PageTemplate(null, plain), LastPage = new PageTemplate(null, count) } };

        var pagination = Paginator.Paginated(LayoutEnvironment.Create(TestFonts.Set), document).Value;

        pagination.Pages.Select(page => TextOf(page.Footer!.Fragment)).Should().Equal("Page", "Page", "of 3");
        pagination.BodyPasses.Should().Be(1, "the count shows only in a footer of fixed height");
    }

    /// <summary>Which page is the last is known only once its body is laid out, so the model check refuses a last-page or
    /// only-page template that could give that page another body height: an area of another height, an area where the
    /// other template has none, an area that takes the height of its content.</summary>
    [Theory]
    [InlineData("last-other-height")]
    [InlineData("last-missing")]
    [InlineData("last-measured")]
    [InlineData("template-measured")]
    [InlineData("both-measured")]
    [InlineData("only-other-height")]
    [InlineData("only-against-template")]
    [InlineData("only-against-first")]
    public void A_last_or_only_page_template_that_could_change_the_body_height_is_refused(string what)
    {
        var document = Document(Paragraph(1, "Body"));
        var page = document.Page with { Template = new PageTemplate(Header(50, "Every"), null) };
        page = what switch
        {
            "last-other-height" => page with { LastPage = new PageTemplate(Header(60, "Last") with { Height = 24.Pt() }, null) },
            "last-missing" => page with { LastPage = new PageTemplate(Header(60, "Last"), Header(70, "Foot")) },
            "last-measured" => page with { LastPage = new PageTemplate(Header(60, "Last") with { Height = null }, null) },
            "template-measured" => page with { Template = new PageTemplate(Header(50, "Every") with { Height = null }, null), LastPage = Last },
            "both-measured" => page with { Template = new PageTemplate(Header(50, "Every") with { Height = null }, null), LastPage = new PageTemplate(Header(60, "Last") with { Height = null }, null) },
            "only-other-height" => page with { FirstPage = First, OnlyPage = new PageTemplate(Header(80, "Only") with { Height = 13.Pt() }, null) },
            "only-against-first" => page with { FirstPage = new PageTemplate(Header(60, "First") with { Height = 20.Pt() }, null), OnlyPage = Only },
            _ => page with { OnlyPage = new PageTemplate(null, null) },
        };

        var error = Paginate(document with { Page = page }).Error;

        error.Code.Should().Be(DocumentErrorCodes.Input.Invalid.Length);
        error.Message.Should().Contain(what.StartsWith("only", StringComparison.Ordinal) ? "only-page" : "last-page");
        error.Message.Should().Contain(what.EndsWith("measured", StringComparison.Ordinal) ? "must each have a fixed height" : "they must be as high");
    }

    /// <summary>The only-page template stands in for the first page's: it must take the first page's heights, not those
    /// of the template of every page.</summary>
    [Fact]
    public void An_only_page_template_as_high_as_the_first_page_s_is_accepted_where_the_others_differ()
    {
        var first = new PageTemplate(Header(60, "First") with { Height = 20.Pt() }, null);
        var only = new PageTemplate(Header(80, "Only") with { Height = 20.Pt() }, null);

        var pages = Paginate(WithAll(Document(Paragraph(1, Words(3), Narrow)), first, null, only)).Value;

        pages.Select(page => TextOf(page.Header!.Fragment)).Should().Equal("Only");
        pages[0].Root.Offset.Y.Should().Be(10 + 20);
    }

    [Fact]
    public void A_last_page_template_of_the_same_heights_is_accepted_and_leaves_the_pages_as_they_are()
    {
        var body = Document(Paragraph(1, Words(13), Narrow));
        var without = Paginate(WithAll(body, null, null, null)).Value;
        var with = Paginate(WithAll(body, First, Last, Only)).Value;

        with.Select(page => page.Root).Should().Equal(without.Select(page => page.Root));
    }
}
