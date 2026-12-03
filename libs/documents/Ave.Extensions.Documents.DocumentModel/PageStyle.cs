using Ave.Extensions.Documents.Core;

namespace Ave.Extensions.Documents.DocumentModel;

/// <summary>
/// The page box (CSS Paged Media 3 §3): the size of the sheet, the margins around the page area, and what is
/// repeated on every page (the page template). The page area is the size minus the margins; the header and footer
/// areas are taken from its top and bottom, and the document's root box is laid out in what is left.
/// </summary>
/// <param name="Width">The page width (the first value of the CSS <c>size</c> property).</param>
/// <param name="Height">The page height.</param>
/// <param name="Margins">The page margins.</param>
public sealed record PageStyle(Length Width, Length Height, Edges Margins)
{
    /// <summary>The template of every page, unless <see cref="FirstPage"/>, <see cref="LastPage"/> or <see cref="OnlyPage"/>
    /// overrides it.</summary>
    public PageTemplate Template { get; init; } = PageTemplate.Empty;

    /// <summary>The template of the first page (CSS Paged Media 3 §4.2.2, the <c>:first</c> page pseudo-class), or null
    /// when page 1 uses <see cref="Template"/>. A document of one page uses it too, unless <see cref="OnlyPage"/> is set.</summary>
    public PageTemplate? FirstPage { get; init; }

    /// <summary>
    /// The template of the last page of a document of two pages or more, or null when that page uses
    /// <see cref="Template"/>. Which page is the last is known only once the body is laid out, so the header and footer of
    /// this template must take the height they take on the pages without it: the model check refuses a last-page
    /// template whose header or footer heights are not fixed, or differ from those of <see cref="Template"/>; with them,
    /// the template cannot change the number of pages.
    /// </summary>
    public PageTemplate? LastPage { get; init; }

    /// <summary>
    /// The template of the page of a document of one page, or null when that page uses <see cref="FirstPage"/> (or
    /// <see cref="Template"/> without it). As for <see cref="LastPage"/>, its header and footer heights must be fixed and
    /// those of the first page's template, so that it cannot change the number of pages.
    /// </summary>
    public PageTemplate? OnlyPage { get; init; }

    /// <summary>
    /// How much smaller than the body's area the clip of <see cref="BodyClip.BodyArea"/> is: <see cref="Size.Width"/> at
    /// its right edge, <see cref="Size.Height"/> at its bottom edge; none by default. A front-end that lays the page area
    /// out larger than the page area it clips to sets it: Chromium 159 lays a page out in a page area rounded up to whole
    /// CSS pixels and clips the body to the page area's own size from the same start (measured, <c>tools/reference/chromium</c>:
    /// 10 pt margins on a 300 pt page, case <c>mf4-line-0</c>, lay out 280.5 pt from 9.75 pt and clip at 289.758, which is
    /// 280 pt; 20 pt margins, <c>b2-split-row</c>, clip at 280.266 and 180.270 where the area ends at 280.5 and 180.75;
    /// 1 cm on A4, the timesheets, at 567.105). Each part is finite and 0 or more. Where the body is clipped, each part is
    /// also smaller than the body's area: an inset that leaves NO area to show is refused, by the model check against the
    /// page area less a fixed header and footer height (<see cref="ModelCheck"/>), by layout at the page where a header or
    /// footer of measured height leaves less body height than the inset. Any area left is the caller's wish and accepted,
    /// even one too small to show a glyph.
    /// </summary>
    public Size BodyClipInset { get; init; }

    /// <summary>The width of the page area: width minus left and right margin.</summary>
    public Length AreaWidth => Width - Margins.Horizontal;

    /// <summary>The height of the page area: height minus top and bottom margin.</summary>
    public Length AreaHeight => Height - Margins.Vertical;

    /// <summary>The template of a page that is not known to be the last: <see cref="FirstPage"/> for page 1 when set, else
    /// <see cref="Template"/>.</summary>
    /// <param name="pageNumber">The page number, from 1.</param>
    /// <returns>The template.</returns>
    public PageTemplate TemplateFor(int pageNumber) => pageNumber == 1 && FirstPage is { } first ? first : Template;

    /// <summary>The template of a page, knowing whether it is the last page: on a document of one page
    /// <see cref="OnlyPage"/>, on the last page of a longer one <see cref="LastPage"/>, each when set; otherwise as
    /// <see cref="TemplateFor(int)"/>.</summary>
    /// <param name="pageNumber">The page number, from 1.</param>
    /// <param name="isLastPage">Whether the page is the document's last.</param>
    /// <returns>The template.</returns>
    public PageTemplate TemplateFor(int pageNumber, bool isLastPage) => (pageNumber, isLastPage) switch
    {
        (1, true) when OnlyPage is { } only => only,
        ( > 1, true) when LastPage is { } last => last,
        _ => TemplateFor(pageNumber),
    };
}

/// <summary>
/// What a page shows besides the document's content: a header area at the top of the page area and a footer area
/// at its bottom. Modelled on the page-margin boxes of CSS Paged Media 3 §5 (content laid out in its own box on every
/// page, with the same layout algorithms as the body), with one deliberate difference, as in RDL and Typst: the areas
/// are taken out of the page area, not placed in the page margins, so their height can follow their content.
/// </summary>
/// <param name="Header">The header area, or null for none.</param>
/// <param name="Footer">The footer area, or null for none.</param>
public sealed record PageTemplate(PageArea? Header, PageArea? Footer)
{
    /// <summary>No header and no footer.</summary>
    public static PageTemplate Empty { get; } = new(null, null);
}

/// <summary>
/// The content of a header or footer area and its height.
/// </summary>
/// <param name="Content">The area's content: a box laid out as the root of its own block formatting context, as wide
/// as the page area. It may contain page counters.</param>
/// <param name="Height">A fixed height for the area, or null to take the height of the content (including its
/// margins). Content taller than a fixed height is an error, never clipped, unless the profile cuts it
/// (<see cref="LayoutProfile.PageAreaOverflow"/>).</param>
public sealed record PageArea(Box Content, Length? Height)
{
    /// <summary>
    /// How far the area starts before the page area's start edge, in the page margin: the area is this much wider than
    /// the page area and ends at the same end edge. Zero (the default) for an area exactly as wide as the page area. The
    /// HTML front-end sets it for the rows of page-margin boxes: Chromium 159 lays them out from the smaller of the left
    /// page margin cut to 1/64 CSS px and the page area's start, that margin rounded to a whole pixel (measured on a 50 pt
    /// margin: the row from 49.992 pt, the page area from 50.25 pt, case <c>pm-width</c>; on margins that round down
    /// both from the page area's start, so 0 here, cases <c>pm-start-25mm</c>, <c>pm-start-12pt</c>). At most the start
    /// margin.
    /// </summary>
    public Length StartInMargin { get; init; } = Length.Zero;
}
