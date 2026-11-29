using System.Linq;
using Ave.Extensions.Documents.Core;
using Ave.Extensions.Documents.DocumentModel;

namespace Ave.Extensions.Documents.Layout;

/// <summary>Forced page breaks between boxes (CSS Fragmentation 3 §3.1, <c>break-before</c>).</summary>
internal static class ForcedBreaks
{
    /// <summary>
    /// True when a page break is forced before the box, either by its own <c>break-before: page</c> or by one
    /// on its first child: "a break-before value on a first in-flow child box is propagated to its container" (CSS
    /// Fragmentation 3 §3.1.1), because a break is only possible between siblings.
    /// </summary>
    /// <remarks>
    /// Flow honours a forced break between two children of which the first is on the current page, when there is
    /// content on the page before the break: in the same box, or before the box (the box does not start the page).
    /// Content that is empty — a paragraph of collapsed white space, a box without children — does not count. A
    /// forced break with nothing before it on the page, such as one before the very first box of the document or
    /// before the child a page resumes at, would only produce an empty page, so it has no effect — the same outcome
    /// as propagating the break up to the root, where there is no earlier sibling to break after.
    /// </remarks>
    public static bool Before(Box box) => Carrier(box) is not null;

    /// <summary>
    /// The box whose own <c>break-before: page</c> forces the break before <paramref name="box"/> (<see cref="Before"/>):
    /// the box itself, or the first box going down the first children, or null. A list item's label is no child of its
    /// flow (it lies outside the item), so the item's first child is its body: a break before the body's first block
    /// moves the whole item, its label with it, as Chromium 159 prints it (cases <c>tb-list-first</c>,
    /// <c>tb-list-paragraph</c>). A table's caption at the bottom is drawn below its rows, so the table's first child in
    /// the flow is its first row group: a break before the first row moves the whole table, as without a caption
    /// (<c>tb-caption-bottom</c>).
    /// </summary>
    public static Box? Carrier(Box box)
    {
        for (Box? current = box; current is not null; current = current.Children.FirstOrDefault(child => child is not Box { Role: SemanticRole.ListLabelRole } and not Box { Style: { TableDisplay: TableDisplay.Caption, CaptionSide: CaptionSide.Bottom } }) as Box)
        {
            if (current.Style.BreakBefore == BreakBetween.Page)
            {
                return current;
            }
        }

        return null;
    }
}
