using Ave.Extensions.Documents.Core;
using Ave.Extensions.Documents.Fonts;
using Ave.Extensions.Documents.TestSupport;
using Ave.Extensions.Documents.Typesetting;

namespace UnitTests.Extensions.Documents.Typesetting;

/// <summary>
/// Default-ignorable code points (Unicode <c>Default_Ignorable_Code_Point</c>, DerivedCoreProperties.txt): they take
/// no space and draw nothing, and need no glyph in the font (the Unicode Standard §5.21.6, "Characters Ignored for Display", and §5.3: such a character "should not be displayed with a visible fallback glyph").
/// The joiners act as HarfBuzz has them act: ZWJ is skipped while matching, so it does not stop a ligature; ZWNJ
/// stops one. A soft hyphen is a break opportunity that shows a hyphen only when the line breaks there (UAX #14 §5.4;
/// CSS Text 3 §5.3, <c>hyphens: manual</c>). Lato: f = 61, i = 98, "fi" = 67, U+2010 has a glyph.
/// </summary>
public class DefaultIgnorableTests
{
    private static string WithInvisible(string before, int codePoint, string after) => before + (char)codePoint + after;

    private static ShapedGlyph[] Shape(string text) => [.. Shaper.Shape(text, TestFonts.Regular, 10).Value];

    private static double Width(IEnumerable<ShapedGlyph> glyphs) => glyphs.Sum(glyph => glyph.Advance);

    /// <summary>The runs of <paramref name="text"/> split at '|', each shaped on its own.</summary>
    private static List<ValueList<ShapedGlyph>> Runs(string text)
    {
        var runs = new List<ValueList<ShapedGlyph>>();
        foreach (var run in text.Split('|'))
        {
            ValueList<ShapedGlyph> glyphs = [.. Shape(run)];
            runs.Add(glyphs);
        }

        return runs;
    }

    [Theory]
    [InlineData(0x00AD)]
    [InlineData(0x200B)]
    [InlineData(0x2060)]
    [InlineData(0xFEFF)]
    [InlineData(0x034F)]
    public void A_default_ignorable_character_takes_no_space_draws_nothing_and_needs_no_glyph(int codePoint)
    {
        var shaped = Shaper.Shape(WithInvisible("co", codePoint, "operate"), TestFonts.Regular, 10);

        shaped.IsSuccess.Should().BeTrue(shaped.IsFailure ? shaped.Error.ToString() : string.Empty);
        var invisible = shaped.Value.Should().ContainSingle(glyph => glyph.IsInvisible).Which;
        invisible.Advance.Should().Be(0);
        Width(shaped.Value).Should().BeApproximately(Width(Shape("cooperate")), 1e-9);
    }

    [Fact]
    public void A_zero_width_joiner_does_not_stop_a_ligature()
    {
        var glyphs = Shape(WithInvisible("f", 0x200D, "i"));

        glyphs.Where(glyph => !glyph.IsInvisible).Select(glyph => glyph.Glyph).Should().Equal(new GlyphId(67));
    }

    [Fact]
    public void A_zero_width_non_joiner_stops_a_ligature()
    {
        var glyphs = Shape(WithInvisible("f", 0x200C, "i"));

        glyphs.Where(glyph => !glyph.IsInvisible).Select(glyph => glyph.Glyph).Should().Equal(new GlyphId(61), new GlyphId(98));
    }

    [Fact]
    public void A_soft_hyphen_shows_a_hyphen_only_where_the_line_breaks()
    {
        var glyphs = Shape(WithInvisible("co", 0x00AD, "operate"));
        var hyphen = TestFonts.Regular.GlyphFor(new System.Text.Rune(0x2010)).Value;

        var narrow = GreedyLineBreaker.BreakLines([[.. glyphs]], availableWidth: Width(Shape("co-")) + 0.5);
        var wide = GreedyLineBreaker.BreakLines([[.. glyphs]], availableWidth: 1000);

        narrow.Should().HaveCount(2);
        var first = narrow[0].Segments.SelectMany(segment => segment.Glyphs).ToList();
        first.Select(glyph => glyph.Text).Should().Equal(["c", "o", "\u00ad"], "the hyphen shows the font's hyphen glyph and reads as the soft hyphen it stands for");
        first[^1].Glyph.Should().Be(hyphen);
        first[^1].IsInvisible.Should().BeFalse();
        first[^1].Advance.Should().BeGreaterThan(0);
        wide.Should().ContainSingle().Which.Segments.SelectMany(segment => segment.Glyphs).Should().ContainSingle(glyph => glyph.IsInvisible);
    }

    [Fact]
    public void A_line_ending_at_a_soft_hyphen_makes_room_for_the_hyphen()
    {
        // "co" fits, "co-" does not: the break may not be taken at the soft hyphen, so "cooperate" moves on whole.
        var glyphs = Shape(WithInvisible("aa co", 0x00AD, "operate"));

        var lines = GreedyLineBreaker.BreakLines([[.. glyphs]], availableWidth: Width(Shape("aa co")) + 0.1);

        string.Concat(lines[0].Segments.SelectMany(segment => segment.Glyphs).Select(glyph => glyph.Text)).Should().Be("aa");
    }

    [Theory]
    [InlineData("abc\u00AD ", "abc\u00AD")]
    [InlineData("abc \u00AD ", "abc \u00AD")]
    [InlineData("abc\u00AD \u2028def", "abc\u00AD\u2028")]
    [InlineData("abc \u00AD \u2028def", "abc \u00AD\u2028")]
    public void A_soft_hyphen_before_the_spaces_at_the_paragraph_end_or_a_forced_break_shows_no_hyphen(string text, string line)
    {
        // The line does not break at the soft hyphen or at the spaces after it: it ends with the paragraph or with a forced
        // break, so the soft hyphen stays invisible and the line is as wide as the text before it, as in Chromium's print
        // (right-aligned "abc&shy; " ends at the right edge; THE RULE FOR A SHOWN HYPHEN).
        var hyphen = TestFonts.Regular.GlyphFor(new System.Text.Rune(0x2010)).Value;

        var lines = GreedyLineBreaker.BreakLines([[.. Shape(text)]], availableWidth: 100);

        var first = lines[0].Segments.SelectMany(segment => segment.Glyphs).ToList();
        string.Concat(first.Select(glyph => glyph.Text)).Should().Be(line);
        first.Select(glyph => glyph.Glyph).Should().NotContain(hyphen, "no hyphen shows");
        lines[0].Width.Should().BeApproximately(Width(Shape("abc")) + (line.Contains(' ') ? Width(Shape(" ")) : 0), 1e-9);
    }

    [Fact]
    public void A_line_broken_at_a_space_after_a_soft_hyphen_shows_the_hyphen()
    {
        // "foo", soft hyphen, space, "bar" in a width for "foo-" and not "foo bar": the line breaks at the space after the
        // soft hyphen, which is the line's last glyph with a place, so its hyphen shows and the space goes, as in
        // Chromium's print (case ws-invisible-soft-hyphen).
        var glyphs = Shape(WithInvisible("foo", 0x00AD, " bar"));
        var hyphen = TestFonts.Regular.GlyphFor(new System.Text.Rune(0x2010)).Value;

        var lines = GreedyLineBreaker.BreakLines([[.. glyphs]], availableWidth: Width(Shape("foo\u2010")) + 0.5);

        lines.Should().HaveCount(2);
        var first = lines[0].Segments.SelectMany(segment => segment.Glyphs).ToList();
        first.Select(glyph => glyph.Text).Should().Equal(["f", "o", "o", "\u00ad"]);
        first[^1].Glyph.Should().Be(hyphen);
        lines[0].Width.Should().BeApproximately(Width(Shape("foo\u2010")), 1e-9);
    }

    [Theory]
    [InlineData("foo\u00AD| bar")]
    [InlineData("foo\u00AD |bar")]
    [InlineData("foo|\u00AD| bar")]
    [InlineData("foo\u00AD|| bar")]
    public void A_line_broken_at_a_space_after_a_soft_hyphen_in_another_run_shows_no_hyphen(string runs)
    {
        // The runs are split at '|' (for HTML: text nodes, with an inline box's edge between). The soft hyphen, the spaces and
        // the next line's first glyph do not lie in one run, so the hyphen does not show and the line is as wide as "foo", as
        // Chromium prints "<span>foo&shy;</span> bar" and "foo&shy;<!-- --> bar" (THE RULE FOR A SHOWN HYPHEN, case
        // ws-invisible-soft-hyphen-box).
        var hyphen = TestFonts.Regular.GlyphFor(new System.Text.Rune(0x2010)).Value;

        var lines = GreedyLineBreaker.BreakLines(Runs(runs), availableWidth: Width(Shape("foo\u2010")) + 0.5);

        lines.Should().HaveCount(2);
        var first = lines[0].Segments.SelectMany(segment => segment.Glyphs).ToList();
        string.Concat(first.Select(glyph => glyph.Text)).Should().Be("foo\u00AD");
        first.Select(glyph => glyph.Glyph).Should().NotContain(hyphen, "no hyphen shows");
        first[^1].IsInvisible.Should().BeTrue();
        lines[0].Width.Should().BeApproximately(Width(Shape("foo")), 1e-9);
    }

    [Theory]
    [InlineData("aa foo\u00AD bar", "aa")]
    [InlineData("aa foo\u00AD| bar", "aa")]
    [InlineData("aa foo|\u00AD| bar", "aa")]
    [InlineData("aa foo\u00AD|| bar", "aa")]
    [InlineData("aa foo| bar", "aa foo")]
    public void A_line_broken_at_the_spaces_after_a_soft_hyphen_that_ends_its_run_keeps_room_for_the_hyphen_it_does_not_show(string runs, string line)
    {
        // "aa foo" fits and "aa foo-" does not. Where the soft hyphen ends its run, Chromium moves "foo" to the next line
        // although no hyphen shows there ("<span>foo&shy;</span> bar", case ws-invisible-soft-hyphen-box), as where it shows;
        // without a soft hyphen "foo" stays (THE RULE FOR A SHOWN HYPHEN).
        var lines = GreedyLineBreaker.BreakLines(Runs(runs), availableWidth: Width(Shape("aa foo")) + 0.1);

        string.Concat(lines[0].Segments.SelectMany(segment => segment.Glyphs).Select(glyph => glyph.Text)).Should().Be(line);
    }

    [Fact]
    public void A_soft_hyphen_at_the_end_of_a_paragraph_needs_no_room()
    {
        // "aa co" + soft hyphen ends the paragraph: no line breaks there, so no hyphen is reserved and "co" stays on the line.
        var glyphs = Shape(WithInvisible("aa co", 0x00AD, string.Empty));

        var lines = GreedyLineBreaker.BreakLines([[.. glyphs]], availableWidth: Width(Shape("aa co")) + 0.1);

        lines.Should().ContainSingle().Which.Segments.SelectMany(segment => segment.Glyphs).Last().IsInvisible
            .Should().BeTrue("the paragraph's last line does not break at the soft hyphen, so no hyphen shows");
    }

    [Fact]
    public void Without_glyph_classes_in_GDEF_a_mark_is_a_mark()
    {
        // A GDEF table with only a mark attachment class definition (glyphClassDef offset 0): the font says nothing
        // about glyph classes, so they come from the characters, as without GDEF.
        var gdef = new BigEndianBuilder()
            .UInt16(1).UInt16(0).UInt16(0).UInt16(0).UInt16(0).UInt16(12)   // version 1.0, no glyphClassDef, markAttachClassDef at 12
            .UInt16(2).UInt16(0)                                             // class definition format 2, no ranges
            .ToArray();
        var definitions = global::Ave.Extensions.Documents.Fonts.OpenType.GlyphDefinitions.Parse(gdef).Value;
        var filter = new global::Ave.Extensions.Documents.Typesetting.Shaping.GlyphFilter(definitions);

        definitions.HasGlyphClasses.Should().BeFalse();
        filter.ClassOf(new GlyphId(7), isNonspacingMarkCharacter: true).Should().Be(global::Ave.Extensions.Documents.Typesetting.Shaping.GlyphClass.Mark);
        filter.ClassOf(new GlyphId(7), isNonspacingMarkCharacter: false).Should().Be(global::Ave.Extensions.Documents.Typesetting.Shaping.GlyphClass.Base);
    }
}
