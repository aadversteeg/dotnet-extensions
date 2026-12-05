using Ave.Extensions.Documents.Core;
using Ave.Extensions.Documents.Rdl;
using Ave.Extensions.Documents.Rdl.Evaluation;
using static UnitTests.Extensions.Documents.Rdl.Rdl;

namespace UnitTests.Extensions.Documents.Rdl;

/// <summary>Groups of keys of every kind in every order, and the bounded work of the evaluator: the work it reports
/// (<see cref="RdlEvaluation.Steps"/>) for an input four times as large stays within five times the work, where a
/// quadratic or exponential path would give sixteen times or more.</summary>
public class EvaluationWorkTests
{
    private static readonly string Definition = Report(
        """
              <Tablix Name="T">
                <TablixBody>
                  <TablixColumns><TablixColumn><Width>1in</Width></TablixColumn></TablixColumns>
                  <TablixRows><TablixRow><Height>0.25in</Height><TablixCells><TablixCell><CellContents><Textbox Name="C"><Paragraphs><Paragraph><TextRuns><TextRun><Value>=First(Fields!K.Value) &amp; "=" &amp; CountRows() &amp; "/" &amp; Sum(Fields!Q.Value)</Value></TextRun></TextRuns></Paragraph></Paragraphs></Textbox></CellContents></TablixCell></TablixCells></TablixRow></TablixRows>
                </TablixBody>
                <TablixColumnHierarchy><TablixMembers><TablixMember /></TablixMembers></TablixColumnHierarchy>
                <TablixRowHierarchy><TablixMembers><TablixMember><Group Name="ByK"><GroupExpressions><GroupExpression>=Fields!K.Value</GroupExpression></GroupExpressions></Group></TablixMember></TablixMembers></TablixRowHierarchy>
                <DataSetName>D</DataSetName>
              </Tablix>
        """,
        DataSets(DataSet("D", "K", "Q")));

    private static readonly RdlValue[] Keys =
    [
        "b", RdlValue.Null, 5, 1m, 1.0m, true, new DateTime(2026, 3, 15), "B", RdlValue.Null, 5m, 2.0, false, new DateTime(2026, 3, 15), 5L, "é", "É", 2.5, 2,
    ];

    /// <summary>The rule, written out on its own: nulls together, strings ignoring case letter by letter, numbers by
    /// value across types, Booleans and dates by value, kinds apart. The Doubles meet no Int64 and no Decimal of their
    /// value, which do not compare (<c>data-group-key-*</c>, held by <see cref="FollowUpDataCaseTests"/>).</summary>
    private static bool Same(RdlValue a, RdlValue b) =>
        (a.Kind, b.Kind) switch
        {
            (RdlValueKind.Null, RdlValueKind.Null) => true,
            (RdlValueKind.String, RdlValueKind.String) => string.Equals(a.String, b.String, StringComparison.OrdinalIgnoreCase),
            _ when a.IsNumber && b.IsNumber => RdlOperators.ToDouble(a) == RdlOperators.ToDouble(b),
            _ => a.Equals(b),
        };

    private static List<string> Expected(RdlValue[] keys)
    {
        var groups = new List<(RdlValue Key, int Count, int Sum)>();
        for (var i = 0; i < keys.Length; i++)
        {
            var index = groups.FindIndex(group => Same(group.Key, keys[i]));
            if (index < 0)
            {
                groups.Add((keys[i], 1, 1 << i));
            }
            else
            {
                groups[index] = (groups[index].Key, groups[index].Count + 1, groups[index].Sum + (1 << i));
            }
        }

        return [.. groups.Select(group => $"{RdlText.Convert(group.Key, RdlLanguage.EnUs)}={group.Count}/{group.Sum}")];
    }

    private static RdlData Data(RdlValue[] keys) =>
        new() { DataSets = [new RdlDataSet("D", ["K", "Q"], [.. keys.Select((key, i) => (ValueList<RdlValue>)[key, 1 << i])])] };

    public static TheoryData<int, bool> Orders
    {
        get
        {
            var orders = new TheoryData<int, bool>();
            for (var start = 0; start < Keys.Length; start++)
            {
                orders.Add(start, false);
                orders.Add(start, true);
            }

            return orders;
        }
    }

    [Theory]
    [MemberData(nameof(Orders))]
    public void Keys_of_every_kind_group_by_the_rule_in_every_order(int start, bool reversed)
    {
        var keys = Keys.Skip(start).Concat(Keys.Take(start)).ToArray();
        if (reversed)
        {
            Array.Reverse(keys);
        }

        var report = EvaluationTests.Evaluated(Definition, Data(keys));
        ReferenceData.Printing(report).Select(box => box.Text).Should().Equal(Expected(keys));
    }

    [Fact]
    public void Two_nulls_after_a_string_key_are_one_group()
    {
        var report = EvaluationTests.Evaluated(Definition, Data(["b", RdlValue.Null, "a", RdlValue.Null]));
        ReferenceData.Printing(report).Select(box => box.Text).Should().Equal("b=1/1", "=2/10", "a=1/4");
    }

    private static long Steps(string definition, RdlData data)
    {
        var evaluation = EvaluationTests.Evaluate(definition, data);
        evaluation.Result.IsSuccess.Should().BeTrue();
        return evaluation.Steps;
    }

    private static void Linear(Func<int, long> steps, int n)
    {
        var small = steps(n);
        var large = steps(4 * n);
        small.Should().BeGreaterThan(0);
        large.Should().BeLessThan(5 * small, "four times the input may cost at most about four times the work ({0} for {1}, {2} for {3})", small, n, large, 4 * n);
    }

    [Fact]
    public void Distinct_group_keys_of_any_kind_cost_work_linear_in_the_rows()
    {
        foreach (var make in new Func<int, RdlValue>[] { i => i, i => (decimal)i / 4, i => i + 0.5, i => "k" + i, i => new DateTime(2000, 1, 1).AddDays(i) })
        {
            Linear(n => Steps(Definition, Data([.. Enumerable.Range(0, n).Select(make)])), 500);
        }
    }

    [Fact]
    public void A_dataset_scope_aggregate_in_a_detail_row_is_computed_once()
    {
        var definition = Definition
            .Replace("=First(Fields!K.Value) &amp; \"=\" &amp; CountRows() &amp; \"/\" &amp; Sum(Fields!Q.Value)", "=Fields!Q.Value / Sum(Fields!Q.Value, \"D\") &amp; First(Fields!K.Value, \"D\")", StringComparison.Ordinal)
            .Replace("<Group Name=\"ByK\"><GroupExpressions><GroupExpression>=Fields!K.Value</GroupExpression></GroupExpressions></Group>", "<Group Name=\"Details\" />", StringComparison.Ordinal);
        definition.Should().Contain("Details").And.Contain("Sum(Fields!Q.Value, \"D\")");
        RdlData Rows(int n) => new() { DataSets = [new RdlDataSet("D", ["K", "Q"], [.. Enumerable.Range(0, n).Select(i => (ValueList<RdlValue>)["k", i + 1])])] };
        Linear(n => Steps(definition, Rows(n)), 500);
        var texts = ReferenceData.Printing(EvaluationTests.Evaluated(definition, Rows(3))).Select(box => box.Text);
        texts.Should().Equal("0.166666666666667k", "0.333333333333333k", "0.5k");
    }

    [Fact]
    public void A_guard_per_row_costs_work_linear_in_the_rows()
    {
        var definition = Definition
            .Replace("=First(Fields!K.Value) &amp; \"=\" &amp; CountRows() &amp; \"/\" &amp; Sum(Fields!Q.Value)", "=IIf(Sum(Fields!Q.Value, \"D\") = 0 Or Fields!Q.Value = 0, Nothing, Fields!Q.Value / IIf(Sum(Fields!Q.Value, \"D\") = 0, 1, Sum(Fields!Q.Value, \"D\")) * 100)", StringComparison.Ordinal)
            .Replace("<Group Name=\"ByK\"><GroupExpressions><GroupExpression>=Fields!K.Value</GroupExpression></GroupExpressions></Group>", "<Group Name=\"Details\" />", StringComparison.Ordinal);
        definition.Should().Contain("IIf(Sum(").And.Contain("Details");
        RdlData Rows(int n) => new() { DataSets = [new RdlDataSet("D", ["K", "Q"], [.. Enumerable.Range(0, n).Select(i => (ValueList<RdlValue>)["k", (decimal)(i % 3)])])] };
        Linear(n => Steps(definition, Rows(n)), 500);
        var texts = ReferenceData.Printing(EvaluationTests.Evaluated(definition, Rows(10_000))).Select(box => box.Text).ToList();
        texts.Where(text => text.Length > 0).Should().HaveCount(6_666).And.NotContain("#Error");
        texts.Should().Contain("0.0100010001000100010001000100");
    }

    [Fact]
    public void IIf_nested_to_the_limit_evaluates_with_work_linear_in_its_depth()
    {
        static string Nested(int depth) => "=" + string.Concat(Enumerable.Repeat("IIf(False, 1, ", depth)) + "2" + new string(')', depth);
        long Depth(int levels) => EvaluationTests.Evaluate(Report(Textbox(Nested(levels))), new RdlData()).Steps;
        Linear(Depth, 20);
        var deepest = EvaluationTests.Evaluate(Report(Textbox(Nested(254))), new RdlData());
        ReferenceData.Printing(deepest.Result.Value).Single().Text.Should().Be("2");
        deepest.Steps.Should().BeLessThan(10_000);
    }

    [Fact]
    public void The_constant_check_costs_work_linear_in_the_depth_of_not()
    {
        long Depth(int levels) => EvaluationTests.Evaluate(Report(Textbox("=" + string.Concat(Enumerable.Repeat("Not ", levels)) + "1")), new RdlData()).Steps;
        Linear(Depth, 5);
        var deepest = EvaluationTests.Evaluate(Report(Textbox("=" + string.Concat(Enumerable.Repeat("Not ", 254)) + "1")), new RdlData());
        ReferenceData.Printing(deepest.Result.Value).Single().Text.Should().Be("1");
        deepest.Steps.Should().BeLessThan(10_000);
    }
}
