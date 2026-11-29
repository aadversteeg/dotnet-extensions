using System;
using System.Collections.Immutable;
using System.Text;
using Ave.Extensions.Documents.Core;
using Ave.Extensions.Documents.DocumentModel;
using Ave.Extensions.Documents.Fonts;
using Ave.Extensions.ErrorPaths;

namespace Ave.Extensions.Documents.Html.Boxes;

/// <summary>How to turn a styled HTML document into the document model (<see cref="HtmlBoxGenerator"/>).</summary>
public sealed record HtmlBoxOptions
{
    private readonly ImmutableHashSet<string>? _schemes;

    /// <summary>No fonts, no resources, refuse what is not drawn.</summary>
    public static HtmlBoxOptions Default { get; } = new();

    /// <summary>The caller's fonts. A family the document names is taken from its <c>@font-face</c> rules first, then from
    /// these; there are no system fonts and no fallback per character.</summary>
    public FontSet Fonts { get; init; } = new([]);

    /// <summary>The families the generic families and the initial value of <c>font-family</c> stand for; a generic
    /// family they do not map is refused (<see cref="Boxes.GenericFamilies"/>).</summary>
    public GenericFamilies GenericFamilies { get; init; } = GenericFamilies.None;

    /// <summary>Gives the images and the font files the document names (<see cref="ResourceResolver"/>). Null, the
    /// default, is the resolver the styled document was resolved with (<see cref="HtmlStyleOptions.Resources"/>), also
    /// for a copy of it made with <c>with</c>; so a caller sets it once, on the style options, and here only to differ.
    /// When neither gives one, each resource needed is not there. It is asked for a URL as resolved; a URL written in a
    /// style sheet was resolved when the document was styled (<see cref="BaseUrl"/>).</summary>
    public ResourceResolver? Resources { get; init; }

    /// <summary>The document's URL: the base of the references written in the document that box generation resolves, the
    /// source of an <c>img</c> and the target of a link. Null, the default, is the base URL the styled document was
    /// resolved with (<see cref="HtmlStyleOptions.BaseUrl"/>); when neither gives one the document has none (URLs are then
    /// passed as written).</summary>
    /// <remarks>A URL written in a style sheet (an <c>@import</c>, a font file of an <c>@font-face</c> rule, an image in
    /// the <c>content</c> of a page-margin box) was resolved when the document was styled, against the base that held
    /// then: the sheet's own location, or for a <c>style</c> element the document's base under the style options (their
    /// base URL, or a <c>base</c> element they allowed). Box generation does not resolve it again, and neither this base
    /// URL nor <see cref="AllowBaseElement"/> changes it; only a font file or a margin-box image that styling left without
    /// any base (<see cref="Css.Rules.FontFaceRule.BaseUrl"/> null) is resolved against this base URL, never against a
    /// <c>base</c> element. Style options with a base URL and box options with none cannot mean "no base URL": box
    /// generation then takes the one the document was styled with.</remarks>
    public string? BaseUrl { get; init; }

    /// <summary>Whether a <c>base</c> element may replace <see cref="BaseUrl"/> for the references written in the document
    /// that box generation resolves, images and links (<see cref="HtmlStyleOptions.AllowBaseElement"/>); a URL written in
    /// a style sheet keeps the base it was resolved against when the document was styled (<see cref="BaseUrl"/>).
    /// When this and <see cref="BaseUrl"/> are both left at their defaults (false and null), box generation does what the
    /// styled document was resolved with: its base URL and whether its <c>base</c> element replaces it; true here allows
    /// the base element whatever the style options said. So a document styled with the base element allowed is given
    /// boxes without it only when a base URL is set here.</summary>
    public bool AllowBaseElement { get; init; }

    /// <summary>The URL schemes the resolver may be asked for (<see cref="HtmlStyleOptions.AllowedResourceSchemes"/>), as
    /// names in lower case. Null, the default, is the set the styled document was resolved with when its style resolution
    /// had a resolver, else <c>http</c> and <c>https</c>, also for a copy of the styled document made with <c>with</c>
    /// (the set is data of the document); so a caller sets it once, on the style options, and here only to differ.</summary>
    /// <exception cref="ArgumentException">A name is null or not a scheme by the URL Standard's syntax (§4.4, scheme
    /// state: an ASCII letter, then ASCII letters, digits, <c>+</c>, <c>-</c> or <c>.</c>, without the colon), such as
    /// <c>"file:"</c>, <c>" file "</c>, <c>"*"</c> or <c>""</c>.</exception>
    public ImmutableHashSet<string>? AllowedResourceSchemes
    {
        get => _schemes;
        init => _schemes = value is null ? null : ResourceTable.Schemes(value, nameof(AllowedResourceSchemes));
    }

    /// <summary>Refuse (the default) or only warn; what <see cref="UnsupportedPolicy.Warn"/> does with a value that is not
    /// drawn is said at <see cref="HtmlBoxGenerator"/>.</summary>
    public UnsupportedPolicy Unsupported { get; init; } = UnsupportedPolicy.Refuse;

    /// <summary>The characters of a text a face has no glyph for, each with the offset of its cluster: the shaper's own
    /// rule (<c>Shaper.MissingCharacters</c> of the typesetting package, which <c>HtmlRendering</c> gives; a front-end does
    /// not reference the shaper). With it, box generation refuses every such character of the document at its own place
    /// (<see cref="HtmlBoxGenerator"/>); without it (null, the default), layout refuses those of the first paragraph that
    /// has one, at the line of its text.</summary>
    /// <remarks>
    /// The contract of the rule. It is given a text (UTF-16; a character that needs no glyph is already replaced by the
    /// zero width space U+200B, so every offset stays where it is) and the face that draws it, and it may be asked again
    /// for one character with each other face of the element's family list. It returns the characters the face has no
    /// glyph for, each with the offset of its cluster in the text it was given, in UTF-16 code units, from 0 to one less
    /// than the text's length; an empty array when the face has them all; never the default value of
    /// <see cref="ImmutableArray{T}"/>. A result that breaks this is refused once, with
    /// <see cref="HtmlStyleErrorCodes.InvalidOptions"/> and a message that says what was broken. The rule must not throw:
    /// an exception it throws is not caught and leaves <see cref="HtmlBoxGenerator.Generate"/> as it is.
    /// </remarks>
    public Func<string, TrueTypeFont, ImmutableArray<(int Offset, Rune Character)>>? MissingCharacters { get; init; }
}

/// <summary>The document model of an HTML document, with the fonts its text uses.</summary>
/// <param name="Document">The document, for <c>DocumentLayout.Run</c>.</param>
/// <param name="Fonts">The fonts layout needs: every face the text and the boxes use, from the <c>@font-face</c> rules and
/// the caller's set.</param>
/// <param name="Diagnostics">The style resolution's diagnostics and those of box generation (under
/// <see cref="UnsupportedPolicy.Warn"/>, also the refusals).</param>
public sealed record HtmlBoxes(StyledDocument Document, FontSet Fonts, ValueList<Error> Diagnostics);
