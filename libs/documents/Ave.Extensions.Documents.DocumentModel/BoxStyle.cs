using Ave.Extensions.Documents.Core;

namespace Ave.Extensions.Documents.DocumentModel;

/// <summary>
/// The computed box properties of a <see cref="Box"/>. Every property starts at its CSS initial value
/// (<see cref="Initial"/>); a front-end sets what the author specified with <c>with { … }</c>.
/// </summary>
public sealed record BoxStyle
{
    /// <summary>The CSS initial values of every property.</summary>
    public static BoxStyle Initial { get; } = new();

    /// <summary>Space outside the border edge (CSS Box Model 3 §3). Not negative in this version.</summary>
    public Edges Margin { get; init; }

    /// <summary>Space between the border edge and the content (CSS Box Model 3 §4). Never negative.</summary>
    public Edges Padding { get; init; }

    /// <summary>The border, between margin and padding (CSS Backgrounds 3 §3). Solid lines only.</summary>
    public Border Border { get; init; }

    /// <summary>The background colour, or null for transparent (CSS Backgrounds 3 §2.2, initial value
    /// <c>transparent</c>). Painted under the border box (initial <c>background-clip: border-box</c>).</summary>
    public Color? Background { get; init; }

    /// <summary>The rounded corners of the border box (CSS Backgrounds 3 §5, <c>border-radius</c>);
    /// <see cref="BorderRadius.None"/>, the CSS initial value, unless set. The background and the border are drawn along
    /// the rounded border box; the content is not clipped by it. Only on a box that is no table part, no page-margin box
    /// and no list item, whose visible border sides are solid sides of one width and one colour (<see cref="ModelCheck"/>).</summary>
    public BorderRadius BorderRadius { get; init; }

    /// <summary>Whether a page break before the box is forced or to be avoided (CSS Fragmentation 3 §3.1).</summary>
    public BreakBetween BreakBefore { get; init; }

    /// <summary>Whether a page break after the box is to be avoided (CSS Fragmentation 3 §3.1). A forced break after a
    /// box is expressed as <see cref="BreakBefore"/> on the next one.</summary>
    public BreakBetween BreakAfter { get; init; }

    /// <summary>Whether a page break inside the box is to be avoided (CSS Fragmentation 3 §3.2).</summary>
    public BreakInside BreakInside { get; init; }

    /// <summary>How the box's lines are aligned (CSS Text 3 §6.1, <c>text-align</c>); an inherited property, so the
    /// front-end computes it for every box. Used by inline layout.</summary>
    public TextAlign TextAlign { get; init; }

    /// <summary>
    /// The box's own computed font and line height, for a box with lines (a paragraph): every line box starts "with a
    /// zero-width inline box with the element's font and line height properties. We call that imaginary box a 'strut'"
    /// (CSS 2.1 §10.8.1), so no line is lower than the box's own line height, whatever its runs are. Null when the
    /// producer of the model gives none (a box without lines; a model built by hand in a test): then the lines have no
    /// strut. The code front-end sets it on every paragraph.
    /// </summary>
    public TextStyle? Text { get; init; }

    /// <summary>The fewest lines of the box's paragraph a page may hold before a break inside it (CSS Fragmentation 3
    /// §3.3, <c>orphans</c>: "the minimum number of line boxes in a block container that must be left in a fragment
    /// before a fragmentation break"); initial value 2, an inherited property, so the front-end computes it for every
    /// box; at least 1. Used by inline layout.</summary>
    public int Orphans { get; init; } = 2;

    /// <summary>The fewest lines of the box's paragraph a page may hold after a break inside it (CSS Fragmentation 3
    /// §3.3, <c>widows</c>: "the minimum number of line boxes of a block container that must be left in a fragment after
    /// a break"); initial value 2, inherited, at least 1. Used by inline layout.</summary>
    public int Widows { get; init; } = 2;

    /// <summary>Where a table cell's content sits in the cell's height (CSS 2.1 §17.5.3, <c>vertical-align</c> on
    /// table cells). Used by the tracks algorithm for the boxes in a row and by a page-margin box; ignored elsewhere.
    /// <see cref="VerticalAlign.Baseline"/> is taken only by a table cell.</summary>
    public VerticalAlign VerticalAlign { get; init; }

    /// <summary>The column sizes of a box laid out by <see cref="LayoutAlgorithmId.Tracks"/> (like CSS Grid's
    /// <c>grid-template-columns</c>); empty for every other box.</summary>
    public ValueList<TrackSize> Columns { get; init; } = [];

    /// <summary>How wide a box laid out by <see cref="LayoutAlgorithmId.Tracks"/> is when none of its columns is a
    /// <see cref="TrackSize.Fill"/> column (CSS 2.1 §17.5.2.2, CSS Sizing 3 §3.2): <see cref="BoxWidth.Auto"/>, the CSS
    /// initial value, unless set. With a fill column the box takes the width it is given (<see cref="BoxWidth.Stretch"/>
    /// and <see cref="BoxWidth.Auto"/> mean the same) or its <see cref="BoxWidth.Fixed"/> or <see cref="BoxWidth.Percent"/>
    /// width. On a table cell, a <see cref="BoxWidth.Fixed"/> or <see cref="BoxWidth.Percent"/> width its column takes (CSS
    /// 2.1 §17.5.2). Ignored for every other box.</summary>
    public BoxWidth Width { get; init; } = BoxWidth.Auto;

    /// <summary>The width of a box laid out by <see cref="LayoutAlgorithmId.Flow"/> or <see cref="LayoutAlgorithmId.Inline"/>
    /// in block flow (CSS Sizing 3 §3.1, <c>width</c>), or null for <c>auto</c>, the initial value: the box then fills its
    /// containing block less its margins (CSS 2.1 §10.3.3). Not for a box inside a table or a row of page-margin boxes,
    /// whose columns are sized by the intrinsic widths of their content (<see cref="ModelCheck"/>).</summary>
    public SizeValue? SpecifiedWidth { get; init; }

    /// <summary>The smallest width of such a box (CSS Sizing 3 §3.2, <c>min-width</c>), or null for <c>auto</c>, which
    /// is 0 for a block box; it wins over <see cref="MaxWidth"/> (CSS 2.1 §10.4).</summary>
    public SizeValue? MinWidth { get; init; }

    /// <summary>The largest width of such a box (CSS Sizing 3 §3.2, <c>max-width</c>), or null for <c>none</c>.</summary>
    public SizeValue? MaxWidth { get; init; }

    /// <summary>The height of a box laid out by <see cref="LayoutAlgorithmId.Flow"/> or <see cref="LayoutAlgorithmId.Inline"/>
    /// in block flow (CSS Sizing 3 §3.1, <c>height</c>; CSS 2.1 §10.6.3), or null for <c>auto</c>, the initial value: the box
    /// is then as tall as its content. Content taller than the box overflows it and is drawn (<c>overflow: visible</c>, CSS
    /// 2.1 §11.1.1), and what follows the box starts at the box's end (case <c>sz-height</c>). Across a page break the box
    /// takes the rest of the page and the next page shows what the pages before did not take (CSS Fragmentation 3 §5.3;
    /// cases <c>sz-height-break</c>, <c>sz-height-rest-short</c>). Not for a box inside a table or a row of page-margin
    /// boxes (<see cref="ModelCheck"/>).</summary>
    public Length? SpecifiedHeight { get; init; }

    /// <summary>The smallest height of such a box (CSS Sizing 3 §3.2, <c>min-height</c>), or null for <c>auto</c>, which is
    /// 0 for a block box; it wins over <see cref="MaxHeight"/> and limits <see cref="SpecifiedHeight"/> (CSS 2.1 §10.7;
    /// case <c>sz-min-max-height</c>), and is shared over pages as a height is (case <c>sz-min-height-break</c>).</summary>
    public Length? MinHeight { get; init; }

    /// <summary>The largest height of such a box (CSS Sizing 3 §3.2, <c>max-height</c>), or null for <c>none</c>: taller
    /// content overflows it as it overflows a height (case <c>sz-max-height</c>).</summary>
    public Length? MaxHeight { get; init; }

    /// <summary>Which box <see cref="SpecifiedWidth"/>, <see cref="MinWidth"/>, <see cref="MaxWidth"/>,
    /// <see cref="SpecifiedHeight"/>, <see cref="MinHeight"/> and <see cref="MaxHeight"/> measure (CSS Box Model 3 §4.3);
    /// <see cref="BoxSizing.ContentBox"/>, the CSS initial value, unless set.</summary>
    public BoxSizing BoxSizing { get; init; }

    /// <summary>Which horizontal margins are <c>auto</c> (CSS 2.1 §10.3.3); each is 0 in <see cref="Margin"/>. They take
    /// the width the box leaves in its containing block, for a box laid out by <see cref="LayoutAlgorithmId.Flow"/> or
    /// <see cref="LayoutAlgorithmId.Inline"/>; where the box is as wide as its containing block or wider, they are 0.</summary>
    public AutoMargins AutoMargins { get; init; }

    /// <summary>The table part this box is (CSS Display 3 §2.4), or <see cref="TableDisplay.None"/>: a row group or a row
    /// of a box laid out by <see cref="LayoutAlgorithmId.Tracks"/>.</summary>
    public TableDisplay TableDisplay { get; init; }

    /// <summary>The height of a part of a box laid out by <see cref="LayoutAlgorithmId.Tracks"/>, named after CSS
    /// <c>height</c>, which is a least height there (CSS 2.1 §17.5.3: a row is as tall as the tallest of its height and
    /// its cells'): on a row the least height of its cells' border boxes; on a cell the least height of its content box,
    /// which the cell's padding and border make taller; on the table the least height of its border box, whose extra the
    /// body rows without a height share in proportion to their heights. Null for <c>auto</c>, unless set. Ignored for every
    /// other box.</summary>
    public Length? TableHeight { get; init; }

    /// <summary>Where a table's caption (<see cref="TableDisplay.Caption"/>) is drawn, named after <c>caption-side</c> (CSS
    /// 2.1 §17.4.1); <see cref="CaptionSide.Top"/>, the CSS initial value, unless set. Ignored for every other box.</summary>
    public CaptionSide CaptionSide { get; init; }

    /// <summary>How many columns and rows a table cell covers (HTML <c>colspan</c> / <c>rowspan</c>, HTML §4.9.11; CSS 2.1 §17.5);
    /// <see cref="CellSpan.Single"/> for every other box.</summary>
    public CellSpan Span { get; init; } = CellSpan.Single;

    /// <summary>How a table's grid lines are drawn where the table breaks, between two rows or inside one, named after CSS
    /// <c>box-decoration-break</c> (CSS Fragmentation 3 §5.4); <see cref="BoxDecorationBreak.Slice"/>, the CSS initial
    /// value, unless set. Used by the tracks algorithm for a table; every other box is sliced.</summary>
    public BoxDecorationBreak DecorationBreak { get; init; }

    /// <summary>How the borders of a box laid out by <see cref="LayoutAlgorithmId.Tracks"/> are drawn, named after CSS
    /// <c>border-collapse</c> (CSS 2.1 §17.6); <see cref="TableBorderModel.Collapse"/> unless set (where CSS's initial
    /// value is <c>separate</c>). Ignored for every other box.</summary>
    public TableBorderModel BorderModel { get; init; }

    /// <summary>The room between the cells of a box laid out by <see cref="LayoutAlgorithmId.Tracks"/> in the separated
    /// borders model (CSS 2.1 §17.6.1, <c>border-spacing</c>); <see cref="BorderSpacing.Zero"/> unless set. Never
    /// negative. Ignored in the collapsing border model and for every other box.</summary>
    public BorderSpacing BorderSpacing { get; init; }

    /// <summary>Which page-margin box of its edge this box is (CSS Paged Media 3 §5: the start, centre and end boxes
    /// of the row, <c>@top-left</c>, <c>@top-center</c> and <c>@top-right</c> on the top edge), for a child of a box laid
    /// out by <see cref="LayoutAlgorithmId.MarginBoxes"/>; <see cref="MarginBoxPlace.None"/> for every other box.</summary>
    public MarginBoxPlace MarginBoxPlace { get; init; }

    /// <summary>The place and size of a child of a box laid out by <see cref="LayoutAlgorithmId.Placed"/>, in that box's
    /// content box, and how it grows, hides and is drawn; null, the initial value, for every other box. Every child of a
    /// placed box has one and no other box has one (<see cref="ModelCheck"/>).</summary>
    public Placement? Placement { get; init; }

    /// <summary>How a box laid out by <see cref="LayoutAlgorithmId.Placed"/> that is itself a child of one (it has a
    /// <see cref="Placement"/>) grows with its children; <see cref="PlacedGrowth.GrowsWithChildren"/> unless set. Ignored
    /// for every other box.</summary>
    public PlacedGrowth PlacedGrowth { get; init; }

    /// <summary>Where the border lies: <see cref="BorderPlacement.Inside"/>, the CSS border box and the initial value, or
    /// <see cref="BorderPlacement.CentredCutByContainer"/>, as report definitions draw it, only on a child of a box laid out
    /// by <see cref="LayoutAlgorithmId.Placed"/> and on a table cell (<see cref="ModelCheck"/>).</summary>
    public BorderPlacement BorderPlacement { get; init; }
}

/// <summary>
/// The place of a child of a box laid out by <see cref="LayoutAlgorithmId.Placed"/> as it is designed: its border box's
/// left and top edges in the placed box's content box, and its width and height. The layout moves it down (or up) when
/// items above it grow or are left out, and makes it higher when it grows; its left and width stay.
/// </summary>
/// <param name="Left">The left edge; zero or more.</param>
/// <param name="Top">The designed top edge; zero or more.</param>
/// <param name="Width">The width, at which the child's content is laid out; zero or more.</param>
/// <param name="Height">The designed height, the least height the child has; zero or more.</param>
public sealed record Placement(Length Left, Length Top, Length Width, Length Height)
{
    /// <summary>The drawing order: children are drawn by this number (lower first), then by their designed top, then by their
    /// designed left; never in the order of the model. 0 unless set, drawn as an item without a <c>ZIndex</c>; a negative
    /// order is drawn before it (not measured: the engine's choice).</summary>
    public int Order { get; init; }

    /// <summary>Whether the child may get higher than <see cref="Height"/> when its content needs it; false unless set. A
    /// child laid out by <see cref="LayoutAlgorithmId.Placed"/> takes the height its own children give it
    /// (<see cref="BoxStyle.PlacedGrowth"/>), and one laid out by <see cref="LayoutAlgorithmId.Tracks"/> the height of the
    /// rows it prints, whatever this says.</summary>
    public bool Grows { get; init; }

    /// <summary>Whether and how the child is left out; <see cref="PlacedHiding.Shown"/> unless set.</summary>
    public PlacedHiding Hiding { get; init; }
}

/// <summary>The values of <see cref="BoxStyle.PlacedGrowth"/>: how a placed box that is a child of another placed box
/// grows when the lowest bottom of its children moves by d (their lowest new bottom less their lowest designed bottom).</summary>
public enum PlacedGrowth
{
    /// <summary>Its bottom moves by d, down or up (a report rectangle with <c>ConsumeContainerWhitespace</c> false). The
    /// initial value.</summary>
    GrowsWithChildren,

    /// <summary>Growth first fills the free space under its lowest child: its new bottom is the lower of its designed bottom
    /// (moved up by d when d is negative) and the lowest new bottom of its children (a report rectangle with
    /// <c>ConsumeContainerWhitespace</c> true).</summary>
    FillsFreeSpace,
}

/// <summary>The values of <see cref="Placement.Hiding"/>: how a child of a placed box is left out.</summary>
public enum PlacedHiding
{
    /// <summary>The child is drawn (the initial value).</summary>
    Shown,

    /// <summary>The child draws nothing and keeps its designed box: it does not grow and takes part in the pushing with
    /// that box, so it holds the children under it as a box that does not grow would (a report item hidden by the
    /// constant <c>true</c>).</summary>
    KeepsBox,

    /// <summary>The child draws nothing and is a box of no height at the top it would get: its new bottom is that top,
    /// while its designed bottom still counts in full among the designed bottoms of the items above another one (a
    /// report item hidden by an expression that gives true).</summary>
    NoHeight,
}

/// <summary>The values of <see cref="BoxStyle.BorderPlacement"/>: where a box's border lies.</summary>
public enum BorderPlacement
{
    /// <summary>Inside the border box, between the margin and the padding, as CSS places it (the initial value).</summary>
    Inside,

    /// <summary>
    /// Centred on the edge of the box, cut by the box of its container: the placed box it is a child of, or for a table
    /// cell its table. It takes no room: the content box is the box less its padding. A side on an edge of the container's
    /// box is drawn half as wide, on the inner half of the line, the other sides on the box's edges, as report definitions
    /// are printed (the layout's rule, measured). Solid sides only, without a border radius.
    /// </summary>
    CentredCutByContainer,
}

/// <summary>The values of <see cref="BoxStyle.MarginBoxPlace"/>: the three places of a row of page-margin boxes (CSS
/// Paged Media 3 §5), in horizontal left-to-right writing, the only one the engine has.</summary>
public enum MarginBoxPlace
{
    /// <summary>Not a page-margin box (the initial value).</summary>
    None,

    /// <summary>The box at the start of the row (<c>@top-left</c>, <c>@bottom-left</c>).</summary>
    Start,

    /// <summary>The box centred on the row (<c>@top-center</c>, <c>@bottom-center</c>).</summary>
    Center,

    /// <summary>The box at the end of the row (<c>@top-right</c>, <c>@bottom-right</c>).</summary>
    End,
}

/// <summary>
/// The values of <see cref="BoxStyle.DecorationBreak"/>, named after <c>box-decoration-break</c> (CSS Fragmentation 3
/// §5.4), for the grid lines of a table at a break between two rows or inside one.
/// </summary>
public enum BoxDecorationBreak
{
    /// <summary>The line is cut along its centre: its upper half ends the page and its lower half starts the next, as
    /// Chromium prints collapsed table borders. A row fits when it fits down to the centre of the line below it. A row
    /// cut inside itself gets no line at the cut.</summary>
    Slice,

    /// <summary>Each fragment of the table is closed by a whole line: the page ends with the whole line and the next
    /// page starts with it again, as word processors print tables; a row cut inside itself ends the page with the whole
    /// line below it and goes on under the whole line above it. For collapsed table borders this is the engine's
    /// rule, modelled on <c>clone</c> (which gives each fragment its own complete border); no specification defines it,
    /// and Chromium does not implement it for collapsed borders (it paints half the line on each side of a break).
    /// A row fits when it fits with the whole line below it.</summary>
    Clone,
}

/// <summary>
/// The values of <see cref="BoxStyle.Width"/>, named after the CSS <c>width</c> values they follow: for a table, how wide it
/// is when its columns do not fill the width it is given; for a table cell, the width its column takes from it. A closed
/// set.
/// </summary>
public abstract record BoxWidth
{
    private BoxWidth()
    {
    }

    /// <summary>As wide as its columns need, never wider than the width it is given (<c>width: auto</c>; CSS 2.1
    /// §17.5.2.2: "use max(MAX, CAPMIN)" when that is less than the containing block). Width left over the columns'
    /// maximum widths stays empty. The initial value; on a cell, no width.</summary>
    public static BoxWidth Auto { get; } = new Keyword("auto");

    /// <summary>As wide as the width it is given (<c>width: stretch</c>, CSS Sizing 3 §3.2: the margin box matches the
    /// containing block; for a table without horizontal margins this is <c>width: 100%</c>). The width left over the
    /// columns' maximum widths is shared over the auto columns in proportion to their maximum widths, or over the fixed
    /// columns in proportion to their widths when the table has no auto column (CSS Tables 3 §3.9.3.2, "Distributing
    /// excess width to columns": "increased in proportion to max-content width", as Chromium implements it). Only for a
    /// table.</summary>
    public static BoxWidth Stretch { get; } = new Keyword("stretch");

    /// <summary>
    /// A given width (CSS 2.1 §17.5.2, <c>width: &lt;length&gt;</c>). On a table, its border box (HTML's user agent sheet
    /// gives a table <c>box-sizing: border-box</c>): the columns share it as under <see cref="Stretch"/>, and a table
    /// whose columns need more is as wide as they need (cases <c>twd-table-wide</c>, <c>twd-table-narrow</c>,
    /// <c>twd-sum</c>). On a table cell, its content box: the cell's padding and border are added, and its column takes
    /// it as a preferred width in the automatic table layout and as an exact width in the fixed one (the tracks layout says
    /// which cell counts; cases <c>twd-cell-*</c>).
    /// </summary>
    /// <param name="Width">The width; zero or more.</param>
    public sealed record Fixed(Length Width) : BoxWidth
    {
        /// <summary>Formats as the width, for example <c>150pt</c>.</summary>
        /// <returns>The text form.</returns>
        public override string ToString() => Width.ToString();
    }

    /// <summary>
    /// A percentage of a width (CSS 2.1 §10.2, <c>width: &lt;percentage&gt;</c>). On a table, of the width it is given,
    /// its containing block's: its border box, which is then a given width as <see cref="Fixed"/> is (cases
    /// <c>tpa-table</c>: 80% and 50% of a page area of 276 pt make tables of 220.793 and 138 pt, in both border models and
    /// both table layouts; <c>tpa-fraction</c> b). On a table cell, in the automatic table layout, the share its column
    /// takes of the width the table's columns share (<see cref="TrackSize.Percent"/>; cases <c>tpa-auto</c>,
    /// <c>tpa-full</c>, <c>tpa-length</c>).
    /// </summary>
    /// <param name="Value">The percentage; more than zero.</param>
    public sealed record Percent(double Value) : BoxWidth
    {
        /// <summary>Formats as the percentage, for example <c>80%</c>.</summary>
        /// <returns>The text form.</returns>
        public override string ToString() => $"{InvariantNumber.Format(Value)}%";
    }

    private sealed record Keyword(string Name) : BoxWidth
    {
        public override string ToString() => Name;
    }
}

/// <summary>The values of <c>break-before</c> and <c>break-after</c> (CSS Fragmentation 3 §3.1) that this version
/// implements.</summary>
public enum BreakBetween
{
    /// <summary>Neither force nor forbid a break (the initial value).</summary>
    Auto,

    /// <summary>Avoid a break here (<c>avoid</c>): used only when no better break exists (§4.4 rules, by appeal).</summary>
    Avoid,

    /// <summary>Always force a page break here (<c>page</c>). Only for <c>break-before</c> in this model.</summary>
    Page,
}

/// <summary>The values of <c>break-inside</c> (CSS Fragmentation 3 §3.2) that this version implements.</summary>
public enum BreakInside
{
    /// <summary>Breaks inside the box are allowed (the initial value).</summary>
    Auto,

    /// <summary>Avoid breaking inside the box: keep it together on one page when it fits on one.</summary>
    Avoid,
}

/// <summary>The values of <c>vertical-align</c> for table cells (CSS 2.1 §17.5.3) that this version implements.</summary>
public enum VerticalAlign
{
    /// <summary>The content starts at the top of the cell (<c>top</c>). The default in this model; CSS's initial value
    /// is <see cref="Baseline"/>.</summary>
    Top,

    /// <summary>The content is centred in the cell's height (<c>middle</c>).</summary>
    Middle,

    /// <summary>The content ends at the bottom of the cell (<c>bottom</c>).</summary>
    Bottom,

    /// <summary>The cell is aligned on its first baseline (<c>baseline</c>): the row is as tall as its cells would be with
    /// their first baselines on one line. In the rows of a table's body the content stays at the top, as Chromium prints
    /// it; in header and footer rows Chromium lines the first baselines up and the engine does not yet. Only a table cell
    /// (a child of a row) takes it.</summary>
    Baseline,
}
