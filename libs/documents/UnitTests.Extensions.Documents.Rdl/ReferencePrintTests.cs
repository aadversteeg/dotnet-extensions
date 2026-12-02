using System.IO;
using Ave.Extensions.Documents;
using Ave.Extensions.Documents.Core;
using Ave.Extensions.Documents.Fonts;
using Ave.Extensions.Documents.PageModel;
using Ave.Extensions.Documents.Rdl;
using Ave.Extensions.Documents.TestSupport;

namespace UnitTests.Extensions.Documents.Rdl;

/// <summary>The comparison of the case test (<see cref="ReferencePrint"/>) on measured files written for each test: it
/// finds what it must find.</summary>
public sealed class ReferencePrintTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "rdl-print-" + Guid.NewGuid().ToString("N"));

    public ReferencePrintTests() => Directory.CreateDirectory(_folder);

    public void Dispose() => Directory.Delete(_folder, true);

    private static readonly Color Green = new(0, 0x80, 0);

    private ReferencePrint Print(string shapes, string order = "")
    {
        File.WriteAllText(Path.Combine(_folder, "c.pages.txt"), "pdf 1.3\npages 1\npage 1 100.000 100.000\n");
        File.WriteAllText(Path.Combine(_folder, "c.shapes.txt"), shapes);
        if (order.Length > 0)
        {
            File.WriteAllText(Path.Combine(_folder, "c.order.txt"), order);
        }

        return ReferencePrint.Read(_folder, "c");
    }

    private static PageDocument Pages(params DrawItem[] items) => new(new DocumentMetadata(null, null), [new Page(new Size(100, 100), [.. items])]);

    private static FillRectangle Fill(double left, double top, double right, double bottom) => new(new Rect(new Point(left, top), new Size(right - left, bottom - top)), Green);

    /// <summary>A ring of four fills: top, right, bottom, left, each <paramref name="width"/> wide, outside 10,10–50,30.</summary>
    private static DrawItem[] Ring(double width) =>
    [
        Fill(10, 10, 50, 10 + width), Fill(50 - width, 10 + width, 50, 30 - width), Fill(10, 30 - width, 50, 30), Fill(10, 10 + width, 10 + width, 30 - width),
    ];

    [Fact]
    public void A_stroked_rectangle_equals_a_ring_of_its_width_and_no_other()
    {
        var print = Print("stroke 1 10.500 10.500 49.500 29.500 #008000 1.000\n");
        print.Compare(Pages(Ring(1))).Should().BeEmpty();
        print.Compare(Pages(Ring(2))).Should().ContainSingle().Which.What.Should().Contain("shape 1");
    }

    [Fact]
    public void A_stroked_line_is_the_rectangle_it_covers()
    {
        Print("stroke 1 10.000 20.250 50.000 20.250 #008000 0.500\n").Compare(Pages(Fill(10, 20, 50, 20.5))).Should().BeEmpty();
    }

    [Fact]
    public void A_shape_the_engine_draws_more_is_a_difference()
    {
        Print("fill 1 10.000 10.000 50.000 30.000 #008000\n").Compare(Pages(Fill(10, 10, 50, 30), Fill(60, 10, 70, 30)))
            .Should().ContainSingle().Which.What.Should().Contain("not in the print");
    }

    [Fact]
    public void Another_drawing_order_of_two_overlapping_fills_is_a_difference()
    {
        var print = Print("fill 1 10.000 10.000 50.000 30.000 #008000\nfill 1 40.000 10.000 70.000 30.000 #008000\n", "1 shape 2\n1 shape 1\n");
        print.Compare(Pages(Fill(40, 10, 70, 30), Fill(10, 10, 50, 30))).Should().BeEmpty();
        print.Compare(Pages(Fill(10, 10, 50, 30), Fill(40, 10, 70, 30))).Should().ContainSingle().Which.What.Should().StartWith("order");
    }

    /// <summary>A text line's area for the order is the box of its words: a text whose word reaches over a fill (the print
    /// draws the fill first) drawn before the fill is a difference, though its start and its length in characters lie
    /// left of the fill.</summary>
    [Fact]
    public void A_text_drawn_before_a_fill_its_words_overlap_is_another_order()
    {
        File.WriteAllText(Path.Combine(_folder, "c.lines.txt"), "1 10.000 50.000 Lato 9.999 Wide\n");
        File.WriteAllText(Path.Combine(_folder, "c.words.txt"), "1 10.000 40.000 60.000 53.000 Wide\n");
        var print = Print("fill 1 40.000 40.000 70.000 55.000 #008000\n", "1 shape 1\n1 text 1\n");
        var glyphs = Ave.Extensions.Documents.Typesetting.Shaper.Shape("Wide", TestFonts.Regular, 10).Value;
        var text = new GlyphRun(TestFonts.Regular, 10, Color.Black, new Point(10, 50), [.. glyphs.Select((glyph, index) => new PositionedGlyph(glyph.Glyph, index * 5.0, glyph.Text))]);
        print.Compare(Pages(Fill(40, 40, 70, 55), text)).Should().BeEmpty();
        print.Compare(Pages(text, Fill(40, 40, 70, 55))).Should().ContainSingle().Which.What.Should().StartWith("order");
    }

    /// <summary>The order of two things that do not overlap does not show on a page: two disjoint fills, and two that only
    /// touch at an edge, drawn in either order are equal.</summary>
    [Theory]
    [InlineData(60)]
    [InlineData(50)]
    [InlineData(49.995)]
    public void The_drawing_order_of_two_fills_that_do_not_overlap_is_no_difference(double left)
    {
        var print = Print(FormattableString.Invariant($"fill 1 10.000 10.000 50.000 30.000 #008000\nfill 1 {left:0.000} 10.000 70.000 30.000 #008000\n"), "1 shape 2\n1 shape 1\n");
        print.Compare(Pages(Fill(10, 10, 50, 30), Fill(left, 10, 70, 30))).Should().BeEmpty();
        print.Compare(Pages(Fill(left, 10, 70, 30), Fill(10, 10, 50, 30))).Should().BeEmpty();
    }

    private static PageDocument Rendered(string name)
    {
        var (reportFile, data, _) = ReferenceData.Read(name);
        var report = RdlReport.Parse(File.ReadAllText(Path.Combine(ReferenceCaseTests.CasesFolder, reportFile)), reportFile).Value;
        return RdlRendering.ToPages(report, data, new RdlRenderOptions { Fonts = new FontSet([TestFonts.Regular, TestFonts.Bold, TestFonts.Italic]) }).Value.Output;
    }

    private static PageDocument Changed(PageDocument document, Func<List<DrawItem>, List<DrawItem>> change) =>
        document with { Pages = [document.Pages[0] with { Items = [.. change([.. document.Pages[0].Items])] }, .. document.Pages.Skip(1)] };

    private static int Nth<T>(List<DrawItem> items, int n) => items.Select((item, index) => (item, index)).Where(pair => pair.item is T).Skip(n).First().index;

    /// <summary>Wrong pages made from the engine's own page of an open or an equal case: each changes what the case is held
    /// to, so the case test would fail (a box moved 5 pt or 0.5 pt; an image without its padding; two fills in the other
    /// order; a text line 0.02 pt sideways, or in another face and size; a clip of a box's text left out).</summary>
    [Theory]
    [InlineData("layout-push-gap-37", "move a fill by 5 pt")]
    [InlineData("layout-push-gap-37", "move a fill by 0.5 pt")]
    [InlineData("layout-push-gap-37", "move the differing fill 3 pt sideways")]
    [InlineData("layout-push-gap-37", "widen the differing fill by 2 pt")]
    [InlineData("layout-push-gap-37", "move the differing text line 0.02 pt sideways")]
    [InlineData("image-sizing", "move the differing fill 3 pt sideways")]
    [InlineData("image-sizing", "draw an image without its padding")]
    [InlineData("overlap-order", "swap two fills")]
    [InlineData("fill-colours", "draw a text line bold at 13 pt")]
    [InlineData("border-body", "draw a text line italic")]
    [InlineData("border-body", "draw a text line at 10.5 pt")]
    [InlineData("layout-push-no-grow", "remove a clip")]
    [InlineData("t1-width-14", "remove a clip")]
    [InlineData("table-grow", "remove a clip")]
    public void A_wrong_page_changes_what_a_case_is_held_to(string name, string change)
    {
        var page = Rendered(name);
        var wrong = Changed(page, items =>
        {
            switch (change)
            {
                case "move a fill by 5 pt" or "move a fill by 0.5 pt":
                {
                    var at = Nth<FillRectangle>(items, 1);
                    var fill = (FillRectangle)items[at];
                    items[at] = fill with { Area = new Rect(new Point(fill.Area.Origin.X, fill.Area.Origin.Y + (change.Contains("0.5", StringComparison.Ordinal) ? 0.5 : 5)), fill.Area.Size) };
                    break;
                }

                case "move the differing fill 3 pt sideways" or "widen the differing fill by 2 pt":
                {
                    // #e0e060: a box that already differs (moved by the growth above it, a text rule).
                    var at = items.FindIndex(item => item is FillRectangle { Color: { Red: 0xe0, Green: 0xe0, Blue: 0x60 } });
                    var fill = (FillRectangle)items[at];
                    items[at] = change.StartsWith("move", StringComparison.Ordinal)
                        ? fill with { Area = new Rect(new Point(fill.Area.Origin.X + 3, fill.Area.Origin.Y), fill.Area.Size) }
                        : fill with { Area = new Rect(fill.Area.Origin, new Size(fill.Area.Size.Width + 2, fill.Area.Size.Height)) };
                    break;
                }

                case "move the differing text line 0.02 pt sideways":
                {
                    var at = Nth<GlyphRun>(items, 0);
                    var run = (GlyphRun)items[at];
                    items[at] = run with { Origin = new Point(run.Origin.X + 0.02, run.Origin.Y) };
                    break;
                }

                case "draw an image without its padding":
                {
                    var at = items.FindIndex(item => item is DrawImage image && image.Area.Origin.X == 25);
                    var image = (DrawImage)items[at];
                    items[at] = image with { Area = new Rect(new Point(20, image.Area.Origin.Y - 5), new Size(image.Area.Size.Width + 10, image.Area.Size.Height + 10)) };
                    break;
                }

                case "remove a clip":
                {
                    // The first clip inside the body's clip (the page's first) and its end, which is the first clip end
                    // after it (clips of text hold no clip).
                    var start = items.FindIndex(items.FindIndex(item => item is ClipStart) + 1, item => item is ClipStart);
                    var end = items.FindIndex(start, item => item is ClipEnd);
                    items.RemoveAt(end);
                    items.RemoveAt(start);
                    break;
                }

                case "swap two fills":
                {
                    var (a, b) = (Nth<FillRectangle>(items, 1), Nth<FillRectangle>(items, 2));
                    (items[a], items[b]) = (items[b], items[a]);
                    break;
                }

                default:
                {
                    var at = Nth<GlyphRun>(items, 0);
                    var run = (GlyphRun)items[at];
                    items[at] = change.Contains("bold", StringComparison.Ordinal) ? run with { Font = TestFonts.Bold, FontSize = 13 }
                        : change.Contains("italic", StringComparison.Ordinal) ? run with { Font = TestFonts.Italic } : run with { FontSize = 10.5 };
                    break;
                }
            }

            return items;
        });
        var print = ReferencePrint.Read(ReferenceData.MeasuredFolder, name);
        var expected = RenderingCaseTests.Table()[name];
        if (expected.State == "equal")
        {
            // An equal case is held to having no difference: a wrong page has one.
            print.Compare(page).Should().BeEmpty("{0} is equal in the table", name);
            print.Compare(wrong).Should().NotBeEmpty("a wrong page ({0}) makes {1} differ", change, name);
            return;
        }

        RenderingCaseTests.Held(print.Compare(page)).Should().Be(expected.Largest, "the page as the engine draws it is what the table holds");
        RenderingCaseTests.Held(print.Compare(wrong)).Should().NotBe(expected.Largest, "a wrong page ({0}) changes what {1} is held to", change, name);
    }
}
