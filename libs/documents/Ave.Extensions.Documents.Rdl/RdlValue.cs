using System;

namespace Ave.Extensions.Documents.Rdl;

/// <summary>The types a value of the caller's data can have (README.md, "Report definitions (RDL)").</summary>
public enum RdlValueKind
{
    /// <summary>No value: a null, which prints nothing.</summary>
    Null,

    /// <summary>A <see cref="string"/>.</summary>
    String,

    /// <summary>A <see cref="bool"/>.</summary>
    Boolean,

    /// <summary>An <see cref="int"/>.</summary>
    Int32,

    /// <summary>A <see cref="long"/>.</summary>
    Int64,

    /// <summary>A <see cref="decimal"/>, its scale kept (1234.50 prints <c>1234.50</c>).</summary>
    Decimal,

    /// <summary>A <see cref="double"/>.</summary>
    Double,

    /// <summary>A <see cref="System.DateTime"/>.</summary>
    DateTime,
}

/// <summary>
/// One value of the caller's data: a field of a row. The value keeps the type it is given, also when the report
/// declares the field otherwise (a string "010" in a field the report uses as a number stays a string). The default
/// value is <see cref="Null"/>.
/// </summary>
public readonly record struct RdlValue
{
    private readonly object? _value;

    private RdlValue(RdlValueKind kind, object? value)
    {
        Kind = kind;
        _value = value;
    }

    /// <summary>The value's type.</summary>
    public RdlValueKind Kind { get; }

    /// <summary>The null value.</summary>
    public static RdlValue Null => default;

    internal bool IsNull => Kind == RdlValueKind.Null;

    internal bool IsNumber => Kind is RdlValueKind.Int32 or RdlValueKind.Int64 or RdlValueKind.Decimal or RdlValueKind.Double;

    internal string String => (string)_value!;

    internal bool Boolean => (bool)_value!;

    internal int Int32 => (int)_value!;

    internal long Int64 => (long)_value!;

    internal decimal Decimal => (decimal)_value!;

    /// <summary>A Double, or the Single a Decimal quotient past the Decimal range gives (Visual Basic divides the two as
    /// Singles then), which keeps the kind Double and prints with seven digits (<see cref="IsSingle"/>).</summary>
    internal double Double => _value is float single ? single : (double)_value!;

    internal bool IsSingle => _value is float;

    internal DateTime DateTime => (DateTime)_value!;

    /// <summary>A string; a null string gives <see cref="Null"/>.</summary>
    /// <param name="value">The string.</param>
    public static implicit operator RdlValue(string? value) => value is null ? default : new RdlValue(RdlValueKind.String, value);

    /// <summary>A Boolean.</summary>
    /// <param name="value">The Boolean.</param>
    public static implicit operator RdlValue(bool value) => new(RdlValueKind.Boolean, value);

    /// <summary>A 32-bit whole number.</summary>
    /// <param name="value">The number.</param>
    public static implicit operator RdlValue(int value) => new(RdlValueKind.Int32, value);

    /// <summary>A 64-bit whole number.</summary>
    /// <param name="value">The number.</param>
    public static implicit operator RdlValue(long value) => new(RdlValueKind.Int64, value);

    /// <summary>A decimal, its scale kept.</summary>
    /// <param name="value">The number.</param>
    public static implicit operator RdlValue(decimal value) => new(RdlValueKind.Decimal, value);

    /// <summary>A double.</summary>
    /// <param name="value">The number.</param>
    public static implicit operator RdlValue(double value) => new(RdlValueKind.Double, value);

    internal static RdlValue Single(float value) => new(RdlValueKind.Double, value);

    /// <summary>A date and time.</summary>
    /// <param name="value">The date and time.</param>
    public static implicit operator RdlValue(DateTime value) => new(RdlValueKind.DateTime, value);
}
