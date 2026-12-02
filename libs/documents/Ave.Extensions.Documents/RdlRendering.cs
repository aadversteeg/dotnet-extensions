using System;
using System.Collections.Immutable;
using Ave.Extensions.Documents.Core;
using Ave.Extensions.Documents.DocumentModel;
using Ave.Extensions.Documents.Fonts;
using Ave.Extensions.Documents.Graphics;
using Ave.Extensions.Documents.Layout;
using Ave.Extensions.Documents.PageModel;
using Ave.Extensions.Documents.Rdl;
using Ave.Extensions.Documents.Render.Pdf;
using Ave.Extensions.Documents.Render.Raster;
using Ave.Extensions.ErrorPaths;
using Ave.Extensions.ErrorPaths.Functional;
using Ave.Extensions.Functional;

namespace Ave.Extensions.Documents;

/// <summary>How to render a report (<see cref="RdlRendering"/>).</summary>
public sealed record RdlRenderOptions
{
    /// <summary>No fonts, at most <see cref="LayoutEnvironment.DefaultMaxPages"/> pages, no metadata.</summary>
    public static RdlRenderOptions Default { get; } = new();

    /// <summary>The fonts the report may use (<see cref="RdlBoxOptions.Fonts"/>): every family a text run names, Arial
    /// where it names none, in the run's weight and style; a missing one is refused, never replaced.</summary>
    public FontSet Fonts { get; init; } = new([]);

    /// <summary>The most pages the report may have (<see cref="LayoutEnvironment.MaxPages"/>; default
    /// <see cref="LayoutEnvironment.DefaultMaxPages"/>, at least 1): a longer one is refused with
    /// <c>Documents.Layout.TooManyPages</c> when pagination reaches the limit; a value below 1 is refused when the layout
    /// starts (<c>Documents.Layout.InvalidOptions</c>).</summary>
    public int MaxPages { get; init; } = LayoutEnvironment.DefaultMaxPages;

    /// <summary>What the document says about itself (<see cref="StyledDocument.Metadata"/>): its title, author, description
    /// and attached files, written as the PDF's document information and XMP metadata. The language is this one's, or,
    /// where it gives none, the report's <c>Language</c>; a language that is not a language tag such as <c>nl-NL</c> is
    /// refused (<c>Documents.Input.Invalid.Language</c>), as the other front-ends refuse it. A PDF/UA document needs a
    /// title and a language, and alternative text for every image: the RDL front-end gives an image none, so only a report
    /// without images can be written as PDF/UA (one with an image is refused by the PDF/UA rules). The default has none of
    /// them, so the PDF has the report's language only.</summary>
    public DocumentMetadata Metadata { get; init; } = new(null, null);
}

/// <summary>What an <see cref="RdlRendering"/> call gives: its output and the diagnostics of the box generation.</summary>
/// <typeparam name="T">The output: the pages, a PDF file, PNG files or images.</typeparam>
/// <param name="Output">The output.</param>
/// <param name="Diagnostics">What the report prints differently from what it says, without failing
/// (<see cref="RdlBoxes.Diagnostics"/>).</param>
public sealed record RdlRendered<T>(T Output, ValueList<Error> Diagnostics);

/// <summary>
/// The RDL front-end's pipeline in one call, beside <see cref="HtmlRendering"/>: a report read by
/// <see cref="RdlReport.Parse(string, string?)"/> and the caller's data → boxes (<see cref="RdlBoxGenerator"/>) → pages
/// (<see cref="DocumentLayout"/>) → PDF or PNG. Reports of one page without a page header or footer and without
/// subreports (<see cref="RdlBoxGenerator"/> refuses the others); the body is one box that does not break, so content
/// that grows past the page area when it is laid out is refused by the layout (<c>Documents.Layout.DoesNotFit</c>, at
/// the page area's box), its message saying that the report needs a second page. Every entry returns the diagnostics beside its output (<see cref="RdlRendered{T}"/>).
/// </summary>
public static class RdlRendering
{
    /// <summary>Lays a report out into pages: what every back-end draws.</summary>
    /// <param name="report">The report.</param>
    /// <param name="data">Its datasets and parameters.</param>
    /// <param name="options">The fonts, the page limit and the metadata.</param>
    /// <returns>The pages and the diagnostics, or the error with the report's line and column.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public static Result<RdlRendered<PageDocument>, Error> ToPages(RdlReport report, RdlData data, RdlRenderOptions options) =>
        Laid(report, data, options).OnSuccessMap(laid => laid.Pages);

    /// <summary>The pages of <see cref="ToPages"/> and the document model they were laid out from.</summary>
    private static Result<(RdlRendered<PageDocument> Pages, StyledDocument Model), Error> Laid(RdlReport report, RdlData data, RdlRenderOptions options)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(options.Metadata);
        if (options.Metadata.Language is { } language && !LanguageTags.IsWellFormed(language))
        {
            return Result<(RdlRendered<PageDocument> Pages, StyledDocument Model), Error>.Failure(
                new Error(DocumentErrorCodes.Input.Invalid.Language, $"The language is not a language tag such as nl-NL. ({nameof(RdlRenderOptions)}.{nameof(RdlRenderOptions.Metadata)})")
                    .With(ErrorMetadataKeys.Value, language)
                    .With(ErrorMetadataKeys.Property, "language"));
        }

        return RdlBoxGenerator.Generate(report, data, new RdlBoxOptions { Fonts = options.Fonts })
            .OnSuccessMap(boxes => boxes with { Document = WithMetadata(boxes.Document, options.Metadata) })
            .OnSuccessBind(boxes => DocumentLayout.Run(boxes.Document, LayoutEnvironment.Create(boxes.Fonts) with { MaxPages = options.MaxPages })
                .MapError(error => RenderErrors.SecondPage(RenderErrors.PageLimit(error, $"{nameof(RdlRenderOptions)}.{nameof(RdlRenderOptions.MaxPages)}"), boxes.Document))
                .OnSuccessMap(pages => (new RdlRendered<PageDocument>(pages, boxes.Diagnostics), boxes.Document)));
    }

    /// <summary>The report's document with the caller's metadata (<see cref="RdlRenderOptions.Metadata"/>), keeping the
    /// report's language where the caller gives none.</summary>
    private static StyledDocument WithMetadata(StyledDocument document, DocumentMetadata metadata) =>
        document with { Metadata = metadata with { Language = metadata.Language ?? document.Metadata.Language } };

    /// <summary>Renders a report to PDF: <see cref="ToPages"/>, then the PDF back-end.</summary>
    /// <param name="report">The report.</param>
    /// <param name="data">Its datasets and parameters.</param>
    /// <param name="options">The fonts, the page limit and the metadata.</param>
    /// <param name="pdf">The PDF file's creation date and identifier.</param>
    /// <returns>The PDF bytes and the diagnostics, or the first failing step's error.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public static Result<RdlRendered<ImmutableArray<byte>>, Error> ToPdf(RdlReport report, RdlData data, RdlRenderOptions options, PdfRenderOptions pdf) =>
        ToPages(report, data, options).OnSuccessBind(pages => Beside(pages, pages.Output.ToPdf(pdf)));

    /// <summary>Draws one page of a report as a PNG file.</summary>
    /// <param name="report">The report.</param>
    /// <param name="data">Its datasets and parameters.</param>
    /// <param name="options">The fonts, the page limit and the metadata.</param>
    /// <param name="pageNumber">The page, counting from 1.</param>
    /// <param name="raster">The resolution and background.</param>
    /// <returns>The PNG file and the diagnostics, or the error.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public static Result<RdlRendered<ImmutableArray<byte>>, Error> ToPng(RdlReport report, RdlData data, RdlRenderOptions options, int pageNumber, RasterOptions raster) =>
        Laid(report, data, options).OnSuccessBind(laid => Beside(laid.Pages, laid.Pages.Output.ToPng(pageNumber, raster).MapError(error => RenderErrors.ImagePlace(error, laid.Model))));

    /// <summary>Draws every page of a report as a PNG file, one page at a time
    /// (<see cref="DocumentRendering.ToPngPages(PageDocument, RasterOptions)"/>).</summary>
    /// <param name="report">The report.</param>
    /// <param name="data">Its datasets and parameters.</param>
    /// <param name="options">The fonts, the page limit and the metadata.</param>
    /// <param name="raster">The resolution and background.</param>
    /// <returns>One PNG file per page, in order, and the diagnostics, or the error.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public static Result<RdlRendered<ImmutableArray<ImmutableArray<byte>>>, Error> ToPngPages(RdlReport report, RdlData data, RdlRenderOptions options, RasterOptions raster) =>
        Laid(report, data, options).OnSuccessBind(laid => Beside(laid.Pages, laid.Pages.Output.ToPngPages(raster).MapError(error => RenderErrors.ImagePlace(error, laid.Model))));

    /// <summary>Draws every page of a report as pixels, all pages at once within <see cref="RasterOptions.MaxTotalPixels"/>
    /// (<see cref="DocumentRendering.ToImages(PageDocument, RasterOptions)"/>).</summary>
    /// <param name="report">The report.</param>
    /// <param name="data">Its datasets and parameters.</param>
    /// <param name="options">The fonts, the page limit and the metadata.</param>
    /// <param name="raster">The resolution and background.</param>
    /// <returns>One image per page (8-bit RGBA, sRGB), in order, and the diagnostics, or the error.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public static Result<RdlRendered<ImmutableArray<RgbaImage>>, Error> ToImages(RdlReport report, RdlData data, RdlRenderOptions options, RasterOptions raster) =>
        Laid(report, data, options).OnSuccessBind(laid => Beside(laid.Pages, laid.Pages.Output.ToImages(raster).MapError(error => RenderErrors.ImagePlace(error, laid.Model))));

    /// <summary>A back-end's output with the diagnostics of the pages it was made from.</summary>
    private static Result<RdlRendered<T>, Error> Beside<T>(RdlRendered<PageDocument> pages, Result<T, Error> output) =>
        output.OnSuccessMap(value => new RdlRendered<T>(value, pages.Diagnostics));
}
