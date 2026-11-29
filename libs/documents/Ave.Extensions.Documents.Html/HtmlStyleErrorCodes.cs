using Ave.Extensions.Documents.Core;
using Ave.Extensions.ErrorPaths;

namespace Ave.Extensions.Documents.Html;

/// <summary>
/// Errors of the HTML front-end's style resolution, under <c>Documents.Html</c> next to the parser's
/// (<c>Ave.Extensions.Documents.Html.Parsing.HtmlErrorCodes</c>). The CSS reader's diagnostics keep their own codes
/// (<c>Documents.Css</c>). Which diagnostic refuses a document: <see cref="HtmlStyleDiagnostics.ClassOf"/>.
/// </summary>
public static class HtmlStyleErrorCodes
{
    /// <summary><c>Documents.Html</c>.</summary>
    public static readonly ErrorCode _ = DocumentErrorCodes._ / "Html";

    /// <summary>Valid HTML the front-end does not implement: refused by default.</summary>
    public static class Unsupported
    {
        /// <summary><c>Documents.Html.Unsupported</c>.</summary>
        public static readonly ErrorCode _ = HtmlStyleErrorCodes._ / "Unsupported";

        /// <summary>A presentational attribute the front-end does not map (HTML Standard §15), or whose mapping is a
        /// value the engine does not support (<c>align=left</c> on an image makes it float). Metadata: Value (the
        /// attribute), SourceFile, SourceLine, SourceColumn.</summary>
        public static readonly ErrorCode Attribute = _ / "Attribute";

        /// <summary>An element outside the profile: a form control that would be drawn (input, button, select, textarea,
        /// meter, progress have a native appearance and widget styles the engine does not have); an element Chromium
        /// gives rules or a layout of its own (details, summary, option, svg, math …); an element whose user-agent
        /// style the engine does not support (sub, del …). Metadata: Value (the element's name), SourceFile,
        /// SourceLine, SourceColumn.</summary>
        public static readonly ErrorCode Element = _ / "Element";

        /// <summary>A script a browser would run (a script element with no type, a JavaScript type, module or
        /// importmap; an event handler attribute such as <c>onload</c>): the engine runs no scripts, so what the script
        /// changes would be missing. Metadata: Value (<c>script</c> or the attribute), SourceFile, SourceLine,
        /// SourceColumn.</summary>
        public static readonly ErrorCode Script = _ / "Script";

        /// <summary>A document in quirks mode (no doctype, or a legacy one): its rendering has rules the engine does not
        /// implement (HTML Standard §15.3.9 margin collapsing, the quirks of CSS). Metadata: SourceFile.</summary>
        public static readonly ErrorCode QuirksMode = _ / "QuirksMode";

        /// <summary>A computed value box generation does not draw (<c>Boxes/BoxProperties.cs</c>, one row per property):
        /// the print would differ from Chromium's. Metadata: Property, Value, SourceFile, SourceLine, SourceColumn (the
        /// element's start tag).</summary>
        public static readonly ErrorCode Value = _ / "Value";

        /// <summary>A rendered element whose rendering no property says and box generation does not draw (br, wbr, img,
        /// q). Metadata: Value (the element's name), SourceFile, SourceLine, SourceColumn.</summary>
        public static readonly ErrorCode Rendering = _ / "Rendering";

        /// <summary>A block-level box inside an inline box (CSS 2.1 §9.2.1.1, the inline box broken around it). Metadata:
        /// Value (the element's name), SourceFile, SourceLine, SourceColumn.</summary>
        public static readonly ErrorCode BlockInInline = _ / "BlockInInline";

        /// <summary>A table whose structure the document model's table does not have in the same form (CSS 2.1 §17.2,
        /// <c>Boxes/TableBoxes.cs</c>): a table part outside the part it belongs in, which CSS would wrap in anonymous
        /// table boxes (§17.2.1); a caption or a footer group; a header group after a body group; a table, group or row
        /// without rows or cells; column sizes the model cannot give. Metadata: Value (what is refused), SourceFile,
        /// SourceLine, SourceColumn.</summary>
        public static readonly ErrorCode Table = _ / "Table";

        /// <summary>A list whose structure or numbering the document model's list does not have in the same form
        /// (<c>Boxes/HtmlBoxGenerator.Lists.cs</c>): a child of a list element that is not a list item; a <c>start</c> or
        /// <c>value</c> beyond a 32-bit integer, or a number that leaves it; a <c>value</c> in a reversed list, or outside an
        /// <c>ol</c> where the list shows numbers; an item outside a list element that a list's numbering, or an item of
        /// another parent, would number; the marker of a decorated item; lists deeper or longer than the model allows
        /// (these fail under every policy). Metadata: Value (what is refused), SourceFile, SourceLine, SourceColumn.</summary>
        public static readonly ErrorCode List = _ / "List";

        /// <summary>A counter the engine does not count as Chromium does (<c>Boxes/HtmlBoxGenerator.Counters.cs</c>): a
        /// <c>counter-reset</c>, <c>counter-increment</c> or <c>counter-set</c> that takes a counter beyond a 32-bit integer
        /// (Chromium clamps it; refused at the declaration); a <c>counters()</c> of more levels than
        /// <see cref="Css.CssInputLimits.MaxCountersLevels"/>, or generated text longer than
        /// <see cref="Css.CssInputLimits.MaxGeneratedTextLength"/> once the counters are in it (refused at the <c>content</c>
        /// declaration, the text left out); more live counters than <see cref="Css.CssInputLimits.MaxLiveCounters"/> (fails
        /// under every policy). Metadata: Value (the counter), Property, SourceFile, SourceLine, SourceColumn.</summary>
        public static readonly ErrorCode Counter = _ / "Counter";

        /// <summary>A background on the root or body element, which Chromium paints on the page canvas (CSS Backgrounds 3
        /// §2.11.2); the document model has no page background. Metadata: Property, Value, SourceFile, SourceLine,
        /// SourceColumn.</summary>
        public static readonly ErrorCode CanvasBackground = _ / "CanvasBackground";

        /// <summary>An <c>@page</c> rule with a page selector or a page-margin rule, or a declaration in it other than
        /// <c>size</c> and the margins, or a value of those not drawn. Metadata: Value, SourceFile, SourceLine,
        /// SourceColumn.</summary>
        public static readonly ErrorCode PageRule = _ / "PageRule";

        /// <summary>Text or a box whose font no family of its <c>font-family</c> list gives at its weight and style: no
        /// <c>@font-face</c> rule and no font of the caller's set (there are no system fonts and no fallback per
        /// character); or a generic family, or the initial value, the caller's <c>GenericFamilies</c> do not map, or map
        /// to a name no face answers. Metadata: Value (the family list), SourceFile, SourceLine, SourceColumn.</summary>
        public static readonly ErrorCode Font = _ / "Font";

        /// <summary>Boxes nested deeper than the document model allows (<c>ModelLimits.MaxNestingDepth</c>). Metadata:
        /// Value (the limit), SourceFile, SourceLine, SourceColumn (the first element too deep).</summary>
        public static readonly ErrorCode TooDeep = _ / "TooDeep";

        /// <summary>A character in the text that is not drawn: a control character other than tab, line feed and carriage
        /// return (Chromium draws form feed and next line, U+0085, as a missing glyph one em wide), the line and
        /// paragraph separators (a space that does not collapse), a noncharacter or half of a surrogate pair. One
        /// per text that holds any: Value (the first such code point), Offset (its place in the text), Count (how many
        /// the text holds), SourceFile, SourceLine, SourceColumn (where the text starts).</summary>
        public static readonly ErrorCode Character = _ / "Character";

        /// <summary>An element's language (<c>lang</c>, or <c>xml:lang</c> in the XML namespace) that differs from its
        /// parent's and is not written: not a well-formed language tag (THE RULE FOR A LANGUAGE TAG, <c>LanguageTags</c>), or
        /// empty (the language is unknown, which a PDF/UA-1 <c>/Lang</c> cannot say: veraPDF rule 7.2-29 asks a tag). The
        /// element is drawn, with its parent's language. Metadata: Property (<c>lang</c>), Value (the tag), SourceFile,
        /// SourceLine, SourceColumn (the start tag).</summary>
        public static readonly ErrorCode Language = _ / "Language";

        /// <summary>An <c>a</c> element with an <c>href</c> whose link is not made: its URL by THE RULE FOR A LINK'S URL IN
        /// HTML (<c>LinkUrls</c>) names no element of the document (<c>#…</c>), is relative without an <c>http</c> or <c>https</c>
        /// base, or is refused by THE RULE FOR A LINK'S URI (<c>LinkUris</c>: a scheme other than http, https, mailto and tel,
        /// such as javascript, file or data); or the link lies inside another link, or outside a line of text. Metadata:
        /// Property (<c>href</c>, or <c>title</c> for a description text may not hold), Value (the href), SourceFile,
        /// SourceLine, SourceColumn (the start tag).</summary>
        public static readonly ErrorCode Link = _ / "Link";

        /// <summary>An inline element with its own background, border, padding or horizontal margin (an inline box) where this
        /// version does not draw one: around an image that lies inside a link too. The image is not drawn.
        /// Metadata: Property, Value, SourceFile, SourceLine, SourceColumn (the start tag).</summary>
        public static readonly ErrorCode InlineBox = _ / "InlineBox";

        /// <summary>A <c>meta</c> element whose <c>content</c>, or a <c>title</c> element whose text, the document's metadata
        /// does not take, by THE RULE FOR A DOCUMENT'S METADATA IN HTML (<c>HtmlMetadata</c>) and THE RULE FOR A DOCUMENT'S
        /// METADATA TEXT (<c>MetadataTexts</c>): an author or description longer than its limit, or a text holding a control
        /// character or a character XML does not allow. The document is drawn without that title, author or description.
        /// Metadata: Property (<c>content</c>, or <c>text</c> for a title), Value (the <c>name</c>, <c>author</c> or
        /// <c>description</c>, or <c>title</c>), SourceFile, SourceLine, SourceColumn (the start tag).</summary>
        public static readonly ErrorCode Metadata = _ / "Metadata";
    }

    /// <summary>Options that cannot be used, a caller's error: a family name of <c>GenericFamilies</c> that is empty, holds a
    /// control character, is too long or is itself a generic family keyword (Metadata: Property (the option), Value); a
    /// rule of <c>HtmlBoxOptions.MissingCharacters</c> that returns an offset outside the text it was given or the default
    /// value of the array (Metadata: Property).</summary>
    public static readonly ErrorCode InvalidOptions = _ / "InvalidOptions";

    /// <summary>A document with no element (made in code; the parser always makes the html element): there is nothing to
    /// style, and the resolution fails. Metadata: SourceFile.</summary>
    public static readonly ErrorCode NoDocumentElement = _ / "NoDocumentElement";

    /// <summary>Parts of the document that do not apply, as in a browser: listed, never refused.</summary>
    public static class Ignored
    {
        /// <summary><c>Documents.Html.Ignored</c>.</summary>
        public static readonly ErrorCode _ = HtmlStyleErrorCodes._ / "Ignored";

        /// <summary>A style or link element whose style sheet does not apply: an alternate or disabled link, a type
        /// other than CSS, media that do not match, a title outside the preferred style sheet set. Metadata: Value (the
        /// element's name), SourceFile, SourceLine, SourceColumn.</summary>
        public static readonly ErrorCode StyleSheet = _ / "StyleSheet";
    }

    /// <summary>Resources the document names.</summary>
    public static class Resource
    {
        /// <summary><c>Documents.Html.Resource</c>.</summary>
        public static readonly ErrorCode _ = HtmlStyleErrorCodes._ / "Resource";

        /// <summary>A style sheet (a link element or an @import) the caller's resolver did not give, or the caller gave
        /// no resolver: the document would be drawn without the styles it names. Refused. Metadata: Value (the URL),
        /// SourceFile, SourceLine, SourceColumn.</summary>
        public static readonly ErrorCode NotFound = _ / "NotFound";
    }
}

/// <summary>The one place that says which diagnostics of style resolution refuse a document.</summary>
public static class HtmlStyleDiagnostics
{
    /// <summary>The class of a diagnostic: a CSS diagnostic as <see cref="Css.CssDiagnostics.ClassOf"/> says; the
    /// HTML front-end's unsupported constructs and missing resources refuse; the HTML parser's parse errors are
    /// warnings (the parser recovered as the standard says, as a browser does).</summary>
    /// <param name="code">The diagnostic's code.</param>
    /// <returns>Its class.</returns>
    public static Css.DiagnosticClass ClassOf(ErrorCode code)
    {
        if (code == HtmlStyleErrorCodes.Unsupported._ || code.IsChildOf(HtmlStyleErrorCodes.Unsupported._)
            || code == HtmlStyleErrorCodes.Resource.NotFound)
        {
            return Css.DiagnosticClass.Refusal;
        }

        if (code == HtmlStyleErrorCodes.Ignored._ || code.IsChildOf(HtmlStyleErrorCodes.Ignored._))
        {
            return Css.DiagnosticClass.Ignored;
        }

        return Css.CssDiagnostics.ClassOf(code);
    }
}
