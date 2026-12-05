using System;
using System.Collections.Generic;
using System.Linq;
using Ave.Extensions.Documents.Rdl.Expressions;
using Ave.Extensions.Documents.Rdl.Model;

namespace Ave.Extensions.Documents.Rdl.Reading;

/// <summary>
/// The reference check, once the whole file is read: every dataset name, field, parameter, aggregate scope and embedded
/// image an item names must be declared. The dataset whose fields a field reference names: the dataset an enclosing aggregate's scope
/// names (a named scope wins wherever it is written; the subset takes datasets only as scopes), else that of the tablix
/// that holds the expression (or of the dataset whose filter it is), else the report's only dataset. With more than one
/// dataset and none of these, the field or the aggregate without scope is refused: outside a data region it must stand
/// in an aggregate that names its dataset.
/// </summary>
internal sealed partial class RdlReader
{
    private void CheckReferences(RdlReport report)
    {
        var dataSets = new Dictionary<string, RdlDataSetDefinition>(StringComparer.Ordinal);
        foreach (var dataSet in report.DataSets)
        {
            dataSets.TryAdd(dataSet.Name, dataSet);
        }

        foreach (var (name, position) in _dataSetNames.Where(item => !dataSets.ContainsKey(item.Name)))
        {
            Problem(RdlErrorCodes.Invalid.Reference, $"DataSetName '{InputQuote.Of(name)}' names no dataset of the report.", name, position);
        }

        var images = report.EmbeddedImages.Select(image => image.Name).ToHashSet(StringComparer.Ordinal);
        foreach (var (name, position) in _imageNames.Where(item => !images.Contains(item.Name)))
        {
            Problem(RdlErrorCodes.Invalid.Reference, $"The image value '{InputQuote.Of(name)}' names no embedded image of the report.", name, position);
        }

        var parameters = report.Parameters.Select(parameter => parameter.Name).ToHashSet(StringComparer.Ordinal);
        foreach (var (expression, scope) in _expressions)
        {
            var dataSet = scope.Tablix is { } tablix ? DataSetOfTablix(tablix.DataSetName, dataSets) : scope.DataSet is { } own ? Found(own, dataSets) : Only(dataSets);
            Check(expression, dataSet, dataSets, parameters);
        }
    }

    /// <summary>Where a field reference is checked: a dataset, nowhere (the report has none), not checked (the dataset
    /// is named wrongly, which is reported on its own), or nowhere without a scope (<paramref name="NeedsScope"/>: the
    /// report has more than one dataset).</summary>
    private readonly record struct FieldSource(RdlDataSetDefinition? DataSet, bool Checked, bool NeedsScope = false);

    private static FieldSource Found(string name, Dictionary<string, RdlDataSetDefinition> dataSets) =>
        dataSets.TryGetValue(name, out var dataSet) ? new FieldSource(dataSet, true) : new FieldSource(null, false);

    private static FieldSource Only(Dictionary<string, RdlDataSetDefinition> dataSets) =>
        dataSets.Count switch
        {
            0 => new FieldSource(null, true),
            1 => new FieldSource(dataSets.Values.Single(), true),
            _ => new FieldSource(null, true, NeedsScope: true),
        };

    /// <summary>A tablix's dataset: the one it names (unchecked when that name is wrong, which is reported on its own),
    /// else the report's only dataset.</summary>
    private static FieldSource DataSetOfTablix(string? name, Dictionary<string, RdlDataSetDefinition> dataSets) =>
        name is null ? Only(dataSets) : Found(name, dataSets);

    private void Check(RdlExpression expression, FieldSource source, Dictionary<string, RdlDataSetDefinition> dataSets, HashSet<string> parameters)
    {
        switch (expression)
        {
            case RdlFieldReference field when source.Checked:
                if (source.NeedsScope)
                {
                    Problem(RdlErrorCodes.Invalid.Reference, $"The field '{InputQuote.Of(field.Name)}' stands outside a tablix in a report of more than one dataset; there it must stand in an aggregate that names a dataset as its scope.", field.Name, field.Position);
                }
                else if (source.DataSet is null)
                {
                    Problem(RdlErrorCodes.Invalid.Reference, $"The field '{InputQuote.Of(field.Name)}' points nowhere: the report declares no dataset.", field.Name, field.Position);
                }
                else if (!source.DataSet.Fields.Any(declared => declared.Name == field.Name))
                {
                    Problem(RdlErrorCodes.Invalid.Reference, $"The dataset '{InputQuote.Of(source.DataSet.Name)}' declares no field '{InputQuote.Of(field.Name)}'.", field.Name, field.Position);
                }

                break;
            case RdlParameterReference parameter when !parameters.Contains(parameter.Name):
                Problem(RdlErrorCodes.Invalid.Reference, $"The parameter '{InputQuote.Of(parameter.Name)}' is not declared in the report's parameters.", parameter.Name, parameter.Position);
                break;
            case RdlCall call:
            {
                var inner = source;
                if (call.Scope is { } scope)
                {
                    if (dataSets.ContainsKey(scope))
                    {
                        inner = Found(scope, dataSets);
                    }
                    else if (_tablixDataSets.ContainsKey(scope) || _groupDataSets.ContainsKey(scope))
                    {
                        Problem(RdlErrorCodes.Unsupported.Expression, $"The scope '{InputQuote.Of(scope)}' of {call.Function} names a tablix or a group; the subset takes the name of a dataset as scope.", scope, call.ScopePosition);
                        inner = new FieldSource(null, false);
                    }
                    else
                    {
                        Problem(RdlErrorCodes.Invalid.Reference, $"The scope '{InputQuote.Of(scope)}' of {call.Function} names no dataset of the report.", scope, call.ScopePosition);
                        inner = new FieldSource(null, false);
                    }
                }
                else if (call.Function != RdlFunction.CStr && source.Checked && (source.NeedsScope || source.DataSet is null))
                {
                    Problem(RdlErrorCodes.Invalid.Reference, source.NeedsScope
                        ? $"{call.Function} without a scope stands outside a tablix in a report of more than one dataset; there it must name a dataset as its scope."
                        : $"{call.Function} without a scope points nowhere: the report declares no dataset.", call.Function.ToString(), call.Position);
                    inner = new FieldSource(null, false);
                }

                if (call.Argument is { } argument)
                {
                    Check(argument, inner, dataSets, parameters);
                }

                break;
            }

            case RdlNot not:
                Check(not.Operand, source, dataSets, parameters);
                break;
            case RdlIIf iif:
                Check(iif.Condition, source, dataSets, parameters);
                Check(iif.WhenTrue, source, dataSets, parameters);
                Check(iif.WhenFalse, source, dataSets, parameters);
                break;
            case RdlBinary binary:
                Check(binary.Left, source, dataSets, parameters);
                Check(binary.Right, source, dataSets, parameters);
                break;
        }
    }
}
