using System.Linq;
using Ave.Extensions.Documents.Core;
using Ave.Extensions.Documents.Rdl.Model;
using Ave.Extensions.ErrorPaths;
using Ave.Extensions.Functional;

namespace Ave.Extensions.Documents.Rdl.Evaluation;

// The report evaluated against the caller's data: every item of the definition in definition order, each table
// expanded to the rows it prints, every text run with its text. No layout: places and sizes stay the definition's.

/// <summary>Whether an item shows, and how it is hidden: the layout treats the two kinds differently (a constant-hidden
/// item keeps its box without growth, an expression-hidden one is a box of no height).</summary>
internal enum RdlHiding
{
    /// <summary>Shown: no <c>Hidden</c>, or one that gives false or null.</summary>
    Shown,

    /// <summary>Hidden by the constant <c>true</c>.</summary>
    Constant,

    /// <summary>Hidden by an expression that gave true (<c>=True</c> included).</summary>
    Expression,
}

/// <summary>The kinds of warning of an evaluation.</summary>
internal enum RdlWarningKind
{
    /// <summary>A value expression failed; its text run prints <c>#Error</c>.</summary>
    Expression,

    /// <summary>An aggregate failed on its data (a <c>Sum</c> of strings, of mixed types); its text run prints
    /// <c>#Error</c>.</summary>
    Aggregate,

    /// <summary>A field the report declares that the caller's dataset lacks; its value is null.</summary>
    MissingField,

    /// <summary>A background colour expression gave a text that is no colour; the item has no fill.</summary>
    InvalidColor,
}

/// <summary>A warning: what, on which item (or dataset), why, and where in the file.</summary>
internal sealed record RdlWarning(RdlWarningKind Kind, string ItemName, string Message, TextPosition Position)
{
    /// <summary>Whether the failing expression is a text run's value (which prints <c>#Error</c>), not a background
    /// colour, an image name or a subreport parameter.</summary>
    public bool OfTextRun { get; init; }

    /// <summary>The file of the definition the item lies in (a subreport's own).</summary>
    public string? SourceName { get; init; }

    /// <summary>The subreport the item lies in; null in the main report.</summary>
    public string? Subreport { get; init; }

    /// <summary>Whether it is a failing value expression (<see cref="RdlWarningKind.Expression"/>,
    /// <see cref="RdlWarningKind.Aggregate"/>), which fails the report.</summary>
    public bool Fails => Kind is RdlWarningKind.Expression or RdlWarningKind.Aggregate;

    /// <summary>The error of a failing value expression (<see cref="RdlErrorCodes.Data.Expression"/>): a text run's in the
    /// words of ReportViewer's <c>#Error</c>, a background colour's, image name's or subreport parameter's in the
    /// evaluator's own words (not measured: what ReportViewer does there; a failing value expression is an error).</summary>
    /// <param name="sourceName">The main report's file, where the warning names none.</param>
    public Error ToError(string sourceName)
    {
        var where = Subreport is null ? string.Empty : $" in the subreport '{InputQuote.Of(Subreport)}'";
        var message = OfTextRun
            ? $"The value of '{InputQuote.Of(ItemName)}'{where} fails on the data, where ReportViewer prints #Error: {Message}"
            : $"An expression of '{InputQuote.Of(ItemName)}'{where} fails on the data: {Message}";
        return new Error(RdlErrorCodes.Data.Expression, message).With(ErrorMetadataKeys.Value, InputQuote.Data(ItemName)).WithSource(SourceName ?? sourceName, Position);
    }
}

/// <summary>An evaluated item: its definition, how it shows and its background (null: no fill). A hidden item keeps its
/// place in the list, with nothing of its contents evaluated.</summary>
internal abstract record RdlEvaluatedItem(RdlReportItem Definition, RdlHiding Hiding, Color? Background);

/// <summary>A text run and what it prints; <see cref="Failed"/> when its expression failed (text <c>#Error</c>).</summary>
internal sealed record RdlEvaluatedRun(RdlTextRun Definition, RdlValue Value, string Text, bool Failed);

internal sealed record RdlEvaluatedTextbox(RdlTextbox Textbox, RdlHiding Hiding, Color? Background, ValueList<RdlEvaluatedRun> Runs) : RdlEvaluatedItem(Textbox, Hiding, Background)
{
    /// <summary>The text the box prints: its runs joined; empty when hidden.</summary>
    public string Text => string.Concat(Runs.Select(run => run.Text));
}

internal sealed record RdlEvaluatedRectangle(RdlRectangle Rectangle, RdlHiding Hiding, Color? Background, ValueList<RdlEvaluatedItem> Items) : RdlEvaluatedItem(Rectangle, Hiding, Background);

/// <summary>An image and the name of the embedded image it shows (null when its expression gave none).</summary>
internal sealed record RdlEvaluatedImage(RdlImage Image, RdlHiding Hiding, Color? Background, string? ImageName) : RdlEvaluatedItem(Image, Hiding, Background);

internal sealed record RdlEvaluatedParameter(string Name, RdlValue Value);

/// <summary>A subreport instance: its item, the parameters it passes, and the subreport's body evaluated for them (a
/// hidden item: none of it).</summary>
internal sealed record RdlEvaluatedSubreport(RdlSubreportItem Subreport, RdlHiding Hiding, Color? Background, ValueList<RdlEvaluatedParameter> Parameters) : RdlEvaluatedItem(Subreport, Hiding, Background)
{
    /// <summary>The subreport's definition; null when the item is hidden.</summary>
    public RdlReport? Report { get; init; }

    /// <summary>The items of the subreport's body for this instance, in definition order.</summary>
    public ValueList<RdlEvaluatedItem> Body { get; init; }

    /// <summary>Every dataset the caller gives the subreport has no rows: it prints nothing and takes no height.</summary>
    public bool NoRows { get; init; }
}

/// <summary>A cell: its definition and its evaluated contents (null for a cell a span covers).</summary>
internal sealed record RdlEvaluatedCell(RdlTablixCell Definition, RdlEvaluatedItem? Contents);

/// <summary>A row the table prints: the body row it repeats, how it shows, its cells (none when hidden).</summary>
internal sealed record RdlEvaluatedTablixRow(RdlTablixRow Definition, RdlHiding Hiding, ValueList<RdlEvaluatedCell> Cells);

/// <summary>A table expanded: how each column shows, and the rows it prints in order.</summary>
internal sealed record RdlEvaluatedTablix(RdlTablix Tablix, RdlHiding Hiding, Color? Background, ValueList<RdlHiding> Columns, ValueList<RdlEvaluatedTablixRow> Rows) : RdlEvaluatedItem(Tablix, Hiding, Background);

/// <summary>The evaluated report: the body's items, and those of the page header and footer (constants and parameters
/// only).</summary>
internal sealed record RdlEvaluatedReport(RdlReport Definition, ValueList<RdlEvaluatedItem> Body, ValueList<RdlEvaluatedItem> PageHeader, ValueList<RdlEvaluatedItem> PageFooter);

/// <summary>What an evaluation gives: the report or the error, and the warnings in either case.</summary>
internal sealed record RdlEvaluation(Result<RdlEvaluatedReport, Error> Result, ValueList<RdlWarning> Warnings)
{
    /// <summary>The units of work the evaluation did (nodes of the constant check, rows an aggregate read, group keys
    /// filed): what the tests of bounded work compare between inputs of different sizes.</summary>
    public long Steps { get; init; }
}
