using System.IO;
using System.Text.Json;
using Ave.Extensions.Documents.Rdl;

namespace UnitTests.Extensions.Documents.Rdl;

/// <summary>
/// Every report definition of the reference cases (tools/reference/reportviewer/cases), found, not listed: each parses
/// without a problem, except the cases named here, which use RDL outside the subset on purpose and are refused with
/// exactly the problems listed (so a case that starts to parse, or fails differently, is seen).
/// </summary>
public class ReferenceCaseTests
{
    internal static string CasesFolder => Path.Combine(Rdl.FamilyRoot(), "tools", "reference", "reportviewer", "cases");

    /// <summary>The cases outside the subset: what each one uses that the subset does not have, as code and value of each
    /// problem in file order.</summary>
    internal static readonly Dictionary<string, (string Code, string Value)[]> OutsideTheSubset = new(StringComparer.Ordinal)
    {
        // TypeName, IsNothing and Count measure how missing and null values come out.
        ["data-null-decimal.rdlc"] =
        [
            ("Function", "TypeName"), ("Function", "TypeName"), ("Function", "TypeName"), ("Function", "TypeName"), ("Function", "TypeName"),
            ("Function", "IsNothing"), ("Function", "IsNothing"), ("Function", "IsNothing"), ("Function", "Count"),
        ],
        // The formats 0.00 and d beside IIf, Nothing, Or and = (the subset takes n2, n3, n4, f2 and four date patterns):
        // their other boxes are compared by EvaluationCaseTests.Cases_outside_the_subset_by_their_format.
        ["data-iif-branches.rdlc"] = [("Value", "0.00"), ("Value", "0.00"), ("Value", "0.00"), ("Value", "0.00"), ("Value", "0.00"), ("Value", "0.00"), ("Value", "0.00"), ("Value", "0.00"), ("Value", "0.00"), ("Value", "0.00"), ("Value", "0.00"), ("Value", "0.00"), ("Value", "0.00"), ("Value", "d"), ("Value", "d"), ("Value", "d"), ("Value", "d"), ("Value", "d"), ("Value", "d"), ("Value", "d"), ("Value", "d"), ("Value", "d"), ("Value", "d"), ("Value", "d"), ("Value", "d"), ("Value", "d")],
        ["data-iif-branches-report-nl-nl.rdlc"] = [("Value", "0.00"), ("Value", "0.00"), ("Value", "0.00"), ("Value", "0.00"), ("Value", "0.00"), ("Value", "0.00"), ("Value", "0.00"), ("Value", "0.00"), ("Value", "0.00"), ("Value", "0.00"), ("Value", "0.00"), ("Value", "0.00"), ("Value", "0.00"), ("Value", "d"), ("Value", "d"), ("Value", "d"), ("Value", "d"), ("Value", "d"), ("Value", "d"), ("Value", "d"), ("Value", "d"), ("Value", "d"), ("Value", "d"), ("Value", "d"), ("Value", "d"), ("Value", "d")],
        ["data-iif-constants.rdlc"] = [("Value", "0.00"), ("Value", "d")],
        ["data-iif-constants-report-nl-nl.rdlc"] = [("Value", "0.00"), ("Value", "d")],
        ["data-iif-rules.rdlc"] = [("Value", "d"), ("Value", "d"), ("Value", "d"), ("Value", "d"), ("Value", "d"), ("Value", "0.00"), ("Value", "0.00"), ("Value", "0.00"), ("Value", "0.00"), ("Value", "d"), ("Value", "d"), ("Value", "d"), ("Value", "d")],
        // A decimal literal and a unary minus in the values of the box case.
        ["t4-box.rdlc"] = [("Expression", "1234.5"), ("Expression", "-")],
        // A group and a tablix named as an aggregate's scope: the subset takes datasets only.
        ["data-table-groups.rdlc"] = [("Expression", "ByKind"), ("Expression", "KindTable")],
        ["data-table-scopes.rdlc"] = [("Expression", "Scoped"), ("Expression", "Scoped")],
        // A tab, a line feed and a carriage return with line feed before the '=' of an expression: the subset takes an
        // expression after spaces only.
        ["data-lexical-leading.rdlc"] = [("Expression", "=1 + 1"), ("Expression", "=1 + 1"), ("Expression", "=1 + 1")],
        // vbLf and vbCr in the line-break case.
        ["t2-breaks.rdlc"] = [("Function", "vbLf"), ("Function", "vbCr")],
        // A picture straight in a table cell: the subset takes a textbox or a rectangle there.
        ["page-image-cell-cross.rdlc"] = [("Element", "Image")],
        ["page-body-wide-line.rdlc"] = [("Element", "Line")],
        ["page-body-wide-line-consume-false.rdlc"] = [("Element", "Line")],
    };

    /// <summary>Every case, but those whose JSON file beside it has a <c>fails</c> key (a fragment of the reference's
    /// refusal): a definition or data that the reference itself refuses.</summary>
    public static TheoryData<string> Cases => [.. Directory.GetFiles(CasesFolder, "*.rdlc").Where(path => !Fails(path)).Select(Path.GetFileName).OfType<string>().Order(StringComparer.Ordinal)];

    private static bool Fails(string path)
    {
        var json = Path.ChangeExtension(path, ".json");
        if (!File.Exists(json))
        {
            return false;
        }

        using var document = JsonDocument.Parse(File.ReadAllText(json));
        return document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty("fails", out _);
    }

    [Fact]
    public void The_cases_are_found() =>
        Cases.Count.Should().BeGreaterThanOrEqualTo(50);

    [Theory]
    [MemberData(nameof(Cases))]
    public void Case_parses_or_is_refused_as_listed(string name)
    {
        var bytes = File.ReadAllBytes(Path.Combine(CasesFolder, name));
        var result = RdlReport.Parse(bytes, name);
        if (OutsideTheSubset.TryGetValue(name, out var functions))
        {
            var problems = result.Error.Parts().ToList();
            problems.Select(problem => (problem.Code.ToString(), Rdl.ValueOf(problem))).Should().Equal(functions.Select(item => ($"Documents.Rdl.Unsupported.{item.Code}", (string?)item.Value)));
            return;
        }

        result.IsSuccess.Should().BeTrue(result.IsFailure ? string.Join(" | ", result.Error.Parts().Select(problem => $"{problem.Code} {problem.Message} {Rdl.Place(problem)}")) : string.Empty);
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Case_reads_the_same_from_its_text(string name)
    {
        var path = Path.Combine(CasesFolder, name);
        var fromBytes = RdlReport.Parse(File.ReadAllBytes(path), name);
        var fromText = RdlReport.Parse(File.ReadAllText(path), name);
        fromText.IsSuccess.Should().Be(fromBytes.IsSuccess);
        if (fromText.IsFailure)
        {
            fromText.Error.Parts().Select(Rdl.Place).Should().Equal(fromBytes.Error.Parts().Select(Rdl.Place));
        }
    }
}
