using System.Globalization;
using Ave.Extensions.Documents;
using Ave.Extensions.Documents.Core;
using Ave.Extensions.Documents.Fonts;
using Ave.Extensions.Documents.PageModel;
using Ave.Extensions.Documents.Rdl;
using Ave.Extensions.Documents.Rdl.Evaluation;
using Ave.Extensions.Documents.TestSupport;
using Ave.Extensions.ErrorPaths;
using Box = Ave.Extensions.Documents.DocumentModel.Box;
using TextRun = Ave.Extensions.Documents.DocumentModel.TextRun;

namespace UnitTests.Extensions.Documents.Rdl;

/// <summary>
/// Subreports (README of the reference, "How the reference places subreports"): the caller's subreports and their
/// problems (<see cref="RdlErrorCodes.Data.Subreport"/>), the parameters an item passes, the language and the rows of each
/// instance, and the places: the item as large as the subreport's body, what lies under it and right of it moved by that,
/// the containers that widen to hold it, each with the numbers of the reference case it follows.
/// </summary>
public class SubreportTests
{
    private static readonly RdlRenderOptions Options = new() { Fonts = new FontSet([TestFonts.Regular, TestFonts.Bold]) };

    private static string Pt(double value) => value.ToString(CultureInfo.InvariantCulture) + "pt";

    /// <summary>A textbox of Lato 10 pt with a fill, without padding.</summary>
    private static string Text(string name, double left, double top, double width, double height, string colour = "", string value = "x", bool grows = false) =>
        $"<Textbox Name=\"{name}\">{(grows ? "<CanGrow>true</CanGrow>" : string.Empty)}<Paragraphs><Paragraph><TextRuns><TextRun><Value>{value}</Value><Style><FontFamily>Lato</FontFamily></Style></TextRun></TextRuns></Paragraph></Paragraphs>" +
        $"<Top>{Pt(top)}</Top><Left>{Pt(left)}</Left><Height>{Pt(height)}</Height><Width>{Pt(width)}</Width><Style>{(colour.Length > 0 ? $"<BackgroundColor>{colour}</BackgroundColor>" : string.Empty)}</Style></Textbox>";

    /// <summary>A subreport item.</summary>
    private static string Sub(string name, string report, double left, double top, double width, double height, string parameters = "", string more = "") =>
        $"<Subreport Name=\"{name}\"><ReportName>{report}</ReportName>{(parameters.Length > 0 ? $"<Parameters>{parameters}</Parameters>" : string.Empty)}<Top>{Pt(top)}</Top><Left>{Pt(left)}</Left><Height>{Pt(height)}</Height><Width>{Pt(width)}</Width>{more}</Subreport>";

    private static string Pass(string name, string value) => $"<Parameter Name=\"{name}\"><Value>{value}</Value></Parameter>";

    private static string Rectangle(string name, double left, double top, double width, double height, string colour, string items) =>
        $"<Rectangle Name=\"{name}\"><ReportItems>{items}</ReportItems><Top>{Pt(top)}</Top><Left>{Pt(left)}</Left><Height>{Pt(height)}</Height><Width>{Pt(width)}</Width><Style><BackgroundColor>{colour}</BackgroundColor></Style></Rectangle>";

    /// <summary>A String parameter, without a default unless one is given.</summary>
    private static string Parameter(string name, string? fallback = null, string type = "String", bool nullable = false) =>
        $"<ReportParameter Name=\"{name}\"><DataType>{type}</DataType>{(nullable ? "<Nullable>true</Nullable>" : string.Empty)}{(fallback is null ? string.Empty : $"<DefaultValue><Values><Value>{fallback}</Value></Values></DefaultValue>")}</ReportParameter>";

    /// <summary>The dataset <c>Lines</c> (Key, Name), filtered on the parameter <c>Key</c> when <paramref name="filtered"/>.</summary>
    private static string Lines(bool filtered = true) =>
        "<DataSet Name=\"Lines\"><Query><DataSourceName>Local</DataSourceName><CommandText>/* query */</CommandText></Query><Fields><Field Name=\"Key\"><DataField>Key</DataField></Field><Field Name=\"Name\"><DataField>Name</DataField></Field></Fields>" +
        (filtered ? "<Filters><Filter><FilterExpression>=Fields!Key.Value</FilterExpression><Operator>Equal</Operator><FilterValues><FilterValue>=Parameters!Key.Value</FilterValue></FilterValues></Filter></Filters>" : string.Empty) + "</DataSet>";

    private static string RowsSet => "<DataSet Name=\"Rows\"><Query><DataSourceName>Local</DataSourceName><CommandText>/* query */</CommandText></Query><Fields><Field Name=\"Name\"><DataField>Name</DataField></Field></Fields></DataSet>";

    /// <summary>A definition on a page <paramref name="pageWidth"/> wide and 842 pt high with margins of 20 pt.</summary>
    private static string Definition(string items, double width = 480, double height = 300, string colour = "", bool consume = true, string language = "", string parameters = "", string dataSets = "", double pageWidth = 595.276, double pageHeight = 842) =>
        $"""
        <?xml version="1.0" encoding="utf-8"?>
        <Report xmlns="{Rdl.Namespace}" xmlns:rd="http://schemas.microsoft.com/SQLServer/reporting/reportdesigner">
          <ConsumeContainerWhitespace>{(consume ? "true" : "false")}</ConsumeContainerWhitespace>{(language.Length > 0 ? $"<Language>{language}</Language>" : string.Empty)}
          {(dataSets.Length > 0 ? $"<DataSets>{dataSets}</DataSets>" : string.Empty)}
          {(parameters.Length > 0 ? $"<ReportParameters>{parameters}</ReportParameters>" : string.Empty)}
          <Body><ReportItems>{items}</ReportItems><Height>{Pt(height)}</Height><Style>{(colour.Length > 0 ? $"<BackgroundColor>{colour}</BackgroundColor>" : string.Empty)}</Style></Body>
          <Width>{Pt(width)}</Width>
          <Page><PageHeight>{Pt(pageHeight)}</PageHeight><PageWidth>{Pt(pageWidth)}</PageWidth><LeftMargin>20pt</LeftMargin><RightMargin>20pt</RightMargin><TopMargin>20pt</TopMargin><BottomMargin>20pt</BottomMargin></Page>
        </Report>
        """;

    private static RdlReport Read(string text, string name = "main.rdlc")
    {
        var report = RdlReport.Parse(text, name);
        report.IsSuccess.Should().BeTrue(report.IsFailure ? report.Error.ToString() : string.Empty);
        return report.Value;
    }

    private static RdlSubreport Given(string name, string text, params RdlDataSet[] dataSets) => new(name, Read(text, name + ".rdlc"), [.. dataSets]);

    private static RdlDataSet LineRows(params (string Key, string Name)[] rows) => new("Lines", ["Key", "Name"], [.. rows.Select(row => (ValueList<RdlValue>)[row.Key, row.Name])]);

    private static RdlDataSet Rows(int count) => new("Rows", ["Name"], [.. Enumerable.Range(1, count).Select(row => (ValueList<RdlValue>)["r" + row.ToString(CultureInfo.InvariantCulture)])]);

    private static List<Error> Problems(RdlEvaluation evaluation)
    {
        evaluation.Result.IsFailure.Should().BeTrue();
        return [.. evaluation.Result.Error.Parts()];
    }

    private static string Metadata(Error error, string key) => error.Metadata is { } metadata && metadata.TryGetValue(key, out var value) ? value.ToString()! : string.Empty;

    private static List<string> Texts(RdlEvaluation evaluation)
    {
        evaluation.Result.IsSuccess.Should().BeTrue(evaluation.Result.IsFailure ? string.Join(" | ", evaluation.Result.Error.Parts().Select(part => part.Message)) : string.Empty);
        return [.. ReferenceData.Printing(evaluation.Result.Value).Select(box => box.Text)];
    }

    private static Page Render(RdlReport report, RdlData data)
    {
        var rendered = RdlRendering.ToPages(report, data, Options);
        rendered.IsSuccess.Should().BeTrue(rendered.IsFailure ? string.Join(" | ", rendered.Error.Parts().Select(part => part.Message)) : string.Empty);
        return rendered.Value.Output.Pages[0];
    }

    /// <summary>The one fill of a colour on a page, as (left, top, width, height) in points on the page.</summary>
    private static (double Left, double Top, double Width, double Height) Fill(Page page, string colour)
    {
        var color = Hex(colour);
        var area = page.Items.OfType<FillRectangle>().Where(fill => fill.Color == color).Should().ContainSingle(colour).Subject.Area;
        return (Math.Round(area.Origin.X, 3), Math.Round(area.Origin.Y, 3), Math.Round(area.Size.Width, 3), Math.Round(area.Size.Height, 3));
    }

    private static Color Hex(string colour) => new(Convert.ToByte(colour[1..3], 16), Convert.ToByte(colour[3..5], 16), Convert.ToByte(colour[5..7], 16));

    private static IEnumerable<(double Left, double Top, double Width, double Height)> Fills(Page page, string colour)
    {
        var color = Hex(colour);
        return page.Items.OfType<FillRectangle>().Where(fill => fill.Color == color).Select(fill => (Math.Round(fill.Area.Origin.X, 3), Math.Round(fill.Area.Origin.Y, 3), Math.Round(fill.Area.Size.Width, 3), Math.Round(fill.Area.Size.Height, 3)));
    }

    // ---- The caller's subreports and their problems -----------------------------------------------------------------

    [Fact]
    public void A_name_not_given_a_name_given_twice_and_parameters_that_do_not_fit_come_back_together()
    {
        var inner = Definition(Text("I", 0, 0, 50, 20), width: 100, height: 40, parameters: Parameter("Key"));
        var text = Definition(Sub("S1", "Missing", 0, 0, 100, 40) + Sub("S2", "Inner", 0, 50, 100, 40, Pass("Extra", "e")));
        var data = new RdlData { Subreports = [Given("Inner", inner), Given("Inner", inner)] };

        var problems = Problems(RdlEvaluator.Evaluate(Read(text), data));

        problems.Should().OnlyContain(problem => problem.Code == RdlErrorCodes.Data.Subreport);
        problems.Select(problem => problem.Message).Should().BeEquivalentTo(
            "The data gives the subreport 'Inner' twice.",
            "The subreport item 'S1' names the subreport 'Missing', which the data does not give.",
            "The subreport item 'S2' does not pass the parameter 'Key', which the subreport 'Inner' declares without a default.",
            "The subreport item 'S2' passes the parameter 'Extra', which the subreport 'Inner' does not declare.");
        problems.Where(problem => problem.Message.StartsWith("The subreport item", StringComparison.Ordinal)).Select(problem => Metadata(problem, ErrorMetadataKeys.Value)).Should().Equal("S1", "S2", "S2");
        problems.Should().OnlyContain(problem => Metadata(problem, ErrorMetadataKeys.SourceFile) == "main.rdlc");
        var extra = problems.Single(problem => problem.Message.Contains("Extra", StringComparison.Ordinal));
        Metadata(extra, ErrorMetadataKeys.SourceLine).Should().Be(Rdl.At(text, "<Parameter Name=\"Extra\"").Line.ToString(CultureInfo.InvariantCulture));
    }

    [Fact]
    public void Null_and_nameless_subreports_and_one_without_a_definition_are_refused()
    {
        var data = new RdlData { Subreports = [null!, new RdlSubreport(null!, Read(Definition(string.Empty)), []), new RdlSubreport("S", null!, [])] };
        Problems(RdlEvaluator.Evaluate(Read(Definition(string.Empty)), data)).Select(problem => problem.Message).Should().Equal(
            "The data gives a subreport that is null.", "The data gives a subreport without a name.", "The data gives the subreport 'S' without a definition.");
    }

    [Fact]
    public void A_value_a_parameter_does_not_take_is_one_problem_however_many_rows_pass_it()
    {
        var inner = Definition(Text("I", 0, 0, 50, 20, value: "=Parameters!Key.Value"), width: 100, height: 20, parameters: Parameter("Key") + Parameter("Count", type: "Integer", fallback: "1"));
        var cell = $"<TablixCell><CellContents>{Sub("S", "Inner", 0, 0, 100, 20, Pass("Key", "=Nothing") + Pass("Count", "=Fields!Name.Value"))}</CellContents></TablixCell>";
        var table = "<Tablix Name=\"T\"><TablixBody><TablixColumns><TablixColumn><Width>100pt</Width></TablixColumn></TablixColumns><TablixRows><TablixRow><Height>20pt</Height><TablixCells>" + cell +
            "</TablixCells></TablixRow></TablixRows></TablixBody><TablixColumnHierarchy><TablixMembers><TablixMember /></TablixMembers></TablixColumnHierarchy><TablixRowHierarchy><TablixMembers><TablixMember><Group Name=\"Details\" /></TablixMember></TablixMembers></TablixRowHierarchy><DataSetName>Rows</DataSetName><Top>0pt</Top><Left>0pt</Left><Height>20pt</Height><Width>100pt</Width></Tablix>";
        var data = new RdlData { DataSets = [Rows(3)], Subreports = [Given("Inner", inner)] };

        var problems = Problems(RdlEvaluator.Evaluate(Read(Definition(table, dataSets: RowsSet)), data));

        problems.Select(problem => problem.Message).Should().BeEquivalentTo(
            "The subreport item 'S' gives the parameter 'Key' of the subreport 'Inner' a null, but it is not Nullable.",
            "The subreport item 'S' gives the parameter 'Count' of the subreport 'Inner' 'r1', which is no whole number of 32 bits.",
            "The subreport item 'S' gives the parameter 'Count' of the subreport 'Inner' 'r2', which is no whole number of 32 bits.",
            "The subreport item 'S' gives the parameter 'Count' of the subreport 'Inner' 'r3', which is no whole number of 32 bits.");
        problems.Should().OnlyContain(problem => problem.Code == RdlErrorCodes.Data.Subreport);
    }

    [Fact]
    public void A_failing_value_in_a_subreport_is_Data_Expression_naming_the_subreport_and_its_file()
    {
        var inner = Definition(Text("Bad", 0, 0, 50, 20, value: "=Parameters!Key.Value * 2"), width: 100, height: 20, parameters: Parameter("Key", "k"));
        var data = new RdlData { Subreports = [Given("Inner", inner)] };

        var generated = RdlBoxGenerator.Generate(Read(Definition(Sub("S", "Inner", 0, 0, 100, 20) + Sub("T", "Inner", 0, 30, 100, 20))), data, new RdlBoxOptions { Fonts = Options.Fonts });

        var part = generated.Error.Parts().Should().ContainSingle("one problem, however many instances share it").Subject;
        part.Code.Should().Be(RdlErrorCodes.Data.Expression);
        part.Message.Should().StartWith("The value of 'Bad' in the subreport 'Inner' fails on the data");
        Metadata(part, ErrorMetadataKeys.SourceFile).Should().Be("Inner.rdlc");
    }

    [Fact]
    public void A_subreport_s_data_problems_name_it_in_its_own_file()
    {
        var inner = Definition(Text("I", 0, 0, 50, 20, value: "=First(Fields!Name.Value)"), width: 100, height: 20, dataSets: Lines(filtered: false));
        var problems = Problems(RdlEvaluator.Evaluate(Read(Definition(Sub("S", "Inner", 0, 0, 100, 20))), new RdlData { Subreports = [Given("Inner", inner)] }));
        var part = problems.Should().ContainSingle().Subject;
        part.Code.Should().Be(RdlErrorCodes.Data.DataSet);
        part.Message.Should().Be("In the subreport 'Inner': The report uses the dataset 'Lines', which the data does not give.");
        Metadata(part, ErrorMetadataKeys.SourceFile).Should().Be("Inner.rdlc");
    }

    [Fact]
    public void A_filter_that_compares_types_that_do_not_compare_ends_the_evaluation_at_the_subreport()
    {
        // As in the main report (data-filter-constant-int32): an Int32 key against a String parameter, found through the
        // subreport's index of its rows as by the walk over them.
        var inner = Definition(Text("I", 0, 0, 50, 20, value: "=First(Fields!Name.Value)"), width: 100, height: 20, parameters: Parameter("Key", "1"), dataSets: Lines());
        var keys = new RdlDataSet("Lines", ["Key", "Name"], [[1, "a"], [2, "b"]]);
        var problem = Problems(RdlEvaluator.Evaluate(Read(Definition(Sub("S", "Inner", 0, 0, 100, 20) + Sub("T", "Inner", 0, 30, 100, 20))), new RdlData { Subreports = [Given("Inner", inner, keys)] })).Should().ContainSingle().Subject;
        problem.Code.Should().Be(RdlErrorCodes.Invalid.Expression);
        problem.Message.Should().Be("In the subreport 'Inner': The filter of the dataset 'Lines' compares data of types Integer and String, which do not compare.");
        Metadata(problem, ErrorMetadataKeys.SourceFile).Should().Be("Inner.rdlc");
    }

    [Fact]
    public void A_subreport_s_items_are_placed_in_its_own_file()
    {
        var inner = Definition(Text("I", 0, 0, 50, 20).Replace("<FontFamily>Lato</FontFamily>", "<FontFamily>Nowhere</FontFamily>", StringComparison.Ordinal), width: 100, height: 20);
        var generated = RdlBoxGenerator.Generate(Read(Definition(Sub("S", "Inner", 0, 0, 100, 20))), new RdlData { Subreports = [Given("Inner", inner)] }, new RdlBoxOptions { Fonts = Options.Fonts });
        var part = generated.Error.Parts().Should().ContainSingle().Subject;
        part.Code.Should().Be(FontErrorCodes.NotFound);
        Metadata(part, ErrorMetadataKeys.SourceFile).Should().Be("Inner.rdlc");
    }

    [Fact]
    public void A_subreport_that_holds_itself_at_any_depth_is_refused()
    {
        var self = Definition(Sub("Again", "Self", 0, 0, 100, 20), width: 100, height: 20);
        var a = Definition(Sub("ToB", "B", 0, 0, 100, 20), width: 100, height: 20);
        var b = Definition(Sub("ToA", "A", 0, 0, 100, 20), width: 100, height: 20);
        var data = new RdlData { Subreports = [Given("Self", self), Given("A", a), Given("B", b)] };

        var problems = Problems(RdlEvaluator.Evaluate(Read(Definition(Sub("S", "Self", 0, 0, 100, 20) + Sub("T", "A", 0, 30, 100, 20))), data));

        problems.Select(problem => (problem.Code, Metadata(problem, ErrorMetadataKeys.Value), Metadata(problem, ErrorMetadataKeys.SourceFile))).Should().BeEquivalentTo(
            [(RdlErrorCodes.Data.Subreport, "Again", "Self.rdlc"), (RdlErrorCodes.Data.Subreport, "ToA", "B.rdlc")]);
        problems.Should().OnlyContain(problem => problem.Message.Contains("a subreport cannot hold itself", StringComparison.Ordinal));
    }

    [Fact]
    public void Subreports_nest_sixteen_levels_deep_and_no_deeper()
    {
        RdlData Chain(int levels) => new()
        {
            Subreports = [.. Enumerable.Range(1, levels).Select(level => Given("L" + level.ToString(CultureInfo.InvariantCulture),
                Definition(level < levels ? Sub("To" + (level + 1).ToString(CultureInfo.InvariantCulture), "L" + (level + 1).ToString(CultureInfo.InvariantCulture), 0, 0, 100, 20) : Text("Last", 0, 0, 50, 20, value: "deep"), width: 100, height: 20)))],
        };
        var main = Read(Definition(Sub("S", "L1", 0, 0, 100, 20)));

        RdlEvaluator.MaxSubreportDepth.Should().Be(16);
        Texts(RdlEvaluator.Evaluate(main, Chain(16))).Should().Equal("deep");
        var problem = Problems(RdlEvaluator.Evaluate(main, Chain(17))).Should().ContainSingle().Subject;
        problem.Code.Should().Be(RdlErrorCodes.Data.Subreport);
        problem.Message.Should().Contain("at most 16 levels of subreports");
    }

    // ---- Parameters, rows, language ----------------------------------------------------------------------------------

    [Fact]
    public void A_parameter_takes_a_constant_the_parent_s_parameter_a_field_of_the_row_or_its_default_and_filters_the_rows()
    {
        // sub-param-values, sub-param-default: each instance with the rows of its key.
        var inner = Definition(Text("K", 0, 0, 50, 20, value: "=\"key \" &amp; Parameters!Key.Value &amp; \": \" &amp; CStr(CountRows(\"Lines\"))"), width: 100, height: 20, parameters: Parameter("Key", "r2"), dataSets: Lines());
        var lines = LineRows(("r1", "a"), ("r2", "b"), ("r2", "c"), ("r3", "d"), ("r3", "e"), ("R3", "f"));
        var text = Definition(
            Sub("Constant", "Inner", 0, 0, 100, 20, Pass("Key", "r1")) + Sub("Parent", "Inner", 0, 30, 100, 20, Pass("Key", "=Parameters!Title.Value"))
            + Sub("Default", "Inner", 0, 60, 100, 20) + Sub("First", "Inner", 0, 90, 100, 20, Pass("Key", "=First(Fields!Name.Value, \"Rows\")")),
            parameters: Parameter("Title"), dataSets: RowsSet);
        var data = new RdlData { DataSets = [Rows(2)], Parameters = [new RdlParameter("Title", "r3")], Subreports = [Given("Inner", inner, lines)] };

        Texts(RdlEvaluator.Evaluate(Read(text), data)).Should().Equal("key r1: 1", "key r3: 3", "key r2: 2", "key r1: 1");
    }

    /// <summary>A textbox that prints 1234 with the format <c>n2</c>.</summary>
    private static string Number(string name) => Text(name, 0, 0, 80, 20, value: "=1234").Replace("<FontFamily>Lato</FontFamily>", "<FontFamily>Lato</FontFamily><Format>n2</Format>", StringComparison.Ordinal);

    [Fact]
    public void A_subreport_without_a_language_prints_in_the_main_report_s_also_inside_another()
    {
        // sub-language, sub-language-nested, sub-language-none (thread culture plays no part).
        var plain = Definition(Number("P"), width: 100, height: 20);
        var english = Definition(Sub("Inside", "Plain", 0, 0, 100, 20), width: 100, height: 20, language: "en-US");
        var data = new RdlData { Subreports = [Given("Plain", plain), Given("English", english)] };
        var items = Sub("A", "Plain", 0, 0, 100, 20) + Sub("B", "English", 0, 30, 100, 20);

        Texts(RdlEvaluator.Evaluate(Read(Definition(items, language: "nl-NL")), data)).Should().Equal("1.234,00", "1.234,00");
        Texts(RdlEvaluator.Evaluate(Read(Definition(items)), data)).Should().Equal("1,234.00", "1,234.00");
        var ownEnglish = Definition(Number("E"), width: 100, height: 20, language: "en-US");
        Texts(RdlEvaluator.Evaluate(Read(Definition(Sub("C", "Own", 0, 0, 100, 20), language: "nl-NL")), new RdlData { Subreports = [Given("Own", ownEnglish)] })).Should().Equal("1,234.00");
    }

    [Fact]
    public void A_subreport_whose_datasets_all_have_no_rows_prints_nothing_one_given_none_prints()
    {
        // sub-body-no-rows, sub-nodata-both-empty, -one-empty, sub-body-place (no dataset), sub-body-empty (a filter
        // that leaves no row is not "no rows").
        var inner = Definition(Text("Static", 0, 0, 50, 20, value: "static"), width: 100, height: 20, parameters: Parameter("Key", "none"), dataSets: Lines() + Lines(false).Replace("\"Lines\"", "\"Other\"", StringComparison.Ordinal));
        var empty = new RdlDataSet("Lines", ["Key", "Name"], []);
        var other = new RdlDataSet("Other", ["Key", "Name"], []);
        RdlEvaluatedSubreport Instance(params RdlDataSet[] dataSets) =>
            (RdlEvaluatedSubreport)RdlEvaluator.Evaluate(Read(Definition(Sub("S", "Inner", 0, 0, 100, 20))), new RdlData { Subreports = [Given("Inner", inner, dataSets)] }).Result.Value.Body[0];

        Instance(empty, other).NoRows.Should().BeTrue();
        Instance(empty, other).Body.Should().BeEmpty();
        Instance().NoRows.Should().BeFalse();
        Instance(LineRows(("k", "a")), other).NoRows.Should().BeFalse();
        Instance(LineRows(("k", "a")), other).Body.Should().ContainSingle("the filter leaves no row, the body prints");
    }

    // ---- Places ------------------------------------------------------------------------------------------------------

    private const string BodyFill = "#E0E0A0";

    private static string Inner(double width, double height, string items = "") => Definition(items.Length > 0 ? items : Text("I1", 10, 5, 100, 20, "#E0A0E0"), width: width, height: height, colour: BodyFill);

    [Fact]
    public void The_item_takes_the_body_s_size_and_moves_what_lies_under_it_and_right_of_it()
    {
        // sub-body-place: the body 150 × 60 at the item's corner 120, 60; B from 150 to 130, C and D from 340 to 290.
        var main = Definition(Sub("S", "Inner", 100, 40, 200, 80) + Text("B", 100, 130, 100, 20, "#A0E0E0") + Text("C", 320, 40, 100, 20, "#A0A0E0") + Text("D", 320, 130, 100, 20, "#E0A0A0"));
        var page = Render(Read(main), new RdlData { Subreports = [Given("Inner", Inner(150, 60))] });

        Fill(page, BodyFill).Should().Be((120, 60, 150, 60));
        Fill(page, "#A0E0E0").Top.Should().Be(130);
        Fill(page, "#A0A0E0").Left.Should().Be(290);
        Fill(page, "#E0A0A0").Should().Be((290, 130, 100, 20));

        // sub-body-high, sub-body-wide: a body 120 high moves B to 190, one 300 wide moves C to 440.
        Fill(Render(Read(main), new RdlData { Subreports = [Given("Inner", Inner(150, 120))] }), "#A0E0E0").Top.Should().Be(190);
        Fill(Render(Read(main), new RdlData { Subreports = [Given("Inner", Inner(300, 60))] }), "#A0A0E0").Left.Should().Be(440);
    }

    [Fact]
    public void An_item_moves_across_by_the_rightmost_item_that_ends_left_of_it()
    {
        // sub-body-across: the body 100 wider moves R1, R2 and R4 from 330 to 420 (90: R3, which does not move, ends at
        // 330 too); R1 lies wholly above the subreport; R5, which overlaps it by 10, stays at 310; R3 stays at 270.
        // sub-body-across-narrow: a body of Width 100 whose item ends at 120 is 120 wide, and R1 stays.
        var items = Sub("S", "Inner", 100, 40, 200, 80) + Text("R1", 310, 0, 60, 20, "#A00000") + Text("R2", 310, 50, 60, 20, "#A0A000")
            + Text("R3", 250, 130, 60, 20, "#00A000") + Text("R4", 310, 200, 60, 20, "#00A0A0") + Text("R5", 290, 90, 60, 20, "#0000A0");
        var page = Render(Read(Definition(items)), new RdlData { Subreports = [Given("Inner", Inner(300, 60, Text("I1", 10, 5, 100, 20, "#E0A0E0")))] });

        new[] { "#A00000", "#A0A000", "#00A0A0" }.Select(colour => Fill(page, colour).Left).Should().Equal(420, 420, 420);
        Fill(page, "#0000A0").Left.Should().Be(310);
        Fill(page, "#00A000").Left.Should().Be(270);

        var narrow = Render(Read(Definition(items)), new RdlData { Subreports = [Given("Inner", Inner(100, 60, Text("I1", 20, 5, 100, 20, "#E0A0E0")))] });
        Fill(narrow, BodyFill).Width.Should().Be(120);
        Fill(narrow, "#A00000").Left.Should().Be(330);
    }

    [Fact]
    public void A_table_as_wide_as_its_columns_moves_nothing_across()
    {
        // sub-side-table-width: only a subreport, or a container that widens to hold one, moves items across.
        var cell = "<TablixCell><CellContents>" + Text("Cell", 0, 0, 100, 20, "#C0C0C0").Replace("<Top>0pt</Top><Left>0pt</Left><Height>20pt</Height><Width>100pt</Width>", string.Empty, StringComparison.Ordinal) + "</CellContents></TablixCell>";
        var table = "<Tablix Name=\"T\"><TablixBody><TablixColumns><TablixColumn><Width>200pt</Width></TablixColumn></TablixColumns><TablixRows><TablixRow><Height>20pt</Height><TablixCells>" + cell +
            "</TablixCells></TablixRow></TablixRows></TablixBody><TablixColumnHierarchy><TablixMembers><TablixMember /></TablixMembers></TablixColumnHierarchy><TablixRowHierarchy><TablixMembers><TablixMember /></TablixMembers></TablixRowHierarchy><DataSetName>Rows</DataSetName><Top>0pt</Top><Left>0pt</Left><Height>20pt</Height><Width>400pt</Width></Tablix>";
        var page = Render(Read(Definition(table + Text("C1", 420, 0, 50, 20, "#A00000"), dataSets: RowsSet)), new RdlData { DataSets = [Rows(1)] });
        Fill(page, "#A00000").Left.Should().Be(440);
    }

    [Fact]
    public void A_rectangle_widens_to_hold_a_wider_subreport_by_the_main_report_s_rule()
    {
        // sub-wide-rect: the body 250 wide in an item of 100 moves Y in the rectangle from 140 to 290; the rectangle ends at
        // 350, not 220, and X right of it moves from 240 to 370. With ConsumeContainerWhitespace false
        // (sub-wide-rect-consume-false) Y moves by 150, the rectangle ends at 370 and X moves to 390, and the body widens
        // by as much: on a page wide enough it prints.
        var inner = Inner(250, 40, Text("I3", 150, 5, 100, 20, "#E0A0E0"));
        var rectangle = Rectangle("R", 0, 0, 200, 60, "#C0C0C0", Sub("S", "Inner", 10, 10, 100, 40) + Text("Y", 120, 10, 60, 20, "#A0A000"));
        var items = rectangle + Text("X", 220, 40, 60, 20, "#A00000");
        var data = new RdlData { Subreports = [Given("Inner", inner)] };

        var page = Render(Read(Definition(items)), data);
        Fill(page, "#A0A000").Left.Should().Be(290);
        Fill(page, "#C0C0C0").Width.Should().Be(330);
        Fill(page, "#A00000").Left.Should().Be(370);

        var apart = Render(Read(Definition(items, consume: false, pageWidth: 1000)), data);
        Fill(apart, "#A0A000").Left.Should().Be(290);
        Fill(apart, "#C0C0C0").Width.Should().Be(350);
        Fill(apart, "#A00000").Left.Should().Be(390);

        var refused = RdlRendering.ToPages(Read(Definition(items, width: 480, consume: false)), data, Options);
        refused.Error.Parts().Should().ContainSingle().Which.Code.Should().Be(RdlErrorCodes.Unsupported.Layout);
    }

    /// <summary>A table over <c>Rows</c> whose detail row (30 high) holds the subreport <c>Inner</c> in its second column
    /// (<paramref name="column"/> wide), passing the row's name as <c>Key</c>, and a third column of 60 with a fill.</summary>
    private static string CellTable(double column, string more = "") =>
        "<Tablix Name=\"T\"><TablixBody><TablixColumns><TablixColumn><Width>60pt</Width></TablixColumn><TablixColumn><Width>" + Pt(column) + "</Width></TablixColumn><TablixColumn><Width>60pt</Width></TablixColumn></TablixColumns><TablixRows><TablixRow><Height>30pt</Height><TablixCells>"
        + "<TablixCell><CellContents>" + Text("Name", 0, 0, 60, 30, "#C0C0C0", "=Fields!Name.Value").Replace("<Top>0pt</Top><Left>0pt</Left><Height>30pt</Height><Width>60pt</Width>", string.Empty, StringComparison.Ordinal) + "</CellContents></TablixCell>"
        + "<TablixCell><CellContents><Subreport Name=\"S\"><ReportName>Inner</ReportName><Parameters>" + Pass("Key", "=Fields!Name.Value") + "</Parameters>" + more + "</Subreport></CellContents></TablixCell>"
        + "<TablixCell><CellContents>" + Text("Third", 0, 0, 60, 30, "#A00000").Replace("<Top>0pt</Top><Left>0pt</Left><Height>30pt</Height><Width>60pt</Width>", string.Empty, StringComparison.Ordinal) + "</CellContents></TablixCell>"
        + "</TablixCells></TablixRow></TablixRows></TablixBody><TablixColumnHierarchy><TablixMembers><TablixMember /><TablixMember /><TablixMember /></TablixMembers></TablixColumnHierarchy><TablixRowHierarchy><TablixMembers><TablixMember><Group Name=\"Details\" /></TablixMember></TablixMembers></TablixRowHierarchy><DataSetName>Rows</DataSetName><Top>0pt</Top><Left>0pt</Left><Height>30pt</Height><Width>" + Pt(120 + column) + "</Width></Tablix>";

    /// <summary>The subreport of <see cref="CellTable"/>: a table of one row per line of its key (20 high, or a line of
    /// three text lines), hidden when it has none, in a body <paramref name="width"/> wide and 20 high.</summary>
    private static string CellInner(double width, string extra = "")
    {
        var table = "<Tablix Name=\"Lines\"><TablixBody><TablixColumns><TablixColumn><Width>" + Pt(width) + "</Width></TablixColumn></TablixColumns><TablixRows><TablixRow><Height>20pt</Height><TablixCells><TablixCell><CellContents>"
            + Text("Line", 0, 0, width, 20, "#E0E020", "=Fields!Name.Value", grows: true).Replace($"<Top>0pt</Top><Left>0pt</Left><Height>20pt</Height><Width>{Pt(width)}</Width>", string.Empty, StringComparison.Ordinal).Replace("<Style><BackgroundColor>", "<Style><PaddingTop>2pt</PaddingTop><PaddingBottom>2pt</PaddingBottom><BackgroundColor>", StringComparison.Ordinal)
            + "</CellContents></TablixCell></TablixCells></TablixRow></TablixRows></TablixBody><TablixColumnHierarchy><TablixMembers><TablixMember /></TablixMembers></TablixColumnHierarchy><TablixRowHierarchy><TablixMembers><TablixMember><Group Name=\"Details\" /></TablixMember></TablixMembers></TablixRowHierarchy><DataSetName>Lines</DataSetName><Top>0pt</Top><Left>0pt</Left><Height>20pt</Height><Width>" + Pt(width) + "</Width><Visibility><Hidden>=(CountRows() = 0)</Hidden></Visibility></Tablix>";
        return Definition(table + extra, width: width, height: 20, colour: BodyFill, parameters: Parameter("Key"), dataSets: Lines());
    }

    private static readonly RdlDataSet CellLines = LineRows(("r1", "a"), ("r2", "b"), ("r2", "c"), ("r4", "d\ne\nf"));

    [Fact]
    public void In_a_cell_the_row_is_as_high_as_the_body_and_the_body_keeps_its_own_width()
    {
        // sub-table-rows: rows of 30 whose instances hold one, two, no and one three-line row are 30, 40, 30 and 46.552
        // high; a body 150 wide keeps its width in a cell of 160; an empty instance prints nothing.
        var page = Render(Read(Definition(CellTable(160), dataSets: RowsSet)), new RdlData { DataSets = [Rows(4)], Subreports = [Given("Inner", CellInner(150), CellLines)] });

        Fills(page, "#C0C0C0").Select(fill => fill.Height).Should().Equal(30, 40, 30, 46.552);
        Fills(page, BodyFill).Where(fill => fill.Height > 0).Select(fill => (fill.Left, fill.Width, fill.Height)).Should().Equal((80, 150, 20), (80, 150, 40), (80, 150, 46.552));
        Fills(page, "#A00000").Select(fill => fill.Left).Should().OnlyContain(left => left == 240);
    }

    [Fact]
    public void A_column_widens_to_its_widest_instance_on_every_row_and_moves_the_columns_after_it()
    {
        // sub-wide-cell: every body 200 wide in a column of 160: the column is 200 on every row, the third column moves
        // from 240 to 280. sub-wide-cell-mixed: an item W (200 to 260) shown for r2 only makes that body 260 and the column
        // 260 on every row; an item hidden in an instance does not widen it.
        var data = new RdlData { DataSets = [Rows(3)], Subreports = [Given("Inner", CellInner(200), CellLines)] };
        Fills(Render(Read(Definition(CellTable(160), dataSets: RowsSet)), data), "#A00000").Select(fill => fill.Left).Should().Equal(280, 280, 280);

        var shownForR2 = Text("W", 200, 0, 60, 20, "#20E0E0").Replace("</Textbox>", "<Visibility><Hidden>=Not (Parameters!Key.Value = \"r2\")</Hidden></Visibility></Textbox>", StringComparison.Ordinal);
        var mixed = new RdlData { DataSets = [Rows(3)], Subreports = [Given("Inner", CellInner(200, shownForR2), CellLines)] };
        var page = Render(Read(Definition(CellTable(160), dataSets: RowsSet)), mixed);
        Fills(page, "#A00000").Select(fill => fill.Left).Should().Equal(340, 340, 340);
        Fills(page, BodyFill).Where(fill => fill.Height > 0).Select(fill => fill.Width).Should().Equal(200, 260);
    }

    [Fact]
    public void The_main_report_s_ConsumeContainerWhitespace_rules_the_body()
    {
        // sub-consume-inner-false: a body of 100 whose box grows to end at 76.552 stays 100 when the main report says true,
        // whatever the definition says; sub-consume-parent-false: 126.552 when the main report says false.
        var growing = Text("G", 0, 30, 100, 20, "#E0A0E0", "a&#10;b&#10;c", grows: true).Replace("<Style><BackgroundColor>", "<Style><PaddingTop>2pt</PaddingTop><PaddingBottom>2pt</PaddingBottom><BackgroundColor>", StringComparison.Ordinal);
        RdlSubreport Inner(bool consume) => Given("Inner", Definition(growing, width: 150, height: 100, colour: BodyFill, consume: consume));

        Fill(Render(Read(Definition(Sub("S", "Inner", 0, 0, 150, 100))), new RdlData { Subreports = [Inner(false)] }), BodyFill).Height.Should().Be(100);
        Fill(Render(Read(Definition(Sub("S", "Inner", 0, 0, 150, 100), consume: false)), new RdlData { Subreports = [Inner(true)] }), BodyFill).Height.Should().BeApproximately(126.552, 0.001);
    }

    // ---- Bounded work ------------------------------------------------------------------------------------------------

    [Fact]
    public void A_subreport_per_row_takes_work_linear_in_the_rows()
    {
        // Every instance gets the subreport's whole dataset and filters it on its key: found by the key's value, not by a
        // walk over every row per instance.
        var inner = Definition(Text("K", 0, 0, 50, 20, value: "=First(Fields!Name.Value)"), width: 100, height: 20, parameters: Parameter("Key"), dataSets: Lines());
        long Steps(int rows)
        {
            var table = CellTable(160);
            var lines = new RdlDataSet("Lines", ["Key", "Name"], [.. Enumerable.Range(1, rows).Select(row => (ValueList<RdlValue>)["r" + row.ToString(CultureInfo.InvariantCulture), "n"])]);
            var evaluation = RdlEvaluator.Evaluate(Read(Definition(table, dataSets: RowsSet)), new RdlData { DataSets = [Rows(rows)], Subreports = [Given("Inner", inner, lines)] });
            evaluation.Result.IsSuccess.Should().BeTrue();
            return evaluation.Steps;
        }

        var small = Steps(1_000);
        var large = Steps(10_000);
        large.Should().BeLessThan(small * 12, "ten times the rows take about ten times the work ({0} against {1})", large, small);
    }

    // ---- Second set: the instance cap, the language tag, the datasets that count, the choices ------------------------

    /// <summary>Subreports <c>L1</c> … <c>L{levels}</c>, each holding the next three times; the last prints a text, from
    /// an empty dataset when <paramref name="noRows"/>.</summary>
    private static RdlData FanOut(int levels, bool noRows)
    {
        string Name(int level) => "L" + level.ToString(CultureInfo.InvariantCulture);
        var given = Enumerable.Range(1, levels - 1).Select(level => Given(Name(level),
            Definition(string.Concat(Enumerable.Range(0, 3).Select(i => Sub("To" + i.ToString(CultureInfo.InvariantCulture), Name(level + 1), 0, 22 * i, 100, 20))), width: 100, height: 66))).ToList();
        given.Add(noRows
            ? Given(Name(levels), Definition(Text("Last", 0, 0, 50, 20, value: "=First(Fields!Name.Value)"), width: 100, height: 20, dataSets: Lines(false)), new RdlDataSet("Lines", ["Key", "Name"], []))
            : Given(Name(levels), Definition(Text("Last", 0, 0, 50, 20), width: 100, height: 20)));
        return new RdlData { Subreports = [.. given] };
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Subreport_instances_are_counted_as_work_and_refused_past_the_cap(bool noRows)
    {
        // Twelve levels of three: 3^11 = 177 147 instances of the last subreport from a definition of a few kilobytes.
        var main = Read(Definition(Sub("S", "L1", 0, 0, 100, 20)));
        var evaluation = RdlEvaluator.Evaluate(main, FanOut(12, noRows));

        var problem = Problems(evaluation).Should().ContainSingle().Subject;
        problem.Code.Should().Be(RdlErrorCodes.Data.Subreport);
        problem.Message.Should().EndWith("would be subreport instance 100001; at most 100000 subreport instances are evaluated.");
        Metadata(problem, ErrorMetadataKeys.SourceFile).Should().StartWith("L");
        RdlEvaluator.MaxSubreportInstances.Should().Be(100_000);
        evaluation.Steps.Should().BeGreaterThan(RdlEvaluator.MaxSubreportInstances, "every instance is work").And.BeLessThan(4 * RdlEvaluator.MaxSubreportInstances, "the evaluation stops at the cap");

        // Below the cap the same shape prints: 3^9 instances of the last one.
        var small = RdlEvaluator.Evaluate(main, FanOut(10, noRows));
        small.Result.IsSuccess.Should().BeTrue();
        // One step per instance (1 + 3 + … + 3^9) and one per item evaluated (the main report's one, three in every
        // instance of L1 to L9, the text of every instance of L10 that has rows), and a few for the expressions.
        var instances = (Power(10) - 1) / 2;
        var items = 1 + (3 * ((Power(9) - 1) / 2)) + (noRows ? 0 : Power(9));
        small.Steps.Should().BeInRange(instances + items, instances + items + 10);
    }

    private static long Power(int exponent)
    {
        var value = 1L;
        for (var i = 0; i < exponent; i++)
        {
            value *= 3;
        }

        return value;
    }

    private static IEnumerable<(Box Box, string Text)> Paragraphs(Box box)
    {
        foreach (var child in box.Children)
        {
            if (child is TextRun run)
            {
                yield return (box, run.Text);
            }
            else if (child is Box inner)
            {
                foreach (var found in Paragraphs(inner))
                {
                    yield return found;
                }
            }
        }
    }

    [Fact]
    public void The_text_of_a_subreport_without_a_language_carries_the_main_report_s_language_inside_one_with_its_own()
    {
        // sub-language-nested: the text prints in the main report's format, and its paragraph says so.
        var plain = Definition(Number("P"), width: 100, height: 20);
        var english = Definition(Sub("Inside", "Plain", 0, 0, 100, 20) + Number("E").Replace("<Top>0pt</Top>", "<Top>30pt</Top>", StringComparison.Ordinal), width: 100, height: 60, language: "en-US");
        var data = new RdlData { Subreports = [Given("Plain", plain), Given("English", english)] };

        var boxes = RdlBoxGenerator.Generate(Read(Definition(Sub("B", "English", 0, 0, 100, 60), language: "nl-NL")), data, new RdlBoxOptions { Fonts = Options.Fonts });

        boxes.IsSuccess.Should().BeTrue(boxes.IsFailure ? boxes.Error.Message : string.Empty);
        Paragraphs(boxes.Value.Document.Root).Select(found => (found.Text, found.Box.Language)).Should().BeEquivalentTo([("1.234,00", "nl-NL"), ("1,234.00", "en-US")]);
    }

    [Fact]
    public void Only_the_datasets_the_subreport_declares_decide_whether_it_has_no_rows()
    {
        // A subreport without datasets prints (sub-body-place), also when the caller gives it one it does not declare;
        // a declared dataset without rows is no rows, whatever undeclared one has rows.
        var none = Definition(Text("Static", 0, 0, 50, 20, value: "static"), width: 100, height: 20);
        var declared = Definition(Text("Static", 0, 0, 50, 20, value: "static"), width: 100, height: 20, dataSets: Lines(false));
        RdlEvaluatedSubreport Instance(string definition, params RdlDataSet[] dataSets) =>
            (RdlEvaluatedSubreport)RdlEvaluator.Evaluate(Read(Definition(Sub("S", "Inner", 0, 0, 100, 20))), new RdlData { Subreports = [Given("Inner", definition, dataSets)] }).Result.Value.Body[0];
        var emptyLines = new RdlDataSet("Lines", ["Key", "Name"], []);
        var otherRows = new RdlDataSet("Other", ["Key", "Name"], [["k", "a"]]);

        Instance(none, emptyLines).NoRows.Should().BeFalse();
        Instance(declared, emptyLines, otherRows).NoRows.Should().BeTrue();
        Instance(declared, LineRows(("k", "a"))).NoRows.Should().BeFalse();
    }

    [Fact]
    public void A_parameter_passed_twice_by_one_item_is_refused()
    {
        var inner = Definition(Text("I", 0, 0, 50, 20), width: 100, height: 20, parameters: Parameter("Key"));
        var text = Definition(Sub("S", "Inner", 0, 0, 100, 20, Pass("Key", "a") + Pass("Key", "b")));
        var problem = Problems(RdlEvaluator.Evaluate(Read(text), new RdlData { Subreports = [Given("Inner", inner)] })).Should().ContainSingle().Subject;
        problem.Code.Should().Be(RdlErrorCodes.Data.Subreport);
        problem.Message.Should().Be("The subreport item 'S' passes the parameter 'Key' 2 times.");
    }

    [Fact]
    public void A_problem_of_an_instance_comes_with_the_failing_values_of_the_same_pass()
    {
        var inner = Definition(Text("I", 0, 0, 50, 20), width: 100, height: 20, parameters: Parameter("Key"));
        var text = Definition(Text("Bad", 0, 0, 50, 20, value: "=\"a\" * 2") + Sub("S", "Inner", 0, 30, 100, 20, Pass("Key", "=Nothing")));
        Problems(RdlEvaluator.Evaluate(Read(text), new RdlData { Subreports = [Given("Inner", inner)] })).Select(problem => problem.Code)
            .Should().BeEquivalentTo([RdlErrorCodes.Data.Expression, RdlErrorCodes.Data.Subreport]);
    }

    [Fact]
    public void The_rows_an_instance_finds_by_its_key_are_counted_as_work()
    {
        // The index of a subreport's rows: each row filed once, each row an instance finds once more.
        var inner = Definition(Text("K", 0, 0, 50, 20, value: "=First(Fields!Name.Value)"), width: 100, height: 20, parameters: Parameter("Key", "k"), dataSets: Lines());
        long Steps(int rows) => RdlEvaluator.Evaluate(Read(Definition(Sub("S", "Inner", 0, 0, 100, 20))),
            new RdlData { Subreports = [Given("Inner", inner, new RdlDataSet("Lines", ["Key", "Name"], [.. Enumerable.Range(0, rows).Select(_ => (ValueList<RdlValue>)["k", "n"])]))] }).Steps;
        (Steps(100) - Steps(10)).Should().Be(2 * 90);
    }

    [Fact]
    public void Not_measured_a_rectangle_whose_child_sticks_out_keeps_its_width_when_no_subreport_changes_width()
    {
        // A subreport whose body is as wide as its item changes no width; the child past the rectangle's right edge
        // does not widen it, and X right of the rectangle stays.
        var rectangle = Rectangle("R", 0, 0, 200, 60, "#C0C0C0", Sub("S", "Inner", 10, 10, 100, 40) + Text("Out", 150, 10, 100, 20, "#A0A000"));
        var page = Render(Read(Definition(rectangle + Text("X", 260, 0, 60, 20, "#A00000"))), new RdlData { Subreports = [Given("Inner", Inner(100, 40, Text("I1", 0, 5, 100, 20, "#E0A0E0")))] });
        Fill(page, "#C0C0C0").Width.Should().Be(200);
        Fill(page, "#A00000").Left.Should().Be(280);
    }

    [Fact]
    public void A_subreport_whose_datasets_have_no_rows_takes_no_height()
    {
        // sub-body-no-rows: B under it moves up by the item's height.
        var inner = Definition(Text("I", 0, 0, 50, 20, value: "=First(Fields!Name.Value)", colour: "#E0A0E0"), width: 100, height: 40, dataSets: Lines(false));
        var page = Render(Read(Definition(Sub("S", "Inner", 0, 0, 100, 40) + Text("B", 0, 50, 100, 20, "#A0E0E0"))), new RdlData { Subreports = [Given("Inner", inner, new RdlDataSet("Lines", ["Key", "Name"], []))] });
        Fill(page, "#A0E0E0").Top.Should().Be(30);
        Fills(page, "#E0A0E0").Should().BeEmpty();
    }

    [Fact]
    public void KeepTogether_on_a_subreport_in_a_cell_moves_the_row_whose_instance_crosses_a_page_end()
    {
        // sub-page-rows-keep: rows of 30, 40, 30 and 46.552 from 20, then r5 (60 high, from 166.552) crosses the page end
        // at 180: kept, the row starts on page 2 at the body area's top; not kept, it splits.
        var lines = LineRows(("r1", "a"), ("r2", "b"), ("r2", "c"), ("r4", "d\ne\nf"), ("r5", "p"), ("r5", "q"), ("r5", "s"));
        Page[] Pages(string more) => [.. RdlRendering.ToPages(Read(Definition(CellTable(160, more), dataSets: RowsSet, pageHeight: 200)), new RdlData { DataSets = [Rows(5)], Subreports = [Given("Inner", CellInner(150), lines)] }, Options).Value.Output.Pages];

        var kept = Pages("<KeepTogether>true</KeepTogether>");
        Fills(kept[0], "#C0C0C0").Should().HaveCount(4);
        Fills(kept[1], "#C0C0C0").Single().Top.Should().Be(20);
        Fills(Pages(string.Empty)[0], "#C0C0C0").Should().HaveCount(5);
    }

    [Fact]
    public void The_items_evaluated_inside_subreport_instances_are_capped()
    {
        // Ten levels of three whose last subreport holds 300 textboxes: 3^9 = 19 683 instances of it, under the instance
        // cap, would evaluate about six million items; refused at the 2 000 001st, its work counted up to there.
        string Name(int level) => "L" + level.ToString(CultureInfo.InvariantCulture);
        var heavy = string.Concat(Enumerable.Range(0, 300).Select(i => Text("T" + i.ToString(CultureInfo.InvariantCulture), (i % 10) * 8, (i / 10) * 10, 8, 10)));
        var given = Enumerable.Range(1, 9).Select(level => Given(Name(level),
            Definition(string.Concat(Enumerable.Range(0, 3).Select(i => Sub("To" + i.ToString(CultureInfo.InvariantCulture), Name(level + 1), 0, 22 * i, 100, 20))), width: 100, height: 66))).ToList();
        given.Add(Given(Name(10), Definition(heavy, width: 100, height: 300)));

        var evaluation = RdlEvaluator.Evaluate(Read(Definition(Sub("S", "L1", 0, 0, 100, 20))), new RdlData { Subreports = [.. given] });

        var problem = Problems(evaluation).Should().ContainSingle().Subject;
        problem.Code.Should().Be(RdlErrorCodes.Data.Subreport);
        problem.Message.Should().EndWith("would be item 2000001 evaluated inside subreport instances; at most 2000000 are evaluated.");
        Metadata(problem, ErrorMetadataKeys.SourceFile).Should().Be("L10.rdlc");
        RdlEvaluator.MaxSubreportItems.Should().Be(2_000_000);
        evaluation.Steps.Should().BeLessThan(RdlEvaluator.MaxSubreportItems + 100_000, "the evaluation stops at the cap");
    }

    [Fact]
    public void A_table_of_ten_thousand_rows_with_a_subreport_of_a_hundred_items_each_stays_under_the_item_cap()
    {
        var items = string.Concat(Enumerable.Range(0, 99).Select(i => Text("T" + i.ToString(CultureInfo.InvariantCulture), (i % 10) * 10, (i / 10) * 10, 10, 10)))
            + Text("K", 0, 100, 50, 10, value: "=First(Fields!Name.Value)");
        var inner = Definition(items, width: 100, height: 110, parameters: Parameter("Key"), dataSets: Lines());
        var lines = new RdlDataSet("Lines", ["Key", "Name"], [.. Enumerable.Range(1, 10_000).Select(row => (ValueList<RdlValue>)["r" + row.ToString(CultureInfo.InvariantCulture), "n"])]);
        var evaluation = RdlEvaluator.Evaluate(Read(Definition(CellTable(160), dataSets: RowsSet)), new RdlData { DataSets = [Rows(10_000)], Subreports = [Given("Inner", inner, lines)] });

        evaluation.Result.IsSuccess.Should().BeTrue();
        evaluation.Steps.Should().BeGreaterThan(1_000_000, "a million items evaluated inside the instances");
    }

    // ---- The acceptance cases: a subreport without rows in a list, and across spanned columns ------------------------

    /// <summary>A subreport of <paramref name="width"/> × 20 without rows: its dataset <c>Lines</c> is given empty.</summary>
    private static RdlSubreport EmptyInner(double width = 150) =>
        Given("Inner", Definition(Text("I", 0, 0, 50, 20, value: "=First(Fields!Name.Value)", colour: "#E0A0E0"), width: width, height: 20, dataSets: Lines(false)), new RdlDataSet("Lines", ["Key", "Name"], []));

    /// <summary><c>sub-empty-list</c>, <c>-consume-false</c>: in a list block of 90 a subreport 150 × 30 at 30 without rows is
    /// a box of no height, so the boxes under it move from 70 to 40 and the block, and its row, is 60 high, under both
    /// settings of <c>ConsumeContainerWhitespace</c>.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_subreport_without_rows_in_a_list_block_lowers_the_block_and_its_row(bool consume)
    {
        var block = "<Rectangle Name=\"B\"><ReportItems>" + Text("N", 5, 5, 100, 20, "#E0E020") + Sub("S", "Inner", 120, 30, 150, 30) + Text("M", 120, 70, 100, 20, "#E060E0")
            + "</ReportItems><Style><BackgroundColor>#E0E060</BackgroundColor></Style></Rectangle>";
        var list = "<Tablix Name=\"L\"><TablixBody><TablixColumns><TablixColumn><Width>300pt</Width></TablixColumn></TablixColumns><TablixRows><TablixRow><Height>90pt</Height><TablixCells><TablixCell><CellContents>"
            + block + "</CellContents></TablixCell></TablixCells></TablixRow></TablixRows></TablixBody><TablixColumnHierarchy><TablixMembers><TablixMember /></TablixMembers></TablixColumnHierarchy>"
            + "<TablixRowHierarchy><TablixMembers><TablixMember><Group Name=\"Details\" /></TablixMember></TablixMembers></TablixRowHierarchy><DataSetName>Rows</DataSetName><Top>10pt</Top><Left>0pt</Left><Height>90pt</Height><Width>300pt</Width></Tablix>";

        var page = Render(Read(Definition(list, consume: consume, dataSets: RowsSet)), new RdlData { DataSets = [Rows(2)], Subreports = [EmptyInner()] });

        Fills(page, "#E0E060").Select(fill => (fill.Top, fill.Height)).Should().Equal((30, 60), (90, 60));
        Fills(page, "#E060E0").Select(fill => fill.Top).Should().Equal(70, 130);
    }

    /// <summary>A table with columns 60, 80, 80 and 60, a header row of four cells, and a detail row that holds a
    /// subreport in a cell spanning the two of 80; a box right of the table at 300.</summary>
    private static string SpanTable() =>
        "<Tablix Name=\"T\"><TablixBody><TablixColumns><TablixColumn><Width>60pt</Width></TablixColumn><TablixColumn><Width>80pt</Width></TablixColumn><TablixColumn><Width>80pt</Width></TablixColumn><TablixColumn><Width>60pt</Width></TablixColumn></TablixColumns><TablixRows><TablixRow><Height>20pt</Height><TablixCells><TablixCell><CellContents>" + Text("H1", 0, 0, 10, 20, "#101010").Replace("<Top>0pt</Top><Left>0pt</Left><Height>20pt</Height><Width>10pt</Width>", string.Empty, StringComparison.Ordinal) + "</CellContents></TablixCell><TablixCell><CellContents>" + Text("H2", 0, 0, 10, 20, "#202020").Replace("<Top>0pt</Top><Left>0pt</Left><Height>20pt</Height><Width>10pt</Width>", string.Empty, StringComparison.Ordinal) + "</CellContents></TablixCell><TablixCell><CellContents>" + Text("H3", 0, 0, 10, 20, "#303030").Replace("<Top>0pt</Top><Left>0pt</Left><Height>20pt</Height><Width>10pt</Width>", string.Empty, StringComparison.Ordinal) + "</CellContents></TablixCell><TablixCell><CellContents>" + Text("H4", 0, 0, 10, 20, "#404040").Replace("<Top>0pt</Top><Left>0pt</Left><Height>20pt</Height><Width>10pt</Width>", string.Empty, StringComparison.Ordinal) + "</CellContents></TablixCell></TablixCells></TablixRow><TablixRow><Height>30pt</Height><TablixCells>"
        + "<TablixCell><CellContents>" + Text("Name", 0, 0, 60, 30, "#C0C0C0", "=Fields!Name.Value").Replace("<Top>0pt</Top><Left>0pt</Left><Height>30pt</Height><Width>60pt</Width>", string.Empty, StringComparison.Ordinal) + "</CellContents></TablixCell>"
        + "<TablixCell><CellContents><Subreport Name=\"S\"><ReportName>Inner</ReportName><Parameters>" + Pass("Key", "=Fields!Name.Value") + "</Parameters></Subreport><ColSpan>2</ColSpan></CellContents></TablixCell><TablixCell />"
        + "<TablixCell><CellContents>" + Text("Last", 0, 0, 60, 30, "#A00000").Replace("<Top>0pt</Top><Left>0pt</Left><Height>30pt</Height><Width>60pt</Width>", string.Empty, StringComparison.Ordinal) + "</CellContents></TablixCell>"
        + "</TablixCells></TablixRow></TablixRows></TablixBody><TablixColumnHierarchy><TablixMembers><TablixMember /><TablixMember /><TablixMember /><TablixMember /></TablixMembers></TablixColumnHierarchy><TablixRowHierarchy><TablixMembers><TablixMember /><TablixMember><Group Name=\"Details\" /></TablixMember></TablixMembers></TablixRowHierarchy><DataSetName>Rows</DataSetName><Top>0pt</Top><Left>0pt</Left><Height>50pt</Height><Width>280pt</Width></Tablix>"
        + Text("Right", 300, 0, 40, 20, "#20A020");

    /// <summary><c>sub-span-2-wide</c>, <c>-2-exact</c>, <c>-2-narrow</c>: a body of 200 in a cell spanning 80 and 80 widens
    /// the second of them to 120 on every row, the header row's too, so the last column moves from 220 to 260 and the box right of the table by
    /// 40; a body of 160 or 120 changes nothing.</summary>
    [Theory]
    [InlineData(200, 40)]
    [InlineData(160, 0)]
    [InlineData(120, 0)]
    public void A_subreport_wider_than_the_columns_its_cell_spans_widens_the_last_of_them(double body, double moved)
    {
        var page = Render(Read(Definition(SpanTable(), dataSets: RowsSet)), new RdlData { DataSets = [Rows(2)], Subreports = [Given("Inner", CellInner(body), CellLines)] });
        Fills(page, "#A00000").Select(fill => fill.Left).Should().Equal(20 + 220 + moved, 20 + 220 + moved);
        Fill(page, "#20A020").Left.Should().Be(20 + 300 + moved);
        Fill(page, "#303030").Should().Be((20 + 140, 20, 80 + moved, 20), "the header row's third column, the last the cell spans, widens");
        Fill(page, "#202020").Width.Should().Be(80);
    }

    /// <summary><c>sub-empty-rect</c>, <c>-right</c> (each also <c>-consume-false</c>): a subreport without rows is a box of
    /// no width at its left: Q right of it (280 to 330) moves 150 left, to 130, as N and P end at 105; the rectangle ends by
    /// the rule of <c>ConsumeContainerWhitespace</c> turned on its side, d = −150, so 360 becomes 210 under both settings,
    /// and X right of it moves 150 too. Without Q, the rightmost other child ends at 220: 300 becomes 250.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Items_right_of_a_subreport_without_rows_move_left_and_the_rectangle_narrows(bool consume)
    {
        var children = Text("N", 5, 5, 100, 20, "#E0E020") + Sub("S", "Inner", 120, 30, 150, 30) + Text("P", 5, 70, 100, 20, "#E060E0");
        var right = Rectangle("R", 0, 0, 360, 90, "#E0E060", children + Text("Q", 280, 30, 50, 20, "#20E0E0")) + Text("X", 380, 0, 40, 20, "#A02020");
        var page = Render(Read(Definition(right, width: 480, consume: consume)), new RdlData { Subreports = [EmptyInner()] });
        Fill(page, "#20E0E0").Left.Should().Be(20 + 130);
        Fill(page, "#E0E060").Width.Should().Be(210);
        Fill(page, "#A02020").Left.Should().Be(20 + 230);

        var alone = Render(Read(Definition(Rectangle("R", 0, 0, 300, 90, "#E0E060", children + Text("M", 120, 70, 100, 20, "#2020E0")), consume: consume)), new RdlData { Subreports = [EmptyInner()] });
        Fill(alone, "#E0E060").Width.Should().Be(250);
    }

    /// <summary><c>layout-rect-hidden-right-item</c>, <c>layout-rect-hidden-right</c>: a textbox hidden by an expression is a
    /// box of no width at its left too, without any subreport: Q right of a hidden H (160 to 270) moves 50 left, to 230, as
    /// M ends at 220, and the rectangle of 360 becomes 310; without Q, 300 becomes 250.</summary>
    [Fact]
    public void Items_right_of_a_textbox_hidden_by_an_expression_move_left_and_the_rectangle_narrows()
    {
        var hidden = Text("H", 160, 30, 110, 20, "#E02020").Replace("</Textbox>", "<Visibility><Hidden>=True</Hidden></Visibility></Textbox>", StringComparison.Ordinal);
        var children = Text("N", 5, 5, 100, 20, "#E0E020") + Text("M", 120, 30, 100, 20, "#2020E0") + hidden;
        var page = Render(Read(Definition(Rectangle("R", 0, 0, 360, 90, "#E0E060", children + Text("Q", 280, 30, 50, 20, "#20E0E0")))), new RdlData());
        Fill(page, "#20E0E0").Left.Should().Be(20 + 230);
        Fill(page, "#E0E060").Width.Should().Be(310);
        Fill(Render(Read(Definition(Rectangle("R", 0, 0, 300, 90, "#E0E060", children))), new RdlData()), "#E0E060").Width.Should().Be(250);
    }

    /// <summary><c>sub-empty-list-right</c>, <c>-consume-false</c>: in a list block of 360 Q right of a subreport without rows
    /// moves 50 left, to 230, as M ends at 220, but the block keeps its column's width: a list block never narrows.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void In_a_list_block_items_right_of_a_subreport_without_rows_move_left_and_the_block_keeps_its_width(bool consume)
    {
        var block = "<Rectangle Name=\"B\"><ReportItems>" + Text("N", 5, 5, 100, 20, "#E0E020") + Sub("S", "Inner", 120, 30, 150, 30) + Text("Q", 280, 30, 50, 20, "#20E0E0")
            + Text("M", 120, 70, 100, 20, "#E060E0") + "</ReportItems><Style><BackgroundColor>#E0E060</BackgroundColor></Style></Rectangle>";
        var list = "<Tablix Name=\"L\"><TablixBody><TablixColumns><TablixColumn><Width>360pt</Width></TablixColumn></TablixColumns><TablixRows><TablixRow><Height>90pt</Height><TablixCells><TablixCell><CellContents>"
            + block + "</CellContents></TablixCell></TablixCells></TablixRow></TablixRows></TablixBody><TablixColumnHierarchy><TablixMembers><TablixMember /></TablixMembers></TablixColumnHierarchy>"
            + "<TablixRowHierarchy><TablixMembers><TablixMember><Group Name=\"Details\" /></TablixMember></TablixMembers></TablixRowHierarchy><DataSetName>Rows</DataSetName><Top>10pt</Top><Left>0pt</Left><Height>90pt</Height><Width>360pt</Width></Tablix>";

        var page = Render(Read(Definition(list, width: 480, consume: consume, dataSets: RowsSet)), new RdlData { DataSets = [Rows(1)], Subreports = [EmptyInner()] });

        Fill(page, "#20E0E0").Left.Should().Be(20 + 230);
        Fill(page, "#E0E060").Width.Should().Be(360);
    }

    /// <summary><c>sub-span-2-last-widest</c>: the last spanned column widens also when it is the widest of them: columns 60,
    /// 60, 100, 60 and a body of 200 over 60 and 100: the third becomes 140, the second keeps 60.</summary>
    [Fact]
    public void The_last_spanned_column_widens_also_when_it_is_the_widest()
    {
        var table = SpanTable().Replace("<TablixColumn><Width>80pt</Width></TablixColumn><TablixColumn><Width>80pt</Width></TablixColumn>", "<TablixColumn><Width>60pt</Width></TablixColumn><TablixColumn><Width>100pt</Width></TablixColumn>", StringComparison.Ordinal);
        var page = Render(Read(Definition(table, dataSets: RowsSet)), new RdlData { DataSets = [Rows(1)], Subreports = [Given("Inner", CellInner(200), CellLines)] });
        Fill(page, "#303030").Should().Be((20 + 120, 20, 140, 20));
        Fill(page, "#202020").Width.Should().Be(60);
    }

    /// <summary><c>layout-body-hidden-right-item</c>: directly in the body, too, a textbox hidden by an expression is a box
    /// of no width at its left: H (0 to 100) hidden, B at 110 is drawn at 10; with M (120 to 220) lower and H from 160 to
    /// 270, Q (280 to 330) moves to 230 and X right of Q from 350 to 300.</summary>
    [Fact]
    public void In_the_body_items_right_of_a_textbox_hidden_by_an_expression_move_left()
    {
        static string Hidden(double left, double width) => Text("H", left, 0, width, 20, "#E02020").Replace("</Textbox>", "<Visibility><Hidden>=True</Hidden></Visibility></Textbox>", StringComparison.Ordinal);
        var simple = Render(Read(Definition(Hidden(0, 100) + Text("B", 110, 0, 50, 20, "#20E0E0"))), new RdlData());
        Fill(simple, "#20E0E0").Left.Should().Be(20 + 10);

        var page = Render(Read(Definition(Text("M", 120, 30, 100, 20, "#2020E0") + Hidden(160, 110) + Text("Q", 280, 0, 50, 20, "#20E0E0") + Text("X", 350, 0, 40, 20, "#A02020"))), new RdlData());
        Fill(page, "#20E0E0").Left.Should().Be(20 + 230);
        Fill(page, "#A02020").Left.Should().Be(20 + 300);
    }

    /// <summary><c>page-body-sub-narrows</c>, <c>-body-19.5</c>, <c>-no-rows</c> (the regression of the comparison of a written
    /// <c>Width</c>): a body written wider than the page area (595.276 in 555.276) whose only item is a subreport written as
    /// wide, with a body that fits (555.276), prints one page, its right edge after the rule of one page being the
    /// subreport's body; with a body 14 pt wider than the area it is refused, naming the item; with no rows the body is
    /// left without width and draws no fill.</summary>
    [Theory]
    [InlineData(555.276, false)]
    [InlineData(569.276, true)]
    public void A_body_written_wider_than_the_page_area_is_judged_by_its_right_edge_after_its_content_moved_it(double inner, bool refused)
    {
        var text = Definition(Sub("S", "Inner", 0, 0, 595.276, 40), width: 595.276, height: 60, colour: "#E06020", pageWidth: 595.276);
        var rendered = RdlRendering.ToPages(Read(text), new RdlData { Subreports = [Given("Inner", Inner(inner, 20))] }, Options);
        if (refused)
        {
            rendered.Error.Parts().Should().ContainSingle().Which.Message.Should().Contain("'S'").And.Contain("by more than 0.01 mm");
            return;
        }

        rendered.IsSuccess.Should().BeTrue(rendered.IsFailure ? rendered.Error.ToString() : string.Empty);
        rendered.Value.Output.Pages.Should().ContainSingle();
        Fill(rendered.Value.Output.Pages[0], "#E06020").Should().Be((20, 20, 555.276, 802));
        var empty = Render(Read(text), new RdlData { Subreports = [EmptyInner()] });
        Fills(empty, "#E06020").Should().BeEmpty("a body left without width draws no fill");
    }

    /// <summary>
    /// Shapes on which the body's right edge decides, under both settings of <c>ConsumeContainerWhitespace</c>, each printed
    /// or refused; refused for width wherever the engine refused before the rule of the moved edge, unless a case of the
    /// reference says otherwise (a rectangle holding a narrowing subreport, <c>page-body-sub-in-rect</c>; a hidden textbox
    /// carrying the reach, <c>page-body-wide-hidden</c>; a narrowing subreport, <c>page-body-sub-narrows</c>).
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_body_s_right_edge_decides_on_every_shape_as_before_or_as_a_case_shows(bool consume)
    {
        static string Hidden(string text) => text.Replace("</Textbox>", "<Visibility><Hidden>=True</Hidden></Visibility></Textbox>", StringComparison.Ordinal);
        static string Mixed(string width) => Text("T", 0, 0, 10, 20, "#E0A0E0").Replace("<Left>0pt</Left>", "<Left>2in</Left>", StringComparison.Ordinal).Replace("<Width>10pt</Width>", $"<Width>{width}</Width>", StringComparison.Ordinal);
        var r1 = Given("R1", Definition(Sub("S2", "R2", 0, 0, 100, 20), width: 100, height: 20, consume: consume));
        var r2 = Given("R2", Definition(Text("I1", 0, 0, 600, 20, "#E0A0E0"), width: 600, height: 20, colour: BodyFill));
        var r1n = Given("R1", Definition(Sub("S2", "R3", 0, 0, 595.276, 20), width: 595.276, height: 20, consume: consume));
        var r3 = Given("R3", Definition(Text("I1", 0, 0, 300, 20, "#E0A0E0"), width: 300, height: 20, colour: BodyFill));
        string Body(string items, double width, double height = 60, string dataSets = "") => Definition(items, width: width, height: height, colour: "#E06020", consume: consume, dataSets: dataSets);
        var shapes = new (string Name, string Text, RdlData Data, bool Prints, string? Names)[]
        {
            ("nested widening", Body(Sub("S1", "R1", 0, 0, 100, 40), 400), new RdlData { Subreports = [r1, r2] }, false, "'S1'"),
            ("one level widening", Body(Sub("S1", "R2", 0, 0, 100, 40), 400), new RdlData { Subreports = [r2] }, false, "'S1'"),
            ("nested narrowing", Body(Sub("S1", "R1", 0, 0, 595.276, 40), 595.276), new RdlData { Subreports = [r1n, r3] }, false, null),
            ("table widened by a cell", Body(CellTable(100), 400, dataSets: RowsSet), new RdlData { DataSets = [Rows(2)], Subreports = [Given("Inner", CellInner(500), CellLines)] }, false, "'T'"),
            ("rectangle holding a narrowing subreport", Body(Rectangle("Rc", 0, 0, 595.276, 50, "#C0C0FF", Sub("S", "R3", 0, 0, 595.276, 40)), 595.276), new RdlData { Subreports = [r3] }, true, null),
            ("item past the area", Body(Text("T", 500, 0, 80, 20, "#E0A0E0"), 300), new RdlData(), false, "'T'"),
            ("item at the area", Body(Text("T", 500, 0, 55.276, 20, "#E0A0E0"), 300), new RdlData(), true, null),
            ("mixed units inside", Body(Mixed("14.5cm"), 300), new RdlData(), true, null),
            ("mixed units past", Body(Mixed("14.5115cm"), 300), new RdlData(), false, "'T'"),
            ("hidden textbox past a narrow Width", Body(Text("A", 0, 0, 100, 20, "#E0A0E0") + Hidden(Text("H", 400, 0, 200, 20, "#A0A0A0")), 300), new RdlData(), true, null),
            ("hidden textbox carrying the reach", Body(Text("A", 0, 0, 100, 20, "#E0A0E0") + Hidden(Text("H", 400, 0, 195.276, 20, "#A0A0A0")), 595.276), new RdlData(), true, null),
            ("narrowed body and an item past", Body(Sub("S", "R3", 0, 0, 595.276, 40) + Text("T", 0, 50, 560, 20, "#A0A0A0"), 595.276, 80), new RdlData { Subreports = [r3] }, false, "'T'"),
            ("Width at the area", Body(Text("T", 0, 0, 100, 20, "#E0A0E0"), 555.276), new RdlData(), true, null),
            ("narrowing subreport", Body(Sub("S", "R3", 0, 0, 595.276, 40), 595.276), new RdlData { Subreports = [r3] }, true, null),
            ("narrowing subreport and a box right of it", Body(Sub("S", "R3", 0, 0, 400, 40) + Text("Q", 420, 0, 140, 20, "#A0A0A0"), 300), new RdlData { Subreports = [r3] }, true, null),
            ("widening that pushes an item past", Body(Sub("S1", "R2", 0, 0, 100, 40) + Text("Q", 120, 0, 50, 20, "#A0A0A0"), 400), new RdlData { Subreports = [r2] }, false, "'Q'"),
        };

        foreach (var (name, text, data, prints, names) in shapes)
        {
            var rendered = RdlRendering.ToPages(Read(text), data, Options);
            rendered.IsSuccess.Should().Be(prints, name);
            if (!prints)
            {
                var problem = rendered.Error.Parts().Should().ContainSingle(name).Subject;
                problem.Code.Should().Be(RdlErrorCodes.Unsupported.Layout, name);
                if (names is not null)
                {
                    problem.Message.Should().Contain(names, name);
                }
            }
            else
            {
                rendered.Value.Output.Pages.Should().ContainSingle(name);
            }
        }
    }
}
