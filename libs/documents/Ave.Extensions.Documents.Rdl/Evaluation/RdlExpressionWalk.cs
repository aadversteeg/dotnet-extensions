using System;
using System.Collections.Generic;
using System.Linq;
using Ave.Extensions.Documents.Core;
using Ave.Extensions.Documents.Rdl.Expressions;
using Ave.Extensions.Documents.Rdl.Model;

namespace Ave.Extensions.Documents.Rdl.Evaluation;

/// <summary>Every expression of a report definition, and the datasets the report uses.</summary>
internal static class RdlExpressionWalk
{
    /// <summary>Every expression, each with whether it stands outside every tablix in the body (where a field or an
    /// aggregate without scope reads the report's only dataset).</summary>
    public static IEnumerable<(RdlExpression Expression, bool InBody)> All(RdlReport report)
    {
        var found = new List<(RdlExpression, bool)>();
        foreach (var dataSet in report.DataSets)
        {
            foreach (var filter in dataSet.Filters)
            {
                Add(found, filter.Expression, false);
                Add(found, filter.Value, false);
            }
        }

        Style(found, report.Body.Style);
        Items(found, report.Body.ReportItems, inBody: true, []);
        if (report.Page is { } page)
        {
            Style(found, page.Style);
            foreach (var section in new[] { page.PageHeader, page.PageFooter })
            {
                if (section is not null)
                {
                    Style(found, section.Style);
                    Items(found, section.ReportItems, inBody: false, []);
                }
            }
        }

        return found;
    }

    /// <summary>The datasets the report uses: a tablix's, an aggregate's scope, and the only dataset when a field or an
    /// aggregate without scope stands outside every tablix.</summary>
    public static HashSet<string> UsedDataSets(RdlReport report)
    {
        var used = new HashSet<string>(StringComparer.Ordinal);
        var tablixes = new List<string>();
        var found = new List<(RdlExpression, bool)>();
        Items(found, report.Body.ReportItems, inBody: true, tablixes);
        used.UnionWith(tablixes);
        foreach (var (expression, inBody) in All(report))
        {
            Uses(expression, inBody, scoped: false, report, used);
        }

        return used;
    }

    private static void Uses(RdlExpression expression, bool inBody, bool scoped, RdlReport report, HashSet<string> used)
    {
        switch (expression)
        {
            case RdlFieldReference when inBody && !scoped && report.DataSets.Count == 1:
                used.Add(report.DataSets[0].Name);
                break;
            case RdlCall call:
                if (call.Scope is { } scope)
                {
                    used.Add(scope);
                }
                else if (call.Function != RdlFunction.CStr && inBody && !scoped && report.DataSets.Count == 1)
                {
                    used.Add(report.DataSets[0].Name);
                }

                if (call.Argument is not null)
                {
                    Uses(call.Argument, inBody, scoped || call.Function != RdlFunction.CStr, report, used);
                }

                break;
            case RdlNot not:
                Uses(not.Operand, inBody, scoped, report, used);
                break;
            case RdlIIf iif:
                Uses(iif.Condition, inBody, scoped, report, used);
                Uses(iif.WhenTrue, inBody, scoped, report, used);
                Uses(iif.WhenFalse, inBody, scoped, report, used);
                break;
            case RdlBinary binary:
                Uses(binary.Left, inBody, scoped, report, used);
                Uses(binary.Right, inBody, scoped, report, used);
                break;
        }
    }

    private static void Add<T>(List<(RdlExpression, bool)> found, RdlProperty<T>? property, bool inBody)
    {
        if (property?.Expression is { } expression)
        {
            found.Add((expression, inBody));
        }
    }

    private static void Border(List<(RdlExpression, bool)> found, RdlBorder? border, bool inBody)
    {
        if (border is not null)
        {
            Add(found, border.Style, inBody);
            Add(found, border.Color, inBody);
            Add(found, border.Width, inBody);
        }
    }

    private static void Style(List<(RdlExpression, bool)> found, RdlStyle? style, bool inBody = false)
    {
        if (style is null)
        {
            return;
        }

        Border(found, style.Border, inBody);
        Border(found, style.TopBorder, inBody);
        Border(found, style.BottomBorder, inBody);
        Border(found, style.LeftBorder, inBody);
        Border(found, style.RightBorder, inBody);
        Add(found, style.BackgroundColor, inBody);
        Add(found, style.Color, inBody);
        Add(found, style.FontFamily, inBody);
        Add(found, style.FontSize, inBody);
        Add(found, style.FontStyle, inBody);
        Add(found, style.FontWeight, inBody);
        Add(found, style.Format, inBody);
        Add(found, style.Language, inBody);
        Add(found, style.NumeralLanguage, inBody);
        Add(found, style.NumeralVariant, inBody);
        Add(found, style.PaddingLeft, inBody);
        Add(found, style.PaddingRight, inBody);
        Add(found, style.PaddingTop, inBody);
        Add(found, style.PaddingBottom, inBody);
        Add(found, style.TextAlign, inBody);
        Add(found, style.TextDecoration, inBody);
    }

    private static void Items(List<(RdlExpression, bool)> found, ValueList<RdlReportItem> items, bool inBody, List<string> tablixes)
    {
        foreach (var item in items)
        {
            var own = inBody && item is not RdlTablix;
            Add(found, item.Frame.Hidden, own);
            Style(found, item.Frame.Style, own);
            switch (item)
            {
                case RdlTextbox textbox:
                    Style(found, textbox.Paragraph.Style, own);
                    foreach (var run in textbox.Paragraph.TextRuns)
                    {
                        Add(found, run.Value, own);
                        Style(found, run.Style, own);
                    }

                    break;
                case RdlRectangle rectangle:
                    Items(found, rectangle.ReportItems, inBody, tablixes);
                    break;
                case RdlImage image:
                    Add(found, image.Value, own);
                    break;
                case RdlSubreportItem subreport:
                    foreach (var parameter in subreport.Parameters)
                    {
                        Add(found, parameter.Value, own);
                    }

                    break;
                case RdlTablix tablix:
                    if (tablix.DataSetName is { } name)
                    {
                        tablixes.Add(name);
                    }

                    foreach (var filter in tablix.Filters)
                    {
                        Add(found, filter.Expression, false);
                        Add(found, filter.Value, false);
                    }

                    foreach (var member in tablix.ColumnMembers.Concat(tablix.RowMembers).SelectMany(member => member.Members.Prepend(member)))
                    {
                        Add(found, member.Hidden, false);
                        Add(found, member.Group?.GroupExpression, false);
                    }

                    foreach (var cell in tablix.Rows.SelectMany(row => row.Cells))
                    {
                        if (cell.Contents is { } contents)
                        {
                            Items(found, [contents], inBody: false, tablixes);
                        }
                    }

                    break;
            }
        }
    }
}
