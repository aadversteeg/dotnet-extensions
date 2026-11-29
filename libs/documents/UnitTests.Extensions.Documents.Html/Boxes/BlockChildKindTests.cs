using System.Text;
using Ave.Extensions.Documents.Fonts;
using Ave.Extensions.Documents.Html;
using Ave.Extensions.Documents.Html.Boxes;
using Ave.Extensions.Documents.Html.Parsing;
using Ave.Extensions.Documents.TestSupport;
using Ave.Extensions.Functional;

namespace UnitTests.Extensions.Documents.Html.Boxes;

/// <summary>
/// The work of deciding whether a block has a block-level child, counted instead of timed
/// (<see cref="HtmlBoxGenerator.BlockKindsRead"/>): a block reads each child's kind at most once for it, so a block with
/// many inline children costs as many reads as it has children, not that number squared.
/// </summary>
public class BlockChildKindTests
{
    private static string Document(string body) =>
        $"<!doctype html><html><head><style>body {{ margin: 0; font-family: Lato }}</style></head><body>{body}</body></html>";

    private static string Repeat(string text, int n) => new StringBuilder(text.Length * n).Insert(0, text, n).ToString();

    /// <summary>The kinds read while the boxes of <paramref name="html"/> are generated.</summary>
    private static long KindsRead(string html)
    {
        var styled = HtmlParser.Parse(html, new HtmlParseOptions("doc.html"))
            .OnSuccessBind(parsed => HtmlStyleResolver.Resolve(parsed, new HtmlStyleOptions { Unsupported = UnsupportedPolicy.Warn }));
        styled.IsSuccess.Should().BeTrue(styled.IsFailure ? styled.Error.ToString() : string.Empty);

        HtmlBoxGenerator.BlockKindsRead = 0;
        var boxes = HtmlBoxGenerator.Generate(styled.Value, new HtmlBoxOptions { Fonts = new FontSet([TestFonts.Regular]), Unsupported = UnsupportedPolicy.Warn });
        var read = HtmlBoxGenerator.BlockKindsRead;

        boxes.IsSuccess.Should().BeTrue(boxes.IsFailure ? boxes.Error.ToString() : string.Empty);
        return read;
    }

    /// <summary>A paragraph of only inline children: no child is block-level, so the whole list is read, once.</summary>
    [Theory]
    [InlineData(10_000)]
    [InlineData(20_000)]
    public void A_block_of_inline_children_reads_each_kind_once(int children)
    {
        var read = KindsRead(Document($"<p>{Repeat("<span>x</span>", children)}</p>"));

        // The paragraph's children, and the few of the html and body elements around it.
        read.Should().BeInRange(children, children + 10, $"a block of {children} inline children reads each kind once");
    }

    /// <summary>A block whose only block-level child comes last: the reads stop at it, once for the block.</summary>
    [Theory]
    [InlineData(10_000)]
    [InlineData(20_000)]
    public void A_block_with_its_block_child_last_reads_each_kind_once(int children)
    {
        var read = KindsRead(Document($"<div>{Repeat("<span>x</span>", children)}<p>end</p></div>"));

        read.Should().BeInRange(children, children + 10, $"a block of {children} inline children and a block child reads each kind once");
    }
}
