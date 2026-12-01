using Ave.Extensions.Documents.Core;
using Ave.Extensions.ErrorPaths;

namespace Ave.Extensions.Documents.Rdl;

/// <summary>
/// Errors of the RDL reader, under <c>Documents.Rdl</c>. <see cref="Invalid"/>: the file is not a correct report
/// definition. <see cref="Unsupported"/>: correct RDL outside the subset the reader reads (README.md, "Report
/// definitions (RDL)"). A file is read whole: every problem it has comes back together, in file order, as parts of one
/// error (at most <see cref="DiagnosticLimits.MaxDiagnostics"/>, then one <see cref="DocumentErrorCodes.TooManyDiagnostics"/>).
/// Every error carries SourceFile (the name the caller gave the file), SourceLine and SourceColumn.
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

        /// <summary>The bytes or the text are not well-formed XML, or not in an encoding the reader reads (UTF-8, UTF-16),
        /// or elements are nested deeper than the reader's limit. Metadata: Value (what was found), SourceFile,
        /// SourceLine, SourceColumn.</summary>
        public static readonly ErrorCode Xml = _ / "Xml";

        /// <summary>The structure is not that of a report definition of schema 2008/01: the root is not <c>Report</c> in
        /// the namespace <c>http://schemas.microsoft.com/sqlserver/reporting/2008/01/reportdefinition</c> (the message
        /// names the namespace found), a required element or attribute is missing, an element appears twice where the
        /// schema allows it once, or the cells of a tablix do not match its columns and rows. Metadata: Value (the
        /// element, attribute or namespace), SourceFile, SourceLine, SourceColumn.</summary>
        public static readonly ErrorCode Schema = _ / "Schema";

        /// <summary>A value that cannot be read: a size without a unit or with a unit RDL does not know, a number that is
        /// not one, a word that is not one of the element's words in RDL, a colour that is no colour, image data that is
        /// not base64. Metadata: Value (the value), Property (the element), SourceFile, SourceLine, SourceColumn.</summary>
        public static readonly ErrorCode Value = _ / "Value";

        /// <summary>A name that points nowhere: a dataset, a field of the dataset in scope, a parameter, an embedded image,
        /// or an aggregate's scope (a dataset, tablix or group) that the report does not declare. Metadata: Value (the
        /// name), SourceFile, SourceLine, SourceColumn.</summary>
        public static readonly ErrorCode Reference = _ / "Reference";

        /// <summary>An expression that is no Visual Basic expression: an unclosed string or bracket, an operand missing, a
        /// character that has no meaning there, text after the end. Metadata: Value (the text at the place), SourceFile,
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
        /// border style other than None, Solid and Default, a filter operator other than Equal, a size in picas …).
        /// Metadata: Value (the value), Property (the element), SourceFile, SourceLine, SourceColumn.</summary>
        public static readonly ErrorCode Value = _ / "Value";

        /// <summary>An operator or construct of Visual Basic outside the expression subset (<c>&lt;&gt;</c>, <c>And</c>,
        /// <c>Mod</c>, unary minus, a decimal or date literal …). Metadata: Value (the operator or literal), SourceFile,
        /// SourceLine, SourceColumn (the place inside the expression).</summary>
        public static readonly ErrorCode Expression = _ / "Expression";

        /// <summary>A function, collection or member outside the expression subset (<c>IIf</c>, <c>Format</c>,
        /// <c>Globals!PageNumber</c>, <c>Fields!Name.IsMissing</c> …). Metadata: Value (the name), SourceFile, SourceLine,
        /// SourceColumn (the place inside the expression).</summary>
        public static readonly ErrorCode Function = _ / "Function";
    }
}
