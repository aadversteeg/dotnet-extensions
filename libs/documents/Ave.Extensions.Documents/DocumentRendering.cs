using System;
using System.Collections.Immutable;
using Ave.Extensions.Documents.DocumentModel;
using Ave.Extensions.Documents.Fluent;
using Ave.Extensions.Documents.Fonts;
using Ave.Extensions.Documents.Graphics;
using Ave.Extensions.Documents.Images;
using Ave.Extensions.Documents.Layout;
using Ave.Extensions.Documents.PageModel;
using Ave.Extensions.Documents.Render.Pdf;
using Ave.Extensions.Documents.Render.Raster;
using Ave.Extensions.ErrorPaths;
using Ave.Extensions.ErrorPaths.Functional;
using Ave.Extensions.Functional;

namespace Ave.Extensions.Documents;

/// <summary>How to render a document built in code (<see cref="DocumentRendering"/>), beside what the back-end takes.</summary>
public sealed record DocumentRenderOptions
{
    /// <summary>At most <see cref="LayoutEnvironment.DefaultMaxPages"/> pages: what the calls without options use.</summary>
    public static DocumentRenderOptions Default { get; } = new();

    /// <summary>The most pages the document may have (<see cref="LayoutEnvironment.MaxPages"/>; default
    /// <see cref="LayoutEnvironment.DefaultMaxPages"/>, at least 1): a longer one is refused with
    /// <c>Documents.Layout.TooManyPages</c> when pagination reaches the limit; a value below 1 is refused when the layout
    /// starts (<c>Documents.Layout.InvalidOptions</c>).</summary>
    public int MaxPages { get; init; } = LayoutEnvironment.DefaultMaxPages;
}

/// <summary>
/// The whole pipeline in one call, for callers that just want the output. This composition package is the only place that
/// joins a front-end, the layout and a back-end: the front-end knows neither of the other two, so a second front-end or a
/// second back-end is added beside it, not into it.
/// </summary>
/// <remarks>
/// Two steps: <see cref="ToPages(Document, FontSet)"/> translates and lays out a document into its pages (the page model); a back-end then
/// draws the pages: <see cref="ToPdf(PageDocument, PdfRenderOptions)"/>, <see cref="ToPng(PageDocument, int, RasterOptions)"/>,
/// <see cref="ToPngPages(PageDocument, RasterOptions)"/>, <see cref="ToImages(PageDocument, RasterOptions)"/>. The calls on a
/// document are those two steps in one. A caller that wants a preview and the PDF lays the document out once, with
/// <see cref="ToPages(Document, FontSet)"/>, and hands the pages to both.
/// <para>The calls on a document stop at <see cref="LayoutEnvironment.DefaultMaxPages"/> pages
/// (<c>Documents.Layout.TooManyPages</c>); each has an overload that takes <see cref="DocumentRenderOptions"/>, whose
/// <see cref="DocumentRenderOptions.MaxPages"/> raises or lowers that limit.</para>
/// </remarks>
public static class DocumentRendering
{
    /// <summary>
    /// Lays a document out into pages: translate to the document model, then lay out and paint the page model. The result
    /// is what every back-end draws.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="fonts">The fonts the document may use.</param>
    /// <returns>The pages, or the error with the source location of the call that caused it.</returns>
    /// <exception cref="ArgumentNullException">The document or the font set is null.</exception>
    public static Result<PageDocument, Error> ToPages(this Document document, FontSet fonts) =>
        document.ToPages(fonts, DocumentRenderOptions.Default);

    /// <summary>Lays a document out into pages as <see cref="ToPages(Document, FontSet)"/> does, with options of its
    /// own.</summary>
    /// <param name="document">The document.</param>
    /// <param name="fonts">The fonts the document may use.</param>
    /// <param name="renderOptions">The page limit (the other overloads take <see cref="DocumentRenderOptions.Default"/>):
    /// a longer document is refused with <c>Documents.Layout.TooManyPages</c>, a limit below 1 with
    /// <c>Documents.Layout.InvalidOptions</c>; both name <see cref="DocumentRenderOptions.MaxPages"/>.</param>
    /// <returns>The pages, or the error with the source location of the call that caused it.</returns>
    /// <exception cref="ArgumentNullException">The document, the font set or the options are null.</exception>
    public static Result<PageDocument, Error> ToPages(this Document document, FontSet fonts, DocumentRenderOptions renderOptions) =>
        Laid(document, fonts, renderOptions).OnSuccessMap(laid => laid.Pages);

    /// <summary>The pages of a document and the document model they were laid out from.</summary>
    private static Result<(PageDocument Pages, StyledDocument Model), Error> Laid(Document document, FontSet fonts, DocumentRenderOptions renderOptions)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(fonts);
        ArgumentNullException.ThrowIfNull(renderOptions);
        return DocumentTranslator.ToModel(document).OnSuccessBind(model =>
            DocumentLayout.Run(model, LayoutEnvironment.Create(fonts) with { MaxPages = renderOptions.MaxPages })
                .MapError(error => RenderErrors.PageLimit(error, $"{nameof(DocumentRenderOptions)}.{nameof(DocumentRenderOptions.MaxPages)}"))
                .OnSuccessMap(pages => (pages, model)));
    }

    /// <summary>
    /// Renders a document to PDF: <see cref="ToPages(Document, FontSet)"/>, then the PDF back-end. Each step returns errors as values; the
    /// first failing step's error is returned.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="fonts">The fonts the document may use.</param>
    /// <param name="options">The PDF file's creation date and identifier.</param>
    /// <returns>The PDF bytes, or the error with the source location of the call that caused it.</returns>
    /// <exception cref="ArgumentNullException">The document or the font set is null.</exception>
    public static Result<ImmutableArray<byte>, Error> ToPdf(this Document document, FontSet fonts, PdfRenderOptions options) =>
        document.ToPdf(fonts, options, DocumentRenderOptions.Default);

    /// <summary>Renders a document to PDF as <see cref="ToPdf(Document, FontSet, PdfRenderOptions)"/> does, with options of
    /// its own (<see cref="ToPages(Document, FontSet, DocumentRenderOptions)"/>).</summary>
    /// <param name="document">The document.</param>
    /// <param name="fonts">The fonts the document may use.</param>
    /// <param name="options">The PDF file's creation date and identifier.</param>
    /// <param name="renderOptions">The page limit.</param>
    /// <returns>The PDF bytes, or the error with the source location of the call that caused it.</returns>
    /// <exception cref="ArgumentNullException">The document, the font set or the render options are null.</exception>
    public static Result<ImmutableArray<byte>, Error> ToPdf(this Document document, FontSet fonts, PdfRenderOptions options, DocumentRenderOptions renderOptions) =>
        document.ToPages(fonts, renderOptions).OnSuccessBind(pages => pages.ToPdf(options));

    /// <summary>Writes laid-out pages as a PDF file (the PDF back-end, <see cref="PdfRenderer.Render"/>).</summary>
    /// <param name="pages">The pages.</param>
    /// <param name="options">The PDF file's creation date and identifier.</param>
    /// <returns>The PDF bytes, or the error.</returns>
    public static Result<ImmutableArray<byte>, Error> ToPdf(this PageDocument pages, PdfRenderOptions options) =>
        PdfRenderer.Render(pages, options);

    /// <summary>Draws one page of a document as a PNG file: <see cref="ToPages(Document, FontSet)"/>, then the raster back-end.</summary>
    /// <param name="document">The document.</param>
    /// <param name="fonts">The fonts the document may use.</param>
    /// <param name="pageNumber">The page, counting from 1.</param>
    /// <param name="options">The resolution and background.</param>
    /// <returns>The PNG file, or the error (<c>Documents.Raster.PageNotFound</c> for a page the document does not have). A
    /// font whose licence forbids embedding (OS/2 fsType) is drawn: a PNG holds the glyphs' pixels, not the font. The
    /// same document is refused by <see cref="ToPdf(Document, FontSet, PdfRenderOptions)"/>, which would embed the
    /// font (<c>Documents.Pdf.Write.FontEmbeddingNotPermitted</c>).</returns>
    /// <exception cref="ArgumentNullException">The document or the font set is null.</exception>
    public static Result<ImmutableArray<byte>, Error> ToPng(this Document document, FontSet fonts, int pageNumber, RasterOptions options) =>
        document.ToPng(fonts, pageNumber, options, DocumentRenderOptions.Default);

    /// <summary>Draws one page of a document as a PNG file as <see cref="ToPng(Document, FontSet, int, RasterOptions)"/>
    /// does, with options of its own (<see cref="ToPages(Document, FontSet, DocumentRenderOptions)"/>).</summary>
    /// <param name="document">The document.</param>
    /// <param name="fonts">The fonts the document may use.</param>
    /// <param name="pageNumber">The page, counting from 1.</param>
    /// <param name="options">The resolution and background.</param>
    /// <param name="renderOptions">The page limit.</param>
    /// <returns>The PNG file, or the error.</returns>
    /// <exception cref="ArgumentNullException">The document, the font set or the render options are null.</exception>
    public static Result<ImmutableArray<byte>, Error> ToPng(this Document document, FontSet fonts, int pageNumber, RasterOptions options, DocumentRenderOptions renderOptions) =>
        Laid(document, fonts, renderOptions).OnSuccessBind(laid => laid.Pages.ToPng(pageNumber, options).MapError(error => RenderErrors.ImagePlace(error, laid.Model)));

    /// <summary>Draws one page of laid-out pages as a PNG file (<see cref="PageRasterizer"/>, then
    /// <see cref="ImageEncoder.EncodePng"/>).</summary>
    /// <param name="pages">The pages.</param>
    /// <param name="pageNumber">The page, counting from 1.</param>
    /// <param name="options">The resolution and background.</param>
    /// <returns>The PNG file, or the error. A font whose licence forbids embedding is drawn, where
    /// <see cref="ToPdf(PageDocument, PdfRenderOptions)"/> refuses it.</returns>
    /// <remarks>Each call decodes the images of its page anew. To draw every page, <see cref="ToPngPages(PageDocument, RasterOptions)"/>
    /// or <see cref="PageRasterizer.RenderPageByPage(PageDocument, RasterOptions)"/> decode each image once.
    /// <see cref="RasterOptions.MaxTotalPixels"/> is validated (a value below 1 is refused) and not applied.</remarks>
    public static Result<ImmutableArray<byte>, Error> ToPng(this PageDocument pages, int pageNumber, RasterOptions options) =>
        PageRasterizer.Render(pages, pageNumber, options).OnSuccessBind(Png);

    /// <summary>Draws every page of a document as a PNG file: <see cref="ToPages(Document, FontSet)"/>, then the raster back-end,
    /// one page at a time (<see cref="ToPngPages(PageDocument, RasterOptions)"/>).</summary>
    /// <param name="document">The document.</param>
    /// <param name="fonts">The fonts the document may use.</param>
    /// <param name="options">The resolution and background.</param>
    /// <returns>One PNG file per page, in order, or the error.</returns>
    /// <exception cref="ArgumentNullException">The document or the font set is null.</exception>
    public static Result<ImmutableArray<ImmutableArray<byte>>, Error> ToPngPages(this Document document, FontSet fonts, RasterOptions options) =>
        document.ToPngPages(fonts, options, DocumentRenderOptions.Default);

    /// <summary>Draws every page of a document as a PNG file as
    /// <see cref="ToPngPages(Document, FontSet, RasterOptions)"/> does, with options of its own
    /// (<see cref="ToPages(Document, FontSet, DocumentRenderOptions)"/>).</summary>
    /// <param name="document">The document.</param>
    /// <param name="fonts">The fonts the document may use.</param>
    /// <param name="options">The resolution and background.</param>
    /// <param name="renderOptions">The page limit.</param>
    /// <returns>One PNG file per page, in order, or the error.</returns>
    /// <exception cref="ArgumentNullException">The document, the font set or the render options are null.</exception>
    public static Result<ImmutableArray<ImmutableArray<byte>>, Error> ToPngPages(this Document document, FontSet fonts, RasterOptions options, DocumentRenderOptions renderOptions) =>
        Laid(document, fonts, renderOptions).OnSuccessBind(laid => laid.Pages.ToPngPages(options).MapError(error => RenderErrors.ImagePlace(error, laid.Model)));

    /// <summary>Draws every page of laid-out pages as a PNG file, one page at a time
    /// (<see cref="PageRasterizer.RenderPageByPage(PageDocument, RasterOptions)"/>): each page is drawn, encoded and its
    /// pixels let go before the next is drawn, so the call holds one page's pixels, the decoded images and the PNG files.
    /// Each distinct image is decoded once for all pages, and the decoded-image budget counts the whole document, as for
    /// <see cref="ToImages(PageDocument, RasterOptions)"/>. It is not bound by <see cref="RasterOptions.MaxTotalPixels"/>,
    /// which bounds the pixels held at once by <see cref="ToImages(PageDocument, RasterOptions)"/>.</summary>
    /// <param name="pages">The pages.</param>
    /// <param name="options">The resolution and background.</param>
    /// <returns>One PNG file per page, in order, or the first error.</returns>
    public static Result<ImmutableArray<ImmutableArray<byte>>, Error> ToPngPages(this PageDocument pages, RasterOptions options) =>
        PageRasterizer.RenderPageByPage(pages, options).OnSuccessBind(drawn =>
        {
            var files = ImmutableArray.CreateBuilder<ImmutableArray<byte>>(pages.Pages.Count);
            foreach (var page in drawn)
            {
                var file = page.OnSuccessBind(Png);
                if (file.IsFailure)
                {
                    return Result<ImmutableArray<ImmutableArray<byte>>, Error>.Failure(file.Error);
                }

                files.Add(file.Value);
            }

            return Result<ImmutableArray<ImmutableArray<byte>>, Error>.Success(files.MoveToImmutable());
        });

    /// <summary>Draws every page of a document as pixels: <see cref="ToPages(Document, FontSet)"/>, then the raster back-end,
    /// all pages at once within <see cref="RasterOptions.MaxTotalPixels"/> (<see cref="ToImages(PageDocument, RasterOptions)"/>).</summary>
    /// <param name="document">The document.</param>
    /// <param name="fonts">The fonts the document may use.</param>
    /// <param name="options">The resolution and background.</param>
    /// <returns>One image per page (8-bit RGBA, sRGB), in order, or the error.</returns>
    /// <exception cref="ArgumentNullException">The document or the font set is null.</exception>
    public static Result<ImmutableArray<RgbaImage>, Error> ToImages(this Document document, FontSet fonts, RasterOptions options) =>
        document.ToImages(fonts, options, DocumentRenderOptions.Default);

    /// <summary>Draws every page of a document as pixels as <see cref="ToImages(Document, FontSet, RasterOptions)"/>
    /// does, with options of its own (<see cref="ToPages(Document, FontSet, DocumentRenderOptions)"/>).</summary>
    /// <param name="document">The document.</param>
    /// <param name="fonts">The fonts the document may use.</param>
    /// <param name="options">The resolution and background.</param>
    /// <param name="renderOptions">The page limit.</param>
    /// <returns>One image per page (8-bit RGBA, sRGB), in order, or the error.</returns>
    /// <exception cref="ArgumentNullException">The document, the font set or the render options are null.</exception>
    public static Result<ImmutableArray<RgbaImage>, Error> ToImages(this Document document, FontSet fonts, RasterOptions options, DocumentRenderOptions renderOptions) =>
        Laid(document, fonts, renderOptions).OnSuccessBind(laid => laid.Pages.ToImages(options).MapError(error => RenderErrors.ImagePlace(error, laid.Model)));

    /// <summary>Draws every page of laid-out pages as pixels (<see cref="PageRasterizer"/>). All images are held at once,
    /// so the pages together may have at most <see cref="RasterOptions.MaxTotalPixels"/> pixels (default
    /// <see cref="RasterOptions.DefaultMaxTotalPixels"/>, 1 GiB of pixels); <see cref="ToPngPages(PageDocument, RasterOptions)"/>
    /// holds one page at a time.</summary>
    /// <param name="pages">The pages.</param>
    /// <param name="options">The resolution, background and the most pixels of all pages together.</param>
    /// <returns>One image per page (8-bit RGBA, sRGB), in order, or the error: <c>Documents.Raster.TooManyPixels</c>
    /// before any page is drawn when the pages have more pixels together than the limit.</returns>
    public static Result<ImmutableArray<RgbaImage>, Error> ToImages(this PageDocument pages, RasterOptions options) =>
        PageRasterizer.Render(pages, options);

    // An RgbaImage always matches its size and holds at most 2^26 pixels, so the encoder does not refuse it.
    private static Result<ImmutableArray<byte>, Error> Png(RgbaImage image) => ImageEncoder.EncodePng(image.Width, image.Height, image.Pixels.AsSpan());
}
