using Ave.Extensions.Documents.Core;
using Ave.Extensions.Documents.Fluent;
using Ave.Extensions.Documents.Layout;
using Ave.Extensions.Documents.TestSupport;
using Ave.Extensions.Functional;
using static Ave.Extensions.Documents.Fluent.Elements;

namespace UnitTests.Extensions.Documents.Fluent;

/// <summary>
/// A page break before the first block of a list item, in a document built in code: the break is the item's, so the whole
/// item starts the next page with its label, as Chromium prints a forced break there (case <c>tb-list-first</c> of
/// <c>tools/reference/chromium</c>). A page break between two blocks of an item breaks between them, the label staying on
/// the item's first page.
/// </summary>
public class ListItemPageBreakTests
{
    private static ValueList<PageFragment> Pages(params ListItemElement[] items) =>
        DocumentTranslator.ToModel(Document([BulletedList([.. items])], Page(300.Pt(), 200.Pt()).Margin(12.Pt()), title: "Title", language: "en").FontFamily("Lato"))
            .OnSuccessBind(model => Paginator.Paginate(LayoutEnvironment.Create(TestFonts.Set), model))
            .Value;

    private static int Labels(PageFragment page)
    {
        var count = 0;
        var pending = new Stack<Fragment>([page.Root.Fragment]);
        while (pending.Count > 0)
        {
            if (pending.Pop() is BoxFragment box)
            {
                count += box.Box.Role is SemanticRole.ListLabelRole ? 1 : 0;
                foreach (var child in box.Children)
                {
                    pending.Push(child.Fragment);
                }
            }
        }

        return count;
    }

    [Fact]
    public void A_page_break_before_the_first_block_of_an_item_moves_the_item_with_its_label()
    {
        var pages = Pages(ListItem("one"), ListItem([PageBreak(), Paragraph("two a"), Paragraph("two b")]), ListItem("three"));

        pages.Should().HaveCount(2);
        pages.Select(Labels).Should().Equal(1, 2);
    }

    [Fact]
    public void A_page_break_between_two_blocks_of_an_item_leaves_its_label_on_the_first_page()
    {
        var pages = Pages(ListItem("one"), ListItem([Paragraph("two a"), PageBreak(), Paragraph("two b")]), ListItem("three"));

        pages.Should().HaveCount(2);
        pages.Select(Labels).Should().Equal(2, 1);
    }
}
