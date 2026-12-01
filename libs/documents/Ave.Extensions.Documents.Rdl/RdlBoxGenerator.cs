using System;
using Ave.Extensions.Documents.Core;
using Ave.Extensions.Documents.DocumentModel;
using Ave.Extensions.Documents.Fonts;
using Ave.Extensions.Documents.Rdl.Boxes;
using Ave.Extensions.Documents.Rdl.Evaluation;
using Ave.Extensions.ErrorPaths;
using Ave.Extensions.Functional;

namespace Ave.Extensions.Documents.Rdl;

/// <summary>How to translate a report to boxes (<see cref="RdlBoxGenerator"/>).</summary>
public sealed record RdlBoxOptions
{
    /// <summary>The fonts the report may use. Every family a text run names (none named: Arial) must be in the set with
    /// the run's weight and style; a missing family or face is refused, never replaced by another (there are no system
    /// fonts).</summary>
    public FontSet Fonts { get; init; } = new([]);
}

/// <summary>The document model of a report, with the fonts its text uses.</summary>
/// <param name="Document">The document, for <c>DocumentLayout.Run</c>.</param>
/// <param name="Fonts">The faces the text uses, from the caller's set, in the order first used.</param>
/// <param name="Diagnostics">What the report prints differently from what it says, without failing: a field the data
/// lacks (<see cref="RdlErrorCodes.Data.Field"/>, its value is null), a background colour that is no colour
/// (<see cref="RdlErrorCodes.Invalid.Value"/>, the item has no fill).</param>
public sealed record RdlBoxes(StyledDocument Document, FontSet Fonts, ValueList<Error> Diagnostics);

/// <summary>
/// The RDL front-end's box generation: a report and the caller's data → the document model every front-end hands to
/// layout. The report is evaluated against the data (every table expanded to the rows it prints, every text run to its
/// text), then each report item becomes a box at its designed place, laid out by the placed algorithm (items push each
/// other down when they grow, README.md, "Report definitions (RDL)"): a textbox a box with one paragraph, a rectangle a
/// placed box of its own items, a table a box of tracks with one row per printed row, a list a table whose one cell holds
/// a placed block, an image an image box. The body lies on the page area, its fill and border drawn on the whole printable
/// area.
/// </summary>
/// <remarks>
/// <para>A value expression that fails on the data, where ReportViewer prints <c>#Error</c>, fails the generation
/// (<see cref="RdlErrorCodes.Data.Expression"/>), every failing text run as its own part; so does a failing background
/// colour, image name or subreport parameter, in its own words. A family or face the fonts do not have fails it
/// (<c>Documents.Font.NotFound</c>, at the text run). Refused for now (<see cref="RdlErrorCodes.Unsupported.Layout"/>):
/// a page header or footer, a subreport, a body wider than the page less its margins, a body or an item that reaches
/// below the page area, a table whose printed rows at their designed heights end below it (content that needs a second
/// page; content that only grows past it is refused when it is laid out, by the layout: the body is one box that does
/// not break, <c>Documents.Layout.DoesNotFit</c>), a body background given by an expression. A page larger than the
/// document model allows is <c>Documents.Input.Invalid.PageSize</c> at its size in the definition. All problems come
/// back together, as parts of one error.</para>
/// </remarks>
public static class RdlBoxGenerator
{
    /// <summary>Translates a report and its data to boxes.</summary>
    /// <param name="report">The report, as <see cref="RdlReport.Parse(string, string?)"/> read it.</param>
    /// <param name="data">The datasets and parameters.</param>
    /// <param name="options">The fonts.</param>
    /// <returns>The document model, its fonts and the diagnostics; or every problem as parts of one error.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public static Result<RdlBoxes, Error> Generate(RdlReport report, RdlData data, RdlBoxOptions options)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(options);
        var evaluation = RdlEvaluator.Evaluate(report, data);
        return evaluation.Result.OnSuccessBind(evaluated => RdlBoxTranslation.Translate(evaluated, evaluation.Warnings, options.Fonts));
    }
}
