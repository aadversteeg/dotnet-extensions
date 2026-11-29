using System.Collections.Immutable;
using System.IO;
using Ave.Extensions.Documents;
using Ave.Extensions.Documents.Core;
using Ave.Extensions.Documents.Html;
using Ave.Extensions.Documents.Layout;
using Ave.Extensions.Documents.PageModel;
using Ave.Extensions.Documents.Pdf;
using Ave.Extensions.Documents.Render.Pdf;
using Ave.Extensions.Documents.TestSupport;
using Ave.Extensions.ErrorPaths;
using Ave.Extensions.Functional;
using UglyToad.PdfPig;

namespace UnitTests.Extensions.Documents.Html.Boxes;

/// <summary>
/// Forced page breaks on table rows, row groups and cells, and inside a cell (cases <c>tb-*</c> measure the print): the
/// tagged PDF of a table that a forced break cuts, and the place of a refused break in both policies.
/// </summary>
public class TableForcedBreakTests
{
    private static Result<HtmlRendered<ImmutableArray<byte>>, Error> TaggedPdf(string name)
    {
        var path = Path.GetFullPath(Path.Combine(HtmlCases.Folder(), name + ".html"));
        var html = File.ReadAllText(path).Replace("<html>", "<html lang=\"en\">", StringComparison.Ordinal).Replace("<head>", "<head><title>Rows</title>", StringComparison.Ordinal);
        var options = new HtmlRenderOptions { Style = HtmlStyleOptions.Default with { Page = HtmlCases.Letter, Resources = HtmlCases.Resource, AllowedResourceSchemes = HtmlCases.FileSchemes, BaseUrl = new Uri(path).AbsoluteUri } };
        return HtmlRendering.ToPdf(html, options, new PdfRenderOptions(new DateTimeOffset(2026, 11, 29, 12, 0, 0, TimeSpan.Zero)) { Profile = PdfProfile.PdfA3a.AndPdfUa1() });
    }

    [Fact]
    public void A_table_cut_by_a_forced_break_has_one_header_row_and_its_repeat_is_an_artifact()
    {
        var pdf = TaggedPdf("tb-row-header");

        pdf.IsSuccess.Should().BeTrue(pdf.IsFailure ? pdf.Error.ToString() : string.Empty);
        var elements = PdfStructureReadBack.Read(pdf.Value.Output).Single().DepthFirst().ToList();
        var head = elements.Should().ContainSingle(element => element.Type == "THead", "the header row repeated on page 2 is a pagination artifact").Which;
        head.Children.Should().ContainSingle().Which.Children.Select(cell => (cell.Type, cell.Details)).Should().Equal(("TH", "Scope=Column"));
        elements.Where(element => element.Type == "TD").Select(cell => cell.DepthFirst().Last().Text).Should().Equal("r1", "r2", "r3");
        PdfStructureReadBack.ParentTreeDifferences(pdf.Value.Output).Should().BeEmpty();
        using var read = PdfDocument.Open([.. pdf.Value.Output]);
        read.NumberOfPages.Should().Be(2, "the forced break before r2 starts the second page");
        foreach (var page in read.GetPages())
        {
            page.GetMarkedContents().Sum(content => content.Letters.Count).Should().Be(page.Letters.Count, $"every glyph on page {page.Number} is tagged content or an artifact");
        }
    }

    [Theory]
    [InlineData("tb-cell-inside-refused", "break-before", 4, 67, "Put the break on the table row, or before the first box of the cell.")]
    [InlineData("tb-cell-after-refused", "break-after", 4, 16, "Put the break on the table row, or before the first box of the cell.")]
    [InlineData("tb-nested-refused", "break-before", 4, 74, "of a table that stands in a cell of another table is not drawn in this version: the break would cut the outer table's cell. Put the break on the row of the outer table.")]
    [InlineData("tb-footer-auto-cell-refused", "break-before", 4, 128, "Put the break on the table row, or before the first box of the cell.")]
    [InlineData("tb-footer-auto-item-refused", "break-before", 4, 147, "Put the break on the table row, or before the first box of the cell.")]
    [InlineData("tb-footer-auto-nested-refused", "break-before", 4, 142, "of a table that stands in a cell of another table is not drawn in this version: the break would cut the outer table's cell. Put the break on the row of the outer table.")]
    public void A_forced_break_between_two_boxes_of_a_cell_is_refused_at_its_element_and_left_out_under_warn(string name, string property, int line, int column, string advice)
    {
        var refused = HtmlCases.Boxes(name, UnsupportedPolicy.Refuse);
        var warned = HtmlCases.Boxes(name, UnsupportedPolicy.Warn);

        refused.IsFailure.Should().BeTrue();
        var error = refused.Error.Parts().Should().ContainSingle().Which;
        error.Code.Should().Be(HtmlStyleErrorCodes.Unsupported.Value);
        error.Message.Should().EndWith(advice);
        error.Metadata![ErrorMetadataKeys.Value].Should().Be("page");
        error.Metadata[ErrorMetadataKeys.Property].Should().Be(property);
        error.Metadata[ErrorMetadataKeys.SourceLine].Should().Be(line);
        error.Metadata[ErrorMetadataKeys.SourceColumn].Should().Be(column);
        warned.IsSuccess.Should().BeTrue();
        warned.Value.Diagnostics.Should().ContainSingle().Which.Code.Should().Be(HtmlStyleErrorCodes.Unsupported.Value);
        DocumentLayout.Run(warned.Value.Document, warned.Value.Fonts).Should().Match<Result<PageDocument, Error>>(run => run.IsSuccess && run.Value.Pages.Count == 1, "without the break the table fits one page");
    }

    [Theory]
    [InlineData("tb-caption-refused", "has a caption above its rows and a forced page break before its first body row")]
    [InlineData("tb-caption-header-refused", "has a caption above its rows and a forced page break before its first body row")]
    public void A_forced_break_before_the_first_body_row_below_a_caption_at_the_top_is_refused_also_below_header_rows(string name, string says)
    {
        var boxes = HtmlCases.Boxes(name, UnsupportedPolicy.Refuse);

        boxes.IsSuccess.Should().BeTrue();
        var run = DocumentLayout.Run(boxes.Value.Document, boxes.Value.Fonts);
        run.IsFailure.Should().BeTrue();
        var error = run.Error.Parts().Should().ContainSingle().Which;
        error.Code.Should().Be(LayoutErrorCodes.TableBreak);
        error.Message.Should().Contain(says).And.Contain("below the header rows if there are any").And.EndWith("Put the break before the table, or after its first body row.");
        error.Metadata![ErrorMetadataKeys.SourceLine].Should().Be(4);
    }
}
