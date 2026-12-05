using Ave.Extensions.Documents.Rdl;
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
    [InlineData("=First(Fields!Dec.Value) / First(Fields!Price.Value)", "39614081257132168796771975168")]
    [InlineData("=First(Fields!Dec.Value) / ((First(Fields!Price.Value) - 1) / 2) * 3", "4.75368975085586E+29")]
    [InlineData("=First(Fields!Date.Value) + Nothing", "#Error")]
    [InlineData("=\"&HFFFFFFFFFFFFFFFF\" + 0", "-1")]
    [InlineData("=\" 12\" + 0", "12")]
    [InlineData("=Nothing Or Nothing", "0")]
    [InlineData("=Nothing Or \"4\"", "4")]
    [InlineData("=IIf((First(Fields!I32.Value) - First(Fields!I32.Value)) / (First(Fields!I32.Value) - First(Fields!I32.Value)), \"yes\", \"no\")", "yes")]
    [InlineData("=IIf(\" true \", \"yes\", \"no\")", "#Error")]
    [InlineData("=IIf(\" 0 \", \"yes\", \"no\")", "no")]
    public void Not_measured_operators(string value, string expected) =>
        Print(value).Should().Be(expected);

    [Fact]
    public void Not_measured_a_long_constant_past_its_range_is_refused()
    {
        var evaluation = EvaluationTests.Evaluate(Report(Textbox("=9223372036854775807 + 1")), new RdlData());
        evaluation.Result.Error.Parts().Single().Code.Should().Be(RdlErrorCodes.Invalid.Expression);
        ValueOf(evaluation.Result.Error.Parts().Single()).Should().Be("Long");
    }

    [Theory]
    [InlineData("=\"Window\"", true)]
    public void Not_measured_backgrounds(string value, bool warns)
    {
        var text = Report(Textbox("x", $"<Style><BackgroundColor>{value}</BackgroundColor></Style>"));
        var evaluation = EvaluationTests.Evaluate(text, new RdlData());
        evaluation.Result.Value.Body[0].Background.Should().BeNull();
        evaluation.Warnings.Should().HaveCount(warns ? 1 : 0);
    }

    [Fact]
    public void Not_measured_transparent_as_a_colour_other_than_the_background_is_outside_the_subset() =>
        Problem(Report(Styled("<Color>Transparent</Color>"))).Code.Should().Be(RdlErrorCodes.Unsupported.Value);

    [Fact]
    public void Not_measured_a_default_value_is_checked_as_a_given_one()
    {
        var text = Report(Textbox("=Parameters!S.Value"), "<ReportParameters><ReportParameter Name=\"S\"><DataType>String</DataType><DefaultValue><Values><Value></Value></Values></DefaultValue></ReportParameter></ReportParameters>");
        EvaluationTests.Evaluate(text, new RdlData()).Result.Error.Parts().Single().Code.Should().Be(RdlErrorCodes.Data.Parameter);
    }

    [Fact]
    public void Not_measured_a_sum_over_the_seven_digit_quotient_is_a_double() =>
        Print("=Sum(Fields!Dec.Value / ((Fields!Price.Value - 1) / 2))").Should().Be("1.58456325028529E+29");

    [Fact]
    public void Not_measured_an_integer_parameter_with_tabs_around_its_digits_is_the_number()
    {
        var text = Report(Textbox("=Parameters!P.Value + 1"), "<ReportParameters><ReportParameter Name=\"P\"><DataType>Integer</DataType></ReportParameter></ReportParameters>");
        ReferenceData.Printing(EvaluationTests.Evaluated(text, new RdlData { Parameters = [new RdlParameter("P", "\t12\t")] })).Single().Text.Should().Be("13");
    }

    [Theory]
    [InlineData(new[] { "I", "L", "Dbl" }, false)]
    [InlineData(new[] { "L", "I", "Dbl" }, true)]
    public void Not_measured_the_group_key_refusal_depends_on_the_order_of_the_rows(string[] order, bool refused)
    {
        RdlValue One(string field) => field switch { "I" => (RdlValue)1, "L" => (RdlValue)1L, _ => (RdlValue)1.0 };
        var group = "<Group Name=\"G\"><GroupExpressions><GroupExpression>=Fields!K.Value</GroupExpression></GroupExpressions></Group>";
        var tablix = $"<Tablix Name=\"T\"><TablixBody><TablixColumns><TablixColumn><Width>1in</Width></TablixColumn></TablixColumns><TablixRows><TablixRow><Height>1in</Height><TablixCells><TablixCell><CellContents><Textbox Name=\"C\"><Paragraphs><Paragraph><TextRuns><TextRun><Value>=CountRows()</Value></TextRun></TextRuns></Paragraph></Paragraphs></Textbox></CellContents></TablixCell></TablixCells></TablixRow></TablixRows></TablixBody><TablixColumnHierarchy><TablixMembers><TablixMember /></TablixMembers></TablixColumnHierarchy><TablixRowHierarchy><TablixMembers><TablixMember>{group}</TablixMember></TablixMembers></TablixRowHierarchy><DataSetName>K</DataSetName></Tablix>";
        var data = new RdlData { DataSets = [new RdlDataSet("K", ["K"], [.. order.Select(field => (Ave.Extensions.Documents.Core.ValueList<RdlValue>)[One(field)])])] };
        EvaluationTests.Evaluate(Report(tablix, DataSets(DataSet("K", "K"))), data).Result.IsFailure.Should().Be(refused);
    }
}
