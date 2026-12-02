namespace Ave.Extensions.Documents.Typesetting.LineBreaking;

/// <summary>Which rules find the places where a line may end: the Unicode Line Breaking Algorithm as published, the same
/// with the departures Chromium's print shows, or ReportViewer's table.</summary>
public enum LineBreakTailoring
{
    /// <summary>UAX #14 with its default rules and no tailoring (<see cref="UnicodeLineBreaking"/>).</summary>
    None,

    /// <summary>UAX #14 with the departures of Chromium's line breaker (<see cref="ChromiumLineBreaking"/>).</summary>
    Chromium,

    /// <summary>ReportViewer's measured table (<see cref="ReportViewerLineBreaking"/>), not UAX #14; a soft hyphen's
    /// glyph is then expected as its hyphen wherever it stands, as the shaper's caller gives it.</summary>
    ReportViewer,
}
