using System.Text;
using Ave.Extensions.Documents.Core;
using Ave.Extensions.Documents.Rdl;
using Ave.Extensions.Documents.Rdl.Expressions;
using Ave.Extensions.Documents.Rdl.Model;
using static UnitTests.Extensions.Documents.Rdl.Rdl;

namespace UnitTests.Extensions.Documents.Rdl;

/// <summary>The expression subset: what it parses to, and every construct outside it refused at its place.</summary>
public class ExpressionTests
{
    private static readonly string Data = DataSets(DataSet("Lines", "Amount", "Name")) + "<ReportParameters><ReportParameter Name=\"Title\"><DataType>String</DataType></ReportParameter></ReportParameters>";

    private static RdlExpression Parsed(string expression)
    {
        var (parsed, problem) = RdlExpressionParser.Parse(expression, index => new TextPosition(1, index + 1));
        problem.Should().BeNull(problem?.Message);
        return parsed!;
    }

    private static RdlExpressionProblem Refused(string expression)
    {
        var (parsed, problem) = RdlExpressionParser.Parse(expression, index => new TextPosition(1, index + 1));
        parsed.Should().BeNull();
        return problem!;
    }

    /// <summary>The tree as text: constants as written in C#, operators in brackets.</summary>
    private static string Shape(RdlExpression expression) =>
        expression switch
        {
            RdlStringLiteral text => $"\"{text.Value}\"",
            RdlIntegerLiteral number => number.Value.ToString(System.Globalization.CultureInfo.InvariantCulture),
            RdlBooleanLiteral boolean => boolean.Value ? "True" : "False",
            RdlNothingLiteral => "Nothing",
            RdlFieldReference field => $"F:{field.Name}",
            RdlParameterReference parameter => $"P:{parameter.Name}",
            RdlCall call => $"{call.Function}({(call.Argument is null ? string.Empty : Shape(call.Argument))}{(call.Scope is null ? string.Empty : $"@{call.Scope}")})",
            RdlIIf iif => $"IIf({Shape(iif.Condition)}, {Shape(iif.WhenTrue)}, {Shape(iif.WhenFalse)})",
            RdlNot not => $"(Not {Shape(not.Operand)})",
            RdlBinary binary => $"({Shape(binary.Left)} {Symbol(binary.Operator)} {Shape(binary.Right)})",
            _ => "?",
        };

    private static string Symbol(RdlBinaryOperator op) =>
        op switch
        {
            RdlBinaryOperator.Multiply => "*",
            RdlBinaryOperator.Divide => "/",
            RdlBinaryOperator.Add => "+",
            RdlBinaryOperator.Subtract => "-",
            RdlBinaryOperator.Concatenate => "&",
            RdlBinaryOperator.Or => "Or",
            _ => "=",
        };

    [Theory]
    [InlineData("=\"a\"", "\"a\"")]
    [InlineData("=\"say \"\"hi\"\"\"", "\"say \"hi\"\"")]
    [InlineData("=\"\"", "\"\"")]
    [InlineData("=42", "42")]
    [InlineData("=3000000000", "3000000000")]
    [InlineData("=True", "True")]
    [InlineData("=false", "False")]
    [InlineData("=NOTHING", "Nothing")]
    [InlineData("=vbNewLine", "\"\r\n\"")]
    [InlineData("=VBCRLF", "\"\r\n\"")]
    [InlineData("=Fields!Amount.Value", "F:Amount")]
    [InlineData("=fields!Amount.value", "F:Amount")]
    [InlineData("=Parameters!Title.Value", "P:Title")]
    [InlineData("=First(Fields!Name.Value)", "First(F:Name)")]
    [InlineData("=First(Fields!Name.Value, \"Lines\")", "First(F:Name@Lines)")]
    [InlineData("=sum(Fields!Amount.Value,\"Lines\")", "Sum(F:Amount@Lines)")]
    [InlineData("=CountRows()", "CountRows()")]
    [InlineData("=CountRows(\"Lines\")", "CountRows(@Lines)")]
    [InlineData("=CStr(1)", "CStr(1)")]
    [InlineData("=Not True", "(Not True)")]
    [InlineData("=IIf(True, 1, 2)", "IIf(True, 1, 2)")]
    [InlineData("=iif(Sum(Fields!Amount.Value) = 0, Nothing, 1 / Sum(Fields!Amount.Value))", "IIf((Sum(F:Amount) = 0), Nothing, (1 / Sum(F:Amount)))")]
    [InlineData("=IIf(False, 1, IIf(True, 2, 3))", "IIf(False, 1, IIf(True, 2, 3))")]
    [InlineData("=True Or False", "(True Or False)")]
    [InlineData("=1 oR 2", "(1 Or 2)")]
    public void Constants_references_and_calls(string expression, string shape) =>
        Shape(Parsed(expression)).Should().Be(shape);

    [Theory]
    [InlineData("=1 + 2 * 3", "(1 + (2 * 3))")]
    [InlineData("=1 * 2 + 3", "((1 * 2) + 3)")]
    [InlineData("=1 - 2 - 3", "((1 - 2) - 3)")]
    [InlineData("=8 / 4 / 2", "((8 / 4) / 2)")]
    [InlineData("=(1 + 2) * 3", "((1 + 2) * 3)")]
    [InlineData("=\"a\" & 1 + 2", "(\"a\" & (1 + 2))")]
    [InlineData("=1 + 2 & \"b\"", "((1 + 2) & \"b\")")]
    [InlineData("=\"a\" & \"b\" = \"ab\"", "((\"a\" & \"b\") = \"ab\")")]
    [InlineData("=1 = 1 = True", "((1 = 1) = True)")]
    [InlineData("=Not 1 = 2", "(Not (1 = 2))")]
    [InlineData("=Not \"a\" & \"b\" = \"ab\"", "(Not ((\"a\" & \"b\") = \"ab\"))")]
    [InlineData("=1 = Not 2 = 3", "(1 = (Not (2 = 3)))")]
    [InlineData("=Not Not True", "(Not (Not True))")]
    [InlineData("=((1))", "1")]
    [InlineData("=0 = 0 Or 1 = 0", "((0 = 0) Or (1 = 0))")]
    [InlineData("=2 Or 1 = 1", "(2 Or (1 = 1))")]
    [InlineData("=1 & 2 Or 1", "((1 & 2) Or 1)")]
    [InlineData("=1 Or 2 * 4", "(1 Or (2 * 4))")]
    [InlineData("=1 Or 2 & \"|\"", "(1 Or (2 & \"|\"))")]
    [InlineData("=Not False Or False", "((Not False) Or False)")]
    [InlineData("=Not 1 Or 2", "((Not 1) Or 2)")]
    [InlineData("=1 Or 2 Or 4", "((1 Or 2) Or 4)")]
    [InlineData("=1 Or Not 2", "(1 Or (Not 2))")]
    public void Operators_bind_as_in_Visual_Basic(string expression, string shape) =>
        Shape(Parsed(expression)).Should().Be(shape);

    [Theory]
    [InlineData("=\t1\n+\r\n2 ", "(1 + 2)")]
    [InlineData("=  Fields!Amount.Value  *  2", "(F:Amount * 2)")]
    [InlineData("=fIrSt( Fields!Amount.Value , \"Lines\" )", "First(F:Amount@Lines)")]
    public void White_space_and_casing(string expression, string shape) =>
        Shape(Parsed(expression)).Should().Be(shape);

    [Theory]
    [InlineData("=Switch(True, 1)", "Switch", 1)]
    [InlineData("=Choose(1, 2)", "Choose", 1)]
    [InlineData("=IsNothing(1)", "IsNothing", 1)]
    [InlineData("=If(True, 1, 2)", "If", 1)]
    [InlineData("=Format(1, \"0\")", "Format", 1)]
    [InlineData("=Globals!PageNumber", "Globals!PageNumber", 1)]
    [InlineData("=User!UserID", "User!UserID", 1)]
    [InlineData("=ReportItems!Box.Value", "ReportItems!Box", 1)]
    [InlineData("=Fields!Amount.IsMissing", "Fields!Amount.IsMissing", 1)]
    [InlineData("=Parameters!Title.Label", "Parameters!Title.Label", 1)]
    [InlineData("=Fields!Amount", "Fields!Amount", 1)]
    [InlineData("=1 + Count(Fields!Amount.Value)", "Count", 5)]
    [InlineData("=Code.Double(1)", "Code.Double", 1)]
    [InlineData("=Today", "Today", 1)]
    [InlineData("=TypeName(1)", "TypeName", 1)]
    public void Other_functions_and_collections_are_refused_with_their_name(string expression, string name, int column)
    {
        var problem = Refused(expression);
        problem.Code.Should().Be(RdlErrorCodes.Unsupported.Function);
        problem.Value.Should().Be(name);
        problem.Index.Should().Be(column);
        problem.Message.Should().Contain(name);
    }

    [Theory]
    [InlineData("=1 <> 2", "<>", 3)]
    [InlineData("=1 < 2", "<", 3)]
    [InlineData("=1 > 2", ">", 3)]
    [InlineData("=1 <= 2", "<=", 3)]
    [InlineData("=1 >= 2", ">=", 3)]
    [InlineData("=True And False", "And", 6)]
    [InlineData("=True AndAlso False", "AndAlso", 6)]
    [InlineData("=True OrElse False", "OrElse", 6)]
    [InlineData("=True Xor False", "Xor", 6)]
    [InlineData("=5 Mod 2", "Mod", 3)]
    [InlineData("=5 \\ 2", "\\", 3)]
    [InlineData("=5 ^ 2", "^", 3)]
    [InlineData("=-1", "-", 1)]
    [InlineData("=+1", "+", 1)]
    [InlineData("=1 + -1", "-", 5)]
    [InlineData("=1.5", "1.5", 1)]
    [InlineData("=.5", ".5", 1)]
    [InlineData("=1E3", "1E3", 1)]
    [InlineData("=1D", "1D", 1)]
    [InlineData("=10L", "10L", 1)]
    [InlineData("=&H1F", "&H1F", 1)]
    [InlineData("=#1/2/2020#", "#1/2/2020#", 1)]
    [InlineData("=\"a\"c", "\"a\"c", 1)]
    [InlineData("=Fields![Order Date].Value", "[Order Date]", 8)]
    [InlineData("=First(Fields!Amount.Value, Parameters!Title.Value)", "Parameters", 28)]
    [InlineData("=Sum(Fields!Amount.Value, \"Lines\", \"x\")", "x", 35)]
    [InlineData("=Fields!Amount.Value.Length", ".", 20)]
    [InlineData("=\"a\" Like \"b\"", "Like", 5)]
    public void Other_operators_and_literals_are_refused_at_their_place(string expression, string value, int column)
    {
        var problem = Refused(expression);
        problem.Code.Should().Be(RdlErrorCodes.Unsupported.Expression, problem.Message);
        problem.Value.Should().Be(value);
        problem.Index.Should().Be(column);
    }

    [Theory]
    [InlineData("=", 1)]
    [InlineData("=1 +", 4)]
    [InlineData("=(1 + 2", 7)]
    [InlineData("=1 + 2)", 6)]
    [InlineData("=\"open", 1)]
    [InlineData("=1 2", 3)]
    [InlineData("=1 @ 2", 3)]
    [InlineData("=Sum()", 5)]
    [InlineData("=CStr()", 6)]
    [InlineData("=CStr(1, 2)", 9)]
    [InlineData("=First(,)", 7)]
    [InlineData("=Fields!", 8)]
    [InlineData("=Not", 4)]
    [InlineData("=99999999999999999999", 1)]
    [InlineData("=1 * And", 5)]
    [InlineData("=1 * Or", 5)]
    [InlineData("=Or 1", 1)]
    [InlineData("=IIf(True, 1)", 12)]
    [InlineData("=IIf(True, 1, 2, 3)", 17)]
    [InlineData("=IIf()", 5)]
    public void Text_that_is_no_expression_is_invalid(string expression, int index)
    {
        var problem = Refused(expression);
        problem.Code.Should().Be(RdlErrorCodes.Invalid.Expression, problem.Message);
        problem.Index.Should().Be(index, problem.Message);
    }

    [Fact]
    public void Operators_and_brackets_nested_past_the_limit_are_refused()
    {
        var deep = "=" + new string('(', 300) + "1" + new string(')', 300);
        Refused(deep).Code.Should().Be(RdlErrorCodes.Unsupported.Expression);
        var chain = "=1" + string.Concat(Enumerable.Repeat(" + 1", 300));
        Refused(chain).Code.Should().Be(RdlErrorCodes.Unsupported.Expression);
        var nots = "=" + string.Concat(Enumerable.Repeat("Not ", 300)) + "True";
        Refused(nots).Code.Should().Be(RdlErrorCodes.Unsupported.Expression);
        Parsed("=" + new string('(', 200) + "1" + new string(')', 200)).Should().BeOfType<RdlIntegerLiteral>();
        Parsed("=1" + string.Concat(Enumerable.Repeat(" + 1", 200))).Should().BeOfType<RdlBinary>();
    }

    [Fact]
    public void IIf_nested_past_the_limit_is_refused_and_below_it_parses()
    {
        static string Nested(int depth) => "=" + string.Concat(Enumerable.Repeat("IIf(True, 1, ", depth)) + "2" + new string(')', depth);
        var refused = Refused(Nested(1000));
        refused.Code.Should().Be(RdlErrorCodes.Unsupported.Expression);
        refused.Message.Should().Contain("256").And.Contain("IIf");
        Refused(Nested(256)).Code.Should().Be(RdlErrorCodes.Unsupported.Expression);
        Parsed(Nested(255)).Should().BeOfType<RdlIIf>();
        Refused("=" + new string('(', 256) + "1" + new string(')', 256)).Code.Should().Be(RdlErrorCodes.Unsupported.Expression, "an IIf counts as a bracket does");
        Parsed("=" + new string('(', 255) + "1" + new string(')', 255)).Should().BeOfType<RdlIntegerLiteral>();
        var chain = "=" + string.Concat(Enumerable.Repeat("1 Or ", 1000)) + "1";
        Refused(chain).Code.Should().Be(RdlErrorCodes.Unsupported.Expression);
    }

    [Fact]
    public void A_refusal_in_a_file_stands_at_its_line_and_column_also_across_lines()
    {
        var text = Report(Textbox("=Fields!Amount.Value &amp;\n          \"x\" &amp;\n   Choose(1, 2)"), Data);
        Problem(text).ShouldBe(RdlErrorCodes.Unsupported.Function, At(text, "Choose"), "Choose");
    }

    [Fact]
    public void A_place_counts_entity_references_as_written()
    {
        var text = Report(Textbox("=\"&lt;&amp;&#x1F600;\" &amp; 1 &lt;&gt; 2"), Data);
        Problem(text).ShouldBe(RdlErrorCodes.Unsupported.Expression, At(text, "&lt;&gt;"), "<>");
    }

    [Fact]
    public void A_place_inside_CDATA_and_after_CR_LF()
    {
        var text = Report(Textbox("<![CDATA[=1 +\r\n  2 <> 3]]>"), Data).Replace("\n", "\r\n", StringComparison.Ordinal).Replace("\r\r\n", "\r\n", StringComparison.Ordinal);
        Problem(text).ShouldBe(RdlErrorCodes.Unsupported.Expression, At(text, "<> 3"), "<>");
    }

    [Fact]
    public void An_expression_keeps_its_places()
    {
        var text = Report(Textbox("=Sum(Fields!Amount.Value, \"Lines\") + 1"), Data);
        var run = ((RdlTextbox)Read(text).Body.ReportItems[0]).Paragraph.TextRuns[0];
        var sum = (RdlBinary)run.Value.Expression!;
        sum.Position.Should().Be(At(text, "Sum("));
        sum.OperatorPosition.Should().Be(At(text, "+ 1"));
        var call = (RdlCall)sum.Left;
        call.ScopePosition.Should().Be(At(text, "\"Lines\")"));
        ((RdlFieldReference)call.Argument!).Position.Should().Be(At(text, "Fields!Amount"));
        run.Value.Position.Should().Be(At(text, "=Sum"));
        run.Value.Text.Should().Be("=Sum(Fields!Amount.Value, \"Lines\") + 1");
    }

    [Theory]
    [InlineData("x =1")]
    [InlineData("  spaces kept  ")]
    [InlineData("1 = 1")]
    public void A_value_whose_first_character_that_is_not_a_space_is_not_equals_is_a_constant(string value)
    {
        var run = ((RdlTextbox)Read(Report(Textbox(value))).Body.ReportItems[0]).Paragraph.TextRuns[0];
        run.Value.IsExpression.Should().BeFalse();
        run.Value.Value.Should().Be(value);
    }

    [Theory]
    [InlineData(" =1 + 2")]
    [InlineData("= 1 + 2")]
    [InlineData("   =1+2")]
    public void A_value_whose_first_character_that_is_not_a_space_is_equals_is_an_expression(string value)
    {
        var text = Report(Textbox(value));
        var run = ((RdlTextbox)Read(text).Body.ReportItems[0]).Paragraph.TextRuns[0];
        Shape(run.Value.Expression!).Should().Be("(1 + 2)");
        run.Value.Position.Should().Be(At(text, value.TrimStart()));
        run.Value.Text.Should().Be(value);
    }

    [Theory]
    [InlineData("=Fields !Amount.Value", 7)]
    [InlineData("=Fields! Amount.Value", 8)]
    [InlineData("=Fields!Amount .Value", 14)]
    [InlineData("=Fields!Amount. Value", 15)]
    [InlineData("=Parameters\t!Title.Value", 11)]
    [InlineData("=Parameters!Title.\nValue", 18)]
    public void White_space_around_the_bang_or_the_dot_is_invalid(string expression, int index)
    {
        var problem = Refused(expression.Replace("\\t", "\t", StringComparison.Ordinal).Replace("\\n", "\n", StringComparison.Ordinal));
        problem.Code.Should().Be(RdlErrorCodes.Invalid.Expression, problem.Message);
        problem.Index.Should().Be(index);
    }

    [Fact]
    public void White_space_around_the_bang_stands_at_its_place_in_the_file()
    {
        var text = Report(Textbox("=First(Fields!Amount .Value)"), Data);
        Problem(text).ShouldBe(RdlErrorCodes.Invalid.Expression, At(text, " .Value"), " ");
    }

    [Fact]
    public void Every_expression_problem_of_a_file_is_reported()
    {
        var text = Report(Textbox("=Switch(1)", name: "A") + Textbox("=1 Mod 2", name: "B") + Textbox("=(1", name: "C"), Data);
        Problems(text).Select(problem => problem.Code).Should().Equal(RdlErrorCodes.Unsupported.Function, RdlErrorCodes.Unsupported.Expression, RdlErrorCodes.Invalid.Expression);
    }

    [Fact]
    public void A_long_string_parses_in_time_linear_in_its_length()
    {
        var text = new StringBuilder("=\"").Append('a', 1 << 20).Append("\" & 1").ToString();
        ((RdlStringLiteral)((RdlBinary)Parsed(text)).Left).Value.Length.Should().Be(1 << 20);
    }
}
