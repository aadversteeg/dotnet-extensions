using Ave.Extensions.Documents.Core;
using Ave.Extensions.ErrorPaths;

namespace Ave.Extensions.Documents.Rdl;

/// <summary>
/// Errors of the RDL front-end, under <c>Documents.Rdl</c>. <see cref="Invalid"/>: the file is not a correct report
/// definition, or an expression fails where the report cannot print without it (a <c>Hidden</c>, a filter).
/// <see cref="Unsupported"/>: correct RDL outside the subset the reader reads (README.md, "Report definitions (RDL)").
/// <see cref="Data"/>: the caller's data does not fit the report. A file is read whole: every problem it has comes back
/// together, in file order, as parts of one error (at most <see cref="DiagnosticLimits.MaxDiagnostics"/>, then one
/// <see cref="DocumentErrorCodes.TooManyDiagnostics"/>). Every error of the file carries SourceFile (the name the caller
/// gave the file), SourceLine and SourceColumn.
/// </summary>
public static class RdlErrorCodes
{
    /// <summary><c>Documents.Rdl</c>.</summary>
    public static readonly ErrorCode _ = DocumentErrorCodes._ / "Rdl";

    /// <summary>The file is not a correct report definition.</summary>
    public static class Invalid
    {
        /// <summary><c>Documents.Rdl.Invalid</c>.</summary>
        public static readonly ErrorCode _ = RdlErrorCodes._ / "Invalid";

        /// <summary>The bytes or the text are not well-formed XML, or not in an encoding the reader reads (UTF-8,
        /// UTF-16). Metadata: Value (what was found), SourceFile, SourceLine, SourceColumn.</summary>
        public static readonly ErrorCode Xml = _ / "Xml";

        /// <summary>The structure is not that of a report definition of schema 2008/01: the root is not <c>Report</c> in
        /// the namespace <c>http://schemas.microsoft.com/sqlserver/reporting/2008/01/reportdefinition</c> (the message
        /// names the namespace found), a required element or attribute is missing, an element appears twice where the
        /// schema allows it once, a name that must be unique is used twice (datasets, fields of one dataset, parameters,
        /// embedded images, report items, groups; compared exactly, case included), or the cells of a tablix do not
        /// match its columns and rows. Metadata: Value (the
        /// element, attribute or namespace), SourceFile, SourceLine, SourceColumn.</summary>
        public static readonly ErrorCode Schema = _ / "Schema";

        /// <summary>A value that cannot be read: a size without a unit or with a unit RDL does not know, a negative size, a
        /// font size outside 1 pt to 200 pt, a number that is not one, a word that is not one of the element's words in
        /// RDL, a colour that is no colour, image data that is not base64 or not PNG. Metadata: Value (the value), Property (the element), SourceFile, SourceLine, SourceColumn.
        /// As a diagnostic of the box generation (the report still prints, the item without a fill): a background colour
        /// expression that gives a text that is no colour; Value is then the item's name.</summary>
        public static readonly ErrorCode Value = _ / "Value";

        /// <summary>A name that points nowhere: a dataset, a field of the dataset in scope, a parameter, an embedded image,
        /// or an aggregate's scope that the report does not declare as a dataset; or a field or an aggregate without
        /// scope outside every tablix of a report that has more than one dataset, or none. Metadata: Value (the
        /// name), SourceFile, SourceLine, SourceColumn.</summary>
        public static readonly ErrorCode Reference = _ / "Reference";

        /// <summary>An expression that is no Visual Basic expression: an unclosed string or bracket, an operand missing, a
        /// character that has no meaning there, text after the end, a constant whole-number operation past its type's
        /// range (<c>=2147483647 + 1</c>). When the report is evaluated: a <c>Hidden</c> that fails or gives a value that
        /// is no Boolean, a filter or group expression that fails, a filter that compares values of types that do not
        /// compare (a string with a number). Metadata: Value (the text at the place), SourceFile,
        /// SourceLine, SourceColumn (the place inside the expression).</summary>
        public static readonly ErrorCode Expression = _ / "Expression";
    }

    /// <summary>Correct RDL outside the subset the reader reads: refused, never ignored.</summary>
    public static class Unsupported
    {
        /// <summary><c>Documents.Rdl.Unsupported</c>.</summary>
        public static readonly ErrorCode _ = RdlErrorCodes._ / "Unsupported";

        /// <summary>An element or attribute outside the subset (a report item such as <c>Line</c> or <c>Chart</c>,
        /// <c>Code</c>, <c>SortExpressions</c>, <c>ToggleItem</c> …), an element RDL does not have, or a tablix shape
        /// outside the accepted ones (a column group, a second group, deeper nesting, a tablix in a cell). Metadata:
        /// Value (the element's or attribute's name), SourceFile, SourceLine, SourceColumn.</summary>
        public static readonly ErrorCode Element = _ / "Element";

        /// <summary>A correct value of a read element that the subset does not take (an image from an external source, a
        /// border style other than None, Solid and Default, a filter operator other than Equal, a size in picas, a
        /// language other than en-US and nl-NL, a format outside the subset's list …).
        /// Metadata: Value (the value), Property (the element), SourceFile, SourceLine, SourceColumn.</summary>
        public static readonly ErrorCode Value = _ / "Value";

        /// <summary>An operator or construct of Visual Basic outside the expression subset (<c>&lt;&gt;</c>, <c>And</c>,
        /// <c>Mod</c>, unary minus, a decimal or date literal …), a tablix or group named as an aggregate's scope, an
        /// aggregate inside an aggregate, a field or an aggregate in a page header or footer, an aggregate in a group
        /// expression or a filter, an expression as a parameter's default, an expression in a style property other than <c>BackgroundColor</c>, a tab or line break before the <c>=</c>. Metadata: Value (the operator or literal), SourceFile,
        /// SourceLine, SourceColumn (the place inside the expression).</summary>
        public static readonly ErrorCode Expression = _ / "Expression";

        /// <summary>A function, collection or member outside the expression subset (<c>IIf</c>, <c>Format</c>,
        /// <c>Globals!PageNumber</c>, <c>Fields!Name.IsMissing</c> …). Metadata: Value (the name), SourceFile, SourceLine,
        /// SourceColumn (the place inside the expression).</summary>
        public static readonly ErrorCode Function = _ / "Function";

        /// <summary>A report the box generation does not lay out yet (<c>RdlBoxGenerator.Generate</c>): a body wider than the
        /// page less its margins, also one a subreport widens (it needs pages across), a body, page header, page footer or
        /// subreport body background given by an expression. Metadata:
        /// Value (what is refused), SourceFile, SourceLine, SourceColumn (the element that needs it).</summary>
        public static readonly ErrorCode Layout = _ / "Layout";
    }

    /// <summary>The caller's data does not fit the report: found before anything is evaluated (but
    /// <see cref="Expression"/>, found by evaluating), every problem together as parts of one error. Metadata: Value (the dataset's, field's or parameter's name); SourceFile, and SourceLine
    /// and SourceColumn of the declaration in the report when there is one.</summary>
    public static class Data
    {
        /// <summary><c>Documents.Rdl.Data</c>.</summary>
        public static readonly ErrorCode _ = RdlErrorCodes._ / "Data";

        /// <summary>A dataset the report uses (by a tablix or an aggregate's scope, or as its only dataset) that the caller
        /// does not give, or that the caller gives twice.</summary>
        public static readonly ErrorCode DataSet = _ / "DataSet";

        /// <summary>A dataset whose column names name the same column twice; as a diagnostic of the box generation (the
        /// report still prints, the value is null), a field the report declares that the data lacks.</summary>
        public static readonly ErrorCode Field = _ / "Field";

        /// <summary>A row whose number of values differs from the number of its dataset's columns.</summary>
        public static readonly ErrorCode Row = _ / "Row";

        /// <summary>A parameter the report does not declare, or given twice; a declared parameter without a default that
        /// the caller does not give; a value that is no whole number of 32 bits for an <c>Integer</c> parameter; a null for
        /// a parameter that is not <c>Nullable</c>, an empty text for a String parameter that does not <c>AllowBlank</c>.</summary>
        public static readonly ErrorCode Parameter = _ / "Parameter";

        /// <summary>A value expression that fails on the data (where the reference prints <c>#Error</c>): every failing
        /// text run is its own part, with the box's name, the reason, and the place of the expression in the definition; a
        /// failing background colour, image name or subreport parameter too (not measured in the reference).
        /// Metadata: Value (the box's name), SourceFile, SourceLine, SourceColumn.</summary>
        public static readonly ErrorCode Expression = _ / "Expression";

        /// <summary>A subreport that cannot be shown, where the reference prints a message in the item's box: a
        /// <c>Subreport</c> item whose <c>ReportName</c> the caller's <see cref="RdlData.Subreports"/> do not give, a name
        /// they give twice, a parameter the subreport declares without a default that the item does not pass, a parameter
        /// the item passes that the subreport does not declare or passes twice, a value the item passes that the parameter
        /// does not take; a subreport that holds itself, at any depth, subreports nested deeper than 16 levels, more than
        /// 100 000 subreport instances in one report, more than 2 000 000 items evaluated inside them. Every problem once,
        /// however many instances share it. Metadata: Value (the item's name), SourceFile, SourceLine and SourceColumn of
        /// the item in the report that holds it.</summary>
        public static readonly ErrorCode Subreport = _ / "Subreport";
    }
}
