namespace Ave.Extensions.Documents.Rdl;

/// <summary>
/// The limits of the RDL reader (docs/architecture.md, "Bounded work"). The reader builds its tree of elements without
/// recursion and then walks it, one call per level; the expression parser calls itself once per level of brackets and
/// operators. Both depths are bounded, so a hostile file cannot exhaust the stack. Every other part of the reader costs
/// at most a constant per character of the input.
/// </summary>
internal static class RdlInputLimits
{
    /// <summary>The deepest nesting of elements the reader takes: 256 (a report item in a rectangle takes three levels,
    /// so this allows rectangles about 80 deep). Deeper is <see cref="RdlErrorCodes.Unsupported.Element"/> at the first
    /// element past it, and the elements inside it are not read.</summary>
    public const int MaxDepth = 256;

    /// <summary>The deepest nesting of operators, brackets and <c>IIf</c> in one expression: 256. Deeper is
    /// <see cref="RdlErrorCodes.Unsupported.Expression"/> at the place it is reached.</summary>
    public const int MaxExpressionDepth = 256;
}
