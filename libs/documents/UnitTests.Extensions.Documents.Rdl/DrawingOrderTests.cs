using Ave.Extensions.Documents.Core;
using Ave.Extensions.Documents.Rdl.Boxes;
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
        for (var round = 0; round < 200; round++)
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

    /// <summary>.NET's own array sort, which the translation calls, gives the order of the introspective sort as the
    /// reference's <c>verify.py</c> writes it out (insertion up to 16, a partition on the median of three past it), for
    /// many sizes and ties; this test fails when a later .NET sorts otherwise.</summary>
    [Fact]
    public void The_order_is_that_of_the_introspective_sort_written_out()
    {
        var random = new Random(17);
        foreach (var count in new[] { 17, 18, 31, 40, 64, 200, 500 })
        {
            for (var round = 0; round < 20; round++)
            {
                var spread = 1 + random.Next(count);
                var frames = Enumerable.Range(0, count).Select(index => Frame(random.Next(spread), random.Next(spread), random.Next(4) == 0 ? random.Next(3) : null)).ToList();
                var byPlace = Introspective([.. Enumerable.Range(0, count)], (a, b) =>
                {
                    var top = frames[a].Top!.Length.Points.CompareTo(frames[b].Top!.Length.Points);
                    return top != 0 ? top : frames[a].Left!.Length.Points.CompareTo(frames[b].Left!.Length.Points);
                });
                var expected = Introspective(byPlace, (a, b) => (frames[a].ZIndex ?? 0).CompareTo(frames[b].ZIndex ?? 0));
                RdlBoxTranslation.DrawingOrder(frames).Should().Equal(expected, $"{count} items, round {round}");
            }
        }
    }

    private static RdlItemFrame Frame(double top, double left, int? zIndex)
    {
        var position = new TextPosition(1, 1);
        return new RdlItemFrame("I", position, new RdlSize($"{top}pt", Length.FromPoints(top), position), new RdlSize($"{left}pt", Length.FromPoints(left), position),
            new RdlSize("20pt", Length.FromPoints(20), position), new RdlSize("40pt", Length.FromPoints(40), position), zIndex, null, null, null);
    }

    /// <summary>The introspective sort as the reference's <c>verify.py</c> holds it (<c>introspective_sort</c>), without its heap
    /// sort past a depth of 2 log2(n), which these items never reach.</summary>
    private static int[] Introspective(int[] items, Comparison<int> compare)
    {
        var keys = (int[])items.Clone();
        void SwapIfGreater(int a, int b)
        {
            if (a != b && compare(keys[a], keys[b]) > 0)
            {
                (keys[a], keys[b]) = (keys[b], keys[a]);
            }
        }

        void Insertion(int lo, int hi)
        {
            for (var i = lo; i < hi; i++)
            {
                var (j, t) = (i, keys[i + 1]);
                while (j >= lo && compare(t, keys[j]) < 0)
                {
                    keys[j + 1] = keys[j];
                    j--;
                }

                keys[j + 1] = t;
            }
        }

        int Partition(int lo, int hi)
        {
            var middle = lo + ((hi - lo) >> 1);
            SwapIfGreater(lo, middle);
            SwapIfGreater(lo, hi);
            SwapIfGreater(middle, hi);
            var pivot = keys[middle];
            (keys[middle], keys[hi - 1]) = (keys[hi - 1], keys[middle]);
            var (left, right) = (lo, hi - 1);
            while (left < right)
            {
                while (compare(keys[++left], pivot) < 0)
                {
                }

                while (compare(pivot, keys[--right]) < 0)
                {
                }

                if (left >= right)
                {
                    break;
                }

                (keys[left], keys[right]) = (keys[right], keys[left]);
            }

            (keys[left], keys[hi - 1]) = (keys[hi - 1], keys[left]);
            return left;
        }

        void Sort(int lo, int hi)
        {
            while (hi > lo)
            {
                var size = hi - lo + 1;
                if (size <= 16)
                {
                    if (size == 2)
                    {
                        SwapIfGreater(lo, hi);
                    }
                    else if (size == 3)
                    {
                        SwapIfGreater(lo, hi - 1);
                        SwapIfGreater(lo, hi);
                        SwapIfGreater(hi - 1, hi);
                    }
                    else if (size > 3)
                    {
                        Insertion(lo, hi);
                    }

                    return;
                }

                var p = Partition(lo, hi);
                Sort(p + 1, hi);
                hi = p - 1;
            }
        }

        if (keys.Length >= 2)
        {
            Sort(0, keys.Length - 1);
        }

        return keys;
    }
}
