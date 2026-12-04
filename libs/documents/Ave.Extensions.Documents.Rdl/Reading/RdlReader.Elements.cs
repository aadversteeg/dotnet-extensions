using System;
using System.Collections.Generic;
using System.Linq;
using Ave.Extensions.Documents.Core;
using Ave.Extensions.Documents.Rdl.Model;

namespace Ave.Extensions.Documents.Rdl.Reading;

/// <summary>The elements of the subset, one method each.</summary>
internal sealed partial class RdlReader
{
    private static readonly (string, RdlBorderStyle)[] BorderStyles = [("None", RdlBorderStyle.None), ("Solid", RdlBorderStyle.Solid), ("Default", RdlBorderStyle.Default)];
    private static readonly string[] OtherBorderStyles = ["Dotted", "Dashed", "Double", "DashDot", "DashDotDot", "Groove", "Ridge", "Inset", "WindowInset", "Outset"];
    private static readonly (string, RdlFontStyle)[] FontStyles = [("Normal", RdlFontStyle.Normal), ("Italic", RdlFontStyle.Italic)];
    private static readonly string[] OtherFontStyles = ["Default"];
    private static readonly (string, RdlFontWeight)[] FontWeights = [("Normal", RdlFontWeight.Normal), ("Bold", RdlFontWeight.Bold)];
    private static readonly string[] OtherFontWeights = ["Default", "Thin", "ExtraLight", "Light", "Medium", "SemiBold", "ExtraBold", "Heavy"];
    private static readonly (string, RdlTextAlign)[] TextAligns = [("Left", RdlTextAlign.Left), ("Right", RdlTextAlign.Right), ("Center", RdlTextAlign.Center), ("General", RdlTextAlign.General)];
    private static readonly string[] OtherTextAligns = ["Default", "Justify"];
    private static readonly (string, RdlTextDecoration)[] TextDecorations = [("None", RdlTextDecoration.None)];
    private static readonly string[] OtherTextDecorations = ["Default", "Underline", "Overline", "LineThrough"];
    private static readonly (string, RdlSizing)[] Sizings = [("Fit", RdlSizing.Fit), ("FitProportional", RdlSizing.FitProportional)];
    private static readonly string[] OtherSizings = ["AutoSize", "Clip"];
    private static readonly (string, bool)[] Sources = [("Embedded", true)];
    private static readonly string[] OtherSources = ["External", "Database"];
    private static readonly (string, RdlKeepWithGroup)[] KeepWithGroups = [("None", RdlKeepWithGroup.None), ("Before", RdlKeepWithGroup.Before), ("After", RdlKeepWithGroup.After)];
    private static readonly (string, RdlDataType)[] DataTypes = [("String", RdlDataType.String), ("Integer", RdlDataType.Integer)];
    private static readonly string[] OtherDataTypes = ["Boolean", "DateTime", "Float"];
    private static readonly (string, bool)[] Operators = [("Equal", true)];
    private static readonly string[] OtherOperators = ["Like", "NotEqual", "GreaterThan", "GreaterThanOrEqual", "LessThan", "LessThanOrEqual", "TopN", "BottomN", "TopPercent", "BottomPercent", "In", "Between"];
    private static readonly (string, bool)[] MimeTypes = [("image/png", true)];
    private static readonly string[] OtherMimeTypes = ["image/bmp", "image/jpeg", "image/gif", "image/x-png"];

    private static readonly string[] ItemElements = ["Top", "Left", "Height", "Width", "ZIndex", "Visibility", "Style", "KeepTogether"];

    private RdlReport Report(RdlXmlElement root)
    {
        Attributes(root);
        var children = Children(root, "Body", "Width", "Page", "ConsumeContainerWhitespace", "Language", "EmbeddedImages", "DataSets", "ReportParameters");
        var body = Required(root, children, "Body") is { } bodyElement ? Body(bodyElement) : null;
        var width = Size(Required(root, children, "Width"));
        var page = children.TryGetValue("Page", out var pageElement) ? Page(pageElement) : null;
        var consume = Boolean(children.GetValueOrDefault("ConsumeContainerWhitespace"));
        var language = children.TryGetValue("Language", out var languageElement) ? Property<string>(languageElement, LanguageOf, emptyIsAbsent: true, constantOnly: ConstantLanguage) : null;
        var images = children.TryGetValue("EmbeddedImages", out var imagesElement) ? List(imagesElement, "EmbeddedImage").Select(EmbeddedImage).OfType<RdlEmbeddedImage>().ToValueList() : [];
        var dataSets = children.TryGetValue("DataSets", out var dataSetsElement) ? List(dataSetsElement, "DataSet").Select(DataSet).ToValueList() : [];
        var parameters = children.TryGetValue("ReportParameters", out var parametersElement) ? List(parametersElement, "ReportParameter").Select(ReportParameter).OfType<RdlReportParameter>().ToValueList() : [];
        return new RdlReport(_sourceName, root.Position, body, width, page, consume, language, images, dataSets, parameters);
    }

    private RdlBody? Body(RdlXmlElement element)
    {
        Attributes(element);
        var children = Children(element, "ReportItems", "Height", "Style");
        var height = Size(Required(element, children, "Height"));
        var items = children.TryGetValue("ReportItems", out var itemsElement) ? ReportItems(itemsElement) : [];
        var style = children.TryGetValue("Style", out var styleElement) ? Style(styleElement) : null;
        return height is null ? null : new RdlBody(element.Position, height, items, style);
    }

    private RdlPage Page(RdlXmlElement element)
    {
        Attributes(element);
        var children = Children(element, "PageHeight", "PageWidth", "LeftMargin", "RightMargin", "TopMargin", "BottomMargin", "PageHeader", "PageFooter", "Style");
        return new RdlPage(element.Position)
        {
            PageHeight = Size(children.GetValueOrDefault("PageHeight")),
            PageWidth = Size(children.GetValueOrDefault("PageWidth")),
            LeftMargin = Size(children.GetValueOrDefault("LeftMargin")),
            RightMargin = Size(children.GetValueOrDefault("RightMargin")),
            TopMargin = Size(children.GetValueOrDefault("TopMargin")),
            BottomMargin = Size(children.GetValueOrDefault("BottomMargin")),
            PageHeader = children.TryGetValue("PageHeader", out var header) ? PageSection(header) : null,
            PageFooter = children.TryGetValue("PageFooter", out var footer) ? PageSection(footer) : null,
            Style = children.TryGetValue("Style", out var style) ? Style(style) : null,
        };
    }

    private RdlPageSection? PageSection(RdlXmlElement element)
    {
        var (outerContext, outerSection) = (_context, _inPageSection);
        (_context, _inPageSection) = (ExpressionContext.PageSection, true);
        try
        {
            return PageSectionContent(element);
        }
        finally
        {
            (_context, _inPageSection) = (outerContext, outerSection);
        }
    }

    private RdlPageSection? PageSectionContent(RdlXmlElement element)
    {
        Attributes(element);
        var children = Children(element, "Height", "PrintOnFirstPage", "PrintOnLastPage", "ReportItems", "Style");
        var height = Size(Required(element, children, "Height"));
        var first = Boolean(children.GetValueOrDefault("PrintOnFirstPage"));
        var last = Boolean(children.GetValueOrDefault("PrintOnLastPage"));
        var items = children.TryGetValue("ReportItems", out var itemsElement) ? ReportItems(itemsElement) : [];
        var style = children.TryGetValue("Style", out var styleElement) ? Style(styleElement) : null;
        return height is null ? null : new RdlPageSection(element.Position, height, first, last, items, style);
    }

    // ---- Report items -------------------------------------------------------------------------------------------

    private ValueList<RdlReportItem> ReportItems(RdlXmlElement element)
    {
        Attributes(element);
        CheckNoText(element);
        var items = new List<RdlReportItem>();
        foreach (var child in element.Children)
        {
            if (Skipped(element, child))
            {
                continue;
            }

            if (ReportItem(element, child, inCell: false) is { } item)
            {
                items.Add(item);
            }
        }

        return [.. items];
    }

    private RdlReportItem? ReportItem(RdlXmlElement parent, RdlXmlElement element, bool inCell)
    {
        switch (element.TooDeep ? string.Empty : element.Name)
        {
            case "Textbox":
                return Textbox(element);
            case "Rectangle":
                return Rectangle(element);
            case "Subreport" or "Tablix" when _inPageSection:
                Refuse(parent, element, $"A {element.Name.ToLowerInvariant()} in a page header or footer is outside the subset of RDL the reader takes.");
                return null;
            case "Subreport":
                return Subreport(element);
            case "Image" when !inCell:
                return Image(element);
            case "Tablix" when _cellDepth > 0:
                Refuse(parent, element, "A tablix inside a tablix cell, directly or in a rectangle, is outside the tablix shapes the reader takes.");
                return null;
            case "Tablix":
                return Tablix(element);
            default:
                Refuse(parent, element);
                return null;
        }
    }

    private (RdlItemFrame Frame, Dictionary<string, RdlXmlElement> Children) Item(RdlXmlElement element, params ReadOnlySpan<string> own)
    {
        var (name, namePosition) = NameOf(element);
        Unique(_itemNames, "report item", name, namePosition);
        var children = Children(element, [.. ItemElements, .. own]);
        var frame = new RdlItemFrame(
            name,
            element.Position,
            Size(children.GetValueOrDefault("Top")),
            Size(children.GetValueOrDefault("Left")),
            Size(children.GetValueOrDefault("Height")),
            Size(children.GetValueOrDefault("Width")),
            Integer(children.GetValueOrDefault("ZIndex"), 0, int.MaxValue),
            children.TryGetValue("Visibility", out var visibility) ? Visibility(visibility) : null,
            children.TryGetValue("Style", out var style) ? Style(style) : null,
            Boolean(children.GetValueOrDefault("KeepTogether")));
        return (frame, children);
    }

    private RdlProperty<bool>? Visibility(RdlXmlElement element)
    {
        Attributes(element);
        var children = Children(element, "Hidden");
        return children.TryGetValue("Hidden", out var hidden) ? Property<bool>(hidden, BooleanOf) : null;
    }

    private RdlTextbox? Textbox(RdlXmlElement element)
    {
        var (frame, children) = Item(element, "CanGrow", "Paragraphs");
        var canGrow = Boolean(children.GetValueOrDefault("CanGrow"));
        if (Required(element, children, "Paragraphs") is not { } paragraphsElement)
        {
            return null;
        }

        var paragraphs = List(paragraphsElement, "Paragraph");
        foreach (var extra in paragraphs.Skip(1))
        {
            Refuse(paragraphsElement, extra, "A second paragraph in a text box is outside the subset of RDL the reader takes: it takes one.");
        }

        if (paragraphs.Count == 0)
        {
            Problem(RdlErrorCodes.Invalid.Schema, "'Paragraphs' has no 'Paragraph' element; the schema requires one.", "Paragraph", paragraphsElement.Position);
            return null;
        }

        var paragraph = Paragraph(paragraphs[0]);
        return paragraph is null ? null : new RdlTextbox(frame, canGrow, paragraph);
    }

    private RdlParagraph? Paragraph(RdlXmlElement element)
    {
        Attributes(element);
        var children = Children(element, "TextRuns", "Style");
        var style = children.TryGetValue("Style", out var styleElement) ? Style(styleElement) : null;
        if (Required(element, children, "TextRuns") is not { } runsElement)
        {
            return null;
        }

        var runs = List(runsElement, "TextRun");
        if (runs.Count == 0)
        {
            Problem(RdlErrorCodes.Invalid.Schema, "'TextRuns' has no 'TextRun' element; the schema requires one.", "TextRun", runsElement.Position);
            return null;
        }

        var read = runs.Select(TextRun).ToList();
        return read.Any(run => run is null) ? null : new RdlParagraph(element.Position, style, [.. read.OfType<RdlTextRun>()]);
    }

    private RdlTextRun? TextRun(RdlXmlElement element)
    {
        Attributes(element);
        var children = Children(element, "Value", "Style");
        var style = children.TryGetValue("Style", out var styleElement) ? Style(styleElement) : null;
        var value = Required(element, children, "Value") is { } valueElement ? Property<string>(valueElement, Text) : null;
        return value is null ? null : new RdlTextRun(element.Position, value, style);
    }

    private RdlRectangle Rectangle(RdlXmlElement element)
    {
        var (frame, children) = Item(element, "ReportItems");
        var items = children.TryGetValue("ReportItems", out var itemsElement) ? ReportItems(itemsElement) : [];
        return new RdlRectangle(frame, items);
    }

    private RdlImage? Image(RdlXmlElement element)
    {
        // MIMEType names the type of a database image; report designers also write it on an embedded one, where RDL
        // ignores it, and so does the reader.
        var (frame, children) = Item(element, "Source", "Value", "Sizing", "MIMEType");
        if (children.TryGetValue("MIMEType", out var mimeType))
        {
            Constant(mimeType);
        }

        var source = Word(Required(element, children, "Source"), Sources, OtherSources);
        var sizing = Word(children.GetValueOrDefault("Sizing"), Sizings, OtherSizings);
        if (source is null || Required(element, children, "Value") is not { } valueElement)
        {
            return null;
        }

        var value = Property<string>(valueElement, Text);
        if (value is null)
        {
            return null;
        }

        if (!value.IsExpression)
        {
            _imageNames.Add((value.Value, value.Position));
        }

        return new RdlImage(frame, value, sizing);
    }

    private RdlSubreportItem? Subreport(RdlXmlElement element)
    {
        var (frame, children) = Item(element, "ReportName", "Parameters");
        var reportName = Required(element, children, "ReportName") is { } nameElement ? Constant(nameElement) : null;
        var parameters = new List<RdlSubreportParameter>();
        if (children.TryGetValue("Parameters", out var parametersElement))
        {
            foreach (var parameterElement in List(parametersElement, "Parameter"))
            {
                var (name, position) = NameOf(parameterElement);
                var parameterChildren = Children(parameterElement, "Value");
                if (Required(parameterElement, parameterChildren, "Value") is { } valueElement && Property<string>(valueElement, Text) is { } value)
                {
                    parameters.Add(new RdlSubreportParameter(name, position, value));
                }
            }
        }

        return reportName is null ? null : new RdlSubreportItem(frame, reportName, [.. parameters]);
    }

    // ---- Tablix -------------------------------------------------------------------------------------------------

    private RdlTablix? Tablix(RdlXmlElement element)
    {
        var (name, namePosition) = NameOf(element);
        Unique(_itemNames, "report item", name, namePosition);
        var children = Children(element, [.. ItemElements, "DataSetName", "Filters", "TablixBody", "TablixColumnHierarchy", "TablixRowHierarchy"]);
        string? dataSetName = null;
        var dataSetPosition = element.Position;
        if (children.TryGetValue("DataSetName", out var dataSetElement))
        {
            dataSetName = Constant(dataSetElement).Trim();
            dataSetPosition = dataSetElement.TextPosition;
            _dataSetNames.Add((dataSetName, dataSetPosition));
        }
        else
        {
            Problem(RdlErrorCodes.Unsupported.Element, $"The tablix '{InputQuote.Of(name)}' has no DataSetName; the subset needs DataSetName on every tablix.", "DataSetName", element.Position);
        }

        _tablixDataSets.TryAdd(name, dataSetName);
        var outer = _scope;
        _scope = new Scope(new TablixScope(dataSetName), null);
        try
        {
            var frame = new RdlItemFrame(
                name,
                element.Position,
                Size(children.GetValueOrDefault("Top")),
                Size(children.GetValueOrDefault("Left")),
                Size(children.GetValueOrDefault("Height")),
                Size(children.GetValueOrDefault("Width")),
                Integer(children.GetValueOrDefault("ZIndex"), 0, int.MaxValue),
                children.TryGetValue("Visibility", out var visibility) ? Visibility(visibility) : null,
                children.TryGetValue("Style", out var style) ? Style(style) : null,
                Boolean(children.GetValueOrDefault("KeepTogether")));
            var filters = children.TryGetValue("Filters", out var filtersElement) ? Filters(filtersElement) : [];
            var bodyElement = Required(element, children, "TablixBody");
            var columnElement = Required(element, children, "TablixColumnHierarchy");
            var rowElement = Required(element, children, "TablixRowHierarchy");
            var body = bodyElement is null ? null : TablixBody(bodyElement);
            var columns = columnElement is null ? null : ColumnHierarchy(columnElement);
            var rows = rowElement is null ? null : RowHierarchy(rowElement, name);
            if (body is null || columns is null || rows is null)
            {
                return null;
            }

            var (widths, tablixRows) = body.Value;
            if (columns.Value.Count != widths.Count)
            {
                Problem(RdlErrorCodes.Invalid.Schema, $"The tablix '{InputQuote.Of(name)}' has {widths.Count} columns and {columns.Value.Count} column members; the schema requires one member for each column.", "TablixColumnHierarchy", columnElement!.Position);
            }

            var leaves = rows.Value.Sum(member => member.Members.IsEmpty ? 1 : member.Members.Count);
            if (leaves != tablixRows.Count)
            {
                Problem(RdlErrorCodes.Invalid.Schema, $"The tablix '{InputQuote.Of(name)}' has {tablixRows.Count} rows and {leaves} row members without children; the schema requires one for each row.", "TablixRowHierarchy", rowElement!.Position);
            }

            return new RdlTablix(frame, dataSetName, dataSetPosition, filters, widths, tablixRows, columns.Value, rows.Value);
        }
        finally
        {
            _scope = outer;
        }
    }

    private (ValueList<RdlSize> Widths, ValueList<RdlTablixRow> Rows)? TablixBody(RdlXmlElement element)
    {
        Attributes(element);
        var children = Children(element, "TablixColumns", "TablixRows");
        var columnsElement = Required(element, children, "TablixColumns");
        var rowsElement = Required(element, children, "TablixRows");
        if (columnsElement is null || rowsElement is null)
        {
            return null;
        }

        var widths = new List<RdlSize>();
        var complete = true;
        foreach (var column in List(columnsElement, "TablixColumn"))
        {
            Attributes(column);
            var columnChildren = Children(column, "Width");
            if (Size(Required(column, columnChildren, "Width")) is { } width)
            {
                widths.Add(width);
            }
            else
            {
                complete = false;
            }
        }

        var rows = new List<RdlTablixRow>();
        foreach (var row in List(rowsElement, "TablixRow"))
        {
            if (TablixRow(row, widths.Count, complete) is { } read)
            {
                rows.Add(read);
            }
            else
            {
                complete = false;
            }
        }

        return complete ? ([.. widths], [.. rows]) : null;
    }

    private RdlTablixRow? TablixRow(RdlXmlElement element, int columns, bool checkGrid)
    {
        Attributes(element);
        var children = Children(element, "Height", "TablixCells");
        var height = Size(Required(element, children, "Height"));
        if (Required(element, children, "TablixCells") is not { } cellsElement)
        {
            return null;
        }

        var cells = new List<RdlTablixCell>();
        var covered = 0;
        var complete = true;
        foreach (var cellElement in List(cellsElement, "TablixCell"))
        {
            Attributes(cellElement);
            var cellChildren = Children(cellElement, "CellContents");
            if (!cellChildren.TryGetValue("CellContents", out var contents))
            {
                if (covered == 0 && checkGrid)
                {
                    Problem(RdlErrorCodes.Invalid.Schema, "A tablix cell without contents is not covered by the column span of a cell before it.", "TablixCell", cellElement.Position);
                }

                covered = Math.Max(0, covered - 1);
                cells.Add(new RdlTablixCell(cellElement.Position, null, 1));
                continue;
            }

            if (covered > 0 && checkGrid)
            {
                Problem(RdlErrorCodes.Invalid.Schema, "A tablix cell that the column span of a cell before it covers has contents.", "CellContents", contents.Position);
            }

            var (item, span) = CellContents(contents);
            complete &= item is not null;
            covered = Math.Max(covered - 1, span - 1);
            cells.Add(new RdlTablixCell(cellElement.Position, item, span));
        }

        if (checkGrid && cells.Count != columns)
        {
            Problem(RdlErrorCodes.Invalid.Schema, $"A tablix row has {cells.Count} cells and the tablix {columns} columns; the schema requires one cell for each column.", "TablixCells", cellsElement.Position);
        }
        else if (checkGrid && covered > 0)
        {
            Problem(RdlErrorCodes.Invalid.Schema, "The column span of a cell reaches past the last column.", "ColSpan", cellsElement.Position);
        }

        return height is null || !complete ? null : new RdlTablixRow(element.Position, height, [.. cells]);
    }

    private (RdlReportItem? Item, int Span) CellContents(RdlXmlElement element)
    {
        Attributes(element);
        CheckNoText(element);
        RdlReportItem? item = null;
        var span = 1;
        var items = 0;
        var spans = 0;
        foreach (var child in element.Children)
        {
            if (Skipped(element, child))
            {
                continue;
            }

            if (!child.TooDeep && child.Name == "ColSpan")
            {
                if (++spans > 1)
                {
                    Problem(RdlErrorCodes.Invalid.Schema, "'CellContents' has a second 'ColSpan'; the schema allows one.", "ColSpan", child.Position);
                }

                span = Integer(child, 1, int.MaxValue) ?? 1;
                continue;
            }

            if (child.TooDeep || child.Name is not ("Textbox" or "Rectangle" or "Subreport" or "Tablix" or "Image" or "Line" or "Chart" or "GaugePanel" or "Map" or "CustomReportItem"))
            {
                Refuse(element, child);
                continue;
            }

            if (++items > 1)
            {
                Problem(RdlErrorCodes.Invalid.Schema, "'CellContents' has a second report item; the schema allows one.", child.Name, child.Position);
                continue;
            }

            _cellDepth++;
            item = ReportItem(element, child, inCell: true);
            _cellDepth--;
        }

        if (items == 0)
        {
            Problem(RdlErrorCodes.Invalid.Schema, "'CellContents' has no report item; the schema requires one.", "CellContents", element.Position);
        }

        return (item, span);
    }

    private ValueList<RdlTablixMember>? ColumnHierarchy(RdlXmlElement element)
    {
        Attributes(element);
        var children = Children(element, "TablixMembers");
        if (Required(element, children, "TablixMembers") is not { } membersElement)
        {
            return null;
        }

        var members = new List<RdlTablixMember>();
        foreach (var memberElement in List(membersElement, "TablixMember"))
        {
            Attributes(memberElement);
            var memberChildren = Children(memberElement, "Group", "KeepWithGroup", "KeepTogether", "Visibility", "TablixMembers");
            if (memberChildren.TryGetValue("Group", out var group))
            {
                Refuse(memberElement, group, "A column group is outside the tablix shapes the reader takes: the column hierarchy has static members only.");
            }

            if (memberChildren.TryGetValue("TablixMembers", out var nested))
            {
                Refuse(memberElement, nested, "Nested column members are outside the tablix shapes the reader takes: the column hierarchy has one level.");
            }

            members.Add(new RdlTablixMember(
                memberElement.Position,
                null,
                Word(memberChildren.GetValueOrDefault("KeepWithGroup"), KeepWithGroups, []),
                Boolean(memberChildren.GetValueOrDefault("KeepTogether")),
                memberChildren.TryGetValue("Visibility", out var visibility) ? Visibility(visibility) : null,
                []));
        }

        return [.. members];
    }

    private ValueList<RdlTablixMember>? RowHierarchy(RdlXmlElement element, string tablix)
    {
        Attributes(element);
        var children = Children(element, "TablixMembers");
        if (Required(element, children, "TablixMembers") is not { } membersElement)
        {
            return null;
        }

        var groups = 0;
        return Members(membersElement, 1, tablix, ref groups);
    }

    private ValueList<RdlTablixMember> Members(RdlXmlElement element, int level, string tablix, ref int groups)
    {
        var members = new List<RdlTablixMember>();
        foreach (var memberElement in List(element, "TablixMember"))
        {
            Attributes(memberElement);
            var memberChildren = Children(memberElement, "Group", "KeepWithGroup", "KeepTogether", "Visibility", "TablixMembers");
            RdlGroup? group = null;
            if (memberChildren.TryGetValue("Group", out var groupElement))
            {
                if (level > 1)
                {
                    Refuse(memberElement, groupElement, "A group inside a group member is outside the tablix shapes the reader takes: one group, with static members inside it.");
                }
                else if (++groups > 1)
                {
                    Refuse(memberElement, groupElement, "A second group in a tablix is outside the tablix shapes the reader takes: at most one group.");
                }
                else
                {
                    group = Group(groupElement, tablix);
                }
            }

            ValueList<RdlTablixMember> nested = [];
            if (memberChildren.TryGetValue("TablixMembers", out var nestedElement))
            {
                if (level > 1 || groupElement is null)
                {
                    Refuse(memberElement, nestedElement, level > 1
                        ? "Members nested more than two levels deep are outside the tablix shapes the reader takes."
                        : "Members nested in a static member are outside the tablix shapes the reader takes: only the group member holds members.");
                }
                else
                {
                    nested = Members(nestedElement, level + 1, tablix, ref groups);
                }
            }

            members.Add(new RdlTablixMember(
                memberElement.Position,
                group,
                Word(memberChildren.GetValueOrDefault("KeepWithGroup"), KeepWithGroups, []),
                Boolean(memberChildren.GetValueOrDefault("KeepTogether")),
                memberChildren.TryGetValue("Visibility", out var visibility) ? Visibility(visibility) : null,
                nested));
        }

        SameKeepWithGroup(members);
        return [.. members];
    }

    /// <summary>A static member that keeps with the group (<c>KeepWithGroup</c> other than <c>None</c>) has only members
    /// that do the same between it and the dynamic member of its level, as ReportViewer requires when it reads the
    /// definition: <c>After</c> on the first of two header rows and not on the second is refused with "The TablixMember must
    /// have the same value set for the KeepWithGroup property as those following or preceding the dynamic TablixMember"
    /// (the reference's <c>page-table-header-first</c>), <c>After</c> on the second only is taken
    /// (<c>page-table-header-second</c>). Absent is <c>None</c>. Not measured: two different values other than <c>None</c>
    /// on one side, which this reading refuses too.</summary>
    private void SameKeepWithGroup(List<RdlTablixMember> members)
    {
        var dynamic = members.FindIndex(member => member.Group is not null);
        if (dynamic < 0)
        {
            return;
        }

        foreach (var outward in new[] { members.Take(dynamic).Reverse().ToList(), members.Skip(dynamic + 1).ToList() })
        {
            for (var index = 1; index < outward.Count; index++)
            {
                var (nearer, farther) = (outward[index - 1].KeepWithGroup ?? RdlKeepWithGroup.None, outward[index].KeepWithGroup ?? RdlKeepWithGroup.None);
                if (farther != RdlKeepWithGroup.None && farther != nearer)
                {
                    Problem(RdlErrorCodes.Invalid.Value, "A static member keeps with the group while a member between it and the dynamic member does not; ReportViewer requires the same value of KeepWithGroup on them.",
                        farther.ToString(), outward[index].Position, "KeepWithGroup");
                    break;
                }
            }
        }
    }

    private RdlGroup Group(RdlXmlElement element, string tablix)
    {
        var (name, namePosition) = NameOf(element);
        Unique(_groupNames, "group", name, namePosition);
        _groupDataSets.TryAdd(name, _tablixDataSets.GetValueOrDefault(tablix));
        var children = Children(element, "GroupExpressions");
        RdlProperty<string>? expression = null;
        if (children.TryGetValue("GroupExpressions", out var expressionsElement))
        {
            var expressions = List(expressionsElement, "GroupExpression");
            foreach (var extra in expressions.Skip(1))
            {
                Refuse(expressionsElement, extra, "A second group expression is outside the tablix shapes the reader takes: a group has none (detail rows) or one.");
            }

            if (expressions.Count > 0)
            {
                expression = InContext(ExpressionContext.NoAggregate, () => Property<string>(expressions[0], Text));
            }
        }

        return new RdlGroup(name, element.Position, expression);
    }

    private ValueList<RdlFilter> Filters(RdlXmlElement element)
    {
        var filters = new List<RdlFilter>();
        foreach (var filterElement in List(element, "Filter"))
        {
            Attributes(filterElement);
            var children = Children(filterElement, "FilterExpression", "Operator", "FilterValues");
            var expression = Required(filterElement, children, "FilterExpression") is { } expressionElement ? InContext(ExpressionContext.NoAggregate, () => Property<string>(expressionElement, Text)) : null;
            var op = Word(Required(filterElement, children, "Operator"), Operators, OtherOperators);
            RdlProperty<string>? value = null;
            if (Required(filterElement, children, "FilterValues") is { } valuesElement)
            {
                var values = List(valuesElement, "FilterValue");
                foreach (var extra in values.Skip(1))
                {
                    Refuse(valuesElement, extra, "A second filter value is outside the subset of RDL the reader takes: Equal with one value.");
                }

                if (values.Count == 0)
                {
                    Problem(RdlErrorCodes.Invalid.Schema, "'FilterValues' has no 'FilterValue' element; the schema requires one.", "FilterValue", valuesElement.Position);
                }
                else
                {
                    value = InContext(ExpressionContext.NoAggregate, () => Property<string>(values[0], Text));
                }
            }

            if (expression is not null && op is not null && value is not null)
            {
                filters.Add(new RdlFilter(filterElement.Position, expression, value));
            }
        }

        return [.. filters];
    }

    // ---- Style --------------------------------------------------------------------------------------------------

    private RdlStyle Style(RdlXmlElement element)
    {
        Attributes(element);
        var c = Children(element, "Border", "TopBorder", "BottomBorder", "LeftBorder", "RightBorder", "BackgroundColor", "Color", "FontFamily", "FontSize", "FontStyle", "FontWeight", "Format", "Language", "NumeralLanguage", "NumeralVariant", "PaddingLeft", "PaddingRight", "PaddingTop", "PaddingBottom", "TextAlign", "TextDecoration");
        return new RdlStyle(element.Position)
        {
            Border = c.TryGetValue("Border", out var border) ? Border(border) : null,
            TopBorder = c.TryGetValue("TopBorder", out var top) ? Border(top) : null,
            BottomBorder = c.TryGetValue("BottomBorder", out var bottom) ? Border(bottom) : null,
            LeftBorder = c.TryGetValue("LeftBorder", out var left) ? Border(left) : null,
            RightBorder = c.TryGetValue("RightBorder", out var right) ? Border(right) : null,
            BackgroundColor = StyleProperty<RdlColor>(c, "BackgroundColor", ColorOf),
            Color = ConstantStyle<RdlColor>(c, "Color", ColorOf),
            FontFamily = ConstantStyle<string>(c, "FontFamily", Text),
            FontSize = ConstantStyle<RdlSize>(c, "FontSize", FontSizeOf),
            FontStyle = ConstantStyle(c, "FontStyle", (text, e) => WordOf(text, e, FontStyles, OtherFontStyles)),
            FontWeight = ConstantStyle(c, "FontWeight", (text, e) => WordOf(text, e, FontWeights, OtherFontWeights)),
            Format = StyleProperty<string>(c, "Format", FormatOf, "the subset takes one of its formats as a constant."),
            Language = StyleProperty<string>(c, "Language", LanguageOf, ConstantLanguage),
            NumeralLanguage = StyleProperty<string>(c, "NumeralLanguage", LanguageOf, ConstantLanguage),
            NumeralVariant = StyleProperty<int>(c, "NumeralVariant", NumeralVariantOf, "the subset takes the constant 1 or 2."),
            PaddingLeft = ConstantStyle<RdlSize>(c, "PaddingLeft", SizeOf),
            PaddingRight = ConstantStyle<RdlSize>(c, "PaddingRight", SizeOf),
            PaddingTop = ConstantStyle<RdlSize>(c, "PaddingTop", SizeOf),
            PaddingBottom = ConstantStyle<RdlSize>(c, "PaddingBottom", SizeOf),
            TextAlign = ConstantStyle(c, "TextAlign", (text, e) => WordOf(text, e, TextAligns, OtherTextAligns)),
            TextDecoration = ConstantStyle(c, "TextDecoration", (text, e) => WordOf(text, e, TextDecorations, OtherTextDecorations)),
        };
    }

    /// <summary>A style element: an empty one is the same as an absent one.</summary>
    private RdlProperty<T>? StyleProperty<T>(Dictionary<string, RdlXmlElement> children, string name, Func<string, RdlXmlElement, (bool, T)> constant, string? constantOnly = null) =>
        children.TryGetValue(name, out var element) ? Property(element, constant, emptyIsAbsent: true, constantOnly) : null;

    /// <summary>A style element the evaluation does not evaluate: a constant only, an expression is
    /// <see cref="RdlErrorCodes.Unsupported.Expression"/> (only <c>BackgroundColor</c> may be one).</summary>
    private RdlProperty<T>? ConstantStyle<T>(Dictionary<string, RdlXmlElement> children, string name, Func<string, RdlXmlElement, (bool, T)> constant) =>
        children.TryGetValue(name, out var element) ? Property(element, constant, emptyIsAbsent: true, ConstantStyleOnly, RdlErrorCodes.Unsupported.Expression) : null;

    private const string ConstantStyleOnly = "the subset takes a constant there: of the style, only BackgroundColor may be an expression.";

    private const string ConstantLanguage = "the subset takes the constant en-US or nl-NL.";

    /// <summary>Reads with the expression context <paramref name="context"/>, then restores the one before.</summary>
    private T InContext<T>(ExpressionContext context, Func<T> read)
    {
        var outer = _context;
        _context = context;
        try
        {
            return read();
        }
        finally
        {
            _context = outer;
        }
    }

    private RdlBorder Border(RdlXmlElement element)
    {
        Attributes(element);
        var c = Children(element, "Style", "Color", "Width");
        return new RdlBorder(
            element.Position,
            ConstantStyle(c, "Style", (text, e) => WordOf(text, e, BorderStyles, OtherBorderStyles)),
            ConstantStyle<RdlColor>(c, "Color", ColorOf),
            ConstantStyle<RdlSize>(c, "Width", SizeOf));
    }

    // ---- Data and parameters ------------------------------------------------------------------------------------

    private RdlEmbeddedImage? EmbeddedImage(RdlXmlElement element)
    {
        var (name, namePosition) = NameOf(element);
        Unique(_declaredImages, "embedded image", name, namePosition);
        var children = Children(element, "MIMEType", "ImageData");
        var mime = Required(element, children, "MIMEType") is { } mimeElement ? MimeType(mimeElement) : null;
        if (Required(element, children, "ImageData") is not { } dataElement)
        {
            return null;
        }

        var text = Leaf(dataElement);
        var buffer = new byte[(text.Length * 3 / 4) + 3];
        if (!Convert.TryFromBase64String(text, buffer, out var written))
        {
            Problem(RdlErrorCodes.Invalid.Value, $"The data of the embedded image '{InputQuote.Of(name)}' is not base64.", text.Length > 40 ? text[..40] : text, dataElement.TextPosition, "ImageData");
            return null;
        }

        if (mime is not null && !buffer.AsSpan(0, written).StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]))
        {
            Problem(RdlErrorCodes.Invalid.Value, $"The data of the embedded image '{InputQuote.Of(name)}' does not start with the PNG signature.", text.Length > 40 ? text[..40] : text, dataElement.TextPosition, "ImageData");
            return null;
        }

        return mime is null ? null : new RdlEmbeddedImage(name, element.Position, mime, buffer.AsMemory(0, written));
    }

    private string? MimeType(RdlXmlElement element)
    {
        var text = Constant(element);
        if (IsExpression(text))
        {
            return null;
        }

        return WordOf(text, element, MimeTypes, OtherMimeTypes).Ok ? "image/png" : null;
    }

    private RdlDataSetDefinition DataSet(RdlXmlElement element)
    {
        var (name, namePosition) = NameOf(element);
        Unique(_declaredDataSets, "dataset", name, namePosition);
        var children = Children(element, "Fields", "Filters");
        var fields = new List<RdlField>();
        var fieldNames = new Dictionary<string, TextPosition>(StringComparer.Ordinal);
        if (children.TryGetValue("Fields", out var fieldsElement))
        {
            foreach (var fieldElement in List(fieldsElement, "Field"))
            {
                var (fieldName, fieldPosition) = NameOf(fieldElement);
                Unique(fieldNames, $"field of the dataset '{InputQuote.Of(name)}'", fieldName, fieldPosition);
                var fieldChildren = Children(fieldElement, "DataField");
                // A calculated field (Value instead of DataField) is refused as such, not also reported without DataField.
                if (fieldElement.Children.Any(child => child.Name == "Value") && !fieldChildren.ContainsKey("DataField"))
                {
                    continue;
                }

                if (Required(fieldElement, fieldChildren, "DataField") is { } dataField)
                {
                    fields.Add(new RdlField(fieldName, fieldPosition, Constant(dataField)));
                }
            }
        }

        var outer = _scope;
        _scope = new Scope(null, name);
        var filters = children.TryGetValue("Filters", out var filtersElement) ? Filters(filtersElement) : [];
        _scope = outer;
        return new RdlDataSetDefinition(name, element.Position, [.. fields], filters);
    }

    private RdlReportParameter? ReportParameter(RdlXmlElement element)
    {
        var (name, namePosition) = NameOf(element);
        Unique(_declaredParameters, "parameter", name, namePosition);
        var children = Children(element, "DataType", "Nullable", "AllowBlank", "DefaultValue");
        var dataType = Word(Required(element, children, "DataType"), DataTypes, OtherDataTypes);
        var nullable = Boolean(children.GetValueOrDefault("Nullable"));
        var allowBlank = Boolean(children.GetValueOrDefault("AllowBlank"));
        ValueList<RdlProperty<string>?>? defaults = null;
        if (children.TryGetValue("DefaultValue", out var defaultElement))
        {
            Attributes(defaultElement);
            var defaultChildren = Children(defaultElement, "Values");
            if (Required(defaultElement, defaultChildren, "Values") is { } valuesElement)
            {
                var values = new List<RdlProperty<string>?>();
                foreach (var valueElement in List(valuesElement, "Value"))
                {
                    if (DefaultValue(valueElement) is { } read)
                    {
                        values.Add(read.Value);
                    }
                }

                defaults = [.. values];
            }
        }

        return dataType is { } type ? new RdlReportParameter(name, element.Position, type, nullable, allowBlank, defaults) : null;
    }

    /// <summary>One default value of a parameter: a constant, or nil (<c>xsi:nil="true"</c> on an empty element), which
    /// is a null value and not the empty string. Null when it has a problem (reported).</summary>
    private (RdlProperty<string>? Value, bool Nil)? DefaultValue(RdlXmlElement element)
    {
        var nil = element.Attributes.FirstOrDefault(attribute => attribute.IsSchemaInstance && (attribute.Name == "nil" || attribute.Name.EndsWith(":nil", StringComparison.Ordinal)) && attribute.Value == "true");
        if (nil is null)
        {
            var value = InContext(ExpressionContext.ParameterDefault, () => Property<string>(element, Text));
            return value is null ? null : (value, false);
        }

        foreach (var other in element.Attributes.Where(attribute => !ReferenceEquals(attribute, nil)))
        {
            RefuseAttribute(element, other);
        }

        if (element.Text.Length > 0 || element.Children.Count > 0)
        {
            Problem(RdlErrorCodes.Invalid.Schema, "A value marked xsi:nil=\"true\" has content; a nil value is empty.", element.Text.Trim(), element.Position);
            return null;
        }

        return (null, true);
    }
}
