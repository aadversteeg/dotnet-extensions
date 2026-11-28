using Ave.Extensions.Documents.Core;

namespace UnitTests.Extensions.Documents.Core;

/// <summary>
/// The code points Unicode has not assigned (<see cref="UnassignedCharacters"/>: General_Category Cn, but the
/// noncharacters). Both front-ends refuse them; these tests pin the rule itself.
/// </summary>
public class UnassignedCharactersTests
{
    [Theory]
    [InlineData(0x0378)] // the first unassigned code point
    [InlineData(0x05FF)] // in the Hebrew block
    [InlineData(0x07FB)] // in the NKo block
    [InlineData(0x085F)] // in the Mandaic block
    [InlineData(0x2FFFD)]
    [InlineData(0xE0000)]
    [InlineData(0xE0080)] // in plane 14, after the tags
    public void An_unassigned_code_point_is_one(int codePoint) =>
        UnassignedCharacters.Is(codePoint).Should().BeTrue();

    [Theory]
    [InlineData(0x0041)]
    [InlineData(0x05C8)] // HEBREW POINT SHEVA NA MUDGASH, assigned in Unicode 18.0
    [InlineData(0x05D0)]
    [InlineData(0xFBC3)] // ARABIC LIGATURE JALLA WA-ALAA
    [InlineData(0xE000)] // private use, assigned (Co)
    [InlineData(0x10FFFD)] // private use, assigned (Co)
    [InlineData(0xD800)] // a surrogate, assigned (Cs)
    [InlineData(0xFDD0)] // a noncharacter: refused as a character text cannot hold
    [InlineData(0xFFFE)]
    [InlineData(0x1FFFF)]
    [InlineData(0x10FFFF)]
    [InlineData(-1)]
    [InlineData(0x110000)]
    public void Any_other_code_point_is_not(int codePoint) =>
        UnassignedCharacters.Is(codePoint).Should().BeFalse();

    [Fact]
    public void Find_gives_the_first_such_code_point_and_how_many_the_text_holds()
    {
        UnassignedCharacters.Find("plain text \u05D0").Should().BeNull();
        UnassignedCharacters.Find("a\u0378b\u07FB\U000E0000").Should().Be((1, 0x0378, 3));
        UnassignedCharacters.Find($"a{(char)0xD802}b").Should().BeNull();
        var find = () => UnassignedCharacters.Find(null!);
        find.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void The_message_names_the_code_point_the_version_and_what_to_do()
    {
        UnassignedCharacters.Message(0x07FB).Should().Be(
            "The code point U+07FB is not assigned in Unicode 18.0, so its direction and its line breaks are not known: remove it.");
        UnassignedCharacters.Message(0x07FB, 2).Should().Contain("(2 such code points in this text)");
        var assigned = () => UnassignedCharacters.Message(0x0041);
        assigned.Should().Throw<ArgumentException>();
        var none = () => UnassignedCharacters.Message(0x07FB, 0);
        none.Should().Throw<ArgumentOutOfRangeException>();
    }
}
