using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Ave.Extensions.Documents.Core;
using Ave.Extensions.Documents.Rdl.Expressions;
using Ave.Extensions.Documents.Rdl.Model;
using Ave.Extensions.Documents.Rdl.Reading;
using Ave.Extensions.ErrorPaths;
using Ave.Extensions.Functional;

namespace Ave.Extensions.Documents.Rdl.Evaluation;

/// <summary>
/// Evaluates a report definition against the caller's data (tools/reference/reportviewer/README.md, "What the reference
/// prints"): first the definition's constants and the data against the definition, every problem together; then every
/// item in definition order, tables expanded to their rows. A value expression that fails prints <c>#Error</c> with a
/// warning and the evaluation goes on; a <c>Hidden</c>, filter or group expression that fails ends it with an error.
/// </summary>
internal sealed class RdlEvaluator
{
    private readonly RdlReport _report;
    private readonly RdlLanguage _language;
    private readonly List<RdlWarning> _warnings = [];
    private readonly HashSet<(string Item, string Slot)> _warned = [];
    private readonly Dictionary<string, Source> _sources = new(StringComparer.Ordinal);
    private readonly Dictionary<string, RdlValue> _parameters = new(StringComparer.Ordinal);

    // An aggregate with a dataset scope gives the same value wherever it stands: computed once per call.
    private readonly Dictionary<RdlCall, (RdlValue Value, RdlFailure? Failure)> _scoped = new(ReferenceEqualityComparer.Instance);

    private long Steps { get; set; }

    private RdlEvaluator(RdlReport report)
    {
        _report = report;
        _language = RdlLanguage.Of(report.Language?.Value);
    }

    /// <summary>The rows of one dataset after its filters, each value at the index of its declared field.</summary>
    private sealed class Source(RdlDataSetDefinition definition, Dictionary<string, int> fields)
    {
        public RdlDataSetDefinition Definition { get; } = definition;

        public Dictionary<string, int> Fields { get; } = fields;

        public List<RdlValue[]> Rows { get; set; } = [];
    }

    /// <summary>Where an expression is evaluated: the dataset its fields come from, the rows its aggregates without scope
    /// cover, and the row a plain field reads (the first of those rows, or the detail row).</summary>
    private readonly record struct Context(Source? Source, IReadOnlyList<RdlValue[]> Rows)
    {
        public RdlValue[]? Current => Rows.Count > 0 ? Rows[0] : null;
    }

    /// <summary>An evaluation that cannot go on.</summary>
    private sealed class Fatal(Error error) : Exception(error.Message)
    {
        public Error Error { get; } = error;
    }

    public static RdlEvaluation Evaluate(RdlReport report, RdlData data)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(data);
        var evaluator = new RdlEvaluator(report);
        var problems = new List<Error>();
        evaluator.CheckConstants(problems);
        evaluator.CheckData(data, problems);
        if (problems.Count > 0)
        {
            return new RdlEvaluation(Result<RdlEvaluatedReport, Error>.Failure(DiagnosticLimits.Aggregate(problems)), [.. evaluator._warnings]) { Steps = evaluator.Steps };
        }

        try
        {
            var evaluated = evaluator.Run();
            return new RdlEvaluation(Result<RdlEvaluatedReport, Error>.Success(evaluated), [.. evaluator._warnings]) { Steps = evaluator.Steps };
        }
        catch (Fatal fatal)
        {
            return new RdlEvaluation(Result<RdlEvaluatedReport, Error>.Failure(fatal.Error), [.. evaluator._warnings]) { Steps = evaluator.Steps };
        }
    }

    private Error Problem(ErrorCode code, string message, string value, TextPosition? position)
    {
        var error = new Error(code, message).With(ErrorMetadataKeys.Value, InputQuote.Data(value));
        return position is { } place ? error.WithSource(_report.SourceName, place) : error.With(ErrorMetadataKeys.SourceFile, _report.SourceName);
    }

    // ---- Before evaluating: the definition's constants, the data ----------------------------------------------------

    /// <summary>A constant whole-number operation past its type's range is refused when the definition is compiled, as
    /// Visual Basic refuses it (<c>=2147483647 + 1</c>: BC30439, "Constant expression not representable in type
    /// 'Integer'").</summary>
    private void CheckConstants(List<Error> problems)
    {
        foreach (var (expression, _) in RdlExpressionWalk.All(_report))
        {
            Constant(expression, problems);
        }
    }

    /// <summary>The value and type (Int32 or Int64) of a constant whole-number expression; null for any other.</summary>
    private (long Value, bool Long)? Constant(RdlExpression expression, List<Error> problems)
    {
        Steps++;
        switch (expression)
        {
            case RdlIntegerLiteral literal:
                return (literal.Value, literal.Value is < int.MinValue or > int.MaxValue);
            case RdlNot not:
                return Constant(not.Operand, problems) is { } operand ? (~operand.Value, operand.Long) : null;
            case RdlBinary binary:
            {
                var left = Constant(binary.Left, problems);
                var right = Constant(binary.Right, problems);
                if (left is not { } a || right is not { } b || binary.Operator is not (RdlBinaryOperator.Add or RdlBinaryOperator.Subtract or RdlBinaryOperator.Multiply))
                {
                    return null;
                }

                Int128 x = a.Value, y = b.Value;
                var result = binary.Operator switch { RdlBinaryOperator.Add => x + y, RdlBinaryOperator.Subtract => x - y, _ => x * y };
                var isLong = a.Long || b.Long;
                if (isLong ? result < long.MinValue || result > long.MaxValue : result < int.MinValue || result > int.MaxValue)
                {
                    // Measured for Integer (BC30439); not measured for Long, refused the same way.
                    var type = isLong ? "Long" : "Integer";
                    problems.Add(Problem(RdlErrorCodes.Invalid.Expression, $"The constant expression is not representable in type '{type}'.", type, binary.OperatorPosition));
                    return null;
                }

                return ((long)result, isLong);
            }

            case RdlCall call:
                if (call.Argument is not null)
                {
                    Constant(call.Argument, problems);
                }

                return null;
            default:
                return null;
        }
    }

    private void CheckData(RdlData data, List<Error> problems)
    {
        var given = new Dictionary<string, RdlDataSet>(StringComparer.Ordinal);
        foreach (var dataSet in data.DataSets)
        {
            if (dataSet?.Name is null)
            {
                problems.Add(Problem(RdlErrorCodes.Data.DataSet, dataSet is null ? "The data gives a dataset that is null." : "The data gives a dataset without a name.", string.Empty, null));
            }
            else if (!given.TryAdd(dataSet.Name, dataSet))
            {
                problems.Add(Problem(RdlErrorCodes.Data.DataSet, $"The data gives the dataset '{InputQuote.Of(dataSet.Name)}' twice.", dataSet.Name, null));
            }
        }

        var used = RdlExpressionWalk.UsedDataSets(_report);
        foreach (var definition in _report.DataSets)
        {
            if (!given.TryGetValue(definition.Name, out var dataSet))
            {
                if (used.Contains(definition.Name))
                {
                    problems.Add(Problem(RdlErrorCodes.Data.DataSet, $"The report uses the dataset '{InputQuote.Of(definition.Name)}', which the data does not give.", definition.Name, definition.Position));
                }

                continue;
            }

            var columns = new Dictionary<string, int>(StringComparer.Ordinal);
            var complete = true;
            for (var i = 0; i < dataSet.Fields.Count; i++)
            {
                if (dataSet.Fields[i] is null)
                {
                    problems.Add(Problem(RdlErrorCodes.Data.Field, $"Column {i + 1} of the dataset '{InputQuote.Of(dataSet.Name)}' has no name.", string.Empty, definition.Position));
                    complete = false;
                }
                else if (!columns.TryAdd(dataSet.Fields[i], i))
                {
                    problems.Add(Problem(RdlErrorCodes.Data.Field, $"The dataset '{InputQuote.Of(dataSet.Name)}' names the column '{InputQuote.Of(dataSet.Fields[i])}' twice.", dataSet.Fields[i], definition.Position));
                    complete = false;
                }
            }

            for (var i = 0; i < dataSet.Rows.Count; i++)
            {
                if (dataSet.Rows[i].Count != dataSet.Fields.Count)
                {
                    problems.Add(Problem(RdlErrorCodes.Data.Row, $"Row {i + 1} of the dataset '{InputQuote.Of(dataSet.Name)}' has {dataSet.Rows[i].Count} values for {dataSet.Fields.Count} columns.", dataSet.Name, definition.Position));
                    complete = false;
                }
            }

            if (!complete)
            {
                continue;
            }

            var fields = new Dictionary<string, int>(StringComparer.Ordinal);
            var map = new int[definition.Fields.Count];
            for (var i = 0; i < definition.Fields.Count; i++)
            {
                var field = definition.Fields[i];
                fields[field.Name] = i;
                if (columns.TryGetValue(field.DataField, out var column))
                {
                    map[i] = column;
                }
                else
                {
                    map[i] = -1;
                    // The reference gives two warnings here (rsMissingFieldInDataSet, rsErrorReadingDataSetField); one does.
                    _warnings.Add(new RdlWarning(RdlWarningKind.MissingField, definition.Name, $"The dataset '{definition.Name}' declares the field '{field.Name}', which the data lacks; its value is null.", field.Position));
                }
            }

            var source = new Source(definition, fields);
            foreach (var row in dataSet.Rows)
            {
                source.Rows.Add([.. map.Select(column => column < 0 ? RdlValue.Null : row[column])]);
            }

            _sources[definition.Name] = source;
        }

        var declared = _report.Parameters.ToDictionary(parameter => parameter.Name, StringComparer.Ordinal);
        var values = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var parameter in data.Parameters)
        {
            if (parameter?.Name is null)
            {
                problems.Add(Problem(RdlErrorCodes.Data.Parameter, parameter is null ? "The data gives a parameter that is null." : "The data gives a parameter without a name.", string.Empty, null));
            }
            else if (!declared.ContainsKey(parameter.Name))
            {
                problems.Add(Problem(RdlErrorCodes.Data.Parameter, $"The data gives the parameter '{InputQuote.Of(parameter.Name)}', which the report does not declare.", parameter.Name, null));
            }
            else if (!values.TryAdd(parameter.Name, parameter.Value))
            {
                problems.Add(Problem(RdlErrorCodes.Data.Parameter, $"The data gives the parameter '{InputQuote.Of(parameter.Name)}' twice.", parameter.Name, declared[parameter.Name].Position));
            }
        }

        foreach (var parameter in _report.Parameters)
        {
            string? text;
            if (values.TryGetValue(parameter.Name, out var value))
            {
                text = value;
            }
            else if (parameter.DefaultValues is { Count: > 0 } defaults)
            {
                text = defaults[0]?.Value;
            }
            else
            {
                problems.Add(Problem(RdlErrorCodes.Data.Parameter, $"The parameter '{InputQuote.Of(parameter.Name)}' has no default and the data does not give it.", parameter.Name, parameter.Position));
                continue;
            }

            // Measured (data-parameter-*): a null and an empty text for a String parameter that is neither Nullable nor
            // AllowBlank are refused; an Integer may have spaces around its digits (not measured: tabs and other white
            // space around them, here taken as spaces are). Not measured: which of the two
            // properties refuses which (here Nullable the null, AllowBlank the empty text), the same checks on a default
            // value (here as on a given one); of several default values the first counts.
            if (text is null && parameter.Nullable != true)
            {
                problems.Add(Problem(RdlErrorCodes.Data.Parameter, $"The parameter '{InputQuote.Of(parameter.Name)}' is null, but it is not Nullable.", parameter.Name, parameter.Position));
            }
            else if (text is { Length: 0 } && parameter.DataType == RdlDataType.String && parameter.AllowBlank != true)
            {
                problems.Add(Problem(RdlErrorCodes.Data.Parameter, $"The parameter '{InputQuote.Of(parameter.Name)}' is empty, but it does not AllowBlank.", parameter.Name, parameter.Position));
            }
            else if (text is null)
            {
                _parameters[parameter.Name] = RdlValue.Null;
            }
            else if (parameter.DataType == RdlDataType.String)
            {
                _parameters[parameter.Name] = text;
            }
            else if (int.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite, NumberFormatInfo.InvariantInfo, out var number))
            {
                _parameters[parameter.Name] = number;
            }
            else
            {
                problems.Add(Problem(RdlErrorCodes.Data.Parameter, $"The value '{InputQuote.Of(text)}' of the Integer parameter '{InputQuote.Of(parameter.Name)}' is no whole number of 32 bits.", text, parameter.Position));
            }
        }
    }

    // ---- Evaluating ----------------------------------------------------------------------------------------------

    private RdlEvaluatedReport Run()
    {
        foreach (var source in _sources.Values)
        {
            source.Rows = Filter(source.Rows, source, source.Definition.Filters, "dataset", source.Definition.Name);
        }

        var none = new Context(null, []);
        var body = _report.DataSets.Count == 1 && _sources.TryGetValue(_report.DataSets[0].Name, out var only) ? new Context(only, only.Rows) : none;
        return new RdlEvaluatedReport(
            _report,
            Items(_report.Body.ReportItems, body),
            _report.Page?.PageHeader is { } header ? Items(header.ReportItems, none) : [],
            _report.Page?.PageFooter is { } footer ? Items(footer.ReportItems, none) : []);
    }

    private ValueList<RdlEvaluatedItem> Items(ValueList<RdlReportItem> items, Context context) => [.. items.Select(item => Item(item, context))];

    private RdlEvaluatedItem Item(RdlReportItem item, Context context)
    {
        if (item is RdlTablix tablix)
        {
            return Tablix(tablix);
        }

        var hiding = Hiding(item.Frame.Hidden, context, Kind(item), item.Frame.Name);
        if (hiding != RdlHiding.Shown)
        {
            return Hidden(item, hiding);
        }

        var background = Background(item.Frame, context);
        return item switch
        {
            RdlTextbox textbox => new RdlEvaluatedTextbox(textbox, hiding, background, [.. textbox.Paragraph.TextRuns.Select((run, index) => TextRun(run, index, textbox.Frame.Name, context))]),
            RdlRectangle rectangle => new RdlEvaluatedRectangle(rectangle, hiding, background, Items(rectangle.ReportItems, context)),
            RdlImage image => new RdlEvaluatedImage(image, hiding, background, ImageName(image, context)),
            RdlSubreport subreport => new RdlEvaluatedSubreport(subreport, hiding, background, [.. subreport.Parameters.Select(parameter => new RdlEvaluatedParameter(parameter.Name, Value(parameter.Value, context, subreport.Frame.Name, "parameter " + parameter.Name, $"The parameter '{parameter.Name}' of '{subreport.Frame.Name}'")))]),
            _ => throw new InvalidOperationException("Unknown report item " + item.GetType().Name),
        };
    }

    /// <summary>An item that does not show: kept in its place, nothing of it evaluated, so a failing expression inside it
    /// gives no warning (measured, <c>data-guessed-values</c>: a textbox hidden by <c>true</c> or <c>=True</c>).</summary>
    private static RdlEvaluatedItem Hidden(RdlReportItem item, RdlHiding hiding) =>
        item switch
        {
            RdlTextbox textbox => new RdlEvaluatedTextbox(textbox, hiding, null, []),
            RdlRectangle rectangle => new RdlEvaluatedRectangle(rectangle, hiding, null, []),
            RdlImage image => new RdlEvaluatedImage(image, hiding, null, null),
            RdlSubreport subreport => new RdlEvaluatedSubreport(subreport, hiding, null, []),
            RdlTablix tablix => new RdlEvaluatedTablix(tablix, hiding, null, [], []),
            _ => throw new InvalidOperationException("Unknown report item " + item.GetType().Name),
        };

    private static string Kind(RdlReportItem item) => item switch
    {
        RdlTextbox => "text box",
        RdlRectangle => "rectangle",
        RdlImage => "image",
        RdlSubreport => "subreport",
        _ => "tablix",
    };

    private RdlEvaluatedRun TextRun(RdlTextRun run, int index, string box, Context context)
    {
        if (!run.Value.IsExpression)
        {
            return new RdlEvaluatedRun(run, run.Value.Value, run.Value.Value, false);
        }

        try
        {
            var value = Evaluate(run.Value.Expression!, context);
            var language = RdlLanguage.Of(run.Style?.Language?.Value ?? _report.Language?.Value);
            return new RdlEvaluatedRun(run, value, RdlText.Print(value, run.Style?.Format?.Value, language), false);
        }
        catch (RdlFailure failure)
        {
            // Measured for a box of one run. Not measured: in a box of several runs the other runs still print.
            Warn(failure, box, "run " + index, $"The value of the text run {index + 1} of '{box}'", run.Value.Position);
            return new RdlEvaluatedRun(run, RdlValue.Null, "#Error", true);
        }
    }

    /// <summary>A value that may fail without ending the evaluation: null and a warning when it fails (not measured for
    /// an image's value and a subreport's parameter).</summary>
    private RdlValue Value(RdlProperty<string> property, Context context, string item, string slot, string what)
    {
        if (!property.IsExpression)
        {
            return property.Value;
        }

        try
        {
            return Evaluate(property.Expression!, context);
        }
        catch (RdlFailure failure)
        {
            Warn(failure, item, slot, what, property.Position);
            return RdlValue.Null;
        }
    }

    private string? ImageName(RdlImage image, Context context) =>
        Value(image.Value, context, image.Frame.Name, "image", $"The value of the image '{image.Frame.Name}'") is { IsNull: false } value ? RdlText.Convert(value, _language) : null;

    /// <summary>One warning per item and place in it (a text run, the image value, a subreport parameter, the
    /// background), however often the item repeats.</summary>
    private void Warn(RdlFailure failure, string item, string slot, string what, TextPosition position)
    {
        if (_warned.Add((item, slot)))
        {
            _warnings.Add(new RdlWarning(failure.Kind, item, $"{what} fails: {failure.Message}", position) { OfTextRun = slot.StartsWith("run ", StringComparison.Ordinal) });
        }
    }

    /// <summary>The background: a constant colour, or an expression's text read as a colour of the subset; a text that
    /// is no colour gives no fill and a warning (measured, "fill-colours"; <c>data-guessed-values</c>: <c>""</c> and
    /// <c>Transparent</c> too), a null no fill and no warning. Not measured: a system colour from an expression (here
    /// like any text that is no colour of the subset).</summary>
    private Color? Background(RdlItemFrame frame, Context context)
    {
        if (frame.Style?.BackgroundColor is not { } property)
        {
            return null;
        }

        if (!property.IsExpression)
        {
            return property.Value.Value;
        }

        var value = Value(new RdlProperty<string>(string.Empty, property.Expression, property.Text, property.Position), context, frame.Name, "background", $"The background colour of '{frame.Name}'");
        if (value.IsNull)
        {
            return null;
        }

        var text = RdlText.Convert(value, _language).Trim();
        if (RdlColors.Named.TryGetValue(text, out var named))
        {
            return named;
        }

        if (RdlColors.Hex(text) is { } hex)
        {
            return hex;
        }

        _warnings.Add(new RdlWarning(RdlWarningKind.InvalidColor, frame.Name, $"The background colour '{text}' of '{frame.Name}' is no colour of the subset; the item has no fill.", property.Position));
        return null;
    }

    /// <summary>How an item, row or column shows: a constant, or an expression that must give a Boolean or null; one that
    /// fails or gives anything else ends the evaluation.</summary>
    private RdlHiding Hiding(RdlProperty<bool>? hidden, Context context, string kind, string name)
    {
        if (hidden is null)
        {
            return RdlHiding.Shown;
        }

        if (!hidden.IsExpression)
        {
            return hidden.Value ? RdlHiding.Constant : RdlHiding.Shown;
        }

        RdlValue value;
        try
        {
            value = Evaluate(hidden.Expression!, context);
        }
        catch (RdlFailure failure)
        {
            throw new Fatal(Problem(RdlErrorCodes.Invalid.Expression, $"The Hidden expression of the {kind} '{InputQuote.Of(name)}' fails: {failure.Message}", hidden.Text.Trim(), hidden.Position));
        }

        return value.Kind switch
        {
            RdlValueKind.Null => RdlHiding.Shown,
            RdlValueKind.Boolean => value.Boolean ? RdlHiding.Expression : RdlHiding.Shown,
            _ => throw new Fatal(Problem(RdlErrorCodes.Invalid.Expression, $"The Hidden expression of the {kind} '{InputQuote.Of(name)}' gives a value of type {RdlFailure.Name(value.Kind)}; it must give a Boolean.", hidden.Text.Trim(), hidden.Position)),
        };
    }

    // ---- Tables --------------------------------------------------------------------------------------------------

    private RdlEvaluatedTablix Tablix(RdlTablix tablix)
    {
        var source = tablix.DataSetName is { } name && _sources.TryGetValue(name, out var found) ? found : null;
        var rows = source is null ? [] : Filter(source.Rows, source, tablix.Filters, "tablix", tablix.Frame.Name);
        var table = new Context(source, rows);

        // The table's own Hidden counts the table's rows after the table's filter (measured, "=(CountRows() = 0)" and
        // data-guessed-values).
        var hiding = Hiding(tablix.Frame.Hidden, table, "tablix", tablix.Frame.Name);
        if (hiding != RdlHiding.Shown)
        {
            return (RdlEvaluatedTablix)Hidden(tablix, hiding);
        }

        var background = Background(tablix.Frame, table);

        // Not measured: a column's Hidden, evaluated over the table's rows.
        var columns = tablix.ColumnMembers.Select(member => Hiding(member.Hidden, table, "tablix", tablix.Frame.Name)).ToList();
        var printed = new List<RdlEvaluatedTablixRow>();
        var next = 0;
        foreach (var member in tablix.RowMembers)
        {
            if (member.Group is not { } group)
            {
                printed.Add(Row(tablix.Rows[next++], Hiding(member.Hidden, table, "tablix", tablix.Frame.Name), columns, table));
                continue;
            }

            var first = next;
            var leaves = member.Members.IsEmpty ? 1 : member.Members.Count;
            next += leaves;
            foreach (var instance in group.GroupExpression is null ? rows.Select(row => (IReadOnlyList<RdlValue[]>)[row]) : Groups(rows, source!, group))
            {
                var scope = new Context(source, instance);
                var own = Hiding(member.Hidden, scope, "tablix", tablix.Frame.Name);
                for (var i = 0; i < leaves; i++)
                {
                    var rowHiding = own != RdlHiding.Shown || member.Members.IsEmpty ? own : Hiding(member.Members[i].Hidden, scope, "tablix", tablix.Frame.Name);
                    printed.Add(Row(tablix.Rows[first + i], rowHiding, columns, scope));
                }
            }
        }

        return new RdlEvaluatedTablix(tablix, hiding, background, [.. columns], [.. printed]);
    }

    private RdlEvaluatedTablixRow Row(RdlTablixRow row, RdlHiding hiding, List<RdlHiding> columns, Context context)
    {
        if (hiding != RdlHiding.Shown)
        {
            return new RdlEvaluatedTablixRow(row, hiding, []);
        }

        return new RdlEvaluatedTablixRow(row, hiding, [.. row.Cells.Select((cell, column) => new RdlEvaluatedCell(
            cell,
            cell.Contents is not { } contents ? null : columns[column] != RdlHiding.Shown ? Hidden(contents, columns[column]) : Item(contents, context)))]);
    }

    /// <summary>The groups of a table's rows, in the order their keys first appear; keys compare as
    /// <see cref="SameKey"/>, and every key is found by hash (<see cref="KeyOf"/>), so the work grows with the rows. A key
    /// that meets a group's first key of a type it does not compare with ends the evaluation (<see cref="Compares"/>).</summary>
    private List<IReadOnlyList<RdlValue[]>> Groups(List<RdlValue[]> rows, Source source, RdlGroup group)
    {
        var strings = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var others = new Dictionary<(RdlValueKind Kind, object? Value), int>();
        var groups = new List<List<RdlValue[]>>();
        var firstKeys = new List<RdlValue>();
        foreach (var row in rows)
        {
            RdlValue key;
            try
            {
                key = Evaluate(group.GroupExpression!.Expression!, new Context(source, [row]));
            }
            catch (RdlFailure failure)
            {
                throw new Fatal(Problem(RdlErrorCodes.Invalid.Expression, $"The group expression of '{InputQuote.Of(group.Name)}' fails: {failure.Message}", group.GroupExpression!.Text.Trim(), group.GroupExpression.Position));
            }

            Steps++;
            int index;
            if (key.Kind == RdlValueKind.String)
            {
                if (!strings.TryGetValue(key.String, out index))
                {
                    index = strings[key.String] = groups.Count;
                    groups.Add([]);
                    firstKeys.Add(key);
                }
            }
            else if (!others.TryGetValue(KeyOf(key), out index))
            {
                index = others[KeyOf(key)] = groups.Count;
                groups.Add([]);
                firstKeys.Add(key);
            }
            else if (!Compares(key.Kind, firstKeys[index].Kind))
            {
                throw new Fatal(Problem(RdlErrorCodes.Invalid.Expression, $"The group expression of '{InputQuote.Of(group.Name)}' gives keys of types {TypeName(key.Kind)} and {TypeName(firstKeys[index].Kind)}, which do not compare.", group.GroupExpression!.Text.Trim(), group.GroupExpression.Position));
            }

            groups[index].Add(row);
        }

        return [.. groups];
    }

    /// <summary>Whether two group keys of these number types compare (README of the reference, "Values the evaluator
    /// guesses", <c>data-group-key-*</c>): an Int64 and a Double do not, nor a Double and a Decimal, in either order
    /// ("Cannot compare data of types System.Int64 and System.Double"); an Int32 compares with every number type, and an
    /// Int64 with a Decimal. Measured for keys equal as numbers, which are the keys that meet here; not measured: keys
    /// of those types that differ (here they never meet, each its own group), and that the refusal depends on the order of
    /// the rows (a key meets its group's first key only: Int32 1, Int64 1, Double 1 is one group, Int64 1, Int32 1,
    /// Double 1 is refused).</summary>
    private static bool Compares(RdlValueKind a, RdlValueKind b) =>
        (a, b) is not ((RdlValueKind.Int64, RdlValueKind.Double) or (RdlValueKind.Double, RdlValueKind.Int64)
            or (RdlValueKind.Double, RdlValueKind.Decimal) or (RdlValueKind.Decimal, RdlValueKind.Double));

    private static string TypeName(RdlValueKind kind) => "System." + kind;

    /// <summary>Group keys (README of the reference, "Aggregates, scopes, groups, filters" and "Types at their edges"):
    /// nulls together, strings ignoring case letter by letter (each letter as its upper case: é and É together, ß and SS
    /// apart), numbers by value across types (Decimal 1 and 1.0 together).</summary>
    private static bool SameKey(RdlValue a, RdlValue b) =>
        a.Kind == RdlValueKind.String && b.Kind == RdlValueKind.String
            ? string.Equals(a.String, b.String, StringComparison.OrdinalIgnoreCase)
            : KeyOf(a).Equals(KeyOf(b));

    /// <summary>The hash key of a group key that is no string, equal exactly when <see cref="SameKey"/> holds: whole
    /// numbers and decimals by their decimal value (whose hash ignores the scale), a double by the decimal it equals when
    /// there is one, else by itself. Measured: Decimal 1 and 1.0, 2 and 2.00; Int32 1, Int64 1 and Double 1
    /// (<c>data-guessed-values</c>). Not measured: Booleans and dates (each kind apart from the others).</summary>
    private static (RdlValueKind Kind, object? Value) KeyOf(RdlValue key) =>
        key.Kind switch
        {
            RdlValueKind.Null => (RdlValueKind.Null, null),
            RdlValueKind.Int32 or RdlValueKind.Int64 or RdlValueKind.Decimal => (RdlValueKind.Decimal, RdlOperators.ToDecimal(key)),
            RdlValueKind.Double => DecimalOf(key.Double) is { } exact ? (RdlValueKind.Decimal, exact) : (RdlValueKind.Double, key.Double),
            RdlValueKind.Boolean => (RdlValueKind.Boolean, key.Boolean),
            RdlValueKind.DateTime => (RdlValueKind.DateTime, key.DateTime),
            _ => (RdlValueKind.String, key.String.ToUpperInvariant()),
        };

    /// <summary>The decimal a double equals, all its digits kept (a cast to decimal keeps only 15, so a double equal to a
    /// whole number of 16 or 17 digits would get a key of its own): a whole double through a whole number of any size, any
    /// other by the shortest digits that read back as the same double, each checked back; null when there is none.</summary>
    private static decimal? DecimalOf(double value)
    {
        if (!double.IsFinite(value) || Math.Abs(value) >= 7.9e28)
        {
            return null;
        }

        var exact = Math.Floor(value) == value
            ? (decimal)new System.Numerics.BigInteger(value)
            : decimal.TryParse(value.ToString("R", CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out var read) ? read : 0m;
        return (double)exact == value ? exact : null;
    }

    /// <summary>Rows kept by <c>Equal</c> filters: strings ignoring case letter by letter (a known difference: the
    /// reference ignores case by the language's rules, so its <c>ß</c> keeps <c>SS</c>), Int32 and Int64 against an
    /// Integer parameter, a Decimal field against an Integer parameter by value (<c>data-filter-decimal-integer</c>: 3
    /// keeps 3 and 3.0, not 3.5), a null equal only to a null; values of types that do not compare (a constant, which is
    /// a String, against a number field) end the evaluation. Not measured: a Double field against an Integer parameter
    /// (by value), Booleans and dates (by value).</summary>
    private List<RdlValue[]> Filter(List<RdlValue[]> rows, Source source, ValueList<RdlFilter> filters, string kind, string name)
    {
        if (filters.IsEmpty)
        {
            return rows;
        }

        var kept = new List<RdlValue[]>();
        foreach (var row in rows)
        {
            var context = new Context(source, [row]);
            var keep = true;
            foreach (var filter in filters)
            {
                RdlValue left, right;
                try
                {
                    left = Evaluate(filter.Expression.Expression ?? new RdlStringLiteral(filter.Expression.Position, filter.Expression.Value), context);
                    right = filter.Value.IsExpression ? Evaluate(filter.Value.Expression!, context) : filter.Value.Value;
                }
                catch (RdlFailure failure)
                {
                    throw new Fatal(Problem(RdlErrorCodes.Invalid.Expression, $"The filter of the {kind} '{InputQuote.Of(name)}' fails: {failure.Message}", filter.Expression.Text.Trim(), filter.Expression.Position));
                }

                if (!FilterEqual(left, right))
                {
                    if (!Comparable(left, right))
                    {
                        throw new Fatal(Problem(RdlErrorCodes.Invalid.Expression, $"The filter of the {kind} '{InputQuote.Of(name)}' compares data of types {RdlFailure.Name(left.Kind)} and {RdlFailure.Name(right.Kind)}, which do not compare.", filter.Expression.Text.Trim(), filter.Expression.Position));
                    }

                    keep = false;
                    break;
                }
            }

            if (keep)
            {
                kept.Add(row);
            }
        }

        return kept;
    }

    private static bool Comparable(RdlValue a, RdlValue b) => a.IsNull || b.IsNull || a.Kind == b.Kind || (a.IsNumber && b.IsNumber);

    private static bool FilterEqual(RdlValue a, RdlValue b) =>
        Comparable(a, b) && (a.IsNull || b.IsNull
            ? a.IsNull && b.IsNull
            : SameKey(a, b));

    // ---- Expressions ---------------------------------------------------------------------------------------------

    private RdlValue Evaluate(RdlExpression expression, Context context)
    {
        switch (expression)
        {
            case RdlStringLiteral text:
                return text.Value;
            case RdlIntegerLiteral number:
                return number.Value is >= int.MinValue and <= int.MaxValue ? (RdlValue)(int)number.Value : (RdlValue)number.Value;
            case RdlBooleanLiteral boolean:
                return boolean.Value;
            case RdlNothingLiteral:
                return RdlValue.Null;
            case RdlFieldReference field:
                return context.Current is { } row && context.Source is { } source && source.Fields.TryGetValue(field.Name, out var index) ? row[index] : RdlValue.Null;
            case RdlParameterReference parameter:
                return _parameters.GetValueOrDefault(parameter.Name);
            case RdlNot not:
                return RdlOperators.Not(Evaluate(not.Operand, context), _language);
            case RdlBinary binary:
            {
                var left = Evaluate(binary.Left, context);
                return RdlOperators.Binary(binary.Operator, left, Evaluate(binary.Right, context), _language);
            }

            case RdlCall { Function: RdlFunction.CStr } cstr:
                return RdlText.Convert(Evaluate(cstr.Argument!, context), _language);
            case RdlCall call:
                return Aggregate(call, context);
            default:
                throw new InvalidOperationException("Unknown expression " + expression.GetType().Name);
        }
    }

    /// <summary><c>First</c>, <c>Sum</c>, <c>CountRows</c> over the rows of the place (no scope) or of the named dataset
    /// after its filters. One with a dataset scope gives the same value (or failure) wherever it stands, so it is
    /// computed once.</summary>
    private RdlValue Aggregate(RdlCall call, Context context)
    {
        if (call.Scope is not { } name || !_sources.TryGetValue(name, out var named))
        {
            return Aggregate(call, context.Source, context.Rows);
        }

        if (!_scoped.TryGetValue(call, out var known))
        {
            try
            {
                known = (Aggregate(call, named, named.Rows), null);
            }
            catch (RdlFailure failure)
            {
                known = (RdlValue.Null, failure);
            }

            _scoped[call] = known;
        }

        return known.Failure is { } failed ? throw failed : known.Value;
    }

    private RdlValue Aggregate(RdlCall call, Source? source, IReadOnlyList<RdlValue[]> rows)
    {
        switch (call.Function)
        {
            case RdlFunction.CountRows:
                return rows.Count;
            case RdlFunction.First:
                Steps++;
                return rows.Count == 0 ? RdlValue.Null : Evaluate(call.Argument!, new Context(source, [rows[0]]));
            default:
            {
                var values = new List<RdlValue>();
                foreach (var row in rows)
                {
                    Steps++;
                    var value = Evaluate(call.Argument!, new Context(source, [row]));
                    if (!value.IsNull)
                    {
                        values.Add(value);
                    }
                }

                return Sum(values);
            }
        }
    }

    /// <summary><c>Sum</c> of the values that are not null (README of the reference, "Aggregates, scopes, groups,
    /// filters" and "Types at their edges"): null for none; strings, Booleans and dates are not numeric data; a Decimal
    /// does not mix with another type; Decimals keep their scale and fail past their range; every other mix of numbers
    /// sums to a Double: Int32 values, Int64 values, the two together (measured, <c>data-guessed-values</c>), Doubles.</summary>
    private static RdlValue Sum(List<RdlValue> values)
    {
        if (values.Count == 0)
        {
            return RdlValue.Null;
        }

        if (values.Any(value => !value.IsNumber))
        {
            throw new RdlFailure(RdlWarningKind.Aggregate, "Sum is a numeric aggregate and the data is not numeric.");
        }

        var decimals = values.Count(value => value.Kind == RdlValueKind.Decimal);
        if (decimals > 0 && decimals < values.Count)
        {
            throw new RdlFailure(RdlWarningKind.Aggregate, "Sum aggregates data of varying data types.");
        }

        if (decimals > 0)
        {
            var total = 0m;
            try
            {
                foreach (var value in values)
                {
                    total += value.Decimal;
                }
            }
            catch (OverflowException)
            {
                throw new RdlFailure(RdlWarningKind.Expression, "Value was either too large or too small for a Decimal.");
            }

            return total;
        }

        // Whole numbers and Doubles add as Doubles: measured, "Sum(Qty * Weight)", data-sum-kinds and
        // data-guessed-values (Int64 3037000500 and 1 sum to a Double, and so do Int32 and Int64 values together). Not
        // measured: a Sum over a value that is the seven-digit quotient of Decimals past their range (here a Double).
        return values.Sum(RdlOperators.ToDouble);
    }
}
