using Ave.Extensions.Documents.Rdl;
using static UnitTests.Extensions.Documents.Rdl.Rdl;

namespace UnitTests.Extensions.Documents.Rdl;

/// <summary>The names an item uses, checked against what the report declares, each problem at the name's place.</summary>
public class ReferenceTests
{
    private const string Parameter = "<ReportParameters><ReportParameter Name=\"Title\"><DataType>String</DataType></ReportParameter></ReportParameters>";

    private static string Table(string value, string dataSet = "Lines", string name = "Table") =>
        $"<Tablix Name=\"{name}\"><TablixBody><TablixColumns><TablixColumn><Width>1in</Width></TablixColumn></TablixColumns><TablixRows><TablixRow><Height>1in</Height><TablixCells><TablixCell><CellContents><Textbox Name=\"{name}Cell\"><Paragraphs><Paragraph><TextRuns><TextRun><Value>{value}</Value></TextRun></TextRuns></Paragraph></Paragraphs></Textbox></CellContents></TablixCell></TablixCells></TablixRow></TablixRows></TablixBody><TablixColumnHierarchy><TablixMembers><TablixMember /></TablixMembers></TablixColumnHierarchy><TablixRowHierarchy><TablixMembers><TablixMember><Group Name=\"{name}Rows\" /></TablixMember></TablixMembers></TablixRowHierarchy><DataSetName>{dataSet}</DataSetName></Tablix>";

    private static readonly string Two = DataSets(DataSet("Lines", "Amount"), DataSet("Totals", "Total"));

    [Fact]
    public void A_dataset_name_that_names_no_dataset()
    {
        var text = Report(Table("x", "Missing"), Two);
        Problem(text).ShouldBe(RdlErrorCodes.Invalid.Reference, At(text, "Missing</DataSetName>"), "Missing");
    }

    [Fact]
    public void A_field_the_tablix_dataset_does_not_declare()
    {
        var text = Report(Table("=Fields!Total.Value"), Two);
        Problem(text).ShouldBe(RdlErrorCodes.Invalid.Reference, At(text, "Fields!Total"), "Total");
    }

    [Fact]
    public void A_field_of_the_tablix_dataset_is_fine() =>
        Problems(Report(Table("=Fields!Amount.Value"), Two)).Should().BeEmpty();

    [Fact]
    public void An_aggregate_scope_leads_to_its_dataset()
    {
        Problems(Report(Table("=Sum(Fields!Total.Value, \"Totals\")"), Two)).Should().BeEmpty();
        var text = Report(Table("=Sum(Fields!Amount.Value, \"Totals\")"), Two);
        Problem(text).ShouldBe(RdlErrorCodes.Invalid.Reference, At(text, "Fields!Amount"), "Amount");
    }

    [Theory]
    [InlineData("=Sum(Fields!Amount.Value, \"Table\")", "\"Table\"", "Table")]
    [InlineData("=CountRows(\"TableRows\")", "\"TableRows\"", "TableRows")]
    public void A_tablix_or_group_named_as_scope_is_refused(string value, string marker, string name)
    {
        var text = Report(Table("x") + Textbox(value, name: "A"), Two);
        Problem(text).ShouldBe(RdlErrorCodes.Unsupported.Expression, At(text, marker, after: "Name=\"A\""), name);
    }

    [Fact]
    public void A_scope_that_names_nothing()
    {
        var text = Report(Textbox("=CountRows(\"Nowhere\")"), Two);
        Problem(text).ShouldBe(RdlErrorCodes.Invalid.Reference, At(text, "\"Nowhere\""), "Nowhere");
    }

    [Fact]
    public void Outside_a_tablix_the_only_dataset_is_in_scope()
    {
        var one = DataSets(DataSet("Lines", "Amount"));
        Problems(Report(Textbox("=First(Fields!Amount.Value)"), one)).Should().BeEmpty();
        var text = Report(Textbox("=First(Fields!Total.Value)"), one);
        Problem(text).ShouldBe(RdlErrorCodes.Invalid.Reference, At(text, "Fields!Total"), "Total");
    }

    [Theory]
    [InlineData("=Fields!Amount.Value", "Fields!Amount")]
    [InlineData("=First(Fields!Amount.Value)", "First(")]
    [InlineData("=CountRows()", "CountRows(")]
    [InlineData("=CStr(Sum(Fields!Total.Value)) &amp; Fields!Amount.Value", "Sum(")]
    public void With_several_datasets_a_field_outside_a_tablix_needs_an_aggregate_with_a_scope(string value, string marker)
    {
        var text = Report(Textbox(value), Two);
        var problems = Problems(text);
        problems[0].ShouldBe(RdlErrorCodes.Invalid.Reference, At(text, marker));
        problems.Should().OnlyContain(problem => problem.Code == RdlErrorCodes.Invalid.Reference);
        problems[0].Message.Should().Contain("scope");
    }

    [Theory]
    [InlineData("=IIf(Fields!Amount.Value = 0, 1, 2)", "Fields!Amount")]
    [InlineData("=IIf(True, Fields!Amount.Value, 2)", "Fields!Amount")]
    [InlineData("=IIf(True, 1, Fields!Amount.Value)", "Fields!Amount")]
    public void A_field_inside_IIf_is_checked_as_any_other(string value, string marker)
    {
        var text = Report(Textbox(value), Two);
        Problem(text).ShouldBe(RdlErrorCodes.Invalid.Reference, At(text, marker));
    }

    [Theory]
    [InlineData("=Sum(IIf(True, Sum(Fields!Amount.Value), 1))")]
    [InlineData("=Sum(IIf(True, 1, First(Fields!Amount.Value)))")]
    [InlineData("=Sum(IIf(CountRows() = 0, 1, 2))")]
    public void An_aggregate_inside_IIf_inside_an_aggregate_is_refused(string value)
    {
        var text = Report(Table(value), Two);
        Problem(text).Code.Should().Be(RdlErrorCodes.Unsupported.Expression);
    }

    [Fact]
    public void With_several_datasets_an_aggregate_with_a_scope_is_fine() =>
        Problems(Report(Textbox("=First(Fields!Amount.Value, \"Lines\") &amp; Sum(Fields!Total.Value, \"Totals\")"), Two)).Should().BeEmpty();

    [Fact]
    public void A_field_in_a_report_without_datasets_points_nowhere()
    {
        var text = Report(Textbox("=Fields!Amount.Value"));
        Problem(text).ShouldBe(RdlErrorCodes.Invalid.Reference, At(text, "Fields!Amount"), "Amount");
    }

    [Fact]
    public void A_dataset_filter_uses_its_own_fields()
    {
        var dataSets = "<DataSets><DataSet Name=\"Lines\"><Fields><Field Name=\"Amount\"><DataField>Amount</DataField></Field></Fields><Filters><Filter><FilterExpression>=Fields!Amount.Value</FilterExpression><Operator>Equal</Operator><FilterValues><FilterValue>=Fields!Total.Value</FilterValue></FilterValues></Filter></Filters></DataSet>" + DataSet("Totals", "Total") + "</DataSets>";
        var text = Report(Textbox("x"), dataSets);
        Problem(text).ShouldBe(RdlErrorCodes.Invalid.Reference, At(text, "Fields!Total"), "Total");
    }

    [Fact]
    public void A_parameter_that_is_not_declared()
    {
        Problems(Report(Textbox("=Parameters!Title.Value"), Parameter)).Should().BeEmpty();
        var text = Report(Textbox("=Parameters!Subtitle.Value"), Parameter);
        Problem(text).ShouldBe(RdlErrorCodes.Invalid.Reference, At(text, "Parameters!Subtitle"), "Subtitle");
    }

    [Fact]
    public void An_image_value_that_names_no_embedded_image()
    {
        var text = Report("<Image Name=\"I\"><Source>Embedded</Source><Value>logo</Value></Image>", "<EmbeddedImages><EmbeddedImage Name=\"other\"><MIMEType>image/png</MIMEType><ImageData>iVBORw0KGgo=</ImageData></EmbeddedImage></EmbeddedImages>");
        Problem(text).ShouldBe(RdlErrorCodes.Invalid.Reference, At(text, "logo"), "logo");
    }

    [Fact]
    public void Names_are_case_sensitive()
    {
        var text = Report(Textbox("=Parameters!title.Value"), Parameter);
        Problem(text).Code.Should().Be(RdlErrorCodes.Invalid.Reference);
    }

    [Fact]
    public void A_reference_declared_after_its_use_is_found() =>
        Problems(Report(Textbox("=Parameters!Title.Value") + Table("=Fields!Amount.Value"), Two + Parameter)).Should().BeEmpty();

    [Fact]
    public void Reference_problems_are_in_file_order_with_the_others()
    {
        var text = Report(Textbox("=Parameters!Nope.Value", name: "A") + "<Line Name=\"L\" />" + Textbox("=Fields!Nope.Value", name: "B"), DataSets(DataSet("Lines", "Amount")));
        Problems(text).Select(PlaceOf).Should().Equal(At(text, "Parameters!Nope"), At(text, "<Line"), At(text, "Fields!Nope"));
    }

    [Fact]
    public void A_tablix_without_a_dataset_name_is_refused()
    {
        var text = Report(Table("x").Replace("<DataSetName>Lines</DataSetName>", string.Empty, StringComparison.Ordinal), DataSets(DataSet("Lines", "Amount")));
        Problem(text).ShouldBe(RdlErrorCodes.Unsupported.Element, At(text, "<Tablix"), "DataSetName");
    }

    [Fact]
    public void An_aggregate_without_scope_outside_a_tablix_takes_the_only_dataset() =>
        Problems(Report(Textbox("=CountRows() + Sum(Fields!Amount.Value)"), DataSets(DataSet("Lines", "Amount")))).Should().BeEmpty();

    [Fact]
    public void An_aggregate_without_scope_in_a_report_without_datasets_points_nowhere()
    {
        var text = Report(Textbox("=CountRows()"));
        Problem(text).ShouldBe(RdlErrorCodes.Invalid.Reference, At(text, "CountRows"), "CountRows");
    }
}
