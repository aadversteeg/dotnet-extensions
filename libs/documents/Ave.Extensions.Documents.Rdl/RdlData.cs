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
/// The caller's data for a report: the datasets the report uses and the parameters the caller gives. A parameter the
/// caller does not give takes its default. How values print follows the report's languages, never the caller's culture.
/// </summary>
public sealed record RdlData
{
    /// <summary>The datasets, each name once.</summary>
    public ValueList<RdlDataSet> DataSets { get; init; }

    /// <summary>The parameters, each name once.</summary>
    public ValueList<RdlParameter> Parameters { get; init; }
}
