using System.Collections.Generic;
using System.Linq;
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
/// <item>a border of one visible side is one line along that edge, from corner to corner, centred on it (a bottom border
/// alone: <c>border-solid</c>, <c>table-borders</c>);</item>
/// <item>four visible sides of one width and colour, none of them on an edge of the container's box: one rectangle, the
/// ring a line of that width centred on the edges covers;</item>
/// <item>else one line per visible side: a side that lies on an edge of the container's box is drawn half as wide, on the
/// inner half of the line it would be (0.5 pt wide, 0.25 pt inside the edge for a side of 1 pt); every other side is
/// centred on the box's edge; a line reaches past an uncut corner by an eighth of its own width (0.125 pt for 1 pt) and
/// stops at the centre of a cut side's line where it meets one (on the edge itself when that side is not drawn).</item>
/// </list>
/// The measured lines are all 1 pt wide; the rule for other widths (a half, a quarter and an eighth of the width) is the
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

    /// <summary>Whether a table has a cell with a centred border placement: then its cells lose their borders for the
    /// layout, the table draws the cells' borders after all cells (<see cref="WithCellBorders"/>), and the painter draws its
    /// cells in tree order, each cell's background and content together.</summary>
    /// <param name="table">A box laid out by the tracks algorithm.</param>
    /// <returns>True when one of its cells is centred.</returns>
    public static bool HasCentredCells(Box table) =>
        Cells(table).Any(cell => cell.Style.BorderPlacement == BorderPlacement.CentredCutByContainer);

    /// <summary>The table with every centred cell laid out without its border (<see cref="WithoutBorder"/>).</summary>
    /// <param name="table">The table.</param>
    /// <returns>A copy whose centred cells have no border; every other node is the same object.</returns>
    public static Box WithoutCellBorders(Box table) =>
        table with
        {
            Children = [.. table.Children.Select(group => group is Box { Style.TableDisplay: TableDisplay.RowGroup or TableDisplay.HeaderGroup } rows
                ? rows with
                {
                    Children = [.. rows.Children.Select(row => row is Box { Style.TableDisplay: TableDisplay.Row } cells
                        ? cells with { Children = [.. cells.Children.Select(cell => cell is Box box ? WithoutBorder(box) : cell)] }
                        : row)],
                }
                : group)],
        };

    /// <summary>
    /// The table's fragment with the centred borders of its cells after all its other children, each cut by the table's
    /// box (the fragment on this page), in tree order; the fragment names <paramref name="table"/> again.
    /// </summary>
    /// <param name="fragment">The fragment of the table laid out without its cells' borders.</param>
    /// <param name="table">The table as the model has it.</param>
    /// <returns>The fragment.</returns>
    public static BoxFragment WithCellBorders(BoxFragment fragment, Box table)
    {
        var borders = Cells(table)
            .Where(cell => cell.Style.BorderPlacement == BorderPlacement.CentredCutByContainer && cell.Style.Border != Border.None)
            .ToDictionary(cell => cell.Id, cell => cell.Style.Border);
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
                if (row.Fragment is not BoxFragment { Box.Style.TableDisplay: TableDisplay.Row } cells)
                {
                    continue;
                }

                foreach (var cell in cells.Children)
                {
                    if (cell.Fragment is BoxFragment box && borders.TryGetValue(box.Box.Id, out var border))
                    {
                        rules.AddRange(Lines(border, new Rect(group.Offset + row.Offset + cell.Offset, box.Size), container));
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

    private static bool Same(double a, double b) => System.Math.Abs(a - b) <= Fitting.TolerancePoints;

    /// <summary>A line from <paramref name="from"/> to <paramref name="to"/> along its direction, centred on
    /// <paramref name="at"/> across it, <paramref name="width"/> wide.</summary>
    private static PlacedFragment Line(Color color, double from, double to, double at, double width, bool horizontal) =>
        horizontal
            ? Rule(color, from, at - (width / 2), to, at + (width / 2))
            : Rule(color, at - (width / 2), from, at + (width / 2), to);

    private static PlacedFragment Rule(Color color, double x0, double y0, double x1, double y1) =>
        new(new Point(x0, y0), new RuleFragment(color, new Size(System.Math.Max(0, x1 - x0), System.Math.Max(0, y1 - y0))));

    /// <summary>The cells of a table: the children of its rows, in tree order.</summary>
    private static IEnumerable<Box> Cells(Box table) =>
        table.Children.OfType<Box>()
            .Where(group => group.Style.TableDisplay is TableDisplay.RowGroup or TableDisplay.HeaderGroup)
            .SelectMany(group => group.Children.OfType<Box>().Where(row => row.Style.TableDisplay == TableDisplay.Row))
            .SelectMany(row => row.Children.OfType<Box>());
}
