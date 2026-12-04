using Ave.Extensions.Documents.Typesetting.LineBreaking;

namespace UnitTests.Extensions.Documents.Typesetting;

/// <summary>
/// The table of ReportViewer's line ends (<see cref="ReportViewerLineBreaking"/>), row by row, each with the RDL case of
/// <c>tools/reference/reportviewer</c> that shows it. The layout of the same cases is held by the RDL tests.
/// </summary>
public class ReportViewerLineBreakingTests
{
    /// <summary>The ASCII punctuation, the dashes, the soft hyphen, the zero-width space, the tab and the no-break hyphen
    /// of the cases <c>breaks-letters</c> and <c>breaks-digits</c> (and their <c>-no-break-hyphen</c> forms).</summary>
    public static TheoryData<string> Characters() =>
    [
        .. "!\"#$%&'()*+,-./:;<=>?@[\\]^_`{|}~".Select(character => character.ToString()),
        "\u2013", "\u2014", "\u00AD", "\u200B", "\t", "\u2011",
    ];

    [Theory]
    [MemberData(nameof(Characters))]
    public void Between_letters_a_line_ends_after_before_or_nowhere_as_breaks_letters_prints_it(string character)
    {
        // breaks-letters: aaaa c bbbb; after c is offset 5, before c offset 4.
        var expected = Kind(character, betweenDigits: false) switch
        {
            Place.After => new[] { 5 },
            Place.Before => new[] { 4 },
            _ => [],
        };

        Breaks("aaaa" + character + "bbbb").Should().Equal(expected);
    }

    [Theory]
    [MemberData(nameof(Characters))]
    public void Between_digits_a_line_ends_after_before_or_nowhere_as_breaks_digits_prints_it(string character)
    {
        var expected = Kind(character, betweenDigits: true) switch
        {
            Place.After => new[] { 5 },
            Place.Before => new[] { 4 },
            _ => [],
        };

        Breaks("1111" + character + "2222").Should().Equal(expected);
    }

    [Theory]
    [MemberData(nameof(Characters))]
    public void With_a_space_after_the_character_the_line_ends_after_the_space_as_breaks_space_prints_it(string character)
    {
        // breaks-space: aaaa c space bbbb, also where c is a place before itself (offset 4 stays).
        var expected = Kind(character, betweenDigits: false) == Place.Before ? new[] { 4, 6 } : new[] { 6 };

        Breaks("aaaa" + character + " bbbb").Should().Equal(expected);
    }

    [Theory]
    [InlineData("after a space (t2-breaks)", "ab cd", new[] { 3 })]
    [InlineData("after the last of two spaces (t2-breaks)", "ab  cd", new[] { 4 })]
    [InlineData("a space between groups of digits (t2-digits-8)", "1234 5678 9012", new[] { 5, 10 })]
    [InlineData("after a hyphen, not after a slash or a comma (t2-breaks)", "and/or, well-known", new[] { 8, 13 })]
    [InlineData("not after a no-break space (t2-breaks)", "ab\u00A0cd", new int[0])]
    [InlineData("a word that holds no place (data-group-key-*)", "9223372036854775807", new int[0])]
    [InlineData("a soft hyphen inside a word (breaks-soft-hyphen-widths)", "Extra\u00ADordinary\u00ADwordlength", new[] { 6, 15 })]
    [InlineData("a hyphen inside a word (breaks-long-words)", "Extra-ordinarywordlength", new[] { 6 })]
    [InlineData("a hyphen before a digit, as between digits (breaks-digits)", "x-1", new[] { 2 })]
    [InlineData("before an opening bracket after a closing one (not measured: the BEFORE row)", "a)(b", new[] { 2 })]
    [InlineData("before a dollar sign after punctuation (not measured: read as a letter)", "a.$b", new[] { 2 })]
    [InlineData("letters of other scripts and other dashes (not measured: nowhere)", "\u00E9t\u00E9\u2012\u03A9\u4E00\u4E8C", new int[0])]
    public void Running_text_breaks_by_the_table(string row, string text, int[] expected)
    {
        _ = row;
        Breaks(text).Should().Equal(expected);
    }

    [Fact]
    public void A_line_feed_ends_a_line_and_a_carriage_return_breaks_nothing_as_t2_breaks_prints_it()
    {
        ReportViewerLineBreaking.Find("ab\ncd").Should().Equal(new BreakOpportunity(3, true), new BreakOpportunity(5, true));
        ReportViewerLineBreaking.Find("ab\r\ncd").Should().Equal(new BreakOpportunity(4, true), new BreakOpportunity(6, true));
        ReportViewerLineBreaking.Find("ab\rcd").Should().Equal(new BreakOpportunity(5, true));

        // Before a line feed no other row applies: not after the hyphen.
        ReportViewerLineBreaking.Find("ab -\n(").Should().Equal(new BreakOpportunity(3, false), new BreakOpportunity(5, true), new BreakOpportunity(6, true));
    }

    /// <summary><c>t2-breaks</c>: a carriage return breaks nothing, alone or before a line feed: no line ends before it, and
    /// after it the table reads the character before it, so a space and a lone carriage return keep their place to end a
    /// line, after the carriage return.</summary>
    [Fact]
    public void A_carriage_return_breaks_nothing_and_keeps_the_place_after_a_space_before_it()
    {
        Breaks("ab \rcd").Should().Equal(4);
        Breaks("ab-\rcd").Should().Equal(4);
        Breaks("ab\rcd").Should().BeEmpty();
        Breaks("ab\r(cd").Should().Equal(3);
        ReportViewerLineBreaking.Find("ab \r\r cd").Should().Equal(new BreakOpportunity(6, false), new BreakOpportunity(8, true));
        ReportViewerLineBreaking.Find("ab -\r\n(").Should().Equal(new BreakOpportunity(3, false), new BreakOpportunity(6, true), new BreakOpportunity(7, true));
        ReportViewerLineBreaking.Find("ab \r\ncd").Should().Equal(new BreakOpportunity(5, true), new BreakOpportunity(7, true));

        // After a line feed a carriage return or a mark starts the next line and is not read as the line feed: two CR LF make
        // one empty line (README, Line breaks), one forced break each.
        ReportViewerLineBreaking.Find("a\r\n\r\nb").Should().Equal(new BreakOpportunity(3, true), new BreakOpportunity(5, true), new BreakOpportunity(6, true));
        ReportViewerLineBreaking.Find("a\n\rb").Should().Equal(new BreakOpportunity(2, true), new BreakOpportunity(4, true));
        ReportViewerLineBreaking.Find("a\n\u0301b").Should().Equal(new BreakOpportunity(2, true), new BreakOpportunity(4, true));
    }

    /// <summary>Not measured: a combining mark or a zero width joiner stays with the character before it, also after a
    /// character after which a line may end.</summary>
    [Theory]
    [InlineData("a-\u0301b", new[] { 3 })]
    [InlineData("a \u0301b", new[] { 3 })]
    [InlineData("a!\u20DDb", new[] { 3 })]
    [InlineData("a-\u200Db", new[] { 3 })]
    [InlineData("e\u0301e\u0301", new int[0])]
    public void Not_measured_no_line_ends_before_a_combining_mark(string text, int[] expected) =>
        Breaks(text).Should().Equal(expected);

    [Fact]
    public void The_end_of_the_text_is_a_mandatory_break_and_the_start_and_an_empty_text_have_none()
    {
        ReportViewerLineBreaking.Find("").Should().BeEmpty();
        ReportViewerLineBreaking.Find("-").Should().Equal(new BreakOpportunity(1, true));
        ReportViewerLineBreaking.Find(" a").Should().Equal(new BreakOpportunity(1, false), new BreakOpportunity(2, true));
    }

    [Fact]
    public void Offsets_count_utf16_code_units_beside_a_character_beyond_the_basic_plane()
    {
        // U+1D400 MATHEMATICAL BOLD CAPITAL A is two code units; the place after the hyphen is offset 3.
        ReportViewerLineBreaking.Find("\U0001D400-b").Should().Equal(new BreakOpportunity(3, false), new BreakOpportunity(4, true));
    }

    [Fact]
    public void The_table_is_not_the_standard_with_changes()
    {
        // UAX #14 lets a line end after a slash before a letter (LB31), the reference does not; UAX #14 keeps an opening
        // bracket and a dollar sign with the letter before them (LB30, LB24), the reference lets the line end there
        // (breaks-letters).
        Breaks("ab/cd").Should().BeEmpty();
        VisibleBreaks(UnicodeLineBreaking.Find("ab/cd")).Should().Equal(3);
        foreach (var text in new[] { "ab(cd", "ab$cd" })
        {
            Breaks(text).Should().Equal(2);
            VisibleBreaks(UnicodeLineBreaking.Find(text)).Should().BeEmpty(text);
        }
    }

    private enum Place
    {
        After,
        Before,
        Nowhere,
    }

    /// <summary>The kind README's "Break places per character" gives each character (as <c>verify.py</c> checks it).</summary>
    private static Place Kind(string character, bool betweenDigits) => character switch
    {
        "!" or "-" or "?" or "|" or "}" or "\u2013" or "\u2014" or "\u00AD" or "\u200B" or "\t" => Place.After,
        "(" or "[" or "{" => Place.Before,
        "$" or "%" or "+" or "\\" => betweenDigits ? Place.Nowhere : Place.Before,
        _ => Place.Nowhere,
    };

    /// <summary>The places where a line may end inside the text: every opportunity but the text's end.</summary>
    private static int[] Breaks(string text) => VisibleBreaks(ReportViewerLineBreaking.Find(text));

    private static int[] VisibleBreaks(System.Collections.Immutable.ImmutableArray<BreakOpportunity> found) =>
        [.. found.Where(opportunity => !opportunity.IsMandatory).Select(opportunity => opportunity.Offset)];
}
