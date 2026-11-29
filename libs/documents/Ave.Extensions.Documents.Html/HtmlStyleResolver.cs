using System;
using System.Collections.Generic;
using System.Linq;
using Ave.Extensions.Documents.Core;
using Ave.Extensions.Documents.Css;
using Ave.Extensions.Documents.Css.Cascade;
using Ave.Extensions.Documents.Css.Media;
using Ave.Extensions.Documents.Css.Rules;
using Ave.Extensions.Documents.Css.Syntax;
using Ave.Extensions.Documents.Html.Parsing;
using Ave.Extensions.ErrorPaths;
using Ave.Extensions.Functional;

namespace Ave.Extensions.Documents.Html;

/// <summary>
/// Resolves the styles of a parsed HTML document: the user-agent style sheet (HTML Standard §15), the document's
/// <c>style</c> elements and linked style sheets in tree order with their imports (CSS Cascade 5 §2), the
/// <c>style</c> attributes and the presentational hints, through the CSS cascade to the computed value of every
/// registered property on every element.
/// </summary>
/// <remarks>
/// <para>Style sheets (HTML Standard §4.2.4, §4.2.6, §4.6.7.20): a <c>style</c> element of type text/css (or no
/// type) and a <c>link</c> whose rel has the keyword stylesheet (not alternate) apply when their media attribute
/// matches; of the sheets with a title, only those of the first title apply (the preferred style sheet set). Template
/// contents are not part of the document and carry no styles. URLs are resolved against the document's base URL (the
/// first <c>base</c> element with an href, against <see cref="HtmlStyleOptions.BaseUrl"/>) and, in a style sheet, its
/// own URL.</para>
/// <para>Refusals (<see cref="HtmlStyleDiagnostics.ClassOf"/>) are collected from every part; with
/// <see cref="UnsupportedPolicy.Refuse"/> a document with any fails with all of them, with
/// <see cref="UnsupportedPolicy.Warn"/> it is resolved and they are among the diagnostics.</para>
/// </remarks>
public static class HtmlStyleResolver
{
    /// <summary>Resolves the styles of a document.</summary>
    /// <param name="parsed">The document, as the HTML parser gave it.</param>
    /// <param name="options">The media, values, resources, base URL and policy.</param>
    /// <returns>The styled document; or, under <see cref="UnsupportedPolicy.Refuse"/>, the refusals; or, under either
    /// policy, the first limit of the readers that was reached (<c>TooLarge</c>, <c>TooDeep</c>): resolution stops
    /// there and returns no partly styled document.</returns>
    public static Result<StyledHtmlDocument, Error> Resolve(HtmlParseResult parsed, HtmlStyleOptions options)
    {
        // The parser always makes the html element; a document made in code may have none, and nothing to style.
        if (parsed.Document.DocumentElement is null)
        {
            return Result<StyledHtmlDocument, Error>.Failure(new Error(HtmlStyleErrorCodes.NoDocumentElement, "The document has no element to style.")
                .With(ErrorMetadataKeys.SourceFile, parsed.SourceName));
        }

        // The caller's resolver is asked at most once per URL in this resolution, and in the box generation of its result.
        var resources = ResourceTable.Once(options.Resources, options.AllowedResourceSchemes, $"{nameof(HtmlStyleOptions)}.{nameof(HtmlStyleOptions.AllowedResourceSchemes)}");
        var run = new Run(parsed, options with { Resources = resources });
        if (run.Resolve() is not { } styled)
        {
            return Result<StyledHtmlDocument, Error>.Failure(run.Limit!.Value);
        }

        ResourceTable.Remember(styled, resources);

        var refusals = styled.Diagnostics.Where(error => HtmlStyleDiagnostics.ClassOf(error.Code) == DiagnosticClass.Refusal).ToList();
        return options.Unsupported == UnsupportedPolicy.Refuse && refusals.Count > 0
            ? Result<StyledHtmlDocument, Error>.Failure(DiagnosticLimits.Aggregate(refusals))
            : Result<StyledHtmlDocument, Error>.Success(styled);
    }

    /// <summary>The form controls, outside the profile: refused when they would be drawn.</summary>
    internal static readonly string[] FormControls = ["input", "button", "select", "textarea", "meter", "progress"];

    /// <summary>The HTML elements outside the profile that Chromium 159 styles with rules or a layout of their own the engine does
    /// not have (measured): refused wherever they are, with the reason.</summary>
    internal static readonly IReadOnlyDictionary<string, string> OutsideProfile = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["details"] = "a disclosure widget (its marker and its closed content)",
        ["summary"] = "a disclosure widget (its marker and its closed content)",
        ["marquee"] = "a scrolling box",
        ["option"] = "a form control",
        ["optgroup"] = "a form control",
        ["audio"] = "media controls",
        ["canvas"] = "a surface drawn by scripts",
        ["embed"] = "an embedded document or plug-in",
        ["iframe"] = "an embedded document",
        ["object"] = "an embedded document or plug-in",
        ["noscript"] = "the engine runs no scripts, and a browser that does hides its content",
        ["fencedframe"] = "an embedded document",
        ["geolocation"] = "a permission control",
    };

    /// <summary>The script types a browser runs (HTML Standard §4.12.1.1: no type, a JavaScript MIME type, module,
    /// importmap); any other type is a data block, which is never run.</summary>
    private static readonly HashSet<string> ScriptTypes = new(StringComparer.Ordinal)
    {
        string.Empty, "module", "importmap", "application/ecmascript", "application/javascript", "application/x-ecmascript",
        "application/x-javascript", "text/ecmascript", "text/javascript", "text/javascript1.0", "text/javascript1.1",
        "text/javascript1.2", "text/javascript1.3", "text/javascript1.4", "text/javascript1.5", "text/jscript",
        "text/livescript", "text/x-ecmascript", "text/x-javascript",
    };

    /// <summary>One resolution: the diagnostics, the base URLs of the style sheets, the resources fetched.</summary>
    private sealed class Run(HtmlParseResult parsed, HtmlStyleOptions options)
    {
        private readonly List<Error> _diagnostics = [];
        private int _suppressed;
        private int _suppressedRefusals;
        private string? _firstSuppressedRefusal;
        private readonly HashSet<int> _renamed = [];
        private readonly Dictionary<StyleSheet, string?> _baseOf = new(ReferenceEqualityComparer.Instance);
        private readonly Dictionary<string, StyleSheet?> _fetched = new(StringComparer.Ordinal);
        private readonly string _sourceName = parsed.SourceName;
        private string? _documentBase;
        private HtmlElement? _body;

        /// <summary>The first limit reached: resolution stops at it.</summary>
        public Error? Limit { get; private set; }

        /// <summary>Collects the style sheets in tree order, builds the cascade index and computes every element's
        /// style, parents first.</summary>
        public StyledHtmlDocument? Resolve()
        {
            Keep(parsed.Diagnostics);
            var document = parsed.Document;
            if (document.Mode == DocumentMode.Quirks)
            {
                Keep(new Error(HtmlStyleErrorCodes.Unsupported.QuirksMode, "The document is in quirks mode (no doctype, or a legacy one); add <!DOCTYPE html>. Quirks-mode rendering is not supported.")
                    .With(ErrorMetadataKeys.SourceFile, _sourceName));
            }

            var tree = StyleElement.Tree(document);
            var elements = Descendants(tree).ToList();
            _body = elements.Select(item => item.Element).FirstOrDefault(element => element.IsHtml("body"));
            _documentBase = Urls.DocumentBase(document, options.BaseUrl, options.AllowBaseElement);
            if (!options.AllowBaseElement && Urls.BaseElement(document) is { } baseElement)
            {
                // The caller's base URL is the trust anchor: a document may not move its URLs elsewhere unless allowed.
                Keep(new Error(HtmlStyleErrorCodes.Unsupported.Element,
                        $"The <base href=\"{InputQuote.Of(baseElement.Attribute("href")!)}\"> is not honoured: the document's URLs are resolved against the caller's base URL. Remove the base element, or let the caller allow it (HtmlStyleOptions.AllowBaseElement).")
                    .With(ErrorMetadataKeys.Value, "base")
                    .WithSource(_sourceName, baseElement.Position));
            }
            else if (options.AllowBaseElement && Urls.BaseElement(document) is { } allowed && Urls.Resolved(allowed.Attribute("href")!, options.BaseUrl).Refusal is { } why)
            {
                // A browser moves the document's URLs to where it reads the href; the engine falls back to the caller's
                // base URL, so it says so.
                Keep(new Error(HtmlStyleErrorCodes.Unsupported.Element,
                        $"The <base href=\"{InputQuote.Of(allowed.Attribute("href")!)}\"> {why}; the document's URLs are resolved against the caller's base URL instead.")
                    .With(ErrorMetadataKeys.Value, "base")
                    .WithSource(_sourceName, allowed.Position));
            }

            var sheets = new List<CascadeSheet> { new(UserAgentStyleSheet.Sheet, CascadeOrigin.UserAgent) };
            sheets.AddRange(AuthorSheets(elements).Select(sheet => new CascadeSheet(sheet, CascadeOrigin.Author)));
            if (Limit is not null)
            {
                return null;
            }

            if (ReadOrNull(CascadeIndex.Build(sheets, options.Media, Import, sheet => _baseOf.GetValueOrDefault(sheet, _documentBase))) is not { } index)
            {
                return null;
            }

            var computer = new StyleComputer(index, options.Values);
            var language = DefaultLanguage(elements);
            if (Style(tree, computer, language) is not { } root)
            {
                Keep(computer.Diagnostics.Where((_, i) => !_renamed.Contains(i)));
                return null;
            }

            Keep(computer.Diagnostics.Where((_, i) => !_renamed.Contains(i)));
            var pages = Limit is null ? PageContextCascade.Compute(index, root.Style, options.Values) : Result<PageContexts, Error>.Success(PageContexts.None);
            if (pages.IsFailure)
            {
                // The page contexts share the document's cascade budget: a limit there is the document's.
                Keep(pages.Error);
                Limit ??= pages.Error;
                return null;
            }

            return Limit is null ? new StyledHtmlDocument(document, root, index.FontFaces, index.PageRules, Capped(_diagnostics), _sourceName) { Page = options.Page, PageContexts = pages.Value, ResourceSchemes = options.Resources is null ? ResourceTable.DefaultSchemeNames : ResourceTable.Names(options.AllowedResourceSchemes), Resources = options.Resources, BaseUrl = options.BaseUrl, AllowBaseElement = options.AllowBaseElement } : null;
        }

        /// <summary>Keeps a diagnostic, at most <see cref="HtmlInputLimits.MaxDiagnostics"/> in all (the parts are capped
        /// each, their sum is capped here); the rest are counted.</summary>
        private void Keep(Error error)
        {
            if (error.Code == DocumentErrorCodes.TooManyDiagnostics)
            {
                // A part's own summary: its counts join these, so the last summary counts everything left out.
                _suppressed += Count(error, ErrorMetadataKeys.Value, 1);
                _suppressedRefusals += Count(error, ErrorMetadataKeys.Refusals, 0);
                _firstSuppressedRefusal ??= error.Metadata is { } metadata && metadata.TryGetValue(ErrorMetadataKeys.FirstRefusal, out var first) ? first as string : null;
                return;
            }

            if (_diagnostics.Count < HtmlInputLimits.MaxDiagnostics)
            {
                _diagnostics.Add(error);
                return;
            }

            _suppressed++;
            if (HtmlStyleDiagnostics.ClassOf(error.Code) == DiagnosticClass.Refusal)
            {
                _suppressedRefusals++;
                _firstSuppressedRefusal ??= error.Message;
            }
        }

        private static int Count(Error error, string key, int otherwise) =>
            error.Metadata is { } metadata && metadata.TryGetValue(key, out var value) && value is int count ? count : otherwise;

        private void Keep(IEnumerable<Error> errors)
        {
            foreach (var error in errors)
            {
                Keep(error);
            }
        }

        /// <summary>What the CSS reader read, its diagnostics kept; or, when it failed, <paramref name="none"/> in its
        /// place and the error kept: an encoding it does not decode is a refusal (its branch is Unsupported), any other
        /// failure is a limit (TooLarge, TooDeep), where resolution stops (<see cref="Limit"/>).</summary>
        private T Read<T>(Result<CssResult<T>, Error> result, T none) =>
            result.Match(
                read =>
                {
                    Keep(read.Diagnostics);
                    return read.Value;
                },
                error =>
                {
                    Keep(error);
                    if (!error.Code.IsChildOf(CssErrorCodes.Unsupported._))
                    {
                        Limit ??= error;
                    }

                    return none;
                });

        private T? ReadOrNull<T>(Result<CssResult<T>, Error> result)
            where T : class =>
            Read<T?>(result.Match(read => Result<CssResult<T?>, Error>.Success(new CssResult<T?>(read.Value, read.Diagnostics)), Result<CssResult<T?>, Error>.Failure), null);

        /// <summary>The diagnostics kept, with one <see cref="DocumentErrorCodes.TooManyDiagnostics"/> for the rest.</summary>
        private ValueList<Error> Capped(List<Error> diagnostics) =>
            _suppressed == 0
                ? [.. diagnostics]
                : [.. diagnostics, WithFirstRefusal(new Error(DocumentErrorCodes.TooManyDiagnostics,
                        $"{_suppressed} more diagnostics are left out, {_suppressedRefusals} of them refusals{(_firstSuppressedRefusal is { } first ? $" (the first: {first})" : string.Empty)}; {HtmlInputLimits.MaxDiagnostics} are kept.")
                    .With(ErrorMetadataKeys.Value, _suppressed)
                    .With(ErrorMetadataKeys.Refusals, _suppressedRefusals)
                    .With(ErrorMetadataKeys.SourceFile, _sourceName))];

        private Error WithFirstRefusal(Error summary) =>
            _firstSuppressedRefusal is { } first ? summary.With(ErrorMetadataKeys.FirstRefusal, first) : summary;

        /// <summary>The start tag as the author wrote it, with its first attributes (a user-agent rule may select the
        /// element by one of them, as <c>[dir=rtl]</c> does): at most four, each value cut at 40 characters.</summary>
        private static string StartTag(HtmlElement html)
        {
            var tag = new System.Text.StringBuilder("<").Append(InputQuote.Of(html.LocalName));
            foreach (var attribute in html.Attributes.Take(4))
            {
                var value = attribute.Value.Length > 40 ? attribute.Value[..40] + "…" : attribute.Value;
                tag.Append(' ').Append(InputQuote.Of(attribute.LocalName)).Append("=\"").Append(InputQuote.Of(value)).Append('"');
            }

            return tag.Append(html.Attributes.Count > 4 ? " …>" : ">").ToString();
        }

        private static IEnumerable<StyleElement> Descendants(StyleElement root)
        {
            var pending = new Stack<StyleElement>();
            pending.Push(root);
            while (pending.Count > 0)
            {
                var element = pending.Pop();
                yield return element;
                for (var i = element.Children.Count - 1; i >= 0; i--)
                {
                    pending.Push(element.Children[i]);
                }
            }
        }

        // ---- the styled tree ----

        /// <summary>Styles an element and its subtree, parents first (the computer needs the parent's style). Without
        /// recursion: the elements being styled are kept on a stack of their own, so the depth of the document costs no
        /// thread stack.</summary>
        private StyledElement? Style(StyleElement root, StyleComputer computer, string? rootLanguage)
        {
            var open = new Stack<Open>();
            if (Begin(root, computer, rootLanguage, hidden: false) is not { } top)
            {
                return null;
            }

            open.Push(top);
            if (!Generated(top, computer, "before") || !Marker(top, computer))
            {
                return null;
            }

            while (true)
            {
                var current = open.Peek();
                var html = current.Element.Element;
                if (current.NextChild < html.Children.Count)
                {
                    switch (html.Children[current.NextChild++])
                    {
                        case HtmlElement:
                            if (Begin(current.Element.Children[current.NextElement++], computer, current.Language, current.Hidden) is not { } child)
                            {
                                return null;
                            }

                            open.Push(child);
                            if (!Generated(child, computer, "before") || !Marker(child, computer))
                            {
                                return null;
                            }

                            break;
                        case HtmlText text:
                            current.Children.Add(new StyledText(text, current.Style));
                            break;
                    }

                    continue;
                }

                if (!Generated(current, computer, "after"))
                {
                    return null;
                }

                open.Pop();
                var styled = new StyledElement(html, current.Style, current.Language, [.. current.Children]) { Marker = current.Marker };
                if (open.Count == 0)
                {
                    return styled;
                }

                open.Peek().Children.Add(styled);
            }
        }

        /// <summary>Computes an element's style, refuses it where it is outside the profile, and opens it for its children; null
        /// at a limit (kept in <see cref="Limit"/>).</summary>
        private Open? Begin(StyleElement element, StyleComputer computer, string? inheritedLanguage, bool hidden)
        {
            var html = element.Element;
            var own = OwnDeclarations(element);
            var mark = computer.DiagnosticCount;
            var computed = computer.Compute(element, own);
            if (computed.IsFailure || Limit is not null)
            {
                if (computed.IsFailure)
                {
                    // The computer fails only at a limit of the cascade.
                    Keep(computed.Error);
                    Limit ??= computed.Error;
                }

                return null;
            }

            var style = computed.Value;
            if (html.IsHtml("img") && IsSizedInline(style) && Image(html, out var source) is var image && image != ImageState.There)
            {
                RefuseBrokenImage(element, source);
                if (image == ImageState.Unknown && FallbackLosesItsSizes(html, style))
                {
                    // Bytes the engine does not read as an image (a GIF, an SVG, or no image at all; or no resolver to
                    // ask): Chromium keeps the sizes when it shows them, and makes them auto when it does not.
                    RefuseUnknownImage(html, source);
                }
                else if (image == ImageState.Missing && FallbackLosesItsSizes(html, style))
                {
                    // Computed again with the three sizes auto as the last important declarations of the style
                    // attribute, which no author rule overrides (CSS Cascade 5 §6.2, element-attached declarations):
                    // the same element and declarations, so no new diagnostic; at most once per img.
                    computed = computer.Compute(element, own with { StyleAttribute = [.. own.StyleAttribute, .. AutoSizes()] });
                    if (computed.IsFailure)
                    {
                        Keep(computed.Error);
                        Limit ??= computed.Error;
                        return null;
                    }

                    style = computed.Value;
                }
            }

            hidden |= style[Css.Properties.PropertyRegistry.Display] is Css.Values.CssKeyword { Name: "none" };
            var refused = RefuseElement(element, hidden);
            NameTheElement(computer, mark, html, refused || (hidden && html.Namespace == ElementNamespace.Html && FormControls.Contains(html.LocalName)));
            return new Open(element, style, Language(element) ?? inheritedLanguage, hidden) { Refused = refused };
        }

        /// <summary>The elements whose <c>::before</c> and <c>::after</c> draw nothing in Chromium 159, also with
        /// content (measured: case <c>gc-nothing</c>): nothing is generated and nothing is reported.</summary>
        private static readonly HashSet<string> NoGeneratedContent = new(StringComparer.Ordinal) { "img", "br" };

        /// <summary>Why an element cannot hold generated text, or null when it can: Chromium makes anonymous boxes for
        /// it in a table and its parts (Chromium 159, measured: <c>tr::before</c> becomes a cell before the row's
        /// first one), a list's children are its items here, and the other void elements are not measured.</summary>
        private static string? RefusedHost(HtmlElement html) => html.LocalName switch
        {
            "table" or "thead" or "tbody" or "tfoot" or "tr" => "Chromium draws it in an anonymous table cell, which is not drawn here; put the text in a cell",
            "ul" or "ol" or "menu" or "dir" => "the children of a list are its items here; put the text in an li",
            "area" or "base" or "col" or "colgroup" or "embed" or "hr" or "input" or "link" or "meta" or "source" or "track" or "wbr" => "generated text on this element is not measured; put the text in the HTML",
            _ => null,
        };

        /// <summary>
        /// Adds the text an element's <c>::before</c> (first, before its children) or <c>::after</c> (last) generates as
        /// an inline child: an element of the styled tree with the pseudo-element's style and one text, in the same
        /// inline formatting context as the element's own text (CSS Pseudo 4 §4.1: the pseudo-elements are children of the
        /// originating element), so white space collapses across the join and no break opportunity is added there
        /// (measured: cases <c>gc-string-space</c>, <c>gc-string-nobreak</c>). Nothing for a hidden or refused element, an
        /// element outside the HTML namespace, or <c>img</c> and <c>br</c>. False at a limit.
        /// </summary>
        private bool Generated(Open element, StyleComputer computer, string pseudoElement)
        {
            var html = element.Element.Element;
            if (element.Hidden || element.Refused || html.Namespace != ElementNamespace.Html || NoGeneratedContent.Contains(html.LocalName))
            {
                return true;
            }

            var generated = computer.ComputePseudoElement(element.Element, pseudoElement, RefusedHost(html));
            if (generated.IsFailure)
            {
                Keep(generated.Error);
                Limit ??= generated.Error;
                return false;
            }

            if (generated.Value is not { } content)
            {
                return true;
            }

            var text = new HtmlText(content.Text, content.Position);
            var box = new HtmlElement(ElementNamespace.Html, "::" + pseudoElement, [], [text], null, content.Position);
            var node = new StyledElement(box, content.Style, element.Language, [new StyledText(text, content.Style)]) { Generated = content };
            if (pseudoElement == "before")
            {
                element.Children.Insert(0, node);
            }
            else
            {
                element.Children.Add(node);
            }

            return true;
        }

        /// <summary>The style of a list item's <c>::marker</c> (CSS Lists 3 §3.1), kept on the item; nothing for an element
        /// that is not a list item, a hidden or refused one, or one outside the HTML namespace. False at a limit.</summary>
        private bool Marker(Open element, StyleComputer computer)
        {
            if (element.Hidden || element.Refused || element.Element.Element.Namespace != ElementNamespace.Html
                || element.Style[Css.Properties.PropertyRegistry.Display] is not Css.Values.CssKeyword { Name: "list-item" })
            {
                return true;
            }

            var marker = computer.ComputeMarker(element.Element);
            if (marker.IsFailure)
            {
                Keep(marker.Error);
                Limit ??= marker.Error;
                return false;
            }

            element.Marker = marker.Value;
            return true;
        }

        /// <summary>An element whose children are being styled: its style, language, whether it is hidden, the styled
        /// children so far, and where the walk of its children is.</summary>
        private sealed class Open(StyleElement element, ComputedStyle style, string? language, bool hidden)
        {
            public StyleElement Element { get; } = element;

            public ComputedStyle Style { get; } = style;

            public string? Language { get; } = language;

            public bool Hidden { get; } = hidden;

            /// <summary>Whether the element itself is refused: it generates no text.</summary>
            public bool Refused { get; init; }

            /// <summary>The style of its <c>::marker</c>, or null.</summary>
            public MarkerStyle? Marker { get; set; }

            public List<StyledNode> Children { get; } = [];

            /// <summary>The next of the element's child nodes.</summary>
            public int NextChild { get; set; }

            /// <summary>The next of its element children (<see cref="StyleElement.Children"/>).</summary>
            public int NextElement { get; set; }
        }

        /// <summary>Refuses an element outside the profile at its start tag: a form control that would be drawn, an element of
        /// <see cref="OutsideProfile"/>, an svg or math element (their own matching and style rules), a script a
        /// browser would run, an event handler attribute. True when the element itself is refused.</summary>
        private bool RefuseElement(StyleElement element, bool hidden)
        {
            var html = element.Element;
            void Refuse(ErrorCode code, string message, string value) =>
                Keep(new Error(code, message).With(ErrorMetadataKeys.Value, value).WithSource(_sourceName, html.Position));

            var refused = true;
            switch (html.Namespace)
            {
                case ElementNamespace.Html when !hidden && FormControls.Contains(html.LocalName):
                    Refuse(HtmlStyleErrorCodes.Unsupported.Element, $"The form control <{InputQuote.Of(html.LocalName)}> is not supported.", html.LocalName);
                    break;
                case ElementNamespace.Html when OutsideProfile.TryGetValue(html.LocalName, out var reason):
                    Refuse(HtmlStyleErrorCodes.Unsupported.Element, $"The element <{InputQuote.Of(html.LocalName)}> is not supported: {reason}.", html.LocalName);
                    break;
                case ElementNamespace.Html when html.LocalName == "script" && IsRunnable(html):
                    Refuse(HtmlStyleErrorCodes.Unsupported.Script, "The script is not run: the engine runs no scripts, and a browser would run this one.", "script");
                    break;
                case ElementNamespace.Svg when html.LocalName == "svg":
                case ElementNamespace.MathMl when html.LocalName == "math":
                    Refuse(HtmlStyleErrorCodes.Unsupported.Element, $"The element <{InputQuote.Of(html.LocalName)}> is not supported: {(html.LocalName == "svg" ? "SVG" : "MathML")} content has matching and style rules of its own.", html.LocalName);
                    break;
                default:
                    refused = false;
                    break;
            }

            if (html.Namespace == ElementNamespace.Html)
            {
                RefuseAttributes(element);
            }

            var handlers = html.Namespace == ElementNamespace.Html ? element.Attributes.EventHandlers : [];
            if (_diagnostics.Count >= HtmlInputLimits.MaxDiagnostics)
            {
                // Past the cap only the number counts: an element made again for a token with many handlers costs one step.
                _suppressed += handlers.Count;
                _suppressedRefusals += handlers.Count;
                return refused;
            }

            foreach (var attribute in handlers)
            {
                Keep(new Error(HtmlStyleErrorCodes.Unsupported.Script, $"The event handler attribute {InputQuote.Of(attribute.LocalName)} is not run: the engine runs no scripts, and a browser would run this one.")
                    .With(ErrorMetadataKeys.Value, InputQuote.Data(attribute.LocalName))
                    .WithSource(_sourceName, attribute.Position));
            }

            return refused;
        }

        /// <summary>Refuses the attributes of an HTML element that make Chromium 159 style the document by a rule the
        /// engine does not keep, each measured:
        /// <list type="bullet">
        /// <item>a Content-Security-Policy pragma in head (§4.2.5.3; CSP 3 §6.1.4): its style-src, style-src-elem,
        /// style-src-attr and default-src directives drop style elements, style attributes and linked sheets;</item>
        /// <item>a color-scheme meta (§4.2.5.1) other than normal or light: <c>dark</c> makes the text white;</item>
        /// <item>autofocus (§6.6.7): the element is focused, so it draws a focus ring and :focus matches;</item>
        /// <item>the charset of a style sheet link (§4.6.7.20, obsolete): Chromium decodes the sheet by it.</item>
        /// </list></summary>
        private void RefuseAttributes(StyleElement element)
        {
            var html = element.Element;
            void Refuse(string attribute, string why) =>
                Keep(new Error(HtmlStyleErrorCodes.Unsupported.Attribute, $"The attribute {attribute}=\"{InputQuote.Of(html.Attribute(attribute)!)}\" on {InputQuote.Of(html.LocalName)} {why}, which is not supported.")
                    .With(ErrorMetadataKeys.Value, attribute)
                    .WithSource(_sourceName, html.Attributes.First(item => item.LocalName == attribute).Position));

            if (html.LocalName == "meta" && html.Attribute("http-equiv") is { } equiv && InfraAscii.EqualsIgnoreCase(equiv.Trim(' ', '\t', '\n', '\f', '\r'), "content-security-policy")
                && element.Parent?.Element.IsHtml("head") == true)
            {
                Refuse("http-equiv", "sets a Content-Security-Policy, which can drop style sheets and style attributes");
            }

            if (html.LocalName == "meta" && html.Attribute("name") is { } name && InfraAscii.EqualsIgnoreCase(name.Trim(' ', '\t', '\n', '\f', '\r'), "color-scheme")
                && html.Attribute("content") is { } scheme && Keywords(scheme) is not ([] or ["normal"] or ["light"] or ["only", "light"] or ["light", "only"]))
            {
                Refuse("content", "sets the page's color scheme");
            }

            if (html.LocalName == "template" && html.Attribute("shadowrootmode") is not null)
            {
                // Chromium 159 attaches a declarative shadow root (HTML Standard §13.2.6.4.1, "allow declarative shadow
                // roots"): the template's content is drawn in place of the host's children. The parser keeps a template.
                Refuse("shadowrootmode", "makes a declarative shadow root, whose content Chromium draws in place of the host's children");
            }

            if (html.Attribute("autofocus") is not null)
            {
                Refuse("autofocus", "focuses the element (a focus ring, :focus and :focus-within match)");
            }

            if (html.LocalName == "link" && html.Attribute("charset") is { } charset && !InfraAscii.EqualsIgnoreCase(charset.Trim(' ', '\t', '\n', '\f', '\r'), "utf-8"))
            {
                Refuse("charset", "names the encoding of the linked style sheet");
            }
        }

        /// <summary>The image signatures the engine decodes: PNG (8 bytes) and JPEG (the start-of-image marker).</summary>
        private static readonly byte[][] ImageSignatures = [[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A], [0xFF, 0xD8, 0xFF]];

        /// <summary>Whether an img's image is there: its bytes start as a PNG or a JPEG, the body of a <c>data:</c> URL
        /// or what the caller's resolver gives for its src; whether they decode is checked when the image is read.</summary>
        /// <summary>Whether an img's image is there, missing, or bytes the engine cannot tell: there is no src, an empty
        /// one, a URL the resolver gives nothing for, or a <c>data:</c> URL of another type than an image, is missing;
        /// a resource that is neither a PNG nor a JPEG (a GIF or an SVG Chromium shows, or no image at all), a data: URL
        /// of an image type that is neither, or a URL with no resolver to ask, is unknown.</summary>
        private ImageState Image(HtmlElement html, out string? source)
        {
            source = html.Attribute("src") is { } src ? Urls.Cleaned(src) : null;
            if (string.IsNullOrEmpty(source))
            {
                return ImageState.Missing;
            }

            if (DataUrl.Body(source) is { } inline)
            {
                return IsImage(inline) ? ImageState.There
                    : InfraAscii.ToLower(source[5..].Split(',', ';')[0].Trim(' ', '\t', '\n', '\f', '\r')).StartsWith("image/", StringComparison.Ordinal) ? ImageState.Unknown
                    : ImageState.Missing;
            }

            if (ResourceTable.Locate(options.Resources, source, _documentBase) is not { Url: { } absolute })
            {
                return ImageState.Missing;
            }

            var url = Urls.WithoutFragment(absolute);

            if (options.Resources is null)
            {
                return ImageState.Unknown;
            }

            if (!_images.TryGetValue(url, out var state))
            {
                state = options.Resources(url) is { } resource ? (IsImage(resource.Bytes) ? ImageState.There : ImageState.Unknown) : ImageState.Missing;
                _images[url] = state;
            }

            return state;

            static bool IsImage(ReadOnlyMemory<byte> bytes) => ImageSignatures.Any(signature => bytes.Span.StartsWith(signature));
        }

        private enum ImageState
        {
            There,
            Missing,
            Unknown,
        }

        /// <summary>What the resolver gave for an image, by URL: it is asked once per URL.</summary>
        private readonly Dictionary<string, ImageState> _images = new(StringComparer.Ordinal);

        /// <summary>Refuses an inline img with a size whose image the engine cannot tell is there, when Chromium would
        /// make its sizes auto if it is not: the computed values depend on whether Chromium shows the image.</summary>
        private void RefuseUnknownImage(HtmlElement html, string? source)
        {
            if (html.Attribute("alt") is { Length: > 0 })
            {
                return;
            }

            var at = html.Attributes.FirstOrDefault(item => item.LocalName == "src")?.Position ?? html.Position;
            Keep(new Error(HtmlStyleErrorCodes.Unsupported.Attribute, $"The image '{InputQuote.Of(source ?? string.Empty)}' is neither a PNG nor a JPEG image (or no resource resolver was given), so whether Chromium 159 shows it, with its width, height and aspect-ratio, or its fallback, where they compute to auto, is not known; that is not supported.")
                .With(ErrorMetadataKeys.Value, "src")
                .WithSource(_sourceName, at));
        }

        private static bool IsAuto(ComputedStyle style, string property) => style.Find(property) is Css.Values.CssKeyword { Name: "auto" };

        /// <summary>Whether an element is inline and has a width, a height or an aspect-ratio: only then does a missing
        /// image change its style.</summary>
        private static bool IsSizedInline(ComputedStyle style) =>
            style[Css.Properties.PropertyRegistry.Display] is Css.Values.CssKeyword { Name: "inline" }
            && !(IsAuto(style, "width") && IsAuto(style, "height") && IsAuto(style, "aspect-ratio"));

        /// <summary>Whether an inline img with a size whose image is not there loses its width, height and
        /// aspect-ratio, as Chromium 159 computes them (measured; html_image_fallback_helper.cc, <c>AdjustHostStyle</c> and
        /// <c>TreatImageAsReplaced</c>, read in the Chromium 150 source; HTML Standard §15.4.2): it shows its fallback (a src that is empty or names no
        /// image, or alt text with no image; measured: no src, or a src of white space only, with no alt text is no
        /// fallback), and it is not treated as a replaced element, which it is when it has no alt text and both a width
        /// and a height, or an aspect-ratio and one of them. Its three sizes then compute to auto after the
        /// cascade.</summary>
        private static bool FallbackLosesItsSizes(HtmlElement html, ComputedStyle style)
        {
            var src = html.Attribute("src");
            var hasAlt = html.Attribute("alt") is { Length: > 0 };
            if (!hasAlt && src is not { Length: 0 } && (src is null || src.Trim(' ', '\t', '\n', '\f', '\r').Length == 0))
            {
                return false;
            }

            var width = !IsAuto(style, "width");
            var height = !IsAuto(style, "height");
            var ratio = !IsAuto(style, "aspect-ratio");
            var replaced = !hasAlt && ((width && height) || (ratio && (width || height)));
            return !replaced && (width || height || ratio);
        }

        /// <summary>width, height and aspect-ratio auto, important: read once per resolution.</summary>
        private ValueList<Declaration> AutoSizes() =>
            _autoSizes ??= Read(CssParser.ParseDeclarations("width: auto !important; height: auto !important; aspect-ratio: auto !important", new CssSourceOptions(_sourceName)), []);

        private ValueList<Declaration>? _autoSizes;

        /// <summary>Refuses an inline img with a size, alt text and no image: Chromium 159 then lays out the alt text
        /// inline (measured: a missing, empty or unknown src, a resource that is not an image), which the engine does
        /// not draw.</summary>
        private void RefuseBrokenImage(StyleElement element, string? source)
        {
            var html = element.Element;
            if (html.Attribute("alt") is not { Length: > 0 })
            {
                return;
            }

            var why = source is { Length: > 0 } && !DataUrl.Is(source) ? ResourceTable.Locate(options.Resources, source, _documentBase).Why : null;
            Keep(new Error(HtmlStyleErrorCodes.Unsupported.Attribute, why is not null
                    ? $"The image '{InputQuote.Of(source!)}' {why}. Chromium 159 then shows its alt text inline, where its width, height and aspect-ratio do not apply; that is not supported."
                    : $"The image '{InputQuote.Of(source ?? string.Empty)}' is not there (no src, or neither a data: URL nor the resource resolver gives a PNG or JPEG image), so Chromium 159 shows its alt text inline, where its width, height and aspect-ratio do not apply; that is not supported.")
                .With(ErrorMetadataKeys.Value, "alt")
                .WithSource(_sourceName, html.Attributes.First(item => item.LocalName == "alt").Position));
        }

        /// <summary>Whether a browser runs a script element (HTML Standard §4.12.1.1, "prepare the script element"):
        /// its type, or "text/" and its language attribute when it has no type, is empty, a JavaScript MIME type
        /// (its essence, ASCII case-insensitive), module or importmap.</summary>
        private static bool IsRunnable(HtmlElement script)
        {
            var type = script.Attribute("type") is { } given
                ? given
                : script.Attribute("language") is { Length: > 0 } language ? "text/" + language : string.Empty;
            var essence = InfraAscii.ToLower(type.Split(';')[0].Trim(' ', '\t', '\n', '\f', '\r'));
            return ScriptTypes.Contains(essence);
        }

        /// <summary>A refusal the user-agent style sheet made for this element (a value of its rule that the engine does
        /// not support, such as <c>vertical-align: sub</c>) names the element at its start tag, not CSS the author never
        /// wrote; when the element itself is refused, or is a form control that is not drawn (the one exemption for
        /// what is not drawn), it says nothing more.</summary>
        private void NameTheElement(StyleComputer computer, int mark, HtmlElement html, bool refused)
        {
            for (var i = mark; i < computer.DiagnosticCount; i++)
            {
                var error = computer.DiagnosticAt(i);
                if (HtmlStyleDiagnostics.ClassOf(error.Code) != DiagnosticClass.Refusal
                    || error.Metadata?.GetValueOrDefault(ErrorMetadataKeys.SourceFile) as string != UserAgentStyleSheet.SourceName)
                {
                    continue;
                }

                _renamed.Add(i);
                if (!refused)
                {
                    var declaration = $"{error.Metadata?.GetValueOrDefault(ErrorMetadataKeys.Property)}: {error.Metadata?.GetValueOrDefault(ErrorMetadataKeys.Value)}";
                    Keep(new Error(HtmlStyleErrorCodes.Unsupported.Element, $"The element {StartTag(html)} is not supported: its user-agent style '{declaration}' is outside this profile.")
                        .With(ErrorMetadataKeys.Value, html.LocalName)
                        .WithSource(_sourceName, html.Position));
                }
            }
        }

        /// <summary>The element's style attribute (HTML and SVG elements, HTML Standard §3.2.6.5) and presentational
        /// hints.</summary>
        private ElementDeclarations OwnDeclarations(StyleElement element)
        {
            ValueList<Declaration> inline = [];
            if (element.Attributes.Find("style") is { } style && element.Element.Namespace is ElementNamespace.Html or ElementNamespace.Svg)
            {
                // Read once when elements the parser made again for one token share it (kept only then).
                if (element.Attributes.StyleDeclarations is { } shared)
                {
                    inline = shared;
                }
                else
                {
                    inline = Read(CssParser.ParseDeclarations(style.Value, new CssSourceOptions(_sourceName) { Origin = style.PositionOf(0), Positions = style.PositionOf }), []);
                    if (element.Attributes.Uses > 1)
                    {
                        element.Attributes.StyleDeclarations = inline;
                    }
                }
            }

            var (hints, refused) = HintsOf(element);
            Keep(refused);
            // Chromium 159's style adjuster: an HTML table does not take -webkit-left, -center or -right from around it
            // or from its own rules; they compute to start (measured).
            var table = element.Element.IsHtml("table");
            return inline.IsEmpty && hints.IsEmpty && !table
                ? ElementDeclarations.None
                : new ElementDeclarations(inline, hints, _sourceName) { ResetsLegacyAlignment = table };
        }

        /// <summary>The presentational hints of an element, made once for the elements the parser made again for one
        /// token (a formatting element it reopens): they share the attribute table, and their namespace and name are
        /// compared. Besides those, the hints read only the body's link attribute, the same for the whole document,
        /// so they are those <see cref="PresentationalHints.For"/> makes for each of them; the declarations carry the
        /// place of the first element, the start tag's, for diagnostics. The cells' hints also read the table around
        /// them and are made per element (the parser does not reopen a cell). Kept once per attribute table: the memo
        /// is at most one element's hints for each table, so it grows with the input, not with the copies; and the
        /// shared declarations let the cascade prepare them once.</summary>
        private (ValueList<Declaration> Declarations, List<Error> Refused) HintsOf(StyleElement element)
        {
            var html = element.Element;
            if (element.Attributes.Hints is { } kept && kept.Namespace == html.Namespace && kept.LocalName == html.LocalName)
            {
                return (kept.Declarations, kept.Refused);
            }

            var (hints, refused) = PresentationalHints.For(element, _body, _sourceName);
            if (element.Attributes.Uses > 1 && !html.IsHtml("td") && !html.IsHtml("th"))
            {
                element.Attributes.Hints = new SharedHints(html.Namespace, html.LocalName, hints, refused);
            }

            return (hints, refused);
        }

        // ---- language (§3.2.6.2) ----

        /// <summary>The language an element's own attributes give: xml:lang (in the XML namespace) wins over lang (in no
        /// namespace, HTML elements only); null when it has neither.</summary>
        private static string? Language(StyleElement element) =>
            element.Attributes.XmlLang ?? (element.Element.Namespace == ElementNamespace.Html ? element.GetAttribute("lang") : null);

        /// <summary>The pragma-set default language (§4.2.5.3): the first meta http-equiv=content-language with a
        /// content, its text up to the first comma, trimmed; null when there is none.</summary>
        private static string? DefaultLanguage(List<StyleElement> elements)
        {
            foreach (var element in elements.Select(item => item.Element))
            {
                if (element.IsHtml("meta") && element.Attribute("http-equiv") is { } equiv && InfraAscii.EqualsIgnoreCase(equiv.Trim(), "content-language")
                    && element.Attribute("content") is { } content)
                {
                    var language = content.Split(',')[0].Trim(' ', '\t', '\n', '\f', '\r');
                    return language.Length == 0 || language.Contains(' ', StringComparison.Ordinal) ? null : language;
                }
            }

            return null;
        }

        // ---- style sheets ----

        /// <summary>The style sheets of the document in tree order (§4.2.6 style, §4.2.4 link with rel stylesheet; the
        /// style element of SVG too, as in Chromium 159). A sheet that does not apply leaves a diagnostic of class
        /// Ignored that says why, so a caller sees what was left out.</summary>
        private List<StyleSheet> AuthorSheets(List<StyleElement> elements)
        {
            var sheets = new List<StyleSheet>();
            // The preferred style sheet set (§4.6.7.20, §4.2.5.3 default-style): named by whichever comes first in tree
            // order, a default-style pragma or a style sheet with a title (Chromium 159, measured).
            string? preferredTitle = null;
            foreach (var element in elements.Select(item => item.Element))
            {
                if (Limit is not null)
                {
                    break;
                }

                if (element.IsHtml("meta") && element.Attribute("http-equiv") is { } equiv && InfraAscii.EqualsIgnoreCase(equiv, "default-style")
                    && element.Attribute("content") is { Length: > 0 } preferred)
                {
                    preferredTitle ??= preferred;
                    continue;
                }

                var isStyle = element.IsHtml("style") || (element.Namespace == ElementNamespace.Svg && element.LocalName == "style");
                var isLink = element.IsHtml("link") && element.Attribute("rel") is { } rel && Keywords(rel).Contains("stylesheet");
                if (!isStyle && !isLink)
                {
                    continue;
                }

                void Skip(string why) =>
                    Keep(new Error(HtmlStyleErrorCodes.Ignored.StyleSheet, $"The style sheet of this {InputQuote.Of(element.LocalName)} element does not apply: {why}.")
                        .With(ErrorMetadataKeys.Value, element.LocalName)
                        .WithSource(_sourceName, element.Position));

                if (isLink && Keywords(element.Attribute("rel")!).Contains("alternate"))
                {
                    Skip("it is an alternate style sheet");
                    continue;
                }

                if (isLink && element.Attribute("disabled") is not null)
                {
                    // §4.6.7.20: a link with the disabled attribute starts disabled, whatever its value.
                    Skip("the link is disabled");
                    continue;
                }

                if (element.Attribute("type") is { } type && !IsCss(type, link: isLink))
                {
                    Skip($"its type '{InputQuote.Of(type)}' is not text/css");
                    continue;
                }

                if (element.Attribute("media") is { } media && !MediaMatches(media, element))
                {
                    Skip($"its media '{InputQuote.Of(media)}' do not match");
                    continue;
                }

                // §4.6.7.20: of the style sheets with a title, the preferred set's apply.
                if (element.Attribute("title") is { Length: > 0 } title)
                {
                    preferredTitle ??= title;
                    if (title != preferredTitle)
                    {
                        Skip($"its title '{InputQuote.Of(title)}' is not the preferred style sheet set '{InputQuote.Of(preferredTitle)}'");
                        continue;
                    }
                }

                if (isStyle)
                {
                    var texts = element.Children.OfType<HtmlText>().ToList();
                    var sheet = ReadOrNull(CssParser.ParseStyleSheet(string.Concat(texts.Select(text => text.Data)), new CssSourceOptions(_sourceName)
                    {
                        Origin = texts.FirstOrDefault()?.Position ?? element.Position,
                        Positions = texts.Count > 1 ? TextPositions(texts) : null,
                    }));
                    if (sheet is not null)
                    {
                        _baseOf[sheet] = _documentBase;
                        sheets.Add(sheet);
                    }
                }
                else if (element.Attribute("href") is { } attribute && Urls.Cleaned(attribute) is { Length: > 0 } href)
                {
                    var at = element.Attributes.First(attribute => attribute.LocalName == "href").Position;
                    if (element.Attributes.FirstOrDefault(attribute => attribute.LocalName == "integrity" && attribute.Value.Trim().Length > 0) is { } integrity)
                    {
                        // A browser checks the hash and blocks a sheet that does not match (Chromium 159 blocks a sheet
                        // whose integrity does not match, measured); the engine does not check it.
                        Keep(new Error(HtmlStyleErrorCodes.Unsupported.Attribute, $"The attribute integrity=\"{InputQuote.Of(integrity.Value)}\" on link asks for a check of the style sheet's hash, which is not supported.")
                            .With(ErrorMetadataKeys.Value, "integrity")
                            .WithSource(_sourceName, integrity.Position));
                    }

                    if (Fetch(href, _documentBase, _sourceName, at) is { } linked)
                    {
                        sheets.Add(linked);
                    }
                }
            }

            return sheets;
        }

        /// <summary>Whether a type attribute names CSS: for style, empty or text/css exactly (ASCII case-insensitive, no
        /// white space trimmed, §4.2.6); for link, a MIME type whose essence is text/css (parameters and the white space
        /// around it allowed, as Chromium 159 takes <c>text/css; charset=utf-8</c>, measured).</summary>
        private static bool IsCss(string type, bool link)
        {
            if (!link)
            {
                return type.Length == 0 || InfraAscii.EqualsIgnoreCase(type, "text/css");
            }

            var essence = type.Split(';')[0].Trim(' ', '\t', '\n', '\f', '\r');
            return type.Trim(' ', '\t', '\n', '\f', '\r').Length == 0 || InfraAscii.EqualsIgnoreCase(essence, "text/css");
        }

        /// <summary>The places of the characters of several text nodes read as one text (a style element built in
        /// code, or an SVG one): by node, then by line in the node.</summary>
        private static Func<int, TextPosition> TextPositions(List<HtmlText> texts)
        {
            var starts = new int[texts.Count];
            var lines = new List<int>[texts.Count];
            var offset = 0;
            for (var i = 0; i < texts.Count; i++)
            {
                starts[i] = offset;
                lines[i] = [0];
                for (var k = 0; k < texts[i].Data.Length; k++)
                {
                    if (texts[i].Data[k] == '\n')
                    {
                        lines[i].Add(k + 1);
                    }
                }

                offset += texts[i].Data.Length;
            }

            return index =>
            {
                var node = Array.BinarySearch(starts, index);
                node = node >= 0 ? node : ~node - 1;
                var local = index - starts[node];
                var line = lines[node].BinarySearch(local);
                line = line >= 0 ? line : ~line - 1;
                var start = texts[node].Position;
                return line == 0
                    ? new TextPosition(start.Line, start.Column + local)
                    : new TextPosition(start.Line + line, local - lines[node][line] + 1);
            };
        }

        /// <summary>Whether a media attribute's query list matches (Media Queries 4; an empty one matches). A list the
        /// reader refuses (past its limits) matches nothing, also when only warned.</summary>
        private bool MediaMatches(string media, HtmlElement element)
        {
            var attribute = element.Attributes.First(item => item.LocalName == "media");
            var list = ReadOrNull(CssParser.ParseMediaQueryList(media, new CssSourceOptions(_sourceName) { Origin = attribute.PositionOf(0), Positions = attribute.PositionOf }));
            return list is not null && MediaQueries.Matches(list, options.Media);
        }

        private static string[] Keywords(string value) =>
            [.. value.Split([' ', '\t', '\n', '\f', '\r'], StringSplitOptions.RemoveEmptyEntries).Select(InfraAscii.ToLower)];

        /// <summary>The document's own address without its fragment, or null when it has none.</summary>
        private string? DocumentAddress => options.BaseUrl is { } address && Urls.Resolved(address, null).Url is { } absolute ? Urls.WithoutFragment(absolute) : null;


        /// <summary>An @import: its URL resolved against the importing sheet's URL.</summary>
        private StyleSheet? Import(ImportRule import, StyleSheet importer) =>
            Fetch(import.Url, _baseOf.GetValueOrDefault(importer), importer.SourceName, import.Position);

        /// <summary>Fetches and reads a style sheet through the caller's resolver, once per URL. An empty URL names no
        /// resource (CSS Values 4 §4.5.1) and the document's own address (without its fragment) names the HTML document,
        /// which Chromium 159 does not apply as a style sheet outside quirks mode (it is not text/css; measured:
        /// <c>@import url()</c>, <c>""</c>, <c>"#x"</c> and the document's own name, with and without layer()): both are an
        /// empty style sheet, and the resolver is not asked.</summary>
        private StyleSheet? Fetch(string url, string? baseUrl, string referrer, TextPosition position)
        {
            var (absolute, refused) = ResourceTable.Locate(options.Resources, url, baseUrl);
            if (url.Trim(' ', '\t', '\n', '\f', '\r').Length == 0 || (absolute is not null && Urls.WithoutFragment(absolute) == DocumentAddress))
            {
                return ReadOrNull(CssParser.ParseStyleSheet(ReadOnlyMemory<byte>.Empty, new CssSourceOptions(absolute ?? referrer)));
            }

            if (absolute is not null && _fetched.TryGetValue(absolute, out var known))
            {
                return known;
            }

            StyleSheet? sheet = null;
            if (absolute is not null && refused is null && options.Resources?.Invoke(absolute) is { } resource)
            {
                sheet = ReadOrNull(CssParser.ParseStyleSheet(resource.Bytes, new CssSourceOptions(absolute) { ProtocolEncoding = resource.Charset, EnvironmentEncoding = "utf-8" }));
                if (sheet is not null)
                {
                    _baseOf[sheet] = absolute;
                }
            }
            else
            {
                var why = refused ?? (absolute is null ? "is not a valid URL" : options.Resources is null ? "cannot be loaded: no resource resolver was given"
                    : DataUrl.Is(absolute) ? "is a data: URL, which the engine reads for images only, so it is not read: put the style sheet in a <style> element, or give it through the resource resolver under a URL of its own"
                    : "was not found by the resource resolver");
                Keep(new Error(HtmlStyleErrorCodes.Resource.NotFound, $"The style sheet '{InputQuote.Of(url)}' {why}.")
                    .With(ErrorMetadataKeys.Value, InputQuote.Data(absolute ?? url))
                    .WithSource(referrer, position));
            }

            if (absolute is not null)
            {
                _fetched[absolute] = sheet;
            }

            return sheet;
        }
    }
}
