using System.Globalization;
using System.IO;
using Ave.Extensions.Documents.Core;
using Ave.Extensions.Documents.Rdl.Boxes;
using Ave.Extensions.Documents.Rdl;
using Ave.Extensions.Documents.Rdl.Model;

namespace UnitTests.Extensions.Documents.Rdl;

/// <summary>The drawing order of the items of one container (<see cref="RdlBoxTranslation.DrawingOrder"/>, the
/// reference's "Drawing order"): two introspective sorts, by top and left, then by <c>ZIndex</c>.</summary>
public class DrawingOrderTests
{
    /// <summary>Up to 16 items the two sorts give the order by <c>ZIndex</c>, top, left and definition: both sort by
    /// insertion, which keeps the order of equal keys.</summary>
    [Fact]
    public void Up_to_sixteen_items_are_drawn_by_zindex_top_left_and_definition()
    {
        var random = new Random(16);
        for (var attempt = 0; attempt < 200; attempt++)
        {
            var count = random.Next(1, 17);
            var frames = Enumerable.Range(0, count).Select(index => Frame(random.Next(4), random.Next(4), random.Next(3) == 0 ? null : random.Next(3))).ToList();
            var expected = Enumerable.Range(0, count).OrderBy(index => frames[index].ZIndex ?? 0).ThenBy(index => frames[index].Top!.Length.Points)
                .ThenBy(index => frames[index].Left!.Length.Points).ThenBy(index => index);
            RdlBoxTranslation.DrawingOrder(frames).Should().Equal(expected);
        }
    }

    /// <summary>The README's 17 boxes at lefts 0 to 16 at one top, without <c>ZIndex</c>: drawn in the order of their lefts
    /// 0, 14, 13, 12, 11, 10, 9, 15, 8, 6, 5, 4, 3, 2, 1, 7, 16, whatever their order in the definition
    /// (<c>order-many-17-left</c>, <c>-left-reverse</c>).</summary>
    [Fact]
    public void Seventeen_boxes_at_lefts_one_apart_are_drawn_as_the_reference_draws_them()
    {
        int[] lefts = [0, 14, 13, 12, 11, 10, 9, 15, 8, 6, 5, 4, 3, 2, 1, 7, 16];
        foreach (var definition in new[] { Enumerable.Range(0, 17).ToArray(), Enumerable.Range(0, 17).Reverse().ToArray() })
        {
            var frames = definition.Select(left => Frame(0, left, null)).ToList();
            RdlBoxTranslation.DrawingOrder(frames).Select(index => definition[index]).Should().Equal(lefts);
        }
    }

    /// <summary>Seventeen boxes at one place stay in definition order: both sorts leave them so.</summary>
    [Fact]
    public void Seventeen_boxes_at_one_place_are_drawn_in_definition_order() =>
        RdlBoxTranslation.DrawingOrder([.. Enumerable.Range(0, 17).Select(_ => Frame(5, 5, null))]).Should().Equal(Enumerable.Range(0, 17));

    /// <summary>The engine's sort (<see cref="IntrospectiveSort"/>) leaves equal keys in the order the runtime's
    /// <see cref="Array.Sort{T}(T[], Comparison{T})"/> leaves them, for many sizes and ties, for sorted, reversed and
    /// equal keys, and past the depth limit (a sequence that drives the partition into its heap sort); a runtime that
    /// sorts otherwise fails this test, where an application on it keeps the engine's order.</summary>
    [Fact]
    public void The_engine_s_sort_leaves_ties_as_the_runtime_s_array_sort_does()
    {
        var random = new Random(17);
        foreach (var count in new[] { 2, 3, 16, 17, 18, 31, 40, 64, 200, 500, 2000 })
        {
            for (var attempt = 0; attempt < 20; attempt++)
            {
                var spread = 1 + random.Next(count);
                var keys = Enumerable.Range(0, count).Select(_ => random.Next(spread)).ToArray();
                SameAsRuntime(keys, $"{count} items, spread {spread}, attempt {attempt}");
            }

            SameAsRuntime([.. Enumerable.Range(0, count)], $"{count} sorted");
            SameAsRuntime([.. Enumerable.Range(0, count).Reverse()], $"{count} reversed");
            SameAsRuntime([.. Enumerable.Repeat(1, count)], $"{count} equal");
            SameAsRuntime([.. Enumerable.Range(0, count).Select(index => index % 3)], $"{count} in turn");
        }

        IntrospectiveSort.HeapSorts = 0;
        SameAsRuntime(Adversary(2000), "an adversary of 2,000 items with ties in pairs");
        IntrospectiveSort.HeapSorts.Should().BeGreaterThan(0, "the adversary drives the sort past its depth limit");
    }

    /// <summary>On the drawing-order cases of the reference (<c>order-many-*</c>), the engine's two sorts leave the items in
    /// the order the runtime's two sorts leave them.</summary>
    [Fact]
    public void On_the_order_cases_the_engine_s_sorts_give_the_runtime_s_order()
    {
        var cases = Directory.GetFiles(ReferenceCaseTests.CasesFolder, "order-many-*.rdlc");
        cases.Should().HaveCountGreaterThan(30);
        foreach (var path in cases)
        {
            var report = RdlReport.Parse(File.ReadAllBytes(path), Path.GetFileName(path)).Value;
            var containers = new List<IReadOnlyList<RdlItemFrame>>();
            containers.Add([.. report.Body.ReportItems.Select(item => item.Frame)]);
            containers.AddRange(report.Body.ReportItems.OfType<RdlRectangle>().Select(rectangle => (IReadOnlyList<RdlItemFrame>)[.. rectangle.ReportItems.Select(item => item.Frame)]));
            foreach (var frames in containers)
            {
                var order = Enumerable.Range(0, frames.Count).ToArray();
                static double Top(RdlItemFrame frame) => frame.Top?.Length.Points ?? 0;
                static double Left(RdlItemFrame frame) => frame.Left?.Length.Points ?? 0;
                Array.Sort(order, (a, b) => Top(frames[a]) != Top(frames[b]) ? Top(frames[a]).CompareTo(Top(frames[b])) : Left(frames[a]).CompareTo(Left(frames[b])));
                Array.Sort(order, (a, b) => (frames[a].ZIndex ?? 0).CompareTo(frames[b].ZIndex ?? 0));
                RdlBoxTranslation.DrawingOrder(frames).Should().Equal(order, Path.GetFileName(path));
            }
        }
    }

    /// <summary>Indexes sorted by their keys, by the engine's sort and by the runtime's, give the same sequence.</summary>
    private static void SameAsRuntime(int[] keys, string because)
    {
        var (engine, runtime) = (Enumerable.Range(0, keys.Length).ToArray(), Enumerable.Range(0, keys.Length).ToArray());
        IntrospectiveSort.Sort(engine, (a, b) => keys[a].CompareTo(keys[b]));
        Array.Sort(runtime, (a, b) => keys[a].CompareTo(keys[b]));
        engine.Should().Equal(runtime, because);
    }

    /// <summary>McIlroy's adversary for quicksort ("A killer adversary for quicksort", 1999), run against the engine's sort,
    /// then halved so that keys tie in pairs: an input that sends the partitions down to the depth limit.</summary>
    private static int[] Adversary(int count)
    {
        var gas = count;
        var values = Enumerable.Repeat(gas, count).ToArray();
        var (solid, candidate) = (0, 0);
        var indexes = Enumerable.Range(0, count).ToArray();
        IntrospectiveSort.Sort(indexes, (x, y) =>
        {
            if (values[x] == gas && values[y] == gas)
            {
                values[x == candidate ? x : y] = solid++;
            }

            if (values[x] == gas)
            {
                candidate = x;
            }
            else if (values[y] == gas)
            {
                candidate = y;
            }

            return values[x].CompareTo(values[y]);
        });
        return [.. values.Select(value => (value == gas ? solid++ : value) / 2)];
    }

    private static RdlItemFrame Frame(double top, double left, int? zIndex)
    {
        var position = new TextPosition(1, 1);
        return new RdlItemFrame("I", position, new RdlSize(top.ToString(CultureInfo.InvariantCulture) + "pt", Length.FromPoints(top), position), new RdlSize(left.ToString(CultureInfo.InvariantCulture) + "pt", Length.FromPoints(left), position),
            new RdlSize("20pt", Length.FromPoints(20), position), new RdlSize("40pt", Length.FromPoints(40), position), zIndex, null, null, null);
    }
}
