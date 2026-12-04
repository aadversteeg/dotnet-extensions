using System;
using Ave.Extensions.Documents.Core;
using Ave.Extensions.Documents.Rdl.Expressions;

namespace Ave.Extensions.Documents.Rdl.Model;

// The report as read: immutable, close to the file, every node with its place. Optional elements that are absent are
// null; their defaults are the evaluator's and the layout's to apply, not the reader's.

/// <summary>A size as written (<c>2.5cm</c>) and its length in points.</summary>
internal sealed record RdlSize(string Text, Length Length, TextPosition Position);

/// <summary>A value that RDL allows as a constant or an expression: <see cref="Value"/> when constant, else
/// <see cref="Expression"/> (and <see cref="Value"/> is the type's default).</summary>
/// <typeparam name="T">The constant's type.</typeparam>
/// <param name="Value">The constant.</param>
/// <param name="Expression">The parsed expression; null for a constant.</param>
/// <param name="Text">The value as written.</param>
/// <param name="Position">Where the value starts.</param>
internal sealed record RdlProperty<T>(T Value, RdlExpression? Expression, string Text, TextPosition Position)
{
    /// <summary>Whether the value is an expression.</summary>
    public bool IsExpression => Expression is not null;
}

/// <summary>A colour as written and its value.</summary>
internal sealed record RdlColor(string Text, Color Value);

/// <summary>The border styles of the subset.</summary>
internal enum RdlBorderStyle
{
    /// <summary><c>Default</c>.</summary>
    Default,

    /// <summary><c>None</c>.</summary>
    None,

    /// <summary><c>Solid</c>.</summary>
    Solid,
}

/// <summary>The font styles of the subset.</summary>
internal enum RdlFontStyle
{
    /// <summary><c>Normal</c>.</summary>
    Normal,

    /// <summary><c>Italic</c>.</summary>
    Italic,
}

/// <summary>The font weights of the subset.</summary>
internal enum RdlFontWeight
{
    /// <summary><c>Normal</c>.</summary>
    Normal,

    /// <summary><c>Bold</c>.</summary>
    Bold,
}

/// <summary>The horizontal alignments of the subset.</summary>
internal enum RdlTextAlign
{
    /// <summary><c>General</c> (also an empty or absent value): numbers and dates right, text left.</summary>
    General,

    /// <summary><c>Left</c>.</summary>
    Left,

    /// <summary><c>Center</c>.</summary>
    Center,

    /// <summary><c>Right</c>.</summary>
    Right,
}

/// <summary>The text decorations of the subset.</summary>
internal enum RdlTextDecoration
{
    /// <summary><c>None</c>.</summary>
    None,
}

/// <summary>The image sizings of the subset.</summary>
internal enum RdlSizing
{
    /// <summary><c>Fit</c>: stretched to the item.</summary>
    Fit,

    /// <summary><c>FitProportional</c>: scaled to fit, its proportions kept.</summary>
    FitProportional,
}

/// <summary>Where a static tablix member stays relative to the group next to it.</summary>
internal enum RdlKeepWithGroup
{
    /// <summary><c>None</c>.</summary>
    None,

    /// <summary><c>Before</c>.</summary>
    Before,

    /// <summary><c>After</c>.</summary>
    After,
}

/// <summary>The parameter data types of the subset.</summary>
internal enum RdlDataType
{
    /// <summary><c>String</c>.</summary>
    String,

    /// <summary><c>Integer</c>.</summary>
    Integer,
}

/// <summary>A border or one of its sides.</summary>
internal sealed record RdlBorder(TextPosition Position, RdlProperty<RdlBorderStyle>? Style, RdlProperty<RdlColor>? Color, RdlProperty<RdlSize>? Width);

/// <summary>A style: what each element of the subset says, null where it is absent.</summary>
internal sealed record RdlStyle(TextPosition Position)
{
    public RdlBorder? Border { get; init; }

    public RdlBorder? TopBorder { get; init; }

    public RdlBorder? BottomBorder { get; init; }

    public RdlBorder? LeftBorder { get; init; }

    public RdlBorder? RightBorder { get; init; }

    public RdlProperty<RdlColor>? BackgroundColor { get; init; }

    public RdlProperty<RdlColor>? Color { get; init; }

    public RdlProperty<string>? FontFamily { get; init; }

    public RdlProperty<RdlSize>? FontSize { get; init; }

    public RdlProperty<RdlFontStyle>? FontStyle { get; init; }

    public RdlProperty<RdlFontWeight>? FontWeight { get; init; }

    public RdlProperty<string>? Format { get; init; }

    public RdlProperty<string>? Language { get; init; }

    public RdlProperty<string>? NumeralLanguage { get; init; }

    public RdlProperty<int>? NumeralVariant { get; init; }

    public RdlProperty<RdlSize>? PaddingLeft { get; init; }

    public RdlProperty<RdlSize>? PaddingRight { get; init; }

    public RdlProperty<RdlSize>? PaddingTop { get; init; }

    public RdlProperty<RdlSize>? PaddingBottom { get; init; }

    public RdlProperty<RdlTextAlign>? TextAlign { get; init; }

    public RdlProperty<RdlTextDecoration>? TextDecoration { get; init; }
}

/// <summary>What every report item has.</summary>
/// <param name="Name">The item's name.</param>
/// <param name="Position">Where the item's element starts.</param>
/// <param name="Top">Top, from the top of the container.</param>
/// <param name="Left">Left, from the left of the container.</param>
/// <param name="Height">Height.</param>
/// <param name="Width">Width.</param>
/// <param name="ZIndex">ZIndex: the order of drawing among the items of a container.</param>
/// <param name="Hidden">Visibility/Hidden: a constant or an expression.</param>
/// <param name="Style">Style.</param>
/// <param name="KeepTogether">KeepTogether.</param>
internal sealed record RdlItemFrame(
    string Name,
    TextPosition Position,
    RdlSize? Top,
    RdlSize? Left,
    RdlSize? Height,
    RdlSize? Width,
    int? ZIndex,
    RdlProperty<bool>? Hidden,
    RdlStyle? Style,
    bool? KeepTogether);

/// <summary>A report item: the closed set <see cref="RdlTextbox"/>, <see cref="RdlRectangle"/>, <see cref="RdlImage"/>,
/// <see cref="RdlSubreportItem"/>, <see cref="RdlTablix"/>.</summary>
internal abstract record RdlReportItem(RdlItemFrame Frame);

/// <summary>A text run: a value (constant text or an expression) and its style.</summary>
internal sealed record RdlTextRun(TextPosition Position, RdlProperty<string> Value, RdlStyle? Style);

/// <summary>The one paragraph of a text box.</summary>
internal sealed record RdlParagraph(TextPosition Position, RdlStyle? Style, ValueList<RdlTextRun> TextRuns);

/// <summary>A text box.</summary>
internal sealed record RdlTextbox(RdlItemFrame Frame, bool? CanGrow, RdlParagraph Paragraph) : RdlReportItem(Frame);

/// <summary>A rectangle and the items in it.</summary>
internal sealed record RdlRectangle(RdlItemFrame Frame, ValueList<RdlReportItem> ReportItems) : RdlReportItem(Frame);

/// <summary>An embedded image: <see cref="Value"/> names it (a constant, or an expression that gives the name).</summary>
internal sealed record RdlImage(RdlItemFrame Frame, RdlProperty<string> Value, RdlSizing? Sizing) : RdlReportItem(Frame);

/// <summary>A parameter a subreport is given.</summary>
internal sealed record RdlSubreportParameter(string Name, TextPosition Position, RdlProperty<string> Value);

/// <summary>A subreport.</summary>
internal sealed record RdlSubreportItem(RdlItemFrame Frame, string ReportName, ValueList<RdlSubreportParameter> Parameters) : RdlReportItem(Frame);

/// <summary>A filter: <c>FilterExpression = FilterValue</c> (the subset's only operator).</summary>
internal sealed record RdlFilter(TextPosition Position, RdlProperty<string> Expression, RdlProperty<string> Value);

/// <summary>A group of a tablix's rows: no expression for detail rows, else one.</summary>
internal sealed record RdlGroup(string Name, TextPosition Position, RdlProperty<string>? GroupExpression);

/// <summary>A member of a tablix hierarchy: static when <see cref="Group"/> is null.</summary>
internal sealed record RdlTablixMember(
    TextPosition Position,
    RdlGroup? Group,
    RdlKeepWithGroup? KeepWithGroup,
    bool? KeepTogether,
    RdlProperty<bool>? Hidden,
    ValueList<RdlTablixMember> Members);

/// <summary>A cell; <see cref="Contents"/> is null for a cell a span of an earlier cell covers.</summary>
internal sealed record RdlTablixCell(TextPosition Position, RdlReportItem? Contents, int ColSpan);

/// <summary>A row of the tablix body.</summary>
internal sealed record RdlTablixRow(TextPosition Position, RdlSize Height, ValueList<RdlTablixCell> Cells);

/// <summary>A tablix of one of the accepted shapes (README.md): its grid, its hierarchies and its dataset.</summary>
internal sealed record RdlTablix(
    RdlItemFrame Frame,
    string? DataSetName,
    TextPosition DataSetNamePosition,
    ValueList<RdlFilter> Filters,
    ValueList<RdlSize> ColumnWidths,
    ValueList<RdlTablixRow> Rows,
    ValueList<RdlTablixMember> ColumnMembers,
    ValueList<RdlTablixMember> RowMembers) : RdlReportItem(Frame);

/// <summary>The body.</summary>
internal sealed record RdlBody(TextPosition Position, RdlSize Height, ValueList<RdlReportItem> ReportItems, RdlStyle? Style);

/// <summary>A page header or footer.</summary>
internal sealed record RdlPageSection(TextPosition Position, RdlSize Height, bool? PrintOnFirstPage, bool? PrintOnLastPage, ValueList<RdlReportItem> ReportItems, RdlStyle? Style);

/// <summary>The page.</summary>
internal sealed record RdlPage(TextPosition Position)
{
    public RdlSize? PageHeight { get; init; }

    public RdlSize? PageWidth { get; init; }

    public RdlSize? LeftMargin { get; init; }

    public RdlSize? RightMargin { get; init; }

    public RdlSize? TopMargin { get; init; }

    public RdlSize? BottomMargin { get; init; }

    public RdlPageSection? PageHeader { get; init; }

    public RdlPageSection? PageFooter { get; init; }

    public RdlStyle? Style { get; init; }
}

/// <summary>An embedded image (PNG only in the subset).</summary>
internal sealed record RdlEmbeddedImage(string Name, TextPosition Position, string MimeType, ReadOnlyMemory<byte> Data);

/// <summary>A field of a dataset.</summary>
internal sealed record RdlField(string Name, TextPosition Position, string DataField);

/// <summary>A dataset: its fields and filters (its query is skipped by rule).</summary>
internal sealed record RdlDataSetDefinition(string Name, TextPosition Position, ValueList<RdlField> Fields, ValueList<RdlFilter> Filters);

/// <summary>A report parameter; <see cref="DefaultValues"/> is null when it has no default, and an entry is null for a
/// nil value (<c>xsi:nil="true"</c>), which is not the empty string.</summary>
internal sealed record RdlReportParameter(string Name, TextPosition Position, RdlDataType DataType, bool? Nullable, bool? AllowBlank, ValueList<RdlProperty<string>?>? DefaultValues);
