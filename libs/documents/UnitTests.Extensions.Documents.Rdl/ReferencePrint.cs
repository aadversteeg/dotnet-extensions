using System.Globalization;
using System.IO;
using Ave.Extensions.Documents.Core;
using Ave.Extensions.Documents.PageModel;

namespace UnitTests.Extensions.Documents.Rdl;

/// <summary>
/// What ReportViewer printed for a case, read from its measured files (tools/reference/reportviewer/README.md, "What the
/// measured files hold"), and the comparison of the engine's page model with it. Every fill and every stroke is compared
/// as the rectangle it covers (a stroked line as its path widened by half its width across it, its ends butt; a stroked
/// rectangle as its path widened by half its width on every side), as the engine fills rectangles where the reference strokes
/// lines. Every text line by its text, its start and its baseline: the texts the PDF draws on one baseline are joined
/// from left to right on each side (the reference draws a line as one text in most cases, not always). Clips where the
/// engine draws one, images by place and size, and the drawing order of things that overlap (from <c>order.txt</c>,
/// or the order of <c>shapes.txt</c>).
/// </summary>
internal sealed class ReferencePrint
{
    /// <summary>A place, a size or a baseline is equal within this many points.</summary>
    public const double Tolerance = 0.01;

    private ReferencePrint(int pages, List<Size> sizes, List<Shape> shapes, List<Text> texts, List<Area> clips, List<Area> images, List<(int Page, string Kind, int Line)> order)
    {
        Pages = pages;
        Sizes = sizes;
        Shapes = shapes;
        Texts = texts;
        Clips = clips;
        Images = images;
        Order = order;
    }

    /// <summary>A rectangle on a page: left, top, right, bottom.</summary>
    public sealed record Area(int Page, double Left, double Top, double Right, double Bottom)
    {
        /// <summary>The largest of the four edge differences: what pairs a shape with its nearest partner and decides
        /// whether two rectangles are equal.</summary>
        public double Distance(Area other) =>
            other.Page != Page ? double.PositiveInfinity : new[] { Left - other.Left, Top - other.Top, Right - other.Right, Bottom - other.Bottom }.Max(Math.Abs);

        /// <summary>The sum of the four edge differences: the size of a difference, so that a change of any one edge
        /// changes it.</summary>
        public double Edges(Area other) =>
            other.Page != Page ? double.PositiveInfinity : new[] { Left - other.Left, Top - other.Top, Right - other.Right, Bottom - other.Bottom }.Sum(Math.Abs);

        /// <summary>The four edge differences with their sign, the other's less this one's.</summary>
        public double[] Signed(Area other) => [other.Left - Left, other.Top - Top, other.Right - Right, other.Bottom - Bottom];

        public override string ToString() => FormattableString.Invariant($"p{Page} {Left:0.###},{Top:0.###}–{Right:0.###},{Bottom:0.###}");
    }

    /// <summary>A fill or a stroke as the rectangle it covers, with its colour as <c>#rrggbb</c>; <see cref="Line"/> is
    /// its line in <c>shapes.txt</c> (from 1).</summary>
    /// <summary>A stroked rectangle is a ring: <see cref="Ring"/> is its line width (0 for a fill or a line).</summary>
    public sealed record Shape(Area Area, string Colour, int Line, double Ring = 0)
    {
        /// <summary>A stroke (a border line), not a fill.</summary>
        public bool Stroke { get; init; }
    }

    /// <summary>A text the PDF draws: its page, start, baseline and text; <see cref="Line"/> is its line in
    /// <c>lines.txt</c> (from 1).</summary>
    public sealed record Text(int Page, double X, double Baseline, string Value, int Line)
    {
        /// <summary>The font name the PDF sets (<c>Lato</c>, <c>Lato,Bold</c>, <c>Lato,Italic</c>).</summary>
        public string Font { get; init; } = string.Empty;

        /// <summary>The size the PDF sets.</summary>
        public double Size { get; init; }
    }

    public int Pages { get; }

    public List<Size> Sizes { get; }

    public List<Shape> Shapes { get; }

    public List<Text> Texts { get; }

    public List<Area> Clips { get; }

    /// <summary>The level of each of <see cref="Clips"/>: 0 for the body area, 1 and deeper for the items' clips.</summary>
    public List<int> ClipLevels { get; private init; } = [];

    public List<Area> Images { get; }

    /// <summary>The drawing order (<c>order.txt</c>; without it, the order of the shapes in <c>shapes.txt</c>).</summary>
    public List<(int Page, string Kind, int Line)> Order { get; }

    private static double D(string value) => double.Parse(value, NumberStyles.Float, CultureInfo.InvariantCulture);

    private static int I(string value) => int.Parse(value, CultureInfo.InvariantCulture);

    private static string[] Lines(string folder, string name, string kind)
    {
        var path = Path.Combine(folder, $"{name}.{kind}.txt");
        return File.Exists(path) ? [.. File.ReadAllLines(path).Where(line => line.Length > 0)] : [];
    }

    /// <summary>Reads the measured files of a case.</summary>
    public static ReferencePrint Read(string folder, string name)
    {
        var pages = 0;
        var sizes = new List<Size>();
        foreach (var line in Lines(folder, name, "pages"))
        {
            var parts = line.Split(' ');
            if (parts[0] == "pages")
            {
                pages = I(parts[1]);
            }
            else if (parts[0] == "page")
            {
                sizes.Add(new Size(D(parts[2]), D(parts[3])));
            }
        }

        var shapes = new List<Shape>();
        var number = 0;
        foreach (var line in Lines(folder, name, "shapes"))
        {
            number++;
            var parts = line.Split(' ');
            var (page, x0, y0, x1, y1) = (I(parts[1]), D(parts[2]), D(parts[3]), D(parts[4]), D(parts[5]));
            if (parts[0] == "fill")
            {
                shapes.Add(new Shape(new Area(page, x0, y0, x1, y1), parts[6], number));
                continue;
            }

            var half = D(parts[7]) / 2;
            var area = x0 == x1
                ? new Area(page, x0 - half, y0, x1 + half, y1)
                : y0 == y1
                    ? new Area(page, x0, y0 - half, x1, y1 + half)
                    : new Area(page, x0 - half, y0 - half, x1 + half, y1 + half);
            shapes.Add(new Shape(area, parts[6], number, x0 == x1 || y0 == y1 ? 0 : half * 2) { Stroke = true });
        }

        var texts = new List<Text>();
        number = 0;
        foreach (var line in File.Exists(Path.Combine(folder, name + ".lines.txt")) ? File.ReadAllLines(Path.Combine(folder, name + ".lines.txt")) : [])
        {
            number++;
            var parts = line.Split(' ', 6);
            texts.Add(new Text(I(parts[0]), D(parts[1]), D(parts[2]), parts.Length > 5 ? parts[5] : string.Empty, number) { Font = parts[3], Size = D(parts[4]) });
        }

        var clips = Lines(folder, name, "clips").Select(line => line.Split(' ')).Select(parts => new Area(I(parts[1]), D(parts[3]), D(parts[4]), D(parts[5]), D(parts[6]))).ToList();
        var clipLevels = Lines(folder, name, "clips").Select(line => I(line.Split(' ')[2])).ToList();
        var images = Lines(folder, name, "images").Select(line => line.Split(' ')).Select(parts => new Area(I(parts[1]), D(parts[2]), D(parts[3]), D(parts[4]), D(parts[5]))).ToList();
        var order = Lines(folder, name, "order").Select(line => line.Split(' ')).Select(parts => (I(parts[0]), parts[1], I(parts[2]))).ToList();

        // Without order.txt the fills are still in drawing order: shapes.txt lists them in the order the page draws them.
        if (order.Count == 0)
        {
            order = [.. shapes.Select(shape => (shape.Area.Page, "shape", shape.Line))];
        }

        var words = Lines(folder, name, "words").Select(line => line.Split(' ', 6)).Select(parts => new Area(I(parts[0]), D(parts[1]), D(parts[2]), D(parts[3]), D(parts[4]))).ToList();
        return new ReferencePrint(pages, sizes, shapes, texts, clips, images, order) { ClipLevels = clipLevels, Words = words };
    }

    /// <summary>Every word the print draws, as its box (<c>words.txt</c>); empty where the case has no such file.</summary>
    public List<Area> Words { get; private init; } = [];

    /// <summary>A difference: what, and by how much (infinity for something one side has and the other has not).</summary>
    /// <param name="What">What differs, in words.</param>
    /// <param name="By">By how much, in points; infinity for something one side has and the other has not.</param>
    /// <param name="Kind">The kind of thing: <c>pages</c>, <c>fills</c>, <c>lines</c> (border lines), <c>images</c>,
    /// <c>clips</c>, <c>order</c> (boxes); <c>texts</c>, <c>fonts</c> (text lines).</param>
    public sealed record Difference(string What, double By, string Kind)
    {
        /// <summary>The signed edge differences, the engine's less the print's: left, top, right, bottom of a box; start
        /// and baseline of a text line; empty for a difference without a place.</summary>
        public double[] Signed { get; init; } = [];

        /// <summary>The kinds of the text lines; every other kind is one of the boxes.</summary>
        public static readonly string[] TextKinds = ["texts", "fonts"];

        /// <summary>Whether it is a difference of text lines (their text, start, baseline, font or size).</summary>
        public bool OfText => TextKinds.Contains(Kind);

        public override string ToString() => double.IsPositiveInfinity(By) ? What : FormattableString.Invariant($"{What} by {By:0.###}");
    }

    /// <summary>The differences between the engine's pages and the reference's print; none when they are equal.</summary>
    public List<Difference> Compare(PageDocument document)
    {
        var differences = new List<Difference>();
        if (document.Pages.Count != Pages)
        {
            differences.Add(new Difference($"pages {document.Pages.Count} against {Pages}", double.PositiveInfinity, "pages"));
        }

        for (var page = 0; page < Math.Min(document.Pages.Count, Sizes.Count); page++)
        {
            var size = document.Pages[page].Size;
            var by = Math.Max(Math.Abs(size.Width - Sizes[page].Width), Math.Abs(size.Height - Sizes[page].Height));
            if (by > Tolerance)
            {
                differences.Add(new Difference($"page {page + 1} size", by, "pages"));
            }
        }

        var drawn = Drawn(document);
        var shapeAt = CompareShapes(drawn, differences);
        var lineAt = CompareTexts(drawn, differences);
        var imageAt = CompareImages(drawn, differences);
        CompareClips(drawn, differences);
        CompareOrder(shapeAt, lineAt, imageAt, differences);
        return differences;
    }

    /// <summary>What the engine draws, each item with its page and its place in the page's drawing order.</summary>
    private sealed record DrawnItems(List<(Area Area, string Colour, int At, double Ring)> Shapes, List<(int Page, double X, double Baseline, string Value, int At)> Glyphs, List<(Area Area, int At)> Images, List<Area> Clips, List<int> Marks, Dictionary<int, (string Family, bool Bold, bool Italic, double Size)> Faces);

    private static DrawnItems Drawn(PageDocument document)
    {
        var shapes = new List<(Area Area, string Colour, int At, double Ring)>();
        var glyphs = new List<(int, double, double, string, int)>();
        var images = new List<(Area, int)>();
        var clips = new List<Area>();
        var marks = new List<int>();
        var faces = new Dictionary<int, (string Family, bool Bold, bool Italic, double Size)>();
        var at = 0;
        for (var index = 0; index < document.Pages.Count; index++)
        {
            var page = index + 1;
            foreach (var item in document.Pages[index].Items)
            {
                at++;
                switch (item)
                {
                    case FillRectangle fill:
                        shapes.Add((Of(page, fill.Area), Hex(fill.Color), at, 0));
                        Rings(shapes);
                        break;
                    case FillPath path:
                        var points = path.Contours.SelectMany(contour => new[] { contour.Start }.Concat(contour.Segments.SelectMany(segment => segment switch
                        {
                            PathLine line => new[] { line.End },
                            PathCubic cubic => [cubic.Control1, cubic.Control2, cubic.End],
                            _ => [],
                        }))).ToList();
                        if (points.Count > 0)
                        {
                            shapes.Add((new Area(page, points.Min(p => p.X), points.Min(p => p.Y), points.Max(p => p.X), points.Max(p => p.Y)), Hex(path.Color), at, 0));
                        }

                        break;
                    case GlyphRun run when run.Glyphs.Count > 0:
                        glyphs.Add((page, run.Origin.X + run.Glyphs[0].X, run.Origin.Y, string.Concat(run.Glyphs.Select(glyph => glyph.Text)), at));
                        faces[at] = (run.Font.Names.Family, run.Font.Metrics.WeightClass >= 600, run.Font.Metrics.IsItalic, run.FontSize);
                        break;
                    case DrawImage image:
                        images.Add((Of(page, image.Area), at));
                        break;
                    case ClipStart clip:
                        clips.Add(Of(page, clip.Area));
                        break;
                    case StructureStart or StructureEnd:
                        marks.Add(at);
                        break;
                }
            }
        }

        return new DrawnItems(shapes, glyphs, images, clips, marks, faces);
    }

    /// <summary>Four fills of one colour drawn one after the other that make a ring (a top and a bottom across the whole
    /// width, a left and a right between them, all as wide) are one ring, as the reference strokes a rectangle.</summary>
    private static void Rings(List<(Area Area, string Colour, int At, double Ring)> shapes)
    {
        if (shapes.Count < 4)
        {
            return;
        }

        var last = shapes.GetRange(shapes.Count - 4, 4);
        if (last.Any(shape => shape.Ring != 0 || shape.Colour != last[0].Colour || shape.Area.Page != last[0].Area.Page))
        {
            return;
        }

        var left = last.Min(shape => shape.Area.Left);
        var top = last.Min(shape => shape.Area.Top);
        var right = last.Max(shape => shape.Area.Right);
        var bottom = last.Max(shape => shape.Area.Bottom);
        var width = last.Min(shape => Math.Min(shape.Area.Right - shape.Area.Left, shape.Area.Bottom - shape.Area.Top));
        bool Is(Area area, double l, double t, double r, double b) =>
            Math.Abs(area.Left - l) < 1e-6 && Math.Abs(area.Top - t) < 1e-6 && Math.Abs(area.Right - r) < 1e-6 && Math.Abs(area.Bottom - b) < 1e-6;
        var sides = new[]
        {
            (left, top, right, top + width), (left, bottom - width, right, bottom),
            (left, top + width, left + width, bottom - width), (right - width, top + width, right, bottom - width),
        };
        if (sides.All(side => last.Count(shape => Is(shape.Area, side.Item1, side.Item2, side.Item3, side.Item4)) == 1))
        {
            shapes.RemoveRange(shapes.Count - 4, 4);
            shapes.Add((new Area(last[0].Area.Page, left, top, right, bottom), last[0].Colour, last[0].At, width));
        }
    }

    private static Area Of(int page, Rect rect) => new(page, rect.Origin.X, rect.Origin.Y, rect.Origin.X + rect.Size.Width, rect.Origin.Y + rect.Size.Height);

    private static string Hex(Color color) => FormattableString.Invariant($"#{color.Red:x2}{color.Green:x2}{color.Blue:x2}");

    /// <summary>Pairs every reference shape with the engine's shape of its colour nearest to it, in the reference's
    /// order; gives the engine's drawing place of each reference shape line that has a partner.</summary>
    private Dictionary<(int Page, int Line), int> CompareShapes(DrawnItems drawn, List<Difference> differences)
    {
        var used = new bool[drawn.Shapes.Count];
        var at = new Dictionary<(int, int), int>();
        foreach (var shape in Shapes)
        {
            var best = -1;
            var distance = double.PositiveInfinity;
            for (var i = 0; i < drawn.Shapes.Count; i++)
            {
                var by = Math.Max(shape.Area.Distance(drawn.Shapes[i].Area), (shape.Ring == 0) != (drawn.Shapes[i].Ring == 0) ? double.MaxValue : Math.Abs(shape.Ring - drawn.Shapes[i].Ring));
                if (!used[i] && drawn.Shapes[i].Colour == shape.Colour && by < distance)
                {
                    (best, distance) = (i, by);
                }
            }

            if (best < 0)
            {
                differences.Add(new Difference($"shape {shape.Line} {shape.Colour} {shape.Area} not drawn", double.PositiveInfinity, KindOf(shape)));
                continue;
            }

            used[best] = true;
            at[(shape.Area.Page, shape.Line)] = drawn.Shapes[best].At;
            if (distance > Tolerance)
            {
                var kind = (shape.Ring == 0) == (drawn.Shapes[best].Ring == 0) ? string.Empty : shape.Ring == 0 ? " as a ring" : " not as a ring";
                differences.Add(new Difference($"shape {shape.Line} {shape.Colour} {shape.Area} drawn at {drawn.Shapes[best].Area}{kind}", kind.Length > 0 ? double.PositiveInfinity : shape.Area.Edges(drawn.Shapes[best].Area) + Math.Abs(shape.Ring - drawn.Shapes[best].Ring), KindOf(shape))
                {
                    Signed = shape.Area.Signed(drawn.Shapes[best].Area),
                });
            }
        }

        for (var i = 0; i < drawn.Shapes.Count; i++)
        {
            if (!used[i])
            {
                var extra = drawn.Shapes[i];
                var thin = extra.Ring > 0 || Math.Min(extra.Area.Right - extra.Area.Left, extra.Area.Bottom - extra.Area.Top) <= 1;
                differences.Add(new Difference($"engine shape {extra.Colour} {extra.Area} not in the print", double.PositiveInfinity, thin ? "lines" : "fills"));
            }
        }

        return at;
    }

    private static string KindOf(Shape shape) => shape.Stroke ? "lines" : "fills";

    /// <summary>The texts of one side joined into lines: texts drawn one after the other on one page and baseline (within a
    /// thousandth of a point), with no fill, stroke or image drawn between them, from left to right: a line's text, start
    /// and baseline, and the items it was joined from. Two boxes side by side on one baseline stay two lines when
    /// anything is drawn between their texts.</summary>
    /// <param name="texts">The texts in drawing order, each with its place in the drawing order.</param>
    /// <param name="blocked">Whether anything else is drawn between two places of the drawing order.</param>
    private static List<(int Page, double X, double Baseline, string Value, List<int> Items)> Joined(
        IEnumerable<(int Page, double X, double Baseline, string Value, int Item, int Sequence)> texts, Func<int, int, bool> blocked)
    {
        var groups = new List<List<(int Page, double X, double Baseline, string Value, int Item, int Sequence)>>();
        foreach (var text in texts.OrderBy(text => text.Sequence))
        {
            var last = groups.Count > 0 ? groups[^1][^1] : default;
            if (groups.Count > 0 && last.Page == text.Page && Math.Abs(last.Baseline - text.Baseline) < 0.001 && !blocked(last.Sequence, text.Sequence))
            {
                groups[^1].Add(text);
            }
            else
            {
                groups.Add([text]);
            }
        }

        return [.. groups.Select(group =>
        {
            var parts = group.OrderBy(text => text.X).ToList();
            return (parts[0].Page, parts[0].X, parts[0].Baseline, string.Concat(parts.Select(part => part.Value)).Replace('\u00a0', ' '), parts.Select(part => part.Item).ToList());
        })];
    }

    /// <summary>Pairs the print's texts with the engine's lines: the engine's texts are joined into lines (texts drawn
    /// one after the other on one baseline with nothing else between, <see cref="Joined"/>); each text of the print is
    /// paired with the engine's line nearest to it that starts with its text, and the texts after it on its baseline join
    /// it while they continue that line (the print draws a line as several texts in some cases, <c>t4-box</c>).</summary>
    private Dictionary<int, int> CompareTexts(DrawnItems drawn, List<Difference> differences)
    {
        // Anything drawn between two texts, or the start or end of a paragraph (a structure mark), parts them.
        var drawnOthers = new SortedSet<int>(drawn.Shapes.Select(shape => shape.At).Concat(drawn.Images.Select(image => image.At)).Concat(drawn.Marks));
        var engine = Joined(drawn.Glyphs.Select(glyph => (glyph.Page, glyph.X, glyph.Baseline, glyph.Value, glyph.At, glyph.At)), (from, to) => drawnOthers.GetViewBetween(from, to).Count > 0);
        var used = new bool[engine.Count];
        var at = new Dictionary<int, int>();
        static string Plain(string text) => text.Replace('\u00a0', ' ');
        var next = 0;
        while (next < Texts.Count)
        {
            var text = Texts[next];
            var value = Plain(text.Value);
            var best = -1;
            var score = double.PositiveInfinity;
            for (var i = 0; i < engine.Count; i++)
            {
                if (used[i] || engine[i].Page != text.Page)
                {
                    continue;
                }

                var candidate = (engine[i].Value.StartsWith(value, StringComparison.Ordinal) ? 0 : 1000) + Math.Abs(engine[i].Baseline - text.Baseline) + Math.Abs(engine[i].X - text.X);
                if (candidate < score)
                {
                    (best, score) = (i, candidate);
                }
            }

            var last = next + 1;
            if (best >= 0)
            {
                while (last < Texts.Count && Texts[last].Page == text.Page && Math.Abs(Texts[last].Baseline - text.Baseline) < 0.001
                    && engine[best].Value.StartsWith(value + Plain(Texts[last].Value), StringComparison.Ordinal))
                {
                    value += Plain(Texts[last].Value);
                    last++;
                }
            }

            next = last;
            if (best < 0)
            {
                differences.Add(new Difference(FormattableString.Invariant($"text '{value}' at {text.X:0.###},{text.Baseline:0.###} not drawn"), double.PositiveInfinity, "texts"));
                continue;
            }

            used[best] = true;
            for (var line = text.Line; line < text.Line + (last - Texts.IndexOf(text)); line++)
            {
                at[line] = engine[best].Items[0];
            }

            var found = engine[best];
            if (found.Value != value)
            {
                differences.Add(new Difference(FormattableString.Invariant($"text '{value}' drawn as '{found.Value}'"), double.PositiveInfinity, "texts"));
                continue;
            }

            // Equal within the tolerance in both coordinates; the size of a difference is the sum of both, so a change of
            // the start or of the baseline changes it.
            var by = Math.Abs(found.X - text.X) + Math.Abs(found.Baseline - text.Baseline);
            if (Math.Max(Math.Abs(found.X - text.X), Math.Abs(found.Baseline - text.Baseline)) > Tolerance)
            {
                differences.Add(new Difference(FormattableString.Invariant($"text '{value}' at {text.X:0.###},{text.Baseline:0.###} drawn at {found.X:0.###},{found.Baseline:0.###}"), by, "texts")
                {
                    Signed = [found.X - text.X, found.Baseline - text.Baseline],
                });
            }

            // The font: the print's name (Lato, Lato,Bold, Lato,Italic: family, then the face) and size, which the print
            // writes 0.001 below the size asked from 8 pt on (README, "The PDF"), against the face and size of the
            // engine's first text of the line.
            var face = drawn.Faces[found.Items[0]];
            var name = text.Font.Split(',');
            var (family, bold, italic) = (name[0], name.Length > 1 && name[1].Contains("Bold", StringComparison.Ordinal), name.Length > 1 && name[1].Contains("Italic", StringComparison.Ordinal));
            if (!string.Equals(face.Family, family, StringComparison.OrdinalIgnoreCase) || face.Bold != bold || face.Italic != italic)
            {
                differences.Add(new Difference($"text '{value}' in {text.Font} drawn in {face.Family}{(face.Bold ? " bold" : string.Empty)}{(face.Italic ? " italic" : string.Empty)}", double.PositiveInfinity, "fonts"));
            }

            var size = text.Size >= 7.999 ? text.Size + 0.001 : text.Size;
            if (Math.Abs(face.Size - size) > Tolerance)
            {
                differences.Add(new Difference(FormattableString.Invariant($"text '{value}' at size {size:0.###} drawn at {face.Size:0.###}"), Math.Abs(face.Size - size), "fonts"));
            }
        }

        for (var i = 0; i < engine.Count; i++)
        {
            if (!used[i])
            {
                differences.Add(new Difference(FormattableString.Invariant($"engine text '{engine[i].Value}' at {engine[i].X:0.###},{engine[i].Baseline:0.###} not in the print"), double.PositiveInfinity, "texts"));
            }
        }

        return at;
    }

    private Dictionary<int, int> CompareImages(DrawnItems drawn, List<Difference> differences)
    {
        var at = new Dictionary<int, int>();
        var used = new bool[drawn.Images.Count];
        for (var line = 0; line < Images.Count; line++)
        {
            var image = Images[line];
            var best = Enumerable.Range(0, drawn.Images.Count).Where(i => !used[i]).OrderBy(i => image.Distance(drawn.Images[i].Area)).Cast<int?>().FirstOrDefault();
            if (best is not { } index)
            {
                differences.Add(new Difference($"image {image} not drawn", double.PositiveInfinity, "images"));
                continue;
            }

            used[index] = true;
            at[line + 1] = drawn.Images[index].At;
            var by = image.Edges(drawn.Images[index].Area);
            if (image.Distance(drawn.Images[index].Area) > Tolerance)
            {
                differences.Add(new Difference($"image {image} drawn at {drawn.Images[index].Area}", by, "images") { Signed = image.Signed(drawn.Images[index].Area) });
            }
        }

        if (used.Any(taken => !taken))
        {
            differences.Add(new Difference($"{used.Count(taken => !taken)} engine images not in the print", double.PositiveInfinity, "images"));
        }

        return at;
    }

    /// <summary>Clips both ways: a clip the engine draws must be one of the print's, and a clip of the print inside the body
    /// area must be one the engine draws.</summary>
    private void CompareClips(DrawnItems drawn, List<Difference> differences)
    {
        foreach (var clip in drawn.Clips)
        {
            var by = Clips.Select(reference => reference.Distance(clip)).DefaultIfEmpty(double.PositiveInfinity).Min();
            if (by > Tolerance)
            {
                differences.Add(new Difference($"engine clip {clip} not in the print", by, "clips"));
            }
        }

        // And the other way: every clip of the print inside the body area (level 1 and deeper; level 0 is the body area,
        // which the engine does not clip) must be one the engine draws.
        foreach (var clip in Clips.Where((_, index) => ClipLevels[index] > 0))
        {
            var by = drawn.Clips.Select(engine => engine.Distance(clip)).DefaultIfEmpty(double.PositiveInfinity).Min();
            if (by > Tolerance)
            {
                differences.Add(new Difference($"print clip {clip} not drawn", by, "clips"));
            }
        }
    }

    /// <summary>
    /// The drawing order, compared only between things whose areas overlap: the order of two things that do not overlap
    /// does not show on a page, and ReportViewer's order of things that tie on its sort key is the order an unstable sort
    /// leaves them in (<c>drift-tall</c>: .NET's <c>Array.Sort</c> of 200 equal keys gives the print's order exactly), so
    /// its "then top, then left" holds only for a few items. Of two items the print draws one after the other whose areas
    /// intersect by more than <see cref="Tolerance"/> both ways (edges that touch do not overlap), the engine must draw the
    /// first before the second (the texts of one joined line at one place). Areas: a fill or a stroke the rectangle it
    /// covers, an image its rectangle, a text line the box around its words in <c>words.txt</c> (<see cref="TextArea"/>).
    /// </summary>
    private void CompareOrder(Dictionary<(int Page, int Line), int> shapeAt, Dictionary<int, int> lineAt, Dictionary<int, int> imageAt, List<Difference> differences)
    {
        var items = new List<(Area Area, int Place, string Kind, int Line)>();
        var words = Words.ToLookup(word => word.Page);
        foreach (var (page, kind, line) in Order)
        {
            (Area Area, int Place)? item = kind switch
            {
                "shape" => shapeAt.TryGetValue((page, line), out var shape) && Shapes.FirstOrDefault(found => found.Area.Page == page && found.Line == line) is { } drawn ? (drawn.Area, shape) : null,
                "text" => lineAt.TryGetValue(line, out var text) && Texts.FirstOrDefault(found => found.Line == line) is { } written ? (TextArea(written, words), text) : null,
                "image" => imageAt.TryGetValue(line, out var image) ? (Images[line - 1], image) : null,
                _ => null,
            };
            if (item is { } known)
            {
                items.Add((known.Area, known.Place, kind, line));
            }
        }

        for (var j = 1; j < items.Count; j++)
        {
            for (var i = 0; i < j; i++)
            {
                var (before, after) = (items[i], items[j]);
                if (Overlap(before.Area, after.Area) && (after.Place < before.Place || (after.Place == before.Place && !(before.Kind == "text" && after.Kind == "text"))))
                {
                    differences.Add(new Difference($"order: {after.Kind} {after.Line} of page {after.Area.Page} drawn before the item the print draws before it", double.PositiveInfinity, "order"));
                    return;
                }
            }
        }
    }

    /// <summary>The area of a text line: the box around the words of <c>words.txt</c> that stand on its baseline from its
    /// start up to the start of the next text line on that baseline; where the case has no words for it, an estimate
    /// from its start to 0.6 em per character further and from one em above its baseline to a third of an em below.</summary>
    private Area TextArea(Text text, ILookup<int, Area> words)
    {
        var next = Texts.Where(other => other.Page == text.Page && Math.Abs(other.Baseline - text.Baseline) < Tolerance && other.X > text.X + Tolerance)
            .Select(other => other.X).DefaultIfEmpty(double.PositiveInfinity).Min();
        var own = words[text.Page].Where(word => word.Top <= text.Baseline && word.Bottom >= text.Baseline && word.Left >= text.X - Tolerance && word.Left < next - Tolerance).ToList();
        if (own.Count > 0)
        {
            return new Area(text.Page, Math.Min(text.X, own.Min(word => word.Left)), own.Min(word => word.Top), own.Max(word => word.Right), own.Max(word => word.Bottom));
        }

        var size = text.Size > 0 ? text.Size : 10;
        return new Area(text.Page, text.X, text.Baseline - size, text.X + (text.Value.Length * size * 0.6), text.Baseline + (size / 3));
    }

    private static bool Overlap(Area a, Area b) =>
        a.Page == b.Page && Math.Min(a.Right, b.Right) - Math.Max(a.Left, b.Left) > Tolerance && Math.Min(a.Bottom, b.Bottom) - Math.Max(a.Top, b.Top) > Tolerance;
}
