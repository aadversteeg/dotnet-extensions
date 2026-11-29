using Ave.Extensions.Documents.Core;
using Ave.Extensions.ErrorPaths;
using Ave.Extensions.Functional;

namespace Ave.Extensions.Documents.Fonts.Tables;

/// <summary>The errors the table parsers report, built in one place so their messages and metadata agree.</summary>
internal static class FontParseErrors
{
    /// <summary>The table (or file) is shorter than a structure it contains.</summary>
    public static Result<T, Error> Truncated<T>(string table, long needed, int available) =>
        Result<T, Error>.Failure(
            new Error(
                    FontErrorCodes.Parse.Truncated,
                    $"Font table '{InputQuote.Of(table)}' needs {needed} bytes but has {available}.")
                .With(ErrorMetadataKeys.Table, table)
                .With(ErrorMetadataKeys.Offset, available));

    /// <summary>A glyph's data in 'glyf' is shorter than a structure it announces (its flags, coordinates or
    /// components); <paramref name="needed"/> and <paramref name="available"/> count bytes of that glyph.</summary>
    public static Result<T, Error> TruncatedGlyph<T>(int glyph, long needed, int available) =>
        Result<T, Error>.Failure(
            new Error(
                    FontErrorCodes.Parse.Truncated,
                    $"Glyph {glyph} in font table 'glyf' needs {needed} bytes but has {available}.")
                .With(ErrorMetadataKeys.Table, "glyf")
                .With(ErrorMetadataKeys.Offset, available));

    /// <summary>The table holds a value the OpenType specification does not allow.</summary>
    public static Result<T, Error> InvalidValue<T>(string table, string message, object value) =>
        Result<T, Error>.Failure(
            new Error(FontErrorCodes.Parse.InvalidValue, $"Font table '{InputQuote.Of(table)}': {message}")
                .With(ErrorMetadataKeys.Table, table)
                .With(ErrorMetadataKeys.Value, value.ToString() ?? string.Empty));

    /// <summary>A required table is absent.</summary>
    public static Result<T, Error> MissingTable<T>(string table) =>
        Result<T, Error>.Failure(
            new Error(FontErrorCodes.Parse.MissingTable, $"The font has no '{InputQuote.Of(table)}' table.")
                .With(ErrorMetadataKeys.Table, table));

    /// <summary>The file is a font format this reader does not read.</summary>
    public static Result<T, Error> UnsupportedFormat<T>(string message, string value) =>
        Result<T, Error>.Failure(
            new Error(FontErrorCodes.Parse.UnsupportedFormat, message)
                .With(ErrorMetadataKeys.Value, value));
}
