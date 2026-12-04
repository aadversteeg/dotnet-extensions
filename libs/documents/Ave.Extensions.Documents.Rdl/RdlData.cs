using Ave.Extensions.Documents.Core;

namespace Ave.Extensions.Documents.Rdl;

/// <summary>
/// The rows of one dataset of a report: <see cref="Fields"/> names the columns (as the report's fields name them in
/// their <c>DataField</c>), each row holds one value per column, in that order. A column the report does not declare is
/// ignored; a field the report declares and the columns lack is null, with a warning.
/// </summary>
/// <param name="Name">The dataset's name in the report.</param>
/// <param name="Fields">The column names, each once.</param>
/// <param name="Rows">The rows, each as many values as there are columns.</param>
public sealed record RdlDataSet(string Name, ValueList<string> Fields, ValueList<ValueList<RdlValue>> Rows);

/// <summary>A report parameter the caller gives: its value as text, or null.</summary>
/// <param name="Name">The parameter's name in the report.</param>
/// <param name="Value">The value: text (a whole number for an <c>Integer</c> parameter), or null.</param>
public sealed record RdlParameter(string Name, string? Value);

/// <summary>
/// A subreport a report may use: the definition its <c>Subreport</c> items name in their <c>ReportName</c>, and the
/// datasets every instance of it gets. Every instance gets the same datasets, whole; the subreport's own filters on the
/// parameters its item passes pick each instance's rows. Its page size, margins, page header and page footer print
/// nothing: only its body prints, inside the report that holds it.
/// </summary>
/// <param name="Name">The name the <c>Subreport</c> items give in <c>ReportName</c>, compared exactly.</param>
/// <param name="Report">The subreport's definition, as <see cref="RdlReport.Parse(string, string?)"/> read it.</param>
/// <param name="DataSets">The datasets of every instance, each name once. When every one of them has no rows the
/// subreport prints nothing and takes no room; a subreport given no dataset prints.</param>
public sealed record RdlSubreport(string Name, RdlReport Report, ValueList<RdlDataSet> DataSets);

/// <summary>
/// The caller's data for a report: the datasets the report uses, the parameters the caller gives and the subreports its
/// <c>Subreport</c> items name. A parameter the caller does not give takes its default. How values print follows the
/// report's languages, never the caller's culture.
/// </summary>
public sealed record RdlData
{
    /// <summary>The datasets, each name once.</summary>
    public ValueList<RdlDataSet> DataSets { get; init; }

    /// <summary>The parameters, each name once.</summary>
    public ValueList<RdlParameter> Parameters { get; init; }

    /// <summary>The subreports, each name once: one list for the whole report, so a subreport inside a subreport is
    /// found here too. Empty unless set.</summary>
    public ValueList<RdlSubreport> Subreports { get; init; }
}
