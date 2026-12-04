using System;
using System.Collections.Immutable;
using System.Text;
using Ave.Extensions.Documents.Typesetting.Unicode;

namespace Ave.Extensions.Documents.Typesetting.LineBreaking;

/// <summary>
/// The places where ReportViewer's print may end a line: a small table of its own, measured on the reference's print, and
/// not the Unicode Line Breaking Algorithm with changes (UAX #14 decides many of the measured places otherwise: it lets a
/// line end after <c>/</c> before a letter, and keeps <c>( [ { $ % + \</c> with the letter before them).
/// </summary>
/// <remarks>
/// <para>The evidence is the reference's print of the RDL cases in <c>tools/reference/reportviewer</c> (README, "What the
/// reference does", Break places and Break places per character): <c>breaks-letters</c>, <c>breaks-digits</c> and
/// <c>breaks-space</c> put each ASCII punctuation character, the en dash, the em dash, the soft hyphen, the zero-width space
/// and the tab between letters (<c>aaaa</c> c <c>bbbb</c>), between digits (<c>1111</c> c <c>2222</c>) and before a space
/// (<c>aaaa</c> c space <c>bbbb</c>), each in a box that holds the text up to two characters after c, so that a line ends at
/// c when the table allows it and the word is cut between characters when it does not; the <c>-no-break-hyphen</c> forms do
/// the same for the no-break hyphen; <c>t2-breaks</c> shows the space, the no-break space, the slash, the comma, the line
/// feed and the lone carriage return in running text.</para>
/// <para>The table, tried in this order between the character before a place and the character after it; the first row
/// that applies decides:</para>
/// <list type="number">
/// <item>A LINE FEED: after U+000A LINE FEED the line must end (<c>t2-breaks</c>: <c>vbLf</c>, <c>vbCrLf</c>, a line feed
/// in the value). A carriage return breaks nothing, alone or before a line feed (<c>t2-breaks</c>: <c>vbCr</c>; row 2). Not
/// measured: U+000B, U+000C, U+0085, U+2028 and U+2029, chosen as a line feed.</item>
/// <item>BEFORE A SPACE, A LINE END OR A MARK: before U+0020 SPACE and before a character that ends a line (row 1) a line
/// does not end: a line ends after the spaces that follow a character, never between the character and its space
/// (<c>breaks-space</c>: every character with a space after it, the line ends after the space). Nor before a carriage
/// return, which breaks nothing and takes no width, alone or before a line feed (<c>t2-breaks</c>: <c>vbCr</c>): it stays
/// with the character before it, and after it the table reads that character, so a space and a lone carriage return keep
/// the place after the space, after the carriage return. Not measured, and chosen so: nor before a combining mark or a zero
/// width joiner (Line_Break class CM or ZWJ), which stays with the character before it in the same way, as UAX #14 LB9
/// keeps it.</item>
/// <item>AFTER A SPACE: after U+0020 SPACE a line may end (<c>t2-breaks</c>, <c>breaks-space</c>, <c>t2-digits-8</c>: a
/// space between groups of digits too).</item>
/// <item>AFTER: after <c>! - ? | }</c>, U+2013 EN DASH, U+2014 EM DASH, U+00AD SOFT HYPHEN, U+200B ZERO WIDTH SPACE and
/// U+0009 TAB a line may end, between letters and between digits (<c>breaks-letters</c>, <c>breaks-digits</c>).</item>
/// <item>BEFORE: before <c>( [ {</c> a line may end, between letters and between digits; before <c>$ % + \</c> only where
/// the character before the place is not an ASCII digit (<c>breaks-letters</c>: <c>aaaa|$bbbb</c>; <c>breaks-digits</c>:
/// <c>1111$2222</c> is one piece, cut between characters).</item>
/// <item>NOWHERE: everywhere else a line does not end, so a word wider than its box is cut between characters
/// (<c>breaks-letters</c>, <c>breaks-digits</c>: <c>" # &amp; ' ) * , . / : ; &lt; = &gt; @ ] ^ _ ` ~</c> and U+2011
/// NON-BREAKING HYPHEN; <c>t2-breaks</c>: the slash, the comma and U+00A0 NO-BREAK SPACE).</item>
/// </list>
/// <para>Not measured, and so the choices above: the contexts the cases do not show (a character of the table beside a
/// character that is neither a letter nor a digit; before <c>$ % + \</c> the cases show a letter and a digit before the
/// place, every other character is read as a letter), and every character outside ASCII and the characters named above:
/// letters of other scripts, other dashes and punctuation, other spaces and no-break characters, ideographs. None of them
/// is a place where a line may end, so their text breaks only at the characters of the table and is otherwise cut where
/// the line is full.</para>
/// <para>BOUNDED WORK: one pass over the code points, each place decided by the code points on its two sides.</para>
/// </remarks>
public static class ReportViewerLineBreaking
{
    /// <summary>
    /// Finds the break opportunities of a text as ReportViewer's print has them, by the table of this class. The start of
    /// the text is never one; the end always is, as a mandatory break, unless the text is empty.
    /// </summary>
    /// <param name="text">The text of a paragraph. An unpaired surrogate counts as U+FFFD.</param>
    /// <returns>The opportunities in text order.</returns>
    public static ImmutableArray<BreakOpportunity> Find(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.Length == 0)
        {
            return [];
        }

        var opportunities = ImmutableArray.CreateBuilder<BreakOpportunity>();
        var before = -1;
        var offset = 0;
        while (offset < text.Length)
        {
            Rune.DecodeFromUtf16(text.AsSpan(offset), out var rune, out var consumed);
            if (before >= 0 && Decided(before, rune.Value) is { } mandatory)
            {
                opportunities.Add(new BreakOpportunity(offset, mandatory));
            }

            if (before < 0 || EndsLine(before) || !(IsMark(rune.Value) || rune.Value == '\r'))
            {
                // A mark takes the place of the character it follows (not measured; UAX #14 LB9), and so does a carriage
                // return, which breaks nothing (t2-breaks); but not that of a line feed, whose forced break is taken once.
                before = rune.Value;
            }
            offset += consumed;
        }

        opportunities.Add(new BreakOpportunity(text.Length, true));
        return opportunities.ToImmutable();
    }

    /// <summary>The decision of the table between <paramref name="before"/> and <paramref name="after"/>: true for a
    /// mandatory break, false for a place where a line may end, null for none.</summary>
    /// <param name="before">The code point before the place.</param>
    /// <param name="after">The code point after the place.</param>
    private static bool? Decided(int before, int after)
    {
        if (EndsLine(before))
        {
            // A line feed.
            return true;
        }

        if (after is ' ' or '\r' || EndsLine(after) || IsMark(after))
        {
            // Before a space, a line end or a combining mark.
            return null;
        }

        if (before == ' ' || IsBreakAfter(before))
        {
            // After a space; after.
            return false;
        }

        if (after is '(' or '[' or '{' || (after is '$' or '%' or '+' or '\\' && before is not (>= '0' and <= '9')))
        {
            // Before.
            return false;
        }

        // Nowhere.
        return null;
    }

    /// <summary>A character after which the line must end: U+000A LINE FEED (measured) and, not measured, the other line
    /// separators of class BK and NL. Not U+000D CARRIAGE RETURN.</summary>
    private static bool EndsLine(int codePoint) => codePoint is '\n' or '\v' or '\f' or 0x0085 or 0x2028 or 0x2029;

    /// <summary>A combining mark or a zero width joiner (Line_Break class CM or ZWJ): no line ends before it (not measured).</summary>
    private static bool IsMark(int codePoint) => UnicodeProperties.Of(codePoint).Class is LineBreakClass.CM or LineBreakClass.ZWJ;

    /// <summary>A character after which a line may end (row AFTER).</summary>
    private static bool IsBreakAfter(int codePoint) =>
        codePoint is '!' or '-' or '?' or '|' or '}' or '\t' or EnDash or EmDash or SoftHyphen or ZeroWidthSpace;

    private const int EnDash = 0x2013;
    private const int EmDash = 0x2014;
    private const int SoftHyphen = 0x00AD;
    private const int ZeroWidthSpace = 0x200B;
}
