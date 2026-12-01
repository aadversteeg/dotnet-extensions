using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Xml;
using Ave.Extensions.Documents.Core;

namespace Ave.Extensions.Documents.Rdl.Reading;

/// <summary>An attribute of the report definition's elements (no namespace or the report definition's).</summary>
internal sealed record RdlXmlAttribute(string Name, string Value, TextPosition Position);

/// <summary>
/// An element of the report definition's namespace, with its place and its text. Elements and attributes of other
/// namespaces (the designer's) are not in the tree: the reader skips them by rule.
/// </summary>
internal sealed class RdlXmlElement
{
    private readonly List<(int Offset, bool CData, int Start, int Length)> _chunks = [];
    private readonly StringBuilder _text = new();
    private readonly RdlXmlSource _source;

    public RdlXmlElement(RdlXmlSource source, string name, TextPosition position)
    {
        _source = source;
        Name = name;
        Position = position;
    }

    /// <summary>The local name.</summary>
    public string Name { get; }

    /// <summary>Where the element's start tag begins (its <c>&lt;</c>).</summary>
    public TextPosition Position { get; }

    /// <summary>The attributes, in file order.</summary>
    public List<RdlXmlAttribute> Attributes { get; } = [];

    /// <summary>The child elements of the report definition's namespace, in file order.</summary>
    public List<RdlXmlElement> Children { get; } = [];

    /// <summary>The element's own text (its text and CDATA children joined), entities decoded.</summary>
    public string Text => _text.ToString();

    /// <summary>Whether the element's own text holds more than white space.</summary>
    public bool HasText => Text.AsSpan().Trim().Length > 0;

    /// <summary>Whether the element lies deeper than <see cref="RdlInputLimits.MaxDepth"/>: it stands for the element at
    /// that place, which was not read (neither its attributes, its text nor its content).</summary>
    public bool TooDeep { get; init; }

    internal void AddText(string value, int offset, bool cdata)
    {
        _chunks.Add((offset, cdata, _text.Length, value.Length));
        _text.Append(value);
    }

    /// <summary>The place in the file of a character of <see cref="Text"/>: the line and column of the character as
    /// written, across entity references and line breaks; the element's place when it has no text.</summary>
    /// <param name="index">The index in <see cref="Text"/>.</param>
    /// <returns>The place.</returns>
    public TextPosition PositionOf(int index)
    {
        if (_chunks.Count == 0)
        {
            return Position;
        }

        var chunk = _chunks[^1];
        foreach (var candidate in _chunks)
        {
            if (index < candidate.Start + candidate.Length)
            {
                chunk = candidate;
                break;
            }
        }

        return _source.PositionAfter(chunk.Offset, chunk.CData, Math.Max(0, index - chunk.Start));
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

    /// <summary>The place of the character <paramref name="decoded"/> characters after the start of a text chunk at
    /// <paramref name="offset"/>, decoding entity references (outside CDATA) and line breaks as XML does.</summary>
    public TextPosition PositionAfter(int offset, bool cdata, int decoded)
    {
        var i = offset;
        var text = _text;
        while (decoded > 0 && i < text.Length)
        {
            var c = text[i];
            if (c == '\r')
            {
                i += i + 1 < text.Length && text[i + 1] == '\n' ? 2 : 1;
                decoded--;
            }
            else if (c == '&' && !cdata)
            {
                var end = text.IndexOf(';', i);
                if (end < 0)
                {
                    break;
                }

                var reference = text.AsSpan(i + 1, end - i - 1);
                // A character reference above U+FFFF decodes to two UTF-16 code units.
                var units = reference.Length > 1 && reference[0] == '#' && CodePointOf(reference) > 0xFFFF ? 2 : 1;
                if (decoded < units)
                {
                    break;
                }

                decoded -= units;
                i = end + 1;
            }
            else
            {
                i++;
                decoded--;
            }
        }

        return PositionAt(i);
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
            // Namespace declarations and attributes of other namespaces (the designer's) are skipped by rule.
            if (reader.NamespaceURI.Length == 0 || reader.NamespaceURI == rootNamespace)
            {
                element.Attributes.Add(new RdlXmlAttribute(reader.LocalName, reader.Value, new TextPosition(info.LineNumber, info.LinePosition)));
            }
        }
        while (reader.MoveToNextAttribute());

        reader.MoveToElement();
    }
}
