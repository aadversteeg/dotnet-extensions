using Ave.Extensions.Documents.Core;
using Ave.Extensions.Documents.DocumentModel;
using Ave.Extensions.Documents.Layout;
using Ave.Extensions.Documents.TestSupport;
using Ave.Extensions.ErrorPaths;
using static UnitTests.Extensions.Documents.Layout.Models;

namespace UnitTests.Extensions.Documents.Layout;

/// <summary>
/// A model built by hand is not trusted: <see cref="DocumentLayout.Run(StyledDocument, Ave.Extensions.Documents.Fonts.FontSet)"/>
/// checks it against the value ranges and the nesting limit the code front-end enforces (<see cref="ModelCheck"/>,
/// <see cref="ModelLimits"/>) and answers with an error, where such values made it throw, overflow the stack or lay out
/// overlapping lines.
/// </summary>
public class ModelCheckTests
{
    private static Error Refused(StyledDocument document)
    {
        var result = DocumentLayout.Run(document, TestFonts.Set);
        result.IsFailure.Should().BeTrue("the model breaks a limit of ModelLimits");
        return result.Error;
    }

    private static StyledDocument WithStyle(BoxStyle style) => Document(Paragraph(1, "one two three", style));

    private static StyledDocument WithText(TextStyle text) =>
        Document(new Box(new NodeId(1), SemanticRole.Paragraph, LayoutAlgorithmId.Inline, BoxStyle.Initial, [new TextRun(new NodeId(2), "x", text, At(0))], At(0)));

    /// <summary>THE RULE FOR A DOCUMENT'S METADATA TEXT on a model built by hand: a title, an author or a description it
    /// does not accept is refused before layout, with the field and the offset of the character.</summary>
    [Theory]
    [InlineData("title")]
    [InlineData("author")]
    [InlineData("description")]
    public void A_title_an_author_or_a_description_with_a_control_character_is_refused(string field)
    {
        var text = "Hours\u0085";
        var metadata = field switch
        {
            "title" => new DocumentMetadata(text, null),
            "author" => new DocumentMetadata(null, text),
            _ => new DocumentMetadata(null, null) { Description = text },
        };

        var error = Refused(Document(Paragraph(1, "x")) with { Metadata = metadata });

        error.Code.Should().Be(DocumentErrorCodes.Input.Invalid.MetadataText);
        error.Metadata![ErrorMetadataKeys.Property].Should().Be(field);
        error.Metadata![ErrorMetadataKeys.Offset].Should().Be(5);
    }

    [Fact]
    public void A_description_longer_than_4096_characters_is_refused_and_a_long_title_is_not()
    {
        var document = Document(Paragraph(1, "x"));

        Refused(document with { Metadata = new DocumentMetadata(null, null) { Description = new string('a', 4_097) } }).Code.Should().Be(DocumentErrorCodes.Input.Invalid.MetadataText);
        DocumentLayout.Run(document with { Metadata = new DocumentMetadata(new string('a', 8_192), new string('a', 4_096)) }, TestFonts.Set).IsSuccess.Should().BeTrue();
    }

    [Theory]
    [InlineData(0, 2)]
    [InlineData(-1, 2)]
    [InlineData(int.MinValue, 2)]
    [InlineData(2, 0)]
    public void Orphans_or_widows_below_one_are_refused(int orphans, int widows)
    {
        // These made Run throw an IndexOutOfRangeException or "no progress".
        var error = Refused(WithStyle(BoxStyle.Initial with { Orphans = orphans, Widows = widows }));

        error.Code.Should().Be(orphans < 1 ? DocumentErrorCodes.Input.Invalid.Orphans : DocumentErrorCodes.Input.Invalid.Widows);
        error.Metadata![ErrorMetadataKeys.Node].Should().Be("#1");
    }

    [Theory]
    [InlineData(-1.0)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(14_400.5)]
    public void A_line_height_that_is_negative_not_finite_or_longer_than_the_limit_is_refused(double points)
    {
        var error = Refused(WithText(Text() with { LineHeight = new LineHeight.Fixed(points.Pt()) }));

        error.Code.Should().Be(DocumentErrorCodes.Input.Invalid.LineHeight);
    }

    [Theory]
    [InlineData("frac")]
    [InlineData("TNUM")]
    [InlineData("")]
    public void A_font_feature_the_model_does_not_switch_is_refused(string tag) =>
        Refused(WithText(Text() with { FontFeatures = [tag] })).Code.Should().Be(DocumentErrorCodes.Input.Invalid.FontFeature);

    [Theory]
    [InlineData(double.NaN, 0)]
    [InlineData(double.PositiveInfinity, 0)]
    [InlineData(0, -14_400.5)]
    [InlineData(0, 14_400.5)]
    public void A_letter_or_word_spacing_that_is_not_finite_or_beyond_the_limit_either_way_is_refused(double letter, double word)
    {
        var error = Refused(WithText(Text() with { LetterSpacing = letter.Pt(), WordSpacing = word.Pt() }));

        error.Code.Should().Be(DocumentErrorCodes.Input.Invalid.Spacing);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.NegativeInfinity)]
    [InlineData(-14_400.5)]
    [InlineData(14_400.5)]
    public void A_baseline_shift_that_is_not_finite_or_beyond_the_limit_either_way_is_refused(double shift) =>
        Refused(WithText(Text() with { BaselineShift = shift.Pt() })).Code.Should().Be(DocumentErrorCodes.Input.Invalid.BaselineShift);

    [Theory]
    [InlineData(-0.5)]
    [InlineData(double.NaN)]
    [InlineData(14_400.5)]
    public void A_line_height_number_that_is_negative_not_finite_or_beyond_the_limit_is_refused(double factor)
    {
        Refused(WithText(Text() with { LineHeight = new LineHeight.Factor(factor) })).Code.Should().Be(DocumentErrorCodes.Input.Invalid.LineHeight);
    }

    [Fact]
    public void A_line_height_at_the_limit_is_laid_out()
    {
        // 14 400 pt is allowed; such a line does not fit the page, which is a layout answer, not a model problem.
        DocumentLayout.Run(WithText(Text() with { LineHeight = new LineHeight.Fixed(14_400.Pt()) }), TestFonts.Set).Error.Code.Should().Be(LayoutErrorCodes.DoesNotFit);
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(-10.0)]
    [InlineData(double.NaN)]
    [InlineData(14_400.5)]
    public void A_font_size_that_is_not_positive_finite_and_within_the_limit_is_refused(double points)
    {
        Refused(WithText(Text() with { FontSize = points.Pt() })).Code.Should().Be(DocumentErrorCodes.Input.Invalid.FontSize);
    }

    [Fact]
    public void A_blank_font_family_and_a_weight_outside_1_to_1000_are_refused()
    {
        Refused(WithText(Text() with { FontFamily = " " })).Code.Should().Be(DocumentErrorCodes.Input.Invalid.FontFamily);
        Refused(WithText(Text() with { FontWeight = new FontWeight(0) })).Code.Should().Be(DocumentErrorCodes.Input.Invalid.FontWeight);
    }

    [Fact]
    public void A_strut_is_checked_as_a_run_is()
    {
        Refused(WithStyle(BoxStyle.Initial with { Text = Text() with { LineHeight = new LineHeight.Factor(-1) } })).Code.Should().Be(DocumentErrorCodes.Input.Invalid.LineHeight);
    }

    [Fact]
    public void Negative_margins_are_unsupported_and_negative_or_infinite_padding_and_borders_are_invalid()
    {
        Refused(WithStyle(BoxStyle.Initial with { Margin = new Edges((-1.0).Pt(), 0.Pt(), 0.Pt(), 0.Pt()) })).Code.Should().Be(DocumentErrorCodes.Input.Unsupported.NegativeMargin);
        Refused(WithStyle(BoxStyle.Initial with { Padding = Edges.All((-1.0).Pt()) })).Code.Should().Be(DocumentErrorCodes.Input.Invalid.Length);
        Refused(WithStyle(BoxStyle.Initial with { Padding = Edges.All(double.PositiveInfinity.Pt()) })).Code.Should().Be(DocumentErrorCodes.Input.Invalid.Length);
        Refused(WithStyle(BoxStyle.Initial with { Border = Border.All(new BorderSide(14_401.Pt(), Color.Black)) })).Code.Should().Be(DocumentErrorCodes.Input.Invalid.Length);
    }

    [Fact]
    public void A_page_size_out_of_range_and_a_negative_page_margin_are_refused()
    {
        var document = Document(Paragraph(1, "x"));

        Refused(document with { Page = new PageStyle(0.Pt(), 100.Pt(), Edges.Zero) }).Code.Should().Be(DocumentErrorCodes.Input.Invalid.PageSize);
        Refused(document with { Page = new PageStyle(20_000.Pt(), 100.Pt(), Edges.Zero) }).Code.Should().Be(DocumentErrorCodes.Input.Invalid.PageSize);
        Refused(document with { Page = new PageStyle(200.Pt(), 100.Pt(), Edges.All((-1.0).Pt())) }).Code.Should().Be(DocumentErrorCodes.Input.Invalid.Length);
    }

    [Fact]
    public void Text_with_a_character_text_cannot_hold_is_refused()
    {
        Refused(Document(Paragraph(1, "a\u0001b"))).Code.Should().Be(DocumentErrorCodes.Input.Invalid.Text);
    }

    [Fact]
    public void A_heading_level_outside_1_to_6_is_refused()
    {
        var heading = Paragraph(1, "x") with { Role = new SemanticRole.HeadingRole(7) };

        Refused(Document(heading)).Code.Should().Be(DocumentErrorCodes.Input.Invalid.HeadingLevel);
    }

    /// <summary>Only a table cell, a child of a row, is aligned on the baseline: on any other box the alignment is refused at
    /// that box, not drawn as another.</summary>
    [Fact]
    public void A_box_aligned_on_the_baseline_that_is_no_table_cell_is_refused()
    {
        var t = new TableModels();
        var baseline = BoxStyle.Initial with { VerticalAlign = VerticalAlign.Baseline };
        var cell = t.Cell("x", baseline);
        var table = t.Table([new TrackSize.Fixed(50.Pt())], t.Body(t.Row(cell)));

        ModelCheck.Check(TableModels.Page(300, 300, table)).IsSuccess.Should().BeTrue();
        foreach (var document in new[] { WithStyle(baseline), TableModels.Page(300, 300, t.Table([new TrackSize.Fixed(50.Pt())], t.Body(baseline, t.Row(t.Cell("y"))))) })
        {
            var error = Refused(document);
            error.Code.Should().Be(DocumentErrorCodes.Input.Invalid.Table);
            error.Message.Should().Contain("Only a table cell");
            error.Metadata.Should().ContainKey(ErrorMetadataKeys.Node);
        }
    }

    /// <summary>A page-margin box and a box in a line take a vertical alignment of their own (a margin box places its
    /// content in its height by it), but not the baseline one: it is refused at that box, as on a block.</summary>
    [Fact]
    public void A_page_margin_box_and_a_box_in_a_line_aligned_on_the_baseline_are_refused()
    {
        static StyledDocument InMarginBox(VerticalAlign align)
        {
            var marginBox = new Box(new NodeId(61), SemanticRole.Generic, LayoutAlgorithmId.Inline,
                BoxStyle.Initial with { MarginBoxPlace = MarginBoxPlace.End, VerticalAlign = align, Text = Text() },
                [new TextRun(new NodeId(62), "x", Text(), At(0))], At(0));
            var row = new Box(new NodeId(60), SemanticRole.Generic, LayoutAlgorithmId.MarginBoxes, BoxStyle.Initial, [marginBox], At(0));
            var document = WithStyle(BoxStyle.Initial);
            return document with { Page = document.Page with { Template = new PageTemplate(null, new PageArea(row, 20.Pt())) } };
        }

        static StyledDocument InLine(VerticalAlign align) =>
            Document(new Box(new NodeId(1), SemanticRole.Paragraph, LayoutAlgorithmId.Inline, BoxStyle.Initial,
            [
                new TextRun(new NodeId(2), "ab ", Text(), At(0)),
                new Box(new NodeId(10), SemanticRole.Figure("figure"), LayoutAlgorithmId.Image, BoxStyle.Initial with { VerticalAlign = align },
                    [new ImageNode(new NodeId(11), TestImages.Load("baseline-rgb.jpg"), 12.Pt(), null, At(0))], At(0)),
            ], At(0)));

        foreach (var (document, node) in new[] { (InMarginBox(VerticalAlign.Baseline), 61), (InLine(VerticalAlign.Baseline), 10) })
        {
            var error = Refused(document);
            error.Code.Should().Be(DocumentErrorCodes.Input.Invalid.Table);
            error.Message.Should().Contain("Only a table cell");
            error.Metadata![ErrorMetadataKeys.Node].Should().Be(new NodeId(node).ToString());
        }

        ModelCheck.Check(InMarginBox(VerticalAlign.Bottom)).IsSuccess.Should().BeTrue();
        ModelCheck.Check(InLine(VerticalAlign.Top)).IsSuccess.Should().BeTrue();
    }

    [Fact]
    public void A_header_cell_with_a_scope_outside_the_three_is_refused()
    {
        var cell = Paragraph(1, "x") with { Role = new SemanticRole.TableHeaderCellRole((TableHeaderScope)3) };

        var error = Refused(Document(cell));

        error.Code.Should().Be(DocumentErrorCodes.Input.Invalid.Table);
        error.Message.Should().Contain("heads its column, its row or both");
    }

    [Fact]
    public void Boxes_nested_to_the_limit_are_laid_out_and_one_level_more_is_refused()
    {
        static Box Nested(int levels)
        {
            var box = Paragraph(1_000_000, "x");
            for (var level = 1; level < levels; level++)
            {
                box = Flow(level, [box]);
            }

            return box;
        }

        DocumentLayout.Run(Document(Nested(ModelLimits.MaxNestingDepth)), TestFonts.Set).IsSuccess.Should().BeTrue();
        Refused(Document(Nested(ModelLimits.MaxNestingDepth + 1))).Code.Should().Be(DocumentErrorCodes.Input.Invalid.TooDeep);
    }

    [Fact]
    public void A_model_nested_far_deeper_than_the_limit_is_refused_without_running_out_of_stack()
    {
        // 512 levels overflowed a 1 MB stack. Built and checked with loops only.
        Box box = Paragraph(1, "x");
        for (var level = 0; level < 100_000; level++)
        {
            box = new Box(new NodeId(level + 2), SemanticRole.Generic, LayoutAlgorithmId.Flow, BoxStyle.Initial, [box], At(0));
        }

        Refused(Document(box)).Code.Should().Be(DocumentErrorCodes.Input.Invalid.TooDeep);
    }

    [Fact]
    public void A_table_counts_as_one_level_with_its_groups_rows_and_cells()
    {
        // 63 blocks, then a table at level 64 whose cell holds a paragraph at level 65: refused as the front-end refuses
        // a table at level 64 with content in a cell. The same table at level 63 is laid out.
        static Box Table(Box content) =>
            new(new NodeId(500), SemanticRole.Table, LayoutAlgorithmId.Tracks, BoxStyle.Initial with { Columns = [new TrackSize.Fill(1)] },
                [new Box(new NodeId(501), SemanticRole.TableBody, LayoutAlgorithmId.Flow, BoxStyle.Initial with { TableDisplay = TableDisplay.RowGroup },
                    [new Box(new NodeId(502), SemanticRole.TableRow, LayoutAlgorithmId.Flow, BoxStyle.Initial with { TableDisplay = TableDisplay.Row },
                        [new Box(new NodeId(503), SemanticRole.TableCell, LayoutAlgorithmId.Flow, BoxStyle.Initial, [content], At(0))], At(0))], At(0))], At(0));
        static Box Inside(int blocks, Box innermost)
        {
            var box = innermost;
            for (var level = 0; level < blocks; level++)
            {
                box = Flow(level + 600, [box]);
            }

            return box;
        }

        DocumentLayout.Run(Document(Inside(ModelLimits.MaxNestingDepth - 2, Table(Paragraph(1, "x")))), TestFonts.Set).IsSuccess.Should().BeTrue();
        Refused(Document(Inside(ModelLimits.MaxNestingDepth - 1, Table(Paragraph(1, "x"))))).Code.Should().Be(DocumentErrorCodes.Input.Invalid.TooDeep);
    }

    [Theory]
    [InlineData(-1.0)]
    [InlineData(double.NaN)]
    [InlineData(14400.01)]
    public void A_preferred_column_width_out_of_range_is_refused(double points)
    {
        var table = new Box(new NodeId(500), SemanticRole.Table, LayoutAlgorithmId.Tracks, BoxStyle.Initial with { Columns = [new TrackSize.Preferred(points.Pt())] },
            [new Box(new NodeId(501), SemanticRole.TableBody, LayoutAlgorithmId.Flow, BoxStyle.Initial with { TableDisplay = TableDisplay.RowGroup },
                [new Box(new NodeId(502), SemanticRole.TableRow, LayoutAlgorithmId.Flow, BoxStyle.Initial with { TableDisplay = TableDisplay.Row },
                    [new Box(new NodeId(503), SemanticRole.TableCell, LayoutAlgorithmId.Flow, BoxStyle.Initial, [Paragraph(1, "x")], At(0))], At(0))], At(0))], At(0));

        Refused(Document(table)).Code.Should().Be(DocumentErrorCodes.Input.Invalid.Columns);
    }

    [Fact]
    public void A_border_style_the_enum_does_not_have_is_refused()
    {
        var side = new BorderSide(1.Pt(), Color.Black, (BorderStyle)7);

        Refused(WithStyle(BoxStyle.Initial with { Border = new Border(side, BorderSide.None, BorderSide.None, BorderSide.None) })).Code.Should().Be(DocumentErrorCodes.Input.Invalid.BorderStyle);
    }

    [Fact]
    public void An_inset_side_on_a_table_cell_is_refused_its_lines_are_drawn_solid()
    {
        var inset = Border.All(new BorderSide(1.Pt(), Color.Black, BorderStyle.Inset));
        var table = new Box(new NodeId(500), SemanticRole.Table, LayoutAlgorithmId.Tracks, BoxStyle.Initial with { Columns = [new TrackSize.Preferred(50.Pt())] },
            [new Box(new NodeId(501), SemanticRole.TableBody, LayoutAlgorithmId.Flow, BoxStyle.Initial with { TableDisplay = TableDisplay.RowGroup },
                [new Box(new NodeId(502), SemanticRole.TableRow, LayoutAlgorithmId.Flow, BoxStyle.Initial with { TableDisplay = TableDisplay.Row },
                    [new Box(new NodeId(503), SemanticRole.TableCell, LayoutAlgorithmId.Flow, BoxStyle.Initial with { Border = inset }, [Paragraph(1, "x")], At(0))], At(0))], At(0))], At(0));

        var error = Refused(Document(table));

        error.Code.Should().Be(DocumentErrorCodes.Input.Unsupported.BorderStyle);
        error.Metadata![ErrorMetadataKeys.Node].Should().Be("#503");
    }

    [Fact]
    public void Inset_and_outset_sides_on_one_box_are_refused_and_an_outset_side_of_width_0_is_no_side()
    {
        var inset = new BorderSide(1.Pt(), Color.Black, BorderStyle.Inset);
        var outset = new BorderSide(1.Pt(), Color.Black, BorderStyle.Outset);

        Refused(WithStyle(BoxStyle.Initial with { Border = new Border(inset, outset, inset, inset) })).Code.Should().Be(DocumentErrorCodes.Input.Unsupported.BorderStyle);
        DocumentLayout.Run(WithStyle(BoxStyle.Initial with { Border = new Border(inset, outset with { Width = 0.Pt() }, inset, inset) }), TestFonts.Set).IsSuccess.Should().BeTrue();
    }

    /// <summary>A table of the given columns and rows (rows without cells: the model check counts the grid before any
    /// cell is placed).</summary>
    private static Box GridTable(int id, int columns, int rows) =>
        new(new NodeId(id), SemanticRole.Table, LayoutAlgorithmId.Tracks, BoxStyle.Initial with { Columns = [.. Enumerable.Range(0, columns).Select(_ => (TrackSize)new TrackSize.Fill(1))] },
            [new Box(new NodeId(id + 1), SemanticRole.TableBody, LayoutAlgorithmId.Flow, BoxStyle.Initial with { TableDisplay = TableDisplay.RowGroup },
                [.. Enumerable.Range(0, rows).Select(row => (Node)new Box(new NodeId(id + 2 + row), SemanticRole.TableRow, LayoutAlgorithmId.Flow, BoxStyle.Initial with { TableDisplay = TableDisplay.Row }, [], At(0)))], At(0))], At(0));

    [Fact]
    public void A_table_of_more_columns_or_slots_than_a_table_may_have_is_refused_at_the_table()
    {
        var rows = TableSlots.MaxSlots / TableSlots.MaxColumns;

        ModelCheck.Check(Document(GridTable(1_000, TableSlots.MaxColumns, rows))).IsSuccess.Should().BeTrue();
        foreach (var table in new[] { GridTable(1_000, TableSlots.MaxColumns + 1, 1), GridTable(1_000, TableSlots.MaxColumns, rows + 1) })
        {
            var error = ModelCheck.Check(Document(table)).Error;
            error.Code.Should().Be(DocumentErrorCodes.Input.Invalid.Table);
            error.Metadata![ErrorMetadataKeys.Node].Should().Be("#1000");
        }
    }

    [Fact]
    public void The_tables_of_a_document_together_have_at_most_the_slots_of_a_document()
    {
        var rows = TableSlots.MaxSlots / TableSlots.MaxColumns;
        var full = Enumerable.Range(0, TableSlots.MaxDocumentSlots / TableSlots.MaxSlots).Select(table => (Node)GridTable(10_000 * (table + 1), TableSlots.MaxColumns, rows)).ToArray();

        ModelCheck.Check(Document(full)).IsSuccess.Should().BeTrue();
        var error = ModelCheck.Check(Document([.. full, GridTable(90_000, 1, 1)])).Error;
        error.Code.Should().Be(DocumentErrorCodes.Input.Invalid.Table);
        error.Metadata![ErrorMetadataKeys.Node].Should().BeOneOf("#10000", "#20000", "#30000", "#40000", "#90000");
        error.Message.Should().Contain(TableSlots.MaxDocumentSlots.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    private static Placement Place(double left, double top, double width = 100, double height = 20) => new(left.Pt(), top.Pt(), width.Pt(), height.Pt());

    private static Box PlacedItem(int id, Placement? placement, BoxStyle? style = null) =>
        new(new NodeId(id), SemanticRole.Generic, LayoutAlgorithmId.Flow, (style ?? BoxStyle.Initial) with { Placement = placement }, [], At(0));

    private static StyledDocument Placed(params Node[] children) =>
        Document(new Box(new NodeId(1), SemanticRole.Generic, LayoutAlgorithmId.Placed, BoxStyle.Initial, [.. children], At(0)));

    /// <summary>Every child of a placed box is a box with a placement: a box without one, and a text run, are refused at the
    /// child (Input.Invalid.NotApplicable).</summary>
    [Fact]
    public void A_child_of_a_placed_box_without_a_placement_is_refused()
    {
        var error = Refused(Placed(PlacedItem(2, Place(0, 0)), PlacedItem(3, null)));
        error.Code.Should().Be(DocumentErrorCodes.Input.Invalid.NotApplicable);
        error.Metadata![ErrorMetadataKeys.Node].Should().Be("#3");
        error.Metadata![ErrorMetadataKeys.Property].Should().Be("placement");

        Refused(Placed(new TextRun(new NodeId(4), "x", Text(), At(0)))).Code.Should().Be(DocumentErrorCodes.Input.Invalid.NotApplicable);
    }

    /// <summary>A placement on a box that is no child of a placed box (a child of block flow, or a root) is refused at the box
    /// (Input.Invalid.NotApplicable).</summary>
    [Fact]
    public void A_placement_on_a_child_of_another_algorithm_is_refused()
    {
        var error = Refused(Document(PlacedItem(5, Place(0, 0))));
        error.Code.Should().Be(DocumentErrorCodes.Input.Invalid.NotApplicable);
        error.Metadata![ErrorMetadataKeys.Node].Should().Be("#5");

        var root = Document() with { Root = PlacedItem(0, Place(0, 0)) };
        Refused(root).Code.Should().Be(DocumentErrorCodes.Input.Invalid.NotApplicable);
    }

    /// <summary>A negative or non-finite place or size, or one longer than <see cref="ModelLimits.MaxLength"/>, is refused
    /// at the child (Input.Invalid.Length).</summary>
    [Theory]
    [InlineData(-1, 0, 100, 20)]
    [InlineData(0, -0.5, 100, 20)]
    [InlineData(0, 0, -1, 20)]
    [InlineData(0, 0, 100, -20)]
    [InlineData(0, 0, double.NaN, 20)]
    [InlineData(0, 0, 100, double.PositiveInfinity)]
    [InlineData(0, 14_401, 100, 20)]
    public void A_negative_or_unbounded_place_or_size_is_refused(double left, double top, double width, double height)
    {
        var error = Refused(Placed(PlacedItem(2, Place(left, top, width, height))));
        error.Code.Should().Be(DocumentErrorCodes.Input.Invalid.Length);
        error.Metadata![ErrorMetadataKeys.Node].Should().Be("#2");
    }

    /// <summary>A hiding, a growth or a border placement that its enum does not have is refused
    /// (Input.Invalid.NotApplicable).</summary>
    [Fact]
    public void An_undefined_hiding_growth_or_border_placement_is_refused()
    {
        Refused(Placed(PlacedItem(2, Place(0, 0) with { Hiding = (PlacedHiding)7 }))).Code.Should().Be(DocumentErrorCodes.Input.Invalid.NotApplicable);
        var growth = Document(new Box(new NodeId(1), SemanticRole.Generic, LayoutAlgorithmId.Placed, BoxStyle.Initial with { PlacedGrowth = (PlacedGrowth)7 }, [], At(0)));
        Refused(growth).Code.Should().Be(DocumentErrorCodes.Input.Invalid.NotApplicable);
        Refused(Placed(PlacedItem(2, Place(0, 0), BoxStyle.Initial with { BorderPlacement = (BorderPlacement)7 }))).Code.Should().Be(DocumentErrorCodes.Input.Invalid.NotApplicable);
    }

    /// <summary>A border centred on the edge belongs to a child of a placed box or a table cell: on a box of block flow it is
    /// refused (Input.Invalid.NotApplicable); with a dashed side or a border radius it is not built
    /// (Input.Unsupported.BorderStyle).</summary>
    [Fact]
    public void A_centred_border_outside_a_placed_box_or_a_cell_or_of_another_style_is_refused()
    {
        var centred = BoxStyle.Initial with { BorderPlacement = BorderPlacement.CentredCutByContainer, Border = Border.All(new BorderSide(1.Pt(), Color.Black)) };
        Refused(WithStyle(centred)).Code.Should().Be(DocumentErrorCodes.Input.Invalid.NotApplicable);
        Refused(Placed(PlacedItem(2, Place(0, 0), centred with { Border = Border.All(new BorderSide(1.Pt(), Color.Black, BorderStyle.Dashed)) })))
            .Code.Should().Be(DocumentErrorCodes.Input.Unsupported.BorderStyle);
        Refused(Placed(PlacedItem(2, Place(0, 0), centred with { BorderRadius = BorderRadius.All(new CornerRadius(2.Pt())) })))
            .Code.Should().Be(DocumentErrorCodes.Input.Unsupported.BorderStyle);
        DocumentLayout.Run(Placed(PlacedItem(2, Place(0, 0), centred)), TestFonts.Set).IsSuccess.Should().BeTrue();
    }

    /// <summary>A row of a table that carries a placement, as a child of a placed box, is refused at the row with a message
    /// that says so (Input.Invalid.NotApplicable), where layout found no columns.</summary>
    [Fact]
    public void A_table_row_with_a_placement_is_refused()
    {
        var row = new Box(new NodeId(2), SemanticRole.TableRow, LayoutAlgorithmId.Tracks, BoxStyle.Initial with { TableDisplay = TableDisplay.Row, Placement = Place(0, 0) }, [], At(0));
        var error = Refused(Placed(row));
        error.Code.Should().Be(DocumentErrorCodes.Input.Invalid.NotApplicable);
        error.Metadata![ErrorMetadataKeys.Node].Should().Be("#2");
        error.Message.Should().Contain("place the table");
    }
}
