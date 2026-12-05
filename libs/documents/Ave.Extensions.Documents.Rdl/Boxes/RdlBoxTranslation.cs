using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Ave.Extensions.Documents.Core;
using Ave.Extensions.Documents.DocumentModel;
using Ave.Extensions.Documents.Fonts;
using Ave.Extensions.Documents.Images;
using Ave.Extensions.Documents.Rdl.Evaluation;
using Ave.Extensions.Documents.Rdl.Model;
using Ave.Extensions.ErrorPaths;
using Ave.Extensions.ErrorPaths.Functional;
using Ave.Extensions.Functional;
using CoreFontStyle = Ave.Extensions.Documents.Core.FontStyle;

namespace Ave.Extensions.Documents.Rdl.Boxes;

/// <summary>
/// The translation of an evaluated report to the document model (<see cref="RdlBoxGenerator"/>). The page area is a
/// placed box without a placement; it holds one placed child as large as the page area, which draws the body's fill and
/// border there (README.md of the reference: the body's background and border lie on the printable area), and that child
/// holds the body: a placed box from the top left of the page area, the report's <c>Width</c> wide and its body's
/// <c>Height</c> high, whose children are the body's items. So the body's fill is drawn first and its border after its
/// items, and the items' borders are cut by the body's box.
/// </summary>
internal sealed class RdlBoxTranslation
{
    /// <summary>The family of a text run that names none.</summary>
    internal const string DefaultFamily = "Arial";

    /// <summary>The size of a text run that names none.</summary>
    private static readonly Length DefaultSize = Length.FromPoints(10);

    /// <summary>The width of a solid border side that names none.</summary>
    private static readonly Length DefaultBorderWidth = Length.FromPoints(1);

    /// <summary>RDL's page when the report names none: US Letter, no margins.</summary>
    private static readonly Length DefaultPageWidth = Length.FromPoints(612);

    private static readonly Length DefaultPageHeight = Length.FromPoints(792);

    private readonly RdlReport _report;
    private readonly FontSet _fonts;

    // The definition whose items are translated: the main report's, or a subreport's inside its item (its file for the
    // places, its embedded images, its language).
    private RdlReport _source;
    private string? _language;

    // The main report's language: a subreport without its own prints in it, also inside another subreport.
    private readonly string? _mainLanguage;

    // The width of each item after the sideways rule, found once (Across).
    private readonly Dictionary<RdlEvaluatedItem, double> _widths = new(ReferenceEqualityComparer.Instance);
    private readonly List<Error> _problems = [];
    private readonly List<TrueTypeFont> _used = [];
    private readonly Dictionary<(string Family, int Weight, bool Italic), bool> _checked = [];
    private readonly Dictionary<(string Family, int Weight, bool Italic), TrueTypeFont> _faces = [];
    private readonly Dictionary<(RdlReport Report, string Name), Result<ImageData, Error>> _images = [];
    private int _next = 1;

    /// <summary>The table rows translated on this thread, for the tests of bounded work: a table whose printed rows do not
    /// fit the page area is refused before its rows are translated.</summary>
    [ThreadStatic]
    internal static long RowsTranslated;

    private RdlBoxTranslation(RdlReport report, FontSet fonts)
    {
        _report = report;
        _source = report;
        _language = report.Language is { IsExpression: false } constant && constant.Value.Length > 0 ? constant.Value : null;
        _mainLanguage = _language;
        _fonts = fonts;
    }

    /// <summary>Translates an evaluated report: the boxes, or every problem (failing value expressions, missing fonts,
    /// what is refused for now) as parts of one error.</summary>
    public static Result<RdlBoxes, Error> Translate(RdlEvaluatedReport evaluated, ValueList<RdlWarning> warnings, FontSet fonts)
    {
        var translation = new RdlBoxTranslation(evaluated.Definition, fonts ?? new FontSet([]));
        var diagnostics = new List<Error>();
        foreach (var warning in warnings)
        {
            switch (warning.Kind)
            {
                case RdlWarningKind.Expression or RdlWarningKind.Aggregate:
                    translation._problems.Add(warning.ToError(translation._report.SourceName));
                    break;
                case RdlWarningKind.MissingField:
                    diagnostics.Add(translation.Problem(RdlErrorCodes.Data.Field, warning.Subreport is null ? warning.Message : $"In the subreport '{InputQuote.Of(warning.Subreport)}': {warning.Message}", warning.ItemName, warning.Position, warning.SourceName));
                    break;
                default:
                    diagnostics.Add(translation.Problem(RdlErrorCodes.Invalid.Value, warning.Subreport is null ? warning.Message : $"In the subreport '{InputQuote.Of(warning.Subreport)}': {warning.Message}", warning.ItemName, warning.Position, warning.SourceName));
                    break;
            }
        }

        var document = translation.Document(evaluated);
        return translation._problems.Count > 0
            ? Result<RdlBoxes, Error>.Failure(DiagnosticLimits.Aggregate(translation._problems))
            : Result<RdlBoxes, Error>.Success(new RdlBoxes(document, new FontSet([.. translation._used]), [.. DiagnosticLimits.Kept(diagnostics, _ => false)]));
    }

    private Error Problem(ErrorCode code, string message, string value, TextPosition position, string? sourceName = null) =>
        new Error(code, message).With(ErrorMetadataKeys.Value, InputQuote.Data(value)).WithSource(sourceName ?? _source.SourceName, position);


    private void Refuse(string what, string message, TextPosition position) =>
        _problems.Add(Problem(RdlErrorCodes.Unsupported.Layout, message, what, position));

    private NodeId Next() => new(_next++);

    private SourceLocation At(TextPosition position) => new SourceLocation(_source.SourceName, position.Line) { Column = position.Column };

    // ---- The page and the body ---------------------------------------------------------------------------------------

    private StyledDocument Document(RdlEvaluatedReport evaluated)
    {
        var page = _report.Page;
        var width = page?.PageWidth?.Length ?? DefaultPageWidth;
        var height = page?.PageHeight?.Length ?? DefaultPageHeight;
        var margins = new Edges(
            page?.TopMargin?.Length ?? Length.Zero,
            page?.RightMargin?.Length ?? Length.Zero,
            page?.BottomMargin?.Length ?? Length.Zero,
            page?.LeftMargin?.Length ?? Length.Zero);
        var pageStyle = new PageStyle(width, height, margins);
        var areaWidth = pageStyle.AreaWidth.Points;
        foreach (var (size, name) in new[] { (page?.PageWidth, "PageWidth"), (page?.PageHeight, "PageHeight") })
        {
            if (size is { } given && given.Length.Points > ModelLimits.MaxLength.Points)
            {
                _problems.Add(Problem(DocumentErrorCodes.Input.Invalid.PageSize,
                    $"The page's {name} is {Points(given.Length.Points)}, more than the document model allows ({ModelLimits.MaxLength}).", name, given.Position));
            }
        }

        pageStyle = Sections(pageStyle, Section(page?.PageHeader, evaluated.PageHeader, "PageHeader"), Section(page?.PageFooter, evaluated.PageFooter, "PageFooter"));
        var body = _report.Body;
        var bodyWidth = Widened(evaluated.Body, _report.Width.Length.Points);
        var printable = (float)((float)((page?.PageWidth is { } pageWidth ? WrittenMillimetres(pageWidth) : Millimetres(DefaultPageWidth.Points)) - WrittenMillimetres(page?.LeftMargin)) - WrittenMillimetres(page?.RightMargin));
        var (edge, decider) = BodyEdge(evaluated.Body);
        if (PassesArea(edge, printable))
        {
            var who = decider is null ? "its Width" : $"set by the item '{InputQuote.Of(decider.Definition.Frame.Name)}'";
            Refuse(decider?.Definition.Frame.Name ?? "Width", $"The body's right edge, after its content moved it, lies {Points(edge * 72 / 25.4)} from its left edge ({who}), past the page less its margins ({Points(areaWidth)}) by more than 0.01 mm; pages across are not laid out yet.", decider?.Definition.Frame.Position ?? _report.Width.Position);
        }

        var language = _report.Language is { IsExpression: false } constant && constant.Value.Length > 0 ? constant.Value : null;
        var bodyStyle = body.Style;
        if (bodyStyle?.BackgroundColor is { IsExpression: true } expression)
        {
            Refuse("BackgroundColor", "The body's background colour is an expression; only a constant colour is laid out on the body.", expression.Position);
        }

        var growth = Growth();
        var bodyBox = new Box(Next(), SemanticRole.Generic, LayoutAlgorithmId.Placed,
            BoxStyle.Initial with
            {
                Placement = new Placement(Length.Zero, Length.Zero, BodyBoxWidth(bodyWidth, edge), body.Height.Length) { Order = int.MinValue },
                PlacedGrowth = growth,
            },
            Items(evaluated.Body, 0), At(body.Position));
        var area = new Box(Next(), SemanticRole.Generic, LayoutAlgorithmId.Placed,
            BoxStyle.Initial with
            {
                // A body left without width (its only item a subreport without rows at its left) draws no fill
                // (page-body-sub-no-rows).
                Background = edge > 0 && bodyStyle?.BackgroundColor is { IsExpression: false } fill ? fill.Value.Value : null,
                Border = BorderOf(bodyStyle),
                BorderPlacement = BorderPlacement.CentredCutByContainer,
            },
            [bodyBox], At(body.Position));
        var root = new Box(Next(), SemanticRole.Document, LayoutAlgorithmId.Flow, BoxStyle.Initial, [area], At(_report.Position)) { Language = language };
        return new StyledDocument(new DocumentMetadata(null, null) { Language = language }, pageStyle, root) { Profile = Profile };
    }

    /// <summary>The width of the body's box: widened by its subreports as a rectangle is (<see cref="Widened"/>), and
    /// narrowed to its right edge after the rules of one page where that lies left of its <c>Width</c>, so the borders of
    /// its items are cut there (<c>page-body-sub-narrows</c>).</summary>
    private Length BodyBoxWidth(double widened, float edge)
    {
        var written = _report.Width.Length.Points;
        if (widened > written + Tolerance)
        {
            return Length.FromPoints(widened);
        }

        var narrowed = edge * 72 / 25.4;
        return edge > 0 && narrowed < written - Tolerance ? Length.FromPoints(narrowed) : _report.Width.Length;
    }

    /// <summary>A page header or footer: the area where it prints and the area where it does not, both of its height (the
    /// reference keeps the height on a page that does not print it, <c>page-hf-none-*</c>); null without one. Its items
    /// lie at their places from its top left corner, on its own fill and inside its border, which it cuts.</summary>
    private (RdlPageSection Section, PageArea Printed, PageArea Empty)? Section(RdlPageSection? section, ValueList<RdlEvaluatedItem> items, string name)
    {
        if (section is null)
        {
            return null;
        }

        var style = section.Style;
        if (style?.BackgroundColor is { IsExpression: true } expression)
        {
            Refuse(name, $"The {(name == "PageHeader" ? "page header" : "page footer")}'s background colour is an expression; only a constant colour is laid out on it.", expression.Position);
        }

        var content = new Box(Next(), SemanticRole.Generic, LayoutAlgorithmId.Placed,
            BoxStyle.Initial with
            {
                Background = style?.BackgroundColor is { IsExpression: false } fill ? fill.Value.Value : null,
                Border = BorderOf(style),
                BorderPlacement = BorderPlacement.CentredCutByContainer,
            },
            Items(items, 0), At(section.Position));
        var empty = new Box(Next(), SemanticRole.Generic, LayoutAlgorithmId.Placed, BoxStyle.Initial, [], At(section.Position));
        var height = section.Height.Length;
        return (section, new PageArea(content, height), new PageArea(empty, height));
    }

    /// <summary>
    /// The page templates of a report with a page header or footer (the reference's "Page header and footer"): on the pages
    /// between the first and the last both print; on the first page of a longer report each prints by its own
    /// <c>PrintOnFirstPage</c>, on its last page by its own <c>PrintOnLastPage</c>; on a report of one page the header
    /// follows only <c>PrintOnFirstPage</c> and the footer only <c>PrintOnLastPage</c> (<c>page-hf-split-*</c>,
    /// <c>page-hf-swap-*</c>, <c>page-hf-first-only-1</c>, <c>page-hf-last-only-1</c>, <c>page-hf-none-*</c>). Where one
    /// does not print, its area stays, empty. A setting that is absent counts as false, as the RDL specification says
    /// ([MS-RDL] 2.9.3, 2.9.4: "If this element is not present, its value is interpreted as false"; not measured: every
    /// reference case sets both).
    /// </summary>
    private static PageStyle Sections(PageStyle page, (RdlPageSection Section, PageArea Printed, PageArea Empty)? header, (RdlPageSection Section, PageArea Printed, PageArea Empty)? footer)
    {
        if (header is null && footer is null)
        {
            return page;
        }

        static PageArea? On((RdlPageSection Section, PageArea Printed, PageArea Empty)? area, Func<RdlPageSection, bool?> setting) =>
            area is { } given ? (setting(given.Section) == true ? given.Printed : given.Empty) : null;

        return page with
        {
            Template = new PageTemplate(header?.Printed, footer?.Printed),
            FirstPage = new PageTemplate(On(header, section => section.PrintOnFirstPage), On(footer, section => section.PrintOnFirstPage)),
            LastPage = new PageTemplate(On(header, section => section.PrintOnLastPage), On(footer, section => section.PrintOnLastPage)),
            OnlyPage = new PageTemplate(On(header, section => section.PrintOnFirstPage), On(footer, section => section.PrintOnLastPage)),
        };
    }

    /// <summary>ReportViewer's text rules, which the RDL front-end follows (README.md of the reference, "What the reference
    /// does"); every other policy keeps its default.</summary>
    internal static LayoutProfile Profile { get; } = new()
    {
        FontMetricRounding = FontMetricRounding.WindowsThousandthInches,
        LengthRounding = LengthRounding.ThousandthInches,
        TextAdvances = TextAdvances.MeasuredKernedDrawnPlain,
        TextClip = TextClip.ContentBox,
        LineBreakRules = LineBreakRules.ReportViewer,
        GrowthDrift = GrowthDrift.TenThousandthMillimetre,
        PlacedOverflow = PlacedOverflow.SheetCutIntoPages,
        PageEndLines = PageEndLines.MovedPastHalfThousandthInch,
        BodyClip = BodyClip.BodyArea,
        PageAreaOverflow = PageAreaOverflow.CutAtAreaEdge,
        PageAreaPaintOrder = PageAreaPaintOrder.BodyFooterHeader,
    };

    /// <summary>Places are compared to a thousandth of a point: the precision the definition's sizes are read to.</summary>
    private const double Tolerance = 0.001;

    /// <summary>
    /// The allowance of a body wider than the page area, 0.01 mm, in the comparison the reference makes with it (README of
    /// the reference, "The page and the body": <c>page-body-hair-*</c>): each size as written, taken to five decimals half
    /// to even, in millimetres as a single-precision number (<see cref="WrittenMillimetres"/>); the printable width is the
    /// page less both margins, the reach the sum of the sizes that make it (the body's <c>Width</c>; an item's left and
    /// width; a table's left and columns), each step in single precision; a page across only when the reach passes the
    /// printable width by more than the allowance (<see cref="PassesArea"/>). So 260.02834 pt in 260 pt (0.0099978 mm, but
    /// more than 0.01 in single-precision millimetres) passes, and 18.001005 cm in 18 cm (18.00100 to five decimals) does
    /// not. The same value as the layout's allowance of the keep limit (<c>PlacedPages.KeepAllowance</c>), which this
    /// assembly does not see.
    /// </summary>
    internal const float WidthAllowance = 0.01f;

    /// <summary>Whether a reach passes the printable width by more than <see cref="WidthAllowance"/>, both in
    /// single-precision millimetres.</summary>
    internal static bool PassesArea(float reach, float printable) => (float)(reach - printable) > WidthAllowance;

    /// <summary>A size as written, taken to five decimals half to even, in millimetres as a single-precision number; none is
    /// 0. A size the reader took in another form than a number and a unit counts by its length.</summary>
    internal static float WrittenMillimetres(RdlSize? size)
    {
        if (size is null)
        {
            return 0;
        }

        var text = size.Text.Trim();
        var unitStart = text.Length;
        while (unitStart > 0 && char.IsAsciiLetter(text[unitStart - 1]))
        {
            unitStart--;
        }

        var perUnit = text[unitStart..].ToLowerInvariant() switch
        {
            "pt" => 25.4 / 72,
            "in" => 25.4,
            "cm" => 10.0,
            "mm" => 1.0,
            _ => double.NaN,
        };
        return !double.IsNaN(perUnit) && decimal.TryParse(text[..unitStart], NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var written)
            ? (float)((float)decimal.Round(written, 5, MidpointRounding.ToEven) * (float)perUnit)
            : Millimetres(size.Length.Points);
    }

    /// <summary>A length the translation found (a width a subreport changed, a place the sideways rule moved), in
    /// millimetres as a single-precision number.</summary>
    private static float Millimetres(double points) => (float)(points * 25.4 / 72);

    /// <summary>
    /// The body's right edge after the rules of one page moved its content, in the comparison's millimetres
    /// (<see cref="WidthAllowance"/>; README of the reference, "How the reference breaks pages": <c>page-body-sub-*</c>,
    /// <c>page-body-wide-*</c>, <c>page-body-hair-*</c>): the body starts from its reach, the further of its <c>Width</c>
    /// and its items' written right edges, and follows the rectangle's right-edge rule (<see cref="ContainerRight"/>).
    /// Every edge is the sum of the written sizes that make it, each step in single precision. With the item whose new
    /// right edge decided it, or null when the body's <c>Width</c> did.
    /// </summary>
    private (float Edge, RdlEvaluatedItem? Item) BodyEdge(IReadOnlyList<RdlEvaluatedItem> items)
    {
        var width = WrittenMillimetres(_report.Width);
        if (items.Count == 0)
        {
            return (width, null);
        }

        var reach = items.Select(WrittenRight).Prepend(width).Max();
        var (moved, mover) = Moved(items);
        var edge = ContainerRight(reach, items);

        // What decided: the content when it moved the edge, or when its rightmost item ends where the body does; else the
        // body's Width.
        var byContent = Math.Abs(edge - width) > 1e-4 && (Math.Abs(moved - edge) < 1e-4 || Math.Abs(moved - items.Max(WrittenRight)) > 1e-4);
        return (edge, byContent ? mover : null);
    }

    /// <summary>The rightmost new right edge of the items of one container, with its item: each item's
    /// <see cref="NewRight"/>, moved by as much as the sideways rule moved it (<c>sub-wide-rect-consume-false</c>).</summary>
    private (float Right, RdlEvaluatedItem Item) Moved(IReadOnlyList<RdlEvaluatedItem> children)
    {
        var across = Across(children);
        var (right, item) = (float.NegativeInfinity, children[0]);
        for (var i = 0; i < children.Count; i++)
        {
            var shift = across[i].Left - LeftOf(children[i].Definition);
            var own = Math.Abs(shift) > Tolerance ? (float)(NewRight(children[i]) + Millimetres(shift)) : NewRight(children[i]);
            if (own > right)
            {
                (right, item) = (own, children[i]);
            }
        }

        return (right, item);
    }

    /// <summary>A container's right edge from its reach, <c>ConsumeContainerWhitespace</c> turned on its side (the main
    /// report's setting): d is the rightmost new right edge of its children less their rightmost written right edge; true:
    /// the further of its reach moved by d when d is negative and that new edge; false: its reach moved by d.</summary>
    private float ContainerRight(float reach, IReadOnlyList<RdlEvaluatedItem> children)
    {
        var moved = Moved(children).Right;
        var d = (float)(moved - children.Max(WrittenRight));
        return _report.ConsumeContainerWhitespace == true ? Math.Max((float)(reach + Math.Min(d, 0)), moved) : (float)(reach + d);
    }

    /// <summary>An item's written right edge: its left and width, a table's left and columns.</summary>
    private static float WrittenRight(RdlEvaluatedItem item) => WrittenEdge(item.Definition);

    private static float WrittenEdge(RdlReportItem item)
    {
        var edge = WrittenMillimetres(item.Frame.Left);
        foreach (var size in item is RdlTablix tablix ? tablix.ColumnWidths.Select(width => (RdlSize?)width) : [item.Frame.Width])
        {
            edge = (float)(edge + WrittenMillimetres(size));
        }

        return edge;
    }

    // Each item's new right edge, found once (NewRight): the rule walks every item of every nesting once.
    private readonly Dictionary<RdlEvaluatedItem, float> _newRights = new(ReferenceEqualityComparer.Instance);

    /// <summary>An item's right edge after the rules of one page: a subreport as wide as its body's reach, its
    /// <c>Width</c> or its items' new right edges, the further, all the way down (a subreport that widens inside another
    /// widens it); one without rows and a textbox hidden by an expression no width at their left; a rectangle by
    /// <see cref="ContainerRight"/>; a table and a list as wide as their columns after a subreport in a cell widened them
    /// (<c>sub-wide-cell</c>, <c>sub-span-*</c>, <c>sub-wide-list</c>; a list's block never narrows, <c>page-body-sub-in-list</c>);
    /// every other item its written right edge.</summary>
    private float NewRight(RdlEvaluatedItem item)
    {
        if (_newRights.TryGetValue(item, out var known))
        {
            return known;
        }

        var left = WrittenMillimetres(item.Definition.Frame.Left);
        float right;
        switch (item)
        {
            case RdlEvaluatedSubreport { NoRows: true }:
            case RdlEvaluatedTextbox { Hiding: RdlHiding.Expression }:
                right = left;
                break;
            case RdlEvaluatedSubreport { Hiding: RdlHiding.Shown, Report: { } report } subreport:
                var inner = subreport.Body.Where(child => !Collapsed(child)).ToList();
                var body = WrittenMillimetres(report.Width);
                right = (float)(left + (inner.Count > 0 ? Math.Max(body, Moved(inner).Right) : body));
                break;
            case RdlEvaluatedRectangle { Hiding: RdlHiding.Shown } rectangle when rectangle.Items.Count > 0:
                var reach = rectangle.Items.Select(WrittenRight).Prepend(WrittenMillimetres(rectangle.Definition.Frame.Width)).Max();
                right = (float)(left + ContainerRight(reach, rectangle.Items));
                break;
            case RdlEvaluatedTablix { Hiding: RdlHiding.Shown } tablix:
                var columns = Columns(tablix).Sum();
                right = Math.Abs(columns - DesignedWidth(tablix.Definition)) > Tolerance ? (float)(left + Millimetres(columns)) : WrittenRight(item);
                break;
            default:
                right = WrittenRight(item);
                break;
        }

        _newRights[item] = right;
        return right;
    }

    private static string Points(double value) => InvariantNumber.Format(Math.Round(value, 3)) + " pt";

    /// <summary>How a rectangle (and the body) grows with its children: <c>ConsumeContainerWhitespace</c> true fills the
    /// free space under its lowest child first, false (RDL's default) grows it by the full amount.</summary>
    private PlacedGrowth Growth() => _report.ConsumeContainerWhitespace == true ? PlacedGrowth.FillsFreeSpace : PlacedGrowth.GrowsWithChildren;

    // ---- Items -------------------------------------------------------------------------------------------------------

    /// <summary>The items of one container, each with its place in the drawing order as its <see cref="Placement.Order"/>
    /// (<see cref="DrawingOrder"/>).</summary>
    /// <param name="items">The evaluated items in definition order.</param>
    /// <param name="offset">The designed top of their container below the body's top.</param>
    private ValueList<Node> Items(IReadOnlyList<RdlEvaluatedItem> items, double offset)
    {
        var order = DrawingOrder([.. items.Select(item => item.Definition.Frame)]);
        var ranks = new int[order.Length];
        for (var rank = 0; rank < order.Length; rank++)
        {
            ranks[order[rank]] = rank;
        }

        var across = Across(items);
        return [.. items.Select((item, index) => Item(item, offset, ranks[index], across[index]))];
    }

    // ---- Across: the sideways rule -----------------------------------------------------------------------------------

    /// <summary>
    /// The places across of the items of one container (README of the reference, "A subreport in the body"): an item moves
    /// right by the rightmost new right edge of the items that end left of it (their designed right edge not right of its
    /// designed left edge, at any height) less their rightmost designed right edge, the rule of pushing down the page turned
    /// on its side; with none it stays (<c>sub-body-place</c>, <c>-wide</c>, <c>-across</c>, <c>-across-narrow</c>,
    /// <c>-border</c>). Only a change of width moves anything, and only a subreport, a subreport without rows or a textbox
    /// hidden by an expression (boxes of no width), or a container whose children do, changes width (<see cref="WidthOf"/>),
    /// so a report without subreports and without textboxes hidden by an expression keeps every place; one with such a
    /// textbox moves the items right of it left, in the body as in a rectangle (<c>layout-body-hidden-right-item</c>,
    /// <c>layout-rect-hidden-right-item</c>). Widths never depend on the
    /// text, so the translation places across itself and the layout gets the places as they are; the pushing down the page
    /// stays the layout's. Bounded work: as the layout's pushing, a sort by designed left and a heap of the items left of the
    /// next one by designed right edge.
    /// </summary>
    /// <param name="items">The items in definition order.</param>
    /// <returns>Each item's new left and width, in its container.</returns>
    private (double Left, double Width)[] Across(IReadOnlyList<RdlEvaluatedItem> items)
    {
        var across = new (double Left, double Width)[items.Count];
        var waiting = new PriorityQueue<int, double>();
        var (any, rightmostNew, rightmostDesigned) = (false, double.NegativeInfinity, double.NegativeInfinity);
        foreach (var index in Enumerable.Range(0, items.Count).OrderBy(i => LeftOf(items[i].Definition)).ThenBy(i => i))
        {
            var left = LeftOf(items[index].Definition);
            while (waiting.TryPeek(out var before, out var right) && right <= left + Tolerance)
            {
                waiting.Dequeue();
                (any, rightmostNew, rightmostDesigned) = (true, Math.Max(rightmostNew, across[before].Left + across[before].Width), Math.Max(rightmostDesigned, right));
            }

            across[index] = (any ? left + (rightmostNew - rightmostDesigned) : left, WidthOf(items[index]));
            waiting.Enqueue(index, left + DesignedWidth(items[index].Definition));
        }

        return across;
    }

    private static double LeftOf(RdlReportItem item) => item.Frame.Left?.Length.Points ?? 0;

    /// <summary>The designed width of an item: a table's is the sum of its columns, whatever its <c>Width</c> (it moves
    /// nothing across by the difference: <c>sub-side-table-width</c>).</summary>
    private static double DesignedWidth(RdlReportItem item) =>
        item is RdlTablix tablix ? tablix.ColumnWidths.Sum(width => width.Length.Points) : item.Frame.Width?.Length.Points ?? 0;

    /// <summary>The width of an item after the sideways rule: a shown subreport the width of its body
    /// (<see cref="BodyWidth"/>), a rectangle that holds one as wide as <see cref="Widened"/> says, a table as wide as its
    /// columns (<see cref="Columns"/>); a subreport without rows and a textbox hidden by an expression none; every other
    /// item, and one hidden otherwise, its designed width.</summary>
    private double WidthOf(RdlEvaluatedItem item)
    {
        if (_widths.TryGetValue(item, out var known))
        {
            return known;
        }

        var designed = DesignedWidth(item.Definition);
        var width = item.Hiding != RdlHiding.Shown ? (item is RdlEvaluatedTextbox && item.Hiding == RdlHiding.Expression ? 0 : designed) : item switch
        {
            RdlEvaluatedSubreport { NoRows: false, Report: { } report } subreport => BodyWidth(report, subreport.Body),

            // A subreport without rows is a box of no width at its left, as it is one of no height at its top, and so is a
            // textbox hidden by an expression (above): what lies right of it moves left by the sideways rule, and a
            // rectangle whose rightmost child it is ends further left (sub-empty-rect-*, layout-rect-hidden-right*).
            RdlEvaluatedSubreport { NoRows: true } => 0,
            RdlEvaluatedRectangle rectangle => Widened(rectangle.Items, designed),
            RdlEvaluatedTablix tablix => Columns(tablix).Sum(),
            _ => designed,
        };
        _widths[item] = width;
        return width;
    }

    /// <summary>Whether an item is left out of the sizes of its container: hidden by an expression, a table hidden so, a
    /// subreport whose datasets have no rows (each a box of no height).</summary>
    private static bool Collapsed(RdlEvaluatedItem item) => item.Hiding == RdlHiding.Expression || item is RdlEvaluatedSubreport { NoRows: true };

    /// <summary>The width of a subreport's body: the definition's <c>Width</c>, or the right edge of its rightmost item after
    /// the sideways rule where that lies further out (<c>sub-body-wide</c>, <c>sub-body-across-narrow</c>; an item hidden in
    /// an instance does not count, <c>sub-wide-cell-mixed</c>). The main report's body widens as a rectangle does
    /// (<see cref="Widened"/>): with <c>ConsumeContainerWhitespace</c> false a subreport that pushes the items right of it
    /// widens the body by as much, and a body wider than the page needs pages across (<c>sub-wide-rect-consume-false</c>,
    /// <c>sub-page-wide</c>), which are refused.</summary>
    private double BodyWidth(RdlReport report, IReadOnlyList<RdlEvaluatedItem> items)
    {
        var width = report.Width.Length.Points;
        var across = Across(items);
        for (var i = 0; i < items.Count; i++)
        {
            if (!Collapsed(items[i]))
            {
                width = Math.Max(width, across[i].Left + across[i].Width);
            }
        }

        return width;
    }

    /// <summary>Whether any item moved across or changed width.</summary>
    private static bool Changed(IReadOnlyList<RdlEvaluatedItem> items, (double Left, double Width)[] across) =>
        Enumerable.Range(0, items.Count).Any(i => Math.Abs(across[i].Left - LeftOf(items[i].Definition)) > Tolerance || Math.Abs(across[i].Width - DesignedWidth(items[i].Definition)) > Tolerance);

    /// <summary>
    /// The width of a rectangle whose children changed width or moved across, by the rule of
    /// <c>ConsumeContainerWhitespace</c> turned on its side (the main report's setting): with true its right edge is the
    /// further of its designed right edge, moved left by as much as its children's rightmost right edge moved left, and its
    /// rightmost child's right edge; with false it moves by as much as the rightmost right edge of its children moved
    /// (<c>sub-wide-rect</c>, <c>-consume-false</c>, <c>sub-wide-rect-apart</c>, <c>-consume-false</c>). A rectangle whose
    /// children all keep their places across keeps its width.
    /// </summary>
    private double Widened(IReadOnlyList<RdlEvaluatedItem> children, double width)
    {
        var across = Across(children);
        if (children.Count == 0 || !Changed(children, across))
        {
            return width;
        }

        var designed = Enumerable.Range(0, children.Count).Max(i => LeftOf(children[i].Definition) + DesignedWidth(children[i].Definition));
        var now = Enumerable.Range(0, children.Count).Max(i => across[i].Left + across[i].Width);
        var moved = now - designed;
        return _report.ConsumeContainerWhitespace == true ? Math.Max(width + Math.Min(0, moved), now) : width + moved;
    }

    /// <summary>The widths of a table's columns: a column that holds a subreport is as wide as the widest of its
    /// instances' bodies where that is wider, on every row (<c>sub-wide-cell</c>, <c>sub-wide-cell-mixed</c>), and a list's
    /// column as wide as its widest block (<c>sub-wide-list</c>); the columns after it move with it. A subreport in a cell
    /// that spans columns widens the last of them by as much as its body is wider than they are together, on every row
    /// (<c>sub-span-*</c>); another item in such a cell widens nothing (not measured).</summary>
    private double[] Columns(RdlEvaluatedTablix tablix)
    {
        var designed = tablix.Tablix.ColumnWidths.Select(width => width.Length.Points).ToArray();
        var widths = designed.ToArray();
        foreach (var row in tablix.Rows.Where(row => row.Hiding == RdlHiding.Shown))
        {
            var column = 0;
            foreach (var cell in row.Cells)
            {
                if (column < widths.Length && Math.Max(1, cell.Definition.ColSpan) == 1 && cell.Contents is { Hiding: RdlHiding.Shown } contents)
                {
                    widths[column] = Math.Max(widths[column], contents switch
                    {
                        RdlEvaluatedSubreport { NoRows: false } => WidthOf(contents),
                        RdlEvaluatedRectangle block => Block(block, designed[column]),
                        _ => 0,
                    });
                }

                column++;
            }
        }

        // A subreport in a cell that spans columns widens the last of them by as much as its body is wider than they are
        // together, after the columns that single cells widen (sub-span-2-wide, -3-wide; -2-exact and -2-narrow keep them).
        foreach (var row in tablix.Rows.Where(row => row.Hiding == RdlHiding.Shown))
        {
            var column = 0;
            foreach (var cell in row.Cells)
            {
                var span = Math.Max(1, cell.Definition.ColSpan);
                if (span > 1 && column + span <= widths.Length && cell.Contents is RdlEvaluatedSubreport { Hiding: RdlHiding.Shown, NoRows: false } contents)
                {
                    var spanned = widths.Skip(column).Take(span).Sum();
                    widths[column + span - 1] += Math.Max(0, WidthOf(contents) - spanned);
                }

                column++;
            }
        }

        return widths;
    }

    /// <summary>The width of a list's block of a column <paramref name="width"/> wide: the right edge of its rightmost
    /// child where that lies further out, once a child changed width or moved across (<c>sub-wide-list</c>).</summary>
    private double Block(RdlEvaluatedRectangle block, double width)
    {
        var across = Across(block.Items);
        return Changed(block.Items, across) ? Math.Max(width, across.Max(place => place.Left + place.Width)) : width;
    }

    /// <summary>
    /// The order in which the reference draws the items of one container (README of the reference, "Drawing order"),
    /// as their indexes in definition order: two sorts after each other, the first of the items in definition order by
    /// their top, then their left, the second of that result by their <c>ZIndex</c> (absent counts as 0). Both are the
    /// introspective sort of .NET's array sort, which keeps no order among equal keys past 16 items: up to 16 items it
    /// sorts by insertion and so gives the order by <c>ZIndex</c>, top, left and definition; past 16 the order of top and
    /// left is lost even when no item has a <c>ZIndex</c>, and so it is in the reference (<c>order-many-*</c>: 36 cases of
    /// 16 to 200 boxes, every one drawn as these two sorts leave it, on .NET Framework 4.8 and on .NET 10 alike). The sort is
    /// that algorithm written out in the engine (<see cref="IntrospectiveSort"/>), so a later runtime that sorts otherwise
    /// does not change the order. The same holds inside a rectangle
    /// (<c>order-many-17-left-rect</c>, <c>-40-mixed-rect</c>) and for items of mixed kinds (<c>order-many-20-kinds</c>), and
    /// tops are compared finer than 0.0001 mm (<c>order-many-17-step-*</c>: tops 0.01 pt, 0.001 pt and 0.0001 mm apart
    /// sort by top): the designed values are compared as they are, in points.
    /// </summary>
    /// <param name="frames">The items' frames in definition order.</param>
    /// <returns>The indexes of the items in the order they are drawn.</returns>
    internal static int[] DrawingOrder(IReadOnlyList<RdlItemFrame> frames)
    {
        var order = Enumerable.Range(0, frames.Count).ToArray();
        static double Top(RdlItemFrame frame) => frame.Top?.Length.Points ?? 0;
        static double Left(RdlItemFrame frame) => frame.Left?.Length.Points ?? 0;
        IntrospectiveSort.Sort(order, (a, b) => Top(frames[a]) != Top(frames[b]) ? Top(frames[a]).CompareTo(Top(frames[b])) : Left(frames[a]).CompareTo(Left(frames[b])));
        IntrospectiveSort.Sort(order, (a, b) => (frames[a].ZIndex ?? 0).CompareTo(frames[b].ZIndex ?? 0));
        return order;
    }

    /// <summary>An item.</summary>
    /// <param name="item">The evaluated item.</param>
    /// <param name="offset">The designed top of its container below the body's top.</param>
    /// <param name="order">Its place in the drawing order of its container (<see cref="DrawingOrder"/>).</param>
    /// <param name="across">Its left and width after the sideways rule (<see cref="Across"/>).</param>
    private Node Item(RdlEvaluatedItem item, double offset, int order, (double Left, double Width) across)
    {
        var frame = item.Definition.Frame;
        var placement = new Placement(
            Math.Abs(across.Left - LeftOf(item.Definition)) > Tolerance ? Length.FromPoints(across.Left) : frame.Left?.Length ?? Length.Zero,
            frame.Top?.Length ?? Length.Zero,
            item is not RdlEvaluatedTablix && Math.Abs(across.Width - DesignedWidth(item.Definition)) > Tolerance ? Length.FromPoints(across.Width) : frame.Width?.Length ?? Length.Zero,
            frame.Height?.Length ?? Length.Zero)
        {
            Order = order,
            Hiding = item.Hiding switch
            {
                RdlHiding.Constant => PlacedHiding.KeepsBox,
                RdlHiding.Expression => PlacedHiding.NoHeight,
                _ => PlacedHiding.Shown,
            },
        };
        if (item.Hiding != RdlHiding.Shown)
        {
            return new Box(Next(), SemanticRole.Generic, LayoutAlgorithmId.Flow, BoxStyle.Initial with { Placement = placement }, [], At(frame.Position));
        }

        var style = Decorated(BoxStyle.Initial, item) with { Placement = placement, BreakInside = frame.KeepTogether == true ? BreakInside.Avoid : BreakInside.Auto };
        switch (item)
        {
            case RdlEvaluatedTextbox textbox:
                return new Box(Next(), SemanticRole.Generic, LayoutAlgorithmId.Flow,
                    style with { Placement = placement with { Grows = textbox.Textbox.CanGrow == true }, Padding = PaddingOf(frame.Style) },
                    Paragraph(textbox), At(frame.Position));
            case RdlEvaluatedRectangle rectangle:
                return new Box(Next(), SemanticRole.Generic, LayoutAlgorithmId.Placed, style with { PlacedGrowth = Growth() },
                    Items(rectangle.Items, offset + (frame.Top?.Length.Points ?? 0)), At(frame.Position));
            case RdlEvaluatedImage image:
                return Image(image, style with { Padding = PaddingOf(frame.Style) });
            case RdlEvaluatedTablix tablix:
                return Table(tablix, offset + (frame.Top?.Length.Points ?? 0), style with { Placement = placement with { Grows = true, Height = Length.FromPoints(tablix.Tablix.Rows.Sum(row => row.Height.Length.Points)) } });
            case RdlEvaluatedSubreport { NoRows: true }:
                // Every dataset it is given has no rows: nothing prints, a box of no height at its top, as an item hidden
                // by an expression (sub-body-no-rows, sub-nodata-*).
                return new Box(Next(), SemanticRole.Generic, LayoutAlgorithmId.Flow, BoxStyle.Initial with { Placement = placement with { Hiding = PlacedHiding.NoHeight } }, [], At(frame.Position));
            case RdlEvaluatedSubreport subreport:
                return Subreport(subreport, style, across.Width, offset + (frame.Top?.Length.Points ?? 0));
            default:
                throw new InvalidOperationException("Unknown report item " + item.GetType().Name);
        }
    }

    /// <summary>
    /// A subreport in a body, a rectangle or a list's block (README of the reference, "A subreport in the body"): only the
    /// subreport's body prints, at the item's top left corner, with its fill, its items and its border; the item takes the
    /// body's size, larger or smaller than designed, and pushes what lies under it from its designed bottom, by the rule of
    /// one page. The item is a placed box at its designed height whose growth fills its free space first
    /// (<see cref="PlacedGrowth.FillsFreeSpace"/>), holding the body at its top left and a child of no height as high as
    /// the item (<see cref="PlacedHiding.NoHeight"/>): its new bottom is then always the body's, whatever the designed sizes
    /// of the two (the lowest designed bottom of its children is the further of the body's and the item's, so a body that
    /// ends higher pulls the item up, and one that ends lower is its lowest new bottom). The body grows by the main
    /// report's <c>ConsumeContainerWhitespace</c>, not its own (<c>sub-consume-*</c>); its border lies on its own box, 0.25
    /// pt inside, the item's border on the same box after it (<c>sub-body-inner-border</c>, <c>-double-border</c>). Its text
    /// lies on the grid of the main report's body, as every text of the page does (<c>sub-body-grid</c>). Over pages it is
    /// cut as a rectangle is, and <c>KeepTogether</c> moves it by its body as laid out (<c>sub-page-cross-keep</c>,
    /// <c>sub-page-content-cross-keep</c>).
    /// </summary>
    /// <param name="subreport">The evaluated instance.</param>
    /// <param name="style">The item's style: its border, its place.</param>
    /// <param name="width">The body's width (<see cref="BodyWidth"/>).</param>
    /// <param name="offset">The item's designed top below the body's top.</param>
    private Box Subreport(RdlEvaluatedSubreport subreport, BoxStyle style, double width, double offset)
    {
        var frame = subreport.Definition.Frame;
        var placement = style.Placement!;
        var body = Body(subreport, width, offset);
        var floor = new Box(Next(), SemanticRole.Generic, LayoutAlgorithmId.Flow,
            BoxStyle.Initial with { Placement = new Placement(Length.Zero, Length.Zero, Length.Zero, placement.Height) { Order = 1, Hiding = PlacedHiding.NoHeight } }, [], At(frame.Position));
        return new Box(Next(), SemanticRole.Generic, LayoutAlgorithmId.Placed,
            style with { PlacedGrowth = PlacedGrowth.FillsFreeSpace, Placement = placement with { Width = Length.FromPoints(width) } },
            [body, floor], At(frame.Position));
    }

    /// <summary>The body of a subreport instance: a placed box at the top left of its container, the body's width and its
    /// definition's height, growing by the main report's rule, with the body's fill and border; its items translated in the
    /// subreport's own file and language (a subreport without a <c>Language</c> prints in the main report's).</summary>
    private Box Body(RdlEvaluatedSubreport subreport, double width, double offset)
    {
        var report = subreport.Report!;
        var style = report.Body.Style;
        var (source, language) = (_source, _language);
        _source = report;
        _language = report.Language is { IsExpression: false } own ? (own.Value.Length > 0 ? own.Value : null) : _mainLanguage;
        try
        {
            if (style?.BackgroundColor is { IsExpression: true } expression)
            {
                Refuse("BackgroundColor", $"The background colour of the body of the subreport '{InputQuote.Of(subreport.Subreport.ReportName)}' is an expression; only a constant colour is laid out on a body.", expression.Position);
            }

            return new Box(Next(), SemanticRole.Generic, LayoutAlgorithmId.Placed,
                BoxStyle.Initial with
                {
                    Placement = new Placement(Length.Zero, Length.Zero, Length.FromPoints(width), report.Body.Height.Length),
                    PlacedGrowth = Growth(),
                    Background = style?.BackgroundColor is { IsExpression: false } fill ? fill.Value.Value : null,
                    Border = BorderOf(style),
                    BorderPlacement = BorderPlacement.CentredCutByContainer,
                },
                Items(subreport.Body, offset), At(report.Body.Position));
        }
        finally
        {
            (_source, _language) = (source, language);
        }
    }

    /// <summary>A style with the item's fill and its border, centred on its edges and cut by its container.</summary>
    private static BoxStyle Decorated(BoxStyle style, RdlEvaluatedItem item) =>
        style with
        {
            Background = item.Background,
            Border = BorderOf(item.Definition.Frame.Style),
            BorderPlacement = BorderPlacement.CentredCutByContainer,
        };

    private static Edges PaddingOf(RdlStyle? style) => new(
        style?.PaddingTop?.Value.Length ?? Length.Zero,
        style?.PaddingRight?.Value.Length ?? Length.Zero,
        style?.PaddingBottom?.Value.Length ?? Length.Zero,
        style?.PaddingLeft?.Value.Length ?? Length.Zero);

    /// <summary>A border: each side's style, colour and width from its own element, else from <c>Border</c>; a side is
    /// drawn when its style is <c>Solid</c>, 1 pt wide and black unless it says otherwise.</summary>
    private static Border BorderOf(RdlStyle? style)
    {
        if (style is null)
        {
            return Border.None;
        }

        BorderSide Side(RdlBorder? own)
        {
            var kind = own?.Style ?? style.Border?.Style;
            if (kind?.Value != RdlBorderStyle.Solid)
            {
                return BorderSide.None;
            }

            var color = (own?.Color ?? style.Border?.Color)?.Value.Value ?? Color.Black;
            var width = (own?.Width ?? style.Border?.Width)?.Value.Length ?? DefaultBorderWidth;
            return new BorderSide(width, color);
        }

        return new Border(Side(style.TopBorder), Side(style.RightBorder), Side(style.BottomBorder), Side(style.LeftBorder));
    }

    // ---- Text --------------------------------------------------------------------------------------------------------

    /// <summary>The one paragraph of a textbox, or nothing when it prints no text.</summary>
    private ValueList<Node> Paragraph(RdlEvaluatedTextbox textbox)
    {
        var box = textbox.Textbox;
        var paragraph = box.Paragraph;
        var language = LanguageOf(box.Frame.Style) ?? LanguageOf(paragraph.Style) ?? _language;
        var runs = new List<Node>();
        TextStyle? strut = null;
        var last = textbox.Runs.LastOrDefault(run => Text(run.Text).Length > 0);
        var broken = textbox.Runs.Any(run => run.Text.Contains('\n', StringComparison.Ordinal));
        foreach (var run in textbox.Runs)
        {
            var text = Text(run.Text);
            var style = TextStyleOf(run.Definition, paragraph.Style, box.Frame.Style);
            strut ??= style;
            if (text.Length == 0)
            {
                continue;
            }

            // A text that ends with a line break has an empty last line, which counts as any line (README of the
            // reference, Line breaks: text-trailing-break, -crlf): the layout makes a line of a break that another follows,
            // and none after the paragraph's last break, so that break is doubled.
            if (ReferenceEquals(run, last) && text[^1] == '\n')
            {
                text += "\n";
            }

            foreach (var piece in broken ? Pieces(text) : [text])
            {
                var node = new TextRun(Next(), piece, style, At(run.Definition.Position));
                runs.Add(LanguageOf(run.Definition.Style) is { } own && own != language
                    ? new InlineGroup(Next(), SemanticRole.Span, style, [node], At(run.Definition.Position)) { Language = own }
                    : node);
            }
        }

        if (runs.Count == 0)
        {
            return [];
        }

        var align = (paragraph.Style?.TextAlign ?? box.Frame.Style?.TextAlign)?.Value ?? RdlTextAlign.General;
        var first = textbox.Runs.FirstOrDefault(run => run.Text.Length > 0);
        return [new Box(Next(), SemanticRole.Paragraph, LayoutAlgorithmId.Inline,
            BoxStyle.Initial with
            {
                Text = strut,
                TextAlign = align switch
                {
                    RdlTextAlign.Left => TextAlign.Left,
                    RdlTextAlign.Center => TextAlign.Center,
                    RdlTextAlign.Right => TextAlign.Right,
                    _ => IsNumber(first?.Value) ? TextAlign.Right : TextAlign.Left,
                },
            },
            [.. runs], At(paragraph.Position)) { Language = language }];
    }

    /// <summary>
    /// The pieces of a run of a value that holds a line break (README of the reference, "Lines of a value that holds a line
    /// break": <c>text-break-pieces</c>, <c>text-break-number-pieces</c>): every line that holds a digit is written as
    /// several texts, each number one (digits, with one full stop, comma, slash, colon, hyphen or no-break space between
    /// two digits, and one of the signs <c>#</c>, <c>$</c>, <c>%</c> and the euro sign before or after them; a minus or
    /// plus sign before them, a bracket, a space between groups and a full stop or comma after them stay outside), and
    /// each text between numbers, its spaces included, one; a line without a digit, and a line that is one number, stay
    /// one. Each piece is a text run
    /// of its own, so the layout measures it on its own to the nearest thousandth of an inch and places the next one after
    /// it (<see cref="LengthRounding.ThousandthInches"/>: a line of several runs is the sum of its runs, kerned inside
    /// each, <c>text-kern-runs</c>); a line's break stays at the end of its last piece. One pass over the text.
    /// </summary>
    internal static List<string> Pieces(string text)
    {
        var pieces = new List<string>();
        var start = 0;
        while (start < text.Length)
        {
            var end = text.IndexOf('\n', start);
            var lineEnd = end < 0 ? text.Length : end;
            var next = end < 0 ? text.Length : end + 1;
            if (!text.AsSpan(start, lineEnd - start).ContainsAny(Digits))
            {
                pieces.Add(text[start..next]);
                start = next;
                continue;
            }

            var at = start;
            var index = start;
            while (index < lineEnd)
            {
                if (!char.IsDigit(text[index]))
                {
                    index++;
                    continue;
                }

                var number = index > at && IsSign(text[index - 1]) ? index - 1 : index;
                index = DigitsEnd(text, index, lineEnd);
                while (index + 1 < lineEnd && text[index] is '.' or ',' or '/' or ':' or '-' or '\u00A0' && char.IsDigit(text[index + 1]))
                {
                    index = DigitsEnd(text, index + 1, lineEnd);
                }

                if (index < lineEnd && IsSign(text[index]))
                {
                    index++;
                }

                if (number > at)
                {
                    pieces.Add(text[at..number]);
                }

                pieces.Add(text[number..index]);
                at = index;
            }

            if (at < lineEnd)
            {
                pieces.Add(text[at..lineEnd]);
            }

            pieces[^1] += text[lineEnd..next];
            start = next;
        }

        return pieces;

        static bool IsSign(char character) => character is '#' or '$' or '%' or '\u20AC';

        static int DigitsEnd(string text, int index, int end)
        {
            while (index < end && char.IsDigit(text[index]))
            {
                index++;
            }

            return index;
        }
    }

    /// <summary>The characters <see cref="char.IsDigit(char)"/> takes for a digit (Unicode category Nd).</summary>
    private static readonly System.Buffers.SearchValues<char> Digits = System.Buffers.SearchValues.Create(
        string.Concat(Enumerable.Range(0, char.MaxValue + 1).Select(code => (char)code).Where(char.IsDigit)));

    /// <summary><c>TextAlign</c> absent or <c>General</c>: a number or a date is right-aligned, anything else (a string,
    /// also one that holds a number, a Boolean) left-aligned (measured, <c>t4-box</c>, <c>text-align-general</c>).</summary>
    private static bool IsNumber(RdlValue? value) =>
        value?.Kind is RdlValueKind.Int32 or RdlValueKind.Int64 or RdlValueKind.Decimal or RdlValueKind.Double or RdlValueKind.DateTime;

    private static string? LanguageOf(RdlStyle? style) =>
        style?.Language is { IsExpression: false } language && language.Value.Length > 0 ? language.Value : null;

    /// <summary>
    /// The text of a run as it is laid out, by the reference's rules (README.md, "What the reference does": Line breaks,
    /// Spaces): a line feed and a carriage return with line feed start a new line, a lone carriage return breaks nothing
    /// and takes no width, a tab prints as one space; spaces stay as they are, and those at the end of a line hang: they do
    /// not count for whether the line fits, and count for its alignment (<see cref="WhiteSpaceCollapse.Preserve"/>,
    /// <see cref="LengthRounding.ThousandthInches"/>).
    /// </summary>
    internal static string Text(string value)
    {
        if (value.AsSpan().IndexOfAny('\r', '\t') < 0)
        {
            return value;
        }

        var text = new StringBuilder(value.Length);
        for (var i = 0; i < value.Length; i++)
        {
            switch (value[i])
            {
                case '\r' when i + 1 < value.Length && value[i + 1] == '\n':
                    break;
                case '\r':
                    break;
                case '\t':
                    text.Append(' ');
                    break;
                default:
                    text.Append(value[i]);
                    break;
            }
        }

        return text.ToString();
    }

    /// <summary>A run's text style: each property from the run's style, else the paragraph's, else the textbox's, else
    /// RDL's default (Arial, 10 pt, normal, black). The face must be in the caller's fonts. Spaces are preserved, and a word
    /// wider than its box is cut where the line is full (<see cref="OverflowWrap.Anywhere"/>; README of the reference,
    /// Break places per character).</summary>
    private TextStyle TextStyleOf(RdlTextRun run, RdlStyle? paragraph, RdlStyle? textbox)
    {
        RdlStyle?[] styles = [run.Style, paragraph, textbox];
        var family = styles.Select(style => style?.FontFamily).FirstOrDefault(value => value is not null)?.Value is { Length: > 0 } name ? name : DefaultFamily;
        var size = styles.Select(style => style?.FontSize).FirstOrDefault(value => value is not null)?.Value.Length ?? DefaultSize;
        var bold = styles.Select(style => style?.FontWeight).FirstOrDefault(value => value is not null)?.Value == RdlFontWeight.Bold;
        var italic = styles.Select(style => style?.FontStyle).FirstOrDefault(value => value is not null)?.Value == RdlFontStyle.Italic;
        var color = styles.Select(style => style?.Color).FirstOrDefault(value => value is not null)?.Value.Value ?? Color.Black;
        var weight = bold ? FontWeight.Bold : FontWeight.Regular;
        Face(family, weight, italic, run.Position);
        return new TextStyle(family, size, weight, color, italic ? CoreFontStyle.Italic : CoreFontStyle.Normal)
        {
            WhiteSpaceCollapse = WhiteSpaceCollapse.Preserve,
            OverflowWrap = OverflowWrap.Anywhere,
        };
    }

    /// <summary>Finds the face in the caller's fonts, once per family, weight and style; a missing one is refused at the
    /// first run that needs it.</summary>
    private void Face(string family, FontWeight weight, bool italic, TextPosition position)
    {
        var key = (family.ToUpperInvariant(), weight.Value, italic);
        if (_checked.ContainsKey(key))
        {
            return;
        }

        var found = _fonts.Find(family, weight, italic ? CoreFontStyle.Italic : CoreFontStyle.Normal);
        _checked[key] = found.IsSuccess;
        if (found.IsSuccess)
        {
            _faces[key] = found.Value;
            if (!_used.Contains(found.Value))
            {
                _used.Add(found.Value);
            }
        }
        else
        {
            _problems.Add(found.Error.WithSource(_source.SourceName, position));
        }
    }

    // ---- Images ------------------------------------------------------------------------------------------------------

    /// <summary>An embedded image in a box less its padding: <c>FitProportional</c> (and no <c>Sizing</c>) as the largest
    /// size with the picture's proportions, at the top left (<see cref="ImageFit.Proportional"/>); <c>Fit</c> stretched to
    /// the box less its padding (<see cref="ImageFit.Stretch"/>; README, Images: case <c>image-sizing</c>).</summary>
    private Node Image(RdlEvaluatedImage image, BoxStyle style)
    {
        var frame = image.Definition.Frame;
        if (image.ImageName is not { } name || _source.EmbeddedImages.FirstOrDefault(embedded => embedded.Name == name) is not { } embedded)
        {
            return new Box(Next(), SemanticRole.Generic, LayoutAlgorithmId.Flow, style, [], At(frame.Position));
        }

        if (!_images.TryGetValue((_source, name), out var decoded))
        {
            decoded = ImageDecoder.Decode(embedded.Data).MapError(error => error.WithSource(_source.SourceName, embedded.Position));
            _images[(_source, name)] = decoded;
            if (decoded.IsFailure)
            {
                _problems.Add(decoded.Error);
            }
        }

        if (decoded.IsFailure)
        {
            return new Box(Next(), SemanticRole.Generic, LayoutAlgorithmId.Flow, style, [], At(frame.Position));
        }

        var placement = style.Placement!;
        var width = Math.Max(0, placement.Width.Points - style.Padding.Left.Points - style.Padding.Right.Points);
        var height = Math.Max(0, placement.Height.Points - style.Padding.Top.Points - style.Padding.Bottom.Points);
        var node = new ImageNode(Next(), decoded.Value, Length.FromPoints(width), Length.FromPoints(height), At(frame.Position))
        {
            Name = name,
            Fit = image.Image.Sizing == RdlSizing.Fit ? ImageFit.Stretch : ImageFit.Proportional,
        };
        return new Box(Next(), SemanticRole.Figure(null), LayoutAlgorithmId.Image, style, [node], At(frame.Position));
    }

    // ---- Tables ------------------------------------------------------------------------------------------------------

    /// <summary>A table: fixed columns as designed, one row per printed row at least its designed height, each cell the
    /// box of its textbox (its fill, padding, text and centred border, cut by the table's box; a textbox without
    /// <c>CanGrow</c> holds its text in a box of the row's designed height that does not grow); a cell holding a
    /// rectangle (a list) holds a placed block with that rectangle at its designed size. Its designed height is the sum
    /// of its designed rows; its <c>Width</c> and <c>Height</c> play no part.</summary>
    /// <param name="tablix">The evaluated table.</param>
    /// <param name="top">The table's designed top below the body's top (negative infinity inside a list's cell, where no
    /// table stands).</param>
    /// <param name="style">Its style and placement.</param>
    private Node Table(RdlEvaluatedTablix tablix, double top, BoxStyle style)
    {
        var definition = tablix.Tablix;
        var widths = Columns(tablix);
        var rows = new List<Node>();
        var printed = tablix.Rows.Where(row => row.Hiding == RdlHiding.Shown).ToList();
        var members = Leaves(definition.RowMembers).ToList();

        foreach (var row in printed)
        {
            RowsTranslated++;
            var cells = new List<Node>();
            var column = 0;
            foreach (var cell in row.Cells)
            {
                var span = Math.Max(1, cell.Definition.ColSpan);
                if (cell.Definition.Contents is not null)
                {
                    var width = widths.Skip(column).Take(span).Sum();
                    cells.Add(Cell(cell, span, width, row.Definition.Height.Length));
                }

                column++;
            }

            // The member of the design row: a static member kept with the group after it stays with the next row
            // (KeepWithGroup After), a detail member kept together keeps its rows whole (KeepTogether): the reference's
            // "Tables over a page end". KeepWithGroup Before changes nothing in the measured cases.
            var design = Enumerable.Range(0, definition.Rows.Count).FirstOrDefault(index => ReferenceEquals(definition.Rows[index], row.Definition));
            var member = design < members.Count ? members[design] : null;

            // A row of list blocks is as high as its blocks, which lower as their items move up (a subreport without rows
            // is a box of no height: sub-empty-list, -rows, both settings of ConsumeContainerWhitespace); any other row is
            // at least its designed height.
            var blocks = row.Cells.Where(cell => cell.Definition.Contents is not null).ToList();
            var ofBlocks = blocks.Count > 0 && blocks.TrueForAll(cell => cell.Contents is RdlEvaluatedRectangle { Hiding: RdlHiding.Shown });
            rows.Add(new Box(Next(), SemanticRole.TableRow, LayoutAlgorithmId.Tracks,
                BoxStyle.Initial with
                {
                    TableDisplay = TableDisplay.Row,
                    TableHeight = ofBlocks ? null : row.Definition.Height.Length,
                    BreakAfter = member is { Group: null, KeepWithGroup: RdlKeepWithGroup.After } ? BreakBetween.Avoid : BreakBetween.Auto,
                    BreakInside = member is { Group: not null, KeepTogether: true } ? BreakInside.Avoid : BreakInside.Auto,
                }, [.. cells], At(row.Definition.Position)));
        }

        var body = new Box(Next(), SemanticRole.TableBody, LayoutAlgorithmId.Tracks, BoxStyle.Initial with { TableDisplay = TableDisplay.RowGroup }, [.. rows], At(definition.Frame.Position));
        return new Box(Next(), SemanticRole.Table, LayoutAlgorithmId.Tracks,
            style with
            {
                Columns = [.. widths.Select(width => (TrackSize)Length.FromPoints(width))],
                Placement = style.Placement! with { Width = Length.FromPoints(widths.Sum()) },
            },
            [body], At(definition.Frame.Position));
    }

    /// <summary>A cell's textbox with <c>KeepTogether</c> keeps its cell whole, so its row moves whole to the page end its
    /// box crosses (the reference's "KeepTogether on the textbox of a cell": <c>page-cell-keep-*</c>).</summary>
    private static BreakInside KeptWhole(RdlEvaluatedItem item) => item.Definition.Frame.KeepTogether == true ? BreakInside.Avoid : BreakInside.Auto;

    /// <summary>The leaf members of a row hierarchy in order: one per design row.</summary>
    private static IEnumerable<RdlTablixMember> Leaves(IEnumerable<RdlTablixMember> members) =>
        members.SelectMany(member => member.Members.Count > 0 ? Leaves(member.Members) : [member]);

    /// <summary>The cell of a printed row. Measured (<c>text-table-no-grow</c>): a textbox without <c>CanGrow</c> leaves
    /// its row at the designed height and draws its lines by the rule of a textbox without <c>CanGrow</c> (a line whose top
    /// lies inside the content box, cut there): its text stands in a placed box of the row's designed height that does
    /// not grow, as an item does. In a row that another cell makes higher that box takes the cell's height, the row's, so
    /// its clip and its lines follow the row as its fill does, and so does a rectangle in a cell (<c>table-cell-grown</c>,
    /// <c>page-cell-grown</c>).</summary>
    private Node Cell(RdlEvaluatedCell cell, int span, double width, Length height)
    {
        var position = cell.Definition.Position;
        var cellStyle = BoxStyle.Initial with { BorderPlacement = BorderPlacement.CentredCutByContainer, Span = new CellSpan(span, 1) };
        switch (cell.Contents)
        {
            // A cell of a hidden column (the evaluator hides its contents) keeps the column's width and draws nothing. Not
            // measured: ReportViewer may take the column's width away; no reference case hides a column.
            case null:
            case { Hiding: not RdlHiding.Shown }:
                return new Box(Next(), SemanticRole.TableCell, LayoutAlgorithmId.Flow, cellStyle, [], At(position));
            case RdlEvaluatedTextbox { Textbox.CanGrow: not true } fixedText:
            {
                var inner = new Box(Next(), SemanticRole.Generic, LayoutAlgorithmId.Flow,
                    BoxStyle.Initial with { Placement = new Placement(Length.Zero, Length.Zero, Length.FromPoints(width), height) { Grows = false }, Padding = PaddingOf(fixedText.Definition.Frame.Style) },
                    Paragraph(fixedText), At(position));
                return new Box(Next(), SemanticRole.TableCell, LayoutAlgorithmId.Flow, Decorated(cellStyle, fixedText) with { Span = new CellSpan(span, 1), BreakInside = KeptWhole(fixedText) },
                    [new Box(Next(), SemanticRole.Generic, LayoutAlgorithmId.Placed, BoxStyle.Initial, [inner], At(position))], At(position));
            }

            case RdlEvaluatedTextbox textbox:
                return new Box(Next(), SemanticRole.TableCell, LayoutAlgorithmId.Flow,
                    Decorated(cellStyle, textbox) with { Padding = PaddingOf(textbox.Definition.Frame.Style), Span = new CellSpan(span, 1), BreakInside = KeptWhole(textbox) },
                    Paragraph(textbox), At(position));
            case RdlEvaluatedRectangle rectangle:
            {
                var placement = new Placement(Length.Zero, Length.Zero, Length.FromPoints(width), height);
                var block = new Box(Next(), SemanticRole.Generic, LayoutAlgorithmId.Placed,
                    Decorated(BoxStyle.Initial, rectangle) with
                    {
                        Placement = placement,
                        PlacedGrowth = Growth(),
                        BreakInside = rectangle.Definition.Frame.KeepTogether == true ? BreakInside.Avoid : BreakInside.Auto,
                    },
                    Items(rectangle.Items, double.NegativeInfinity), At(rectangle.Definition.Frame.Position));
                return new Box(Next(), SemanticRole.TableCell, LayoutAlgorithmId.Flow, cellStyle,
                    [new Box(Next(), SemanticRole.Generic, LayoutAlgorithmId.Placed, BoxStyle.Initial, [block], At(position))], At(position));
            }

            case RdlEvaluatedImage image:
            {
                var frame = image.Definition.Frame;
                var padding = PaddingOf(frame.Style);
                var inner = Image(image, BoxStyle.Initial with { Padding = padding, Placement = new Placement(Length.Zero, Length.Zero, Length.FromPoints(width), height) });
                return new Box(Next(), SemanticRole.TableCell, LayoutAlgorithmId.Flow, Decorated(cellStyle, image) with { Span = new CellSpan(span, 1) },
                    [new Box(Next(), SemanticRole.Generic, LayoutAlgorithmId.Placed, BoxStyle.Initial, [inner], At(position))], At(position));
            }

            case RdlEvaluatedSubreport { NoRows: true } empty:
                return new Box(Next(), SemanticRole.TableCell, LayoutAlgorithmId.Flow, Decorated(cellStyle, empty) with { Span = new CellSpan(span, 1) }, [], At(position));
            case RdlEvaluatedSubreport subreport:
            {
                // In a cell the body prints at the cell's top left at its own width, the row is as high as the larger of
                // its designed height and the body, and the item's border lies on the cell's box, on every row
                // (sub-table-rows, -border). KeepTogether keeps the row whole (sub-page-rows-keep).
                // The item is the box of no designed height at the cell's top left that holds the body (Subreport): the
                // painter takes it to the row's height (PagePainter), the body inside keeps its own.
                var item = Subreport(subreport, BoxStyle.Initial with { Placement = new Placement(Length.Zero, Length.Zero, Length.Zero, Length.Zero) }, WidthOf(subreport), double.NegativeInfinity);
                return new Box(Next(), SemanticRole.TableCell, LayoutAlgorithmId.Flow, Decorated(cellStyle, subreport) with { Span = new CellSpan(span, 1), BreakInside = KeptWhole(subreport) },
                    [new Box(Next(), SemanticRole.Generic, LayoutAlgorithmId.Placed, BoxStyle.Initial, [item], At(position))], At(position));
            }

            default:
                throw new InvalidOperationException("Unknown report item " + cell.Contents.GetType().Name);
        }
    }
}
