using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Xml;
using Ave.Extensions.Documents.Core;

namespace Ave.Extensions.Documents.Rdl.Reading;

/// <summary>An attribute of the report definition's elements: in no namespace or the report definition's, or in the
/// XML Schema instance namespace (<see cref="IsSchemaInstance"/>, named with its prefix), which the reader judges itself.</summary>
internal sealed record RdlXmlAttribute(string Name, string Value, TextPosition Position, bool IsSchemaInstance = false);

/// <summary>
/// An element of the report definition's namespace, with its place and its text. Elements and attributes of other
/// namespaces (the designer's) are not in the tree: the reader skips them by rule.
/// </summary>
internal sealed class RdlXmlElement
{
    private readonly List<(int Offset, bool CData, int Start, int Length)> _chunks = [];
    private readonly List<int[]?> _offsets = [];
    private readonly StringBuilder _text = new();
    private string? _textValue;
    private readonly RdlXmlSource _source;

    public RdlXmlElement(RdlXmlSource source, string name, TextPosition position)
    {
        _source = source;
        Name = name;
        Position = position;
    }

    /// <summary>The text of the file the element is in.</summary>
    public RdlXmlSource Source => _source;

    /// <summary>The local name.</summary>
    public string Name { get; }

    /// <summary>Where the element's start tag begins (its <c>&lt;</c>).</summary>
    public TextPosition Position { get; }

    /// <summary>The attributes, in file order.</summary>
    public List<RdlXmlAttribute> Attributes { get; } = [];

    /// <summary>The child elements of the report definition's namespace, in file order.</summary>
    public List<RdlXmlElement> Children { get; } = [];

    /// <summary>The element's own text (its text and CDATA children joined), entities decoded.</summary>
    public string Text => _textValue ??= _text.ToString();

    /// <summary>Whether the element's own text holds more than white space.</summary>
    public bool HasText => Text.AsSpan().Trim().Length > 0;

    /// <summary>Whether the element lies deeper than <see cref="RdlInputLimits.MaxDepth"/>: it stands for the element at
    /// that place, which was not read (neither its attributes, its text nor its content).</summary>
    public bool TooDeep { get; init; }

    internal void AddText(string value, int offset, bool cdata)
    {
        _chunks.Add((offset, cdata, _text.Length, value.Length));
        _offsets.Add(null);
        _text.Append(value);
        _textValue = null;
    }

    /// <summary>The place in the file of a character of <see cref="Text"/>: the line and column of the character as
    /// written, across entity references and line breaks; the element's place when it has no text.</summary>
    /// <remarks>Linear in the text in all: each text chunk's table of raw offsets is built once, on the first place
    /// asked in it; a place is then a search of the chunks and of the lines.</remarks>
    /// <param name="index">The index in <see cref="Text"/>.</param>
    /// <returns>The place.</returns>
    public TextPosition PositionOf(int index)
    {
        if (_chunks.Count == 0)
        {
            return Position;
        }

        // The last chunk that starts at or before the index.
        int low = 0, high = _chunks.Count - 1;
        while (low < high)
        {
            var middle = (low + high + 1) / 2;
            if (_chunks[middle].Start <= index)
            {
                low = middle;
            }
            else
            {
                high = middle - 1;
            }
        }

        var chunk = _chunks[low];
        var offsets = _offsets[low] ??= _source.RawOffsets(chunk.Offset, chunk.CData, chunk.Length);
        return _source.PositionAt(offsets[Math.Clamp(index - chunk.Start, 0, chunk.Length)]);
    }

    /// <summary>The place of the first character of the text that is not white space; the element's place when there
    /// is none.</summary>
    public TextPosition TextPosition
    {
        get
        {
            var text = Text;
            var index = 0;
            while (index < text.Length && char.IsWhiteSpace(text[index]))
            {
                index++;
            }

            return index < text.Length ? PositionOf(index) : Position;
        }
    }
}

/// <summary>The text of a file and the start of each of its lines, to turn a line and column into an offset and back.</summary>
internal sealed class RdlXmlSource
{
    private readonly string _text;
    private readonly List<int> _lineStarts = [0];

    public RdlXmlSource(string text)
    {
        _text = text;
        // Line breaks as XML counts them: CR LF, CR and LF each end a line.
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == '\r')
            {
                if (i + 1 < text.Length && text[i + 1] == '\n')
                {
                    i++;
                }

                _lineStarts.Add(i + 1);
            }
            else if (text[i] == '\n')
            {
                _lineStarts.Add(i + 1);
            }
        }
    }

    /// <summary>The offset of a line and column (both 1-based).</summary>
    public int OffsetOf(int line, int column) =>
        line >= 1 && line <= _lineStarts.Count ? Math.Min(_text.Length, _lineStarts[line - 1] + Math.Max(0, column - 1)) : 0;

    /// <summary>The line and column of an offset.</summary>
    public TextPosition PositionAt(int offset)
    {
        var line = _lineStarts.BinarySearch(offset);
        if (line < 0)
        {
            line = ~line - 1;
        }

        return new TextPosition(line + 1, offset - _lineStarts[line] + 1);
    }

    /// <summary>The characters walked to build tables of raw offsets: the work the places of one parse cost.</summary>
    public long Steps { get; private set; }

    /// <summary>For a text chunk at <paramref name="offset"/> of <paramref name="length"/> decoded characters, the raw
    /// offset of each decoded character (and of the end), decoding entity references (outside CDATA) and line breaks
    /// as XML does; one walk over the chunk.</summary>
    public int[] RawOffsets(int offset, bool cdata, int length)
    {
        var offsets = new int[length + 1];
        var i = offset;
        var text = _text;
        var decoded = 0;
        while (decoded < length && i < text.Length)
        {
            Steps++;
            offsets[decoded] = i;
            var c = text[i];
            if (c == '\r')
            {
                i += i + 1 < text.Length && text[i + 1] == '\n' ? 2 : 1;
                decoded++;
            }
            else if (c == '&' && !cdata && text.IndexOf(';', i) is var end and > 0)
            {
                var reference = text.AsSpan(i + 1, end - i - 1);
                // A character reference above U+FFFF decodes to two UTF-16 code units, both at the reference.
                if (reference.Length > 1 && reference[0] == '#' && CodePointOf(reference) > 0xFFFF && decoded + 1 < length)
                {
                    offsets[++decoded] = i;
                }

                Steps += end - i;
                decoded++;
                i = end + 1;
            }
            else
            {
                i++;
                decoded++;
            }
        }

        for (; decoded <= length; decoded++)
        {
            offsets[decoded] = Math.Min(i, text.Length);
        }

        return offsets;
    }

    private static int CodePointOf(ReadOnlySpan<char> reference) =>
        reference.Length > 2 && reference[1] is 'x' or 'X'
            ? int.TryParse(reference[2..], System.Globalization.NumberStyles.HexNumber, null, out var hex) ? hex : 0
            : int.TryParse(reference[1..], out var value) ? value : 0;
}

/// <summary>
/// Reads a report definition's XML into a tree of its own elements with places (<see cref="RdlXmlElement"/>), without
/// recursion: well-formedness through <see cref="XmlReader"/>, no DTD, no external resources.
/// </summary>
internal static class RdlXmlReader
{
    /// <summary>The namespace of report definitions of schema 2008/01.</summary>
    public const string Namespace = "http://schemas.microsoft.com/sqlserver/reporting/2008/01/reportdefinition";

    /// <summary>The XML Schema instance namespace (<c>xsi:nil</c>).</summary>
    public const string SchemaInstanceNamespace = "http://www.w3.org/2001/XMLSchema-instance";

    /// <summary>Reads the tree, or the well-formedness problem (its message, the text found and the place).</summary>
    public static (RdlXmlElement? Root, string RootNamespace, (string Message, string Value, TextPosition Position)? Problem) Read(string text)
    {
        var source = new RdlXmlSource(text);
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            IgnoreComments = true,
            IgnoreProcessingInstructions = true,
            IgnoreWhitespace = false,
            CloseInput = true,
        };

        RdlXmlElement? root = null;
        var rootNamespace = string.Empty;
        var stack = new Stack<RdlXmlElement?>();
        try
        {
            using var reader = XmlReader.Create(new StringReader(text), settings);
            var info = (IXmlLineInfo)reader;
            var skipped = 0;
            while (reader.Read())
            {
                switch (reader.NodeType)
                {
                    case XmlNodeType.Element:
                    {
                        var empty = reader.IsEmptyElement;
                        var position = new TextPosition(info.LineNumber, Math.Max(1, info.LinePosition - 1));
                        RdlXmlElement? element = null;
                        if (root is null)
                        {
                            rootNamespace = reader.NamespaceURI;
                            root = element = new RdlXmlElement(source, reader.LocalName, position);
                        }
                        else if (skipped == 0 && stack.Peek() is { } parent && reader.NamespaceURI == rootNamespace)
                        {
                            if (stack.Count >= RdlInputLimits.MaxDepth)
                            {
                                parent.Children.Add(new RdlXmlElement(source, reader.LocalName, position) { TooDeep = true });
                            }
                            else
                            {
                                element = new RdlXmlElement(source, reader.LocalName, position);
                                parent.Children.Add(element);
                            }
                        }

                        if (element is not null)
                        {
                            AddAttributes(reader, info, element, rootNamespace);
                        }

                        if (!empty)
                        {
                            if (element is null)
                            {
                                skipped++;
                            }

                            stack.Push(element);
                        }

                        break;
                    }

                    case XmlNodeType.EndElement:
                        if (stack.Pop() is null)
                        {
                            skipped--;
                        }

                        break;
                    case XmlNodeType.Text or XmlNodeType.CDATA or XmlNodeType.Whitespace or XmlNodeType.SignificantWhitespace:
                        if (skipped == 0 && stack.Count > 0 && stack.Peek() is { } owner)
                        {
                            owner.AddText(reader.Value, source.OffsetOf(info.LineNumber, info.LinePosition), reader.NodeType == XmlNodeType.CDATA);
                        }

                        break;
                }
            }
        }
        catch (XmlException failure)
        {
            var position = new TextPosition(Math.Max(1, failure.LineNumber), Math.Max(1, failure.LinePosition));
            var offset = source.OffsetOf(position.Line, position.Column);
            var found = offset < text.Length ? text.Substring(offset, char.IsHighSurrogate(text[offset]) && offset + 1 < text.Length ? 2 : 1) : string.Empty;
            return (null, rootNamespace, ($"The file is not well-formed XML: {failure.Message}", found, position));
        }

        return (root, rootNamespace, null);
    }

    private static void AddAttributes(XmlReader reader, IXmlLineInfo info, RdlXmlElement element, string rootNamespace)
    {
        if (!reader.MoveToFirstAttribute())
        {
            return;
        }

        do
        {
            // Namespace declarations and attributes of other namespaces (the designer's) are skipped by rule; those of
            // the XML Schema instance namespace (xsi:nil) are kept for the reader to judge.
            if (reader.NamespaceURI.Length == 0 || reader.NamespaceURI == rootNamespace)
            {
                element.Attributes.Add(new RdlXmlAttribute(reader.LocalName, reader.Value, new TextPosition(info.LineNumber, info.LinePosition)));
            }
            else if (reader.NamespaceURI == SchemaInstanceNamespace)
            {
                element.Attributes.Add(new RdlXmlAttribute(reader.Name, reader.Value, new TextPosition(info.LineNumber, info.LinePosition), IsSchemaInstance: true));
            }
        }
        while (reader.MoveToNextAttribute());

        reader.MoveToElement();
    }
}
