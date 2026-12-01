using Ave.Extensions.Documents.Rdl;
using Ave.Extensions.Documents.Rdl.Expressions;
using Ave.Extensions.Documents.Rdl.Model;
using Ave.Extensions.Documents.Rdl.Reading;
using static UnitTests.Extensions.Documents.Rdl.Rdl;

namespace UnitTests.Extensions.Documents.Rdl;

/// <summary>
/// The rules on where things may stand and on names: unique names, attributes of every container, items and
/// expressions in page sections, cells, group expressions, filters and parameter defaults, nil defaults, white space
/// before the <c>=</c>, and the work the places of an expression cost.
/// </summary>
public class RuleTests
{
    private static readonly string One = DataSets(DataSet("Lines", "Amount", "Name"));

    private const string Png = "iVBORw0KGgo=";

    private static string Section(string items, string kind = "PageHeader") =>
        $"<Page><{kind}><Height>1cm</Height><ReportItems>{items}</ReportItems></{kind}></Page>";

    private static string Table(string name, string cell, string dataSet = "<DataSetName>Lines</DataSetName>", string group = "<Group Name=\"Details\" />") =>
        $"<Tablix Name=\"{name}\"><TablixBody><TablixColumns><TablixColumn><Width>1in</Width></TablixColumn></TablixColumns><TablixRows><TablixRow><Height>1in</Height><TablixCells><TablixCell><CellContents>{cell}</CellContents></TablixCell></TablixCells></TablixRow></TablixRows></TablixBody><TablixColumnHierarchy><TablixMembers><TablixMember /></TablixMembers></TablixColumnHierarchy><TablixRowHierarchy><TablixMembers><TablixMember>{group}</TablixMember></TablixMembers></TablixRowHierarchy>{dataSet}</Tablix>";

    private static string Cell(string name, string value = "x") =>
        $"<Textbox Name=\"{name}\"><Paragraphs><Paragraph><TextRuns><TextRun><Value>{value}</Value></TextRun></TextRuns></Paragraph></Paragraphs></Textbox>";

    // ---- Unique names ---------------------------------------------------------------------------------------------

    public static TheoryData<string, string, string> Duplicates => new()
    {
        { "datasets", Report(Textbox("x"), DataSets(DataSet("D", "A"), DataSet("D", "B"))), "D" },
        { "fields of one dataset", Report(Textbox("x"), "<DataSets><DataSet Name=\"D\"><Fields><Field Name=\"A\"><DataField>A</DataField></Field><Field Name=\"A\"><DataField>B</DataField></Field></Fields></DataSet></DataSets>"), "A" },
        { "parameters", Report(Textbox("x"), "<ReportParameters><ReportParameter Name=\"P\"><DataType>String</DataType></ReportParameter><ReportParameter Name=\"P\"><DataType>Integer</DataType></ReportParameter></ReportParameters>"), "P" },
        { "embedded images", Report(Textbox("x"), $"<EmbeddedImages><EmbeddedImage Name=\"I\"><MIMEType>image/png</MIMEType><ImageData>{Png}</ImageData></EmbeddedImage><EmbeddedImage Name=\"I\"><MIMEType>image/png</MIMEType><ImageData>{Png}</ImageData></EmbeddedImage></EmbeddedImages>"), "I" },
        { "two text boxes", Report(Textbox("a", name: "T") + Textbox("b", name: "T")), "T" },
        { "items of different kinds", Report(Textbox("a", name: "T") + "<Rectangle Name=\"T\" />"), "T" },
        { "an item in a page header and one in the body", Report(Textbox("a", name: "T"), Section(Cell("T"))), "T" },
        { "a cell's text box and a body item", Report(Table("X", Cell("T")) + Textbox("a", name: "T"), One), "T" },
        { "groups of two tablixes", Report(Table("X", Cell("C1")) + Table("Y", Cell("C2")), One), "Details" },
    };

    [Theory]
    [MemberData(nameof(Duplicates))]
    public void A_second_use_of_a_unique_name_is_invalid_at_the_second_naming_the_first(string what, string text, string name)
    {
        var problems = Problems(text);
        problems.Should().ContainSingle(what);
        problems[0].ShouldBe(RdlErrorCodes.Invalid.Schema, LastAt(text, $"Name=\"{name}\""), name);
        problems[0].Message.Should().Contain("first is at line");
    }

    private static Ave.Extensions.Documents.Core.TextPosition LastAt(string text, string marker)
    {
        var offset = text.LastIndexOf(marker, StringComparison.Ordinal);
        return At(text[..offset] + "\u0001" + text[(offset + 1)..], "\u0001");
    }

    [Fact]
    public void A_duplicate_names_the_place_of_the_first()
    {
        var text = Report(Textbox("a", name: "T") + Textbox("b", name: "T"));
        var first = At(text, "Name=\"T\"");
        Problem(text).Message.Should().Contain($"line {first.Line}, column {first.Column}");
    }

    [Fact]
    public void Names_that_differ_in_case_are_different_names() =>
        Problems(Report(Textbox("a", name: "Total") + Textbox("b", name: "total") + "<Rectangle Name=\"TOTAL\" />")).Should().BeEmpty();

    // ---- Attributes of every container ------------------------------------------------------------------------------

    [Theory]
    [InlineData("<DataSets Foo=\"1\"><DataSet Name=\"D\" /></DataSets>")]
    [InlineData("<ReportParameters Foo=\"1\"><ReportParameter Name=\"P\"><DataType>String</DataType></ReportParameter></ReportParameters>")]
    [InlineData("<EmbeddedImages Foo=\"1\"><EmbeddedImage Name=\"I\"><MIMEType>image/png</MIMEType><ImageData>iVBORw0KGgo=</ImageData></EmbeddedImage></EmbeddedImages>")]
    [InlineData("<DataSets><DataSet Name=\"D\"><Fields Foo=\"1\" /></DataSet></DataSets>")]
    [InlineData("<DataSets><DataSet Name=\"D\"><Filters Foo=\"1\" /></DataSet></DataSets>")]
    [InlineData("<ReportParameters><ReportParameter Name=\"P\"><DataType>String</DataType><DefaultValue><Values Foo=\"1\"><Value>a</Value></Values></DefaultValue></ReportParameter></ReportParameters>")]
    public void An_unknown_attribute_on_a_container_is_refused(string after)
    {
        var text = Report(Textbox("x"), after);
        Problem(text).ShouldBe(RdlErrorCodes.Unsupported.Element, At(text, "Foo"), "Foo");
    }

    // ---- Page sections ---------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("PageHeader", "<Subreport Name=\"S\"><ReportName>R</ReportName></Subreport>", "<Subreport", "Subreport")]
    [InlineData("PageFooter", "<Rectangle Name=\"R\"><ReportItems><Subreport Name=\"S\"><ReportName>R</ReportName></Subreport></ReportItems></Rectangle>", "<Subreport", "Subreport")]
    [InlineData("PageHeader", "<Tablix Name=\"X\" />", "<Tablix", "Tablix")]
    [InlineData("PageFooter", "<Rectangle Name=\"R\"><ReportItems><Rectangle Name=\"R2\"><ReportItems><Tablix Name=\"X\" /></ReportItems></Rectangle></ReportItems></Rectangle>", "<Tablix", "Tablix")]
    public void A_tablix_or_subreport_in_a_page_section_is_refused(string kind, string items, string marker, string name)
    {
        var text = Report(Textbox("x"), Section(items, kind) + One);
        Problem(text).ShouldBe(RdlErrorCodes.Unsupported.Element, At(text, marker), name);
    }

    [Theory]
    [InlineData("=Fields!Amount.Value", "Fields!Amount", "Amount")]
    [InlineData("=\"Page \" &amp; First(Fields!Amount.Value, \"Lines\")", "First(", "First")]
    [InlineData("=CStr(CountRows(\"Lines\"))", "CountRows(", "CountRows")]
    public void A_field_or_aggregate_in_a_page_section_is_refused(string value, string marker, string name)
    {
        var text = Report(Textbox("x"), Section(Cell("H", value)) + One);
        Problem(text).ShouldBe(RdlErrorCodes.Unsupported.Expression, At(text, marker, after: "<PageHeader>"), name);
    }

    [Fact]
    public void Constants_and_parameters_in_a_page_section_are_read() =>
        Read(Report(Textbox("x"), Section(Cell("H", "=\"Title: \" &amp; Parameters!P.Value &amp; CStr(1)")) + "<ReportParameters><ReportParameter Name=\"P\"><DataType>String</DataType></ReportParameter></ReportParameters>"))
            .Page!.PageHeader!.ReportItems.Should().ContainSingle();

    // ---- Cells, group expressions, filters, nested aggregates, parameter defaults -----------------------------------

    [Fact]
    public void A_tablix_in_a_rectangle_in_a_cell_is_refused()
    {
        var text = Report(Table("Outer", $"<Rectangle Name=\"R\"><ReportItems>{Table("Inner", Cell("C"))}</ReportItems></Rectangle>"), One);
        Problem(text).ShouldBe(RdlErrorCodes.Unsupported.Element, At(text, "<Tablix Name=\"Inner\""), "Tablix");
    }

    [Fact]
    public void A_tablix_in_a_rectangle_outside_cells_is_read() =>
        Read(Report($"<Rectangle Name=\"R\"><ReportItems>{Table("Inner", Cell("C"))}</ReportItems></Rectangle>", One)).Body.ReportItems.Should().ContainSingle();

    [Fact]
    public void An_aggregate_inside_an_aggregate_is_refused()
    {
        var text = Report(Textbox("=Sum(First(Fields!Amount.Value))"), One);
        Problem(text).ShouldBe(RdlErrorCodes.Unsupported.Expression, At(text, "First("), "First");
    }

    [Fact]
    public void An_aggregate_inside_CStr_inside_an_aggregate_is_refused()
    {
        var text = Report(Textbox("=Sum(CStr(CountRows()))"), One);
        Problem(text).ShouldBe(RdlErrorCodes.Unsupported.Expression, At(text, "CountRows("), "CountRows");
    }

    [Fact]
    public void An_aggregate_in_a_group_expression_is_refused()
    {
        var text = Report(Table("X", Cell("C"), group: "<Group Name=\"G\"><GroupExpressions><GroupExpression>=Sum(Fields!Amount.Value)</GroupExpression></GroupExpressions></Group>"), One);
        Problem(text).ShouldBe(RdlErrorCodes.Unsupported.Expression, At(text, "Sum("), "Sum");
    }

    [Theory]
    [InlineData("<FilterExpression>=Sum(Fields!Amount.Value)</FilterExpression><Operator>Equal</Operator><FilterValues><FilterValue>1</FilterValue></FilterValues>", "Sum(")]
    [InlineData("<FilterExpression>=Fields!Name.Value</FilterExpression><Operator>Equal</Operator><FilterValues><FilterValue>=First(Fields!Name.Value)</FilterValue></FilterValues>", "First(")]
    public void An_aggregate_in_a_filter_is_refused(string filter, string marker)
    {
        var dataSets = $"<DataSets><DataSet Name=\"Lines\"><Fields><Field Name=\"Amount\"><DataField>Amount</DataField></Field><Field Name=\"Name\"><DataField>Name</DataField></Field></Fields><Filters><Filter>{filter}</Filter></Filters></DataSet></DataSets>";
        var text = Report(Textbox("x"), dataSets);
        Problem(text).ShouldBe(RdlErrorCodes.Unsupported.Expression, At(text, marker));
    }

    [Fact]
    public void An_expression_as_a_parameter_default_is_refused()
    {
        var text = Report(Textbox("x"), "<ReportParameters><ReportParameter Name=\"P\"><DataType>String</DataType><DefaultValue><Values><Value>=\"a\"</Value></Values></DefaultValue></ReportParameter></ReportParameters>");
        Problem(text).ShouldBe(RdlErrorCodes.Unsupported.Expression, At(text, "=\"a\""));
    }

    // ---- xsi:nil ---------------------------------------------------------------------------------------------------

    private const string Xsi = "xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\"";

    private static string Default(string values) =>
        Report(Textbox("x"), $"<ReportParameters><ReportParameter Name=\"P\"><DataType>String</DataType><Nullable>true</Nullable><DefaultValue><Values>{values}</Values></DefaultValue></ReportParameter></ReportParameters>");

    [Fact]
    public void A_nil_default_is_null_and_not_the_empty_string()
    {
        var defaults = Read(Default($"<Value xsi:nil=\"true\" {Xsi} /><Value></Value>")).Parameters[0].DefaultValues!.Value;
        defaults[0].Should().BeNull();
        defaults[1]!.Value.Should().Be(string.Empty);
    }

    [Theory]
    [InlineData("<Value xsi:nil=\"false\" " + Xsi + " />", "xsi:nil")]
    [InlineData("<Value xsi:nil=\"1\" " + Xsi + " />", "xsi:nil")]
    [InlineData("<Value xsi:type=\"string\" " + Xsi + ">a</Value>", "xsi:type")]
    public void Other_schema_instance_attributes_on_a_default_are_refused(string values, string attribute)
    {
        var text = Default(values);
        Problem(text).ShouldBe(RdlErrorCodes.Unsupported.Element, At(text, attribute), attribute);
    }

    [Fact]
    public void Nil_with_content_is_invalid() =>
        Problem(Default($"<Value xsi:nil=\"true\" {Xsi}>a</Value>")).Code.Should().Be(RdlErrorCodes.Invalid.Schema);

    [Fact]
    public void Nil_on_another_element_is_refused()
    {
        var text = Report(Textbox("x").Replace("<Value>x</Value>", $"<Value xsi:nil=\"true\" {Xsi} />", StringComparison.Ordinal));
        Problem(text).ShouldBe(RdlErrorCodes.Unsupported.Element, At(text, "xsi:nil"), "xsi:nil");
    }

    [Fact]
    public void Namespace_declarations_are_free() =>
        Problems(Report(Textbox("x").Replace("<Textbox Name=\"Box\">", $"<Textbox Name=\"Box\" {Xsi}>", StringComparison.Ordinal))).Should().BeEmpty();

    // ---- White space before the '=' ---------------------------------------------------------------------------------

    [Theory]
    [InlineData("\t=1 + 2")]
    [InlineData("\n  =Fields!Amount.Value\n")]
    [InlineData("  \r\n=1")]
    public void A_tab_or_line_break_before_the_equals_is_refused(string value)
    {
        var text = Report(Textbox(value), One);
        var problem = Problem(text);
        problem.Code.Should().Be(RdlErrorCodes.Unsupported.Expression);
        PlaceOf(problem).Should().Be(At(text, "=", after: "<Value>"));
    }

    [Fact]
    public void A_tab_or_line_break_before_the_equals_of_a_size_is_refused() =>
        Problem(Report("<Rectangle Name=\"R\"><Top>\n=1in</Top></Rectangle>")).Code.Should().Be(RdlErrorCodes.Unsupported.Expression);

    [Theory]
    [InlineData("\tx")]
    [InlineData("\n text \n")]
    public void Other_white_space_without_equals_stays_a_constant(string value) =>
        ((RdlTextbox)Read(Report(Textbox(value))).Body.ReportItems[0]).Paragraph.TextRuns[0].Value.Value.Should().Be(value);

    // ---- The work of the places -------------------------------------------------------------------------------------

    /// <summary>A balanced expression of 2^levels leaves, every second operator written as an entity reference.</summary>
    private static string Balanced(int levels) =>
        levels == 0 ? "1" : $"({Balanced(levels - 1)}{(levels % 2 == 0 ? "&amp;" : "+")}{Balanced(levels - 1)})";

    private static (long Steps, int Length) WorkOf(int levels)
    {
        var text = $"<Report xmlns=\"{Namespace}\"><Value>={Balanced(levels)}</Value></Report>";
        var (root, _, problem) = RdlXmlReader.Read(text);
        problem.Should().BeNull();
        var value = root!.Children[0];
        var (expression, failure) = RdlExpressionParser.Parse(value.Text, value.PositionOf);
        failure.Should().BeNull();
        expression.Should().NotBeNull();
        return (value.Source.Steps, text.Length);
    }

    [Fact]
    public void The_places_of_an_expression_cost_work_linear_in_its_length()
    {
        var (small, smallLength) = WorkOf(10);
        var (large, largeLength) = WorkOf(12);
        largeLength.Should().BeGreaterThan(3 * smallLength);
        small.Should().BeLessThanOrEqualTo(2L * smallLength);
        large.Should().BeLessThanOrEqualTo(2L * largeLength);
        large.Should().BeLessThan(6 * small);
    }

    [Fact]
    public void A_long_balanced_expression_reads_whole()
    {
        var text = Report(Textbox("=" + Balanced(14).Replace("&amp;", "+", StringComparison.Ordinal)));
        Read(text).Body.ReportItems.Should().ContainSingle();
    }
}
