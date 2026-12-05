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
        ["data-filter-constant-int32"] = RdlErrorCodes.Invalid.Expression,
        ["data-filter-constant-int64"] = RdlErrorCodes.Invalid.Expression,
        ["data-filter-constant-decimal"] = RdlErrorCodes.Invalid.Expression,
        ["data-parameter-not-nullable-null"] = RdlErrorCodes.Data.Parameter,
        ["data-parameter-not-blank-empty"] = RdlErrorCodes.Data.Parameter,
        ["data-background-transparent"] = RdlErrorCodes.Invalid.Value,
        ["data-group-key-int64-double"] = RdlErrorCodes.Invalid.Expression,
        ["data-group-key-double-int64"] = RdlErrorCodes.Invalid.Expression,
        ["data-group-key-double-decimal"] = RdlErrorCodes.Invalid.Expression,
        ["data-group-key-decimal-double"] = RdlErrorCodes.Invalid.Expression,
    };

    /// <summary>A known difference: where the reference is odd, the engine fails safely and prints another text. The
    /// item is a text box, a tablix whose printing boxes are compared as one text joined by <c> ¦ </c>, or <c>*</c>: the
    /// whole case, every printing box joined so.</summary>
    internal sealed record Difference(string Case, string Item, string Reference, string Engine, string Why);

    private const string DateMinusDate = "a date minus a date is a time span in the reference; the engine has no time span and fails the expression";
    private const string DecimalSum = "a Decimal Sum past its range: the reference fails the first box that uses it and gives the sum before the overflow to the later ones; the engine fails every box that uses it";
    private const string ReadingOrder = "the reference reads this case in the order of the page, which is not the order of the definition, and fails the box placed highest; the engine has no places yet and fails every box that uses the sum";
    private const string FilterFolding = "an Equal filter ignores case by the language's rules in the reference (ß = SS, İ = i); the engine folds letter by letter, as group keys";

    internal static readonly Difference[] KnownDifferences =
    [
        .. new[] { "data-date-operators", "data-date-operators-report-nl-nl" }.Select(name => new Difference(name, "R1Value", "00:00:00", "#Error", DateMinusDate)),
        .. new[] { "data-decimal-overflow", "data-decimal-overflow-report-nl-nl" }.SelectMany(name => new[]
        {
            new Difference(name, "R7Value", "11318308930609191084791992905", "#Error", DecimalSum),
            new Difference(name, "R8Value", "79228162514264337593543950335|", "#Error", DecimalSum),
        }),
        .. new[] { "data-decimal-sum-order", "data-decimal-sum-order-report-nl-nl" }.SelectMany(name => new[]
        {
            new Difference(name, "R1Value", "79228162514264337593543950335|", "#Error", DecimalSum),
            new Difference(name, "R2Value", "79228162514264337593543950335", "#Error", DecimalSum),
            new Difference(name, "R3Value", "79228162514264337593543950335", "#Error", DecimalSum),
        }),
        .. new[] { "data-decimal-sum-rows", "data-decimal-sum-rows-report-nl-nl" }.SelectMany(name => new[]
        {
            new Difference(name, "R1Value", "5|", "#Error", DecimalSum),
            new Difference(name, "R2Value", name.EndsWith("nl-nl", StringComparison.Ordinal) ? "0,7142857142857142857142857143" : "0.7142857142857142857142857143", "#Error", DecimalSum),
        }),
        new Difference(
            "data-decimal-sum-place",
            "*",
            "defined second, placed first: Sum(Dec, DecSteps) & | ¦ #Error ¦ defined third, placed second: Sum(Dec, DecSteps) / 7 ¦ 0.7142857142857142857142857143 ¦ defined first, placed third: Sum(Dec, DecSteps) ¦ 5",
            "defined first, placed third: Sum(Dec, DecSteps) ¦ #Error ¦ defined second, placed first: Sum(Dec, DecSteps) & | ¦ #Error ¦ defined third, placed second: Sum(Dec, DecSteps) / 7 ¦ #Error",
            ReadingOrder),
        .. new[] { "data-case-folding", "data-case-folding-nl-nl", "data-case-folding-tr-tr", "data-case-folding-report-nl-nl", "data-case-folding-report-nl-nl-nl-nl", "data-case-folding-report-nl-nl-tr-tr" }.SelectMany(name => new[]
        {
            new Difference(name, "BySharp", "table filter Key = ß ¦ detail Key ¦ ß ¦ detail Key ¦ SS ¦ detail Key ¦ ss ¦ footer CountRows() ¦ 3", "table filter Key = ß ¦ detail Key ¦ ß ¦ footer CountRows() ¦ 1", FilterFolding),
            new Difference(name, "ByDotI", "table filter Key = İ ¦ detail Key ¦ i ¦ detail Key ¦ I ¦ detail Key ¦ İ ¦ footer CountRows() ¦ 3", "table filter Key = İ ¦ detail Key ¦ İ ¦ footer CountRows() ¦ 1", FilterFolding),
            new Difference(name, "ByLowI", "table filter Key = i ¦ detail Key ¦ i ¦ detail Key ¦ I ¦ detail Key ¦ İ ¦ footer CountRows() ¦ 3", "table filter Key = i ¦ detail Key ¦ i ¦ detail Key ¦ I ¦ footer CountRows() ¦ 2", FilterFolding),
        }),
    ];

    [Fact]
    public void Every_known_difference_is_one()
    {
        KnownDifferences.Should().OnlyContain(difference => difference.Reference != difference.Engine && difference.Why.Length > 0);
        KnownDifferences.Select(difference => difference.Case).Distinct().Should().BeSubsetOf(Names());
    }

    /// <summary>The texts the engine prints, in definition order, with each listed item checked against its engine text
    /// and replaced by the reference's.</summary>
    private static List<string> WithKnownDifferences(string name, RdlEvaluatedReport report)
    {
        var listed = KnownDifferences.Where(difference => difference.Case == name).ToDictionary(difference => difference.Item);
        var used = new HashSet<string>();
        var texts = new List<string>();
        void Add(string item, IEnumerable<RdlEvaluatedTextbox> boxes)
        {
            var printed = boxes.Select(box => ReferenceData.AsMeasured(box.Text)).Where(text => text.Length > 0).ToList();
            if (listed.TryGetValue(item, out var difference))
            {
                string.Join(" ¦ ", printed).Should().Be(difference.Engine, "the engine's text of the known difference {0} {1}", name, item);
                texts.AddRange(difference.Reference.Split(" ¦ "));
                used.Add(item);
            }
            else
            {
                texts.AddRange(printed);
            }
        }

        void Walk(IEnumerable<RdlEvaluatedItem> items)
        {
            foreach (var item in items.Where(item => item.Hiding == RdlHiding.Shown))
            {
                switch (item)
                {
                    case RdlEvaluatedTablix tablix when listed.ContainsKey(tablix.Tablix.Frame.Name):
                        Add(tablix.Tablix.Frame.Name, ReferenceData.Printing(report with { Body = [tablix], PageHeader = [], PageFooter = [] }));
                        break;
                    case RdlEvaluatedTablix tablix:
                        Walk(tablix.Rows.SelectMany(row => row.Cells).Select(cell => cell.Contents).OfType<RdlEvaluatedItem>());
                        break;
                    case RdlEvaluatedRectangle rectangle:
                        Walk(rectangle.Items);
                        break;
                    case RdlEvaluatedTextbox textbox:
                        Add(textbox.Textbox.Frame.Name, [textbox]);
                        break;
                }
            }
        }

        if (listed.ContainsKey("*"))
        {
            Add("*", ReferenceData.Printing(report));
        }
        else
        {
            Walk(report.PageHeader.Concat(report.Body).Concat(report.PageFooter));
        }

        used.Should().BeEquivalentTo(listed.Keys, "every known difference of {0} is met", name);
        return texts;
    }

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
        var texts = WithKnownDifferences(name, evaluation.Result.Value);
        var measured = ReferenceData.MeasuredTexts(name);
        texts.Should().Equal(Wrapping.Contains(name) ? WithoutWraps(measured, texts) : measured);
    }

    /// <summary>The cases outside the subset by their <c>Format</c> only (<c>0.00</c> and <c>d</c>,
    /// <see cref="ReferenceCaseTests.OutsideTheSubset"/>).</summary>
    public static TheoryData<string> FormatOnlyCases => ["data-iif-branches", "data-iif-branches-report-nl-nl", "data-iif-constants", "data-iif-constants-report-nl-nl", "data-iif-rules"];

    /// <summary>A case outside the subset by its <c>Format</c> only, read with those formats taken out, prints what the
    /// reference prints in every box but the value of a row whose label names one of them.</summary>
    [Theory]
    [MemberData(nameof(FormatOnlyCases))]
    public void Cases_outside_the_subset_by_their_format_print_the_reference_elsewhere(string name)
    {
        var (report, data, _) = ReferenceData.Read(name);
        var text = File.ReadAllText(Path.Combine(ReferenceCaseTests.CasesFolder, report));
        ReferenceCaseTests.OutsideTheSubset[report].Should().OnlyContain(item => item.Code == "Value" && (item.Value == "0.00" || item.Value == "d"));
        var stripped = text.Replace("<Format>0.00</Format>", string.Empty, StringComparison.Ordinal).Replace("<Format>d</Format>", string.Empty, StringComparison.Ordinal);
        stripped.Should().NotBe(text);
        var parsed = RdlReport.Parse(stripped, report);
        parsed.IsSuccess.Should().BeTrue(parsed.IsFailure ? parsed.Error.Message : string.Empty);
        var evaluation = RdlEvaluator.Evaluate(parsed.Value, data);
        evaluation.Result.IsSuccess.Should().BeTrue(evaluation.Result.IsFailure ? evaluation.Result.Error.Message : string.Empty);
        var texts = ReferenceData.Printing(evaluation.Result.Value).Select(box => ReferenceData.AsMeasured(box.Text)).Where(printed => printed.Length > 0).ToList();
        var measured = ReferenceData.MeasuredTexts(name);
        texts.Should().HaveCount(measured.Count);
        var compared = 0;
        for (var i = 0; i < measured.Count; i++)
        {
            var label = i > 0 ? measured[i - 1] : string.Empty;
            if (label.StartsWith("0.00 ", StringComparison.Ordinal) || label.StartsWith("d ", StringComparison.Ordinal) || label.EndsWith(" 0.00", StringComparison.Ordinal) || label.EndsWith(" d", StringComparison.Ordinal))
            {
                continue;
            }

            texts[i].Should().Be(measured[i], "box {0} of {1} (after '{2}')", i, name, label);
            compared++;
        }

        compared.Should().BeGreaterThan(measured.Count * 2 / 3);
    }

    /// <summary>The cases whose print wraps a value wider than its box: a key plus the Int64 maximum, 19 digits, in a
    /// column of 90 pt, is cut between characters (<c>922337203685477580</c>, <c>8</c>); the wrap is the layout's work,
    /// not the value's. Only these cases are compared without the print's wraps; everywhere else a line break counts.</summary>
    private static readonly HashSet<string> Wrapping = new(StringComparer.Ordinal)
    {
        "data-group-key-int32-int64", "data-group-key-int64-int32", "data-group-key-int32-double", "data-group-key-double-int32",
        "data-group-key-int32-decimal", "data-group-key-decimal-int32", "data-group-key-int64-decimal", "data-group-key-decimal-int64",
        "data-currency-key-kinds", "data-currency-key-kinds-report-nl-nl",
    };

    [Fact]
    public void Only_the_cases_that_wrap_a_value_are_compared_without_the_print_s_wraps()
    {
        Wrapping.Should().BeSubsetOf(Names());
        WithoutWraps(["a\\nb"], ["ab"]).Should().Equal("ab");
        WithoutWraps(["a\\nb"], ["a\\nb"]).Should().Equal("a\\nb");
        WithoutWraps(["ab"], ["a\\nb"]).Should().Equal(["ab"], "a break the print lacks is not a wrap of the print");
    }

    /// <summary>The measured texts with the lines the print wraps taken out where the engine's text is the same without
    /// them (<see cref="Wrapping"/>).</summary>
    internal static List<string> WithoutWraps(List<string> measured, List<string> engine) =>
        measured.Count != engine.Count ? measured : [.. measured.Select((text, i) =>
            text != engine[i] && text.Replace("\\n", string.Empty, StringComparison.Ordinal) == engine[i].Replace("\\n", string.Empty, StringComparison.Ordinal)
                && Lines(engine[i]) < Lines(text) ? engine[i] : text)];

    private static int Lines(string text) => text.Split("\\n").Length;

    /// <summary>The subreport cases (<c>sub-*.json</c>), evaluated with their subreports.</summary>
    public static TheoryData<string> SubreportCases => [.. Directory.GetFiles(ReferenceCaseTests.CasesFolder, "sub-*.json").Select(Path.GetFileNameWithoutExtension).OfType<string>().Order(StringComparer.Ordinal)];

    /// <summary>The subreport cases where the reference prints a message in the item's box: a subreport that cannot be
    /// shown is an error here.</summary>
    private static readonly HashSet<string> SubreportMessages = new(StringComparer.Ordinal)
    {
        "sub-msg-cell", "sub-msg-sizes", "sub-name-unknown", "sub-param-missing", "sub-param-undeclared",
    };

    /// <summary>
    /// Every subreport case prints the texts of the print: every text of the main report and of each subreport instance,
    /// with the parameters its item passes, its datasets filtered on them and its language (<c>sub-param-values</c>,
    /// <c>sub-param-default</c>, <c>sub-language*</c>, <c>sub-nested</c>, <c>sub-table-rows</c>). The print lists its texts by
    /// their places on the page and instances lie beside each other, so the texts are compared as sorted lists; over pages,
    /// where the page header and footer print on every page, as the set of texts. A case where the reference prints a
    /// message is refused with <see cref="RdlErrorCodes.Data.Subreport"/>.
    /// </summary>
    [Theory]
    [MemberData(nameof(SubreportCases))]
    public void Subreport_case_prints_the_texts_of_the_print(string name)
    {
        var (evaluation, readError, _) = Run(name);
        readError.Should().BeNull(readError?.Message);
        if (SubreportMessages.Contains(name))
        {
            evaluation!.Result.IsFailure.Should().BeTrue();
            evaluation.Result.Error.Parts().Select(part => part.Code).Should().OnlyContain(code => code == RdlErrorCodes.Data.Subreport);
            return;
        }

        evaluation!.Result.IsSuccess.Should().BeTrue(evaluation.Result.IsFailure ? string.Join(" | ", evaluation.Result.Error.Parts().Select(part => $"{part.Code} {part.Message}")) : string.Empty);
        var texts = ReferenceData.Printing(evaluation.Result.Value).Select(box => ReferenceData.AsMeasured(box.Text)).Where(text => text.Length > 0).ToList();
        var measured = ReferenceData.MeasuredTexts(name);
        if (name.StartsWith("sub-page-", StringComparison.Ordinal))
        {
            texts.ToHashSet().Should().BeEquivalentTo(measured.ToHashSet());
        }
        else if (Overlapping.Contains(name))
        {
            Characters(texts).Should().Be(Characters(measured));
        }
        else
        {
            texts.Order(StringComparer.Ordinal).Should().Equal(measured.Order(StringComparer.Ordinal));
        }
    }

    /// <summary>The cases whose boxes overlap on one line, which the print's text list joins into one text
    /// (<c>sub-body-zindex</c>: <c>I2X2</c>): compared by their characters.</summary>
    private static readonly HashSet<string> Overlapping = new(StringComparer.Ordinal) { "sub-body-zindex" };

    private static string Characters(IEnumerable<string> texts) => new([.. string.Concat(texts).Where(character => !char.IsWhiteSpace(character)).Order()]);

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
        var listed = KnownDifferences.Where(difference => difference.Case == name).Select(difference => difference.Item).ToHashSet();
        if (listed.Contains("*"))
        {
            return; // the whole case is a known difference, pinned by its texts
        }

        expected.ExceptWith(listed);
        var failing = ReferenceData.Printing(report).Where(box => box.Runs.Any(run => run.Failed)).Select(box => box.Textbox.Frame.Name).Where(box => !listed.Contains(box)).ToHashSet();
        failing.Should().BeEquivalentTo(expected);
        evaluation.Warnings.Where(warning => warning.Kind is RdlWarningKind.Expression or RdlWarningKind.Aggregate).Select(warning => warning.ItemName).Where(box => !listed.Contains(box)).ToHashSet().Should().BeEquivalentTo(expected);
    }
}
