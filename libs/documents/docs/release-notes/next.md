# Release note: the next preview of the documents family

Against `0.1.0-preview.2`, tagged on 17 November 2026 (the tags `documents-*/0.1.0-preview.2`, commit
`b697e28f`). It holds the 11 packages of that release and five new ones: `Graphics`, `Render.Raster`,
`Html.Parsing`, `Css` and `Html`.

## Breaking changes

A program or library built against `0.1.0-preview.2` must be compiled again against this release: eight public
members changed, and code compiled against the old signature fails at run time with `MissingMethodException` (or, for
the enumeration, passes another value). One change gives no error at all: the constructor of
`Layout.LayoutResult.Placed` kept its signature, so an old binary that leaves out its `Appeal` runs and passes the
number that now means `BreakAppeal.ViolatesAvoid`; build it again against this release, nothing in its source changes.
All of them compile again from source without a change, except the deconstructions and the parameterless constructor,
named below; a call that passes `callerFile` by position compiles but can mean something else now (below).

- `Fluent.Elements.Document(body, page, title, author, language, callerFile, callerLine)` has a new optional
  parameter `description` after `language`. Source that passes arguments by name or only the first five compiles as
  it is. A call that passes `callerFile` by position without `callerLine` compiles too, and is silently wrong: the
  string now lands in `description`, and the compiler fills in `callerFile`. Write it by name instead
  (`callerFile: …, callerLine: …`). The other calls of `Elements` that take `callerFile` kept their parameters. This is
  the call every document built in code starts with, so any library built against `0.1.0-preview.2` that builds a
  document must be compiled again.
- `DocumentModel.BorderSide(Width, Color)` has a third parameter, `Style` (default `BorderStyle.Solid`, as before).
  `new BorderSide(width, color)` compiles as it is; a deconstruction `var (width, color) = side` becomes
  `var (width, color, _) = side`.
- `Layout.PageFragment(PageSize, Root, Header, Footer)` has a fifth parameter, `BodyClip` (default null: not clipped,
  as before). A deconstruction takes a fifth variable.
- `Typesetting.LineSegment(Run, Glyphs)` has a third parameter, `Step` (default 0: the width is the sum of the glyph
  advances, as before). A deconstruction takes a third variable.
- `Core.SemanticRole.TableHeaderCellRole` has no parameterless constructor: it takes the header's scope,
  `new SemanticRole.TableHeaderCellRole(TableHeaderScope.Column)` for what the old one meant. `SemanticRole.TableHeaderCell`
  is that role, and `SemanticRole.TableHeaderCellFor(scope)` gives one for any scope.
- `Layout.BreakAppeal` has two more values, `LastResort` (0) before `ViolatesAvoid` and `ViolatesOrphansWidows` (2)
  between `ViolatesAvoid` and `Perfect`, so the numbers behind the old values moved: `ViolatesAvoid` was 0 and is 1,
  `Perfect` was 1 and is 3. Code that stores or compares the numbers uses the names instead.
- `Layout.LayoutResult.Place(fragment, continuation, appeal)` has a fourth, optional parameter, `bestBreak` (the early
  break a layout algorithm offers; null as before). The `Place` with three parameters is gone, so a program built
  against `0.1.0-preview.2` fails at that call with `MissingMethodException`. Compiled again, the call compiles as it
  is, and one without `appeal` gets `BreakAppeal.Perfect`, as before.
- The constructor of `Layout.LayoutResult.Placed(Fragment, Continuation, Appeal)` kept its signature, and the default
  of `Appeal` is `BreakAppeal.Perfect` as before, but the number behind it moved from 1 to 3. A program built against
  `0.1.0-preview.2` that leaves out `Appeal` runs without an error and passes 1, which now means
  `BreakAppeal.ViolatesAvoid`. Build it again against this release; nothing in its source changes.

No type was removed or moved, and no error code was removed.

## Changes a caller of 0.1.0-preview.2 will see

These change the output or the result of code that is not changed itself.

### Documents built in code

- Paragraphs have orphans and widows of 2, the initial values of CSS: a page break leaves at least two lines of a
  paragraph on each side. `Document(…).Orphans(1).Widows(1)` gives the old breaks back.
- Every line starts with its paragraph's strut, so a line of small text is as high as the paragraph's own line height.
- Text is normalized before it is shaped: decomposed text is shown with composed glyphs.
- A font that sets USE_TYPO_METRICS takes its line height from its OS/2 values (Lato: unchanged; Theano Didot: lower).
- An inline box without a glyph on the line (an empty span) counts for the line height and can make its line taller.
- Lines end as Chromium ends them: the shown hyphen is not kerned with the letter before it, left-aligned text keeps the
  kerning of the last letter with the space (so a line can hold more), and other alignments shape the line end again.
- Runs of one font in a paragraph are shaped as one text, so a kerning pair or ligature across two runs is kept.
- Bottom padding and borders that do not fit below a box's content move to the next page, and the box ends right below
  its content on the page where it breaks; a box or paragraph kept together moves whole where a better break lies
  before it.
- Content after a box that overflows the page is printed on the following pages, or the document is refused with an
  error that names the box.
- A margin after a forced page break takes space on that page only. After a forced break, a table with only its margin
  above it keeps its first row's top line and padding on that page instead of leaving the page blank.
- A table row whose lines fit on the page but whose bottom padding or grid line does not moves to the next page whole.
- A table repeats its header rows on later pages only when they take at most a quarter of the page area, decided once,
  on its first page; a nested table compares its header with a quarter of the page area less the room the outer
  tables' repeated headers take.
- A cell that spans columns spreads its minimum and maximum width over them as Chromium does, instead of widening each
  spanned column by the same amount; this also changes tables with auto columns.
- A cell's content is inset by half of its own grid lines, not half of the widest line at that boundary: in the
  timesheet sample the text of the first and last columns moves 0.25 pt outward.
- A cell that spans rows and is taller than those rows shares the extra height over the rows (on one page) instead of
  adding it all to the last row.
- A paragraph or cell that holds only characters without width (zero width space, joiners, word joiner, soft hyphen,
  left-to-right marks) gets a line of the line height, where it got none. Spaces beside such a character at a line's
  start or end are kept as Chromium keeps them, a soft hyphen shows its hyphen where the line breaks at the spaces after
  it, and justified lines share their space accordingly.
- An empty inline box with a border, padding or margin right after a `LineBreak()` stands on a line of its own, and an
  empty run right after a `LineBreak()` counts for the line after the break.
- `Text("")` (without a counter, an image, a link or a language) is a span group around its empty run: code that walks
  the model sees one more level there, and the ids of later nodes are one higher per empty text. Such a span lies with
  what stands before it, and after a paragraph's last `LineBreak()` on no line.
- In a box whose minimum or maximum height changes its height, the last child's bottom margin no longer adds room
  below the box (the code front-end sets these heights only on images).

### HTML input

- The HTML packages are new in this release; see below.

### PDF output

- Where grid lines of different width or colour meet, each corner is painted by one line, as Chromium paints it; in the
  timesheet sample some grey lines start or stop 0.25 pt earlier.
- A table is painted backgrounds first, then all grid lines, then the cells' content, so content that overlaps a grid
  line is drawn over it.
- Where a page break cuts a cell that spans rows, the next page draws no grid line at the top of the table, in any
  column.
- A link's description (`/Contents`) holds its content in reading order, with the alternative text of each image and
  without characters that have no width; files with such links differ in `/Contents` and so in `/ID`.
- A link to an anchor (`LinkTo`) whose own text has no character with width draws nothing and has no link area, and
  the anchor's name is never written into the file.
- The text of a PDF holds a space where a line ends at a word break: after a space removed or hanging at the line's
  end, or at a forced break, when a later line of the paragraph holds drawn text, the font's space glyph follows the
  line's last glyph (ISO 32000-1 §14.8.2.5). Before, a reader of the structure text joined the last word of a line to
  the first of the next ("doorlopenzonder"). This holds in every PDF profile, so PDFs without tags change too. The
  bytes of every PDF with such a line end change; nothing drawn moves, and the PNG output is the same. Where a document
  drew no space before, its font subset gains the space glyph, with its width and its ToUnicode entry. A plain text
  extractor may give a space at the end of each wrapped line.

### Errors and messages

- Layout answers every document with pages or an error instead of an exception; `Documents.Layout.EngineDefect` is
  kept for a broken internal rule of the engine.
- A table cell under a repeated header row whose padding is taller than the page area is refused with
  `Documents.Layout.DoesNotFit`, and so is, under the default profile, a row that continues from the page before, fills
  the page area with its rest and is followed by another row.
- A breach of the nesting rule of structure and artifact markers is `Documents.Pdf.Write.InvalidPageModel` (it was
  `InvalidStructure`). The page-model check also refuses a page whose numbers, or edges computed from them, lie beyond
  ±3.403 × 10^38.
- A `FontSet` that holds a null font is refused by `Find` with `Documents.Font.NotFound`, naming the position, instead
  of a `NullReferenceException` (also through `ToPdf`); a default array is an empty set.
- Text with characters that ask for right-to-left layout (Hebrew, Arabic, Arabic-Indic digits, U+200F, U+202B, U+202E,
  U+2067 and others) is refused with `Documents.Input.Unsupported.RightToLeft`, and a code point Unicode 18.0.0 has not
  assigned with `Documents.Input.Unsupported.Unassigned`.
- `DocumentLayout.Run` and `LayoutEnvironment.Create` throw `ArgumentNullException` that names the argument, instead of
  a `NullReferenceException`.
- A message that quotes the input writes control, bidirectional and other invisible characters as an escape of their
  code point (`\u{202E}`), and a backslash before `u{` twice; the error's metadata keeps the input as written. Messages
  say what is not supported and what to write instead.
- An error message is at most 4 096 characters, an aggregate error keeps parts while their messages stay within 2^20
  characters, and at most 10 000 diagnostics are kept.

### Limits

- A document model is checked against the bounds of `ModelLimits` before layout; one past them is refused.
- A document of more than 10 000 pages is refused with `Documents.Layout.TooManyPages` (see the page limit below).
- A table has at most 4 096 columns and 2^22 slots (rows times columns), and the tables of one document together at
  most 2^24 slots.
- The images of one document decode to at most 2^27 pixels together; when failed decodes have produced 2^27 pixels, no
  later image of the document is decoded. The PDF output embeds a JPEG as it is, so a document can render to PDF and be
  refused as PNG.
- A table cell cut over many pages costs its pages times its content, more in nested tables: a document that puts all
  its content in one layout table takes about 4.5 times the time of the same content without it (3 000 short paragraphs
  over 94 pages: 3.2 s against 0.7 s; 6.0 s in two nested tables, 12.7 s in four; 4.4 s in one table with a header
  row). See "Bounded work" in `docs/architecture.md`.

## New in this release

- The HTML front-end. `HtmlRendering.ToPdf`, `ToPng`, `ToPngPages`, `ToImages` and `ToPages` take an HTML document and
  its style sheets, lay it out as Chromium 159 prints it and give a PDF, PNG files, pixels or the pages, with every
  parse error and refusal as a diagnostic that carries its line and column. What it draws, refuses and ignores is in
  `docs/html-css-profile.md`. Each step is public on its own: `HtmlParser`, `CssParser`, `HtmlStyleResolver` and
  `HtmlBoxGenerator`. A forced page break on a table row, a row group or a cell, or on the first block of a list item,
  is taken where Chromium takes it, or refused with a message and its place (line and column) where Chromium breaks in
  a way this version does not draw. A list in a table cell whose row a page end cuts is cut as Chromium cuts it, each
  bullet with the first line of its item. An inline element lies on the line of its first content, so where its first
  word wraps the line before it does not take its line height or font size; an element without content lies with what
  stands before it, also where it holds only white space that collapses away, comments or empty elements, and after
  the last `<br>` of a block on no line. In the model, such an element is a span group around its content; it opens no
  structure element and no link area in the tagged PDF.
- In the code front-end: lists (`BulletedList`, `NumberedList`, `ListItem`), links to a URI and inside the document
  (`Link`, `LinkTo`, `.Anchor(…)`), images inside a line (`InlineImage`), a language per paragraph and span
  (`.Language(…)`), line heights, white-space modes, underline, overline and line-through, a table that fills its
  container (`FullWidth()`), a column of preferred width (`Preferred`), the document description, and the layout
  profile's policies as document modifiers (`MonolithicOverflow`, `EmptyRowParts`, `SplitLineHalves` and others; their
  defaults keep the pages of the code front-end). A page break before the first element of a list item moves the item
  with its label to the next page, and a list in a table cell whose row a page end cuts prints, cut as in HTML.
- A cell aligned on the baseline: `VerticalAlign.Baseline`, a new value of the enumeration after `Bottom` (the numbers
  of the other values are unchanged), for `CellElement.VerticalAlign(…)` and `RowElement.VerticalAlign(…)`. The row is
  as tall as its baseline cells would be with their first baselines on one line. In the rows of a table's body the
  content stays at the top, as Chromium prints it; in header and footer rows Chromium lines the first baselines up and
  the engine does not yet. The document model refuses the value on a box that is no table cell
  (`Documents.Input.Invalid.Table`). In HTML, `vertical-align: baseline` and `valign="baseline"` on a cell, a row or a
  row group give this alignment: a row whose baseline cells differ in font size, line height, top padding or border,
  or in what comes first, is taller than the same row aligned at the top (3 pt in a row of a 10.5 pt cell of two lines
  beside a 14 pt cell), and the taller rows can move a page break. A switch over `VerticalAlign` sees one more value.
- `Typesetting.TextLine.EndsAtWordBreak` and `PageModel.GlyphRun.EndsAtWordBreak` (`init`): the line, and the last run
  of drawn text on it, end at a word break before later drawn text of the paragraph; the line breaker sets it, for
  documents built in code and from HTML alike. Record equality of `TextLine` and `GlyphRun` includes the new member, so
  two values that differ only there are not equal. `PageModelText` ends the line of such a run with `word-break`.
- Lay out once, render twice: `DocumentRendering.ToPages` lays a document built in code out into its pages, and
  `ToPdf(pages, options)` and the raster calls take those pages; `ToPdf`, `ToPng`, `ToPngPages`, `ToImages` and
  `ToPages` on a document also take `DocumentRenderOptions`.
- The raster back-end. `ToPng`, `ToPngPages` and `ToImages` draw the pages of either front-end as PNG files or as
  8-bit RGBA pixels, deterministically.
- A limit on the pixels of all pages drawn at once: `ToImages` (and `PageRasterizer.Render` on a page document) returns
  every page's image together, so the pages together may have at most `RasterOptions.MaxTotalPixels` pixels, default
  `RasterOptions.DefaultMaxTotalPixels` = 2^28 (1 GiB at 4 bytes a pixel). A 302-page A4 document at 96 pixels per inch
  is refused, or 31 pages at 300, instead of trying to allocate them. The sum is taken before any page is drawn, after
  each page is checked on its own: a page too large to draw alone is refused with `Documents.Raster.TooLarge`; pages
  that together exceed the limit with `Documents.Raster.TooManyPixels`, and the message says to raise the option or to
  draw one page at a time with `ToPngPages` or `PageRasterizer.RenderPageByPage`. A value below 1 is refused with
  `Documents.Raster.InvalidOptions` by every call, also by those that do not apply it.
- `PageRasterizer.RenderPageByPage(document, options)` draws the pages of a page document one at a time: it checks the
  options and the document once, then hands out a sequence that draws each page when it is asked for, in order, so
  reaching page n draws the pages before it too (for one page, `PageRasterizer.Render(document, pageNumber, options)`).
  One pass over it is one run: each distinct image is decoded once for the run, and the decoded-image budget counts the
  whole document, per pass. The run holds one page's pixels; what the caller keeps of the pages is the caller's, and no
  limit bounds it. Leaving the pass early (disposing the enumerator, as `foreach` does) draws nothing more and lets go
  of the decoded images. An error of a page is the last element.
- `ToPngPages` draws, encodes and lets go of one page at a time through `PageRasterizer.RenderPageByPage`, so it holds
  one page's pixels at a time, with the decoded images and the PNG files made so far. It is not bound by
  `RasterOptions.MaxTotalPixels`. A document over the decoded-image budget is refused by `ToPngPages` as by `ToImages`.
- Drawing the pages of a document one call each (`ToPng`, `PageRasterizer.Render(document, pageNumber, options)`)
  checks the document once per instance, not once per call. Each such call decodes the images of its page anew;
  to draw all pages, use `ToPngPages` or `PageRasterizer.RenderPageByPage`.
- A page limit: at most 10 000 pages by default (`LayoutEnvironment.DefaultMaxPages`), set with
  `DocumentRenderOptions.MaxPages` (the calls on a document built in code), `HtmlRenderOptions.MaxPages` (the HTML
  entries) or `LayoutEnvironment.MaxPages` (`DocumentLayout.Run`).
- The resource options of the HTML front-end: the caller's resolver (`HtmlStyleOptions.Resources`) is handed only URLs
  of a scheme the caller allows (`HtmlStyleOptions.AllowedResourceSchemes`, by default `http` and `https`), and a
  `<base>` element counts only when the caller allows it (`HtmlStyleOptions.AllowBaseElement`; it is refused
  otherwise).
- Error codes: 189 public error-code fields, 108 more than in `0.1.0-preview.2`, counting the fields that stand for a
  group of codes, such as `DocumentErrorCodes.Input._` (`Documents.Input`). New classes for the new packages:
  `CssErrorCodes` (25), `HtmlErrorCodes` (6), `HtmlStyleErrorCodes` (27), `GraphicsErrorCodes` (5), `RasterErrorCodes`
  (7). Added to the classes that were there: `DocumentErrorCodes` 23, `LayoutErrorCodes` 12, `ImageErrorCodes` 2,
  `FontErrorCodes` 1.

### The other new public members, by package

The items above name what a caller uses. Below, every other public type and member that is new against
`0.1.0-preview.2`, grouped by package and by what they are for; the XML documentation of each says the rest.

- Five new packages, every public type in them new: `Html.Parsing` (`HtmlParser`, the document tree and its parse
  errors), `Css` (`CssParser`, the cascade and computed style), `Html` (`HtmlStyleResolver`, `HtmlBoxGenerator` and
  their options), `Graphics` (paths and `PathBuilder`, `Affine`, `Canvas`, `CoverageMask`, `FillRule`, `PixelBox`,
  `RgbaImage`, `GraphicsErrorCodes`) and `Render.Raster` (`PageRasterizer`, `RasterOptions`, `RasterErrorCodes`).
- `Ave.Extensions.Documents`: `HtmlRendering`, `HtmlRenderOptions`, `HtmlRendered<T>`, `DocumentRenderOptions`, and the
  calls of `DocumentRendering` named above.
- `Core`: link targets (`LinkTarget`, `LinkUris`), `ListNumbering`, the text enumerations (`TextDecorationLine`,
  `TextDecorationSkipInk`, `TextWrapMode`, `WhiteSpaceCollapse`), `TableHeaderScope`, the table bounds of `TableSlots`
  (`MaxColumns`, `MaxSlots`, `MaxDocumentSlots`, `SlotsOf`, `DocumentSlots`, `ProblemKind.TooLarge`), the semantic
  roles of captions, links, lists and spans (`SemanticRole.Caption`, `Link`, `List`, `ListItem`, `ListLabel`,
  `ListBody`, `Span`, `TableHeaderCellFor`), the input checks (`RightToLeftCharacters`, `UnassignedCharacters`,
  `InfraAscii`, `EncodingLabels`, `MetadataTexts`, `OptionalFontFeatures`), `DiagnosticLimits`, `TextPosition` and
  `SourceLocation.Column`, `DocumentMetadata.Description`, `ErrorSourceExtensions.WithSource`, new metadata keys and
  language tags, and the error codes counted above.
- `DocumentModel`: the layout profile and its policies (`LayoutProfile`, `StyledDocument.Profile`,
  `MonolithicOverflow`, `EmptyRowParts`, `SplitLineHalves`, `CellsBesideSlices`, `CutRowAlignment`,
  `RepeatedHeaderRows`, `SliceRestEnd`, `TableEndOverflow`, `FontMetricRounding`, `FontSizeRounding`,
  `LengthRounding`, `InlineBoxSnapping`, `MarkerSnapping`, `LineBreakRules`); box styles (new members of `BoxStyle`;
  `BorderStyle`, `BorderRadius`, `CornerRadius`, `BorderSpacing`, `BoxSizing`, `BoxWidth`, `SizeValue`, `AutoMargins`,
  `CaptionSide`, `TableBorderModel`, `TableDisplay.Caption`, `TrackSize.Percent` and `TrackSize.Preferred`); text
  styles (new members of `TextStyle`; `LineHeight`, `TextDecoration`, `InkGapBand`, `InlineBoxStyle`, `InlineGroup`);
  lists and page-margin boxes (`MarkerShape`, `MarkerSymbol`, `MarginBoxPlace`, `LayoutAlgorithmId.ListItem` and
  `MarginBoxes`); links (`LinkTargets`, `LinkDescription`); the page clip (`BodyClip`, `PageStyle.BodyClipInset`,
  `PageArea.StartInMargin`); the model check (`ModelCheck`, `ModelLimits`); `Box.Language`, `ImageNode.Name`,
  `TextRun.Generated` and `VerticalAlign.Baseline`.
- `Fluent`: the calls of the code front-end named above, with their types (`ListElement`, `ListItemElement`,
  `ListBullet`, `LineHeightValue`, `TextDecorationFormat`, `InputLimits`, `Elements.MaxAnchorLength`) and the new
  modifiers of `Document`, `ParagraphElement`, `Span`, `TableElement`, `TextFormat`, `TextModifiers` and
  `BoxModifiers` (orphans and widows).
- `Fonts`: glyph outlines (`TrueTypeFont.Shape`, `GlyphShape`, `GlyphContour`, `ContourSegments`, `OutlinePoint`,
  `OutlineSegment`), line metrics (`FontMetrics.Line`, `LineMetrics`, `LineMetricsSource`) and
  `FontErrorCodes.GlyphOutOfRange`.
- `Images`: `ImageDecoder.Decode` and `DecodeSamples`, `ImageEncoder`, `ImagePixelBudget`, new constants of
  `ImageLimits` (`MaxDocumentPixels`, `MaxFailedDocumentPixels`), and `ImageErrorCodes.InvalidPixels` and `TooMuchWork`.
- `Layout`: early breaks and break tokens (`EarlyBreak`, `FlowEarlyBreak`, `InlineEarlyBreak`, `TracksEarlyBreak`,
  `ImageBreakToken`, new members of `FlowBreakToken`, `InlineBreakToken`, `TracksBreakToken` and `ConstraintSpace`,
  `LayoutResult.Placed.BestBreak` and `KeepsItsBreak`); list items and page-margin boxes (`ListItemLayout`,
  `MarginBoxesLayout`, `MarkerFragment`); slices and line groups (`SliceFragment`, `LineGroupPart`,
  `LineFragment.Baseline` and `Groups`, `BoxFragment.ContinuesBefore` and `ContinuesAfter`); `PageFragment.BodyClip`;
  `LayoutEnvironment.MaxPages` and `Profile`; and the new `LayoutErrorCodes`.
- `PageModel`: filled paths and clips (`FillPath`, `PathContour`, `PathSegment`, `PathLine`, `PathCubic`,
  `PathFillRule`, `ClipStart`, `ClipEnd`), links (`LinkArea`, `Anchor`), `PageModelRules`, `StructureStart.Language`,
  `GlyphRun.EndsAtWordBreak` and `ArtifactKind.SliceContinuation`.
- `Pdf`: the path operators of `ContentOperators` (`MoveTo`, `LineTo`, `CurveTo`, `ClosePath`, `FillEvenOdd`, `Clip`,
  `EndPath`).
- `Typesetting`: line breaking and shaping (`LineBreaking.ChromiumLineBreaking`, `LineBreaking.LineBreakTailoring`,
  `LineShaper`, `LineShapingBudget`, `LineEndShaping`, `ShapingFeatures`, `ShapingSize`,
  `GreedyLineBreaker.BreakLines` and `MaxEarlierBreaksTried`, and `Shaper.Shape`, `ShapeLinePiece`,
  `MissingCharacters` and `NeedsNoGlyph`); white space (`RunWhiteSpace` and the new members of
  `WhiteSpaceCollapsing`); inline boxes (`InlineBoxEdge` and the new members of `ShapedGlyph`); `LineSegment.Step` and
  `RoundedUp`; `TextLine.EndsAtWordBreak`.
