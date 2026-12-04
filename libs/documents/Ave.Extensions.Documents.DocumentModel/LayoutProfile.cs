namespace Ave.Extensions.Documents.DocumentModel;

/// <summary>
/// The layout policies of a document: where CSS leaves the layout a choice, or where the engine offers a choice beside
/// what Chromium prints, the front-end decides, and layout reads the decision here. The policies are bundled per
/// front-end family (docs/architecture.md, "Policies"): the code front-end keeps <see cref="Default"/> unless the author
/// asks otherwise; a front-end that follows the browser sets the values Chromium prints. A value, not a setting: two
/// documents with the same profile are laid out by the same rules.
/// </summary>
public sealed record LayoutProfile
{
    /// <summary>The code front-end's policies: <see cref="MonolithicOverflow.Refuse"/>, <see cref="EmptyRowParts.Avoid"/>,
    /// <see cref="FontMetricRounding.Exact"/>, <see cref="FontSizeRounding.Exact"/>, <see cref="LengthRounding.Exact"/>,
    /// <see cref="SplitLineHalves.Exact"/>, <see cref="TableEndOverflow.EndsOnPage"/>, <see cref="BodyClip.None"/>,
    /// <see cref="CellsBesideSlices.GoOn"/>, <see cref="RepeatedHeaderRows.AboveEverySlice"/>,
    /// <see cref="SliceRestEnd.InsideCell"/>, <see cref="CutRowAlignment.RestAlignedInItsPart"/>,
    /// <see cref="InlineBoxSnapping.Exact"/>, <see cref="MarkerSnapping.Exact"/>, <see cref="InkGapBand.AtText"/>,
    /// <see cref="LineBreakRules.Standard"/>, <see cref="TextAdvances.Shaped"/>, <see cref="TextClip.None"/>, <see cref="GrowthDrift.None"/>, <see cref="PlacedOverflow.Refuse"/>,
    /// <see cref="PageEndLines.Cut"/>, <see cref="PageAreaOverflow.Refuse"/> and <see cref="PageAreaPaintOrder.HeaderBodyFooter"/>.</summary>
    public static LayoutProfile Default { get; } = new();

    /// <summary>What happens to an image or a line box taller than the page area (<see cref="DocumentModel.MonolithicOverflow"/>).</summary>
    public MonolithicOverflow MonolithicOverflow { get; init; } = MonolithicOverflow.Refuse;

    /// <summary>Whether a table row may be cut where a part of it shows nothing (<see cref="DocumentModel.EmptyRowParts"/>).</summary>
    public EmptyRowParts EmptyRowParts { get; init; } = EmptyRowParts.Avoid;

    /// <summary>Whether a font's ascent, descent and line gap are used as they are or rounded to whole pixels as Chromium
    /// rounds them (<see cref="DocumentModel.FontMetricRounding"/>).</summary>
    public FontMetricRounding FontMetricRounding { get; init; } = FontMetricRounding.Exact;

    /// <summary>Whether text is shaped at its font size as it is given or at the two rounded sizes Chromium shapes with
    /// (<see cref="DocumentModel.FontSizeRounding"/>).</summary>
    public FontSizeRounding FontSizeRounding { get; init; } = FontSizeRounding.Exact;

    /// <summary>Whether lengths are kept as they are or put on Chromium's layout unit of 1/64 CSS pixel where Chromium
    /// puts them there (<see cref="DocumentModel.LengthRounding"/>).</summary>
    public LengthRounding LengthRounding { get; init; } = LengthRounding.Exact;

    /// <summary>How thick the half of a grid line is drawn where a page break between table rows splits the line
    /// (<see cref="DocumentModel.SplitLineHalves"/>).</summary>
    public SplitLineHalves SplitLineHalves { get; init; } = SplitLineHalves.Exact;

    /// <summary>Where the part of a table that passes the page end below a row placed whole goes: it ends on the page, or it
    /// continues on the next page and takes its height there (<see cref="DocumentModel.TableEndOverflow"/>).</summary>
    public TableEndOverflow TableEndOverflow { get; init; } = TableEndOverflow.EndsOnPage;

    /// <summary>Whether what a page's body draws past the body's area shows (<see cref="DocumentModel.BodyClip"/>).</summary>
    public BodyClip BodyClip { get; init; } = BodyClip.None;

    /// <summary>Where the other cells of a table row go on, on the pages that go on with the slices of a piece in one of
    /// its cells (<see cref="DocumentModel.CellsBesideSlices"/>).</summary>
    public CellsBesideSlices CellsBesideSlices { get; init; } = CellsBesideSlices.GoOn;

    /// <summary>Where the content of a cell aligned <c>middle</c> or <c>bottom</c> goes on the later pages of a row that a
    /// page break cuts (<see cref="DocumentModel.CutRowAlignment"/>).</summary>
    public CutRowAlignment CutRowAlignment { get; init; } = CutRowAlignment.RestAlignedInItsPart;

    /// <summary>On which later pages of a table its repeated header rows are drawn, where a piece taller than the room
    /// below them is sliced in one of its cells (<see cref="DocumentModel.RepeatedHeaderRows"/>).</summary>
    public RepeatedHeaderRows RepeatedHeaderRows { get; init; } = RepeatedHeaderRows.AboveEverySlice;

    /// <summary>Where the part of a table cell ends that holds nothing but the rest of a piece sliced on an earlier page
    /// (<see cref="DocumentModel.SliceRestEnd"/>).</summary>
    public SliceRestEnd SliceRestEnd { get; init; } = SliceRestEnd.InsideCell;

    /// <summary>Whether the painted edges of an inline box and the text inside it are put on whole pixels
    /// (<see cref="DocumentModel.InlineBoxSnapping"/>).</summary>
    public InlineBoxSnapping InlineBoxSnapping { get; init; } = InlineBoxSnapping.Exact;

    /// <summary>Whether a list item's bullet is drawn where it lies or on whole pixels of the page
    /// (<see cref="DocumentModel.MarkerSnapping"/>).</summary>
    public MarkerSnapping MarkerSnapping { get; init; } = MarkerSnapping.Exact;

    /// <summary>Where the band lies that an underline's or an overline's gaps around the glyphs' ink are cut with, relative
    /// to the text (<see cref="DocumentModel.InkGapBand"/>).</summary>
    public InkGapBand InkGapBand { get; init; } = InkGapBand.AtText;

    /// <summary>Which rules decide where a line may end: the Unicode standard's, or the same with Chromium's departures
    /// (<see cref="DocumentModel.LineBreakRules"/>).</summary>
    public LineBreakRules LineBreakRules { get; init; } = LineBreakRules.Standard;

    /// <summary>Whether text is measured and drawn with the advances it is shaped with, or measured by one rule and drawn by
    /// another as ReportViewer does (<see cref="DocumentModel.TextAdvances"/>).</summary>
    public TextAdvances TextAdvances { get; init; } = TextAdvances.Shaped;

    /// <summary>Whether the lines of a box are drawn whole, or clipped to the box's content box with only the lines that
    /// start inside it (<see cref="DocumentModel.TextClip"/>).</summary>
    public TextClip TextClip { get; init; } = TextClip.None;

    /// <summary>Whether a placed box that grows to its content is exactly as high as its content, or a little higher, as
    /// ReportViewer prints it (<see cref="DocumentModel.GrowthDrift"/>).</summary>
    public GrowthDrift GrowthDrift { get; init; } = GrowthDrift.None;

    /// <summary>Whether a placed box taller than its page is refused, or laid out as one sheet that the pages show part by
    /// part, as ReportViewer prints a report (<see cref="DocumentModel.PlacedOverflow"/>).</summary>
    public PlacedOverflow PlacedOverflow { get; init; } = PlacedOverflow.Refuse;

    /// <summary>Whether a line of a placed box that a page end cuts stays cut, or starts on the next page
    /// (<see cref="DocumentModel.PageEndLines"/>).</summary>
    public PageEndLines PageEndLines { get; init; } = PageEndLines.Cut;

    /// <summary>Whether a page header or footer whose content passes its fixed height is refused, or cut at its edge
    /// (<see cref="DocumentModel.PageAreaOverflow"/>).</summary>
    public PageAreaOverflow PageAreaOverflow { get; init; } = PageAreaOverflow.Refuse;

    /// <summary>Whether a page draws its header, body and footer in that order, or the body first, then the footer, then
    /// the header (<see cref="DocumentModel.PageAreaPaintOrder"/>).</summary>
    public PageAreaPaintOrder PageAreaPaintOrder { get; init; } = PageAreaPaintOrder.HeaderBodyFooter;
}

/// <summary>
/// What a placed box without a placement (the root of a report's body) does when its content needs more than the page:
/// a placed box does not break as a flow does.
/// </summary>
public enum PlacedOverflow
{
    /// <summary>The box never breaks: one taller than its room moves to the next page, and at the top of a page it is
    /// refused (<c>Documents.Layout.DoesNotFit</c>).</summary>
    Refuse,

    /// <summary>
    /// As ReportViewer prints a report (<c>tools/reference/reportviewer</c>, README, "How the reference breaks pages"): the
    /// box is laid out once, as one sheet as high as its content needs, and page n shows the part of it from (n − 1) × H
    /// to n × H at the top left of the body area, where H is the height of the body area; the box prints on the smallest
    /// number of pages whose height holds the lowest new bottom of its children (<c>page-free-below</c>,
    /// <c>page-body-space</c>, <c>page-body-grow-end</c>). Its own background fills the body area on every page and its
    /// centred border (<see cref="BorderPlacement.CentredCutByContainer"/>) is cut by the body area on every page, all four
    /// sides on each (<c>page-body-space</c>). The page ends add only these rules to the places of one page:
    /// <list type="bullet">
    /// <item>An item that crosses a page end is not moved: it is drawn on every page it reaches, whole, and the body area's
    /// clip (<see cref="BodyClip.BodyArea"/>) cuts it; a line of text is drawn on the page that holds its top
    /// (<c>page-free-cross</c>, <c>page-rect-cross</c>, <c>page-rules</c>).</item>
    /// <item>An item that is kept whole (<see cref="BoxStyle.BreakInside"/> <see cref="BreakInside.Avoid"/>, RDL's
    /// <c>KeepTogether</c>) and an image, which is kept whole by itself, start at the page end they cross when they are, as
    /// they would be without page ends, not higher than H; higher, they are cut as any item (<c>page-free-cross-keep</c>,
    /// <c>page-rect-cross-keep</c>, <c>page-keep-limit-h</c>, <c>-over</c>, <c>page-image-cross</c>,
    /// <c>page-image-tall</c>).</item>
    /// <item>What moves or grows at a page end moves the other items by the rule of one page, as growth does
    /// (<c>page-keep-beside</c>, <c>page-side-cross</c>).</item>
    /// </list>
    /// Lines of text that a page end cuts follow <see cref="LayoutProfile.PageEndLines"/>. The pages across of a body
    /// wider than the page area are not built: the RDL front-end refuses such a body.
    /// </summary>
    SheetCutIntoPages,
}

/// <summary>
/// What happens to a line of text in a placed box whose bottom passes a page end, under
/// <see cref="PlacedOverflow.SheetCutIntoPages"/>.
/// </summary>
public enum PageEndLines
{
    /// <summary>The line stays where it is and is cut by the page end, as every other item.</summary>
    Cut,

    /// <summary>
    /// As ReportViewer prints it (<c>tools/reference/reportviewer</c>, README, "Text lines move"): a line whose bottom
    /// would pass a page end by half a thousandth of an inch (0.036 pt) or more starts at that page end, at the top of the
    /// next page, and the lines after it follow it; a line passing it by less stays (<c>page-line-end</c>,
    /// <c>page-line-end-fine</c>: by 0.035 it stays, by 0.036 it moves). A box that grows
    /// (<see cref="Placement.Grows"/>) grows by the distance its lines moved, and that growth moves the items under it as
    /// any growth does (<c>page-tall-text</c>: 287.68 + 10.344 = 298.024; <c>page-grow-push</c>); a box that does not grow
    /// keeps its height while its lines still move (<c>page-no-grow-cut</c>). A line higher than the page is not moved.
    /// </summary>
    MovedPastHalfThousandthInch,
}

/// <summary>
/// What happens to the content of a page header or footer of fixed height (<see cref="PageArea.Height"/>) that needs more
/// than that height.
/// </summary>
public enum PageAreaOverflow
{
    /// <summary>The content is refused (<c>Documents.Layout.DoesNotFit</c>): an area never cuts its content.</summary>
    Refuse,

    /// <summary>
    /// As ReportViewer prints a report's page header and footer (<c>tools/reference/reportviewer</c>, README, "Page header
    /// and footer"): the content of an area of fixed height whose content is a placed box (<c>LayoutAlgorithmId.Placed</c>)
    /// is laid out by the rules of one page, its items growing and pushing as in a body, and the area keeps its height:
    /// what passes its edge is cut there, and the body does not move (<c>page-hf-content</c>: a box of three lines in a
    /// header of 30 grows to 46.552 and shows two lines). The area's own background fills it and its centred border
    /// (<see cref="BorderPlacement.CentredCutByContainer"/>) is cut by it, and its items' centred borders by it too, as a
    /// body's are (<c>page-hf-1</c>). Each area is drawn under a clip to its own box, the area, and a line of text whose top
    /// lies at or below the area's bottom edge is not drawn (<c>page-hf-content</c>). Content whose margins leave it less
    /// than no room in the area is refused as under <see cref="Refuse"/>. Another content, or an
    /// area that takes the height of its content, is laid out as under <see cref="Refuse"/>.
    /// </summary>
    CutAtAreaEdge,
}

/// <summary>
/// The order in which a page draws its body and its header and footer areas.
/// </summary>
public enum PageAreaPaintOrder
{
    /// <summary>The header, then the body, then the footer: the order of the page from top to bottom.</summary>
    HeaderBodyFooter,

    /// <summary>The body first, then the footer, then the header, as ReportViewer draws a page (<c>tools/reference/reportviewer</c>,
    /// README, "Page header and footer": <c>page-hf-1</c>, <c>page-hf-3</c>, their drawing order and clips).</summary>
    BodyFooterHeader,
}

/// <summary>
/// How high a placed box that grows (<see cref="Placement.Grows"/>) is when its content needs its designed height or more.
/// The other boxes keep their designed height under both values.
/// </summary>
public enum GrowthDrift
{
    /// <summary>As high as its content.</summary>
    None,

    /// <summary>
    /// As ReportViewer prints it: a growing box whose content needs its designed height or more is its content plus 0.0001 mm
    /// (0.000283 pt), so every item it pushes moves by that much more; a box whose content needs less keeps its designed
    /// height and adds nothing (<c>tools/reference/reportviewer</c>, README, "Growing and pushing", the drift: in a chain
    /// of boxes designed one line high each lies about 0.0001 mm lower per box above it, cases <c>drift-*</c>; boxes 20 high
    /// for one line of 18.184 pt do not drift, <c>drift-tall</c>). Only a box laid out by flow, inline or image grows so; a
    /// placed container and a table take their height from their children and rows. The README finds 0.000283 to 0.000312
    /// per box in its chains and holds every top to 0.0025 pt with the constant; the constant is all this value adds.
    /// </summary>
    TenThousandthMillimetre,
}

/// <summary>
/// Whether the lines of a box that holds a paragraph are drawn whole, or only inside the box's content box. The lines take
/// the same room, and a box grows the same, under both values; only what is drawn of them changes.
/// </summary>
public enum TextClip
{
    /// <summary>Every line is drawn, also past its box.</summary>
    None,

    /// <summary>
    /// As ReportViewer prints it: the lines of a box are drawn under a clip that is the box's content box, the box less
    /// its padding (the RDL front-end's borders are centred on the box's edges and take no room); in a placed box that does
    /// not grow (<see cref="Placement.Grows"/> false) a line is drawn only when its top lies inside that content box, and
    /// is then cut at its bottom; the lines after it are not drawn (<c>tools/reference/reportviewer</c>, README, "Clip"
    /// and "No <c>CanGrow</c>": case <c>t4-box</c>, content boxes 8, 14, 18 and 26 pt high draw 1, 1, 2 and 2 lines of
    /// 14.184 pt; case <c>layout-push-no-grow</c>, a box of three lines that does not grow draws its first line). A box
    /// without lines has no clip. A table cell is clipped too, but it grows with its lines (the row follows its
    /// paragraph), where ReportViewer keeps a cell without <c>CanGrow</c> at its row's height: not measured by a case the
    /// reader takes.
    /// </summary>
    ContentBox,
}

/// <summary>
/// The advances text is measured with (for where a line breaks, how wide it is and where it is aligned) and the advances
/// its glyphs are drawn with. Under <see cref="Shaped"/> both are the shaper's; the other value is ReportViewer's.
/// </summary>
public enum TextAdvances
{
    /// <summary>Text is measured and drawn with the advances it is shaped with, kerning included.</summary>
    Shaped,

    /// <summary>
    /// As ReportViewer prints it. Measured: a font without a <c>kern</c> table with the shaper's advances, which hold the
    /// pair adjustments of its GPOS <c>kern</c> feature; a font with a <c>kern</c> table without any kerning, also where it
    /// has GPOS kerning (measured once, at 10 pt with nine fonts that the reference folder does not keep, so no case of
    /// the folder repeats it). Drawn: every glyph without kerning, at its advance width in thousandths of an em cut to a
    /// whole number, the width a PDF font's widths array holds; so a kerned line is drawn wider than it was measured, and a
    /// right-aligned kerned line runs past its content box (<c>tools/reference/reportviewer</c>, README, "Drawing": in case
    /// <c>t1-width-14</c> <c>AVAVAV</c> is measured 53.064 pt wide and drawn 56.864 pt wide). The line is placed by its
    /// measured width; the glyphs after the first are drawn at the advances before them. Where a line holds runs of more
    /// than one font, each run starts where the measured runs before it end.
    /// </summary>
    MeasuredKernedDrawnPlain,
}

/// <summary>
/// Which rules decide where a line of text may end (a soft wrap opportunity, CSS Text 3 §5). Mandatory breaks, the
/// white-space properties and atomic inlines act the same under every value, and soft hyphens under the first two; the
/// places between two characters where a line may end differ.
/// </summary>
public enum LineBreakRules
{
    /// <summary>The Unicode Line Breaking Algorithm, UAX #14 revision 57 (Unicode 18.0.0), with its default rules and no
    /// tailoring, as its conformance file LineBreakTest.txt checks it (<c>Typesetting.LineBreaking.UnicodeLineBreaking</c>).</summary>
    Standard,

    /// <summary>
    /// As Chromium prints it: the standard with seven departures (<c>Typesetting.LineBreaking.ChromiumLineBreaking</c>,
    /// where each rule names its measured rows). In words: a middle dot counts as a letter, and so does a character of
    /// class AI in the departures; after a space a line may always break, also before closing
    /// punctuation; between two ASCII characters Chromium decides by a fixed table, so a line does not break after a slash
    /// or a backslash before a letter or a digit (<c>and/or</c>, <c>/usr/local</c>), after <c>!</c> or <c>|</c> between
    /// letters, or between the two plus signs of <c>C++</c>, and it may break after a hyphen in a number (<c>2026-</c>
    /// <c>11-28</c>, <c>REF-2026-0042</c>) but not after a minus sign (<c>-5</c>, <c>12 -34</c>); a line may break after
    /// <c>?</c> in an address; the signs ¢ £ ¤ ¥ ° ± are not held to a number across ASCII punctuation (<c>12/£34</c> may
    /// break after the slash, <c>12/€34</c> may not), and the signs of class PR or PO up to U+00FF may break before
    /// <c>¡</c> and <c>¿</c>; a dash may break before a no-break space; a soft hyphen may break
    /// after a no-break space; an en dash or a figure dash after a space stays with the word (or a sign such as <c>§</c>) after it. Measured against
    /// Chromium's print (<c>tools/reference/chromium</c>): the matrix <c>line-breaks.py</c> (34 223 rows, every one
    /// reproduced with the rules found anew from each line start, as Chromium finds them), and the cases <c>lb-url</c>,
    /// <c>lb-path</c>, <c>lb-date</c>, <c>lb-slash-word</c>, <c>lb-amount</c>, <c>lb-phone</c>, <c>lb-space-closer</c>,
    /// <c>lb-hyphens</c>, <c>lb-dash-space</c>, <c>lb-table</c>, <c>lb-justify</c>, <c>lb-list</c>, <c>lb-middle-dot</c>
    /// and <c>lb-dash-before-sign</c>, where the standard ends lines elsewhere. A limit: the engine finds the places once
    /// for the whole text, Chromium anew from each line's start. That differs only where a hyphen-minus starts a line after
    /// <c>-</c> or <c>?</c>, before a letter beyond ASCII, a character of class AI or a middle dot: in a box narrower than
    /// that hyphen with the piece after it the engine breaks again after the hyphen (476 rows of the matrix; case
    /// <c>lb-dash-before-sign</c>: <c>x-</c> / <c>-</c> / <c>Ωmega</c> for Chromium's <c>x-</c> / <c>-Ωmega</c>), and a
    /// shrink-to-fit width (a table column in the automatic layout, an inline-block) is narrower by the hyphen's width
    /// while every line is equal (case <c>lb-line-start-width</c>: 3.89 pt).
    /// </summary>
    Chromium,

    /// <summary>
    /// As ReportViewer prints it: a table of its own, not the standard with changes
    /// (<c>Typesetting.LineBreaking.ReportViewerLineBreaking</c>, where each row names its measured cases). In words: a
    /// line may end after a space (after the last of several), after <c>! - ? | }</c>, an en dash, an em dash, a soft
    /// hyphen, a zero-width space and a tab, and before <c>( [ {</c>; before <c>$ % + \</c> only after a character that
    /// is not a digit; never between a character and the space after it, and nowhere else: not after a slash, a comma or
    /// a no-break space. A line feed ends a line, a lone carriage return breaks nothing. A soft hyphen is drawn as its
    /// hyphen wherever it stands, at a line's end and inside a line, and counts that hyphen's width (README of
    /// <c>tools/reference/reportviewer</c>, Break places per character: cases <c>breaks-soft-hyphen-widths</c>,
    /// <c>text-soft-hyphen-inside</c>). Characters outside the measured set (other scripts, other dashes and spaces) are no
    /// place to end a line: not measured. With <see cref="TextStyle.OverflowWrap"/> <see cref="Core.OverflowWrap.Anywhere"/> a
    /// word wider than its box is cut between characters as the reference cuts it.
    /// </summary>
    ReportViewer,
}

/// <summary>
/// Where the band lies, relative to the glyphs, that the gaps of an underline or an overline around the glyphs' ink are
/// cut with (<c>text-decoration-skip-ink: auto</c>, THE RULE FOR THE GAPS AROUND A GLYPH'S INK). The line itself is
/// painted at the same place under both values; only its gaps move.
/// </summary>
public enum InkGapBand
{
    /// <summary>The band lies where the line is drawn below the text.</summary>
    AtText,

    /// <summary>
    /// As Chromium prints it: Chromium draws a line's text from the line's top rounded to the nearest whole pixel of the page
    /// (a half pixel down), and paints the decoration from there, but cuts the gaps with the band at the line's own,
    /// unrounded place. So the band lies above the text by as much as the line's top was rounded down, and below it by as
    /// much as it was rounded up: on a line whose top lies 0.25 px past a whole pixel the band is 0.25 px lower relative to
    /// the glyphs, on one 0.75 px past it 0.25 px higher, on one 0.5 px past it 0.5 px higher. Measured against Chromium's
    /// print (<c>tools/reference/chromium</c>): underlines and links at 10.5 and 12 pt on lines whose top lies 0, 0.25,
    /// 0.5 and 0.75 px past a whole pixel (case <c>dw-gap-fraction</c>); in a table cell with padding in points, after a
    /// margin in points, and on a second page after a line height in points (<c>dw-gap-places</c>); a link around generated
    /// text on a line whose top lies 0.656 px past a whole pixel, where the band lies 0.344 px higher (<c>tt-groups</c>).
    /// </summary>
    AtUnroundedLine,
}

/// <summary>
/// Where a list item's bullet (a disc, a circle or a square, <see cref="MarkerSymbol"/>) is drawn. It takes no room in the
/// flow under either value, and a number label is text, drawn on its line as any text.
/// </summary>
public enum MarkerSnapping
{
    /// <summary>The bullet is drawn where its item places it.</summary>
    Exact,

    /// <summary>
    /// As Chromium prints it: the bullet's box, whose size is whole pixels already, has its left and top edges on the
    /// nearest whole pixel of the page (a half pixel goes down and right), in the page's coordinates, so a list that starts
    /// between pixels draws a bullet that covers whole pixels. Measured against Chromium's print
    /// (<c>tools/reference/chromium</c>): after a collapsed table whose cell padding is in points the item's baseline lies at
    /// 55.125 px and its bullet at 48.125 px, which Chromium paints at 48 px (case <c>li-after-table</c>, with a separated
    /// table, circle, square and a number list); after a paragraph with a line height in points, a box with a border in
    /// points and an image, one at 226.5 px is painted at 227 (<c>li-after-block</c>); with a padding of 20 pt before the
    /// content edge the left edge at 26.656 px is painted at 27, in a table cell with padding in points at 32.047 px at 32,
    /// and the same rounding for items with a line height in points (<c>li-after-edge</c>); on the second page
    /// (<c>li-after-page</c>).
    /// </summary>
    WholePixels,
}

/// <summary>
/// Where the background and border of an inline box (<see cref="InlineGroup.Box"/>) are painted, and where the text inside
/// it is drawn in the block direction. The box takes the same room on the line under both values.
/// </summary>
public enum InlineBoxSnapping
{
    /// <summary>The box is painted where it lies, and the text inside it on the line's baseline.</summary>
    Exact,

    /// <summary>
    /// As Chromium prints it: each painted edge of the box's border box lies on the nearest whole pixel, and the text inside
    /// it is drawn from the box's top rounded to the nearest whole pixel, so a vertical padding or border of a fraction of a
    /// pixel moves the text off the line's baseline by up to a pixel, while the text outside the box stays on it. Both in the
    /// page's coordinates: a page margin in points puts the page area on a whole pixel (10 pt: 13 px), and a margin or a
    /// padding in points around the paragraph does not move the pixels. Measured against Chromium's print
    /// (<c>tools/reference/chromium</c>): a box from x 65.5625 to 111.28 px is painted from 66 to 111 px; a top padding of
    /// 3.0625 px puts the box's top 3.0625 px above the line's top, painted from 3 px above it, and the text 0.0625 px below
    /// the line's baseline; one of 0.53125 px puts the top 0.53125 px above the line's top, painted from 1 px above it, and
    /// the text 0.46875 px above the baseline, where the line's top is on a whole pixel (case <c>ib-fraction</c>); a line
    /// that starts at 26.3125 px across paints a box from 120.75 px from 121 px, not from 120.3125 as in the line's own
    /// pixels (case <c>ib-origin-margin</c>); a line whose top lies at 37.56 px draws the text of a box 1.453 px taller than
    /// its font from the box's top at 36 px, not 37 (case <c>ib-origin-page</c>, page 2; a table cell: <c>ib-origin-cell</c>).
    /// </summary>
    WholePixels,
}

/// <summary>
/// Where the part of a table cell ends, in the collapsing border model, that continues from an earlier page and holds
/// nothing but the rest of a piece sliced there (an image or a line taller than the room left, <see cref="MonolithicOverflow.Slice"/>):
/// the rest's later slices, no other content, no padding below them. It decides where the grid line below the cell lies,
/// and so where the table ends and what follows starts. Every other cell, and such a cell under either value on the page
/// where the piece starts, holds its half of the line below it (CSS 2.1 §17.6.2).
/// <para>With separated borders (<see cref="TableBorderModel.Separate"/>) the policy has no meaning: there is no grid line,
/// and a table of that model with content sliced in a cell is refused (<c>Documents.Layout.TableBreak</c>; case
/// <c>ts-break-image</c>).</para>
/// </summary>
public enum SliceRestEnd
{
    /// <summary>The part holds its half of the line below it, as every cell does: the line starts where the rest ends.</summary>
    InsideCell,

    /// <summary>
    /// The part ends where the rest ends, without its half of the line below it, so the line is centred on the rest's end,
    /// as Chromium prints it. Measured against Chromium's print (<c>tools/reference/chromium</c>): below the rest of a
    /// 228 pt image that ends at 76.125 pt the 0.75 pt line runs from 75.75 to 76.5 pt, where a whole cell's would run from
    /// 76.125 to 76.875 pt (case <c>a4-header-image-228</c>; Chromium paints the image's end at the whole pixel, 76.5 pt),
    /// and a 2.25 pt line from 75 to 77.25 pt (<c>a4-header-image-228-line3-below</c>); the text after the table starts
    /// that much higher (<c>a4-header-image-row</c>, <c>a4-header-image-174</c>, <c>-180</c>); the same in a cell with a
    /// background (<c>a4-header-image-228-background</c>), below the rest of a
    /// line 240 pt tall (<c>a4-header-tall-line</c>) and of an image in a table nested in the cell
    /// (<c>a4-header-nested-image-228</c>, the nested table's line). A part that lays content out on the page holds its
    /// half under this value too (<c>a4-header-cut-text-row</c>, <c>a4-header-line2-25-cut-text-row</c>), and so does a
    /// whole cell. So does the part of a cell of the same row that goes on beside the rest with nothing left, so there the
    /// row ends that half below the rest (<c>a4-header-image-228-beside-line</c>: the line from 76.5 to 77.25 pt). Where
    /// the rest ends on a whole pixel, the two values print alike (<c>a4-noheader-image-228</c>).
    /// </summary>
    AtLineCentre,
}

/// <summary>
/// On which later pages of a table its repeated header rows are drawn, where a piece in one of its body cells (an image,
/// a line) is taller than the room below them (<see cref="MonolithicOverflow.Slice"/>). Only a table whose header rows
/// repeat is concerned; nothing changes on its first page.
/// <para>With separated borders (<see cref="TableBorderModel.Separate"/>) neither value is reached: a table of that model
/// with content sliced in a cell is refused (<c>Documents.Layout.TableBreak</c>; case <c>ts-break-image</c>), and its
/// header rows start every later fragment, one spacing above the first body row (case <c>ts-break-header</c>).</para>
/// </summary>
public enum RepeatedHeaderRows
{
    /// <summary>The header rows are drawn above every slice, and each slice is as tall as the room below them; a piece
    /// taller than that room but not than the page area goes on without them, whole.</summary>
    AboveEverySlice,

    /// <summary>
    /// The header rows are drawn on every page where the table still lays content out, and not on a page that only shows
    /// the rest of content laid out on an earlier page, as Chromium prints it. Chromium lays a piece out whole below the
    /// header rows of the page where it starts, also one no taller than the page area, and lets it pass the page end; on a
    /// later page where nothing of the table is left but the rest of such pieces, it draws no header rows, and the rest
    /// starts at the top of the page area. Measured against Chromium's print (<c>tools/reference/chromium</c>): a 228 pt
    /// image below one or two header rows (cases <c>a4-header-image-228</c>, <c>a4-header2-image-228</c>), as the second
    /// body row (<c>a4-header-row-image-228</c>), a 408 pt image (<c>a4-header-image-row</c>), a line 240 pt tall
    /// (<c>a4-header-tall-line</c>), images of 170, 174 and 180 pt, taller than the room below the header row and no
    /// taller than the page area (<c>a4-header-image-170</c>, <c>-174</c>, <c>-180</c>). Where the table has rows still to
    /// come or a cell of the piece's row beside it goes on, also an empty one, to the row's end
    /// (<c>a4-header-image-360-image</c>, <c>a4-header-image-beside-lines</c>, <c>a4-header-image-228-beside-line</c>),
    /// Chromium draws the header rows over the slice at the top of the page; the engine draws them above it, the slice
    /// below them, a listed difference (docs/architecture.md, "Known limits", "A repeated header row over a slice").
    /// </summary>
    WhereContentIsLaidOut,
}

/// <summary>
/// Where the content of the cells of a table row that a page break cuts goes on the pages after the cut. On the page where
/// the row starts, every cell of a cut row starts at the top of its part under both values, as Chromium prints it (case
/// <c>fr-cut-row-uncut-bottom-cell</c>: a bottom-aligned cell that fits beside a cell that is cut); a row that no break
/// cuts is aligned as its cells' <see cref="VerticalAlign"/> says under both values.
/// <para>With separated borders (<see cref="TableBorderModel.Separate"/>) a cut row whose cells are all aligned at the top is
/// drawn as under both values (cases <c>ts-break-cut</c>, <c>ts-break-move</c>). One with a cell aligned at the middle or
/// bottom is drawn under <see cref="TopOnEveryPage"/>, as Chromium prints it: every cell at the top of its part on both
/// pages (cases <c>ts-break-cut-middle</c>, the user agent's <c>middle</c>, and <c>ts-break-cut-bottom</c>, one cell at the
/// bottom); under <see cref="RestAlignedInItsPart"/> it is refused (<c>Documents.Layout.TableBreak</c>), as no case
/// measures that value with separated borders.</para>
/// </summary>
public enum CutRowAlignment
{
    /// <summary>The rest of a cell aligned <c>middle</c> or <c>bottom</c> is aligned in the rest of its row on the last page
    /// of the row: a shorter rest beside a longer one sits lower.</summary>
    RestAlignedInItsPart,

    /// <summary>
    /// The rest of every cell of a cut row starts at the top of its part on every page, whatever its
    /// <see cref="VerticalAlign"/>, as Chromium prints it: the rest continues where the cell's content broke off. Measured
    /// against Chromium's print (<c>tools/reference/chromium</c>): the rest of a bottom- and of a middle-aligned cell on the
    /// next page (cases <c>fr-old-cut-cell-bottom</c>, <c>fr-old-cut-cell-middle</c>), a row cut over three pages
    /// (<c>fr-cut-row-three-pages-bottom</c>), a cut row between two rows that are not cut, whose bottom-aligned cells stay
    /// aligned on both pages (<c>fr-cut-row-between-aligned-rows</c>).
    /// </summary>
    TopOnEveryPage,
}

/// <summary>
/// Where the other cells of a table row go on, on a page that goes on with the next slice of a piece taller than the page
/// area in one of its cells (<see cref="MonolithicOverflow.Slice"/>): beside the slice from the top of the page, or below
/// it. Only a cell that continues from the previous page is concerned; a cell whose content ended there stays empty either
/// way, and nothing changes on the page where the piece starts.
/// <para>With separated borders (<see cref="TableBorderModel.Separate"/>) neither value is reached: a table of that model
/// with content sliced in a cell is refused (<c>Documents.Layout.TableBreak</c>; case <c>ts-break-image</c>).</para>
/// </summary>
public enum CellsBesideSlices
{
    /// <summary>The other cells go on from the top of the page, beside the slice, page by page: no page beside a slice is
    /// left empty when a cell beside it has content left.</summary>
    GoOn,

    /// <summary>
    /// The other cells go on below the slice the page shows, as Chromium prints it: Chromium lays the piece out whole on
    /// the page where it starts, and a cell beside it that goes on starts each later page below what is left of the piece
    /// there. A page wholly covered by a slice shows nothing of those cells; on the page of the last slice they go on right
    /// below it, and where their next line does not fit there, at the top of the next page. Measured against Chromium's
    /// print (<c>tools/reference/chromium</c>): a 408 pt image beside 30 lines (case <c>a4-image-beside-lines</c>), a
    /// 228 pt image beside 30 lines (<c>a4-slice2-beside-lines</c>), a 348 pt image whose last slice ends 12 pt above the
    /// page end beside 40 lines (<c>a4-slice-near-end-beside-lines</c>).
    /// </summary>
    Below,
}

/// <summary>
/// Whether each page clips its body to the body's area: the page area less the header and footer areas. (The HTML
/// front-end lays out the top and bottom page-margin boxes as the header and footer areas of a page without top and
/// bottom margins, so there the body's area is the CSS page area.) Layout places the body inside that area; what passes
/// its edge is drawn all the same, such as the grid line below a table row placed whole at the top of a page
/// (<see cref="TableEndOverflow"/>). The header and footer areas are not clipped by this policy (but see
/// <see cref="PageAreaOverflow.CutAtAreaEdge"/>).
/// </summary>
public enum BodyClip
{
    /// <summary>Nothing is clipped: what the body draws past its area shows on the page.</summary>
    None,

    /// <summary>
    /// The body is drawn under a clip to its area, as Chromium prints it: what passes the area does not show. Measured
    /// against Chromium's print (<c>tools/reference/chromium</c>, read back by <c>visible.py</c>): every page's body is drawn
    /// under one rectangle clip, the page area (cases <c>a2-row-end-after</c>, <c>a2-row-end-6pt-part-after</c>,
    /// <c>a4-image-in-cell</c>, <c>a4-header-tall-line</c>, <c>fr-positions</c>), and with page-margin boxes the page
    /// area too, while the margin boxes are drawn before it, outside any clip, and show where they pass into the page area
    /// (<c>pm-tall-over</c>). Fills, images and text are all under it. The pages, the text and the structure are those of
    /// <see cref="None"/>; only what shows of a drawing that passes the area changes.
    /// </summary>
    BodyArea,
}

/// <summary>
/// Where the part of a table goes that passes the page end below a row placed whole at the top of a page under
/// <see cref="EmptyRowParts.Allow"/> (its content fits, its line below does not): below the table's last row, or at a
/// break between rows after it. That part is never content: it is a grid line, or the half of a line that a cell holds.
/// The page that ends draws the line under either value; the value decides what the next page does.
/// <para>With separated borders (<see cref="TableBorderModel.Separate"/>) neither value is reached: a page of a table of that
/// model that would pass the page end is refused (<c>Documents.Layout.TableBreak</c>), and a last row that fits only
/// without the spacing, padding and border below it moves to the next page (case <c>ts-break-end</c>).</para>
/// </summary>
public enum TableEndOverflow
{
    /// <summary>The table ends on the page: it takes no more than the page area, and what follows it starts at the top of
    /// the next page. A table that ends the document adds no page.</summary>
    EndsOnPage,

    /// <summary>
    /// What passes the page end continues on the next page and takes its height there, as Chromium prints it: the next
    /// page starts with a part of the table as tall as what passed, and what follows the table starts below it; where the
    /// table ends the document, that part is on a page of its own. It is painted only where part of a cell's border box
    /// passed: then the next page draws the grid lines that passed, as they lay below the page end. Where only the
    /// table's outer half of its bottom line passed, the part is empty, and as tall as that whole half also where only part
    /// of it passed (cases <c>a2-row-end-thick-less-after</c>, <c>a4-cell-image-179-5</c>). Measured against Chromium's print
    /// (<c>tools/reference/chromium</c>): a row whose line below passes by its outer half only takes that half again at
    /// the top of the next page, unpainted (cases <c>a2-row-end-first-row-half-*</c>, with a 6 pt line
    /// <c>a2-row-end-first-row-half-6pt-below</c>), and on a page of its own where nothing follows
    /// (<c>a2-row-end-first-row-half-alone</c>); a row whose content ends at the page end passes by the whole line, which
    /// the next page draws again and takes (cases <c>a2-row-end</c>, <c>a2-row-end-after</c>, with a 6 pt line
    /// <c>a2-row-end-6pt</c> and <c>a2-row-end-6pt-after</c>, under a cell background <c>a2-row-end-background</c>, and part
    /// of the cell's half in <c>a2-row-end-6pt-part-after</c>); at a break between rows the next page lays its rows out
    /// below what passed (<c>a2-row-end-span-after</c>). It also starts inside a cell's bottom padding: in a table that
    /// continues from the page before, a row at the top of the page (continued, or moved there whole) whose cells' content
    /// fits and whose bottom padding passes the page end keeps its lines there, and the padding and the line below
    /// continue on the next page, painted, however much taller than a line they are (cases <c>fr-continued-pad-past-33</c>,
    /// <c>-45</c>, <c>-60</c>: 3, 15 and 30 pt of padding past the page end; <c>-33-next-row</c>, where the line to the
    /// next row is drawn once, as the upper half that passed, also 6 and 2.25 pt wide: <c>-line-6pt</c>, <c>-line-2-25pt</c>;
    /// <c>fr-row-later-page-padding-overflows</c>; <c>a4-continued-cell-pad-bottom-30</c>). Where what passed is taller
    /// than the next page area, that page takes the whole area and the rest passes again (cases
    /// <c>fr-continued-pad-past-taller-than-page</c>, <c>-next-row</c>); every page takes the page area, so it ends.
    /// </summary>
    ContinuesOnNextPage,
}

/// <summary>
/// How thick each half of a horizontal grid line of a table is drawn where a page break between two rows splits the line
/// at its centre (<c>BoxDecorationBreak.Slice</c>): the upper half ends one page, the lower half starts the next. Only the
/// paint follows the policy: each half takes its exact width in layout under either value, so content is where it is
/// under <see cref="Exact"/>. A pixel here is the CSS pixel: 1/96 inch, 0.75 pt (CSS Values 4 §6.2).
/// <para>With separated borders (<see cref="TableBorderModel.Separate"/>) the policy has no meaning: there is no grid line to
/// split; the table and each cut cell are sliced as block boxes are (cases <c>ts-break-rows</c>, <c>ts-break-cut</c>).</para>
/// </summary>
public enum SplitLineHalves
{
    /// <summary>Each half is drawn as thick as it is: half the line's width.</summary>
    Exact,

    /// <summary>
    /// A half thinner than one pixel is drawn one pixel thick, from its top edge down, as Chromium prints it; a thicker
    /// half is drawn as it is. Measured against Chromium's print (<c>tools/reference/chromium</c>): with a line of
    /// 0.75 pt (1 px) each half is half a pixel and prints as one whole pixel from the pixel nearest to its top
    /// (cases <c>a2-cells-end</c>, <c>b5-row-span-kept-cell</c>, <c>a2-row-end-first-row-half-second-row</c>); with
    /// 1.5 pt (2 px) each half is one pixel (<c>a2-row-break-line-1-5pt</c>); with 2.25 pt (3 px) the halves are 1.5 px,
    /// each edge on the nearest pixel, so 1 px at the end of the page and 2 px at the start of the next
    /// (<c>a2-row-break-line-2-25pt</c>); with 6 pt each half is 4 px (<c>a2-row-break-line-6pt</c>). A one-pixel half drawn
    /// from the half's top edge covers the same pixel as Chromium's once both edges are put on whole pixels.
    /// </summary>
    AtLeastOnePixel,
}

/// <summary>
/// The font size text is shaped at: the glyphs' advances, the kerning between them and the place of a mark on its base.
/// The font is drawn at its size under either value; where an advance differs from the font's own width at that size,
/// the back-ends place each glyph where layout put it (the PDF with a TJ adjustment, ISO 32000-1 §9.4.3, as it places
/// kerned glyphs). A pixel here is the CSS pixel: 1/96 inch, 0.75 pt (CSS Values 4 §6.2).
/// </summary>
public enum FontSizeRounding
{
    /// <summary>Everything at the font size as it is given.</summary>
    Exact,

    /// <summary>
    /// The font size in pixels floored to 1/100 px for kerning and every other positioning value, and that size truncated
    /// to 1/64 px for the glyphs' own advances, in single precision, as Chromium prints text: Blink rounds a font's size
    /// down to its font cache's precision (<c>platform/fonts/font_description.cc</c>,
    /// <c>FontDescription::EffectiveFontSize</c>), and the font library under Skia scales the advances with the pixels per
    /// em truncated to 1/64 px (skrifa <c>src/instance.rs</c>, <c>Size::fixed_linear_scale</c>). Nothing is rounded per glyph,
    /// word or space, so the text is narrower by a constant share along the line: 0.098 % at 8 pt (10.66 px and
    /// 10.65625 px), 0.039 % at 10 pt, 0.071 % at 11 pt, 0.030 % at 13 pt; none at 9, 10.5 and 12 pt. Measured against
    /// Chromium's print (<c>tools/reference/chromium</c>): every word within 0.01 pt in cases <c>ta-sizes</c> (seven sizes),
    /// <c>ta-px</c> (sizes given in px, 10.65625 px floored to 10.65), <c>ta-right</c> (right-aligned: the start of the line
    /// moves), <c>ta-kerning-scale</c> (kerning at the floored size) and <c>ta-marks</c> (combining marks at the floored
    /// size). The advances are scaled in 16.16 fixed point as the font library scales them (case <c>ta-right</c>: which
    /// layout unit a line's width rounds up to). What the policy does not cover: the font is drawn at its size, where
    /// Chromium draws it at the floored size (7.995 pt for 8 pt); and the width of each text item, which Chromium rounds up
    /// to its layout unit of 1/64 px: that is
    /// <see cref="LengthRounding.SixtyFourthPixels"/>, a policy of its own (case <c>sk-size</c> needs both: an underline's
    /// gap edge 0.011 pt early and one pixel more painted under this policy alone).
    /// </summary>
    FlooredToPixelFractions,
}

/// <summary>
/// Whether layout keeps its lengths as they are or puts some of them on Chromium's length step: Blink's layout unit,
/// 1/64 CSS pixel (<c>platform/geometry/layout_unit.h</c>, <c>LayoutUnit</c>, six fraction bits), 0.01171875 pt. Only the
/// places listed under <see cref="SixtyFourthPixels"/> follow the policy; every other length stays as it is under either
/// value. A pixel here is the CSS pixel: 1/96 inch, 0.75 pt (CSS Values 4 §6.2).
/// </summary>
public enum LengthRounding
{
    /// <summary>Every length as layout computes it.</summary>
    Exact,

    /// <summary>
    /// The lengths below are put on steps of 1/64 px as Chromium puts them there; nothing else is. Measured against
    /// Chromium's print (<c>tools/reference/chromium</c>).
    /// <list type="number">
    /// <item>The width of a text item as line layout sees it, rounded UP: the part of one run's text that lies on one line
    /// (<c>Typesetting.LineSegment</c>), its glyphs' advances summed and rounded up to the next 1/64 px, for placing the
    /// next item, for aligning the line, for whether the line fits and for the width of the item's text decorations. Blink's line breaker takes each text item's width
    /// as <c>ShapeResult::SnappedWidth</c> (shape_result.h), <c>LayoutUnit::FromFloatCeil</c> (layout_unit.h) of the shaped width
    /// (<c>core/layout/inline/line_breaker.cc</c>, <c>LineBreaker::HandleText</c>); a new item starts at every element
    /// boundary. The glyphs inside an item keep their exact advances; an image on the line is not a text item. Cases
    /// <c>ta-items</c> (30 inline elements of two one-letter words at 8 and 10.5 pt: every word within 0.0005 pt of the
    /// item widths rounded up, where unrounded widths put the last word up to 0.176 pt early and widths rounded per word
    /// 0.266 pt late), <c>ta-items-right</c> (right-aligned: the start of the line moves by the sum of the steps),
    /// <c>ta-items-fit</c> (in a block wider than the unrounded widths and narrower than the rounded ones the last word
    /// wraps), <c>sk-size</c> (an underline gap's edge) and <c>dw-half</c>, <c>dw-runs</c>, <c>dw-spacing</c> (each line of a
    /// decoration ends at its item's start plus the rounded width: an exact end 1/128 px or less below a half pixel paints
    /// one pixel more).</item>
    /// <item>A percentage width of a block box (<see cref="BoxStyle.SpecifiedWidth"/>, <see cref="BoxStyle.MinWidth"/>,
    /// <see cref="BoxStyle.MaxWidth"/>), resolved against its container's content width, rounded DOWN to 1/64 px. Cases
    /// <c>sz-width-percent</c> (40 % of 368 px, 147.2 px, is 147.1875 px: 110.391 pt), <c>sz-width-percent-parent</c>
    /// (30 % and 33.3 % of 266.65625 px, 79.996875 and 88.7965 px, are 79.984375 and 88.78125 px), <c>sz-width-fraction</c>
    /// (33.33 % of 368 px, 122.6544 px, is 122.640625 px: 91.980 pt) and <c>sz-min-max</c> (a <c>min-width</c> of 60 %,
    /// 220.8 px, is 220.796875 px).</item>
    /// <item>The left margin of a block box whose two horizontal margins are <c>auto</c> (<see cref="AutoMargins.Both"/>):
    /// half the width left over, rounded DOWN to 1/64 px; the right one is the rest. Case <c>sz-margin-auto</c> (a 121 pt
    /// box, 161.328125 px, in 368 px leaves 206.671875 px; its left margin is 103.328125 px, where half is 103.3359375 px:
    /// its text starts at 89.496 pt). A length width is not listed here: the HTML front-end puts it on the unit, cut toward
    /// zero, as it does margins.</item>
    /// <item>A percentage of a table's width, rounded DOWN to 1/64 px: a table's own percentage of its container's width,
    /// and a percent column's share of the width the columns share in the automatic table layout. Cases
    /// <c>tpa-table</c> (80% of 276 pt is 220.793 pt, not 220.8), <c>tpa-full</c> (30% of 258 pt is 77.391 pt, not 77.4;
    /// table <c>c</c>: two columns of 30% and 20% floored put the next grid line half a pixel lower, a pixel to the left
    /// once painted) and <c>tpa-fraction</c> (33.3% and 17.17% of 275.25 pt are 91.652 and 47.25 pt).</item>
    /// <item>A height in a table (<see cref="BoxStyle.TableHeight"/>), rounded DOWN to 1/64 px: a row's height, a cell's
    /// content height and a table's height, and each body row's share of the extra of a table's height, the last row taking
    /// what is left. Cases <c>tg-row</c> (40 pt is 39.996 pt, 40.1 pt is 40.09 pt), <c>tg-fraction</c> (a row of 33.33 pt is
    /// 33.328 pt, a cell's 21.37 pt is 21.363 pt, a table's 100.1 pt is 100.09 pt and its two rows 42.539 and 42.551 pt) and
    /// <c>tg-table</c> (three rows of 44 pt are 43.992, 43.992 and 44.016 pt).</item>
    /// </list>
    /// </summary>
    SixtyFourthPixels,

    /// <summary>
    /// As ReportViewer places text: on the grid of a thousandth of an inch (0.072 pt) measured from the top left corner of
    /// the page area (of the header area and of the footer area for their own text), with "to the nearest" a half going
    /// away from zero. Nothing but text follows the policy; boxes and clips are where layout puts them.
    /// <list type="number">
    /// <item>A line's width is its advances summed (<see cref="TextAdvances"/>) to the nearest thousandth (for its alignment,
    /// the line's own text shaped alone, the space at its end included), and a line keeps
    /// its last word while the content width to the nearest thousandth is at least that width.</item>
    /// <item>A line starts at the content left plus: nothing when aligned left; the content width to the nearest
    /// thousandth less the line's width when aligned right; half the free width (the content width less the line's width)
    /// to the nearest thousandth when centred.</item>
    /// <item>The start and the baseline of every line are put on the nearest point of the grid, once the page is known.
    /// With <see cref="FontMetricRounding.WindowsThousandthInches"/> the baselines of a box's lines are then a whole number
    /// of thousandths apart and from the content top.</item>
    /// </list>
    /// Measured against ReportViewer's print (<c>tools/reference/reportviewer</c>, README, "Places", "Width", "Alignment",
    /// "Padding" and "Wrapping"): case <c>t4-box</c>, content left at 22, 152, 282 and 412 pt starts the text at 22.016,
    /// 151.976, 282.008 and 411.968 pt; cases <c>t1-width-*</c>, 210 of 210 starts; <c>t2-wrap-*</c>, 75 of 75
    /// right-aligned starts; the wrapping rule in 33 of 51 sweeps of <c>t2-wrap-*</c> and <c>t2-wrap-sentences-*</c>. The
    /// other 18 sweeps, 63 of 162 of <c>t2-size-*</c>, the digits and the sixteen <c>W</c> of <c>t2-glyphs-8-*</c> keep
    /// their last word in a box narrower than the rule says, by no rule known: listed differences.
    /// </summary>
    ThousandthInches,
}

/// <summary>
/// How layout takes a font's ascent, descent and line gap at a font size, for <c>line-height: normal</c>, the strut and
/// the baseline's place in a line. A pixel here is the CSS pixel: 1/96 inch, 0.75 pt (CSS Values 4 §6.2).
/// </summary>
public enum FontMetricRounding
{
    /// <summary>The font's values scaled to the font size, unrounded, and the leading split in two equal halves (CSS 2.1
    /// §10.8.1).</summary>
    Exact,

    /// <summary>
    /// As Chromium takes them: the ascent, the descent and the line gap of each font at its size each rounded to a whole
    /// pixel, half away from zero (<c>platform/fonts/font_metrics.cc</c>, <c>FontMetrics::AscentDescentWithHacks</c>:
    /// "ascent = SkScalarRoundToScalar(-metrics.fAscent); descent = SkScalarRoundToScalar(metrics.fDescent);";
    /// <c>platform/fonts/simple_font_data.cc</c>: line spacing "lroundf(ascent) + lroundf(descent) + lroundf(line_gap)"),
    /// so a line of <c>normal</c> height is a whole number of pixels; and the half-leading above the text floored to a whole
    /// pixel, the rest of the leading below it (<c>core/layout/inline/line_utils.cc</c>, <c>CalculateLeadingSpace</c>: "ascent_leading_spacing{((line_height
    /// - current_height.LineHeight()) / 2).Floor()}"), for <c>normal</c> and for line heights given as numbers or lengths
    /// alike. Measured against Chromium's print (<c>tools/reference/chromium</c>, cases <c>f-lato-*</c> and
    /// <c>f-mixed-lato</c>: every line within 1/64 pixel). What the policy does not cover: a line height given as a
    /// length, a percentage or a number is taken as it is given, while Chromium keeps it in its layout unit of 1/64 pixel
    /// (a length or a percentage rounded to it, a number times the font size floored), so pages can differ; a front-end
    /// that follows Chromium gives the line height in that unit, and then the pages are Chromium's (cases
    /// <c>f-length-*</c>, <c>f-letter-*</c>, <c>f-number-1501</c>). Chromium also paints each text baseline at a whole
    /// pixel, the nearest one, half up, which moves ink by at most half a pixel and never a line (case
    /// <c>pm-snap-pitch</c>: lines 20.5 px apart from a top at 19.5 px have their baselines painted at 35 and 55 px); the
    /// engine does not (docs/architecture.md, "Against Chromium").
    /// </summary>
    WholePixels,

    /// <summary>
    /// As ReportViewer takes them: a font's 'OS/2' usWinAscent and usWinDescent at its size, each to the nearest thousandth
    /// of an inch (0.072 pt; a half goes away from zero), no line gap; a line of <c>normal</c> height is the sum of the two,
    /// and its baseline lies the ascent below its top. Measured against ReportViewer's print
    /// (<c>tools/reference/reportviewer</c>, README, "Line height", "Growth" and "Mixed sizes"): every baseline of case
    /// <c>t3-lines</c>, Lato at 8, 9, 10, 12 and 14 pt lines of 11.304, 12.744, 14.184, 16.992 and 19.8 pt, and the boxes
    /// that grow by them; case <c>t2-wrap-7.5</c> takes each part to the nearest thousandth on its own: two lines 10.584 pt
    /// apart (116 + 31 thousandths), where the sum to the nearest thousandth would give 10.656. The 'hhea' and typographic
    /// values play no part. A line height given as a number, a length or a percentage is taken as under
    /// <see cref="Exact"/>, with these ascent and descent.
    /// </summary>
    WindowsThousandthInches,
}

/// <summary>
/// What layout does with monolithic content that is taller than the page area, at the top of a page where moving it on
/// gains nothing: an image, or a line box. CSS Fragmentation 3 §4.4 lets the user agent choose: where there is no
/// breakpoint below the top of the page and not all the content fits, "the UA may also fragment the contents of
/// monolithic elements by slicing the element's graphical representation." Padding and borders taller than a page,
/// and a header or footer area that leaves no body, are not monolithic content: they are refused under either value.
/// </summary>
public enum MonolithicOverflow
{
    /// <summary>Layout fails with <c>Documents.Layout.DoesNotFit</c>, naming the content and the room it had: nothing is
    /// cut that the author did not see cut.</summary>
    Refuse,

    /// <summary>The content is sliced as Chromium prints it: placed whole at the top of the page, it shows there as far as
    /// the page area reaches, and each following page shows the next part of it, as tall as the room it has there, until
    /// its end; what follows it starts right below that end. Each slice is clipped
    /// to its part of the page area (a page-model clip). In tagged
    /// PDF every slice of an image is content of its figure, whose alternative text is read once; the later slices of a
    /// line of text are pagination artifacts, so its text is read once. One piece is cut into at most 100 slices, one per page:
    /// a piece that would need more is refused with <c>Documents.Layout.TooManySlices</c> (a slice is as tall as the room
    /// it has on its page, which under a repeated header or inside padding is less than the page area), so the number of
    /// pages follows from the size of the input, not from the numbers in it. A document is cut into at most 1 000 slices,
    /// all pieces together; one that would need more is refused with the same code. A piece in a table cell that fits the
    /// page area but not with the cell's padding and grid lines is sliced too: the test is that the piece with its insets
    /// does not fit a page; Chromium moves such a piece whole and lets the padding pass the page end
    /// (docs/architecture.md, "Known limits"). This value can also change the pages of a document that has no piece
    /// taller than a page: content below the top padding of boxes that start the page is cut at the deepest place only
    /// under it, so such a document can have a page less than under <see cref="Refuse"/> (Chromium's pages, case
    /// <c>a4-nested-padded-image-160</c>), and a document refused under <see cref="Refuse"/> for such a piece is laid
    /// out.</summary>
    Slice,
}

/// <summary>
/// Whether a table row may be cut at a page break where one part of it — the part on this page, or the rest on the
/// next — shows nothing: a strip of empty cells at the end or the start of a page. CSS leaves where a row breaks to the
/// user agent (CSS Fragmentation 3 §4.4 and CSS 2.1 §17 name no rule for it).
/// <para>With separated borders (<see cref="TableBorderModel.Separate"/>) rows are cut and moved by the same rule; under <see
/// cref="Allow"/> as Chromium prints it (cases <c>ts-break-cut</c>: a cell that ended goes on, empty, beside the cut
/// cell; <c>ts-break-move</c>; <c>ts-break-first-row</c>: a table whose first row has no break that fits moves to the
/// next page whole), under <see cref="Avoid"/> not measured, as with collapsed borders a deliberate rule of the engine.</para>
/// </summary>
public enum EmptyRowParts
{
    /// <summary>Such a cut is a last resort: the row moves to the next page whole where that avoids the strip, and is
    /// cut anyway only where nothing else is possible (a row that shows nothing over a page's height).</summary>
    Avoid,

    /// <summary>A row is cut wherever its cells can break, also where a part shows nothing, as Chromium prints it
    /// (<c>tools/reference/chromium</c>, cases <c>a2-padded-blocks</c>, <c>a2-line-breaks</c> and <c>a3-mirror</c>); and a
    /// row whose cells all end on the page, with only the half of the grid line below it past the page end, is not cut
    /// but moves to the next page whole, as Chromium does (cases <c>a2-cells-end*</c>); so does a row whose lines all fit
    /// but whose bottom padding or border passes the page end (case <c>a2-row-end-bottom-padding-30</c>). A row is not cut
    /// where one of its cells that starts on the page has no room there for its top border and padding, or for its first
    /// line below them: that cell has no breakpoint on the page, and the row moves to the next page whole where a break
    /// before it is valid, also beside a cell whose first line fits (cases <c>fr-row-later-padding-*</c>,
    /// <c>fr-row-later-page-padding-overflows</c>, <c>a2-row-end-nested-under-header</c>). Below header
    /// rows that repeat, a page does not end with the header alone where the first body row's content (an image, a line)
    /// does not fit below the header: the row is cut before it, its cells empty down to the page end, as Chromium prints
    /// it (cases <c>a4-header-image-228</c>, <c>a4-header2-image-228</c>, <c>a4-header-row-image-row</c>); its other cells
    /// draw what they hold there, text or a background, and the content goes on in its cell's part on the next page
    /// (<c>a4-header-image-228-beside-line</c>, <c>a4-header-image-beside-lines</c>, <c>a4-header-image-228-background</c>).</summary>
    Allow,
}
