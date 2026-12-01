using System.IO;
using Ave.Extensions.Documents.Core;
using Ave.Extensions.Documents.Rdl;
using Ave.Extensions.ErrorPaths;
using Ave.Extensions.Functional;

namespace UnitTests.Extensions.Documents.Rdl;

/// <summary>Report definitions for the tests, and what the tests read from a parse.</summary>
internal static class Rdl
{
    public const string Namespace = "http://schemas.microsoft.com/sqlserver/reporting/2008/01/reportdefinition";

    /// <summary>A report with the given body items and, after the body, the given report elements.</summary>
    public static string Report(string items, string after = "") =>
        $"""
        <?xml version="1.0" encoding="utf-8"?>
        <Report xmlns="{Namespace}" xmlns:rd="http://schemas.microsoft.com/SQLServer/reporting/reportdesigner">
          <Body>
            <ReportItems>
        {items}
            </ReportItems>
            <Height>100pt</Height>
          </Body>
          <Width>400pt</Width>
        {after}
        </Report>
        """;

    /// <summary>A text box with one run of the given value and the given extra elements.</summary>
    public static string Textbox(string value, string extra = "", string name = "Box", string runStyle = "", string paragraphStyle = "") =>
        $"""
              <Textbox Name="{name}">
                <Paragraphs>
                  <Paragraph>
                    <TextRuns>
                      <TextRun>
                        <Value>{value}</Value>
                        {runStyle}
                      </TextRun>
                    </TextRuns>
                    {paragraphStyle}
                  </Paragraph>
                </Paragraphs>
                {extra}
              </Textbox>
        """;

    /// <summary>A text box whose style has the given elements.</summary>
    public static string Styled(string style) => Textbox("Text", $"<Style>{style}</Style>");

    /// <summary>A dataset with the given fields.</summary>
    public static string DataSet(string name, params string[] fields) =>
        $"""<DataSet Name="{name}"><Query><DataSourceName>Local</DataSourceName><CommandText>/* query */</CommandText></Query><Fields>{string.Concat(fields.Select(field => $"<Field Name=\"{field}\"><DataField>{field}</DataField></Field>"))}</Fields></DataSet>""";

    public static string DataSets(params string[] dataSets) => $"<DataSets>{string.Concat(dataSets)}</DataSets>";

    public static Result<RdlReport, Error> Parse(string text) => RdlReport.Parse(text, "test.rdlc");

    /// <summary>The problems of a text, in the order they came back; empty when it parses.</summary>
    public static List<Error> Problems(string text) => Parse(text) is { IsFailure: true } failed ? [.. failed.Error.Parts()] : [];

    /// <summary>The one problem of a text.</summary>
    public static Error Problem(string text)
    {
        var problems = Problems(text);
        problems.Should().ContainSingle(string.Join(" | ", problems.Select(problem => $"{problem.Code} {problem.Message}")));
        return problems[0];
    }

    /// <summary>The report of a text that parses.</summary>
    public static RdlReport Read(string text)
    {
        var result = Parse(text);
        result.IsSuccess.Should().BeTrue(result.IsFailure ? string.Join(" | ", result.Error.Parts().Select(problem => $"{problem.Code} {problem.Message} {Place(problem)}")) : string.Empty);
        return result.Value;
    }

    /// <summary>The line and column of the first occurrence of <paramref name="marker"/> in <paramref name="text"/>
    /// (after <paramref name="after"/> when given), as the reader counts them.</summary>
    public static TextPosition At(string text, string marker, string? after = null)
    {
        var start = after is null ? 0 : text.IndexOf(after, StringComparison.Ordinal);
        start.Should().BeGreaterThanOrEqualTo(0, after);
        var offset = text.IndexOf(marker, start, StringComparison.Ordinal);
        offset.Should().BeGreaterThanOrEqualTo(0, marker);
        var line = 1;
        var lineStart = 0;
        for (var i = 0; i < offset; i++)
        {
            if (text[i] == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
            {
                continue;
            }

            if (text[i] is '\n' or '\r')
            {
                line++;
                lineStart = i + 1;
            }
        }

        return new TextPosition(line, offset - lineStart + 1);
    }

    public static string Place(Error error) =>
        error.Metadata is { } metadata && metadata.TryGetValue(ErrorMetadataKeys.SourceLine, out var line) && metadata.TryGetValue(ErrorMetadataKeys.SourceColumn, out var column)
            ? $"{line}:{column}"
            : "(no place)";

    public static TextPosition PlaceOf(Error error) =>
        new((int)error.Metadata![ErrorMetadataKeys.SourceLine]!, (int)error.Metadata![ErrorMetadataKeys.SourceColumn]!);

    public static string? ValueOf(Error error) => error.Metadata?.TryGetValue(ErrorMetadataKeys.Value, out var value) == true ? value as string : null;

    /// <summary>Checks a problem's code, place and quoted value, and that its message is a sentence.</summary>
    public static void ShouldBe(this Error error, ErrorCode code, TextPosition place, string? value = null)
    {
        error.Code.Should().Be(code, error.Message);
        PlaceOf(error).Should().Be(place, error.Message);
        error.Metadata![ErrorMetadataKeys.SourceFile].Should().Be("test.rdlc");
        error.Message.Should().EndWith(".");
        if (value is not null)
        {
            ValueOf(error).Should().Be(value);
        }
    }

    /// <summary>The family folder (libs/documents): the folder above the tests that holds extensions.slnx.</summary>
    public static string FamilyRoot()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "extensions.slnx")))
        {
            folder = folder.Parent;
        }

        return folder?.FullName ?? throw new InvalidOperationException("extensions.slnx not found above " + AppContext.BaseDirectory);
    }
}
