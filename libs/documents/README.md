# Ave.Extensions.Documents

A document engine in pure managed .NET: you build a document in C#, write it in HTML and CSS, or give a report
definition (RDL) and its data, and it lays it out and writes a PDF or preview images. It has no
native library, no P/Invoke and no external program at run time; the reference tools that check its output (veraPDF,
qpdf, poppler, MuPDF, HarfBuzz, Chromium) run only in its tests and scripts. It writes PDF/A-3b, PDF/A-3a and PDF/UA-1:
archivable, tagged and accessible files, as business documents such as invoices and timesheets need.

Status: preview (`0.1.0-preview.4`). The engine has three front-ends: the code front-end, a document built from C#
function calls; the HTML front-end, an HTML document and its style sheets read as Chromium 159 prints them; and the RDL
front-end, a report definition (RDL 2008/01, `.rdlc`) and its data printed as ReportViewer prints them. All three give
the same document model, which one layout lays out into pages; the PDF back-end writes the pages as a PDF file, the raster back-end
draws them as PNG files or pixels. The packages target `net10.0` only.

## Packages

| Package | What it is |
| --- | --- |
| `Ave.Extensions.Documents` | The whole engine in one call: `document.ToPdf(fonts, options)` for a document built in code, `HtmlRendering.ToPdf(html, options, pdf)` for HTML, `RdlRendering.ToPdf(report, data, options, pdf)` for a report definition, or preview images with `ToPng`. Applications reference this one. |
| `Ave.Extensions.Documents.Fluent` | The code front-end: a document as an immutable value, built from plain function calls. |
| `Ave.Extensions.Documents.DocumentModel` | The engine-neutral document model: a styled box tree with CSS semantics. |
| `Ave.Extensions.Documents.Layout` | Layout: block flow, inline text, tables, images, pagination with page templates, painting. |
| `Ave.Extensions.Documents.PageModel` | The page model: per page a display list of glyph runs, shapes, images and structure markers. |
| `Ave.Extensions.Documents.Render.Pdf` | The PDF back-end: embedded subset fonts, searchable text, tagging, XMP, the conformance profiles. |
| `Ave.Extensions.Documents.Render.Raster` | The raster back-end: a page as pixels, for previews and visual checks. |
| `Ave.Extensions.Documents.Graphics` | 2D graphics: paths, exact-area anti-aliased filling, an RGBA canvas, image drawing. |
| `Ave.Extensions.Documents.Typesetting` | Text: white-space collapsing, Unicode line breaking (UAX #14), OpenType shaping, justification. |
| `Ave.Extensions.Documents.Pdf` | PDF objects and a PDF file writer (ISO 32000-1); knows nothing about layout or fonts. |
| `Ave.Extensions.Documents.Fonts` | A TrueType reader (with GSUB, GPOS, GDEF, kern, glyph outlines) and subsetter. |
| `Ave.Extensions.Documents.Images` | PNG decoding and encoding; JPEG header reading (a PDF embeds JPEG as it is) and decoding. |
| `Ave.Extensions.Documents.Html` | The HTML front-end: an HTML document and its style sheets to the computed style of every element, and those styles to the document model that layout lays out (box generation). |
| `Ave.Extensions.Documents.Css` | CSS: style sheets, selectors, the cascade with layers, nesting and custom properties, and the property registry. |
| `Ave.Extensions.Documents.Html.Parsing` | The HTML Standard's parsing algorithm: an immutable tree with source positions and every parse error as a diagnostic. |
| `Ave.Extensions.Documents.Rdl` | The RDL front-end: a reader of report definitions (RDL 2008/01, `.rdlc`) that takes a fixed subset and refuses the rest with its line and column, the types of the data a report is evaluated against, and the box generation (`RdlBoxGenerator`) of reports over pages, with their page header and footer. |
| `Ave.Extensions.Documents.Core` | Shared vocabulary: lengths, geometry, colour, source locations, roles, metadata, error codes. |

Every package depends only on the packages below it (see [Layers](#layers)). The only packages outside the engine are
`Ave.Extensions.Functional` and `Ave.Extensions.ErrorPaths` (errors as values), referenced by Core.

## A first document

```shell
dotnet add package Ave.Extensions.Documents --prerelease
```

```csharp
using System;
using System.IO;
using Ave.Extensions.Documents;               // ToPdf: front-end, layout and PDF back-end in one call
using Ave.Extensions.Documents.Core;          // lengths (Mm, Pt, Cm), Color, Edges
using Ave.Extensions.Documents.Fluent;        // Style, PageSetup and the modifiers
using Ave.Extensions.Documents.Fonts;         // FontParser, FontSet
using Ave.Extensions.Documents.Pdf;           // PdfProfile
using Ave.Extensions.Documents.Render.Pdf;    // PdfRenderOptions
using Ave.Extensions.Functional;              // Result: OnSuccessBind, OnSuccessMap, Match
using static Ave.Extensions.Documents.Fluent.Elements;

var note = Style.Empty.Padding(4.Mm()).Background(new Color(0xDD, 0xEB, 0xF7));   // a reusable style

var invoice = Document(
    [
        Heading(1, "Invoice").MarginBottom(12.Pt()),
        Paragraph([Text("Total: "), Bold("120 EUR")]),
        Block([Paragraph("Thank you.")]).With(note),
    ],
    PageSetup.A4 with { Margins = Edges.All(2.Cm()) },
    title: "Invoice 2026-001",
    language: "en")
    .FontFamily("Lato").FontSize(11.Pt());

// Fonts are passed in as files: the engine never looks at the fonts installed on the machine.
var fonts = FontParser.Parse(File.ReadAllBytes("Lato-Regular.ttf"))
    .OnSuccessBind(regular => FontParser.Parse(File.ReadAllBytes("Lato-Bold.ttf"))
        .OnSuccessMap(bold => new FontSet([regular, bold])));

// The creation date is an input, so the same document gives the same bytes on every run.
var options = new PdfRenderOptions(CreationDate: new DateTimeOffset(2026, 11, 17, 12, 0, 0, TimeSpan.Zero))
{
    Profile = PdfProfile.PdfA3a.AndPdfUa1(),   // archivable (PDF/A-3a), tagged and accessible (PDF/UA-1)
};

return fonts
    .OnSuccessBind(set => invoice.ToPdf(set, options))
    .Match(
        pdf =>
        {
            File.WriteAllBytes("invoice.pdf", [.. pdf]);
            return 0;
        },
        error =>
        {
            Console.Error.WriteLine(error);   // the error code and the file and line of the call that caused it
            return 1;
        });
```

This writes `invoice.pdf`, which passes veraPDF for PDF/A-3a and PDF/UA-1. The fonts are TrueType files you pass in
(the samples use Lato, in `assets/fonts/lato`). Formatting is set with modifiers (`.MarginBottom(…)`, `.Color(…)`,
`.FontSize(…)`): each returns a new value with one property set, and they give the same result in any order.

Every step returns `Result<T, Error>` (`Ave.Extensions.Functional`, `Ave.Extensions.ErrorPaths`); the engine throws
only for programming errors (a null argument, a call out of order), and it does not catch an exception your own code
throws inside a call, such as the HTML front-end's resource resolver (see *The timesheet from HTML*). An error carries
a path code such as `Documents.Font.GlyphMissing` or `Documents.Layout.DoesNotFit` and the file and line of the call
in your code that caused it. A profile refuses what its standard forbids, with a code that says why: an image without
alternative text under PDF/UA-1 fails with `Documents.Pdf.Conformance.PdfUa1.FigureWithoutAlternativeText`. A message
that quotes the input writes a control, bidirectional or other invisible character as an escape of its code point
(`\u{202E}`), so the message shows as written in a log or on a screen; the error's metadata keeps the input as
written.

Read next: `docs/code-front-end.md` (every element and modifier), `docs/pdf-profiles-and-accessibility.md` (the
profiles, what each refuses, and the checks a person must still make for PDF/UA), `docs/architecture.md` (how it
works, for a reviewer), `docs/html-css-profile.md` (what the HTML front-end draws, refuses and ignores). Where the XML
documentation names a reference case (`case bidi-dir-rtl`, `cases sz-*`), the case is a document in the repository's
`libs/documents/tools/reference/chromium/cases/`, measured in Chromium 159's print (`tools/reference/chromium/README.md`
says how); the packages do not hold the cases. The samples in `samples/Ave.Extensions.Documents.Samples` are a letter, a long text, content
taller than a page sliced over pages, and a timesheet with tables over several pages, in Dutch and English.

## Preview images

The raster back-end draws the same pages the PDF has, as pixels: glyphs as their outlines at their exact positions,
rectangles and images, every edge anti-aliased by the exact share of the pixel it covers, also where contours overlap
or cross inside a pixel (a shape whose overlaps take more work than a fill may do is refused; `docs/architecture.md`
states the limit). Lay the document out once
and give the pages to both back-ends (with `invoice`, `fonts` and `options` from the example above):

```csharp
using Ave.Extensions.Documents.Render.Raster;   // RasterOptions

var pages = fonts.OnSuccessBind(set => invoice.ToPages(set));         // translate and lay out, once
if (pages.IsSuccess)
{
    var pdf = pages.Value.ToPdf(options);                             // the PDF
    var preview = pages.Value.ToPng(1, new RasterOptions(96));        // page 1 as a PNG file, 96 pixels per inch
    var thumbnails = pages.Value.ToPngPages(new RasterOptions(48));   // every page
}
```

`ToImages` gives the pixels instead (8-bit RGBA, sRGB), every page's image at once, so it refuses pages whose pixels
together pass `RasterOptions.MaxTotalPixels` (see *Limits a caller may need to set* below). To hold one page's pixels
at a time, `PageRasterizer.RenderPageByPage(pages.Value, new RasterOptions(96))` hands out the pages as a sequence
that draws each one when it is asked for; `ToPngPages` draws through it. The output is deterministic: the same pages and options give
the same pixels, checked on x64 Linux, x64 Windows and arm64 Linux for .NET 10. The PNG bytes are compressed by the
runtime's deflate, like PDF streams; see *Deterministic output* below. As a sanity check, the pages are compared with
MuPDF and poppler renders of the engine's own PDF (`tools/reference/raster/README.md`).

## HTML and CSS, step by step

The HTML front-end reads a document as Chromium 159 prints it and refuses what it cannot follow. It
parses the HTML (the HTML Standard's algorithm), reads the style sheets (CSS Syntax 3, Selectors 4, Cascade 5),
gives every element its computed style, and turns the styled document into the document model (box generation,
`HtmlBoxGenerator`), which layout lays out as it lays out a document built in code. Every parse error, refusal and
ignored declaration is a diagnostic that carries the file, line and column. `HtmlRendering` (next section) runs all
the steps in one call; each step is public on its own, for a caller that wants the styled tree:

```csharp
using Ave.Extensions.Documents.Html;           // HtmlStyleResolver, HtmlStyleOptions, StyledHtmlDocument
using Ave.Extensions.Documents.Html.Parsing;   // HtmlParser, HtmlParseOptions
using Ave.Extensions.Functional;               // OnSuccessBind, Match

var styled = HtmlParser.Parse(File.ReadAllBytes("invoice.html"), new HtmlParseOptions("invoice.html"))
    .OnSuccessBind(document => HtmlStyleResolver.Resolve(document, new HtmlStyleOptions()));
```

A style sheet alone is read with `CssParser.ParseStyleSheet` (`Ave.Extensions.Documents.Css`); a document alone with
`HtmlParser.Parse`. The engine opens no file and no URL: linked style sheets and `@import` are read through
`HtmlStyleOptions.Resources`, a function the caller gives. What is supported, refused and ignored is listed in
`docs/html-css-profile.md`, generated from the code; `samples/Ave.Extensions.Documents.Samples.HtmlStyles` prints the
styled tree and the diagnostics of a file. Its limits are listed in `docs/architecture.md`; two of them:
`svg` and `math` are refused, so the matching rules of their content are not built, and `StyleComputer.Compute`,
public for a caller that styles its own tree, throws `InvalidOperationException` when it is called for a child before
its parent.

## The timesheet from HTML

The samples app writes the timesheet a second way: the same data, filled into HTML and CSS by the caller's template,
then laid out by the HTML front-end. The engine takes finished HTML; filling it with data is the caller's step:

```csharp
using System.Globalization;            // CultureInfo
using Ave.Extensions.Documents;        // HtmlRendering, HtmlRenderOptions, ToPdf
using Ave.Extensions.Documents.Html;   // HtmlStyleOptions, HtmlResource
using Ave.Extensions.Functional;       // OnSuccessBind

var html = TimesheetHtml.Write(data, brand, CultureInfo.GetCultureInfo("nl-NL"));   // the caller's template
var pdf = HtmlRendering.ToPages(html, new HtmlRenderOptions
    {
        Style = new HtmlStyleOptions { BaseUrl = documentUrl, Resources = url => files.GetValueOrDefault(url) },
    })
    .OnSuccessBind(rendered => rendered.Output.ToPdf(options));
```

The template (`samples/Ave.Extensions.Documents.Samples/Html/TimesheetHtml.cs`) is a C# raw string literal, with no
templating library. In a real caller's hands the data is untrusted: every value goes into the HTML through
`HtmlText.Escape` and into a CSS string through `HtmlText.CssString`, never as it is. The engine opens no file: the
fonts of the `@font-face` rules, the logo and the style sheets come from the resolver, which gives only the files the
template names. What the HTML front-end draws, refuses and ignores is the HTML profile, `docs/html-css-profile.md`.

The resolver is the one place where a document reaches the caller's files or network, so every URL in the document
is untrusted input. Every place that names a resource (`<img>`, `<link>`, `@import`, an `@font-face` source, an
image in a page-margin box) finds its URL by one rule. With a `BaseUrl` the engine resolves every reference against it
and hands the resolver only absolute URLs; a reference it cannot resolve is not there, and the message says why. A
reference with a scheme of its own is handed on only when .NET reads it as an absolute URL of that scheme, with or
without a `BaseUrl`: `http:x.png`, `http:///x.png` or `http://host:99999/x.png` is not there, and the message says to
write it in full.
Without one it hands a reference without a scheme as the document writes it (`logo.png`, `/images/x.png`,
`../x.png`), so set a `BaseUrl`. Without a `BaseUrl` such a reference that starts or ends with white space or a
control character before its fragment (a no-break space, U+2028, …) is refused: a browser keeps that character as part of the name, and a
resolver that trims its input would read another one. A reference that names a host without a scheme (two slashes or backslashes at its
start, in any mix: `//host/x.png`, `\\host\share\x.png`, also behind white space) is never handed on as written:
without a `BaseUrl` it is refused; with one, `//host/x.png` written with forward slashes takes the scheme of the
`BaseUrl`, and three or more slashes are refused. With a `BaseUrl` a reference with a backslash before its `?` or `#`
is refused: a browser reads that backslash as a slash and the engine does not, so write a slash. A path-absolute
reference (`/images/x.png`) or one that climbs with `../` is, without a `BaseUrl`, the caller's own naming: the
resolver must confine what it opens to a folder it chose. A `<base>` element in the document counts only when the caller sets `AllowBaseElement`; otherwise it is
refused. Tabs and newlines inside a URL are removed first, as a browser removes them, and so is its fragment (`#…`),
as it never names another resource; a reference that is then empty (`#top` without a `BaseUrl`) is not there, and the
resolver is not asked. The resolver is asked each URL at most once per render, for at most 4 096 of them, each at most
32 767 characters. `data:` URLs never reach the resolver, with or without a fragment: the engine decodes them itself,
for images only (a `data:` style sheet or font is refused: put the sheet in a `<style>` element, give the font through
the resolver). Of the other URLs, the resolver is handed only those whose scheme the caller allows:
`HtmlStyleOptions.AllowedResourceSchemes`, by default `http` and `https`. A URL of another scheme (`file:`, a Windows
share written as `file://host/share/x.css`, `ftp:`, `javascript:`) is not there, and the message names the scheme and
the option. The scheme is read from the reference as the document writes it, by the URL Standard's syntax, before
anything is resolved: a reference with a scheme is absolute (`x:` has the scheme `x`, `C:\x.png` the scheme `c`), one
without takes the scheme of the `BaseUrl`, so a caller that sets a `file:` `BaseUrl` must allow `file` (the HtmlStyles
sample does). A scheme name in the option that is not a scheme (`"file:"`, `" file "`, `"*"`, `""`) throws
`ArgumentException`. A URL of an allowed scheme can still climb out of the base folder with `../`. So the resolver
decides what it serves: it maps a URL to a file only inside a folder it chose (the HtmlStyles sample checks
`folder.IsBaseOf(uri)`), fetches only from hosts it trusts, and gives null for anything else. The engine itself opens
no file, socket or process.

The resolver is asked for style sheets (`<link>`, `@import`), images (`<img>`, an image in a page-margin box) and
font files (the sources of `@font-face` rules). Null means the resource is not there: a style sheet or an image that
is not there is refused, or under `UnsupportedPolicy.Warn` reported in the diagnostics and left out; a font file that
is not there fails the render under both policies when text is set in its face. An exception the resolver throws is
not caught: it leaves the render call as it was thrown, so a resolver whose source can fail (a network fetch) decides
itself whether that is an exception or null. An absolute URL reaches the resolver as .NET's `Uri.AbsoluteUri` writes
it, which can differ from the document's text: the host in lower case (`EXAMPLE.com` becomes `example.com`), an IPv4
address in another form written out (`0x7f.1` becomes `127.0.0.1`), a host beyond ASCII as it is, not in Punycode. So
a resolver that allows only some hosts parses the URL it is handed (`new Uri(url)`) and compares its `Host`, not the
text of the document.

The HTML the sample writes is, byte for byte, the document the family measures against Chromium 159's print
(`tools/reference/chromium/documents/timesheet-*.html`; `HtmlSampleTests`), so the sample's pages are the ones that
comparison holds equal. They are the pages of the code-built timesheet, but not the same page model
(`HtmlSamePagesTests`): the same number of pages and the same texts in the same order, each within 1 pt across the
page. The HTML profile puts rows on whole CSS pixels, as Chromium does: a text row is 21 px = 15.75 pt where the code
front-end draws exactly 16 pt, so every HTML row is 0.25 to 0.72 pt shorter. Down a page that adds up, and on page 4 of
the long month it leaves room for one more entry: that page holds 26 entries from HTML and 25 from code, the last page
17 against 18. The page header and footer are built differently (margin boxes against header and footer areas) and
hold the same texts. The invoice (`Html/InvoiceHtml.cs`, `data/invoice.json`) is written the same way.

The documents name their fonts in `@font-face` rules, so the engine parses the font files for each document, from the
bytes the resolver gives (the sample reads each file once). `HtmlRenderOptions.Fonts` takes fonts parsed once, for
families a document does not name in its own rules. The HTML options take no attachment: to embed the data, as the
code-built timesheet embeds `timesheet.xml`, add it to the pages before the PDF:
`pages with { Metadata = pages.Metadata with { Attachments = [xml] } }`.

## What it does

- **Text:** Unicode line breaking (UAX #14, Unicode 18.0.0), OpenType shaping (GSUB, GPOS, GDEF, legacy kern) for
  Latin, Greek and Cyrillic, justification, soft hyphens and forced line breaks, font subsetting.
- **Blocks and pages:** block flow with CSS margin collapsing, box slicing at page breaks, keep rules, borders, a page
  template with header and footer (optionally different on the first page, on the last page and on a document of one
  page), page number and page count.
- **Tables:** fixed, auto and fill (`fr`) columns, column and row spans, repeated header rows, row groups, rows that
  break between lines or are kept together, grid lines in the collapsing border model; also a row of blocks side by
  side.
- **Images:** PNG and JPEG.
- **Layout policies:** where layout has a choice the document's profile decides: an image or a line taller than the
  page is refused (the default) or sliced over pages as a browser prints it; a table row is cut only where both parts
  show something (the default) or wherever its cells can break, as a browser does (`docs/code-front-end.md`, "Layout
  policies").
- **PDF:** PDF/A-3b, PDF/A-3a and PDF/UA-1 as profiles that add what each standard requires and refuse what it
  forbids: tagged PDF from the page model's structure markers, XMP metadata, an sRGB output intent, embedded files
  with their relationship (as a Factur-X invoice carries its XML).
- **Preview images:** any page as PNG or pixels, at any resolution, in pure managed code.
- **Deterministic output:** the same document, fonts and creation date give the same bytes on every run, and the same
  raster pixels on x64 Linux, x64 Windows and arm64 Linux (tested). Compressed streams (PDF and PNG) come from the .NET
  runtime's deflate, so another runtime version or zlib build can give other bytes for the same content
  (`docs/architecture.md`, Determinism, says what is tested).

## How the claims are checked

| Claim | Evidence |
| --- | --- |
| The PDFs conform to PDF/A-3b, PDF/A-3a and PDF/UA-1 | veraPDF 1.30.4 (Docker image pinned by digest) validates every sample against all three profiles (`ReferenceValidationTests`, `tools/verify-samples.ps1`), and 100 randomly generated documents per profile are either refused with a reason or pass (`GeneratedDocumentTests`, fixed seed). |
| Every veraPDF rule is accounted for | `docs/conformance-matrix.md` lists all 261 rules of the three profiles: 52 checked by the engine with a named error code and test class, 117 met by construction (with the reason) and 92 about features the engine never writes; `ConformanceMatrixTests` checks that every code and test class it names exists, and that these counts are the matrix's own. |
| Line breaking follows UAX #14 | The official `LineBreakTest.txt` of Unicode 18.0.0: 19,346 cases, all pass (`LineBreakTestFileTests`). |
| Shaping matches HarfBuzz | HarfBuzz 15.0.0, run as WebAssembly inside the tests: 47 lines in three fonts, 2,688 glyphs, all identical (`HarfBuzzCorpusTests`), Unicode composition included. |
| Table layout matches a browser | Column widths, page breaks, repeated headers and split rows are compared with numbers measured in Chromium 159 (`ChromiumReferenceTests`, `TableBreakLineTests`; cases and measurements in `tools/reference/chromium`). |
| The files are well-formed and readable by other tools | qpdf `--check`, poppler's `pdftotext` and `pdffonts`, every embedded font opened with fontTools, renderings by poppler and MuPDF, attachments extracted by qpdf and compared byte for byte (`tools/verify-samples.ps1`, reference tests). |
| Preview images are drawn right | Whole pages are checked pixel by pixel against the exact areas their geometry gives: glyphs (overlapping contours, offsets, size), an image in a box of another shape, a rule thinner than a pixel (`PageGeometryTests`); the Graphics tests prove coverage, compositing and the image rule the same way. As a sanity check, every sample page is compared with MuPDF 1.25.1 and poppler 25.03.0 renders of the engine's PDF at 96 and 300 dpi: for the largest difference away from edges, the mean squared error and the pixels over 128 steps the engine is no farther from either viewer than the viewers are from each other, and for the pixels over 32 and 64 steps no farther from the nearer viewer (`RasterReferenceTests`, `tools/reference/raster/README.md`); it catches gross errors, not small ones. The samples' pages are pinned as golden images, which catch change, not error. |
| Glyph outlines and JPEG decoding are right | Every glyph of the test fonts decodes to the points fontTools 4.57.0 reads, exactly (`GlyphShapeReferenceTests`); the ITU-T T.83 compliance streams decode to the reference coefficients, exactly (`JpegConformanceTests`). |
| The HTML parser follows the HTML Standard | The html5lib tokenizer tests (7,046 runs; the 4 of `xmlViolation.test` are left out by that file's own rule) and the tree-construction tests of web-platform-tests (1,959 of 1,973; the 14 that need scripting are left out, as the parser runs with scripting off), counts asserted (`TokenizerSuiteTests`, `TreeConstructionSuiteTests`); where Chromium 159 builds another tree, its tree is measured and the parser follows it or a listed limit says why not (`tools/reference/chromium/html-tree`). |
| CSS is read as Chromium 159 reads it | The css-parsing-tests suite and the CSS cases of web-platform-tests, each answer counted as equal, refused or different, with different pinned at 0 or a named skip (`CssParsingSuiteTests`, `ColorSuiteTests`, `WptCssSuiteTests`, `WptComputedValueTests`); the computed style of every element and property against Chromium's (`ChromiumCorpusTests`, cases in `tools/reference/chromium/computed-style`). |
| No native code | `UnitTests.Extensions.Documents.Architecture` reads every compiled library: no P/Invoke, no module references, IL only, no unsafe code; the samples' publish folder holds IL-only assemblies only. |

What a PDF/UA document needs beyond these checks (reading order, meaningful alternative texts) is for a person to
check; `docs/pdf-profiles-and-accessibility.md` lists it.

## Layers

Each layer is its own package and depends only on the layers below it. The dependencies are checked on the compiled
assemblies by `UnitTests.Extensions.Documents.Architecture`.

```
 Ave.Extensions.Documents                composition: ToPages runs front-end and layout; ToPdf, ToPng draw the pages
        │
        ▼
 Ave.Extensions.Documents.Fluent         code front-end: a document as an immutable value built from function calls
        │  translate (cascade + validation)
        ▼
 Ave.Extensions.Documents.DocumentModel  document model: styled box tree with CSS semantics, computed values only
        │  lay out (pure algorithms + break tokens), paint
        ▼
 Ave.Extensions.Documents.Layout         Flow, Inline, Tracks, Image, MarginBoxes, ListItem and Placed algorithms;
                                         pagination driver with page templates and the page-count fixpoint;
                                         painter                                                 ← uses Typesetting
        │
        ▼
 Ave.Extensions.Documents.PageModel      page model: per page a display list (glyph runs, rectangles, paths, images,
                                         structure markers)
        │  render
        ▼
 Ave.Extensions.Documents.Render.Pdf     page model → PDF: subset composite fonts, ToUnicode, image XObjects, content
                                         streams, conformance profiles: tagging, XMP, output intent, attachments,
                                         refusals
        │
        ▼
 PDF bytes

 Ave.Extensions.Documents.Render.Raster  page model → pixels (beside Render.Pdf): glyph outlines, rectangles, paths, images
                                         ← uses Graphics

 Ave.Extensions.Documents.Typesetting    white-space collapsing, Unicode line breaking (UAX #14), OpenType shaping,
                                         justification
 Ave.Extensions.Documents.Pdf            PDF objects, content operators, file writer, XMP writer, sRGB ICC profile,
                                         PdfProfile (knows nothing about layout)
 Ave.Extensions.Documents.Graphics       paths, affine transforms, exact-area anti-aliased filling, RGBA canvas, images
 Ave.Extensions.Documents.Fonts          TrueType reader (incl. GSUB, GPOS, GDEF, kern, glyph outlines) and subsetter
 Ave.Extensions.Documents.Images         PNG decoder (8-bit grey/RGB/alpha, palette) and encoder; JPEG header reader and
                                         decoder (baseline and progressive)
 Ave.Extensions.Documents.Core           lengths, geometry, colour, value lists, source locations, roles, metadata,
                                         attachments, error codes, the ASCII rules and encoding labels of the WHATWG
                                         standards
```

The HTML front-end stands beside the code front-end: box generation, in `Html`, turns the styled document into the
document model, as the code front-end's translation does, and from there layout and the back-ends are the same. `Html`
also uses DocumentModel and Fonts (to choose the faces of `@font-face` rules). Its three packages:

```
 Ave.Extensions.Documents.Html           HTML front-end: a parsed document and its style sheets to the computed
        │                                style of every element (user-agent sheet, presentational hints, style
        │                                attributes), then box generation to the document model
        ├───────────────────────────────────────┐
        ▼                                       ▼
 Ave.Extensions.Documents.Html.Parsing   Ave.Extensions.Documents.Css
   the HTML Standard's tokenizer and       CSS Syntax 3, selectors, media queries, @supports, the cascade
   tree construction, byte decoding        with layers, nesting and custom properties, the property registry
        │                                       │
        └───────────────────┬───────────────────┘
                            ▼
 Ave.Extensions.Documents.Core
```

`Css` and `Html.Parsing` depend on Core only, and neither knows the other; `Html` joins them.

The third front-end, `Ave.Extensions.Documents.Rdl`, reads report definitions and turns a report and its
data into the document model (see [Report definitions (RDL)](#report-definitions-rdl)). It depends on Core, Fonts,
Images and DocumentModel; its items are laid out by the placed algorithm of `Layout`.

Where the contracts are:

- Layout contract: `Ave.Extensions.Documents.Layout/LayoutAlgorithm.cs` (the layout delegate and its rules, and the
  intrinsic-widths delegate), `ConstraintSpace.cs`, `BreakToken.cs`, `LayoutResult.cs` (with the break appeal),
  `Fragment.cs`, `LayoutEnvironment.cs` (algorithms by id, the current page).
- Tracks algorithm: `Ave.Extensions.Documents.Layout/Tracks/` (`TracksLayout.cs` lists the steps).
- Document model: `Ave.Extensions.Documents.DocumentModel/Node.cs`, `BoxStyle.cs`, `TextStyle.cs`, `LayoutAlgorithmId.cs`.
- Page model: `Ave.Extensions.Documents.PageModel/PageDocument.cs`, `DrawItem.cs` (with structure and artifact markers).
- Conformance: `Ave.Extensions.Documents.Pdf/PdfProfile.cs`, `Ave.Extensions.Documents.Render.Pdf/ConformanceRules.cs`,
  `Ave.Extensions.Documents.Render.Pdf/Tagging/`.
- HTML and CSS: `Ave.Extensions.Documents.Html.Parsing/HtmlParser.cs`, `Ave.Extensions.Documents.Css/CssParser.cs`,
  `Ave.Extensions.Documents.Css/Properties/PropertyRegistry.cs` (every property, its initial value, inheritance and
  what is supported), `Ave.Extensions.Documents.Html/HtmlStyleResolver.cs`.
- RDL: `Ave.Extensions.Documents.Rdl/RdlReport.cs`, `Reading/RdlReader.Elements.cs` (one method per element of the
  subset), `Expressions/RdlExpressionParser.cs`, `RdlErrorCodes.cs`; the evaluation in `Evaluation/RdlEvaluator.cs`
  (scopes, tables, visibility), `RdlOperators.cs` (Visual Basic's operators), `RdlText.cs` and `RdlLanguage.cs` (what
  a value prints); the translation to boxes in `RdlBoxGenerator.cs` and `Boxes/RdlBoxTranslation.cs`, the entry points
  in `Ave.Extensions.Documents/RdlRendering.cs`.
- Error codes: each library defines the codes it raises in its own `*ErrorCodes.cs` (`Core/DocumentErrorCodes.cs` holds
  the root and the input codes every front-end shares). `UnitTests.Extensions.Documents.Architecture/ErrorCodeTests.cs`
  checks that no library raises another library's codes.

The layer namespaces (`Typesetting`, `DocumentModel`, `PageModel`, …) are named so that they never hide the
front-end's functions (`Text`, `Paragraph`, …) or the page model's `Page`, so documents can be written in any
namespace, including one under `Ave.Extensions.Documents`.

## Target framework

Every project of this family targets `net10.0` only, where the other families of this repository also target
`netstandard2.0`. The engine is written for .NET 10 (span-based parsing, frozen collections and other APIs that
netstandard2.0 lacks), so the `-p:UseNs20=true` and `-p:UseNs21=true` test modes of the repository do not apply to it.

## Build, test, run the samples

From the repository root, or in this folder with the family solution:

```shell
cd libs/documents
dotnet build extensions.slnx
dotnet test extensions.slnx
dotnet run --project samples/Ave.Extensions.Documents.Samples -- out/samples
```

`pwsh -NoProfile -File tools/test.ps1` does the same build and test at low priority (nice 10 on Linux and macOS),
with `-Project` and `-Filter` for one project or a subset.

The samples app writes `sample-a-letter.pdf` (two pages), `sample-b-long.pdf` (five pages), `sample-c-sliced.pdf`
(an image and a line taller than a small page, sliced over pages, and an image sliced in a table under its repeated header row) and the timesheet for three
synthetic data sets in Dutch and English (`timesheet-{normal,long,edge}.{nl,en}.pdf`), all as PDF/A-3a + PDF/UA-1,
each with `.model.txt`, `.fragments.txt` and `.page.txt`: the three text serialisations of its intermediate models.
The timesheets embed `timesheet.xml`, also written next to them as `.attachment.timesheet.xml`.
Then the HTML samples: `html-timesheet-{normal,long,edge}.nl` and `html-invoice`, each as the filled `.html`, the
`.pdf` (PDF/A-3a + PDF/UA-1, no attachment) and `.page.txt` (see *The timesheet from HTML*).
`dotnet run --project samples/Ave.Extensions.Documents.Samples -- time long nl-NL 20` measures one timesheet (cold,
then the median of 20 warm renders). The samples app needs culture data for the timesheet's number formats; the
libraries do not.

Tests that need Docker (veraPDF, qpdf and the other reference tools in pinned images) carry the trait
`Category=Reference`. Without Docker, or where Docker runs Windows containers, they are skipped with a message that
says so; `dotnet test --filter Category!=Reference` leaves them out. On Linux and macOS the containers run as the
current user.

The JPEG conformance tests (`JpegConformanceTests`) download the ITU-T T.83 data, which carries a copyright notice and
no licence to redistribute it, and carry the trait `Category=Network`, the repository's trait for tests that reach a
host outside. They fetch it only when they run (not when tests are listed or filtered out), in up to three attempts,
and check it against the SHA-256 pinned in `T83Archive.cs`. They keep the zip for the next run, checked again each
time: in the folder `AVE_EXTENSIONS_TEST_DATA` names, or the temporary folder. The CI workflow keeps that folder
between runs (a GitHub Actions cache keyed on `T83Archive.cs`), so CI downloads the data once for each operating system
and architecture, and asks the site again only when `T83Archive.cs` changes, when the kept copy has been dropped, or on a
pull request's first run while `main` has not kept it yet. When it cannot be fetched they fail on CI (`GITHUB_ACTIONS` or
`CI` is `true`) with a message that says it was the download, and are skipped with the reason elsewhere; a downloaded
file that is not the pinned archive fails them everywhere, and a kept file that does not match is fetched again. When
the site is down, re-run the failed job later: the data does not
change, and once one run has kept it, the site is no longer needed. `dotnet test --filter Category!=Network` leaves
them out.

`pwsh -NoProfile -File tools/verify-samples.ps1` publishes the samples, proves the publish folder contains only IL-only
managed assemblies, runs them, and checks the PDFs with the independent tools listed above, all in Docker; the PNG
renderings go to `out/samples/png`. `tools/reference/chromium/measure.ps1` measures the Chromium reference cases
again (see its README). `tools/generate-test-images.py` makes the image test files with Pillow, an independent
encoder.

Golden files live in `Golden/` folders next to the tests. After a deliberate change, run the tests with
`UPDATE_GOLDEN=1`, review the diff, and commit it. The Unicode property table in
`Ave.Extensions.Documents.Typesetting/Unicode/` is generated from the committed data files in `assets/unicode/`; after
updating them, run the tests with `UPDATE_GENERATED=1`.

## Report definitions (RDL)

`Ave.Extensions.Documents.Rdl` reads report definitions in RDL, schema 2008/01 (the `.rdlc` files), with
`RdlReport.Parse(text)` or `RdlReport.Parse(bytes)`. It takes a fixed subset of RDL. Everything outside the subset is
refused, never ignored: the reader reports every problem of a file together, in file order, each with its line and
column, as one error (or an aggregate of them, at most 10 000 and one `Documents.TooManyDiagnostics` for the rest).
The package reads and checks, holds the types of the data a report is evaluated against, and translates a report and its
data to boxes (`RdlBoxGenerator`); `RdlRendering` in `Ave.Extensions.Documents` renders it (see
[Rendering a report](#rendering-a-report)).

What it reads, with effect:

- the report's body, width, page (size, margins, header and footer), `ConsumeContainerWhitespace`, `Language`,
  embedded PNG images, datasets (fields and filters) and parameters (`String` or `Integer`, with constant defaults or
  `xsi:nil="true"` for a null default);
- the report items `Textbox` (one paragraph of one or more runs), `Rectangle` (items nested to any depth), `Image`
  (an embedded image, `Fit` or `FitProportional`), `Subreport` (with parameters) and `Tablix` (with its
  `DataSetName`), each with its place, size, `ZIndex`, `Visibility/Hidden`, style and `KeepTogether`; a page header or
  footer holds no tablix and no subreport, and a tablix cell holds no tablix, also not in a rectangle;
- a tablix of these shapes: static columns of one level; static rows and at most one row group, which has no group
  expression (detail rows) or one, and may hold static rows of one level; cells with a text box, rectangle or subreport
  and a column span;
- filters with the operator `Equal` and one value;
- styles: borders (`None`, `Solid`, `Default`, colour, width, each side), background colour, colour, font family, size,
  `Normal` or `Italic`, `Normal` or `Bold`, the formats `n2`, `n3`, `n4`, `f2`, `yyyy-MM-dd`, `MMMM yyyy`,
  `MM-dd-yyyy` and `dd/MM/yyyy`, the languages and numeral languages `en-US` and `nl-NL` (as in the report's
  `Language`), the numeral variants 1 and 2, padding, `TextAlign`
  (`Left`, `Right`, `Center`, `General`) and `TextDecoration` `None`. Colours are `#RRGGBB` or a known colour name of
  the RDL specification with a fixed value (`LightGrey` too, which the specification's own examples use); sizes are a
  number of at least 0 with `cm`, `mm`, `in` or `pt`, a font size from 1 pt to 200 pt.

Names are compared exactly, case included, and must be unique: datasets, the fields of one dataset, parameters,
embedded images, report items (all kinds together) and groups.

Skipped by rule, with no effect on the pages: every element and attribute in another namespace than the report
definition's (the designer's `rd:` namespace) anywhere in the file; the whole `DataSources` subtree; `Query` inside a
dataset; `AutoRefresh`, `Author`, `Description`, `DataElementName`, `DataElementOutput`, `DataElementStyle`,
`InteractiveHeight`, `InteractiveWidth`, `Prompt`, `ColumnSpacing`, `Columns` with the value 1, and the value of
`MIMEType` on an `Image` (RDL uses it for a database image only; it is a constant without attributes or children).

Expressions (values whose first character that is not a space is `=`; any other value is a constant, kept as written
with its spaces, and a tab or line break before the `=` is refused) are parsed with Visual Basic's meaning: string and whole-number constants,
`True`, `False`, `Nothing`, `vbNewLine`, `vbCrLf`; `Fields!Name.Value` and `Parameters!Name.Value`; `First` and
`Sum` (with an optional scope), `CountRows`, `CStr`, `IIf`; `Not`, `*`, `/`, `+`, `-`, `&`, `=`, `Or` and brackets, bound
as Visual Basic binds them (arithmetic, then `&`, then `=`, then `Not`, then `Or`). Another function (`Switch`,
`Choose`, `IsNothing` …) or collection is `Documents.Rdl.Unsupported.Function`, another operator (`And`, `AndAlso`,
`OrElse`, `<>`, `<`, `>` …) or literal `Documents.Rdl.Unsupported.Expression`, an `IIf` without exactly three arguments
`Documents.Rdl.Invalid.Expression`, each at its place in the file, also inside an expression of several lines.
White space around the `!` or the `.` of `Fields!Name.Value` and `Parameters!Name.Value` is
`Documents.Rdl.Invalid.Expression`. Where an expression stands limits it further (`Unsupported.Expression`): in a page
header or footer it holds constants and parameters only; a group expression and a filter hold no aggregate; an
aggregate holds no aggregate; a parameter's default is no expression; of a style only `BackgroundColor` may be an
expression (in `Color`, the font, `TextAlign`, `TextDecoration`, the padding and the borders an expression is refused).

After reading, every name is checked: a dataset name, a field of the dataset in scope, a parameter, an aggregate's
scope and an embedded image's name must be declared (`Documents.Rdl.Invalid.Reference`). An aggregate's scope is the
name of a dataset; a tablix or group named as scope is outside the subset. A field is checked against the dataset an
aggregate's scope names (a named scope wins wherever it is written), else the dataset of the tablix that holds it,
else the report's only dataset; with several datasets and none of these, a field or an aggregate without scope is
refused, since outside a tablix it must stand in an aggregate that names its dataset.

The data of a report is an `RdlData`: its datasets (`RdlDataSet`: the column names and the rows, each value an
`RdlValue` of type String, Boolean, Int32, Int64, Decimal, Double, DateTime or null) and the parameters the caller gives
(`RdlParameter`: a name and a text or null). The evaluation follows what Microsoft's ReportViewer prints from the same
definition and data, measured in `tools/reference/reportviewer` ("What the reference prints"): Visual Basic's
late-bound operators (a whole number that leaves its range widens, `/` divides as Double unless a Decimal takes part,
a null and `Nothing` count as a zero of the other operand's type or the empty string, `=` in a value prints `True` or
`False` in every language and decides `Hidden` by the same comparison, `Or` is logical on Booleans and bit by bit on
numbers), `IIf` (its condition and both values evaluated before it takes one, so a value that fails, as a Decimal
divided by zero, fails the `IIf` even when it is not taken; an Int32 or Double divided by zero gives infinity and does
not fail; the value taken keeps its type; the condition takes a Boolean, a number, a null or a string that reads as one
of these), the aggregates over their scopes, groups in the order their keys first appear,
filters, `Hidden`, and the formats of the subset in en-US and nl-NL. Values print by the report's languages with the
engine's own tables, never by the caller's or the machine's culture. Before anything is evaluated the data is checked
against the definition, every problem together: a dataset the report uses that the data lacks, a dataset that names a
column twice, a row with another number of values than columns, a parameter the report does not declare, a declared
one without default that the data lacks, an `Integer` parameter that is no whole number (spaces around its digits are
allowed), a null for a parameter that is not `Nullable`, an empty text for a String parameter that does not
`AllowBlank`. A column the report does not
declare is ignored; a field the report declares and the data lacks is null, with a warning. A value expression that
fails, where ReportViewer prints `#Error` in the box, makes the render fail with `Documents.Rdl.Data.Expression`, naming
the item and the cause (see [Rendering a report](#rendering-a-report)); a `Hidden`, filter or group expression that
fails ends the evaluation with an error.

Where the reference is odd, the engine fails safely instead, in three places: a date minus a date (ReportViewer prints
the time span `00:00:00`) and a `Sum` of Decimals past the Decimal range (ReportViewer prints `#Error` in the box
highest on the page that uses it and the sum of the rows before the overflow in the others) are a failing value, so the
render fails with `Documents.Rdl.Data.Expression`; an `Equal` filter on letters outside ASCII (ReportViewer ignores case
by the language's rules, so `ß` keeps `SS` and `İ` keeps `i`; the engine ignores case letter by letter, as for group
keys) can keep other rows. The case tests list each of these. Some choices have no
reference case yet and are marked "not measured" in the code and the tests (`UnmeasuredChoiceTests`): a date compared
with a string that holds a `T` before the time, a date at midnight or a null joined to a date with `+`, the Single that
a Decimal quotient past the Decimal range gives in further arithmetic, sixteen hexadecimal digits from `&H8` on, a
`Long` constant past its range, a system colour as background from an expression, `Transparent` as another colour than
the background, the parameter checks on a default value, a Double field against an Integer parameter in a filter, a
column's `Hidden`, what a text run beside a failing one does, and `Or` of two nulls and of a string beside a null. The choices the follow-up cases measured are tested
by case (`FollowUpDataCaseTests`).

The codes: `Documents.Rdl.Invalid.Xml`, `.Schema`, `.Value`, `.Reference`, `.Expression` for a file that is not a
correct report definition (other schema versions, 2005, 2010 and 2016, are `.Schema`; a constant whole-number operation
past its type's range, as `=2147483647 + 1`, is `.Expression`, and so is an expression that fails where the report
cannot print without it), `Documents.Rdl.Unsupported.Element`, `.Value`, `.Expression`, `.Function` for correct RDL
outside the subset, and `Documents.Rdl.Data.DataSet`, `.Field`, `.Row`, `.Parameter` for data that does not fit the
report.

### Rendering a report

`RdlRendering` runs the whole RDL path in one call, as `HtmlRendering` does for HTML: the report is evaluated against
the data, translated to boxes (`RdlBoxGenerator`), laid out and drawn. Every entry gives its output with the
diagnostics beside it.

```csharp
using Ave.Extensions.Documents;            // RdlRendering, RdlRenderOptions
using Ave.Extensions.Documents.Fonts;      // FontParser, FontSet
using Ave.Extensions.Documents.Rdl;        // RdlReport, RdlData, RdlDataSet, RdlParameter
using Ave.Extensions.Documents.Render.Pdf; // PdfRenderOptions
using Ave.Extensions.Functional;           // OnSuccessBind

var fonts = new FontSet([.. new[] { "Lato-Regular.ttf", "Lato-Bold.ttf" }.Select(file => FontParser.Parse(File.ReadAllBytes(file)).Value)]);
var data = new RdlData
{
    DataSets = [new RdlDataSet("Lines", ["Kind", "Hours"], [["Design", 6], ["Build", 12]])],
    Parameters = [new RdlParameter("Customer", "Example Ltd")],
};
var pdf = RdlReport.Parse(File.ReadAllText("hours.rdlc"), "hours.rdlc")
    .OnSuccessBind(report => RdlRendering.ToPdf(report, data, new RdlRenderOptions { Fonts = fonts }, new PdfRenderOptions(DateTimeOffset.UtcNow)));
```

A report has no title or author of its own: give them, with the language where the report names none, in
`RdlRenderOptions.Metadata` (`new DocumentMetadata("Hours", "Example Ltd") { Language = "en-GB" }`). They become the
PDF's document information; a language that is not a language tag is refused. With a title and a language a report
without images in its body can be written as PDF/UA (`PdfRenderOptions.Profile`); the front-end gives an image no
alternative text, so the PDF/UA rules refuse a report with an image in its body. An image in the page header or footer
is an artifact and needs none.

Each report item becomes a box at its designed place, laid out by the placed algorithm: an item that grows pushes the
items under it down, by the reference's rules ("How the reference places things" in `tools/reference/reportviewer`).
A textbox is a box with one paragraph of its runs (family, size, weight, style, colour, language), its padding, fill
and border; without `TextAlign` a number or a date is right-aligned and a string left-aligned; a line feed and a
carriage return with line feed start a new line, a lone carriage return is nothing, a tab is one space, and spaces stay
as written; a line ends where the reference ends one (after a space or a hyphen, not after a slash or a comma), and a
word wider than its box is cut between characters where the line is full. A rectangle is a placed box of its own items (`ConsumeContainerWhitespace` decides whether growth first
fills the free space under its lowest child); a table is a grid of its columns with one row per printed row, each cell
the box of its textbox; a list's cell holds its rectangle; an image is an embedded PNG in its box less its padding, at
the largest size with its proportions (`FitProportional`) or stretched to that box (`Fit`). `Hidden` as the constant `true` keeps the item's box without drawing it; `Hidden` by an expression that gives
true takes the item's height away. A `Solid` border is centred on the box's edge and cut where it lies on its
container's edge. The body's fill and border lie on the whole page area.

Every family a text run names, and Arial where it names none, must be in the fonts of the options in the run's weight
and style: a missing one is `Documents.Font.NotFound` at the run, never replaced by another font (there are no system
fonts). A value expression that fails, where ReportViewer prints `#Error`, fails the render: `Documents.Rdl.Data.Expression`,
every failing text run as its own part, with the box's name, its place in the file and the reason; a failing
background colour, image name or subreport parameter fails it too, in its own words (not measured: what ReportViewer
does there). A field the data lacks and a background colour that is no colour are diagnostics (`Documents.Rdl.Data.Field`,
`Documents.Rdl.Invalid.Value`). A report prints on as many pages as its body needs, as ReportViewer breaks it: the body
is laid out as one sheet and page n shows its part from (n − 1) to n page heights, lines move at a page end, items kept
together and pictures start on the next page when they fit there, table rows split through their lines (docs/
architecture.md, "Against ReportViewer"). A page header and footer print at the top and bottom of the page area, each by
its own `PrintOnFirstPage` and `PrintOnLastPage` (on a report of one page the header by the first, the footer by the
second), keep their height on a page that does not print them, and cut what passes their edge; the body, then the footer,
then the header are drawn. A body whose right edge, after its subreports, hidden boxes and the items they move set it,
passes the page less its margins by more than 0.01 mm (up to 0.01 mm the page prints, the overhang cut by the body area,
as ReportViewer prints it; a body written wider whose content ends inside prints too) and a body, header, footer or subreport body background given by an expression are refused together with
`Documents.Rdl.Unsupported.Layout` at their place; a page larger than the document model allows (14 400 pt) is `Documents.Input.Invalid.PageSize` at its size
in the definition. Without `TextAlign` a date and a Decimal are right-aligned as a
number is, a Boolean and a string that holds a number left-aligned (`text-align-general`). Not measured, the engine's
choice: a hidden column keeps its width and draws its cells empty. How far the engine's pages are
from ReportViewer's, case by case, is the table of `RenderingCaseTests` in `UnitTests.Extensions.Documents.Rdl`: of
723 cases 506 print equal, 46 differ by a listed rule, 22 are open, each with its reason (the clip of a picture, a
baseline on the other point of the grid where the drift wobbles, table rows that keep their height), and 149 are
refused, by the reference or by rule. A value that holds a line break is laid out as ReportViewer lays it out: on every
line with a digit each number and each text between numbers is placed on its own on the grid of a thousandth of an
inch, and a space after a number that does not fit starts the next line.

A report built from subreports gives each subreport the report uses in `RdlData.Subreports`: its name (the
`ReportName` of its `Subreport` items), its definition and its datasets. Every instance gets the same datasets and its
own filter on the parameters its item passes picks its rows; the list is one for the whole report, so a subreport inside
a subreport is found there too. A master report that holds the page (size, margins, header, footer) and a content
report as one subreport:

```csharp
var master = RdlReport.Parse(File.ReadAllText("master.rdlc"), "master.rdlc").Value;    // page, header, footer; its
var content = RdlReport.Parse(File.ReadAllText("invoice.rdlc"), "invoice.rdlc").Value; // body holds <Subreport> Invoice
var lines = new RdlDataSet("Lines", ["Invoice", "Text", "Amount"], [["2026-17", "Design", 600m], ["2026-17", "Build", 1200m]]);
var data = new RdlData
{
    Parameters = [new RdlParameter("Invoice", "2026-17")], // the master passes it on: =Parameters!Invoice.Value
    Subreports = [new RdlSubreport("Invoice", content, [lines])],
};
var pdf = RdlRendering.ToPdf(master, data, new RdlRenderOptions { Fonts = fonts }, new PdfRenderOptions(DateTimeOffset.UtcNow));
```

Only the subreport's body prints, at its item's place; its own page, header and footer print nothing, and only the main
report's page counts. The item takes the size of the subreport's body, larger or smaller than designed: what lies under
it moves up or down, what lies right of it moves across by the same rule turned on its side, and a rectangle, a list or a
table column that holds it widens with it. In a table row the row is as high as the instance's body; an instance whose
datasets all have no rows prints nothing and takes no room; a subreport without a `Language` prints in the main
report's. Where ReportViewer prints a message in the item's box, the render fails with `Documents.Rdl.Data.Subreport`:
a name the data does not give or gives twice, a parameter the subreport needs and the item does not pass, one it does
not declare, one it passes twice, a value the parameter does not take, a subreport that holds itself, subreports
nested deeper than 16 levels, more than 100 000 subreport instances or 2 000 000 items evaluated inside them; every problem once, however many instances share it. A failing value inside a subreport is
`Documents.Rdl.Data.Expression` naming the subreport, at its place in the subreport's file.

## Limits a caller may need to set

The engine bounds its work and memory on any input; `docs/architecture.md` lists every limit. Two of them are
settings. A document may have at most 10 000 pages, so that a few bytes of input that ask for a page each cannot make
a render run for minutes. A longer document is refused with `Documents.Layout.TooManyPages`, whose message names the
setting of the call that was used. To render one, raise the limit: `HtmlRenderOptions.MaxPages` for the HTML entries,
`DocumentRenderOptions.MaxPages` for the calls on a document
(`document.ToPdf(fonts, options, new DocumentRenderOptions { MaxPages = 20_000 })`, and the same on `ToPages`, `ToPng`,
`ToPngPages` and `ToImages`), or `LayoutEnvironment.MaxPages` for `DocumentLayout.Run`. A value
below 1 is refused with `Documents.Layout.InvalidOptions`.

The pages that `ToImages` (or `PageRasterizer.Render` on a page document) returns together may have at most
`RasterOptions.MaxTotalPixels` pixels, 2^28 by default (302 A4 pages at 96 pixels per inch are refused, 301 are not);
more are refused with `Documents.Raster.TooManyPixels` before any page is drawn. Raise it
(`new RasterOptions(96) { MaxTotalPixels = 1L << 30 }`), or draw one page at a time with `ToPngPages` or
`PageRasterizer.RenderPageByPage`, which do not apply it: what a caller keeps of their pages is the caller's to bound.

The images of one document decode to at most 2^27 pixels together: each is charged from its header before it is
decoded, and given back when its data does not decode. What the decodes that fail produced is counted apart and kept,
also up to 2^27 pixels per document; after that no image of the document is decoded. The count follows the work: a
PNG's data is inflated in reads of at most 64 KiB and counted after each, and the read in which the data turns out
damaged or its checksum wrong is counted in full, so the failed decodes of a document inflate the rows of less than
2^27 pixels plus one image.

The resolver is asked only for URLs whose scheme is in `HtmlStyleOptions.AllowedResourceSchemes` (default `http` and
`https`; box generation takes the set the document was styled with, also for a copy of the styled document, unless
`HtmlBoxOptions.AllowedResourceSchemes` gives another). A caller that reads the document's
files from disk sets a `file:` `BaseUrl` and adds `file`:
`style with { AllowedResourceSchemes = style.AllowedResourceSchemes.Add("file") }`. A PDF embeds a JPEG file as it
is, so only a PNG counts there; the raster output (`ToPng`, `ToPngPages`, `ToImages`) decodes every image to pixels,
so the same document can render to PDF and be refused as PNG. The refusal names the image and where it is.

## Scope and known limits

In: PDF/A-3b, PDF/A-3a and PDF/UA-1 profiles (tagged PDF, XMP, sRGB output intent, embedded files with their
relationship), blocks (margin, padding, solid borders, background), paragraphs of runs (family, size, weight, italic,
colour, alignment), headings, explicit page breaks, keep rules (`break-inside`/`break-before`/`break-after: avoid`,
resolved by break appeal), CSS margin collapsing (CSS 2.1 §8.3.1) with its border conditions, margin truncation and
box slicing at page breaks (CSS Fragmentation 3 §5.2–§5.4), tables and rows of blocks (CSS 2.1 §17 with CSS Grid
`fr` columns, collapsing borders, repeated header rows, rows broken between lines), header and footer areas with a
different first page, page number and page count (a fixpoint of at most 5 passes), PNG and JPEG images, Unicode line
breaking (UAX #14, Unicode 18.0.0), OpenType shaping for Latin, Greek and Cyrillic, text-align and inter-word
justification, TrueType subsetting, deterministic output. Table layout is checked against Chromium 159 in a pinned
container with font hinting off, within the layout units Chromium snaps
(`UnitTests.Extensions.Documents.Layout/ChromiumReferenceTests.cs`, `tools/reference/chromium/README.md`).

Known limits, each documented next to the code: negative margins (reported as unsupported), `vertical-align: baseline` in cells, column gaps and column styles, the separated
border model in the code front-end (the HTML front-end draws both border models), diagonal border joins, keep rules that would move a break to a cut inside a row of an earlier table, interlaced
PNG, 16-bit PNG and greyscale PNG of 1, 2 or 4 bits, CMYK and arithmetic-coded JPEG, contextual and other OpenType
lookup types (skipped), complex scripts, bidi (text is laid out left to right only, so a character that asks for
right-to-left text, such as a Hebrew or Arabic letter, an Arabic-Indic digit or U+202E RIGHT-TO-LEFT OVERRIDE, is refused
with `Documents.Input.Unsupported.RightToLeft` by both front-ends, and so is a code point Unicode has not assigned, with
`Documents.Input.Unsupported.Unassigned`; the HTML front-end refuses `dir="auto"`, `<bdi>` and an inline element that
`dir` or `unicode-bidi: isolate` isolates, and accepts `dir="ltr"` on a block), hyphenation, CFF fonts; in preview images: no hinting (small text is lighter than in viewers that hint), two rectangles that meet
inside a pixel let some of the page show through (a quarter at half a pixel, as in MuPDF), and an enlarged image shows
its sample squares, as the PDF defines it, where some viewers smooth it. At most font sizes Chromium's text is narrower
than the font's advances, by a share that depends on the size (0.039 % at 10 pt, 0.071 % at 11 pt, more at small
sizes; none at 9, 10.5 and 12 pt), so a line that fits in Chromium by less than that share of its text width can
break one word earlier in the engine, which keeps the font's exact advances (`tools/reference/chromium/README.md`,
"Where Chromium is not exact"). Tagging limits (row headers from HTML only, no Headers/IDs, a Caption only for a table; links to a URI and inside the document, from the code front-end and from HTML's `a href`; a language per element only where it is a well-formed tag) and
the PDF/UA checks a person must make are in `docs/pdf-profiles-and-accessibility.md`. The limits of the RDL front-end
are in [Report definitions (RDL)](#report-definitions-rdl) and in `docs/architecture.md` ("RDL front-end: box
generation"); all limits together are in `docs/architecture.md`.

## Conventions

Functional C#: immutable records, pure static functions, errors as values, exceptions only for programming
errors. Every public member has XML documentation (a missing one fails the build), every algorithm cites the
rule it implements, and warnings are errors (including unused usings). A closed set of cases — the PDF object
types, the draw items, the fragments, the front-end elements — is kept together in one file so the whole union
can be read at once; everything else is one type per file.

## Licence

MIT, see `LICENSE` at the root of the repository. `NOTICE.md` says what the code was written from (the
specifications) and lists the third-party material with its licence: the Unicode Character Database files in
`assets/unicode/` (Unicode License v3; `Ave.Extensions.Documents.Typesetting` carries that licence because its
property table is generated from them), the test fonts Lato and Theano Didot in `assets/fonts/` (SIL Open Font
License 1.1; used by the tests and samples only, the packages ship no fonts), HarfBuzz as WebAssembly for the tests
(MIT), the test-only packages, and the tools the scripts run in containers.
