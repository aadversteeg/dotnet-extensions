using System;
using System.Collections.Generic;
using System.Globalization;
using Ave.Extensions.Documents.Core;
using Ave.Extensions.ErrorPaths;

namespace Ave.Extensions.Documents.Rdl.Expressions;

/// <summary>A problem of one expression: its code, message, the text quoted and the index in the expression's text.</summary>
internal sealed record RdlExpressionProblem(ErrorCode Code, string Message, string Value, int Index);

/// <summary>
/// The parser of the expression subset: constants, <c>Fields!Name.Value</c>, <c>Parameters!Name.Value</c>, the calls
/// <c>First</c>, <c>Sum</c>, <c>CountRows</c>, <c>CStr</c> and <c>IIf</c>, unary <c>Not</c> and the binary operators <c>*</c>
/// <c>/</c> <c>+</c> <c>-</c> <c>&amp;</c> <c>=</c> <c>Or</c>, with brackets. Visual Basic's meaning: names are not
/// case-sensitive, line breaks and tabs are white space, and the operators bind as Visual Basic binds them (multiplication
/// and division, then addition and subtraction, then concatenation, then comparison, then <c>Not</c>, then <c>Or</c>; left
/// to right). The first problem of an
/// expression is reported at its place; the parser does not go on after it.
/// </summary>
internal sealed class RdlExpressionParser
{
    private enum Kind
    {
        End,
        String,
        Integer,
        Name,
        Bang,
        Dot,
        Open,
        Close,
        Comma,
        Operator,
    }

    private readonly record struct Token(Kind Kind, int Start, int Length, string Text);

    private sealed class ProblemException(RdlExpressionProblem problem) : Exception(problem.Message)
    {
        public RdlExpressionProblem Problem { get; } = problem;
    }

    // Visual Basic's operator precedence, highest binding last (the Visual Basic language reference, "Operator Precedence").
    private const int PrecedenceNone = 0;
    private const int PrecedenceOr = 1;
    private const int PrecedenceNot = 2;
    private const int PrecedenceRelational = 3;
    private const int PrecedenceConcatenate = 4;
    private const int PrecedenceAdd = 5;
    private const int PrecedenceMultiply = 6;

    private readonly string _text;
    private readonly Func<int, TextPosition> _positionOf;
    private readonly List<Token> _tokens = [];
    private int _next;
    private int _depth;

    // The depth of each node made, so that a long chain of operators (a tree that grows without recursion) is bounded too.
    private readonly Dictionary<RdlExpression, int> _depths = new(ReferenceEqualityComparer.Instance);

    private RdlExpressionParser(string text, Func<int, TextPosition> positionOf)
    {
        _text = text;
        _positionOf = positionOf;
    }

    /// <summary>Where the <c>=</c> of an expression stands: a value whose first character that is not a space is
    /// <c>=</c> is an expression (<c>= 1 + 2</c> and <c> =1 + 2</c> both are); -1 for a constant.</summary>
    /// <param name="text">The value's text.</param>
    /// <returns>The index of the <c>=</c>, or -1.</returns>
    public static int ExpressionStart(string text)
    {
        var index = 0;
        while (index < text.Length && text[index] == ' ')
        {
            index++;
        }

        return index < text.Length && text[index] == '=' ? index : -1;
    }

    /// <summary>Parses an expression: the text of a value whose first character that is not a space is <c>=</c>.</summary>
    /// <param name="text">The value's text.</param>
    /// <param name="positionOf">The place in the file of an index in <paramref name="text"/>.</param>
    /// <returns>The expression, or its first problem.</returns>
    public static (RdlExpression? Expression, RdlExpressionProblem? Problem) Parse(string text, Func<int, TextPosition> positionOf)
    {
        var parser = new RdlExpressionParser(text, positionOf);
        try
        {
            parser.Tokenize(ExpressionStart(text) + 1);
            var expression = parser.ParseExpression(PrecedenceNone);
            var rest = parser.Peek;
            if (rest.Kind != Kind.End)
            {
                throw parser.Unexpected(rest);
            }

            return (expression, null);
        }
        catch (ProblemException failure)
        {
            return (null, failure.Problem);
        }
    }

    private Token Peek => _tokens[_next];

    private Token Take() => _tokens[_next++];

    private TextPosition At(int index) => _positionOf(index);

    private static ProblemException Problem(ErrorCode code, string message, string value, int index) =>
        new(new RdlExpressionProblem(code, message, value, index));

    private ProblemException Unexpected(Token token) =>
        token.Kind == Kind.End
            ? Problem(RdlErrorCodes.Invalid.Expression, "The expression ends where an operand or a closing bracket is needed.", string.Empty, token.Start)
            : Problem(RdlErrorCodes.Invalid.Expression, $"The expression has '{InputQuote.Of(token.Text)}' where it cannot stand.", token.Text, token.Start);

    private void Tokenize(int start)
    {
        var text = _text;
        var i = start;
        while (true)
        {
            while (i < text.Length && text[i] is ' ' or '\t' or '\r' or '\n' or ' ' or '　')
            {
                i++;
            }

            if (i >= text.Length)
            {
                _tokens.Add(new Token(Kind.End, text.Length, 0, string.Empty));
                return;
            }

            var c = text[i];
            if (c == '"')
            {
                i = ReadString(i);
            }
            else if (char.IsAsciiDigit(c))
            {
                i = ReadNumber(i);
            }
            else if (char.IsLetter(c) || c == '_')
            {
                var end = i + 1;
                while (end < text.Length && (char.IsLetterOrDigit(text[end]) || text[end] == '_'))
                {
                    end++;
                }

                _tokens.Add(new Token(Kind.Name, i, end - i, text[i..end]));
                i = end;
            }
            else
            {
                i = ReadSymbol(i, c);
            }
        }
    }

    private int ReadString(int start)
    {
        var text = _text;
        var value = new System.Text.StringBuilder();
        var i = start + 1;
        while (true)
        {
            if (i >= text.Length)
            {
                throw Problem(RdlErrorCodes.Invalid.Expression, "A string in the expression has no closing quote.", text[start..], start);
            }

            if (text[i] == '"')
            {
                if (i + 1 < text.Length && text[i + 1] == '"')
                {
                    value.Append('"');
                    i += 2;
                    continue;
                }

                i++;
                break;
            }

            value.Append(text[i]);
            i++;
        }

        if (i < text.Length && text[i] is 'c' or 'C' && (i + 1 >= text.Length || !(char.IsLetterOrDigit(text[i + 1]) || text[i + 1] == '_')))
        {
            throw Problem(RdlErrorCodes.Unsupported.Expression, "A character literal (a string followed by c) is outside the expression subset.", text[start..(i + 1)], start);
        }

        _tokens.Add(new Token(Kind.String, start, i - start, value.ToString()));
        return i;
    }

    private int ReadNumber(int start)
    {
        var text = _text;
        var end = start;
        while (end < text.Length && char.IsAsciiDigit(text[end]))
        {
            end++;
        }

        // A decimal point, an exponent or a type character makes another literal than a whole number.
        var literalEnd = end;
        if (literalEnd < text.Length && text[literalEnd] == '.' && literalEnd + 1 < text.Length && char.IsAsciiDigit(text[literalEnd + 1]))
        {
            literalEnd++;
            while (literalEnd < text.Length && char.IsAsciiDigit(text[literalEnd]))
            {
                literalEnd++;
            }
        }

        while (literalEnd < text.Length && (char.IsAsciiLetterOrDigit(text[literalEnd]) || text[literalEnd] is '%' or '@' or '!' or '#' or '&' && !IsHexPrefix(literalEnd)))
        {
            literalEnd++;
        }

        if (literalEnd > end)
        {
            throw Problem(RdlErrorCodes.Unsupported.Expression, $"The literal '{InputQuote.Of(text[start..literalEnd])}' is outside the expression subset: it takes whole numbers in decimal digits only.", text[start..literalEnd], start);
        }

        var digits = text[start..end];
        if (!long.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out _))
        {
            throw Problem(RdlErrorCodes.Invalid.Expression, $"The number '{InputQuote.Of(digits)}' is larger than Visual Basic's Long.", digits, start);
        }

        _tokens.Add(new Token(Kind.Integer, start, end - start, digits));
        return end;
    }

    private bool IsHexPrefix(int index) =>
        index + 2 < _text.Length && _text[index] == '&' && _text[index + 1] is 'h' or 'H' or 'o' or 'O' or 'b' or 'B' && char.IsAsciiHexDigit(_text[index + 2]);

    private int ReadSymbol(int start, char c)
    {
        var text = _text;
        var next = start + 1 < text.Length ? text[start + 1] : '\0';
        switch (c)
        {
            case '!':
                _tokens.Add(new Token(Kind.Bang, start, 1, "!"));
                return start + 1;
            case '.':
                if (char.IsAsciiDigit(next))
                {
                    var end = start + 1;
                    while (end < text.Length && char.IsAsciiLetterOrDigit(text[end]))
                    {
                        end++;
                    }

                    throw Problem(RdlErrorCodes.Unsupported.Expression, $"The literal '{InputQuote.Of(text[start..end])}' is outside the expression subset: it takes whole numbers in decimal digits only.", text[start..end], start);
                }

                _tokens.Add(new Token(Kind.Dot, start, 1, "."));
                return start + 1;
            case '(':
                _tokens.Add(new Token(Kind.Open, start, 1, "("));
                return start + 1;
            case ')':
                _tokens.Add(new Token(Kind.Close, start, 1, ")"));
                return start + 1;
            case ',':
                _tokens.Add(new Token(Kind.Comma, start, 1, ","));
                return start + 1;
            case '&' when IsHexPrefix(start):
            {
                var end = start + 2;
                while (end < text.Length && char.IsAsciiLetterOrDigit(text[end]))
                {
                    end++;
                }

                throw Problem(RdlErrorCodes.Unsupported.Expression, $"The literal '{InputQuote.Of(text[start..end])}' is outside the expression subset: it takes whole numbers in decimal digits only.", text[start..end], start);
            }

            case '#':
            {
                var end = text.IndexOf('#', start + 1);
                end = end < 0 ? text.Length : end + 1;
                throw Problem(RdlErrorCodes.Unsupported.Expression, $"The date literal '{InputQuote.Of(text[start..end])}' is outside the expression subset.", text[start..end], start);
            }

            case '<' when next is '>' or '=' or '<':
            case '>' when next is '=' or '>':
                _tokens.Add(new Token(Kind.Operator, start, 2, text.Substring(start, 2)));
                return start + 2;
            case '*' or '/' or '+' or '-' or '&' or '=' or '<' or '>' or '\\' or '^':
                _tokens.Add(new Token(Kind.Operator, start, 1, c.ToString()));
                return start + 1;
            case '[':
            {
                var end = text.IndexOf(']', start + 1);
                end = end < 0 ? text.Length : end + 1;
                throw Problem(RdlErrorCodes.Unsupported.Expression, $"The bracketed name '{InputQuote.Of(text[start..end])}' is outside the expression subset.", text[start..end], start);
            }

            default:
            {
                var length = char.IsHighSurrogate(c) && char.IsLowSurrogate(next) ? 2 : 1;
                var found = text.Substring(start, length);
                throw Problem(RdlErrorCodes.Invalid.Expression, $"The character '{InputQuote.Of(found)}' has no meaning in a Visual Basic expression.", found, start);
            }
        }
    }

    private static bool Is(Token token, string word) =>
        token.Kind == Kind.Name && string.Equals(token.Text, word, StringComparison.OrdinalIgnoreCase);

    /// <summary>The binary operators Visual Basic has, the ones of the subset with their precedence; others are refused.</summary>
    private (RdlBinaryOperator Operator, int Precedence)? BinaryOperator(Token token)
    {
        if (token.Kind == Kind.Operator)
        {
            switch (token.Text)
            {
                case "*": return (RdlBinaryOperator.Multiply, PrecedenceMultiply);
                case "/": return (RdlBinaryOperator.Divide, PrecedenceMultiply);
                case "+": return (RdlBinaryOperator.Add, PrecedenceAdd);
                case "-": return (RdlBinaryOperator.Subtract, PrecedenceAdd);
                case "&": return (RdlBinaryOperator.Concatenate, PrecedenceConcatenate);
                case "=": return (RdlBinaryOperator.Equal, PrecedenceRelational);
                default:
                    throw Problem(RdlErrorCodes.Unsupported.Expression, $"The operator '{InputQuote.Of(token.Text)}' is outside the expression subset.", token.Text, token.Start);
            }
        }

        if (Is(token, "Or"))
        {
            return (RdlBinaryOperator.Or, PrecedenceOr);
        }

        if (token.Kind == Kind.Name && IsRefusedOperatorWord(token.Text))
        {
            throw Problem(RdlErrorCodes.Unsupported.Expression, $"The operator '{InputQuote.Of(token.Text)}' is outside the expression subset.", token.Text, token.Start);
        }

        return null;
    }

    private static readonly HashSet<string> RefusedOperatorWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "And", "AndAlso", "OrElse", "Xor", "Mod", "Like", "Is", "IsNot",
    };

    private static bool IsRefusedOperatorWord(string word) => RefusedOperatorWords.Contains(word);

    private RdlExpression ParseExpression(int pending)
    {
        if (++_depth > RdlInputLimits.MaxExpressionDepth)
        {
            var token = Peek;
            throw Problem(RdlErrorCodes.Unsupported.Expression, $"The expression nests operators, brackets and IIf more than {RdlInputLimits.MaxExpressionDepth} deep.", token.Text, token.Start);
        }

        RdlExpression left;
        var first = Peek;
        if (Is(first, "Not"))
        {
            Take();
            var operand = ParseExpression(PrecedenceNot);
            left = Deeper(new RdlNot(At(first.Start), operand), first, operand);
        }
        else if (first.Kind == Kind.Operator && first.Text is "-" or "+")
        {
            throw Problem(RdlErrorCodes.Unsupported.Expression, $"The unary operator '{first.Text}' is outside the expression subset.", first.Text, first.Start);
        }
        else
        {
            left = ParsePrimary();
        }

        while (true)
        {
            var token = Peek;
            if (BinaryOperator(token) is not { } binary || binary.Precedence <= pending)
            {
                break;
            }

            Take();
            var right = ParseExpression(binary.Precedence);
            left = Deeper(new RdlBinary(left.Position, binary.Operator, left, right, At(token.Start)), token, left, right);
        }

        _depth--;
        return left;
    }

    /// <summary>Records the depth of a new node, one more than its deepest operand; refuses it past the limit.</summary>
    private RdlExpression Deeper(RdlExpression node, Token at, params ReadOnlySpan<RdlExpression?> operands)
    {
        var depth = 1;
        foreach (var operand in operands)
        {
            if (operand is not null)
            {
                depth = Math.Max(depth, _depths.GetValueOrDefault(operand, 1) + 1);
            }
        }

        if (depth > RdlInputLimits.MaxExpressionDepth)
        {
            throw Problem(RdlErrorCodes.Unsupported.Expression, $"The expression nests operators, brackets and IIf more than {RdlInputLimits.MaxExpressionDepth} deep.", at.Text, at.Start);
        }

        _depths[node] = depth;
        return node;
    }

    private RdlExpression ParsePrimary()
    {
        var token = Take();
        switch (token.Kind)
        {
            case Kind.String:
                return new RdlStringLiteral(At(token.Start), token.Text);
            case Kind.Integer:
                return new RdlIntegerLiteral(At(token.Start), long.Parse(token.Text, NumberStyles.None, CultureInfo.InvariantCulture));
            case Kind.Open:
            {
                var inner = ParseExpression(PrecedenceNone);
                Expect(Kind.Close);
                return inner;
            }

            case Kind.Name:
                return ParseName(token);
            default:
                throw Unexpected(token);
        }
    }

    private Token Expect(Kind kind)
    {
        var token = Peek;
        if (token.Kind != kind)
        {
            throw Unexpected(token);
        }

        return Take();
    }

    private RdlExpression ParseName(Token name)
    {
        var position = At(name.Start);
        if (Is(name, "True") || Is(name, "False"))
        {
            return new RdlBooleanLiteral(position, Is(name, "True"));
        }

        if (Is(name, "Nothing"))
        {
            return new RdlNothingLiteral(position);
        }

        if (Is(name, "vbNewLine") || Is(name, "vbCrLf"))
        {
            return new RdlStringLiteral(position, "\r\n");
        }

        if (IsRefusedOperatorWord(name.Text) || Is(name, "Not") || Is(name, "Or"))
        {
            throw Unexpected(name);
        }

        if (Peek.Kind == Kind.Bang)
        {
            return ParseCollection(name, position);
        }

        if (Peek.Kind == Kind.Open && Is(name, "IIf"))
        {
            return ParseIIf(name, position);
        }

        if (Peek.Kind == Kind.Open && Function(name.Text) is { } function)
        {
            return ParseCall(name, position, function);
        }

        // Any other name: a function, a constant, a member of Code or of an object: refused with the name as written.
        var full = name.Text;
        while (Peek.Kind == Kind.Dot && _tokens[_next + 1].Kind == Kind.Name)
        {
            Take();
            full += "." + Take().Text;
        }

        throw Problem(RdlErrorCodes.Unsupported.Function, $"The function or name '{InputQuote.Of(full)}' is outside the expression subset.", full, name.Start);
    }

    private static RdlFunction? Function(string name) =>
        name.ToUpperInvariant() switch
        {
            "FIRST" => RdlFunction.First,
            "SUM" => RdlFunction.Sum,
            "COUNTROWS" => RdlFunction.CountRows,
            "CSTR" => RdlFunction.CStr,
            _ => null,
        };

    private RdlExpression ParseCollection(Token collection, TextPosition position)
    {
        var bang = Take();
        var member = Peek;
        if (member.Kind != Kind.Name)
        {
            throw Unexpected(member);
        }

        Take();
        var path = $"{collection.Text}!{member.Text}";
        var isFields = Is(collection, "Fields");
        if (!isFields && !Is(collection, "Parameters"))
        {
            throw Problem(RdlErrorCodes.Unsupported.Function, $"The collection '{InputQuote.Of(path)}' is outside the expression subset.", path, collection.Start);
        }

        if (Peek.Kind != Kind.Dot || _tokens[_next + 1].Kind != Kind.Name)
        {
            throw Problem(RdlErrorCodes.Unsupported.Function, $"'{InputQuote.Of(path)}' without '.Value' is outside the expression subset.", path, collection.Start);
        }

        var dot = Take();
        var property = Take();
        if (isFields || Is(collection, "Parameters"))
        {
            // White space around '!' or '.' makes the whole rendering fail in Visual Basic's reading of RDL.
            foreach (var (before, after) in new[] { (collection, bang), (bang, member), (member, dot), (dot, property) })
            {
                if (after.Start > before.Start + before.Length)
                {
                    throw Problem(RdlErrorCodes.Invalid.Expression, $"'{InputQuote.Of(path)}' has white space around '!' or '.'.", _text[(before.Start + before.Length)..after.Start], before.Start + before.Length);
                }
            }
        }

        if (!Is(property, "Value"))
        {
            var full = $"{path}.{property.Text}";
            throw Problem(RdlErrorCodes.Unsupported.Function, $"The member '{InputQuote.Of(full)}' is outside the expression subset: it takes '.Value' only.", full, collection.Start);
        }

        if (Peek.Kind is Kind.Dot or Kind.Open or Kind.Bang)
        {
            var after = Peek;
            throw Problem(RdlErrorCodes.Unsupported.Expression, $"A member access or call on '{InputQuote.Of(path)}.Value' is outside the expression subset.", after.Text, after.Start);
        }

        return isFields ? new RdlFieldReference(position, member.Text) : new RdlParameterReference(position, member.Text);
    }

    /// <summary><c>IIf(condition, whenTrue, whenFalse)</c>: exactly three arguments, as Visual Basic's function takes.</summary>
    private RdlExpression ParseIIf(Token name, TextPosition position)
    {
        Take();
        var (arguments, close) = ParseArguments();
        if (arguments.Count != 3)
        {
            var at = arguments.Count > 3 ? arguments[3].Start : close;
            throw Problem(RdlErrorCodes.Invalid.Expression, $"{name.Text} takes three arguments: a condition, the value when it is true and the value when it is false.", at.Kind == Kind.Close ? name.Text : at.Text, at.Start);
        }

        return Deeper(new RdlIIf(position, arguments[0].Expression, arguments[1].Expression, arguments[2].Expression), name, arguments[0].Expression, arguments[1].Expression, arguments[2].Expression);
    }

    /// <summary>The arguments of a call after its opening bracket, up to and with its closing bracket.</summary>
    private (List<(RdlExpression Expression, Token Start)> Arguments, Token Close) ParseArguments()
    {
        var arguments = new List<(RdlExpression Expression, Token Start)>();
        if (Peek.Kind != Kind.Close)
        {
            while (true)
            {
                var start = Peek;
                arguments.Add((ParseExpression(PrecedenceNone), start));
                if (Peek.Kind == Kind.Comma)
                {
                    Take();
                    continue;
                }

                break;
            }
        }

        return (arguments, Expect(Kind.Close));
    }

    private RdlExpression ParseCall(Token name, TextPosition position, RdlFunction function)
    {
        var open = Take();
        var (arguments, close) = ParseArguments();
        var (least, most) = function switch
        {
            RdlFunction.CountRows => (0, 1),
            RdlFunction.CStr => (1, 1),
            _ => (1, 2),
        };
        if (arguments.Count < least)
        {
            throw Problem(RdlErrorCodes.Invalid.Expression, $"{name.Text} needs {least} argument{(least == 1 ? string.Empty : "s")}.", name.Text, close.Start);
        }

        if (arguments.Count > most)
        {
            var extra = arguments[most].Start;
            // CStr takes one argument in Visual Basic; an aggregate's further arguments (recursive) are RDL outside the subset.
            throw function == RdlFunction.CStr
                ? Problem(RdlErrorCodes.Invalid.Expression, "CStr takes one argument.", extra.Text, extra.Start)
                : Problem(RdlErrorCodes.Unsupported.Expression, $"A further argument of {name.Text} is outside the expression subset.", extra.Text, extra.Start);
        }

        RdlExpression? argument = null;
        RdlExpression? scope = null;
        Token scopeStart = open;
        if (function == RdlFunction.CountRows)
        {
            if (arguments.Count == 1)
            {
                (scope, scopeStart) = arguments[0];
            }
        }
        else
        {
            argument = arguments[0].Expression;
            if (arguments.Count == 2)
            {
                (scope, scopeStart) = arguments[1];
            }
        }

        if (scope is null)
        {
            return Deeper(new RdlCall(position, function, argument, null, position), name, argument);
        }

        if (scope is not RdlStringLiteral literal)
        {
            throw Problem(RdlErrorCodes.Unsupported.Expression, $"The scope of {name.Text} must be a string constant.", scopeStart.Text, scopeStart.Start);
        }

        return Deeper(new RdlCall(position, function, argument, literal.Value, literal.Position), name, argument);
    }
}
