using Ave.Extensions.Documents.Rdl;
using Ave.Extensions.Documents.Rdl.Model;
using static UnitTests.Extensions.Documents.Rdl.Rdl;

namespace UnitTests.Extensions.Documents.Rdl;

/// <summary>The tablix shapes the reader takes, and the first element of every other shape refused at its place.</summary>
public class TablixTests
{
    private static readonly string Data = DataSets(DataSet("Lines", "Amount", "Name", "Group"));

    private static string Cell(string value = "x", string name = "C") =>
        $"<TablixCell><CellContents><Textbox Name=\"{name}\"><Paragraphs><Paragraph><TextRuns><TextRun><Value>{value}</Value></TextRun></TextRuns></Paragraph></Paragraphs></Textbox></CellContents></TablixCell>";

    private static string Row(params string[] cells) => $"<TablixRow><Height>0.25in</Height><TablixCells>{string.Concat(cells)}</TablixCells></TablixRow>";

    private static string Tablix(string rows, string rowMembers, int columns = 1, string columnMembers = "", string extra = "") =>
        $"""
              <Tablix Name="Table">
                <TablixBody>
                  <TablixColumns>{string.Concat(Enumerable.Repeat("<TablixColumn><Width>1in</Width></TablixColumn>", columns))}</TablixColumns>
                  <TablixRows>{rows}</TablixRows>
                </TablixBody>
                <TablixColumnHierarchy><TablixMembers>{(columnMembers.Length > 0 ? columnMembers : string.Concat(Enumerable.Repeat("<TablixMember />", columns)))}</TablixMembers></TablixColumnHierarchy>
                <TablixRowHierarchy><TablixMembers>{rowMembers}</TablixMembers></TablixRowHierarchy>
                <DataSetName>Lines</DataSetName>
                {extra}
              </Tablix>
        """;

    private const string Detail = "<TablixMember><Group Name=\"Details\" /></TablixMember>";

    [Fact]
    public void Header_and_detail_rows()
    {
        var text = Report(Tablix(Row(Cell("Name"), Cell("Amount", "D")) + Row(Cell("=Fields!Name.Value", "E"), Cell("=Fields!Amount.Value", "F")), "<TablixMember><KeepWithGroup>After</KeepWithGroup></TablixMember>" + Detail, columns: 2), Data);
        var tablix = (RdlTablix)Read(text).Body.ReportItems[0];
        tablix.DataSetName.Should().Be("Lines");
        tablix.ColumnWidths.Should().HaveCount(2);
        tablix.Rows.Should().HaveCount(2);
        tablix.RowMembers[0].KeepWithGroup.Should().Be(RdlKeepWithGroup.After);
        tablix.RowMembers[1].Group!.Name.Should().Be("Details");
        tablix.RowMembers[1].Group!.GroupExpression.Should().BeNull();
        tablix.Rows[1].Cells[0].Contents.Should().BeOfType<RdlTextbox>();
    }

    [Theory]
    [InlineData("None")]
    [InlineData("Before")]
    [InlineData("After")]
    public void Keep_with_group_words(string word)
    {
        var text = Report(Tablix(Row(Cell()) + Row(Cell("y", "D")), Detail + $"<TablixMember><KeepWithGroup>{word}</KeepWithGroup></TablixMember>"), Data);
        ((RdlTablix)Read(text).Body.ReportItems[0]).RowMembers[1].KeepWithGroup.Should().Be(Enum.Parse<RdlKeepWithGroup>(word));
    }

    [Fact]
    public void A_keep_with_group_word_RDL_does_not_have()
    {
        var text = Report(Tablix(Row(Cell()), "<TablixMember><KeepWithGroup>Both</KeepWithGroup></TablixMember>"), Data);
        Problem(text).ShouldBe(RdlErrorCodes.Invalid.Value, At(text, "Both"), "Both");
    }

    [Fact]
    public void A_group_with_one_expression_and_static_rows_inside()
    {
        var members = "<TablixMember><Group Name=\"ByGroup\"><GroupExpressions><GroupExpression>=Fields!Group.Value</GroupExpression></GroupExpressions></Group><TablixMembers><TablixMember><KeepWithGroup>After</KeepWithGroup></TablixMember><TablixMember><KeepTogether>true</KeepTogether><Visibility><Hidden>false</Hidden></Visibility></TablixMember></TablixMembers></TablixMember>";
        var text = Report(Tablix(Row(Cell()) + Row(Cell("=Sum(Fields!Amount.Value, \"ByGroup\")", "D")), members), Data);
        var group = ((RdlTablix)Read(text).Body.ReportItems[0]).RowMembers[0];
        group.Group!.GroupExpression!.IsExpression.Should().BeTrue();
        group.Members.Should().HaveCount(2);
        group.Members[1].Hidden!.Value.Should().BeFalse();
    }

    [Fact]
    public void A_column_span_covers_the_cells_after_it()
    {
        var spanning = "<TablixCell><CellContents><Textbox Name=\"S\"><Paragraphs><Paragraph><TextRuns><TextRun><Value>wide</Value></TextRun></TextRuns></Paragraph></Paragraphs></Textbox><ColSpan>2</ColSpan></CellContents></TablixCell><TablixCell />";
        var text = Report(Tablix(Row(spanning, Cell()), "<TablixMember />", columns: 3), Data);
        var cells = ((RdlTablix)Read(text).Body.ReportItems[0]).Rows[0].Cells;
        cells.Select(cell => cell.ColSpan).Should().Equal(2, 1, 1);
        cells[1].Contents.Should().BeNull();
    }

    [Fact]
    public void A_rectangle_in_a_cell_holds_items()
    {
        var cell = "<TablixCell><CellContents><Rectangle Name=\"R\"><ReportItems><Textbox Name=\"T\"><Paragraphs><Paragraph><TextRuns><TextRun><Value>=Fields!Name.Value</Value></TextRun></TextRuns></Paragraph></Paragraphs></Textbox></ReportItems></Rectangle></CellContents></TablixCell>";
        var text = Report(Tablix(Row(cell), Detail), Data);
        ((RdlTablix)Read(text).Body.ReportItems[0]).Rows[0].Cells[0].Contents.Should().BeOfType<RdlRectangle>();
    }

    public static TheoryData<string, string, string, string> Refused => new()
    {
        {
            "a column group", Tablix(Row(Cell()), "<TablixMember />", columnMembers: "<TablixMember><Group Name=\"Cols\" /></TablixMember>"),
            "<Group Name=\"Cols\"", "Group"
        },
        {
            "nested column members", Tablix(Row(Cell()), "<TablixMember />", columnMembers: "<TablixMember><TablixMembers><TablixMember /></TablixMembers></TablixMember>"),
            "<TablixMembers><TablixMember /></TablixMembers></TablixMember></TablixMembers></TablixColumnHierarchy>", "TablixMembers"
        },
        {
            "two groups", Tablix(Row(Cell()) + Row(Cell("y", "D")), Detail + "<TablixMember><Group Name=\"Second\" /></TablixMember>"),
            "<Group Name=\"Second\"", "Group"
        },
        {
            "a group inside the group member", Tablix(Row(Cell()), "<TablixMember><Group Name=\"Outer\" /><TablixMembers><TablixMember><Group Name=\"Inner\" /></TablixMember></TablixMembers></TablixMember>"),
            "<Group Name=\"Inner\"", "Group"
        },
        {
            "members in a static member", Tablix(Row(Cell()), "<TablixMember><TablixMembers><TablixMember /></TablixMembers></TablixMember>"),
            "<TablixMembers><TablixMember /></TablixMembers></TablixMember></TablixMembers></TablixRowHierarchy>", "TablixMembers"
        },
        {
            "a third level", Tablix(Row(Cell()), "<TablixMember><Group Name=\"G\" /><TablixMembers><TablixMember><TablixMembers><TablixMember /></TablixMembers></TablixMember></TablixMembers></TablixMember>"),
            "<TablixMembers><TablixMember /></TablixMembers></TablixMember></TablixMembers></TablixMember></TablixMembers></TablixRowHierarchy>", "TablixMembers"
        },
        {
            "two group expressions", Tablix(Row(Cell()), "<TablixMember><Group Name=\"G\"><GroupExpressions><GroupExpression>=Fields!Name.Value</GroupExpression><GroupExpression>=Fields!Amount.Value</GroupExpression></GroupExpressions></Group></TablixMember>"),
            "<GroupExpression>=Fields!Amount", "GroupExpression"
        },
        {
            "a tablix directly in a cell", Tablix(Row("<TablixCell><CellContents><Tablix Name=\"Inner\" /></CellContents></TablixCell>"), "<TablixMember />"),
            "<Tablix Name=\"Inner\"", "Tablix"
        },
        {
            "an image in a cell", Tablix(Row("<TablixCell><CellContents><Image Name=\"I\" /></CellContents></TablixCell>"), "<TablixMember />"),
            "<Image Name=\"I\"", "Image"
        },
        {
            "a group with a filter", Tablix(Row(Cell()), "<TablixMember><Group Name=\"G\"><Filters /></Group></TablixMember>"),
            "<Filters />", "Filters"
        },
    };

    [Theory]
    [MemberData(nameof(Refused))]
    public void Shapes_outside_the_accepted_ones_are_refused_at_their_first_element(string name, string tablix, string marker, string value)
    {
        var text = Report(tablix, Data);
        var problem = Problem(text);
        problem.ShouldBe(RdlErrorCodes.Unsupported.Element, At(text, marker), value);
        problem.Message.Should().NotBeNullOrEmpty(name);
    }

    [Theory]
    [InlineData(2, 1, "TablixColumnHierarchy")]
    [InlineData(1, 2, "TablixRowHierarchy")]
    public void Members_that_do_not_match_the_grid_are_invalid(int columnMembers, int rowMembers, string marker)
    {
        var text = Report(Tablix(Row(Cell()), string.Concat(Enumerable.Repeat("<TablixMember />", rowMembers)), columnMembers: string.Concat(Enumerable.Repeat("<TablixMember />", columnMembers))), Data);
        Problem(text).ShouldBe(RdlErrorCodes.Invalid.Schema, At(text, "<" + marker));
    }

    [Fact]
    public void A_row_with_too_few_cells_is_invalid()
    {
        var text = Report(Tablix(Row(Cell()), "<TablixMember />", columns: 2), Data);
        Problem(text).ShouldBe(RdlErrorCodes.Invalid.Schema, At(text, "<TablixCells>"));
    }

    [Fact]
    public void An_empty_cell_not_covered_by_a_span_is_invalid()
    {
        var text = Report(Tablix(Row("<TablixCell />"), "<TablixMember />"), Data);
        Problem(text).ShouldBe(RdlErrorCodes.Invalid.Schema, At(text, "<TablixCell />"));
    }

    [Fact]
    public void A_span_past_the_last_column_is_invalid()
    {
        var spanning = "<TablixCell><CellContents><Textbox Name=\"S\"><Paragraphs><Paragraph><TextRuns><TextRun><Value>w</Value></TextRun></TextRuns></Paragraph></Paragraphs></Textbox><ColSpan>3</ColSpan></CellContents></TablixCell><TablixCell />";
        var text = Report(Tablix(Row(spanning), "<TablixMember />", columns: 2), Data);
        Problem(text).Code.Should().Be(RdlErrorCodes.Invalid.Schema);
    }

    [Fact]
    public void A_missing_hierarchy_is_invalid_schema()
    {
        var text = Report(Tablix(Row(Cell()), "<TablixMember />").Replace("<TablixRowHierarchy><TablixMembers><TablixMember /></TablixMembers></TablixRowHierarchy>", string.Empty, StringComparison.Ordinal), Data);
        Problem(text).ShouldBe(RdlErrorCodes.Invalid.Schema, At(text, "<Tablix "), "TablixRowHierarchy");
    }

    [Fact]
    public void Tablix_filters_are_read()
    {
        var text = Report(Tablix(Row(Cell()), Detail, extra: "<Filters><Filter><FilterExpression>=Fields!Name.Value</FilterExpression><Operator>Equal</Operator><FilterValues><FilterValue>a</FilterValue></FilterValues></Filter></Filters>"), Data);
        var filter = ((RdlTablix)Read(text).Body.ReportItems[0]).Filters.Single();
        filter.Expression.IsExpression.Should().BeTrue();
        filter.Value.Value.Should().Be("a");
    }

    [Fact]
    public void A_second_filter_value_is_refused()
    {
        var text = Report(Tablix(Row(Cell()), Detail, extra: "<Filters><Filter><FilterExpression>=Fields!Name.Value</FilterExpression><Operator>Equal</Operator><FilterValues><FilterValue>a</FilterValue><FilterValue>b</FilterValue></FilterValues></Filter></Filters>"), Data);
        Problem(text).ShouldBe(RdlErrorCodes.Unsupported.Element, At(text, "<FilterValue>b"), "FilterValue");
    }
}
