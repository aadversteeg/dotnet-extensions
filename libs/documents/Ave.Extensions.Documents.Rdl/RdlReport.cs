using System;
using System.Text;
using Ave.Extensions.Documents.Core;
using Ave.Extensions.Documents.Rdl.Model;
using Ave.Extensions.Documents.Rdl.Reading;
using Ave.Extensions.ErrorPaths;
using Ave.Extensions.Functional;

namespace Ave.Extensions.Documents.Rdl;

/// <summary>
/// A report definition in RDL (schema 2008/01, the <c>.rdlc</c> files), read: the subset the reader takes (README.md,
/// "Report definitions (RDL)"), every expression parsed, every name it uses checked against what the report declares.
/// Everything outside the subset is refused, never ignored, except the parts skipped by rule, which have no effect on
/// the pages.
/// </summary>
public sealed class RdlReport
{
    internal RdlReport(
        string sourceName,
        TextPosition position,
        RdlBody? body,
        RdlSize? width,
        RdlPage? page,
        bool? consumeContainerWhitespace,
        RdlProperty<string>? language,
        ValueList<RdlEmbeddedImage> embeddedImages,
        ValueList<RdlDataSetDefinition> dataSets,
        ValueList<RdlReportParameter> parameters)
    {
        SourceName = sourceName;
        Position = position;
        Body = body!;
        Width = width!;
        Page = page;
        ConsumeContainerWhitespace = consumeContainerWhitespace;
        Language = language;
        EmbeddedImages = embeddedImages;
        DataSets = dataSets;
        Parameters = parameters;
    }

    internal string SourceName { get; }

    internal TextPosition Position { get; }

    internal RdlBody Body { get; }

    internal RdlSize Width { get; }

    internal RdlPage? Page { get; }

    internal bool? ConsumeContainerWhitespace { get; }

    internal RdlProperty<string>? Language { get; }

    internal ValueList<RdlEmbeddedImage> EmbeddedImages { get; }

    internal ValueList<RdlDataSetDefinition> DataSets { get; }

    internal ValueList<RdlReportParameter> Parameters { get; }

    /// <summary>
    /// Reads a report definition from its text. Every problem of the file comes back together, in file order, each at
    /// its place (<see cref="ErrorMetadataKeys.SourceLine"/>, <see cref="ErrorMetadataKeys.SourceColumn"/>): one error, or
    /// an aggregate of them (<see cref="DiagnosticLimits.Aggregate"/>).
    /// </summary>
    /// <param name="text">The file's text.</param>
    /// <param name="sourceName">The file's name, for the errors (<see cref="ErrorMetadataKeys.SourceFile"/>); empty when
    /// null.</param>
    /// <returns>The report, or the errors under <see cref="RdlErrorCodes"/>.</returns>
    public static Result<RdlReport, Error> Parse(string text, string? sourceName = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        return RdlReader.Read(text.StartsWith('﻿') ? text[1..] : text, sourceName ?? string.Empty);
    }

    /// <summary>
    /// Reads a report definition from its bytes: UTF-8, or UTF-16 with a byte order mark or in the order its first
    /// character shows; an XML declaration's encoding must say the same (<c>UTF-8</c> or <c>UTF-16</c>). Other encodings,
    /// and bytes that are not valid in theirs, are <see cref="RdlErrorCodes.Invalid.Xml"/>.
    /// </summary>
    /// <param name="bytes">The file's bytes.</param>
    /// <param name="sourceName">The file's name, for the errors; empty when null.</param>
    /// <returns>The report, or the errors under <see cref="RdlErrorCodes"/>.</returns>
    public static Result<RdlReport, Error> Parse(ReadOnlyMemory<byte> bytes, string? sourceName = null)
    {
        var name = sourceName ?? string.Empty;
        var span = bytes.Span;
        Encoding encoding;
        var skip = 0;
        if (span.StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]))
        {
            (encoding, skip) = (new UTF8Encoding(false, true), 3);
        }
        else if (span.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xFE, 0x00, 0x00]) || span.StartsWith((ReadOnlySpan<byte>)[0x00, 0x00, 0xFE, 0xFF]))
        {
            return RdlReader.Fail(name, RdlErrorCodes.Invalid.Xml, "The bytes are UTF-32; the reader reads UTF-8 and UTF-16.", "UTF-32", TextPosition.Start);
        }
        else if (span.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xFE]) || (span.Length >= 2 && span[0] == (byte)'<' && span[1] == 0))
        {
            (encoding, skip) = (new UnicodeEncoding(false, false, true), span[0] == 0xFF ? 2 : 0);
        }
        else if (span.StartsWith((ReadOnlySpan<byte>)[0xFE, 0xFF]) || (span.Length >= 2 && span[0] == 0 && span[1] == (byte)'<'))
        {
            (encoding, skip) = (new UnicodeEncoding(true, false, true), span[0] == 0xFE ? 2 : 0);
        }
        else
        {
            encoding = new UTF8Encoding(false, true);
        }

        string text;
        try
        {
            text = encoding.GetString(span[skip..]);
        }
        catch (DecoderFallbackException failure)
        {
            var label = encoding is UnicodeEncoding ? "UTF-16" : "UTF-8";
            return RdlReader.Fail(name, RdlErrorCodes.Invalid.Xml, $"The bytes are not valid {label} (at byte {failure.Index + skip}); the reader reads UTF-8 and UTF-16.", label, TextPosition.Start);
        }

        if (DeclaredEncoding(text) is { } declared)
        {
            var label = declared.Label.ToUpperInvariant();
            var utf16 = encoding is UnicodeEncoding;
            if (label is not ("UTF-8" or "UTF-16"))
            {
                return RdlReader.Fail(name, RdlErrorCodes.Invalid.Xml, $"The XML declaration says the encoding '{InputQuote.Of(declared.Label)}'; the reader reads UTF-8 and UTF-16.", declared.Label, declared.Position);
            }

            if ((label == "UTF-16") != utf16)
            {
                return RdlReader.Fail(name, RdlErrorCodes.Invalid.Xml, $"The XML declaration says the encoding '{InputQuote.Of(declared.Label)}', but the bytes are {(utf16 ? "UTF-16" : "UTF-8")}.", declared.Label, declared.Position);
            }
        }

        return RdlReader.Read(text, name);
    }

    /// <summary>The encoding an XML declaration at the start of the text names, and the place of its label.</summary>
    private static (string Label, TextPosition Position)? DeclaredEncoding(string text)
    {
        if (!text.StartsWith("<?xml", StringComparison.Ordinal))
        {
            return null;
        }

        var end = text.IndexOf("?>", StringComparison.Ordinal);
        var declaration = end < 0 ? text : text[..end];
        var at = declaration.IndexOf("encoding", StringComparison.Ordinal);
        if (at < 0)
        {
            return null;
        }

        var quote = declaration.IndexOfAny(['"', '\''], at);
        if (quote < 0)
        {
            return null;
        }

        var close = declaration.IndexOf(declaration[quote], quote + 1);
        if (close < 0)
        {
            return null;
        }

        var lineStart = declaration.LastIndexOfAny(['\r', '\n'], quote) + 1;
        var line = 1 + declaration.AsSpan(0, quote).Count('\n') + (declaration.Contains('\n') ? 0 : declaration.AsSpan(0, quote).Count('\r'));
        return (declaration[(quote + 1)..close], new TextPosition(line, quote + 2 - lineStart));
    }
}
