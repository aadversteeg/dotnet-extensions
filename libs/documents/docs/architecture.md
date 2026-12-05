# Architecture of Ave.Extensions.Documents

For a reviewer who has never seen the code. It says what each part is for, where the contracts are, where every
policy and whole algorithm lives, what is known not to work, and how each claim is checked. Paths are relative to the
family folder (`libs/documents`).

## What it is

A document engine in pure managed .NET 10: a document written in C# goes in, a PDF (or preview images) comes out. No native library,
no P/Invoke, no external program at run time; reference tools (veraPDF, qpdf, poppler, MuPDF, HarfBuzz, Chromium)
are used only by tests and scripts. Everything that can fail returns `Result<T, Error>` (Ave.Extensions.Functional /
Ave.Extensions.ErrorPaths) with a path-shaped error code and the author's source file and line; exceptions mean a
bug in the engine or a misuse of its API, or come from the caller's own code (a resource resolver), which the engine
does not catch.

## Layers

Each layer is one project and may use only the layers below it in this list. `UnitTests.Extensions.Documents.Architecture`
checks this on the compiled assemblies, together with "no unsafe code, no P/Invoke, no native assets" and "no
test-only package in a product assembly".

| Project | Role |
| --- | --- |
| `Ave.Extensions.Documents` | composition: `ToPages` joins the front-end and the layout, `ToPdf` and `ToPng`/`ToPngPages`/`ToImages` add a back-end; the one package an application needs |
| `Ave.Extensions.Documents.Fluent` | code front-end: a document as an immutable value; translates it to the document model (cascade + validation); knows nothing about layout or PDF |
| `Ave.Extensions.Documents.Render.Pdf` | page model → PDF: fonts, images, content streams, and the conformance profiles (tagging, XMP, output intent, attachments, refusals) |
| `Ave.Extensions.Documents.Render.Raster` | page model → pixels: glyph outlines, rectangles, filled paths and images drawn with Graphics (beside Render.Pdf, not above it) |
| `Ave.Extensions.Documents.Layout` | layout algorithms, pagination driver, painter (fragments → page model) |
| `Ave.Extensions.Documents.PageModel` | page model: per page a display list plus structure and artifact markers |
| `Ave.Extensions.Documents.DocumentModel` | document model: a styled box tree with computed values |
| `Ave.Extensions.Documents.Typesetting` | white-space collapsing, UAX #14 line breaking, OpenType shaping, justification |
| `Ave.Extensions.Documents.Pdf` | PDF objects and writer, content operators, XMP writer, sRGB ICC profile, `PdfProfile`; knows nothing about layout |
| `Ave.Extensions.Documents.Fonts` | TrueType reader (with GSUB, GPOS, GDEF, kern) and subsetter |
| `Ave.Extensions.Documents.Graphics` | 2D graphics: paths, affine transforms, filling with exact-area anti-aliasing, an 8-bit RGBA canvas with source-over compositing, image drawing with an exact box filter |
| `Ave.Extensions.Documents.Images` | PNG decoder and encoder, JPEG header reader and decoder |
| `Ave.Extensions.Documents.Html` | HTML front-end, first part: the user-agent style sheet, presentational hints, the document's style sheets through a caller's resolver, the cascade to a styled tree with the computed value of every registered property (no layout yet) |
| `Ave.Extensions.Documents.Css` | CSS: Syntax 3 parser, Selectors 4, media and supports conditions, the cascade (origins, layers, nesting, `var()`) and the one property registry with its computed values; knows nothing about HTML |
| `Ave.Extensions.Documents.Html.Parsing` | the HTML Standard's parser (§13.2, scripting off): tokenizer, tree construction, an immutable tree with line and column on every node, parse errors as diagnostics |
| `Ave.Extensions.Documents.Rdl` | RDL front-end, first part: the reader of report definitions (schema 2008/01, `.rdlc`): a fixed subset read into an immutable model with line and column on every node, every expression parsed, every name checked, everything else refused at its place; the data types of the evaluation and, inside the package, the evaluator (definition and data to every text box with its text, tables expanded); the box generation (`RdlBoxGenerator`: an evaluated report to the document model, its items laid out by the `placed` algorithm), subreports (`RdlSubreport`, `RdlData.Subreports`: each instance evaluated with the parameters its item passes and placed by the reference's rules) |
| `Ave.Extensions.Documents.Core` | shared vocabulary: lengths, geometry, colour, `ValueList<T>`, source locations, roles, metadata, attachments, the error-code tree |

The pipeline is four pure functions in a row (`Ave.Extensions.Documents/DocumentRendering.cs`). The composition lives in its
own package so that a front-end depends only on the vocabulary it translates into (Core, Fonts, Images,
DocumentModel), and a second front-end (markup) sits next to the first one instead of on top of it:

```
Document ──DocumentTranslator.ToModel──▶ StyledDocument ──DocumentLayout.Run──▶ PageDocument ──PdfRenderer.Render──▶ bytes
 (front-end value)                       (document model)   (Paginator + PagePainter)  (page model)
                                                                                        └──PageRasterizer.Render──▶ pixels
```

## The two models (and the fragment tree between them)

- **Document model** (`DocumentModel/Node.cs`, `BoxStyle.cs`, `TextStyle.cs`, `StyledDocument.cs`). What the author
  meant, with CSS semantics and only computed values: a tree of `Box` (with a `SemanticRole` and a
  `LayoutAlgorithmId`), `TextRun`/`CounterRun`, `InlineGroup` and `ImageNode`. `InlineGroup` is THE inline grouping:
  a part of an inline box's content (runs, images in the line, other groups) with a role, a link
  (`SemanticRole.Link(LinkTarget, description)`) or a span (`SemanticRole.Span`), its text style and a language
  (held, not yet written). Without a box it is transparent for layout (no margin, padding, border or line height of
  its own); with a box (`InlineGroup.Box`, an `InlineBoxStyle`: left and right margin, padding, border, background) it
  is an inline box that takes room on the line before its first character and after its last and paints its
  background and border (THE INLINE BOX STYLE); such a group may have no role, and then opens no structure element.
  Groups nest, one nesting level per group, a link never inside a link; a link may have a box, lie inside one and hold
  one, and in this version an image inside a group with a box is not inside a link as well. A link's target is a closed set (`Core/LinkTarget.cs`), today only an absolute URI of an
  accepted scheme (`Core/LinkUris.cs`, THE RULE FOR A LINK'S URI). The title, the author and the description keep THE RULE
  FOR A DOCUMENT'S METADATA TEXT (`Core/MetadataTexts.cs`: characters XML 1.0 allows, no control character but tab, line
  feed and carriage return, an author or a description at most 4 096 UTF-16 code units), checked by the front-ends, the
  model check and the page model check. Every node has an id (pre-order) and the source
  location of the call that made it. Roles (`Core/SemanticRole.cs`) are separate from layout: a box laid out as a
  table is not necessarily a table for a screen reader. A list is a box with the list role, which carries its numbering
  (`ListNumbering`, the values of ISO 32000-1 Table 347); each of its children is a list item, a box laid out by the
  list-item algorithm, whose children are an optional label (inline: text runs such as "1. ", or one `MarkerSymbol`, a
  disc, circle or square the layout draws) and then its body, a flow box with the item's content. A front-end computes
  a label's text; layout places the label. Any front-end (code now, markup later) produces this model.
  The document also carries its layout profile (`DocumentModel/LayoutProfile.cs`): the policies its front-end chose
  where layout has a choice (see the policy table below).
- **Fragment tree** (`Layout/Fragment.cs`). The output of layout per page: boxes cut at page breaks, lines, text,
  images, table rules, and slices of content taller than a page, with positions relative to the parent. Internal to
  the layout layer, but serialised for tests.
- **Page model** (`PageModel/DrawItem.cs`, `PageDocument.cs`). What to draw, in absolute page coordinates: glyph runs
  (glyph ids, not text plus a font name), filled rectangles, filled paths (`FillPath`: closed contours of straight
  lines and cubic curves, a fill rule, non-zero or even-odd, and a colour; a ring is two contours under even-odd), images,
  link areas (`LinkArea`: the rectangle a reader clicks, one per line part of a link and one per image in it, which draws
  nothing and stands right inside its link's structure marker, outside every artifact), and markers — `StructureStart`/`StructureEnd`
  (node, role, source location, cell span) for content, `ArtifactStart`/`ArtifactEnd` for decoration and page
  furniture, `ClipStart`/`ClipEnd` (a rectangle) around what is drawn clipped. It does not depend on the document
  model, so other back-ends (raster, SVG) and a future PDF reader can share it. One nesting rule for all three kinds
  of marker, stated once on `DrawItem` and checked once for both back-ends with the other page-model rules
  (`PageModel/PageModelRules.cs`, `MarkerNesting`): the markers of a page nest as one sequence of pairs, every end
  closing the innermost open marker of its own kind; artifacts do not nest and contain no structure markers; a clip
  may open anywhere, at most 27 one inside the other. Content outside
  every structure and artifact marker belongs to nothing (a tagged profile refuses it).

All three have a stable text form (`DocumentModelText`, `FragmentText`, `PageModelText`) used by golden tests.

## The layout contract

`Layout/LayoutAlgorithm.cs` states it: a layout algorithm is a pure function (environment, box, constraint space,
incoming break token) → `LayoutResult` (a fragment plus an outgoing break token and a break appeal, or "no room",
or an error). `ConstraintSpace.cs` is the available space and whether this is the top of a page; `BreakToken.cs`
says where to continue; `LayoutResult.cs` and `BreakAppeal.cs` carry the result and how good the break is.
`LayoutEnvironment.cs` holds the fonts, the algorithms by id, the current page (for page counters) and the document's
layout profile, which the paginator takes from the document (`DocumentLayout.Run` needs nothing else). The
paginator (`Layout/Paginator.cs`) calls the root algorithm once per page with the previous page's token until no token
is left. When the document shows its page count, it repeats the whole document until that count settles (at most 5
passes); otherwise one pass is all.

The six algorithms besides `placed` are public (`placed` is internal in this version and reached by its id), and a caller can hand one any break token: one it built, one changed with `with`, or one
that another box's layout returned. Each algorithm checks the token it is given, and a token it cannot have returned for
the box — another algorithm's kind, a child, line, row or cell the box does not have, a height shown that is negative,
not finite, or the whole height of the sliced image or line or more — is the error `Documents.Layout.InvalidBreakToken`,
never an exception; a token inside a child or a cell is checked by that child's algorithm, and a table's token does not
carry its grid over to another table (`BreakTokenCheckTests`). The token types keep their public constructors: a check is needed in any case, because a
caller can pass one box's token to another box, so closing the constructors would not close the hole. Pagination never
meets the error: it hands each box the token that box's own layout returned.

**The row of page-margin boxes** (`Layout/MarginBoxesLayout.cs`, id `margin-boxes`) lays out the generated boxes of one
page edge side by side, CSS Paged Media 3 §5.3.2: each child carries its place in the row (`BoxStyle.MarginBoxPlace`:
start, center, end), and a box that is not generated is no child. Without a centre box the start and end boxes share the
row by their max-content widths, or by max minus min when those do not fit; with one, the centre box shares the row with
an imaginary box twice as wide as the wider side box, is centred, and each side box gets half of the rest, also when the
other side is empty; a box alone takes the whole row; where all widths are zero, the row is shared by the number of boxes
each stands for (Chromium 159: two empty side boxes half each, an empty centre box beside an empty side box a third). The
row is only the content of a header or footer area with a fixed height, and each box is as tall as that height less its
own margins, its content placed by `vertical-align` (`ModelCheck` refuses a row anywhere else, a child without a place and
two at one place: `Documents.Input.Invalid.MarginBoxes`). Content taller than its box is drawn as Chromium draws it:
the box keeps its height and the body does not move, the content starts at the top of the box's content box under every
vertical alignment and runs on unclipped over the box's border, the body or past the sheet; the header area is painted
before the body, so the body lies over it, as in Chromium (cases `pm-tall-*`). Content wider than its box is refused at
the box (`Documents.Layout.MarginBoxOverflow`), also when not even the min-content widths fit the row, and so is a box
whose own margins, padding and border are taller than the row; Chromium draws wider content unclipped over the
neighbouring box or past the sheet — a known limit, pinned by `MarginBoxesLayoutTests` (at 12 pt "Left" beside a word
wider than the row: Chromium shrinks "Left" to 15.0 pt and draws both words over their boxes; case `pm-overflow`). Checked against the measured edges of Chromium's
rectangles at whole pixels: one edge is not reproduced ("Eeeeeee Eeeeeee" beside "Dd": 306.75 pt in Chromium, 307.13 pt
here, which paints at 307.5); the widths computed in 1/64 px would give Chromium's pixel there, which is not built.

**Items at fixed places** (`Layout/PlacedLayout.cs`, id `placed`) lay out the boxes of a report definition, which do not
flow: each child carries its designed place and size (`BoxStyle.Placement`: left, top, width, height in the box's content
box, a drawing order, whether it grows, how it is hidden) and is laid out by its own algorithm at the width of its place (a
rectangle is a placed child that is itself a placed box). The rules are those the reference measured from ReportViewer's
print (`tools/reference/reportviewer`, README "How the reference places things", checked by its `verify.py`), each tested
with its case's numbers in `PlacedLayoutTests`:
- THE RULE FOR PUSHING: an item is above another when its designed bottom is not below the other's designed top, wherever
  it lies across; an item's top is its designed top plus the lowest new bottom of the items above it less their lowest
  designed bottom; with none above it stays. So an item keeps its gap to a growing item (`layout-push-gap-*`: 0, 3 and
  37 pt all move by 26.552), also in another column (`layout-push-other-column`, `-partial`), not when its top lies above
  the designed bottom (`layout-push-beside`, `-overlap`); it moves with the lowest new bottom (`layout-push-two-above`)
  and keeps its gap only to the lowest bottom (`layout-push-above-fixed`, `-passed`: B at 104.92 on the page; `overlap-push`);
  moves add up along a chain and an item that does not grow and ends lower takes the growth up (`layout-push-chain-pure`,
  `layout-push-chain`). The items are taken by their designed tops, then by their designed lefts, then in the order of
  the model, and an item of no height is above an item that starts at its top only when it comes first so
  (`layout-zero-height`: left of it, or at the same left and before it in the model; one right of it, or after it at the
  same left, is not above it). The items above are kept in a heap by their designed bottoms: O(n log n) in the children.
- A child laid out by flow, inline or image is as high as its height, or as its content where that is higher and the
  child grows, never lower (`layout-push-no-grow`, `layout-empty-values`). A table (a child laid out by tracks) is as high
  as the rows it prints, also lower than designed (`table-repeat-0`: the item under it moves up by 20 pt), and a placed
  child as THE RULE FOR A PLACED CONTAINER gives, also lower. Content higher than a child that does not grow is laid out
  as it comes, and nothing moves for it (`layout-push-no-grow`). LIMIT: that content is drawn below the box, unclipped,
  over what lies there and past the page area if it reaches that far; the cut of such text is not built, and no case
  shows how the reference draws it. `PlacedHiding.KeepsBox` draws
  nothing and keeps its designed box without growth (`layout-hidden-textbox`, `-fixed-constant`, `-grow-constant`);
  `PlacedHiding.NoHeight` draws nothing and is a box of no height at the top it gets, its designed bottom counting in full
  (`layout-hidden-*-expression`, `layout-hidden-fixed-expression`: B at 76.552).
- THE RULE FOR A PLACED CONTAINER, a placed child with children: d is how far the lowest bottom of its children moved;
  `PlacedGrowth.GrowsWithChildren` (the initial value, `ConsumeContainerWhitespace` false) moves its bottom by d;
  `PlacedGrowth.FillsFreeSpace` makes its new bottom the lower of its designed bottom (moved by d when d is negative) and
  the lowest new bottom of its children (`layout-rect-grow`, `-nested`, `-children-push`, `-beside`, `-hidden-child*`,
  `-hidden-last`, their `-consume-false`); never less than 0. A placed box without a placement (a body, or a block in a
  list's cell, `table-list`) is as high as its content needs: its top padding and border, the lowest new bottom of its
  children (0 without any) and its bottom padding and border; it is as wide as the width it is given.
- The children are drawn by `Placement.Order`, then by their designed top, then by their designed left, never in the order
  of the model (`overlap-order`, `overlap-kinds`); a child's centred border right after the child (`border-solid`). Not
  measured, the engine's choice: the designed top and left decide, not the places after pushing; an order of 0 is drawn as
  an item without a `ZIndex` and a negative order before it (the reference tried neither, and refuses a negative `ZIndex`
  in the definition; the model takes any order). The RDL front-end gives each item its place in the reference's drawing
  order as its `Order` (the two sorts, below), so the layout's own order stays the stable one for every other front-end.
- The box never breaks under `PlacedOverflow.Refuse` (the initial value): one taller than its room moves to the next page
  and at the top of a page is `Documents.Layout.DoesNotFit` (`LayoutResult.NothingFits`), under every `MonolithicOverflow`;
  a child holding a forced page break is `Documents.Layout.InvalidContent`. Under `PlacedOverflow.SheetCutIntoPages` a
  placed box without a placement is laid out once as one sheet and shown part by part (THE RULE FOR A SHEET OVER PAGES,
  `Layout/PlacedPages.cs`, the reference's "How the reference breaks pages"): page n shows the part from the (n − 1)th
  page end to the nth, the first page end at the room it has on its first page, every next one a page lower
  (`ConstraintSpace.FragmentainerBlockSize`); it prints on the smallest number of pages whose ends hold its height, its
  background fills each page's part and its centred border is cut by it on every page. The page ends add only these rules
  to the places of one page: an item that crosses one is drawn whole on every page it reaches and the body's clip
  (`BodyClip.BodyArea`) cuts it, a line of text on the page that holds its top; an item kept whole (`BreakInside.Avoid`)
  and an image start at the page end they cross when they are not higher than a page, as they would be without page ends;
  lines move by `PageEndLines`; a table splits its rows through their cells' lines, moves rows only by its keep rules and
  is drawn in one part per page (THE RULE FOR A TABLE OVER PAGE ENDS); what moves or grows pushes by THE RULE FOR PUSHING;
  each page draws a growing item as far as it knows it (`AsFarAsKnown`). The children of a placed box are drawn whole on
  every page that shows them, a child's centred border with it. Bounded work: the sheet is laid out once; each page finds
  the fragments it shows in lists made once per list of children, one entry per child and page it reaches, and each part
  of a table touches only the rows its page shows, so a table of n rows over pages costs time linear in n
  (`ReportViewerPageRuleTests` count the rows and the fragments each page visits; 16,000 rows took 26 s before).

THE RULE FOR A CENTRED BORDER (`Layout/CentredBorders.cs`, `BorderPlacement.CentredCutByContainer`, on a child of a placed
box and on a table cell): the border lies centred on the box's edge and takes no room (the content box is the box less its
padding: `border-solid`, text at 22, 22 in a box at 20, 20 with padding 2); the box is laid out without it, and its
container draws it after the box's content as filled rectangles: the page model has no stroked line, and a line with butt
ends covers exactly that rectangle in both back-ends. A border of one visible side is one line along it from corner to
corner, never cut (`border-solid`, `table-borders`: a bottom border alone; not measured: another side alone, or a side
alone on an edge of the container's box, the engine's choice); four sides of one width and colour none of which lies on
an edge of the container's box are one ring; else each visible side is one line (not measured: two or three sides, or four
of mixed widths or colours, none cut, the engine's choice): a side on an edge of the container's
box (the placed box, for a body as wide as it is and down to the end of its room; for a cell the table) half as wide on the
inner half of its line (0.5 pt, 0.25 pt inside the edge), the other sides centred on the edges, each line reaching an
eighth of its width past an uncut corner (0.125 pt) and stopping at the centre of a cut side's line (`border-rect-edges`,
`-plain`, `border-body-right`, `-full`, `table-borders`, `-plain`: every stroke of these cases is drawn, and no other line).
Only 1 pt lines were measured; the half, quarter and eighth for other widths are the engine's reading. A side lies on an
edge when it is within 0.0015 pt of it, the tolerance of the reference's own check (`verify.py`): a definition gives places
in centimetres or inches with a few decimals. The edge is that of the container's border box, so a container with padding
or a border of its own inside its box never cuts (not measured: report rectangles have neither; the engine's choice).
The body's own border (case `border-body`, its four lines on the printable area) has no path in this algorithm yet: a box
without a placement takes no centred border; drawing it is the front-end's business. A table with such
cells draws its cells in tree order, each cell's background and content together, then the cells' borders, then (as a
placed child) its own border (`table-borders`); every other table keeps THE RULE FOR PAINTING A TABLE. The table without
its cells' borders and the pairing of each cell with its border (by its row and its place in the row, not by its id)
are made once per table, so a
table that breaks over pages costs one pass over its cells and one over each page's cells.

**The seam for later front-ends.** The layout contract (a pure function from box, space and break token to fragment
and token) is what a later front-end — markup, a Typst-like language, a report definition — plugs into. Today the
engine ships seven algorithms (flow, inline, tracks, image, margin-boxes, list-item, placed); the constructor of `LayoutEnvironment`
and its `Algorithms` table are public, so a caller can register another, but they are public for the engine's own
packages and may change in any release; `BreakToken` can only be derived inside the layout assembly, and the parts of a
table are a display type (`TableDisplay`), not algorithms. When a front-end needs an algorithm of its own, these are
the three places to open, with that front-end as their first user.

## Where the policies and whole algorithms are

Where CSS lets the layout choose, or where the engine offers a choice beside what Chromium prints, the choice is a
policy of the document's layout profile (`DocumentModel/LayoutProfile.cs`). The policies are bundled per front-end
family: the profile is a value in the document model, the front-end sets it (the code front-end keeps the defaults
unless the author asks otherwise, a browser-like front-end would set Chromium's values), and layout reads it. The
policies today:

| Policy | Values (default first) | Where | Rule |
| --- | --- | --- | --- |
| monolithic overflow: an image or a line box taller than the page area, at the top of a page | `Refuse` (`Documents.Layout.DoesNotFit`); `Slice` (Chromium: sliced over the pages it needs, at most 100, each slice clipped; every slice of an image is content of its figure, later slices of a line are pagination artifacts) | `Layout/MonolithicSlices.cs`, `ImageLayout.cs`, `InlineLayout.cs`, `PagePainter.cs` | CSS Fragmentation 3 §4.4 ("the UA may also fragment the contents of monolithic elements by slicing the element's graphical representation"); checked against Chromium's print (cases `a4-*`) |
| font metric rounding: a font's ascent, descent and line gap at its size, for `line-height: normal`, the strut and the baseline's place in a line | `Exact`; `WholePixels` (Chromium: each rounded to a whole CSS pixel, half away from zero, the half-leading above floored to a whole pixel); `WindowsThousandthInches` (ReportViewer: usWinAscent and usWinDescent each to the nearest thousandth of an inch, no line gap; the RDL front-end sets it, "Against ReportViewer") | `Layout/LineBoxes.cs` (`InlineExtent`, `CssPixels`) | CSS 2.1 §10.8.1 leaves the metrics to the user agent; Chromium `font_metrics.cc`, `simple_font_data.cc`, `line_utils.cc`; checked against Chromium's print (cases `f-lato-*`, `f-mixed-lato`: every line within 1/64 pixel; the Theano Didot cases and `f-mixed` are measured and wait for the typographic metrics, USE_TYPO_METRICS) |
| font size rounding: the font size text is shaped at (the glyphs' advances, kerning, the place of a mark on its base) | `Exact`; `FlooredToPixelFractions` (Chromium: the size in CSS px floored to 1/100 px for kerning and every other positioning value, and that size truncated to 1/64 px for the glyphs' own advances, in single precision, the advances scaled in 16.16 fixed point as skrifa scales them; nothing rounded per glyph, so a line is narrower by a constant share: 0.098 % at 8 pt, 0.039 % at 10 pt, 0.071 % at 11 pt, none at 9, 10.5 and 12 pt). The font is drawn at its size under both; the back-ends place each glyph where layout put it (in PDF a TJ adjustment, as for kerning) | `Typesetting/ShapingSize.cs`, `Shaper.cs` (`InPoints`), `Layout/InlineLayout.cs` (`ShapingSizeOf`) | Blink `FontDescription::EffectiveFontSize` (`font_description.cc`, precision 100 in `font_cache_key.h`), `HarfBuzzFace::GetScaledFont`; skrifa `Size::fixed_linear_scale` (`instance.rs`); checked against Chromium's print (cases `ta-sizes`, `ta-px`, `ta-right`, `ta-marks`, every word within 0.01 pt; `ta-kerning-scale`: kerning at the floored size; `TextAdvanceTests`, `ShapingSizeTests`). The HTML front-end sets `FlooredToPixelFractions` |
| length rounding: which lengths are put on Chromium's layout unit of 1/64 CSS px | `Exact`; `SixtyFourthPixels` (Chromium: the width of each text item, the part of one run on one line, rounded up to 1/64 px, for placing what follows it, aligning the line and whether the line fits; the glyphs inside keep their advances, an image on the line is not a text item; a line fits while those widths add up to at most one 1/64 px more than the line box, whose width is cut to 1/64 px: THE RULE FOR THE ROOM OF A LINE). `ThousandthInches` (ReportViewer: a line's width and whether it keeps its last word, its start by its alignment, and its start and baseline on the page on the grid of a thousandth of an inch, "Against ReportViewer"). The enum's documentation lists every place that follows each value | `Typesetting/TextLine.cs` (`LineSegment.Width`), `GreedyLineBreaker.cs` (THE RULE FOR THE TEXT ITEM WIDTH, THE RULE FOR THE ROOM OF A LINE: `RoomOf`), `Layout/InlineLayout.cs` (`BreakLines`) | Blink `ShapeResult::SnappedWidth` (`LayoutUnit::FromFloatCeil`) in `LineBreaker::HandleText` (`line_breaker.cc`), `LineBreaker::AvailableWidthToFit` (`AvailableWidth().AddEpsilon()`, `line_breaker.h`); checked against Chromium's print (cases `ta-items`: every word within 0.0005 pt, where unrounded widths put the last word 0.176 pt early; `ta-items-right`; `ta-items-fit`: the last word wraps; `ta-fit-room`: a line one 1/64 px wider than its box stays, one two wider wraps, at 9 to 16 pt, left-aligned and justified; `sk-size`; `TextAdvanceTests`, `TextItemWidthTests`). The HTML front-end sets `SixtyFourthPixels` |
| empty row parts: a cut of a table row where one part shows nothing | `Avoid` (such a cut is a last resort: the row moves whole where it can); `Allow` (Chromium: a row is cut wherever its cells can break) | `Tracks/TableBreaks.cs` (`Cut`, `CutShows`) | CSS leaves where a row breaks to the user agent; checked against Chromium's print (cases `a2-*`, `a3-mirror`) |
| body clip: what a page's body draws past its area (the page area less the header and footer areas) | `None`; `BodyArea` (Chromium: the body is drawn under a clip to its area, the page area's own size from its rounded start, `PageStyle.BodyClipInset`; the header and footer areas are not clipped) | `Layout/Paginator.cs` (the clip), `Layout/PagePainter.cs` (`PaintPage`) | Chromium's print (`tools/reference/chromium`, `visible.py`: one rectangle clip per page; `mf4-line-0`, `b2-split-row`, `pm-tall-over`); ISO 32000-1 §8.5.4 |
| cells beside slices: where the other cells of a table row go on, on a page that goes on with the slices of a piece in one of its cells | `GoOn` (from the top of the page, beside the slice); `Below` (Chromium: below the slice the page shows, so a page wholly covered by a slice shows nothing of them) | `Tracks/TableSegments.cs` (`BelowSlices`, `Measure`, `Slice`) | Chromium's print (cases `a4-image-beside-lines`, `a4-slice2-beside-lines`, `a4-slice-near-end-beside-lines`); CSS Fragmentation 3 §4.4 leaves sliced monolithic content to the user agent |
| text advances: the advances text is measured and drawn with | `Shaped`; `MeasuredKernedDrawnPlain` (ReportViewer: a font with a `kern` table measured without kerning, one without with its GPOS `kern` pairs; every glyph drawn without kerning at its advance in whole thousandths of an em) | `Layout/InlineLayout.cs` (`MeasuredAdvances`), `LineBoxes.cs` (`Drawn`) | ReportViewer's print, `tools/reference/reportviewer` README "Width", "Kerning by font", "Drawing" (case `t1-width-14`); the kerning by font was measured once outside the folder's cases |
| text clip: what a box draws of its lines | `None`; `ContentBox` (ReportViewer: the lines under a clip that is the box's content box; a placed box that does not grow draws only the lines whose top lies inside it) | `Layout/PagePainter.cs` (`WithTextClip`) | ReportViewer's print, `tools/reference/reportviewer` README "Clip", "No `CanGrow`" (cases `t4-box`, `layout-push-no-grow`) |
| growth drift: how high a growing placed box is when its content needs its designed height or more | `None`; `TenThousandthMillimetre` (ReportViewer: its content plus 0.0001 mm, so every item it pushes moves that much more; a box that keeps its designed height adds nothing; the rows of a table on a sheet drawn at their tops as a sum in single-precision millimetres from the table's top, each adding its height and 0.0001 mm when its text needs its designed height or more, the table pushing by the same sum in double precision) | `Layout/PlacedLayout.cs` (`Grown`), `Layout/PlacedPages.cs` (`Table`) | ReportViewer's print, `tools/reference/reportviewer` README "Growing and pushing", the drift (cases `drift-*`, `drift-tall`) |
| placed overflow: a placed body taller than its page | `Refuse` (`Documents.Layout.DoesNotFit`); `SheetCutIntoPages` (ReportViewer: one sheet, page n its part from (n − 1) × H to n × H, items cut and drawn on every page they reach, kept items and images moved to the page end, table rows split, as THE RULE FOR A SHEET OVER PAGES says) | `Layout/PlacedLayout.cs`, `PlacedPages.cs` | ReportViewer's print, `tools/reference/reportviewer` README "How the reference breaks pages" (cases `page-*`) |
| page end lines: a line of a placed box whose bottom passes a page end | `Cut`; `MovedPastHalfThousandthInch` (ReportViewer: a line passing by 0.036 pt or more starts at the page end, the lines after it follow, a growing box grows by the distance) | `Layout/PlacedPages.cs` (`MoveLines`) | ReportViewer's print, README "Text lines move" (cases `page-line-end`, `page-line-end-fine`, `page-tall-text`) |
| page area overflow: the content of a header or footer of fixed height that needs more than that height | `Refuse` (`Documents.Layout.DoesNotFit`); `CutAtAreaEdge` (ReportViewer: placed content laid out by the rules of one page, the area keeps its height and clips what passes it, a line whose top lies below it is not drawn, the body does not move; the area's fill fills it and its centred border is cut by it) | `Layout/PageAreas.cs`, `PlacedLayout.cs` (`InArea`), `PagePainter.cs` (`Area`) | ReportViewer's print, README "Page header and footer" (cases `page-hf-content`, `page-hf-1`) |
| page area paint order: the order of body, header and footer on a page | `HeaderBodyFooter`; `BodyFooterHeader` (ReportViewer) | `Layout/PagePainter.cs` (`PaintPage`) | ReportViewer's print, README "Page header and footer" (`page-hf-1`, `page-hf-3`: `order.txt`, `clips.txt`) |

The whole algorithms and the other rules:

| What | Where | Rule it implements |
| --- | --- | --- |
| cascade and inheritance, user-agent styles | `Fluent/DocumentTranslator.cs`, `Cascade.cs`, `UserAgentStyles.cs` | CSS Cascade 4 §4, §6.1, §7.2; HTML rendering (heading sizes) |
| input validation | `Fluent/InputChecks.cs` | one function per rule, each cites its source |
| block flow, keep rules, break choice | `Layout/FlowLayout.cs`, `BreakAvoidance.cs`, `ForcedBreaks.cs` | CSS 2.1 §9.4.1, CSS Fragmentation 3 §3–§4 |
| line heights and the strut: `normal`, numbers, lengths and percentages; every line starts with its paragraph's strut | `DocumentModel/LineHeight.cs`, `Layout/LineBoxes.cs`, `Fluent/LineHeightValue.cs` (computed values) | CSS 2.1 §10.8, §10.8.1; CSS Inline 3 §5.1, §5.3; checked against Chromium's print |
| a font's line metrics (ascent, descent, line gap for `normal` and the strut): OS/2 typographic when the font sets USE_TYPO_METRICS, otherwise 'hhea' (where 'hhea' has none: typographic, then Windows), as Chromium reads them on Linux; for every front-end, not a policy | `Fonts/FontParser.cs` (`LineMetricsOf`), `FontMetrics.Line` | Skia `SkFontHost_FreeType.cpp`, Fontations `skrifa` `metrics.rs`; checked against Chromium's print (cases `d-typo-*`) |
| orphans and widows: where a paragraph breaks, the best breakpoint inside a complete paragraph; a cut of a table row is as good as the breaks it makes inside its cells | `Layout/InlineLayout.cs` (`BreakWhereFull`, `BestBreakInside`), `Tracks/TableBreaks.cs` (`Cut`) | CSS Fragmentation 3 §3.3, §4.4 rule 3; checked against Chromium's print |
| early breaks: a keep rule that reaches back into an earlier box's content, never into a box that continues from the page before; a box that breaks at its own early break keeps it and reports it as perfect, lowered only by the `break-inside: avoid` of the boxes the break lies inside (a table's row group kept together included, when the break lies between two of its rows), and its parent compares that with its own breakpoints (a tie keeps the break inside): a break against orphans, widows or a keep-with-next stays inside the box, a break inside a box or paragraph kept together loses to a better break before the box | `Layout/EarlyBreak.cs`, `FlowLayout.cs`, `InlineLayout.cs`, `BreakAvoidance.cs` (`Kept`), `Tracks/TablePage.cs`, `LayoutResult.cs` (`KeepsItsBreak`, `KeptAppeal`) | CSS Fragmentation 3 §4.4, §4.5; Chromium `MovePastBreakpoint`, `CalculateBreakAppealInside`, `kNeedsEarlierBreak`; checked against Chromium's print (cases `b-*`, `fr-keep-*`, `kb-*`) |
| bottom padding and border that do not fit below a box's complete content: the box breaks at its best inner breakpoint and keeps it, at the appeal of a kept break (above: a box or paragraph kept together then moves whole where a better break lies before it, cases `kb-n*`); without one it breaks before its bottom padding and border, which start the next page (a last resort, so a box lower on the page moves whole); that box ends right below its content, and so does every box around it whose page ends only because of that break, where a box whose page ends at any other break fills the page (cases `fr-pad-ancestor-*`, `fr-pad-then-sibling`, `fr-header-pad-*-36`); not in table cells | `Layout/SlicedBox.cs`, `FlowLayout.cs` | CSS Fragmentation 3 §4.1, §5.4; Chromium `FinishFragmentation`; checked against Chromium's print in block flow (cases `fr-pad-*`, `fr-border-*`, `a3-pad-*`) |
| where a page starts: a box that does not fit below margins, empty boxes or padding moves on; only content that starts the page is refused; the last-resort break | `Layout/ConstraintSpace.cs` (`IsAtPageStart`), `FlowLayout.cs`, `SlicedBox.cs`, `BreakAppeal.cs` (`LastResort`) | CSS Fragmentation 3 §4.1, §4.4, §5.2; checked against Chromium's print |
| margin collapsing | `Layout/MarginCollapsing.cs` | CSS 2.1 §8.3.1 |
| box slicing at page breaks | `Layout/SlicedBox.cs` | CSS Fragmentation 3 §5.2–§5.4 |
| inline layout, line boxes | `Layout/InlineLayout.cs`, `LineBoxes.cs` | CSS 2.1 §9.4.2, §10.8 |
| tables and rows of blocks | `Layout/Tracks/` (`TracksLayout.cs` lists the steps) | CSS 2.1 §17 (fixed and auto layout, collapsing borders, separated borders on one page), CSS Grid `fr` §7.2.4 / §11.7.1, CSS Fragmentation for row breaks |
| images | `Layout/ImageLayout.cs` | CSS 2.1 §10.3.2 (with a stated deviation for width + height) |
| list items (outside markers): the body laid out as block flow, the label outside the item's content box on the baseline of the body's first line (found down the first children, past empty boxes; an image, a table or no line first: a line of the label's own at the item's top, which an empty item grows to), only with the fragment of the first line. A bullet is w × w px with A the font's ascent in px as the profile's font metric rounding gives it, o = ⌊2A/3⌋, w = ⌊(o + 1)/2⌋, its left edge o + 7 px left of the content edge, its top ⌊3(A − o)/2⌋ − A px from the baseline; a disc is a filled circle of four cubics, a circle a ring one pixel wide under even-odd, a square a filled rectangle; under `MarkerSnapping.WholePixels` the bullet's box is then put on the nearest whole pixel of the page once the page is known (`InlineBoxPixels`), as Chromium prints a list that starts between pixels. A text label is right-aligned so its advance (the space after the number included) ends on the content edge, its width on 1/64 px under `LengthRounding.SixtyFourthPixels`. A label left of the sheet is refused (`Documents.Layout.MarkerOutsideSheet`, `ListMarkers`); one wholly outside a clipped body's area is not drawn (`PagePainter`). LIMIT: an item whose first fragment has no line and breaks gets its label at that fragment's top | `Layout/ListItemLayout.cs` (THE RULE FOR THE LABEL), `ListMarkers.cs`, `InlineBoxPixels.cs`, `PagePainter.cs` (`Bullet`), `DocumentModel/ModelCheck.cs` (`List`), `Fluent/ListTranslator.cs`, `Html/Boxes/HtmlBoxGenerator.Lists.cs` | CSS Lists 3 §3, §3.1; CSS Counter Styles 3 §6.1 (`disc`, `circle`, `square`); ISO 32000-1 §14.8.4.3.3; checked against Chromium's print (cases `li-symbol-sizes`, `li-ol-12`, `li-ol-nested`, `li-ul-levels`, `li-first-line`, `li-page-break`, `li-marker-clip`, `li-marker-sheet`, `li-after-table`, `li-after-block`, `li-after-edge`, `li-after-page`; `ListLayoutTests`) |
| items at fixed places that push each other down (THE RULE FOR PUSHING, THE RULE FOR A PLACED CONTAINER) and borders centred on the edge, cut by the container (THE RULE FOR A CENTRED BORDER) | `Layout/PlacedLayout.cs`, `Layout/CentredBorders.cs`, `Tracks/TracksLayout.cs` (cells), `PagePainter.cs` (`Inside`), `DocumentModel/ModelCheck.cs` (`Placed`, `Unplaced`, `CentredBorder`) | the reference's measured ReportViewer prints (`tools/reference/reportviewer`, README "How the reference places things"); checked by `PlacedLayoutTests` (every sentence with its case's numbers; the strokes of seven border cases read from `measured/`) |
| page templates (every page, the first, the last of a longer document, the page of a document of one page), page counters | `Layout/PageAreas.cs`, `Paginator.cs`, `PageContext.cs`; `DocumentModel/PageStyle.cs` (`TemplateFor`), `ModelCheck.cs` (`LastOrOnlyPage`) | CSS Paged Media 3 §4.2.2, §5, §6.1; the last-page and only-page templates as RDL's `PrintOnLastPage` and a report of one page need them |
| links: an inline group with the link role is read through by inline layout (`Leaves`, an explicit stack); each line records its groups' parts as ranges of its children with their area (`LineFragment.Groups`, `LineGroupPart`); the painter opens the group's structure marker around each part and puts the link's areas first inside it; inside an artifact a link is only drawn. A link's area runs from the start of its first piece on the line to the end of its last (a space removed at the line end is outside it) and from its own font's ascent above its own baseline to its descent below, whatever the runs inside it (a link on or inside a raised or lowered element has the element's baseline shift, as its text has: case `va-link`, a footnote mark `<sup><a href>`), and over the border box of every inline box inside it on the line (one area per line part, where Chromium writes one before the box, one for it and one after it: a listed difference); a link with a box of its own has that box's border box on the line as its area; under the body's clip an area is the part the clip shows (Chromium's rectangle of a box above the page area starts at its top); the edges are exact (not printed, so not rounded to Chromium's pixels). The PDF writes one link annotation per area (`/Rect`, `/F 4`, `/Border [0 0 0]`, `/Contents` the description, `/A` a URI action, no appearance stream, which veraPDF rule 6.3.3-1 exempts a link from), listed in the page's `/Annots`; tagged, a `Link` element holds the link's content and an object reference (OBJR) to each annotation, and each annotation's `/StructParent` key, after the pages' keys, names that element in the parent tree. The raster back-end draws nothing for an area. A link inside the document (`LinkTarget.Node`) leads to a box or an inline group of the body outside every artifact (THE RULE FOR A LINK INSIDE THE DOCUMENT, `ModelCheck`); the painter writes one `Anchor` for each such node at its first fragment (a box's border box, a group's first line part: THE RULE FOR A LINK TARGET'S PLACE), the page-model rules check one anchor per node and one for every link to a node, and the PDF writes the annotation's `/Dest [page /XYZ null top null]`, the anchor's page and top, left and zoom unchanged (THE RULE FOR A LINK'S DESTINATION); veraPDF has no rule on destinations | `DocumentModel/Node.cs` (`InlineGroup`), `ModelCheck.cs` (`Targets`), `LinkDescription.cs`, `Core/LinkTarget.cs`, `LinkUris.cs`, `Layout/InlineLayout.cs` (`Leaves`), `LineBoxes.cs` (THE RULE FOR A LINK'S AREA), `PagePainter.cs` (`Line`), `PageModel/DrawItem.cs` (`LinkArea`), `Render.Pdf/LinkAnnotations.cs`, `Tagging/StructureTree.cs`, `StructureObjects.cs` | ISO 32000-1 §12.5.2 (Table 164), §12.5.3 (Table 165), §12.5.6.5 (Table 173), §12.6.4.7, §14.7.4.3 (Table 325), §14.7.4.4, §14.8.4.4.2; ISO 19005-3 §6.3 (veraPDF rules 6.3.2-1, 6.3.2-2, 6.3.3-1), §6.5.1; ISO 14289-1 §7.18.1, §7.18.3, §7.18.5 (veraPDF rules 7.18.1-2, 7.18.3-1, 7.18.5-1, 7.18.5-2); Chromium 159's print (one rectangle per line part, from the link's own font); checked by `LinkAreaTests`, `LinkOutputTests` (read back with PdfPig, veraPDF PDF/A-3a and PDF/UA-1) |
| what is content and what is an artifact (a repeated header row and every slice of a line of text after the first are pagination artifacts; every slice of an image is content of its figure) | `Layout/PagePainter.cs` | ISO 32000-1 §14.8.2.2 |
| clips in PDF: `q x y w h re W n` … `Q` between marked-content sequences, never across one | `Render.Pdf/PageContentStream.cs` (`Clips`) | ISO 32000-1 §8.4.2, §8.5.4 |
| line breaking: UAX #14 as published for documents built in code (`LineBreakRules.Standard`, the default); for the HTML front-end the same with Chromium's departures (`LineBreakRules.Chromium`): U+00B7 and U+0387 read as a letter, class AI as AL; after a space always a break (unless a space or a mandatory break follows); between two printable ASCII characters other than the space a measured table of 94 by 94 pairs, the same between letters and between digits (no break after a slash before a letter or a digit, after `!` or `|` between letters; a break after a hyphen before a letter also after a space or an image); a hyphen-minus before an ASCII digit breaks only after an ASCII letter or digit (a minus sign stays with its number); the six signs of class PR or PO in U+0080 to U+00FF break across ASCII punctuation of a number (LB25 does not hold them; the other signs keep it), and every sign of class PR or PO up to U+00FF breaks before `¡` and `¿`; BA before GL breaks; a soft hyphen breaks before a letter or a digit also after GL or ZW; U+2012 and U+2013 after SP, GL, ZW or the start keep the letter after them. The layer adjusts the standard's opportunities (`UnicodeLineBreaking.Find`, unchanged) between two code points with a look-behind of one more; work is one pass more over the text. For the RDL front-end ReportViewer's own table (`LineBreakRules.ReportViewer`), not the standard: a break after a space (the last of several), after `! - ? \| }`, the en and em dash, the soft hyphen, the zero-width space and the tab, before `( [ {`, before `$ % + \` after a character that is not a digit, never before a space, nowhere else (not after a slash, a comma or a no-break space); a line feed ends a line, a lone carriage return nothing; a soft hyphen drawn as a hyphen wherever it stands (THE RULE FOR A SOFT HYPHEN SHOWN EVERYWHERE); characters outside the measured set are no place to end a line (not measured); one pass over the text | `Typesetting/LineBreaking/UnicodeLineBreaking.cs`, `ChromiumLineBreaking.cs` (each rule with its rows), `ReportViewerLineBreaking.cs` (each row with its cases), `ChromiumLineBreaking.AsciiPairs.g.cs` (generated from the matrix), `BreakableSegments.cs`, `GreedyLineBreaker.cs`, `Layout/InlineLayout.cs` (`BreakLines`), `DocumentModel/LayoutProfile.cs` (`LineBreakRules`) | UAX #14 rev. 57 (LineBreakTest.txt); checked against Chromium's print (the matrix of `tools/reference/chromium/line-breaks.py`, 34,223 rows, `ChromiumLineBreakingTests`; its running text, 1,646 strings in 6,362 blocks, `ChromiumRunningTextTests`; cases `lb-*`, `ii-hyphen`); ReportViewer's table against the reference's print (cases `breaks-*`, `t2-breaks`, `ReportViewerLineBreakingTests`) |
| a word wider than its line (`overflow-wrap`, CSS Text 3 §5.5, `TextStyle.OverflowWrap`, inherited, initial `Normal`): under `Anywhere`, in text that wraps, a line whose first word fits no line is cut between two glyph clusters after the most that fit, shaped as the line shows them, and after one cluster when none fits; a place where the line may end inside the word comes first, and a word that does not fit after other words moves to the next line first; the character before the cut decides; a cut may lie before a space, so a character alone wider than the line keeps its line and its space starts the next, never after ASCII white space; a no-break space or other white space outside ASCII is cut beside like any other character (not measured) (THE RULE FOR A CUT WORD); the min-content width is then the widest cluster, as CSS says for `anywhere`; the RDL front-end sets it on every run, the HTML front-end does not use it yet. Work: per line one pass over its glyphs up to the first place that no longer fits, the word's width checked before it is shaped as a line, so a word cut into many lines costs work in proportion to its length | `Typesetting/GreedyLineBreaker.cs` (`Cut`, `CutBefore`, `CutIfOverflowing`), `RunWhiteSpace.cs` (`OverflowWrap`), `Layout/InlineLayout.cs` (`WhiteSpaceOf`) | CSS Text 3 §5.5; checked against ReportViewer's print (cases `breaks-letters`, `breaks-digits`, `breaks-long-words`, `breaks-soft-hyphen-widths`, `t2-digits-8`, `data-group-key-*`; `CutWordBreakTests`, `ReportViewerLineEndTests`) |
| text that does not wrap (`text-wrap-mode: nowrap`, CSS Text 4 §5.1): no soft wrap opportunity is taken after a character of such a run, so its minimum width is its whole line, except, with Chromium's rules (`LineBreakRules.Chromium`, the HTML profile), where elements end after that character and none starts before the next one, which wraps: there the line may break, unless the character is a space (THE RULE FOR THE END OF A NOWRAP ELEMENT, case `ws-nowrap-span-end`); a forced break still breaks; an image or an inline-block in a line breaks by the mode of the element it lies in, carried by its box's own text style (`BoxStyle.Text`; an inline-block's is its own with that element's wrap mode, so its own `white-space` wraps its inside only: THE RULE FOR AN ATOMIC INLINE IN A NOWRAP ELEMENT, case `ws-nowrap-atomic`), else by its paragraph's; a line wider than its box overflows it start-aligned (nothing is scaled) | `Typesetting/LineBreaking/BreakableSegments.cs` (`Split`, THE RULE FOR NOWRAP), `Layout/InlineLayout.cs` (`WhiteSpaceOf`), `Html/Boxes/HtmlBoxGenerator.InlineBlocks.cs` (`WrapsAsItsParent`) | CSS Text 4 §5.1; CSS Text 3 §5.5, §6.1; Blink `LineBreaker::ShouldAutoWrap`, `HandleOpenTag`, `HandleCloseTag`; checked against Chromium's print (cases `ws-nowrap`, `ws-pre`, `ws-border`, `ws-overflow`, `ws-image`, `ws-image-border`, `ws-soft` (its lines as Chromium's; listed because the PDF's text drops the zero width space and has no hyphen character at a shown soft hyphen), `ws-nowrap-span-end`, `ws-nowrap-atomic`, `WhiteSpaceTests`) |
| white space per run (`white-space-collapse`, CSS Text 4): collapsed, preserved (`preserve`, `break-spaces`), or only its line feeds preserved, in one pass over the paragraph; a preserved line feed becomes the forced break U+2028; a preserved space does not collapse with a collapsible space beside it. At a line's ends a collapsible space is removed; a preserved space stays at the start and hangs at the end: not measured for fit, of no width at a soft wrap, and keeping the room that is left before a forced break and at the paragraph's end; inside a justified line every preserved space widens. Under `break-spaces` a space never hangs: it takes its room at a line's end, a line may break after every space (also between two), and a space that ends a justified line gets no share. A paragraph of preserved spaces, or of a preserved line feed, has a line | `Typesetting/WhiteSpaceCollapsing.cs`, `GreedyLineBreaker.cs` (`Hang`), `LineBreaking/BreakableSegments.cs` (`LineEndRules`), `LineJustification.cs`, `Layout/InlineLayout.cs` (`HasLineBoxes`) | CSS Text 3 §4.1.1, §4.1.2, §4.1.3, §8.2 (conditional hanging); CSS Text 4 §4.1 (`white-space-collapse`); Blink `InlineItemsBuilder::AppendPreserveWhitespace`, `AppendPreserveNewline`, `LineInfo::ComputeTrailingSpaceWidth`; checked against Chromium's print (cases `ws-*`, `WhiteSpaceTests`) |
| shaping | `Typesetting/Shaper.cs`, `Shaping/` | OpenType GSUB/GPOS/GDEF, legacy kern |
| Unicode normalization before shaping: decompose, reorder marks, recompose, as far as the font allows | `Typesetting/Unicode/Normalization.cs`, data `UnicodeNormalizationData.g.cs` | UAX #15; HarfBuzz's normalizer (hb-ot-shape-normalize.cc) |
| shaping at a break and where a line ends: Where a line ends and how wide it is follows Chromium 159 (Blink `ShapingLineBreaker::ShapeLine`, `LineBreaker`): the paragraph is shaped once and a line keeps the paragraph's glyphs; the start of a wrapped line and the end of a line are shaped again on their own from and to the nearest place that is safe to break, when that end is not safe (the shaper sets HarfBuzz's `HB_GLYPH_FLAG_UNSAFE_TO_BREAK` as HarfBuzz does: a pair whose values are all zero marks nothing, a lookup marks the clusters after its first glyph's own). The hyphen shown at a soft hyphen is shaped alone and never kerned with the letter before it. At a line end at a collapsible space, left-aligned text keeps the paragraph's glyphs (the last letter keeps its kerning with the space, and the line is measured with it); right-aligned, centred and justified text, and a line whose space at the end lies in a run with a text decoration, shape the end again before the space (case `dl-end`: with the space outside the underlined element the kerning stays). Before a forced break and at the paragraph's end the end is shaped again in every alignment, as measured in Chromium 159's print, which is the reference for where lines end and wins over the reading of its source (that reading says start-aligned text keeps the end): `xx AV <br>To AV` fits "xx AV" on one line only from 252 px in all four alignments, and the right-aligned line shows the unkerned 5,037 units; `xx AV To AV ` at 254 px is `xx AV | To | AV` in all four. When a line, shaped as it is, does not fit (THE RULE FOR THE ROOM OF A LINE), the break opportunity before it is taken. LIMIT: on a justified line whose last word ends in a letter that forms a kerning pair with the space after it, so that the end is shaped again before that space ("r", "V", "T" and any other such letter; justified lines whose last letter has no pair with the space, and every left-aligned line, are equal), Chromium keeps or wraps the last word within that one 1/64 px of room by font size in a way the engine does not follow (measured on "over" and "door" at 9 to 16 pt: Chromium keeps the word only while the line is no wider than the box for "over" at 9, 10, 10.5, 11 and 16 pt and "door" at 10.5, 11 and 13 pt, and while it is at most one 1/64 px wider at the other sizes; on "fair" and "WAV" at 10.5 pt and "AT" at 13 pt Chromium wraps the word even on a box up to 0.006 pt wider than the line's width at the paragraph's end; the engine allows the 1/64 px at every size, so it keeps the word on a box up to one 1/64 px narrower than Chromium does; listed: `HtmlListedDifferenceTests.A_justified_line_whose_last_word_is_shaped_again_keeps_or_moves_that_word_within_one_sixty_fourth_pixel_unlike_Chromium`, cases `ta-fit-room-shaped`, `ta-fit-room-kerned`). So a line can differ from shaping its text alone: a ligature cut by a break is shaped as its half alone, as measured: `ff` + U+200B + `fi` ends `f f` (1,402 units in Chromium's print), not the ff ligature HarfBuzz gives "ff" alone; each piece shaped again equals HarfBuzz for that piece. | `Typesetting/GreedyLineBreaker.cs`, `ShapedGlyph.UnsafeToBreak`, `Shaper.ShapeLinePiece`, `LineShapingBudget`, `Layout/InlineLayout.cs` (`LineEndAtSpace`) | Blink `ShapingLineBreaker::ShapeLine`, `LineBreaker`; HarfBuzz's unsafe-to-break flag (hb-buffer.h); checked against Chromium's print (`ChromiumLineEndTests`) |
| an image in a line of text (an atomic inline, CSS Display 3 Appendix A): a box laid out by the image algorithm among the runs of an inline box. It is the object replacement character U+FFFC in the paragraph's text: white-space collapsing keeps a space on each side of it, it ends the shaping group before it, and it is one glyph of its margin box's width that is never shaped. A line may break before and after it whatever is beside it, also beside a no-break space or a joiner, between letters and before closing punctuation (Chromium's rule, which UAX #14 alone does not give for U+FFFC; beside GL, WJ and ZWJ other than U+00A0 a deliberate deviation from CSS Text 3 §5.5, under "Deliberate deviations from CSS"). Its margin box sits with its bottom edge on the baseline and makes the line taller when it reaches above the strut; it is no expansion opportunity of a justified line; its outer min-content and max-content widths count in the paragraph's intrinsic widths. It is laid out at its shrink-to-fit width, so an image wider than the line overflows it (unlike a block image, which is scaled down to the available width). Only the image algorithm is accepted there, and only with the initial page break properties (`Documents.Input.Unsupported.AtomicInline`) | `Layout/InlineLayout.cs` (`ShapeRuns`, `LaidOut`, `Measured`), `Layout/LineBoxes.cs` (`Build`, `AtomicInline`), `Typesetting/LineBreaking/BreakableSegments.cs` (`WithAtomicInlines`), `DocumentModel/ModelCheck.cs` (`AtomicInlines`), `Fluent/Elements.cs` (`InlineImage`) | CSS 2.1 §10.8 (the margin box), §10.8.1 (`vertical-align: baseline`), §10.3.9; CSS Text 3 §5.5; CSS Display 3 Appendix A (atomic inline); Blink `InlineItemsBuilder::AppendAtomicInline`, `LineBreaker::CanBreakAfterAtomicInline`, `LineBreaker::CanBreakAfter`, `LogicalBoxFragment::BaselineMetrics`; checked against Chromium's print (cases `ii-*`, `InlineImageTests`) |
| an inline box (CSS 2.1 §8, §10.8; THE INLINE BOX STYLE, THE RULE FOR AN INLINE BOX'S EDGES IN A LINE, THE RULE FOR PAINTING AN INLINE BOX): an inline group with a box (`InlineGroup.Box`). Its start edge (left margin, border and padding) and end edge are items of the line without text: the start edge stays with the group's first character and the end edge with its last, an edge is no break opportunity, no space, no expansion opportunity of a justified line, white-space collapsing does not see it, and an edge that takes room ends the shaping of the text before it (no kerning pair across it; one of a background alone keeps the pair). Vertically the box is its font's content area (ascent and descent of the group's own font) with its padding and border outside it; it does not make the line taller. Its background and then its border are painted where its part of the line opens, after the line's content before it, as a layout artifact. Under `InlineBoxSnapping.WholePixels` (the HTML profile) each painted edge lies on the nearest whole pixel of the page and the text inside is drawn from the box's top rounded to a whole pixel of the page, after pagination, where each line's place on its page is known (THE RULE FOR AN INLINE BOX ON WHOLE PIXELS). An empty box alone in a paragraph without text makes a line of the paragraph's line height when an edge takes room (CSS 2.1 §9.4.2), none with a background alone; after a forced break the same (THE RULE FOR AN EMPTY INLINE BOX, `LineEndRules.TakesRoom`): an empty box there lies on the line after the break, and with an edge that takes room it makes that line where nothing else would, also at the end of a block, a table cell or a list item (case `ib-empty-after-break`); one with only a vertical padding or border is refused. LIMIT: an empty box whose inline padding, border or margin is below 1/64 px makes no line after a forced break: the HTML front-end puts the length on 1/64 px, where it is 0, while Chromium decides by the computed value and makes one (listed: `HtmlListedDifferenceTests.An_empty_inline_box_whose_inline_padding_is_below_one_sixty_fourth_pixel_makes_no_line_after_a_forced_break_where_Chromium_makes_one`, case `ib-empty-tiny-padding`). An inline element's start lies on the line of its first content and its end on the line of its last, as Chromium breaks a line after an element's end but never after its start (THE RULE FOR AN ELEMENT'S START AT A BREAK, `LineBoxes.EmptyRunsByLine`, and for the edges THE RULE FOR AN INLINE BOX'S EDGES IN A LINE): the line height and font of an element whose first word goes to the next line, after a soft wrap or a forced break, count on that line only (`aaaa <span style="line-height: 30pt">bbb</span>` wrapped before "bbb" keeps its first line 15 pt high), and one whose first character is a space that ends the line before counts on both; a box that starts a line takes its start edge's room once, also on a justified line, and a box whose content ends in a forced break keeps its end edge on that line (not yet where collapsible white space follows the break inside the box: Known limits); an element without content lies with what stands before it in its parent, and where it stands first in its parent, where its parent starts; after a forced break on the line after it, and after the last forced break of a block on none (cases `ib-start-at-break`, `ib-start-after-break`: with a line height, font size, padding, border or background of its own, nested, before another element, first in another, in a table cell and a list item, left-aligned, right-aligned and justified). An element that holds only white space, comments and empty elements is one without content where its white space collapses away, after collapsible white space or at the start of the inline content (cases `ib-empty-space-end`, `ib-empty-space-between`); after a letter, an image or a forced break, or kept, its white space is its content, on the line before the wrap. The model marks an element's start with its empty run, not its end, so the front-ends put an element without content in a span group of its own, all of its content with it, and layout sees where it ends; the group holds no glyph, so it draws nothing and opens no structure element (THE RULE FOR AN EMPTY INLINE ELEMENT IN HTML; the fluent API does the same for `Text("")`). Measured on Chromium 159. A box over two or more lines is sliced (`box-decoration-break: slice`, THE RULE FOR AN INLINE BOX OVER LINES): one part per line, each painted from its first to its last piece on the line, with the top and bottom sides on every part, the left side and the start edge's room on the first part only and the right side and the end edge's room on the last only; a box whose first character is a space that ends a line keeps its start edge on that line (its padding painted alone), a space removed at a line end carries no background; a box broken between two of its lines over a page break is a part on each page (THE RULE FOR AN INLINE BOX OVER A PAGE BREAK). A justified line that a box goes on from is widened by its room as any justified line (cases `ib-justify-*`; where a box ends on such a line Chromium may shrink the page: Known limits). Refused at layout, at the group: a box that breaks at a soft hyphen, and one on a line that starts a later page and reaches above its page area (Chromium paints that one on both pages). A link inside a box, a box inside a link and a link with a box of its own are drawn (a link's text is underlined, its edges are not: Chromium's print); an image inside a box is drawn on the baseline as any inline image, the box keeps its font's content area (cases `ib-image-*`); an image inside both a box and a link is refused | `Layout/InlineLayout.cs` (`Entries`, `ShapeRuns`), `Layout/LineBoxes.cs` (`Edge`, `LineGroups`), `Layout/InlineBoxPixels.cs`, `Layout/PagePainter.cs` (`Line`, `InlineBox`), `Typesetting/LineBreaking/BreakableSegments.cs` (`GluedEdges`), `DocumentModel/Node.cs` (`InlineBoxStyle`), `DocumentModel/ModelCheck.cs` (`Group`, `InlineBox`), `Html/Boxes/HtmlBoxGenerator.cs` (`InlineBoxOf`), `Html/Boxes/HtmlBoxGenerator.Targets.cs` (`Enclose`) | CSS 2.1 §8, §10.6.1, §10.8; CSS Text 3 §7.3; Blink `ShouldBreakShapingBeforeBox`; checked against Chromium's print (cases `ib-*`, `InlineBoxTests`, `InlineBoxEdgeBreakTests`, `InlineBoxMappingTests`) |
| text decoration lines (`TextStyle.Decorations`, the decorations applied to a run, outermost decorating box first): each is one filled rectangle per piece of the run on a line, a layout artifact, never content. Thickness a tenth of the decorating box's font size, at least one pixel; an underline's top a gap below the baseline (half the thickness rounded up, at least one pixel), one straight line across text of other sizes; a line-through's top 2A/3 − T/2 below the piece's text top and an overline's T above it (A the decorating font's ascent, T the thickness), so these two follow each piece's text; under whole-pixel metrics the thickness is floored and each top rounded to a whole pixel. A line runs across the piece's advances, widened justified spaces and hanging preserved spaces included; a collapsible space trimmed at a line end is not decorated; an image gets no line. Underlines and overlines are painted before the piece's glyphs, line-throughs after them. The lines change no line height and no break; a line end at a space of a decorated run is shaped again before the space, as in right-aligned text (case `dl-end`) | `Layout/TextDecorations.cs` (THE RULE FOR TEXT DECORATION LINES), `Layout/InkGaps.cs` (THE RULE FOR THE GAPS AROUND A GLYPH'S INK), `Layout/LineBoxes.cs` (`Build`), `Layout/InlineLayout.cs` (`WithDecorationFonts`, `LineEndAtSpace`), `Typesetting/ShapedGlyph.cs` (`Overhang`), `DocumentModel/ModelCheck.cs` (`Decorations`), `Fluent/TextModifiers.cs` (`Underline`, `LineThrough`, `Overline`) | CSS Text Decoration 3 §2, §2.5, §5.1, §5.2; CSS 2.1 Appendix E.2 step 7.2.1.4.1.1; Blink `TextDecorationInfo::ResolveDecorationAt`, `ComputeUnderlineLineData`, `ComputeLineThroughLineData`, `ComputeOverlineLineData`, `ComputeDecorationThickness`, `TextDecorationOffset::ComputeUnderlineOffsetAuto`, `DecorationLinePainter::Paint` (`SnapYAxis`), `TextFragmentPainter::Paint`, `NeedsAccurateEndPosition`; checked against Chromium's print (cases `dl-*`, `TextDecorationTests`) |
| the gaps an underline or overline leaves around a glyph's ink (`TextStyle.DecorationSkipInk`, `text-decoration-skip-ink`, inherited, initial `Auto`; the value of the text decides, not that of the decorating box): under `Auto` each underline and overline of a piece is the pieces of its rectangle left between the gaps, each its own rectangle in the line's place in the paint order; a line-through is never cut. One glyph's gap: the band is the line's computed rectangle (its painted top, its unrounded thickness T) inset by half a pixel above and below; the gap reaches from the leftmost to the rightmost x of the glyph's outline inside the band: where a segment crosses the band's top or bottom edge, and every point of a segment strictly inside it, a curve's control point included (as Skia counts it, so the gap can be wider than the ink); then widened by min(T, 13 px) on each side. The glyphs are the piece's own, in its own font and size; the band is the decorating box's line (case `sk-size`). A line is cut by its own gaps over its whole height, and by the gaps of the underlines and overlines painted before it on the same piece over the rows those lines' clips reach (each clip half a pixel past its line's computed rectangle; cases `sk-nest`, `sk-part`), written as rectangles: the line split along x at every gap end, in each column its rows minus the rows of the clips whose gaps cover it, neighbouring columns of equal rows one rectangle; a glyph never cuts the line of another piece (case `sk-touch`); spaces, an image, a soft hyphen's hyphen outside the band leave no gap. Under `InkGapBand.AtUnroundedLine` the gaps are cut again once the page is known, with the band moved up by as much as the line's top on the page is rounded (and by the shift of text inside an inline box), as Chromium draws the text from the rounded top and cuts at the unrounded one (cases `dw-gap-fraction`, `dw-gap-places`; `tt-groups` shows the same gaps and is listed for its link areas around generated text) | `Layout/InkGaps.cs` (THE RULE FOR THE GAPS AROUND A GLYPH'S INK; `InkOutlines`), `Layout/TextDecorations.cs` (`Of`, `Cut`), `Layout/LineBoxes.cs` (`Build`), `Layout/InlineBoxPixels.cs` (THE RULE FOR THE GAPS ON THE PAGE), `Layout/InlineLayout.cs` (`StackLines`), `Core/TextDecorationSkipInk.cs`, `DocumentModel/TextStyle.cs` (`DecorationSkipInk`), `Fluent/TextModifiers.cs` (`TextDecorationSkipInk`) | CSS Text Decoration 4 §2.10.4; Blink `TextPainter::ClipDecorationLine`, `TextDecorationPainter::PaintUnderOrOverLineDecorations`, `Font::GetTextIntercepts`; Skia `SkTextBlob::getIntercepts`, `SkGlyph::ensureIntercepts`, `calculate_path_gap`, `SkBezierQuad::IntersectWithHorizontalLine`; checked against Chromium's print (cases `sk-*`, `dl-skip`, `SkipInkTests`) |
| letter and word spacing (`TextStyle.LetterSpacing`, `TextStyle.WordSpacing`): after shaping, the letter spacing is added to the advance of each glyph that ends a typographic character unit (the glyph before a glyph with text of its own, and the run's or the line piece's last glyph), spaces included, so also after the last letter of a line and of an element, where it counts for where the line ends, its alignment and whether a word fits; the word spacing to each space U+0020 and no-break space U+00A0, not to other spaces (U+2003). Nothing is rounded per glyph; a text item's width, spacing included, is rounded as any (`LengthRounding`). Kerning stays; a letter-spaced run is shaped without the ligatures `liga` and `clig` (`ShapingFeatures`). Runs of other spacing or other font features (`TextStyle.FontFeatures`, the figure and ordinal features a run switches on, `ShapingFeatures.Enabled`) are shaped apart. A collapsed or trimmed space takes its spacing with it | `Layout/InlineLayout.cs` (`Spaced`, THE RULE FOR LETTER AND WORD SPACING; `FeaturesOf`, `SameFont`), `Typesetting/ShapingFeatures.cs`, `DocumentModel/ModelCheck.cs` (`Text`) | CSS Text 3 §7.2; CSS Text 4 §7.1; checked against Chromium's print (cases `ls-*`, every word equal: "fix" and "office" without ligatures, 46 spacings of 0.37 pt move the last word 17.02 pt, right-aligned and justified lines end one spacing short of the edge) |
| shaping across runs: the runs of a paragraph that are set in the same font (family, size, weight and style; the colour and the line height do not count) are shaped as one text, so a kerning pair or a ligature across their border is kept; a run without text joins the text it lies in, and a run that starts with U+200C or lies in another language (an inline group with a language of its own) starts a new one (case `tt-groups`, whose glyphs are where Chromium places them: no kerning pair across the edge of a span with `lang`; it is listed for its link areas around generated text). Each run gets back the glyphs whose cluster starts in it: a ligature across a border belongs to the run with its first character and is drawn in that run's colour, as Chromium splits the shared result. Chromium's print maps such a ligature to the first run's characters only (`f<span>i</span>x` reads "fx"); the engine's glyph keeps every character it shows, for copying, search and tagged PDF. The start and end of a wrapped line are shaped again within their run (Chromium shapes them again within one item), so a wrapped line's first word loses a kerning pair across its run border, as in Chromium | `Layout/InlineLayout.cs` (`ShapingGroups`, `ShapeGroup`), `Typesetting/LineBreaking/BreakableSegments.cs` (`IsSafe`, `NextSafe`, `PreviousSafe`) | CSS Text 3 §7.3; Blink `InlineNode::ShapeText`, `ShouldBreakShapingBeforeText`, `ShapingLineBreaker::ShapeLine`; checked against Chromium's print (cases `sr-*`, `ShapingAcrossRunsTests`) |
| alignment and justification | `Typesetting/LineJustification.cs` | CSS Text 3 §6.1, §6.4 (inter-word) |
| font parsing and subsetting | `Fonts/FontParser.cs`, `Tables/`, `OpenType/`, `FontSubsetter.cs` | OpenType specification per table |
| glyph outlines (simple and composite glyphs, no hinting) | `Fonts/Tables/GlyphOutlineDecoder.cs`, `GlyphShape.cs` | OpenType "glyf — Glyph data" |
| PNG encoding (filter choice, chunks) | `Images/Png/PngEncoder.cs` | PNG §9, §11.2, §11.3.3.5, §12.8 |
| JPEG decoding (sequential and progressive Huffman, inverse DCT, up-sampling, colour) | `Images/Jpeg/JpegDecoder.cs`, `InverseDct.cs`, `JpegColor.cs` | ITU-T T.81 Annex A, B, F.2, G.1.2; T.871 §7; ISO 32000-1 §7.4.8 (ColorTransform) |
| PDF syntax and file structure | `Pdf/PdfSerializer.cs`, `PdfWriter.cs` | ISO 32000-1 §7.3, §7.5 |
| fonts and images in PDF | `Render.Pdf/FontEmbedding.cs`, `ToUnicodeCMap.cs`, `ImageEmbedding.cs` | ISO 32000-1 §9.7–§9.10, §8.9 |
| conformance profiles | `Pdf/PdfProfile.cs` (what each standard adds), `Render.Pdf/ConformanceRules.cs` and `Tagging/TableRegularity.cs` (what it refuses) | ISO 19005-3, ISO 14289-1; rule ids from veraPDF |
| tagged PDF | `Render.Pdf/Tagging/` (`PageEvents` → `StructureTree` → `StructureObjects`, `ContentMark`, `StructureTypes`) | ISO 32000-1 §14.6–§14.8 |
| XMP metadata | `Pdf/Xmp/` (generic writer and extension-schema descriptions), `Render.Pdf/MetadataPacket.cs` (which properties) | ISO 16684-1; ISO 19005-3 §6.6 |
| output intent colour profile | `Pdf/SrgbIccProfile.cs` | ICC.1:2001-04; IEC 61966-2-1 |
| attachments | `Render.Pdf/AttachmentEmbedding.cs`, catalog in `PdfRenderer.cs` | ISO 32000-1 §7.11; ISO 19005-3 §6.8 |
| object numbering | `Render.Pdf/ObjectPlan.cs` | fixed in advance, so output is deterministic |
| page model → pixels (glyph placement, image mapping, clip box) | `Render.Raster/PagePainter.cs`, `PageRasterizer.cs` | ISO 32000-1 §8.9.4 (image space), OpenType "glyf" (non-zero fill) |
| curve flattening (error bound 1/64 pixel) | `Graphics/Flattening.cs` | interpolation error h²/8·max\|B″\| |
| clipping to a box | `Graphics/Clipping.cs` | Sutherland–Hodgman (winding kept inside the box) |
| exact-area coverage, fill rules | `Graphics/AreaRasterizer.cs` | signed-area accumulation; ISO 32000-1 §8.5.3.3 |
| compositing, image resampling | `Graphics/Canvas.cs` | source over on encoded 8-bit values (Porter–Duff); exact box filter (ISO 32000-1 §8.9.5.3, Interpolate false) |

Strategies are plain functions; the closed sets (PDF objects, draw items, fragments, front-end elements, XMP values,
structure kids) are records with private constructors, each in one file so the whole set can be read at once.

## Who checks what

Every rule is checked in one place, by the layer that owns the reason for it; each check reports all its problems
together, at the author's line where there is one. One problem is one error with its own code; two or more come as one
error with the code `Aggregate` (Ave.Extensions.ErrorPaths), whose parts carry each problem's code.

| Layer | Checks | Error codes |
| --- | --- | --- |
| front-end (`Fluent/InputChecks.cs`, `InputLimits.cs`) | the author's input: lengths, borders, columns, spans, table shape, page breaks only where they can apply, metadata text (THE RULE FOR A DOCUMENT'S METADATA TEXT, `Core/MetadataTexts.cs`), language tags, media types, unique attachment names, nesting depth, a layout profile with defined policy values, a link's URI (THE RULE FOR A LINK'S URI, `Core/LinkUris.cs`) | `Documents.Input.*` |
| layout (`Layout/LayoutErrors.cs`) | only what cannot be laid out: content that does not fit, content that would need more than 100 slices (one piece) or 1 000 (one document), columns that do not fit, a page-count fixpoint that does not settle | `Documents.Layout.*` |
| back-end contract, one rule set for both back-ends (`PageModel/PageModelRules.cs`; each back-end reports a breach under its own code), plus the options (`Render.Pdf/PdfRenderer.cs`) | a page model from any producer: metadata whose title, author and description keep THE RULE FOR A DOCUMENT'S METADATA TEXT and at least one page, each of positive finite size, nothing missing, finite positions and sizes (and edges) within the range of a PDF real, glyphs of their font with a text, filled paths of at least one contour of at least one segment and at most 4 096 segments, enum values, spans within the table model's limits, table structure that nests, a table of rows or of row groups with at most one head, which comes first, one role per node, attachments with a name, a media type and a unique name; a link role with a target THE RULE FOR A LINK'S URI accepts and a description that is not blank; link areas right inside their own link's structure marker, outside every artifact, at most 8 191 per page; markers (structure, artifact, clip) that nest by the one nesting rule, with at most 27 clips one inside the other (`MarkerNesting`); render options with a profile and a file identifier of 1 to 32 767 bytes | `Documents.Pdf.Write.InvalidPageModel`, `InvalidOptions`, `InvalidFileIdentifier`; while the structure tree is built (`Render.Pdf/Tagging/StructureTree.cs`), a node under two parents or a decorative node in the structure: `Documents.Pdf.Write.InvalidStructure` |
| raster back-end (`Render.Raster/PageRasterizer.cs`) | the same page-model contract (`PageModel/PageModelRules.cs`); options with a positive finite resolution; a page of at most 2^26 pixels at that resolution; a page number of the document | `Documents.Raster.InvalidPageModel`, `InvalidOptions`, `TooLarge`, `PageNotFound` |
| profile rules (`Render.Pdf/ConformanceRules.cs`, `ProfileLimits.cs`, `Tagging/TableRegularity.cs`) | what a profile forbids: no title or language, a figure without (or with blank) alternative text, heading order, attachments without relationship, irregular tables (and tables too large to check), the PDF/A limits (page size, string and name length, media type form, object count), glyph and text rules; every veraPDF rule and how it is met is in `docs/conformance-matrix.md` | `Documents.Pdf.Conformance.*` |

The slot-filling rule of a table (which slot each cell takes, and when a span runs past its group or overlaps
another) is `Core/TableSlots.cs`. The front-end's table check, the layout's grid and the PDF/UA regularity check all
use it, so the three cannot disagree; the span rule (`TableSlots.IsValidSpan`), the language form
(`Core/LanguageTags.cs`) and the characters text may hold (`Core/TextCharacters.cs`) are single rules in the same way.
Some rules are checked twice, on purpose, by calling the same rule: the front-end reports them at the author's line,
and the back-end refuses them as well, because it accepts page models that did not come from the front-end. These are
the span rule, unique and non-blank attachment names (a duplicate would silently drop a file from the embedded-files
name tree), and the language form (for the tagged profiles).

## The raster back-end

`PageRasterizer` draws a page of the page model as 8-bit RGBA pixels (sRGB values, alpha not premultiplied) at a
resolution: page coordinates times resolution / 72, pixel (i, j) covering the square from (i, j) to (i + 1, j + 1).
It checks the page model by the same contract as the PDF back-end, then `PagePainter` walks the display list in
painting order; markers draw nothing.

| Layer | Its part |
| --- | --- |
| Fonts | `TrueTypeFont.Shape`: a glyph's contours from 'glyf', composites resolved, no hinting, quadratic curves |
| Images | `ImageDecoder.DecodeSamples`: PNG samples, or a JPEG decoded (baseline and progressive); `ImageEncoder.EncodePng` |
| Graphics | flattening (1/64 pixel), clipping to a box, exact-area coverage, source-over compositing, the exact box filter for images |
| Render.Raster | glyphs as outlines filled with the non-zero rule at their exact positions (no hinting, no snapping, no cache), rectangles, filled paths by their own rule (non-zero or even-odd), images mapped onto their rectangle as PDF maps an image's unit square |
| composition | `ToPng`, `ToPngPages`, `ToImages` on a document or on its pages (`ToPages`) |

Choices, each stated at its code: coverage is exact for straight edges, to 10^-9 within about 2^22 pixels of the
origin (see the limits below), in every pixel and for both fill rules, also where contours overlap or cross inside a pixel, a contour crosses itself, or a clip box's side
runs between them (`Graphics/AreaRasterizer.cs`). The integral of the winding number over a pixel gives its coverage
wherever the winding number takes at most two values there, 0 and one other or two of one sign; a pixel where it may take
more is flagged from the pieces of edges in it (`Graphics/CellFlags.cs`: one run of consecutive edges of one polygon,
at most two pieces or monotone, is clean; everything else is flagged), and a flagged pixel gets the exact area of the
arrangement of its pieces (`Graphics/CellArrangement.cs`), keeping the integral's value where the two differ by at most
10^-9. A flagged pixel whose pieces are two sides apart keeps the integral, which is exact there: the sides of a thin
stroke or of the gap between two, the pieces going down one run and those going up one run with a straight line
between them that crosses the pixel from its top to its bottom (or the same turned a quarter), so the winding number
takes two neighbouring values (`CellFlags.IsTwoSided`, the argument at the code). Measured: 41 to 71 % of the flagged
pixels of seven whole fonts at 12 pixels per em, 76 to 93 % on the sample pages at 96 dpi. `OverlapCoverageTests` holds every pixel, flagged or not, to exact rational areas computed another way (vertical
slabs instead of rows) on degenerate and random shapes, with and without a clip box. The fill rule of a pixel the clip
box cuts is taken over the part inside it, so a thin part does not blow up a value (`ClipBoxCoverageTests`); curves are
within 1/64 pixel; colours are
blended on the encoded 8-bit values, as PDFium, MuPDF and poppler blend them — blending in linear light would be more
correct in theory and visibly different from every PDF viewer, so it is not done; an image is a grid of uniformly
coloured squares (PDF's `/Interpolate false`), each device pixel showing the mean of the image over the part it covers;
a JPEG's three components are YCbCr unless an Adobe marker says otherwise, as DCTDecode reads them.

**What exact coverage costs.** Measured on the development host against the code before it, which drew every pixel
from the integral alone: the sample documents take 1.0 to 1.6 times as long at 96 dpi (the timesheets 1.2 to 1.6, the
other samples 1.0 to 1.3) and 1.0 to 1.24 times as long at 300 dpi; every glyph of a font filled on its own at 12
pixels per em takes 1.7 to 2.6 times as long. Small text costs the most; at a higher resolution fewer pixels hold more
than one edge.

**Arguments of the graphics library.** One rule for every public member of `Ave.Extensions.Documents.Graphics`
(`Canvas`, `Path`, `PathBuilder` and the types they take): a value it cannot draw with — not finite, out of range, a size
that does not fit — is answered with a `Result` error with a `GraphicsErrorCodes` code (`Documents.Graphics.InvalidValue`,
`Documents.Graphics.TooLarge`), never with an exception; only a null reference (`ArgumentNullException`) is the caller's
bug. A path cannot be built out of order: `PathBuilder` offers only `MoveTo`, which hands back a `SubpathBuilder` with
the other commands, so a segment before the first `MoveTo` does not compile. Inside
the ranges (table below) the size of a coordinate makes no work: a shape is clipped to the box in floating point before
any number becomes an integer, so a point far outside costs what a point on the box's side costs. The work of a fill
follows the shape inside the box: per row, the edges that cross it and the pixels from the shape's left to its right,
plus the charged arrangement of the pixels where contours may overlap (the work limit). No limit bounds the edges of a
path: a zigzag of 20,000 edges, each over all rows of a 4,096 × 4,096 canvas, is charged 818,051 units (it flags only
the 4,094 pixels of row 0, where it closes along the canvas's top line) and took 2.9 to 3.8 s, work in proportion to the
path, not to the charge. `ArgumentRuleTests` in
`UnitTests.Extensions.Documents.Graphics` holds it to that, hostile values included.

**Determinism.** The pixel path uses only correctly rounded double arithmetic and square roots, in a fixed order, and
no platform maths function, so the pixels do not depend on the platform; checked on x64 Linux, x64 Windows and arm64
Linux for .NET 10 (the documents legs of CI, arm64 on `ubuntu-24.04-arm`). The PNG bytes depend on the runtime's
deflate as well (see Determinism below), so the golden tests compare decoded pixels and one test pins the bytes of one
PNG.

**Where correctness is shown.** By analytic tests: the Graphics tests prove coverage, compositing and the image rule
against exact areas (any scale, offset and affine map), and the page-level tests
(`UnitTests.Extensions.Documents.Render.Raster/PageGeometryTests.cs`) check whole pages pixel by pixel against the
geometry: a glyph whose contours overlap, a glyph's offsets and size, an image in a box of another shape (the painter's
mapping of an image onto its rectangle), a rule thinner than a pixel. The golden PNG files catch change over time, not
error: they are the engine's own output.

**Compared with viewers: a sanity check.** `tools/reference/raster/README.md`: every sample page against MuPDF and
poppler renders of the engine's PDF, by the rule in `UnitTests.Extensions.Documents.Samples/RasterComparison.cs` (for
the largest difference away from edges, the mean squared error and the pixels over 128 steps, no farther from either
viewer than the viewers are from each other; for the pixels over 32 and 64 steps, no farther from the nearer one). It
catches gross errors, not small ones. Measured by the review of 2026-11-18 with planted errors, it did not see text 1 %
larger, curves drawn as coarse polygons, every rectangle one pixel to the right, an image snapped to whole pixels, or an
image's transparency ignored; at 96 dpi body text has no pixel away from edges, so the strictest metric does not see
text at all, which is why every sample page is also compared at 300 dpi. At 300 dpi the rule holds on 22 of 23 pages;
the exception is page 1 of timesheet-edge.nl, where 12,753 pixels differ by more than 128 steps from poppler against
12,569 between the viewers, while the same page has 552 such pixels against MuPDF. The engine is closest to MuPDF;
poppler draws glyph edges heavier and snaps thin rectangles to whole pixels. The viewers check images only for decoding and colour, on
images at 1:1 on the pixel grid against MuPDF (poppler resamples every image drawn below 4×, also at 1:1). The sliced
sample has nine more named exceptions (pages that hold little but an image or a few lines, where the viewers' distance
to each other is small); each is pinned with its numbers and holds the rule once its named causes are removed, image
interiors or baselines on whole pixels (`RasterReferenceTests`, `NamedExceptions`).

**Different from the viewers: baselines on whole pixels.** Both viewers draw a glyph's baseline on a whole pixel row,
MuPDF on the nearest (an exact half down the page at 72 and 96 dpi, either way at 120 and 300 dpi) up to an em of 256
pixels, poppler on the one above (it floors) at every size, at 96 and at 300 dpi alike; MuPDF draws a larger glyph at
its exact place, and the engine draws every glyph where the page model puts it. So a line of text can lie up to half a pixel (MuPDF) or up to one
pixel (poppler) from the viewers' place; it never moves a line. Measured on lines of Lato 11 pt with baselines at
fractions 0.1 to 0.95 of a pixel, and on the sliced sample: page 5's line has its baseline at 110.476 px at 96 dpi,
both viewers draw it at 110 (ink centre row 105.33 in both, 105.82 in the engine, with equal ink;
`tools/reference/raster/README.md`). This holds for every sample; the comparison carries it by drawing the engine's
page again with the viewers' rows, for MuPDF only the glyph runs it puts on a row
(`RasterComparison.BaselinesOnPixelRows`).

**Different from the viewers: clip edges inside a pixel.** Where a clip's edge falls inside a pixel, the engine draws
that pixel with the exact part of the items inside the clip, as it draws every edge; MuPDF and poppler both paint the
whole pixel row or column. Measured on a 400 pt line sliced over pages at 96 dpi: a slice's clip ends at row 143.22 and
the engine draws that row at about a fifth of the line's colour, the viewers in full (304 pixels over 128 steps from
each viewer, 0 between them). It is a named cause of the comparison, pinned on that page
(`RasterComparison.ClipEdges`, `tools/reference/raster/README.md`).

**Known limits.** No hinting: small text is lighter than in a viewer that hints (PDFium). Two items that meet at a
boundary inside a pixel each paint their exact coverage, so some of what is beneath shows through: two rectangles of
colour 51,102,153 on white meeting at half a pixel give 102,140,178 at the boundary (a quarter of the white), MuPDF
95,135,175; poppler moves rectangle edges to whole pixels instead (51,102,153, but the boundary moves); the samples have
no such items (`tools/reference/raster/README.md`). An enlarged image shows its sample squares, as the PDF defines it
(ISO 32000-1 §8.9.5.3; PDF/A forbids asking for interpolation, ISO 19005-3 §6.2.8); some viewers smooth it. An image
whose grid reaches farther than 2^40 device pixels from the origin (`Canvas.MaxImageReach`; at 96 dpi about
8.25 × 10^11 pt) is refused: `Documents.Graphics.InvalidValue` from the canvas, `Documents.Raster.ImageOutOfReach` from
the raster back-end; the PDF back-end writes such an image as the page model says. The bound is the arithmetic of
placing the image's pixel edges: each is computed from terms as large as the reach, each product and sum rounds by
2^-53 of its size, so an edge lies at most 6 · 2^-53 · reach from its exact place, within the bound 2^-10.4 pixel (for
one edge, under a fifth of an 8-bit step at full contrast; a pixel that several edges cross takes that from each, and
the worst measured, an image squeezed nearly flat on the canvas, is 0.822 of a step from the exact value, every other
kind of transform at most 0.53); the same bound keeps the rounding of a pixel's preimage below 2^-12 of its size.
Measured beyond it, with numbers that are not round: an edge 0.08 pixel off at a reach of 4.9 × 10^15 pixels, 0.67 at
4.9 × 10^16, 5.3 at 4.9 × 10^17; a rotated 61 × 43 image enlarged 10^13 times (reach 8.6 × 10^14) up to 3 steps off.
Within it the tests draw images enlarged so far that a page shows a small part of one pixel, rotated, sheared or not,
and get the exact areas (`Graphics/Canvas.cs`, `ImageResamplingTests`, `PageRasterizerTests`). The reach is counted
from the page's origin, not from the page: (|x| + width) × resolution / 72 along x for an image's rectangle at x, and
the same along y. So an image centred on the origin reaches 1.5 times its width and is refused from two thirds of the
width an image that starts at the origin may have; and an image wholly off the page beyond the reach is refused
although it would show nothing, where a rectangle at the same place is drawn, and the PDF back-end writes both
(`RenderingTests`). A fill whose exact coverage takes more work than a limit is refused the same way, before any of it
is painted: the work of a pixel where contours may overlap grows with the cube of the pieces of edges in it, so
`Canvas.MaxFillWork` (2^27 units for one fill), `Canvas.MaxCanvasWork` (2^28 units for all fills of one canvas, so of
one page) and `Canvas.MaxRowPieces` (2^18 pieces in the flagged pixels of one row) bound it; `Documents.Graphics.TooMuchWork` from the canvas and from the raster
back-end, which reports a glyph's refused fill for its page. A two-sided pixel costs no units. Measured on the
development host: the largest glyph of eight fonts at 12 pixels per em takes 248,985 units (539 times under the fill
limit), the largest sample page 6.83 × 10^5 units at 96 dpi (393 times under the canvas limit); a fill just inside its
limit took 1.23 s, a canvas filled to its limit 2.38 s (about 9 ns a unit); a thousand thin bars through one pixel ask 7.4 × 10^9 units
and are refused in about 50 ms. The PDF back-end writes such a page as the page model says, and a viewer draws it with
its own rasteriser. Far from the origin coverage is less exact, and the fill still succeeds: it is exact to 10^-9
within about 2^22 pixels of the origin (2^23 along x alone), which covers every canvas up to 2^22 pixels on a side;
beyond that the error grows with the distance, measured at most 3.5 × 10^-9 at 2^24 pixels, 1.4 × 10^-8 at 2^26 (6.9 ×
10^-9 along x alone, as wide as a canvas may be) and 1.1 × 10^-7 near `Canvas.MaxPixelCoordinate` (2^30), where an 8-bit
value can be one step off (14 of 12.8 million). The row integral interpolates x where an edge crosses a row line, and
far out a double keeps few bits of a pixel. A known limit, to be repaired
(`CoverageTests.Known_limit_far_from_the_origin_a_pixel_can_be_one_8_bit_step_off`). A font whose licence forbids embedding (OS/2 fsType) is drawn by the raster back-end, since a PNG
holds pixels and no font, and refused by the PDF back-end (`Documents.Pdf.Write.FontEmbeddingNotPermitted`), so
`ToPng` draws a document that `ToPdf` refuses. JPEG: arithmetic coding, 12-bit, lossless and four components are refused, as when a
PDF embeds them. Encoding a PNG costs more than drawing the page (about 50 ms at 96 dpi, 500 ms at 300 dpi for an A4
page); that speed is not tuned. `ToPngPages` draws, encodes and lets go of one page at a
time (through `PageRasterizer.RenderPageByPage`, which hands out one page when it is asked for), so it holds one page's
pixels (about 35 MB for an A4 page at 300 dpi), the decoded images and the PNG files; `ToImages` holds every page's
pixels and is bound by `RasterOptions.MaxTotalPixels` (below). Memory and time not yet bounded beyond the limits
below: a damaged JPEG can cost the decoder hundreds of MB and
seconds before it reports its error (inside the limit of 2^26 pixels, so a cost, not a breach); and a page model has no
work limit, so a hostile one (thousands of glyphs that each cover the page) can take many seconds. Each distinct image
is decoded once per render call, however often it is drawn: `ToImages`, `ToPngPages` and `PageRasterizer.RenderPageByPage`
decode it once for all pages, a call that draws one page (`ToPng`) for that page.

## Bounded work: the one rule every reader of input follows

A reader of input is any code that takes bytes or values it did not make: the font parser, the image decoders, the
shaper (a font's lookups are input), the back-end's checks of a page model. **Its work and its memory are bounded by
the size of its input, or by a fixed and named limit; never by a number the input states.** Four habits make it so:

1. **Charge for what is done.** A parse has a work budget proportional to the bytes (`TableReader.WorkPerByte`), and
   charges it for every value read AND every record created (`TableReader.Records`, which `Count` calls): a record
   that reads nothing still costs memory. A structure that many offsets may point at is parsed once and shared
   (`TableReader.Shared`); walking parsed data again is charged too (`TableReader.Spend`). Shaping spends operations
   the same way: every glyph a lookup looks at and every subtable it tries (`Shaping/ShapingBudget.cs`). Breaking a paragraph costs a fixed number of steps per break opportunity and, per line, at most `GreedyLineBreaker.MaxEarlierBreaksTried` + 2 shapings of the line's ends, each at most the line's own text. All pieces of one paragraph share one `LineShapingBudget`: at most 16 characters shaped again per character of the paragraph (at least 4,096), and together the shaping limits of the paragraph itself (max(65,536, 1,024 × n) operations); past either the paragraph is refused with `Documents.Typesetting.TooMuchWork`. Marking glyphs unsafe to break skips what a lookup's walk marked already (a run of n marks on one base costs n steps) and is charged to the shaping budget; the normalizer finds every cluster's end in one pass and does not sort a run of more than 32 marks. Counted in `TextCostTests` (two sizes per input). An image in a line of text (an atomic inline) is measured and laid out each time its paragraph's lines are broken at a width: at most twice per layout of the paragraph (a second time when the paragraph takes the earlier break it reported), and so again on each page the paragraph continues on, at no limit to its height, and is one item of the line breaker with a fixed advance that is never shaped; how deep such boxes go is bounded by the nesting limit, and a box among the runs is one level. White space is collapsed in one pass over the paragraph whatever each run's mode; finding each character's run for the wrap modes is one more pass. Each item's wrap mode is read once, from its run, or for an image from its own box or else the paragraph's style, never by looking for a text run beside it (a paragraph of many images and no text is counted in `ImageParagraphCostTests`, two sizes). A line of text that does not wrap (`nowrap`) costs no more than any line: its soft wrap opportunities are dropped before the breaker sees them, so it adds no candidates, it is measured once, and its two ends are shaped again at most once each, from the same shared budget; hanging the preserved spaces at a line's end is one pass over that line's glyphs. Text decorations cost one pass over the glyphs of each decorated piece of a line and one rectangle per decoration per piece; a run carries at most `ModelLimits.MaxDecorations` (16) decorations, so the rectangles are bounded by the text (counted in `TextDecorationCostTests`, two sizes). Skipping ink costs, per underline or overline of a piece, one pass over the outline of each of the piece's glyphs (its segments), and the gaps joined in one pass after one sort; a line is also cut by the gaps of the at most 15 lines before it on the piece, over the rows their clips reach: one pass over the gap ends of the at most 16 lines after one sort, so a line has at most twice their gaps plus one columns, and a column at most 16 intervals of rows (one cut per clip), so a line's rectangles are at most 16 × (2 × gaps + 1) (counted in `SkipInkCostTests`: rectangles and cuts of a line cut over part of its height, two sizes). Each outline is decoded once per font and glyph within one paragraph's layout (`InkOutlines`), however many lines and decorations use it (counted in `SkipInkCostTests`: segments visited and outlines decoded, two sizes).
2. **Check a count against the bytes that must hold it** before allocating for it (`TableReader.Count` and `Fits`; a
   PNG header's size against `ImageLimits` before anything is inflated; a JPEG frame's size before its coefficients are
   allocated — a JPEG that is only embedded is never decoded).
3. **Name a limit where a number decides the size** — decoded pixels, glyphs made by substitutions, lookup operations,
   spans, the PDF/UA grid, nesting, lengths — check it before the work, and give it an error code (table below). A
   limit holds for the whole input it protects (one text, not each piece of it).
4. **Compute with input numbers in 64 bits**, so a sum or product cannot wrap around into a valid-looking value.

| Limit | Value | Where | Error |
| --- | --- | --- | --- |
| work of a layout table parse | 8 units per byte, at least 16 384 | `Fonts/OpenType/TableReader.cs` | `Documents.Font.Parse.InvalidValue` |
| decoded image (PNG, and JPEG decoded to samples) | 2^26 pixels | `Images/ImageLimits.cs` | `Documents.Image.TooLarge` |
| decoded images of one document, all together | 2^27 pixels (two images at the limit of one, or about 60 screenshots of 1920 × 1080), charged from each image's header before it is decoded and given back when its data does not decode; each distinct image decoded and charged once (in HTML by its URL, in the code front-end and the raster back-end by its file; the raster back-end counts per call, and a call that draws one page counts that page; `RenderPageByPage` counts per pass over its sequence, so each pass has a budget of its own); a JPEG that is only embedded is not decoded and not charged | `Images/ImageLimits.cs` (`MaxDocumentPixels`), `Images/ImagePixelBudget.cs` | `Documents.Image.TooLarge`, from the code front-end (at the image) and the raster back-end; from HTML `Documents.Html.Unsupported.Rendering` (at the `img` or the `content` declaration, left out under Warn) |
| work of the image decodes of one document that fail, all together | 2^27 pixels of what they produced (a PNG: the pixels of the rows its data filled or began, inflated in reads of at most 64 KiB and counted after each, the read in which the inflate fails in full; the buffer growing with the data; a JPEG: its whole frame), never given back; once reached, no later image of the document is decoded, so they produce less than 2^27 + 2^26 | `Images/ImageLimits.cs` (`MaxFailedDocumentPixels`), `Images/ImagePixelBudget.cs`, `Images/Png/PngDecoder.cs` | `Documents.Image.TooLarge`, from the code front-end (at the image) and the raster back-end; from HTML `Documents.Html.Unsupported.Rendering` (at the `img` or the `content` declaration, left out under Warn) |
| blocks the scans of one JPEG visit together | 32 times the blocks of its frame | `Images/Jpeg/JpegDecoder.cs` | `Documents.Image.TooMuchWork` |
| glyphs of one text | 64 per input glyph, at least 16 384 | `Typesetting/Shaping/GlyphSubstitution.cs` | `Documents.Typesetting.TooManyGlyphs` |
| shaping operations of one text | 1 024 per input glyph, at least 65 536 | `Typesetting/Shaping/ShapingBudget.cs` | `Documents.Typesetting.TooMuchWork` |
| characters one paragraph has shaped again at its line ends | 16 per character of the paragraph, at least 4 096 | `Typesetting/LineShapingBudget.cs` | `Documents.Typesetting.TooMuchWork` (the paragraph is refused) |
| cell span | 1 000 columns, 65 534 rows | `Core/TableSlots.cs` | `Documents.Input.Invalid.Table`; in a page model the back-end's code, `Documents.Pdf.Write.InvalidPageModel` or `Documents.Raster.InvalidPageModel` |
| a table's grid | 4 096 columns and 2^22 slots (rows times columns) per table, checked before a slot is filled; 2^24 slots of all tables of one document together (the largest table of the reference documents has 195 rows of 4 columns) | `Core/TableSlots.cs` (`MaxColumns`, `MaxSlots`, `MaxDocumentSlots`), `DocumentModel/ModelCheck.cs` | `Documents.Input.Invalid.Table`, from the code front-end and the model check (at the table); from HTML `Documents.Html.Unsupported.Table` (at the `table`, which is left out under Warn) |
| every number of a page model (sizes, positions, font sizes, areas), and the edges computed from them (x + width, y + height, the place of a glyph, the height above the foot of the page) | within ±3.403 × 10^38, the range of a PDF real (ISO 32000-1 Annex C, Table C.1) | `PageModel/PageModelRules.cs` | `Documents.Pdf.Write.InvalidPageModel` or `Documents.Raster.InvalidPageModel` |
| a page's width and height in a page model | at least 0.0001 each | `PageModel/PageModelRules.cs` (`MinPageSide`) | `Documents.Pdf.Write.InvalidPageModel` or `Documents.Raster.InvalidPageModel` |
| dashes of one dashed border side | 1 365, so that one side is one path of at most 4 096 segments | `Layout/DashedBorder.cs` (`MaxDashes`) | `Documents.Layout.DashedBorder` (the side is not drawn) |
| pixels of one page drawn as an image | 2^26 | `Render.Raster/PageRasterizer.cs`, `Graphics/Canvas.cs` | `Documents.Raster.TooLarge`; `Documents.Graphics.TooLarge` |
| pixels of all pages drawn as images by one call that returns them together | 2^28 unless the call sets another limit, at least 1 (`RasterOptions.MaxTotalPixels`; 1 GiB of pixels: 301 A4 pages at 96 pixels per inch, 30 at 300), summed before any page is drawn, after each page is checked against the pixels of one page (a page above them is `Documents.Raster.TooLarge`); the calls that draw one page, or one page at a time (`ToPngPages`, `PageRasterizer.RenderPageByPage`), refuse a limit below 1 and do not apply it | `Render.Raster/RasterOptions.cs` (`DefaultMaxTotalPixels`), `Render.Raster/PageRasterizer.cs` | `Documents.Raster.TooManyPixels` (the message names the option); a limit below 1: `Documents.Raster.InvalidOptions` |
| coordinates the graphics library draws with | ±10^150 after the transform; a clip box within ±2^30 pixels | `Graphics/Canvas.cs` | `Documents.Graphics.InvalidValue` |
| how far an image the graphics library draws reaches from the origin | 2^40 pixels | `Graphics/Canvas.cs` (`MaxImageReach`) | `Documents.Graphics.InvalidValue` |
| work of the exact coverage of the fills of one canvas | 2^27 units for one fill, 2^28 for all fills of one canvas together; 2^18 pieces of edges in one row of pixels of a fill | `Graphics/Canvas.cs` (`MaxFillWork`, `MaxCanvasWork`, `MaxRowPieces`) | `Documents.Graphics.TooMuchWork` (the fill is not painted; the fills before it stay) |
| PDF/UA grid of one table | the first row's width; 4 194 304 slots | `Render.Pdf/Tagging/TableRegularity.cs` | `Documents.Pdf.Conformance.PdfUa1.TableTooLarge` |
| a PDF/A file | a string 32 767 bytes, a name 127 bytes, a page side 3 to 14 400 units, 8 388 607 indirect objects (veraPDF rules 6.1.13-3, 6.1.13-4, 6.1.13-11, 6.1.13-7) | `Render.Pdf/ProfileLimits.cs` | `Documents.Pdf.Conformance.PdfA3.TextTooLong`, `NameTooLong`, `PageSize`, `TooManyObjects` |
| nesting of elements | 64 levels | `Fluent/InputLimits.cs`, `DocumentModel/ModelLimits.cs` | `Documents.Input.Invalid.TooDeep` |
| a list: its items, how deep lists nest, the text of one label | 10 000 items; 16 lists one inside another; 64 UTF-16 code units | `DocumentModel/ModelLimits.cs` | `Documents.Input.Invalid.List` |
| decorations of one run | 16 | `DocumentModel/ModelLimits.cs` (`MaxDecorations`), `DocumentModel/ModelCheck.cs` | `Documents.Input.Invalid.TextDecoration` |
| a link's URI | 32 767 characters of printable ASCII (the longest string a PDF/A file may hold, veraPDF rule 6.1.13-3) | `Core/LinkUris.cs` | `Documents.Input.Invalid.Link`, from the front-end and the model check; in a page model the back-end's code, `Documents.Pdf.Write.InvalidPageModel` or `Documents.Raster.InvalidPageModel` |
| a language tag | 64 characters | `Core/LanguageTags.cs` | `Documents.Input.Invalid.Language` |
| link areas on one page | 8 191, a fixed bound on the annotations one page writes (one object and one `/Annots` entry each), far more than a page of text can show | `PageModel/PageModelRules.cs` | `Documents.Pdf.Write.InvalidPageModel` or `Documents.Raster.InvalidPageModel` |
| nodes the links inside one document lead to | 65 536 in the model, and as many anchors in a page model | `DocumentModel/ModelLimits.cs` (`MaxLinkTargets`), `DocumentModel/ModelCheck.cs`, `PageModel/PageModelRules.cs` | `Documents.Input.Invalid.Link`; in a page model the back-end's code, `Documents.Pdf.Write.InvalidPageModel` or `Documents.Raster.InvalidPageModel` |
| an anchor's name in the code front-end | 1 024 characters | `Fluent/Elements.cs` (`MaxAnchorLength`), `Fluent/InternalLinks.cs` | `Documents.Input.Invalid.Link` |
| a document's author or description | 4 096 UTF-16 code units each (from an HTML `meta`, after stripping white space at both ends); the title has no bound of its own, under PDF/A the 32 767 bytes of any string | `Core/MetadataTexts.cs` | `Documents.Input.Invalid.MetadataText`, from the code front-end and the model check; from HTML `Documents.Html.Unsupported.Metadata` (at the `meta`; the document has no author or description); in a page model the back-end's code, `Documents.Pdf.Write.InvalidPageModel` or `Documents.Raster.InvalidPageModel` |
| nesting of arrays and dictionaries in one PDF object | 64 levels | `Pdf/PdfSerializer.cs` | `Documents.Pdf.Write.NestedTooDeep` |
| nesting of arrays and structures in one XMP property | 64 levels | `Pdf/Xmp/XmpPacket.cs` | `Documents.Pdf.Write.NestedTooDeep` |
| a number of a PDF object | finite, within ±3.403 × 10^38 | `Pdf/PdfSerializer.cs` (`MaxReal`) | `Documents.Pdf.Write.InvalidNumber` |
| a PDF file identifier | 32 767 bytes, the longest PDF string | `Pdf/PdfWriter.cs` (`MaxFileIdentifierLength`) | `Documents.Pdf.Write.InvalidFileIdentifier` |
| a length in the front-end | 14 400 pt | `Fluent/InputLimits.cs`, `DocumentModel/ModelLimits.cs` | the property's `Documents.Input.Invalid.*` code |
| a placement (left, top, width, height of a child of a placed box) | 0 to 14 400 pt each; no limit of its own on the children of a placed box (placed in O(n log n), each laid out once) | `DocumentModel/ModelLimits.cs` (`MaxLength`), `DocumentModel/ModelCheck.cs` (`Placed`) | `Documents.Input.Invalid.Length` |
| a column's width as a percentage | 10 000, 100 times the width it is of | `DocumentModel/ModelLimits.cs` (`MaxPercent`), `DocumentModel/ModelCheck.cs` | `Documents.Input.Invalid.Columns` |
| an HTML document | 2^24 UTF-16 code units (bytes are checked against the same number); nesting 512 elements, the depth at which Chromium stops nesting; 2^18 elements and 2^20 nodes made, the elements the parser opens again or clones included; selectedcontent clones 4 nodes and characters per input character, at least 65 536; 10 000 diagnostics kept | `Html.Parsing/HtmlInputLimits.cs`, `Html.Parsing/TreeBuilding/TreeBuilder.Select.cs` | `Documents.Html.TooLarge`, `TooDeep` (the parse fails); `Documents.TooManyDiagnostics` (the last diagnostic) |
| a report definition (RDL) | nesting 256 elements; 256 levels of operators, brackets and `IIf` in one expression, also along a chain of operators (an `IIf` counts as a bracket does: nested 255 deep it evaluates with work linear in its depth, 256 deep it is refused) | `Rdl/RdlInputLimits.cs` | `Documents.Rdl.Unsupported.Element` (at the first element past it, whose content is not read), `Documents.Rdl.Unsupported.Expression` (at the place in the expression) |
| subreports of one report (RDL) | 16 levels of subreports inside each other; 100 000 subreport instances in one evaluation, ten times a table of ten thousand rows with a subreport each (a definition of a few kilobytes whose subreports each hold the next three times would give about fourteen million over sixteen levels), every instance and every evaluated item counted as work; 2 000 000 report items evaluated inside subreport instances, twice a table of ten thousand rows with a subreport of a hundred items each (about 140 bytes and 1.4 µs each: some 300 MB and a few seconds), where few instances of a heavy subreport pass the instance cap; a subreport that holds itself, at any depth, never evaluated; each definition checked once, however often it is used; a subreport per table row costs work linear in the rows (its dataset filtered by the value of its one filter through a table built once, `FilterIndex`) | `Rdl/Evaluation/RdlEvaluator.cs` (`MaxSubreportDepth`, `MaxSubreportInstances`, `MaxSubreportItems`) | `Documents.Rdl.Data.Subreport` (at the item past the depth of the instance past the count, at the item past the items, at the item that names its own subreport) |
| resources one HTML render asks the resolver for | 4 096 distinct URLs, each asked once per render (style resolution and the box generation of its result share one table); a URL of at most 32 767 characters, the bound of a link's URI, without tabs, newlines and fragment; only a URL whose scheme the caller allows (`AllowedResourceSchemes`, default `http` and `https`), read from the reference before it is resolved, or the base URL's for a reference without one; a reference without a scheme and without a host is handed on as written when there is no base URL and it neither starts nor ends with white space or a control character, one that names a host never; never a `data:` URL | `Html/ResourceTable.cs` (`MaxResources`, `MaxUrlLength`) | not asked: the style sheet or font file is not found (`Documents.Html.Resource.NotFound`), the image is refused (`Documents.Html.Unsupported.Rendering`), each with the reason |
| characters without a glyph one HTML document is refused for | 64, each pair of face and character once, in source order | `Html/Boxes/HtmlBoxGenerator.cs` (`MaxMissingGlyphs`) | `Documents.Font.GlyphMissing`, in both modes; the characters past the limit are not reported |
| a family name of `GenericFamilies` | 32 767 characters, the longest family name a font's 'name' table can hold | `Html/Boxes/GenericFamilies.cs` (`MaxNameLength`) | `Documents.Html.InvalidOptions` |
| inline-blocks one inside another in HTML | 2: an inline-block inside one other | `Html/Boxes/HtmlBoxGenerator.InlineBlocks.cs` (`MaxInlineBlockNesting`) | `Documents.Html.Unsupported.InlineBox` (at the start tag of the inner one) |
| a style sheet | 2^24 UTF-16 code units; as bytes, 3 × 2^24 before decoding (UTF-8 takes at most 3 bytes per code unit), then 2^24 code units; nesting of blocks, functions and rules 64 | `Css/CssInputLimits.cs` | `Documents.Css.TooLarge`, `TooDeep` (the reading fails; a style resolution fails with it) |
| nesting of selectors (pseudo-class arguments and nested style rules together) | 32 levels below the top one (a style rule and 32 nested in it) | `Css/CssInputLimits.cs` | `Documents.Css.TooDeep` (the style resolution fails) |
| A and B of the An+B of an `:nth-*()` selector | 2^30 − 1 in size either way, past which Chromium 159 matches nothing (measured) | `Css/Selectors/SelectorParser.cs` (`MaxAnPlusB`) | `Documents.Css.Unsupported.Selector` (the rule is refused) |
| work of one cascade | 2^26 units: a matching fact computed, a simple selector tested, 64 characters compared, a sibling counted, a rule or declaration collected, a candidate looked at, a comparison of a sort, a var() reference followed | `Css/CssInputLimits.cs` (`MaxCascadeWork`) | `Documents.Css.TooLarge` (the style resolution fails) |
| generated text of one `::before` or `::after` | 16 items in its `content`; 4 096 characters of text, its strings and attribute values together | `Css/CssInputLimits.cs` (`MaxGeneratedContentItems`, `MaxGeneratedTextLength`) | `Documents.Css.Unsupported.GeneratedContent` (the declaration is refused, the text left out) |
| counters | 32-bit values; 16 counters in one `counter-reset`, `counter-increment` or `counter-set`; 1 000 live at one place; 32 levels joined by one `counters()` | `Css/CssInputLimits.cs` (`MaxCounterNames`, `MaxLiveCounters`, `MaxCountersLevels`) | a value beyond 32 bits or more names: `Documents.Css.Unsupported.Value` (the declaration is refused); a count that leaves 32 bits or more levels: `Documents.Html.Unsupported.Counter` (refused at the declaration); more live counters: `Documents.Html.Unsupported.Counter` (box generation fails) |
| entries one cascade remembers | 2^22: matching facts, parent-rule matches, sibling tables, var() substitutions, custom-property tables; past it they are computed again, inside the work limit | `Css/CssInputLimits.cs` (`MaxCascadeMemo`) | none |
| entries of one cascade's index | 2^21: a selector of a style rule or a declaration, counted each time a sheet is taken in | `Css/CssInputLimits.cs` (`MaxCascadeEntries`) | `Documents.Css.TooLarge` (the style resolution fails) |
| style sheets of one cascade | 1 024: the user-agent sheet, style elements, linked and imported sheets; a sheet taken in twice counts twice | `Css/CssInputLimits.cs` (`MaxStyleSheets`) | `Documents.Css.TooLarge` (the style resolution fails) |
| one var() substitution | 2 097 152 characters of text, Chromium 159's limit (measured); within 8 characters per var() of it the engine cannot tell what Chromium keeps (refused); the value it makes nests at most 64 levels | `Css/CssInputLimits.cs` (`MaxSubstitutionLength`, `MaxDepth`) | past the length: invalid at computed-value time, as in Chromium (`Documents.Css.Invalid.ComputedValue`); within 8 characters per substitution of it, where the engine's measure cannot tell: refused (`Documents.Css.Unsupported.Value`); deeper: `Documents.Css.TooDeep` (the style resolution fails) |
| all var() substitutions of one cascade | 2^23 characters | `Css/CssInputLimits.cs` (`MaxSubstitutionWork`) | `Documents.Css.TooLarge` (the style resolution fails) |
| a computed length or percentage | 2^24 px (or percent) either way; Chromium clamps near 3.36 × 10^7 px | `Css/CssInputLimits.cs` (`MaxLengthPixels`) | `Documents.Css.Unsupported.Value` (the declaration is refused) |
| a computed font size | at most 10 000 px; above 0, at least 2 × 10^-7 px; at least 6 px where it is made from a relative size (Chromium 159's bounds, measured) | `Css/Properties/PropertyRegistry.Fonts.cs` | `Documents.Css.Unsupported.Value` (the declaration is refused) |
| `orphans` and `widows` | 32 767, to which Chromium 159 clamps a larger value (measured) | `Css/Properties/PropertyRegistry.Tables.cs` (`MaxShortInteger`) | `Documents.Css.Unsupported.Value` (the declaration is refused) |
| the hue of a color function | 2^24 degrees either way | `Css/Values/Colors.cs` (`MaxHueDegrees`) | `Documents.Css.Unsupported.ColorFunction` (the declaration is refused) |
| diagnostics of one style sheet, one cascade, one resolution | 10 000 kept; each quotes at most 100 characters of one name or value from the input, with `…` where it is cut | `Css/CssInputLimits.cs`, `Html.Parsing/HtmlInputLimits.cs`, `Shared/InputQuote.cs` (compiled into every library whose messages quote the input: Core, Css, DocumentModel, Fluent, Fonts, Html, Html.Parsing, PageModel, Rdl, Render.Pdf and Typesetting) | `Documents.TooManyDiagnostics`: how many were left out, and how many of those refuse the document |
| diagnostics of one render, every stage together (parse, style resolution, box generation, and each failure's parts), and the message of an error | 10 000 kept, the rest counted in one entry at the end; a message at most 4 096 characters (cut with `…`), the parts of one aggregate error at most 2^20 characters of messages together, so its own message (theirs joined) stays near that | `Core/DiagnosticLimits.cs` | `Documents.TooManyDiagnostics`: how many were left out, and how many of those refuse the document |
| points of one glyph outline, components included | 65 536 | `Fonts/Tables/GlyphOutlineDecoder.cs` | `Documents.Font.Parse.InvalidValue` |
| component references one glyph outline visits | 65 536 | `Fonts/Tables/GlyphOutlineDecoder.cs` | `Documents.Font.Parse.InvalidValue` |
| nesting of composite glyphs | 64 levels | `Fonts/Tables/GlyphOutlineDecoder.cs` | `Documents.Font.Parse.InvalidValue` |
| segments of one filled path, its contours together, for both back-ends | 4 096 (a curve flattens to at most 4 096 pieces in the raster back-end, so a path to at most 2^24 edges, below one fill's work limit of 2^27) | `PageModel/PageModelRules.cs` | `Documents.Pdf.Write.InvalidPageModel`, `Documents.Raster.InvalidPageModel` |
| clips open one inside the other on a page, for both back-ends | 27 (in PDF one `q` each, plus the drawing's own: the 28 levels of ISO 32000-1 Annex C and ISO 19005-3 §6.1.13; the raster back-end takes the same) | `PageModel/PageModelRules.cs` | `Documents.Pdf.Write.InvalidPageModel`, `Documents.Raster.InvalidPageModel` |
| pages of one document | 10 000 unless the render call sets another limit, at least 1 (`HtmlRenderOptions.MaxPages`; `DocumentRenderOptions.MaxPages` for the `DocumentRendering` calls on a document; `LayoutEnvironment.MaxPages`); pagination stops before the first page past it (the long timesheet of the samples repeated 1 000 times has 4 667 pages) | `Layout/LayoutEnvironment.cs` (`DefaultMaxPages`), `Layout/Paginator.cs` | `Documents.Layout.TooManyPages` (the message names the option of the call that was used); a limit below 1: `Documents.Layout.InvalidOptions` |
| layout passes of the page-count fixpoint | 5 | `Layout/Paginator.cs` (`MaxPasses`) | `Documents.Layout.NotConverging` |
| slices of one piece of content taller than the page area (`MonolithicOverflow.Slice`) | 100, one per page | `Layout/MonolithicSlices.cs` | `Documents.Layout.TooManySlices` |
| slices of one document, all pieces together (`MonolithicOverflow.Slice`) | 1 000, counted page by page; a document without a piece taller than the page area has none | `Layout/MonolithicSlices.cs`, `Layout/Paginator.cs` | `Documents.Layout.TooManySlices` (the message names the limit for one document) |

The grid limit of a table bounds its memory, not its time: the layout of a table near the limit allocates about 15 KB
per slot and takes minutes (measured on a Linux development machine, .NET 10, Release, two cores: 2^16 slots, 256 × 256,
1.6 s and 0.9 GB allocated; 2^18 slots, 4 096 × 64, 3.1 s and 4.3 GB; 2^20 slots, 4 096 × 256, 12.4 s and 15.7 GB;
2^22 slots, 4 096 × 1 024, about 210 s and 61 GB; the peak stays under 200 MB). Making that time grow with the table
is work on the table layout, not a lower limit.

A table cell cut over many pages costs its pages times its content: on every page the table measures the rest of each
cut cell to its end at unlimited height to size the row, and every table inside the cell does the same for its own cut
cells. Whether that rest still draws something (`TableBreaks`, CutShows) is asked one page area of it at a time and
answered at the first that draws (`Tracks/TableSegments.cs`, `RestDraws`), for a cell that holds no table; a cell that
holds one lays its rest out whole, as its pieces would cost more. An ordinary document that puts all its content in one
layout table (one cell around the whole text, as many documents made for e-mail do) is this case. Measured on a Linux
development machine (.NET 10, Release, two cores; 3 000 short paragraphs over 94 A4 pages, the middle of three runs):
the paragraphs alone take 0.70 s and 0.19 GB allocated; in one table 3.2 s and 3.6 GB; in two nested tables 6.0 s and
10.2 GB; in four 12.7 s and 24.5 GB. A header row costs more: in one table with a header row repeated on every page
(97 pages) 4.4 s and 6.9 GB. A measure of a continuing cell bounded by the page is not built.

In style resolution a limit that is reached ends the work where it is reached: the style resolution fails with the limit's
error, in both modes of `HtmlStyleOptions.Unsupported`, and returns no partly styled tree. Selector matching
(`Css/Selectors/SelectorMatcher.cs`) computes, per step of a selector and element, whether the steps up to it match
and whether some ancestor's or earlier sibling's do, with an explicit stack, each once per cascade while the memo has
room; a subject reached through `+` or `~` must have as many earlier siblings, which rejects long sibling chains at
once. A run of one compound through `+` (`p + p + … + p`) is matched by the number of consecutive siblings that match
it, so it is linear in the elements; a chain of different compounds through `+` costs its steps times the elements,
and is charged that. A nested rule refers to its parent's selector list instead of copying it. An element is matched
only against the rules bucketed under its ID, its classes, its type, and the rules that name none of these
(`Css/Cascade/CascadeIndex.cs`). A custom property is resolved when it is first needed, by an iterative walk; a cycle
is refused. Elements with the same parent table and the same winning custom properties share one table. The tests
count this work instead of timing it: at twice the size of each shape that once grew faster than its input, the work
is at most 2.2 times the work plus a constant, and the places that charge are pinned by value (`CascadeWorkTests`).
No reader recurses on the input deeper than the nesting limits above, and each runs on a 256 KB stack at the deepest
allowed input: parsing, the tree text, the style resolution, the import chain and the nesting that substitution makes
(`DeepInputTests`, `CssBoundedWorkTests`, `BoundedWorkTests`). Memory, measured on a Linux development machine
(.NET 10, Release): parse and style resolution of 2^18 elements, each with a style of its own and three more nodes
(2^20 nodes), take about 0.88 GB resident.

One reader is bounded by a constant rather than by its input: the `cmap` formats 4 and 12 are expanded into one entry
per mapped code point, so a few groups of 12 bytes can fill all 1 114 112 code points of Unicode (tens of MiB). The
bound is Unicode's size; a reader written to the rule above would keep the groups and search them.

## Conformance in one paragraph

`PdfProfile` is a value: `Plain`, `PdfA3b`, `PdfA3a`, `PdfUa1`, and combinations with `AndPdfUa1()`. The renderer
first applies the refusals (missing title or language, a figure without alternative text, heading order, an
attachment without relationship — `Documents.Pdf.Conformance.*`, all reported together, at the author's line), then
reads each page's markers into events, builds the structure tree from them (tagged profiles), refuses an irregular
table (PDF/UA), and writes: XMP metadata in sync with the document information, the sRGB output intent, the
structure tree with marked content (one MCID per content run between markers), artifacts with their kind, the
attachments with `/AF`, and a link annotation per link area, with its description in every profile and, tagged, its
object reference in the Link element. A plain file is written exactly as before profiles existed (same object numbers, no marked
content).

## Determinism

Same input, same output: dates and file identifier are inputs (the identifier defaults to a hash of the content), no
clock, no machine state, dictionaries keep insertion order, object numbers come from `ObjectPlan`, and the raster's
pixel path uses only correctly rounded arithmetic in a fixed order. Tests: repeated runs give byte-identical PDFs
(`Same_input_gives_byte_identical_output…`, `A_tagged_file_is_deterministic`, `Two_runs_give_byte_identical_PDFs…`),
and the pixels of a Graphics scene and of the samples' golden images are pinned.

Compressed bytes are the exception. PDF streams (FlateDecode) and PNG files are compressed by the .NET runtime's
deflate (`ZLibStream` at `CompressionLevel.Optimal`; zlib-ng in .NET 10). Microsoft's documentation of `DeflateStream`
says the compressed bytes "can vary between .NET releases, platforms, and underlying compression engines", and a Linux
distribution may build .NET against its system zlib. What is shown: the bytes of one pinned PNG (`PngEncoderTests`) are
equal on x64 Linux, x64 Windows and arm64 Linux in CI for .NET 10; a manual check found Flate output equal on Linux x64
(runtime 10.0.12) and Windows x64 (10.0.15) at all three compression levels (2026-11-18). So: the same pixels on the platforms checked; the PDF content does not depend on the machine by
construction (no clock, no machine state), but no test compares it across platforms; and with another runtime or
another zlib build the same content can come out as other compressed bytes.

## HTML/CSS front-end: text to computed styles

```
HTML text ──HtmlParser.Parse──▶ HtmlParseResult ─┐
CSS text  ──CssParser.ParseStyleSheet──▶ StyleSheet ┴─ HtmlStyleResolver.Resolve ──▶ StyledHtmlDocument (+ diagnostics)
                                     (CascadeIndex.Build + StyleComputer.Compute)
```

Three libraries, each below the next: `Html.Parsing` (Core only) is the HTML Standard's parser; `Css` (Core only)
knows nothing about HTML, and matches selectors on `IStyleElement`, which the HTML front-end implements; `Html`
(Core, Html.Parsing, Css) does style resolution, and box generation with DocumentModel and Fonts (next section).

Where each rule lives:

| Rule | Place |
| --- | --- |
| tokenizer, tree construction, encoding sniffing, parse errors | `Html.Parsing/Tokenizing`, `TreeBuilding`, `Decoding` (HTML Standard §13.2) |
| CSS tokens, rules, declarations, error recovery, byte decoding | `Css/Syntax` (CSS Syntax 3) |
| the typed rules, @import order, @layer names, refused and ignored at-rules | `Css/Rules/RuleBuilder.cs` |
| selectors, their support class, specificity, matching | `Css/Selectors` (`PseudoClasses.cs` is the catalog, with the rules Chromium 159 applies after pseudo-elements) |
| media queries and @supports | `Css/Media`, `Css/Conditions`, answered in `Css/Cascade/CascadeIndex.cs` |
| every property: name, initial value, inheritance, supported values, computed value | `Css/Properties/PropertyRegistry*.cs` (the one registry; `docs/html-css-profile.md` is generated from it) |
| origins, importance, layers, nesting, specificity and order; revert, revert-layer, var(), defaulting | `Css/Cascade` (`DeclarationPreparer`, `CascadeIndex`, `StyleComputer`) |
| the user-agent style sheet | `Html/UserAgent/html.css` (HTML Standard §15 as Chromium 159 applies it) |
| presentational hints | `Html/PresentationalHints.cs` (with `AttributeValues.cs` for the HTML microsyntaxes) |
| which diagnostic refuses a document | `Css/CssDiagnostics.ClassOf`, `Html/HtmlStyleErrorCodes.cs` (`HtmlStyleDiagnostics.ClassOf`) |

Who checks what: the HTML parser reports parse errors (warnings: it recovers as the standard says, as a browser
does) and fails only past its limits or on bytes it would decode differently from a browser. The CSS reader reports
where it is written what CSS Syntax 3 recovers from and the few things it knows Chromium drops as well (warnings: a
top-level `!` other than `!important`, a rule in the wrong place, another engine's prefix); the
cascade reports what it ignores by rule and what it refuses **when it applies** (a refused declaration that would
win, a rule with an unknown property that matches an element), once per declaration (per element for the user-agent
sheet, so the element is named). Refusal is decided by the diagnostic's code alone; `HtmlStyleOptions.Unsupported`
chooses whether refusals fail the document (the default) or are only reported.

The policy for each refusal: input above CSS Syntax 3 that the engine cannot read is either
invalid, which a browser drops, or valid CSS beyond this profile, which a browser uses, and the engine cannot tell
which. Its one answer to both is a refusal, "not valid or not supported in this profile": a value that does not match
its grammar of a known property (`vertical-align: -webkit-baseline-middle`, `color: 12px`), also after `var()` substitution; a selector or
media query that does not parse; an unknown at-rule; a media feature it does not evaluate; an `@supports` condition it
cannot answer as Chromium. Valid CSS the engine does not implement is refused as before. A refused declaration that
would win is skipped, so the next one applies, as in a browser that does not know the value. So the engine refuses
what it cannot read and never takes, without a diagnostic, a value Chromium drops.

The reference is Chromium 159 (`tools/reference/chromium/computed-style`): its verdicts on the web-platform-tests
cases and `getComputedStyle` of every registered property on every element of a corpus, measured unrendered. The
comparison writes the engine's computed values as getComputedStyle does (`UnitTests.Extensions.Documents.Html/
ComputedText.cs`): lengths in px, currentcolor as the element's colour, min-width and min-height auto as 0px, and a
number line-height as number × font size, the used value Chromium returns even unrendered. The engine keeps
Chromium's own values where Chromium computes one (`-webkit-center`, `-webkit-left`, `-webkit-right`), so no value is
mapped in the comparison.

Known limits of parsing and style resolution (also in the profile document):

- Refused, not implemented: quirks-mode documents; form controls that are drawn; the elements Chromium gives rules or
  a layout of their own (details, summary, marquee, option, optgroup, audio, canvas, embed, iframe, object, svg, math)
  and every element whose user-agent style is outside the profile (sub, sup, del, s, ruby, dialog …), also when it is
  not drawn (only a form control that is not drawn is accepted, with the engine's values: Chromium gives a hidden
  `textarea` its user-agent border and background, pinned in `FaithfulSubsetTests`); `noscript` (the parser runs with scripting off,
  Chromium with it on, so their trees differ); a script a browser would run and every event handler attribute, since
  the engine runs no scripts (a data block is accepted).
- `svg` and `math` are refused as elements, and the selector matching rules of SVG and MathML content (their own
  rules for names and attributes) are not built.
- `StyleComputer.Compute`, public for a caller that styles its own tree, throws `InvalidOperationException` when an
  element's parent was not computed first: a wrong order of calls, not input. `HtmlStyleResolver.Resolve` always
  computes in tree order.
- Template contents are not styled. The parser keeps `<template shadowrootmode>` a template; the style resolution
  refuses it, since Chromium 159 attaches a declarative shadow root there.
- Encodings: the HTML parser decodes UTF-8 and UTF-16. It refuses a `meta` element or an XML declaration that names
  another encoding, and bytes that are not UTF-8 with nothing declaring an encoding, which a browser would decode by a
  detected legacy encoding. Valid UTF-8 with no declaration is read as UTF-8, as Chromium 159 reads a local file; over
  HTTP Chromium would detect windows-1252 for it. Of two `charset` attributes on one `meta`, the last counts in
  the first 1024 bytes, as in Chromium; past them tree construction sees only the first (the tokenizer drops a
  repeated attribute). The CSS reader decodes UTF-8 and UTF-16; a style sheet in another encoding is read only when
  its bytes are ASCII, else refused.
- The parser follows Chromium 159 where it differs from the HTML Standard and the difference is cheap to take (a NUL
  in the data state, after `<` and in CDATA; U+FFFD and frameset-ok; `search` not special; formatting elements with
  `is`; a NUL in a processing instruction; the selectedcontent clone of script, object, iframe and embed; a UTF-16
  tail). It keeps the standard, a listed limit, where the input is rare and the tree is not styled: head elements
  inside `template` (cases `limit-hd6-*`); an HTML element named like a camel-case SVG element closed from inside SVG (case `limit-hd7-clippath`);
  fragment parsing in a `template`, `textarea`, `title` or `select` context, or in a foreign context (`math`, `mi`,
  svg `title` and `desc`; cases `limit-hd8-*`); an `<option>` opened inside an open `<selectedcontent>` (case `limit-hd10-selectedcontent`, behind the refused
  `select`; the clones the engine makes there are its own, neither the standard's nor Chromium's); white space after a
  row with an open formatting element in a template (case `limit-hd11-template-row`). Each is a case of
  `tools/reference/chromium/html-tree/cases.tsv`, pinned as still different; the foreign contexts and the clones of
  `limit-hd10-selectedcontent` are pinned by the engine's own tree (`ChromiumTreeTests`).
- No pseudo-elements but `::before` and `::after` with strings, `attr()` and counters (see **Generated text**), no `:has()`,
  `:lang()`, `:dir()`; selectors Chromium 159 rejects are invalid here too (the `s`
  attribute modifier, `:heading`).
- A computed `calc()` that keeps a length and a percentage is refused (the document model's length holds one of
  them); typed arithmetic and the math functions other than calc, min, max and clamp are refused; ex and ch need the
  caller's font metrics.
- A value of a feature outside v0 is refused without its grammar being checked, so input Chromium drops as invalid
  can be refused (never accepted), as can any value the grammar does not read (the refusal policy above).
- The caller's resolver gives bytes, no content type, so what it gives for a style sheet is read as CSS; Chromium
  applies only a resource served as text/css. An empty URL and the document's own address are an empty style sheet
  without asking the resolver, as in Chromium; for any other address a resolver gives null for what is not a style
  sheet (pinned: `FaithfulSubsetTests.What_the_resolver_gives_for_another_address_is_read_as_a_style_sheet`).
- Declarations in a subtree that is not drawn (inside display: none) are still cascaded, so their refusals count
  (pinned in `FaithfulSubsetTests`).
- Values the engine refuses because Chromium computes them by a rule it does not keep: a font size from a relative
  value below 6px (Chromium's minimum logical font size) and above 10 000px; a length past 2^24 px; orphans and
  widows past 32 767; a hue past 2^24 degrees; a `none` colour component; `overflow` visible beside a scrolling axis
  (it computes to auto); `zoom` other than 1, a named animation (also a value that may name one: a `var()` or
  `env()` in `animation`, a keyword named twice), `resize`, `scrollbar-gutter`, `-webkit-user-modify` other than
  read-only and `will-change` that makes a layer (each changes Chromium's printed rendering, measured); a font size
  above 0 and below 2e-7px (Chromium computes 1e-7px as 0px); a cycle of `var()` references and a `!` inside a
  `var()`; selectors Chromium matches by its own rule (an upper-case `OF`, An+B of 2^30 or more, an escaped `*`).
- HTML Chromium styles by a rule the engine does not keep (each measured): a Content-Security-Policy `meta` in head; a
  color-scheme `meta` other than normal or light; `autofocus`; a `charset` other than utf-8 on a link; `align` on html, head and body;
  an img with alt text and a size whose image is not there (Chromium shows the alt text inline, and the size computes
  to auto); `fencedframe` and `geolocation`. An inline img whose image is not there and that has no alt text gets
  Chromium's values: its width, height and aspect-ratio compute to auto, unless it has both sizes, or an aspect-ratio
  and one of them. Whether an image is there, style resolution decides by its signature only: the bytes start as a PNG or a
  JPEG file. Whether they decode is checked where the image is read, in box generation.
- `-webkit-left`, `-webkit-right`, `-webkit-center` (from align attributes and the caption) must align descendant
  blocks as well as text; `border-style: inset` and `outset` (hr, table border) are drawn in two shades by Chromium;
  `overflow: hidden | clip` (hr, img) clips; `aspect-ratio: auto` with a ratio (the width and height attributes of
  img) gives a ratio to an element that is not replaced; `unicode-bidi: isolate` is accepted as it changes nothing in
  left-to-right text. Box generation (next section) aligns text with the `-webkit-*` values and places a block child
  narrower than its parent at the start, the middle or the end by giving it the auto margins of the value, unless one
  of its own horizontal margins is auto (`HtmlBoxGenerator.AlignedByParent`; Chromium 159, cases `al-*`; plain
  `center` and `right` move no block), refuses a table that is not `width: 100%` and a block-level image in a parent of
  `-webkit-center` or `-webkit-right` (Chromium places them too; case `al-table`), draws `inset` and `outset` borders on
  block boxes in two shades as Chromium does (refused on table parts), refuses `overflow: hidden | clip` on a block box
  but `hidden` on one with no children (hr), and `aspect-ratio` with a ratio on a block box, and draws `isolate` as
  `normal`.
- The code front-end keeps its own cascade (`Fluent/Cascade.cs`: own style, shared style, table cell
  defaults, inherited) with its own initial values and its own list of what inherits, beside the property registry
  the HTML front-end reads. The facts both hold, the initial font size (12pt) and the heading sizes (2, 1.5, 1.17, 1,
  0.83 and 0.67 em), are tied by `UnitTests.Extensions.Documents.Architecture/FrontEndFactsTests.cs`; the rest is not
  tied: box generation reads the registry for the HTML front-end only, and a later package ties the code front-end to
  it.

## HTML front-end: box generation

```
StyledHtmlDocument ──HtmlBoxGenerator.Generate──▶ HtmlBoxes (StyledDocument + FontSet) ──DocumentLayout.Run──▶ PageDocument
HTML text ──HtmlRendering.ToPages / ToPdf / ToPng (composition package)──▶ the same, in one call
```

Every `HtmlRendering` entry returns its output beside the diagnostics of parsing, style resolution and box generation
(`HtmlRendered<T>`), so under `UnsupportedPolicy.Warn` a caller sees each refusal and what was left out or changed for
it.

Box generation produces the same `StyledDocument` the code front-end produces; layout knows no HTML. It sets
Chromium's policies (`HtmlBoxGenerator.ChromiumProfile`: `MonolithicOverflow.Slice`, `EmptyRowParts.Allow`,
`FontMetricRounding.WholePixels`, `SplitLineHalves.AtLeastOnePixel`, `TableEndOverflow.ContinuesOnNextPage`,
`BodyClip.BodyArea`, `CellsBesideSlices.Below`, `CutRowAlignment.TopOnEveryPage`, `RepeatedHeaderRows.WhereContentIsLaidOut`, `SliceRestEnd.AtLineCentre`, `InlineBoxSnapping.WholePixels`, `MarkerSnapping.WholePixels`, `InkGapBand.AtUnroundedLine`, `LineBreakRules.Chromium`). It draws `display: block`, `inline` and `none`, tables with collapsed borders and, on one page, with separated borders, text,
the box properties of block boxes and the page size and margins; every other computed value is refused by name.

Where each rule lives:

| Rule | Place |
| --- | --- |
| block, inline and none; anonymous block boxes (CSS 2.1 §9.2.1.1); white space between blocks makes no box (§9.2.2.1); roles (h1–h6, p); the walk with an explicit stack; ids in pre-order; the nesting limit | `Html/Boxes/HtmlBoxGenerator.cs` |
| white-space collapsing across inline element boundaries (CSS Text 3 §4.1.1) | inline layout (`Typesetting/WhiteSpaceCollapsing.cs`), for both front-ends: box generation hands the text on as written, and each inline element starts with an empty run in its style, which carries its line height (CSS 2.1 §10.8.1) |
| which computed values are drawn, and every refusal | `Html/Boxes/BoxProperties.cs`, one row per registry longhand |
| font matching: `@font-face` (TrueType, through the resolver, loaded when first needed), then the caller's fonts; first family with a face; exact weight and style. A generic family is the family the caller maps it to (`GenericFamilies`: `Standard`, `Serif`, `SansSerif`, `Monospace`), looked up as a written name; one the caller does not map is refused, as is a list that runs out. The initial value is the registry's one value, which `initial`, `inherit`, `unset` and `revert` pass on as it is: the name "Times New Roman" (an `@font-face` rule or a caller's font of it), then `Standard`; a written "Times New Roman" is a name like any other. Equal to Chromium is measured for the written-out family (cases `gf-*`); that a mapping prints exactly as the written-out family is shown page model by page model (`GenericFamilyTests`) | `Html/Boxes/FontMatcher.cs`, `Html/Boxes/GenericFamilies.cs` |
| `@page`: size and margins of rules without a selector, Chromium's rounding of the page | `Html/Boxes/PageRules.cs` |
| line height in Chromium's layout unit (a length rounded to 1/64 px, a number times the font size floored to it) | `HtmlBoxGenerator.LineHeightOf` |
| `font-variant-numeric`, `font-feature-settings`: the feature tags of a text | `HtmlBoxGenerator.FeaturesOf`; the tags in `Core/OptionalFontFeatures.cs` |
| `letter-spacing`, `word-spacing`: the computed lengths, the characters refused in letter-spaced text | `HtmlBoxGenerator.FaceStyleOf` (`SpacingOf`), `HtmlBoxGenerator.RefuseUnspacedCharacter` |
| `vertical-align` on inline text: the baseline shift in Chromium's layout unit, summed over nested elements; the shapes refused | `Html/Boxes/HtmlBoxGenerator.BaselineShifts.cs` (`OpenShift`, `OwnShift`) |
| `text-transform`: case mapping per text node, capitalize's word starts, the refused letters | `Html/Boxes/TextTransforms.cs`; the character before a text in `HtmlBoxGenerator.Transformed` |
| margins and padding in Chromium's layout unit (cut toward zero to 1/64 px) | `HtmlBoxGenerator.LayoutUnits` |
| tables: the parts, their structure, column sizes, spans; what the model's table cannot show | `Html/Boxes/TableBoxes.cs`; the values in `Html/Boxes/TableProperties.cs` |
| lists: list elements and items, the numbering, each label's text, items outside a list element | `Html/Boxes/HtmlBoxGenerator.Lists.cs` |
| links inside the document: an `a href="#…"` leads to the element the HTML Standard's "indicated part of the document" names (an empty fragment and `top` in any case: the top of the document, the root's box; else the first element with that `id`, else the first `a` with that `name`, then both again with the fragment percent-decoded), also under a `base`; its node is the element's box, its link group, or for another inline element a span group made only for it; the links get their nodes when the tree is built (`LinkTargets`), so a link may come before its target; a name without a target is refused at the link | `Html/Boxes/HtmlBoxGenerator.Targets.cs` (THE RULE FOR A LINK INSIDE AN HTML DOCUMENT), `Html/LinkUrls.cs` (`Fragment`, `PercentDecoded`), `DocumentModel/LinkTargets.cs` |
| languages: an element's language (HTML Standard §3.2.6.2: `xml:lang` in the XML namespace, else `lang`, else the parent's) where it differs from its parent's, without regard to case, goes on its box, or for an inline element on a span group made for it (an `a href`: its link group); written as given when THE RULE FOR A LANGUAGE TAG accepts it (BCP 47 well-formed, at most 64 characters), else, and for the empty tag, refused at the start tag (`Documents.Html.Unsupported.Language`) and not written: no language is guessed | `Html/Boxes/HtmlBoxGenerator.Targets.cs` (THE RULE FOR AN ELEMENT'S LANGUAGE IN HTML), `Core/LanguageTags.cs`, `Render.Pdf/Tagging/StructureObjects.cs` (`Languages`) |
| links: an `a` with `href` inside a line is an inline group with the link role around its content, its empty run first (so the line height is as without the link); the URI by THE RULE FOR A LINK'S URL IN HTML (white space removed as the URL Standard's basic URL parser removes it, a relative URL resolved by RFC 3986 §5.2 only against an `http` or `https` base, the scheme in lower case, the C0 controls, space, `"`, `<`, `>`, U+007F and every character beyond ASCII percent-encoded as UTF-8, the shared part of the URL Standard's percent-encode sets, §1.3), then THE RULE FOR A LINK'S URI of the model, the only rule on schemes; the description by THE RULE FOR A LINK'S DESCRIPTION (`title`, text, an image's `alt`, the URI); refusals at the start tag (`Documents.Html.Unsupported.Link`) | `Html/LinkUrls.cs`, `Html/Boxes/HtmlBoxGenerator.Links.cs`; `Core/LinkUris.cs`, `DocumentModel/LinkDescription.cs` |
| table header cells: a `th`'s scope by THE RULE FOR A HEADER CELL'S SCOPE IN HTML (`scope` row or rowgroup heads the row, col or colgroup the column, in any ASCII case; else a `th` in a `thead` or in a row of `th` only heads its column, any other its row); the `headers` attribute is not read | `Html/Boxes/HtmlBoxGenerator.HeaderScopes.cs`; `Core/TableHeaderScope.cs` |
| document metadata: the title from the first `title`, the author and the description from the first `meta` with that `name` (any ASCII case) and a content not empty after stripping, by THE RULE FOR A DOCUMENT'S METADATA IN HTML; a text that THE RULE FOR A DOCUMENT'S METADATA TEXT does not accept (an author or description past 4 096 characters, a control character or one XML does not allow) refused at the `meta` or the `title` (`Documents.Html.Unsupported.Metadata`) and left out; no other `meta` name is read | `Html/HtmlMetadata.cs`, `Core/MetadataTexts.cs` |

**The refusal table.** `BoxProperties.Rows` holds one row per longhand of the property registry: what is drawn, and
where a value has no effect, the condition. A value is refused (`Documents.Html.Unsupported.Value`, at the element's
start tag, with the property and the value) only where it would change the print. In short:

| Properties | Drawn | Refused |
| --- | --- | --- |
| `display` | `block`, `inline`, `none`, `list-item` (see **Lists** below), `table` and its parts, the caption among them | every other type |
| `border-collapse` | `collapse` and `separate` (the initial value, and HTML's) on a table; a table with separated borders breaks over pages, sliced | a table with separated borders that breaks with a cell over several rows across the break, content sliced in a cell, `box-decoration-break: clone`, or past the page end (by layout, `Documents.Layout.TableBreak`, at the table's line): see **Tables** |
| `border-spacing` | whole CSS pixels on a table with separated borders; any value with collapsed borders (no effect) | other lengths on a table with separated borders |
| table width, column widths, `table-layout` | the table at `auto`, a length and a percentage; lengths and percentages of column elements, of cells and of column groups without column elements; `table-layout: fixed` at a width other than `auto` (at width `auto` the table is laid out automatically, as Chromium does) | some percentages beside other widths, a width on a column group with column elements, a cell width over several columns in the fixed layout: see **Tables** |
| margins | lengths of 0 or more; horizontal `auto` on a block box with a width shares the width it leaves (`BoxStyle.AutoMargins`), else 0; on an inline box the vertical ones have no effect | negative, percentage, calculated |
| padding, border widths | lengths on a block box and on an inline box (border widths in whole pixels, as the style sheet snaps them) | percentages |
| border styles and colours | `none`, `hidden`, `solid`; `inset` and `outset` on a block box that is no table part (`BorderSide.Style`; layout paints the two shades, `BorderShades`, and cuts the corners, cases `bs-*`, `hr-*`); solid sides of more than one colour, cut at the corners by the same rule (`PagePainter`, cases `bs-solid-*`; a border of one colour stays four rectangles); colours of alpha 1; anything where the width is 0 | `inset`, `outset` on a table or a part of one, and inset beside outset sides on one box; `dotted`, `dashed`, `double`, `groove`, `ridge` (by the registry); other alphas |
| `background-color` | alpha 1 on a block box, a table in both border models included, and on an inline box, also `currentcolor` where `color` has alpha 1 (case `bg-currentcolor`); transparent anywhere | on the root or body element (`CanvasBackground`: Chromium paints it on the page, the model has no page background); other alphas |
| `border-radius` and its four longhands | one length or percentage per corner on a block box, an inline box, an inline-block, a list item, a table and a table cell, with `overflow: visible`, and a border of one width, one colour and solid on all four sides, or none (`BoxStyle.BorderRadius`, `InlineBoxStyle.BorderRadius`; layout's `RoundedBox`: each quarter as quadratic parts of equal angle written as cubics, 2, 4, 8 or 16 by the radius as Chromium writes them, the radii scaled by one factor where they pass a side, a border as one ring under the even-odd rule, the background to the border's centre line, on an inline box to its outer edge; a box over a page break square where it is cut, an inline box over lines rounded only on the sides its part holds; a table in the collapsed border model keeps square corners, as Chromium; cases `br-*`, `bri-*`) | elliptical corners (`/`, or two values on a longhand); on an image, a row, a row group, a column, a caption, a list marker or a page-margin box; on a collapsed table with a background; with `overflow` other than `visible`; beside sides of different widths, colours or styles; at layout, a rounded box with a border that a page break cuts (`Documents.Layout.RoundedBorderBreak`, at the line and column of its element, case `br-break-refused`) and a rounded inline box with a border that a line break cuts (`Documents.Layout.RoundedBorderLineBreak`) |
| `border-style: dashed` | on a block box (`display: block`) beside visible sides of the same width and colour, solid or dashed (`BorderStyle.Dashed`; layout's `DashedBorder`, THE RULE FOR A DASHED SIDE: dashes of 3w and an ideal gap of 2w below 3 px, 2w and w from 3 px; of ⌊(L + g)/(d + g)⌋ and one more the count whose gap lies nearer the ideal gap, flush at both ends, the side along the whole edge of the border box on whole pixels; one filled path of rectangles per dashed side, top, bottom, right, left, then the solid sides; each part of a box over a page break dashed along its own length; cases `bd-*`, 47 sides) | on an inline box, an inline-block, a list item, an image, a table and its parts (the table's own lines are drawn solid); beside sides of another width, colour or style; with `border-radius`; at layout, a side shorter than two dashes and a gap (Chromium strokes it as a solid line) and one of more than 1,365 dashes (`Documents.Layout.DashedBorder`); `dotted`, `double`, `groove` and `ridge` are refused as not drawn yet |
| `width`, `min-width`, `max-width`, `box-sizing` | on a block box a length or a percentage, for the content or the border box (`BoxStyle.SpecifiedWidth`, `MinWidth`, `MaxWidth`, `BoxSizing`; layout: `InFlowChild.Horizontal`, CSS 2.1 §10.3.3, §10.4); any on an inline box; on an image a positive `width`; on a table part what **Tables** says | calculated and intrinsic sizes; `min-width` and `max-width` on a table part or an image; a size on a box inside a table cell or a page-margin box (`Documents.Input.Unsupported.Size`, by the model check: the intrinsic widths of a sized box are not built); `border-box` on an image with padding or a border |
| `height`, `min-height`, `max-height` | on a block box a length, for the content or the border box, and a `height` percentage of a parent whose height is a length in a content box, or `auto` (`BoxStyle.SpecifiedHeight`, `MinHeight`, `MaxHeight`; layout: `BlockSizes`, `SlicedBox`, CSS 2.1 §10.5–10.7; the height the pages before showed is carried in the box's break token); any on an inline box; on an image a positive `height`; a length `height` on a table, a row or a cell (see **Tables**, heights) | calculated and intrinsic sizes; another percentage height; a percentage `min-height` or `max-height`; a percentage `height` on a table part, a `height` on a row group or a caption, a `min-height` or `max-height` on a table part, a height on a box inside a table cell or a page-margin box (`Documents.Input.Unsupported.Size`); content that goes on past a page break after the box's height ended (`Documents.Layout.OverflowAcrossPages`) |
| `aspect-ratio`, `overflow-*` | their initial value; any on an inline box (they do not apply); on an image `auto` with a ratio (the natural one) and any `overflow`; `overflow: hidden` on a block box with no children and a border, padding or height that is not 0 at its top or bottom (the clip covers nothing, and its margins do not collapse through it: hr, cases `hr-*`) | other values on a block box |
| `caption-side` | `top` and `bottom` on a caption; no effect on another box | other values (by the registry) |
| `box-sizing` on a table part | both values, on a table or a cell with a height (see **Tables**, heights) | `content-box` on a table with a height; `border-box` on a cell with a height in a table with collapsed borders |
| `empty-cells` | `show`; `hide` with separated borders: a cell without content, of white space that collapses or of comments paints no border or background of its own and keeps its size, the background of its row, row group, column or column group still painted under it; a row of only such cells keeps its height and spacings (cases `tm-empty`, `tm-row`, `tk-empty`: a no-break space and an empty inline element are content); no effect with collapsed borders (`tm-collapse`) | `hide` on a cell of only elements that are not displayed or of white space that is preserved |
| `list-style-type`, `list-style-position` | the twelve counter styles the registry accepts (`disc`, `circle`, `square`, `decimal`, `decimal-leading-zero`, `lower-roman`, `upper-roman`, `lower-alpha`, `upper-alpha`, `lower-latin`, `upper-latin`, `none`), `outside`; no effect on a box that is not a list item | `inside`, `list-style-image` other than `none`, other counter styles and strings (by the registry); a `::marker` declaration other than `color`, `font-weight`, `font-style` and a `content` of strings (refused at it) |
| outline properties, `color-scheme`, `print-color-adjust`, `unicode-bidi`, font synthesis | every value: no effect here (outline-style none, light print, backgrounds printed, left-to-right, no synthesis) | — |
| `color` | alpha 1; any on an element without text of its own | other alphas where text is drawn |
| `white-space` and its longhands `white-space-collapse`, `text-wrap-mode` | `collapse`, `preserve`, `preserve-breaks`, `break-spaces`, `wrap`, `nowrap`, as the text style of the element's text (`TextStyle.WhiteSpaceCollapse`, `TextStyle.TextWrapMode`; the text goes to the model as written, line feeds and all) | `preserve-spaces`, `discard` (by the registry); a tab where spaces are preserved (`preserve`, `break-spaces`: tab stops are not built), at its text with its offset; white space between block boxes that its mode preserves |
| `text-decoration-line`, `text-decoration-color`, `text-decoration-style`, `text-decoration-skip-ink` | every line and combination, applied to the element's text and the text of every element inside it, through block boxes, not into an image: the parent's lines, then the element's own in the order underline, overline, line-through, each in the element's font and its decoration colour (`currentcolor` its `color`; `TextStyle.Decorations`); `solid`; `auto`, `none` from the element the text lies in (`TextStyle.DecorationSkipInk`) | a decoration colour of another alpha than 1; a text with more than 16 lines (at the start tag of the element it lies in); `blink`, `spelling-error`, `grammar-error`, other styles, a thickness, an underline offset or position other than `auto` and `skip-ink: all` (refused by the registry) |
| `vertical-align` | `baseline`; any on a block box; on an inline element that is not an image `super`, `sub`, a length and a percentage (of its own line height), as the shift of its text's baseline in Chromium's layout unit (`TextStyle.BaselineShift`; `super` the parent's font size in 1/64 px divided by 3, `sub` by 5, each cut to 1/64 px plus 1 px; a length or percentage cut toward zero; cases `va-*`); laid out by THE RULE FOR A SHIFTED RUN ON THE LINE; on a table cell `top`, `middle`, `bottom` and `baseline` (`VerticalAlign.Baseline`), as Chromium prints it: each baseline cell's content at its own top, whatever the font sizes and paddings of the row, and the row as tall as the cells would be with their first baselines on one line (cases `tv-baseline-*`; a browser window aligns the baselines) | `text-top`, `text-bottom` (by the registry); `top`, `middle`, `bottom` on an inline box; any other value on an image; at the element's start tag: a shifted element inside another inline element (Chromium paints the outer element's text at a whole pixel) and one inside text with a decoration from around it (Chromium draws that line on the outer baseline; case `va-nested`); an image or a `br` inside a shifted element |
| `box-decoration-break` | `slice`; `clone` on a box without border, padding or background (on an inline box, without horizontal margins either) | `clone` where it would draw |
| an inline box (an inline element with a background, border, padding or horizontal margin) | a group with a box (THE RULE FOR AN INLINE BOX IN HTML), on one line or sliced over lines and pages, also an empty one (alone in a paragraph too), nested ones, `mark` (its yellow background), `code` and `kbd` with a font family that resolves, links with a box of their own, inside a box or around one, images inside a box | a box broken at a soft hyphen, and one on a line that starts a later page and reaches above its page area (`Documents.Input.Unsupported.InlineBox`, at layout, at the element); an image inside both a box and a link (`Documents.Html.Unsupported.InlineBox`, at the image) and an empty link with a box of its own (`Documents.Html.Unsupported.Link`, at the link); an empty box alone in a paragraph with a vertical padding or border and no left or right edge; rounded corners (by the registry) |
| `font-variant-numeric`, `font-feature-settings` | `normal`, `lining-nums`, `oldstyle-nums`, `proportional-nums`, `tabular-nums`, `ordinal`; the tags `lnum`, `onum`, `pnum`, `tnum`, `ordn` on or off, over the variant (`TextStyle.FontFeatures`, applied by the shaper as the font's lookups say; cases `fn-*`) | `diagonal-fractions`, `stacked-fractions` (Lato's `frac` is a contextual substitution the shaper does not apply), `slashed-zero` (no font of the cases has one), other tags and values (by the registry) |
| `letter-spacing`, `word-spacing` | `normal` and a length, negative too, as the computed length (`em` of the element's own font size) in the text style (`TextStyle.LetterSpacing`, `TextStyle.WordSpacing`), added in layout (THE RULE FOR LETTER AND WORD SPACING); `0%` of word-spacing as zero | a percentage (by the registry); in letter-spaced text a combining mark or a format character (soft hyphen, joiners), at the text with its offset; a spacing on a page-margin box |
| `text-transform` | `none`, `uppercase`, `lowercase`, `capitalize`: each text node mapped in box generation, before white space is collapsed (`TextTransforms`): Unicode's simple case mapping of each character, with SpecialCasing.txt's Turkish and Azerbaijani i, ı and İ and its Final_Sigma; capitalize titlecases a letter after anything but a letter, a digit, connector punctuation or an apostrophe after a letter, looking back one character into the text before it (cases `tt-*`: the print's text is the mapped text) | `full-width`, `full-size-kana`, `math-auto` (by the registry); at the text, with its offset: a letter Chromium maps to more characters (ß, ﬁ, ŉ, İ in lowercase outside Turkish, a first letter without a capital of its own in capitalize), Greek under `el` and Lithuanian, Dutch ij in capitalize, a character whose word-boundary class is not measured (capitalize: other scripts, marks, modifier letters, middle dots), a sigma beside a mark; in a page-margin box (inherited from the root element) |
| `font-kerning` | `auto`, `normal` (Chromium kerns with both: cases `h-kerning-*`) | `none` (refused by the registry) |
| break properties, `orphans`, `widows`, `text-align`, font family, size, weight and style, `line-height` | every value (`avoid-page` as `avoid`; `break-after: page` as a forced break before the next box, none after the last box, as Chromium prints it; a forced break on a table row, a row group or a cell, or on the first or last block of a cell, as one before or after its row (THE RULE FOR A FORCED BREAK BEFORE A ROW, `Layout/Tracks/TableBreaks.cs`; cases `tb-row-*`, `tb-group*`, `tb-cell*`), not taken in a header group, below header rows alone (no caption above them), inside the table's footer group kept together (at any depth) or inside an inline-block, as in Chromium's print (`tb-header-ignored`, `tb-footer-ignored`, `tb-footer-source`, `tb-footer-deep`, `tb-inline-block`); one before the first row of a table whose caption is at the bottom moves the table (`tb-caption-bottom`); one before the first block of a list item moves the item with its marker (`tb-list-*`)) but a font size of 0 | a font size of 0; a family without a face (`Font`); a forced break between two boxes inside a table cell, also on a row of a table in a cell (`Unsupported.Value`, at the element that asks for it; Chromium cuts the row there: `tb-cell-inside-refused`, `tb-cell-after-refused`, `tb-nested-refused`); in layout (`Documents.Layout.TableBreak`, at the row, group or cell that carries the break): a forced break before a row that a cell of an earlier row spans (`tb-row-span-refused`) and one before the first body row below a caption at the top, also below header rows and from the caption's `break-after` (`tb-caption-refused`, `tb-caption-after-refused`, `tb-caption-header-refused`) |
| the properties supported only at their initial value | the initial value | any other (the registry already refuses it) |

**Lists** (`Html/Boxes/HtmlBoxGenerator.Lists.cs`; CSS Lists 3, HTML Standard §4.4.5–§4.4.8, §15.3.7). A `ul`, `ol`,
`menu` or `dir` at `display: block` is the model's list (tagged `L` with the `ListNumbering` of its own
`list-style-type`; an empty one is a plain block), each child of `display: list-item` one of its items (`LI`), with its
label (`Lbl`) and its body (`LBody`, the item's content). The front-end computes each label: the `list-item` counter
(CSS Lists 3 §4.6), counted in one pass before the boxes are built, instantiated by every list element and by an item
with no counter in scope, whose scope runs on through the following siblings (case `li-div-list-item`: "2." and "3." on
`div` items after a disc one); `ol start`, `ol reversed` (from the number of items down) and `li value`; the text in the
item's `list-style-type` with the suffix ". " (CSS Counter Styles 3 §6.1: `decimal` with "-" before a negative number,
`decimal-leading-zero` padded to two with the sign counted, the alphabetic styles from 1 and the roman ones from 1 to
3999, `decimal` outside those ranges; cases `li-counter-styles`, `li-types`, `li-ol-attrs`; `li-types` is equal to Chromium's
print, its two widest upper-roman labels a case of their own, `li-types-wide`); a disc, circle or square
for the symbols, whose tag carries U+2022, U+25E6 or U+25AA; no label for `none` (the item still counts, case
`li-none`). The label is in the item's own font, size and colour, not its first line's (case `li-font`). An item
outside a list element (a bare `li`, case `li-bare`, or a `div` of `display: list-item`) draws as in a list; each run
of such items among siblings is wrapped in a list box without margin or padding, tagged `L` with the first item's
numbering, as PDF has no `LI` outside an `L`. Refused (`Documents.Html.Unsupported.List`, at the start tag): a child
of a list element that is not a list item (text too); a `start` or `value` beyond a 32-bit integer, or a number that
leaves it; `value` in a reversed `ol`, or outside an `ol` where its list shows numbers; an item outside a list element
that a list's counter would number (inside a list's item, or after a list among its siblings), or whose number would
continue the counter of an item with another parent; the marker of an item with text decorations. Lists deeper than
16 or longer than 10 000 items fail under both policies. The style sheet refuses `list-style-position: inside`
(case `li-inside`), `list-style-image`, the `::marker` declarations the marker does not draw (below) and writes to the
`list-item` counter (**Counters**); layout
refuses a label left of the sheet (`Documents.Layout.MarkerOutsideSheet`, cases `li-marker-sheet`, `li-types-wide`).

**Generated text** (`Css/Cascade/StyleComputer.PseudoElements.cs`, `HtmlStyleResolver.Generated`; CSS Pseudo 4 §4.1, CSS
Generated Content 3 §1). A rule whose selector ends in `::before` or `::after` (or `:before`, `:after`) matches the
element the selector matches without it, never the element itself; its declarations are cascaded as an element's
(origin, layer, specificity counting the pseudo-element, order), inheriting from the element's computed style. A
`content` of strings and `attr(name)` (the attribute's value, empty when it has none; case `gc-attr`) makes an inline
box of that style, the first or the last child of the element, with one text per item of the `content` (Chromium rounds
the width of each item up to its layout unit on its own: cases `gc-counter-styles`, `gc-items-kern`): in the same inline
formatting context, so white space collapses across the items and the join (cases `gc-string-space`, `gc-items-kern`),
the items are shaped together (kerning and ligatures across them), the join is no break opportunity
(`gc-string-nobreak`, `gc-items-break`), and text decorations apply as to an inline element. With `display: block` it
is a block box instead, the first or the last child box of the element, whose own text then lies in anonymous boxes
around it (cases `gc-block-anonymous`, `gc-block-break`): its margins collapse as any child's, and it has its padding,
border, background and alignment (`gc-block-margins`, `gc-block-box`); it is tagged as a `Div` of the element, as the
anonymous boxes are, and one without text (`content: ""` with a border, a rule under a heading) is an artifact. Its runs are `TextRun.Generated`, at the line of the `content`
declaration; tagged as real text of the element, in reading order (Chromium's text layer has them so). Nothing is made,
and nothing is said, for `content: normal`, `none`, no `content`, a CSS-wide keyword or `display: none`, nor on `img`
and `br` (case `gc-nothing`: Chromium draws nothing there either), so `*, *::before, *::after { box-sizing: border-box }`
costs nothing, and a pseudo-element of `display: none` reports nothing of what it declares. Refused at the declaration
(`Documents.Css.Unsupported.GeneratedContent`), and the text left out: `counter(page)` and `counter(pages)` (a browser
prints 0 outside the page-margin boxes), a counter style other than the 12 of `list-style-type` (`@counter-style`,
`symbols()`, a string), the quote keywords, `url()` and the other images, `attr()` with a type or a fallback, the
alternative text after `/`, `var()` and `revert`; `display` other than `inline`, `block` and `none`; a block one on an
element that is not a block (Chromium breaks an inline element's lines around it: case `gc-block-span`); on an inline
one a margin, padding, border or background (they need inline boxes); a position or a float that differs from what an
inline child of the element has without it; the pseudo-elements of `table`, its row groups and rows (Chromium draws them in an anonymous cell), of a
list element (its children are its items here) and of the other void elements. A `::marker` rule (cascaded the same
way, on a list item) gives the marker its `color`, `font-weight` and `font-style`, a shape as a number (cases
`gc-marker-color`, `gc-marker-weight`), and a `content` of strings replaces the marker's text, right-aligned as a
number, also in place of a shape (`gc-marker-content`); its other declarations are refused at their place (a larger
`font-size` makes the item's first line taller in Chromium: case `gc-marker-font`), and so are a counter or `none` in
its `content`. `::first-line` and `::first-letter` stay refused at their selector. Text past the limits below is refused, never cut. The `content` of
page-margin boxes keeps its own grammar (`ContentValue.Parse`): a document's counter is refused there (Chromium 159
prints 0 for it on every page, measured). A refusal raised in box generation inside generated text (a character, a
font) names the style sheet of the `content` declaration.

**Counters** (`Html/Boxes/HtmlBoxGenerator.Counters.cs`; CSS Lists 3 §4). `counter-reset`, `counter-increment` and
`counter-set` on elements and on `::before` and `::after`, read by `counter(name[, style])` and `counters(name, string[,
style])` in their `content`, in the 12 styles of `list-style-type` (`disc` U+2022, `circle` U+25E6, `square` U+25A0,
`none` nothing; roman and alphabetic fall back to decimal outside their range). One walk in document order after the
lists' numbering, with an explicit stack: an element sees its parent's counters and those of its previous sibling whose
name the parent has none of (cases `gc-counter-scope`, `gc-counter-implicit`); then reset (in place of a previous
sibling's counter of the name, else nested), increment, set (case `gc-counter-order`), an increment or set of a counter
it does not see making one at 0; then its `::before` (its own counter properties, then its content), its children, its
`::after`. Reading a counter it does not see makes one at 0 on the pseudo-element. `display: none` counts nothing
(`gc-counter-hidden`). `list-item` is read as the lists number their items (`gc-counter-list-item`), never written:
`counter-*` of `list-item` is refused. A value beyond 32 bits is refused at its declaration (`Documents.Css.Unsupported.Value`),
and so is a count that leaves them (`Documents.Html.Unsupported.Counter`, the counter kept at the bound as Chromium
prints it; case `gc-counter-bound`).

Elements whose rendering no property says are refused by their own rule (`Documents.Html.Unsupported.Rendering`):
`wbr`, `q`. A `br` is the model's forced line break, the line separator U+2028, in its own text style (a block-level
`br` is refused); Chromium adds no line for a `br` that ends a block's content and an empty line for one that starts it
(cases `hb-*`). A block-level `img` is a box of the image algorithm: its file from a `data:` URL or through the resource
resolver against the document's base URL, its computed width and height (the attributes are presentational hints), its
alt text as the figure's description and an empty alt as decorative (case `hi-attributes`); an image that does not come
or does not decode is refused (`Rendering`), and so is a width and a height in another ratio than the image's own, which
Chromium stretches the image to, and the HTML front-end does not ask for that yet (`ImageFit.Stretch`; `Value`, case `hi-stretch`). An `img` inside a line of text (`display: inline`) is the same image box
among the runs, at its place, with its margins, padding, border and background, and the text style of the element it lies
in, so it wraps as that element's text (cases `hi-inline`, `ii-baseline`); `vertical-align` other than `baseline` and a
break property other than `auto` on it are refused at its start tag, and so is `display: inline-block` on it. An element
with `display: inline-block` is a box among the runs too, made as a block box is made (its content a block formatting context:
blocks in flow, or its own lines), an atomic inline whose last line's baseline sits on the line's baseline and whose width is
its shrink-to-fit width, limited by its `width`, `min-width` and `max-width` (cases `iblk-*`); the text of each of its lines is
drawn from that line's own top rounded to a whole pixel, as Chromium draws it, so padding of a fraction of a pixel puts it up to
a pixel above or below the text of the line around it (THE RULE FOR A LINE INSIDE AN INLINE-BLOCK, `InlineBoxPixels`; case
`bri-iblk`); refused at its start tag:
`vertical-align` other than `baseline`, sizes in percent, break properties, one inside a link, an inline box, raised or
underlined text, a table inside one, and one inside two others (`MaxInlineBlockNesting`); refused at layout: one taller than a
page. The others are refused through their values: `abbr` with a title by its dotted underline (in style resolution). `sub` and
`sup` are drawn with `vertical-align` and `font-size: smaller` (the parent's size divided by 1.2; cases `va-elements`,
`va-sizes`); the HTML Standard's `line-height: normal` for them is left out of the user-agent style sheet, as Chromium 159 does
not apply it (case `va-decorated`). A block box inside an inline box is refused (`BlockInInline`), and so is a tree deeper than
`ModelLimits.MaxNestingDepth` (`TooDeep`, under both policies). A character in the text that is not drawn is refused
at its text, once per text with the first such character, its offset and their count (`Character`): a control character other than tab, line feed and carriage return (Chromium draws form feed
and U+0085 as a missing glyph), the line and paragraph separators (Chromium prints a space that does not collapse), a
noncharacter, half of a surrogate pair (cases `h-char-*`). Under `UnsupportedPolicy.Warn` a refused value is
replaced by the model's initial value of what it sets, a refused display type is laid out as a block box, and an
element refused by its own rule is left out (`HtmlBoxGenerator`, remarks).

**Tables.** A table element with collapsed borders (CSS 2.1 §17.6.2) becomes the model's table: a tracks box, its row
groups (`thead` the header group, repeated as the model repeats it; `tbody` a row group), their rows and the cells, at
one level of the model, with the structure roles of the elements (header rows without body rows are the table's
body, for PDF/UA). Borders of the table, groups, rows and cells go to their boxes, and layout resolves the conflicts;
cells keep padding, background and `vertical-align` `top`, `middle` or `bottom`; internal parts have no margins and
rows and groups no padding (§17.5), the table no padding (§17.6.2); `colspan` and `rowspan` are read by the rules for
non-negative integers, a row span ends with its group (HTML Standard §4.9.12.1); at a page break between rows the
engine splits the grid line there at its centre, its upper half ending one page and its lower half starting the next
(`BoxDecorationBreak.Slice`), each half a whole pixel at least, as Chromium prints it (`SplitLineHalves.AtLeastOnePixel`;
"Table breaks" under Known limits). A forced break on a row, a row group or a cell ends the page before its row, as
the break before a row that does not fit; a cell's `break-after` is its row's (Known limits, "Forced breaks in tables").
A footer group (`tfoot`) is drawn after the other row groups wherever it stands in the source; only
the first is the table's footer, a later one is a row group in its place (CSS 2.1 §17.2; Chromium's
`TableGroupedChildren`; cases `tf-after`, `tf-before`, `tf-head`, `tf-two`, `tf-top-border`, equal). The model's table
has no footer group, so its rows are the last body rows: the tagged PDF has them in a `TBody`, not a `TFoot`, and
Chromium's repetition of the footer on every page is not drawn (Known limits). Column sizes, as Chromium lays them out: in the automatic layout a
column element's length is the column's preferred width (`TrackSize.Preferred`) and a column without one is sized by
its content (`TrackSize.Auto`); in the fixed layout, which Chromium takes only for a table whose width is not `auto`
(`ComputedStyle::IsFixedTableLayout`; case `tl-fixed-width-auto`, where a 30 pt column element under
`table-layout: fixed` and width `auto` gets its content's width), a column element's length is an exact width
(`TrackSize.Fixed`) and the
columns without one share what is left (fill columns of weight 1). A table of width `auto` is as wide as its columns
need (`BoxWidth.Auto`), one of width `100%` takes its container's width (`BoxWidth.Stretch`), and one of a length
(`BoxWidth.Fixed`, its border box: HTML's user agent sheet gives a table `box-sizing: border-box`) is that wide, its
columns sharing it as at `100%`, in both border models and both layouts (cases `twd-table-wide`, `twd-sum`), and never
narrower than its columns' minimum: the content's min-content in the automatic layout, the fixed columns in the fixed one
(`twd-table-narrow` a and c, `twd-sum` c); a length wider than the container is refused (`ColumnsDoNotFit`). A cell's
length is of its content box (`BoxWidth.Fixed` on the cell; layout adds its padding and border, in the collapsing model
half of its lines) and sets its column (`TracksLayout.CellColumns`): in the automatic layout every row counts and the
column is a preferred one of the widest, or of a column element's length when that is wider (`twd-cell-row` a and b,
`twd-cell-two` a, `twd-cell-col` a and c); in the fixed layout only the first row counts (§17.5.2.1), a later row's width
is not read and a column element's length wins (`twd-cell-row` c and d, `twd-cell-two` b and c, `twd-cell-col` b); a cell
over several columns with a length asks it of them as its maximum in the automatic layout (`twd-cell-span` a and c).
Chromium floors these lengths to 1/64 px (200.1 pt prints 200.098 pt, `twd-fraction`); the engine keeps them, at most
0.016 pt apart. Refused (`Value`, at the cell or column element): a cell length over several columns in the fixed layout
(`twd-cell-span` b: Chromium's equal columns are what the width left out and the width shared both give, so the case
shows no rule), and in the fixed layout a cell length in a table with percent columns (not measured). A limit of the fixed
layout: a fill column is never narrower than its content's min-content width, where Chromium lets content overflow
it; the two agree while the content fits its column (cases `tl-fixed-fill-wide-word` and `a4-line-beside-lines`, a
200 pt word in the first of two columns of 137.625 pt in Chromium, listed; `HtmlListedDifferenceTests`: the columns'
widths are the whole difference). A table's percentage is of its container's width, its border box, floored to 1/64
px, and then a given width as a length is (`tpa-table`: 80% of 276 pt is 220.793 pt, in both border models and both
layouts). In the automatic layout a percentage on a `col`, on a cell (in any row) or on a column group without column
elements (for each column of its span, `tpa-colgroup`) makes a percent column (`TrackSize.Percent`, CSS Tables 3 §3.9.3):
its width is its percentage of the width the columns share (the table's width less its border, padding and all spacing
in the separated model, less the outer half lines in the collapsing one), floored to 1/64 px, never less than its
content's min-content (`tpa-full`, `tpa-length`, `tpa-fraction`, `tpa-sum` c and d); percentages past 100 in all get only
what is left (`tpa-sum` a, b: 60% and 70% are 60% and 40%); the width left goes to the columns without a width, else to
the length columns (`tpa-beside` c), and to the percent columns, in proportion to their percentages, only in a table of
percent columns alone (`tpa-full` e); a table of width `auto` is as wide as its percent columns need for their
percentages at their widest content and its other columns for their widest content in the percentage left, within its
container (`tpa-auto`; `tpa-sum` d: a column of 10% holding a word of 76.2 pt fills the container). No other column kind
does both, take a share of the table's width and widen a table of width `auto`, which is why it is a kind of its own.
Percent columns (a `col` of `width: <percentage>`, also over its `span`) are drawn in
the fixed layout of a table of any width, as Chromium sizes them (`SynchronizeAssignableTableInlineSizeAndColumnsFixed`):
a percentage is of the width the columns share, the table's width less its outer half borders in the collapsing model
(case `tp-outer-border`); percent columns alone grow or shrink in proportion to fill that width, whatever their sum
(`tp-sum-100`, `tp-sum-below`, `tp-sum-above`, `tp-thirds`); beside columns without a width each keeps its percentage
and those columns share the rest equally (`tp-beside-auto`); a span gives each of its columns the percentage
(`tp-col-span`). Each is a fill column whose weight is its share, so layout divides the width exactly where Chromium cuts
each share to 1/64 px and gives the last column the remainder (less than 0.012 pt per column). Refused at the column
element (`Value`): in the fixed layout a percent column beside a column of a length (Chromium widens the length
columns to what the percentages leave, `tp-beside-length`), and percentages of 100 or more beside a column without a
width (Chromium gives that column no width); in the automatic layout, not measured, percentages of 100 or more beside
other columns, a percentage beside another width in one column, a percentage on a cell over several columns and a cell
over several columns beside a percent column; a percentage on a cell in the fixed layout; a width on a column group with
column elements (case `tpa-colgroup-cols` shows it unused, not enough for a rule). A percent column, like a fill column, is never narrower than its
content's min-content width (the limit above). Refused (`Documents.Html.Unsupported.Table`,
or `Value` for a computed value): a table part outside its parent part, which CSS would wrap in anonymous table boxes
(§17.2.1); a table part on another element than its HTML element; a second caption, a block inside a caption, a width on
a caption, a header group after a row group; a group or table without rows or cells; overlapping cells; `rowspan=0`; more column elements than columns;
a column in which no cell starts; the percentages and cell lengths named above, a width on a column group with column
elements, a table width other than `auto`, a length and a positive percentage, a horizontal margin on a table (but `auto` at width `100%`, where it is 0); column borders. Under
`Warn` the refused part is left out, refused columns share the width equally, overlapping spans become single cells,
and a table without cells is an empty block.

**Heights.** A `height` on a table, a row or a cell is a least height (CSS 2.1 §17.5.3; `BoxStyle.TableHeight`), in both
border models. A row is as tall as the largest of its content, its own height and its cells' heights; a cell's height is
of its content box, its padding and border (with collapsed borders its halves of the grid lines) on top, or under
`box-sizing: border-box` with separated borders of its border box (cases `tg-row`, `tg-cell`). A table's height is of its
border box: the extra goes to the body rows without a height of their own or of a cell, in proportion to their heights;
header rows and rows with a height keep theirs; a height less than the rows' has no effect (cases `tg-table`,
`tg-table-small`). A cell's content keeps its alignment in the taller row. A row with cells aligned on the baseline
(`VerticalAlign.Baseline`) is at least as tall as those cells would be with their first baselines on one line: the largest
distance from such a cell's top to its first baseline plus the largest distance from a first baseline to the bottom of such
a cell that ends in the row (THE RULE FOR A ROW OF CELLS ALIGNED ON THE BASELINE, `Layout/Tracks/TableSegments.cs`). In
the rows of a table's body the content stays at the top, as Chromium prints it; in header and footer rows Chromium lines
the first baselines up and the engine does not yet (Known limits, "Cells aligned on the baseline in header and footer
rows"). A cell's first baseline is that of its first line, or of the
first row of a table that comes first (the largest first baseline of its cells aligned on the baseline, else the bottom of
its first cell's content); an empty cell takes no part, a cell over several rows gives its first row only the part above
its first baseline, and a row a page break cuts keeps that height over the break (cases `tv-baseline-*`). A cell over several rows that is taller than
them, by its content or by its own height, gives what it asks beyond them to its rows (THE RULE FOR A SPANNING CELL TALLER
THAN ITS ROWS, `Layout/Tracks/TableSegments.cs`): in equal parts to the rows after its first in which another spanning
cell starts; else to its rows with content and without a height of their own or of a cell of that row alone, in
proportion to their heights; else to its rows with content, in proportion; a row without content gets nothing, and where
every row it spans is empty the last one takes it; cells over the same rows (the same first row and the same number of
rows) share once, what the tallest of them asks (cases `tg-span-share`, `tg-span-share-separated`, `tg-span-rows-height`,
`tg-span-height`, `tg-span-overlap`, `tg-span-groups`, `tg-span-same-rows`). Where a page break cuts the rows of such a cell, the extra goes to
its last row instead (Known limits, "A spanning cell taller than its rows over a page break"; cases `tg-span-break`,
open, and `a4-image-rowspan`, listed). Each height, and each row's share of a table's
height, is floored to 1/64 px under `LengthRounding.SixtyFourthPixels` (`tg-fraction`), the last row taking what is left.
Refused: percentages (case `tg-percent`: Chromium prints them as `auto` in a page, but not measured in a cell with a
height); a height on a row group or a caption; `min-height` and `max-height` (by the registry; case `tg-min`: Chromium
prints them on rows and cells as if they were not there); a table height with a caption, over cells that span rows (case `tg-span-table-height`), under
`box-sizing: content-box`, or where every body row has a height; a cell's `border-box` height with collapsed borders;
and, by layout (`Documents.Layout.TableBreak`), a table with any of these heights where a page break cuts a cell over
several rows (not measured). Over a page break a row with a least height is cut at the page end
like any row, also where its content ends on the page, and goes on with the rest of the height on the next page: the
least height less the part from the row's top to the page end (`TracksBreakToken.RowRest`), its content at the top of
the part where it is cut, a row taller than a page over as many pages as it needs, a table's height shared over its rows
first (cases `tg-break`, `tg-break-rows`, `tg-break-rows-separated`, `tg-break-cut-two`, `tg-break-cut-align`,
`tg-break-cut-cell`, `tg-break-tall`, `tg-break-table`: where the row's first line fits, Chromium cuts such a row at the
page end rather than moving it to the next page). Where the page end cuts the text of a cell, the row is cut between two
lines as a row without a height is, by the cell's orphans and widows, and the part on the next page is the rest of the
height or, where that is taller, the rest of the text (cases `tg-text-late`, `tg-text-three`: the rest of the height;
`tg-text-equal`, `tg-text-header`: the rest of the text, below a header that repeats; `tg-text-two`, `tg-text-align`: a
cell of two lines whose second line does not fit moves the row whole to the next page).

**Backgrounds of rows, groups and columns.** In both border models the HTML front-end gives them to the cells
(CSS 2.1 §17.5.1, the table layers): a cell without a background of its own takes its row's, else its row group's, else
its column's, else its column group's, over its whole area, and the groups and rows keep none. Chromium paints each layer
once per cell over the cell's box, never in the spacing, bottom to top column group, column, row group, row, cell, so
with colours of alpha 1 a cell shows the highest (cases `tk-separated`, `tk-collapsed`, `tk-thick`); a cell over several
rows or columns takes the row and the column it starts in, over all of its area (`tk-span`); on every page, in a repeated
header and in both parts of a cut row, as the cell's own (`tk-break-stripe`, `tk-break-cut`). Other alphas stay refused,
as on any block; under `empty-cells: hide` a hidden empty cell paints none of its own, and the row's and the column's
background are still painted under it (`tk-empty`, `tm-empty`). A table's own background is painted under its border box as on any block, below
the cells' and rows' backgrounds and the lines: with separated borders spacing included, with collapsed borders out to
the outer edge of its outer lines (a 3 pt table border, the cells' 0.75 pt lines and cells without borders alike), never
under its caption, and on a page where the table breaks down to the page end, as the table's fragment there runs to the
page end in both models (cases `tk-table-collapsed`, `tk-table-caption`, `tk-table-break`). On every page a table is
painted in Chromium's order (THE RULE FOR PAINTING A TABLE, `PagePainter`): first the table's own background and border,
as on any block (with a caption above the grid, after the caption's), then the grid lines that passed the page before,
then the backgrounds and borders of every box inside the table in tree order (row groups, rows, cells, the boxes inside
the cells), then all its grid lines, the repeated header's too, then its content. A slice of content cut at a page break
reaches over the grid line below it, and Chromium paints the image over the line (cases `a4-header-*`, `tpo-*`). A box
with the Figure role (an image) and a table inside a cell paint their own background and border with their content,
inside their own structure marker, so their /BBox stays as it is. An HTML `figure` element is a Div in the tagged PDF:
its background and border are painted with the table's backgrounds, as layout artifacts inside the table's marker, as
Chromium orders them, and no /BBox changes. Chromium paints a table inside a cell with its background and lines before
the outer lines; no pixel of its case `tpo-nested` (open) shows that order. The pixels of `tpo-nested` differ as those of
`tpo-plain-passed` (open): on the page where an image sliced over pages ends, Chromium paints the background of the table
around it in two pieces, the second (from the image's end to the outer edge of the bottom line) after the bottom line,
and the engine paints it in one piece under the line; why is not known. The structure markers keep the order of the
document.

**Captions.** A table's `caption` element (CSS 2.1 §17.4) is the first child of the table's box in the model
(`TableDisplay.Caption`, role `Caption`), wherever it stands among the row groups, and the table lays it out
(`TableCaption`): a block as wide as the table's border box, with its own margins, padding, border, background and text
alignment (the user agent centres it), its margins inside the table's outer box and never collapsing with the table's.
It is drawn above the grid on the table's first page, or below it on the table's last page (`caption-side: bottom`, or
HTML's `align=bottom`), and is not repeated on the pages between. The table's own border, padding and background lie
around the grid alone. The caption's min-content width with its margins is the least width of the table, also of a table
of a length or a percentage: a longer word widens the table and its columns share the width as any width above their
maximum, while a longer text wraps at the table's width. Cases `tc-side`, `tc-wrap`, `tc-box`, `tc-width`,
`tc-break-rows`, `tc-break-bottom`, both border models. In a tagged PDF the caption is the table's Caption element, its
first kid also where it is drawn below the rows (ISO 32000-1 Table 337 allows the first or the last kid, and veraPDF's
PDF/UA-1 rules 7.2-16 and 7.2-39 accept either and one at most); Chromium's print is untagged. Refused: a second caption
(Chromium draws every caption element, `tc-two`), a block inside a caption, a width on a caption; and, by layout
(`Documents.Layout.TableBreak`, at the table's line), a caption that does not fit on the page with the first body row
below it whole (case `tc-break-first`: with collapsed borders Chromium leaves the caption alone at the page end and moves
the grid, with separated borders it moves both, a rule the cases do not settle), and a caption below the table that does
not fit below the last row.

**Separated borders.** A table of `border-collapse: separate` (CSS 2.1 §17.6.1, the initial value and HTML's) is the same
tracks box with `BoxStyle.BorderModel` `Separate` and its `border-spacing` (`BoxStyle.BorderSpacing`, horizontal then
vertical), as Chromium prints it (cases `ts-*`, all equal): no grid lines; each cell keeps and paints its own border and
padding, and a cell without a border takes no room for one; the table keeps its border, padding and background, painted
as a block box paints them, the background under the whole border box, spacing included, under the cells; one spacing
lies between two columns and between two rows, and between the outer cells and the table's padding edge, so a table is
as wide as its columns, its border and padding and one spacing more than it has columns (`ts-plain`, `ts-table-border`,
`ts-table-padding`, `ts-spacing-one`, `ts-spacing-two`); at width `100%` the columns share the width less all of that
(`ts-width-100`); a cell over several columns or rows covers the spacing between them, and gives its columns its width
less that spacing (`ts-span`); a thicker cell border widens its own column and heightens its own row (`ts-paint`). Refused:
a spacing other than whole CSS pixels (Chromium's rounding of it is not measured), a border on a row or a row group of
such a table (CSS 2.1 §17.6.1 gives them none; not measured). Over pages the table and each cell a break cuts are sliced as block boxes are (CSS Fragmentation 3
§5.4), as Chromium prints them (cases `ts-break-*`, equal): a fragment that breaks runs to the page end with its side
borders and background, without its bottom border and without the spacing below its last row; the next page starts
with its first row (or the repeated header row) at the fragment's top, with no border, padding or spacing above it,
and one spacing between the header and the first body row (`ts-break-rows`, `ts-break-header`); only the last fragment
ends with the spacing, padding and border below the last row, and a last row that fits only without them moves to the
next page (`ts-break-end`). A row cut inside itself slices each of its cells, and a cell whose content ended above the
cut goes on, empty, as tall as the row, its bottom border on the next page (`ts-break-cut`); rows are cut and moved by
the rules of collapsed tables (`ts-break-move`, `ts-break-first-row`); the cells of a cut row, aligned at the middle
(the user agent's) or at the bottom, start at the top of their part on both pages, as in the collapsing model
(`CutRowAlignment.TopOnEveryPage`; `ts-break-cut-middle`, `ts-break-cut-bottom`). Refused by layout with
`Documents.Layout.TableBreak` at the table's source line, where no case shows a rule: a cell over several rows across
the break (`ts-break-span`: Chromium starts the next row one spacing below the page's top while the spanning cell's
rest ends higher); content sliced in a cell, or a row cut empty below a repeated header (`ts-break-image`: Chromium
moves the image's row to the next page with its cells empty and draws the last fragment twice); a cut row with a cell
aligned at the middle or bottom under `CutRowAlignment.RestAlignedInItsPart` (not measured in this model);
`box-decoration-break: clone`; a page of the table that would pass the page end. The
policies of `LayoutProfile` say what each means in this model. The code front-end keeps collapsed grid lines; the
separated model is reached through HTML.

**The page.** Without an `@page` rule the page is the caller's, as Chromium prints on the paper of the print call:
`HtmlStyleOptions.Page`, by default A4 with no margins; media queries and viewport units see its page area, `size:
auto` takes its size and a bare `portrait` or `landscape` turns it (the case test passes US Letter, 612 × 792 pt, no
margins, which the reference tool prints on: cases `h-default-page`, `h-page-size-auto`, `h-page-landscape`,
`h-page-portrait`, `h-page-default-media`). Media queries see that page also where an `@page` rule sets another
size, as Chromium evaluates them (cases `h-media-page-size-narrow`, `h-media-page-size-wide`). A root element with `display: none` generates no box: one empty page of
the caller's page, whatever the `@page` rules say (case `h-root-display-none`). An `@page` rule without a selector gives `size` and the margins;
the declarations that reach the page-margin boxes and the margin rules are the page-context cascade's
(`PageContextCascade`, `Css.Unsupported.PageRule`; the page context inherits from the root element, `font-family`
included, cases `pm-inherit` and `pm-inherit-family`); any other declaration, an invalid value and the size and margins of
`@page :first` are refused (`PageRule`). A generated margin box gives every page a header area as high as the top margin
and a footer area as high as the bottom one, each a row of the margin-boxes algorithm that starts where Chromium starts
it, at the smaller of the left margin cut to 1/64 px and the page area's start (`PageArea.StartInMargin`; cases `pm-*`,
`pm-start-25mm`, `pm-start-12pt`); the model's top and bottom margins are then 0. An image in a margin box's `content`
(`url()`, or `image-set()` of one URL and its resolution) is an image box among the runs of its line, as an `img` in a
line of text is, at its natural size divided by the resolution, its URL resolved against the style sheet that holds the
`content` declaration (CSS Values 4 §4.5.1; cases `pm-image-*`). A margin box's margins and padding are laid out in
Chromium's unit of 1/64 px, as an element's are, and none is put on a whole pixel; Chromium paints the top of each of its
lines on the nearest whole pixel, as in the body (cases `pm-len-*`). The top row is listed from left to right and the
bottom row from right to left, the order Chromium paints them in whatever the order of their rules (case
`pm-paint-order`); the row keeps that order and places each box by its place. Box generation makes
the page as Chromium lays it out and prints it (`PageRules`, which cites the Chromium functions): the page area starts
at the left and top margins rounded to a whole CSS pixel, half up, and its width and height are what the margins
leave, rounded up to a whole pixel; the sheet is the page size rounded to whole points, then to whole 1/300 inch computed in single precision (A4
prints 594.96 × 841.92 pt; at the tie 75 pt prints 75.12, case `h-page-size-hundred-px`, and 201 pt 200.88, case
`li-page-break`). The right and bottom margins are what the sheet leaves beside the page area, 0 where the
area reaches past the sheet (cases `h-page-size-*`, `h-page-area-*`, `h-page-margin-*`).

**The status file.** Each reference case has a status file, `tools/reference/chromium/measured/<case>.status.txt`,
whose first line is its status, written by `UnitTests.Extensions.Documents.Html/Boxes/CaseStatusTests.cs` (with
`DOCUMENTS_UPDATE_HTML_STATUS=1`): the case runs
through the whole HTML path unchanged and its pages are compared with every file measured for the case
(`HtmlCases`, where each comparison names its file and bound; `HtmlCases.Bound` is 0.1 pt):

- `measured/<case>.print.txt`, the print read back from the PDF: the same pages of the same size, the same words on
  each page in the same order, each word's start, end and font size within 0.1 pt, its baseline within 0.1 pt, and
  its colour and face (the PostScript name of the font, which names the font file and with it the weight and the
  style); the same area painted in each colour by the rectangles, filled or stroked (each pixel takes the colour of
  the last rectangle over it; a stroked rectangle is read back as the four bands it paints), and the same image areas
  in drawing order, each edge within 0.1 pt;
- `<case>.lines.txt`, the filled rectangles read back by a second script, with the bands of the print's strokes: the
  same painted area, colour not compared (the file has none);
- `<case>.words.txt`, the words read back by poppler: the same words inside the page, each start and end within
  0.1 pt, and the line box poppler gives it (the baseline less the face's ascender, plus its descender) within 0.1 pt;
- `<case>.boxes.txt`, the boxes measured in the page: the height of each table cell and of each box named by an element
  id within 0.1 pt, and its width within 0.1 pt. The tool measures the boxes in a browser window as wide as the print's
  page area (the width of the clip around each page's body, rounded up to a whole pixel as Chromium lays a page out), so
  a height that depends on the width is the print's. The window is one layout without page breaks, so the file holds
  each box whole: a box the engine prints in one part is compared on its page (and each copy in a repeated header row),
  a box it cuts over pages is compared in the engine's layout of the same boxes on one page as tall as the model allows,
  which must stay one page; the parts of a cut box are what `print.txt`, `lines.txt` and `words.txt` compare. A box
  named by its id is found by its place among the boxes of the role its tag gives on its source line.
- `<case>.links.txt`, only for a print that has link annotations, the links read back by `links.py` (each annotation's
  page, `/Rect` and target, in the order of the page's `/Annots`): the engine's link areas (`LinkArea`, each with the
  target of its link) the same number in the same order, each on the same page, every edge within one CSS pixel
  (`HtmlCases.LinkBound`, 0.75 pt: Chromium writes each edge at a whole pixel, the engine at its exact place), and the
  same target: a URI compared whole; a link inside the document on the same page, Chromium's top where it writes the
  top of the engine's anchor: in page-area coordinates, one margin above the target, on the whole CSS pixel at or before
  it (`HtmlCases.DestinationPixel`, measured on all 16 tops and lefts of the cases), within the file's step of 0.0005 pt. A case without the file has no
  link, and the engine must have none either.
- `<case>.glyphs.txt`, the glyphs of each word read back by `glyphs.py` (PyMuPDF's text trace: the glyph id and the
  origin of each glyph the PDF draws): on each page whose text is the same, each word drawn with as many glyphs, the
  same glyph id for each (Chromium embeds font subsets that keep the font program's glyph ids), each glyph's distance
  from the word's first glyph within 0.024 pt (kerning and letter spacing inside a word show here; measured, cause
  unknown: the largest of the equal cases, 0.0232 pt, rounded up to the file's step, `HtmlCases.GlyphOffsetBound`) and
  its distance below the baseline within the file's step, 0.0005 pt (both sides place it exactly). The text reading of a PDF spreads a ligature over
  its characters at positions of its own; the trace gives the glyph that is drawn, and that is what is compared. A glyph
  of the engine whose text is white space is in no word: it must draw nothing (its outline has no contour,
  `HtmlCases.BlankDifferences`), as Chromium's glyph for white space draws nothing. The place of such a glyph is not
  compared: no pixel shows it, though a reader's copy or search of the text could.
- `<case>.order.txt`, the place of every word, fill, stroke and image in the page's drawing sequence (`order.py`,
  `sequence.py`): on each page whose text is the same, for each word, the colours (or images) painted after a text that
  draws part of it over that part's box (its advances across, from 0.8 of the font size above the baseline to 0.2 below)
  by more than one pixel (0.75 pt, `HtmlCases.PixelBound`) across and down are the same on both sides. The box is a
  chosen one for "does this word's ink overlap that item", the same on both sides, not a measured one. A background
  painted over its own text differs; the places themselves are not compared, as Chromium batches its drawings in a
  sequence of its own. The same holds for every image and every path (`HtmlCases.PaintOrderDifferences`), each paired
  with the one of the same number in drawing order: what is painted after it over a whole pixel of it, one row or one
  column being enough, each edge on the pixel it is painted on (a later path by the pixels it paints; a later paint of the path's own opaque colour not counted) is the same
  on both sides, so a background painted over its own image or over a list marker differs.
- `<case>.clips.txt`, the clip around each word's text (`clips.py`: the rectangle the clips leave, and whether each of
  them is one rectangle): a word its clips hide wholly on one side and not on the other differs; otherwise how much the
  clips of each side cut off the engine's box of the word at each edge within the file's step, 0.0005 pt (both clips
  cut the same box, as Chromium's word box can lie half a pixel off where it paints a line at a whole pixel). A clip is
  taken as its box on both sides. A word the engine draws as two runs joined into one (`gc-items-break`) is shown where
  either part is shown, so a clip that cuts it inside, where neither part ends, is not seen.
- `<case>.images.txt`, only for a print that draws an image, the picture of each image (`images.py`: its size in pixels
  and the SHA-256 of its pixels as 8-bit RGBA): the same, exactly, image by image in drawing order. Chromium writes a
  picture given as a PNG losslessly at its own size; the engine's side is the pixels its own decoder gives.
- `<case>.destinations.txt`, only for a print that has link annotations, the left of each link's destination
  (`destinations.py`; one line per link of `links.txt`, on its page and of its kind, else the case fails): for each pair of links into the document, the page of the engine's
  anchor, and Chromium's left where it writes the left of that anchor (`HtmlCases.DestinationPixel`), as for the top.
- `<case>.links.txt` again, the edges of each pair of link areas on the same page on Chromium's pixel grid: each edge of
  the engine's area taken to the nearest whole pixel within 0.1 pt of Chromium's, as image edges are compared
  (`HtmlCases.LinkPixelDifferences`). Chromium writes each edge at the whole pixel nearest its place (measured: every
  one of the 256 edges of the cases whose links agree otherwise), so the bound of one pixel above is the width of that
  rounding, and this compares the rounding itself.

Both sides are compared as they show. A PDF paints each fill, stroke and image only inside the clips around it
(ISO 32000-1 §8.5.4), and Chromium draws each page's body under one clip, the page area (its start rounded to a whole
pixel, its own size, not rounded up as layout takes it), while the page-margin boxes are drawn before it, outside any
clip. It still draws what passes that clip: a grid line past the page end, a cut cell's side lines or an image slice
drawn again offset up by the page area's height. So the read-backs (`visible.py`, used by `positions.py`,
`rectangles.py` and `ink.py`) write each rectangle and image area cut to the clips it is drawn under, and leave out what
lies wholly outside them; the engine's pages are read through their page-model clips by the same rule
(`PrintedPages.Engine`, `PrintedPages.Visible`). Words are compared whole in `print.txt`, and how their clips cut
them in `clips.txt`. The engine clips the body to its area under `LayoutProfile.BodyClip` (`BodyArea`, the HTML front-end's
value; `None`, the code front-end's default, clips nothing); the header and footer areas, where the HTML front-end puts
the page-margin boxes, are not clipped, as Chromium draws tall margin-box content over the body (`pm-tall-over`).

Baselines and the edges of rectangles and images are compared at the whole pixel where Chromium paints them (every
rectangle and image edge in the committed prints is a whole pixel), so a difference smaller than half a pixel there
can stay hidden; x positions, font sizes and box heights are compared as they are. A face in a print that is not a
font file the case loads fails `MeasuredFaceTests`: Chromium prints with a fallback font, without a word, when a font
file does not load.

A line reads `<case> equal`; `<case> refused <code> <property: value or element> at <line>:<column>` (the first
refusal, counted as one by its exact code: the next packages' work list; for content layout cannot place on any page,
`Documents.Layout.DoesNotFit`, the value is the room it had in points and the place only the line, the one a box
keeps; for an inline box layout does not draw where it stands, `Documents.Input.Unsupported.InlineBox`, the line and
column of the element that made it); `<case> listed <test>: <difference>` for a
difference of layout already listed in "Known limits" and pinned by that test; or `<case> open <difference>` for a known
difference, engine against Chromium, that is not fixed yet (no pull request while one is open). The status is the first
line's second field, and the difference on it the first the comparison finds. Every open case is named, one line each with
why it is open, in `tools/reference/chromium/open-cases.txt`: a case is open only where that file names it, and the file
names no other (`CaseStatusTests`), so a difference cannot be set aside by its status file alone.

A `listed` or an `open` case differs from Chromium in exactly the differences its file holds. The comparison does not
stop at the first difference: it goes on through every file and every page and writes each difference in a fixed order
(`HtmlCases.Status`: the files in the order above; in `print.txt` the page count, then page by page its size, its text
or else each word's start, end, baseline, font size, colour and face, the painted area once for each pair of colours a
pixel differs by, with the number of such pixels and their box, the images and the paths; a page whose text differs
is that one difference, as its words cannot be paired, and the pages one side has past the other's last are counted,
not compared). After the first line the file holds the count and the differences one per line, each number rounded as
the comparison prints it (three decimals at most), so the list is the same on every platform; a list of more than 60
differences (`HtmlCases.ShownDifferences`) writes the first 60 and, on the count's line, the SHA-256 of the whole list.
A case with more than 500 differences (`HtmlCases.DifferenceBound`) cannot be listed or open: so many say the case is
compared out of step, not a limit. One more difference, one fewer or one changed changes the file, and the test fails.
The test that a listed case names is a test of `UnitTests.Extensions.Documents.Html` that lays out that case by its
name and pins the cause in numbers: a theory that is not skipped, with a row that is not skipped whose first value is
the case's name, given to its first parameter `string name`, which the body uses and never assigns to, and with no case
named in the body (`CaseStatusTests.Every_listed_case_names_a_test_that_lays_out_that_case`). That is a check of form: it
cannot prove that the test means what it says, so a body that returns before it lays out the case, or that lays out
another variable put in the place of `name`, passes it. The code front-end's tests of
the same limits pin it with documents of their own (`HtmlListedBreakTests` names the ones of page breaks and line
heights after them). The status files are read with every line ending a line feed, whatever the checkout wrote.

A case that lays out and differs otherwise fails the test, and so does a status that changes without its file, a case
without a status file and a status file without a case; writing the files anew makes no case `open` or `listed` that its
committed file does not already name. The test prints how many cases have each status. To read them:
`head -qn1 measured/*.status.txt | cut -d' ' -f2 | sort | uniq -c` gives the picture; grep a code or a property in `measured/*.status.txt` for the cases it holds back. A case's status is a
file of its own, as its pins are (`measured/<case>.pins.txt`, `MeasuredReferenceFilesTests`), so two changes that add
different cases touch no file in common.

The whole documents (`tools/reference/chromium/documents`: the timesheet on one page, a normal month and a long
month, and the invoice) are compared by the same code, against their own files in `documents/measured/`, with a status
file `documents/measured/<document>.status.txt` each, pinned by the same test and written by the same variable.

## RDL front-end: box generation

```
RdlReport + RdlData ──RdlBoxGenerator.Generate──▶ RdlBoxes (StyledDocument + FontSet) ──DocumentLayout.Run──▶ PageDocument
RdlReport + RdlData ──RdlRendering.ToPages / ToPdf / ToPng (composition package)──▶ the same, in one call
```

`Generate` evaluates the report against the data (the internal evaluator: tables expanded to the rows they print, every
text run to its text, every item's hiding and background; the condition of an `IIf` as the reference cases measure it, and, not measured,
a condition that is not a number (a Double 0/0) true and a string with spaces around it read as a number (`" 0 "` false)
but not as a Boolean (`" true "` fails), `UnmeasuredChoiceTests`), then translates it (`Rdl/Boxes/RdlBoxTranslation.cs`). Every
`RdlRendering` entry returns its output beside the diagnostics of the box generation (`RdlRendered<T>`); it composes as
`HtmlRendering` does, with the same page limit (`RdlRenderOptions.MaxPages`, the layout's errors renamed by
`RenderErrors.PageLimit`). An RDL report has no title or author: the caller gives them (`RdlRenderOptions.Metadata`, the
document's `StyledDocument.Metadata`), with its language, which otherwise is the report's `Language`; a language that
is not a language tag is refused (`Documents.Input.Invalid.Language`), as in the other front-ends. With a title and a
language a report without images in its body can be written as a PDF/UA document; one with an image in its body cannot,
as the front-end gives an image no alternative text and the PDF/UA rules refuse it (an image in the page header or
footer is an artifact and needs none). The default gives none, so the PDF has the report's
language only.

The translation, from the outside in:

| Part | Boxes | Rule |
| --- | --- | --- |
| the page | `PageStyle` from `PageWidth`, `PageHeight` and the margins (absent: US Letter, no margins) | RDL defaults |
| the body | a flow root holding the page area, a placed box without a placement with the body's fill and its centred border, which the page area cuts on all four sides on every page (THE RULE FOR A SHEET OVER PAGES), holding the body: a placed child from the top left of the page area, the report's `Width` wide and the body's `Height` high, growing by `ConsumeContainerWhitespace` | the reference's "How the reference places things" and "The page and the body": the body's fill and border on the printable area of every page, drawn first and last; the body's own edges cut the items' borders on the left, top and right; the number of pages from the body's new bottom |
| a textbox | a flow box with its placement (`Grows` from `CanGrow`, `Order` its place in the drawing order of its container: two sorts of .NET's `Array.Sort`, by top then left, then by `ZIndex`, the hiding: constant `true` → `KeepsBox`, an expression that gives true → `NoHeight`), its padding, fill and centred border, holding one paragraph (an inline box) of its runs | text style per property from the run's style, else the paragraph's, else the textbox's, else Arial 10 pt, normal, black; `TextAlign` absent: a number right, else left (`t4-box`), a date right too (not measured: RDL's rule for `General`); a line feed and CR LF break, a lone CR is nothing, a tab is a space, spaces stay and those at a line's end hang (`WhiteSpaceCollapse.Preserve`); lines end by ReportViewer's table and a word wider than its box is cut (`LineBreakRules.ReportViewer`, `OverflowWrap.Anywhere` on every run); a run's own language on a span group |
| a rectangle | a placed box with its placement, fill and centred border; `PlacedGrowth` from `ConsumeContainerWhitespace` | THE RULE FOR A PLACED CONTAINER |
| a table | a tracks box with its placement (its width the sum of its columns, its designed height the sum of its designed rows), fixed columns, one row group with one row per printed row (`TableHeight` the designed row height; none for a row whose filled cells are all shown rectangles, a list's row or not, which is then as high as its blocks: they get lower as their items move up, as a rectangle in the body does), each cell the box of its textbox with a centred border (`Span` from `ColSpan`), a textbox without `CanGrow` holding its text in a placed box of the row's designed height that does not grow (`text-table-no-grow`: the row keeps its height, the lines are drawn by the rule of a box that does not grow; in a row that another cell makes higher that box, and a rectangle in a cell, take the row's height, so their fill, border, clip and lines follow the row, on every page of a split row: `table-cell-grown`, `page-cell-grown`); a hidden column keeps its width and its cells are empty (not measured); a table whose printed rows, each at the least height it can have (its designed height, and the padding of every cell whose textbox grows and one line of its font where it prints text; a row of 8 whose growing cells print nothing stays 8 high, `text-table-no-grow`), end below the page area is refused before its rows are translated; a list's cell holds a placed box without a placement that holds the rectangle as a placed child at the cell's designed size | the reference's "Tables (one page)" |
| an image | an image box with its placement, padding, fill and border, its image node as wide and high as the box less its padding: `FitProportional` (and no `Sizing`) keeping the picture's proportions at the top left (`ImageFit.Proportional`), `Fit` stretched to that size (`ImageFit.Stretch`) | the reference's "Images" (`image-sizing`, `overlap-kinds`: every image equal; the print draws each image inside a clip, its box less its padding, which cuts nothing and which the engine does not draw) |
| a subreport | the item: a placed box at its designed place and height, the width of the subreport's body, with the item's centred border and `PlacedGrowth.FillsFreeSpace`, holding the body (a placed child at its top left, the body's width and its definition's `Height`, the body's fill and centred border, growing by the MAIN report's `ConsumeContainerWhitespace`, its items translated in the subreport's file and language) and a child of no height as high as the item (`PlacedHiding.NoHeight`): by THE RULE FOR A PLACED CONTAINER the item's new bottom is then always the body's, larger or smaller than designed, and it pushes from its designed bottom; an instance whose datasets all have no rows is a box of no height; in a table cell the cell (with the item's border) holds the item at no designed height, which the painter takes to the row's height, the body inside it at its own | the reference's "How the reference places subreports" |
| places across | the translation's, before layout: in each container the items move right by the rightmost new right edge of the items that end left of them less their rightmost designed right edge (a sort by designed left and a heap, as the layout's pushing down); a subreport is as wide as its body (its `Width`, or its rightmost item), a rectangle that holds one widens by `ConsumeContainerWhitespace` turned on its side, a list's column to its widest block, a table's column to its widest instance on every row, the main body as a rectangle; with no subreport nothing moves. Widths never depend on text, so no layout policy is needed | the reference's "A subreport in the body" |

Refused, every problem together: a value expression that fails (`Documents.Rdl.Data.Expression`, one part per failing
text run, where ReportViewer prints `#Error`; a failing background colour, image name or subreport parameter too, in its
own words: what ReportViewer does there is not measured, and a failing value expression is an error); a family or face the fonts do not have (`Documents.Font.NotFound`, at
the first run that needs it, Arial where a run names none; nothing is substituted); a subreport that cannot be shown
(`Documents.Rdl.Data.Subreport`, where the reference prints a message in the item's box and goes on: a name the data does
not give or gives twice, a parameter the subreport needs and the item does not pass, one it does not declare, a value the
parameter does not take, a subreport that holds itself, subreports nested deeper than 16 levels; every problem once,
however many instances share it); and (`Documents.Rdl.Unsupported.Layout`) a body whose right edge after the rules of
one page moved its content passes the page area by more than 0.01 mm (by decision: the reference prints it on pages
across, `page-body-wide-*`, `page-body-hair-*`, `page-body-sub-*`, `sub-page-wide`, `sub-wide-rect-consume-false`). The
edge starts from the body's reach, the further of its `Width` and its items' written right edges, and follows the
rectangle's right-edge rule: a subreport is as wide as its body's reach, a subreport without rows and a textbox hidden by
an expression have no width at their left, an item the sideways rule moved carries its new right edge, a list and a table
keep their written width; so a body written wider than the page area whose subreport's body fits prints one page
(`page-body-sub-narrows`), its box narrowed to that edge, and a body left without width draws no fill
(`page-body-sub-no-rows`). Up to 0.01 mm it prints one page, the overhang cut by the body area, comparing as the
reference does: each written size taken to five decimals half to even, as a single-precision number, times the
millimetres of its unit as a single-precision number, every edge summed step by step in single precision
(`RdlBoxTranslation.WidthAllowance`, `BodyEdge`, the same 0.01 mm as the layout's `PlacedPages.KeepAllowance`, which
the RDL assembly does not see; a place the sideways rule moved counts by its length), a body, page header, page footer or subreport body background given by an expression; a page larger than the model allows (`Documents.Input.Invalid.PageSize`, at its size in the
definition); a static member that keeps with the group beyond one that does not (`Documents.Rdl.Invalid.Value`, as the
reference refuses it, `page-table-header-first`). A body, an item or a table that reaches below the page area goes on on
the next pages. The evaluator's other warnings
are diagnostics: a field the data lacks (`Documents.Rdl.Data.Field`), a background colour that is no colour
(`Documents.Rdl.Invalid.Value`).

**Against ReportViewer.** The RDL front-end sets eleven profile values for the reference's text, line-end and page rules
(`tools/reference/reportviewer/README.md`, "What the reference does", "How the reference breaks pages"), `overflow-wrap: anywhere` on every run,
`BoxStyle.BreakInside` and `BreakAfter` for `KeepTogether` and `KeepWithGroup`, the four page templates for a page header
and footer, and the places across of subreports and the containers they widen; every other policy keeps its default:

| Rule | Value | Cases | Not covered |
| --- | --- | --- | --- |
| Line height, Growth: a line is usWinAscent and usWinDescent at the size, each to the nearest thousandth of an inch (0.072 pt), no line gap; a growing box is its lines and its padding | `FontMetricRounding.WindowsThousandthInches` | `t3-lines` (8 to 14 pt: 11.304 to 19.8 pt), `t2-wrap-7.5` (10.584 pt, the parts on their own); every box of the layout cases that grows | Mixed sizes are laid out by the line's largest ascent and descent, but `t5-faces`, the case that shows them, is refused (no bold italic face) |
| Places, Alignment, Padding: every line's start and baseline, each line on its own, on the grid of a thousandth of an inch from the page area's corner; right: content width to the nearest thousandth less the line's width; centred: half the free width to the nearest thousandth | `LengthRounding.ThousandthInches` | `t4-box`, `t1-width-*` (210 starts), `t2-wrap-*`; in a page header and footer from their own corner (`page-hf-1`: the footer's baseline 15.192 below its top) | |
| Width, Wrapping: a line's width is its kerned advances to the nearest thousandth; it keeps its last word while the content width to the nearest thousandth is at least that width; a space at a line's end hangs for that test and counts for the alignment; a line is aligned by its own text shaped alone, the pair of its last letter and its space included, none with the next line; kerning stops at a run: a line of several runs is the sum of its runs, each measured on its own to the nearest thousandth (`text-kern-runs`) | `LengthRounding.ThousandthInches`, `WhiteSpaceCollapse.Preserve` | 33 of 51 sweeps of `t2-wrap-*`, `t2-wrap-sentences-*`; the wrapped right-aligned first lines | The other 18 sweeps, the digits and the sixteen `W` keep a word in a narrower box by no rule known: listed differences of the case test; so do the lines that end in digits of `text-digit-space*` (in a box 1 to 4 thousandths wider than their width at 10 pt, narrower at 8 pt; `-end-*`, `-header-*`, `-footer-*`: where the word stops fitting). The README's partial rule (each glyph's advance to the nearest thousandth, summed) gives those six cases and seven listed ones, but as the engine's fit it changes seven cases that are equal today (`t2-wrap-6`, `-7.5`, `-9`, `-10`, `t2-size-14.0`, `t2-wrap-sentences-9-1`, `-9-2`), so it is not built |
| Spaces at a wrap, in a value without a line break: the first space after a line's last word stays at the line's end, also without room for it, and counts in a right or centred line's width; a further one stays only when it starts inside the content width; the first that does not starts the next line, with the spaces after it, and counts in that line's width (THE RULE FOR SPACES AT A WRAP); a line of spaces only wraps the same way, space by space, none dropped (THE RULE FOR A LINE OF SPACES: `a`, 40, 200 or 1,000 spaces and `b` in an inner width of 96 are 2, 6 and 27 lines, 38 spaces per line; one pass over the spaces of each line) | `LineBreakRules.ReportViewer` (`LineBreakTailoring.ReportViewer` in the breaker: `GreedyLineBreaker`, `SpacesAtWrap`) | `text-digit-space` (every wrap of the four space cases, after a digit, a letter and punctuation alike), `text-space-only-lines` | The four space cases are listed for where a line of digits ends, not for its spaces |
| Lines of a value that holds a line break: every line that holds a digit is laid out in pieces, each number (digits, with one full stop, comma, slash, colon, hyphen or no-break space between two digits, and one of the signs `#`, `$`, `%` and the euro sign before or after them; a minus or plus sign, a bracket, a space between groups and a full stop or comma after the digits stay outside) and each text between numbers; each piece is measured on its own to the nearest thousandth of an inch and placed after the one before, a right or centred line by the sum (THE RULE FOR THE PIECES OF A LINE); the line keeps its last word while the inner width holds that sum, a last number after a space counted glyph by glyph on a line that starts a line of the value (a wrapped line by its pieces alone, `text-break-digit-space`: `34 56` after `12 `); only the first space after a number decides: when it does not fit all the spaces start the next line, when it fits each further space stays while it starts inside the width (THE RULE FOR SPACES AFTER A NUMBER); a word of several pieces is cut after the most pieces whose widths, each to the nearest thousandth, fit, a number alone after the most characters whose glyph widths, each to the nearest thousandth, and kerning fit; a line without a digit, a line that is one number and every line of a value without a break keep the rules above | the translation writes each piece as a text run of its own (`RdlBoxTranslation.Pieces`; the layout measures each run on its own, `LengthRounding.ThousandthInches`); the fit, the spaces and the cut follow the runs in the line breaker under `LineBreakRules.ReportViewer` (`LineBreakTailoring.ReportViewer`: `GreedyLineBreaker`, `PiecesWidth`, `LineWidth`, `SpacesAtWrap`, `Cut`); no profile value of its own | `text-break-pieces`, `-number-pieces`, `-space-further`, `-digit-space-places`, `-digit-space-end-10` (equal), `-digit-space`, `-digit-space-end-8`, `-header-8`, `-footer-8`, `-fit-10` | Listed: at 8 pt two words are kept in boxes narrower than the sum of their pieces, by no stated rule; 18 centred starts one thousandth off; the boxes without a break of `text-break-fit-10` follow the digit sweeps above |
| Line breaks: a text that ends with a line break has an empty last line, which counts in growth as any line, in a box and in a table row, from `vbCrLf`, a literal carriage return and line feed, and a data value ending in a line feed or both | the translation doubles the last break of the text (the layout makes no line after a paragraph's last break) | `text-trailing-break`, `-crlf` | |
| Kerning by font: a font with a `kern` table is measured without kerning, one without with its GPOS `kern` pairs | `TextAdvances.MeasuredKernedDrawnPlain` | measured once with nine fonts outside the folder's cases; Lato has no `kern` table | No case of the folder shows a font with a `kern` table |
| Drawing: every glyph without kerning at its advance in thousandths of an em cut to a whole number | `TextAdvances.MeasuredKernedDrawnPlain` | `t1-width-14` (`AVAVAV` measured 53.064 pt, drawn wider) | The print's words (`words.txt`) are not compared: the engine forms ligatures such as `ti` (Lato: 1,232 units against 717 + 480), and the print's word widths follow neither its plain advances nor the ligature (`IntNegative` at 8 pt: 40.978 pt printed, 41.163 pt by the advances at the written size), so the rule is held by the start of each line and by layout tests |
| Clip, No `CanGrow`: the lines of a box drawn under a clip that is its content box; in a box that does not grow only the lines whose top lies inside it | `TextClip.ContentBox` | `layout-push-no-grow`, `text-table-no-grow` (a table cell); every textbox's clip in `clips.txt` | |
| Break places, Break places per character: a line ends after a space, after `! - ? \| }`, the dashes, the soft hyphen, the zero-width space and the tab, before `( [ {`, before `$ % + \` between letters only, never between a character and its space, nowhere else; a soft hyphen counts and prints as a hyphen at a line's end and inside a line | `LineBreakRules.ReportViewer` | `breaks-letters`, `breaks-digits`, `breaks-space` (every line, box and clip; listed for a zero-width space the print reads back), `breaks-soft-hyphen-widths`, `text-soft-hyphen-inside` (equal) | Characters outside the measured set (other scripts, other dashes and spaces) end no line: not measured. `t2-breaks`, which shows the slash, the comma and the no-break space in running text, is refused by the reader (`vbLf`). Lato has no no-break hyphen: the reference draws it as the font's missing-glyph box (1063 units), the engine with the hyphen's glyph, so its line holds one more character before the cut (`breaks-*-no-break-hyphen`, listed). The print reads a zero-width space before a space back as a space, the engine draws nothing for it (`breaks-space`, listed) |
| A word wider than its box: cut between characters where the line is full, after a hyphen or a soft hyphen inside it where one fits; a word that does not fit after others moves first; a character alone wider than the box keeps its line, its space the next | `OverflowWrap.Anywhere` | `breaks-long-words`, the eight `data-group-key-*` cases of a 19-digit value (equal); `t2-digits-8`; at a page end the lines of a cut word move and split a table row as any lines do (no case of the folder shows it; `RdlRenderingTests`) | `t2-digits-8` is listed: digits keep their last group in narrower boxes by no known rule ("Repeated glyphs"), and the cut follows the same narrower fit. Not measured: a word with a no-break space (a number with a group separator) is cut beside it like any other character |
| The drift: a growing textbox whose text needs its designed height or more is 0.0001 mm higher, and moves what it pushes by that; table rows and list blocks lie at a sum in single-precision millimetres from the table's top, each row adding its height and 0.0001 mm when its text needs its designed height or more (rows of exactly their text too), a model that puts every row top within 0.0021 pt for tables whose rows grow, not a law; the table pushes what lies under it by the same sum in double precision; row moves are found, and pages counted, without the drift (not measured), while the lines of a row move from its drawn, drifted top | `GrowthDrift.TenThousandthMillimetre` | `drift-*` (16 chains within the tolerance on every box), `drift-table`, `-one-grows`, `-mixed-rows`, `-tall-rows`, `-tall-fixed`, `-page-2`, `-exact-rows`, `drift-list`, `t2-wrap-6`, `-7.5`, `-9`, `-10`, `t2-size-14.0`, `t2-glyphs-8-1`, `-8-4`, `t2-wrap-sentences-9-1`, `-9-2` | The print's drift wobbles from 0.000283 to 0.000312 per box: 1 to 5 baselines of the long chains go to the other point of the grid (0.072 pt, open); rows of 20 holding one line are not explained (the print first rises, then falls, where the model falls all the way: `drift-table-fixed-rows`, open, 9 baselines); the model gives the printed digits of only some tops; rows that fill their pages exactly: after about 128 grown rows the drift carries a line past the page end and the report gets a page more (not measured; the reference case for it is not made yet); the item under `drift-table-offset` lies within the tolerance but its baseline goes to the other point of the grid (open) |
| The page and the body: page n shows the body from (n − 1) × H to n × H, cut by the body area; the number of pages from the body's new bottom; the body's fill and border on every page; an item that crosses a page end drawn whole on both pages; each page draws a growing item as far as it knows it | `PlacedOverflow.SheetCutIntoPages`, `BodyClip.BodyArea` | `page-free-*`, `page-body-*`, `page-rules`, `page-side-*`, `page-rect-*`, `drift-page`; `page-body-hair-*` (a body, an item or a table's columns up to 0.01 mm past the printable width, in single-precision millimetres of the written sizes to five decimals, print one page, cut by the body area: 0.0283 pt one page, 0.02834 two; 18.001005 cm one, 18.001006 two) | A box cut by two page ends or more is a few hundredths off the rule by no known rule (`page-tall-text-low`, `-long`: listed); a body whose right edge after its content moved it passes the page area by more than 0.01 mm is refused by decision (`page-body-sub-*`, `page-body-wide-*`) |
| Text lines move: a line passing a page end by 0.036 pt or more starts at the page end; a growing box grows by the distance and pushes; one that does not grow keeps its height | `PageEndLines.MovedPastHalfThousandthInch` | `page-line-end`, `page-line-end-fine`, `page-tall-text`, `page-grow-*`, `page-no-grow-cut`, `page-moved-beside` | A table cell without `CanGrow` whose line moves (`data-edges`: the print draws the line on page 2, the engine keeps the cell's height; open) |
| Staying whole: an item with `KeepTogether`, and an image by itself, that crosses a page end and is not higher than H plus 0.01 mm starts at it (one named constant for items and rows, `PlacedPages.KeepAllowance`); one that moved so and passes the next page end by that much is drawn on its own page only and ends the sheet there (as the last item it adds no page; an item under it is pushed by its full height); an item at a page top does not move | `BoxStyle.BreakInside` `Avoid`; `PlacedOverflow.SheetCutIntoPages` | `page-free-cross-keep`, `page-grow-cross-keep`, `page-rect-cross-keep`, `page-keep-*`, `page-keep-limit-rect-*` (160.028 moves, 160.0285 does not), `page-keep-limit-hf-*` (H = 105), `page-keep-limit-tall-*` (H = 800), `page-cell-keep-limit-*`, `page-table-keep-*`, `page-image-cross` (a fixed allowance between 0.028 and 0.0285 pt at every H, not relative to H, not 0.0004 inch) | Whether exactly H + 0.01 mm moves is not shown | The print clips a picture to its box, which the image algorithm does not draw (`page-image-*`, open) |
| Tables over a page end: a row splits through its cells' lines and takes their largest growth; the header row is not repeated; the table's fill and border per page; `KeepWithGroup` `After` (both branches; the row after the run moves only to the page end the run crosses), `KeepTogether` on the detail member and on a list's block; a row with a cell whose textbox has `KeepTogether`, whichever cell, header, detail or group header row, moves whole to the page end its box (as laid out without page ends) crosses when it fits a page plus 0.01 mm; the row after one that starts at a page end and passes the next one by that much starts at that page end (measured for kept rows that moved there; applied to unkept rows too, not measured); a row cut by two page ends is drawn on the middle page at its height so far; a row whose line passes a page end unmoved is drawn on the next page with all its lines; in a list's block the growth of a textbox by moved lines stays in the textbox, a kept textbox's move grows the block | `PlacedOverflow.SheetCutIntoPages`; rows' `BreakAfter` and `BreakInside`, cells' `BreakInside` | `page-table-*`, `page-list-*`, `page-row-beside`, `page-cell-keep-*` (33 cases), `data-edges`, `data-table-groups-subset` | `KeepWithGroup` `Before` changes nothing (as measured); one higher than a page splits; the rule of the unmoved line that passes a page end is shown by one case (`page-cell-keep-header-after`) |
| Page header and footer, where: the header at the top margin and the footer ending at the bottom margin, as wide as the page area, the body area between them on every page; their height kept on a page that does not print them, so H is the page area less both heights | `PageStyle.Template`, `FirstPage`, `LastPage`, `OnlyPage`, an area that does not print being an empty area of the same height | `page-hf-1`, `page-hf-3`, `page-hf-flow`, `page-hf-none-*`, `page-keep-limit-hf-h`, `-hf-over` (105 moves, 105.5 does not) | |
| Page header and footer, when: each by its own settings, `PrintOnFirstPage` on the first page and `PrintOnLastPage` on the last page of a report of two pages or more, always in between; on a report of one page the header by `PrintOnFirstPage` only, the footer by `PrintOnLastPage` only | the four templates; the paginator learns the last page when its body leaves no continuation, and the model check holds the last-page and only-page templates to the heights of the others, so they never change the page count | `page-hf-split-2`, `-3`, `page-hf-swap-2`, `-3`, `page-hf-first-only-1`, `page-hf-last-only-1`, `page-hf-none-*` | An absent `PrintOnFirstPage` or `PrintOnLastPage` counts as false, as the RDL specification says ([MS-RDL] 2.9.3, 2.9.4: "If this element is not present, its value is interpreted as false"; not measured: every case sets both) |
| Page header and footer, content: fixed height; items placed and grown by the rules of one page, cut at the area's edge, the body not moved; a line whose top lies below the area not drawn; an item pushed by a growing item drawn, cut, when its new top lies more than 0.01 mm above the area's bottom, else left out (in areas of 40: 39.97 drawn, 39.9725 not, header and footer alike; `page-hf-push`, `-partial`, `-edge`, `-at`, `-to-*`), its text line only where the line's top lies above the bottom; their own fill and centred border cut by their own box; a parameter and an image in a rectangle print | `PageAreaOverflow.CutAtAreaEdge` | `page-hf-content`, `page-hf-1` | The print clips the picture to its box, which the image algorithm does not draw (`page-hf-content`, listed, as `image-sizing`); a table, a list or a subreport in a header or footer is refused when the definition is read, as before; `KeepTogether` does nothing inside a header or footer, as an area has no page ends; page numbers and other `Globals` are not evaluated |
| Subreports, the body: only the subreport's body prints, at the item's corner, with its fill, items and border; its page, margins, header and footer print nothing; the item takes the body's size, larger or smaller, in height after the body's growth by the main report's `ConsumeContainerWhitespace` (not its own), in width the body's `Width` or its rightmost item; what lies under it moves by the rule of one page from the item's designed bottom | the item's placed box holding the body and a child of no height (the translation's table above); no profile value | `sub-body-place`, `-high`, `-grow`, `-wide`, `-across-narrow`, `sub-page-own-small`, `sub-consume-inner-false`, `-parent-false`, `-hidden`, `-hidden-false` | |
| Subreports, across: an item moves right by the rightmost new right edge of the items that end left of it, at any height, less their rightmost designed right edge; one that overlaps the subreport across does not move; a table as wide as its columns moves nothing; a rectangle widens to its rightmost child (true) or by as much as its children's right edge moved (false), a list's blocks and a table's column widen to the widest instance, on every row, an item hidden in an instance not counted; in a cell that spans columns the last of them widens by as much as the body is wider than they are together, on every row, whether it is the narrowest, the widest or neither; a subreport without rows and a textbox hidden by an expression are boxes of no width at their left, so the items right of them move left and a rectangle narrows by the same rule (true: the further of its designed edge moved by a negative d and its rightmost child; false: its designed edge moved by d), while a list's block never narrows | the translation's places across; `Placement.Left` and `Width` as the layout gets them | `sub-body-place`, `-wide`, `-across`, `-across-narrow`, `-border`, `sub-side-table-width`, `sub-wide-rect`, `-rect-apart`, `-list`, `-cell`, `-cell-mixed`, `sub-span-*`, `sub-empty-rect-*`, `sub-empty-list-right*`, `layout-rect-hidden-right*` | The main body widens as a rectangle; wider than the page area it needs pages across, refused (`sub-page-wide`, `sub-wide-rect-consume-false`, `-apart-consume-false`) |
| Subreports, borders, order, grid: the item's border on its new box, the body's border 0.25 pt inside the body, the body's lines first; the subreport drawn as one item by `ZIndex`, top and left; its text on the grid of the main report's body | centred borders cut by their container; `Placement.Order` from the designed frames; the layout's one text grid per page | `sub-body-border`, `-inner-border`, `-double-border`, `-order`, `-zindex`, `-grid` | |
| Subreports, data: every instance evaluated by the subreport's own evaluator with the parameters its item passes (a constant, the parent's parameter, a field of the row, else the subreport's default), every instance given the same datasets, its own filter picking the rows; one whose given datasets all have no rows prints nothing and takes no height, one given none prints, a filter that leaves no row is not "no rows"; without its own `Language` it prints in the main report's, also inside another subreport, a main report without one in en-US | the evaluator (`RdlEvaluator`: one per definition, `Instance` per item) | `sub-param-values`, `-default`, `sub-body-no-rows`, `-empty`, `-rows`, `sub-nodata-*`, `sub-language`, `-nested`, `-none`, `sub-nested` | Where the reference prints a message (`sub-param-missing`, `-undeclared`, `sub-name-unknown`, `sub-msg-*`) the engine refuses with `Documents.Rdl.Data.Subreport`, by decision; how a host that runs a query per instance gives its rows is left open by the reference and outside this version (no callback per instance) |
| Subreports in tables and lists: in a cell the body prints at the cell's top left at its own width, the row as high as the larger of its designed height and the body, every cell of the row as high, the item's border on the cell's box on every row; in a list's block the subreport pushes as any child and the block follows `ConsumeContainerWhitespace`; one without rows is a box of no height there, so the items under it move up and the block and its row get lower, under both settings, while a table row holding it keeps its designed height | the cell holds the item, which the painter takes to the row's height (`PagePainter.AtCellHeight`), the body inside at its own height; a row whose filled cells are all shown rectangles (a list's row or any other) takes no designed least height, and the painter draws a block laid out lower than designed at its laid height | `sub-table-rows`, `-border`, `sub-list`, `-consume-false`, `sub-wide-cell`, `sub-empty-list`, `-cell` (each also `-rows`, `-consume-false`) | In a cell the subreport's body is laid out on the sheet as a list's block is, where the growth of a textbox by lines moved at a page end stays in the textbox (no case has a growing textbox in a subreport in a cell over a page end) |
| Subreports over pages: only the main report's page, header and footer count; a subreport that crosses a page end is cut as a rectangle, its rows and lines by the page rules; `KeepTogether` decided by its body as laid out; instances per table row split through their own rows, with `KeepTogether` the row moves whole when the instance fits a page | `PlacedOverflow.SheetCutIntoPages` as for a rectangle; `BreakInside` `Avoid` on the item, on the cell in a table | `sub-page-master`, `-cross`, `-cross-keep`, `-tall`, `-tall-keep`, `-tall-cross`, `-tall-cross-keep`, `-content-cross`, `-content-cross-keep`, `-rows`, `-rows-keep`, `-rows-keep-tall`, `-own-small` | How far past a page end the print draws a box that runs on (the subreport's body over three pages in `sub-page-master`; a row higher than a page in `sub-page-rows-keep-tall`) by no rule one case gives: listed, every difference below the body area, where the page clips it |
| Drawing order of the items of one container: two sorts after each other, the first by top then left, the second of that result by `ZIndex` (absent counts as 0), both .NET's `Array.Sort`, an introspective sort that keeps no order among equal keys past 16 items; up to 16 items the order by `ZIndex`, top and left | `Placement.Order` given by the translation (`RdlBoxTranslation.DrawingOrder`); no profile value | `order-many-*` (36 cases of 16 to 200 boxes; the same order on .NET Framework 4.8 and .NET 10; inside a rectangle, `-17-left-rect`, `-40-mixed-rect`; items of mixed kinds, `-20-kinds`; tops 0.01 pt, 0.001 pt and 0.0001 mm apart sort by top, `-17-step-*`), `overlap-order`, `overlap-kinds` | |
| Drawing order: per page the body, then the footer, then the header, each with its items before its own border and under a clip to its area | `PageAreaPaintOrder.BodyFooterHeader`; `PageAreaOverflow.CutAtAreaEdge` (the clips) | `page-hf-1`, `page-hf-3` (`order.txt`, `clips.txt`) | |

Not measured for subreports, the engine's choices: a subreport item that never prints (in a table without rows, in a
hidden item) is still checked, and its problems refuse the report; an item hidden otherwise than a textbox hidden by
an expression (hidden by a constant, or a rectangle, table or image hidden by an expression) still holds the items to its
right at its designed width; a rectangle whose child sticks out past its right edge keeps its
designed width when no subreport changes the width of anything in it; a subreport whose body has no height draws no
border; an item that passes the same parameter twice is refused (`Documents.Rdl.Data.Subreport`); an item hidden by a
constant `Hidden` counts for the reach past the page area, so one that ends more than 0.01 mm past it is refused (the
safe side; before, it printed).

Not measured for a value with a line break, the engine's choice: a word whose first piece alone is wider than the line
(a long word before a number, a run of no-break spaces after one) is cut between characters, as a word of a value without
a break is; the rules of pieces hold only in a text that holds a line break, so a paragraph of several runs without one
breaks as a value without a break does.

Not covered beside the table: a report with an image in its body cannot be written as PDF/UA, as the front-end gives an
image no alternative text (the PDF/UA rules refuse it, `FigureWithoutAlternativeText`; an image in the page header or
footer is an artifact and needs none); a report of text alone can, with a title
and a language from `RdlRenderOptions.Metadata`.

Not built from the README: a no-break hyphen drawn as the font's missing-glyph box where the font lacks it (the
engine draws the hyphen's glyph, as Chromium does); a line whose last glyph reaches past its
advance measured to the end of that glyph's outline ("Kerning by font", measured once with a font outside the folder);
the mixed sizes of one line measured by one font family only (the line is the largest ascent and the largest descent of
its runs, which is the README's largest line height for one font and differs for fonts of other proportions; no case the
reader takes shows it).

**The case test** (`UnitTests.Extensions.Documents.Rdl/RenderingCaseTests.cs`, `ReferencePrint.cs`) renders every case
of `tools/reference/reportviewer/cases` with the family's Lato and compares the page model with the measured files:
the number and size of the pages; every fill and every stroke as the rectangle it covers (a stroked line widened by
half its width across it, a stroked rectangle as a ring of its width, which the engine draws as four fills); every
text line by its text, start, baseline, font (the print's `Lato`, `Lato,Bold`, `Lato,Italic`: family and face) and
size (the print writes 0.001 below the size from 8 pt on) (the engine's texts drawn one after another in one paragraph
joined, the print's texts on one baseline joined while they continue the engine's line); the engine's clips, which must
be among the print's; every image by place and size; the drawing order in every case (`order.txt` where it exists,
else the order of `shapes.txt`, which lists the shapes as the page draws them), but only between things whose areas
overlap by more than the tolerance (fills, border lines, text lines, images; edges that only touch do not overlap). The
order of two things that do not overlap does not show on a page, and ReportViewer's order of things that tie on its sort
key is the order an unstable sort leaves them in (`drift-tall`: .NET's `Array.Sort` of 200 equal keys gives the print's
order exactly), so the reference's "then top, then left" holds only for a few items. A text line's area is the box
around its words in `words.txt` (an estimate of 0.6 em per character only where a case has no such file). Text colour is in no measured file: unit
tests hold it. The tolerance is 0.01 pt
everywhere: the measured files have three decimals and the one-page cases need no other number. Every case is in one
state of one table in the test (`equal`; `listed` and `open`, each held to the largest and the sum of its box
differences and of its text differences apart (the size of one difference is the sum of its edge differences: the four
edges of a box, the start and baseline of a text line), to the signed sum of each edge apart, and to the number of
differences of each kind: pages, fills, border lines, images, clips, order, text lines, fonts; `refused` with its codes); a case in another state or with other
numbers fails the test.

## Known limits (all stages)

Each is documented next to its code as well.

- **Open cases (HTML):** `tpo-nested` and `tpo-plain-passed`: on the page where an image sliced over pages ends,
  Chromium paints the background of the table around it in two pieces and the engine in one, under the bottom line;
  why is not known (the paint order of a table, in *HTML front-end: box generation*). `font-sizes`: its lines are wider
  than the page area, so Chromium shrinks the print (the next item), and its boxes on one line cannot be paired.
  `tools/reference/chromium/open-cases.txt` lists every open case with its reason.
- **A word break in a font without a space glyph (PDF):** a line that ends in a font without a space glyph, for
  instance a symbol font, gets no space in the text of the PDF at its end, so a reader joins its last word to the first
  word of the next line (`WordBreakSpaceTests`).
- **A check made by hand (PDF/UA):** an image that shows words (a logo with a name) gets only its alternative text;
  there is no ActualText option, so a person checks that the alternative text says those words
  (`docs/pdf-profiles-and-accessibility.md`, condition 13-008).
- **Content wider than the page area (HTML):** Chromium shrinks the whole print by the widest page's overflow, up to a
  factor of 1.5, and clips past it (`CalculateOverflowShrinkForPrinting`, pagination_utils.cc); the engine has no page
  scale and lets the content stick out (cases `h-wide-word-little`, `h-wide-word-much` and `hw-nowrap`, a line that does
  not wrap, listed; `HtmlListedDifferenceTests`: below the limit Chromium's print taken back through its scale is the
  engine's).
- **A dash on a sample (HTML):** the engine places each dash as Chromium writes it, in single precision from the page
  area's corner; where a dash's edge falls exactly on a sample of the area comparison, Chromium's print as read back puts
  it a few millionths of a pixel to the other side, so that sample differs (case `bd-lengths-thick`, one dash of a 4 px
  side of 229 px, listed; `HtmlListedDifferenceTests`).
- **A list bullet beside a rounded box (HTML):** Chromium paints a list item's marker after the backgrounds and borders
  of every block box in the flow (CSS 2.1 Appendix E, step 4 before step 7); the engine paints the label before the
  item's body. The pixels are the same, the order of the painted paths is not: a rounded box inside a list item comes
  after the bullet (case `bri-list`, a rounded list item, listed; `HtmlListedDifferenceTests`: with the discs moved to the
  engine's place Chromium's print is the engine's). Case `br-boxes-inside`, rounded boxes inside an item, shows the same
  order and is open: the sizes of two of its boxes are not compared, as the comparison cannot pair them with their
  elements (five on one source line, two boxes).
- **Sizes of block boxes (HTML):** `width`, `min-width`, `max-width`, `box-sizing` and auto horizontal margins are drawn
  on a block box in block flow (cases `sz-*`), not on a box inside a table cell or a page-margin box, whose columns are
  sized by the intrinsic widths of their content: a sized box's share in them is not built
  (`Documents.Input.Unsupported.Size`, `ModelCheck`). `height`, `min-height` and `max-height` are drawn there too: a
  box takes the rest of the page where its height passes the page end, and the next page shows what the pages before
  did not take (case `sz-height-break`: a 300 pt box is 167.25 pt on page 1 and 132.75 pt on page 2); content taller
  than the box passes its end, under what follows it (case `sz-height`). Refused: content that goes on past a page break
  after the box's height ended on the page (`Documents.Layout.OverflowAcrossPages`): Chromium ends the box there, puts
  what follows it below its end on that page and prints the rest of the content on the next page (cases
  `sz-height-overflow-page`, content past the page end; `sz-height-forced`, a forced break inside), where the engine's
  pages show a box's content before what follows the box. The last child's bottom margin leaves a box through its
  bottom edge only where the box is as tall as its content without it: where `min-height` makes the box taller or
  `max-height` shorter, the margin is dropped, so what follows starts right below the box (`MarginCollapsing.HeightIsContent`,
  for both front-ends; Chromium 159, cases `sz-min-height-margin`, `sz-max-height-margin`, `sz-height-margin-*`; the
  first child's top margin is not affected, case `sz-height-margin-top`). Not measured, so as CSS says: the last child's
  bottom margin stays inside a box with a height (CSS 2.1 §8.3.1); a forced break inside a box whose height passes the page end fills
  the page with the box, as any box that breaks does (CSS Fragmentation 3 §5.3).
- **The page area past the sheet (HTML):** Chromium rounds the page area up to whole pixels even where it then reaches
  past the printed sheet, as on A4 without margins, the default page (794 × 1123 px, 595.5 × 842.25 pt, on a sheet of
  594.96 × 841.92 pt); the model holds no page area larger than its sheet, so the engine's ends at the sheet: 0.54 pt
  narrower and 0.33 pt lower (cases `h-page-a4-zero-*`, listed; `HtmlListedDifferenceTests`). A right margin of 0.53 pt
  and a bottom margin of 0.39 pt or more remove the difference (case `h-page-a4-margin-px`).
- **A ligature across the border of an inline element:** the engine's text keeps every character the glyph
  shows, Chromium's print maps it to the first run's characters only (`f<span>i</span>x` reads "fx"; the rule for shaping
  across runs above; case `sr-same-font`, listed; `HtmlListedDifferenceTests`).
- **A spanning cell taller than its rows over a page break:** where a page end cuts the rows of a cell over several rows
  that is taller than them, the engine still gives what the cell asks beyond its rows to the last of them; Chromium 159
  shares it there too, in proportion, as on one page. A cell of 14 lines over 6 rows, five of one line and the third of
  two, cut once: rows of one line of 27.223 pt, the row of two lines of 47.086 pt and a last row of 27.258 pt in
  Chromium; rows of one line of 17.484 pt, the row of two lines of 30.234 pt and a last row of 50.203 pt in the engine
  (case `tg-span-break`, open). A table cut twice so takes 3 pages where Chromium prints 2. A tall spanning cell in a repeated
  header or footer gets Chromium's row heights, but the table takes 2 pages where Chromium prints 3, as before. Not
  built yet.
- **Cells aligned on the baseline in header and footer rows (HTML):** in a `thead` or `tfoot` row Chromium 159 lines
  the cells' first baselines up: a 9 pt cell beside a 20 pt cell moves its line down to the 20 pt line (both at 34.5 pt).
  The engine keeps each cell's content at its top there (the 9 pt line's baseline at 24 pt), as Chromium does in the
  rows of a table's body, also in one whose first cell is a `th`. The rows are as tall in both, so nothing else moves; both border models (case
  `tv-baseline-header`, open). Not built yet.
- **A separated cell's border of one colour with sides of different widths (HTML):** Chromium fills such a border as one
  shape on whole pixels, the engine as four rectangles at the laid-out edges, so a side whose edge is not on a whole pixel
  lies up to a pixel apart (a cell with 6 pt on top and 0.75 pt on the other sides: the right side at 37.184 to 37.934 pt,
  Chromium 37.5 to 38.25; the bottom at 40.734 to 41.484, Chromium 40.5 to 41.25). Printed at 96 dpi the two paint the same
  pixels but one, and the comparison, which pairs the shape only with rectangles that sample to it, counts the whole border
  as differing (case `ts-border-widths`, open). Also in rows aligned at the top. Not built yet.
- **Forced breaks in tables (HTML):** a forced page break (`break-before` or `break-after: page`, or `page-break-*:
  always`) on a body row, a row group or a cell, or on the first block of a cell (also one inside a block) or after its
  last, ends the page before that row, or after it, as Chromium 159 prints it (cases `tb-row-*`, `tb-group*`, `tb-cell*`);
  the header rows repeat on the next page. In a header group, before or after a header row and before the first body row
  below header rows alone (no caption above them) Chromium takes no break, and neither does the engine
  (`tb-header-ignored`). Inside the table's footer group kept together (`break-inside: avoid`, the user-agent style of
  `tfoot`) Chromium takes no break either, at any depth: on its rows, its cells, a cell's first block, after a row,
  between two blocks of a cell, on a list item in a cell, on a row of a table in a cell, wherever the footer stands in
  the source (`tb-footer-ignored`, `tb-footer-source`, `tb-footer-deep`); the HTML front-end leaves these breaks out,
  before any refusal of a break inside a cell. A
  break before or after the footer group itself is taken, after it as a break after the table (`tb-group-footer`,
  `tb-footer-after`), and a footer group with `break-inside: auto` breaks as a body group (`tb-footer-auto`; a break
  deeper in its cells is refused as in a body row: `tb-footer-auto-cell-refused`, `tb-footer-auto-item-refused`,
  `tb-footer-auto-nested-refused`). Chromium
  does take a break inside a kept footer taller than a quarter of the page area, as it does not repeat such a footer
  (case `tb-footer-tall`, open: the engine leaves it out, as the front-end does not know the footer's height). A break
  before the first row moves the whole table, also when its caption is at the bottom (`tb-caption-bottom`). Refused: a
  break between two boxes inside a cell, where Chromium cuts the row and the cell goes on on the next page beside its
  row's other cells (`Unsupported.Value` at the element; under `Warn` the break is left out), also one on a row of a
  table that stands in a cell of another table (`tb-nested-refused`); a break before a row that a cell of an earlier row
  spans, where Chromium keeps the spanning cell's content on the first page and makes the row after the break taller
  (`TableBreak`, `tb-row-span-refused`); and a break before the first body row below a caption at the top, which Chromium
  takes below the caption, and below the header rows when the table has them, which repeat on the next page
  (`TableBreak`, `tb-caption-refused`, `tb-caption-after-refused`, `tb-caption-header-refused`). Inside an inline-block a
  forced break is not taken, as in Chromium (`tb-inline-block`). In a table with a footer group the break is taken, and the
  footer is drawn once after the last row, not at the end of every page (the limit below; case `tb-footer-forced`,
  listed); a second footer group is a row group in its place, where the break is taken (`tb-footer-second`, listed). A forced break inside a box kept together (`break-inside: avoid`): Chromium takes it where the box stands, the
  engine first moves the whole box to the next page (cases `tb-avoid-forced`, `tb-avoid-forced-table`, open). At a forced
  break below a row with fewer cells than the next, the line that closes the page is 1 px longer than Chromium's (case
  `tb-row-fewer-cells`, open).
- **A repeated table footer (HTML):** Chromium repeats a footer group at the end of every page its table is on when the
  group is at most a quarter of the page area and does not break inside (`break-inside: avoid`, which the user-agent
  style sheet gives `tfoot`), as it repeats a header group (`TableLayoutAlgorithm::Layout`); the model's table has no
  footer group, so the engine draws the footer once, after the last body row (case `tf-pages`, listed;
  `HtmlListedDifferenceTests`). With `break-inside: auto` on the footer group Chromium does not repeat it either
  (case `tf-pages-auto`), and a table on one page prints the same in both (case `tf-after`). The same with a forced
  break before a body row (case `tb-footer-forced`, listed): the page count is the same.
- **A link in a repeated table header row (HTML):** the engine writes the link's annotation from the header row's first
  copy only; the copies on later pages are artifacts, which carry no annotation (ISO 14289-1 §7.18.1: an annotation is
  tagged). Chromium 159 writes the link twice on every page that shows the header, at the same rectangle (case
  `lk-header-row`, listed; `HtmlListedDifferenceTests`). The print is the same.
- **A link around an inline box (HTML):** the engine writes one link area per line part of the link, over its text and
  the boxes inside it: the link is one thing to click, described once, and a link annotation's `/Rect` may be any
  rectangle (ISO 32000-1 §12.5.6.5). Chromium 159 writes one rectangle for the link's text before the box, one at the
  box's border box and one for the text after it (case `ib-link-span-inside`: 51.75..81.75, 81.75..109.5 and
  109.5..140.25 pt on the first line, where the engine's area is 51.504..140.18 pt; listed; `HtmlListedDifferenceTests`).
  Each of the engine's areas is the rectangle around Chromium's of its line. The print is the same.
- **An inline box that ends on a justified line (HTML):** Chromium 159 can end such a box 1/64 px past the page area,
  and then shrinks the whole page as for content wider than the page area (above), by 112/112.015625 on a page area
  112 px wide, lays it out one pixel wider and clips it at the page area. So every justified line of that page runs
  0.75 pt past the line's end, each space up to 0.25 pt wider, and the box's end border is cut off. The engine justifies
  each line to its end. Seen in one of ten measured paragraphs where a box goes on over a justified line or ends on
  one (case `ib-break-justify`: "kk ll" in a box with 5 pt padding and a 1 px border, listed; `HtmlListedDifferenceTests`;
  the cases `ib-justify-*` are equal). Which rounding of Chromium's makes the 1/64 px is not known, so the engine cannot
  tell when it happens.
- **A soft hyphen or a zero width space at an element's end where the line breaks (HTML):** where a soft hyphen ends an
  element and a space follows it, or a space and the next element's start (`<span>cc&shy; </span>dddd`, `cc&shy; <span
  class="bd">dddd</span>`), Chromium counts that space for the line and moves "cc" to the next line where the line is up
  to 2.69 pt too narrow for it; the engine keeps it. Before an empty padded or bordered box (`cc&shy;<span
  style="padding: 0 2pt"></span> dddd`) Chromium leaves the justified line 3.9 pt short; the engine fills it. On a
  justified line that ends in a soft hyphen or a zero width space at an element's end (`<span>cc&shy;</span>dddd`) the
  engine measures the line 0.07 pt wider than Chromium. Open, case `ib-box-end-invisible`.
- **Preserved spaces beside a box (HTML):** under `white-space: break-spaces` a letter after a preserved space and a
  line feed stands 0.27 pt left of Chromium's (the kerning across the space: "y" at 14.425 pt, Chromium 14.695), and on a
  justified line a padded box that ends in two preserved spaces gives one of them a share where Chromium gives neither.
  Open, case `ws-break-spaces-box`.
- **vertical-align beside a forced break (HTML):** an element with `vertical-align` right after or before a `<br>` has
  Chromium's lines, but its row is 0.2 to 0.5 pt higher or lower: 49.0, 49.2, 49.0 and 49.0 pt for `4pt`, `super` and
  `-4pt` after a `<br>` and `4pt` before one, Chromium 48.8, 48.8, 49.5 and 49.5 pt. The case comparison does not see a
  difference that small, so no case pins it.
- **The end edge of an inline box at a forced break or a hanging space (HTML):** where collapsible white space follows a
  `<br>` inside a box (`<b style="border-right: 1pt solid">Name:<br>\n</b>value`, the usual way HTML is written), the
  engine draws the box's end edge at the start of the next line, Chromium on the break's line (border at 20.25 pt on line
  1, the engine 15 pt on line 2); without the white space both keep it on the break's line. The edge is placed with the
  last cluster before it, and the white space lies between the break and the edge in the text, so the edge cannot go back
  to the break's line without moving the white space or the break. A box that holds only a `<br>` at the end of a block
  makes a second line (a row of 45 pt, Chromium 30 pt), and under `pre-wrap` the end edge of a box that ends in a hanging
  space stands before the space (36.0 pt, Chromium 38.25 pt). Open, case `ib-box-end-break-space`.
- **What follows the row of an image sliced in a table (HTML):** Chromium lays an image taller than the page area out
  whole on the page where it starts and draws it in slices on the following pages. It ends the image's row on the next
  page, as tall as the rest of the image, also past the page end. In a row of two or more cells the next row starts
  below that end, or at the top of the following page, drawn over the slices still to come (a 408 pt image: the next
  row at 24.75 pt on page 4, over the last slice, which ends at 60 pt; a 588 pt image: on page 4, over the third of four
  slices). In a one-column table the next row starts below the last slice, as in the engine (case
  `a4-image-single-cell`, equal). After any table, what follows does not wait for the slices: it starts at the top of the
  following page, over them (24.75 pt). The engine starts what follows below the last slice in every shape (72.75 pt), so
  no text is drawn over an image; that place is the whole difference (cases `a4-image-in-cell`,
  `a4-slice4-cell-row-after`, `a4-row-image-row`, `a4-two-image-rows`, listed; `HtmlListedDifferenceTests`). In a table
  inside a cell (`a4-image-nested-table`, listed with them) the engine also draws the inner table's bottom line and the
  outer row's line one below the other (60 to 61.5 pt) where Chromium draws them as one (60 to 60.75 pt): Chromium ends
  the outer row as tall as the rest of the image as well, which comes with drawing over the slices; the test states
  the 0.75 pt and finds no other difference. The other cells of the
  image's row go on below the slices, as Chromium prints them (`CellsBesideSlices.Below`).
- **A repeated header row over a slice (HTML):** on a later page where a table repeats its header rows and goes on with
  the slices of a piece taller than the page area (a row still to come), Chromium still moves the piece up a whole page
  area, so the slice starts at the top of the page area (12 pt), and draws the header over it: 16.5 pt of the piece are
  never shown. The engine draws the header, then the slice below it (28.125 pt), so the piece shows whole and once, and
  what follows the slices in the table starts that much lower; where Chromium starts the next row in an empty part below
  the header on the page of the last slice, that row goes on 0.375 pt higher on the next page than the engine's, which
  starts it there. The same on the page of the rest of a 228 pt image where the header is repeated because a cell of
  the image's row beside it goes on (text, or the cell's empty part down to the row's end): the text beside the rest and
  what follows the table start 16.125 pt lower in the engine, by the header's room, and in a cell of thirty lines one
  line moves on to the next page (`a4-header-image-beside-lines`, `a4-header-image-228-beside-fit`, `-beside-line`,
  `-beside-two-pages`, `a4-header-row-image-228-beside-line`; over the rest of an image in a
  table nested in the cell, `a4-header-nested-image-228`). That is the whole difference (cases
  `a4-header-image-360-image`, `a4-header-row-image-row`, `a4-header-image-row-image`, `a4-header-two-image-rows` and
  those six, listed; `HtmlListedDifferenceTests`). Beside an empty cell with a background
  (`a4-header-image-228-background-beside`, open) the engine also paints that background on the page of the rest, 15,288
  px of it from 28.5 to 92.25 pt, where Chromium paints none: the header does not explain that. A writer does not want a header over an image, so the engine does
  not copy it.
- **Percent columns (HTML):** drawn in the fixed layout of a table of any width, alone or beside columns without a
  width (cases `tp-*`), and in the automatic layout (cases `tpa-*`); in the fixed layout beside a column of a length,
  at 100 % or more beside a column without a width, and on cells they are refused, and so are, in the automatic layout,
  the combinations no case measured (Tables). A fill column is never narrower than its content's min-content width in a
  table of a length either (`twd-table-narrow` b and d: 40 pt, which Chromium keeps, the content overflowing; listed,
  `HtmlListedDifferenceTests`). A percent column is never
  narrower than its content's min-content width, where Chromium lets the content overflow (as for a fill column,
  `tl-fixed-fill-wide-word`). The percentages are of the table's width less its outer half borders; the engine and
  Chromium both take that half border from the widest line at the table's edge in any row, on every page (cases
  `te-left-first`, `te-left-later`, `te-right-first`, `te-right-later`, `te-table-border`, `te-break`), and each cell
  is inset by half of its own line. Percent columns in a table whose rows have outer borders of different widths are
  not measured (the `tp-*` cases have one border width).
- **A face that only a page-margin box uses (HTML):** Chromium has not loaded an `@font-face` face that no body text
  uses when it prints the margin boxes, and prints that text in its fallback serif face; the engine draws the face
  (case `pm-family-unused`, the same in three prints, listed; `HtmlListedDifferenceTests`). Used in the body too, the
  face prints in both (case `pm-inherit-family`).
- **A zero width non-joiner in the text:** Chromium's print keeps U+200C in the text of its PDF, in the word it
  lies in; the engine's PDF does not (case `sr-zwnj`, listed; `HtmlListedDifferenceTests`).
- **A link around generated text:** Chromium writes two link annotations for such a link on a line, one around the
  generated text and one around the element's own; the engine writes one, their union (case `mx-gen-link`, listed;
  `HtmlListedDifferenceTests`). A link area is not printed.

- **Layout:** negative margins (refused as unsupported); `vertical-align: baseline`
  in cells; column gaps and column styles; the separated border model; diagonal joins of differently coloured
  borders of table cells; a keep rule moves a break into an earlier table only between its rows, not to a cut inside a row (a cut
  depends on where the page ends, so a table offers no early break there); bottom padding and a bottom border taller
  than the page area overflow the page they start (as in Chromium) when the box ends the document, and are refused
  (`Documents.Layout.DoesNotFit`) when content follows them; a table cell whose content does not fit under
  the repeated header and, on a page without the header, does not fit with its last child's bottom margin and the
  cell's bottom padding is refused, where Chromium prints it (case `fr-header-cell-margin`); a table header taller than
  the page is refused (`Documents.Layout.DoesNotFit`; Chromium cuts it like a body row); a table row taller than the page
  only through its cells' padding is refused (Chromium prints it on a fresh page and lets the padding overflow; case
  `fr-old-row-taller-by-padding`; through the HTML front-end the engine cuts that row on the first page as a last
  resort, which then shows only the table's top line and the cell's sides, and prints "w" on the second with its padding
  passing to the third, as Chromium does: Chromium's blank first page, with the 0.75 pt top line at the top of the
  second, is the whole difference, `HtmlListedDifferenceTests`); a table
  row without cells is refused as input (`Documents.Input.Invalid.Table`; Chromium lays it out with no height) — each
  pinned with Chromium's pages in `ListedDifferenceTests`; under `EmptyRowParts.Avoid` and `MonolithicOverflow.Refuse`,
  the defaults, a table row that continues from the page before, whose rest fills the page area with only the half of
  its grid line below past the page end, is refused (`Documents.Layout.DoesNotFit`) when another row follows it (under
  `Allow` the line passes the page end, as Chromium prints it; under `Slice` the rest is cut at the deepest place;
  `RowEndTests`, `A_continued_row_whose_lines_fill_the_next_page_is_refused_under_Avoid`); through the HTML path, a
  table part that does not fit the page and cannot be broken is refused (`Documents.Layout.DoesNotFit`, with the room
  it had and the line of its element) where Chromium prints it (cases `a2-cells-end-page-top`, where Chromium leaves
  the first page blank and prints the row whole on the next, `fr-header-cell-margin` and `fr-header-pad-box-50`; the
  status file pins each as refused); a paragraph with a page counter that breaks across pages is re-broken with each page's
  number; a document that shows its page count is laid out at least twice (page-count fixpoint); one without is
  laid out once.
- **Work in nested tables:** a box inside k nested tables is laid out up to 2k + 1 times on a page (each table
  measures every table inside it at unlimited height; a cut cell is laid out in the cut and once more for what is left
  of it), so t nested tables that break across a page cost 2 (t + 1)(t + 2) layout calls: quadratic in the depth, not
  exponential (`TableNestingCostTests`). At the nesting limit, measured on .NET 10 x64 on 2026-11-18: 63 nested one-cell
  tables that break across 2 pages take 8,320 calls (24,704 with repeated grid lines, which make it 4 pages), 3 to 5 s,
  1.5 to 1.8 GB allocated in all with about 111 MB of process memory at the peak, and 672 KB of stack; 64 nested blocks
  take 130 calls, a quarter of a second, 10 MB and 304 KB of stack. The cost per page is not constant: the same nesting
  over 20 pages takes 155,776 calls, 74 s and 68 GB allocated (peak about 150 MB), and over 200 pages it does not finish
  in 30 minutes, because a paragraph and the boxes around it are laid out again on every page. A layout result kept
  within the page and carried from page to page is not built.
- **Text decoration:** only solid lines of the automatic thickness and position exist: `text-decoration-style` other than `solid`, `text-decoration-thickness` and `text-underline-offset` other than `auto`, `text-underline-position` other than `auto`, `text-emphasis` and `text-shadow` are not in the model. `text-decoration-skip-ink: all` is not in the model (`auto` and `none` are). Under whole-pixel metrics a line's top is rounded to a whole pixel counted from its line box's top, so it lies a whole number of pixels from its text's baseline; Chromium paints each baseline at a whole pixel of the page and its lines from there. Where line tops lie on whole pixels the two are equal (every case but one); where they do not, each line lies the same distance from its baseline in both and moves with the engine's unrounded baseline, by at most half a pixel (case `dl-fraction`, 17 of 18 rows; pinned by `TextDecorationTests.Where_a_line_top_is_off_the_whole_pixel_each_line_lies_from_its_baseline_as_in_Chromium_and_moves_with_the_unrounded_baseline`).
- **Against Chromium:** at most font sizes Chromium's text is narrower than the font's advances, by a share that
  depends on the size (0.039 % at 10 pt, 0.071 % at 11 pt, more at small sizes; none at 9, 10.5 and 12 pt), so a line
  that fits in Chromium by less than that share of its text width can break one word earlier in the engine. By
  default (`FontSizeRounding.Exact`) the engine keeps the font's exact advances; `FontSizeRounding.FlooredToPixelFractions`
  shapes at Chromium's two sizes, and `LengthRounding.SixtyFourthPixels` rounds the width of each text item up to
  1/64 px as Chromium's line breaker does. The HTML front-end sets both, and every word of the `ta-*` cases is where
  Chromium prints it within 0.01 pt. The code front-end keeps both exact. The reference cases that pin lengths use sizes Chromium keeps exact
  (`tools/reference/chromium/README.md`, "Where Chromium is not exact"). With `line-height: normal` Chromium's line is
  the font's ascent, descent and line gap each rounded to whole pixels (Lato at 12 pt: 19 px, 14.25 pt, where the
  font's values give 14.4 pt), and it floors the half-leading above a line to a whole pixel; with the default
  `FontMetricRounding.Exact` the engine keeps the font's exact values, so a line of `normal` height and a baseline's
  place in its line differ by less than a pixel, and with `WholePixels` it rounds as Chromium does (every line of the
  Lato cases `f-lato-*` and `f-mixed-lato` within 1/64 pixel; `FontMetricRoundingTests`). Under `Exact` and an explicit
  line height a baseline's place in its line differs more: the largest measured difference is 1.16 px (0.87 pt, Lato
  10 pt at `line-height: 1.5`, case `fr-lh-first-baseline`, `LineBoxReferenceTests`); and where a line mixes font sizes
  under a line height given as a length, the boxes' rounded metrics decide the line's height, so the engine's line can
  be up to about half a pixel taller or shorter per line: ten lines of 15 pt with a 20 pt word on two of them fill a
  150 pt page in Chromium and need a second page in the engine under `Exact` (case `fr-lh-mixed-sizes`; with `WholePixels`, as the HTML front-end
  prints it, the case is equal). Chromium keeps every length
  of its layout in its unit of 1/64 pixel: a line height given as a length or a percentage is rounded to it, a number
  times the font size is floored to it (Lato 11 pt × 1.3 = 19.0625 px, not 19.067). The engine takes a line height as
  it is given, under either policy, so pages can differ: three lines of 20 pt on a 60 pt page area are 2 + 1 lines in
  Chromium and 3 on one page in the engine, and US Letter with 12 pt text and a line height of 14.4 pt or 120 % has 49
  lines a page in Chromium and 50 in the engine (cases `f-length-three`, `f-length-nine`, `f-letter-length`,
  `f-letter-percent`, `f-length-15004`, `f-number-1501`; `ChromiumLineHeightTests`, which pins both page counts). A
  line height given in Chromium's unit gives Chromium's pages: in all eight measured cases the same pages and words, and
  every baseline Chromium's once rounded to a whole pixel (`ChromiumLineHeightTests`,
  `A_line_height_given_in_Chromium_s_unit_gives_Chromium_s_pages_and_baselines`); a front-end that follows Chromium
  hands the engine its line heights in that unit. The difference that remains: Chromium paints a text baseline at the
  nearest whole pixel while the line keeps its place, so a baseline's ink can lie up to half a pixel (0.375 pt) from
  the engine's; it never moves a line. Chromium also paints grid lines at whole pixels, up to 0.5 pt from where layout puts them (`a2-rowspan-blocks`, `RowPartTests`).
  The font's line metrics come from the table Chromium reads on Linux (Fontations): OS/2 typographic metrics when the
  font sets USE_TYPO_METRICS, whatever the table's version, otherwise 'hhea' (the same values for Lato, not for Theano
  Didot); this is the reference — on Windows and macOS Chromium takes the metrics from the platform, and which table
  that is, is not documented. These metrics move every inline box, not only lines of `normal` height. At 0.37
  and 0.38 pt (about half a pixel) Chromium's print shows no text at all and gives the lines no height (it floors the
  font size to 1/100 pixel first, so at 0.38 pt, 0.5067 px, Lato's ascent is 0.49 px and rounds to 0); the engine
  draws the text, and at 0.38 pt with `WholePixels` gives each line a pixel (cases `f-tiny`, `f-tiny-038`;
  `FontMetricRoundingTests`). A line height smaller than its text (12 pt text on 7.5 pt lines, or 0)
  overflows its line; Chromium paints such overflowing glyphs again at the next page's edge and adds a page for the last
  line's overflow, the engine paints them once. HarfBuzz gets up to 5 characters of context from Chromium when a piece is shaped again; the engine shapes the piece alone. None of the lookups the engine applies reads context, so no measured case differs. Chromium's 1/64 px positions: line extents differ by up to 0.056 pt at 75 pt.
  Page breaks, measured in Chromium's print and pinned with both results (`ListedDifferenceTests`, cases `fr-old-*`):
  a forced break after only empty boxes is not taken (Chromium leaves a blank page first); a forced break inside a box
  kept together moves the whole box to a fresh page first (Chromium breaks there at once: a break inside a box that
  holds a forced break is perfect before the box's keep applies, `CalculateBreakAppealInside`); an empty box whose
  margin carries it past the page end stays at the page end, so a keep before it holds (Chromium breaks before it); a
  box kept together does not hide a better breakpoint before it (in Chromium it does, in one shape: `n0 n1 o0 o1 | p0`
  where the engine prints `n0 | n1 o0 o1 p0`); an empty box past the end of the last page adds no blank page; a paragraph that moved to a new page whole counts only
  its orphans before a break on that page, where Chromium counts its widows there too (it differs only where widows are
  more than the page holds: 7 of 1,792 measured documents; `InlineLayout.BreakWhereFull`; cases `fr-moved-para-widows-4`, `fr-moved-para-widows-3-control`). Under `CutRowAlignment.RestAlignedInItsPart`, the code front-end's
  default, the rest of a cut cell aligned `middle` or `bottom` is aligned in the rest of its row (Chromium puts the content of
  every cell of a cut row at the top of its part on every page, which `TopOnEveryPage`, the HTML front-end's value, follows:
  cases `fr-old-cut-cell-*`, `fr-cut-row-*`, `CutRowAlignmentTests`); a margin dropped at a row cut does not stay in the row's height
  (Chromium keeps the uncut height: the rest of the row is 12 pt taller; case `fr-old-margin-at-row-cut`, listed
  through the HTML front-end too, `HtmlListedDifferenceTests`, where that height is the whole difference). Where a
  cell's lines all fit and only its bottom padding or grid line does not, at the top of a page the engine cuts the row
  as a last resort, where Chromium leaves the first page blank and prints the row whole on the next (cases
  `fr-f4-padding-page-start`, and `a2-row-end-pad-past`, `a2-row-end-pad-past-after` with 12 pt of bottom padding that
  passes Chromium's second page by 7.5 pt, listed through the HTML front-end too, where the engine's first page is
  Chromium's second without its last line, and `a2-cells-end-page-top`, refused by the HTML path); a row that starts a later page,
  after a break between rows, and is taller than the page area only through its cells' padding is cut before its last
  line, where Chromium prints all its lines on that page and lets the padding overflow (cases
  `fr-row-later-page-padding-overflows`, `fr-row-later-page-padding-overflows-two-cells`). Under
  `TableEndOverflow.ContinuesOnNextPage`, the HTML front-end's value, such a row and a row that continues from the page
  before keep their lines and their padding continues on the next page, as Chromium prints it, where every cell of the
  row that passes the page end has content on the page that fits, beside cells that end above it (cases `fr-continued-pad-past-*`,
  `fr-row-later-page-padding-overflows`, `a4-continued-cell-pad-bottom-30`; `TableEndOverflowTests`). With a row after
  it, the line between the two rows is drawn there once, as the upper half that passed, and the next row keeps the room
  of the lower half without drawing it (cases `fr-continued-pad-past-33-next-row`, with a 6 pt and a 2.25 pt line
  `-line-6pt`, `-line-2-25pt`, and `-taller-than-page-next-row`). Still cut so: a row below a repeated header row (`a4-continued-cell-pad-bottom-30-under-header`, below).
  Padding that passes by more than the page area takes the whole next page and the rest the page after, as in Chromium;
  without a row after the table Chromium then starts what follows 0.75 pt below the page's top, over the padding, where
  the engine starts it below the padding (case `fr-continued-pad-past-taller-than-page`, listed through the HTML front-end,
  `HtmlListedDifferenceTests`, where that start is the whole difference: text over a table is not what a writer wants,
  as with what follows a sliced image).
  Beside a cell whose bottom padding passes the page end, the cells of the row that ended above the page end give the
  next page nothing: it continues only what passed. Chromium gives the next page, besides what passed, the largest
  whole bottom padding of those cells, which had its room on the page before: empty space printed a second time, which
  no writer wants. The line below the row lies, as Chromium prints it, 13.125 pt below the next page's top beside 12 pt
  of padding (`fr-row-later-page-padding-overflows-two-cells`), 7.125 pt beside 6 pt (`-two-cells-pad-6`) and 19.125 pt
  beside 6 and 18 pt (`-three-cells`), where the engine's lies 1.125 pt below it, as Chromium's does beside no such cell
  (`fr-row-later-page-padding-overflows`); listed through the HTML front-end, `HtmlListedDifferenceTests`, where that
  padding is the whole difference.
  Under a repeated header row, a cell whose box's bottom padding does not fit on a page with the box's content: where
  the header is repeated, Chromium cuts the row below it because its line fits and only its padding does not, and so
  does the HTML front-end (`EmptyRowParts.Allow`); on the next page Chromium repeats the header above the rest of the
  padding, where the engine leaves it out (`fr-header-pad-box-72`); the code front-end leaves the header alone on the
  first page (`EmptyRowParts.Avoid`). Where the header is more than a quarter
  of the page area, neither repeats it and both print the same pages (cases `fr-header-pad-box-20`,
  `fr-header-pad-box-36`, `fr-header-pad-grid-36`, `fr-header-pad-top-36`), as they do without the header row
  (`fr-header-pad-none-36`). Padding taller than the page area with content after it is refused (the limit above;
  `fr-header-pad-box-50`).
  A keep-with-next on the last paragraph inside boxes whose bottom padding goes to a page of its own holds across that
  padding: the engine then breaks the next paragraph against its orphans, widows or keep (`a0 | a1 | j0 | j1 j2 z`),
  where Chromium breaks before it and the page with the padding holds nothing else (`a0 | a1 | (blank) | j0 j1 j2 | z`).
  Where the keep-with-next is on the outer box, with `orphans` 1, without the padding or without the keep, both print
  the same pages (cases `fr-kwn-pad-*`).
- **Deliberate deviations from CSS:** header and footer areas are taken from the page area, not from the margins
  (as in RDL and Typst); an image with both width and height fits inside that box keeping its ratio (CSS would
  stretch); where a page break cuts the rows of a cell over several rows, the height it asks beyond them goes to its last
  row (on one page it is shared as Chromium shares it, "Heights"; over the break Chromium spreads it too: with an image
  sliced in a cell that spans two rows, case `a4-image-rowspan`, the engine keeps the second row on the first page and
  starts the next row below the last slice, where Chromium puts the second row beside the first slice and draws the
  next one over the second slice; listed, `HtmlListedDifferenceTests`); a page that cannot hold a table's header plus some body
  continues without the header. A line breaks before and after an image in it also next to a character of the Unicode
  classes GL, WJ or ZWJ (a word joiner, a zero width joiner, a narrow no-break space), where CSS Text 3 §5.5 asks for
  no break ("with the exception of U+00A0 NO-BREAK SPACE, there must be no soft wrap opportunity between atomic inlines
  and adjacent characters belonging to the Unicode GL, WJ, or ZWJ line breaking classes"): the engine breaks as the
  reference does, Chromium 159 (`LineBreaker::CanBreakAfterAtomicInline` and `CanBreakAfter` break there; case
  `ii-joiners`, whose lines break as Chromium's; it is listed because the PDF's text drops the joiners, which
  Chromium's keeps).
  Where nested decorating boxes each draw an underline and an overline, the underline and the overline of one box are
  painted together, outermost box first, where CSS 2.1 Appendix E (step 7.2.1.4.1.1) paints every underline, in tree order,
  before every overline: the engine paints as the reference does, Chromium 159 (`TextDecorationPainter::PaintUnderOrOverLineDecorations`
  loops over the applied decorations and paints each one's underline, then its overline; `TextDecorations`).
- **A column with a given width in the automatic table layout follows Chromium, not CSS Tables 3,** for its minimum
  (`TrackSize.Preferred`). CSS Tables 3 §3.8.2 gives a table-column the outer min-content width "max(min-width,
  width)", so a `col` length would be a minimum and a table too narrow for its lengths would overflow. Chromium
  (`table_layout_algorithm_types.cc`, `TableTypes::CreateColumn`: the column's minimum is its `min-width`, its width
  only its maximum) shrinks such a column towards its cells' min-content instead (case `tw-pref`, `squeeze`: a 120pt
  column printed 96.492pt wide in a 150pt table). The engine follows the measured browser: the faithful-subset rule
  takes Chromium as the reference. The maximum agrees in both: the larger of the width and the cells' min-content
  (§3.8.2, "max(min-width, width, min-content width, min(max-width, width))").
- **Header rows are repeated only up to a quarter of the page area**, as Chromium prints them: a header taller than
  that is shown on the table's first page only (`TablePage.RepeatsHeader`; `HeaderRepeatTests`, cases
  `a6-header-quarter-*`: on a page area of 180 pt a header of 45.0 pt is repeated and one of 45.75 pt is not, on 360 pt
  90.0 and 90.75; cases `fr-old-header-quarter-*`: on 150, 180 and 240 pt a header with bottom padding exactly a quarter
  high is repeated and one 0.75 pt higher is not). The limit is the one CSS Tables 3 §6.2 states for repeated headers
  ("up to one quarter for header rows"), and Chromium's: in
  `third_party/blink/renderer/core/layout/table/table_layout_algorithm.cc`, `TableLayoutAlgorithm::GenerateFragment`
  (read in the source of Chromium 150; the measured browser is Chromium 159), a header group is repeated when two
  conditions hold: its block size is at most a quarter of the fragmentainer's block size, and its `break-inside` has an
  applicable `avoid` value. The engine checks the first condition only. Its header rows have no `break-inside` value
  of their own in this respect: they are repeated as the header groups of the measured cases, which carry no
  `break-inside` in their documents and which Chromium repeats. The decision is made once, where the table's first
  fragment is laid out, and the table's break token carries it to its later pages
  (`TracksBreakToken.RepeatsHeader`): a header not repeated on the first page is never repeated later, as in Chromium,
  which does not start repeating on a later fragment. The fragmentainer's block size is the height of the page area
  (`ConstraintSpace.FragmentainerBlockSize`): it does not depend on where the table starts on its first page
  (`HeaderDecisionTests`), and the measurement of a cut table cell with unlimited height carries the value of the page
  it measures for, so a table inside a cell decides there as on the page. Under an outer table's repeated header the
  page area is less by the room that header takes, as Chromium reserves it for the rows below it
  (`ConstraintSpaceBuilder::ReserveSpaceInFragmentainer`): on the outer table's first page the header, on its later
  pages the header and the outer half of the outer table's top grid line, which the repeated header draws whole there
  (`TableLayoutAlgorithm::GenerateFragment`; `TablePage.Reserved`). On a page area of 180 pt below an outer header of
  one line a nested header of 39.75 pt is repeated and one of 42.75 pt is not, in both (`a6-nested-under-header-h2400`,
  `a6-nested-under-header-h2700`, `a6-nested-under-header-h2700-n16`; 42.75 pt is less than a quarter of 180 pt and
  more than a quarter of 180 pt less the outer header). The limit is 41.0625 pt for a nested table that starts on the
  outer table's first page (`a6-nested-first-h2525`, `-h253125`: 41.0 and 41.0625 pt, both repeated) and 40.96875 pt
  for one that starts on its second page (`a6-nested-late-h2521875`, `-h2525`, `-h253125`, `-h2700`: 40.96875 pt
  repeated, 41.0, 41.0625 and 42.75 pt not), also where the outer table clones its lines at a break
  (`a6-nested-late-clone-h2525`); with 6 pt grid lines the later-page limit is 39.0 pt (`a6-nested-late6-h1800`,
  `-h1850`), and below two outer headers each takes its share, 36.9375 pt (`a6-nested-late-d3-h2100`, `-h2125`; pages
  and words equal to Chromium's under every profile, `HeaderRepeatTests`). A nested header of 45.0 pt in a cell with 12 pt padding is a
  quarter of the page area and is repeated on every page (`a6-nested-header-pad12-h2925`); one of 60 pt is shown on page
  1 only, whatever the last page holds (`a6-nested-header-h4425-n14`, `-n16`, `-n20`, `-n26`: 7, 9, 2 and 8 rows on the
  last page, where 7 fit below the header).
- **Empty row parts are a policy, not a deviation** (`LayoutProfile.EmptyRowParts`). Chromium cuts a row wherever its
  cells can break, so a page may end with a part of a row that shows nothing (a row of empty padded blocks after other
  rows) or start with one (the rest of a row whose text ended on the page before; case `a3-mirror`). With
  `EmptyRowParts.Allow` the engine cuts where Chromium cuts in the measured cases, also in
  one more respect: a row whose cells all end on the
  page, with only the half of the grid line below it past the page end, is not cut but moves to the next page whole
  (cases `a2-cells-end`, `a2-cells-end-header`, `a2-cells-end-text`: the one step of 42, one pixel apart with and
  without a repeated header row, where this decides; under `Avoid` the row moves whole as well, and keeps its cells'
  line on the page and is cut only where it cannot move, at the top of a page). The same pages and words (cases `a2-padded-blocks`, `a2-line-breaks`, `a3-mirror` and
  their whole-pixel forms `a2-padded-blocks-px`, `a3-mirror-px`, with `FontMetricRounding.WholePixels`; `RowPartTests`,
  Fluent), and where every length is whole pixels the grid lines in the same places within 0.1 pt. A row whose lines all
  fit on the page but whose bottom padding or border does not moves to the next page whole under both values, as
  Chromium moves it (`a2-row-end-bottom-padding-30`, a cell of five lines with 30 pt bottom padding below six lines:
  `a0`..`a5` on page 1 and `b0`..`b4`, `after` on page 2; `PinnedDifferenceTests`). Chromium paints grid
  lines at whole pixels, the engine where layout puts them; where lengths are not whole pixels they differ by up to
  0.5 pt (`a2-rowspan-blocks`, a cell over two rows beside 10 pt blocks; 0.25 pt in `a2-padded-blocks` and
  `a3-mirror`). Whether the engine paints grid lines at whole pixels is left to the HTML front-end's stage. With `Avoid`, the code front-end's default, a
  cut where a part shows nothing is a last resort: the row moves to the next page whole, and is cut there only where it
  cannot move (at the top of a page), so no table is refused for it (`Tracks/TableBreaks.cs`, `CutShows`; one refusal
  of a row whose line below does not fit is listed under "Layout" above); where a row
  shows nothing over more than a page this needs a page more than Chromium. Reason for that default: an empty strip of
  a row reads as a layout fault in a report, and avoiding it costs nothing where the row can move.
- **A row that starts its page area, under `EmptyRowParts.Allow`, lets its grid line below pass the page end**, as
  Chromium prints it (`TablePage.PassesOnlyByItsLineBelow`; `RowEndTests`, cases `a2-row-end*`). In a table that
  continues from the page before, a unit that starts its page area (a row that continues from the page before, or the
  first on the page, with no header row above it), whose cells' content fits and whose line below does not, is placed
  whole; so is the first row of such a unit, and the page
  then breaks before the next row (`TableBreaks.InsideUnit`). Without this, 95 of 2,100 small tables were refused under
  `Allow` that `Avoid` lays out; now none is, and the 95 have Chromium's words on Chromium's pages. The whole line
  passes the page area, both halves, as in Chromium: 192 to 192.75 pt on a page area that ends at 192 (with a 6 pt line,
  192 to 198). Only grid lines and cell backgrounds pass, by at most the width of the line below the row; never a glyph
  or an image. The table's fragment is as tall as the page area; the line is drawn past it, so what follows the table
  starts on the next page. Where that row ends the table, what passed is a policy (`LayoutProfile.TableEndOverflow`):
  under `ContinuesOnNextPage`, the HTML front-end's value, it continues on the next page and takes its height there
  (and so does the part of a split line's upper half that passed, at a break between rows, limit (iii) below),
  as Chromium prints it: the next page starts with a part of the table as tall as what passed, painted with the grid
  lines that passed where part of a cell's border box passed, empty where only the table's outer half of its bottom
  line passed, and on a page of its own when the table ends the document (`a2-row-end`, `a2-row-end-after`,
  `a2-row-end-6pt`, `a2-row-end-6pt-after`, `a2-row-end-6pt-part-after`, `a2-row-end-first-row-half-*`;
  `TableEndOverflowTests`). Chromium draws those lines again offset up by the page area's height and clips the page to
  its area, so its print does not show what it draws in the top margin; the engine clips the body the same way
  (`LayoutProfile.BodyClip`, below), and the comparison reads both as they show. Under `EndsOnPage`, the code front-end's default, the table ends on the page. The limits of that default,
  against Chromium:
  (i) Chromium draws the overflowing line again at the top of the next page; when the table ends the document, that is
  a page that holds only the line (`a2-row-end`: 3 pages in Chromium, 2 in the engine). Where only the outer half of
  the line passes, in a table that starts the page, that last page in Chromium shows nothing at all
  (`a2-row-end-first-row-half-alone`: 2 pages in Chromium, 1 in the engine; `RowEndTests`).
  (ii) Content after the table starts higher than in Chromium, by the width of that line: at the top of the next page
  in the engine, below the line drawn again in Chromium (a paragraph's baseline at 24.00 pt against 24.75 with a 0.75 pt
  line, against 30.00 with a 6 pt line; `a2-row-end-after`, `a2-row-end-6pt-after`).
  (iii) At the break between the first row and the next, inside a cell that spans both, the engine draws the upper half
  of the line at the end of the page (192 to 192.375) and nothing at the top of the next, keeping the half's room, where
  Chromium lets the whole line pass the page end and draws it again at the top of the next page; content after it is
  0.375 pt higher (1.125 pt below the top of the page against 1.5; `a2-row-end-span`, `a2-row-end-span-after`). Under
  `ContinuesOnNextPage` the part of the upper half that passed the page end continues too: the next page lays its rows
  out below it and draws it, and content after it is where Chromium prints it.
  (iv) A table that itself starts at the top of a page with such a first row: Chromium prints it in three ways. Where
  the content ends within half the grid line of the page end, so that only the outer half of the line below passes,
  it places the row whole; the engine does the same under `Allow` (`TablePage.PassesOnlyByItsLineBelow`: the row up to
  the middle of its line below fits), with Chromium's pages and words in the six measured places, a table at the top of
  the page, in a block, after an empty block, after a forced break, on page 2 after text and beside a second column,
  and with a second row after the first, where the page breaks between the rows and the line is split there (limit
  (iii)) (`a2-row-end-first-row-half-*`, a cell of 11 lines below 13.875 pt top padding: `x0`..`x10`, then `below` or
  `after`; `RowEndTests`), and for a table at the top of a table cell, below only the cell's top inset
  (`a2-row-end-first-row-half-in-cell`). Under `EndsOnPage` content after such a table starts higher than in Chromium,
  as in limit (ii). Where the content ends at the page end, Chromium
  leaves that page empty and prints the row whole on the next one (`a2-row-end-first-row`, 11 lines below 14.25 pt top
  padding, then a row "after": a blank page, `x0`..`x10`, `after`), or cuts the row between its lines where they are a
  hair taller than the page area in its unit of 1/64 pixel (`a2-row-end-first-row-cut`, 12 lines of 14.9375 pt:
  `x0`..`x9`, then `x10 x11 after`). The engine prints neither of these two and refuses the document under `Allow`
  (`Documents.Layout.DoesNotFit`); both belong with the slicing of borders at page breaks. Under `Avoid` the engine
  cuts such a row as a last resort at the top of a page, in all three shapes (listed above, `fr-f4-padding-page-start`;
  `RowEndTests`, `A_table_that_starts_the_page_with_a_first_row_that_fits_but_for_its_line_below_is_refused_under_Allow`).
  With nothing after the table, Chromium ends the document with a second page that shows nothing, and so does the
  engine under `ContinuesOnNextPage`; under `EndsOnPage` it has one page (`a2-row-end-first-row-half-alone`,
  `a2-row-end-first-row-half-6pt-alone`; limit (i)).
  The rule is not for a table that starts lower on the page: below a paragraph such a first row moves to the next
  page with its table, as in Chromium (`a2-row-end-below-paragraph`). Nor for a table that continues below an outer
  table's repeated header row, which does not start the page: under `Avoid` the row is cut below the header as Chromium
  cuts it (`a2-row-end-nested-under-header`; under `Allow` too, as the row, whose 14.25 pt of top padding do not fit
  page 1, moves to page 2 whole). (v) With 13.875 pt of top padding, under `Allow` that page goes on without the outer
  header, where the row starts the page and is placed whole (`H a0`..`a9`, `x0`..`x9`, `H after`), and Chromium repeats
  the header and cuts the row (`H a0`..`a9`, `H x0`..`x7`, `H x8 x9 after`; `RowEndTests`,
  `a2-row-end-nested-under-header-13875`). Below the header both lay the inner table out in one place (its line laid
  out at 28.125, which Chromium prints at 28.5, the nearest whole pixel), the row's lines from 42.375: 149.625 pt of
  room for ten lines of 15 pt, which do not fit by 0.375; Chromium cuts the row there (widows 2: `x0`..`x7`), and the
  engine finds no cut below the header that is not a last resort and goes on without it (with 13.125 or 14.25 pt it
  keeps the header). With 9 lines below 12 pt of top padding the
  rest of the inner table fits below the repeated header but for the outer table's bottom line: Chromium repeats the
  header and lets that line pass the page end (and draws it again on a third page that shows nothing else), and the
  engine goes on without the header under every profile (`H a0`..`a9`, `x0`..`x8 after`;
  `a2-row-end-nested-under-header-end`).
  A cell background ends at the middle of the line below (192.375), where Chromium ends it at the line's outer edge
  (192.75; `a2-row-end-background`). That is the table model's own rule, not new here; the 0.375 pt between lies under
  the line, which hides it, as the engine has only solid, opaque lines (no dashed or translucent ones). The
  background stays under either value of `TableEndOverflow`. What passes is not carried after a cut inside a row, nor in
  a table that repeats its header rows (not measured): there the table takes no more than the page area.
- **Monolithic content taller than the page area is a policy** (`LayoutProfile.MonolithicOverflow`): refused by
  default, or sliced as Chromium slices it (`Layout/MonolithicSlices.cs`): the same pages and the same image
  rectangles where the piece stands alone on its pages, in a one-column table and in a table inside a cell, and the
  content after the last slice in the same place in the first three shapes (cases `a4-image-first`,
  `a4-image-after-text`, `a4-line-after-text`, `a4-image-single-cell`, `a4-image-nested-table`; `MonolithicSliceTests`,
  `SliceInTableTests`); in a table inside a cell the row after the slice stands lower than in Chromium (below the
  last slice), and the differences in other table shapes are listed below. A piece is cut into at most 100 slices, one per page (`MonolithicSlices.MaxSlices`): 100 slices show the longest image the front-end accepts, 14 400 pt, on a page area of 144 pt, and a piece that needs more is `Documents.Layout.TooManySlices` (`MonolithicSliceLimitTests`). A document is cut into at most 1 000 slices, all pieces together (`MonolithicSlices.MaxSlicesPerDocument`): the limit per piece bounds the pages per piece, not the pages per input byte, since one paragraph of many tall lines takes up to 100 pages per line. The page that would bring the count past 1 000 is `Documents.Layout.TooManySlices` too, and its message names the limit for one document. Each slice is clipped to
  its part of the page area across the whole page width (Chromium clips only in the block direction). In tagged PDF
  every slice of an image is content of its figure, as the pages of a paragraph are content of the paragraph: each page
  shows another part of the image, the alternative text is on the figure and is read once. The later slices of a line
  of text are artifacts (`ArtifactKind.SliceContinuation`, `/Artifact /Type /Pagination`), a stated choice: ISO 32000-1
  §14.8.2.2.1 says "The real content of a document comprises objects representing material originally introduced by
  the document's author. Artifacts are graphics objects that are not part of the author's original content but rather
  are generated by the conforming writer in the course of pagination, layout, or other strictly mechanical processes."
  The lower part of a glyph is the author's content, so by the first sentence a later slice is real content; but the
  first slice already delivers the line's text (it draws the whole line, clipped; ISO 32000-1 §14.8.2.2.3), and the
  later pages draw the same glyphs again, so as content the text would be read twice. The engine marks them as artifacts so that the text is read once (PDF/UA-1 checkpoint 01-002,
  `docs/pdf-profiles-and-accessibility.md`). veraPDF passes PDF/A-3a and PDF/UA-1 on such a file (sample C, with a
  sliced image, a sliced line and a sliced image in a table under a header row). A sliced figure is on several pages,
  so it has no `/BBox` (ISO 32000-1 Table 344 asks for one only for a figure "appearing in
  its entirety on a single page"). In a table, the row after a sliced piece starts below its last slice, in every
  shape, so no text is drawn over an image. **Deliberate deviation from Chromium:** Chromium does the same in some shapes
  (a one-column table, `a4-image-single-cell`) and draws the next row at the top of the page, over the last slice, in
  others (two columns, `a4-image-in-cell`; a table inside a cell, `a4-image-nested-table`). Where the content's cell
  does not start the page only because of the grid lines above it, the page is cut at the deepest place, inside every
  table around it, as Chromium cuts when no breakpoint is valid, so the slice starts at the top of the next page
  (`ConstraintSpace.IsBelowStartInsets`, under `Slice` only). So `Slice` can change the pages of a document that has no
  piece taller than a page: under `Refuse` that cut is not taken. **Listed difference:** `a4-nested-padded-image-160`
  (a 160 pt image in a table inside a cell, each cell with 15 pt top padding) has 2 pages in Chromium and under `Slice`,
  and 3 under `Refuse`, the default (`PinnedDifferenceTests`). In 600 random documents whose pieces each fit a page
  (each laid out under `Refuse` and under `Slice`, with both values of `EmptyRowParts`), 1 under `Avoid` and 1 under
  `Allow` had other pages under `Slice` than under `Refuse`, and 85 under `Avoid` (66 under `Allow`) that `Refuse`
  refuses were laid out under `Slice` (the shape above, a piece that fits the page area but not with its cell's insets;
  a continued cell whose rest fits the page area only without its bottom padding is another such shape, listed below).
  Taking the cut under `Refuse` too is left to later layout work. Beside a sliced piece the other cells of its row go on page by page beside the slices
  under `CellsBesideSlices.GoOn`, the code front-end's default, a deliberate deviation from Chromium (cases
  `a4-image-beside-lines`, `a4-line-beside-lines`, which Chromium prints as `Below` does; the HTML case
  `a4-line-beside-lines` is listed for another difference, the width of its fill column, see
  **Tables**); under `Below`, the HTML front-end's value, they go on below the slice
  each page shows, as Chromium prints it: Chromium lays the piece out whole on the page where it starts and goes on with
  the rest of the row below what is left of it (cases `a4-image-beside-lines`, `a4-slice2-beside-lines`,
  `a4-slice-near-end-beside-lines`; `SliceInTableTests`). In a cell that spans rows the pages follow from the rules for rows: the page breaks at the latest
  breakpoint of the span (inside its last row), the span's missing height goes to its last row (where the break cuts the
  span; on one page it is shared, "Heights"), and the next row
  comes below the last slice (case `a4-image-rowspan`; Chromium breaks between the spanned rows and draws the next row
  over the slice).
  Under a repeated header row the content is sliced right below the header, on a page after one that showed no body row
  other than slices of a piece that was itself sliced; after a page that did show one, the page before the first slice
  ends below the header and the row moves on once. That page is Chromium's: the first slice starts on Chromium's page
  and at Chromium's place in all eleven measured cases (`a4-header-*`, `a4-intro-header-image-row`; `SliceUnderHeaderTests`),
  each with a header of at most a quarter of the page area; a taller header is not repeated (above), and the piece is
  sliced as without a header. Chromium never ends a page with a header that repeats alone: it cuts the first body row
  below it and draws the row's cells empty down to the page end, their side lines and no line below them
  (`a4-header-image-228`, `a4-header2-image-228`, `a4-header-tall-line`, `a4-header-row-image-row`, and so every
  `a4-header-*` case); a header that does not repeat ends its page alone (`a4-header-unrepeated-image-228`). Under
  `EmptyRowParts.Allow`, the HTML front-end's value, the engine cuts the row there too; under `Avoid`, the code
  front-end's default, that page holds the header alone. Chromium cuts it so also where another cell of the row draws
  something on that page: the text beside the image as far as the page reaches, an empty cell's background, the image's
  own cell's background (`a4-header-image-228-beside-fit`, `-beside-two-pages`, `-beside-line`, `-background-beside`,
  `-background`, `a4-header-image-beside-lines`, `a4-header-row-image-228-beside-line`), and the engine does too. The
  row has then moved on once: on the next page the image starts in its cell's part below the header, beside the rest of
  the text, and is not moved on again. One level down the same: a table nested in the cut cell starts on the page of
  the cut, its top line and its own row cut empty below it, as at the top of a page, and its image starts on the next
  page (`a4-header-nested-image-228`, three pages). The cut row's cells then go on below the header on the next page,
  where the part of a cell that continues starts at the centre of the grid line below the header, as in Chromium: below
  a 0.75 pt line at 28.125 pt, half a pixel below a whole one, which Chromium paints at the next whole pixel, 28.5 pt
  (`a4-header-image-228`; "c10" at 40.125 pt, painted at 40.5 pt, `a4-header-cut-row-image-row`; below a 2.25 pt line
  28.875 pt, painted at 29.25 pt, `a4-header-line2-25-image-228`, `a4-header-line2-25-cut-text-row`). That is the
  paint, not the layout: where the engine lays a baseline, an image edge or an edge of a horizontal grid line out half
  a pixel below a whole one, Chromium paints it at the next whole pixel in every case, except at the end of the rest of
  a sliced piece, which follows. On the page where a cell's part
  holds nothing but the rest of a piece sliced on an earlier page, Chromium ends the part where the rest ends, without
  its half of the grid line below it, so the line is centred on the rest's end (a 0.75 pt line at 75.75–76.5 pt below a
  rest that ends at 76.125 pt, `a4-header-image-228`; a 2.25 pt line at 75–77.25 pt, `a4-header-image-228-line3-below`;
  the text after the table that much higher, `a4-header-image-row`, `a4-header-image-174`, `-180`; in a cell with a
  background, `a4-header-image-228-background`, and inside a nested table, `a4-header-nested-image-228`, listed with
  the header over a slice). Beside a cell of the same row that goes on with nothing left, that cell's part keeps its half, so the
  row ends half the line below the rest (the line at 76.5–77.25 pt, `a4-header-image-228-beside-line`,
  `-beside-fit`, `-background-beside`; 60–60.75 pt below a rest that ends at 60 pt, `a4-image-in-cell`); a cell that
  spans into the row from an earlier one does not keep it (`a4-header-empty-rowspan-line-image`). A part that lays content out on
  the page keeps its half (`a4-header-cut-text-row`). Under `SliceRestEnd.AtLineCentre`, the HTML front-end's value,
  the engine does the same (`Tracks/TableSegments.cs`, `AtRestEnd`; `SliceRestEndTests`); under `InsideCell`, the code
  front-end's default, the part holds its half as every cell does, and the line starts where the rest ends.
  On the later pages the policy `RepeatedHeaderRows` decides. Chromium lays the piece out whole below the header of the
  page where it starts, also a piece no taller than the page area, and lets it pass the page end; it repeats the header
  on every later page where the table still lays content out (a row still to come, a cell of the piece's row beside it
  that goes on, also an empty one to the row's end, `a4-header-image-228-beside-line`),
  and not on a page that only shows the rest of content laid out before: there the rest starts at the top of the page
  area (`a4-header-image-228`, `a4-header2-image-228`, `a4-header-row-image-228`, `a4-header-image-row`,
  `a4-header-tall-line`, `a4-header-image-170`, `-174`, `-180`). Under `WhereContentIsLaidOut`, the HTML front-end's
  value, the engine does the same (`SliceUnderHeaderTests`). Under `AboveEverySlice`, the code front-end's default, a
  deliberate deviation from Chromium, the engine repeats the header above every slice and makes each slice as tall as the
  room below it, so the content is shown whole and once, and a piece taller than the room below the header but not than
  the page area goes on without the header. Under both values, on a page where the header is repeated over a slice,
  Chromium still moves the content up a whole page area and draws the header over 16.5 pt of it, which are never shown;
  the engine draws the header above the slice, the slice below it (Known limits, "A repeated header row over a slice").
  A piece that fits the page area alone, but not with the insets around it in its table cell (the cell's padding and
  grid lines), is sliced too: the test for slicing is "the piece with its insets does not fit a page", not "the piece is
  taller than the page area" (`Tracks/TableSegments.cs`, `SlicedAboveBottomInset`; `SliceAboveInsetTests`, cases
  `a4-cell-pad3-image-177`, `a4-cell-pad3-line-177`, `a4-cell-image-179-5`). Before, 83 of 600 random documents whose
  pieces each fit a page were refused under `Slice` for this shape. **Listed difference from Chromium:** Chromium does
  not slice such a piece; it moves it whole to the top of the next page and lets the cell's bottom padding and grid line
  pass the page end. The engine has the same pages and words, but the piece in two slices (176.625 and 0.375 pt for a
  177 pt image in a cell with 3 pt padding), and what follows starts lower on the next page. Under `Refuse` such a piece
  is refused as before. **Listed difference from Chromium:** the same holds for content that fits the page area only
  without its cell's bottom padding when the cell continues from the page before. Chromium places the rest of the
  cell on the page and lets the padding pass the page end; under `TableEndOverflow.EndsOnPage`, the code front-end's
  default, the engine never lets a cell's bottom padding pass the page end (under `ContinuesOnNextPage` it does, as
  Chromium, see the cut rows above: `a4-continued-cell-pad-bottom-30` is equal through the HTML front-end), and
  records no breakpoint inside content that continues from the page before (`FlowLayout`), so under
  `Refuse` the table is refused (`Documents.Layout.DoesNotFit`), and under `Slice` the content is laid out again above
  the bottom padding and breaks earlier: a cell with 30 pt bottom padding around a table whose rest on page 2 fits the
  page area gives `t34 t35 t36 t37 t39 t40 t41 t42` on page 2 in Chromium and `t34 t35 t36 t37`, then `t39 t40 t41 t42`
  on page 3 under `Slice` (`a4-continued-cell-pad-bottom-30`; `PinnedDifferenceTests`). Under an outer table's
  repeated header the page is printed without that header where the rest then fits, under every profile: an outer
  header "O" above a cell with 30 pt bottom padding around a table of 19 one-line rows gives `O r10`..`r18` on page 2
  in Chromium and `r10`..`r18` in the engine (`a4-continued-cell-pad-bottom-30-under-header`; `PinnedDifferenceTests`).
  A block outside a table whose bottom padding does not fit below such a piece at the top of a
  page keeps the piece whole and breaks before its bottom padding and border, which start the next page with what
  follows below them (`SlicedBox`), as Chromium does: a block with 3 pt padding above and below a 177 pt image puts
  "after" on page 2, 3 pt lower than at the top of a page, in both (`a4-image-177-block-padding-3`;
  `SliceAboveInsetTests`).
  Only images and line boxes are sliced; padding or borders taller than a page are refused under either value.
  Bottom padding of a block that does not fit below the last slice of a piece in it starts the next page, and what
  follows the block comes once, below it, as in Chromium (cases `a4-image-block-padding-60`,
  `a4-image-block-padding-133`; `MonolithicSliceTests`).
- **Text:** Unicode normalization before shaping follows HarfBuzz's default (compose a base and a mark the font has
  precomposed, decompose what it lacks), except: a base followed only by an enclosing mark (Me) is not decomposed
  (HarfBuzz counts Me as a mark); a cluster with a variation selector (U+FE00–U+FE0F) is normalized, where HarfBuzz
  leaves it alone (`handle_variation_selector_cluster`); the combining classes are the UCD's, not HarfBuzz's modified
  ones (`hb-unicode.hh`, `_hb_modified_combining_class`: Hebrew, Arabic shadda, Telugu, Thai, Tibetan), so marks of
  those scripts can come in another order; after a reorder that then composes, the clusters (which glyph carries which
  characters) differ while glyphs and positions agree; Unicode variation sequences (cmap format 14) are not read, the
  default glyph is drawn; the fallback for a missing space is not made (the text is refused with `GlyphMissing`;
  Chromium draws such a space from a font of the system, case `gm-spaces-roboto`), while U+2011 in a font without it is
  drawn with the font's U+2010 glyph, as HarfBuzz does and Chromium prints (case `gm-nbhyphen-lato`; a font without
  U+2010 too has it refused, case `gm-nbhyphen-theano`) (`Typesetting/Unicode/Normalization.cs`, `Typesetting/Shaper.cs`
  `StandIn`). The variation selector and the two fallbacks are pinned
  against HarfBuzz (`NormalizationReferenceTests`); the enclosing mark, the combining classes, the clusters after a
  reorder and the variation sequences need a font the family's tests do not have, and are not pinned. A zero width joiner between a base and a mark: the shaper
  skips it and attaches the mark; HarfBuzz applies `mark` with manual joiners and leaves the mark unattached. In the
  PDF text layer a soft hyphen outside a ligature is dropped and one inside a ligature kept; Chromium keeps every soft
  hyphen and adds U+2010 at a shown hyphen. Contextual and other OpenType lookup types are skipped, and so is mark-to-mark positioning
  (GPOS type 6); default language system only; complex scripts, bidi and hyphenation are not implemented. LIMIT: text
  is laid out left to right only, in text order; there is no bidirectional algorithm (UAX #9) and no mirroring. So a
  character that asks for right-to-left text is refused under both policies, whatever the font has
  (`Documents.Input.Unsupported.RightToLeft`, `Core/RightToLeftCharacters.cs`): Bidi_Class R, AL or AN (Hebrew, Arabic,
  the Arabic-Indic digits, U+200F RIGHT-TO-LEFT MARK, U+061C ARABIC LETTER MARK) and the controls RLE U+202B, RLO U+202E
  and RLI U+2067, which Chromium 159 prints otherwise than in text order (cases `bidi-rlo`, `bidi-rle`, `bidi-rli`,
  `bidi-rlm`, `bidi-alm`, `bidi-hebrew`, `bidi-arabic-indic-digit`). The classes are a table generated from
  `UnicodeData.txt` (field 4, `Core/RightToLeftCharacters.g.cs`). A code point Unicode 18.0 has not assigned
  (General_Category Cn, `Core/UnassignedCharacters.cs`, a table generated from `DerivedGeneralCategory.txt`) has no
  known direction or line-break class, and is refused the same way with its own code,
  `Documents.Input.Unsupported.Unassigned` (case `bidi-unassigned`); private-use code points are assigned, and the
  noncharacters are refused before as characters text cannot hold. LIMIT: a code point that Unicode 18.0 assigns and
  the older Unicode data of Chromium 159 does not is accepted, and Chromium may lay it out otherwise where a font draws
  it: U+05C8 and U+05C9, two Hebrew points, in a font that maps them, print in the other order in Chromium
  (`x &#x5C8;&#x5C9;! y`, measured); the family's fonts draw neither, and the engine has no data on the age of a code
  point. Three places apply the rules: the HTML front-end
  beside its glyph check, at the character's line and column (generated text, a marker's and a page-margin box's text at
  their `content` declaration), once per text and place; `ModelCheck` for every text run of any document, at the run's
  line, so a document built in code is refused the same way; and the shaper, for every text it shapes, so the public
  layout algorithms (`InlineLayout.Layout` and the others), which no model check stands before, refuse such text too,
  at the run's source, before a glyph is looked for. Text that is not laid out is not checked: the metadata,
  alternative text, a link's description. Accepted, as characters without width or glyph: LRE U+202A, LRO U+202D, LRI
  U+2066, FSI U+2068, PDF U+202C, PDI U+2069 and U+200E LEFT-TO-RIGHT MARK; Chromium places every glyph as without them
  (cases `bidi-lrm`, `bidi-lre`, `bidi-lri`, `bidi-fsi`; FSI takes left to right, as no right-to-left character can
  follow it) and keeps them in its PDF's text, which the engine's does not (listed:
  `HtmlListedDifferenceTests.A_left_to_right_formatting_character_is_not_in_the_text_where_Chromium_keeps_it`). They keep
  their place in the line as every character without width does (THE RULE FOR A CHARACTER WITHOUT WIDTH, below): alone
  in a block such a character has a line (case `bidi-controls-only`), and a space after one at a line's start stays
  (case `bidi-control-line-start`). `dir="rtl"`, `direction: rtl`, `<bdo>` and `unicode-bidi` other than `normal` and
  `isolate` are refused as values (cases `bidi-dir-rtl`, `bidi-direction-rtl`, `bidi-bdo-rtl`, `bidi-bidi-override`).
  `dir="auto"` on any element, and `<bdi>` without `dir="ltr"` (its default is auto), are refused at the attribute or the
  element: Chromium takes that direction from the first strong character of the element's text, also of text that is
  not laid out (`display: none`, `hidden`, the title for the root), and the engine does not look for it (cases
  `bidi-dir-auto`, `bidi-bdi`). `unicode-bidi: isolate` on an inline box, however it computes so (`<bdi>`, a `dir`
  attribute on an inline element, the value itself), is refused at the element: Chromium does not kern across the edge
  of an inline isolate, the engine does (cases `bidi-span-dir-ltr`, `bidi-span-isolate`). On a block-level box an
  isolate has no edge inside a line, so `dir="ltr"` on a block, `direction: ltr` and `unicode-bidi: isolate` on a block
  are accepted (cases `bidi-block-dir-ltr`, `bidi-direction-ltr`, `bidi-block-isolate`, equal). Only
Only
  `white-space-collapse` values `collapse`, `preserve` and `preserve-breaks` exist (per run, `TextStyle.WhiteSpaceCollapse`),
  and `break-spaces`, and `text-wrap-mode` `wrap` and `nowrap` (`TextStyle.TextWrapMode`); Chromium 159 prints
  `preserve-spaces` and `discard` as `collapse`, so the model has neither. A soft wrap opportunity
  belongs to the run of the character before it. With Chromium's rules (the HTML profile) it also belongs, where
  elements end between that character and the next and none starts (THE RULE FOR THE END OF A NOWRAP ELEMENT), to the run
  of the next character when the character before is not a space: Chromium decides at a closing tag by the element the
  text goes on in, so after a nowrap `aa-` before `bb` of a parent that wraps it breaks, as after a nowrap `ab` before an
  image of a paragraph that wraps, and after an image at the end of a nowrap element (cases `ws-border`,
  `ws-image-border`, `ws-nowrap-span-end`; the same after a slash, a dash or any character before which the line may
  break, also at the end of a `pre` element). The rule reads a run without glyphs as an element's start, as the HTML
  front-end writes one where a plain element opens; runs built in code mark no start, so the code front-end keeps the
  character before for all of these (pinned by
  `WhiteSpaceTests.Where_an_element_that_wraps_differently_from_its_parent_ends_the_engine_follows_the_character_before_not_Chromium`).
  LIMIT: where a wrapping element ends before the spaces of a parent that does not wrap, Chromium breaks before those
  spaces and the engine, which takes the opportunity after them by their own run, does not (`ws-border`: a wrapping `aa`
  before a nowrap ` bb` of its parent; listed:
  `HtmlListedDifferenceTests.Where_an_element_that_wraps_ends_before_the_spaces_of_a_parent_that_does_not_the_engine_follows_the_spaces_not_Chromium_in_the_HTML_case`).
  LIMIT: where a nowrap element ends and another starts at once, one that ends in a space is followed by a collapsible
  space, or an empty element ends it (`<span style="white-space: nowrap">ab-<b></b></span>cd`), Chromium breaks there; the engine sees only the runs, not the mode of the element around both, and does not
  (listed:
  `HtmlListedDifferenceTests.Where_a_nowrap_element_ends_and_another_starts_or_a_space_follows_its_last_space_the_engine_does_not_break_where_Chromium_does`,
  case `ws-nowrap-span-end-adjacent`). For an opportunity after a space the engine's rule is CSS Text 3
  §5.5's ("properties on the box directly containing that character control the line breaking at that opportunity"). A tab in a run whose spaces are preserved is refused (`Documents.Input.Unsupported.PreservedTab`):
  there are no tab stops; where white space collapses a tab is a space like every other white space. A forced line break
  inside a paragraph is `LineBreak()` (U+2028) in every mode; a line feed is one only in a run that preserves breaks, and
  elsewhere collapses to a space, as a carriage return does (which a run that preserves spaces keeps as a space). U+000B, U+000C, U+0085 and U+2029 in the text are mandatory breaks too (UAX #14 classes BK
  and NL) and are not collapsible, so they also end the line: CSS Text 3 §5.5 says any character of classes BK and NL
  "must be treated as forced line breaks". (Its §4 asks for control characters other than tab, line feed and carriage
  return to be shown as visible glyphs; for U+000B, U+000C and U+0085 the two rules conflict, and the engine follows
  §5.5.) A
  soft hyphen (U+00AD) shows a hyphen only where the line breaks: at it, or at the spaces after it (THE RULE FOR A
  SHOWN HYPHEN, `GreedyLineBreaker`; case `ws-invisible-soft-hyphen`); at the spaces only when the soft hyphen, the spaces
  and the next line's first glyph lie in one run (for HTML: one text node), and where the soft hyphen ends its run the
  line keeps room for the hyphen it does not show (Chromium 159; case `ws-invisible-soft-hyphen-box`). Default-ignorable characters, such as U+2060 WORD
  JOINER and the zero-width space, take no space and need no glyph (`Shaper.NeedsNoGlyph`). THE RULE FOR A CHARACTER
  WITHOUT WIDTH (`LineEndRules.HasNoPlace`): such a character is not white space and keeps its place in the line, in
  every front-end. Alone it makes a line of the line height; a collapsible space after it at a line's start and one
  before it at a line's end stay, as CSS Text 3 §4.1.2 removes only the spaces at a line's ends; a line may end before
  it after a space, as before a word. Chromium 159 prints the same for U+200B, U+200C, U+200D, U+2060, U+00AD, U+FEFF
  and the seven accepted left-to-right formatting characters, alone in a block, a cell, a list item and an inline box,
  after a forced break, at the start of a line after a soft wrap, at a line's end before a soft wrap, under `pre-wrap`
  and `nowrap` (cases `ws-invisible-alone`, `ws-invisible-line-start`, `ws-invisible-line-end`). THE RULE FOR THE
  SPACES OF A JUSTIFIED LINE (`LineJustification.Justify`): the line's last glyph is its last glyph that is not such a
  character, not a space that hangs and not the edge of an inline box, so a space kept before one at the end of a
  justified line gets no share of the free space, also under `pre-wrap` with spaces hanging after it and where an inline
  box (with or without a background, padding or border, nested or not) ends after it or between the space and it; a space kept
  after one at the line's start, and the spaces on both sides of one inside the line, widen as every space; a soft hyphen
  that shows its hyphen is visible, so the space before it widens (Chromium 159 for U+200B, U+2060, U+200E and U+00AD;
  cases `ws-invisible-justify`, `ws-invisible-justify-sides`, `ws-invisible-justify-ends`). LIMIT: under `pre-wrap`, on a
  justified line that ends in a space, a shown soft hyphen and spaces hanging after it, Chromium gives the space before the
  hyphen no share of the free space and the engine widens it (listed:
  `HtmlListedDifferenceTests.A_space_before_a_shown_soft_hyphen_with_spaces_hanging_after_it_widens_where_Chromium_gives_it_no_share`,
  case `ws-invisible-justify-pre-wrap-hyphen`). LIMIT: a soft hyphen alone in an inline block or a table
  cell makes the block, or the cell's column, as wide as a hyphen in Chromium, which draws no hyphen there; the engine
  makes it as wide as nothing (listed:
  `HtmlListedDifferenceTests.A_soft_hyphen_alone_in_an_inline_block_is_as_wide_as_nothing_where_Chromium_makes_it_a_hyphen_wide`,
  case `ws-invisible-inline-block`;
  `HtmlListedDifferenceTests.A_table_cell_of_only_a_soft_hyphen_makes_its_column_as_wide_as_nothing_where_Chromium_makes_it_a_hyphen_wide`,
  case `ws-invisible-cell-soft-hyphen`). A character the font has
  no glyph for is the error `GlyphMissing`; there is no fallback font and no substitute character, except U+2011
  NON-BREAKING HYPHEN, drawn with the font's U+2010 glyph where the font has that one (above). The HTML front-end
  refuses every such character of a document before layout, each pair of face and character once, at the character's
  line and column (a page-margin box's, a `::before`'s, an `::after`'s and a `::marker`'s text: its `content` declaration; a list item's number: the item's start tag), up to the limit in "Bounded work"; the message names
  the face, the `font-family` list and a later family of that list that has the character. In a document built in code
  (`LineBreakRules.Standard`), a hyphen before a letter that follows a space or an image in the line keeps the letter on
  its line (UAX #14 LB20a: "( sot | BK | CR | LF | NL | SP | ZW | CB | GL ) ( HY | HH ) × ( AL | HL )"); Chromium breaks
  after such a hyphen all the same, and so does the HTML front-end (`LineBreakRules.Chromium`, case `ii-hyphen` equal;
  `InlineImageTests.A_hyphen_after_an_image_keeps_its_letter_as_after_a_space_where_Chromium_breaks_after_it` pins the
  code front-end's lines). LIMIT: the line-break rules of the HTML front-end are measured for the rows of the matrix
  (`tools/reference/chromium/line-breaks.py`): pairs of ASCII characters, pairs of 55 characters met in documents, ASCII
  punctuation beside six letters of Latin, Greek and Cyrillic beyond ASCII, signs in numbers, the two middle dots in every
  context of the matrix, 30 characters of class AI in the contexts of the rules, a hyphen after punctuation before letters
  beyond ASCII; other characters beyond ASCII follow the same rules by their class without rows of their own. Chromium
  finds the opportunities of each line anew from the line's start, the engine once for the whole text. That differs only
  where a hyphen-minus starts a line after `-` or `?` (a line ends between the two characters of `--` or `?-`), before a
  letter beyond ASCII, a character of class AI or a middle dot: the engine has an opportunity after that hyphen, Chromium
  has none. Two effects. In a box narrower than the hyphen with the piece after it, the engine breaks again after the
  hyphen where Chromium lets the piece overflow (row `a--éd`: Chromium `a-` / `-éd`, the engine `a-` / `-` / `éd`; 476
  rows of the matrix,
  `ChromiumLineBreakingTests.A_line_that_starts_at_a_break_is_decided_anew_by_chromium_and_once_by_the_rules`; case
  `lb-dash-before-sign`, listed: `x-` / `-` / `Ωmega` for Chromium's `x-` / `-Ωmega`). And a shrink-to-fit width (a
  table column in the automatic layout, an inline-block) is narrower by the hyphen's width while every line is equal:
  Chromium measures the smallest width with the hyphen and the piece after it (case `lb-line-start-width`, listed: a
  table 1 pt wide, cell `a--élanxxxx`, 3.89 pt narrower; the same with ASCII letters is equal). In running text the
  first line of a block always ends where Chromium's does (the running-text resource of the typesetting tests); the
  limit shows only on a later line. Text in the
  scripts no repository font draws (CJK, Thai and the other scripts of classes SA, ID, H2, H3) follows the standard rules,
  and is refused today for its glyphs.
- **Images in a line of text:** only images (the image algorithm) are atomic inlines; `vertical-align` is `baseline`
  only; Chromium's print puts a line's text at its line box's top rounded to a whole pixel and an image's edges at whole
  pixels, the engine keeps exact positions (less than half a pixel, case `ii-height`).
- **Preview images:** see "The raster back-end" above (no hinting, seams between items that meet inside a pixel,
  images not fitted to pixels).
- **Fonts and images:** TrueType outlines only (no CFF); fonts are always explicit input; interlaced and 16-bit PNG,
  CMYK and arithmetic-coded JPEG are refused as unsupported. An image may have at most 2^26 pixels (about 67
  million, `Images/ImageLimits.cs`; `Documents.Image.TooLarge`), so a small file cannot claim a huge decoded size.
- **Input size:** elements nest at most 64 deep (`Fluent/InputLimits.cs`; `Documents.Input.Invalid.TooDeep`), which
  keeps every recursive step of the engine far from the stack limit; no length is longer than 14 400 pt
  (`InputLimits.MaxLength`). Every other limit is in the table under "Bounded work".
- **Separated borders:** a table with separated borders (`BoxStyle.BorderModel` `Separate`) breaks between rows and
  inside rows, as Chromium prints it; it is refused (`Documents.Layout.TableBreak`) where it breaks with a cell over
  several rows across the break, with content sliced in a cell, with `box-decoration-break: clone`, or past the page end (cases `ts-break-span`,
  `ts-break-image`; the others not measured). The code front-end has no separated model (its tables keep collapsed grid
  lines). Measured with spacings of whole CSS pixels only, which is what the HTML front-end draws.
- **Table breaks:** at a break between two rows, the grid line there is resolved once, from both rows, and drawn as
  the table's `BoxStyle.DecorationBreak` says: `Slice` splits it in two halves, the upper half ending the page and the
  lower half starting the next (as Chromium 159 does, cases `mf4-line-*`, `a2-row-break-line-6pt`). Chromium puts both
  edges of each half on the nearest pixel and draws at least one pixel, so each half of a one-pixel line prints one
  pixel thick; `LayoutProfile.SplitLineHalves` (`AtLeastOnePixel`, the HTML front-end's value) draws a half thinner than
  a pixel one pixel thick from its top edge, which gives Chromium's pixels, and moves nothing (cases `a2-cells-end`,
  `a2-row-break-line-1-5pt`, `a2-row-break-line-2-25pt`; `TableBreakLineHalfTests`). Where a cell that spans rows
  continues over the break, the next page draws nothing of the line, in any column, and keeps the half's room (case
  `b4-row-span-6pt`). In case `a2-split-line-1px` the next page's first row starts 0.375 pt, half a pixel, below the
  page area's top, and Chromium paints its text at the next whole pixel, 0.375 pt lower (pinned in `RowPartTests`); `Clone`, the code front-end's default for tables, ends the
  page with the whole line and starts the next page with it again (the engine's own rule for collapsed borders,
  modelled on `clone` and on word processors). A row fits when it fits with what of the line its page draws. At a
  break inside a row, `Slice` draws no line at the cut (a box cut by a break gets no border there); `Clone` closes the
  table on both pages: the page ends with the whole line below the cut row (the table's bottom border for the last
  row), and the next page starts with the whole line above it; the cut content keeps clear of both. With `Clone` the
  table is closed across its full width on both pages, at every break: a cell that spans rows and continues over the
  break is closed there by its own borders: where the line crosses it, its bottom and top border compete as two
  cells' do, and the line is the same on both pages; where the line is its own bottom or top edge (a cut inside its
  last or first row), the line is resolved as anywhere else, with what lies beyond it. A row is cut inside itself only
  when something of it is left for the next page, and both parts show something: on this page some cell draws
  something (a visible glyph, an image, a rule, a filled or bordered box) below the grid line above the row, and on the
  next page the rest of some cell does (`Tracks/TableBreaks.cs`, `LeavesSomething` and `CutShows`, decided from the
  placed result); otherwise it moves to the next page whole, and only where it cannot move is the cut taken as a last
  resort (see the deviation above). So no page ends or starts with an empty strip of a row where the row could move:
  not beside a cell that spans rows and placed its text higher up, nor beside cells of invisible characters or empty
  padded blocks, nor under a thick line that hides the text reaching into the row. With `Clone` such a cut needs one line width more room than with `Slice`, so on a very small
  page area a table may not fit with `Clone` that fits with `Slice`. A row span does not keep its rows together: a
  break between two rows that a spanning cell crosses is an ordinary break between rows, with the appeal it would
  have without the span, and the cell continues on the next page, filling this page down to its end, as Chromium lays
  a spanning cell out in the height of all its rows (`TableBreaks.BetweenRowsAppeal`, `Cut`; cases `fr-f7-*`). The
  author's keep rules still apply: a row group kept together, a spanning cell kept together, a row kept together (which
  keeps the rows its spanning cell reaches into, `fr-f8-*`), `KeepWithNext`. So the rows under a label fill their pages
  as rows without one do. A cell kept together is a keep rule at a break inside its row too: the row is not cut there
  while a better break exists (`TableBreaks.InsideAppeal`). A row group's keep is applied from outside the group, as
  Chromium applies `break-inside: avoid` to a box's own break: where a kept group taller than the page must break, it
  breaks where its rows break best (between two rows rather than inside a kept row or against orphans, `fr-f6-*`;
  `TableBreaks.Breakpoint.Overall`). A row is not cut where some cell's lines all fit and only its bottom padding or its
  share of the grid line below it does not: the row moves whole, as Chromium never breaks a cell before its bottom
  padding (`TableSegments.Slice`, cases `fr-f4-*`). A cell that breaks at a breakpoint it chose itself keeps it, and so
  does its row (`fr-f9-cell-*`, see "early breaks" above).
- **PDF:** classic cross-reference table, no object streams; flat page tree; name and number trees as one node; one
  text per glyph in a ToUnicode map (the text the glyph shows most often), every other text the glyph shows written as
  replacement text (`/ActualText`) where it is drawn; after a glyph run that ends at a word break
  (`GlyphRun.EndsAtWordBreak`, from THE RULE FOR A WORD BREAK AT A LINE'S END, `TextLine.EndsAtWordBreak`: the line
  ends at a removed or hanging space or a forced break, and a later line of the paragraph holds drawn text) the font's
  space glyph, in the run's last TJ, unless the run's text ends with white space (ISO 32000-1 §14.8.2.5,
  `Render.Pdf/WordBreakSpace.cs`), in every profile, tagged or not. The raster back-end draws nothing for it.
- **Tagging and PDF/UA:** a header cell's `/Scope` is Column, Row or Both, from its role; the code front-end makes header
  cells only in header rows (Column), the HTML front-end by THE RULE FOR A HEADER CELL'S SCOPE IN HTML (Row or Column,
  never Both); no Headers/IDs for nested headers (HTML's `headers` attribute is not read); a block and a row of blocks are Div, so a row of blocks nests three Divs per column; the language of a
  box or an inline group is written as `/Lang` on its structure element where it differs from its parent's (the
  document's is in the catalog), never as marked content; an unknown language (HTML `lang=""`) cannot be written and is
  refused, as veraPDF rule 7.2-29 asks every PDF/UA-1 `/Lang` to be a tag (its PDF/A-3 rule 6.7.4-1 allows the empty
  one); lists are `L` with `ListNumbering`, `LI`, `Lbl`, `LBody` (ISO 32000-1 §14.8.4.3.3, §14.8.5.5; from HTML,
  items outside a list element are an `L` of their own); a Caption only for a table; no Note, Formula or TOC
  structure elements, no bookmarks; Link elements come from inline groups, which the code front-end (`Link`) and the
  HTML front-end (`a` with `href`) make, and Span elements from span groups, which the HTML front-end makes only around an
  inline element a link leads to or whose language differs from its parent's, and the code front-end around a span with
  a language; a link inside the document leads to a box or an inline group (an HTML image, and an inline element that draws nothing, is no target, and a link to it is
  refused), never to a
  named destination (no `/Dests`, no names in the file); a link
  inside an artifact (a page header or footer, a repeated copy of a table's header rows, a later slice of a line taller
  than the page) gets no annotation and no Link element, its text is only drawn, while the first, real occurrence of a
  header row keeps its links (Chromium 159 writes such a link on every page, twice: case `lk-header-row`, a listed
  difference); HTML's links: a host beyond ASCII is refused (no IDNA), dot segments of an absolute URL are written as
  given, and a percent-encoded dot (`%2e`) is not read as a dot when a relative URL is resolved; ActualText only on the
  marked-content spans of glyphs whose text differs from their ToUnicode entry (see PDF above) and on the `Lbl` structure element of a drawn
  bullet (its character, U+2022, U+25E6 or U+25AA); empty structure elements are
  written for empty cells; the XMP packet has no padding; everything in page headers and footers is an artifact.
  Figures and tables wholly on one page carry their `/BBox` (ISO 32000-1 Table 344); a table that continues on
  another page has none, and no other layout attributes are written.
- **Speed:** measured, not tuned. On a Windows workstation (16 logical processors, 64 GB of memory, .NET 10), Release, fonts parsed beforehand, PDF/A-3a +
  PDF/UA-1: the normal timesheet takes about 1.0–1.4 s cold and 110–150 ms warm, the long one 2.5–2.9 s cold and about
  410 ms warm. The Typst version of the same report (the proof of concept the sample follows) took 19 ms and 46 ms
  warm on the same machine.
- **Long tables:** a table's grid and columns are prepared once per layout pass and handed from page to page in the
  table's break token; a page looks up the cells of its own rows through per-row indexes. Layout time now grows with
  the number of rows. Measured on the same workstation (Release, A4, 2 cm margins, a three-column table with a header row, 0.5 pt
  grid lines, median of three runs after a warm-up, layout only):

  | Rows | Pages | Before | After |
  | ---: | ---: | ---: | ---: |
  | 250 | 9 | 605 ms | 386 ms |
  | 500 | 17 | 1993 ms | 375 ms |
  | 1000 | 34 | 7734 ms | 529 ms |
  | 2000 | 67 | 31005 ms | 1088 ms |

  What still grows: the work per page is linear in the rows on that page, but every row is measured once more for
  each layout pass, so a document whose page count is used in its text (two passes or more) takes that many times as
  long. `TableScalingTests` fails when four times the rows cost five times the layout calls (it counts work, not
  time). Because the columns are computed once, on the page where the table starts, a page number in an auto column
  keeps the width measured there: "p10" on page 10 overflows a column sized for "p1" (`TableLimitTests`). Give such a
  column a fixed width.

## How each reference check is run

| Claim | Check | How to run |
| --- | --- | --- |
| layering, no native code, test packages stay out | `UnitTests.Extensions.Documents.Architecture` (compiled assemblies); `tools/verify-samples.ps1` step 2 (publish folder, PE headers) | `dotnet test`; the script |
| line breaking | the official `LineBreakTest.txt`, Unicode 18.0.0, all 19,346 cases (`LineBreakTestFileTests`); Chromium's departures against Chromium's print of the line-break matrix, all 34,223 rows (`ChromiumLineBreakingTests`, data in the Typesetting tests' `Reference/Chromium/line-breaks.txt`, measured by `tools/reference/chromium/line-breaks.py`), and in running text, where the rules run once over each of 1,646 strings end the first line of all 6,362 blocks where Chromium ends it (`ChromiumRunningTextTests`, data in `Reference/Chromium/line-breaks-running.txt`) | `UnitTests.Extensions.Documents.Typesetting` |
| shaping | HarfBuzz 15.0.0 as WebAssembly inside the test process, glyph for glyph | `UnitTests.Extensions.Documents.Typesetting/Reference/` |
| line ends | Line ends against Chromium's print: 3,667 paragraphs in Lato 75 pt, four alignments, widths around every change of Chromium's lines (`ChromiumLineEndTests`, data in the Typesetting tests' `Reference/Chromium`): every line break equal, every line extent within 0.06 pt. Each piece shaped again against HarfBuzz for that piece alone, the hyphen alone: 19,350 pieces, 0 differences (`LineReshapingReferenceTests`). The unsafe-to-break flags against HarfBuzz's: 3,046 clusters, 0 differences (`UnsafeToBreakReferenceTests`). | `UnitTests.Extensions.Documents.Typesetting/Reference/` |
| preview images | every sample page against MuPDF 1.25.1 and poppler 25.03.0 renders of the engine's PDF, at 96 and 300 dpi, by the rule in `RasterComparison`; golden PNG files of the samples | `UnitTests.Extensions.Documents.Samples/RasterReferenceTests.cs`, `PreviewTests.cs`; `tools/reference/raster/README.md` |
| glyph outlines | fontTools 4.57.0 in the reference tools image, every glyph of the test fonts and hand-made composites, point for point and exactly | `UnitTests.Extensions.Documents.Fonts/GlyphShapeReferenceTests.cs` |
| JPEG decoding | the ITU-T T.83 compliance streams A1, C1, C2, G1, K1 (downloaded when the tests run, SHA-256 checked on every use, trait `Category=Network`: a failed download fails on CI and skips elsewhere): coefficients equal EREF, re-transformed samples equal DREF, exactly; libjpeg-turbo 2.1.5 `djpeg -dct int` on cjpeg-made files, within a stated difference per case | `UnitTests.Extensions.Documents.Images/JpegConformanceTests.cs`, `JpegDecoderReferenceTests.cs` |
| PNG encoding | the engine's decoder and Pillow read every pixel back; bytes pinned | `UnitTests.Extensions.Documents.Images/PngEncoderTests.cs` |
| table layout | numbers measured in Chromium 159 in the pinned Playwright container with font hinting off, and pinned; compared within n layout units (1/64 px), n counted from the structure of each case; the cases, the measuring script and the rule are in `tools/reference/chromium/` | `UnitTests.Extensions.Documents.Layout/ChromiumReferenceTests.cs` |
| page starts and row cuts across shapes | a generated sweep: 8 kinds of leading space × 16 kinds of first piece (4 of them with bottom padding or a bottom border in block flow) × 51 start offsets, a paragraph after each piece (6 528 documents, 13 964 pages, both asserted): no refusal, every word of the input document once (the expected words come from the document, not from a layout), nothing past the page area, no part of a row that shows nothing where it can be avoided | `UnitTests.Extensions.Documents.Fluent/PageStartSweepTests.cs` |
| page starts and breaks | Chromium's print of the same cases read back from its PDF, page by page (`tools/reference/chromium`, "Print positions": `positions.py` → `measured/<case>.print.txt`), compared with the engine's page model in the same form (`TestSupport/PrintedPages.cs`): the words of each page exactly, positions within n layout units | `UnitTests.Extensions.Documents.Fluent/PageStartTests.cs`, `ChromiumReferenceTests.cs` |
| text in the PDF | PdfPig reads every glyph back at the position the page model says | `TestSupport/PdfReadBack.cs` |
| structure tree | PdfPig reads the structure tree and marked content back (roles, order, attributes, text per element; every glyph marked) | `TestSupport/PdfStructureReadBack.cs`, `UnitTests.Extensions.Documents.Samples/TaggedPdfTests.cs`, `UnitTests.Extensions.Documents.Render.Pdf/TaggingTests.cs` |
| PDF/A-3b, PDF/A-3a, PDF/UA-1 | veraPDF 1.30.4 in Docker (pinned by digest) on every sample; a plain file must fail as negative control | `UnitTests.Extensions.Documents.Samples/ReferenceValidationTests.cs` (trait `Category=Reference`, skipped without Docker); script step 5 |
| attachments | PdfPig in process, and qpdf in Docker, byte for byte | `TaggedPdfTests`, `ReferenceValidationTests`; script step 5 |
| PDF syntax, fonts, images | `qpdf --check`, `pdffonts`, `pdfimages`, fontTools on every extracted subset | script step 4 |
| how it looks | poppler and MuPDF renders, side by side with the Typst version's pages (optional) | script steps 4 and 6 (`out/samples/png`, `out/samples/sbs`) |

`dotnet test --filter Category!=Reference` leaves the Docker checks out. Golden files are updated with
`UPDATE_GOLDEN=1` and reviewed as a diff.

## Background

Some ideas come from other engines; where the engine follows their code expression for expression, `NOTICE.md` names the files, with their copyright and licence (Chromium's Blink layout, Skia and Fontations for font line metrics, HarfBuzz's normalizer). The layout contract —
a pure function of a box, a constraint space (the space the box may use on the current page) and an incoming break
token, returning a fragment and an outgoing break token, plus a second function for the intrinsic widths
(`MinMax`) — follows Chromium's LayoutNG. Choosing among breakpoints by their appeal, and among the best the latest,
follows Chromium's `BreakAppeal` (`third_party/blink/renderer/core/layout/break_appeal.h`, read for its order of
appeals and its last resort, "not a valid class A, B or C breakpoint"); CSS Fragmentation 3 §4.5 leaves that choice to
the user agent. Going back to a better breakpoint inside earlier content by laying it out once more follows Chromium's
`EarlyBreak` (`early_break.h`: "In cases where we run out of space at an unideal location, we may want to go back and
break here instead"), with the same bound: one more layout, and no early break while following one. The page-count
fixpoint is capped at five passes, as Typst caps the same fixpoint.
