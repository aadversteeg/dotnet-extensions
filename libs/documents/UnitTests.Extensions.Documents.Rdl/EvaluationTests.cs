using System.Globalization;
using System.Text.RegularExpressions;
using Ave.Extensions.Documents.Core;
using Ave.Extensions.Documents.Rdl;
using Ave.Extensions.Documents.Rdl.Evaluation;
using static UnitTests.Extensions.Documents.Rdl.Rdl;

namespace UnitTests.Extensions.Documents.Rdl;

/// <summary>
/// The evaluator's rules one by one, beyond the reference cases: each operator per pair of types, each format per type,
/// both languages, null everywhere, the data check. Expressions are written with <c>{Name}</c> for
/// <c>Fields!Name.Value</c> of the one row of the dataset <c>D</c>.
/// </summary>
public class EvaluationTests
{
    private static readonly (string Name, RdlValue Value)[] Values =
    [
        ("I32", 7), ("Two", 2), ("I64", 7L), ("Dec", 7.5m), ("Dbl", 2.5), ("Str", "12"), ("Txt", "abc"), ("Bool", true),
        ("Date", new DateTime(2026, 3, 15, 14, 30, 5)), ("Nul", RdlValue.Null), ("Zero", 0), ("DecZero", 0m), ("Max", int.MaxValue),
        ("LMax", long.MaxValue), ("DecMax", decimal.MaxValue), ("Midnight", new DateTime(2026, 1, 5)), ("Morning", new DateTime(2026, 8, 9, 9, 5, 0)),
        ("Big", 1234567.891m), ("Neg", -1234.5), ("Huge", 1e20), ("Tiny", 1.5e-7), ("Trail", 1234.50m), ("Mid", 2.355), ("DecMid", -2.345m),
    ];

    private static RdlData Data(params (string Name, RdlValue Value)[] values) => new()
    {
        DataSets = [new RdlDataSet("D", values.Select(value => value.Name).ToValueList(), [values.Select(value => value.Value).ToValueList()])],
    };

    private static string Expand(string expression) =>
        Regex.Replace(expression, "\\{(\\w+)\\}", match => $"Fields!{match.Groups[1].Value}.Value").Replace("&", "&amp;", StringComparison.Ordinal).Replace("<", "&lt;", StringComparison.Ordinal);

    private static string Definition(string items, string after = "") =>
        Report(items, DataSets(DataSet("D", [.. Values.Select(value => value.Name)])) + after);

    internal static RdlEvaluation Evaluate(string text, RdlData? data = null) => RdlEvaluator.Evaluate(Read(text), data ?? Data(Values));

    internal static RdlEvaluatedReport Evaluated(string text, RdlData? data = null)
    {
        var evaluation = Evaluate(text, data);
        evaluation.Result.IsSuccess.Should().BeTrue(evaluation.Result.IsFailure ? string.Join(" | ", evaluation.Result.Error.Parts().Select(part => $"{part.Code} {part.Message}")) : string.Empty);
        return evaluation.Result.Value;
    }

    /// <summary>What one text box prints with the given value, run style and report elements.</summary>
    private static string Print(string value, string runStyle = "", string after = "") =>
        ((RdlEvaluatedTextbox)Evaluated(Definition(Textbox(Expand(value), runStyle: runStyle == string.Empty ? string.Empty : $"<Style>{runStyle}</Style>"), after)).Body[0]).Text;

    private const string Dutch = "<Language>nl-NL</Language>";

    [Theory]
    // + : numbers widen, strings join, a numeric string adds, a null counts as 0 or the empty string
    [InlineData("={I32} + {Two}", "9")]
    [InlineData("={I32} + {I64}", "14")]
    [InlineData("={I32} + {Dec}", "14.5")]
    [InlineData("={I32} + {Dbl}", "9.5")]
    [InlineData("={Dec} + {Dbl}", "10")]
    [InlineData("={I32} + {Str}", "19")]
    [InlineData("={Str} + {I32}", "19")]
    [InlineData("={Str} + {Str}", "1212")]
    [InlineData("={Str} + {Txt}", "12abc")]
    [InlineData("={Txt} + {I32}", "#Error")]
    [InlineData("={I32} + {Txt}", "#Error")]
    [InlineData("={I32} + {Nul}", "7")]
    [InlineData("={Nul} + {Nul}", "0")]
    [InlineData("={Nul} + {Txt}", "abc")]
    [InlineData("={Bool} + {I32}", "6")]
    [InlineData("={Max} + {I32}", "2147483654")]
    [InlineData("={LMax} + {I32}", "9223372036854775814")]
    [InlineData("={DecMax} + {DecMax}", "1.58456325028529E+29")]
    [InlineData("={Date} + {I32}", "#Error")]
    // - and *
    [InlineData("={I32} - {Two}", "5")]
    [InlineData("={Dec} - {Dbl}", "5")]
    [InlineData("={Str} - {I32}", "5")]
    [InlineData("={Nul} - {I32}", "-7")]
    [InlineData("={I32} * {Dec}", "52.5")]
    [InlineData("={Max} * {Max}", "4611686014132420609")]
    [InlineData("={LMax} * {Two}", "18446744073709551614")]
    [InlineData("={Txt} * {Two}", "#Error")]
    // / : Double unless a Decimal takes part
    [InlineData("={I32} / {Two}", "3.5")]
    [InlineData("={I64} / {Two}", "3.5")]
    [InlineData("={Dec} / {Two}", "3.75")]
    [InlineData("={Dec} / {Dbl}", "3")]
    [InlineData("={I32} / {DecZero}", "#Error")]
    [InlineData("={Dec} / {Zero}", "#Error")]
    [InlineData("={Dec} / {Nul}", "#Error")]
    [InlineData("={I32} / {Zero}", "∞")]
    [InlineData("={Dbl} / {DecZero}", "∞")]
    [InlineData("={Zero} / {Zero}", "NaN")]
    [InlineData("={I32} / {Nul}", "∞")]
    [InlineData("={Str} / {Two}", "6")]
    [InlineData("={Str} / 7", "1.71428571428571")]
    [InlineData("=\"5 $\" + 1", "6")]
    [InlineData("=\"€5\" + 1", "#Error")]
    // & : default prints in the report's language, a null as the empty string
    [InlineData("={I32} & {Dec}", "77.5")]
    [InlineData("={Nul} & {Nul}", "")]
    [InlineData("={Bool} & {Date}", "True3/15/2026 2:30:05 PM")]
    [InlineData("={Midnight} & \"\"", "1/5/2026")]
    [InlineData("={Dbl} & {Dbl}", "2.52.5")]
    // = : numbers by value, strings exactly, null as zero, numeric strings as numbers
    [InlineData("={I32} = {I64}", "True")]
    [InlineData("={I32} = {Dbl}", "False")]
    [InlineData("={Str} = 12", "True")]
    [InlineData("={Str} = {Two}", "False")]
    [InlineData("={Txt} = {I32}", "#Error")]
    [InlineData("={Txt} = \"ABC\"", "False")]
    [InlineData("={Txt} = \"abc\"", "True")]
    [InlineData("={Nul} = {Zero}", "True")]
    [InlineData("={Nul} = {Nul}", "True")]
    [InlineData("={Nul} = \"\"", "True")]
    [InlineData("={Nul} = {Txt}", "False")]
    [InlineData("={Bool} = {I32}", "False")]
    [InlineData("={Bool} = 0 - 1", "True")]
    [InlineData("={Bool} = True", "True")]
    [InlineData("={Date} = \"2026-03-15\"", "False")]
    [InlineData("={Date} = \"not a date\"", "#Error")]
    [InlineData("={Date} = {I32}", "#Error")]
    [InlineData("={Dec} = {Dbl} * 3", "True")]
    // Not : Boolean, bit by bit, null as 0, to a Long first
    [InlineData("=Not {Bool}", "False")]
    [InlineData("=Not {I32}", "-8")]
    [InlineData("=Not {I64}", "-8")]
    [InlineData("=Not {Nul}", "-1")]
    [InlineData("=Not {Dec}", "-9")]
    [InlineData("=Not ({Dec} - 5)", "-3")]
    [InlineData("=Not ({Dec} - 4)", "-5")]
    [InlineData("=Not ({Dec} - 10)", "1")]
    [InlineData("=Not {Dbl}", "-3")]
    [InlineData("=Not {Str}", "-13")]
    [InlineData("=Not {Txt}", "#Error")]
    [InlineData("=Not {Date}", "#Error")]
    // precedence, constants
    [InlineData("={I32} + {Two} * {I32}", "21")]
    [InlineData("={I32} & {Two} + {I32}", "79")]
    [InlineData("=Not {I32} = {Two}", "True")]
    [InlineData("=7 / 2", "3.5")]
    [InlineData("=2147483647 * 1 + {I32}", "2147483654")]
    [InlineData("=\"a\" & vbCrLf & \"b\"", "a\r\nb")]
    [InlineData("=CStr({Nul}) & \"|\"", "|")]
    [InlineData("=CStr({Midnight})", "1/5/2026")]
    [InlineData("=CStr({Date})", "3/15/2026 2:30:05 PM")]
    [InlineData("=CStr({Trail})", "1234.50")]
    [InlineData("=CStr({Bool})", "True")]
    public void Operators(string expression, string expected) =>
        Print(expression).Should().Be(expected);

    [Theory]
    [InlineData("=7", "Int32")]
    [InlineData("=2147483648", "Int64")]
    [InlineData("={I32} + {Two}", "Int32")]
    [InlineData("={I32} * {I64}", "Int64")]
    [InlineData("={Max} + {I32}", "Int64")]
    [InlineData("={Max} * {Max}", "Int64")]
    [InlineData("={LMax} + {I32}", "Decimal")]
    [InlineData("={I32} + {Dec}", "Decimal")]
    [InlineData("={I32} / {Two}", "Double")]
    [InlineData("={Dec} / {Two}", "Decimal")]
    [InlineData("={Dec} * {Dbl}", "Double")]
    [InlineData("={DecMax} + {DecMax}", "Double")]
    [InlineData("={Str} + {I32}", "Double")]
    [InlineData("={Bool} + {I32}", "Int32")]
    [InlineData("={Nul} + {Nul}", "Int32")]
    [InlineData("={Nul} + {I64}", "Int64")]
    [InlineData("={Str} + {Str}", "String")]
    [InlineData("={I32} & {I32}", "String")]
    [InlineData("={I32} = {I32}", "Boolean")]
    [InlineData("=Not {I32}", "Int32")]
    [InlineData("=Not {I64}", "Int64")]
    [InlineData("=Not {Dbl}", "Int64")]
    [InlineData("=Not {Nul}", "Int32")]
    [InlineData("=CStr({I32})", "String")]
    [InlineData("={Nul}", "Null")]
    public void Result_types(string expression, string kind)
    {
        var run = ((RdlEvaluatedTextbox)Evaluated(Definition(Textbox(Expand(expression)))).Body[0]).Runs[0];
        run.Value.Kind.Should().Be(Enum.Parse<RdlValueKind>(kind));
    }

    // ---- IIf, Nothing, Or and = in a value (README of the reference, the section of the data-iif-* cases) ----------

    [Theory]
    // the condition: a Boolean, a number unless zero, a null and Nothing false, a string read as a Boolean or a number
    [InlineData("=IIf(True, 1, 2)", "1")]
    [InlineData("=IIf({Bool}, 1, 2)", "1")]
    [InlineData("=IIf({I32}, 1, 2)", "1")]
    [InlineData("=IIf({Zero}, 1, 2)", "2")]
    [InlineData("=IIf({Dbl}, 1, 2)", "1")]
    [InlineData("=IIf({DecZero}, 1, 2)", "2")]
    [InlineData("=IIf({Nul}, 1, 2)", "2")]
    [InlineData("=IIf(Nothing, 1, 2)", "2")]
    [InlineData("=IIf({Str}, 1, 2)", "1")]
    [InlineData("=IIf(\"0\", 1, 2)", "2")]
    [InlineData("=IIf(\"true\", 1, 2)", "1")]
    [InlineData("=IIf({Txt}, 1, 2)", "#Error")]
    [InlineData("=IIf(\"\", 1, 2)", "#Error")]
    [InlineData("=IIf({Date}, 1, 2)", "#Error")]
    [InlineData("=IIf({Txt} + 1, 1, 2)", "#Error")]
    // both values are evaluated: one that fails fails the IIf also when it is not taken; an infinity is no failure
    [InlineData("=IIf(True, 1, {Txt} + 7)", "#Error")]
    [InlineData("=IIf(False, {Txt} + 7, 1)", "#Error")]
    [InlineData("=IIf(True, 1, {Dec} / {DecZero})", "#Error")]
    [InlineData("=IIf(True, 1, {I32} / {Zero})", "1")]
    [InlineData("=IIf({DecZero} = 0, Nothing, {Dec} / {DecZero})", "#Error")]
    [InlineData("=IIf({Zero} = 0, Nothing, {I32} / {Zero})", "")]
    [InlineData("=IIf({Zero} = 0, Nothing, {Dbl} / {Zero})", "")]
    [InlineData("=IIf({Zero} = 0, Nothing, {Dbl} / {Zero}) & \"|\"", "|")]
    // the taken value with its type
    [InlineData("=IIf(True, {Dec}, {I32})", "7.5")]
    [InlineData("=IIf(False, {Dec}, {I32})", "7")]
    [InlineData("={I32} / IIf(True, {Two}, {Dec})", "3.5")]
    [InlineData("={Two} / IIf(False, 3, {Dec})", "0.2666666666666666666666666667")]
    [InlineData("={Dec} / IIf(True, {Two}, {Dbl})", "3.75")]
    [InlineData("=IIf(True, {Dec}, 0) * 100", "750.0")]
    [InlineData("=IIf(True, {Dec}, 0) & \"|\"", "7.5|")]
    [InlineData("=CStr(IIf(True, {Dec}, 0))", "7.5")]
    [InlineData("=IIf(True, Nothing, 1) * 100", "0")]
    [InlineData("=IIf(True, Nothing, 1) + 1", "1")]
    [InlineData("=IIf(True, Nothing, 1) & \"|\"", "|")]
    [InlineData("=IIf(False, 1, IIf(True, 2, 3))", "2")]
    [InlineData("=IIf(IIf(True, False, True), 1, 2)", "2")]
    [InlineData("=IIf(True, {Date}, 1)", "3/15/2026 2:30:05 PM")]
    [InlineData("=IIf(True, {Txt}, 1)", "abc")]
    [InlineData("=IIf(True, {Bool}, 1)", "True")]
    // Nothing: empty, a zero of the other operand's type in arithmetic, empty in &
    [InlineData("=Nothing", "")]
    [InlineData("=Nothing & \"|\"", "|")]
    [InlineData("=Nothing * 100", "0")]
    [InlineData("=Nothing + 1", "1")]
    [InlineData("=1 / Nothing", "∞")]
    [InlineData("=Nothing - Nothing", "0")]
    [InlineData("={Dec} / Nothing", "#Error")]
    [InlineData("={I32} / Nothing", "∞")]
    [InlineData("={Dbl} / Nothing", "∞")]
    [InlineData("=Nothing - {Dec}", "-7.5")]
    [InlineData("={Nul} * 100", "0")]
    // = with Nothing, and = in a value
    [InlineData("=Nothing = 0", "True")]
    [InlineData("=Nothing = \"\"", "True")]
    [InlineData("=Nothing = Nothing", "True")]
    [InlineData("={Nul} = Nothing", "True")]
    [InlineData("={Zero} = Nothing", "True")]
    [InlineData("={DecZero} = Nothing", "True")]
    [InlineData("={Txt} = Nothing", "False")]
    [InlineData("={Date} = Nothing", "False")]
    [InlineData("=IIf({Nul} = 0, Nothing, 1)", "")]
    [InlineData("=IIf({Nul} = Nothing, 1, 2)", "1")]
    [InlineData("={DecZero} = {Zero}", "True")]
    [InlineData("={Dec} = {I32}", "False")]
    [InlineData("={Txt} = \"ABC\"", "False")]
    [InlineData("={Date} = {Date}", "True")]
    [InlineData("={Str} = 12", "True")]
    [InlineData("={Txt} = 0", "#Error")]
    // Or: logical on Booleans, bit by bit on numbers, a Boolean -1 or 0, a null false or 0, a string read
    [InlineData("=True Or False", "True")]
    [InlineData("=False Or False", "False")]
    [InlineData("=1 Or 2", "3")]
    [InlineData("=12 Or 3", "15")]
    [InlineData("={Bool} Or 2", "-1")]
    [InlineData("=False Or 2", "2")]
    [InlineData("=Nothing Or True", "True")]
    [InlineData("=Nothing Or False", "False")]
    [InlineData("={Nul} Or False", "False")]
    [InlineData("={Nul} Or 2", "2")]
    [InlineData("={Bool} Or \"True\"", "True")]
    [InlineData("=False Or \"12\"", "True")]
    [InlineData("=False Or \"0\"", "False")]
    [InlineData("={Bool} Or {Txt}", "#Error")]
    [InlineData("={Bool} Or {Txt} = 0", "#Error")]
    [InlineData("={Txt} = 0 Or {Bool}", "#Error")]
    [InlineData("={Bool} Or {Dec} / {DecZero}", "#Error")]
    [InlineData("={Dec} Or 0", "8")]
    [InlineData("={I64} Or 8", "15")]
    [InlineData("={Date} Or 1", "#Error")]
    [InlineData("=\"12\" Or \"3\"", "15")]
    [InlineData("=\"12\" Or 1", "13")]
    [InlineData("=\"True\" Or 1", "#Error")]
    [InlineData("=\"0\" Or False", "False")]
    [InlineData("=\"abc\" Or True", "#Error")]
    // a null or Nothing against a value counts as that value's empty value
    [InlineData("={Nul} = False", "True")]
    [InlineData("=False = {Nul}", "True")]
    [InlineData("=Nothing = True", "False")]
    [InlineData("={Nul} = {Date}", "False")]
    // precedence: arithmetic and & before =, = before Not, Not before Or
    [InlineData("=0 = 0 Or 1 = 0", "True")]
    [InlineData("=2 Or 1 = 1", "-1")]
    [InlineData("=1 = 1 Or 2", "-1")]
    [InlineData("=1 + 1 = 2 Or False", "True")]
    [InlineData("=1 & 2 Or 1", "13")]
    [InlineData("={I32} Or 2 + 4", "7")]
    [InlineData("=1 Or 2 * 4", "9")]
    [InlineData("=1 Or 2 & \"|\"", "#Error")]
    [InlineData("=Not False Or False", "True")]
    [InlineData("=Not 1 Or 2", "-2")]
    [InlineData("=1 + 2 & 3", "33")]
    [InlineData("=1 & 2 = 12", "True")]
    [InlineData("=Not 0 = 1", "True")]
    [InlineData("=Not True Or True", "True")]
    [InlineData("=0 = 1 Or 1", "1")]
    [InlineData("=1 & 2 Or 4", "12")]
    [InlineData("=2 Or 1 & 4", "14")]
    [InlineData("=2 Or 1 + 1", "2")]
    [InlineData("=3 * 2 Or 1", "7")]
    public void IIf_Nothing_Or_and_equal_in_a_value(string expression, string expected) =>
        Print(expression).Should().Be(expected);

    [Theory]
    [InlineData("=Nothing")]
    [InlineData("=IIf(True, Nothing, 1)")]
    [InlineData("={Nul}")]
    public void Nothing_prints_nothing_under_every_format_and_language(string expression)
    {
        foreach (var format in new[] { "", "<Format>f2</Format>", "<Format>n2</Format>", "<Format>yyyy-MM-dd</Format>" })
        {
            Print(expression, format).Should().BeEmpty(format);
            Print(expression, format + "<Language>nl-NL</Language>").Should().BeEmpty(format);
            Print(expression, format, Dutch).Should().BeEmpty(format);
        }
    }

    [Theory]
    [InlineData("={DecZero} = {Zero}", "True")]
    [InlineData("={Txt} = \"ABC\"", "False")]
    [InlineData("=True Or False", "True")]
    public void A_boolean_prints_true_or_false_under_every_format_and_language(string expression, string expected)
    {
        foreach (var format in new[] { "", "<Format>f2</Format>", "<Format>n2</Format>" })
        {
            Print(expression, format).Should().Be(expected, format);
            Print(expression, format + "<Language>nl-NL</Language>").Should().Be(expected, format);
            Print(expression, format, Dutch).Should().Be(expected, format);
        }
    }

    [Theory]
    [InlineData("=IIf(True, {Dec}, {I32})", "Decimal")]
    [InlineData("=IIf(False, {Dec}, {I32})", "Int32")]
    [InlineData("=IIf(True, Nothing, 1)", "Null")]
    [InlineData("=1 Or 2", "Int32")]
    [InlineData("={Bool} Or 2", "Int32")]
    [InlineData("={Nul} Or 2", "Int32")]
    [InlineData("={I64} Or 1", "Int64")]
    [InlineData("={Dec} Or 1", "Int64")]
    [InlineData("={Str} Or 1", "Int64")]
    [InlineData("=True Or 1 = 1", "Boolean")]
    [InlineData("=Nothing Or True", "Boolean")]
    public void IIf_and_Or_result_types(string expression, string kind)
    {
        var run = ((RdlEvaluatedTextbox)Evaluated(Definition(Textbox(Expand(expression)))).Body[0]).Runs[0];
        run.Value.Kind.Should().Be(Enum.Parse<RdlValueKind>(kind));
    }

    [Fact]
    public void Or_and_IIf_print_their_value_under_f2_in_dutch()
    {
        Print("=1 Or 2", "<Format>f2</Format><Language>nl-NL</Language>").Should().Be("3,00");
        Print("=IIf(True, {Dec}, 0) * 100", "<Format>f2</Format><Language>nl-NL</Language>").Should().Be("750,00");
    }

    [Fact]
    public void Sum_of_an_IIf_takes_the_value_of_each_row()
    {
        var text = Report(Textbox("=Sum(IIf(Fields!A.Value = 0, 1, Fields!A.Value))"), DataSets(DataSet("D", "A")));
        string Sum(params RdlValue[] values) =>
            ((RdlEvaluatedTextbox)Evaluated(text, new RdlData { DataSets = [new RdlDataSet("D", ["A"], [.. values.Select(value => (ValueList<RdlValue>)[value])])] }).Body[0]).Text;
        Sum(0m, 0m).Should().Be("2");
        Sum(2.00m, 1.00m).Should().Be("3.00");
        Sum(0, 0).Should().Be("2");
        Sum(0m, 2.00m).Should().Be("#Error", "an Int32 1 and a Decimal 2.00 are data of mixed types (data-iif-sum-mixed)");
        Sum(0.0, 2.0).Should().Be("3");
        Sum(0, 2).Should().Be("3");
    }

    [Fact]
    public void Sum_keeps_the_type_of_its_values()
    {
        var text = Report(Textbox("=Sum(Fields!A.Value)"), DataSets(DataSet("D", "A")));
        RdlValueKind Kind(params RdlValue[] values) =>
            ((RdlEvaluatedTextbox)Evaluated(text, new RdlData { DataSets = [new RdlDataSet("D", ["A"], [.. values.Select(value => (ValueList<RdlValue>)[value])])] }).Body[0]).Runs[0].Value.Kind;
        Kind(1, 2).Should().Be(RdlValueKind.Double);
        Kind(int.MaxValue, 1).Should().Be(RdlValueKind.Double);
        Kind(long.MaxValue, 1L).Should().Be(RdlValueKind.Double);
        Kind(long.MaxValue - 1, 1L).Should().Be(RdlValueKind.Double);
        Kind(1.5m, 2m).Should().Be(RdlValueKind.Decimal);
        Kind(1.5, 2).Should().Be(RdlValueKind.Double);
        Kind(RdlValue.Null, RdlValue.Null).Should().Be(RdlValueKind.Null);
    }

    [Theory]
    [InlineData("={I32} & {Dec}", "77,5")]
    [InlineData("={Str} + {I32}", "19")]
    [InlineData("=\"1234.5\" + 7", "12352")]
    [InlineData("=CStr(\"1234,5\" + 7)", "1241,5")]
    [InlineData("=\"1234.5\" = 12345", "True")]
    [InlineData("=CStr({Big})", "1234567,891")]
    [InlineData("=CStr({Date})", "15-3-2026 14:30:05")]
    [InlineData("=CStr({Midnight})", "5-1-2026")]
    [InlineData("={Date} = \"15-3-2026 14:30:05\"", "True")]
    public void Conversions_inside_an_expression_follow_the_report_language(string expression, string expected)
    {
        Print(expression, after: Dutch).Should().Be(expected);
        Print(expression, "<Language>en-US</Language>", after: Dutch).Should().Be(expected);
    }

    [Theory]
    [InlineData("{Big}", "n2", "1,234,567.89", "1.234.567,89")]
    [InlineData("{Big}", "n3", "1,234,567.891", "1.234.567,891")]
    [InlineData("{Big}", "n4", "1,234,567.8910", "1.234.567,8910")]
    [InlineData("{Big}", "f2", "1234567.89", "1234567,89")]
    [InlineData("{Neg}", "n2", "-1,234.50", "-1.234,50")]
    [InlineData("{Mid}", "n2", "2.36", "2,36")]
    [InlineData("{Mid}", "f2", "2.36", "2,36")]
    [InlineData("{DecMid}", "n2", "-2.35", "-2,35")]
    [InlineData("{I32}", "n2", "7.00", "7,00")]
    [InlineData("{LMax}", "n2", "9,223,372,036,854,775,807.00", "9.223.372.036.854.775.807,00")]
    [InlineData("{Max}", "f2", "2147483647.00", "2147483647,00")]
    [InlineData("{Huge}", "n2", "100,000,000,000,000,000,000.00", "100.000.000.000.000.000.000,00")]
    [InlineData("{Tiny}", "n4", "0.0000", "0,0000")]
    [InlineData("0 - {Tiny}", "n4", "0.0000", "0,0000")]
    [InlineData("{I32} / {Zero}", "n2", "∞", "∞")]
    [InlineData("{Txt}", "n2", "abc", "abc")]
    [InlineData("{Str}", "f2", "12", "12")]
    [InlineData("{Bool}", "n2", "True", "True")]
    [InlineData("{Nul}", "n2", "", "")]
    [InlineData("{Date}", "n2", "n2", "n2")]
    [InlineData("{Date}", "yyyy-MM-dd", "2026-03-15", "2026-03-15")]
    [InlineData("{Date}", "MMMM yyyy", "March 2026", "maart 2026")]
    [InlineData("{Morning}", "MMMM yyyy", "August 2026", "augustus 2026")]
    [InlineData("{Date}", "MM-dd-yyyy", "03-15-2026", "03-15-2026")]
    [InlineData("{Date}", "dd/MM/yyyy", "15/03/2026", "15-03-2026")]
    [InlineData("{I32}", "dd/MM/yyyy", "dd/MM/yyyy", "dd/MM/yyyy")]
    [InlineData("{Neg}", "MM-dd-yyyy", "-MM-dd-yyyy", "-MM-dd-yyyy")]
    [InlineData("0 - {I32}", "yyyy-MM-dd", "-yyyy-MM-dd", "-yyyy-MM-dd")]
    [InlineData("{Zero}", "MMMM yyyy", "MMMM yyyy", "MMMM yyyy")]
    [InlineData("{Date}", "f2", "02", "02")]
    [InlineData("{Date}", "n4", "n4", "n4")]
    [InlineData("{Dbl}", "MMMM yyyy", "MMMM yyyy", "MMMM yyyy")]
    [InlineData("{Bool}", "yyyy-MM-dd", "True", "True")]
    [InlineData("{Txt}", "dd/MM/yyyy", "abc", "abc")]
    [InlineData("{Nul}", "yyyy-MM-dd", "", "")]
    public void Formats_per_type_in_both_languages(string value, string format, string english, string dutch)
    {
        Print("=" + value, $"<Format>{format}</Format>").Should().Be(english);
        Print("=" + value, $"<Format>{format}</Format><Language>nl-NL</Language>").Should().Be(dutch);
        Print("=" + value, $"<Format>{format}</Format>", Dutch).Should().Be(dutch);
    }

    [Theory]
    [InlineData("{Txt}", "abc", "abc")]
    [InlineData("{Bool}", "True", "True")]
    [InlineData("{I32}", "7", "7")]
    [InlineData("{LMax}", "9223372036854775807", "9223372036854775807")]
    [InlineData("{Trail}", "1234.50", "1234,50")]
    [InlineData("{Dbl}", "2.5", "2,5")]
    [InlineData("{Huge}", "1E+20", "1E+20")]
    [InlineData("{Tiny}", "1.5E-07", "1,5E-07")]
    [InlineData("{Tiny} * 1000", "0.00015", "0,00015")]
    [InlineData("{Neg}", "-1234.5", "-1234,5")]
    [InlineData("{Date}", "3/15/2026 2:30:05 PM", "15-3-2026 14:30:05")]
    [InlineData("{Midnight}", "1/5/2026 12:00:00 AM", "5-1-2026 00:00:00")]
    [InlineData("{Morning}", "8/9/2026 9:05:00 AM", "9-8-2026 09:05:00")]
    [InlineData("{Nul}", "", "")]
    [InlineData("0 - {Zero} * {Dbl}", "0", "0")]
    [InlineData("2 / 3", "0.666666666666667", "0,666666666666667")]
    [InlineData("1000000000000000 * {Dbl}", "2.5E+15", "2,5E+15")]
    [InlineData("100000000000000 * {Dbl}", "250000000000000", "250000000000000")]
    public void Default_print_in_both_languages(string value, string english, string dutch)
    {
        Print("=" + value).Should().Be(english);
        Print("=" + value, after: Dutch).Should().Be(dutch);
    }

    [Fact]
    public void A_language_in_the_box_style_changes_nothing()
    {
        var text = Definition(Textbox(Expand("={Big}"), "<Style><Language>nl-NL</Language></Style>"));
        ((RdlEvaluatedTextbox)Evaluated(text).Body[0]).Text.Should().Be("1234567.891");
    }

    private static List<string> GroupTexts(string[] keys)
    {
        var filter = "<Filters><Filter><FilterExpression>=Fields!K.Value</FilterExpression><Operator>Equal</Operator><FilterValues><FilterValue>i</FilterValue></FilterValues></Filter></Filters>";
        var tablix = $"""
            <Tablix Name="T"><TablixBody><TablixColumns><TablixColumn><Width>1in</Width></TablixColumn></TablixColumns>
            <TablixRows><TablixRow><Height>1in</Height><TablixCells><TablixCell><CellContents><Textbox Name="C"><Paragraphs><Paragraph><TextRuns><TextRun><Value>=First(Fields!K.Value) &amp; "=" &amp; CountRows()</Value></TextRun></TextRuns></Paragraph></Paragraphs></Textbox></CellContents></TablixCell></TablixCells></TablixRow></TablixRows></TablixBody>
            <TablixColumnHierarchy><TablixMembers><TablixMember /></TablixMembers></TablixColumnHierarchy>
            <TablixRowHierarchy><TablixMembers><TablixMember><Group Name="G"><GroupExpressions><GroupExpression>=Fields!K.Value</GroupExpression></GroupExpressions></Group></TablixMember></TablixMembers></TablixRowHierarchy>
            <DataSetName>K</DataSetName></Tablix>
            """;
        var text = Report(tablix + tablix.Replace("Name=\"T\"", "Name=\"F\"", StringComparison.Ordinal).Replace("Name=\"C\"", "Name=\"D\"", StringComparison.Ordinal).Replace("Name=\"G\"", "Name=\"H\"", StringComparison.Ordinal).Replace("</DataSetName>", "</DataSetName>" + filter, StringComparison.Ordinal), DataSets(DataSet("K", "K")));
        var data = new RdlData { DataSets = [new RdlDataSet("K", ["K"], [.. keys.Select(key => (ValueList<RdlValue>)[key])])] };
        return [.. ReferenceData.Printing(Evaluated(text, data)).Select(box => box.Text)];
    }

    [Theory]
    [InlineData("de-CH")]
    [InlineData("tr-TR")]
    [InlineData("ar-SA")]
    [InlineData("fa-IR")]
    public void The_machine_culture_changes_nothing(string culture)
    {
        string[] values = ["={Big}", "={Neg}", "={Dbl} / 3", "={Date}", "={Midnight}", "=CStr({Date})", "={Str} + {I32}", "=\"1234.5\" + 7", "={Txt} = \"ABC\"", "=0 - {I32}", "=0 - {I64}", "={Date} = \"3/15/2026 2:30:05 PM\"", "={Date} = \"15-3-2026 14:30:05\"", "=\"i\" = \"I\""];
        string[] formats = ["", "<Format>n2</Format>", "<Format>f2</Format>", "<Format>MMMM yyyy</Format>", "<Format>dd/MM/yyyy</Format>"];
        var cases = (from value in values from format in formats from language in new[] { "", "<Language>nl-NL</Language>" } select (value, format + language)).ToList();
        var expected = cases.Select(item => Print(item.value, item.Item2)).ToList();
        var original = CultureInfo.CurrentCulture;
        var originalUi = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
            1234.5.ToString("N1", CultureInfo.CurrentCulture).Should().NotBe("1,234.5", "the machine's culture data is real here");
            cases.Select(item => Print(item.value, item.Item2)).Should().Equal(expected);
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
            CultureInfo.CurrentUICulture = originalUi;
        }

        expected.Should().Contain(["1234567.891", "1.234.567,89", "March 2026", "maart 2026", "15-03-2026", "1241.5", "False", "-7", "True"]);
        string[] keys = ["i", "I", "ı", "İ", "b"];
        var grouped = GroupTexts(keys);
        grouped.Should().Equal("i=2", "ı=1", "İ=1", "b=1", "i=2");
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
            GroupTexts(keys).Should().Equal(grouped);
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
            CultureInfo.CurrentUICulture = originalUi;
        }
    }
}
