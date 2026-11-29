using System.Collections.Immutable;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using Ave.Extensions.Documents.Core;
using Ave.Extensions.Documents.Fonts;
using Ave.Extensions.Documents.PageModel;
using Ave.Extensions.Documents.Pdf;
using Ave.Extensions.Documents.Render.Pdf;
using Ave.Extensions.Documents.TestSupport;
using Ave.Extensions.Documents.Typesetting;

namespace UnitTests.Extensions.Documents.Render.Pdf;

/// <summary>
/// A glyph run that ends at a word break (<see cref="GlyphRun.EndsAtWordBreak"/>) is written with the font's space glyph
/// after its last glyph, so a reader of the tagged text finds the space between the words of two lines (ISO 32000-1
/// §14.8.2.5); none where its text ends with white space already, and none in a font without a space glyph.
/// </summary>
public class WordBreakSpaceTests
{
    private static readonly PdfRenderOptions Tagged = new(new DateTimeOffset(2026, 11, 15, 9, 22, 0, TimeSpan.FromHours(1)))
    {
        Profile = PdfProfile.PdfA3a,
    };

    private static readonly SourceLocation Here = new("WordBreakSpaceTests.cs", 1);

    private static GlyphRun Run(string text, double y, bool wordBreak, TrueTypeFont? font = null)
    {
        var face = font ?? TestFonts.Regular;
        var x = 0.0;
        var positioned = ImmutableArray.CreateBuilder<PositionedGlyph>();
        foreach (var glyph in Shaper.Shape(text, face, 10).Value)
        {
            positioned.Add(new PositionedGlyph(glyph.Glyph, x, glyph.Text));
            x += glyph.Advance;
        }

        return new GlyphRun(face, 10, Color.Black, new Point(10, y), positioned.ToImmutable()) { EndsAtWordBreak = wordBreak };
    }

    private static PageDocument Paragraph(params GlyphRun[] lines) => new(
        new DocumentMetadata("Word breaks", null) { Language = "en" },
        [new Page(new Size(200, 100), [
            new StructureStart(new NodeId(0), SemanticRole.Document, Here), new StructureStart(new NodeId(1), SemanticRole.Paragraph, Here),
            .. lines,
            new StructureEnd(new NodeId(1)), new StructureEnd(new NodeId(0))])]);

    private static string Text(PageDocument document) => PdfStructureReadBack.Outline(PdfStructureReadBack.Read(PdfRenderer.Render(document, Tagged).Value));

    [Fact]
    public void A_run_that_ends_at_a_word_break_is_followed_by_a_space_in_the_tagged_text()
    {
        var document = Paragraph(Run("one", 30, wordBreak: true), Run("two", 45, wordBreak: true), Run("three", 60, wordBreak: false));
        var pdf = PdfRenderer.Render(document, Tagged).Value;

        Text(document).Should().Be("Document\n  P \"one two three\"\n");
        PdfReadBack.Differences(document, pdf).Should().BeEmpty("the space stands where the pen is after the run's last glyph");
        string.Concat(PdfReadBack.Letters(pdf)[0].Select(letter => letter.Value)).Should().Be("one two three");
    }

    [Fact]
    public void A_run_without_the_word_break_gets_no_space()
    {
        Text(Paragraph(Run("one", 30, wordBreak: false), Run("two", 45, wordBreak: false))).Should().Be("Document\n  P \"onetwo\"\n");
    }

    [Theory]
    [InlineData("one ")]
    [InlineData("one\u00A0")]
    public void A_run_whose_text_ends_with_white_space_gets_no_second_space(string first)
    {
        var document = Paragraph(Run(first, 30, wordBreak: true), Run("two", 45, wordBreak: false));
        var letters = PdfReadBack.Letters(PdfRenderer.Render(document, Tagged).Value)[0];

        letters.Should().HaveCount(first.Length + 3, "no space is added after a run whose text ends with white space");
    }

    [Fact]
    public void A_font_without_a_space_glyph_writes_no_space()
    {
        TestFonts.RobotoSubset.GlyphFor(new Rune(' ')).HasValue.Should().BeFalse("the case needs a face without a space");
        var document = Paragraph(Run("I", 30, wordBreak: true, TestFonts.RobotoSubset), Run("I", 45, wordBreak: false, TestFonts.RobotoSubset));
        var pdf = PdfRenderer.Render(document, Tagged).Value;

        Text(document).Should().Be("Document\n  P \"II\"\n");
        PdfReadBack.Differences(document, pdf).Should().BeEmpty();
    }

    [Fact]
    public void The_space_extends_the_run_s_last_text_showing_operator()
    {
        var with = Content(Paragraph(Run("one", 30, wordBreak: true), Run("two", 45, wordBreak: false)));
        var without = Content(Paragraph(Run("one", 30, wordBreak: false), Run("two", 45, wordBreak: false)));

        Regex.Count(with, @" TJ\b").Should().Be(Regex.Count(without, @" TJ\b"), "the space is shown by the run's last TJ, not by one of its own");
        Regex.Count(with, @" Td\b").Should().Be(Regex.Count(without, @" Td\b"), "and the pen is not moved for it");
        with.Length.Should().BeGreaterThan(without.Length);
    }

    /// <summary>The page's content stream, decoded.</summary>
    private static string Content(PageDocument document)
    {
        var file = Encoding.Latin1.GetString(PdfRenderer.Render(document, Tagged).Value.AsSpan());
        var number = Regex.Match(file, @"/Contents (\d+) 0 R").Groups[1].Value;
        var match = Regex.Match(file, $@"\n{number} 0 obj\n(<<.*?>>)\nstream\n", RegexOptions.Singleline);
        var length = int.Parse(Regex.Match(match.Groups[1].Value, @"/Length (\d+)").Groups[1].Value, CultureInfo.InvariantCulture);
        var data = Encoding.Latin1.GetBytes(file.Substring(match.Index + match.Length, length));
        if (!match.Groups[1].Value.Contains("/FlateDecode", StringComparison.Ordinal))
        {
            return Encoding.Latin1.GetString(data);
        }

        using var zlib = new ZLibStream(new MemoryStream(data), CompressionMode.Decompress);
        using var decoded = new MemoryStream();
        zlib.CopyTo(decoded);
        return Encoding.Latin1.GetString(decoded.ToArray());
    }
}
