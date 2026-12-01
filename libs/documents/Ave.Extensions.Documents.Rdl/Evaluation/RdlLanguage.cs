using System;

namespace Ave.Extensions.Documents.Rdl.Evaluation;

/// <summary>
/// What a language of the subset prints: separators, month names and the default date and time patterns, as the
/// reference cases print them (tools/reference/reportviewer, "What the reference prints"). The engine formats with these
/// tables and its own code, never with the platform's culture data, which differs between platforms and versions
/// (nl-NL's short date is <c>15-3-2026</c> in the reference and <c>15-03-2026</c> in ICU).
/// </summary>
internal sealed class RdlLanguage
{
    /// <summary>en-US: the language when neither the text run nor the report names one.</summary>
    public static readonly RdlLanguage EnUs = new(
        "en-US",
        '.',
        ',',
        '/',
        '$',
        ["January", "February", "March", "April", "May", "June", "July", "August", "September", "October", "November", "December"],
        twelveHour: true);

    /// <summary>nl-NL.</summary>
    public static readonly RdlLanguage NlNl = new(
        "nl-NL",
        ',',
        '.',
        '-',
        '€',
        ["januari", "februari", "maart", "april", "mei", "juni", "juli", "augustus", "september", "oktober", "november", "december"],
        twelveHour: false);

    private readonly string[] _months;
    private readonly bool _twelveHour;

    private RdlLanguage(string name, char decimalSeparator, char groupSeparator, char dateSeparator, char currencySign, string[] months, bool twelveHour)
    {
        CurrencySign = currencySign;
        Name = name;
        DecimalSeparator = decimalSeparator;
        GroupSeparator = groupSeparator;
        DateSeparator = dateSeparator;
        _months = months;
        _twelveHour = twelveHour;
    }

    public string Name { get; }

    public char DecimalSeparator { get; }

    public char GroupSeparator { get; }

    /// <summary>What <c>/</c> prints in a date pattern.</summary>
    public char DateSeparator { get; }

    /// <summary>The currency sign a string read as a number may start with.</summary>
    public char CurrencySign { get; }

    /// <summary>The language a <c>Language</c> value names (the reader takes only en-US and nl-NL); en-US when null.</summary>
    public static RdlLanguage Of(string? name) =>
        name is not null && name.Trim().Equals("nl-NL", StringComparison.OrdinalIgnoreCase) ? NlNl : EnUs;

    /// <summary>The month's full name (1 to 12).</summary>
    public string Month(int month) => _months[month - 1];

    /// <summary>The short date: en-US <c>M/d/yyyy</c>, nl-NL <c>d-M-yyyy</c>.</summary>
    public string ShortDate(DateTime value) =>
        _twelveHour
            ? Digits(value.Month) + DateSeparator + Digits(value.Day) + DateSeparator + Year(value)
            : Digits(value.Day) + DateSeparator + Digits(value.Month) + DateSeparator + Year(value);

    /// <summary>The long time: en-US <c>h:mm:ss AM</c>, nl-NL <c>HH:mm:ss</c>.</summary>
    public string LongTime(DateTime value)
    {
        if (!_twelveHour)
        {
            return Two(value.Hour) + ":" + Two(value.Minute) + ":" + Two(value.Second);
        }

        var hour = value.Hour % 12;
        return Digits(hour == 0 ? 12 : hour) + ":" + Two(value.Minute) + ":" + Two(value.Second) + (value.Hour < 12 ? " AM" : " PM");
    }

    public static string Two(int value) => value < 10 ? "0" + (char)('0' + value) : Digits(value);

    public static string Year(DateTime value) => Digits(value.Year).PadLeft(4, '0');

    private static string Digits(int value) => value.ToString(System.Globalization.NumberFormatInfo.InvariantInfo);
}
