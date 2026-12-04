namespace Ave.Extensions.Documents.Core;

/// <summary>
/// Whether a line may break inside a word that fits no line: the CSS property <c>overflow-wrap</c> (CSS Text 3 §5.5, "This
/// property specifies whether the UA may break at otherwise disallowed points within a line to prevent overflow"). Inherited;
/// the initial value is <see cref="Normal"/>. It acts only on text that wraps (<see cref="TextWrapMode.Wrap"/>).
/// </summary>
public enum OverflowWrap
{
    /// <summary>Lines break only at their soft wrap opportunities; a word wider than its line overflows it (<c>normal</c>).</summary>
    Normal,

    /// <summary>A word that fits no line is cut where the line is full, between two characters, when the line has no
    /// other place to end (<c>anywhere</c>: "an otherwise unbreakable sequence of characters may be broken at an arbitrary
    /// point if there are no otherwise-acceptable break points in the line"). A word that does not fit after other words
    /// moves to the next line first; a place where the line may end inside the word, such as after a hyphen, comes before
    /// the cut. The cut lies between two glyph clusters and adds no hyphen.</summary>
    Anywhere,
}
