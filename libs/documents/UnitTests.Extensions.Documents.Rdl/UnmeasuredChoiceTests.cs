using Ave.Extensions.Documents.Rdl;
using Ave.Extensions.Documents.Rdl.Evaluation;
using static UnitTests.Extensions.Documents.Rdl.Rdl;

namespace UnitTests.Extensions.Documents.Rdl;

/// <summary>
/// The evaluator's choices where no reference case shows what ReportViewer does (tools/reference/reportviewer has no
/// case for them): each is pinned here so that a change is seen, and each waits for a case that measures it. The
/// rules the cases measure are in <see cref="EvaluationTests"/>, <see cref="EvaluationRuleTests"/> and the case theory.
/// </summary>
public class UnmeasuredChoiceTests
{
    private static readonly RdlDataSet D = new("D", ["Date", "Dec", "I32", "I64", "Price", "Txt"], [[new DateTime(2026, 3, 15, 14, 30, 5), decimal.MaxValue, 7, 7L, 2m, "x"]]);

    private static string Print(string value, string runStyle = "", string after = "")
    {
        var text = Report(Textbox(value.Replace("&", "&amp;", StringComparison.Ordinal), runStyle: runStyle.Length == 0 ? string.Empty : $"<Style>{runStyle}</Style>"), DataSets(DataSet("D", "Date", "Dec", "I32", "I64", "Price", "Txt")) + after);
        return ReferenceData.Printing(EvaluationTests.Evaluated(text, new RdlData { DataSets = [D] })).Select(box => box.Text).Single();
    }

    [Theory]
    [InlineData("=First(Fields!Date.Value) = \"2026-03-15T14:30:05\"", "True")]
    [InlineData("=First(Fields!Date.Value) = \"3/15/2026 2:30:05 PM\"", "True")]
    [InlineData("=First(Fields!Date.Value) = Nothing", "False")]
    [InlineData("=First(Fields!Date.Value) + \"x\"", "#Error")]
    [InlineData("=First(Fields!Dec.Value) / First(Fields!Price.Value)", "39614081257132168796771975168")]
    [InlineData("=First(Fields!Dec.Value) / ((First(Fields!Price.Value) - 1) / 2)", "1.58456325028529E+29")]
    [InlineData("=\"&h10\" + 0", "16")]
    [InlineData("=\"&HFFFFFFFFFFFFFFFF\" + 0", "-1")]
    [InlineData("=\" 12\" + 0", "12")]
    [InlineData("=Nothing = False", "True")]
    public void Not_measured_operators(string value, string expected) =>
        Print(value).Should().Be(expected);

    [Fact]
    public void Not_measured_a_tab_around_a_numeric_string() =>
        RdlText.TryNumber("\t12", RdlLanguage.EnUs, out _).Should().BeFalse("a tab is not taken");

    [Fact]
    public void Not_measured_spaces_after_a_leading_currency_sign() =>
        Print("=\"€ 5\" + 1", after: "<Language>nl-NL</Language>").Should().Be("6");

    [Fact]
    public void Not_measured_a_long_constant_past_its_range_is_refused()
    {
        var evaluation = EvaluationTests.Evaluate(Report(Textbox("=9223372036854775807 + 1")), new RdlData());
        evaluation.Result.Error.Parts().Single().Code.Should().Be(RdlErrorCodes.Invalid.Expression);
        ValueOf(evaluation.Result.Error.Parts().Single()).Should().Be("Long");
    }

    [Fact]
    public void Not_measured_sum_of_int32_and_int64_values_together_is_a_double_and_of_int64_values_in_range_an_int64()
    {
        var text = Report(Textbox("=Sum(Fields!M.Value)"), DataSets(DataSet("M", "M")));
        RdlValueKind Kind(params RdlValue[] values) =>
            ((RdlEvaluatedTextbox)EvaluationTests.Evaluated(text, new RdlData { DataSets = [new RdlDataSet("M", ["M"], [.. values.Select(value => (Ave.Extensions.Documents.Core.ValueList<RdlValue>)[value])])] }).Body[0]).Runs[0].Value.Kind;
        Kind(7, 7L).Should().Be(RdlValueKind.Double);
        Kind(7L, 7L).Should().Be(RdlValueKind.Int64);
    }

    [Theory]
    [InlineData("=\"Transparent\"", true)]
    [InlineData("=\"Window\"", true)]
    [InlineData("=Nothing", false)]
    public void Not_measured_backgrounds(string value, bool warns)
    {
        var text = Report(Textbox("x", $"<Style><BackgroundColor>{value}</BackgroundColor></Style>"));
        var evaluation = EvaluationTests.Evaluate(text, new RdlData());
        evaluation.Result.Value.Body[0].Background.Should().BeNull();
        evaluation.Warnings.Should().HaveCount(warns ? 1 : 0);
    }

    [Fact]
    public void Not_measured_an_integer_parameter_with_spaces_and_a_null_for_a_parameter_that_is_not_nullable()
    {
        var text = Report(Textbox("=Parameters!P.Value * 2 &amp; \"|\" &amp; Parameters!S.Value &amp; \"|\""), "<ReportParameters><ReportParameter Name=\"P\"><DataType>Integer</DataType></ReportParameter><ReportParameter Name=\"S\"><DataType>String</DataType></ReportParameter></ReportParameters>");
        ReferenceData.Printing(EvaluationTests.Evaluated(text, new RdlData { Parameters = [new RdlParameter("P", " -3 "), new RdlParameter("S", null)] })).Single().Text.Should().Be("-6||");
    }

    [Fact]
    public void Not_measured_a_decimal_field_against_an_integer_parameter_in_a_filter()
    {
        var filter = "<Filters><Filter><FilterExpression>=Fields!Price.Value</FilterExpression><Operator>Equal</Operator><FilterValues><FilterValue>=Parameters!P.Value</FilterValue></FilterValues></Filter></Filters>";
        var tablix = $"<Tablix Name=\"T\"><TablixBody><TablixColumns><TablixColumn><Width>1in</Width></TablixColumn></TablixColumns><TablixRows><TablixRow><Height>1in</Height><TablixCells><TablixCell><CellContents><Textbox Name=\"C\"><Paragraphs><Paragraph><TextRuns><TextRun><Value>=CountRows()</Value></TextRun></TextRuns></Paragraph></Paragraphs></Textbox></CellContents></TablixCell></TablixCells></TablixRow></TablixRows></TablixBody><TablixColumnHierarchy><TablixMembers><TablixMember /></TablixMembers></TablixColumnHierarchy><TablixRowHierarchy><TablixMembers><TablixMember /></TablixMembers></TablixRowHierarchy><DataSetName>D</DataSetName>{filter}</Tablix>";
        var text = Report(tablix, DataSets(DataSet("D", "Date", "Dec", "I32", "I64", "Price", "Txt")) + "<ReportParameters><ReportParameter Name=\"P\"><DataType>Integer</DataType></ReportParameter></ReportParameters>");
        ReferenceData.Printing(EvaluationTests.Evaluated(text, new RdlData { DataSets = [D], Parameters = [new RdlParameter("P", "2")] })).Single().Text.Should().Be("1");
    }

    [Fact]
    public void Not_measured_the_contents_of_a_hidden_item_are_not_evaluated()
    {
        var evaluation = EvaluationTests.Evaluate(Report(Textbox("=1 / 0 * \"x\"", "<Visibility><Hidden>true</Hidden></Visibility>")), new RdlData());
        evaluation.Warnings.Should().BeEmpty();
    }
}
