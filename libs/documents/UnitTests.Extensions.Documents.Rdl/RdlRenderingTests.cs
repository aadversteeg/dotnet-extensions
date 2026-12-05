using System.Globalization;
using System.Text;
using Ave.Extensions.Documents;
using Ave.Extensions.Documents.Core;
using Ave.Extensions.Documents.DocumentModel;
using Ave.Extensions.Documents.Fonts;
using Ave.Extensions.Documents.Layout;
using Ave.Extensions.Documents.PageModel;
using Ave.Extensions.Documents.Pdf;
using Ave.Extensions.Documents.Rdl;
using Ave.Extensions.Documents.Rdl.Boxes;
using Ave.Extensions.Documents.Rdl.Model;
using Ave.Extensions.Documents.Render.Pdf;
using Ave.Extensions.Documents.Render.Raster;
using Ave.Extensions.Documents.TestSupport;
using Ave.Extensions.ErrorPaths;

namespace UnitTests.Extensions.Documents.Rdl;

/// <summary>The box generation of a report (<see cref="RdlBoxGenerator"/>) and the entry points
/// (<see cref="RdlRendering"/>): what each turns into what, and what each refuses.</summary>
public class RdlRenderingTests
{
    private static readonly RdlRenderOptions Options = new() { Fonts = new FontSet([TestFonts.Regular, TestFonts.Bold]) };

    private static readonly PdfRenderOptions Pdf = new(new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero));

    /// <summary>A textbox of Lato with a value, 100 × 20 pt at a place, padding 2.</summary>
    private static string Textbox(string name, string value, double top = 0, double left = 0, string style = "", string run = "<FontFamily>Lato</FontFamily>", string more = "") =>
        $"<Textbox Name=\"{name}\"><CanGrow>true</CanGrow><Paragraphs><Paragraph><TextRuns><TextRun><Value>{value}</Value><Style>{run}</Style></TextRun></TextRuns><Style /></Paragraph></Paragraphs>" +
        string.Create(CultureInfo.InvariantCulture, $"<Top>{top}pt</Top><Left>{left}pt</Left><Height>20pt</Height><Width>100pt</Width>{more}<Style><PaddingLeft>2pt</PaddingLeft><PaddingRight>2pt</PaddingRight><PaddingTop>2pt</PaddingTop><PaddingBottom>2pt</PaddingBottom>{style}</Style></Textbox>");

    /// <summary>A report on a page of 300 × 200 pt with margins of 20 pt (a page area of 260 × 160), one dataset
    /// <c>Rows</c> with the field <c>Name</c>.</summary>
    private static RdlReport Report(string items, double height = 100, double width = 200, string page = "", string body = "", bool consume = true, string language = "", double pageHeight = 200)
    {
        var text = $"""
            <?xml version="1.0" encoding="utf-8"?>
            <Report xmlns="http://schemas.microsoft.com/sqlserver/reporting/2008/01/reportdefinition" xmlns:rd="http://schemas.microsoft.com/SQLServer/reporting/reportdesigner">
              <ConsumeContainerWhitespace>{(consume ? "true" : "false")}</ConsumeContainerWhitespace>{(language.Length > 0 ? $"<Language>{language}</Language>" : string.Empty)}
              <DataSources><DataSource Name="Local"><ConnectionProperties><DataProvider>System.Data.DataSet</DataProvider><ConnectString>/* Local Connection */</ConnectString></ConnectionProperties><rd:DataSourceID>00000000-0000-0000-0000-000000000001</rd:DataSourceID></DataSource></DataSources>
              <DataSets><DataSet Name="Rows"><Query><DataSourceName>Local</DataSourceName><CommandText>/* Local Query */</CommandText></Query><Fields><Field Name="Name"><DataField>Name</DataField><rd:TypeName>System.String</rd:TypeName></Field></Fields></DataSet></DataSets>
              <Body>
                <ReportItems>
            {items}
                </ReportItems>
                <Height>{height.ToString(CultureInfo.InvariantCulture)}pt</Height>
                <Style>{body}</Style>
              </Body>
              <Width>{width.ToString(CultureInfo.InvariantCulture)}pt</Width>
              <Page>
                {page}
                <PageHeight>{pageHeight.ToString(CultureInfo.InvariantCulture)}pt</PageHeight>
                <PageWidth>300pt</PageWidth>
                <LeftMargin>20pt</LeftMargin>
                <RightMargin>20pt</RightMargin>
                <TopMargin>20pt</TopMargin>
                <BottomMargin>20pt</BottomMargin>
              </Page>
            </Report>
            """;
        var report = RdlReport.Parse(text, "test.rdlc");
        report.IsSuccess.Should().BeTrue(report.IsFailure ? report.Error.ToString() : string.Empty);
        return report.Value;
    }

    private static RdlData Rows(params string?[] names) => new()
    {
        DataSets = [new RdlDataSet("Rows", ["Name"], [.. names.Select(name => (ValueList<RdlValue>)[name])])],
    };

    private static List<Error> Parts(Error error) => [.. error.Parts()];

    private static string Metadata(Error error, string key) => error.Metadata is { } metadata && metadata.TryGetValue(key, out var value) ? value.ToString()! : string.Empty;

    [Fact]
    public void A_report_becomes_pages_a_PDF_and_PNG_files()
    {
        var report = Report(Textbox("Hello", "Hello"));
        var pages = RdlRendering.ToPages(report, Rows(), Options);
        pages.IsSuccess.Should().BeTrue(pages.IsFailure ? pages.Error.ToString() : string.Empty);
        PrintedPages.Engine(pages.Value.Output).PageTexts.Should().Equal("Hello");
        pages.Value.Diagnostics.Should().BeEmpty();

        var pdf = RdlRendering.ToPdf(report, Rows(), Options, Pdf);
        Encoding.ASCII.GetString([.. pdf.Value.Output.Take(5)]).Should().Be("%PDF-");
        PdfReadBack.Differences(pages.Value.Output, pdf.Value.Output).Should().BeEmpty();
        PdfReadBack.Text(pdf.Value.Output).Should().Equal("Hello");
        RdlRendering.ToPng(report, Rows(), Options, 1, new RasterOptions(72)).Value.Output.Take(4).Should().Equal(0x89, (byte)'P', (byte)'N', (byte)'G');
        RdlRendering.ToPngPages(report, Rows(), Options, new RasterOptions(72)).Value.Output.Should().ContainSingle();
        RdlRendering.ToImages(report, Rows(), Options, new RasterOptions(72)).Value.Output.Single().Width.Should().Be(300);
    }

    /// <summary>The body's fill and border lie on the page area, whatever the body's own size; the items' boxes are where
    /// the definition puts them, from the top left of the page area.</summary>
    [Fact]
    public void The_body_fills_the_page_area_and_an_item_lies_at_its_place()
    {
        var report = Report(Textbox("A", "A", 10, 30, "<BackgroundColor>#E0E0A0</BackgroundColor>"), body: "<BackgroundColor>#F0E0C0</BackgroundColor>");
        var page = RdlRendering.ToPages(report, Rows(), Options).Value.Output.Pages.Single();
        var fills = page.Items.OfType<Ave.Extensions.Documents.PageModel.FillRectangle>().ToList();
        fills[0].Color.Should().Be(new Color(0xf0, 0xe0, 0xc0));
        fills[0].Area.Should().Be(new Rect(new Point(20, 20), new Size(260, 160)));
        fills[1].Area.Should().Be(new Rect(new Point(50, 30), new Size(100, 20)));
    }

    [Fact]
    public void Every_entry_returns_the_diagnostics_of_the_box_generation()
    {
        var report = Report(Textbox("A", "=First(Fields!Name.Value)", style: "<BackgroundColor>=First(Fields!Name.Value)</BackgroundColor>"));
        var pages = RdlRendering.ToPages(report, Rows("nocolour"), Options);
        var diagnostic = pages.Value.Diagnostics.Should().ContainSingle().Subject;
        diagnostic.Code.Should().Be(RdlErrorCodes.Invalid.Value);
        Metadata(diagnostic, ErrorMetadataKeys.Value).Should().Be("A");
        RdlRendering.ToPdf(report, Rows("nocolour"), Options, Pdf).Value.Diagnostics.Should().Equal(pages.Value.Diagnostics);
        RdlRendering.ToPng(report, Rows("nocolour"), Options, 1, new RasterOptions(72)).Value.Diagnostics.Should().Equal(pages.Value.Diagnostics);
        RdlRendering.ToPngPages(report, Rows("nocolour"), Options, new RasterOptions(72)).Value.Diagnostics.Should().Equal(pages.Value.Diagnostics);
        RdlRendering.ToImages(report, Rows("nocolour"), Options, new RasterOptions(72)).Value.Diagnostics.Should().Equal(pages.Value.Diagnostics);
    }

    [Fact]
    public void A_field_the_data_lacks_is_a_diagnostic()
    {
        var report = Report(Textbox("A", "=First(Fields!Name.Value)"));
        var data = new RdlData { DataSets = [new RdlDataSet("Rows", ["Other"], [["x"]])] };
        var boxes = RdlBoxGenerator.Generate(report, data, new RdlBoxOptions { Fonts = Options.Fonts });
        boxes.Value.Diagnostics.Should().ContainSingle().Which.Code.Should().Be(RdlErrorCodes.Data.Field);
    }

    /// <summary>Where the reference prints <c>#Error</c>, the generation fails: every failing box as its own part, with its
    /// name, its place in the definition and the reason.</summary>
    [Fact]
    public void A_failing_value_expression_is_an_error_for_every_failing_box()
    {
        var report = Report(Textbox("First", "=First(Fields!Name.Value) * 2") + "\n" + Textbox("Second", "=1 + First(Fields!Name.Value)", top: 30) + "\n" + Textbox("Fine", "fine", top: 60));
        var error = RdlBoxGenerator.Generate(report, Rows("abc"), new RdlBoxOptions { Fonts = Options.Fonts }).Error;
        var parts = Parts(error);
        parts.Select(part => part.Code).Should().OnlyContain(code => code == RdlErrorCodes.Data.Expression);
        parts.Select(part => Metadata(part, ErrorMetadataKeys.Value)).Should().Equal("First", "Second");
        parts.Select(part => Metadata(part, ErrorMetadataKeys.SourceLine)).Should().OnlyContain(line => line.Length > 0);
        parts.Should().OnlyContain(part => part.Message.Contains("#Error", StringComparison.Ordinal));
        RdlRendering.ToPages(report, Rows("abc"), Options).Error.Parts().Should().HaveCount(2);
    }

    /// <summary>A run that names no family is Arial, which must be in the fonts as every other family; a face the fonts
    /// do not have is refused, once per family, weight and style, at the first run that needs it.</summary>
    [Fact]
    public void A_family_or_face_the_fonts_do_not_have_is_refused_without_substitution()
    {
        var report = Report(Textbox("Plain", "x", run: string.Empty) + "\n" + Textbox("Italic", "y", top: 30, run: "<FontFamily>Lato</FontFamily><FontStyle>Italic</FontStyle>")
            + "\n" + Textbox("Again", "z", top: 60, run: "<FontFamily>Lato</FontFamily><FontStyle>Italic</FontStyle>"));
        var parts = Parts(RdlBoxGenerator.Generate(report, Rows(), new RdlBoxOptions { Fonts = Options.Fonts }).Error);
        parts.Select(part => part.Code).Should().OnlyContain(code => code == FontErrorCodes.NotFound);
        parts.Select(part => Metadata(part, ErrorMetadataKeys.FontName)).Should().Equal(RdlBoxTranslation.DefaultFamily, "Lato");
        parts.Should().OnlyContain(part => Metadata(part, ErrorMetadataKeys.SourceFile) == "test.rdlc");
        RdlBoxGenerator.Generate(report, Rows(), new RdlBoxOptions { Fonts = new FontSet([TestFonts.Regular, TestFonts.Italic]) }).Error.Parts()
            .Should().ContainSingle().Which.Message.Should().Contain("Arial");
    }

    /// <summary>A page header or footer of the given height, its two settings (absent when null), its fill, one textbox.</summary>
    private static string Section(string element, double height, bool? first, bool? last, string fill = "#C0C0C0", string name = "") =>
        $"<{element}><Height>{height.ToString(System.Globalization.CultureInfo.InvariantCulture)}pt</Height>"
        + (first is { } f ? $"<PrintOnFirstPage>{(f ? "true" : "false")}</PrintOnFirstPage>" : string.Empty)
        + (last is { } l ? $"<PrintOnLastPage>{(l ? "true" : "false")}</PrintOnLastPage>" : string.Empty)
        + $"<ReportItems>{Textbox(name.Length > 0 ? name : element + "Text", "t")}</ReportItems><Style><BackgroundColor>{fill}</BackgroundColor></Style></{element}>";

    private static StyledDocument DocumentOf(RdlReport report) =>
        RdlBoxGenerator.Generate(report, Rows(), new RdlBoxOptions { Fonts = Options.Fonts }).Value.Document;

    private static bool Prints(PageArea? area) => area is { Content.Children.Count: > 0 };

    /// <summary>The reference's "Page header and footer": on the pages between both print (Template); on the first page of a
    /// longer report each by its own PrintOnFirstPage, on the last by its own PrintOnLastPage; on a report of one page the
    /// header by PrintOnFirstPage and the footer by PrintOnLastPage; where one does not print its area stays, empty, at its
    /// height; an absent setting counts as false.</summary>
    [Theory]
    [InlineData(true, false, false, true)]
    [InlineData(false, true, true, false)]
    [InlineData(false, false, false, false)]
    [InlineData(true, true, true, true)]
    [InlineData(null, null, null, null)]
    public void The_print_settings_of_header_and_footer_give_the_four_page_templates(bool? headerFirst, bool? headerLast, bool? footerFirst, bool? footerLast)
    {
        var page = DocumentOf(Report(Textbox("A", "a"), page: Section("PageHeader", 30, headerFirst, headerLast) + Section("PageFooter", 25, footerFirst, footerLast, "#909090"))).Page;

        (Prints(page.Template.Header), Prints(page.Template.Footer)).Should().Be((true, true));
        (Prints(page.FirstPage!.Header), Prints(page.FirstPage.Footer)).Should().Be((headerFirst == true, footerFirst == true));
        (Prints(page.LastPage!.Header), Prints(page.LastPage.Footer)).Should().Be((headerLast == true, footerLast == true));
        (Prints(page.OnlyPage!.Header), Prints(page.OnlyPage.Footer)).Should().Be((headerFirst == true, footerLast == true));
        new[] { page.Template, page.FirstPage, page.LastPage, page.OnlyPage }.Should().OnlyContain(template => template.Header!.Height == 30.Pt() && template.Footer!.Height == 25.Pt());
    }

    [Fact]
    public void A_report_without_header_and_footer_keeps_one_template()
    {
        var page = DocumentOf(Report(Textbox("A", "a"))).Page;

        page.Template.Should().Be(PageTemplate.Empty);
        (page.FirstPage, page.LastPage, page.OnlyPage).Should().Be(((PageTemplate?)null, (PageTemplate?)null, (PageTemplate?)null));
    }

    [Fact]
    public void A_header_alone_gives_templates_without_a_footer()
    {
        var page = DocumentOf(Report(Textbox("A", "a"), page: Section("PageHeader", 30, true, false))).Page;

        new[] { page.Template, page.FirstPage!, page.LastPage!, page.OnlyPage! }.Should().OnlyContain(template => template.Footer == null && template.Header!.Height == 30.Pt());
        Prints(page.LastPage!.Header).Should().BeFalse();
    }

    /// <summary><c>page-hf-split-3</c> rendered: the header on page 1 and 2, the footer on pages 2 and 3, the body area 50 to
    /// 155 on every page.</summary>
    [Fact]
    public void A_report_of_three_pages_prints_header_and_footer_by_their_settings()
    {
        var report = Report(Textbox("A", "a") + Textbox("B", "b", top: 230), height: 260, page: Section("PageHeader", 30, true, false) + Section("PageFooter", 25, false, true, "#909090"));
        var pages = RdlRendering.ToPages(report, Rows(), Options).Value.Output.Pages;

        pages.Should().HaveCount(3);
        pages.Select(page => page.Items.OfType<FillRectangle>().Count(fill => fill.Color == new Color(0xC0, 0xC0, 0xC0))).Should().Equal(1, 1, 0);
        pages.Select(page => page.Items.OfType<FillRectangle>().Count(fill => fill.Color == new Color(0x90, 0x90, 0x90))).Should().Equal(0, 1, 1);
        pages.Should().OnlyContain(page => page.Items.OfType<ClipStart>().First().Area == new Rect(new Point(20, 50), new Size(260, 105)));
    }

    [Fact]
    public void A_header_whose_background_is_an_expression_is_refused()
    {
        var section = "<PageHeader><Height>30pt</Height><Style><BackgroundColor>=\"Red\"</BackgroundColor></Style></PageHeader>";
        var parts = Parts(RdlBoxGenerator.Generate(Report(Textbox("A", "a"), page: section), Rows(), new RdlBoxOptions { Fonts = Options.Fonts }).Error);

        parts.Should().ContainSingle().Which.Code.Should().Be(RdlErrorCodes.Unsupported.Layout);
        Metadata(parts[0], ErrorMetadataKeys.Value).Should().Be("PageHeader");
    }

    [Fact]
    public void A_wide_body_is_refused_beside_a_page_header_and_footer_and_a_subreport()
    {
        const string section = "<Height>30pt</Height><ReportItems><Textbox Name=\"{0}\"><Paragraphs><Paragraph><TextRuns><TextRun><Value>h</Value><Style><FontFamily>Lato</FontFamily></Style></TextRun></TextRuns></Paragraph></Paragraphs><Height>20pt</Height><Width>50pt</Width></Textbox></ReportItems>";
        var report = Report(
            Textbox("A", "a") + "<Subreport Name=\"Sub\"><ReportName>Other</ReportName><Top>30pt</Top><Height>20pt</Height><Width>50pt</Width></Subreport>",
            width: 261,
            page: $"<PageHeader>{string.Format(System.Globalization.CultureInfo.InvariantCulture, section, "H")}</PageHeader><PageFooter>{string.Format(System.Globalization.CultureInfo.InvariantCulture, section, "F")}</PageFooter>");
        var data = Rows() with { Subreports = [new RdlSubreport("Other", Report(Textbox("I", "i")), [new RdlDataSet("Rows", ["Name"], [["n"]])])] };
        var parts = Parts(RdlBoxGenerator.Generate(report, data, new RdlBoxOptions { Fonts = Options.Fonts }).Error);
        parts.Select(part => part.Code).Should().OnlyContain(code => code == RdlErrorCodes.Unsupported.Layout);
        parts.Select(part => Metadata(part, ErrorMetadataKeys.Value)).Should().BeEquivalentTo("Width");
        parts.Should().OnlyContain(part => Metadata(part, ErrorMetadataKeys.SourceLine).Length > 0);
    }

    /// <summary>Content that needs a second page prints on as many pages as the body needs (the reference's "The page and
    /// the body"): a body higher than the page area, an item below it, growth past it; content that ends on the page
    /// area's bottom prints on one page.</summary>
    [Fact]
    public void Content_that_needs_a_second_page_prints_on_it()
    {
        int Pages(RdlReport report) => RdlRendering.ToPages(report, Rows(), Options).Value.Output.Pages.Count;
        Pages(Report(Textbox("A", "a"), height: 161)).Should().Be(2);
        Pages(Report(Textbox("Low", "a", top: 141))).Should().Be(2);
        Pages(Report(Textbox("Low", "a", top: 140), height: 160)).Should().Be(1);

        var lines = string.Join("&#10;", Enumerable.Range(1, 15).Select(line => $"line {line}"));
        Pages(Report(Textbox("Grows", lines, top: 100))).Should().Be(2);
    }

    [Fact]
    public void The_page_limit_names_the_option_of_the_render_call()
    {
        var error = RdlRendering.ToPages(Report(Textbox("A", "a")), Rows(), Options with { MaxPages = 0 }).Error;
        error.Code.Should().Be(LayoutErrorCodes.InvalidOptions);
        error.Message.Should().Contain("RdlRenderOptions.MaxPages");
    }

    /// <summary>The text rules of the reference's values: a line feed and a carriage return with line feed start a new
    /// line, a lone carriage return is nothing, a tab is one space; spaces stay.</summary>
    [Theory]
    [InlineData("a\r\nb", "a\nb")]
    [InlineData("a\nb", "a\nb")]
    [InlineData("a\rb", "ab")]
    [InlineData("a\tb", "a b")]
    [InlineData("  a  b ", "  a  b ")]
    [InlineData("a\r\n\r\nb\r", "a\n\nb")]
    public void A_value_is_laid_out_by_the_reference_s_line_and_space_rules(string value, string text) =>
        RdlBoxTranslation.Text(value).Should().Be(text);

    private static IEnumerable<TextRun> Runs(IEnumerable<Node> nodes) =>
        nodes.SelectMany(node => node switch
        {
            TextRun run => [run],
            InlineGroup group => Runs(group.Children),
            _ => [],
        });

    private static IEnumerable<Box> Boxes(Box box)
    {
        yield return box;
        foreach (var child in box.Children.OfType<Box>().SelectMany(Boxes))
        {
            yield return child;
        }
    }

    private static StyledDocument Document(string items) =>
        RdlBoxGenerator.Generate(Report(items), Rows("x"), new RdlBoxOptions { Fonts = Options.Fonts }).Value.Document;

    /// <summary><c>TextAlign</c> absent: a number is right-aligned and a string left-aligned (<c>t4-box</c>); set, as it says.</summary>
    [Fact]
    public void An_absent_alignment_puts_a_number_right_and_a_string_left()
    {
        var document = Document(Textbox("Number", "=42") + Textbox("Text", "42", top: 30) + Textbox("Centred", "=42", top: 60, more: string.Empty).Replace("<Style /></Paragraph>", "<Style><TextAlign>Center</TextAlign></Style></Paragraph>", StringComparison.Ordinal));
        var paragraphs = Boxes(document.Root).Where(box => box.Layout == LayoutAlgorithmId.Inline).Select(box => box.Style.TextAlign).ToList();
        paragraphs.Should().Equal(TextAlign.Right, TextAlign.Left, TextAlign.Center);
        Boxes(document.Root).Where(box => box.Layout == LayoutAlgorithmId.Inline).Should().OnlyContain(box => box.Style.Text!.WhiteSpaceCollapse == WhiteSpaceCollapse.Preserve);
    }

    /// <summary>The front-end asks for ReportViewer's text rules and line ends (README of the reference, "What the reference
    /// does") and keeps every other policy at its default; every run, also one in a span of its own language, cuts a word
    /// wider than its box.</summary>
    [Fact]
    public void The_document_asks_for_ReportViewer_s_text_rules()
    {
        var document = Document(Textbox("Text", "Text") + Textbox("Two", "Two", top: 30, run: "<FontFamily>Lato</FontFamily><Language>nl-NL</Language>"));
        var profile = document.Profile;
        var runs = Boxes(document.Root).Where(box => box.Layout == LayoutAlgorithmId.Inline).SelectMany(box => Runs(box.Children)).ToList();
        runs.Should().HaveCount(2).And.OnlyContain(run => run.Style.OverflowWrap == OverflowWrap.Anywhere);

        profile.Should().Be(LayoutProfile.Default with
        {
            FontMetricRounding = FontMetricRounding.WindowsThousandthInches,
            LengthRounding = LengthRounding.ThousandthInches,
            TextAdvances = TextAdvances.MeasuredKernedDrawnPlain,
            TextClip = TextClip.ContentBox,
            LineBreakRules = LineBreakRules.ReportViewer,
            GrowthDrift = GrowthDrift.TenThousandthMillimetre,
            PlacedOverflow = PlacedOverflow.SheetCutIntoPages,
            PageEndLines = PageEndLines.MovedPastHalfThousandthInch,
            BodyClip = BodyClip.BodyArea,
            PageAreaOverflow = PageAreaOverflow.CutAtAreaEdge,
            PageAreaPaintOrder = PageAreaPaintOrder.BodyFooterHeader,
        });
    }

    /// <summary>The two kinds of hiding, <c>CanGrow</c>, <c>ZIndex</c> and the padding reach the placement; a textbox hidden
    /// by an expression takes no height and no width.</summary>
    [Fact]
    public void Hiding_growth_order_and_padding_reach_the_placement()
    {
        var document = Document(
            Textbox("Constant", "a", more: "<ZIndex>3</ZIndex><Visibility><Hidden>true</Hidden></Visibility>")
            + Textbox("Expression", "b", top: 30, more: "<Visibility><Hidden>=True</Hidden></Visibility>")
            + Textbox("Shown", "c", top: 60, more: "<Visibility><Hidden>=False</Hidden></Visibility>").Replace("<CanGrow>true</CanGrow>", string.Empty, StringComparison.Ordinal));
        var placed = Boxes(document.Root).Where(box => box.Style.Placement is { Height.Points: 20 }).Select(box => box.Style).ToList();
        placed.Select(style => style.Placement!.Hiding).Should().Equal(PlacedHiding.KeepsBox, PlacedHiding.NoHeight, PlacedHiding.Shown);
        placed.Select(style => style.Placement!.Width.Points).Should().Equal([100, 0, 100], "a textbox hidden by an expression is a box of no width at its left (layout-rect-hidden-right)");
        placed.Select(style => style.Placement!.Order).Should().Equal(2, 0, 1);
        placed[2].Placement!.Grows.Should().BeFalse();
        placed[2].Padding.Should().Be(Edges.All(2.Pt()));
        placed[2].BorderPlacement.Should().Be(BorderPlacement.CentredCutByContainer);
    }

    /// <summary>A side takes its style, colour and width from its own element first, the rest from <c>Border</c>.</summary>
    [Fact]
    public void A_border_side_takes_what_it_says_and_the_rest_from_the_border()
    {
        var document = Document(Textbox("A", "a", style: "<Border><Style>Solid</Style><Color>Green</Color></Border><BottomBorder><Color>Red</Color><Width>2pt</Width></BottomBorder><LeftBorder><Style>None</Style></LeftBorder>"));
        var border = Boxes(document.Root).Single(box => box.Style.Placement is { Width.Points: 100 }).Style.Border;
        border.Top.Should().Be(new BorderSide(1.Pt(), new Color(0, 0x80, 0)));
        border.Bottom.Should().Be(new BorderSide(2.Pt(), new Color(0xff, 0, 0)));
        border.Left.IsVisible.Should().BeFalse();
    }

    /// <summary>A list's cell holds a placed box without a placement, which holds the rectangle at the cell's designed
    /// size, growing by <c>ConsumeContainerWhitespace</c>; a cell spans its <c>ColSpan</c>.</summary>
    [Theory]
    [InlineData(true, PlacedGrowth.FillsFreeSpace)]
    [InlineData(false, PlacedGrowth.GrowsWithChildren)]
    public void A_list_cell_holds_its_rectangle_as_a_placed_child_and_a_cell_spans_its_columns(bool consume, PlacedGrowth growth)
    {
        const string list = "<Tablix Name=\"List\"><TablixBody><TablixColumns><TablixColumn><Width>120pt</Width></TablixColumn><TablixColumn><Width>80pt</Width></TablixColumn></TablixColumns><TablixRows>"
            + "<TablixRow><Height>20pt</Height><TablixCells><TablixCell><CellContents>{0}<ColSpan>2</ColSpan></CellContents></TablixCell><TablixCell /></TablixCells></TablixRow>"
            + "<TablixRow><Height>60pt</Height><TablixCells><TablixCell><CellContents><Rectangle Name=\"Block\"><ReportItems>{1}</ReportItems><Style /></Rectangle><ColSpan>2</ColSpan></CellContents></TablixCell><TablixCell /></TablixCells></TablixRow>"
            + "</TablixRows></TablixBody><TablixColumnHierarchy><TablixMembers><TablixMember /><TablixMember /></TablixMembers></TablixColumnHierarchy>"
            + "<TablixRowHierarchy><TablixMembers><TablixMember /><TablixMember><Group Name=\"Details\" /></TablixMember></TablixMembers></TablixRowHierarchy>"
            + "<DataSetName>Rows</DataSetName><Top>0pt</Top><Left>0pt</Left><Height>80pt</Height><Width>200pt</Width><Style /></Tablix>";
        var header = Textbox("Head", "h").Replace("<Top>0pt</Top><Left>0pt</Left><Height>20pt</Height><Width>100pt</Width>", string.Empty, StringComparison.Ordinal);
        var items = string.Format(System.Globalization.CultureInfo.InvariantCulture, list, header, Textbox("Inner", "=First(Fields!Name.Value)", top: 5, left: 5));
        var boxes = RdlBoxGenerator.Generate(Report(items, consume: consume), Rows("x"), new RdlBoxOptions { Fonts = Options.Fonts });
        boxes.IsSuccess.Should().BeTrue(boxes.IsFailure ? boxes.Error.ToString() : string.Empty);
        var all = Boxes(boxes.Value.Document.Root).ToList();
        all.Where(box => box.Role == SemanticRole.TableCell).Select(box => box.Style.Span.Columns).Should().Equal(2, 2);
        var block = all.Single(box => box.Layout == LayoutAlgorithmId.Placed && box.Style.Placement is { Height.Points: 60 });
        block.Style.Placement!.Width.Points.Should().Be(200);
        block.Style.PlacedGrowth.Should().Be(growth);
        all.Single(box => box.Children.Contains(block)).Style.Placement.Should().BeNull();
    }

    /// <summary>An image is drawn in its box less its padding: the image node is as wide and high as that (the images of
    /// <c>image-sizing</c>, with and without padding).</summary>
    [Fact]
    public void An_image_lies_in_its_box_less_its_padding()
    {
        var text = System.IO.File.ReadAllText(System.IO.Path.Combine(ReferenceCaseTests.CasesFolder, "image-sizing.rdlc"));
        var parsed = RdlReport.Parse(text, "image-sizing.rdlc").Value;
        var document = RdlBoxGenerator.Generate(parsed, new RdlData(), new RdlBoxOptions { Fonts = Options.Fonts }).Value.Document;
        var images = Boxes(document.Root).Where(box => box.Layout == LayoutAlgorithmId.Image).ToList();
        images.Should().NotBeEmpty();
        foreach (var box in images)
        {
            var node = box.Children.OfType<ImageNode>().Single();
            var placement = box.Style.Placement!;
            node.Width!.Value.Points.Should().Be(placement.Width.Points - box.Style.Padding.Left.Points - box.Style.Padding.Right.Points);
            node.Height!.Value.Points.Should().Be(placement.Height.Points - box.Style.Padding.Top.Points - box.Style.Padding.Bottom.Points);
        }

        images.Should().Contain(box => box.Style.Padding.Left.Points > 0);

        // Fit stretches the picture to that size, FitProportional keeps its proportions (README, Images).
        var fits = System.Text.RegularExpressions.Regex.Matches(text, "<Sizing>(Fit|FitProportional)</Sizing>").Select(match => match.Groups[1].Value).ToList();
        images.Select(box => box.Children.OfType<ImageNode>().Single().Fit).Should().Equal(fits.Select(fit => fit == "Fit" ? ImageFit.Stretch : ImageFit.Proportional));
        fits.Should().Contain("Fit").And.Contain("FitProportional");
    }

    /// <summary>The caller's title, author and language reach the document (<see cref="RdlRenderOptions.Metadata"/>), so a
    /// PDF/UA document can be written from a report; without them the PDF/UA rules refuse it for its missing title, as
    /// they refuse any document without one. The report's own language stays where the caller gives none.</summary>
    [Fact]
    public void The_metadata_of_the_options_reaches_the_document_so_a_PDF_UA_file_can_be_written()
    {
        var report = Report(Textbox("Hello", "Hello"));
        var tagged = Pdf with { Profile = PdfProfile.PdfA3a.AndPdfUa1() };
        var options = Options with { Metadata = new DocumentMetadata("Report title", "Report author") { Language = "en-US" } };

        var pages = RdlRendering.ToPages(report, Rows(), options).Value.Output;
        (pages.Metadata.Title, pages.Metadata.Author, pages.Metadata.Language).Should().Be(("Report title", "Report author", "en-US"));
        var pdf = RdlRendering.ToPdf(report, Rows(), options, tagged);
        pdf.IsSuccess.Should().BeTrue(pdf.IsFailure ? pdf.Error.ToString() : string.Empty);
        Encoding.Latin1.GetString([.. pdf.Value.Output]).Should().Contain("/Title (Report title)").And.Contain("/Author (Report author)").And.Contain("/Lang (en-US)");
        using (var read = UglyToad.PdfPig.PdfDocument.Open(pdf.Value.Output.ToArray()))
        {
            (read.Information.Title, read.Information.Author).Should().Be(("Report title", "Report author"));
            read.TryGetXmpMetadata(out var xmp).Should().BeTrue();
            var xml = xmp!.GetXDocument();
            var dc = System.Xml.Linq.XNamespace.Get("http://purl.org/dc/elements/1.1/");
            var rdf = System.Xml.Linq.XNamespace.Get("http://www.w3.org/1999/02/22-rdf-syntax-ns#");
            var pdfua = System.Xml.Linq.XNamespace.Get("http://www.aiim.org/pdfua/ns/id/");
            xml.Descendants(dc + "title").Single().Descendants(rdf + "li").Select(li => li.Value).Should().Equal("Report title");
            xml.Descendants(dc + "creator").Single().Descendants(rdf + "li").Select(li => li.Value).Should().Equal("Report author");
            xml.Descendants(dc + "language").Single().Descendants(rdf + "li").Select(li => li.Value).Should().Equal("en-US");
            PdfUaPart(xml, pdfua).Should().Be("1");
        }

        Parts(RdlRendering.ToPdf(report, Rows(), Options, tagged).Error).Select(error => error.Code).Should().Contain(PdfRenderErrorCodes.Conformance.PdfUa1.MissingTitle);
        RdlRendering.ToPages(report, Rows(), Options).Value.Output.Metadata.Should().Be(new DocumentMetadata(null, null));

        var dutch = Report(Textbox("Hello", "Hello"), language: "nl-NL");
        RdlRendering.ToPages(dutch, Rows(), Options with { Metadata = new DocumentMetadata("Titel", null) }).Value.Output.Metadata.Language.Should().Be("nl-NL");
        RdlRendering.ToPages(dutch, Rows(), options).Value.Output.Metadata.Language.Should().Be("en-US");
        RdlRendering.ToPdf(dutch, Rows(), Options with { Metadata = new DocumentMetadata("Titel", null) }, tagged).IsSuccess.Should().BeTrue();
    }

    /// <summary>The PDF/UA part the XMP metadata declares (<c>pdfuaid:part</c>), as an element or an attribute.</summary>
    private static string? PdfUaPart(System.Xml.Linq.XDocument xml, System.Xml.Linq.XNamespace pdfua) =>
        xml.Descendants(pdfua + "part").Select(part => part.Value).FirstOrDefault()
        ?? xml.Descendants().Select(element => element.Attribute(pdfua + "part")?.Value).FirstOrDefault(value => value is not null);

    /// <summary>A report of text with a title and a language from the options, written tagged: veraPDF passes PDF/A-3a and
    /// PDF/UA-1.</summary>
    [DockerTheory]
    [Trait("Category", "Reference")]
    [InlineData("3a")]
    [InlineData("ua1")]
    public void A_report_with_the_metadata_of_the_options_passes_veraPDF(string flavour)
    {
        var options = Options with { Metadata = new DocumentMetadata("Report title", "Report author") { Language = "en-US" } };
        var pdf = RdlRendering.ToPdf(Report(Textbox("Hello", "Hello")), Rows(), options, Pdf with { Profile = PdfProfile.PdfA3a.AndPdfUa1() });
        var folder = System.IO.Directory.CreateTempSubdirectory("ave-extensions-documents-rdl-metadata-").FullName;
        try
        {
            System.IO.File.WriteAllBytes(System.IO.Path.Combine(folder, "report.pdf"), [.. pdf.Value.Output]);

            var results = VeraPdf.Validate(folder, flavour);

            results.Should().ContainSingle().Which.IsCompliant.Should().BeTrue(VeraPdf.Describe(results));
        }
        finally
        {
            System.IO.Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>A LIMIT: the front-end gives an image no alternative text, so a report with an image in its body is refused
    /// by the PDF/UA rules, with a title and a language too (<c>image-sizing</c>: every image in the body, one refusal per
    /// image).</summary>
    [Fact]
    public void A_report_with_an_image_in_its_body_cannot_be_written_as_PDF_UA_as_its_images_have_no_alternative_text()
    {
        var text = System.IO.File.ReadAllText(System.IO.Path.Combine(ReferenceCaseTests.CasesFolder, "image-sizing.rdlc"));
        var report = RdlReport.Parse(text, "image-sizing.rdlc").Value;
        var options = Options with { Metadata = new DocumentMetadata("Images", null) { Language = "en-US" } };

        var refused = RdlRendering.ToPdf(report, new RdlData(), options, Pdf with { Profile = PdfProfile.PdfA3a.AndPdfUa1() });

        refused.IsFailure.Should().BeTrue();
        var codes = Parts(refused.Error).Select(error => error.Code).ToList();
        codes.Should().NotBeEmpty().And.OnlyContain(code => code == PdfRenderErrorCodes.Conformance.PdfUa1.FigureWithoutAlternativeText);
        codes.Should().HaveCount(System.Text.RegularExpressions.Regex.Matches(text, "<Image ").Count);
        RdlRendering.ToPdf(report, new RdlData(), options, Pdf).IsSuccess.Should().BeTrue("an untagged PDF needs no alternative text");
    }

    /// <summary>The caller's language is a language tag, checked as the other front-ends check it, also for a PDF that is not
    /// tagged; the report's own language is checked by the reader.</summary>
    [Theory]
    [InlineData("not a tag!")]
    [InlineData("")]
    [InlineData("en_US")]
    public void A_language_in_the_options_that_is_not_a_language_tag_is_refused(string language)
    {
        var options = Options with { Metadata = new DocumentMetadata("Title", null) { Language = language } };
        var report = Report(Textbox("Hello", "Hello"));

        var refused = RdlRendering.ToPdf(report, Rows(), options, Pdf);

        refused.Error.Code.Should().Be(DocumentErrorCodes.Input.Invalid.Language);
        Metadata(refused.Error, ErrorMetadataKeys.Value).Should().Be(language);
        refused.Error.Message.Should().Contain("RdlRenderOptions.Metadata");
        RdlRendering.ToPages(report, Rows(), options).Error.Code.Should().Be(DocumentErrorCodes.Input.Invalid.Language);
        RdlRendering.ToPdf(report, Rows(), options with { Metadata = options.Metadata with { Language = "nl-NL" } }, Pdf).IsSuccess.Should().BeTrue();
    }

    /// <summary>A run's colour, weight, style and language reach its text: the language on a span group where it differs
    /// from the paragraph's, which takes the textbox's.</summary>
    [Fact]
    public void A_run_s_colour_weight_style_and_language_reach_its_text()
    {
        var fonts = new FontSet([TestFonts.Regular, TestFonts.Bold, TestFonts.Italic]);
        var report = Report(
            Textbox("Red", "r", run: "<FontFamily>Lato</FontFamily><FontWeight>Bold</FontWeight><Color>Red</Color>")
            + Textbox("Slanted", "s", top: 30, run: "<FontFamily>Lato</FontFamily><FontStyle>Italic</FontStyle><Language>nl-NL</Language>", style: "<Language>en-US</Language>"));
        var document = RdlBoxGenerator.Generate(report, Rows(), new RdlBoxOptions { Fonts = fonts }).Value.Document;
        var paragraphs = Boxes(document.Root).Where(box => box.Layout == LayoutAlgorithmId.Inline).ToList();
        var red = paragraphs[0].Children.OfType<TextRun>().Single().Style;
        red.Color.Should().Be(new Color(0xff, 0, 0));
        red.FontWeight.Should().Be(FontWeight.Bold);
        red.FontStyle.Should().Be(FontStyle.Normal);
        paragraphs[1].Language.Should().Be("en-US");
        var group = paragraphs[1].Children.OfType<InlineGroup>().Single();
        group.Language.Should().Be("nl-NL");
        group.Role.Should().Be(SemanticRole.Span);
        var slanted = group.Children.OfType<TextRun>().Single().Style;
        (slanted.FontStyle, slanted.FontWeight, slanted.Color).Should().Be((FontStyle.Italic, FontWeight.Regular, Color.Black));
    }

    private static string Table(string height = "20pt") =>
        "<Tablix Name=\"Long\"><TablixBody><TablixColumns><TablixColumn><Width>120pt</Width></TablixColumn></TablixColumns><TablixRows>"
        + $"<TablixRow><Height>{height}</Height><TablixCells><TablixCell><CellContents>{Textbox("Cell", "=Fields!Name.Value").Replace("<Top>0pt</Top><Left>0pt</Left><Height>20pt</Height><Width>100pt</Width>", string.Empty, StringComparison.Ordinal)}</CellContents></TablixCell></TablixCells></TablixRow>"
        + "</TablixRows></TablixBody><TablixColumnHierarchy><TablixMembers><TablixMember /></TablixMembers></TablixColumnHierarchy>"
        + "<TablixRowHierarchy><TablixMembers><TablixMember><Group Name=\"Details\" /></TablixMember></TablixMembers></TablixRowHierarchy>"
        + "<DataSetName>Rows</DataSetName><Top>10pt</Top><Left>0pt</Left><Height>20pt</Height><Width>120pt</Width><Style /></Tablix>";

    /// <summary>The lines of a cut word are lines like any other at a page end: a textbox's lines move to the next page
    /// whole by the page rules, and a table row splits through them; the word is printed once, every character in order.</summary>
    [Fact]
    public void A_cut_word_passes_a_page_end_and_splits_a_table_row_as_any_lines_do()
    {
        var word = string.Concat(Enumerable.Repeat("0123456789", 12));
        var box = Textbox("Long", word, top: 120).Replace("<Width>100pt</Width>", "<Width>40pt</Width>", StringComparison.Ordinal);
        var pages = PrintedPages.Engine(RdlRendering.ToPages(Report(box, height: 150), Rows(), Options).Value.Output).PageTexts;
        pages.Should().HaveCountGreaterThan(1);
        string.Concat(pages).Replace(" ", string.Empty, StringComparison.Ordinal).Should().Be(word);

        var narrow = Table().Replace("<Width>120pt</Width>", "<Width>40pt</Width>", StringComparison.Ordinal);
        var rows = PrintedPages.Engine(RdlRendering.ToPages(Report(narrow, height: 150), Rows("x", word, "y"), Options).Value.Output).PageTexts;
        rows.Should().HaveCount(3);
        rows[0].Should().StartWith("x 012345", "the row of the word starts on the first page");
        rows[1].Should().MatchRegex("^[0-9 ]+$", "and goes on on the next, split between two of its lines");
        rows[2].Should().Be("y");
        string.Concat(rows).Replace(" ", string.Empty, StringComparison.Ordinal).Should().Be("x" + word + "y");
    }

    private static RdlData Many(int rows) => Rows([.. Enumerable.Range(0, rows).Select(row => "r" + row.ToString(System.Globalization.CultureInfo.InvariantCulture))]);

    /// <summary>A table whose printed rows end below the page area goes on on the next page: 7 rows of 20 pt from 10 pt
    /// end at 150 in a page area of 160 and print on one page, 8 on two.</summary>
    [Fact]
    public void A_table_whose_rows_pass_the_page_area_goes_on_on_the_next_page()
    {
        RdlBoxTranslation.RowsTranslated = 0;
        RdlRendering.ToPages(Report(Table()), Many(7), Options).Value.Output.Pages.Should().ContainSingle();
        RdlBoxTranslation.RowsTranslated.Should().Be(7);
        RdlRendering.ToPages(Report(Table()), Many(8), Options).Value.Output.Pages.Should().HaveCount(2);
    }

    /// <summary>The page limit bounds the pages of a long table, after one layout of its rows: 10 000 rows of 0.001 pt
    /// whose cells print a line each (18.184 pt) need 1137 pages and are refused by the limit of 100.</summary>
    [Fact]
    public void A_long_table_of_tiny_rows_meets_the_page_limit()
    {
        var error = RdlRendering.ToPages(Report(Table("0.001pt")), Many(10_000), Options with { MaxPages = 100 }).Error;
        error.Code.Should().Be(LayoutErrorCodes.TooManyPages);
        error.Message.Should().Contain("RdlRenderOptions.MaxPages");
    }

    /// <summary>A row takes one line as the layout makes it: the Windows ascent and descent at the size, each to the nearest
    /// thousandth of an inch (Lato 10 pt: 11.16 + 3.024 pt), with the padding, 18.184 pt: seven rows from the body's top
    /// push the item under the table by 7 × 18.184 pt and the drift of seven rows that need their height (7 × 0.0001 mm).
    /// Eight rows from 14.528 pt end at the page area's bottom, 160 pt, on one page (pages are counted without the drift);
    /// from 14.53 pt they end 0.002 pt below it and need a second page.</summary>
    [Fact]
    public void A_row_is_one_line_by_the_Windows_metrics_each_to_the_nearest_thousandth()
    {
        string At(string top) => Table("0.001pt").Replace("<Top>10pt</Top>", $"<Top>{top}pt</Top>", StringComparison.Ordinal);
        var under = Textbox("Under", "u", top: 0.001 + 2, style: "<BackgroundColor>#E0A020</BackgroundColor>");
        var page = RdlRendering.ToPages(Report(At("0") + under), Many(7), Options).Value.Output.Pages.Single();
        page.Items.OfType<Ave.Extensions.Documents.PageModel.FillRectangle>().Single(fill => fill.Color == new Color(0xe0, 0xa0, 0x20)).Area.Origin.Y
            .Should().BeApproximately(20 + (7 * 18.184) + 2 + (7 * 0.0001 * 72 / 25.4), 0.0005);
        RdlRendering.ToPages(Report(At("14.528")), Many(8), Options).Value.Output.Pages.Should().ContainSingle("8 × 18.184 pt end at 160 pt");
        RdlRendering.ToPages(Report(At("14.53")), Many(8), Options).Value.Output.Pages.Should().HaveCount(2);
    }

    /// <summary>A table whose detail row is 20 pt high (or <paramref name="height"/>), its cell the field Name with a fill,
    /// growing or not; an item <c>Under</c> 10 pt below the table's designed bottom of one row.</summary>
    private static RdlReport FixedCellTable(bool grows, string height = "20pt") =>
        Report(Table(height).Replace("<Style><PaddingLeft>", "<Style><BackgroundColor>#E0E020</BackgroundColor><PaddingLeft>", StringComparison.Ordinal)
                .Replace("<CanGrow>true</CanGrow>", grows ? "<CanGrow>true</CanGrow>" : string.Empty, StringComparison.Ordinal)
            + Textbox("Under", "u", top: 10 + 20 + 10));

    /// <summary><c>text-table-no-grow</c>: a cell without <c>CanGrow</c> whose text needs two lines leaves its row at the
    /// designed 20 pt (the item under the table stays at 40), draws both lines, the second cut by the clip of its content
    /// box, and a third line not at all; with <c>CanGrow</c> the row grows to the three lines (3 × 14.184 + 4) and moves the
    /// item under it.</summary>
    [Fact]
    public void Text_table_no_grow_a_cell_without_can_grow_keeps_its_row_at_the_designed_height()
    {
        var page = RdlRendering.ToPages(FixedCellTable(grows: false), Rows("one\ntwo\nthree"), Options).Value.Output.Pages.Single();
        var fills = page.Items.OfType<Ave.Extensions.Documents.PageModel.FillRectangle>().ToList();
        fills.Single(fill => fill.Color == new Color(0xe0, 0xe0, 0x20)).Area.Should().Be(new Rect(new Point(20, 30), new Size(120, 20)));
        page.Items.OfType<Ave.Extensions.Documents.PageModel.GlyphRun>().Select(run => string.Concat(run.Glyphs.Select(glyph => glyph.Text))).Should().Equal("one", "two", "u");
        page.Items.OfType<Ave.Extensions.Documents.PageModel.ClipStart>().Should().Contain(clip => clip.Area == new Rect(new Point(22, 32), new Size(116, 16)));
        BoxTop(page, "u").Should().BeApproximately(20 + 40 + 2, 0.05, "a text origin lies on the grid of thousandths of an inch");

        var grown = RdlRendering.ToPages(FixedCellTable(grows: true), Rows("one\ntwo\nthree"), Options).Value.Output.Pages.Single();
        grown.Items.OfType<Ave.Extensions.Documents.PageModel.FillRectangle>().Single(fill => fill.Color == new Color(0xe0, 0xe0, 0x20)).Area.Size.Height.Should().BeApproximately((3 * 14.184) + 4, 0.002);
        BoxTop(grown, "u").Should().BeGreaterThan(20 + 40 + 2 + 20);
    }

    /// <summary><c>table-cell-grown</c>: a cell without <c>CanGrow</c> in a row that another cell makes higher takes the
    /// row's height, as its fill does: beside a growing cell of three lines (3 × 14.184 + 4 = 46.552 pt) it draws its three
    /// lines under a clip of the row less its padding (42.552 pt high).</summary>
    [Fact]
    public void Table_cell_grown_a_cell_without_can_grow_in_a_row_another_cell_makes_higher_takes_the_row_height()
    {
        string Cell(string name, bool grows, string colour) =>
            $"<TablixCell><CellContents>{Textbox(name, "=Fields!Name.Value", style: $"<BackgroundColor>{colour}</BackgroundColor>").Replace("<Top>0pt</Top><Left>0pt</Left><Height>20pt</Height><Width>100pt</Width>", string.Empty, StringComparison.Ordinal).Replace("<CanGrow>true</CanGrow>", grows ? "<CanGrow>true</CanGrow>" : string.Empty, StringComparison.Ordinal)}</CellContents></TablixCell>";
        var table = "<Tablix Name=\"Two\"><TablixBody><TablixColumns><TablixColumn><Width>60pt</Width></TablixColumn><TablixColumn><Width>60pt</Width></TablixColumn></TablixColumns><TablixRows>"
            + $"<TablixRow><Height>20pt</Height><TablixCells>{Cell("Grows", true, "#E0E0A0")}{Cell("Fixed", false, "#E0E020")}</TablixCells></TablixRow>"
            + "</TablixRows></TablixBody><TablixColumnHierarchy><TablixMembers><TablixMember /><TablixMember /></TablixMembers></TablixColumnHierarchy>"
            + "<TablixRowHierarchy><TablixMembers><TablixMember><Group Name=\"Details\" /></TablixMember></TablixMembers></TablixRowHierarchy>"
            + "<DataSetName>Rows</DataSetName><Top>10pt</Top><Left>0pt</Left><Height>20pt</Height><Width>120pt</Width><Style /></Tablix>";
        var page = RdlRendering.ToPages(Report(table), Rows("one\ntwo\nthree"), Options).Value.Output.Pages.Single();
        var fill = page.Items.OfType<Ave.Extensions.Documents.PageModel.FillRectangle>().Single(item => item.Color == new Color(0xe0, 0xe0, 0x20)).Area;
        fill.Size.Height.Should().BeApproximately((3 * 14.184) + 4, 0.002);
        page.Items.OfType<Ave.Extensions.Documents.PageModel.ClipStart>().Should().Contain(clip => clip.Area.Origin.X == fill.Origin.X + 2 && Math.Abs(clip.Area.Size.Height - (fill.Size.Height - 4)) < 0.002);
        page.Items.OfType<Ave.Extensions.Documents.PageModel.GlyphRun>().Count(run => string.Concat(run.Glyphs.Select(glyph => glyph.Text)) == "three").Should().Be(2, "both cells draw the third line");
    }

    /// <summary><c>table-cell-grown</c>: a rectangle in a cell (a list block) beside a cell that grows to three lines takes
    /// the row's height, 60 × 46.552, as the reference draws it to the bottom of the row.</summary>
    [Fact]
    public void Table_cell_grown_a_rectangle_in_a_cell_takes_the_height_of_a_row_another_cell_makes_higher()
    {
        var grows = $"<TablixCell><CellContents>{Textbox("Grows", "=Fields!Name.Value").Replace("<Top>0pt</Top><Left>0pt</Left><Height>20pt</Height><Width>100pt</Width>", string.Empty, StringComparison.Ordinal)}</CellContents></TablixCell>";
        var block = "<TablixCell><CellContents><Rectangle Name=\"Block\"><ReportItems>" + Textbox("Inside", "b", style: string.Empty) + "</ReportItems><Style><BackgroundColor>#E0E020</BackgroundColor></Style></Rectangle></CellContents></TablixCell>";
        var table = "<Tablix Name=\"Two\"><TablixBody><TablixColumns><TablixColumn><Width>60pt</Width></TablixColumn><TablixColumn><Width>60pt</Width></TablixColumn></TablixColumns><TablixRows>"
            + $"<TablixRow><Height>20pt</Height><TablixCells>{grows}{block}</TablixCells></TablixRow>"
            + "</TablixRows></TablixBody><TablixColumnHierarchy><TablixMembers><TablixMember /><TablixMember /></TablixMembers></TablixColumnHierarchy>"
            + "<TablixRowHierarchy><TablixMembers><TablixMember><Group Name=\"Details\" /></TablixMember></TablixMembers></TablixRowHierarchy>"
            + "<DataSetName>Rows</DataSetName><Top>10pt</Top><Left>0pt</Left><Height>20pt</Height><Width>120pt</Width><Style /></Tablix>";
        var page = RdlRendering.ToPages(Report(table), Rows("one\ntwo\nthree"), Options);
        page.IsSuccess.Should().BeTrue(page.IsFailure ? page.Error.ToString() : string.Empty);
        var size = page.Value.Output.Pages.Single().Items.OfType<Ave.Extensions.Documents.PageModel.FillRectangle>().Single(item => item.Color == new Color(0xe0, 0xe0, 0x20)).Area.Size;
        size.Width.Should().Be(60);
        size.Height.Should().BeApproximately((3 * 14.184) + 4, 0.002);
    }

    /// <summary><c>text-table-no-grow</c>: a row of 8 pt whose growing cells print nothing (an empty string, a null) stays
    /// 8 pt high: their padding, 4 pt, is less.</summary>
    [Fact]
    public void Text_table_no_grow_a_low_row_whose_growing_cells_print_nothing_keeps_its_designed_height()
    {
        var page = RdlRendering.ToPages(FixedCellTable(grows: true, height: "8pt"), Rows(string.Empty, null), Options).Value.Output.Pages.Single();
        page.Items.OfType<Ave.Extensions.Documents.PageModel.FillRectangle>().Where(fill => fill.Color == new Color(0xe0, 0xe0, 0x20)).Select(fill => fill.Area)
            .Should().Equal(new Rect(new Point(20, 30), new Size(120, 8)), new Rect(new Point(20, 38), new Size(120, 8)));
    }

    /// <summary>A cell without <c>CanGrow</c> is the row's designed height whatever its text: rows of 16 pt with a line of
    /// text each: 9 (10 + 144 = 154 pt) print on one page without <c>CanGrow</c>, where with it 9 × 18.184 pt pass the page
    /// area and need a second page.</summary>
    [Fact]
    public void Text_table_no_grow_a_row_of_a_cell_without_can_grow_is_its_designed_height()
    {
        var table = Table("16pt");
        table.Should().Contain("<CanGrow>true</CanGrow>");
        RdlRendering.ToPages(Report(table.Replace("<CanGrow>true</CanGrow>", string.Empty, StringComparison.Ordinal)), Many(9), Options).Value.Output.Pages.Should().ContainSingle();
        RdlRendering.ToPages(Report(table), Many(9), Options).Value.Output.Pages.Should().HaveCount(2);
    }

    /// <summary>The top of the box of the textbox that draws <paramref name="text"/>: the top of its glyph run's line less
    /// the ascent (Lato 10 pt by the Windows metrics, 11.16 pt) and the padding (2 pt).</summary>
    private static double BoxTop(Ave.Extensions.Documents.PageModel.Page page, string text) =>
        page.Items.OfType<Ave.Extensions.Documents.PageModel.GlyphRun>().Single(run => string.Concat(run.Glyphs.Select(glyph => glyph.Text)) == text).Origin.Y - 11.16;

    /// <summary>A page larger than the document model allows is refused at the page size in the definition.</summary>
    [Fact]
    public void A_page_larger_than_the_model_allows_is_refused_at_its_size()
    {
        var report = RdlReport.Parse(System.IO.File.ReadAllText(System.IO.Path.Combine(ReferenceCaseTests.CasesFolder, "t2-size-6.0.rdlc")), "t2-size-6.0.rdlc").Value;
        var error = RdlBoxGenerator.Generate(report, new RdlData(), new RdlBoxOptions { Fonts = new FontSet([TestFonts.Regular, TestFonts.Bold, TestFonts.Italic]) }).Error;
        error.Code.Should().Be(DocumentErrorCodes.Input.Invalid.PageSize);
        Metadata(error, ErrorMetadataKeys.Value).Should().Be("PageHeight");
        Metadata(error, ErrorMetadataKeys.SourceFile).Should().Be("t2-size-6.0.rdlc");
        Metadata(error, ErrorMetadataKeys.SourceLine).Should().NotBeEmpty();
    }

    /// <summary>A background colour expression that fails is an error in words of its own, not the #Error of a text run
    /// (not measured: what ReportViewer does with it).</summary>
    [Fact]
    public void A_failing_background_expression_is_an_error_in_its_own_words()
    {
        var report = Report(Textbox("Box", "a", style: "<BackgroundColor>=First(Fields!Name.Value) * 2</BackgroundColor>"));
        var error = RdlBoxGenerator.Generate(report, Rows("abc"), new RdlBoxOptions { Fonts = Options.Fonts }).Error;
        error.Code.Should().Be(RdlErrorCodes.Data.Expression);
        error.Message.Should().NotContain("#Error").And.Contain("Box");
    }

    /// <summary>A refusal at the page limit or of a length keeps the layout's words: a report prints over pages, so nothing
    /// says it needs a second page. A page area 0.001 pt high meets the page limit; an item 20,000 pt high is longer than
    /// the model allows.</summary>
    [Fact]
    public void A_refusal_of_a_report_says_nothing_of_a_second_page()
    {
        var limit = RdlRendering.ToPages(Report(Textbox("A", "a"), pageHeight: 40.001), Rows(), Options with { MaxPages = 50 }).Error;
        limit.Code.Should().Be(LayoutErrorCodes.TooManyPages);
        limit.Message.Should().NotContain("second page").And.Contain("RdlRenderOptions.MaxPages");

        var tall = RdlRendering.ToPages(Report(Textbox("Tall", "a").Replace("<Height>20pt</Height>", "<Height>20000pt</Height>", StringComparison.Ordinal)), Rows(), Options).Error;
        tall.Message.Should().NotContain("second page");
        tall.Code.Should().Be(DocumentErrorCodes.Input.Invalid.Length);
    }

    // ---- The acceptance cases (README of the reference: "The page and the body", "Line breaks") ----------------------

    /// <summary><c>page-body-hair-*</c>: a body whose <c>Width</c>, an item's right edge or a table's columns pass the page
    /// area (260 pt) by no more than 0.01 mm in single-precision millimetres print on one page; past it the reference prints a
    /// page across, which is refused, for each of the three alike: 0.0283 pt one page, 0.0284 pt refused, and by <c>Width</c>
    /// 0.02834 pt refused (0.0099978 mm, more than 0.01 as single-precision millimetres).</summary>
    [Theory]
    [InlineData("body", 0.0283, false)]
    [InlineData("body", 0.02834, true)]
    [InlineData("item", 0.0283, false)]
    [InlineData("item", 0.0284, true)]
    [InlineData("table", 0.0283, false)]
    [InlineData("table", 0.0284, true)]
    public void A_body_an_item_or_table_columns_up_to_a_hundredth_of_a_millimetre_past_the_page_area_print_on_one_page(string what, double excess, bool refused)
    {
        var columns = (260 + excess).ToString(CultureInfo.InvariantCulture);
        var report = what switch
        {
            "body" => Report(Textbox("Box", "b"), width: 260 + excess),
            "item" => Report(Textbox("Right", "r", left: 160 + excess), width: 260),
            _ => Report(Table().Replace("<TablixColumn><Width>120pt</Width>", $"<TablixColumn><Width>{columns}pt</Width>", StringComparison.Ordinal), width: 260),
        };

        var rendered = RdlRendering.ToPages(report, Many(1), Options);

        if (!refused)
        {
            rendered.IsSuccess.Should().BeTrue(rendered.IsFailure ? rendered.Error.ToString() : string.Empty);
            rendered.Value.Output.Pages.Should().ContainSingle();
            return;
        }

        rendered.IsFailure.Should().BeTrue();
        var problem = Parts(rendered.Error).Should().ContainSingle().Subject;
        problem.Code.Should().Be(RdlErrorCodes.Unsupported.Layout);
        problem.Message.Should().Contain("by more than 0.01 mm").And.Contain("The body's right edge").And.Contain(what switch { "body" => "(its Width)", "item" => "'Right'", _ => "'Long'" });
    }

    /// <summary><c>page-body-hair-cm-*</c>: each size as written to five decimals, half to even, in single-precision
    /// millimetres: 18.000995, 18.00100, 18.001001 and 18.001005 cm (18.00100 to five decimals) in 18 cm print on one page,
    /// 18.001006 (18.00101), 18.001009 and 18.00102 cm pass it.</summary>
    [Theory]
    [InlineData("18.000995cm", false)]
    [InlineData("18.00100cm", false)]
    [InlineData("18.001001cm", false)]
    [InlineData("18.001005cm", false)]
    [InlineData("18.001006cm", true)]
    [InlineData("18.001009cm", true)]
    [InlineData("18.00102cm", true)]
    public void A_width_passes_the_page_area_by_its_written_size_to_five_decimals_in_single_precision_millimetres(string width, bool passes)
    {
        static RdlSize Size(string text) => new(text, Length.Zero, default);
        var printable = (float)((float)(RdlBoxTranslation.WrittenMillimetres(Size("21cm")) - RdlBoxTranslation.WrittenMillimetres(Size("1.5cm"))) - RdlBoxTranslation.WrittenMillimetres(Size("1.5cm")));
        RdlBoxTranslation.PassesArea(RdlBoxTranslation.WrittenMillimetres(Size(width)), printable).Should().Be(passes);
    }

    /// <summary><c>page-body-sub-hair-19.00100</c>, <c>-inner-*</c>: a size is taken as a single-precision number before it
    /// is multiplied by the millimetres of its unit: 15.001 cm is 150.0100098 mm, so a box from 15.001 cm, 4 cm wide, ends
    /// 0.0100098 mm past 19 cm and passes; 19.00100 cm and 190.01000 mm do not, 19.00101 cm and 190.01001 mm do.</summary>
    [Fact]
    public void A_size_is_taken_in_single_precision_before_it_is_multiplied()
    {
        static float Mm(string text) => RdlBoxTranslation.WrittenMillimetres(new RdlSize(text, Length.Zero, default));
        Mm("15.001cm").Should().Be(15.001f * 10f);
        RdlBoxTranslation.PassesArea((float)(Mm("15.001cm") + Mm("4cm")), Mm("19cm")).Should().BeTrue();
        RdlBoxTranslation.PassesArea(Mm("19.00100cm"), Mm("19cm")).Should().BeFalse();
        RdlBoxTranslation.PassesArea(Mm("19.00101cm"), Mm("19cm")).Should().BeTrue();
        RdlBoxTranslation.PassesArea(Mm("190.01000mm"), Mm("19cm")).Should().BeFalse();
        RdlBoxTranslation.PassesArea(Mm("190.01001mm"), Mm("19cm")).Should().BeTrue();
    }

    /// <summary><c>text-trailing-break</c>, <c>-crlf</c>: a text that ends with a line break has an empty last line that
    /// counts in growth: a growing box designed 20 holding <c>"one" &amp; vbCrLf</c> is 32.368 high, with two breaks 46.552,
    /// as a data value ending with a line feed or a carriage return and line feed is, and the box under it moves by the
    /// growth; <c>one</c> alone stays 20.</summary>
    [Theory]
    [InlineData("=\"one\" &amp; vbCrLf", null, 32.368)]
    [InlineData("=\"one\" &amp; vbCrLf &amp; vbCrLf", null, 46.552)]
    [InlineData("=\"one\" &amp; vbCrLf &amp; \"two\" &amp; vbCrLf", null, 46.552)]
    [InlineData("one&#13;&#10;", null, 32.368)]
    [InlineData("=First(Fields!Name.Value)", "one\n", 32.368)]
    [InlineData("=First(Fields!Name.Value)", "one\r\n", 32.368)]
    [InlineData("=First(Fields!Name.Value)", "one", 20)]
    public void A_text_that_ends_with_a_line_break_keeps_its_empty_last_line(string value, string? data, double height)
    {
        var report = Report(Textbox("Text", value, style: "<BackgroundColor>#E0A020</BackgroundColor>") + Textbox("Under", "u", top: 30));
        var page = RdlRendering.ToPages(report, Rows(data ?? "x"), Options).Value.Output.Pages.Single();
        page.Items.OfType<Ave.Extensions.Documents.PageModel.FillRectangle>().Single(fill => fill.Color == new Color(0xe0, 0xa0, 0x20)).Area.Size.Height.Should().BeApproximately(height, 0.0005);
        BoxTop(page, "u").Should().BeApproximately(20 + 30 + 2 + height - 20, 0.05, "the box under it moves by the growth; its text lies 2 pt in, on the grid");
    }

    /// <summary>Only the text's last break gets the empty line after it: a run ending with <c>vbCrLf</c> before another run
    /// is one line break, so <c>"one" &amp; vbCrLf</c> then <c>two</c> is two lines, 32.368 high.</summary>
    [Fact]
    public void A_line_break_at_the_end_of_a_run_before_another_run_makes_no_empty_line()
    {
        var text = Textbox("Text", "=\"one\" &amp; vbCrLf", style: "<BackgroundColor>#E0A020</BackgroundColor>")
            .Replace("</TextRun></TextRuns>", "</TextRun><TextRun><Value>two</Value><Style><FontFamily>Lato</FontFamily></Style></TextRun></TextRuns>", StringComparison.Ordinal);
        var page = RdlRendering.ToPages(Report(text), Rows("x"), Options).Value.Output.Pages.Single();
        page.Items.OfType<Ave.Extensions.Documents.PageModel.FillRectangle>().Single(fill => fill.Color == new Color(0xe0, 0xa0, 0x20)).Area.Size.Height.Should().BeApproximately(32.368, 0.0005);
    }

    /// <summary><c>text-trailing-break</c>: a table row holding <c>one</c> with a line feed is 32.368 high, with two line
    /// feeds 46.552, without 20.</summary>
    [Theory]
    [InlineData("one\n", 32.368)]
    [InlineData("one\n\n", 46.552)]
    [InlineData("one", 20)]
    public void A_table_row_whose_text_ends_with_a_line_break_keeps_its_empty_last_line(string value, double height)
    {
        var page = RdlRendering.ToPages(FixedCellTable(grows: true), Rows(value), Options).Value.Output.Pages.Single();
        page.Items.OfType<Ave.Extensions.Documents.PageModel.FillRectangle>().Single(fill => fill.Color == new Color(0xe0, 0xe0, 0x20)).Area.Size.Height.Should().BeApproximately(height, 0.0005);
    }

    /// <summary><c>text-space-only-lines</c>: a line of spaces only wraps space by space, each staying while it starts inside
    /// the content width, none dropped: <c>a</c>, 40 or 200 spaces and <c>b</c> in a growing box 100 wide (inner 96) are 2
    /// and 6 lines, boxes 32.368 and 89.104 high, also after a line feed one line lower (46.552 and 103.288).</summary>
    [Theory]
    [InlineData(40, false, 32.368)]
    [InlineData(200, false, 89.104)]
    [InlineData(40, true, 46.552)]
    [InlineData(200, true, 103.288)]
    public void A_line_of_spaces_wraps_space_by_space(int spaces, bool afterBreak, double height)
    {
        var report = Report(Textbox("T", "=First(Fields!Name.Value)", style: "<BackgroundColor>#E0A020</BackgroundColor>"), height: 150, pageHeight: 400);
        var page = RdlRendering.ToPages(report, Rows((afterBreak ? "\n" : string.Empty) + "a" + new string(' ', spaces) + "b"), Options).Value.Output.Pages.Single();
        page.Items.OfType<Ave.Extensions.Documents.PageModel.FillRectangle>().Single(fill => fill.Color == new Color(0xe0, 0xa0, 0x20)).Area.Size.Height.Should().BeApproximately(height, 0.0005);
    }

    /// <summary>A value of 100,000 spaces between two words makes about 2,600 lines of spaces over many pages, inside the
    /// page limit, at work in proportion to the spaces.</summary>
    [Fact]
    public void A_hundred_thousand_spaces_make_many_lines_inside_the_page_limit()
    {
        var rendered = RdlRendering.ToPages(Report(Textbox("T", "=First(Fields!Name.Value)")), Rows("a" + new string(' ', 100_000) + "b"), Options);
        rendered.IsSuccess.Should().BeTrue(rendered.IsFailure ? rendered.Error.ToString() : string.Empty);
        rendered.Value.Output.Pages.Count.Should().BeInRange(200, 300);
    }
}
