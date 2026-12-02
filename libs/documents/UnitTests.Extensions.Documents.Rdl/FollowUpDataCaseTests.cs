using System.Globalization;
using Ave.Extensions.Documents.Rdl;
using Ave.Extensions.Documents.Rdl.Evaluation;
using static UnitTests.Extensions.Documents.Rdl.Rdl;

namespace UnitTests.Extensions.Documents.Rdl;

/// <summary>
/// The evaluator's rules that the follow-up data cases of the reference measure (tools/reference/reportviewer/README.md,
/// "Values the evaluator guesses"), each test named after its case; they were choices of
/// <see cref="UnmeasuredChoiceTests"/> before the cases measured them. The case theory
/// (<see cref="EvaluationCaseTests"/>) holds the whole cases; these hold each rule on its own.
/// </summary>
public class FollowUpDataCaseTests
{
    private static readonly RdlDataSet D = new("D", ["Date", "Dec", "I32", "I64", "Price", "Txt"], [[new DateTime(2026, 3, 15, 14, 30, 5), decimal.MaxValue, 7, 7L, 2m, "x"]]);

    private static string Print(string value, string after = "")
    {
        var text = Report(Textbox(value.Replace("&", "&amp;", StringComparison.Ordinal)), DataSets(DataSet("D", "Date", "Dec", "I32", "I64", "Price", "Txt")) + after);
        return ReferenceData.Printing(EvaluationTests.Evaluated(text, new RdlData { DataSets = [D] })).Select(box => box.Text).Single();
    }

    [Theory]
    [InlineData("=First(Fields!Date.Value) = \"3/15/2026 2:30:05 PM\"", "", "True")]
    [InlineData("=First(Fields!Date.Value) = \"15-3-2026 14:30:05\"", "", "#Error")]
    [InlineData("=First(Fields!Date.Value) = \"15-3-2026 14:30:05\"", "<Language>nl-NL</Language>", "True")]
    [InlineData("=First(Fields!Date.Value) = \"2026-03-15 14:30:05\"", "<Language>nl-NL</Language>", "True")]
    [InlineData("=First(Fields!Date.Value) = Nothing", "", "False")]
    [InlineData("=Nothing = First(Fields!Date.Value)", "", "False")]
    [InlineData("=Nothing = False", "", "True")]
    [InlineData("=Nothing = True", "", "False")]
    [InlineData("=First(Fields!Date.Value) + \"x\"", "", "3/15/2026 2:30:05 PMx")]
    [InlineData("=\"x\" + First(Fields!Date.Value)", "<Language>nl-NL</Language>", "x15-3-2026 14:30:05")]
    [InlineData("=First(Fields!Dec.Value) / ((First(Fields!Price.Value) - 1) / 2)", "", "1.584563E+29")]
    [InlineData("=First(Fields!Dec.Value) / ((First(Fields!Price.Value) - 1) / 10) & \"|\"", "<Language>nl-NL</Language>", "7,922816E+29|")]
    [InlineData("=\"\t12\" + 7", "", "19")]
    [InlineData("=\"12\t\" + 7", "", "19")]
    [InlineData("=\"$ 5\" + 7", "", "12")]
    [InlineData("=\"€ 5\" + 7", "", "#Error")]
    [InlineData("=\"€ 5\" + 7", "<Language>nl-NL</Language>", "12")]
    [InlineData("=\"$ 5\" + 7", "<Language>nl-NL</Language>", "#Error")]
    [InlineData("=\"&h1F\" + 7", "", "38")]
    [InlineData("=\"&H7FFFFFFF\" + 7", "", "2147483654")]
    [InlineData("=\"&H80000000\" + 7", "", "2147483655")]
    [InlineData("=\"&HFFFFFFFF\" + 7", "", "4294967302")]
    [InlineData("=\"&H100000000\" + 7", "", "4294967303")]
    public void Data_guessed_values_operators(string value, string after, string expected) =>
        Print(value, after).Should().Be(expected);

    [Fact]
    public void Data_guessed_values_a_date_against_a_string_that_is_no_date_names_the_string()
    {
        var evaluation = EvaluationTests.Evaluate(Report(Textbox("=First(Fields!Date.Value) = \"15-3-2026 14:30:05\""), DataSets(DataSet("D", "Date", "Dec", "I32", "I64", "Price", "Txt"))), new RdlData { DataSets = [D] });
        evaluation.Warnings.Single().Message.Should().EndWith("Conversion from string \"15-3-2026 14:30:05\" to type 'Date' is not valid.");
    }

    [Fact]
    public void Data_guessed_values_sum_of_int64_values_and_of_int32_and_int64_values_together_is_a_double()
    {
        var text = Report(Textbox("=Sum(Fields!M.Value)"), DataSets(DataSet("M", "M")));
        RdlValue Sum(params RdlValue[] values) =>
            ((RdlEvaluatedTextbox)EvaluationTests.Evaluated(text, new RdlData { DataSets = [new RdlDataSet("M", ["M"], [.. values.Select(value => (Ave.Extensions.Documents.Core.ValueList<RdlValue>)[value])])] }).Body[0]).Runs[0].Value;
        Sum(3037000500L, 1L).Kind.Should().Be(RdlValueKind.Double);
        Sum(1, 3037000500L, 2, 1L).Kind.Should().Be(RdlValueKind.Double);
        RdlText.Default(Sum(3037000500L, 1L), RdlLanguage.EnUs).Should().Be("3037000501");
    }

    [Fact]
    public void Data_guessed_values_group_keys_int32_int64_and_double_1_are_one_group()
    {
        var group = "<Group Name=\"G\"><GroupExpressions><GroupExpression>=Fields!K.Value</GroupExpression></GroupExpressions></Group>";
        var tablix = $"<Tablix Name=\"T\"><TablixBody><TablixColumns><TablixColumn><Width>1in</Width></TablixColumn></TablixColumns><TablixRows><TablixRow><Height>1in</Height><TablixCells><TablixCell><CellContents><Textbox Name=\"C\"><Paragraphs><Paragraph><TextRuns><TextRun><Value>=CountRows()</Value></TextRun></TextRuns></Paragraph></Paragraphs></Textbox></CellContents></TablixCell></TablixCells></TablixRow></TablixRows></TablixBody><TablixColumnHierarchy><TablixMembers><TablixMember /></TablixMembers></TablixColumnHierarchy><TablixRowHierarchy><TablixMembers><TablixMember>{group}</TablixMember></TablixMembers></TablixRowHierarchy><DataSetName>K</DataSetName></Tablix>";
        var data = new RdlData { DataSets = [new RdlDataSet("K", ["K"], [[1], [1L], [1.0], [1]])] };
        ReferenceData.Printing(EvaluationTests.Evaluated(Report(tablix, DataSets(DataSet("K", "K"))), data)).Select(box => box.Text).Should().Equal("4");
    }

    [Theory]
    [InlineData("I", "L", null, "1")]
    [InlineData("L", "I", null, "1")]
    [InlineData("I", "Dbl", null, "1")]
    [InlineData("Dbl", "I", null, "1")]
    [InlineData("I", "Dec", null, "1")]
    [InlineData("Dec", "I", null, "1.0")]
    [InlineData("L", "Dec", null, "1")]
    [InlineData("Dec", "L", null, "1.0")]
    [InlineData("L", "Dbl", "System.Double and System.Int64", null)]
    [InlineData("Dbl", "L", "System.Int64 and System.Double", null)]
    [InlineData("Dbl", "Dec", "System.Decimal and System.Double", null)]
    [InlineData("Dec", "Dbl", "System.Double and System.Decimal", null)]
    public void Data_group_key_keys_of_two_number_types_group_or_refuse(string first, string second, string? refused, string? key)
    {
        RdlValue One(string field) => field switch { "I" => 1, "L" => 1L, "Dbl" => 1.0, _ => 1.0m };
        var group = "<Group Name=\"G\"><GroupExpressions><GroupExpression>=Fields!K.Value</GroupExpression></GroupExpressions></Group>";
        var tablix = $"<Tablix Name=\"T\"><TablixBody><TablixColumns><TablixColumn><Width>1in</Width></TablixColumn></TablixColumns><TablixRows><TablixRow><Height>1in</Height><TablixCells><TablixCell><CellContents><Textbox Name=\"C\"><Paragraphs><Paragraph><TextRuns><TextRun><Value>=Fields!K.Value &amp; \"|\" &amp; CountRows()</Value></TextRun></TextRuns></Paragraph></Paragraphs></Textbox></CellContents></TablixCell></TablixCells></TablixRow></TablixRows></TablixBody><TablixColumnHierarchy><TablixMembers><TablixMember /></TablixMembers></TablixColumnHierarchy><TablixRowHierarchy><TablixMembers><TablixMember>{group}</TablixMember></TablixMembers></TablixRowHierarchy><DataSetName>K</DataSetName></Tablix>";
        var data = new RdlData { DataSets = [new RdlDataSet("K", ["K"], [[One(first)], [One(second)]])] };
        var evaluation = EvaluationTests.Evaluate(Report(tablix, DataSets(DataSet("K", "K"))), data);
        if (refused is not null)
        {
            var problem = evaluation.Result.Error.Parts().Single();
            problem.Code.Should().Be(RdlErrorCodes.Invalid.Expression);
            problem.Message.Should().Contain(refused);
        }
        else
        {
            ReferenceData.Printing(evaluation.Result.Value).Select(box => box.Text).Should().Equal(key + "|2");
        }
    }

    /// <summary>A double equal to an Int64 or a Decimal of 16 or 17 digits meets it and is refused, as the 1s are: the key
    /// is the double's exact value, not its first 15 digits.</summary>
    [Theory]
    [InlineData(1234567890123456L, false)]
    [InlineData(1234567890123456L, true)]
    [InlineData(9007199254740992L, false)]
    [InlineData(9007199254740992L, true)]
    [InlineData(12345678901234568L, false)]
    public void Data_group_key_a_double_of_16_or_17_digits_meets_its_int64_or_decimal(long whole, bool asDecimal)
    {
        var group = "<Group Name=\"G\"><GroupExpressions><GroupExpression>=Fields!K.Value</GroupExpression></GroupExpressions></Group>";
        var tablix = $"<Tablix Name=\"T\"><TablixBody><TablixColumns><TablixColumn><Width>1in</Width></TablixColumn></TablixColumns><TablixRows><TablixRow><Height>1in</Height><TablixCells><TablixCell><CellContents><Textbox Name=\"C\"><Paragraphs><Paragraph><TextRuns><TextRun><Value>=CountRows()</Value></TextRun></TextRuns></Paragraph></Paragraphs></Textbox></CellContents></TablixCell></TablixCells></TablixRow></TablixRows></TablixBody><TablixColumnHierarchy><TablixMembers><TablixMember /></TablixMembers></TablixColumnHierarchy><TablixRowHierarchy><TablixMembers><TablixMember>{group}</TablixMember></TablixMembers></TablixRowHierarchy><DataSetName>K</DataSetName></Tablix>";
        RdlValue first = asDecimal ? (decimal)whole : whole;
        var data = new RdlData { DataSets = [new RdlDataSet("K", ["K"], [[first], [(double)whole]])] };
        EvaluationTests.Evaluate(Report(tablix, DataSets(DataSet("K", "K"))), data).Result.Error.Parts().Single().Code.Should().Be(RdlErrorCodes.Invalid.Expression);
    }

    [Theory]
    [InlineData("=(CountRows() = 6)", false)]
    [InlineData("=(CountRows() = 3)", true)]
    public void Data_guessed_values_count_rows_in_a_tables_hidden_counts_the_rows_after_its_filter(string hidden, bool hides)
    {
        var filter = "<Filters><Filter><FilterExpression>=Fields!Kind.Value</FilterExpression><Operator>Equal</Operator><FilterValues><FilterValue>b</FilterValue></FilterValues></Filter></Filters>";
        var tablix = $"<Tablix Name=\"T\"><TablixBody><TablixColumns><TablixColumn><Width>1in</Width></TablixColumn></TablixColumns><TablixRows><TablixRow><Height>1in</Height><TablixCells><TablixCell><CellContents><Textbox Name=\"C\"><Paragraphs><Paragraph><TextRuns><TextRun><Value>=Fields!Kind.Value</Value></TextRun></TextRuns></Paragraph></Paragraphs></Textbox></CellContents></TablixCell></TablixCells></TablixRow></TablixRows></TablixBody><TablixColumnHierarchy><TablixMembers><TablixMember /></TablixMembers></TablixColumnHierarchy><TablixRowHierarchy><TablixMembers><TablixMember><Group Name=\"Details\" /></TablixMember></TablixMembers></TablixRowHierarchy><DataSetName>L</DataSetName>{filter}<Visibility><Hidden>{hidden}</Hidden></Visibility></Tablix>";
        var data = new RdlData { DataSets = [new RdlDataSet("L", ["Kind"], [["b"], ["a"], ["B"], [RdlValue.Null], ["a"], ["b"]])] };
        EvaluationTests.Evaluated(Report(tablix, DataSets(DataSet("L", "Kind"))), data).Body[0].Hiding.Should().Be(hides ? RdlHiding.Expression : RdlHiding.Shown);
    }

    [Theory]
    [InlineData("=Nothing", false)]
    [InlineData("=\"\"", true)]
    [InlineData("=\"Transparent\"", true)]
    public void Data_guessed_values_backgrounds(string value, bool warns)
    {
        var text = Report(Textbox("x", $"<Style><BackgroundColor>{value}</BackgroundColor></Style>"));
        var evaluation = EvaluationTests.Evaluate(text, new RdlData());
        evaluation.Result.Value.Body[0].Background.Should().BeNull();
        evaluation.Warnings.Select(warning => warning.Kind).Should().Equal(warns ? [RdlWarningKind.InvalidColor] : []);
    }

    [Theory]
    [InlineData("<Hidden>true</Hidden>")]
    [InlineData("<Hidden>=True</Hidden>")]
    public void Data_guessed_values_a_failing_expression_in_a_hidden_textbox_gives_no_warning(string hidden)
    {
        var evaluation = EvaluationTests.Evaluate(Report(Textbox("=\"abc\" + 7", $"<Visibility>{hidden}</Visibility>")), new RdlData());
        evaluation.Result.IsSuccess.Should().BeTrue();
        evaluation.Warnings.Should().BeEmpty();
    }

    [Fact]
    public void Data_background_transparent_the_constant_transparent_is_refused()
    {
        var text = Report(Styled("<BackgroundColor>Transparent</BackgroundColor>"));
        Problem(text).ShouldBe(RdlErrorCodes.Invalid.Value, At(text, "Transparent</"), "Transparent");
    }

    private const string StringParameter = "<ReportParameters><ReportParameter Name=\"S\"><DataType>String</DataType>{0}</ReportParameter></ReportParameters>";

    [Theory]
    [InlineData("", null, true)]
    [InlineData("<Nullable>true</Nullable>", null, false)]
    [InlineData("<AllowBlank>true</AllowBlank>", null, true)]
    public void Data_parameter_not_nullable_null_is_refused(string flags, string? value, bool refused)
    {
        var evaluation = EvaluationTests.Evaluate(Report(Textbox("=Parameters!S.Value &amp; \"|\""), string.Format(CultureInfo.InvariantCulture, StringParameter, flags)), new RdlData { Parameters = [new RdlParameter("S", value)] });
        if (refused)
        {
            var problem = evaluation.Result.Error.Parts().Single();
            problem.Code.Should().Be(RdlErrorCodes.Data.Parameter);
            ValueOf(problem).Should().Be("S");
        }
        else
        {
            ReferenceData.Printing(evaluation.Result.Value).Single().Text.Should().Be("|");
        }
    }

    [Theory]
    [InlineData("", true)]
    [InlineData("<AllowBlank>true</AllowBlank>", false)]
    [InlineData("<Nullable>true</Nullable>", true)]
    public void Data_parameter_not_blank_empty_is_refused(string flags, bool refused)
    {
        var evaluation = EvaluationTests.Evaluate(Report(Textbox("=Parameters!S.Value &amp; \"|\""), string.Format(CultureInfo.InvariantCulture, StringParameter, flags)), new RdlData { Parameters = [new RdlParameter("S", string.Empty)] });
        if (refused)
        {
            evaluation.Result.Error.Parts().Single().Code.Should().Be(RdlErrorCodes.Data.Parameter);
        }
        else
        {
            ReferenceData.Printing(evaluation.Result.Value).Single().Text.Should().Be("|");
        }
    }

    [Theory]
    [InlineData(" 12 ", "13")]
    [InlineData(" -3 ", "-2")]
    public void Data_parameter_integer_spaces_is_the_number(string given, string expected)
    {
        var text = Report(Textbox("=Parameters!P.Value + 1"), "<ReportParameters><ReportParameter Name=\"P\"><DataType>Integer</DataType></ReportParameter></ReportParameters>");
        ReferenceData.Printing(EvaluationTests.Evaluated(text, new RdlData { Parameters = [new RdlParameter("P", given)] })).Single().Text.Should().Be(expected);
    }

    [Fact]
    public void Data_filter_decimal_integer_compares_by_value()
    {
        var filter = "<Filters><Filter><FilterExpression>=Fields!Price.Value</FilterExpression><Operator>Equal</Operator><FilterValues><FilterValue>=Parameters!P.Value</FilterValue></FilterValues></Filter></Filters>";
        var tablix = $"<Tablix Name=\"T\"><TablixBody><TablixColumns><TablixColumn><Width>1in</Width></TablixColumn></TablixColumns><TablixRows><TablixRow><Height>1in</Height><TablixCells><TablixCell><CellContents><Textbox Name=\"C\"><Paragraphs><Paragraph><TextRuns><TextRun><Value>=CountRows() &amp; \"|\" &amp; Sum(Fields!Price.Value)</Value></TextRun></TextRuns></Paragraph></Paragraphs></Textbox></CellContents></TablixCell></TablixCells></TablixRow></TablixRows></TablixBody><TablixColumnHierarchy><TablixMembers><TablixMember /></TablixMembers></TablixColumnHierarchy><TablixRowHierarchy><TablixMembers><TablixMember /></TablixMembers></TablixRowHierarchy><DataSetName>D</DataSetName>{filter}</Tablix>";
        var text = Report(tablix, DataSets(DataSet("D", "Price")) + "<ReportParameters><ReportParameter Name=\"P\"><DataType>Integer</DataType></ReportParameter></ReportParameters>");
        var data = new RdlData { DataSets = [new RdlDataSet("D", ["Price"], [[3m], [3.0m], [3.5m], [4m]])], Parameters = [new RdlParameter("P", "3")] };
        ReferenceData.Printing(EvaluationTests.Evaluated(text, data)).Single().Text.Should().Be("2|6.0");
    }
}
