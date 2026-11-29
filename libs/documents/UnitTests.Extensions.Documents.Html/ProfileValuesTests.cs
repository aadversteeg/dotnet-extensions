using System.IO;
using System.Text.RegularExpressions;
using Ave.Extensions.Documents.Css.Properties;

namespace UnitTests.Extensions.Documents.Html;

/// <summary>
/// The "Supported" column of docs/html-css-profile.md comes from the property registry, which the CSS reader checks; box
/// generation and layout refuse more. So each keyword a row of the profile lists as supported is put on a small document,
/// a block with text, and rendered by the whole HTML entry with refusals on: a keyword that is refused there must be said
/// to be refused in the profile, at the sentence <see cref="RefusedOnABlock"/> names, and a keyword that is drawn must
/// not be in that list.
/// </summary>
public partial class ProfileValuesTests
{
    /// <summary>A CSS keyword: a value the row lists by name, not a type such as <c>&lt;length&gt;</c>.</summary>
    [GeneratedRegex(@"^-?[a-z][a-z-]*$")]
    private static partial Regex Keyword();

    /// <summary>What a row says in words, in parentheses or quotes, is not a list of values.</summary>
    [GeneratedRegex(@"\([^)]*\)|""[^""]*""")]
    private static partial Regex Prose();

    /// <summary>The listed keywords the entry refuses on a block with text, each with the words of the profile that say
    /// so.</summary>
    private static readonly Dictionary<string, string> RefusedOnABlock = new(StringComparer.Ordinal)
    {
        ["display: inline"] = "`display: inline` on an element the user-agent style sheet isolates, such as `div`, `p`, `section`",
        ["overflow-x: hidden"] = "`hidden` on one axis while the other stays `visible` is refused",
        ["overflow-y: hidden"] = "`hidden` on one axis while the other stays `visible` is refused",
        ["overflow-x: clip"] = "`clip` is refused on a block box",
        ["overflow-y: clip"] = "`clip` is refused on a block box",
        ["overflow: clip"] = "`clip` is refused on a block box",
        ["overflow: hidden"] = "and so is `hidden`, except on a block box with no children",
        ["display: table"] = "`display: table` is drawn only on the `table` element",
        ["display: table-row-group"] = "a table part only inside the table part it belongs in",
        ["display: table-header-group"] = "a table part only inside the table part it belongs in",
        ["display: table-footer-group"] = "a table part only inside the table part it belongs in",
        ["display: table-row"] = "a table part only inside the table part it belongs in",
        ["display: table-cell"] = "a table part only inside the table part it belongs in",
        ["display: table-column-group"] = "a table part only inside the table part it belongs in",
        ["display: table-column"] = "a table part only inside the table part it belongs in",
        ["display: table-caption"] = "a table part only inside the table part it belongs in",
    };

    private static readonly Ave.Extensions.Documents.HtmlRenderOptions RenderOptions = new()
    {
        Fonts = new Ave.Extensions.Documents.Fonts.FontSet([
            Ave.Extensions.Documents.TestSupport.TestFonts.Regular,
            Ave.Extensions.Documents.TestSupport.TestFonts.Bold,
            Ave.Extensions.Documents.TestSupport.TestFonts.Italic]),
        SourceName = "doc.html",
    };

    /// <summary>The keywords of the supported rows, the shorthands among them; not of <c>font</c>, whose grammar needs a size
    /// and a family beside any keyword, so no keyword of it is a value alone.</summary>
    private static IEnumerable<(string Property, string Keyword)> ListedKeywords() =>
        PropertyRegistry.Longhands.Where(property => property.Support == PropertySupport.Supported).Select(property => (property.Name, property.Supported))
            .Concat(PropertyRegistry.Shorthands.Where(shorthand => shorthand.Name != "font").Select(shorthand => (shorthand.Name, shorthand.Supported)))
            .SelectMany(row => Prose().Replace(row.Supported, " ")
                .Split([' ', '|', '[', ']', '{', '}', ',', '#', '?', '&'], StringSplitOptions.RemoveEmptyEntries)
                .Where(token => Keyword().IsMatch(token))
                .Distinct(StringComparer.Ordinal)
                .Select(keyword => (row.Name, keyword)));

    /// <summary>The refusals of the entry for the value on a <c>section</c> (a block of the user-agent style sheet) with a
    /// line of text, in a body with room on the left for a list marker. A face the fonts do not hold
    /// (a weight of 100) is the font set's answer, not the value's, and does not count.</summary>
    private static List<string> RefusalsOf(string property, string keyword)
    {
        var html = "<!DOCTYPE html><html lang=\"en\"><head><title>t</title><style>body { font-family: Lato; margin: 72px }</style></head>"
            + $"<body><section style=\"{property}: {keyword}\">Text</section></body></html>";
        var result = Ave.Extensions.Documents.HtmlRendering.ToPages(html, RenderOptions);
        return result.IsSuccess ? []
            : [.. result.Error.Parts().Where(error => !error.Code.ToString().StartsWith("Documents.Font.", StringComparison.Ordinal)).Select(error => error.Message)];
    }

    [Fact]
    public void The_profile_lists_the_keywords_of_its_rows()
    {
        // Pins the reading of the rows: keywords of a longhand, of a shorthand and of a list with commas.
        ListedKeywords().Should().Contain([("display", "inline-block"), ("overflow", "clip"), ("white-space", "pre-wrap"), ("text-align", "-webkit-center")]);
    }

    [Fact]
    public void A_listed_keyword_the_entry_refuses_on_a_block_is_said_to_be_refused_in_the_profile()
    {
        var path = Path.GetFullPath(Path.Combine(Styling.Reference(), "..", "..", "..", "..", "docs", "html-css-profile.md"));
        var profile = Regex.Replace(File.ReadAllText(path), @"\s+", " ");

        var refused = ListedKeywords()
            .Select(listed => (Value: $"{listed.Property}: {listed.Keyword}", Refusals: RefusalsOf(listed.Property, listed.Keyword)))
            .Where(listed => listed.Refusals.Count > 0)
            .ToList();

        refused.Where(listed => !RefusedOnABlock.ContainsKey(listed.Value)).Select(listed => $"{listed.Value}: {listed.Refusals[0]}")
            .Should().BeEmpty("a value the profile lists as supported and the entry refuses is said to be refused in the profile");
        RefusedOnABlock.Keys.Except(refused.Select(listed => listed.Value))
            .Should().BeEmpty("a value the profile says is refused is refused");
        RefusedOnABlock.Values.Distinct().Where(words => !profile.Contains(words, StringComparison.Ordinal))
            .Should().BeEmpty("the profile says each of these refusals in these words");
    }
}
