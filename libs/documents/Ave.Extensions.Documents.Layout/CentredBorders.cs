using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Ave.Extensions.Documents.Core;
using Ave.Extensions.Documents.DocumentModel;

namespace Ave.Extensions.Documents.Layout;

/// <summary>
/// THE RULE FOR A CENTRED BORDER (<see cref="BorderPlacement.CentredCutByContainer"/>), as report definitions are printed
/// (the reference's "Borders and fills": cases <c>border-solid</c>, <c>border-rect-edges</c>, <c>border-rect-edges-plain</c>,
/// <c>border-body-right</c>, <c>border-body-right-full</c>, <c>table-borders</c>, <c>table-borders-plain</c>). The border lies
/// centred on the box's edge and takes no room: the box is laid out without it (<see cref="WithoutBorder"/>), and the box
/// of its container (the placed box it is a child of, or for a table cell the table) draws it after the box's content, as
/// filled rectangles (<see cref="RuleFragment"/>):
/// <list type="bullet">
/// <item>a border of one visible side is one line along that edge, from corner to corner, centred on it, never cut (a
/// bottom border alone: <c>border-solid</c>, <c>table-borders</c>; not measured: a top, left or right side alone, and a
/// side alone on an edge of the container's box, the engine's choice);</item>
/// <item>four visible sides of one width and colour, none of them on an edge of the container's box: one rectangle, the
/// ring a line of that width centred on the edges covers;</item>
/// <item>else one line per visible side (not measured: two or three visible sides, or four of mixed widths or colours,
/// none of them cut, drawn as separate lines, the engine's choice): a side that lies on an edge of the container's box is
/// drawn half as wide, on the
/// inner half of the line it would be (0.5 pt wide, 0.25 pt inside the edge for a side of 1 pt); every other side is
/// centred on the box's edge; a line reaches past an uncut corner by an eighth of its own width (0.125 pt for 1 pt) and
/// stops at the centre of a cut side's line where it meets one (on the edge itself when that side is not drawn).</item>
/// </list>
/// A side lies on an edge when it is within <see cref="OnEdge"/> of the edge of the container's outer box: its border box,
/// so a container with padding or a border of its own inside its box never cuts a child's border (not measured: report
/// rectangles have neither; the engine's choice). The measured lines are all 1 pt wide; the rule for other widths (a half, a quarter and an eighth of the width) is the
/// engine's reading of the 1 pt numbers. The page model has no stroked lines: a line drawn with butt ends covers exactly
/// the rectangle between its ends that is as high as the line is wide, so a filled rectangle draws the same area in both
/// back-ends, and each side keeps its own colour.
/// </summary>
internal static class CentredBorders
{
    /// <summary>The box laid out without its centred border, which takes no room; the box itself for any other.</summary>
    /// <param name="box">The box.</param>
    /// <returns>The box to lay out.</returns>
    public static Box WithoutBorder(Box box) =>
        box.Style.BorderPlacement == BorderPlacement.CentredCutByContainer && box.Style.Border != Border.None
            ? box with { Style = box.Style with { Border = Border.None } }
            : box;

    /// <summary>
    /// What a table with centred cells needs, made once per table (a table that breaks over pages is laid out once per page
    /// and painted once per fragment): whether a cell is centred, the table laid out without those cells' borders, and per
    /// row the border each cell draws, so a cell is paired with its border by its row and its place in the row (two cells of
    /// one id, or one cell object used twice, keep their own). The memo holds the table weakly and is a pure function of it, so layout stays a function of its input;
    /// the work is one pass over the cells per table.
    /// </summary>
    private static readonly ConditionalWeakTable<Box, Prepared> Tables = new();

    /// <summary>The cells and cell fragments visited on this thread, for the tests of bounded work.</summary>
    [System.ThreadStatic]
    private static long _work;

    /// <summary>The work counted on this thread so far (<see cref="Tables"/>, <see cref="WithCellBorders"/>).</summary>
    internal static long Work => _work;

    /// <summary>Whether a table has a cell with a centred border placement: then its cells lose their borders for the
    /// layout, the table draws the cells' borders after all cells (<see cref="WithCellBorders"/>), and the painter draws its
    /// cells in tree order, each cell's background and content together.</summary>
    /// <param name="table">A box laid out by the tracks algorithm.</param>
    /// <returns>True when one of its cells is centred.</returns>
    public static bool HasCentredCells(Box table) => Tables.GetValue(table, Prepare).HasCentredCells;

    /// <summary>The table with every centred cell laid out without its border (<see cref="WithoutBorder"/>); the same object
    /// for every page of the table.</summary>
    /// <param name="table">The table.</param>
    /// <returns>A copy whose centred cells have no border; every other node is the same object.</returns>
    public static Box WithoutCellBorders(Box table) => Tables.GetValue(table, Prepare).LaidOut;

    private static Prepared Prepare(Box table)
    {
        var rows = new Dictionary<Box, List<(NodeId Id, Border? Border)>>(ReferenceEqualityComparer.Instance);
        var centred = false;
        Node Row(Node row)
        {
            if (row is not Box { Style.TableDisplay: TableDisplay.Row } cells)
            {
                return row;
            }

            var borders = new List<(NodeId, Border?)>(cells.Children.Count);
            ValueList<Node> children = [.. cells.Children.Select(cell =>
            {
                _work++;
                if (cell is not Box { Style.BorderPlacement: BorderPlacement.CentredCutByContainer } box)
                {
                    borders.Add((cell.Id, null));
                    return cell;
                }

                centred = true;
                borders.Add((box.Id, box.Style.Border == Border.None ? null : box.Style.Border));
                return WithoutBorder(box);
            })];
            var copy = cells with { Children = children };
            rows.Add(copy, borders);
            return copy;
        }

        var laidOut = table with
        {
            Children = [.. table.Children.Select(group => group is Box { Style.TableDisplay: TableDisplay.RowGroup or TableDisplay.HeaderGroup } groupBox
                ? groupBox with { Children = [.. groupBox.Children.Select(Row)] }
                : group)],
        };
        return centred ? new Prepared(true, laidOut, rows) : new Prepared(false, table, rows);
    }

    /// <summary>A table as <see cref="Prepare"/> made it: whether a cell is centred, the table to lay out (each of its rows
    /// a copy of its own, also a row object used twice), and per row copy its cells' ids and centred borders in the model's
    /// order.</summary>
    private sealed record Prepared(bool HasCentredCells, Box LaidOut, Dictionary<Box, List<(NodeId Id, Border? Border)>> Rows);

    /// <summary>
    /// The table's fragment with the centred borders of its cells after all its other children, each cut by the table's
    /// box (the fragment on this page), in tree order; the fragment names <paramref name="table"/> again. The work is one
    /// pass over this page's cells.
    /// </summary>
    /// <param name="fragment">The fragment of the table laid out without its cells' borders
    /// (<see cref="WithoutCellBorders"/>).</param>
    /// <param name="table">The table as the model has it.</param>
    /// <returns>The fragment.</returns>
    public static BoxFragment WithCellBorders(BoxFragment fragment, Box table)
    {
        var rowsOf = Tables.GetValue(table, Prepare).Rows;
        var container = new Rect(new Point(0, 0), fragment.Size);
        var rules = new List<PlacedFragment>();
        foreach (var group in fragment.Children)
        {
            if (group.Fragment is not BoxFragment { Box.Style.TableDisplay: TableDisplay.RowGroup or TableDisplay.HeaderGroup } rows)
            {
                continue;
            }

            foreach (var row in rows.Children)
            {
                if (row.Fragment is not BoxFragment { Box.Style.TableDisplay: TableDisplay.Row } cells || !rowsOf.TryGetValue(cells.Box, out var model))
                {
                    continue;
                }

                // A cell is paired with its model cell by its row and its place in the row: the cells of one id in the row,
                // left to right, are the row's cells of that id in the model's order (the layout lays each cell out as a
                // copy of its own, so neither the id alone nor the object names it).
                var seen = new Dictionary<NodeId, int>();
                foreach (var cell in cells.Children.OrderBy(cell => cell.Offset.X))
                {
                    _work++;
                    if (cell.Fragment is not BoxFragment box)
                    {
                        continue;
                    }

                    var occurrence = seen.TryGetValue(box.Box.Id, out var count) ? count : 0;
                    seen[box.Box.Id] = occurrence + 1;
                    var border = model.Where(entry => entry.Id == box.Box.Id).Skip(occurrence).Select(entry => entry.Border).FirstOrDefault();
                    if (border is { } lines)
                    {
                        rules.AddRange(Lines(lines, new Rect(group.Offset + row.Offset + cell.Offset, box.Size), container));
                    }
                }
            }
        }

        return new BoxFragment(table, fragment.Size, [.. fragment.Children, .. rules], fragment.Border, fragment.IsRepeated)
        {
            ContinuesBefore = fragment.ContinuesBefore,
            ContinuesAfter = fragment.ContinuesAfter,
        };
    }

    /// <summary>The lines of a centred border (THE RULE FOR A CENTRED BORDER), in the container's coordinates: top, left,
    /// bottom, right.</summary>
    /// <param name="border">The box's border.</param>
    /// <param name="box">The box's border box.</param>
    /// <param name="container">The box of the container that cuts it.</param>
    /// <returns>The filled rectangles; none for a border without a visible side.</returns>
    public static IEnumerable<PlacedFragment> Lines(Border border, Rect box, Rect container)
    {
        var (left, top) = (box.Origin.X, box.Origin.Y);
        var (right, bottom) = (left + box.Size.Width, top + box.Size.Height);
        BorderSide[] sides = [border.Top, border.Left, border.Bottom, border.Right];
        var visible = sides.Count(side => side.IsVisible);
        if (visible == 0)
        {
            return [];
        }

        double[] edges = [top, left, bottom, right];
        if (visible == 1)
        {
            var only = System.Array.FindIndex(sides, side => side.IsVisible);
            var side = sides[only];
            return [only % 2 == 0
                ? Line(side.Color, left, right, edges[only], side.Width.Points, horizontal: true)
                : Line(side.Color, top, bottom, edges[only], side.Width.Points, horizontal: false)];
        }

        var cut = new[]
        {
            Same(top, container.Origin.Y), Same(left, container.Origin.X),
            Same(bottom, container.Origin.Y + container.Size.Height), Same(right, container.Origin.X + container.Size.Width),
        };
        if (visible == 4 && !cut.Any(c => c) && sides.All(side => side.Width == border.Top.Width && side.Color == border.Top.Color))
        {
            var half = border.Top.Width.Points / 2;
            var color = border.Top.Color;
            return
            [
                Rule(color, left - half, top - half, right + half, top + half),
                Rule(color, left - half, bottom - half, right + half, bottom + half),
                Rule(color, left - half, top + half, left + half, bottom - half),
                Rule(color, right - half, top + half, right + half, bottom - half),
            ];
        }

        // Each side's line: its centre (inward by a quarter of its width where the container cuts it) and its width.
        double[] inward = [1, 1, -1, -1];
        var centre = new double[4];
        var width = new double[4];
        for (var i = 0; i < 4; i++)
        {
            var w = sides[i].IsVisible ? sides[i].Width.Points : 0;
            centre[i] = cut[i] ? edges[i] + (inward[i] * w / 4) : edges[i];
            width[i] = cut[i] ? w / 2 : w;
        }

        // Where a line ends at the side across it (index): on that side's line where it is cut, else an eighth of the
        // line's own width past the corner.
        double End(int across, double reach) => cut[across] ? centre[across] : edges[across] - (inward[across] * reach);

        var lines = new List<PlacedFragment>(4);
        for (var i = 0; i < 4; i++)
        {
            if (!sides[i].IsVisible)
            {
                continue;
            }

            var reach = sides[i].Width.Points / 8;
            lines.Add(i % 2 == 0
                ? Line(sides[i].Color, End(1, reach), End(3, reach), centre[i], width[i], horizontal: true)
                : Line(sides[i].Color, End(0, reach), End(2, reach), centre[i], width[i], horizontal: false));
        }

        return lines;
    }

    /// <summary>How far a side may lie from the container's edge and still lie on it: 0.0015 pt, the tolerance the
    /// reference's own check uses (<c>verify.py</c>, <c>EPSILON</c>), as a definition gives places in centimetres or inches
    /// with a few decimals, so a child's edge and its container's edge can differ by ten-thousandths of a point.</summary>
    internal const double OnEdge = 0.0015;

    private static bool Same(double a, double b) => System.Math.Abs(a - b) <= OnEdge;

    /// <summary>A line from <paramref name="from"/> to <paramref name="to"/> along its direction, centred on
    /// <paramref name="at"/> across it, <paramref name="width"/> wide.</summary>
    private static PlacedFragment Line(Color color, double from, double to, double at, double width, bool horizontal) =>
        horizontal
            ? Rule(color, from, at - (width / 2), to, at + (width / 2))
            : Rule(color, at - (width / 2), from, at + (width / 2), to);

    private static PlacedFragment Rule(Color color, double x0, double y0, double x1, double y1) =>
        new(new Point(x0, y0), new RuleFragment(color, new Size(System.Math.Max(0, x1 - x0), System.Math.Max(0, y1 - y0))));
}
