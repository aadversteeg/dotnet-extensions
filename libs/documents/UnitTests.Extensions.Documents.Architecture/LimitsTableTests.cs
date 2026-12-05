using System.IO;
using System.Reflection;

namespace UnitTests.Extensions.Documents.Architecture;

/// <summary>
/// The table of limits in docs/architecture.md ("Bounded work") against the constants that enforce them: every row
/// of the table is listed here with the text of its value cell, and every constant behind the row has the value the
/// cell states. A row added, removed or reworded, or a constant changed, fails until both say the same.
/// </summary>
public class LimitsTableTests
{
    private sealed record Constant(string Assembly, string Type, string Member, double Value);

    private static Constant C(string assembly, string type, string member, double value) =>
        new($"Ave.Extensions.Documents.{assembly}", $"Ave.Extensions.Documents.{type}", member, value);

    private static readonly Dictionary<string, (string Value, Constant[] Constants)> Rows = new(StringComparer.Ordinal)
    {
        ["work of a layout table parse"] = ("8 units per byte, at least 16 384",
            [C("Fonts", "Fonts.OpenType.TableReader", "WorkPerByte", 8), C("Fonts", "Fonts.OpenType.TableReader", "MinimumWork", 16_384)]),
        ["decoded image (PNG, and JPEG decoded to samples)"] = ("2^26 pixels", [C("Images", "Images.ImageLimits", "MaxPixels", 1L << 26)]),
        ["decoded images of one document, all together"] = ("2^27 pixels (two images at the limit of one, or about 60 screenshots of 1920 × 1080), charged from each image's header before it is decoded and given back when its data does not decode; each distinct image decoded and charged once (in HTML by its URL, in the code front-end and the raster back-end by its file; the raster back-end counts per call, and a call that draws one page counts that page; `RenderPageByPage` counts per pass over its sequence, so each pass has a budget of its own); a JPEG that is only embedded is not decoded and not charged",
            [C("Images", "Images.ImageLimits", "MaxDocumentPixels", 1L << 27)]),
        ["work of the image decodes of one document that fail, all together"] = ("2^27 pixels of what they produced (a PNG: the pixels of the rows its data filled or began, inflated in reads of at most 64 KiB and counted after each, the read in which the inflate fails in full; the buffer growing with the data; a JPEG: its whole frame), never given back; once reached, no later image of the document is decoded, so they produce less than 2^27 + 2^26",
            [C("Images", "Images.ImageLimits", "MaxFailedDocumentPixels", 1L << 27)]),
        ["blocks the scans of one JPEG visit together"] = ("32 times the blocks of its frame", [C("Images", "Images.Jpeg.JpegDecoder", "MaxPasses", 32)]),
        ["glyphs of one text"] = ("64 per input glyph, at least 16 384",
            [C("Typesetting", "Typesetting.Shaping.GlyphSubstitution", "MaxGrowthFactor", 64), C("Typesetting", "Typesetting.Shaping.GlyphSubstitution", "MinGlyphLimit", 16_384)]),
        ["shaping operations of one text"] = ("1 024 per input glyph, at least 65 536",
            [C("Typesetting", "Typesetting.Shaping.ShapingBudget", "OperationsPerGlyph", 1_024), C("Typesetting", "Typesetting.Shaping.ShapingBudget", "MinOperations", 65_536)]),
        ["cell span"] = ("1 000 columns, 65 534 rows", [C("Core", "Core.TableSlots", "MaxColumnSpan", 1_000), C("Core", "Core.TableSlots", "MaxRowSpan", 65_534)]),
        ["a table's grid"] = ("4 096 columns and 2^22 slots (rows times columns) per table, checked before a slot is filled; 2^24 slots of all tables of one document together (the largest table of the reference documents has 195 rows of 4 columns)",
            [C("Core", "Core.TableSlots", "MaxColumns", 4_096), C("Core", "Core.TableSlots", "MaxSlots", 1 << 22), C("Core", "Core.TableSlots", "MaxDocumentSlots", 1 << 24)]),
        ["every number of a page model (sizes, positions, font sizes, areas), and the edges computed from them (x + width, y + height, the place of a glyph, the height above the foot of the page)"] = ("within ±3.403 × 10^38, the range of a PDF real (ISO 32000-1 Annex C, Table C.1)",
            [C("PageModel", "PageModel.PageModelRules", "MaxNumber", 3.403e38)]),
        ["segments of one filled path, its contours together, for both back-ends"] = ("4 096 (a curve flattens to at most 4 096 pieces in the raster back-end, so a path to at most 2^24 edges, below one fill's work limit of 2^27)",
            [C("PageModel", "PageModel.PageModelRules", "MaxPathSegments", 4_096)]),
        ["clips open one inside the other on a page, for both back-ends"] = ("27 (in PDF one `q` each, plus the drawing's own: the 28 levels of ISO 32000-1 Annex C and ISO 19005-3 §6.1.13; the raster back-end takes the same)",
            [C("PageModel", "PageModel.PageModelRules", "MaxClipDepth", 27)]),
        ["pages of one document"] = ("10 000 unless the render call sets another limit, at least 1 (`HtmlRenderOptions.MaxPages`; `DocumentRenderOptions.MaxPages` for the `DocumentRendering` calls on a document; `LayoutEnvironment.MaxPages`); pagination stops before the first page past it (the long timesheet of the samples repeated 1 000 times has 4 667 pages)",
            [C("Layout", "Layout.LayoutEnvironment", "DefaultMaxPages", 10_000)]),
        ["layout passes of the page-count fixpoint"] = ("5", [C("Layout", "Layout.Paginator", "MaxPasses", 5)]),
        ["slices of one piece of content taller than the page area (`MonolithicOverflow.Slice`)"] = ("100, one per page", [C("Layout", "Layout.MonolithicSlices", "MaxSlices", 100)]),
        ["slices of one document, all pieces together (`MonolithicOverflow.Slice`)"] = ("1 000, counted page by page; a document without a piece taller than the page area has none",
            [C("Layout", "Layout.MonolithicSlices", "MaxSlicesPerDocument", 1_000)]),
        ["pixels of one page drawn as an image"] = ("2^26", [C("Graphics", "Graphics.Canvas", "MaxPixels", 1L << 26)]),
        ["pixels of all pages drawn as images by one call that returns them together"] = ("2^28 unless the call sets another limit, at least 1 (`RasterOptions.MaxTotalPixels`; 1 GiB of pixels: 301 A4 pages at 96 pixels per inch, 30 at 300), summed before any page is drawn, after each page is checked against the pixels of one page (a page above them is `Documents.Raster.TooLarge`); the calls that draw one page, or one page at a time (`ToPngPages`, `PageRasterizer.RenderPageByPage`), refuse a limit below 1 and do not apply it",
            [C("Render.Raster", "Render.Raster.RasterOptions", "DefaultMaxTotalPixels", 1L << 28)]),
        ["coordinates the graphics library draws with"] = ("±10^150 after the transform; a clip box within ±2^30 pixels",
            [C("Graphics", "Graphics.Canvas", "MaxCoordinate", 1e150), C("Graphics", "Graphics.Canvas", "MaxPixelCoordinate", 1 << 30)]),
        ["work of the exact coverage of the fills of one canvas"] = ("2^27 units for one fill, 2^28 for all fills of one canvas together; 2^18 pieces of edges in one row of pixels of a fill", [C("Graphics", "Graphics.Canvas", "MaxFillWork", 1L << 27), C("Graphics", "Graphics.Canvas", "MaxCanvasWork", 1L << 28), C("Graphics", "Graphics.Canvas", "MaxRowPieces", 1 << 18), C("Graphics", "Graphics.AreaRasterizer", "MaxRowPieces", 1 << 18)]),
        ["PDF/UA grid of one table"] = ("the first row's width; 4 194 304 slots", [C("Render.Pdf", "Render.Pdf.Tagging.TableRegularity", "MaxGridSlots", 4_194_304)]),
        ["a PDF/A file"] = ("a string 32 767 bytes, a name 127 bytes, a page side 3 to 14 400 units, 8 388 607 indirect objects (veraPDF rules 6.1.13-3, 6.1.13-4, 6.1.13-11, 6.1.13-7)", [C("Render.Pdf", "Render.Pdf.ProfileLimits", "MaxStringBytes", 32_767), C("Render.Pdf", "Render.Pdf.ProfileLimits", "MaxNameBytes", 127), C("Render.Pdf", "Render.Pdf.ProfileLimits", "MinPageSide", 3), C("Render.Pdf", "Render.Pdf.ProfileLimits", "MaxPageSide", 14_400), C("Render.Pdf", "Render.Pdf.ProfileLimits", "MaxIndirectObjects", 8_388_607)]),
        ["nesting of elements"] = ("64 levels", [C("Fluent", "Fluent.InputLimits", "MaxNestingDepth", 64), C("DocumentModel", "DocumentModel.ModelLimits", "MaxNestingDepth", 64)]),
        ["a list: its items, how deep lists nest, the text of one label"] = ("10 000 items; 16 lists one inside another; 64 UTF-16 code units",
            [C("DocumentModel", "DocumentModel.ModelLimits", "MaxListItems", 10_000), C("DocumentModel", "DocumentModel.ModelLimits", "MaxListDepth", 16),
             C("DocumentModel", "DocumentModel.ModelLimits", "MaxLabelLength", 64), C("Fluent", "Fluent.InputLimits", "MaxListItems", 10_000)]),
        ["decorations of one run"] = ("16", [C("DocumentModel", "DocumentModel.ModelLimits", "MaxDecorations", 16)]),
        ["a link's URI"] = ("32 767 characters of printable ASCII (the longest string a PDF/A file may hold, veraPDF rule 6.1.13-3)", [C("Core", "Core.LinkUris", "MaxLength", 32_767)]),
        ["link areas on one page"] = ("8 191, a fixed bound on the annotations one page writes (one object and one `/Annots` entry each), far more than a page of text can show", [C("PageModel", "PageModel.PageModelRules", "MaxLinkAreasPerPage", 8_191)]),
        ["nodes the links inside one document lead to"] = ("65 536 in the model, and as many anchors in a page model", [C("DocumentModel", "DocumentModel.ModelLimits", "MaxLinkTargets", 65_536), C("PageModel", "PageModel.PageModelRules", "MaxAnchors", 65_536)]),
        ["an anchor's name in the code front-end"] = ("1 024 characters", [C("Fluent", "Fluent.Elements", "MaxAnchorLength", 1_024)]),
        ["a document's author or description"] = ("4 096 UTF-16 code units each (from an HTML `meta`, after stripping white space at both ends); the title has no bound of its own, under PDF/A the 32 767 bytes of any string", [C("Core", "Core.MetadataTexts", "MaxLength", 4_096)]),
        ["nesting of arrays and dictionaries in one PDF object"] = ("64 levels", [C("Pdf", "Pdf.PdfSerializer", "MaxNestingDepth", 64)]),
        ["nesting of arrays and structures in one XMP property"] = ("64 levels", [C("Pdf", "Pdf.Xmp.XmpPacket", "MaxNestingDepth", 64)]),
        ["a length in the front-end"] = ("14 400 pt", [C("Fluent", "Fluent.InputLimits", "MaxLength", 14_400), C("DocumentModel", "DocumentModel.ModelLimits", "MaxLength", 14_400)]),
        ["a placement (left, top, width, height of a child of a placed box)"] = ("0 to 14 400 pt each; no limit of its own on the children of a placed box (placed in O(n log n), each laid out once)", [C("DocumentModel", "DocumentModel.ModelLimits", "MaxLength", 14_400)]),
        ["a column's width as a percentage"] = ("10 000, 100 times the width it is of", [C("DocumentModel", "DocumentModel.ModelLimits", "MaxPercent", 10_000)]),
        ["an HTML document"] = ("2^24 UTF-16 code units (bytes are checked against the same number); nesting 512 elements, the depth at which Chromium stops nesting; 2^18 elements and 2^20 nodes made, the elements the parser opens again or clones included; selectedcontent clones 4 nodes and characters per input character, at least 65 536; 10 000 diagnostics kept",
            [C("Html.Parsing", "Html.Parsing.HtmlInputLimits", "MaxCharacters", 1 << 24), C("Html.Parsing", "Html.Parsing.HtmlInputLimits", "MaxDepth", 512),
             C("Html.Parsing", "Html.Parsing.HtmlInputLimits", "MaxElements", 1 << 18), C("Html.Parsing", "Html.Parsing.HtmlInputLimits", "MaxNodes", 1 << 20),
             C("Html.Parsing", "Html.Parsing.TreeBuilding.TreeBuilder", "CloneWorkPerCharacter", 4), C("Html.Parsing", "Html.Parsing.TreeBuilding.TreeBuilder", "MinimumCloneWork", 65_536),
             C("Html.Parsing", "Html.Parsing.HtmlInputLimits", "MaxDiagnostics", 10_000)]),
        ["a report definition (RDL)"] = ("nesting 256 elements; 256 levels of operators, brackets and `IIf` in one expression, also along a chain of operators (an `IIf` counts as a bracket does: nested 255 deep it evaluates with work linear in its depth, 256 deep it is refused)",
            [C("Rdl", "Rdl.RdlInputLimits", "MaxDepth", 256), C("Rdl", "Rdl.RdlInputLimits", "MaxExpressionDepth", 256)]),
        ["subreports of one report (RDL)"] = ("16 levels of subreports inside each other; 100 000 subreport instances in one evaluation, ten times a table of ten thousand rows with a subreport each (a definition of a few kilobytes whose subreports each hold the next three times would give about fourteen million over sixteen levels), every instance and every evaluated item counted as work; 2 000 000 report items evaluated inside subreport instances, twice a table of ten thousand rows with a subreport of a hundred items each (about 140 bytes and 1.4 µs each: some 300 MB and a few seconds), where few instances of a heavy subreport pass the instance cap; a subreport that holds itself, at any depth, never evaluated; each definition checked once, however often it is used; a subreport per table row costs work linear in the rows (its dataset filtered by the value of its one filter through a table built once, `FilterIndex`)",
            [C("Rdl", "Rdl.Evaluation.RdlEvaluator", "MaxSubreportDepth", 16), C("Rdl", "Rdl.Evaluation.RdlEvaluator", "MaxSubreportInstances", 100_000), C("Rdl", "Rdl.Evaluation.RdlEvaluator", "MaxSubreportItems", 2_000_000)]),
        ["a style sheet"] = ("2^24 UTF-16 code units; as bytes, 3 × 2^24 before decoding (UTF-8 takes at most 3 bytes per code unit), then 2^24 code units; nesting of blocks, functions and rules 64",
            [C("Css", "Css.CssInputLimits", "MaxCharacters", 1 << 24), C("Css", "Css.CssParser", "MaxBytesPerCharacter", 3), C("Css", "Css.CssInputLimits", "MaxDepth", 64)]),
        ["nesting of selectors (pseudo-class arguments and nested style rules together)"] = ("32 levels below the top one (a style rule and 32 nested in it)", [C("Css", "Css.CssInputLimits", "MaxSelectorNesting", 32)]),
        ["A and B of the An+B of an `:nth-*()` selector"] = ("2^30 − 1 in size either way, past which Chromium 159 matches nothing (measured)", [C("Css", "Css.Selectors.SelectorParser", "MaxAnPlusB", (1L << 30) - 1)]),
        ["work of one cascade"] = ("2^26 units: a matching fact computed, a simple selector tested, 64 characters compared, a sibling counted, a rule or declaration collected, a candidate looked at, a comparison of a sort, a var() reference followed",
            [C("Css", "Css.CssInputLimits", "MaxCascadeWork", 1L << 26), C("Css", "Css.Cascade.CascadeBudget", "CharactersPerUnit", 64)]),
        ["generated text of one `::before` or `::after`"] = ("16 items in its `content`; 4 096 characters of text, its strings and attribute values together",
            [C("Css", "Css.CssInputLimits", "MaxGeneratedContentItems", 16), C("Css", "Css.CssInputLimits", "MaxGeneratedTextLength", 4_096)]),
        ["counters"] = ("32-bit values; 16 counters in one `counter-reset`, `counter-increment` or `counter-set`; 1 000 live at one place; 32 levels joined by one `counters()`",
            [C("Css", "Css.CssInputLimits", "MaxCounterNames", 16), C("Css", "Css.CssInputLimits", "MaxLiveCounters", 1_000), C("Css", "Css.CssInputLimits", "MaxCountersLevels", 32)]),
        ["entries one cascade remembers"] = ("2^22: matching facts, parent-rule matches, sibling tables, var() substitutions, custom-property tables; past it they are computed again, inside the work limit",
            [C("Css", "Css.CssInputLimits", "MaxCascadeMemo", 1 << 22)]),
        ["entries of one cascade's index"] = ("2^21: a selector of a style rule or a declaration, counted each time a sheet is taken in", [C("Css", "Css.CssInputLimits", "MaxCascadeEntries", 1 << 21)]),
        ["style sheets of one cascade"] = ("1 024: the user-agent sheet, style elements, linked and imported sheets; a sheet taken in twice counts twice", [C("Css", "Css.CssInputLimits", "MaxStyleSheets", 1_024)]),
        ["one var() substitution"] = ("2 097 152 characters of text, Chromium 159's limit (measured); within 8 characters per var() of it the engine cannot tell what Chromium keeps (refused); the value it makes nests at most 64 levels",
            [C("Css", "Css.CssInputLimits", "MaxSubstitutionLength", 2_097_152), C("Css", "Css.Cascade.VarSubstitution", "UncertainCharactersPerSubstitution", 8), C("Css", "Css.CssInputLimits", "MaxDepth", 64)]),
        ["all var() substitutions of one cascade"] = ("2^23 characters", [C("Css", "Css.CssInputLimits", "MaxSubstitutionWork", 1L << 23)]),
        ["a computed length or percentage"] = ("2^24 px (or percent) either way; Chromium clamps near 3.36 × 10^7 px", [C("Css", "Css.CssInputLimits", "MaxLengthPixels", 1 << 24)]),
        ["a computed font size"] = ("at most 10 000 px; above 0, at least 2 × 10^-7 px; at least 6 px where it is made from a relative size (Chromium 159's bounds, measured)", [C("Css", "Css.Properties.PropertyRegistry", "MaxFontSizePixels", 10_000), C("Css", "Css.Properties.PropertyRegistry", "MinKeptFontSizePixels", 2e-7), C("Css", "Css.Properties.PropertyRegistry", "MinLogicalFontSizePixels", 6)]),
        ["diagnostics of one style sheet, one cascade, one resolution"] = ("10 000 kept; each quotes at most 100 characters of one name or value from the input, with `…` where it is cut",
            [C("Css", "Css.CssInputLimits", "MaxDiagnostics", 10_000), C("Html.Parsing", "Html.Parsing.HtmlInputLimits", "MaxDiagnostics", 10_000),
             C("Css", "InputQuote", "MaxCharacters", 100), C("Html", "InputQuote", "MaxCharacters", 100),
             C("Html.Parsing", "InputQuote", "MaxCharacters", 100), C("Css", "Css.Syntax.CssSerializer", "MaxQuotedCharacters", 100)]),
        ["diagnostics of one render, every stage together (parse, style resolution, box generation, and each failure's parts), and the message of an error"] = ("10 000 kept, the rest counted in one entry at the end; a message at most 4 096 characters (cut with `…`), the parts of one aggregate error at most 2^20 characters of messages together, so its own message (theirs joined) stays near that",
            [C("Core", "Core.DiagnosticLimits", "MaxDiagnostics", 10_000), C("Core", "Core.DiagnosticLimits", "MaxMessageLength", 4_096), C("Core", "Core.DiagnosticLimits", "MaxAggregateLength", 1 << 20)]),
        ["points of one glyph outline, components included"] = ("65 536", [C("Fonts", "Fonts.Tables.GlyphOutlineDecoder", "MaxPoints", 65_536)]),
        ["component references one glyph outline visits"] = ("65 536", [C("Fonts", "Fonts.Tables.GlyphOutlineDecoder", "MaxComponents", 65_536)]),
        ["nesting of composite glyphs"] = ("64 levels", [C("Fonts", "Fonts.Tables.GlyphOutlineDecoder", "MaxDepth", 64)]),
        ["resources one HTML render asks the resolver for"] = ("4 096 distinct URLs, each asked once per render (style resolution and the box generation of its result share one table); a URL of at most 32 767 characters, the bound of a link's URI, without tabs, newlines and fragment; only a URL whose scheme the caller allows (`AllowedResourceSchemes`, default `http` and `https`), read from the reference before it is resolved, or the base URL's for a reference without one; a reference without a scheme and without a host is handed on as written when there is no base URL and it neither starts nor ends with white space or a control character, one that names a host never; never a `data:` URL",
            [C("Html", "Html.ResourceTable", "MaxResources", 4_096), C("Html", "Html.ResourceTable", "MaxUrlLength", 32_767)]),
        ["characters without a glyph one HTML document is refused for"] = ("64, each pair of face and character once, in source order", [C("Html", "Html.Boxes.HtmlBoxGenerator", "MaxMissingGlyphs", 64)]),
        ["inline-blocks one inside another in HTML"] = ("2: an inline-block inside one other", [C("Html", "Html.Boxes.HtmlBoxGenerator", "MaxInlineBlockNesting", 2)]),
        ["characters one paragraph has shaped again at its line ends"] = ("16 per character of the paragraph, at least 4 096",
            [C("Typesetting", "Typesetting.LineShapingBudget", "CharactersPerCharacter", 16), C("Typesetting", "Typesetting.LineShapingBudget", "MinCharacters", 4_096)]),
        ["how far an image the graphics library draws reaches from the origin"] = ("2^40 pixels", [C("Graphics", "Graphics.Canvas", "MaxImageReach", 1L << 40)]),
        ["a page's width and height in a page model"] = ("at least 0.0001 each", [C("PageModel", "PageModel.PageModelRules", "MinPageSide", 0.0001)]),
        ["dashes of one dashed border side"] = ("1 365, so that one side is one path of at most 4 096 segments", [C("Layout", "Layout.DashedBorder", "MaxDashes", 1_365)]),
        ["a language tag"] = ("64 characters", [C("Core", "Core.LanguageTags", "MaxLength", 64)]),
        ["a number of a PDF object"] = ("finite, within ±3.403 × 10^38", [C("Pdf", "Pdf.PdfSerializer", "MaxReal", 3.403e38)]),
        ["a PDF file identifier"] = ("32 767 bytes, the longest PDF string", [C("Pdf", "Pdf.PdfWriter", "MaxFileIdentifierLength", 32_767)]),
        ["`orphans` and `widows`"] = ("32 767, to which Chromium 159 clamps a larger value (measured)", [C("Css", "Css.Properties.PropertyRegistry", "MaxShortInteger", 32_767)]),
        ["the hue of a color function"] = ("2^24 degrees either way", [C("Css", "Css.Values.Colors", "MaxHueDegrees", 1 << 24)]),
        ["a family name of `GenericFamilies`"] = ("32 767 characters, the longest family name a font's 'name' table can hold", [C("Html", "Html.Boxes.GenericFamilies", "MaxNameLength", 32_767)]),
    };

    /// <summary>Per row, the "Where" and "Error" cells: where the limit is enforced and what reaching it gives.</summary>
    private static readonly Dictionary<string, (string Where, string Error)> Places = new(StringComparer.Ordinal)
    {
        ["work of a layout table parse"] = ("`Fonts/OpenType/TableReader.cs`", "`Documents.Font.Parse.InvalidValue`"),
        ["decoded image (PNG, and JPEG decoded to samples)"] = ("`Images/ImageLimits.cs`", "`Documents.Image.TooLarge`"),
        ["decoded images of one document, all together"] = ("`Images/ImageLimits.cs` (`MaxDocumentPixels`), `Images/ImagePixelBudget.cs`", "`Documents.Image.TooLarge`, from the code front-end (at the image) and the raster back-end; from HTML `Documents.Html.Unsupported.Rendering` (at the `img` or the `content` declaration, left out under Warn)"),
        ["work of the image decodes of one document that fail, all together"] = ("`Images/ImageLimits.cs` (`MaxFailedDocumentPixels`), `Images/ImagePixelBudget.cs`, `Images/Png/PngDecoder.cs`", "`Documents.Image.TooLarge`, from the code front-end (at the image) and the raster back-end; from HTML `Documents.Html.Unsupported.Rendering` (at the `img` or the `content` declaration, left out under Warn)"),
        ["blocks the scans of one JPEG visit together"] = ("`Images/Jpeg/JpegDecoder.cs`", "`Documents.Image.TooMuchWork`"),
        ["glyphs of one text"] = ("`Typesetting/Shaping/GlyphSubstitution.cs`", "`Documents.Typesetting.TooManyGlyphs`"),
        ["shaping operations of one text"] = ("`Typesetting/Shaping/ShapingBudget.cs`", "`Documents.Typesetting.TooMuchWork`"),
        ["cell span"] = ("`Core/TableSlots.cs`", "`Documents.Input.Invalid.Table`; in a page model the back-end's code, `Documents.Pdf.Write.InvalidPageModel` or `Documents.Raster.InvalidPageModel`"),
        ["a table's grid"] = ("`Core/TableSlots.cs` (`MaxColumns`, `MaxSlots`, `MaxDocumentSlots`), `DocumentModel/ModelCheck.cs`", "`Documents.Input.Invalid.Table`, from the code front-end and the model check (at the table); from HTML `Documents.Html.Unsupported.Table` (at the `table`, which is left out under Warn)"),
        ["every number of a page model (sizes, positions, font sizes, areas), and the edges computed from them (x + width, y + height, the place of a glyph, the height above the foot of the page)"] = ("`PageModel/PageModelRules.cs`", "`Documents.Pdf.Write.InvalidPageModel` or `Documents.Raster.InvalidPageModel`"),
        ["pixels of one page drawn as an image"] = ("`Render.Raster/PageRasterizer.cs`, `Graphics/Canvas.cs`", "`Documents.Raster.TooLarge`; `Documents.Graphics.TooLarge`"),
        ["pixels of all pages drawn as images by one call that returns them together"] = ("`Render.Raster/RasterOptions.cs` (`DefaultMaxTotalPixels`), `Render.Raster/PageRasterizer.cs`", "`Documents.Raster.TooManyPixels` (the message names the option); a limit below 1: `Documents.Raster.InvalidOptions`"),
        ["coordinates the graphics library draws with"] = ("`Graphics/Canvas.cs`", "`Documents.Graphics.InvalidValue`"),
        ["work of the exact coverage of the fills of one canvas"] = ("`Graphics/Canvas.cs` (`MaxFillWork`, `MaxCanvasWork`, `MaxRowPieces`)", "`Documents.Graphics.TooMuchWork` (the fill is not painted; the fills before it stay)"),
        ["PDF/UA grid of one table"] = ("`Render.Pdf/Tagging/TableRegularity.cs`", "`Documents.Pdf.Conformance.PdfUa1.TableTooLarge`"),
        ["a PDF/A file"] = ("`Render.Pdf/ProfileLimits.cs`", "`Documents.Pdf.Conformance.PdfA3.TextTooLong`, `NameTooLong`, `PageSize`, `TooManyObjects`"),
        ["nesting of elements"] = ("`Fluent/InputLimits.cs`, `DocumentModel/ModelLimits.cs`", "`Documents.Input.Invalid.TooDeep`"),
        ["a list: its items, how deep lists nest, the text of one label"] = ("`DocumentModel/ModelLimits.cs`", "`Documents.Input.Invalid.List`"),
        ["decorations of one run"] = ("`DocumentModel/ModelLimits.cs` (`MaxDecorations`), `DocumentModel/ModelCheck.cs`", "`Documents.Input.Invalid.TextDecoration`"),
        ["a link's URI"] = ("`Core/LinkUris.cs`", "`Documents.Input.Invalid.Link`, from the front-end and the model check; in a page model the back-end's code, `Documents.Pdf.Write.InvalidPageModel` or `Documents.Raster.InvalidPageModel`"),
        ["link areas on one page"] = ("`PageModel/PageModelRules.cs`", "`Documents.Pdf.Write.InvalidPageModel` or `Documents.Raster.InvalidPageModel`"),
        ["nodes the links inside one document lead to"] = ("`DocumentModel/ModelLimits.cs` (`MaxLinkTargets`), `DocumentModel/ModelCheck.cs`, `PageModel/PageModelRules.cs`", "`Documents.Input.Invalid.Link`; in a page model the back-end's code, `Documents.Pdf.Write.InvalidPageModel` or `Documents.Raster.InvalidPageModel`"),
        ["an anchor's name in the code front-end"] = ("`Fluent/Elements.cs` (`MaxAnchorLength`), `Fluent/InternalLinks.cs`", "`Documents.Input.Invalid.Link`"),
        ["a document's author or description"] = ("`Core/MetadataTexts.cs`", "`Documents.Input.Invalid.MetadataText`, from the code front-end and the model check; from HTML `Documents.Html.Unsupported.Metadata` (at the `meta`; the document has no author or description); in a page model the back-end's code, `Documents.Pdf.Write.InvalidPageModel` or `Documents.Raster.InvalidPageModel`"),
        ["nesting of arrays and dictionaries in one PDF object"] = ("`Pdf/PdfSerializer.cs`", "`Documents.Pdf.Write.NestedTooDeep`"),
        ["nesting of arrays and structures in one XMP property"] = ("`Pdf/Xmp/XmpPacket.cs`", "`Documents.Pdf.Write.NestedTooDeep`"),
        ["a length in the front-end"] = ("`Fluent/InputLimits.cs`, `DocumentModel/ModelLimits.cs`", "the property's `Documents.Input.Invalid.*` code"),
        ["a placement (left, top, width, height of a child of a placed box)"] = ("`DocumentModel/ModelLimits.cs` (`MaxLength`), `DocumentModel/ModelCheck.cs` (`Placed`)", "`Documents.Input.Invalid.Length`"),
        ["a column's width as a percentage"] = ("`DocumentModel/ModelLimits.cs` (`MaxPercent`), `DocumentModel/ModelCheck.cs`", "`Documents.Input.Invalid.Columns`"),
        ["an HTML document"] = ("`Html.Parsing/HtmlInputLimits.cs`, `Html.Parsing/TreeBuilding/TreeBuilder.Select.cs`", "`Documents.Html.TooLarge`, `TooDeep` (the parse fails); `Documents.TooManyDiagnostics` (the last diagnostic)"),
        ["a report definition (RDL)"] = ("`Rdl/RdlInputLimits.cs`", "`Documents.Rdl.Unsupported.Element` (at the first element past it, whose content is not read), `Documents.Rdl.Unsupported.Expression` (at the place in the expression)"),
        ["subreports of one report (RDL)"] = ("`Rdl/Evaluation/RdlEvaluator.cs` (`MaxSubreportDepth`, `MaxSubreportInstances`, `MaxSubreportItems`)", "`Documents.Rdl.Data.Subreport` (at the item past the depth of the instance past the count, at the item past the items, at the item that names its own subreport)"),
        ["a style sheet"] = ("`Css/CssInputLimits.cs`", "`Documents.Css.TooLarge`, `TooDeep` (the reading fails; a style resolution fails with it)"),
        ["nesting of selectors (pseudo-class arguments and nested style rules together)"] = ("`Css/CssInputLimits.cs`", "`Documents.Css.TooDeep` (the style resolution fails)"),
        ["A and B of the An+B of an `:nth-*()` selector"] = ("`Css/Selectors/SelectorParser.cs` (`MaxAnPlusB`)", "`Documents.Css.Unsupported.Selector` (the rule is refused)"),
        ["work of one cascade"] = ("`Css/CssInputLimits.cs` (`MaxCascadeWork`)", "`Documents.Css.TooLarge` (the style resolution fails)"),
        ["generated text of one `::before` or `::after`"] = ("`Css/CssInputLimits.cs` (`MaxGeneratedContentItems`, `MaxGeneratedTextLength`)", "`Documents.Css.Unsupported.GeneratedContent` (the declaration is refused, the text left out)"),
        ["counters"] = ("`Css/CssInputLimits.cs` (`MaxCounterNames`, `MaxLiveCounters`, `MaxCountersLevels`)", "a value beyond 32 bits or more names: `Documents.Css.Unsupported.Value` (the declaration is refused); a count that leaves 32 bits or more levels: `Documents.Html.Unsupported.Counter` (refused at the declaration); more live counters: `Documents.Html.Unsupported.Counter` (box generation fails)"),
        ["entries one cascade remembers"] = ("`Css/CssInputLimits.cs` (`MaxCascadeMemo`)", "none"),
        ["entries of one cascade's index"] = ("`Css/CssInputLimits.cs` (`MaxCascadeEntries`)", "`Documents.Css.TooLarge` (the style resolution fails)"),
        ["style sheets of one cascade"] = ("`Css/CssInputLimits.cs` (`MaxStyleSheets`)", "`Documents.Css.TooLarge` (the style resolution fails)"),
        ["one var() substitution"] = ("`Css/CssInputLimits.cs` (`MaxSubstitutionLength`, `MaxDepth`)", "past the length: invalid at computed-value time, as in Chromium (`Documents.Css.Invalid.ComputedValue`); within 8 characters per substitution of it, where the engine's measure cannot tell: refused (`Documents.Css.Unsupported.Value`); deeper: `Documents.Css.TooDeep` (the style resolution fails)"),
        ["all var() substitutions of one cascade"] = ("`Css/CssInputLimits.cs` (`MaxSubstitutionWork`)", "`Documents.Css.TooLarge` (the style resolution fails)"),
        ["a computed length or percentage"] = ("`Css/CssInputLimits.cs` (`MaxLengthPixels`)", "`Documents.Css.Unsupported.Value` (the declaration is refused)"),
        ["a computed font size"] = ("`Css/Properties/PropertyRegistry.Fonts.cs`", "`Documents.Css.Unsupported.Value` (the declaration is refused)"),
        ["diagnostics of one style sheet, one cascade, one resolution"] = ("`Css/CssInputLimits.cs`, `Html.Parsing/HtmlInputLimits.cs`, `Shared/InputQuote.cs` (compiled into every library whose messages quote the input: Core, Css, DocumentModel, Fluent, Fonts, Html, Html.Parsing, PageModel, Rdl, Render.Pdf and Typesetting)", "`Documents.TooManyDiagnostics`: how many were left out, and how many of those refuse the document"),
        ["diagnostics of one render, every stage together (parse, style resolution, box generation, and each failure's parts), and the message of an error"] = ("`Core/DiagnosticLimits.cs`", "`Documents.TooManyDiagnostics`: how many were left out, and how many of those refuse the document"),
        ["points of one glyph outline, components included"] = ("`Fonts/Tables/GlyphOutlineDecoder.cs`", "`Documents.Font.Parse.InvalidValue`"),
        ["component references one glyph outline visits"] = ("`Fonts/Tables/GlyphOutlineDecoder.cs`", "`Documents.Font.Parse.InvalidValue`"),
        ["nesting of composite glyphs"] = ("`Fonts/Tables/GlyphOutlineDecoder.cs`", "`Documents.Font.Parse.InvalidValue`"),
        ["segments of one filled path, its contours together, for both back-ends"] = ("`PageModel/PageModelRules.cs`", "`Documents.Pdf.Write.InvalidPageModel`, `Documents.Raster.InvalidPageModel`"),
        ["resources one HTML render asks the resolver for"] = ("`Html/ResourceTable.cs` (`MaxResources`, `MaxUrlLength`)", "not asked: the style sheet or font file is not found (`Documents.Html.Resource.NotFound`), the image is refused (`Documents.Html.Unsupported.Rendering`), each with the reason"),
        ["characters without a glyph one HTML document is refused for"] = ("`Html/Boxes/HtmlBoxGenerator.cs` (`MaxMissingGlyphs`)", "`Documents.Font.GlyphMissing`, in both modes; the characters past the limit are not reported"),
        ["inline-blocks one inside another in HTML"] = ("`Html/Boxes/HtmlBoxGenerator.InlineBlocks.cs` (`MaxInlineBlockNesting`)", "`Documents.Html.Unsupported.InlineBox` (at the start tag of the inner one)"),
        ["clips open one inside the other on a page, for both back-ends"] = ("`PageModel/PageModelRules.cs`", "`Documents.Pdf.Write.InvalidPageModel`, `Documents.Raster.InvalidPageModel`"),
        ["pages of one document"] = ("`Layout/LayoutEnvironment.cs` (`DefaultMaxPages`), `Layout/Paginator.cs`", "`Documents.Layout.TooManyPages` (the message names the option of the call that was used); a limit below 1: `Documents.Layout.InvalidOptions`"),
        ["layout passes of the page-count fixpoint"] = ("`Layout/Paginator.cs` (`MaxPasses`)", "`Documents.Layout.NotConverging`"),
        ["slices of one piece of content taller than the page area (`MonolithicOverflow.Slice`)"] = ("`Layout/MonolithicSlices.cs`", "`Documents.Layout.TooManySlices`"),
        ["slices of one document, all pieces together (`MonolithicOverflow.Slice`)"] = ("`Layout/MonolithicSlices.cs`, `Layout/Paginator.cs`", "`Documents.Layout.TooManySlices` (the message names the limit for one document)"),
        ["characters one paragraph has shaped again at its line ends"] = ("`Typesetting/LineShapingBudget.cs`", "`Documents.Typesetting.TooMuchWork` (the paragraph is refused)"),
        ["how far an image the graphics library draws reaches from the origin"] = ("`Graphics/Canvas.cs` (`MaxImageReach`)", "`Documents.Graphics.InvalidValue`"),
        ["a page's width and height in a page model"] = ("`PageModel/PageModelRules.cs` (`MinPageSide`)", "`Documents.Pdf.Write.InvalidPageModel` or `Documents.Raster.InvalidPageModel`"),
        ["dashes of one dashed border side"] = ("`Layout/DashedBorder.cs` (`MaxDashes`)", "`Documents.Layout.DashedBorder` (the side is not drawn)"),
        ["a language tag"] = ("`Core/LanguageTags.cs`", "`Documents.Input.Invalid.Language`"),
        ["a number of a PDF object"] = ("`Pdf/PdfSerializer.cs` (`MaxReal`)", "`Documents.Pdf.Write.InvalidNumber`"),
        ["a PDF file identifier"] = ("`Pdf/PdfWriter.cs` (`MaxFileIdentifierLength`)", "`Documents.Pdf.Write.InvalidFileIdentifier`"),
        ["`orphans` and `widows`"] = ("`Css/Properties/PropertyRegistry.Tables.cs` (`MaxShortInteger`)", "`Documents.Css.Unsupported.Value` (the declaration is refused)"),
        ["the hue of a color function"] = ("`Css/Values/Colors.cs` (`MaxHueDegrees`)", "`Documents.Css.Unsupported.ColorFunction` (the declaration is refused)"),
        ["a family name of `GenericFamilies`"] = ("`Html/Boxes/GenericFamilies.cs` (`MaxNameLength`)", "`Documents.Html.InvalidOptions`"),
    };

    /// <summary>The constants named as a bound (<c>Max…</c>, <c>Min…</c>) that refuse nothing, each with what it does
    /// instead. Every other such constant of the family, in any class and of any visibility, stands behind a row.</summary>
    private static readonly Dictionary<string, string> BoundsThatRefuseNothing = new(StringComparer.Ordinal)
    {
        ["Ave.Extensions.Documents.RenderErrors.MaxNameLength"] = "cuts a name quoted in a message",
        ["Ave.Extensions.Documents.Graphics.CellArrangement.MaxCharge"] = "caps a count of work at a value no budget reaches",
        ["Ave.Extensions.Documents.Graphics.CellFlags.MaxSlopes"] = "a cell with more slopes takes the general way",
        ["Ave.Extensions.Documents.Graphics.Flattening.MaxPiecesPerCurve"] = "a curve is cut into at most this many pieces",
        ["Ave.Extensions.Documents.Images.Jpeg.JpegReader.MinimumScanHeaderLength"] = "the format's shortest header; a shorter one is malformed",
        ["Ave.Extensions.Documents.Layout.InkGaps.MaxDilationPixels"] = "a measure of drawing",
        ["Ave.Extensions.Documents.Render.Pdf.PageContentStream.MaxGlyphsPerString"] = "a longer run is written as several strings",
        ["Ave.Extensions.Documents.Render.Pdf.ToUnicodeCMap.MaximumEntriesPerBlock"] = "a longer map is written as several blocks",
        ["Ave.Extensions.Documents.Typesetting.Unicode.Normalization.MaxReorderedMarks"] = "a longer run of marks keeps its order, as HarfBuzz keeps it",
        ["Ave.Extensions.Documents.Typesetting.GreedyLineBreaker.MaxEarlierBreaksTried"] = "bounds the search for a break; the line still breaks",
        ["Ave.Extensions.Documents.Fonts.OpenType.LayoutTable.MaxKeptSelections"] = "entries a cache keeps; more are computed again",
        ["Ave.Extensions.Documents.Html.PresentationalHints.MaxCellPadding"] = "a larger cellpadding is clamped to it, as Chromium clamps it",
    };

    /// <summary>The types whose public constants are limits, each such constant with a row: every static class of the
    /// family's libraries whose name ends in <c>Limits</c> (<c>CssInputLimits</c>, <c>ModelLimits</c>, <c>ProfileLimits</c>, …),
    /// found in the built assemblies, so a new one is checked without being named here.</summary>
    private static IEnumerable<Type> LimitTypes() =>
        FamilyTypes().Where(type => type.IsAbstract && type.IsSealed && !type.IsNested && type.Name.EndsWith("Limits", StringComparison.Ordinal));

    /// <summary>Every type of the family's libraries, found in the built assemblies.</summary>
    private static IEnumerable<Type> FamilyTypes() =>
        Directory.GetFiles(AppContext.BaseDirectory, "Ave.Extensions.Documents*.dll")
            .Select(Path.GetFileNameWithoutExtension)
            .Where(name => name is not ("Ave.Extensions.Documents.TestSupport" or "Ave.Extensions.Documents.Samples"))
            .Select(name => Assembly.Load(new AssemblyName(name!)))
            .SelectMany(assembly => assembly.GetTypes());

    /// <summary>A constant or static read-only number of any visibility whose name says it is a bound: it starts with
    /// <c>Max</c> or <c>Min</c>.</summary>
    private static bool IsNamedBound(FieldInfo field) =>
        (field.IsLiteral || (field.IsStatic && field.IsInitOnly))
        && (field.Name.StartsWith("Max", StringComparison.Ordinal) || field.Name.StartsWith("Min", StringComparison.Ordinal))
        && (field.FieldType == typeof(int) || field.FieldType == typeof(long) || field.FieldType == typeof(double) || field.FieldType.Name == "Length");

    /// <summary>The rows of the table: limit and value cell.</summary>
    private static List<(string Limit, string Value, string Where, string Error)> Table()
    {
        var lines = File.ReadAllLines(Path.Combine(ProjectRulesTests.FamilyRoot(), "docs", "architecture.md"));
        var start = Array.FindIndex(lines, line => line.StartsWith("## Bounded work", StringComparison.Ordinal));
        start.Should().BeGreaterThan(0);
        var header = Array.FindIndex(lines, start, line => line.StartsWith("| Limit | Value |", StringComparison.Ordinal));
        return [.. lines.Skip(header + 2).TakeWhile(line => line.StartsWith('|')).Select(line => line.Trim().Trim('|').Split(" | "))
            .Select(cells => (cells[0].Trim(), cells[1].Trim(), cells[2].Trim(), cells[3].Trim()))];
    }

    [Fact]
    public void Every_row_of_the_table_is_checked_and_says_what_is_checked()
    {
        var table = Table();

        table.Select(row => row.Limit).Should().BeEquivalentTo(Rows.Keys);
        table.Select(row => row.Limit).Should().BeEquivalentTo(Places.Keys);
        foreach (var (limit, value, where, error) in table)
        {
            value.Should().Be(Rows[limit].Value, limit);
            (where, error).Should().Be(Places[limit], limit);
        }
    }

    [Fact]
    public void The_limit_types_are_found()
    {
        LimitTypes().Select(type => type.Name).Should().Contain(["CssInputLimits", "HtmlInputLimits", "ImageLimits", "InputLimits", "ModelLimits", "DiagnosticLimits", "ProfileLimits"]);
    }

    [Fact]
    public void Every_public_limit_constant_has_a_row()
    {
        var checkedConstants = Rows.Values.SelectMany(row => row.Constants).Select(constant => (constant.Type, constant.Member)).ToHashSet();
        var missing = LimitTypes()
            .SelectMany(type => type.GetFields(BindingFlags.Static | BindingFlags.Public).Where(field => field.IsLiteral || field.IsInitOnly)
                .Select(field => field.Name).Concat(type.GetProperties(BindingFlags.Static | BindingFlags.Public).Select(property => property.Name))
                .Select(member => (Type: type.FullName!, Member: member)))
            .Where(constant => !checkedConstants.Contains(constant))
            .Select(constant => $"{constant.Type}.{constant.Member}");

        string.Join(", ", missing).Should().BeEmpty("a public limit has a row");
    }

    [Fact]
    public void Every_bound_of_any_class_has_a_row_or_refuses_nothing()
    {
        var checkedConstants = Rows.Values.SelectMany(row => row.Constants).Select(constant => $"{constant.Type}.{constant.Member}").ToHashSet();
        const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        var missing = FamilyTypes()
            .Where(type => !type.Name.Contains('<', StringComparison.Ordinal))
            .SelectMany(type => type.GetFields(Static).Where(IsNamedBound).Select(field => $"{type.FullName}.{field.Name}"))
            .Where(name => !checkedConstants.Contains(name) && !BoundsThatRefuseNothing.ContainsKey(name))
            .Order(StringComparer.Ordinal);

        string.Join(", ", missing).Should().BeEmpty("a bound that refuses input has a row");
    }

    [Fact]
    public void Every_bound_said_to_refuse_nothing_exists()
    {
        const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        var bounds = FamilyTypes().SelectMany(type => type.GetFields(Static).Where(IsNamedBound).Select(field => $"{type.FullName}.{field.Name}")).ToHashSet();

        BoundsThatRefuseNothing.Keys.Where(name => !bounds.Contains(name)).Should().BeEmpty();
    }

    [Fact]
    public void Every_constant_behind_a_row_has_the_value_the_row_states()
    {
        foreach (var (limit, (_, constants)) in Rows)
        {
            foreach (var constant in constants)
            {
                Read(constant).Should().Be(constant.Value, $"{limit}: {constant.Type}.{constant.Member}");
            }
        }
    }

    /// <summary>A constant, static field or static property (a length in points), public or not, as a number.</summary>
    private static double Read(Constant constant)
    {
        var type = Assembly.Load(new AssemblyName(constant.Assembly)).GetType(constant.Type, throwOnError: true)!;
        const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        var value = type.GetField(constant.Member, Static) is { } field
            ? (field.IsLiteral ? field.GetRawConstantValue() : field.GetValue(null))
            : type.GetProperty(constant.Member, Static)!.GetValue(null);
        return value switch
        {
            int number => number,
            long number => number,
            double number => number,
            _ => (double)value!.GetType().GetProperty("Points")!.GetValue(value)!,
        };
    }
}
