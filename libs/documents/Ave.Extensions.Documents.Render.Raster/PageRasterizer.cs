using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Runtime.CompilerServices;
using Ave.Extensions.Documents.Core;
using Ave.Extensions.Documents.Graphics;
using Ave.Extensions.Documents.Images;
using Ave.Extensions.Documents.PageModel;
using Ave.Extensions.ErrorPaths;
using Ave.Extensions.Functional;

namespace Ave.Extensions.Documents.Render.Raster;

/// <summary>
/// The raster back-end: a page of the page model in, its pixels out. The same page model the PDF back-end writes, with
/// the same contract (<see cref="PageModelRules"/>), drawn in plain managed code: glyphs as their outlines filled at their
/// exact positions (no hinting, no snapping to pixels), rectangles, and images with an exact box filter, every edge
/// anti-aliased by the exact area it covers (Ave.Extensions.Documents.Graphics). Structure and artifact markers say what
/// content means; they draw nothing and are passed over.
/// </summary>
public static class PageRasterizer
{
    /// <summary>
    /// Draws one page. Page coordinates (points, y down) map to pixels by the factor <c>Resolution / 72</c>; pixel (i, j)
    /// covers the page from (i, j) to (i + 1, j + 1) pixel units.
    /// </summary>
    /// <param name="page">The page.</param>
    /// <param name="options">The resolution and background.</param>
    /// <returns>The pixels (8-bit RGBA, sRGB, alpha not premultiplied), or an error: the page model's contract
    /// (<c>Documents.Raster.InvalidPageModel</c>), the options (<c>InvalidOptions</c>), the size (<c>TooLarge</c>), an image
    /// too far from the page's origin to be drawn exactly (<c>ImageOutOfReach</c>), a glyph outline or an image that
    /// cannot be decoded (<c>Documents.Font.Parse.*</c>, <c>Documents.Image.*</c>), or a fill of the canvas that fails
    /// (<c>Documents.Graphics.TooMuchWork</c>, <c>Documents.Graphics.InexactCoverage</c>, see <see cref="Canvas.Fill"/>):
    /// both kinds of fill error leave by one path, the canvas's result handed back unchanged by the painter and by this
    /// call, and the canvas they leave behind is dropped.</returns>
    public static Result<RgbaImage, Error> Render(Page page, RasterOptions options) =>
        Checked(options, code => PageModelRules.Check(page, code))
            .OnSuccessBind(checkedPage => Draw(checkedPage, options, new PagePainter.Images()));

    /// <summary>Draws every page of a document, after checking the whole document by the contract and the pixels of all
    /// pages together (<see cref="RasterOptions.MaxTotalPixels"/>: the images are returned together, so they are all held
    /// at once). Each distinct image is decoded once for all pages. <see cref="RenderPageByPage(PageDocument, RasterOptions)"/>
    /// draws the same pages one at a time.</summary>
    /// <param name="document">The page document.</param>
    /// <param name="options">The resolution, background and the most pixels of all pages together.</param>
    /// <returns>One image per page, in order, or the first error. Before any page is drawn: <c>Documents.Raster.TooLarge</c>
    /// for the first page that alone has more pixels than one page may have, then <c>Documents.Raster.TooManyPixels</c>
    /// when the pages together have more pixels than <see cref="RasterOptions.MaxTotalPixels"/>; or an error of
    /// <see cref="Render(Page, RasterOptions)"/>.</returns>
    public static Result<ImmutableArray<RgbaImage>, Error> Render(PageDocument document, RasterOptions options) =>
        Checked(options, code => PageModelRules.Check(document, code))
            .OnSuccessBind(checkedDocument => FitsAtOnce(checkedDocument, options))
            .OnSuccessBind(checkedDocument =>
            {
                var images = ImmutableArray.CreateBuilder<RgbaImage>(checkedDocument.Pages.Count);
                foreach (var drawn in new PagesOneByOne(checkedDocument, options, NewBudget))
                {
                    if (drawn.IsFailure)
                    {
                        return Result<ImmutableArray<RgbaImage>, Error>.Failure(drawn.Error);
                    }

                    images.Add(drawn.Value);
                }

                return Result<ImmutableArray<RgbaImage>, Error>.Success(images.MoveToImmutable());
            });

    /// <summary>
    /// Draws the pages of a document one at a time, each when the caller asks for it: a sequence that draws page n when
    /// it is moved to its n-th element, so reaching page n draws the pages before it too (<c>Skip(50).First()</c> draws
    /// 51 pages; for one page, <see cref="Render(PageDocument, int, RasterOptions)"/> draws that page alone). The options
    /// and the whole document (by the contract) are checked once, before
    /// the sequence is handed out. One pass over the sequence (one enumerator) is one run: the images it decodes are
    /// kept for all pages of that run, decoded and charged once each, and its decoded-image budget and its failed-decode
    /// budget count the whole document, as for <see cref="Render(PageDocument, RasterOptions)"/>; another pass is another
    /// run and decodes them again.
    /// </summary>
    /// <remarks>
    /// The run holds the decoded images and one page's pixels: drawing a page lets go of the page handed out before it.
    /// <see cref="RasterOptions.MaxTotalPixels"/> is not applied (a value below 1 is still refused), since the run itself
    /// never holds two pages at once. What the caller keeps is the caller's, and no limit bounds it: a caller who keeps
    /// every image (a <c>ToList()</c>, say) holds all pages at once, as many pixels as <see cref="Render(PageDocument, RasterOptions)"/>
    /// would have refused. A page above the size of one page is refused when it is reached. To stop early, stop moving and dispose the enumerator (a <c>foreach</c> does that when it is left): the
    /// run then lets go of its decoded images and of the last page it handed out, and draws nothing more.
    /// </remarks>
    /// <param name="document">The page document.</param>
    /// <param name="options">The resolution and background.</param>
    /// <returns>The pages to draw, or an error before any page is drawn: the options (<c>Documents.Raster.InvalidOptions</c>)
    /// or the contract (<c>Documents.Raster.InvalidPageModel</c>). Each element is one page's pixels or that page's error
    /// (an error of <see cref="Render(Page, RasterOptions)"/>, or of the run's budget of decoded images); an error is the
    /// last element: the run ends there, and the pages before it were handed out.</returns>
    public static Result<IEnumerable<Result<RgbaImage, Error>>, Error> RenderPageByPage(PageDocument document, RasterOptions options) =>
        RenderPageByPage(document, options, NewBudget);

    /// <summary><see cref="RenderPageByPage(PageDocument, RasterOptions)"/> with the budget each run starts from (a smaller
    /// one, or one a test reads, in tests).</summary>
    internal static Result<IEnumerable<Result<RgbaImage, Error>>, Error> RenderPageByPage(PageDocument document, RasterOptions options, Func<ImagePixelBudget> budget) =>
        Checked(options, _ => CheckedOnce(document).Outcome)
            .OnSuccessMap(checkedDocument => (IEnumerable<Result<RgbaImage, Error>>)new PagesOneByOne(checkedDocument, options, budget));

    private static ImagePixelBudget NewBudget() => new();

    /// <summary>
    /// Draws one page of a document, after checking the whole document by the contract (so a page drawn alone is refused
    /// for the same reasons as the document it belongs to). The check is made once for each document instance and its
    /// outcome kept while the instance lives, so drawing the pages of a document one call each costs one check in all.
    /// Each call decodes the images of its page anew and charges them to a budget of its own; to draw all pages,
    /// <see cref="RenderPageByPage(PageDocument, RasterOptions)"/> decodes each image once and counts the budget for the
    /// whole document. <see cref="RasterOptions.MaxTotalPixels"/> is validated (a value below 1 is refused) and not
    /// applied: the call holds one page.
    /// </summary>
    /// <param name="document">The page document.</param>
    /// <param name="pageNumber">The page, counting from 1.</param>
    /// <param name="options">The resolution and background.</param>
    /// <returns>The page's pixels, <c>Documents.Raster.PageNotFound</c> for a number outside 1 to the page count, or an
    /// error of <see cref="Render(Page, RasterOptions)"/>.</returns>
    public static Result<RgbaImage, Error> Render(PageDocument document, int pageNumber, RasterOptions options) =>
        Checked(options, _ => CheckedOnce(document).Outcome)
            .OnSuccessBind(checkedDocument => pageNumber >= 1 && pageNumber <= checkedDocument.Pages.Count
                ? Draw(checkedDocument.Pages[pageNumber - 1], options, new PagePainter.Images())
                : Result<RgbaImage, Error>.Failure(
                    new Error(RasterErrorCodes.PageNotFound, $"The document has {checkedDocument.Pages.Count} pages; there is no page {pageNumber}.")
                        .With(ErrorMetadataKeys.Value, pageNumber.ToString(CultureInfo.InvariantCulture))));

    /// <summary>The size in pixels of a page at a resolution: ⌈points × resolution / 72⌉ each way.</summary>
    /// <param name="page">The page size in points.</param>
    /// <param name="resolution">Pixels per inch.</param>
    /// <returns>Width and height in pixels (as 64-bit numbers, since a large page at a high resolution may not fit 32
    /// bits). A positive side at a positive resolution is at least 1 pixel, as the formula says, also where the product
    /// is too small for a double and rounds to 0 (a resolution near 5e-324). A page or a resolution that
    /// <see cref="Render(Page, RasterOptions)"/> refuses by the contract or the options (a side not from
    /// <see cref="PageModelRules.MinPageSide"/> to <see cref="PageModelRules.MaxNumber"/>, not a number, or a resolution
    /// that is not a positive finite number) has no image: the answer is (0, 0). A page the contract accepts but too large
    /// to draw gets its size; <see cref="Render(Page, RasterOptions)"/> refuses it with <c>TooLarge</c> and names it.</returns>
    public static (long Width, long Height) PixelSize(Size page, double resolution) =>
        Drawable(page.Width) && Drawable(page.Height) && resolution is > 0 and < double.PositiveInfinity
            ? (Pixels(page.Width, resolution), Pixels(page.Height, resolution))
            : (0, 0);

    /// <summary>A page side the contract accepts (<c>PageModelRules</c>, page size).</summary>
    private static bool Drawable(double side) => side is >= PageModelRules.MinPageSide and <= PageModelRules.MaxNumber;

    private static long Pixels(double points, double resolution)
    {
        var pixels = (long)Math.Ceiling(points * resolution / 72);
        return pixels == 0 && points > 0 && resolution > 0 ? 1 : pixels;
    }

    /// <summary>The outcome of the contract check of each document instance drawn one page at a time, kept as long as the
    /// instance lives. A page document is a value that cannot change, so its outcome cannot either.</summary>
    private static readonly ConditionalWeakTable<PageDocument, CheckedDocument> CheckedDocuments = new();

    /// <summary>The outcome of the contract check of one document instance.</summary>
    internal sealed record CheckedDocument(Result<PageDocument, Error> Outcome);

    /// <summary>The contract check of a document, made once per instance: the same instance asked again gets the same
    /// outcome object.</summary>
    internal static CheckedDocument CheckedOnce(PageDocument document) =>
        document is null
            ? new CheckedDocument(PageModelRules.Check(document!, RasterErrorCodes.InvalidPageModel))
            : CheckedDocuments.GetValue(document, candidate => new CheckedDocument(PageModelRules.Check(candidate, RasterErrorCodes.InvalidPageModel)));

    /// <summary>The pixels of all pages of a document together at the options' resolution, refused above
    /// <see cref="RasterOptions.MaxTotalPixels"/>. A page that alone has more pixels than one page may have is refused
    /// first, as drawing it would refuse it (<c>TooLarge</c>), so the limit of all pages speaks only where each page could
    /// be drawn. Each page then has at most <see cref="Canvas.MaxPixels"/> pixels and there are at most
    /// <see cref="int.MaxValue"/> pages, so the sum fits 64 bits.</summary>
    internal static Result<PageDocument, Error> FitsAtOnce(PageDocument document, RasterOptions options)
    {
        var total = 0L;
        foreach (var page in document.Pages)
        {
            var (width, height) = PixelSize(page.Size, options.Resolution);
            if (!FitsOnePage(width, height))
            {
                return Result<PageDocument, Error>.Failure(TooLarge(width, height, options));
            }

            total += width * height;
        }

        if (total <= options.MaxTotalPixels)
        {
            return Result<PageDocument, Error>.Success(document);
        }

        var pixels = total.ToString(CultureInfo.InvariantCulture);
        return Result<PageDocument, Error>.Failure(
            new Error(RasterErrorCodes.TooManyPixels, $"The {document.Pages.Count} pages have {pixels} pixels together at {options.Resolution.ToString(CultureInfo.InvariantCulture)} pixels per inch; drawn at once they may have at most {options.MaxTotalPixels.ToString(CultureInfo.InvariantCulture)}. Raise the limit with {MaxTotalPixelsOption} (default {RasterOptions.DefaultMaxTotalPixels.ToString(CultureInfo.InvariantCulture)}), or draw one page at a time with ToPngPages or PageRasterizer.RenderPageByPage.")
                .With(ErrorMetadataKeys.Property, MaxTotalPixelsOption)
                .With(ErrorMetadataKeys.Value, pixels));
    }

    private const string MaxTotalPixelsOption = $"{nameof(RasterOptions)}.{nameof(RasterOptions.MaxTotalPixels)}";

    /// <summary>The one check every entry point makes: the options, then the page model's contract (by the shared
    /// <see cref="PageModelRules"/>, reported under <c>Documents.Raster.InvalidPageModel</c>).</summary>
    private static Result<T, Error> Checked<T>(RasterOptions? options, Func<ErrorCode, Result<T, Error>> contract) =>
        CheckOptions(options).OnSuccessBind(_ => contract(RasterErrorCodes.InvalidPageModel));

    private static Result<RasterOptions, Error> CheckOptions(RasterOptions? options) =>
        options is { Resolution: > 0 and < double.PositiveInfinity, MaxTotalPixels: < 1 }
            ? Result<RasterOptions, Error>.Failure(
                new Error(RasterErrorCodes.InvalidOptions, $"{MaxTotalPixelsOption} must be at least 1; it is {options.MaxTotalPixels.ToString(CultureInfo.InvariantCulture)}.")
                    .With(ErrorMetadataKeys.Property, MaxTotalPixelsOption)
                    .With(ErrorMetadataKeys.Value, options.MaxTotalPixels.ToString(CultureInfo.InvariantCulture)))
            : options is { Resolution: > 0 and < double.PositiveInfinity }
            ? Result<RasterOptions, Error>.Success(options)
            : Result<RasterOptions, Error>.Failure(
                new Error(RasterErrorCodes.InvalidOptions, $"The resolution must be a positive finite number of pixels per inch; it is {options?.Resolution.ToString(CultureInfo.InvariantCulture) ?? "missing"}.")
                    .With(ErrorMetadataKeys.Value, options?.Resolution.ToString(CultureInfo.InvariantCulture) ?? "null"));

    private static Result<RgbaImage, Error> Draw(Page page, RasterOptions options, PagePainter.Images images)
    {
        var (width, height) = PixelSize(page.Size, options.Resolution);
        if (!FitsOnePage(width, height))
        {
            return Result<RgbaImage, Error>.Failure(TooLarge(width, height, options));
        }

        return Canvas.Create((int)width, (int)height, options.Background)
            .OnSuccessBind(canvas => PagePainter.Paint(page, canvas, options.Resolution / 72, images).OnSuccessMap(_ => canvas.ToImage()));
    }

    // Each side is checked on its own first, so the product cannot overflow (a side converts to at most long.MaxValue).
    private static bool FitsOnePage(long width, long height) =>
        width <= Canvas.MaxPixels && height <= Canvas.MaxPixels && width * height <= Canvas.MaxPixels;

    private static Error TooLarge(long width, long height, RasterOptions options) =>
        new Error(RasterErrorCodes.TooLarge, $"The page is {width} x {height} pixels at {options.Resolution.ToString(CultureInfo.InvariantCulture)} pixels per inch; the raster back-end draws at most {Canvas.MaxPixels} pixels.")
            .With(ErrorMetadataKeys.Value, $"{width}x{height}");

    /// <summary>The pages of a checked document, drawn one per move of an enumerator; each enumerator is one run with
    /// the decoded images of its own.</summary>
    private sealed class PagesOneByOne(PageDocument document, RasterOptions options, Func<ImagePixelBudget> budget) : IEnumerable<Result<RgbaImage, Error>>
    {
        public IEnumerator<Result<RgbaImage, Error>> GetEnumerator() => new Run(document, options, new PagePainter.Images(budget()));

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        /// <summary>One run: the next page is drawn only after the page handed out before it is let go, and the run ends
        /// after the last page, after an error, or when it is disposed, letting go of its decoded images.</summary>
        private sealed class Run(PageDocument document, RasterOptions options, PagePainter.Images images) : IEnumerator<Result<RgbaImage, Error>>
        {
            private PagePainter.Images? _images = images;
            private int _next;

            public Result<RgbaImage, Error> Current { get; private set; }

            object IEnumerator.Current => Current;

            public bool MoveNext()
            {
                Current = default;
                if (_images is null || _next >= document.Pages.Count)
                {
                    _images = null;
                    return false;
                }

                Current = Draw(document.Pages[_next++], options, _images);
                if (Current.IsFailure)
                {
                    // The error is the last element.
                    _next = document.Pages.Count;
                }

                return true;
            }

            public void Reset() => throw new NotSupportedException("A run cannot start again; ask the sequence for another.");

            public void Dispose()
            {
                _images = null;
                Current = default;
            }
        }
    }
}
