using System.IO;
using Ave.Extensions.Documents.Core;
using Ave.Extensions.Documents.PageModel;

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
    public void Another_drawing_order_is_a_difference()
    {
        var print = Print("fill 1 10.000 10.000 50.000 30.000 #008000\nfill 1 60.000 10.000 70.000 30.000 #008000\n", "1 shape 2\n1 shape 1\n");
        print.Compare(Pages(Fill(60, 10, 70, 30), Fill(10, 10, 50, 30))).Should().BeEmpty();
        print.Compare(Pages(Fill(10, 10, 50, 30), Fill(60, 10, 70, 30))).Should().ContainSingle().Which.What.Should().StartWith("order");
    }
}
