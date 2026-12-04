using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using Ave.Extensions.Documents.Core;
using Ave.Extensions.Documents.Rdl;
using Ave.Extensions.Documents.Rdl.Evaluation;

namespace UnitTests.Extensions.Documents.Rdl;

/// <summary>The case files of the reference (tools/reference/reportviewer/README.md, "The program"): the data of a
/// case as <see cref="RdlData"/>, and the evaluated texts in the form of <c>measured/&lt;case&gt;.texts.txt</c>.</summary>
internal static class ReferenceData
{
    public static string MeasuredFolder => Path.Combine(ReferenceCaseTests.CasesFolder, "..", "measured");

    /// <summary>A case file: the report it names, its data, and the fragment of the reference's refusal (null when it
    /// prints).</summary>
    public static (string Report, RdlData Data, string? Fails) Read(string caseName)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(ReferenceCaseTests.CasesFolder, caseName + ".json")));
        var root = document.RootElement;
        var parameters = new List<RdlParameter>();
        if (root.TryGetProperty("parameters", out var values))
        {
            parameters.AddRange(values.EnumerateObject().Select(parameter => new RdlParameter(parameter.Name, parameter.Value.ValueKind == JsonValueKind.Null ? null : parameter.Value.GetString())));
        }

        var subreports = new List<RdlSubreport>();
        if (root.TryGetProperty("subreports", out var given))
        {
            // A subreport definition lies beside the case as <case>.<ReportName>.rdlc, read with its file name.
            foreach (var subreport in given.EnumerateObject())
            {
                var file = subreport.Value.GetProperty("report").GetString()!;
                var report = RdlReport.Parse(File.ReadAllText(Path.Combine(ReferenceCaseTests.CasesFolder, file)), file);
                if (report.IsFailure)
                {
                    throw new InvalidOperationException($"The subreport {file} does not read: {report.Error.Message}");
                }

                subreports.Add(new RdlSubreport(subreport.Name, report.Value, [.. DataSets(subreport.Value)]));
            }
        }

        var fails = root.TryGetProperty("fails", out var fragment) ? fragment.GetString() : null;
        return (root.GetProperty("report").GetString()!, new RdlData { DataSets = [.. DataSets(root)], Parameters = [.. parameters], Subreports = [.. subreports] }, fails);
    }

    /// <summary>The datasets of a case file or of one of its subreports (the member <c>dataSets</c>).</summary>
    private static List<RdlDataSet> DataSets(JsonElement element)
    {
        var dataSets = new List<RdlDataSet>();
        if (element.TryGetProperty("dataSets", out var sets))
        {
            foreach (var set in sets.EnumerateObject())
            {
                var fields = set.Value.GetProperty("fields").EnumerateObject().Select(field => (field.Name, Type: field.Value.GetString()!)).ToList();
                var rows = set.Value.GetProperty("rows").EnumerateArray()
                    .Select(row => fields.Select(field => row.TryGetProperty(field.Name, out var value) ? Value(value, field.Type) : RdlValue.Null).ToValueList())
                    .ToValueList();
                dataSets.Add(new RdlDataSet(set.Name, fields.Select(field => field.Name).ToValueList(), rows));
            }
        }

        return dataSets;
    }

    private static RdlValue Value(JsonElement value, string type) =>
        value.ValueKind == JsonValueKind.Null
            ? RdlValue.Null
            : type switch
            {
                "String" => value.GetString(),
                "Boolean" => value.GetBoolean(),
                "Int32" => value.GetInt32(),
                "Int64" => value.GetInt64(),
                "Decimal" => decimal.Parse(value.GetString()!, NumberStyles.Float, CultureInfo.InvariantCulture),
                "Double" => value.GetDouble(),
                "DateTime" => DateTime.Parse(value.GetString()!, CultureInfo.InvariantCulture, DateTimeStyles.None),
                _ => throw new InvalidOperationException("Unknown field type " + type),
            };

    /// <summary>The texts of <c>measured/&lt;case&gt;.texts.txt</c> in file order (the text column, escapes kept).</summary>
    public static List<string> MeasuredTexts(string caseName) =>
        [.. File.ReadAllLines(Path.Combine(MeasuredFolder, caseName + ".texts.txt"), Encoding.UTF8).Where(line => line.Length > 0).Select(line => line.Split(' ', 4)[3])];

    /// <summary>The text boxes of an evaluated report that print, in definition order (tables row by row).</summary>
    public static IEnumerable<RdlEvaluatedTextbox> Printing(RdlEvaluatedReport report) =>
        Boxes(report.PageHeader).Concat(Boxes(report.Body)).Concat(Boxes(report.PageFooter)).Where(box => box.Hiding == RdlHiding.Shown);

    private static IEnumerable<RdlEvaluatedTextbox> Boxes(IEnumerable<RdlEvaluatedItem> items)
    {
        foreach (var item in items)
        {
            switch (item)
            {
                case RdlEvaluatedTextbox textbox:
                    yield return textbox;
                    break;
                case RdlEvaluatedRectangle rectangle:
                    foreach (var inner in Boxes(rectangle.Items))
                    {
                        yield return inner;
                    }

                    break;
                case RdlEvaluatedTablix tablix:
                    foreach (var inner in Boxes(tablix.Rows.SelectMany(row => row.Cells).Select(cell => cell.Contents).OfType<RdlEvaluatedItem>()))
                    {
                        yield return inner;
                    }

                    break;
                case RdlEvaluatedSubreport subreport:
                    foreach (var inner in Boxes(subreport.Body))
                    {
                        yield return inner;
                    }

                    break;
            }
        }
    }

    /// <summary>A text as <c>texts.txt</c> writes it: its lines (a line feed or a carriage return with line feed ends
    /// one, a lone carriage return breaks nothing, a tab prints as one space) without the empty ones, joined by
    /// <c>\n</c>, a backslash as <c>\\</c>; empty when nothing prints.</summary>
    public static string AsMeasured(string text)
    {
        var lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace("\r", string.Empty, StringComparison.Ordinal).Replace('\t', ' ').Split('\n');
        return string.Join("\\n", lines.Where(line => line.Length > 0).Select(line => line.Replace("\\", "\\\\", StringComparison.Ordinal)));
    }
}
