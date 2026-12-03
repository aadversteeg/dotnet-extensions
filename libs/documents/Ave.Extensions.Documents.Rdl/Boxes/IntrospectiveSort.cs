using System;

namespace Ave.Extensions.Documents.Rdl.Boxes;

/// <summary>
/// The introspective sort of .NET's array sort as the runtime has it today (<c>ArraySortHelper</c>), written out, so the
/// drawing order of a report (<see cref="RdlBoxTranslation.DrawingOrder"/>) does not depend on the runtime an application
/// runs the library on: the sort keeps no order among equal keys past 16 items, and the reference's order of more than 16
/// tied items is the order this algorithm leaves. Insertion sort for 16 items or fewer (2 and 3 by swaps), else a
/// partition on the median of the first, middle and last item, the part after the pivot sorted the same way and the part
/// before it in the loop; past a depth of 2 × (⌊log2 n⌋ + 1) partitions a heap sort. A test compares it with the
/// runtime's <see cref="Array.Sort{T}(T[], Comparison{T})"/>, so a runtime that sorts otherwise shows as a failing test.
/// </summary>
internal static class IntrospectiveSort
{
    private const int InsertionThreshold = 16;

    /// <summary>The heap sorts begun on this thread, for the tests.</summary>
    [ThreadStatic]
    internal static long HeapSorts;

    /// <summary>Sorts <paramref name="keys"/> in place by <paramref name="compare"/>.</summary>
    /// <typeparam name="T">The type of the keys.</typeparam>
    /// <param name="keys">The keys.</param>
    /// <param name="compare">The comparison.</param>
    internal static void Sort<T>(T[] keys, Comparison<T> compare)
    {
        if (keys.Length > 1)
        {
            Sort(keys, 0, keys.Length, 2 * (Log2(keys.Length) + 1), compare);
        }
    }

    private static int Log2(int value)
    {
        var log = 0;
        while ((value >>= 1) > 0)
        {
            log++;
        }

        return log;
    }

    /// <summary>Sorts the <paramref name="count"/> keys from <paramref name="start"/>.</summary>
    private static void Sort<T>(T[] keys, int start, int count, int depth, Comparison<T> compare)
    {
        while (count > 1)
        {
            if (count <= InsertionThreshold)
            {
                if (count == 2)
                {
                    SwapIfGreater(keys, start, start + 1, compare);
                }
                else if (count == 3)
                {
                    SwapIfGreater(keys, start, start + 1, compare);
                    SwapIfGreater(keys, start, start + 2, compare);
                    SwapIfGreater(keys, start + 1, start + 2, compare);
                }
                else
                {
                    Insertion(keys, start, count, compare);
                }

                return;
            }

            if (depth == 0)
            {
                HeapSorts++;
                Heap(keys, start, count, compare);
                return;
            }

            depth--;
            var pivot = Partition(keys, start, count, compare);
            Sort(keys, start + pivot + 1, count - pivot - 1, depth, compare);
            count = pivot;
        }
    }

    private static void SwapIfGreater<T>(T[] keys, int i, int j, Comparison<T> compare)
    {
        if (compare(keys[i], keys[j]) > 0)
        {
            (keys[i], keys[j]) = (keys[j], keys[i]);
        }
    }

    private static void Insertion<T>(T[] keys, int start, int count, Comparison<T> compare)
    {
        for (var i = start; i < start + count - 1; i++)
        {
            var key = keys[i + 1];
            var j = i;
            while (j >= start && compare(key, keys[j]) < 0)
            {
                keys[j + 1] = keys[j];
                j--;
            }

            keys[j + 1] = key;
        }
    }

    /// <summary>The partition on the median of three; returns the pivot's place from <paramref name="start"/>.</summary>
    private static int Partition<T>(T[] keys, int start, int count, Comparison<T> compare)
    {
        var hi = start + count - 1;
        var middle = start + ((count - 1) >> 1);
        SwapIfGreater(keys, start, middle, compare);
        SwapIfGreater(keys, start, hi, compare);
        SwapIfGreater(keys, middle, hi, compare);
        var pivot = keys[middle];
        (keys[middle], keys[hi - 1]) = (keys[hi - 1], keys[middle]);
        var (left, right) = (start, hi - 1);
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

        if (left != hi - 1)
        {
            (keys[left], keys[hi - 1]) = (keys[hi - 1], keys[left]);
        }

        return left - start;
    }

    private static void Heap<T>(T[] keys, int start, int count, Comparison<T> compare)
    {
        for (var i = count >> 1; i >= 1; i--)
        {
            Down(keys, start, i, count, compare);
        }

        for (var i = count; i > 1; i--)
        {
            (keys[start], keys[start + i - 1]) = (keys[start + i - 1], keys[start]);
            Down(keys, start, 1, i - 1, compare);
        }
    }

    private static void Down<T>(T[] keys, int start, int i, int count, Comparison<T> compare)
    {
        var key = keys[start + i - 1];
        while (i <= count >> 1)
        {
            var child = 2 * i;
            if (child < count && compare(keys[start + child - 1], keys[start + child]) < 0)
            {
                child++;
            }

            if (!(compare(key, keys[start + child - 1]) < 0))
            {
                break;
            }

            keys[start + i - 1] = keys[start + child - 1];
            i = child;
        }

        keys[start + i - 1] = key;
    }
}
