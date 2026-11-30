using System.Collections.Frozen;
using Ave.Extensions.Documents.Fonts;
using Ave.Extensions.Documents.Fonts.OpenType;
using Ave.Extensions.Documents.TestSupport;

namespace UnitTests.Extensions.Documents.Fonts;

/// <summary>
/// Pair adjustment format 1 (GPOS lookup type 2): the pairs of all pair sets of a subtable are read into one table, and
/// <see cref="PairAdjustmentByGlyph.Find"/> answers for a pair exactly what the pair set of its first glyph holds.
/// </summary>
public class GlyphPairTableTests
{
    /// <summary>
    /// A pair-adjustment format 1 subtable whose value records hold only an X advance (valueFormat1 0x0004,
    /// valueFormat2 0). The coverage (format 1) lists first glyphs 1, 5 and 7; there are two pair sets, so glyph 7 is
    /// covered but has none. Set 0 (glyph 1): second glyph 2 twice (−30, then −70), then 3 (−10). Set 1 (glyph 5):
    /// second glyph 2 twice (−50, then −90). The builder writes the low 16 bits of a negative advance, its int16 form.
    /// </summary>
    private static byte[] PairsWithRepeatedSecondGlyphs() =>
        new BigEndianBuilder()
            .UInt16(1).UInt16(14).UInt16(0x0004).UInt16(0)                               // format 1, coverage at 14, value formats
            .UInt16(2).UInt16(24).UInt16(38)                                             // two pair sets, at 24 and 38
            .UInt16(1).UInt16(3).UInt16(1).UInt16(5).UInt16(7)                           // coverage format 1: glyphs 1, 5, 7
            .UInt16(3).UInt16(2).UInt16(-30).UInt16(2).UInt16(-70).UInt16(3).UInt16(-10) // set 0
            .UInt16(2).UInt16(2).UInt16(-50).UInt16(2).UInt16(-90)                       // set 1
            .ToArray();

    private static PairAdjustmentByGlyph Parse(byte[] subtable)
    {
        var table = LayoutTableParser.Parse(
            LayoutTableParser.Gpos, MalformedLayoutTableTests.LayoutTableWithOneSubtable(2, subtable), glyphCount: 100);
        table.IsSuccess.Should().BeTrue(table.IsFailure ? table.Error.ToString() : "the table parsed");
        return table.Value.Lookups.Should().ContainSingle().Which.Subtables.Should().ContainSingle()
            .Which.Should().BeOfType<PairAdjustmentByGlyph>().Which;
    }

    [Fact]
    public void A_second_glyph_listed_twice_in_a_pair_set_takes_the_first_record()
    {
        // The OpenType specification orders a pair set's records by second glyph and says nothing of a second glyph
        // listed twice; the reader keeps the first record for it, in each pair set on its own.
        var pairs = Parse(PairsWithRepeatedSecondGlyphs());

        pairs.Find(new GlyphId(1), new GlyphId(2))!.Value.First.XAdvance.Should().Be(-30);
        pairs.Find(new GlyphId(1), new GlyphId(3))!.Value.First.XAdvance.Should().Be(-10);
        pairs.Find(new GlyphId(5), new GlyphId(2))!.Value.First.XAdvance.Should().Be(-50);
    }

    [Fact]
    public void A_pair_is_found_only_in_the_pair_set_of_its_first_glyph()
    {
        var pairs = Parse(PairsWithRepeatedSecondGlyphs());

        pairs.Find(new GlyphId(5), new GlyphId(3)).Should().BeNull("set 1 has no second glyph 3, set 0 has");
        pairs.Find(new GlyphId(7), new GlyphId(2)).Should().BeNull("glyph 7 is covered past the last pair set");
        pairs.Find(new GlyphId(2), new GlyphId(2)).Should().BeNull("glyph 2 is not covered");
    }

    [Fact]
    public void A_first_glyph_whose_coverage_index_is_past_65535_has_no_pairs()
    {
        // A coverage range may start at any 16-bit coverage index, so a glyph's index can pass 65535, while a subtable
        // has fewer than 65536 pair sets. Glyph 11 has index 65536; it must not find the pairs of index 0 (glyph 1).
        var pairs = new PairAdjustmentByGlyph(
            Coverage.Of([new Coverage.Range(1, 1, 0), new Coverage.Range(10, 11, 65535)]).Value,
            new Dictionary<int, PairValues> { [PairAdjustmentByGlyph.Key(0, 2)] = new(new ValueRecord(0, 0, -30, 0), default) }.ToFrozenDictionary(),
            secondHasValues: false);

        pairs.Find(new GlyphId(1), new GlyphId(2))!.Value.First.XAdvance.Should().Be(-30);
        pairs.Find(new GlyphId(11), new GlyphId(2)).Should().BeNull();
    }
}
