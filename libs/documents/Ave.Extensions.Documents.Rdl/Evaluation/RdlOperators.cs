using System;
using System.Globalization;
using Ave.Extensions.Documents.Rdl.Expressions;

namespace Ave.Extensions.Documents.Rdl.Evaluation;

/// <summary>An expression that fails while the report is evaluated: in a text run it prints <c>#Error</c> with a warning;
/// where the report cannot print without it, the evaluation fails.</summary>
internal sealed class RdlFailure(RdlWarningKind kind, string message) : Exception(message)
{
    public RdlWarningKind Kind { get; } = kind;

    public static RdlFailure Format() => new(RdlWarningKind.Expression, "Input string was not in a correct format.");

    public static RdlFailure NotADate(string text) => new(RdlWarningKind.Expression, $"Conversion from string \"{text}\" to type 'Date' is not valid.");

    public static RdlFailure DivideByZero() => new(RdlWarningKind.Expression, "Attempted to divide by zero.");

    public static RdlFailure NotDefined(string operation, RdlValue left, RdlValue right) =>
        new(RdlWarningKind.Expression, $"Operator '{operation}' is not defined for {Name(left.Kind)} and {Name(right.Kind)}.");

    public static string Name(RdlValueKind kind) => kind switch
    {
        RdlValueKind.Null => "Nothing",
        RdlValueKind.Int32 => "Integer",
        RdlValueKind.Int64 => "Long",
        RdlValueKind.DateTime => "Date",
        _ => kind.ToString(),
    };
}

/// <summary>
/// The operators of the expression subset with Visual Basic's late-bound meaning, by the rules the reference cases
/// measure (tools/reference/reportviewer/README.md, "Operators and types", "Types at their edges", "Values the
/// evaluator guesses"); what no case measures is marked "Not measured" where it is decided. A whole number that leaves
/// its range widens (Int32 to Int64, Int64 to Decimal), <c>/</c> divides as Double unless a Decimal takes part, a null
/// counts as 0 or the empty string, a string that meets a number is read as a number in the report's language, <c>+</c>
/// of a date and a string joins them.
/// </summary>
internal static class RdlOperators
{
    public static RdlValue Binary(RdlBinaryOperator op, RdlValue left, RdlValue right, RdlLanguage language) =>
        op switch
        {
            RdlBinaryOperator.Concatenate => RdlText.Convert(left, language) + RdlText.Convert(right, language),
            RdlBinaryOperator.Equal => Equal(left, right, language),
            RdlBinaryOperator.Or => Or(left, right, language),
            _ => Arithmetic(op, left, right, language),
        };

    private static RdlValue Arithmetic(RdlBinaryOperator op, RdlValue left, RdlValue right, RdlLanguage language)
    {
        // Measured (data-guessed-values): a date and a string join, the date in its default print. Not measured: a date
        // at midnight (here without its time, as CStr) and a date with a null.
        if (op == RdlBinaryOperator.Add
            && ((left.Kind is RdlValueKind.String or RdlValueKind.Null && right.Kind is RdlValueKind.String or RdlValueKind.Null && !(left.IsNull && right.IsNull))
                || (left.Kind, right.Kind) is (RdlValueKind.DateTime, RdlValueKind.String) or (RdlValueKind.String, RdlValueKind.DateTime)))
        {
            return RdlText.Convert(left, language) + RdlText.Convert(right, language);
        }

        var a = Numeric(op, left, right, language);
        var b = Numeric(op, right, left, language);
        if (op == RdlBinaryOperator.Divide)
        {
            if (a.Kind == RdlValueKind.Double || b.Kind == RdlValueKind.Double || (a.Kind != RdlValueKind.Decimal && b.Kind != RdlValueKind.Decimal))
            {
                return ToDouble(a) / ToDouble(b);
            }

            var divisor = ToDecimal(b);
            if (divisor == 0)
            {
                throw RdlFailure.DivideByZero();
            }

            try
            {
                return ToDecimal(a) / divisor;
            }
            catch (OverflowException)
            {
                // Measured (data-guessed-values): a Decimal quotient past the Decimal range is the quotient of the two as
                // Singles, which prints seven digits (1.584563E+29). Not measured: that Single in further arithmetic,
                // here a Double.
                return RdlValue.Single((float)ToDecimal(a) / (float)ToDecimal(b));
            }
        }

        var kind = (RdlValueKind)Math.Max((int)a.Kind, (int)b.Kind);
        switch (kind)
        {
            case RdlValueKind.Int32:
            {
                long x = a.Int32, y = b.Int32;
                var result = op switch { RdlBinaryOperator.Add => x + y, RdlBinaryOperator.Subtract => x - y, _ => x * y };
                return result is >= int.MinValue and <= int.MaxValue ? (RdlValue)(int)result : (RdlValue)result;
            }

            case RdlValueKind.Int64:
            {
                Int128 x = ToInt64(a), y = ToInt64(b);
                var result = op switch { RdlBinaryOperator.Add => x + y, RdlBinaryOperator.Subtract => x - y, _ => x * y };
                return result >= long.MinValue && result <= long.MaxValue ? (RdlValue)(long)result : Decimal(op, ToInt64(a), ToInt64(b));
            }

            case RdlValueKind.Decimal:
                return Decimal(op, ToDecimal(a), ToDecimal(b));
            default:
            {
                double x = ToDouble(a), y = ToDouble(b);
                return op switch { RdlBinaryOperator.Add => x + y, RdlBinaryOperator.Subtract => x - y, _ => x * y };
            }
        }
    }

    private static RdlValue Decimal(RdlBinaryOperator op, decimal x, decimal y)
    {
        try
        {
            return op switch { RdlBinaryOperator.Add => x + y, RdlBinaryOperator.Subtract => x - y, _ => x * y };
        }
        catch (OverflowException)
        {
            double a = (double)x, b = (double)y;
            return op switch { RdlBinaryOperator.Add => a + b, RdlBinaryOperator.Subtract => a - b, _ => a * b };
        }
    }

    /// <summary>An operand of an arithmetic operator as a number: a null as Int32 0, a Boolean as -1 or 0 (Int32), a
    /// string read as a Double; a date has no arithmetic.</summary>
    private static RdlValue Numeric(RdlBinaryOperator op, RdlValue value, RdlValue other, RdlLanguage language) =>
        value.Kind switch
        {
            RdlValueKind.Null => (RdlValue)0,
            RdlValueKind.Boolean => (RdlValue)(value.Boolean ? -1 : 0),
            RdlValueKind.String => RdlText.TryNumber(value.String, language, out var number) ? (RdlValue)number : throw RdlFailure.Format(),
            RdlValueKind.DateTime => throw RdlFailure.NotDefined(Symbol(op), value, other),
            _ => value,
        };

    private static string Symbol(RdlBinaryOperator op) => op switch
    {
        RdlBinaryOperator.Add => "+",
        RdlBinaryOperator.Subtract => "-",
        RdlBinaryOperator.Multiply => "*",
        RdlBinaryOperator.Divide => "/",
        RdlBinaryOperator.Concatenate => "&",
        RdlBinaryOperator.Or => "Or",
        _ => "=",
    };

    public static long ToInt64(RdlValue value) => value.Kind == RdlValueKind.Int32 ? value.Int32 : value.Int64;

    public static decimal ToDecimal(RdlValue value) => value.Kind switch
    {
        RdlValueKind.Int32 => value.Int32,
        RdlValueKind.Int64 => value.Int64,
        _ => value.Decimal,
    };

    public static double ToDouble(RdlValue value) => value.Kind switch
    {
        RdlValueKind.Int32 => value.Int32,
        RdlValueKind.Int64 => value.Int64,
        RdlValueKind.Decimal => (double)value.Decimal,
        _ => value.Double,
    };

    /// <summary><c>=</c>: numbers by value across types, strings exactly (case included), a null as the other side's
    /// zero (0, the empty string), a string against a number read as a number, a Boolean against a number as -1 or 0, a
    /// date against a string read as a date.</summary>
    public static RdlValue Equal(RdlValue left, RdlValue right, RdlLanguage language)
    {
        if (left.IsNull && right.IsNull)
        {
            return true;
        }

        if (left.IsNull || right.IsNull)
        {
            // Measured against 0, "", a Boolean and a date: a null is the other side's zero (False, the smallest date).
            var value = left.IsNull ? right : left;
            return value.Kind switch
            {
                RdlValueKind.String => value.String.Length == 0,
                RdlValueKind.Boolean => !value.Boolean,
                RdlValueKind.DateTime => value.DateTime == default,
                _ => Compare(value, 0) == 0,
            };
        }

        if (left.Kind == RdlValueKind.String && right.Kind == RdlValueKind.String)
        {
            return string.Equals(left.String, right.String, StringComparison.Ordinal);
        }

        if (left.Kind == RdlValueKind.Boolean && right.Kind == RdlValueKind.Boolean)
        {
            return left.Boolean == right.Boolean;
        }

        if ((left.Kind, right.Kind) is (RdlValueKind.Boolean, RdlValueKind.String) or (RdlValueKind.String, RdlValueKind.Boolean))
        {
            var boolean = left.Kind == RdlValueKind.Boolean ? left.Boolean : right.Boolean;
            return Boolean(left.Kind == RdlValueKind.String ? left.String : right.String, language) == boolean;
        }

        if (left.Kind == RdlValueKind.DateTime || right.Kind == RdlValueKind.DateTime)
        {
            var date = left.Kind == RdlValueKind.DateTime ? left : right;
            var other = left.Kind == RdlValueKind.DateTime ? right : left;
            return other.Kind switch
            {
                RdlValueKind.DateTime => date.DateTime == other.DateTime,
                RdlValueKind.String => TryDate(other.String, language, out var read) ? date.DateTime == read : throw RdlFailure.NotADate(other.String),
                _ => throw RdlFailure.NotDefined("=", left, right),
            };
        }

        var a = left.Kind == RdlValueKind.Boolean ? (RdlValue)(left.Boolean ? -1 : 0) : left.Kind == RdlValueKind.String ? Read(left.String, language) : left;
        var b = right.Kind == RdlValueKind.Boolean ? (RdlValue)(right.Boolean ? -1 : 0) : right.Kind == RdlValueKind.String ? Read(right.String, language) : right;
        return Compare(a, b) == 0;
    }

    /// <summary>A string read as a Boolean (README of the reference, "Types at their edges"): <c>True</c> or <c>False</c>
    /// in any casing, else a number, true unless zero. Not measured: spaces around <c>True</c>.</summary>
    private static bool Boolean(string text, RdlLanguage language) =>
        text.Equals("True", StringComparison.OrdinalIgnoreCase) || (!text.Equals("False", StringComparison.OrdinalIgnoreCase) && (RdlText.TryNumber(text, language, out var number) ? number != 0 : throw RdlFailure.Format()));

    private static RdlValue Read(string text, RdlLanguage language) => RdlText.TryNumber(text, language, out var number) ? (RdlValue)number : throw RdlFailure.Format();

    public static int Compare(RdlValue a, RdlValue b) =>
        a.Kind == RdlValueKind.Double || b.Kind == RdlValueKind.Double
            ? ToDouble(a).CompareTo(ToDouble(b))
            : ToDecimal(a).CompareTo(ToDecimal(b));

    /// <summary>A date read from a string in the report's language: <c>yyyy-MM-dd</c> or the language's short date, with
    /// a time after it: <c> HH:mm:ss</c>, or the language's long time after the short date (measured,
    /// <c>data-guessed-values</c>: en-US reads <c>3/15/2026 2:30:05 PM</c> and not <c>15-3-2026 14:30:05</c>, nl-NL
    /// reads the second and not the first). Not measured: <c>THH:mm:ss</c>.</summary>
    private static bool TryDate(string text, RdlLanguage language, out DateTime value)
    {
        var trimmed = text.Trim();
        string[] patterns = language == RdlLanguage.NlNl
            ? ["yyyy-MM-dd", "yyyy-MM-ddTHH:mm:ss", "yyyy-MM-dd HH:mm:ss", "d-M-yyyy", "d-M-yyyy H:mm:ss"]
            : ["yyyy-MM-dd", "yyyy-MM-ddTHH:mm:ss", "yyyy-MM-dd HH:mm:ss", "M/d/yyyy", "M/d/yyyy h:mm:ss tt"];
        return DateTime.TryParseExact(trimmed, patterns, DateTimeFormatInfo.InvariantInfo, DateTimeStyles.None, out value);
    }

    /// <summary><c>Not</c>: a Boolean negated; a whole number bit by bit; a null as Int32 0 (so <c>-1</c>); a decimal, a
    /// double or a numeric string first to a Long (Visual Basic's <c>CLng</c>, midpoints to even).</summary>
    public static RdlValue Not(RdlValue value, RdlLanguage language)
    {
        switch (value.Kind)
        {
            case RdlValueKind.Boolean:
                return !value.Boolean;
            case RdlValueKind.Null:
                return -1;
            case RdlValueKind.Int32:
                return ~value.Int32;
            case RdlValueKind.Int64:
                return ~value.Int64;
            case RdlValueKind.DateTime:
                throw new RdlFailure(RdlWarningKind.Expression, "Operator 'Not' is not defined for Date.");
            default:
                return ~Long(value, language);
        }
    }

    /// <summary>A Decimal, a Double or a numeric string as a Long (Visual Basic's <c>CLng</c>, midpoints to even); past
    /// the Long range it fails.</summary>
    private static long Long(RdlValue value, RdlLanguage language)
    {
        var number = value.Kind switch
        {
            RdlValueKind.String => RdlText.TryNumber(value.String, language, out var read) ? read : throw RdlFailure.Format(),
            RdlValueKind.Decimal => (double)Math.Round(value.Decimal, MidpointRounding.ToEven),
            _ => value.Double,
        };
        var whole = Math.Round(number, MidpointRounding.ToEven);
        if (double.IsNaN(whole) || whole < long.MinValue || whole >= 9223372036854775808d)
        {
            throw new RdlFailure(RdlWarningKind.Expression, "Arithmetic operation resulted in an overflow.");
        }

        return (long)whole;
    }

    /// <summary>The condition of <c>IIf</c> (measured, <c>data-iif-branches</c>, <c>data-iif-constants</c>): a Boolean as
    /// it is; a number true unless zero; a null false; a string read as a Boolean or a number (<c>"True"</c>,
    /// <c>"12"</c>; <c>"abc"</c> and <c>""</c> fail); a date fails. Unlike <c>Hidden</c>, which takes a Boolean or a null
    /// only.</summary>
    public static bool Condition(RdlValue value, RdlLanguage language) => value.Kind switch
    {
        RdlValueKind.Null => false,
        RdlValueKind.Boolean => value.Boolean,
        RdlValueKind.String => Boolean(value.String, language),
        RdlValueKind.DateTime => throw new RdlFailure(RdlWarningKind.Expression, "Conversion from type 'Date' to type 'Boolean' is not valid."),
        _ => Compare(value, 0) != 0,
    };

    /// <summary><c>Or</c> (measured, <c>data-iif-compare-or</c>, <c>data-iif-constants</c>): of two Booleans the logical
    /// or, a null and a string beside a Boolean read as one (a null false, a string as <see cref="Boolean"/>); else bit by
    /// bit on whole numbers, a Boolean counting -1 or 0 and a null 0, a Decimal, a Double or a string first a Long
    /// (<c>CLng</c>), also of two strings (<c>data-iif-rules</c>); Int32 when both are Int32 (or count as one), else Int64
    /// (not told by a case: a whole number either way). A date fails. Not measured: two nulls (here Int32 0, Visual
    /// Basic's <c>Nothing Or Nothing</c>) and a string beside a null (here a Long).</summary>
    public static RdlValue Or(RdlValue left, RdlValue right, RdlLanguage language)
    {
        if (left.Kind == RdlValueKind.DateTime || right.Kind == RdlValueKind.DateTime)
        {
            throw RdlFailure.NotDefined("Or", left, right);
        }

        if ((left.Kind == RdlValueKind.Boolean && right.Kind is RdlValueKind.Boolean or RdlValueKind.Null or RdlValueKind.String)
            || (right.Kind == RdlValueKind.Boolean && left.Kind is RdlValueKind.Null or RdlValueKind.String))
        {
            var a = Condition(left, language);
            return Condition(right, language) || a;
        }

        if (Small(left) && Small(right))
        {
            return Int32(left) | Int32(right);
        }

        return Whole(left, language) | Whole(right, language);

        static bool Small(RdlValue value) => value.Kind is RdlValueKind.Null or RdlValueKind.Boolean or RdlValueKind.Int32;

        static int Int32(RdlValue value) => value.Kind switch
        {
            RdlValueKind.Null => 0,
            RdlValueKind.Boolean => value.Boolean ? -1 : 0,
            _ => value.Int32,
        };

        static long Whole(RdlValue value, RdlLanguage language) => value.Kind switch
        {
            RdlValueKind.Int64 => value.Int64,
            RdlValueKind.Null or RdlValueKind.Boolean or RdlValueKind.Int32 => Int32(value),
            _ => Long(value, language),
        };
    }
}
