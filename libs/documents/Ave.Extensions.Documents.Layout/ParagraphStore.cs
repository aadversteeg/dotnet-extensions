using System.Collections.Generic;
using System.Collections.Immutable;
using Ave.Extensions.Documents.Core;
using Ave.Extensions.Documents.DocumentModel;
using Ave.Extensions.Documents.Fonts;
using Ave.Extensions.Documents.Typesetting;

namespace Ave.Extensions.Documents.Layout;

/// <summary>
/// The shaped and broken lines of the paragraphs that one pagination has cut and not yet finished
/// (<see cref="InlineLayout"/>): a paragraph that runs over many pages is shaped and broken into lines once, and each
/// later page stacks its lines from the line its break token names. The paginator gives every pagination a store of its
/// own (<see cref="LayoutEnvironment.Paragraphs"/>); when the pagination ends, the store goes with it.
/// </summary>
/// <remarks>
/// <para>A paragraph is kept while it is cut: from the layout that hands back a break token inside it until the layout
/// that finishes it, which removes it. A paragraph that ends on its page is never kept. So the store holds the
/// paragraphs in flight, not the document.</para>
/// <para>A kept paragraph is only used where it is the result the layout would compute (<see cref="Paragraph.ShapedIn"/>, <see cref="Paragraph.BrokenFor"/>);
/// otherwise the paragraph is shaped and broken as if nothing were kept. Only a paragraph whose lines cannot depend on the
/// page is kept (<see cref="CanKeep"/>).</para>
/// <para>A store is used by one pagination at a time, on one thread; it is not safe for concurrent use. It is not part of
/// what an environment is: every store equals every other, so two environments are equal whatever they keep.</para>
/// </remarks>
internal sealed class ParagraphStore
{
    /// <summary>The store of an environment outside a pagination: it keeps nothing.</summary>
    public static readonly ParagraphStore None = new(keeps: false);

    private readonly Dictionary<Box, Paragraph> kept;

    /// <summary>A new, empty store.</summary>
    public ParagraphStore()
        : this(keeps: true)
    {
    }

    private ParagraphStore(bool keeps) =>
        kept = keeps ? new Dictionary<Box, Paragraph>(ReferenceEqualityComparer.Instance) : null!;

    /// <summary>Whether this store keeps paragraphs (<see cref="None"/> does not).</summary>
    public bool Keeps => kept is not null;

    /// <summary>The paragraphs kept now.</summary>
    public int Count => Keeps ? kept.Count : 0;

    /// <summary>The most paragraphs the store has held at one time.</summary>
    public int Peak { get; private set; }

    /// <summary>The paragraph kept for a box, or null.</summary>
    /// <param name="box">The paragraph's box.</param>
    /// <returns>The kept paragraph, or null.</returns>
    public Paragraph? Find(Box box) => Keeps && kept.TryGetValue(box, out var paragraph) ? paragraph : null;

    /// <summary>Keeps a paragraph that was cut, in place of what was kept for its box.</summary>
    /// <param name="paragraph">The paragraph.</param>
    public void Keep(Paragraph paragraph)
    {
        if (!Keeps)
        {
            return;
        }

        kept[paragraph.Box] = paragraph;
        Peak = System.Math.Max(Peak, kept.Count);
    }

    /// <summary>Lets go of what is kept for a box: its paragraph has ended.</summary>
    /// <param name="box">The paragraph's box.</param>
    public void Drop(Box box)
    {
        if (Keeps)
        {
            kept.Remove(box);
        }
    }

    /// <summary>
    /// Whether the lines of a paragraph can be kept from page to page: they must not depend on the page. The engine's
    /// algorithms read the page only to show a page counter's text (<see cref="LayoutEnvironment.Page"/>), so a paragraph
    /// can be kept when the environment holds only the engine's algorithms and neither the paragraph nor an atomic inline in
    /// it holds a page counter. Any other algorithm may read the page, and a page counter has another number on the next
    /// page, so such a paragraph is shaped and broken on every page.
    /// </summary>
    /// <param name="environment">The environment of the layout.</param>
    /// <param name="box">The paragraph's box.</param>
    /// <returns>Whether it can be kept.</returns>
    public static bool CanKeep(LayoutEnvironment environment, Box box)
    {
        if (!environment.HasOnlyEngineAlgorithms)
        {
            return false;
        }

        var pending = new Stack<Node>();
        pending.Push(box);
        while (pending.Count > 0)
        {
            switch (pending.Pop())
            {
                case CounterRun:
                    return false;
                case Box inner:
                    foreach (var child in inner.Children)
                    {
                        pending.Push(child);
                    }

                    break;
                case InlineGroup group:
                    foreach (var child in group.Children)
                    {
                        pending.Push(child);
                    }

                    break;
            }
        }

        return true;
    }

    /// <summary>Every store equals every other: what a store keeps is not part of the environment.</summary>
    /// <param name="obj">The other object.</param>
    /// <returns>True for any store.</returns>
    public override bool Equals(object? obj) => obj is ParagraphStore;

    /// <summary>The same for every store.</summary>
    /// <returns>Zero.</returns>
    public override int GetHashCode() => 0;

    /// <summary>
    /// A paragraph as one layout shaped and broke it, with everything its lines depend on: the result of
    /// <see cref="InlineLayout"/>'s shaping and line breaking for these, and only these, inputs.
    /// </summary>
    /// <param name="Box">The paragraph's box, by reference: a box is immutable, so its runs, their styles and the paragraph's
    /// own style (alignment, white space) are the same at every use.</param>
    /// <param name="Fonts">The fonts its runs, decorations, inline groups and strut were found in, by reference.</param>
    /// <param name="Algorithms">The algorithms that measured and laid out its atomic inlines, by reference.</param>
    /// <param name="Profile">The layout profile its text was shaped and broken by (font size rounding, length rounding,
    /// line break rules), by reference.</param>
    /// <param name="Width">The content width its lines were broken for, and its atomic inlines sized and laid out at.</param>
    /// <param name="Items">The shaped runs with their decoration fonts, the edges of inline boxes and the atomic inlines before layout.</param>
    /// <param name="Strut">The paragraph's strut, or null.</param>
    /// <param name="Runs">The items with every atomic inline laid out at <paramref name="Width"/>.</param>
    /// <param name="Lines">The lines at <paramref name="Width"/>.</param>
    /// <param name="Empty">The runs that put no glyph on any line, by the line they lie on.</param>
    internal sealed record Paragraph(
        Box Box,
        FontSet Fonts,
        ImmutableDictionary<LayoutAlgorithmId, RegisteredAlgorithm> Algorithms,
        LayoutProfile Profile,
        double Width,
        IReadOnlyList<LineBoxes.Item> Items,
        LineBoxes.Strut? Strut,
        IReadOnlyList<LineBoxes.Item> Runs,
        ValueList<TextLine> Lines,
        IReadOnlyList<IReadOnlyList<LineBoxes.ShapedRun>> Empty)
    {
        /// <summary>Whether its shaped runs and strut are those of the box in this environment: the same fonts, algorithms
        /// and profile.</summary>
        /// <param name="environment">The environment of the layout.</param>
        /// <returns>Whether the shaping can be used.</returns>
        public bool ShapedIn(LayoutEnvironment environment) =>
            ReferenceEquals(Fonts, environment.Fonts) && ReferenceEquals(Algorithms, environment.Algorithms) && ReferenceEquals(Profile, environment.Profile);

        /// <summary>Whether its lines are those of the box in this environment at this content width.</summary>
        /// <param name="environment">The environment of the layout.</param>
        /// <param name="width">The content width.</param>
        /// <returns>Whether the lines can be used.</returns>
        public bool BrokenFor(LayoutEnvironment environment, double width) => ShapedIn(environment) && Width.Equals(width);
    }
}
