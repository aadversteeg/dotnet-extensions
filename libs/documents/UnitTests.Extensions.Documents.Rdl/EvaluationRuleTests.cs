using Ave.Extensions.Documents.Core;
using Ave.Extensions.Documents.Rdl;
using Ave.Extensions.Documents.Rdl.Evaluation;
using Ave.Extensions.ErrorPaths;
using static UnitTests.Extensions.Documents.Rdl.Rdl;

namespace UnitTests.Extensions.Documents.Rdl;

/// <summary>The evaluator's rules on data, scopes, tables, visibility, colours and failures.</summary>
public class EvaluationRuleTests
{
    // Lines: Kind, Qty (Int32), Price (Decimal), Weight (Double), in data order b a B null a b.
    private static readonly string[] LineFields = ["Kind", "Qty", "Price", "Weight"];

    private static RdlDataSet Lines(params (string? Kind, int? Qty, decimal? Price, double? Weight)[] rows) =>
        new("Lines", [.. LineFields], [.. rows.Select(row => (ValueList<RdlValue>)[row.Kind, row.Qty is { } q ? q : RdlValue.Null, row.Price is { } p ? p : RdlValue.Null, row.Weight is { } w ? w : RdlValue.Null])]);

    private static readonly RdlDataSet Six = Lines(("b", 2, 1.50m, 0.25), ("a", 3, 2.25m, 0.5), ("B", 1, 10m, 1.25), (null, 4, null, null), ("a", 5, 1m, 2), ("b", 6, 0.10m, 0.5));

    private static RdlData With(RdlDataSet dataSet, params RdlParameter[] parameters) => new() { DataSets = [dataSet], Parameters = [.. parameters] };

    private static readonly string LinesDataSet = DataSets(DataSet("Lines", LineFields));

    private static string Cell(string value, string name, string extra = "") =>
        $"<TablixCell><CellContents><Textbox Name=\"{name}\"><Paragraphs><Paragraph><TextRuns><TextRun><Value>{value.Replace("&", "&amp;", StringComparison.Ordinal)}</Value></TextRun></TextRuns></Paragraph></Paragraphs>{extra}</Textbox></CellContents></TablixCell>";

    private static string Row(params string[] cells) => $"<TablixRow><Height>0.25in</Height><TablixCells>{string.Concat(cells)}</TablixCells></TablixRow>";

    private static string Tablix(string rows, string rowMembers, string extra = "", string name = "Table") =>
        $"""
              <Tablix Name="{name}">
                <TablixBody>
                  <TablixColumns><TablixColumn><Width>1in</Width></TablixColumn></TablixColumns>
                  <TablixRows>{rows}</TablixRows>
                </TablixBody>
                <TablixColumnHierarchy><TablixMembers><TablixMember /></TablixMembers></TablixColumnHierarchy>
                <TablixRowHierarchy><TablixMembers>{rowMembers}</TablixMembers></TablixRowHierarchy>
                <DataSetName>Lines</DataSetName>
                {extra}
              </Tablix>
        """;

    private static string Group(string expression, string members, string visibility = "") =>
        $"<TablixMember><Group Name=\"ByKind\"><GroupExpressions><GroupExpression>{expression}</GroupExpression></GroupExpressions></Group>{visibility}<TablixMembers>{members}</TablixMembers></TablixMember>";

    private static string Box(string value, string extra = "", string name = "Box") => Textbox(value.Replace("&", "&amp;", StringComparison.Ordinal), extra, name);

    private const string Static = "<TablixMember />";
    private const string Detail = "<TablixMember><Group Name=\"Details\" /></TablixMember>";

    private static string Hidden(string value) => $"<Visibility><Hidden>{value.Replace("&", "&amp;", StringComparison.Ordinal)}</Hidden></Visibility>";

    private static List<string> Texts(RdlEvaluatedReport report) => [.. ReferenceData.Printing(report).Select(box => box.Text)];

    private static RdlEvaluatedReport Evaluated(string text, RdlData data) => EvaluationTests.Evaluated(text, data);

    private static List<Error> Problems(string text, RdlData data)
    {
        var evaluation = EvaluationTests.Evaluate(text, data);
        evaluation.Result.IsFailure.Should().BeTrue();
        return [.. evaluation.Result.Error.Parts()];
    }

    // ---- The data check -------------------------------------------------------------------------------------------

    [Fact]
    public void Every_problem_of_the_data_comes_back_together()
    {
        var text = Report(Box("=Sum(Fields!Qty.Value, \"Lines\") & Parameters!Count.Value & Parameters!Name.Value"), DataSets(DataSet("Lines", LineFields), DataSet("Other", "X")) +
            "<ReportParameters><ReportParameter Name=\"Count\"><DataType>Integer</DataType></ReportParameter><ReportParameter Name=\"Name\"><DataType>String</DataType></ReportParameter></ReportParameters>");
        var bad = new RdlDataSet("Other", ["X", "X"], [[1, 2], [1]]);
        var data = new RdlData { DataSets = [bad], Parameters = [new RdlParameter("Count", "1.5"), new RdlParameter("Undeclared", "x")] };
        var problems = Problems(text, data);
        problems.Select(problem => problem.Code).Should().BeEquivalentTo([
            RdlErrorCodes.Data.DataSet, RdlErrorCodes.Data.Field, RdlErrorCodes.Data.Row, RdlErrorCodes.Data.Parameter, RdlErrorCodes.Data.Parameter, RdlErrorCodes.Data.Parameter]);
        problems.Select(ValueOf).Should().Contain(["Lines", "X", "Other", "Undeclared", "1.5", "Name"]);
        problems.Should().OnlyContain(problem => problem.Message.EndsWith('.') && (string)problem.Metadata![ErrorMetadataKeys.SourceFile]! == "test.rdlc");
    }

    [Theory]
    [InlineData("=IIf(Sum(Fields!X.Value, \"Other\") = 0, 1, 2)")]
    [InlineData("=IIf(True, Sum(Fields!X.Value, \"Other\"), 2)")]
    [InlineData("=IIf(True, 1, CountRows(\"Other\"))")]
    public void A_dataset_an_IIf_uses_must_be_given(string value)
    {
        var text = Report(Box(value), DataSets(DataSet("Lines", LineFields), DataSet("Other", "X")));
        Problems(text, With(Six)).Select(problem => (problem.Code, ValueOf(problem))).Should().Equal((RdlErrorCodes.Data.DataSet, "Other"));
    }

    [Theory]
    [InlineData("=IIf(2147483647 + 1 = 0, 1, 2)")]
    [InlineData("=IIf(True, 2147483647 + 1, 2)")]
    [InlineData("=IIf(True, 1, 2147483647 + 1)")]
    public void A_constant_past_its_range_inside_IIf_is_refused(string value)
    {
        var evaluation = EvaluationTests.Evaluate(Report(Textbox(value)), new RdlData());
        evaluation.Result.Error.Parts().Single().Code.Should().Be(RdlErrorCodes.Invalid.Expression);
        ValueOf(evaluation.Result.Error.Parts().Single()).Should().Be("Integer");
    }

    [Fact]
    public void A_dataset_the_report_does_not_use_need_not_be_given()
    {
        var text = Report(Box("=Sum(Fields!Qty.Value, \"Lines\")"), DataSets(DataSet("Lines", LineFields), DataSet("Unused", "X")));
        Texts(Evaluated(text, With(Six))).Should().Equal("21");
    }

    [Fact]
    public void A_missing_field_is_null_with_a_warning_and_an_extra_column_is_ignored()
    {
        var text = Report(Box("=First(Fields!Missing.Value) & \"|\" & First(Fields!Qty.Value)"), DataSets(DataSet("Lines", "Qty", "Missing")));
        var evaluation = EvaluationTests.Evaluate(text, new RdlData { DataSets = [new RdlDataSet("Lines", ["Qty", "Extra"], [[2, "x"]])] });
        Texts(evaluation.Result.Value).Should().Equal("|2");
        evaluation.Warnings.Should().ContainSingle().Which.Should().Match<RdlWarning>(warning => warning.Kind == RdlWarningKind.MissingField && warning.ItemName == "Lines");
    }

    [Fact]
    public void A_field_reads_its_data_field()
    {
        var text = Report(Box("=First(Fields!Amount.Value)"), "<DataSets><DataSet Name=\"Lines\"><Fields><Field Name=\"Amount\"><DataField>Qty</DataField></Field></Fields></DataSet></DataSets>");
        Texts(Evaluated(text, With(Six))).Should().Equal("2");
    }

    [Theory]
    [InlineData("12", "24|givengiven|2.4")]
    public void Parameters_are_typed(string count, string expected)
    {
        var text = Report(Box("=(Parameters!Count.Value + Parameters!Count.Value) & \"|\" & (Parameters!Name.Value + Parameters!Name.Value) & \"|\" & Parameters!Count.Value / 5"), "<ReportParameters><ReportParameter Name=\"Count\"><DataType>Integer</DataType></ReportParameter><ReportParameter Name=\"Name\"><DataType>String</DataType></ReportParameter></ReportParameters>");
        Texts(Evaluated(text, new RdlData { Parameters = [new RdlParameter("Count", count), new RdlParameter("Name", "given")] })).Should().Equal(expected);
    }

    [Theory]
    [InlineData("<DefaultValue><Values><Value>7</Value></Values></DefaultValue>", "[7]|False")]
    [InlineData("<DefaultValue><Values><Value xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\" xsi:nil=\"true\" /></Values></DefaultValue>", "[]|True")]
    public void A_parameter_not_given_takes_its_default(string defaultValue, string expected)
    {
        var text = Report(Box("=\"[\" & Parameters!P.Value & \"]|\" & (Parameters!P.Value = 0)"), $"<ReportParameters><ReportParameter Name=\"P\"><DataType>Integer</DataType><Nullable>true</Nullable>{defaultValue}</ReportParameter></ReportParameters>");
        Texts(Evaluated(text, new RdlData())).Should().Equal(expected);
    }

    [Theory]
    [InlineData("2147483648")]
    [InlineData("")]
    [InlineData("1e3")]
    public void An_integer_parameter_that_is_no_whole_number_of_32_bits_is_refused(string value)
    {
        var text = Report(Box("=Parameters!P.Value"), "<ReportParameters><ReportParameter Name=\"P\"><DataType>Integer</DataType></ReportParameter></ReportParameters>");
        Problems(text, new RdlData { Parameters = [new RdlParameter("P", value)] }).Should().ContainSingle().Which.Code.Should().Be(RdlErrorCodes.Data.Parameter);
    }

    [Fact]
    public void Null_names_and_a_dataset_given_twice_are_data_errors()
    {
        var text = Report(Box("=Sum(Fields!Qty.Value)"), LinesDataSet);
        var data = new RdlData
        {
            DataSets = [Six, Six, new RdlDataSet(null!, ["X"], []), null!, new RdlDataSet("Lines2", [null!], [])],
            Parameters = [new RdlParameter(null!, "x"), null!],
        };
        Problems(text, data).Select(problem => problem.Code).Should().BeEquivalentTo([
            RdlErrorCodes.Data.DataSet, RdlErrorCodes.Data.DataSet, RdlErrorCodes.Data.DataSet, RdlErrorCodes.Data.Parameter, RdlErrorCodes.Data.Parameter]);
        var columns = Report(Box("=Sum(Fields!Qty.Value)"), DataSets(DataSet("Lines", "Qty")));
        Problems(columns, new RdlData { DataSets = [new RdlDataSet("Lines", [null!], [[1]])] }).Should().ContainSingle().Which.Code.Should().Be(RdlErrorCodes.Data.Field);
    }

    // ---- Constants -----------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("=2147483647 + 1", "+", "Integer")]
    [InlineData("=1 - 2147483647 - 3", "- 3", "Integer")]
    [InlineData("=Not (65536 * 65536)", "*", "Integer")]
    public void A_constant_past_its_range_is_refused_at_its_operator(string value, string marker, string type)
    {
        var text = Report(Box(value));
        var problem = Problems(text, new RdlData()).Should().ContainSingle().Subject;
        problem.ShouldBe(RdlErrorCodes.Invalid.Expression, At(text, marker, value[..2]), type);
    }

    [Theory]
    [InlineData("=2147483647 / 1 + 1", "2147483648")]
    [InlineData("=2147483647 + 0", "2147483647")]
    [InlineData("=2147483648 + 1", "2147483649")]
    public void Constants_in_range_print(string value, string expected) =>
        Texts(Evaluated(Report(Box(value)), new RdlData())).Should().Equal(expected);

    // ---- Aggregates, scopes, groups, filters ----------------------------------------------------------------------

    [Fact]
    public void Body_fields_and_aggregates_read_the_only_dataset()
    {
        var text = Report(Box("=Fields!Kind.Value & Sum(Fields!Qty.Value) & \"|\" & CountRows() & \"|\" & Sum(Fields!Price.Value) & \"|\" & Sum(Fields!Weight.Value)"), LinesDataSet);
        Texts(Evaluated(text, With(Six))).Should().Equal("b21|6|14.85|4.5");
    }

    [Fact]
    public void Aggregates_of_no_rows_and_of_nulls()
    {
        var text = Report(Box("=Sum(Fields!Qty.Value) & \"|\" & First(Fields!Kind.Value) & \"|\" & CountRows() & \"|\" & Fields!Kind.Value"), LinesDataSet);
        Texts(Evaluated(text, With(Lines()))).Should().Equal("||0|");
        Texts(Evaluated(text, With(Lines((null, null, null, null), (null, null, null, null))))).Should().Equal("||2|");
    }

    [Fact]
    public void Sum_widens_past_the_int32_range()
    {
        var text = Report(Box("=Sum(Fields!Qty.Value) & \"|\" & Sum(Fields!Qty.Value) / 7"), LinesDataSet);
        Texts(Evaluated(text, With(Lines(("a", int.MaxValue, null, null), ("b", int.MaxValue, null, null))))).Should().Equal("4294967294|613566756.285714");
    }

    [Theory]
    [InlineData("=Sum(Fields!Kind.Value)", "Aggregate")]
    [InlineData("=Sum(Fields!Qty.Value * Fields!Price.Value)", "Aggregate")]
    [InlineData("=Sum(Fields!Kind.Value * 2)", "Expression")]
    public void A_failing_aggregate_prints_error_with_one_warning(string value, string kindName)
    {
        var kind = Enum.Parse<RdlWarningKind>(kindName);
        var text = Report(Tablix(Row(Cell(value, "C")), Static), LinesDataSet);
        var evaluation = EvaluationTests.Evaluate(text, With(Lines(("b", 2, 1.50m, 0.25), ("a", 3, null, 0.5), ("c", 1, 2m, 1))));
        Texts(evaluation.Result.Value).Should().Contain("#Error");
        evaluation.Warnings.Should().ContainSingle().Which.Should().Match<RdlWarning>(warning => warning.Kind == kind && warning.ItemName == "C");
    }

    [Fact]
    public void Sum_of_int_and_double_products_with_a_null_adds()
    {
        var text = Report(Box("=Sum(Fields!Qty.Value * Fields!Weight.Value)"), LinesDataSet);
        Texts(Evaluated(text, With(Six))).Should().Equal("16.25");
    }

    [Fact]
    public void Header_detail_and_footer_rows()
    {
        var rows = Row(Cell("=Sum(Fields!Qty.Value) & \"/\" & CountRows()", "H")) + Row(Cell("=Fields!Kind.Value & Sum(Fields!Qty.Value) & CountRows()", "D")) + Row(Cell("=Sum(Fields!Qty.Value, \"Lines\")", "F"));
        var text = Report(Tablix(rows, Static + Detail + Static), LinesDataSet);
        Texts(Evaluated(text, With(Lines(("b", 2, null, null), ("a", 3, null, null))))).Should().Equal("5/2", "b21", "a31", "5");
        var empty = Evaluated(text, With(Lines()));
        ((RdlEvaluatedTablix)empty.Body[0]).Rows.Should().HaveCount(2);
        Texts(empty).Should().Equal("/0", string.Empty);
    }

    [Fact]
    public void Groups_in_order_of_first_appearance_with_keys_compared_as_the_reference_does()
    {
        var members = Group("=Fields!Kind.Value", Static + Static);
        var rows = Row(Cell("=First(Fields!Kind.Value) & \"=\" & Sum(Fields!Qty.Value)", "G")) + Row(Cell("=Fields!Qty.Value & \"/\" & CountRows() & \"/\" & Sum(Fields!Qty.Value, \"Lines\")", "H"));
        var text = Report(Tablix(rows, members), LinesDataSet);
        Texts(Evaluated(text, With(Six))).Should().Equal("b=9", "2/3/21", "a=8", "3/2/21", "=4", "4/1/21");
    }

    [Fact]
    public void Decimal_keys_group_by_value()
    {
        var text = Report(Tablix(Row(Cell("=First(Fields!Price.Value) & \"=\" & CountRows()", "G")), Group("=Fields!Price.Value", Static)), LinesDataSet);
        Texts(Evaluated(text, With(Lines(("a", 1, 1m, null), ("b", 1, 1.0m, null), ("c", 1, 2.00m, null), ("d", 1, 2m, null))))).Should().Equal("1=2", "2.00=2");
    }

    [Fact]
    public void A_group_row_is_hidden_per_group_and_a_static_row_by_constant_or_expression()
    {
        var members = Group("=Fields!Kind.Value", "<TablixMember>" + Hidden("=Sum(Fields!Qty.Value) = 8") + "</TablixMember>") + "<TablixMember>" + Hidden("true") + "</TablixMember>" + "<TablixMember>" + Hidden("=True") + "</TablixMember>" + Static;
        var rows = Row(Cell("=First(Fields!Kind.Value)", "G")) + Row(Cell("constant", "C")) + Row(Cell("expression", "E")) + Row(Cell("shown", "S"));
        var report = Evaluated(Report(Tablix(rows, members), LinesDataSet), With(Six));
        Texts(report).Should().Equal("b", string.Empty, "shown");
        ((RdlEvaluatedTablix)report.Body[0]).Rows.Select(row => row.Hiding).Should().Equal(RdlHiding.Shown, RdlHiding.Expression, RdlHiding.Shown, RdlHiding.Constant, RdlHiding.Expression, RdlHiding.Shown);
    }

    [Fact]
    public void Hidden_on_the_group_member_itself_is_evaluated_per_group()
    {
        var members = "<TablixMember><Group Name=\"ByKind\"><GroupExpressions><GroupExpression>=Fields!Kind.Value</GroupExpression></GroupExpressions></Group>" + Hidden("=Sum(Fields!Qty.Value) = 8") + "</TablixMember>";
        var report = Evaluated(Report(Tablix(Row(Cell("=First(Fields!Kind.Value) & Sum(Fields!Qty.Value)", "G")), members), LinesDataSet), With(Six));
        Texts(report).Should().Equal("b9", "4");
        ((RdlEvaluatedTablix)report.Body[0]).Rows.Select(row => row.Hiding).Should().Equal(RdlHiding.Shown, RdlHiding.Expression, RdlHiding.Shown);
    }

    [Fact]
    public void A_table_hidden_by_count_rows_takes_its_own_rows_after_its_filter()
    {
        var filter = "<Filters><Filter><FilterExpression>=Fields!Kind.Value</FilterExpression><Operator>Equal</Operator><FilterValues><FilterValue>zzz</FilterValue></FilterValues></Filter></Filters>";
        var text = Report(Tablix(Row(Cell("x", "C")), Static, Hidden("=(CountRows() = 0)") + filter) + Tablix(Row(Cell("y", "D")), Static, Hidden("=(CountRows() = 0)"), "Other"), LinesDataSet);
        var report = Evaluated(text, With(Six));
        report.Body.Select(item => item.Hiding).Should().Equal(RdlHiding.Expression, RdlHiding.Shown);
        Texts(report).Should().Equal("y");
    }

    [Fact]
    public void Filters_compare_strings_without_case_numbers_across_types_and_null_with_null()
    {
        string Filter(string expression, string value) => $"<Filters><Filter><FilterExpression>{expression}</FilterExpression><Operator>Equal</Operator><FilterValues><FilterValue>{value}</FilterValue></FilterValues></Filter></Filters>";
        var items = Tablix(Row(Cell("=CountRows() & Sum(Fields!Qty.Value, \"Lines\")", "A")), Static, Filter("=Fields!Kind.Value", "B"), "T1")
            + Tablix(Row(Cell("=CountRows()", "B")), Static, Filter("=Fields!Qty.Value", "=Parameters!Count.Value"), "T2")
            + Tablix(Row(Cell("=CountRows()", "C")), Static, Filter("=Fields!Kind.Value", "=Nothing"), "T3");
        var text = Report(items, LinesDataSet + "<ReportParameters><ReportParameter Name=\"Count\"><DataType>Integer</DataType></ReportParameter></ReportParameters>");
        Texts(Evaluated(text, With(Six, new RdlParameter("Count", "1")))).Should().Equal("321", "1", "1");
    }

    [Fact]
    public void A_dataset_filter_applies_before_everything()
    {
        var text = Report(Box("=Sum(Fields!Qty.Value, \"Lines\") & \"|\" & CountRows(\"Lines\")"),
            "<DataSets><DataSet Name=\"Lines\"><Fields>" + string.Concat(LineFields.Select(field => $"<Field Name=\"{field}\"><DataField>{field}</DataField></Field>")) + "</Fields><Filters><Filter><FilterExpression>=Fields!Kind.Value</FilterExpression><Operator>Equal</Operator><FilterValues><FilterValue>b</FilterValue></FilterValues></Filter></Filters></DataSet></DataSets>");
        Texts(Evaluated(text, With(Six))).Should().Equal("9|3");
    }

    [Theory]
    [InlineData("=Fields!Qty.Value", "b")]
    [InlineData("=Fields!Qty.Value", "=Parameters!Name.Value")]
    [InlineData("=Fields!Kind.Value", "=1")]
    public void A_filter_comparing_types_that_do_not_compare_fails(string expression, string value)
    {
        var filter = $"<Filters><Filter><FilterExpression>{expression}</FilterExpression><Operator>Equal</Operator><FilterValues><FilterValue>{value}</FilterValue></FilterValues></Filter></Filters>";
        var text = Report(Tablix(Row(Cell("x", "C")), Static, filter), LinesDataSet + "<ReportParameters><ReportParameter Name=\"Name\"><DataType>String</DataType></ReportParameter></ReportParameters>");
        var problem = Problems(text, With(Six, new RdlParameter("Name", "3"))).Should().ContainSingle().Subject;
        problem.ShouldBe(RdlErrorCodes.Invalid.Expression, At(text, expression));
    }

    [Fact]
    public void A_failing_group_expression_fails()
    {
        var text = Report(Tablix(Row(Cell("x", "C")), Group("=Fields!Kind.Value * 2", Static)), LinesDataSet);
        Problems(text, With(Six)).Should().ContainSingle().Which.ShouldBe(RdlErrorCodes.Invalid.Expression, At(text, "=Fields!Kind.Value * 2"));
    }

    // ---- Visibility ----------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("true", "Constant")]
    [InlineData("True", "Constant")]
    [InlineData("false", "Shown")]
    [InlineData("=True", "Expression")]
    [InlineData("=False", "Shown")]
    [InlineData("=Nothing", "Shown")]
    [InlineData("=First(Fields!Kind.Value) = \"b\"", "Expression")]
    [InlineData("=First(Fields!Kind.Value) = \"B\"", "Shown")]
    [InlineData("=First(Fields!Price.Value) * 2 = 3", "Expression")]
    [InlineData("=IIf(True, True, False)", "Expression")]
    [InlineData("=IIf(First(Fields!Qty.Value), Nothing, True)", "Shown")]
    [InlineData("=False Or First(Fields!Qty.Value) = 2", "Expression")]
    public void Hidden_keeps_how_an_item_is_hidden(string hidden, string expectedName)
    {
        var expected = Enum.Parse<RdlHiding>(expectedName);
        var items = Box("=Fields!Qty.Value", Hidden(hidden)) + $"<Rectangle Name=\"R\"><ReportItems>{Box("inner", name: "I")}</ReportItems>{Hidden(hidden)}</Rectangle>";
        var report = Evaluated(Report(items, LinesDataSet), With(Six));
        report.Body.Select(item => item.Hiding).Should().Equal(expected, expected);
        Texts(report).Should().Equal(expected == RdlHiding.Shown ? ["2", "inner"] : []);
        if (expected != RdlHiding.Shown)
        {
            ((RdlEvaluatedTextbox)report.Body[0]).Runs.Should().BeEmpty();
            ((RdlEvaluatedRectangle)report.Body[1]).Items.Should().BeEmpty();
        }
    }

    [Theory]
    [InlineData("=First(Fields!Qty.Value)", "Integer")]
    [InlineData("=\"True\"", "String")]
    [InlineData("=First(Fields!Kind.Value) * 2", "Input string")]
    [InlineData("=IIf(True, 1, 2)", "Integer")]
    [InlineData("=1 Or 2", "Integer")]
    [InlineData("=IIf(True, True, First(Fields!Kind.Value) * 2)", "Input string")]
    public void A_hidden_that_gives_no_boolean_or_fails_ends_the_evaluation(string hidden, string message)
    {
        var text = Report(Box("x", Hidden(hidden)), LinesDataSet);
        var problem = Problems(text, With(Six)).Should().ContainSingle().Subject;
        problem.ShouldBe(RdlErrorCodes.Invalid.Expression, At(text, hidden.Replace("&", "&amp;", StringComparison.Ordinal)));
        problem.Message.Should().Contain("Box").And.Contain(message);
    }

    /// <summary>One comparison, two uses: what a comparison prints as a value is what it does as <c>Hidden</c>
    /// (README of the reference: "a comparison in Hidden and in a value are known to agree").</summary>
    [Theory]
    [InlineData("=First(Fields!Price.Value) * 2 = 3")]
    [InlineData("=First(Fields!Price.Value) * 2 = 4")]
    [InlineData("=First(Fields!Kind.Value) = \"B\"")]
    [InlineData("=First(Fields!Kind.Value) = \"b\"")]
    [InlineData("=First(Fields!Weight.Value) * 4 = 1")]
    [InlineData("=First(Fields!Qty.Value) = \"2\"")]
    [InlineData("=First(Fields!Qty.Value) = Nothing")]
    [InlineData("=Nothing = 0")]
    [InlineData("=IIf(First(Fields!Qty.Value) = 2, True, False)")]
    [InlineData("=First(Fields!Qty.Value) = 3 Or First(Fields!Kind.Value) = \"b\"")]
    [InlineData("=First(Fields!Qty.Value) = 3 Or First(Fields!Kind.Value) = \"a\"")]
    public void A_comparison_hides_as_it_prints(string expression)
    {
        var report = Evaluated(Report(Box(expression, name: "Value") + Box("x", Hidden(expression), "Hidden"), LinesDataSet), With(Six));
        var printed = ((RdlEvaluatedTextbox)report.Body[0]).Text;
        printed.Should().BeOneOf("True", "False");
        report.Body[1].Hiding.Should().Be(printed == "True" ? RdlHiding.Expression : RdlHiding.Shown);
    }

    [Fact]
    public void A_hidden_column_hides_its_cells_not_measured()
    {
        var text = Report(
            """
            <Tablix Name="T">
              <TablixBody>
                <TablixColumns><TablixColumn><Width>1in</Width></TablixColumn><TablixColumn><Width>1in</Width></TablixColumn></TablixColumns>
                <TablixRows><TablixRow><Height>1in</Height><TablixCells>
                  <TablixCell><CellContents><Textbox Name="A"><Paragraphs><Paragraph><TextRuns><TextRun><Value>a</Value></TextRun></TextRuns></Paragraph></Paragraphs></Textbox></CellContents></TablixCell>
                  <TablixCell><CellContents><Textbox Name="B"><Paragraphs><Paragraph><TextRuns><TextRun><Value>b</Value></TextRun></TextRuns></Paragraph></Paragraphs></Textbox></CellContents></TablixCell>
                </TablixCells></TablixRow></TablixRows>
              </TablixBody>
              <TablixColumnHierarchy><TablixMembers><TablixMember /><TablixMember><Visibility><Hidden>=CountRows() &gt; 0</Hidden></Visibility></TablixMember></TablixMembers></TablixColumnHierarchy>
              <TablixRowHierarchy><TablixMembers><TablixMember /></TablixMembers></TablixRowHierarchy>
              <DataSetName>Lines</DataSetName>
            </Tablix>
            """.Replace("&gt; 0", "= 6", StringComparison.Ordinal),
            LinesDataSet);
        var report = Evaluated(text, With(Six));
        ((RdlEvaluatedTablix)report.Body[0]).Columns.Should().Equal(RdlHiding.Shown, RdlHiding.Expression);
        Texts(report).Should().Equal("a");
    }

    // ---- Failures, colours, other items ---------------------------------------------------------------------------

    [Fact]
    public void A_failing_value_prints_error_in_its_run_only_with_one_warning_per_run()
    {
        var text = Report(Tablix(Row(Cell("=Fields!Kind.Value * 2", "C")), Detail) + Box("after", name: "After"), LinesDataSet);
        var evaluation = EvaluationTests.Evaluate(text, With(Six));
        Texts(evaluation.Result.Value).Should().Equal("#Error", "#Error", "#Error", "0", "#Error", "#Error", "after");
        var warning = evaluation.Warnings.Should().ContainSingle().Subject;
        warning.Should().Match<RdlWarning>(item => item.Kind == RdlWarningKind.Expression && item.ItemName == "C" && item.Message.Contains("Input string was not in a correct format.", StringComparison.Ordinal));
        warning.Position.Should().Be(At(text, "=Fields!Kind.Value * 2"));
    }

    [Theory]
    [InlineData("Red", "#ff0000", false)]
    [InlineData("=\"LightGrey\"", "#d3d3d3", false)]
    [InlineData("=\"#00ff80\"", "#00ff80", false)]
    [InlineData("=First(Fields!Kind.Value)", null, true)]
    public void Background_colours(string value, string? expected, bool warns)
    {
        var evaluation = EvaluationTests.Evaluate(Report(Box("x", $"<Style><BackgroundColor>{value}</BackgroundColor></Style>"), LinesDataSet), With(Six));
        var background = evaluation.Result.Value.Body[0].Background;
        background?.ToString().Should().Be(expected);
        evaluation.Warnings.Select(warning => warning.Kind).Should().Equal(warns ? [RdlWarningKind.InvalidColor] : []);
    }

    [Fact]
    public void A_failing_background_does_not_hide_another_warning_of_the_item_not_measured()
    {
        var text = Report(Box("=First(Fields!Kind.Value) * 2", "<Style><BackgroundColor>=First(Fields!Kind.Value) * 3</BackgroundColor></Style>")
            + "<Image Name=\"I\"><Source>Embedded</Source><Value>=First(Fields!Kind.Value) * 4</Value><Style><BackgroundColor>=First(Fields!Kind.Value) * 5</BackgroundColor></Style></Image>", LinesDataSet);
        var evaluation = EvaluationTests.Evaluate(text, With(Six));
        evaluation.Warnings.Select(warning => (warning.ItemName, warning.Position)).Should().Equal(
            ("Box", At(text, "=First(Fields!Kind.Value) * 3")), ("Box", At(text, "=First(Fields!Kind.Value) * 2")),
            ("I", At(text, "=First(Fields!Kind.Value) * 5")), ("I", At(text, "=First(Fields!Kind.Value) * 4")));
    }

    [Fact]
    public void A_subreport_keeps_its_name_and_its_parameters_and_a_failing_one_is_null_not_measured()
    {
        var text = Report("<Subreport Name=\"S\"><ReportName>Lines</ReportName><Parameters><Parameter Name=\"Total\"><Value>=Sum(Fields!Qty.Value)</Value></Parameter><Parameter Name=\"Bad\"><Value>=First(Fields!Kind.Value) * 2</Value></Parameter><Parameter Name=\"Plain\"><Value>text</Value></Parameter></Parameters></Subreport>", LinesDataSet);
        var parameters = string.Concat(new[] { "Total", "Bad", "Plain" }.Select(name => $"<ReportParameter Name=\"{name}\"><DataType>String</DataType><Nullable>true</Nullable></ReportParameter>"));
        var definition = Read(Report(Box("=Parameters!Plain.Value", name: "P"), $"<ReportParameters>{parameters}</ReportParameters>"));
        var evaluation = EvaluationTests.Evaluate(text, With(Six) with { Subreports = [new RdlSubreport("Lines", definition, [])] });
        var subreport = (RdlEvaluatedSubreport)evaluation.Result.Value.Body[0];
        subreport.Subreport.ReportName.Should().Be("Lines");
        subreport.Parameters.Should().Equal(new RdlEvaluatedParameter("Total", 21.0), new RdlEvaluatedParameter("Bad", RdlValue.Null), new RdlEvaluatedParameter("Plain", "text"));
        evaluation.Warnings.Should().ContainSingle().Which.ItemName.Should().Be("S");
    }

    [Fact]
    public void Page_sections_print_constants_and_parameters()
    {
        var text = Report(Box("body"), "<ReportParameters><ReportParameter Name=\"T\"><DataType>String</DataType></ReportParameter></ReportParameters><Page><PageHeader><Height>1in</Height><ReportItems>" + Box("=\"head \" & Parameters!T.Value", name: "H") + "</ReportItems></PageHeader></Page>");
        Texts(Evaluated(text, new RdlData { Parameters = [new RdlParameter("T", "t")] })).Should().Equal("head t", "body");
    }

    // ---- IIf and Or wherever an expression stands -----------------------------------------------------------------

    private static string Filter(string expression, string value) =>
        $"<Filters><Filter><FilterExpression>{expression.Replace("&", "&amp;", StringComparison.Ordinal)}</FilterExpression><Operator>Equal</Operator><FilterValues><FilterValue>{value}</FilterValue></FilterValues></Filter></Filters>";

    [Theory]
    [InlineData("=IIf(Fields!Qty.Value = 2 Or Fields!Qty.Value = 6, \"keep\", \"drop\")", "keep", "2/8")]
    [InlineData("=Fields!Kind.Value", "=IIf(False, \"a\", \"b\")", "3/9")]
    [InlineData("=Fields!Qty.Value = 1 Or Fields!Qty.Value = 4", "=True", "2/5")]
    [InlineData("=Fields!Qty.Value", "=IIf(True, 3, 4) Or 2", "1/3")]
    public void IIf_and_Or_in_a_filter_expression_and_value(string expression, string value, string expected)
    {
        var text = Report(Tablix(Row(Cell("=CountRows() & \"/\" & Sum(Fields!Qty.Value)", "C")), Static, Filter(expression, value)), LinesDataSet);
        Texts(Evaluated(text, With(Six))).Should().Equal(expected);
    }

    [Fact]
    public void IIf_and_Or_in_a_row_hidden()
    {
        var member = "<TablixMember><Group Name=\"Details\" />" + Hidden("=IIf(Fields!Qty.Value = 4 Or Fields!Kind.Value = \"a\", True, False)") + "</TablixMember>";
        var text = Report(Tablix(Row(Cell("=Fields!Qty.Value", "D")), member), LinesDataSet);
        Texts(Evaluated(text, With(Six))).Should().Equal("2", "1", "6");
    }

    [Theory]
    [InlineData("=IIf(Fields!Qty.Value = 2 Or Fields!Qty.Value = 6, \"x\", \"y\")", "b=8", "a=13")]
    [InlineData("=Fields!Qty.Value = 2 Or Fields!Qty.Value = 6", "b=8", "a=13")]
    public void IIf_and_Or_in_a_group_expression(string expression, string first, string second)
    {
        var text = Report(Tablix(Row(Cell("=First(Fields!Kind.Value) & \"=\" & Sum(Fields!Qty.Value)", "G")), Group(expression, Static)), LinesDataSet);
        Texts(Evaluated(text, With(Six))).Should().Equal(first, second);
    }

    [Fact]
    public void IIf_and_Or_in_a_subreport_parameter()
    {
        var text = Report("<Subreport Name=\"S\"><ReportName>Lines</ReportName><Parameters><Parameter Name=\"Choice\"><Value>=IIf(Sum(Fields!Qty.Value) = 21, \"yes\", \"no\")</Value></Parameter><Parameter Name=\"Either\"><Value>=False Or Sum(Fields!Qty.Value) = 21</Value></Parameter></Parameters></Subreport>", LinesDataSet);
        var parameters = string.Concat(new[] { "Choice", "Either" }.Select(name => $"<ReportParameter Name=\"{name}\"><DataType>String</DataType></ReportParameter>"));
        var definition = Read(Report(Box("=Parameters!Choice.Value & \"|\" & Parameters!Either.Value", name: "P"), $"<ReportParameters>{parameters}</ReportParameters>"));
        var evaluation = EvaluationTests.Evaluate(text, With(Six) with { Subreports = [new RdlSubreport("Lines", definition, [])] });
        var subreport = (RdlEvaluatedSubreport)evaluation.Result.Value.Body[0];
        subreport.Parameters.Should().Equal(new RdlEvaluatedParameter("Choice", "yes"), new RdlEvaluatedParameter("Either", true));
        evaluation.Warnings.Should().BeEmpty();
    }

    [Fact]
    public void IIf_and_Or_in_a_page_header_with_a_parameter()
    {
        var text = Report(Box("body"), "<ReportParameters><ReportParameter Name=\"T\"><DataType>String</DataType></ReportParameter></ReportParameters><Page><PageHeader><Height>1in</Height><ReportItems>" + Box("=IIf(Parameters!T.Value = \"t\", \"head\", \"other\") & (False Or Parameters!T.Value = \"t\")", name: "H") + "</ReportItems></PageHeader></Page>");
        Texts(Evaluated(text, new RdlData { Parameters = [new RdlParameter("T", "t")] })).Should().Equal("headTrue", "body");
    }

    [Fact]
    public void Runs_print_in_their_own_language_and_a_failing_run_leaves_the_others_not_measured()
    {
        var runs = "<TextRun><Value>=First(Fields!Price.Value) * 1000</Value><Style><Format>n2</Format></Style></TextRun><TextRun><Value> | </Value></TextRun><TextRun><Value>=First(Fields!Price.Value) * 1000</Value><Style><Format>n2</Format><Language>nl-NL</Language></Style></TextRun><TextRun><Value>=First(Fields!Kind.Value) * 2</Value></TextRun>";
        var text = Report($"<Textbox Name=\"Box\"><Paragraphs><Paragraph><TextRuns>{runs}</TextRuns></Paragraph></Paragraphs></Textbox>", LinesDataSet);
        text.Should().Contain("nl-NL");
        var evaluation = EvaluationTests.Evaluate(text, With(Six));
        Texts(evaluation.Result.Value).Should().Equal("1,500.00 | 1.500,00#Error");
        evaluation.Warnings.Should().ContainSingle();
    }
}
