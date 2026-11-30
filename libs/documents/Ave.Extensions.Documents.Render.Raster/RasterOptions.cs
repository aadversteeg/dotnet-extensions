using Ave.Extensions.Documents.Core;

namespace Ave.Extensions.Documents.Render.Raster;

/// <summary>
/// How a page is turned into pixels. A value: nothing is read from the machine, so the same page and options always
/// give the same pixels.
/// </summary>
/// <param name="Resolution">Pixels per inch (a point is 1/72 inch): 96 is a screen's nominal resolution, 300 a print
/// preview's. A point is then <c>Resolution / 72</c> pixels, so a pixel covers <c>72 / Resolution</c> points of the page
/// (0.75 pt at 96); the image is ⌈page width × Resolution / 72⌉ by ⌈page height × Resolution / 72⌉ pixels.</param>
public sealed record RasterOptions(double Resolution = 96)
{
    /// <summary>The opaque colour the page is painted with first, as paper; null for transparent pixels. White unless
    /// set.</summary>
    public Color? Background { get; init; } = Color.White;

    /// <summary>
    /// The default of <see cref="MaxTotalPixels"/>: 2^28 pixels, 1 GiB of pixels at 4 bytes each. That is 301 A4 pages
    /// at 96 pixels per inch, 534 at 72 and 30 at 300.
    /// </summary>
    public const long DefaultMaxTotalPixels = 1L << 28;

    /// <summary>
    /// The most pixels all pages of a document may have together when they are drawn at once
    /// (<see cref="PageRasterizer.Render(PageModel.PageDocument, RasterOptions)"/>, which returns every page's image, so
    /// all of them are held at the same time; default <see cref="DefaultMaxTotalPixels"/>). The sum of width × height
    /// of the pages at <see cref="Resolution"/> is taken before anything is drawn, and a larger one is refused with
    /// <c>Documents.Raster.TooManyPixels</c> (a page that alone is too large is refused as such, with
    /// <c>Documents.Raster.TooLarge</c>). Raise it to draw more at once, or draw one page at a time
    /// (<see cref="PageRasterizer.RenderPageByPage(PageModel.PageDocument, RasterOptions)"/>). Every call validates it,
    /// and refuses a value below 1 (<c>Documents.Raster.InvalidOptions</c>); the calls that draw one page, or one page at a
    /// time, do not apply it.
    /// </summary>
    public long MaxTotalPixels { get; init; } = DefaultMaxTotalPixels;
}
