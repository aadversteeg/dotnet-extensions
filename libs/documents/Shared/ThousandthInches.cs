using System;
using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using Ave.Extensions.Documents.Fonts;

namespace Ave.Extensions.Documents;

// One source file, compiled into layout and into the RDL front-end as an internal class of each (a linked Compile item in
// each project file): the same unit and the same metrics for the lines layout builds and the least row height the
// front-end checks.

/// <summary>
/// The thousandth of an inch, 0.072 pt, the unit ReportViewer places text in (<c>LengthRounding.ThousandthInches</c>,
/// <c>FontMetricRounding.WindowsThousandthInches</c>), and a font's Windows ascent and descent, which
/// its lines are made of there.
/// </summary>
internal static class ThousandthInches
{
    /// <summary>Points per thousandth of an inch.</summary>
    public const double Points = 0.072;

    /// <summary>A length to the nearest thousandth of an inch, a half away from zero. A length a hair from a half only
    /// because points do not hold every thousandth exactly counts as that half.</summary>
    /// <param name="points">The length in points.</param>
    /// <returns>The length on the grid, in points.</returns>
    public static double Nearest(double points)
    {
        var units = Math.Abs(points) / Points;
        return Math.CopySign(Math.Floor(units + 0.5 + 1e-6), points) * Points;
    }

    /// <summary>A place on the grid that starts at <paramref name="origin"/>: the nearest point of it.</summary>
    /// <param name="value">The place, in points.</param>
    /// <param name="origin">Where the grid starts, in points.</param>
    /// <returns>The place on the grid.</returns>
    public static double OnGrid(double value, double origin) => origin + Nearest(value - origin);

    private static readonly ConditionalWeakTable<TrueTypeFont, Tuple<int, int>> WindowsMetrics = new();

    /// <summary>The font's 'OS/2' usWinAscent and usWinDescent (both positive), in design units, read from its file: the
    /// font was read whole before, so its 'OS/2' table is there and long enough.</summary>
    /// <param name="font">The font.</param>
    /// <returns>The ascent and the descent.</returns>
    public static (int Ascent, int Descent) WindowsAscentDescent(TrueTypeFont font)
    {
        var found = WindowsMetrics.GetValue(font, static font => Read(font.FileData.Span));
        return (found.Item1, found.Item2);
    }

    // The table directory (OpenType spec, "Organization of an OpenType font"): numTables at byte 4, then one record of
    // 16 bytes per table from byte 12: tag, checksum, offset, length. usWinAscent and usWinDescent lie at bytes 74 and 76
    // of 'OS/2' in every version.
    private static Tuple<int, int> Read(ReadOnlySpan<byte> file)
    {
        var count = BinaryPrimitives.ReadUInt16BigEndian(file[4..]);
        for (var index = 0; index < count; index++)
        {
            var record = file.Slice(12 + (16 * index), 16);
            if (record[0] == 'O' && record[1] == 'S' && record[2] == '/' && record[3] == '2')
            {
                var table = file[(int)BinaryPrimitives.ReadUInt32BigEndian(record[8..])..];
                return Tuple.Create((int)BinaryPrimitives.ReadUInt16BigEndian(table[74..]), (int)BinaryPrimitives.ReadUInt16BigEndian(table[76..]));
            }
        }

        throw new InvalidOperationException("The font has no 'OS/2' table, which the font reader requires.");
    }
}
