using Ave.Extensions.Documents.Core;

namespace Ave.Extensions.Documents.Rdl.Expressions;

/// <summary>
/// A parsed expression of the subset (README.md, "Report definitions (RDL)"): Visual Basic's meaning, not yet evaluated.
/// Every node keeps the place in the file where it starts, also inside an expression that spans lines.
/// </summary>
/// <param name="Position">Where the node starts in the file.</param>
internal abstract record RdlExpression(TextPosition Position);

/// <summary>A string constant: <c>"text"</c> (a doubled quote is one quote), or <c>vbNewLine</c> and <c>vbCrLf</c>, which
/// are carriage return and line feed.</summary>
internal sealed record RdlStringLiteral(TextPosition Position, string Value) : RdlExpression(Position);

/// <summary>A whole number written in decimal digits: Visual Basic's <c>Integer</c> when it fits 32 bits, else <c>Long</c>.</summary>
internal sealed record RdlIntegerLiteral(TextPosition Position, long Value) : RdlExpression(Position);

/// <summary><c>True</c> or <c>False</c>.</summary>
internal sealed record RdlBooleanLiteral(TextPosition Position, bool Value) : RdlExpression(Position);

/// <summary><c>Nothing</c>.</summary>
internal sealed record RdlNothingLiteral(TextPosition Position) : RdlExpression(Position);

/// <summary><c>Fields!Name.Value</c>.</summary>
internal sealed record RdlFieldReference(TextPosition Position, string Name) : RdlExpression(Position);

/// <summary><c>Parameters!Name.Value</c>.</summary>
internal sealed record RdlParameterReference(TextPosition Position, string Name) : RdlExpression(Position);

/// <summary>The functions of the subset.</summary>
internal enum RdlFunction
{
    /// <summary><c>First(e)</c>, <c>First(e, "scope")</c>.</summary>
    First,

    /// <summary><c>Sum(e)</c>, <c>Sum(e, "scope")</c>.</summary>
    Sum,

    /// <summary><c>CountRows()</c>, <c>CountRows("scope")</c>.</summary>
    CountRows,

    /// <summary><c>CStr(e)</c>.</summary>
    CStr,
}

/// <summary>A call of a function of the subset.</summary>
/// <param name="Position">Where the function's name starts.</param>
/// <param name="Function">The function.</param>
/// <param name="Argument">The argument; null for <c>CountRows</c>.</param>
/// <param name="Scope">The scope an aggregate names (a dataset, tablix or group); null when it names none.</param>
/// <param name="ScopePosition">Where the scope's string starts; the call's position when there is no scope.</param>
internal sealed record RdlCall(TextPosition Position, RdlFunction Function, RdlExpression? Argument, string? Scope, TextPosition ScopePosition) : RdlExpression(Position);

/// <summary><c>IIf(condition, whenTrue, whenFalse)</c>: Visual Basic's function, which evaluates all three arguments
/// before it gives the value of the one the condition takes.</summary>
/// <param name="Position">Where the function's name starts.</param>
/// <param name="Condition">The condition.</param>
/// <param name="WhenTrue">The value when the condition is true.</param>
/// <param name="WhenFalse">The value when the condition is false.</param>
internal sealed record RdlIIf(TextPosition Position, RdlExpression Condition, RdlExpression WhenTrue, RdlExpression WhenFalse) : RdlExpression(Position);

/// <summary><c>Not e</c>.</summary>
internal sealed record RdlNot(TextPosition Position, RdlExpression Operand) : RdlExpression(Position);

/// <summary>The binary operators of the subset.</summary>
internal enum RdlBinaryOperator
{
    /// <summary><c>*</c>.</summary>
    Multiply,

    /// <summary><c>/</c>.</summary>
    Divide,

    /// <summary><c>+</c>.</summary>
    Add,

    /// <summary><c>-</c>.</summary>
    Subtract,

    /// <summary><c>&amp;</c>.</summary>
    Concatenate,

    /// <summary><c>=</c> (comparison).</summary>
    Equal,

    /// <summary><c>Or</c>: logical on Booleans, bit by bit on numbers.</summary>
    Or,
}

/// <summary>A binary operation; its position is that of its left operand, <paramref name="OperatorPosition"/> that of
/// the operator.</summary>
internal sealed record RdlBinary(TextPosition Position, RdlBinaryOperator Operator, RdlExpression Left, RdlExpression Right, TextPosition OperatorPosition) : RdlExpression(Position);
