using System.Text;
using Ave.Extensions.Documents.Core;
using Ave.Extensions.Documents.Rdl;
using Ave.Extensions.Documents.Rdl.Model;
using static UnitTests.Extensions.Documents.Rdl.Rdl;

namespace UnitTests.Extensions.Documents.Rdl;

/// <summary>Both parse calls (text and bytes, the encodings), and what a report reads into.</summary>
public class ParseTests
{
    private static readonly string Simple = Report(Textbox("Hello"));

    private static byte[] Bytes(Encoding encoding, string text, bool mark) => [.. mark ? encoding.GetPreamble() : [], .. encoding.GetBytes(text)];

    [Theory]
    [InlineData("utf-8", false)]
    [InlineData("utf-8", true)]
    [InlineData("utf-16le", true)]
    [InlineData("utf-16le", false)]
    [InlineData("utf-16be", true)]
    [InlineData("utf-16be", false)]
    public void Bytes_with_and_without_a_byte_order_mark(string encodingName, bool mark)
    {
        Encoding encoding = encodingName switch
        {
            "utf-16le" => new UnicodeEncoding(false, true),
            "utf-16be" => new UnicodeEncoding(true, true),
            _ => new UTF8Encoding(true),
        };
        var declared = encodingName.StartsWith("utf-16", StringComparison.Ordinal) ? Simple.Replace("encoding=\"utf-8\"", "encoding=\"utf-16\"", StringComparison.Ordinal) : Simple;
        var result = RdlReport.Parse(Bytes(encoding, declared, mark), "test.rdlc");
        result.IsSuccess.Should().BeTrue(result.IsFailure ? result.Error.Message : string.Empty);
        ((RdlTextbox)result.Value.Body.ReportItems[0]).Paragraph.TextRuns[0].Value.Value.Should().Be("Hello");
    }

    [Fact]
    public void A_declaration_that_says_another_encoding_than_the_bytes()
    {
        var bytes = Bytes(Encoding.UTF8, Simple.Replace("encoding=\"utf-8\"", "encoding=\"utf-16\"", StringComparison.Ordinal), false);
        var problem = RdlReport.Parse(bytes, "test.rdlc").Error;
        problem.ShouldBe(RdlErrorCodes.Invalid.Xml, new TextPosition(1, 31), "utf-16");
    }

    [Fact]
    public void A_declared_encoding_the_reader_does_not_read()
    {
        var bytes = Bytes(Encoding.Latin1, Simple.Replace("encoding=\"utf-8\"", "encoding=\"windows-1252\"", StringComparison.Ordinal), false);
        RdlReport.Parse(bytes, "test.rdlc").Error.ShouldBe(RdlErrorCodes.Invalid.Xml, new TextPosition(1, 31), "windows-1252");
    }

    [Fact]
    public void Bytes_that_are_not_utf8() =>
        RdlReport.Parse(Bytes(Encoding.Latin1, Simple.Replace("Hello", "Café", StringComparison.Ordinal), false), "test.rdlc").Error.Code.Should().Be(RdlErrorCodes.Invalid.Xml);

    [Fact]
    public void Utf32_is_refused() =>
        RdlReport.Parse(Bytes(new UTF32Encoding(false, true), Simple, true), "test.rdlc").Error.Code.Should().Be(RdlErrorCodes.Invalid.Xml);

    [Fact]
    public void Text_with_a_byte_order_mark_character() =>
        RdlReport.Parse("﻿" + Simple).IsSuccess.Should().BeTrue();

    [Fact]
    public void Places_are_the_same_from_text_and_from_bytes()
    {
        var text = Report(Textbox("Café", "<Sparkle />"));
        var fromText = Problem(text);
        var fromBytes = RdlReport.Parse(Encoding.UTF8.GetBytes(text), "test.rdlc").Error;
        PlaceOf(fromBytes).Should().Be(PlaceOf(fromText)).And.Be(At(text, "<Sparkle"));
    }

    [Fact]
    public void A_report_reads_into_its_parts()
    {
        var text = Report(
            Textbox("Hello", "<Top>1cm</Top><Left>2cm</Left><Height>0.5in</Height><Width>3in</Width><ZIndex>2</ZIndex><CanGrow>true</CanGrow><KeepTogether>true</KeepTogether>", runStyle: "<Style><FontWeight>Bold</FontWeight></Style>", paragraphStyle: "<Style><TextAlign>Center</TextAlign></Style>")
            + "<Rectangle Name=\"Frame\"><ReportItems><Subreport Name=\"Sub\"><ReportName>Detail</ReportName><Parameters><Parameter Name=\"Id\"><Value>=Parameters!Title.Value</Value></Parameter></Parameters></Subreport></ReportItems></Rectangle>",
            """
            <Page><PageHeight>29.7cm</PageHeight><PageWidth>21cm</PageWidth><LeftMargin>1cm</LeftMargin><RightMargin>1cm</RightMargin><TopMargin>2cm</TopMargin><BottomMargin>2cm</BottomMargin>
            <PageHeader><Height>1cm</Height><PrintOnFirstPage>true</PrintOnFirstPage><PrintOnLastPage>false</PrintOnLastPage><ReportItems /><Style><BackgroundColor>White</BackgroundColor></Style></PageHeader>
            <PageFooter><Height>1cm</Height><ReportItems /></PageFooter><InteractiveHeight>11in</InteractiveHeight></Page>
            <ConsumeContainerWhitespace>true</ConsumeContainerWhitespace><Language>nl-NL</Language><Description>A report</Description><Author>Someone</Author><AutoRefresh>0</AutoRefresh>
            <ReportParameters><ReportParameter Name="Title"><DataType>String</DataType></ReportParameter></ReportParameters>
            <rd:ReportID>00000000-0000-0000-0000-000000000000</rd:ReportID>
            """);
        var report = Read(text);
        report.Width.Length.Points.Should().Be(400);
        report.Body.Height.Length.Points.Should().Be(100);
        report.ConsumeContainerWhitespace.Should().BeTrue();
        report.Language!.Value.Should().Be("nl-NL");
        report.Page!.PageWidth!.Text.Should().Be("21cm");
        report.Page.PageHeader!.PrintOnLastPage.Should().BeFalse();
        report.Page.PageFooter!.Height.Text.Should().Be("1cm");
        var box = (RdlTextbox)report.Body.ReportItems[0];
        box.Frame.Name.Should().Be("Box");
        box.Frame.Position.Should().Be(At(text, "<Textbox"));
        box.Frame.ZIndex.Should().Be(2);
        box.Paragraph.Style!.TextAlign!.Value.Should().Be(RdlTextAlign.Center);
        box.Paragraph.TextRuns[0].Style!.FontWeight!.Value.Should().Be(RdlFontWeight.Bold);
        var subreport = (RdlSubreportItem)((RdlRectangle)report.Body.ReportItems[1]).ReportItems[0];
        subreport.ReportName.Should().Be("Detail");
        subreport.Parameters[0].Name.Should().Be("Id");
    }

    [Fact]
    public void Elements_and_attributes_of_other_namespaces_are_skipped_anywhere()
    {
        var text = Report(Textbox("x", "<rd:DefaultName>Box</rd:DefaultName><rd:Anything><Line /></rd:Anything>").Replace("<Textbox Name=\"Box\">", "<Textbox Name=\"Box\" rd:Flag=\"1\">", StringComparison.Ordinal));
        Problems(text).Should().BeEmpty();
    }

    [Fact]
    public void Data_sources_and_queries_are_skipped_whole()
    {
        var text = Report(Textbox("x"), "<DataSources><DataSource Name=\"S\"><ConnectionProperties><DataProvider>SQL</DataProvider><ConnectString /></ConnectionProperties><Unknown /></DataSource></DataSources>" + DataSets(DataSet("Lines", "Amount")));
        Read(text).DataSets[0].Fields.Single().Name.Should().Be("Amount");
    }

    [Theory]
    [InlineData("<Body><Height>1in</Height></Body>", "Width")]
    [InlineData("<Width>1in</Width>", "Body")]
    public void A_required_element_that_is_missing_is_invalid_schema(string content, string missing)
    {
        var text = $"<Report xmlns=\"{Namespace}\">{content}</Report>";
        Problem(text).ShouldBe(RdlErrorCodes.Invalid.Schema, new TextPosition(1, 1), missing);
    }

    [Fact]
    public void A_second_element_where_the_schema_allows_one()
    {
        var text = Report(Textbox("x", "<CanGrow>true</CanGrow><CanGrow>false</CanGrow>"));
        Problem(text).ShouldBe(RdlErrorCodes.Invalid.Schema, At(text, "<CanGrow>false"), "CanGrow");
    }

    [Fact]
    public void A_report_item_without_a_name()
    {
        var text = Report("<Rectangle />");
        Problem(text).ShouldBe(RdlErrorCodes.Invalid.Schema, At(text, "<Rectangle"), "Name");
    }

    [Fact]
    public void Text_where_elements_belong_is_invalid_schema()
    {
        var text = Report("stray");
        Problem(text).ShouldBe(RdlErrorCodes.Invalid.Schema, At(text, "stray"), "stray");
    }

    [Fact]
    public void An_expression_where_RDL_allows_none_is_invalid() =>
        Problem(Report(Textbox("x", "<CanGrow>=True</CanGrow>"))).Code.Should().Be(RdlErrorCodes.Invalid.Value);

    [Fact]
    public void The_text_of_a_value_keeps_its_white_space() =>
        ((RdlTextbox)Read(Report(Textbox("  two  spaces "))).Body.ReportItems[0]).Paragraph.TextRuns[0].Value.Value.Should().Be("  two  spaces ");

    [Fact]
    public void A_null_text_throws() =>
        FluentActions.Invoking(() => RdlReport.Parse((string)null!)).Should().Throw<ArgumentNullException>();
}
