using System.Collections.Frozen;
using Ave.Extensions.Documents.Core;
using Ave.Extensions.Documents.Fonts;
using Ave.Extensions.Documents.Fonts.OpenType;
using Ave.Extensions.Documents.TestSupport;

namespace UnitTests.Extensions.Documents.Fonts;

/// <summary>Reading GSUB, GPOS and 'kern'. Lato facts from fontTools 4.68.0: GSUB has 41 lookups, GPOS 5; GPOS
/// lookup 0 (kern) holds six PairPos format 1 and six format 2 subtables behind extension lookups.</summary>
public class OpenTypeTableTests
{
    [Fact]
    public void Reads_the_lookups_of_lato_through_their_extension_subtables()
    {
        var layout = TestFonts.Regular.Layout;

        layout.Substitutions.Lookups.Should().HaveCount(41);
        var kern = layout.Positions.Lookups[0].Subtables;
        kern.OfType<PairAdjustmentByGlyph>().Should().HaveCount(6);
        kern.OfType<PairAdjustmentByClass>().Should().HaveCount(6);
        layout.Positions.Lookups.Skip(1).SelectMany(lookup => lookup.Subtables).Should().AllBeOfType<MarkToBase>();
        layout.Definitions.Should().BeNull("Lato has no GDEF table");
        layout.Kerning.Should().Be(LegacyKerning.None, "Lato has no 'kern' table");
    }

    [Fact]
    public void Contextual_lookups_are_kept_as_unsupported_subtables_not_errors()
    {
        // Lato's calt lookups 26 and 28 are chaining contextual substitutions (GSUB type 6, format 3).
        TestFonts.Regular.Layout.Substitutions.Lookups[26].Subtables.Should().NotBeEmpty()
            .And.AllBeEquivalentTo(new UnsupportedSubtable("GSUB", 6, 3));
    }

    [Fact]
    public void Reads_a_format_0_kern_table_and_keeps_only_horizontal_kerning()
    {
        var table = new BigEndianBuilder()
            .UInt16(0).UInt16(2)                                                    // version 0, two subtables
            .UInt16(0).UInt16(14 + 6).UInt16(0x0001)                                // horizontal, format 0
            .UInt16(1).UInt16(6).UInt16(0).UInt16(0).UInt16(5).UInt16(7).UInt16(unchecked((ushort)-40))
            .UInt16(0).UInt16(14 + 6).UInt16(0x0005)                                // cross-stream: not applied
            .UInt16(1).UInt16(6).UInt16(0).UInt16(0).UInt16(5).UInt16(7).UInt16(unchecked((ushort)-99))
            .ToArray();

        var kerning = LegacyKerning.Parse(table).Value;

        kerning.Subtables.Should().ContainSingle();
        kerning.Adjustment(new GlyphId(5), new GlyphId(7)).Should().Be(-40);
    }

    [Fact]
    public void A_truncated_layout_table_is_a_parse_error()
    {
        var gpos = TestFonts.Regular.Layout.Positions;
        var bytes = TestFonts.Bytes("Lato-Regular.ttf");
        var directory = global::Ave.Extensions.Documents.Fonts.Tables.TableDirectory.Parse(bytes).Value;
        var truncated = directory.Tables["GPOS"][..200];

        var result = LayoutTableParser.Parse("GPOS", truncated, TestFonts.Regular.GlyphCount);

        gpos.Lookups.Should().NotBeEmpty();
        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be(FontErrorCodes.Parse.Truncated);
        result.Error.Metadata![ErrorMetadataKeys.Table].Should().Be("GPOS");
    }

    [Fact]
    public void A_kern_table_that_runs_out_of_its_work_budget_is_an_error()
    {
        // 65535 subtables announced and ONE real one whose length is 0, so every "next" subtable is the same one; the
        // parse used to look only at reads past the end and accepted it.
        var table = new BigEndianBuilder()
            .UInt16(0).UInt16(65535)
            .UInt16(0).UInt16(0).UInt16(0x0001)
            .UInt16(1).UInt16(6).UInt16(0).UInt16(0).UInt16(5).UInt16(7).UInt16(unchecked((ushort)-40))
            .ToArray();

        var result = LegacyKerning.Parse(table);

        result.IsFailure.Should().BeTrue();
        result.Error.Is(FontErrorCodes.Parse._).Should().BeTrue();
    }

    [Fact]
    public void A_null_class_definition_offset_in_a_pair_subtable_means_every_glyph_is_class_0()
    {
        // A classDef2Offset of 0 is a null offset: no class definition, so every glyph is in class 0 (HarfBuzz reads a
        // null class definition the same way). It used to be read as a class table at the start of the subtable itself.
        var subtable = new BigEndianBuilder()
            .UInt16(2).UInt16(20).UInt16(4).UInt16(0)
            .UInt16(26).UInt16(0)
            .UInt16(1).UInt16(1)
            .UInt16(unchecked((ushort)-50))
            .UInt16(0)
            .UInt16(1).UInt16(1).UInt16(45)
            .UInt16(1).UInt16(0).UInt16(0)
            .ToArray();

        var result = LayoutTableParser.Parse("GPOS", MalformedLayoutTableTests.LayoutTableWithOneSubtable(2, subtable), TestFonts.Regular.GlyphCount);

        result.IsSuccess.Should().BeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        var pairs = (PairAdjustmentByClass)result.Value.Lookups[0].Subtables[0];
        pairs.SecondClasses.Should().Be(ClassDefinition.Empty);
    }

    [Theory]
    [InlineData("grek", "latn", "grek")]
    [InlineData("grek", "latn", "DFLT")]
    [InlineData("grek", "latn", "dflt")]
    [InlineData("grek", "latn", "latn")]
    public void The_script_falls_back_to_DFLT_then_dflt_then_latn_as_in_HarfBuzz(string wanted, string _, string present)
    {
        // HarfBuzz, hb-ot-layout.cc hb_ot_layout_table_select_script: the script's own tags, then 'DFLT', then
        // 'dflt' ("try with 'dflt'; MS site has had typos and many fonts use it now"), then 'latn' ("try with
        // 'latn'; some old fonts put their features there even though they're really trying to support Thai, for example
        // :(").
        var language = new LanguageSystem(null, [0]);
        var table = new LayoutTable(
            [new ScriptTable(present, language)],
            [new FeatureTable("liga", [0])],
            [new Lookup(0, new LookupFlags(0), [])]);

        table.LookupsFor(wanted, new HashSet<string> { "liga" }).Should().ContainSingle();
    }

    [Fact]
    public void DFLT_is_preferred_to_latn_when_a_font_has_both()
    {
        var table = new LayoutTable(
            [new ScriptTable("latn", new LanguageSystem(null, [1])), new ScriptTable("DFLT", new LanguageSystem(null, [0]))],
            [new FeatureTable("liga", [0]), new FeatureTable("liga", [1])],
            [new Lookup(0, new LookupFlags(0), []), new Lookup(1, new LookupFlags(0), [])]);

        table.LookupsFor("cyrl", new HashSet<string> { "liga" }).Should().ContainSingle().Which.Index.Should().Be(0);
    }

    [Fact]
    public void Dflt_is_preferred_to_latn_when_a_font_has_both()
    {
        // The lower-case 'dflt' comes before 'latn' in HarfBuzz's order, so a font with both takes 'dflt'.
        var table = new LayoutTable(
            [new ScriptTable("latn", new LanguageSystem(null, [1])), new ScriptTable("dflt", new LanguageSystem(null, [0]))],
            [new FeatureTable("liga", [0]), new FeatureTable("liga", [1])],
            [new Lookup(0, new LookupFlags(0), []), new Lookup(1, new LookupFlags(0), [])]);

        table.LookupsFor("cyrl", new HashSet<string> { "liga" }).Should().ContainSingle().Which.Index.Should().Be(0);
    }

    /// <summary>A table with two scripts and three features: latn liga (lookups 0, 2), latn kern (1), cyrl liga (3).</summary>
    private static LayoutTable TwoScripts() => new(
        [new ScriptTable("latn", new LanguageSystem(null, [0, 1])), new ScriptTable("cyrl", new LanguageSystem(null, [2]))],
        [new FeatureTable("liga", [2, 0]), new FeatureTable("kern", [1]), new FeatureTable("liga", [3])],
        [.. Enumerable.Range(0, 4).Select(index => new Lookup(index, new LookupFlags(0), []))]);

    [Fact]
    public void Equal_feature_sets_get_the_same_kept_lookups()
    {
        var table = TwoScripts();

        var first = table.LookupsFor("latn", new HashSet<string> { "liga", "kern" });
        var second = table.LookupsFor("latn", new[] { "kern", "liga", "ccmp" }.ToFrozenSet());

        first.Select(lookup => lookup.Index).Should().Equal(0, 1, 2);
        (first == second).Should().BeTrue("a set with the same of the table's tags in it, another instance and order, gets the kept array");
    }

    [Fact]
    public void Different_feature_sets_and_scripts_do_not_mix()
    {
        var table = TwoScripts();

        table.LookupsFor("latn", new HashSet<string> { "liga" }).Select(lookup => lookup.Index).Should().Equal(0, 2);
        table.LookupsFor("latn", new HashSet<string> { "kern" }).Select(lookup => lookup.Index).Should().Equal(1);
        table.LookupsFor("latn", new HashSet<string> { "liga", "kern" }).Select(lookup => lookup.Index).Should().Equal(0, 1, 2);
        table.LookupsFor("latn", new HashSet<string>()).Should().BeEmpty();
        table.LookupsFor("cyrl", new HashSet<string> { "liga" }).Select(lookup => lookup.Index).Should().Equal(3);
        table.LookupsFor("cyrl", new HashSet<string> { "kern" }).Should().BeEmpty("cyrl has no kern");
        table.LookupsFor("latn", new HashSet<string> { "liga" }).Select(lookup => lookup.Index).Should().Equal(0, 2);
    }

    [Fact]
    public void A_table_keeps_a_bounded_number_of_selections_and_answers_the_rest_all_the_same()
    {
        // Script tags the table does not list all fall back to latn: one selection each.
        var table = TwoScripts();
        var liga = new HashSet<string> { "liga" };
        for (var script = 0; script < LayoutTable.MaxKeptSelections; script++)
        {
            table.LookupsFor($"s{script:D3}", liga);
        }

        var once = table.LookupsFor("past", liga);
        var again = table.LookupsFor("past", liga);

        again.Select(lookup => lookup.Index).Should().Equal(0, 2);
        (once == again).Should().BeFalse($"no more than {LayoutTable.MaxKeptSelections} selections are kept");
        (table.LookupsFor("s000", liga) == table.LookupsFor("s000", liga)).Should().BeTrue("the selections kept before stay");

        // Past the bound a selection is still made for its own script and features, not taken from the kept ones (all latn).
        table.LookupsFor("cyrl", liga).Select(lookup => lookup.Index).Should().Equal(3);
        table.LookupsFor("latn", new HashSet<string> { "kern" }).Select(lookup => lookup.Index).Should().Equal(1);
    }
}
