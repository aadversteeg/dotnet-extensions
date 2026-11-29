using Ave.Extensions.Documents.DocumentModel;

namespace UnitTests.Extensions.Documents.DocumentModel;

/// <summary>THE RULE FOR A LINK'S DESCRIPTION (<see cref="LinkDescription"/>): what a reader is given for a link.</summary>
public class LinkDescriptionTests
{
    [Theory]
    [InlineData("hyper\u00ADlinked", "hyperlinked")]
    [InlineData("zero\u200Bwidth \u2060joined\uFEFF", "zerowidth joined")]
    [InlineData("a\u200C\u200Db\uFE0F", "ab")]
    [InlineData("tag\U000E0041", "tag")]
    [InlineData("  some \n\t text\u2028more  ", "some text more")]
    [InlineData("caf\u00E9 \U0001F600", "caf\u00E9 \U0001F600")]
    public void The_description_has_its_white_space_collapsed_and_no_character_without_width(string text, string description) =>
        LinkDescription.Of(null, text, null, "https://example.com/").Should().Be(description);

    [Theory]
    [InlineData("\u00AD\u200B", "https://example.com/")]
    [InlineData(" \u00AD ", "https://example.com/")]
    public void A_text_of_characters_without_width_only_is_blank_and_the_next_source_describes_the_link(string text, string description) =>
        LinkDescription.Of("\u2060", text, null, "https://example.com/").Should().Be(description);
}
