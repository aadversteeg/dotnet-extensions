using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Ave.Extensions.Documents.Core;
using Ave.Extensions.Documents.DocumentModel;
using Ave.Extensions.ErrorPaths;
using Ave.Extensions.Functional;

namespace Ave.Extensions.Documents.Layout;

/// <summary>
/// The pagination driver: lays the root box out page after page — the root algorithm is called once per page with the
/// previous page's outgoing break token — until no token is left; applies the page template of each page;
/// and repeats the layout until the page count that computed content shows is the page count it produces.
/// </summary>
public static class Paginator
{
    /// <summary>The most layout passes the page-count fixpoint makes: five, the cap Typst uses for the same fixpoint
    /// (docs/architecture.md, Background).</summary>
    public const int MaxPasses = 5;

    /// <summary>
    /// Lays out the document on as many pages as it needs.
    /// </summary>
    /// <remarks>
    /// <para><b>Fixpoint.</b> A <see cref="CounterRun"/> for the page count needs the number of pages before the pages
    /// exist, and its digits can change line breaks and so the number of pages. So the whole document is laid out with
    /// an assumed count (first 1), and laid out again with the count that pass produced, until a pass produces the
    /// count it assumed, at most <see cref="MaxPasses"/> times. Such a pass is stable: layout is a pure function of the document and
    /// the assumed count, so the next pass would repeat it exactly. Page numbers need no fixpoint: pages are laid out
    /// in order, so each page knows its own number. A document that shows no page count is laid out once; one that does
    /// settles in one pass when it has one page, otherwise in at least two.</para>
    /// <para><b>One body pass.</b> When the page count shows only in header and footer areas and the environment holds
    /// only the engine's own algorithms (one added for a test may read the page count itself), the second pass lays out
    /// only those areas again with the count the first pass produced, and keeps the first pass's body, if every page's
    /// header and footer then take the height they took in the first pass. That is the second pass exactly: the body
    /// reads the page context only through its own page counters (it has no page-count counter here, and a page number
    /// is the same in both passes), and it sees the same height on every page, so it would be laid out the same, on the
    /// same number of pages. When an area's height changes (a wider count wraps a line of it), or laying an area out
    /// with the count fails, the whole second pass runs as above.</para>
    /// <para>Not settling within <see cref="MaxPasses"/> passes is <c>Documents.Layout.NotConverging</c>, with the
    /// source location of the first page-count reference and the page count of every pass.</para>
    /// </remarks>
    /// <param name="environment">The fonts and algorithms.</param>
    /// <param name="document">The document.</param>
    /// <returns>One fragment per page, or the first layout error. The model is checked first (<see cref="ModelCheck"/>:
    /// the value ranges and the nesting limit the front-end enforces), because a model may be built by hand. An algorithm that broke the layout contract (see
    /// <see cref="LayOutPages"/>) gives <see cref="LayoutErrorCodes.EngineDefect"/>: without this check pagination could
    /// loop forever.</returns>
    public static Result<ValueList<PageFragment>, Error> Paginate(LayoutEnvironment environment, StyledDocument document) =>
        Paginated(environment, document).OnSuccessMap(pagination => pagination.Pages);

    /// <summary><see cref="Paginate"/>, with the number of times it laid the body out.</summary>
    /// <param name="environment">The fonts and algorithms.</param>
    /// <param name="document">The document.</param>
    /// <returns>The pages and the body passes, or the first layout error.</returns>
    internal static Result<Pagination, Error> Paginated(LayoutEnvironment environment, StyledDocument document) =>
        ModelCheck.Check(document).OnSuccessBind(checkedDocument => PaginateChecked(environment, checkedDocument));

    /// <summary>The work of <see cref="Paginate"/> on a model that passed <see cref="ModelCheck"/>.</summary>
    private static Result<Pagination, Error> PaginateChecked(LayoutEnvironment environment, StyledDocument document)
    {
        // The document's policies are the ones its front-end chose; every algorithm reads them from the environment. A
        // model without a profile gets the default one. The pagination keeps the lines of the paragraphs it cuts in a store
        // of its own, which ends with it.
        var withProfile = environment with { Profile = document.Profile ?? LayoutProfile.Default, Paragraphs = new ParagraphStore() };
        var page = document.Page;
        if (!(page.AreaWidth.Points > 0 && page.AreaHeight.Points > 0))
        {
            return Result<Pagination, Error>.Failure(
                new Error(DocumentErrorCodes.Input.Invalid.PageSize, "The page margins leave no page area for content.")
                    .With(ErrorMetadataKeys.Value, $"{page.Width}x{page.Height} margin={page.Margins}"));
        }

        // Without a page count shown anywhere, no pass can change what an earlier one laid out: one pass is final.
        if (!PageCountReferences(document).Any())
        {
            return LayOutPages(withProfile, document, pageCount: 1).OnSuccessMap(pass => new Pagination(pass.Pages, 1) { Paragraphs = withProfile.Paragraphs });
        }

        var onlyInAreas = environment.HasOnlyEngineAlgorithms && !PageCountReferences(document.Root).Any();
        var counts = ImmutableArray.CreateBuilder<int>();
        var assumedCount = 1;
        for (var pass = 1; pass <= MaxPasses; pass++)
        {
            var laidOut = LayOutPages(withProfile, document, assumedCount);
            if (laidOut.IsFailure || laidOut.Value.Pages.Count == assumedCount)
            {
                return laidOut.OnSuccessMap(result => new Pagination(result.Pages, pass) { Paragraphs = withProfile.Paragraphs });
            }

            var count = laidOut.Value.Pages.Count;
            if (onlyInAreas && WithAreasRedone(withProfile, document, laidOut.Value, count) is { } settled)
            {
                return Result<Pagination, Error>.Success(new Pagination(settled, pass) { Paragraphs = withProfile.Paragraphs });
            }

            counts.Add(count);
            assumedCount = count;
        }

        return Result<Pagination, Error>.Failure(LayoutErrors.NotConverging(document, counts.ToImmutable()));
    }

    /// <summary>The page-count references of a document, in the header and footer areas first, then the body: what
    /// makes the fixpoint necessary.</summary>
    /// <param name="document">The document.</param>
    /// <returns>The references, in that order.</returns>
    internal static IEnumerable<CounterRun> PageCountReferences(StyledDocument document) =>
        new[] { document.Page.FirstPage, document.Page.Template, document.Page.LastPage, document.Page.OnlyPage }
            .SelectMany(template => new[] { template?.Header, template?.Footer })
            .Select(area => area?.Content)
            .OfType<Box>()
            .Append(document.Root)
            .SelectMany(PageCountReferences);

    private static IEnumerable<CounterRun> PageCountReferences(Box box) =>
        Descendants(box).OfType<CounterRun>().Where(run => run.Counter == PageCounter.PageCount);

    private static IEnumerable<Node> Descendants(Node node) => node switch
    {
        Box box => [box, .. box.Children.SelectMany(Descendants)],
        InlineGroup group => [group, .. group.Children.SelectMany(Descendants)],
        _ => [node],
    };

    /// <summary>
    /// One layout pass: every page with the given page count. Each page is the page style's size. Its page area (the
    /// page minus its margins, CSS Paged Media 3 §3: "The content area of a page box is called the page area") holds, from the top, the template's header area, the body and
    /// the footer area. The areas are laid out first (they may show the page number), and the root box goes in the
    /// height they leave, as the root of the block formatting context, with its own margins inside. The areas come from
    /// the template of a page not known to be the last (<see cref="PageStyle.TemplateFor(int)"/>); the page whose body
    /// leaves no continuation is the last, and its areas are laid out again from its own template
    /// (<see cref="PageStyle.TemplateFor(int, bool)"/>) when that is another one. Their heights are those the body was laid
    /// out in (the model check), so the last page's template never changes the number of pages.
    /// </summary>
    /// <remarks>An algorithm that reports NoRoom at the start of a page, or returns the token it was given, broke the
    /// layout contract: <see cref="LayoutErrorCodes.EngineDefect"/>, a defect of the engine, never an answer for a
    /// document.</remarks>
    private static Result<Pass, Error> LayOutPages(LayoutEnvironment environment, StyledDocument document, int pageCount)
    {
        var page = document.Page;
        var pageSize = new Size(page.Width.Points, page.Height.Points);
        var (areaWidth, areaHeight) = (page.AreaWidth.Points, page.AreaHeight.Points);
        var pages = ImmutableArray.CreateBuilder<PageFragment>();
        var areaHeights = ImmutableArray.CreateBuilder<(double Header, double Footer)>();
        var counts = environment.Profile.MonolithicOverflow == MonolithicOverflow.Slice;
        var slices = 0;
        BreakToken? token = null;
        do
        {
            // The page limit of the render call: stop before the first page past it, not after laying it out.
            if (pages.Count >= environment.MaxPages)
            {
                return Result<Pass, Error>.Failure(LayoutErrors.TooManyPages(document.Root, environment.MaxPages));
            }

            var number = pages.Count + 1;
            var onPage = environment.OnPage(new PageContext(number, pageCount));
            var template = page.TemplateFor(number);
            var areas = PageAreas.LayOut(onPage, template, areaWidth, areaHeight);
            if (areas.IsFailure)
            {
                return Result<Pass, Error>.Failure(areas.Error);
            }

            var (header, footer) = areas.Value;
            var bodyHeight = areaHeight - header.Height - footer.Height;
            if (!(bodyHeight > 0))
            {
                return Result<Pass, Error>.Failure(LayoutErrors.NoBodyArea(template, number));
            }

            // A header or footer of measured height is known only here: the body clip's inset may leave none of the body.
            if (environment.Profile.BodyClip == BodyClip.BodyArea && !(bodyHeight - page.BodyClipInset.Height > 0))
            {
                return Result<Pass, Error>.Failure(LayoutErrors.NoBodyArea(template, number, bodyHeight, page.BodyClipInset.Height));
            }

            // The root establishes the block formatting context, so its margins never collapse with its
            // children's (CSS 2.1 §8.3.1). Its top margin belongs to its first fragment only (slice, CSS
            // Fragmentation 3 §5.4); on later pages the root continues at the top of the body area. Below its top margin
            // the root does not start the page, so content that does not fit there moves on (ConstraintSpace).
            var top = token is null ? document.Root.Style.Margin.Top.Points : 0;
            var outcome = InFlowChild.Place(onPage, document.Root, areaWidth, top, bodyHeight, bodyHeight, isAtPageStart: !(top > 0), token, isPageRoot: true);
            if (outcome.IsFailure)
            {
                return Result<Pass, Error>.Failure(outcome.Error);
            }

            if (outcome.Value.HasNoValue)
            {
                // Only the root's own top margin can leave no room for its top border and padding: the root cannot move
                // to another page.
                if (top > 0)
                {
                    return Result<Pass, Error>.Failure(LayoutErrors.DoesNotFit(document.Root, bodyHeight - top));
                }

                return Result<Pass, Error>.Failure(LayoutErrors.EngineDefect(document.Root, "reported no room at the start of a page"));
            }

            var placement = outcome.Value.Value;
            if (placement.Continuation is not null && placement.Continuation == token)
            {
                return Result<Pass, Error>.Failure(LayoutErrors.EngineDefect(document.Root, "made no progress: it returned the break token it was given"));
            }

            // The last page is known here, once its body is laid out: the page without a continuation. Its own template
            // (PageStyle.LastPage, OnlyPage) replaces the areas laid out above; the model check holds its header and footer
            // to the fixed heights of the template it stands in for, so the body laid out in that height stays as it is.
            if (placement.Continuation is null && page.TemplateFor(number, isLastPage: true) is var last && !ReferenceEquals(last, template))
            {
                var lastAreas = PageAreas.LayOut(onPage, last, areaWidth, areaHeight);
                if (lastAreas.IsFailure)
                {
                    return Result<Pass, Error>.Failure(lastAreas.Error);
                }

                if (lastAreas.Value.Header.Height != header.Height || lastAreas.Value.Footer.Height != footer.Height)
                {
                    return Result<Pass, Error>.Failure(LayoutErrors.EngineDefect(document.Root, "gave the last page's header or footer another height than the page's body was laid out in"));
                }

                (header, footer) = lastAreas.Value;
            }

            // The limit per document on slices (MonolithicSlices.MaxSlicesPerDocument); without slicing there are none.
            slices += counts ? MonolithicSlices.Count(placement.Fragment.Fragment) : 0;
            if (slices > MonolithicSlices.MaxSlicesPerDocument)
            {
                return Result<Pass, Error>.Failure(LayoutErrors.TooManySlicesInDocument(document.Root, number, slices));
            }

            var origin = new Point(page.Margins.Left.Points, page.Margins.Top.Points);
            var body = origin + new Point(0, header.Height);
            var clip = new Rect(body, new Size(System.Math.Max(0, areaWidth - page.BodyClipInset.Width), System.Math.Max(0, bodyHeight - page.BodyClipInset.Height)));
            if (number > 1 && InlineBoxPixels.AboveArea(Moved(placement.Fragment, body), body.Y) is { } above)
            {
                return Result<Pass, Error>.Failure(LayoutErrors.InlineBox(above, "it starts a later page and reaches above its page area, where Chromium paints it on both pages; give it no vertical padding or border, or keep its line off the page start"));
            }

            // Inline boxes and bullets go on whole pixels of the page, and gaps around the ink are cut at each line's place on
            // the page, only here, where every line's place on the page is known.
            var policies = InlineBoxPixels.Policies.Of(environment.Profile);
            Result<PlacedFragment, Error>? onPageBody = OnPage(placement.Fragment, body, policies);
            var (onPageHeader, onPageFooter) = AreasOnPage(header, footer, origin, areaHeight, policies);
            if (new[] { onPageBody, onPageHeader, onPageFooter }.FirstOrDefault(result => result is { IsFailure: true }) is { } failed)
            {
                return Result<Pass, Error>.Failure(failed.Error);
            }

            pages.Add(new PageFragment(
                pageSize,
                onPageBody.Value.Value,
                onPageHeader?.Value,
                onPageFooter?.Value,
                environment.Profile.BodyClip == BodyClip.BodyArea ? clip : null));
            areaHeights.Add((header.Height, footer.Height));
            token = placement.Continuation;
        }
        while (token is not null);

        return Result<Pass, Error>.Success(new Pass(pages.ToImmutable(), areaHeights.ToImmutable()));
    }

    /// <summary>
    /// The pages of a pass with their header and footer areas laid out again for another page count, and the body
    /// kept; null when that is not the pass the count would give: an area of some page takes another height than in
    /// the pass (the body would get another height there), or laying an area out or putting it on its page fails
    /// (the full pass then reports the failure where it occurs). See <see cref="Paginate"/>, "One body pass".
    /// </summary>
    /// <param name="environment">The fonts and algorithms, with the document's profile.</param>
    /// <param name="document">The document; its body shows no page count.</param>
    /// <param name="pass">A pass laid out with another page count.</param>
    /// <param name="pageCount">The page count to lay the areas out with.</param>
    /// <returns>The pages, or null.</returns>
    private static ValueList<PageFragment>? WithAreasRedone(LayoutEnvironment environment, StyledDocument document, Pass pass, int pageCount)
    {
        var page = document.Page;
        var (areaWidth, areaHeight) = (page.AreaWidth.Points, page.AreaHeight.Points);
        var origin = new Point(page.Margins.Left.Points, page.Margins.Top.Points);
        var policies = InlineBoxPixels.Policies.Of(environment.Profile);
        var pages = ImmutableArray.CreateBuilder<PageFragment>(pass.Pages.Count);
        for (var index = 0; index < pass.Pages.Count; index++)
        {
            var number = index + 1;
            var areas = PageAreas.LayOut(environment.OnPage(new PageContext(number, pageCount)), page.TemplateFor(number, isLastPage: number == pass.Pages.Count), areaWidth, areaHeight);
            if (areas.IsFailure || areas.Value.Header.Height != pass.AreaHeights[index].Header || areas.Value.Footer.Height != pass.AreaHeights[index].Footer)
            {
                return null;
            }

            var (onPageHeader, onPageFooter) = AreasOnPage(areas.Value.Header, areas.Value.Footer, origin, areaHeight, policies);
            if (onPageHeader is { IsFailure: true } || onPageFooter is { IsFailure: true })
            {
                return null;
            }

            pages.Add(pass.Pages[index] with { Header = onPageHeader?.Value, Footer = onPageFooter?.Value });
        }

        return pages.MoveToImmutable();
    }

    /// <summary>A page's header and footer put on the page: the header at the top of the page area, the footer at its
    /// bottom, inline boxes on whole pixels as the profile says.</summary>
    private static (Result<PlacedFragment, Error>? Header, Result<PlacedFragment, Error>? Footer) AreasOnPage(
        PageAreas.Area header, PageAreas.Area footer, Point origin, double areaHeight, InlineBoxPixels.Policies policies) =>
        (header.Fragment is { } headerFragment ? OnPage(headerFragment, origin, policies) : null,
            footer.Fragment is { } footerFragment ? OnPage(footerFragment, origin + new Point(0, areaHeight - footer.Height), policies) : null);

    /// <summary>A fragment moved to its place on the page, its inline boxes and bullets on whole pixels of the page
    /// and gaps around the ink cut there, as the policies say.</summary>
    private static Result<PlacedFragment, Error> OnPage(PlacedFragment fragment, Point by, InlineBoxPixels.Policies policies) =>
        policies.None ? Result<PlacedFragment, Error>.Success(Moved(fragment, by)) : InlineBoxPixels.Snap(Moved(fragment, by), policies, by);

    /// <summary>The pages of a document, and how many times the paginator laid its body out to settle them.</summary>
    /// <param name="Pages">One fragment per page.</param>
    /// <param name="BodyPasses">The body layouts: 1 without a page count, otherwise the passes of the fixpoint.</param>
    internal sealed record Pagination(ValueList<PageFragment> Pages, int BodyPasses)
    {
        /// <summary>The store of cut paragraphs the pagination used (<see cref="ParagraphStore"/>).</summary>
        public ParagraphStore Paragraphs { get; init; } = ParagraphStore.None;
    }

    /// <summary>One layout pass: its pages, and the height the header and footer areas took on each.</summary>
    private sealed record Pass(ValueList<PageFragment> Pages, ImmutableArray<(double Header, double Footer)> AreaHeights);

    private static PlacedFragment Moved(PlacedFragment fragment, Point by) => fragment with { Offset = fragment.Offset + by };
}
