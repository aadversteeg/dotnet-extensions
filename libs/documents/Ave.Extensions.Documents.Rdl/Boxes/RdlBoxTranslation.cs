using System;
using System.Collections.Generic;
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
    private readonly List<Error> _problems = [];
    private readonly List<TrueTypeFont> _used = [];
    private readonly Dictionary<(string Family, int Weight, bool Italic), bool> _checked = [];
    private readonly Dictionary<(string Family, int Weight, bool Italic), TrueTypeFont> _faces = [];
    private readonly Dictionary<string, Result<ImageData, Error>> _images = new(StringComparer.Ordinal);
    private int _next = 1;
    private double _areaHeight = double.PositiveInfinity;

    /// <summary>The table rows translated on this thread, for the tests of bounded work: a table whose printed rows do not
    /// fit the page area is refused before its rows are translated.</summary>
    [ThreadStatic]
    internal static long RowsTranslated;

    private RdlBoxTranslation(RdlReport report, FontSet fonts)
    {
        _report = report;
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
                case RdlWarningKind.Expression or RdlWarningKind.Aggregate when warning.OfTextRun:
                    translation._problems.Add(translation.Problem(RdlErrorCodes.Data.Expression, $"The value of '{InputQuote.Of(warning.ItemName)}' fails on the data, where ReportViewer prints #Error: {warning.Message}", warning.ItemName, warning.Position));
                    break;
                case RdlWarningKind.Expression or RdlWarningKind.Aggregate:
                    // Not measured: what ReportViewer does with a failing background colour, image name or subreport
                    // parameter (no reference case). A failing value expression is an error, so it fails here too,
                    // with the evaluator's own words for what failed, never the #Error of a text run.
                    translation._problems.Add(translation.Problem(RdlErrorCodes.Data.Expression, $"An expression of '{InputQuote.Of(warning.ItemName)}' fails on the data: {warning.Message}", warning.ItemName, warning.Position));
                    break;
                case RdlWarningKind.MissingField:
                    diagnostics.Add(translation.Problem(RdlErrorCodes.Data.Field, warning.Message, warning.ItemName, warning.Position));
                    break;
                default:
                    diagnostics.Add(translation.Problem(RdlErrorCodes.Invalid.Value, warning.Message, warning.ItemName, warning.Position));
                    break;
            }
        }

        var document = translation.Document(evaluated);
        return translation._problems.Count > 0
            ? Result<RdlBoxes, Error>.Failure(DiagnosticLimits.Aggregate(translation._problems))
            : Result<RdlBoxes, Error>.Success(new RdlBoxes(document, new FontSet([.. translation._used]), [.. DiagnosticLimits.Kept(diagnostics, _ => false)]));
    }

    private Error Problem(ErrorCode code, string message, string value, TextPosition position) =>
        new Error(code, message).With(ErrorMetadataKeys.Value, InputQuote.Data(value)).WithSource(_report.SourceName, position);

    private void Refuse(string what, string message, TextPosition position) =>
        _problems.Add(Problem(RdlErrorCodes.Unsupported.Layout, message, what, position));

    private NodeId Next() => new(_next++);

    private SourceLocation At(TextPosition position) => new SourceLocation(_report.SourceName, position.Line) { Column = position.Column };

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
        var (areaWidth, areaHeight) = (pageStyle.AreaWidth.Points, pageStyle.AreaHeight.Points);
        _areaHeight = areaHeight;
        foreach (var (size, name) in new[] { (page?.PageWidth, "PageWidth"), (page?.PageHeight, "PageHeight") })
        {
            if (size is { } given && given.Length.Points > ModelLimits.MaxLength.Points)
            {
                _problems.Add(Problem(DocumentErrorCodes.Input.Invalid.PageSize,
                    $"The page's {name} is {Points(given.Length.Points)}, more than the document model allows ({ModelLimits.MaxLength}).", name, given.Position));
            }
        }

        if (page?.PageHeader is { } header)
        {
            Refuse("PageHeader", "The report has a page header; page headers and footers are not laid out yet.", header.Position);
        }

        if (page?.PageFooter is { } footer)
        {
            Refuse("PageFooter", "The report has a page footer; page headers and footers are not laid out yet.", footer.Position);
        }

        var body = _report.Body;
        var bodyWidth = _report.Width.Length.Points;
        if (bodyWidth > areaWidth + Tolerance)
        {
            Refuse("Width", $"The body is {Points(bodyWidth)} wide, wider than the page less its margins ({Points(areaWidth)}); pages across are not laid out yet.", _report.Width.Position);
        }

        var bodyHeight = body.Height.Length.Points;
        if (bodyHeight > areaHeight + Tolerance)
        {
            Refuse("Height", $"The body is {Points(bodyHeight)} high, higher than the page less its margins ({Points(areaHeight)}), so it needs a second page; page breaks are not laid out yet.", body.Height.Position);
        }

        foreach (var item in evaluated.Body)
        {
            var bottom = (item.Definition.Frame.Top?.Length.Points ?? 0) + (item.Definition.Frame.Height?.Length.Points ?? 0);
            if (bottom > areaHeight + Tolerance)
            {
                Refuse(item.Definition.Frame.Name, $"The item '{InputQuote.Of(item.Definition.Frame.Name)}' ends {Points(bottom)} below the top of the body, below the page area ({Points(areaHeight)} high), so it needs a second page; page breaks are not laid out yet.", item.Definition.Frame.Position);
            }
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
                Placement = new Placement(Length.Zero, Length.Zero, _report.Width.Length, body.Height.Length) { Order = int.MinValue },
                PlacedGrowth = growth,
            },
            [.. evaluated.Body.Select(item => Item(item, 0))], At(body.Position));
        var frame = new Box(Next(), SemanticRole.Generic, LayoutAlgorithmId.Placed,
            BoxStyle.Initial with
            {
                Placement = new Placement(Length.Zero, Length.Zero, pageStyle.AreaWidth, pageStyle.AreaHeight) { Order = int.MinValue },
                PlacedGrowth = PlacedGrowth.FillsFreeSpace,
                Background = bodyStyle?.BackgroundColor is { IsExpression: false } fill ? fill.Value.Value : null,
                Border = BorderOf(bodyStyle),
                BorderPlacement = BorderPlacement.CentredCutByContainer,
            },
            [bodyBox, Floor(pageStyle.AreaHeight, body.Position)], At(body.Position));
        var area = new Box(Next(), SemanticRole.Generic, LayoutAlgorithmId.Placed, BoxStyle.Initial, [frame], At(body.Position));
        var root = new Box(Next(), SemanticRole.Document, LayoutAlgorithmId.Flow, BoxStyle.Initial, [area], At(_report.Position)) { Language = language };
        return new StyledDocument(new DocumentMetadata(null, null) { Language = language }, pageStyle, root) { Profile = Profile };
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
    };

    /// <summary>A box of no width as high as the page area beside the body, which keeps the body's fill and border on
    /// the whole printable area: the body's own height plays no part there (the reference's "Growing and pushing": the
    /// body's background fills the printable area), so an item hidden by an expression, which moves the body's lowest
    /// bottom up, does not shrink it. Its designed top is the body's, so neither is above the other.</summary>
    private Box Floor(Length height, TextPosition position) =>
        new(Next(), SemanticRole.Generic, LayoutAlgorithmId.Flow,
            BoxStyle.Initial with { Placement = new Placement(Length.Zero, Length.Zero, Length.Zero, height) { Order = int.MinValue } }, [], At(position));

    /// <summary>Places are compared to a thousandth of a point: the precision the definition's sizes are read to.</summary>
    private const double Tolerance = 0.001;

    private static string Points(double value) => InvariantNumber.Format(Math.Round(value, 3)) + " pt";

    /// <summary>How a rectangle (and the body) grows with its children: <c>ConsumeContainerWhitespace</c> true fills the
    /// free space under its lowest child first, false (RDL's default) grows it by the full amount.</summary>
    private PlacedGrowth Growth() => _report.ConsumeContainerWhitespace == true ? PlacedGrowth.FillsFreeSpace : PlacedGrowth.GrowsWithChildren;

    // ---- Items -------------------------------------------------------------------------------------------------------

    /// <summary>An item.</summary>
    /// <param name="item">The evaluated item.</param>
    /// <param name="offset">The designed top of its container below the body's top.</param>
    private Node Item(RdlEvaluatedItem item, double offset)
    {
        var frame = item.Definition.Frame;
        var placement = new Placement(
            frame.Left?.Length ?? Length.Zero,
            frame.Top?.Length ?? Length.Zero,
            frame.Width?.Length ?? Length.Zero,
            frame.Height?.Length ?? Length.Zero)
        {
            Order = frame.ZIndex ?? 0,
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

        var style = Decorated(BoxStyle.Initial, item) with { Placement = placement };
        switch (item)
        {
            case RdlEvaluatedTextbox textbox:
                return new Box(Next(), SemanticRole.Generic, LayoutAlgorithmId.Flow,
                    style with { Placement = placement with { Grows = textbox.Textbox.CanGrow == true }, Padding = PaddingOf(frame.Style) },
                    Paragraph(textbox), At(frame.Position));
            case RdlEvaluatedRectangle rectangle:
                return new Box(Next(), SemanticRole.Generic, LayoutAlgorithmId.Placed, style with { PlacedGrowth = Growth() },
                    [.. rectangle.Items.Select(child => Item(child, offset + (frame.Top?.Length.Points ?? 0)))], At(frame.Position));
            case RdlEvaluatedImage image:
                return Image(image, style with { Padding = PaddingOf(frame.Style) });
            case RdlEvaluatedTablix tablix:
                return Table(tablix, offset + (frame.Top?.Length.Points ?? 0), style with { Placement = placement with { Grows = true, Height = Length.FromPoints(tablix.Tablix.Rows.Sum(row => row.Height.Length.Points)) } });
            default:
                Refuse(frame.Name, $"The subreport '{InputQuote.Of(frame.Name)}' is not laid out yet.", frame.Position);
                return new Box(Next(), SemanticRole.Generic, LayoutAlgorithmId.Flow, BoxStyle.Initial with { Placement = placement }, [], At(frame.Position));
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
        var language = LanguageOf(box.Frame.Style) ?? LanguageOf(paragraph.Style) ?? (_report.Language is { IsExpression: false } report && report.Value.Length > 0 ? report.Value : null);
        var runs = new List<Node>();
        TextStyle? strut = null;
        foreach (var run in textbox.Runs)
        {
            var text = Text(run.Text);
            var style = TextStyleOf(run.Definition, paragraph.Style, box.Frame.Style);
            strut ??= style;
            if (text.Length == 0)
            {
                continue;
            }

            var node = new TextRun(Next(), text, style, At(run.Definition.Position));
            runs.Add(LanguageOf(run.Definition.Style) is { } own && own != language
                ? new InlineGroup(Next(), SemanticRole.Span, style, [node], At(run.Definition.Position)) { Language = own }
                : node);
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
            _problems.Add(found.Error.WithSource(_report.SourceName, position));
        }
    }

    // ---- Images ------------------------------------------------------------------------------------------------------

    /// <summary>An embedded image in a box less its padding: <c>FitProportional</c> (and no <c>Sizing</c>) as the largest
    /// size with the picture's proportions, at the top left (<see cref="ImageFit.Proportional"/>); <c>Fit</c> stretched to
    /// the box less its padding (<see cref="ImageFit.Stretch"/>; README, Images: case <c>image-sizing</c>).</summary>
    private Node Image(RdlEvaluatedImage image, BoxStyle style)
    {
        var frame = image.Definition.Frame;
        if (image.ImageName is not { } name || _report.EmbeddedImages.FirstOrDefault(embedded => embedded.Name == name) is not { } embedded)
        {
            return new Box(Next(), SemanticRole.Generic, LayoutAlgorithmId.Flow, style, [], At(frame.Position));
        }

        if (!_images.TryGetValue(name, out var decoded))
        {
            decoded = ImageDecoder.Decode(embedded.Data).MapError(error => error.WithSource(_report.SourceName, embedded.Position));
            _images[name] = decoded;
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
        var widths = definition.ColumnWidths.Select(width => width.Length.Points).ToArray();
        var rows = new List<Node>();
        var printed = tablix.Rows.Where(row => row.Hiding == RdlHiding.Shown).ToList();

        // Rows only grow and the table only moves down, so a table whose printed rows at the least height each can have
        // already end below the page area needs a second page: refused here, before its rows are translated and laid out.
        // A table stands in the body or in a rectangle, never in a list's cell (the reader refuses a tablix in a cell),
        // so its top below the body's top is always known here.
        var bottom = top;
        foreach (var row in printed)
        {
            bottom += LeastHeight(row);
            if (bottom > _areaHeight + Tolerance)
            {
                Refuse(definition.Frame.Name, $"The table '{InputQuote.Of(definition.Frame.Name)}' prints {printed.Count} rows, which end at least {Points(bottom)} below the top of the body, below the page area ({Points(_areaHeight)} high), so it needs a second page; page breaks are not laid out yet.", definition.Frame.Position);
                return new Box(Next(), SemanticRole.Table, LayoutAlgorithmId.Flow, BoxStyle.Initial with { Placement = style.Placement }, [], At(definition.Frame.Position));
            }
        }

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

            rows.Add(new Box(Next(), SemanticRole.TableRow, LayoutAlgorithmId.Tracks,
                BoxStyle.Initial with { TableDisplay = TableDisplay.Row, TableHeight = row.Definition.Height.Length }, [.. cells], At(row.Definition.Position)));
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

    /// <summary>The least height a printed row can have, as the tracks layout makes it: the larger of its designed height
    /// and each growing cell's height, which for a textbox's cell is at least its top and bottom padding (its centred
    /// border takes no room, <c>CentredBorders</c>; an empty cell is exactly that high, so a row of 8 whose growing cells
    /// print nothing stays 8 high, <c>text-table-no-grow</c>) and, where it prints text, one line of its paragraph's font
    /// more (a line by the profile's metrics: the Windows ascent and descent, each to the nearest thousandth of an inch,
    /// <see cref="FontMetricRounding.WindowsThousandthInches"/>). A cell whose textbox does not grow is the row's designed
    /// height whatever its text (<see cref="Cell"/>).</summary>
    private double LeastHeight(RdlEvaluatedTablixRow row)
    {
        var least = row.Definition.Height.Length.Points;
        foreach (var cell in row.Cells)
        {
            if (cell.Contents is not RdlEvaluatedTextbox { Hiding: RdlHiding.Shown, Textbox.CanGrow: true } textbox)
            {
                continue;
            }

            var padding = PaddingOf(textbox.Textbox.Frame.Style);
            var line = 0.0;
            if (Text(textbox.Text).Length > 0)
            {
                var style = TextStyleOf(textbox.Runs[0].Definition, textbox.Textbox.Paragraph.Style, textbox.Textbox.Frame.Style);
                if (_faces.TryGetValue((style.FontFamily.ToUpperInvariant(), style.FontWeight.Value, style.FontStyle == CoreFontStyle.Italic), out var face))
                {
                    var (ascent, descent) = ThousandthInches.WindowsAscentDescent(face);
                    line = ThousandthInches.Nearest(face.Metrics.ToPoints(ascent, style.FontSize.Points)) + ThousandthInches.Nearest(face.Metrics.ToPoints(descent, style.FontSize.Points));
                }
            }

            least = Math.Max(least, padding.Top.Points + padding.Bottom.Points + line);
        }

        return least;
    }

    /// <summary>The cell of a printed row. Measured (<c>text-table-no-grow</c>): a textbox without <c>CanGrow</c> leaves
    /// its row at the designed height and draws its lines by the rule of a textbox without <c>CanGrow</c> (a line whose top
    /// lies inside the content box, cut there): its text stands in a placed box of the row's designed height that does
    /// not grow, as an item does. Not measured: in a row that another cell makes higher, the painter gives that box the
    /// cell's height, the row's (<c>PagePainter</c>), so its clip and its lines follow the row as its fill does.</summary>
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
                return new Box(Next(), SemanticRole.TableCell, LayoutAlgorithmId.Flow, Decorated(cellStyle, fixedText) with { Span = new CellSpan(span, 1) },
                    [new Box(Next(), SemanticRole.Generic, LayoutAlgorithmId.Placed, BoxStyle.Initial, [inner], At(position))], At(position));
            }

            case RdlEvaluatedTextbox textbox:
                return new Box(Next(), SemanticRole.TableCell, LayoutAlgorithmId.Flow,
                    Decorated(cellStyle, textbox) with { Padding = PaddingOf(textbox.Definition.Frame.Style), Span = new CellSpan(span, 1) },
                    Paragraph(textbox), At(position));
            case RdlEvaluatedRectangle rectangle:
            {
                var placement = new Placement(Length.Zero, Length.Zero, Length.FromPoints(width), height);
                var block = new Box(Next(), SemanticRole.Generic, LayoutAlgorithmId.Placed,
                    Decorated(BoxStyle.Initial, rectangle) with { Placement = placement, PlacedGrowth = Growth() },
                    [.. rectangle.Items.Select(child => Item(child, double.NegativeInfinity))], At(rectangle.Definition.Frame.Position));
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

            default:
                var contents = cell.Contents.Definition.Frame;
                Refuse(contents.Name, $"The subreport '{InputQuote.Of(contents.Name)}' is not laid out yet.", contents.Position);
                return new Box(Next(), SemanticRole.TableCell, LayoutAlgorithmId.Flow, cellStyle, [], At(position));
        }
    }
}
