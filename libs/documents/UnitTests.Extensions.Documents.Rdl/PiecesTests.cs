using Ave.Extensions.Documents.Rdl.Boxes;

namespace UnitTests.Extensions.Documents.Rdl;

/// <summary>The pieces the RDL front-end writes a value that holds a line break in (<see cref="RdlBoxTranslation.Pieces"/>).</summary>
public class PiecesTests
{
    /// <summary>The pieces of a value that holds a line break (README of the reference, "Lines of a value that holds a line
    /// break", <c>text-break-pieces</c>): each number (digits, with a full stop or a slash between two digits, a percent
    /// sign after them) and each text between numbers; a line without a digit and a line that is one number whole; a
    /// line's break at the end of its last piece.</summary>
    [Theory]
    [InlineData("item twelve AB12CD3456 boxes", new[] { "item twelve AB", "12", "CD", "3456", " boxes" })]
    [InlineData("item 12.5, (34) 56% x-7 AV", new[] { "item ", "12.5", ", (", "34", ") ", "56%", " x-", "7", " AV" })]
    [InlineData("on 15/03/2026 shipped", new[] { "on ", "15/03/2026", " shipped" })]
    [InlineData("12 34 56", new[] { "12", " ", "34", " ", "56" })]
    [InlineData("1.x 2/ 3%%", new[] { "1", ".x ", "2", "/ ", "3%", "%" })]
    [InlineData("1,250 and 1,250.50", new[] { "1,250", " and ", "1,250.50" })]
    [InlineData("1.250,50", new[] { "1.250,50" })]
    [InlineData("-12 +12 x -12", new[] { "-", "12", " +", "12", " x -", "12" })]
    [InlineData("12:30", new[] { "12:30" })]
    [InlineData("2026-03-15", new[] { "2026-03-15" })]
    [InlineData("$12 12$", new[] { "$12", " ", "12$" })]
    [InlineData("\u20AC12 12\u20AC", new[] { "\u20AC12", " ", "12\u20AC" })]
    [InlineData("#12 12#", new[] { "#12", " ", "12#" })]
    [InlineData("(12)", new[] { "(", "12", ")" })]
    [InlineData("1 250 1\u00A0250", new[] { "1", " ", "250", " ", "1\u00A0250" })]
    [InlineData("12. 12, 12..5 12,,5", new[] { "12", ". ", "12", ", ", "12", "..", "5", " ", "12", ",,", "5" })]
    [InlineData("item twelve abcdef boxes", new[] { "item twelve abcdef boxes" })]
    [InlineData("1234567890", new[] { "1234567890" })]
    [InlineData("head\nitem 12\n\nlast", new[] { "head\n", "item ", "12\n", "\n", "last" })]
    public void A_value_with_a_line_break_is_written_as_pieces(string text, string[] pieces) =>
        RdlBoxTranslation.Pieces(text).Should().Equal(pieces);

    /// <summary>The split is one pass: a line of 10,000 numbers gives 19,999 pieces, a value of 100,000 characters without a
    /// digit one per line.</summary>
    [Fact]
    public void The_pieces_take_one_pass_over_the_text()
    {
        RdlBoxTranslation.Pieces("\n" + string.Join(" ", Enumerable.Repeat("12", 10_000))).Should().HaveCount(20_000);
        RdlBoxTranslation.Pieces(new string('a', 100_000) + "\n" + new string('b', 100_000)).Should().HaveCount(2);
    }
}
