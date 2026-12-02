using System;
using System.Globalization;
using System.Text;

namespace Ave.Extensions.Documents.Rdl.Evaluation;

/// <summary>
/// Values turned into text and text read as numbers, by the rules of "What the reference prints"
/// (tools/reference/reportviewer/README.md): the default print, the formats of the subset, <c>CStr</c>. Digits come from
/// the invariant formatting of the runtime (the same on every platform); separators, names and patterns from
/// <see cref="RdlLanguage"/>.
/// </summary>
internal static class RdlText
{
    private static readonly NumberFormatInfo Invariant = NumberFormatInfo.InvariantInfo;

    /// <summary>The text a value prints in a text run: its <c>Format</c> when it has one, else its default print, both
    /// in the run's language. A null prints nothing; a string prints as it is, a Boolean as <c>True</c>/<c>False</c>
    /// whatever the format. A format that does not fit the type works as the type's own pattern (README of the reference,
    /// "Types at their edges"): a date with <c>n2</c> prints <c>n2</c>, a number with <c>yyyy-MM-dd</c> prints
    /// <c>yyyy-MM-dd</c>.</summary>
    public static string Print(RdlValue value, string? format, RdlLanguage language)
    {
        if (value.IsNull)
        {
            return string.Empty;
        }

        var trimmed = format?.Trim();
        if (string.IsNullOrEmpty(trimmed) || value.Kind is RdlValueKind.String or RdlValueKind.Boolean)
        {
            return Default(value, language);
        }

        var numeric = trimmed is "n2" or "n3" or "n4" or "f2";
        if (value.Kind == RdlValueKind.DateTime)
        {
            return numeric ? NumericFormatOnDate(value.DateTime, trimmed) : DatePattern(value.DateTime, trimmed, language);
        }

        // A date pattern on a number: none of its letters and signs means anything in a number's pattern, which then
        // holds no digit: it prints as written, with a minus for a negative number.
        return numeric ? Fixed(value, trimmed[1] - '0', grouped: trimmed[0] == 'n', language) : (RdlOperators.Compare(value, 0) < 0 ? "-" : string.Empty) + trimmed;
    }

    /// <summary><c>n2</c>, <c>n3</c>, <c>n4</c> on a date print as written (<c>n</c> and digits mean nothing in a date's
    /// pattern); <c>f2</c> is the tenths of the second and a 2.</summary>
    private static string NumericFormatOnDate(DateTime value, string format) =>
        format[0] == 'f' ? (char)('0' + (value.Millisecond / 100)) + format[1..] : format;

    /// <summary>The default print: a string as it is, <c>True</c>/<c>False</c>, a whole number without separators, a
    /// decimal with its own scale, a double with 15 significant digits, a date as short date and long time.</summary>
    public static string Default(RdlValue value, RdlLanguage language) =>
        value.Kind switch
        {
            RdlValueKind.Null => string.Empty,
            RdlValueKind.String => value.String,
            RdlValueKind.Boolean => value.Boolean ? "True" : "False",
            RdlValueKind.Int32 => value.Int32.ToString(Invariant),
            RdlValueKind.Int64 => value.Int64.ToString(Invariant),
            RdlValueKind.Decimal => value.Decimal.ToString(Invariant).Replace('.', language.DecimalSeparator),
            RdlValueKind.Double => Double(value.Double, language, Digits(value)),
            _ => language.ShortDate(value.DateTime) + " " + language.LongTime(value.DateTime),
        };

    /// <summary>Visual Basic's <c>CStr</c>, also what <c>&amp;</c> joins: the default print in the report's language, a
    /// date at midnight without its time, a null the empty string.</summary>
    public static string Convert(RdlValue value, RdlLanguage language) =>
        value.Kind == RdlValueKind.DateTime && value.DateTime.TimeOfDay == TimeSpan.Zero
            ? language.ShortDate(value.DateTime)
            : Default(value, language);

    /// <summary>The significant digits a Double prints with: 15, and 7 for the Single of a Decimal quotient past the
    /// Decimal range (measured, <c>data-guessed-values</c>: <c>1.584563E+29</c>).</summary>
    private static int Digits(RdlValue value) => value.IsSingle ? 7 : 15;

    /// <summary>A double with 15 significant digits (or <paramref name="digits"/>), the last to the nearest, trailing
    /// zeros dropped; scientific (<c>1E+20</c>) from an exponent of that many digits on and below -5; <c>∞</c>, <c>-∞</c>,
    /// <c>NaN</c>.</summary>
    public static string Double(double value, RdlLanguage language, int digits = 15)
    {
        if (double.IsNaN(value))
        {
            return "NaN";
        }

        if (double.IsInfinity(value))
        {
            return value > 0 ? "∞" : "-∞";
        }

        var (negative, significant, exponent) = Significant(value, digits);
        significant = significant.TrimEnd('0');
        if (significant.Length == 0)
        {
            return "0";
        }

        var text = new StringBuilder();
        if (negative)
        {
            text.Append('-');
        }

        if (exponent >= digits || exponent < -5)
        {
            text.Append(significant[0]);
            if (significant.Length > 1)
            {
                text.Append(language.DecimalSeparator).Append(significant, 1, significant.Length - 1);
            }

            text.Append('E').Append(exponent < 0 ? '-' : '+').Append(Math.Abs(exponent).ToString("00", Invariant));
            return text.ToString();
        }

        if (exponent < 0)
        {
            text.Append('0').Append(language.DecimalSeparator).Append('0', -exponent - 1).Append(significant);
            return text.ToString();
        }

        if (significant.Length <= exponent + 1)
        {
            return text.Append(significant).Append('0', exponent + 1 - significant.Length).ToString();
        }

        return text.Append(significant, 0, exponent + 1).Append(language.DecimalSeparator).Append(significant, exponent + 1, significant.Length - exponent - 1).ToString();
    }

    /// <summary>The 15 significant digits (or <paramref name="count"/>) of a finite double, the last to the nearest from
    /// its exact binary value, and the exponent of the first digit (the value is the digits with the point after the
    /// first, times ten to the exponent).</summary>
    private static (bool Negative, string Digits, int Exponent) Significant(double value, int count = 15)
    {
        var text = value.ToString("E" + (count - 1).ToString(Invariant), Invariant);
        var negative = text[0] == '-';
        if (negative)
        {
            text = text[1..];
        }

        var e = text.IndexOf('E');
        var digits = text[0] + text[2..e];
        var exponent = int.Parse(text.AsSpan(e + 1), NumberStyles.AllowLeadingSign, Invariant);
        return (negative && digits.TrimEnd('0').Length > 0, digits, exponent);
    }

    /// <summary><c>n2</c>, <c>n3</c>, <c>n4</c> (grouped) and <c>f2</c>: that many decimals, midpoints away from zero, for
    /// a double from its 15 significant digits (2.355 prints <c>2.36</c>).</summary>
    private static string Fixed(RdlValue value, int decimals, bool grouped, RdlLanguage language)
    {
        if (value.Kind == RdlValueKind.Double && !double.IsFinite(value.Double))
        {
            return Double(value.Double, language, Digits(value));
        }

        bool negative;
        string whole;
        string fraction;
        switch (value.Kind)
        {
            case RdlValueKind.Double:
            {
                // Not measured: a format on the Single of a Decimal quotient past the range (its seven digits here).
                var (minus, digits, exponent) = Significant(value.Double, Digits(value));
                negative = minus;
                if (exponent >= 0)
                {
                    var padded = digits.Length <= exponent + 1 ? digits + new string('0', exponent + 1 - digits.Length) : digits;
                    whole = padded[..(exponent + 1)];
                    fraction = padded[(exponent + 1)..];
                }
                else
                {
                    whole = "0";
                    fraction = new string('0', -exponent - 1) + digits;
                }

                break;
            }

            default:
            {
                var text = value.Kind switch
                {
                    RdlValueKind.Int32 => value.Int32.ToString(Invariant),
                    RdlValueKind.Int64 => value.Int64.ToString(Invariant),
                    _ => value.Decimal.ToString(Invariant),
                };
                negative = text[0] == '-';
                if (negative)
                {
                    text = text[1..];
                }

                var point = text.IndexOf('.');
                whole = point < 0 ? text : text[..point];
                fraction = point < 0 ? string.Empty : text[(point + 1)..];
                break;
            }
        }

        // Away from zero: the digits are exact here, so the first dropped digit decides.
        var kept = (whole + fraction.PadRight(decimals, '0')[..decimals]).ToCharArray();
        if (fraction.Length > decimals && fraction[decimals] >= '5')
        {
            var i = kept.Length - 1;
            while (i >= 0 && kept[i] == '9')
            {
                kept[i--] = '0';
            }

            if (i >= 0)
            {
                kept[i]++;
            }
            else
            {
                kept = ['1', .. kept];
            }
        }

        var all = new string(kept);
        var integer = all[..^decimals].TrimStart('0');
        if (integer.Length == 0)
        {
            integer = "0";
        }

        var decimalsText = all[^decimals..];
        var result = new StringBuilder();
        if (negative && (integer != "0" || decimalsText.Trim('0').Length > 0))
        {
            result.Append('-');
        }

        for (var i = 0; i < integer.Length; i++)
        {
            if (grouped && i > 0 && (integer.Length - i) % 3 == 0)
            {
                result.Append(language.GroupSeparator);
            }

            result.Append(integer[i]);
        }

        return result.Append(language.DecimalSeparator).Append(decimalsText).ToString();
    }

    /// <summary>The date patterns of the subset: <c>yyyy</c>, <c>MMMM</c>, <c>MM</c>, <c>dd</c>, <c>/</c> as the language's
    /// date separator, other characters as they are.</summary>
    private static string DatePattern(DateTime value, string pattern, RdlLanguage language)
    {
        var text = new StringBuilder();
        var i = 0;
        while (i < pattern.Length)
        {
            if (pattern.AsSpan(i).StartsWith("yyyy", StringComparison.Ordinal))
            {
                text.Append(RdlLanguage.Year(value));
                i += 4;
            }
            else if (pattern.AsSpan(i).StartsWith("MMMM", StringComparison.Ordinal))
            {
                text.Append(language.Month(value.Month));
                i += 4;
            }
            else if (pattern.AsSpan(i).StartsWith("MM", StringComparison.Ordinal))
            {
                text.Append(RdlLanguage.Two(value.Month));
                i += 2;
            }
            else if (pattern.AsSpan(i).StartsWith("dd", StringComparison.Ordinal))
            {
                text.Append(RdlLanguage.Two(value.Day));
                i += 2;
            }
            else
            {
                text.Append(pattern[i] == '/' ? language.DateSeparator : pattern[i]);
                i++;
            }
        }

        return text.ToString();
    }

    /// <summary>Reads a string as a number in the report's language, as Visual Basic does when a string meets a number
    /// (README of the reference, "Types at their edges" and "Values the evaluator guesses"): spaces and tabs around, a
    /// leading <c>+</c> or <c>-</c>, digits with group separators, one decimal separator, an exponent; the <c>&amp;H</c>
    /// or <c>&amp;h</c> hexadecimal form, unsigned
    /// (<c>&amp;HFFFFFFFF</c> is 4294967295); the language's own currency sign before or after the digits, spaces between
    /// them (en-US <c>$</c>, nl-NL <c>€</c>: <c>$5</c>, <c>$ 5</c>, <c>€5</c>, <c>5 €</c>; the other language's sign is no
    /// number); brackets or a trailing minus for a negative number. False when it is none (the empty string included).
    /// The number is always a Double. Not measured: a currency sign together with a sign or brackets, other white space
    /// than spaces and tabs.</summary>
    public static bool TryNumber(string text, RdlLanguage language, out double value)
    {
        value = 0;
        var span = text.AsSpan().Trim(" \t");
        if (span.Length > 2 && span[0] == '&' && span[1] is 'H' or 'h')
        {
            return TryHex(span[2..], out value);
        }

        var negative = false;
        if (span.Length > 2 && span[0] == '(' && span[^1] == ')')
        {
            negative = true;
            span = span[1..^1];
        }
        else if (span.Length > 1 && span[^1] == '-')
        {
            negative = true;
            span = span[..^1];
        }

        var builder = new StringBuilder(span.Length + 1);
        if (negative)
        {
            builder.Append('-');
        }

        var i = 0;
        if (!negative && i < span.Length && span[i] is '+' or '-')
        {
            builder.Append(span[i++]);
        }

        if (i < span.Length && span[i] == language.CurrencySign)
        {
            i++;
            while (i < span.Length && span[i] == ' ')
            {
                i++;
            }
        }
        else if (span.Length > 1 && span[^1] == language.CurrencySign)
        {
            span = span[..^1].TrimEnd(' ');
        }

        var digits = 0;
        while (i < span.Length && (char.IsAsciiDigit(span[i]) || (span[i] == language.GroupSeparator && digits > 0)))
        {
            if (span[i] != language.GroupSeparator)
            {
                builder.Append(span[i]);
                digits++;
            }

            i++;
        }

        if (i < span.Length && span[i] == language.DecimalSeparator)
        {
            builder.Append('.');
            i++;
            while (i < span.Length && char.IsAsciiDigit(span[i]))
            {
                builder.Append(span[i++]);
                digits++;
            }
        }

        if (digits == 0)
        {
            return false;
        }

        if (i < span.Length && span[i] is 'e' or 'E')
        {
            builder.Append('E');
            i++;
            if (i < span.Length && span[i] is '+' or '-')
            {
                builder.Append(span[i++]);
            }

            var exponentDigits = 0;
            while (i < span.Length && char.IsAsciiDigit(span[i]))
            {
                builder.Append(span[i++]);
                exponentDigits++;
            }

            if (exponentDigits == 0)
            {
                return false;
            }
        }

        return i == span.Length && double.TryParse(builder.ToString(), NumberStyles.Float, Invariant, out value);
    }

    /// <summary>The digits of the <c>&amp;H</c> form: at most 16 hexadecimal digits, read as a 64-bit whole number, so
    /// 8 digits are never negative (measured up to <c>&amp;H100000000</c>; not measured: 16 digits from <c>8</c> on).</summary>
    private static bool TryHex(ReadOnlySpan<char> digits, out double value)
    {
        value = 0;
        if (digits.Length is 0 or > 16 || !long.TryParse(digits, NumberStyles.AllowHexSpecifier, Invariant, out var number))
        {
            return false;
        }

        value = number;
        return true;
    }
}
