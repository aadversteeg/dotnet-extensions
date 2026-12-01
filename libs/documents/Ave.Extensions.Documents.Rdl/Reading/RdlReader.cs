using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Ave.Extensions.Documents.Core;
using Ave.Extensions.Documents.Rdl.Expressions;
using Ave.Extensions.Documents.Rdl.Model;
using Ave.Extensions.ErrorPaths;
using Ave.Extensions.Functional;

namespace Ave.Extensions.Documents.Rdl.Reading;

/// <summary>
/// Reads the tree of a report definition into the model: the subset with effect, the elements skipped by rule, and a
/// problem for everything else, each at its place. The whole file is read before the references are checked, so every
/// problem of the file is found in one pass; they come back in file order.
/// </summary>
internal sealed partial class RdlReader
{
    /// <summary>Elements skipped by rule wherever they stand: no effect on the pages (README.md).</summary>
    private static readonly FrozenSet<string> SkippedEverywhere = new[]
    {
        "AutoRefresh", "Author", "Description", "DataElementName", "DataElementOutput", "DataElementStyle",
        "InteractiveHeight", "InteractiveWidth", "Prompt", "ColumnSpacing",
    }.ToFrozenSet(StringComparer.Ordinal);

    private readonly string _sourceName;
    private readonly List<(TextPosition Position, int Order, Error Error)> _problems = [];

    // What the reference check needs, gathered while reading.
    private readonly List<(RdlExpression Expression, Scope Scope)> _expressions = [];
    private readonly List<(string Name, TextPosition Position)> _dataSetNames = [];
    private readonly List<(string Name, TextPosition Position)> _imageNames = [];
    private readonly Dictionary<string, string?> _tablixDataSets = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string?> _groupDataSets = new(StringComparer.Ordinal);
    private Scope _scope = new(null, null);

    /// <summary>The dataset an expression's fields come from without an aggregate scope: that of the tablix that holds
    /// it (<see cref="Tablix"/>, its name), or of the dataset whose filter it is (<see cref="DataSet"/>).</summary>
    private sealed record Scope(TablixScope? Tablix, string? DataSet);

    private sealed record TablixScope(string? DataSetName);

    private RdlReader(string sourceName) => _sourceName = sourceName;

    /// <summary>Reads a report definition's text.</summary>
    public static Result<RdlReport, Error> Read(string text, string sourceName)
    {
        var reader = new RdlReader(sourceName);
        var report = reader.ReadText(text);
        return reader._problems.Count == 0 && report is not null
            ? Result<RdlReport, Error>.Success(report)
            : Result<RdlReport, Error>.Failure(DiagnosticLimits.Aggregate([.. reader._problems.OrderBy(problem => problem.Position.Line).ThenBy(problem => problem.Position.Column).ThenBy(problem => problem.Order).Select(problem => problem.Error)]));
    }

    /// <summary>A problem found before the text is read (its bytes), as the one error of a failed parse.</summary>
    public static Result<RdlReport, Error> Fail(string sourceName, ErrorCode code, string message, string value, TextPosition position)
    {
        var reader = new RdlReader(sourceName);
        reader.Problem(code, message, value, position);
        return Result<RdlReport, Error>.Failure(reader._problems[0].Error);
    }

    private RdlReport? ReadText(string text)
    {
        var (root, rootNamespace, problem) = RdlXmlReader.Read(text);
        if (problem is { } xml)
        {
            Problem(RdlErrorCodes.Invalid.Xml, xml.Message, xml.Value, xml.Position);
            return null;
        }

        if (root is null)
        {
            Problem(RdlErrorCodes.Invalid.Xml, "The file has no root element.", string.Empty, TextPosition.Start);
            return null;
        }

        if (root.Name != "Report" || rootNamespace != RdlXmlReader.Namespace)
        {
            var found = rootNamespace.Length == 0 ? "no namespace" : $"the namespace '{InputQuote.Of(rootNamespace)}'";
            Problem(RdlErrorCodes.Invalid.Schema, $"The root element is '{InputQuote.Of(root.Name)}' in {found}; a report definition of schema 2008/01 is 'Report' in the namespace '{RdlXmlReader.Namespace}'.", rootNamespace, root.Position);
            return null;
        }

        var report = Report(root);
        CheckReferences(report);
        return report;
    }

    private void Problem(ErrorCode code, string message, string value, TextPosition position, string? property = null)
    {
        var error = new Error(code, message).With(ErrorMetadataKeys.Value, InputQuote.Data(value));
        if (property is not null)
        {
            error = error.With(ErrorMetadataKeys.Property, property);
        }

        _problems.Add((position, _problems.Count, error.WithSource(_sourceName, position)));
    }

    // ---- The tree: children, attributes, leaves -------------------------------------------------------------------

    /// <summary>Whether a child is skipped by rule under its parent.</summary>
    private bool Skipped(RdlXmlElement parent, RdlXmlElement child)
    {
        if (SkippedEverywhere.Contains(child.Name) || (parent.Name == "Report" && child.Name == "DataSources") || (parent.Name == "DataSet" && child.Name == "Query"))
        {
            return true;
        }

        if (child.Name == "Columns" && !child.TooDeep)
        {
            // Columns with value 1 is skipped (one column is what a report without the element has).
            var text = Leaf(child).Trim();
            if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var columns) || columns < 1)
            {
                Problem(RdlErrorCodes.Invalid.Value, $"Columns is '{InputQuote.Of(text)}'; it takes a whole number of at least 1.", text, child.TextPosition, "Columns");
            }
            else if (columns > 1)
            {
                Problem(RdlErrorCodes.Unsupported.Value, $"Columns is {columns}; the reader takes one column of pages only.", text, child.TextPosition, "Columns");
            }

            return true;
        }

        return false;
    }

    /// <summary>Refuses an element outside the subset (or past the depth limit).</summary>
    private void Refuse(RdlXmlElement parent, RdlXmlElement child, string? why = null)
    {
        if (child.TooDeep)
        {
            Problem(RdlErrorCodes.Unsupported.Element, $"The element '{InputQuote.Of(child.Name)}' lies deeper than {RdlInputLimits.MaxDepth} levels; the reader does not read it.", child.Name, child.Position);
            return;
        }

        Problem(RdlErrorCodes.Unsupported.Element, why ?? $"The element '{InputQuote.Of(child.Name)}' in '{parent.Name}' is outside the subset of RDL the reader takes.", child.Name, child.Position);
    }

    /// <summary>The children of an element that the subset takes once each, by name; refuses the others (and text where
    /// elements are expected), skips those skipped by rule, and reports a second one of a name.</summary>
    private Dictionary<string, RdlXmlElement> Children(RdlXmlElement element, params ReadOnlySpan<string> allowed)
    {
        CheckNoText(element);
        var found = new Dictionary<string, RdlXmlElement>(StringComparer.Ordinal);
        foreach (var child in element.Children)
        {
            if (Skipped(element, child))
            {
                continue;
            }

            if (!child.TooDeep && allowed.Contains(child.Name))
            {
                if (!found.TryAdd(child.Name, child))
                {
                    Problem(RdlErrorCodes.Invalid.Schema, $"'{element.Name}' has a second '{child.Name}'; the schema allows one.", child.Name, child.Position);
                }
            }
            else
            {
                Refuse(element, child);
            }
        }

        return found;
    }

    /// <summary>The children of a list element (all of one name); refuses the others.</summary>
    private List<RdlXmlElement> List(RdlXmlElement element, string name)
    {
        CheckNoText(element);
        var found = new List<RdlXmlElement>();
        foreach (var child in element.Children)
        {
            if (Skipped(element, child))
            {
                continue;
            }

            if (!child.TooDeep && child.Name == name)
            {
                found.Add(child);
            }
            else
            {
                Refuse(element, child);
            }
        }

        return found;
    }

    private void CheckNoText(RdlXmlElement element)
    {
        if (element.HasText)
        {
            var text = element.Text.Trim();
            Problem(RdlErrorCodes.Invalid.Schema, $"'{element.Name}' holds the text '{InputQuote.Of(text)}' where the schema has elements only.", text, element.TextPosition);
        }
    }

    /// <summary>The attributes the subset takes, by name; refuses the others.</summary>
    private Dictionary<string, RdlXmlAttribute> Attributes(RdlXmlElement element, params ReadOnlySpan<string> allowed)
    {
        var found = new Dictionary<string, RdlXmlAttribute>(StringComparer.Ordinal);
        foreach (var attribute in element.Attributes)
        {
            if (allowed.Contains(attribute.Name))
            {
                found[attribute.Name] = attribute;
            }
            else
            {
                Problem(RdlErrorCodes.Unsupported.Element, $"The attribute '{InputQuote.Of(attribute.Name)}' of '{element.Name}' is outside the subset of RDL the reader takes.", attribute.Name, attribute.Position);
            }
        }

        return found;
    }

    /// <summary>The Name attribute an element must have (and no other attribute).</summary>
    private (string Name, TextPosition Position) NameOf(RdlXmlElement element)
    {
        var attributes = Attributes(element, "Name");
        if (attributes.TryGetValue("Name", out var name) && name.Value.Length > 0)
        {
            return (name.Value, name.Position);
        }

        Problem(RdlErrorCodes.Invalid.Schema, $"'{element.Name}' has no Name attribute; the schema requires one.", "Name", element.Position);
        return (string.Empty, element.Position);
    }

    /// <summary>A child the schema requires; reports it missing.</summary>
    private RdlXmlElement? Required(RdlXmlElement element, Dictionary<string, RdlXmlElement> children, string name)
    {
        if (children.TryGetValue(name, out var child))
        {
            return child;
        }

        Problem(RdlErrorCodes.Invalid.Schema, $"'{element.Name}' has no '{name}' element; the schema requires one.", name, element.Position);
        return null;
    }

    /// <summary>The text of an element that holds text only.</summary>
    private string Leaf(RdlXmlElement element)
    {
        if (element.Children.Count > 0)
        {
            var child = element.Children[0];
            Problem(RdlErrorCodes.Invalid.Schema, $"'{element.Name}' holds the element '{InputQuote.Of(child.Name)}' where the schema has text only.", child.Name, child.Position);
        }

        if (element.Attributes.Count > 0)
        {
            Attributes(element);
        }

        return element.Text;
    }

    // ---- Values -------------------------------------------------------------------------------------------------

    /// <summary>A value that may be an expression: the parsed expression (recorded for the reference check), else the
    /// constant; null when it has a problem (reported) or is empty and <paramref name="emptyIsAbsent"/>.</summary>
    private RdlProperty<T>? Property<T>(RdlXmlElement element, Func<string, RdlXmlElement, (bool Ok, T Value)> constant, bool emptyIsAbsent = false)
    {
        var text = Leaf(element);
        var start = RdlExpressionParser.ExpressionStart(text);
        if (start >= 0)
        {
            var (expression, problem) = RdlExpressionParser.Parse(text, element.PositionOf);
            if (problem is not null)
            {
                Problem(problem.Code, problem.Message, problem.Value, element.PositionOf(problem.Index));
                return null;
            }

            _expressions.Add((expression!, _scope));
            return new RdlProperty<T>(default!, expression, text, element.PositionOf(start));
        }

        if (emptyIsAbsent && text.AsSpan().Trim().Length == 0)
        {
            return null;
        }

        var (ok, value) = constant(text, element);
        return ok ? new RdlProperty<T>(value, null, text, element.TextPosition) : null;
    }

    private static (bool, string) Text(string text, RdlXmlElement element) => (true, text);

    private static bool IsExpression(string text) => RdlExpressionParser.ExpressionStart(text) >= 0;

    /// <summary>A constant that RDL does not allow as an expression.</summary>
    private string Constant(RdlXmlElement element)
    {
        var text = Leaf(element);
        if (IsExpression(text))
        {
            Problem(RdlErrorCodes.Invalid.Value, $"'{element.Name}' cannot be an expression in RDL.", text, element.TextPosition, element.Name);
        }

        return text;
    }

    private RdlSize? Size(RdlXmlElement? element)
    {
        if (element is null)
        {
            return null;
        }

        var text = Constant(element);
        return IsExpression(text) ? null : SizeOf(text, element).Value;
    }

    private (bool Ok, RdlSize Value) SizeOf(string text, RdlXmlElement element)
    {
        var trimmed = text.Trim();
        var unitStart = trimmed.Length;
        while (unitStart > 0 && char.IsAsciiLetter(trimmed[unitStart - 1]))
        {
            unitStart--;
        }

        var number = trimmed[..unitStart];
        var unit = trimmed[unitStart..].ToLowerInvariant();
        var valid = number.Length > 0
            && number.All(c => char.IsAsciiDigit(c) || c is '.' or '-' or '+')
            && double.TryParse(number, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value)
            && double.IsFinite(value);
        if (!valid || unit.Length == 0)
        {
            Problem(RdlErrorCodes.Invalid.Value, unit.Length == 0 && valid
                ? $"The size '{InputQuote.Of(trimmed)}' of '{element.Name}' has no unit; RDL sizes take cm, mm, in or pt."
                : $"'{InputQuote.Of(trimmed)}' is not a size; RDL sizes are a number and a unit (cm, mm, in, pt).", trimmed, element.TextPosition, element.Name);
            return (false, null!);
        }

        double.TryParse(number, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var amount);
        Length? length = unit switch
        {
            "pt" => Length.FromPoints(amount),
            "in" => Length.FromPoints(amount * 72),
            "cm" => Length.FromCentimetres(amount),
            "mm" => Length.FromMillimetres(amount),
            _ => null,
        };
        if (length is not { } points)
        {
            if (unit == "pc")
            {
                Problem(RdlErrorCodes.Unsupported.Value, $"The size '{InputQuote.Of(trimmed)}' of '{element.Name}' is in picas; the reader takes cm, mm, in and pt.", trimmed, element.TextPosition, element.Name);
            }
            else
            {
                Problem(RdlErrorCodes.Invalid.Value, $"The size '{InputQuote.Of(trimmed)}' of '{element.Name}' has the unit '{InputQuote.Of(unit)}', which RDL does not know.", trimmed, element.TextPosition, element.Name);
            }

            return (false, null!);
        }

        return (true, new RdlSize(trimmed, points, element.TextPosition));
    }

    private bool? Boolean(RdlXmlElement? element)
    {
        if (element is null)
        {
            return null;
        }

        var text = Constant(element);
        if (IsExpression(text))
        {
            return null;
        }

        var (ok, value) = BooleanOf(text, element);
        return ok ? value : null;
    }

    private (bool Ok, bool Value) BooleanOf(string text, RdlXmlElement element)
    {
        var trimmed = text.Trim();
        if (trimmed.Equals("true", StringComparison.OrdinalIgnoreCase))
        {
            return (true, true);
        }

        if (trimmed.Equals("false", StringComparison.OrdinalIgnoreCase))
        {
            return (true, false);
        }

        Problem(RdlErrorCodes.Invalid.Value, $"'{element.Name}' is '{InputQuote.Of(trimmed)}'; it takes true or false.", trimmed, element.TextPosition, element.Name);
        return (false, false);
    }

    private int? Integer(RdlXmlElement? element, int least, int most)
    {
        if (element is null)
        {
            return null;
        }

        var text = Constant(element);
        if (IsExpression(text))
        {
            return null;
        }

        var (ok, value) = IntegerOf(text, element, least, most);
        return ok ? value : null;
    }

    private (bool Ok, int Value) IntegerOf(string text, RdlXmlElement element, int least, int most)
    {
        var trimmed = text.Trim();
        if (int.TryParse(trimmed, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value) && value >= least && value <= most)
        {
            return (true, value);
        }

        Problem(RdlErrorCodes.Invalid.Value, $"'{element.Name}' is '{InputQuote.Of(trimmed)}'; it takes a whole number from {least} to {most}.", trimmed, element.TextPosition, element.Name);
        return (false, 0);
    }

    /// <summary>One of an element's words: the subset's give their value, the other words RDL has for the element are
    /// <see cref="RdlErrorCodes.Unsupported.Value"/>, any other text <see cref="RdlErrorCodes.Invalid.Value"/>. Words are
    /// matched without regard to case.</summary>
    private (bool Ok, T Value) WordOf<T>(string text, RdlXmlElement element, (string Word, T Value)[] subset, string[] others)
    {
        var trimmed = text.Trim();
        foreach (var (word, value) in subset)
        {
            if (trimmed.Equals(word, StringComparison.OrdinalIgnoreCase))
            {
                return (true, value);
            }
        }

        if (others.Any(word => trimmed.Equals(word, StringComparison.OrdinalIgnoreCase)))
        {
            Problem(RdlErrorCodes.Unsupported.Value, $"'{element.Name}' is '{InputQuote.Of(trimmed)}'; the reader takes {Words(subset)}.", trimmed, element.TextPosition, element.Name);
        }
        else
        {
            Problem(RdlErrorCodes.Invalid.Value, $"'{element.Name}' is '{InputQuote.Of(trimmed)}', which is not one of its words in RDL.", trimmed, element.TextPosition, element.Name);
        }

        return (false, default!);
    }

    private static string Words<T>((string Word, T Value)[] subset) =>
        subset.Length == 1 ? subset[0].Word : string.Join(", ", subset[..^1].Select(item => item.Word)) + " and " + subset[^1].Word;

    private T? Word<T>(RdlXmlElement? element, (string Word, T Value)[] subset, string[] others)
        where T : struct
    {
        if (element is null)
        {
            return null;
        }

        var text = Constant(element);
        if (IsExpression(text))
        {
            return null;
        }

        var (ok, value) = WordOf(text, element, subset, others);
        return ok ? value : null;
    }

    private (bool Ok, RdlColor Value) ColorOf(string text, RdlXmlElement element)
    {
        var trimmed = text.Trim();
        if (RdlColors.Named.TryGetValue(trimmed, out var named))
        {
            return (true, new RdlColor(trimmed, named));
        }

        if (RdlColors.Hex(trimmed) is { } hex)
        {
            return (true, new RdlColor(trimmed, hex));
        }

        if (RdlColors.SystemColors.Contains(trimmed) || trimmed.Equals("Transparent", StringComparison.OrdinalIgnoreCase)
            || (trimmed.Length == 9 && trimmed[0] == '#' && trimmed.AsSpan(1).ContainsOnlyHex()))
        {
            Problem(RdlErrorCodes.Unsupported.Value, $"The colour '{InputQuote.Of(trimmed)}' of '{element.Name}' is outside the subset: it takes RDL's named colours with a fixed value and #RRGGBB.", trimmed, element.TextPosition, element.Name);
        }
        else
        {
            Problem(RdlErrorCodes.Invalid.Value, $"'{InputQuote.Of(trimmed)}' is not a colour of RDL (a known colour name or #RRGGBB).", trimmed, element.TextPosition, element.Name);
        }

        return (false, null!);
    }
}

file static class HexExtensions
{
    public static bool ContainsOnlyHex(this ReadOnlySpan<char> text)
    {
        foreach (var c in text)
        {
            if (!char.IsAsciiHexDigit(c))
            {
                return false;
            }
        }

        return true;
    }
}
