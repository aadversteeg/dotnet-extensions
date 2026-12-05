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

    // Names that must be unique, each with the place of its first use; compared exactly, case included.
    private readonly Dictionary<string, TextPosition> _itemNames = new(StringComparer.Ordinal);
    private readonly Dictionary<string, TextPosition> _groupNames = new(StringComparer.Ordinal);
    private readonly Dictionary<string, TextPosition> _declaredDataSets = new(StringComparer.Ordinal);
    private readonly Dictionary<string, TextPosition> _declaredParameters = new(StringComparer.Ordinal);
    private readonly Dictionary<string, TextPosition> _declaredImages = new(StringComparer.Ordinal);

    // Where the element being read stands: what its expressions may hold, and whether it is in a page section or a cell.
    private ExpressionContext _context = ExpressionContext.Body;
    private bool _inPageSection;
    private int _cellDepth;

    /// <summary>What an expression may hold where it stands (README.md, "Report definitions (RDL)").</summary>
    private enum ExpressionContext
    {
        /// <summary>The body: everything of the subset but an aggregate inside an aggregate.</summary>
        Body,

        /// <summary>A page header or footer: constants and parameters only.</summary>
        PageSection,

        /// <summary>A group expression, a filter expression or a filter value: no aggregate.</summary>
        NoAggregate,

        /// <summary>A parameter's default value: a constant, or nil.</summary>
        ParameterDefault,
    }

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

    /// <summary>The children of a list element (all of one name); refuses the others, and every attribute of the list.</summary>
    private List<RdlXmlElement> List(RdlXmlElement element, string name)
    {
        Attributes(element);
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

    /// <summary>The attributes the subset takes, by name; refuses the others (those of the XML Schema instance
    /// namespace too: only <see cref="DefaultValue"/> takes one).</summary>
    private Dictionary<string, RdlXmlAttribute> Attributes(RdlXmlElement element, params ReadOnlySpan<string> allowed)
    {
        var found = new Dictionary<string, RdlXmlAttribute>(StringComparer.Ordinal);
        foreach (var attribute in element.Attributes)
        {
            if (!attribute.IsSchemaInstance && allowed.Contains(attribute.Name))
            {
                found[attribute.Name] = attribute;
            }
            else
            {
                RefuseAttribute(element, attribute);
            }
        }

        return found;
    }

    private void RefuseAttribute(RdlXmlElement element, RdlXmlAttribute attribute) =>
        Problem(RdlErrorCodes.Unsupported.Element, $"The attribute '{InputQuote.Of(attribute.Name)}' of '{element.Name}' is outside the subset of RDL the reader takes.", attribute.Name, attribute.Position);

    /// <summary>Refuses the second use of a name that must be unique, at the second, naming the place of the first.</summary>
    private void Unique(Dictionary<string, TextPosition> seen, string what, string name, TextPosition position)
    {
        if (name.Length > 0 && !seen.TryAdd(name, position))
        {
            var first = seen[name];
            Problem(RdlErrorCodes.Invalid.Schema, $"The {what} name '{InputQuote.Of(name)}' is used a second time; the first is at line {first.Line}, column {first.Column}. Names are compared exactly, case included.", name, position);
        }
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
    /// <param name="element">The element that holds the value.</param>
    /// <param name="constant">Reads a constant (and reports its problem).</param>
    /// <param name="emptyIsAbsent">Whether an empty value is the same as an absent one.</param>
    /// <param name="constantOnly">When the subset takes a constant only: the end of the refusal's message.</param>
    /// <param name="constantCode">The code of that refusal; <see cref="RdlErrorCodes.Unsupported.Value"/> when null.</param>
    private RdlProperty<T>? Property<T>(RdlXmlElement element, Func<string, RdlXmlElement, (bool Ok, T Value)> constant, bool emptyIsAbsent = false, string? constantOnly = null, ErrorCode? constantCode = null)
    {
        var text = Leaf(element);
        if (RefusedWhiteBeforeEquals(text, element))
        {
            return null;
        }

        var start = RdlExpressionParser.ExpressionStart(text);
        if (start >= 0)
        {
            if (constantOnly is not null)
            {
                Problem(constantCode ?? RdlErrorCodes.Unsupported.Value, $"'{element.Name}' is an expression; {constantOnly}", text.Trim(), element.PositionOf(start), element.Name);
                return null;
            }

            var (expression, problem) = RdlExpressionParser.Parse(text, element.PositionOf);
            if (problem is not null)
            {
                Problem(problem.Code, problem.Message, problem.Value, element.PositionOf(problem.Index));
                return null;
            }

            if (OutOfPlace(expression!, element.PositionOf(start), text.Trim()))
            {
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

    private static bool IsExpression(string text) => RdlExpressionParser.ExpressionStart(text) >= 0 || WhiteBeforeEquals(text) >= 0;

    /// <summary>Where the <c>=</c> stands of a text whose first character that is not a space is a tab, a carriage return
    /// or a line feed, and whose first character that is not white space is <c>=</c>; -1 for any other text.</summary>
    private static int WhiteBeforeEquals(string text)
    {
        var index = 0;
        while (index < text.Length && text[index] == ' ')
        {
            index++;
        }

        if (index >= text.Length || text[index] is not ('\t' or '\r' or '\n'))
        {
            return -1;
        }

        while (index < text.Length && text[index] is ' ' or '\t' or '\r' or '\n')
        {
            index++;
        }

        return index < text.Length && text[index] == '=' ? index : -1;
    }

    /// <summary>Refuses a text that would be an expression after white space other than spaces: how RDL reads it is
    /// not measured.</summary>
    private bool RefusedWhiteBeforeEquals(string text, RdlXmlElement element)
    {
        var at = WhiteBeforeEquals(text);
        if (at < 0)
        {
            return false;
        }

        Problem(RdlErrorCodes.Unsupported.Expression, $"The value of '{element.Name}' has a tab or a line break before its '='; the subset takes an expression after spaces only.", text.Trim(), element.PositionOf(at));
        return true;
    }

    /// <summary>Refuses what an expression may not hold where it stands: an aggregate inside an aggregate anywhere; in a
    /// page section a field or an aggregate; in a group expression or a filter an aggregate; in a parameter's default
    /// any expression. Reports the first such node.</summary>
    private bool OutOfPlace(RdlExpression expression, TextPosition start, string text)
    {
        if (_context == ExpressionContext.ParameterDefault)
        {
            Problem(RdlErrorCodes.Unsupported.Expression, "A parameter's default value is an expression; the subset takes a constant or nil there.", text, start);
            return true;
        }

        if (FirstOutOfPlace(expression, insideAggregate: false) is not { } found)
        {
            return false;
        }

        Problem(RdlErrorCodes.Unsupported.Expression, found.Message, found.Value, found.Position);
        return true;
    }

    private (string Message, string Value, TextPosition Position)? FirstOutOfPlace(RdlExpression expression, bool insideAggregate)
    {
        switch (expression)
        {
            case RdlCall call when call.Function != RdlFunction.CStr:
                if (insideAggregate)
                {
                    return ($"An aggregate inside the argument of an aggregate is outside the expression subset.", call.Function.ToString(), call.Position);
                }

                if (_context == ExpressionContext.PageSection)
                {
                    return ($"An aggregate in a page header or footer is outside the expression subset: it takes constants and parameters there.", call.Function.ToString(), call.Position);
                }

                if (_context == ExpressionContext.NoAggregate)
                {
                    return ($"An aggregate in a group expression or a filter is outside the expression subset.", call.Function.ToString(), call.Position);
                }

                return call.Argument is null ? null : FirstOutOfPlace(call.Argument, insideAggregate: true);
            case RdlCall cstr:
                return cstr.Argument is null ? null : FirstOutOfPlace(cstr.Argument, insideAggregate);
            case RdlFieldReference field when _context == ExpressionContext.PageSection:
                return ($"A field in a page header or footer is outside the expression subset: it takes constants and parameters there.", field.Name, field.Position);
            case RdlNot not:
                return FirstOutOfPlace(not.Operand, insideAggregate);
            case RdlIIf iif:
                return FirstOutOfPlace(iif.Condition, insideAggregate) ?? FirstOutOfPlace(iif.WhenTrue, insideAggregate) ?? FirstOutOfPlace(iif.WhenFalse, insideAggregate);
            case RdlBinary binary:
                return FirstOutOfPlace(binary.Left, insideAggregate) ?? FirstOutOfPlace(binary.Right, insideAggregate);
            default:
                return null;
        }
    }

    /// <summary>A constant that RDL does not allow as an expression.</summary>
    private string Constant(RdlXmlElement element)
    {
        var text = Leaf(element);
        if (RefusedWhiteBeforeEquals(text, element))
        {
            return text;
        }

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
        if (amount < 0)
        {
            Problem(RdlErrorCodes.Invalid.Value, $"The size '{InputQuote.Of(trimmed)}' of '{element.Name}' is negative.", trimmed, element.TextPosition, element.Name);
            return (false, null!);
        }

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

    /// <summary>A font size: a size from 1 pt to 200 pt.</summary>
    private (bool Ok, RdlSize Value) FontSizeOf(string text, RdlXmlElement element)
    {
        var (ok, size) = SizeOf(text, element);
        if (ok && (size.Length.Points < 1 || size.Length.Points > 200))
        {
            Problem(RdlErrorCodes.Invalid.Value, $"The font size '{InputQuote.Of(size.Text)}' is outside 1 pt to 200 pt.", size.Text, element.TextPosition, element.Name);
            return (false, null!);
        }

        return (ok, size);
    }

    /// <summary>The languages the subset takes (for <c>Language</c> and <c>NumeralLanguage</c>), exactly as written.</summary>
    private static readonly string[] Languages = ["en-US", "nl-NL"];

    /// <summary>The formats the subset takes, exactly as written.</summary>
    private static readonly string[] Formats = ["n2", "n3", "n4", "f2", "yyyy-MM-dd", "MMMM yyyy", "MM-dd-yyyy", "dd/MM/yyyy"];

    private (bool Ok, string Value) LanguageOf(string text, RdlXmlElement element) => ExactlyOneOf(text, element, Languages);

    private (bool Ok, string Value) FormatOf(string text, RdlXmlElement element) => ExactlyOneOf(text, element, Formats);

    private (bool Ok, string Value) ExactlyOneOf(string text, RdlXmlElement element, string[] subset)
    {
        if (subset.Contains(text, StringComparer.Ordinal))
        {
            return (true, text);
        }

        Problem(RdlErrorCodes.Unsupported.Value, $"'{element.Name}' is '{InputQuote.Of(text)}'; the subset takes exactly {string.Join(", ", subset[..^1])} or {subset[^1]}.", text, element.TextPosition, element.Name);
        return (false, string.Empty);
    }

    /// <summary>A numeral variant: RDL has 1 to 7, the subset takes 1 and 2.</summary>
    private (bool Ok, int Value) NumeralVariantOf(string text, RdlXmlElement element)
    {
        var (ok, value) = IntegerOf(text, element, 1, 7);
        if (ok && value > 2)
        {
            Problem(RdlErrorCodes.Unsupported.Value, $"'{element.Name}' is {value}; the subset takes 1 and 2.", text.Trim(), element.TextPosition, element.Name);
            return (false, 0);
        }

        return (ok, value);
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

        if (element.Name == "BackgroundColor" && trimmed.Equals("Transparent", StringComparison.OrdinalIgnoreCase))
        {
            // Measured (data-background-transparent): ReportViewer refuses the report, "#00ffffff" being no valid
            // BackgroundColor. Not measured: Transparent as another colour (outside the subset below).
            Problem(RdlErrorCodes.Invalid.Value, $"The colour '{InputQuote.Of(trimmed)}' is not a valid {element.Name}; ReportViewer refuses the report.", trimmed, element.TextPosition, element.Name);
        }
        else if (RdlColors.SystemColors.Contains(trimmed) || trimmed.Equals("Transparent", StringComparison.OrdinalIgnoreCase)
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
