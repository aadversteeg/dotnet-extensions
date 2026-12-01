using Ave.Extensions.Documents.Core;
using Ave.Extensions.Documents.Rdl;
using static UnitTests.Extensions.Documents.Rdl.Rdl;

namespace UnitTests.Extensions.Documents.Rdl;

/// <summary>
/// One refusal per item of the subset's refused list (README.md, "Report definitions (RDL)"): the code, the place (line
/// and column of the element, attribute or value) and the value quoted, and a message.
/// </summary>
public class RefusalTests
{
    private const string Item = "Top>0pt</Top><Left>0pt</Left><Height>10pt</Height><Width>10pt</Width>";

    private static readonly string OneDataSet = DataSets(DataSet("Lines", "Amount", "Name"));

    private static string Tablix(string extra = "", string cell = "<Textbox Name=\"C\"><Paragraphs><Paragraph><TextRuns><TextRun><Value>x</Value></TextRun></TextRuns></Paragraph></Paragraphs></Textbox>", string rowMember = "<TablixMember />", string columnMember = "<TablixMember />") =>
        $"""
              <Tablix Name="Table">
                <TablixBody>
                  <TablixColumns><TablixColumn><Width>1in</Width></TablixColumn></TablixColumns>
                  <TablixRows><TablixRow><Height>0.25in</Height><TablixCells><TablixCell><CellContents>{cell}</CellContents></TablixCell></TablixCells></TablixRow></TablixRows>
                </TablixBody>
                <TablixColumnHierarchy><TablixMembers>{columnMember}</TablixMembers></TablixColumnHierarchy>
                <TablixRowHierarchy><TablixMembers>{rowMember}</TablixMembers></TablixRowHierarchy>
                <DataSetName>Lines</DataSetName>
                {extra}
              </Tablix>
        """;

    /// <summary>Name, report text, the text the problem stands at, its code, its value.</summary>
    public static TheoryData<string, string, string, string, string> Refused => new()
    {
        // Report items outside the subset.
        { "Line", Report($"<Line Name=\"L\"><{Item}</Line>"), "<Line", "Element", "Line" },
        { "Chart", Report("<Chart Name=\"C\" />"), "<Chart", "Element", "Chart" },
        { "GaugePanel", Report("<GaugePanel Name=\"G\" />"), "<GaugePanel", "Element", "GaugePanel" },
        { "Map", Report("<Map Name=\"M\" />"), "<Map", "Element", "Map" },
        { "CustomReportItem", Report("<CustomReportItem Name=\"X\" />"), "<CustomReportItem", "Element", "CustomReportItem" },
        // Report-level elements.
        { "Code", Report(string.Empty, "<Code>Public Function F() As String\nReturn \"\"\nEnd Function</Code>"), "<Code", "Element", "Code" },
        { "CodeModules", Report(string.Empty, "<CodeModules><CodeModule>System.Web</CodeModule></CodeModules>"), "<CodeModules", "Element", "CodeModules" },
        { "Classes", Report(string.Empty, "<Classes><Class><ClassName>A.B</ClassName><InstanceName>b</InstanceName></Class></Classes>"), "<Classes", "Element", "Classes" },
        { "Variables", Report(string.Empty, "<Variables><Variable Name=\"V\"><Value>1</Value></Variable></Variables>"), "<Variables", "Element", "Variables" },
        { "Columns above 1", Report(string.Empty, "<Page><Columns>2</Columns></Page>"), "2</Columns>", "Value", "2" },
        // Tablix.
        { "SortExpressions", Report(Tablix("<SortExpressions><SortExpression><Value>=Fields!Name.Value</Value></SortExpression></SortExpressions>"), OneDataSet), "<SortExpressions", "Element", "SortExpressions" },
        { "TablixHeader", Report(Tablix(columnMember: "<TablixMember><TablixHeader><Size>1in</Size></TablixHeader></TablixMember>"), OneDataSet), "<TablixHeader", "Element", "TablixHeader" },
        { "TablixCorner", Report(Tablix("<TablixCorner />"), OneDataSet), "<TablixCorner", "Element", "TablixCorner" },
        { "RowSpan", Report(Tablix(cell: "<Textbox Name=\"C\"><Paragraphs><Paragraph><TextRuns><TextRun><Value>x</Value></TextRun></TextRuns></Paragraph></Paragraphs></Textbox><RowSpan>2</RowSpan>"), OneDataSet), "<RowSpan", "Element", "RowSpan" },
        { "PageBreak", Report(Tablix("<PageBreak><BreakLocation>End</BreakLocation></PageBreak>"), OneDataSet), "<PageBreak", "Element", "PageBreak" },
        { "RepeatOnNewPage", Report(Tablix(rowMember: "<TablixMember><RepeatOnNewPage>true</RepeatOnNewPage></TablixMember>"), OneDataSet), "<RepeatOnNewPage", "Element", "RepeatOnNewPage" },
        { "FixedData", Report(Tablix(rowMember: "<TablixMember><FixedData>true</FixedData></TablixMember>"), OneDataSet), "<FixedData", "Element", "FixedData" },
        { "HideDuplicates", Report(Textbox("x", "<HideDuplicates>Lines</HideDuplicates>")), "<HideDuplicates", "Element", "HideDuplicates" },
        { "NoRowsMessage", Report(Tablix("<NoRowsMessage>None</NoRowsMessage>"), OneDataSet), "<NoRowsMessage", "Element", "NoRowsMessage" },
        // Interactivity.
        { "ToggleItem", Report(Textbox("x", "<Visibility><Hidden>true</Hidden><ToggleItem>Other</ToggleItem></Visibility>")), "<ToggleItem", "Element", "ToggleItem" },
        { "ActionInfo", Report(Textbox("x", "<ActionInfo><Actions><Action><Hyperlink>http://example.org</Hyperlink></Action></Actions></ActionInfo>")), "<ActionInfo", "Element", "ActionInfo" },
        { "ToolTip", Report(Textbox("x", "<ToolTip>Tip</ToolTip>")), "<ToolTip", "Element", "ToolTip" },
        { "UserSort", Report(Textbox("x", "<UserSort><SortExpression>=Fields!Name.Value</SortExpression></UserSort>")), "<UserSort", "Element", "UserSort" },
        { "ToggleImage", Report(Textbox("x", "<ToggleImage><InitialState>true</InitialState></ToggleImage>")), "<ToggleImage", "Element", "ToggleImage" },
        { "CanShrink", Report(Textbox("x", "<CanShrink>true</CanShrink>")), "<CanShrink", "Element", "CanShrink" },
        { "DocumentMapLabel", Report(Textbox("x", "<DocumentMapLabel>Label</DocumentMapLabel>")), "<DocumentMapLabel", "Element", "DocumentMapLabel" },
        { "Bookmark", Report(Textbox("x", "<Bookmark>Mark</Bookmark>")), "<Bookmark", "Element", "Bookmark" },
        { "MarkupType", Report(Textbox("x", runStyle: "<MarkupType>HTML</MarkupType>")), "<MarkupType", "Element", "MarkupType" },
        // Parameters and fields.
        { "ValidValues", Report(string.Empty, "<ReportParameters><ReportParameter Name=\"P\"><DataType>String</DataType><ValidValues><ParameterValues><ParameterValue><Value>a</Value></ParameterValue></ParameterValues></ValidValues></ReportParameter></ReportParameters>"), "<ValidValues", "Element", "ValidValues" },
        { "MultiValue", Report(string.Empty, "<ReportParameters><ReportParameter Name=\"P\"><DataType>String</DataType><MultiValue>true</MultiValue></ReportParameter></ReportParameters>"), "<MultiValue", "Element", "MultiValue" },
        { "Hidden on a parameter", Report(string.Empty, "<ReportParameters><ReportParameter Name=\"P\"><DataType>String</DataType><Hidden>true</Hidden></ReportParameter></ReportParameters>"), "<Hidden", "Element", "Hidden" },
        { "calculated field", Report(string.Empty, "<DataSets><DataSet Name=\"D\"><Fields><Field Name=\"F\"><Value>=1</Value></Field></Fields></DataSet></DataSets>"), "<Value>=1", "Element", "Value" },
        // Style.
        { "VerticalAlign", Report(Styled("<VerticalAlign>Middle</VerticalAlign>")), "<VerticalAlign", "Element", "VerticalAlign" },
        { "LineHeight", Report(Styled("<LineHeight>12pt</LineHeight>")), "<LineHeight", "Element", "LineHeight" },
        { "Direction", Report(Styled("<Direction>RTL</Direction>")), "<Direction", "Element", "Direction" },
        { "WritingMode", Report(Styled("<WritingMode>Vertical</WritingMode>")), "<WritingMode", "Element", "WritingMode" },
        { "BackgroundImage", Report(Styled("<BackgroundImage><Source>Embedded</Source><Value>i</Value></BackgroundImage>")), "<BackgroundImage", "Element", "BackgroundImage" },
        { "BackgroundGradientType", Report(Styled("<BackgroundGradientType>LeftRight</BackgroundGradientType>")), "<BackgroundGradientType", "Element", "BackgroundGradientType" },
        { "border style Dotted", Report(Styled("<Border><Style>Dotted</Style></Border>")), "Dotted", "Value", "Dotted" },
        { "border style Double on a side", Report(Styled("<TopBorder><Style>Double</Style></TopBorder>")), "Double", "Value", "Double" },
        { "TextDecoration Underline", Report(Styled("<TextDecoration>Underline</TextDecoration>")), "Underline", "Value", "Underline" },
        // Images.
        { "Image Source External", Report($"<Image Name=\"I\"><Source>External</Source><Value>a.png</Value><{Item}</Image>"), "External", "Value", "External" },
        { "Image Source Database", Report($"<Image Name=\"I\"><Source>Database</Source><Value>=Fields!Name.Value</Value><{Item}</Image>", OneDataSet), "Database", "Value", "Database" },
        { "Sizing AutoSize", Report($"<Image Name=\"I\"><Source>Embedded</Source><Value>i</Value><Sizing>AutoSize</Sizing><{Item}</Image>", "<EmbeddedImages><EmbeddedImage Name=\"i\"><MIMEType>image/png</MIMEType><ImageData>iVBORw0KGgo=</ImageData></EmbeddedImage></EmbeddedImages>"), "AutoSize", "Value", "AutoSize" },
        { "Sizing Clip", Report($"<Image Name=\"I\"><Source>Embedded</Source><Value>i</Value><Sizing>Clip</Sizing><{Item}</Image>", "<EmbeddedImages><EmbeddedImage Name=\"i\"><MIMEType>image/png</MIMEType><ImageData>iVBORw0KGgo=</ImageData></EmbeddedImage></EmbeddedImages>"), "Clip", "Value", "Clip" },
        { "MIME type jpeg", Report(string.Empty, "<EmbeddedImages><EmbeddedImage Name=\"i\"><MIMEType>image/jpeg</MIMEType><ImageData>/9j/4AAQ</ImageData></EmbeddedImage></EmbeddedImages>"), "image/jpeg", "Value", "image/jpeg" },
        // Filters and paragraphs.
        { "filter operator NotEqual", Report(string.Empty, "<DataSets><DataSet Name=\"D\"><Fields><Field Name=\"F\"><DataField>F</DataField></Field></Fields><Filters><Filter><FilterExpression>=Fields!F.Value</FilterExpression><Operator>NotEqual</Operator><FilterValues><FilterValue>a</FilterValue></FilterValues></Filter></Filters></DataSet></DataSets>"), "NotEqual", "Value", "NotEqual" },
        { "second paragraph", Report("<Textbox Name=\"T\"><Paragraphs><Paragraph><TextRuns><TextRun><Value>a</Value></TextRun></TextRuns></Paragraph><Paragraph><TextRuns><TextRun><Value>b</Value></TextRun></TextRuns></Paragraph></Paragraphs></Textbox>"), "<Paragraph><TextRuns><TextRun><Value>b", "Element", "Paragraph" },
        // An element RDL does not have.
        { "an element RDL does not know", Report(Textbox("x", "<Sparkle>true</Sparkle>")), "<Sparkle", "Element", "Sparkle" },
    };

    [Theory]
    [MemberData(nameof(Refused))]
    public void Refused_with_its_code_and_place(string name, string text, string marker, string code, string value)
    {
        var problem = Problem(text);
        var expected = code == "Element" ? RdlErrorCodes.Unsupported.Element : RdlErrorCodes.Unsupported.Value;
        problem.ShouldBe(expected, At(text, marker), value);
        problem.Message.Should().ContainEquivalentOf(value, name);
    }

    [Theory]
    [InlineData("http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition")]
    [InlineData("http://schemas.microsoft.com/sqlserver/reporting/2010/01/reportdefinition")]
    [InlineData("http://schemas.microsoft.com/sqlserver/reporting/2016/01/reportdefinition")]
    public void Other_schema_versions_are_invalid_schema_with_the_namespace_named(string ns)
    {
        var text = Report(Textbox("x")).Replace(Namespace, ns, StringComparison.Ordinal);
        var problem = Problem(text);
        problem.ShouldBe(RdlErrorCodes.Invalid.Schema, At(text, "<Report"), ns);
        problem.Message.Should().Contain(ns);
    }

    [Fact]
    public void A_root_that_is_not_Report_is_invalid_schema() =>
        Problem($"<Rapport xmlns=\"{Namespace}\" />").ShouldBe(RdlErrorCodes.Invalid.Schema, new TextPosition(1, 1), Namespace);

    [Fact]
    public void A_root_without_namespace_says_so() =>
        Problem("<Report><Body /></Report>").Message.Should().Contain("no namespace");

    [Fact]
    public void Malformed_xml_is_invalid_xml_at_its_place()
    {
        var original = Report(Textbox("x"));
        var text = original.Replace("</Paragraphs>", "</Paragraph>", StringComparison.Ordinal);
        var problem = Problem(text);
        problem.Code.Should().Be(RdlErrorCodes.Invalid.Xml);
        PlaceOf(problem).Line.Should().Be(At(original, "</Paragraphs>").Line);
        problem.Message.Should().StartWith("The file is not well-formed XML");
    }

    [Fact]
    public void An_unknown_attribute_is_refused_at_the_attribute()
    {
        var text = Report("<Textbox Name=\"T\" Shiny=\"yes\"><Paragraphs><Paragraph><TextRuns><TextRun><Value>a</Value></TextRun></TextRuns></Paragraph></Paragraphs></Textbox>");
        Problem(text).ShouldBe(RdlErrorCodes.Unsupported.Element, At(text, "Shiny"), "Shiny");
    }

    [Fact]
    public void Several_problems_come_back_together_in_file_order()
    {
        var text = Report(
            Textbox("=IIf(True, 1, 2)", "<ToolTip>t</ToolTip>") + "<Line Name=\"L\" />",
            "<Page><PageHeight>11</PageHeight></Page><DataSources><DataSource Name=\"S\"><Anything /></DataSource></DataSources><Code>x</Code>");
        var problems = Problems(text);
        problems.Select(problem => problem.Code).Should().Equal(
            RdlErrorCodes.Unsupported.Function, RdlErrorCodes.Unsupported.Element, RdlErrorCodes.Unsupported.Element, RdlErrorCodes.Invalid.Value, RdlErrorCodes.Unsupported.Element);
        problems.Select(PlaceOf).Should().Equal(At(text, "IIf"), At(text, "<ToolTip"), At(text, "<Line"), At(text, "11</PageHeight>"), At(text, "<Code"));
    }

    [Fact]
    public void Problems_past_the_limit_are_counted_in_one_summary()
    {
        var text = Report(string.Concat(Enumerable.Range(0, DiagnosticLimits.MaxDiagnostics + 5).Select(i => "<Line Name=\"L\" />\n")));
        var problems = Problems(text);
        problems.Should().HaveCount(DiagnosticLimits.MaxDiagnostics + 1);
        problems[^1].Code.Should().Be(DocumentErrorCodes.TooManyDiagnostics);
        problems[^1].Metadata![ErrorMetadataKeys.Value].Should().Be(5);
        problems[^2].ShouldBe(RdlErrorCodes.Unsupported.Element, new TextPosition(At(text, "<Line").Line + DiagnosticLimits.MaxDiagnostics - 1, 1), "Line");
    }

    [Fact]
    public void Elements_nested_past_the_limit_are_refused_once_at_the_first_too_deep()
    {
        var depth = 300;
        var open = string.Concat(Enumerable.Range(0, depth).Select(i => $"<Rectangle Name=\"R{i}\"><ReportItems>"));
        var close = string.Concat(Enumerable.Range(0, depth).Select(_ => "</ReportItems></Rectangle>"));
        var text = Report(open + close);
        var problem = Problem(text);
        problem.Code.Should().Be(RdlErrorCodes.Unsupported.Element);
        problem.Message.Should().Contain("256");
    }

    [Fact]
    public void Problems_carry_the_source_name_given()
    {
        var result = RdlReport.Parse(Report("<Line Name=\"L\" />"), "folder/report.rdlc");
        result.Error.Metadata![ErrorMetadataKeys.SourceFile].Should().Be("folder/report.rdlc");
        RdlReport.Parse(Report("<Line Name=\"L\" />")).Error.Metadata![ErrorMetadataKeys.SourceFile].Should().Be(string.Empty);
    }

    [Fact]
    public void An_error_code_is_under_the_rdl_branch() =>
        new[] { RdlErrorCodes.Invalid.Xml, RdlErrorCodes.Invalid.Schema, RdlErrorCodes.Invalid.Value, RdlErrorCodes.Invalid.Reference, RdlErrorCodes.Invalid.Expression, RdlErrorCodes.Unsupported.Element, RdlErrorCodes.Unsupported.Value, RdlErrorCodes.Unsupported.Expression, RdlErrorCodes.Unsupported.Function }
            .Select(code => code.ToString()).Should().OnlyContain(code => code.StartsWith("Documents.Rdl.", StringComparison.Ordinal)).And.OnlyHaveUniqueItems();
}
