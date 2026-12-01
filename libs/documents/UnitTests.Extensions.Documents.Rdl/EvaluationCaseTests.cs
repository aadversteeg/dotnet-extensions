using System.IO;
using Ave.Extensions.Documents.Rdl;
using Ave.Extensions.Documents.Rdl.Evaluation;
using Ave.Extensions.ErrorPaths;

namespace UnitTests.Extensions.Documents.Rdl;

/// <summary>
/// Every data case of the reference (tools/reference/reportviewer/cases/data-*.json), found, not listed: read the
/// definition, evaluate it against the case's data, and compare the texts of the printing text boxes in definition order
/// with <c>measured/&lt;case&gt;.texts.txt</c>; a case the reference refuses must be refused with the code this table
/// gives. Cases whose definition is outside the subset (<see cref="ReferenceCaseTests.OutsideTheSubset"/>) are skipped.
/// </summary>
public class EvaluationCaseTests
{
    /// <summary>The code of each refusal: the reader's for the definition, the evaluator's for the data.</summary>
    private static readonly Dictionary<string, ErrorCode> Refusals = new(StringComparer.Ordinal)
    {
        ["data-body-field-two"] = RdlErrorCodes.Invalid.Reference,
        ["data-constant-overflow"] = RdlErrorCodes.Invalid.Expression,
        ["data-dataset-missing"] = RdlErrorCodes.Data.DataSet,
        ["data-filter-mismatch"] = RdlErrorCodes.Invalid.Expression,
        ["data-hidden-error"] = RdlErrorCodes.Invalid.Expression,
        ["data-hidden-integer"] = RdlErrorCodes.Invalid.Expression,
        ["data-lexical-spaces"] = RdlErrorCodes.Invalid.Expression,
        ["data-parameter-missing"] = RdlErrorCodes.Data.Parameter,
        ["data-parameter-undeclared"] = RdlErrorCodes.Data.Parameter,
        ["data-row-hidden-error"] = RdlErrorCodes.Invalid.Expression,
    };

    /// <summary>Labels that the print wraps (their box is narrower than the line, against the cases' rule that nothing
    /// wraps): the measured text has a line break after the space where the line wrapped, which no evaluation gives.
    /// Only these texts are compared with that break taken out.</summary>
    private static readonly Dictionary<string, string[]> WrappedInThePrint = new(StringComparer.Ordinal)
    {
        ["data-visibility"] = ["group row hidden when Sum(Qty) = First(Qty, Lines) * 4: First(Kind)"],
    };

    private static List<string> Names() => [.. Directory.GetFiles(ReferenceCaseTests.CasesFolder, "data-*.json").Select(Path.GetFileNameWithoutExtension).OfType<string>().Where(name => !ReferenceCaseTests.OutsideTheSubset.ContainsKey(ReferenceData.Read(name).Report)).Order(StringComparer.Ordinal)];

    public static TheoryData<string> Cases => [.. Names()];

    [Fact]
    public void The_cases_are_found()
    {
        Names().Count.Should().BeGreaterThanOrEqualTo(40);
        Refusals.Keys.Should().BeSubsetOf(Names());
    }

    private static (RdlEvaluation? Evaluation, Error? ReadError, string? Fails) Run(string name)
    {
        var (report, data, fails) = ReferenceData.Read(name);
        var parsed = RdlReport.Parse(File.ReadAllBytes(Path.Combine(ReferenceCaseTests.CasesFolder, report)), report);
        return parsed.IsFailure ? (null, parsed.Error, fails) : (RdlEvaluator.Evaluate(parsed.Value, data), null, fails);
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Case_prints_what_the_reference_prints(string name)
    {
        var (evaluation, readError, fails) = Run(name);
        if (fails is not null)
        {
            Refusals.Should().ContainKey(name, "every refused case has its code in the table");
            var error = readError ?? (evaluation!.Result.IsFailure ? evaluation.Result.Error : null);
            error.Should().NotBeNull("the reference refuses this case ({0})", fails);
            error!.Value.Parts().Select(part => part.Code).Should().Contain(Refusals[name], string.Join(" | ", error.Value.Parts().Select(part => $"{part.Code} {part.Message}")));
            return;
        }

        Refusals.Should().NotContainKey(name);
        readError.Should().BeNull(readError?.Message);
        evaluation!.Result.IsSuccess.Should().BeTrue(evaluation.Result.IsFailure ? string.Join(" | ", evaluation.Result.Error.Parts().Select(part => $"{part.Code} {part.Message}")) : string.Empty);
        var texts = ReferenceData.Printing(evaluation.Result.Value).Select(box => ReferenceData.AsMeasured(box.Text)).Where(text => text.Length > 0).ToList();
        var wrapped = WrappedInThePrint.GetValueOrDefault(name) ?? [];
        var measured = ReferenceData.MeasuredTexts(name).Select(text => wrapped.Contains(text.Replace(" \\n", " ", StringComparison.Ordinal)) ? text.Replace(" \\n", " ", StringComparison.Ordinal) : text).ToList();
        texts.Should().Equal(measured);
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Case_prints_error_where_the_reference_warns(string name)
    {
        var (evaluation, _, fails) = Run(name);
        if (fails is not null)
        {
            return;
        }

        var warnings = Path.Combine(ReferenceData.MeasuredFolder, name + ".warnings.txt");
        var expected = File.Exists(warnings)
            ? File.ReadAllLines(warnings).Select(line => line.Split(' ')).Where(fields => fields[1] == "rsRuntimeErrorInExpression" || fields[1].StartsWith("rsAggregateOf", StringComparison.Ordinal)).Select(fields => fields[3].Split('.')[0]).ToHashSet()
            : [];
        var report = evaluation!.Result.Value;
        var failing = ReferenceData.Printing(report).Where(box => box.Runs.Any(run => run.Failed)).Select(box => box.Textbox.Frame.Name).ToHashSet();
        failing.Should().BeEquivalentTo(expected);
        evaluation.Warnings.Where(warning => warning.Kind is RdlWarningKind.Expression or RdlWarningKind.Aggregate).Select(warning => warning.ItemName).ToHashSet().Should().BeEquivalentTo(expected);
    }
}
