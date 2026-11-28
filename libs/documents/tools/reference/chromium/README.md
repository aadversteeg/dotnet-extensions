# Chromium reference cases

The layout tests compare the engine with Chromium's own layout of the same content. This folder holds everything
needed to measure those numbers again from a clone: the HTML cases, the script that prints them and reads them back,
and the text it produced the last time.

Nothing here is part of the engine or its build. The tests do not run Chromium; they pin the numbers measured here.

`computed-style/` is the same for the HTML/CSS front-end: Chromium's verdicts on the extracted web-platform-tests CSS
cases and its computed styles of a corpus of documents (see the README there). It uses this folder's npm packages.
`html-tree/` measures the trees Chromium builds from HTML, for the parser: the tree-construction tests where Chromium
differs from the suite, and the parser's own cases (see the README there). It uses this folder's npm packages too.

## Run it

With Docker only (Linux, macOS or Windows; Docker must run Linux containers):

```
pwsh -NoProfile -File measure.ps1                # every case
pwsh -NoProfile -File measure.ps1 mf4-line-0     # one or more cases by name
```

`measure.ps1` runs Chromium in the official Playwright container of the pinned version (`v1.65.1-noble`, pinned by
digest), and poppler's `pdftotext` and PyMuPDF (`extract.sh`) in the reference tools image, built from
`../tools.Dockerfile` (Debian pinned by digest, packages from snapshot.debian.org at a fixed date, exact versions).
On Linux and macOS the containers run as the current user, so nothing they write is root-owned.

On a machine with Node.js 20 or later, a Playwright Chromium and Docker, the same in one process:

```
npm ci
npx playwright install chromium
node measure.mjs                 # every case
node measure.mjs mf4-line-0      # one or more cases by name
```

The Chromium version comes from the Playwright version pinned in `package.json` (Playwright 1.65.1 installs Chromium
159). The output goes to `out/` (ignored by git):

- `<case>.pdf`: Chromium's print of the case (`preferCSSPageSize`, so the case's `@page` rule sets the page);
- `<case>.words.txt`: every word as `page xMin yMin xMax yMax text`, in points, origin top left (`pdftotext -bbox`);
- `<case>.boxes.txt`: width and height in points of every table cell, every element with an id and every grid item,
  with print media, measured in a browser window as wide as the print's page area (1 CSS px = 0.75 pt; see "Box
  sizes"): one layout without page breaks, so a box the print cuts over pages has its whole height here;
- `<case>.area`: the width in points of each page's page area, as `page width` (`page none` for a page whose body
  draws nothing), read from the print (`area.py`, PyMuPDF): the window width of `boxes.txt`. Not a measured file:
  `measured/` does not keep it;
- `<case>.lines.txt`: every filled rectangle as `page x0 y0 x1 y1 height`, in points, origin top left
  (`rectangles.py`, PyMuPDF): the pieces of the grid lines, each the part the print shows (see "Print positions");
- `<case>.print.txt`: where the print put things, page by page, read from the PDF alone (`positions.py`, PyMuPDF; see
  "Print positions" below);
- `<case>.ink.txt`, only for a print that has one: each underline or overline that Chromium cuts around the glyphs' ink
  (`text-decoration-skip-ink: auto`), as `fill page x0 y0 x1 y1` (the line as painted), `gap page x0 x1` (the rectangle each
  clip cuts out of it, raw, in paint order) and `piece page x0 x1` (what stays visible: the line minus the union of the gaps),
  in points, origin top left (`ink.py`, PyMuPDF). Chromium paints such a line whole, inside clips that each leave out a
  rectangle around one glyph's ink. A clip that cuts out a rectangle over only part of the line's height (the clip of an
  earlier line of the same text) is written as `gap page x0 x1 y0 y1`, and the line then as `part page x0 y0 x1 y1`, its
  visible rectangles, columns of equal rows joined; a clip that leaves out anything but one rectangle is written as `uneven`;
  a clip that is one rectangle (the page area's) cuts no gap: the line is written as the part inside it, as `print.txt`
  holds it;
- `<case>.links.txt`, only for a print that has link annotations: each annotation as `page x0 y0 x1 y1 uri <URI>` or
  `page x0 y0 x1 y1 dest <p> <top>`, in points, origin top left, page by page in the order of the page's `/Annots`
  (`links.py`, PyMuPDF): the annotation's `/Rect` and its target as the file holds it, the URI of a URI action, or for a
  link inside the document the page and the top of its `/XYZ` destination, a named destination looked up in the
  catalog's `/Dests` (Chromium names its destinations after the HTML ids). Any other annotation, action or destination
  form stops the read-back. Chromium writes each edge of a link's rectangle at a whole CSS pixel, and a destination at
  the target's place in page-area coordinates, one page margin above and left of the target, at a whole pixel;
- `<case>.destinations.txt`, only for a print that has link annotations: per annotation of `links.txt`, in its order,
  `page dest <p> <left>` (the left of its `/XYZ` destination, in points from the left of page `<p>`, as the file holds
  it) or `page uri` (`destinations.py`, PyMuPDF);
- `<case>.glyphs.txt`: per word of `print.txt`, in its order, `page baseline text` and per glyph the PDF draws for it
  `glyph x dy end`: the glyph id, the x of its origin, its distance below the baseline and the x where its advance ends
  (`glyphs.py`, PyMuPDF's text trace; see "What the read-backs add to print.txt");
- `<case>.order.txt`: per word of `print.txt`, in its order, `word page text place…` (the place in the page's drawing
  sequence of the text that draws each of its glyphs), then `paint page place x0 y0 x1 y1 colour` per fill or stroke
  and `image page place x0 y0 x1 y1` per image, cut to their clips (`order.py`, `sequence.py`, PyMuPDF);
- `<case>.clips.txt`: per word of `print.txt`, in its order, `page text x0 y0 x1 y1 rect|path` (the rectangle the clips
  around its text leave, and whether each of them is one rectangle) or `page text none` (`clips.py`, PyMuPDF);
- `<case>.images.txt`, only for a print that draws an image: per image of `print.txt`, `page width height sha256`, the
  image's size in pixels and the SHA-256 of its pixels as 8-bit RGBA (`images.py`, PyMuPDF);
- `versions.txt`: the Chromium, poppler and PyMuPDF versions.

`measured/` holds the text files of the last run, so a change in a new Chromium shows up as a diff. Copy
`out/*.txt` over it after a deliberate re-measurement, and update the line counts of the case's pin file with them.

A case's facts live in its own files: its source `cases/<case>.html`, its measured files `measured/<case>.*.txt`, its
pins `measured/<case>.pins.txt` and its status `measured/<case>.status.txt`. No file lists the cases, so two changes
that add different cases touch no file in common.

- `<case>.pins.txt`: one line `file lines` per measured file of the case, in ordinal order, with the number of lines
  it was measured with (`MeasuredReferenceFilesTests`, `UnitTests.Extensions.Documents.Layout`: a missing or changed
  file, a file without a pin, a pin without a file and a case without a pin file fail it);
- `<case>.status.txt`: the case's status line, `<case> <status> …` (`CaseStatusTests`,
  `UnitTests.Extensions.Documents.Html`; docs/architecture.md, "The status file"). A `listed` case names in that line
  the test that pins its difference, a test of that project that lays out the case by its name (a check of form only:
  a body that returns before it lays out the case, or lays out another variable put in the place of the name, passes
  it); after the line, a
  `listed` or `open` case's file holds every difference the comparison finds, one per line. An `open` case is also
  named, with why it is open, in `open-cases.txt` in this folder, which names no other case.

To add a case:

1. write `cases/<case>.html` and measure it: `pwsh -NoProfile -File measure.ps1 <case>`;
2. copy its `out/<case>.*.txt` to `measured/`;
3. write its pin file: run `MeasuredReferenceFilesTests` with `DOCUMENTS_WRITE_NEW_PINS=1` (it writes the pin file of
   each case that has none, and changes none that is there);
4. write its status file: run `CaseStatusTests` with `DOCUMENTS_UPDATE_HTML_STATUS=1`, and read the line it wrote;
5. run both test projects without the variables, and commit the case's files with the change.

The cases load their fonts from the family's `assets/fonts` by relative URL. Where a font file does not load, Chromium
prints the case with a fallback font without a word (a copy of this folder without `assets/fonts` beside it printed
seven cases in Liberation Serif, and their prints were committed so: `a4-cell-image-179-5`, `a4-cell-pad3-image-177`,
`a4-cell-pad3-line-177` and the four `a6-header-quarter-*`, since measured again). So `measure.mjs` lays the case out,
waits for `document.fonts.ready` and stops when a font face of the case failed to load. A copy of the tool needs the
family's `assets/fonts` four folders above `cases/`.

## The line-break matrix

`line-breaks.py` measures where Chromium may end a line, for the line-break rules of the HTML front-end
(`Typesetting/LineBreaking/ChromiumLineBreaking.cs`): thirteen documents of one row per paragraph, each in a box 1 pt
wide, so that every place where Chromium may break is a line end of the print (every pair of printable ASCII characters
between letters and between digits, every pair of 55 characters met in documents, 104 strings of ordinary documents,
ASCII punctuation beside letters that are not ASCII, the currency, percent and degree signs beside the punctuation of a
number and before the inverted exclamation and question marks, the two middle dots U+00B7 and U+0387 beside all of
these, 30 characters of class AI in the contexts of the rules, a hyphen after punctuation before letters that are not
ASCII, and the places where one condition of a rule decides). The result is kept with the tests that use it, `UnitTests.Extensions.Documents.Typesetting/Reference/Chromium/line-breaks.txt`
(format in the README there); `ChromiumLineBreakingTests` runs every row through the rules and generates the ASCII pair
table from it. To measure again:

```
python3 line-breaks.py write out/line-breaks
pwsh -NoProfile -File measure.ps1 -PrintOnly -CaseFolder out/line-breaks
python3 line-breaks.py read out ../../../UnitTests.Extensions.Documents.Typesetting/Reference/Chromium/line-breaks.txt
```

then run the typesetting tests with `UPDATE_GENERATED=1` to write the table again, and without it.

A box 1 pt wide ends each line at the first place after the line's start, so the matrix cannot show a place that is not
the first one. The running-text documents can: eight documents (`rt-*`) of one block per string and position, each as
wide as the string up to that position plus half of the next character (a hidden ruler on one line sets the width, the
string is laid out over it), so that Chromium ends the first line at the last place at or before the position. Their
strings come from generators in `line-breaks.py`, one per rule that looks at the characters before a place (the
minus sign, a dash after a space, a soft hyphen after a no-break or zero width character, a break before a no-break
space, the Latin-1 signs, the middle dots and class AI), one for the hyphen pairs `--` and `?-` before letters beyond
ASCII, and one for every pair of ASCII punctuation after a space, where a line may always break. The result is
`UnitTests.Extensions.Documents.Typesetting/Reference/Chromium/line-breaks-running.txt`; `ChromiumRunningTextTests`
checks it. To measure again:

```
python3 line-breaks.py write-running out/line-breaks-running
pwsh -NoProfile -File measure.ps1 -PrintOnly -CaseFolder out/line-breaks-running
python3 line-breaks.py read-running out ../../../UnitTests.Extensions.Documents.Typesetting/Reference/Chromium/line-breaks-running.txt
```

## Box sizes

`boxes.txt` is measured after the print, in a second layout: the browser window, with print media. A window lays the
document out without page breaks, so a box has one size there, the size it has before the print cuts it. That window
is as wide as the print's page area, so a box is as wide as in the print and a height that depends on the width (text
that wraps onto another line) is the print's too. The width is a fact of the print, not of the CSS: Chromium draws
each page's body under one clip, the page area at its own size (see "Print positions"), and `area.py` writes the width
of that clip on every page (`visible.body_clip`: the page's first clip outside any other). Chromium lays a page out in
the page area rounded up to a whole CSS pixel (a 280 pt page area, 373.33 px, is laid out 374 px wide), so the window is
the clip's width rounded up to a whole pixel. The clip is the page area at its own size in Chromium's unit of 1/64 px,
which can be a little over a whole pixel: a 200 pt page with 10 pt margins is 266.671875 px less 2 × 13.328125 px,
240.015625 px, clipped 180.012 pt wide, and laid out 241 px wide (the justified lines of `h-page-area-justify` end at
190.497 pt, 9.75 pt + 241 px; `f-theano-13-ab` has the same page). Only 0.001 px is taken off before rounding up, for
the three decimals `area.py` writes, so a page area of whole pixels stays that many pixels. A page whose body
draws nothing opens no clip (the empty page a forced break leaves, case `a1-after-forced-break`; page 1 of
`a1-header-row`, which holds only an empty block's margin): it gives no width, and the other pages give it. Page areas
of different widths give no one window width: the boxes step stops with an error naming the case, and so it does for a
print that draws nothing on any page but has boxes to measure (`h-root-display-none` has none).

## Print positions

For rules about pages (where a page starts, where it breaks, what moves to the next page) the reference is Chromium's
print itself, not a measurement on the screen. `positions.py` reads every case's PDF back and writes `<case>.print.txt`,
one line per item, in points, origin at the top left of the page (y down), three decimals:

```
page <page> <width> <height>
word <page> <x0> <x1> <baseline> <font size> <text> <colour> <face>
rect <page> <x0> <y0> <x1> <y1> <colour>
stroke <page> <x0> <y0> <x1> <y1> <colour>
image <page> <x0> <y0> <x1> <y1>
path <page> <x0> <y0> <x1> <y1> <colour> <rows>
```

A word is a run of characters without white space on one baseline. Its extent is its advances (from the origin of its
first character to the origin of its last glyph plus that glyph's advance), and its height is its baseline, so neither
depends on the ascent and descent a PDF reader assumes for a font, as a bounding box does. A word that ends in a base
with a combining mark drawn after it (a font without the precomposed character) ends at the mark's origin plus its
advance, 0 where the font gives the mark none: PyMuPDF reads the base and its marks as one character with the base's
advance, so the end is read from the glyphs the PDF draws (case `sk-extreme`: "gạọụ" in Theano Didot ends at 53.489,
the dot below the "u", where the u's advance ends at 54.426). The engine's read-back (`PrintedPages.Engine`) and
poppler's `pdftotext -bbox` end such a word there too. Two pieces of text with no white space between them are one
word for a reader only where the second is drawn right after the first, on the same baseline, and the gap between them
is small: below 0.1 of the font size for `pdftotext`, below 0.15 for PyMuPDF (Lato 10.5 pt, a word in each of two cells
side by side, `wg-cell-gap` and `wg-spacing-gap`: one word at 0.939 pt for both, at 1.127 to 1.502 pt for PyMuPDF only,
two from 1.690 pt). So the last word of a cell and the first of the next cell, drawn after it, can print as one word
("cdx" in `ii-table`), and the engine's read-back joins its words by the same rules, with the glyph runs of its pages in
their drawing order. `rect` is a filled rectangle
(a background, a border, a grid line, or a marker box a case draws on purpose to show where a box is); `image` is the
area an image is drawn into. A `rect`, `stroke` or `image` line is the part the print shows: the PDF draws each of
them under the clips open around it, and Chromium opens one clip per page around the page's body (the page area, less
the areas of the page-margin boxes, which it draws before it, outside any clip), yet draws what passes that clip all the
same (a grid line past the page end, a cell's or an image's slice drawn again offset up by the page area's height). So
each is cut to the rectangle its clips leave, and one that lies wholly outside it is not written (`visible.py`; `lines.txt`
the same). Words are written whole. A colour is
`#rrggbb`, with the opacity as a fourth byte (`#rrggbbaa`) where it is not 1. The face is the PostScript name of the
font a word is drawn with, without the subset tag (`ABCDEF+`) of the PDF: it names the font file, and with it the
weight and the style (synthetic bold or italic would not show). A `stroke` line is one of the four bands a stroked
rectangle paints: Chromium strokes a border of one colour and style on all four sides as one rectangle path
(`kb-v8-padded-box-kept-para`, `kb-v9-padded-box-kept-table-row`, `fr-header-cell-margin`), and `positions.py` writes
the top and bottom band across the outer width and the left and right band between them, in drawing order among the
`rect` lines; any other stroke stops the read-back. `lines.txt` (`rectangles.py`) keeps fills only.

A `path` line is a fill or a stroke of a path that is not made of rectangles: a curve, such as the disc and the circle
Chromium draws as list markers (it prints them as paths, not as glyphs). It is written as the area it paints, on the
grid of whole pixels the case comparison counts painted areas on (0.75 pt from the page's top left): `x0 y0 x1 y1` is
the smallest box of whole pixels that holds every pixel it paints, and `rows` gives each pixel's painted share as one
hexadecimal digit, `0` for nothing to `f` for the whole pixel (the share of 15 × 15 sample points inside the pixel that
are painted, in fifteenths, rounded half up), the rows from the top joined by `/`. The share is counted inside the clips
around the drawing, as for a `rect`. The area and not the path's segments, because two paths that paint the same ink
are the same on the page: Chromium strokes its circle marker, 16 cubic curves, with a line 1 px wide, and a ring filled
between two circles of 4 curves each paints the same ink with other segments; both give the same line. A disc and a
square in the same box give different lines (a square is a `rect`, the disc's corners are not painted), where the box
of the disc, which the read-back wrote before, did not tell them apart. `paths.py` reads them (curves flattened to
within 0.0005 pt; a stroke's join taken as round, which differs from the mitre by far less than a sample step on a smooth
closed curve); a stroke with a dash pattern or a subpath that does not close stops the read-back. `lines.txt` does not
hold them, as they are not rectangles. The unit tests of this reading are `paths_test.py`, run in the reference tools
image (`python3 paths_test.py`, also by `PathReadBackTests` in `UnitTests.Extensions.Documents.Layout`): a disc, a ring
stroked 1 px wide and the same ring filled, a square, a clip, and the strokes the reading refuses. The engine's side
writes its filled paths (`FillPath`) in the same form, by the same sampling rule step for step (`PathSampler` in the test
support, used by `PrintedPages.Engine`); `SamplerAgreementTest` here and `PathSamplerTests` there pin the same lines for
a disc, a ring 1 px wide and a square-cornered path, clipped and not. The engine draws a rectangle as a filled rectangle,
never as a path: PyMuPDF reads a closed path of four sides along the axes as a rectangle (a `rect` line). Chromium leaves out a
marker that lies wholly outside the page area (case `li-marker-clip`): nothing of it is in the PDF; a marker across the
page area's edge is drawn and cut by the body's clip.

A path on one side and rectangles on the other are compared by the area they paint. Chromium fills a border of one
colour whose widths differ as one shape, the border box with the padding box cut out of it (a `path` line), where the
engine fills four rectangles (case `bs-solid-one-colour`). Where a path of one side has no path of the other side that
paints the same, the other side's rectangles of its colour that reach into its box of whole pixels are sampled on that
box by the same rule (`PathSampler.Rows`: the same sample points, a rectangle's part outside the box not counted); if
they give the path's digits, the path is compared with them and leaves the comparison of paths, and those rectangles are
cut to their parts outside the box for the comparison of rectangles (and for `lines.txt`), so every pixel is compared
once (`HtmlCases.ShapesOfRectangles`, `ShapesOfRectanglesTests`). A path against a path and rectangles against
rectangles are compared as before.

The tests read these files through `PrintedPages` in the test-support project, which gives the engine's page model the
same form (`PrintedPages.Engine`), so a test compares the two page by page. What the tests compare: the words of each
page exactly, in every test that reads a print file; the distance between baselines in the line-height tests
(`LineHeightTests`); word x positions and absolute baselines in `LineHeightTests.Words_are_where_Chromium_prints_them…`
(case `fr-positions`) and the first baseline in `LineBoxReferenceTests`; the bottom padding's rectangle in
`BottomPaddingTests`; the page-relative baseline in the page-start tests. Other positions in the print files (most
rectangles, image areas, x positions in tables) are measured and kept, and pinned only by their line counts
(`MeasuredReferenceFilesTests`) and by the agreement of the two read-backs (`ChromiumReferenceTests`). Every case that the
HTML front-end draws is compared on every fact of its `print`, `lines`, `words` and `boxes` files, and of its `links`
file where it has one, each with its bound
(`CaseStatusTests` and `HtmlCases` in `UnitTests.Extensions.Documents.Html`; docs/architecture.md, "The status file").
The harness takes any
HTML with an `@page` rule, so whole documents can be measured the same way as the small cases.

Chromium snaps more than layout units when it prints, which a case must allow for:

- the page area starts at the left and top margins rounded to whole CSS pixels (a 10 pt margin prints as 13 px =
  9.75 pt) and its size is rounded up to whole pixels; the sheet is the page size in whole points, then in whole
  1/300 inch (A4 prints 594.96 × 841.92 pt). So the cases that pin page breaks use sizes that are whole pixels
  (multiples of 0.75 pt; 12 pt margins, page areas of 150 or 180 pt);
- with `line-height: normal` the line height is the font's ascent, descent and line gap each rounded to whole pixels:
  Lato at 12 pt (16 px, no line gap) is 16 + 3 = 19 px (14.25 pt) where the font's own values give 19.2 px (14.4 pt).
  Every inline box's ascent and descent are rounded so, under any line height, and the half-leading above it is
  floored to a whole pixel; a used line height is snapped to 1/64 px (docs/architecture.md, "Against Chromium"). The cases that pin page breaks
  keep every decision clear of that difference, and their tests compare which words are on which page exactly and
  positions only where the difference does not enter.

## What the read-backs add to print.txt

`glyphs.txt` holds the glyphs the PDF draws, not the characters a PDF reader makes of them. PyMuPDF's text reading
(where `print.txt`'s words come from) spreads a ligature over its characters at positions of its own (`ls-letters`:
"fi" is one glyph at 76.312 pt, read as "f" at 76.312 and "i" at 82.329); its text trace lists the glyphs as the content
stream draws them. `glyphs.py` matches each word's characters to the trace, glyph by glyph from the one at the word's
first origin. Three things in the trace are characters and draw no glyph of their own, so they are not written: the
further characters of one glyph's text, at the glyph's origin with the glyph id -1 (`a2-blank-part`: Lato's "ft"
ligature is one glyph, its "t" such an entry); and a format character (a soft hyphen, a zero-width space, a joiner),
which Chromium draws as the font's space glyph without an advance (`ws-soft`). A precomposed letter the reading writes
as base and mark is one glyph (`ta-marks`: "y" with U+0323 is the glyph of U+1EF5). The case comparison compares, word
by word, the number of glyphs, each glyph id, each glyph's distance from the word's first glyph within 0.024 pt and its
distance below the baseline within 0.0005 pt (`HtmlCases.GlyphDifferences`). The first bound is measured, its cause
unknown: of the 28,182 distances of the cases equal to Chromium 99.1 % agree to the file's last place, the rest reach
0.0232 pt (`gc-items-kern`, kerned Lato at 10.5 pt, a size Chromium does not round), rounded up to the file's step it is
0.024 (`HtmlCases.GlyphOffsetBound`). The second is the file's step: both sides place a raised or lowered glyph
exactly (`HtmlCases.ReaderStep`). A glyph whose text is white space belongs to no word on
either side; Chromium draws it with the font's glyph for it, which draws nothing, so the engine's must draw nothing
either: its outline in the font has no contour (`HtmlCases.BlankDifferences`). Such glyphs are in the digest of an
engine page too. The place of such a glyph is not compared: no pixel shows it, though a reader's copy or search of the
text could.

`order.txt` gives every word, fill, stroke and image its place in the page's drawing sequence. PyMuPDF numbers the text
of its trace and the drawings of its drawing list by that place, and its bounding-box log holds one entry per place,
images included; `sequence.py` runs a MuPDF device over the page to count the places the same way and to keep the clips
open at each, and checks every place against the log. One word can be drawn by several texts (`ib-kerning`: "VAV",
each letter in an inline box of its own), so a word has a place per glyph. The case comparison compares, word by word,
what is painted over it: every fill or image after a text that draws part of the word, whose box overlaps that part's
box (its advances across, from its first glyph's origin to its last glyph's end, 0.8 of the font size above the baseline
to 0.2 below) by more than one pixel across and down
(`HtmlCases.OrderDifferences`, `PixelBound`), each colour with the number of paints of it, so a second line of the same
colour over a word differs too. A thin line (one pixel or less) is never over a word by this rule. That
box is chosen, not measured: it stands for "does this word's ink overlap that item", it is the same on both sides, and
the comparison of clips cuts the same box (`HtmlCases.WordBox`).

The same file gives the order of what is painted besides text, and the case comparison compares it for every image and
every path (a curve: a list marker, a border with rounded corners): each one paired with the one of the same number in
drawing order, what is painted after it over a whole pixel of it, each edge on the pixel it is painted on, must be the
same colours (or images) on both sides (`HtmlCases.PaintOrderDifferences`). One row or one column of pixels is enough:
a collapsed border painted over the edge row of an image breaks the image's edge where Chromium paints the image over
the border. A later path overlaps by the pixels it paints, not by its box (a table's rounded border around its cells has the cells in its box); a
later paint in the path's own opaque colour is not counted, as it changes no pixel (the engine draws a border with
rounded corners as a path per corner and rectangles between them, Chromium as one path). `order.txt` lists every fill
and stroke and then every image; in drawing order they go by place, and the stroke of a drawing that fills and strokes
comes after its fill (ISO 32000-1 §8.5.3; Chromium draws a rounded background and its border as one such drawing). A
path of `print.txt` is the paint of its colour whose box lies inside the path's box of whole pixels widened by a pixel,
the first after the previous path's; a path without one fails the case. Two rectangles are compared by the painted area
of each colour in `print.txt`, so their order shows only where the colours differ.

`clips.txt` gives the clip around each word's text, as its box; no word of a case is drawn under a clip that is not one
rectangle. The case comparison takes a word as hidden where its clips leave nothing of its box, and otherwise compares
how much each side's clips cut off the engine's box of the word at each edge, within the file's step, 0.0005 pt
(`HtmlCases.ClipDifferences`). Both clips cut the same box, so the comparison sees where the clips stand, not where the
words stand (`print.txt` compares that): Chromium paints a line at a whole pixel, so its word's box can lie up to half a
pixel from the engine's (`a4-header-tall-line`: "W" at 200 pt, 0.379 pt lower in Chromium's print, under the same clip).
Every edge of a clip that cuts a word in the cases equal to Chromium is the engine's to the file's last place. A limit:
a word the engine draws as two runs joined into one (`gc-items-break`: `content: "Unbroken" "word"`) is shown where
either part is shown, so a clip that cuts the word inside it, where neither part ends, is not seen.

`images.txt` gives the picture of each image: Chromium writes an image it was given as a PNG with a lossless filter
(`FlateDecode`) at the PNG's own size, gray or RGB, its alpha as a soft mask; `images.py` decodes it (PyMuPDF's Pixmap)
to 8-bit RGBA, a gray sample as three equal ones, alpha 255 without a mask, and hashes those bytes. The engine's side
decodes with the family's own PNG decoder to the same form (`PrintedPages.Picture`). So the pixels are compared exactly;
no case draws a JPEG, and a JPEG would differ until a case measures how Chromium writes one.

`destinations.txt` gives the left of each link's destination, which `links.txt` does not hold, one line per link of
`links.txt` in its order; a case with links whose file is missing, or has another number of lines, or a line on another
page or of another kind than its link (`dest` or `uri`), fails, so no link into the document passes unseen. The page a
`dest` line leads to must be the page of the engine's target. The case comparison compares the left as the top: Chromium writes the target's place in the coordinates of the page area (`lk-later-heading`: a
heading at the top left of the page area, 18 pt from the page's top and left, gets the top 0 and the left 0) on the
whole CSS pixel at or before it, as all 16 tops and lefts of the cases' destinations show (`lk-cell`: the left 38.648 pt
in the page area is written 38.25; `va-link`: the top 115.734 pt is written 115.5). So the engine's anchor less the
margin, floored to a whole pixel, must be Chromium's value within the file's step (`HtmlCases.DestinationPixel`,
`HtmlCases.DestinationDifferences`, and the top in `HtmlCases.LinkDifferences`). And it compares the edges of the link areas on Chromium's pixel grid: Chromium writes each edge
of a link's rectangle at the whole CSS pixel nearest the place it lays the link out at, as every one of the 256 edges of
the cases whose links agree otherwise shows, so each engine edge taken to its nearest whole pixel must be Chromium's
within 0.1 pt (`HtmlCases.LinkPixelDifferences`). The bound of one pixel either way of `links.txt` is the width of that
rounding; this compares the rounding itself (`lk-image`: its left edge at 48.328 pt rounds to Chromium's 48; moved 1 pt,
1.33 px, it rounds to 47.25 and differs).

## Whole documents

The cases are small on purpose: each shows one rule. `documents/` holds whole documents, written the way an author
writes HTML and CSS for print, that the HTML/CSS front-end is measured against as a whole: which parts of them it lays
out as Chromium prints them, and which it refuses. They are measured with the same tool and kept the same way, in a
folder of their own so that the case tests, which walk `cases/` and `measured/` and check every case's pins, stay apart
from them:

```
pwsh -NoProfile -File measure.ps1 -CaseFolder documents
```

and then `out/*.txt` of those documents (and `versions.txt`) over `documents/measured/`. In the timesheets Chromium
clips the right end of the table's grey lines at x 567.105, 0.105 pt into the right border: the page area's own width
from its start rounded to a whole pixel, where layout rounds the width up. `print.txt` and `lines.txt` hold those lines
cut there (see "Print positions").

The HTML front-end reads the documents as it reads the cases, with the same comparison (`CaseStatusTests`,
`UnitTests.Extensions.Documents.Html`): one status file per document, `documents/measured/<document>.status.txt`, in the
form of a case's. A document stays `open` with its first difference, or `refused` with its first refusal, until the
front-end lays it out as Chromium prints it.

| Document | What it is | Chromium's print |
| --- | --- | --- |
| `timesheet-one-page` | the samples' timesheet (`samples/Ave.Extensions.Documents.Samples`, `Timesheet/Timesheet.cs`) as HTML, in Dutch, with the edge-case data set (`data/sample-edge.json`) | 1 page |
| `timesheet-normal` | the same with the normal month (`data/sample-normal.json`), the data set of the samples' golden pictures (`UnitTests.Extensions.Documents.Samples/Golden/timesheet-normal.nl.page*.png`), so the two can be laid side by side | 2 pages |
| `timesheet-pages` | the same with the long month (`data/sample-long.json`): the header row repeats, entries with a description stay together | 5 pages |
| `invoice` | the invoice of the HtmlStyles sample (`samples/Ave.Extensions.Documents.Samples.HtmlStyles/data/invoice.html`) as an author keeps it for print, written by the samples app from its `data/invoice.json`: `invoice.html` with `invoice.css` and `invoice-theme.css` | 1 page |

The four documents are written by the samples app (`samples/Ave.Extensions.Documents.Samples`) from its synthetic
data: the timesheets by `Html/TimesheetHtml.cs` from `data/sample-*.json`, the invoice by `Html/InvoiceHtml.cs` from
`data/invoice.json`. The engine takes finished HTML, and filling a template with data is the caller's job, so the
sample is that caller; `HtmlSampleTests` (`UnitTests.Extensions.Documents.Samples`) checks that what it writes is these
files byte for byte. To change a document, change its template or data, run the samples app, copy
`html-timesheet-{edge,normal,long}.nl.html` and `html-invoice.html` here as `timesheet-one-page.html`,
`timesheet-normal.html`, `timesheet-pages.html` and `invoice.html`, and measure again. The timesheet drops what Lato
cannot show as the code sample does (`FontCoverage`). The documents load their fonts with `@font-face` from
`assets/fonts/lato` and the logo from the samples' `assets/`, by paths relative to this folder.

The timesheet's header is page furniture, in the `@page` margin boxes of every page, as in the sample. A margin box
holds no element, so the logo is generated content, and generated content shows an image at its own size (the
400 x 400 pixel logo would be 300pt square; `width` and `height` on the margin box do not change it). The resolution in
`image-set(url(…) 160dpcm)` gives the sample's 2.5 cm. The title follows the logo in the same box, after an em space;
an image in a line sits on the baseline, so the title's baseline is at the logo's bottom edge, where the sample centres
the title on the logo. A second margin box for the title would centre it vertically, but `@top-center` is centred on
the page, which puts the title further right than the sample and leaves the right box too narrow for the customer's
name.

The yardstick invoice is a copy, not the sample: the sample shows diagnostics on purpose (`cursor`, `float`) and names
its fonts without `@font-face`, so Chromium prints it in the container's fallback fonts. The copy loads Lato by
`@font-face`; the repo has no fixed-width face, so the amounts use Lato too, right-aligned. The floated closing
paragraph is a paragraph with `text-align: right`.

## The reference

The reference is Chromium of the pinned version (Playwright 1.65.1, Chromium 159.0.8154.6) in the pinned Playwright
container (`mcr.microsoft.com/playwright:v1.65.1-noble`, by digest, see `measure.ps1`), with font hinting off
(`--font-render-hinting=none`, set in `measure.mjs`). `versions.txt` records the version, the flag and the image.

Why hinting off: the engine lays text out with the unhinted advances of the font, which is what a PDF contains. Hinted
advances are a screen-rendering property of one platform: with the default hinting, Chromium on Linux rounds every glyph
advance to whole pixels and lines break differently. With hinting off, Chromium on Linux gives the same line breaks,
heights and page breaks as Chromium on Windows gave. The container makes the reference the same on every machine.

## The comparison rule

Chromium stores every layout length as a whole number of layout units of 1/64 CSS px; the engine keeps exact values. So a
test compares an engine length with a measured Chromium length as "equal within n layout units" (one layout unit is
0.75/64 pt = 0.0117 pt), where n is the number of snapped lengths that add up to the measured value. n comes from the
structure of the case (which paddings, borders, column widths and text runs make the value), is written in the test
next to the check together with what it counts, and a sum gets the sum of its parts' n. There is no other tolerance.
`ChromiumLayout` in the test-support project holds the layout unit and the comparison.

How Chromium snaps, read from its source (chromium/src main at 08469936, Chromium 160, and the 159 branch 8154; paths
under `third_party/blink/renderer/`):

- a layout unit is 1/64 px: `platform/geometry/layout_unit.h:473` (`using LayoutUnit = FixedPoint<6, int32_t>`); the
  plain conversion from float truncates (lines 125–130);
- specified widths and paddings are truncated: `platform/geometry/length_functions.h:52–57` (`LayoutUnit(length.Pixels())`),
  `core/layout/length_utils.cc:1521–1547` (padding), `core/layout/table/table_layout_algorithm_types.cc:38–39` (column
  widths). 100 pt becomes 133.328125 px, 4 pt 5.328125 px;
- border widths are whole pixels: `core/css/resolver/style_builder_converter.cc:1964–2000`. 0.75 pt is exactly 1 px, so the
  borders of the cases add nothing to n;
- every text item is ceiled to a layout unit and the items are summed: `platform/fonts/shaping/shape_result.h:170–171`
  (`SnappedWidth()` = `LayoutUnit::FromFloatCeil(width_)`), `core/layout/inline/inline_node.cc:2099`;
- a table's auto columns get truncated shares of the space to distribute, and the last column the remainder:
  `core/layout/table/table_layout_utils.cc:466` (`DistributeInlineSizeToComputedInlineSizeAuto`);
- a table wider than its columns' maximums (`width: 100%`, cases `tw-*`) gives the width left over to its auto columns in
  proportion to their maximums, or to its fixed columns in proportion to their widths when it has no auto column,
  each share truncated and the remainder to the last receiving column: the same function, case `kAboveMax`; under
  `table-layout: fixed`, `SynchronizeAssignableTableInlineSizeAndColumnsFixed` (a column of width 0 receives nothing);
  CSS Tables 3 §3.9.3.2 says the same (Working Draft of 16 December 2025);
- a `col` length in the automatic layout (case `tw-pref`) makes a constrained column: its minimum is its cells'
  min-content, its maximum the larger of the length and that min-content (`table_layout_algorithm_types.cc`,
  `TableTypes::CreateColumn`, `TableTypes::Column::Encompass`); it grows between the min and the specified guess, before
  the auto columns (`kSpecifiedGuess`), and past the maximums only without auto columns;
- grid `fr` tracks get truncated shares, the fractions carried to the next track: `core/layout/grid/grid_track_sizing_algorithm.cc:1281–1309`;
- printing scales the page by 0.75 (CSS px to points) and does not round coordinates in that transform:
  `components/printing/renderer/print_render_frame_helper.cc`, `printing/metafile_skia.cc`; but layout puts baselines at
  whole pixels (with a 21.90625 px line the baselines step 22, 22, 21, 22 px), so a baseline in the print is a whole
  pixel even where the line height is not.

## Where Chromium is not exact

At some font sizes Chromium's text is narrower than the font's advances. The engine follows it only under the layout
policy `FontSizeRounding.FlooredToPixelFractions` (`Typesetting/ShapingSize.cs`), which the HTML front-end sets; by
default it keeps the font's advances. Before the advances are computed, the font size is rounded twice:

1. Blink floors the font size to 1/100 px: `third_party/blink/renderer/platform/fonts/font_description.cc:263–274`
   (`FontDescription::EffectiveFontSize`, precision multiplier 100 in `font_cache_key.h:54`);
2. on Linux, web fonts go through Skia's Fontations backend, and its font library skrifa truncates the pixels per em to
   1/64 px to match FreeType: skrifa `src/instance.rs:52–64` (`fixed_linear_scale`), used for the advances in
   `src/metrics.rs:254, 299–319` (Skia `src/ports/SkTypeface_fontations.cpp:591–593`; the web-font typeface factory is
   `platform/fonts/web_font_typeface_factory.cc`).

At 10 pt (13.333 px) the advances are therefore computed for 13.33 px truncated to 853/64 = 13.328125 px: every advance
is 0.039 % (a factor of 0.99960938) smaller. The first size, 13.33 px, is the size of the font itself: the size in the PDF
(`Tf`; `print.txt` gives 7.995 pt for 8 pt) and HarfBuzz's scale (`shaping/harfbuzz_face.cc`,
`HarfBuzzFace::GetScaledFont`), so kerning and the place of a mark on its base are at it; only the font's own advances
are at the second. Both are computed in single precision (8.4 px is the float 8.3999996 and floors to 8.39 px). Nothing
is rounded per glyph, word or space: Skia writes a `Td` for every glyph, at the positions HarfBuzz gave (an "i" at 8 pt
advances 2.5575256 px = 480 × 10.65625 / 2000). Measured: `ta-sizes` (one line at 8, 9, 10, 10.5, 11, 12 and 13 pt: the
line is narrower by the ratio of the second size to the font size, constant along the line, 0.27 pt over 276 pt at
8 pt), `ta-px` (10.667px and 10.66px print as 8 pt; 10.65625px, already a multiple of 1/64 px, prints at 10.65 px and
advances at 10.640625 px), `ta-right` (right-aligned: the start of the line moves), `ta-kerning-scale` (the kerning of
30 "AV" pairs is that of 10.5 pt scaled to the first size within 0.0002 pt, not to the second), `ta-marks` (combining
marks on bases without a precomposed form at 8 pt, 10.65625px and 12 pt: x + U+0301 is drawn 4.7810059 px from x's
origin, 897 units at 10.66 px, not 4.7793 at 10.65625 px). Under the
policy every word of these cases is within 0.01 pt of Chromium's (`TextAdvanceTests`). The lines of `ta-kerning` and
`ta-kerning-scale` with `font-kerning: none` are cases of their own, `ta-kerning-none` and `ta-kerning-scale-none`,
refused for it. At 9 pt (12 px), 10.5 pt (14 px) and 12 pt (16 px) nothing is rounded.
Measured in the container (case `font-sizes`, widths in px; the text is "n", advance 1116 of 2000 units, no kerning):

| Font size | 10 × "n": font's advances → Chromium | 100 × "n": font's advances → Chromium |
| --- | --- | --- |
| 9 pt (12 px) | 66.96 → 66.96875 (ceiled) | 669.6 → 669.609375 (ceiled) |
| 10 pt (13.333 px) | 74.4 → 74.375 (2 layout units less) | 744.0 → 743.71875 (18 less) |
| 10.5 pt (14 px) | 78.12 → 78.125 (ceiled) | 781.2 → 781.203125 (ceiled) |
| 11 pt (14.667 px) | 81.84 → 81.78125 (4 less) | 818.4 → 817.8125 (38 less) |
| 12 pt (16 px) | 89.28 → 89.28125 (ceiled) | 892.8 → 892.796875 (one layout unit under the ceiling) |

At 12 pt the 100-glyph run is one layout unit under the ceiled value. skrifa holds its scale (pixels per em × 64 /
units per em) as a 16.16 fixed-point number: at 16 px, 1024/2000 = 0.512 becomes 33554/65536, 0.0013 % small, and 100
advances come to 892.7885 px instead of 892.8, which ceils to 892.796875. That stays within the one layout unit of the
ceil; at 10.5 pt the same effect is smaller (0.00044 %) and does not show in these runs. Each advance is that scale
times the units, rounded to 1/65536 px (skrifa `src/metrics.rs`, `FixedScaleFactor::apply`, `Fixed::mul_div`): the "i"
at 8 pt is 167610/65536 = 2.5575256 px, at 12 px 2.8800201 px, as the PDF's `Td` values show. The policy scales the
advances so (`ShapingSize.AdvanceInPoints`). It decides a layout unit where a width lies near one: in `ta-right` the
8 pt line is 23691.83 layout units with exact advances and starts one unit later than Chromium's, the 11 pt line
32585.01 and starts one earlier; with the fixed-point advances all three lines start where Chromium's do.

Chromium also rounds the width of every text item up to a layout unit (`ShapeResult::SnappedWidth`, "The comparison
rule"): an item is a run of text between two element boundaries, so a line of many inline elements gains up to one
layout unit per element. The engine follows it under the layout policy `LengthRounding.SixtyFourthPixels`, which the
HTML front-end sets: the width of each run's part on a line (`LineSegment.Width`) is rounded up, for where the next
part starts, for aligning the line and for whether it fits. Measured: `ta-items` (30 inline elements of two one-letter
words at 8 and 10.5 pt): every word within 0.0005 pt of the item widths rounded up; unrounded the last word starts
0.176 pt (8 pt) and 0.119 pt (10.5 pt) early, rounded per word 0.266 pt late. `ta-items-right` (the same line
right-aligned: the start moves by the sum of the steps) and `ta-items-fit` (a block, narrowed by its right margin,
wider than the unrounded widths and narrower than the rounded ones: the last word wraps at both sizes).

How large the effect is follows from the two steps: the pixels per em lose less than 0.01 px (the floor to 1/100 px)
plus less than 1/64 px (the truncation), so less than 0.0256 px in all. Relative to the font size that is 0.039 % at
10 pt, 0.071 % at 11 pt (the 100-glyph run above: 38 layout units of 818.4 px), 0.056 % at 7 pt and 14 pt, 0.098 % at
8 pt and 0.16 % at 5 pt; it is zero where the size in px is a whole multiple of 1/64 px that survives the floor to
1/100 px (12, 14 and 16 px). So at a font size Chromium rounds, its text is narrower than the font's advances by a
share that depends on the size, and a line that fits in Chromium by less than that share of its text width can break
one word earlier in the engine. The cases that pin lengths therefore use sizes Chromium keeps exact (`widths-exact` at
10.5 pt; the `mf4-line-*` cases at 12 pt). The 10 pt case `widths` stays: its test applies the factor above, as the
oracle's artefact, to the engine's exact text widths and then compares with the same rule, so a change in Chromium or
its font backend shows up there.

## Cases and the tests that use them

All cases use Lato from `assets/fonts/lato` and `cases/common.css`: `border-collapse: collapse`, `border: 0.75pt
solid`, `padding: 2pt 4pt`, Lato 10 pt unless the case sets another size. The border is 0.75 pt because Chromium draws a
1 pt border as one device pixel (0.75 pt at 96 dpi) and lays out with that width.

| Case | What it shows | Test (`UnitTests.Extensions.Documents.Layout`) |
| --- | --- | --- |
| `widths-exact`, `widths-exact-grid` | at 10.5 pt: auto columns (`t1`), a fixed and two auto columns (`t2`); grid `fr` columns (`w3`, `w4`, their items, in `widths-exact-grid`): `boxes.txt` | `ChromiumReferenceTests`: the three width tests |
| `widths`, `widths-grid` | the same tables and grids at 10 pt, a size Chromium rounds | `ChromiumReferenceTests.At_a_font_size_Chromium_rounds_its_text_is_the_font_s_advances_scaled_by_the_documented_factor` |
| `font-sizes` | 10 and 100 times "n" at 9, 10, 10.5, 11 and 12 pt: where Chromium's text width is exact (see above) | none; the numbers are in this README |
| `b1-repeat` | a long table breaks between rows and repeats its header row | `A_long_table_breaks_between_rows_and_repeats_its_header_like_Chromium`; through the print read-back (`print.txt`): `The_long_table_puts_Chromium_s_words_on_Chromium_s_pages` |
| `b2-split-row` | a row taller than the space left breaks inside its cells | `A_row_taller_than_the_space_left_breaks_inside_its_cells_like_Chromium` |
| `b3-keep-group` | a row group with `break-inside: avoid` moves to the next page whole | `A_row_group_kept_together_moves_to_the_next_page_whole_like_Chromium` |
| `b4-row-span` | four labels, each over six one-line rows: the page breaks between the rows under a label, and the label continues | `Rows_under_a_label_that_spans_them_break_between_them_like_Chromium` |
| `b5-row-span-kept-cell` | the same with `break-inside: avoid` on each label: every label moves to the next page with its rows | `Rows_under_a_label_kept_together_move_to_the_next_page_whole_like_Chromium` |
| `a1-*` | where a page starts (page area 276 × 150 pt, whole pixels): content that does not fit below an empty block's margin, its own top margin, a margin taller than the page, the margin after a forced break, a box's top padding, moves to the next page, where the margins are truncated; a forced break after only margins has no effect; a first child whose margin collapses through its box breaks inside the box as a last resort | `PageStartTests` (`UnitTests.Extensions.Documents.Fluent`) |
| `a2-*`, `a3-mirror` | cuts inside a table row where a part shows nothing (page area 276 × 180 pt): a blank stretch of a page's height between text (`a2-blank-part`, the engine prints the same pages), a row that shows nothing at all (`a2-padded-blocks`, `a2-line-breaks`), the rest of a row that would show nothing on the next page (`a3-mirror`); the last three are where Chromium leaves a part of a row that shows nothing, which the engine avoids by default and prints as Chromium does with `EmptyRowParts.Allow` (docs/architecture.md) | `RowPartTests` (`UnitTests.Extensions.Documents.Fluent`) |
| `a2-padded-blocks-px`, `a3-mirror-px`, `a2-rowspan-blocks`, `a2-split-line-1px`, `a2-cells-end*` | the row-part cases with blocks of 9 pt (12 px), so every length is whole pixels and grid lines compare exactly; a cell over two rows beside 10 pt blocks (grid lines up to 0.5 pt from Chromium's); a break between rows at a one-pixel line (Chromium draws it whole on both pages); a row whose cells end on the page with only the half line below past its end (Chromium moves it whole), with and without a header row and with text, and at the top of the first page (`a2-cells-end-page-top`: Chromium leaves page 1 blank and prints the row whole on page 2, where the engine cuts it: listed) | `RowPartTests` |
| `a4-*` | monolithic content taller than the page area (page area 276 × 180 pt; `cases/tall.png`, a 4 × 16 pixel image shown 102 × 408 pt; Lato 200 pt, a 240 pt line): an image at the top of a page, an image and a line after a line of text (moved to a fresh page first), an image in a table cell (the row is cut after the cell's top line); Chromium slices each, clipped at the page area, and starts what follows below the last slice, except in the cell case, where the next row is drawn over it | `MonolithicSliceTests` (`UnitTests.Extensions.Documents.Fluent`) |
| `a4-header-*`, `a4-intro-header-image-row`, `a4-two-image-rows`, `a4-row-image-row` | the same image or line in a table with a repeated header row (thead), after one row, after rows that fill a page or a row cut over two pages, after a paragraph, two images in a row, an image that fits before one that does not; and two shapes without a header. Fixed table layout, line height 15 pt, whole pixels. Chromium starts the first slice below the header on the page after one that showed no body row but slices, after a page with only the header otherwise; on later pages it moves the image a whole page area and leaves the header out or draws it over the image | `SliceUnderHeaderTests` |
| `a4-header-empty-rowspan-line-image` | two columns, an empty repeated header row, a one-line cell over two rows beside an empty cell, and a 345 pt image in the second row (page area 276 × 180 pt): the line whole on page 1, the image sliced from page 3, as in Chromium; on page 4 the deviation of `a4-header-image-row` | `SliceUnderHeaderTests` (`UnitTests.Extensions.Documents.Fluent`) |
| `a4-image-beside-lines`, `a4-line-beside-lines`, `a4-image-nested-table`, `a4-image-rowspan`, `a4-image-single-cell` | the image or line beside 30 lines in the next cell, in a table inside a cell, in a cell that spans two rows, alone in a one-column table, each followed by a row | `SliceInTableTests` |
| `a4-slice2-*`, `a4-slice4-cell-row-after`, `a4-slice-near-end-*` | where content goes after an image sliced over pages (page area 276 × 180 pt, Lato 10.5 pt, `tall.png` at a quarter of its height wide): an image of 228 pt in the second cell of a row, then a row or a paragraph after the table; the same beside 30 lines; an image of 588 pt in the second cell, then a row; an image of 348 pt (its last slice ends 12 pt above the page end) beside 40 lines and as a block before a paragraph. Chromium lays the image out whole on its first page: on the next page every cell of its row goes on below what is left of the image, a cell that does not fit there goes on below the next slice, and the row ends on the first page where no cell has content left, as tall as the rest of the image, also past the page end. In a row of two cells what follows the row starts below its end, or at the top of the next page over the slices still to come (`a4-slice4-cell-row-after`: the next row on page 4, over a whole slice). Each page draws its slice first and the text over it | `CaseStatusTests` (`UnitTests.Extensions.Documents.Html`) |
| `a4-cell-pad3-image-177`, `a4-cell-pad3-line-177`, `a4-cell-image-179-5` | a piece that fits the page area but not with its cell's padding and grid lines (page area 276 × 180 pt): Chromium moves it whole to the next page and lets the cell's bottom inset pass the page end; the engine slices it under `Slice` (a listed difference) | `SliceAboveInsetTests` (`UnitTests.Extensions.Documents.Fluent`) |
| `a4-image-177-block-padding-3` | a block with 3 pt padding above and below a 177 pt image, then "after" (page area 276 × 180 pt): the image stays whole on page 1, the bottom padding starts page 2, and "after" comes below it, in Chromium and the engine | `SliceAboveInsetTests` (`UnitTests.Extensions.Documents.Fluent`) |
| `a4-image-block-padding-60`, `a4-image-block-padding-133` | the 408 pt image sliced in a block with 60 or 133 pt bottom padding, then "after" (page area 276 × 180 pt): the padding fits below the last slice (60) or starts the next page (133), and "after" comes once, below it | `MonolithicSliceTests` (`UnitTests.Extensions.Documents.Fluent`) |
| `a4-nested-padded-image-160` | a 160 pt image in a table inside a cell, each cell with 15 pt top padding (page area 276 × 180 pt): Chromium and the engine under `Slice` 2 pages, under `Refuse` 3 (a listed difference) | `PinnedDifferenceTests` (`UnitTests.Extensions.Documents.Fluent`) |
| `a4-continued-cell-pad-bottom-30` | an outer one-cell table whose cell has 30 pt bottom padding, around a table with 6 pt cell padding whose rest on page 2 fits the page area but not with that padding (page area 276 × 180 pt): Chromium places the rest on page 2 and lets the padding pass the page end; the engine refuses it under `Refuse` and breaks it before its last row under `Slice` (a listed difference) | `PinnedDifferenceTests` (`UnitTests.Extensions.Documents.Fluent`) |
| `a4-continued-cell-pad-bottom-30-under-header` | an outer table with a header row "O" and one body cell with 30 pt bottom padding around a table of 19 one-line rows (page area 276 × 180 pt): Chromium repeats "O" on page 2 and lets the padding pass the page end; the engine goes on without "O" on page 2 under every profile (a listed difference) | `PinnedDifferenceTests` (`UnitTests.Extensions.Documents.Fluent`) |
| `a2-row-end-bottom-padding-30` | a row whose five lines fit on the page and whose 30 pt bottom padding does not (page area 276 × 180 pt): Chromium and the engine move it whole | `PinnedDifferenceTests` (`UnitTests.Extensions.Documents.Fluent`) |
| `a2-row-end-first-row`, `a2-row-end-first-row-cut` | a table that starts the page with a first row whose content is the page area exactly and whose grid line below does not fit, then a row "after" (page area 276 × 180 pt): a cell of 11 lines below 14.25 pt top padding, or of 12 lines of 14.9375 pt; Chromium leaves the first page empty, or cuts the row before its last two lines; the engine refuses both under `Allow` (a listed limit) | `RowEndTests` (`UnitTests.Extensions.Documents.Fluent`) |
| `a2-row-end-first-row-half-top`, `-block`, `-emptyblock`, `-break`, `-page2`, `-2col`, `-second-row`, `-alone` | a table that starts the page with a first row of 11 lines below 13.875 pt top padding, whose content ends 0.375 pt above the page end, so that only the outer half of its grid line below passes (page area 276 × 180 pt): at the top of the page, in a block, after an empty block, after a forced break, on page 2 after text, beside a second column, each with a paragraph "below" after the table; with a second row "after"; alone. Chromium places the row whole on the first page; alone, it ends with a page that shows nothing (a listed limit) | `RowEndTests` (`UnitTests.Extensions.Documents.Fluent`) |
| `a2-row-end-below-paragraph`, `a2-row-end-nested-under-header` | the first row of `a2-row-end-first-row` with 10 lines, in a table below a one-line paragraph; and a row of 10 lines below 14.25 pt top padding that starts page 2 of a table inside the one cell of a table with a repeated header row (page area 276 × 180 pt): Chromium moves the table to page 2, and cuts the row below the repeated header | `RowEndTests` (`UnitTests.Extensions.Documents.Fluent`) |
| `a2-row-end-nested-under-header-end`, `a2-row-end-nested-under-header-13875` | the shape of `a2-row-end-nested-under-header` with 9 lines below 12 pt top padding, or 10 lines below 13.875 pt: Chromium repeats the outer header on page 2 and lets the outer table's bottom line pass the page end (it draws the line again on a page 3), or cuts the row below the header; the engine goes on without the header in the first under every profile and in the second under `Allow` (refused under `Refuse` with `Allow`), listed differences | `RowEndTests` (`UnitTests.Extensions.Documents.Fluent`) |
| `a6-header-quarter-*` | a header row of one line with top padding above 60 one-line rows, on page areas of 180 and 360 pt, on both sides of a quarter of the page area (45.0 / 45.75 pt, 90.0 / 90.75 pt): repeated up to a quarter, not above | `HeaderRepeatTests` (`UnitTests.Extensions.Documents.Fluent`) |
| `a6-nested-header-pad12-h2925`, `a6-nested-under-header-h2400`, `a6-nested-under-header-h2700` | the header table of `a6-header-quarter-*` (30 rows) inside the one cell of an outer table: a cell with 12 pt padding and a header of 45.0 pt (repeated on every page), or a body cell under the outer table's own header row, with a header of 39.75 pt (repeated) or 42.75 pt (not repeated after page 1) | `HeaderRepeatTests` (`UnitTests.Extensions.Documents.Fluent`) |
| `a6-nested-header-h4425-n14`, `-n16`, `-n20`, `-n26`, `a6-nested-under-header-h2700-n16` | the same nested table with 14, 16, 20 or 26 rows and a header of 60 pt (44.25 pt top padding), a third of the page area: shown on page 1 only, whichever number of rows the last page holds; and the header of 42.75 pt under the outer header with 16 rows (2 pages, "O" on both, the inner header on page 1 only) | `HeaderRepeatTests` (`UnitTests.Extensions.Documents.Fluent`) |
| `a6-nested-late-h2521875`, `-h2525`, `-h253125`, `-h2700`, `a6-nested-late-clone-h2525`, `a6-nested-first-h2525`, `-h253125` | a table with a header "H" (40.96875, 41.0, 41.0625 or 42.75 pt) above 20 one-line rows in the last body row of an outer table with a header row "O", after 14 one-line rows (so it starts on the outer table's second page), or as its only body row (first page); `-clone` with `box-decoration-break: clone` on the outer table: on the second page repeated up to 40.96875 pt, on the first up to 41.0625 pt | `HeaderRepeatTests` (`UnitTests.Extensions.Documents.Fluent`) |
| `a6-nested-late6-h1800`, `-h1850`, `a6-nested-late-d3-h2100`, `-h2125` | the same with 6 pt grid lines and 10 rows before (header 39.0 pt repeated, 39.5 pt not), and three tables deep, a middle table with a header row "M" and 12 rows before (36.75 pt repeated, 37.0 pt not) | `HeaderRepeatTests` (`UnitTests.Extensions.Documents.Fluent`) |
| `a5-*` | keep rules (page area 276 × 180 pt): a cell kept together is not cut inside its own row while the row can move (and the same row without the keep is cut); a row kept together moves whole; a short kept cell beside a tall one moves the row, as a kept cell is counted by its box; kept content taller than a page moves to a fresh page first and breaks there | `KeepReferenceTests` (`UnitTests.Extensions.Documents.Fluent`) |
| `a3-pad-*` | a block with 20 pt padding at the top of a page (and lower on it) whose content fits under the top padding but not with the bottom padding too: it breaks before what follows the piece (page area 276 × 180 pt) | `PaddedBlockBreakTests` (`UnitTests.Extensions.Documents.Fluent`) |
| `b-*` | keep rules that reach back (page area 276 × 150 pt, `orphans` and `widows` 1): every break between the boxes at the page end violates a keep, so the page breaks between the lines of an earlier paragraph, inside an earlier block (also three blocks deep), or between the rows of an earlier table | `ReachBackTests` (`UnitTests.Extensions.Documents.Fluent`) |
| `c-*` | `orphans` and `widows` (page area 276 × 150 pt, ten lines): a paragraph that would leave one line moves whole; one that would leave one line for the next page takes a second with it; a paragraph too short for both keeps its orphans (Chromium's rule); custom values; values of 1; a table row whose cell would leave one line moves; a row whose cell has no line on the page yet moves | `OrphansWidowsTests` (`UnitTests.Extensions.Documents.Fluent`) |
| `d-*` | `line-height` (page area 276 × 150 pt, line heights of whole pixels): a length, a number, a percentage; a number inherits as the number, a percentage as its length; the paragraph's strut keeps 6 pt text with a 9 pt line height on 18 pt lines; with `normal` the strut is the paragraph's own font's spacing | `LineHeightTests` (`UnitTests.Extensions.Documents.Fluent`) |
| `d-typo-*` | which font table `line-height: normal` reads (page area 276 × 150 pt, 12 pt): Theano Didot sets USE_TYPO_METRICS with typographic metrics other than its 'hhea' ones, and Chromium's line is the typographic one (20 px; 'hhea' would give 24 px); Lato sets the bit with equal values. A scratch copy of Theano with the bit cleared (not committed) printed 24 px lines: 'hhea' | `LineHeightTests` (`UnitTests.Extensions.Documents.Fluent`) |
| `fr-forced-*`, `fr-header-cell-margin` | a margin after a forced break that leaves no room below it (page areas 36, 150 and 818 pt): one blank page, then the content without the margin; a padded block whose bottom padding then moves on; a cell under a repeated header whose content never fits (the engine refuses it, a listed limit) | `PageBreakProgressTests` (`UnitTests.Extensions.Documents.Fluent`) |
| `fr-header-pad-*` | a table with a header row and one cell holding a bordered box around "a", whose bottom (or top) padding is as tall as the page area or does not fit with it (page areas 36 and 72 pt, 18 pt lines), then "AFTER"; and the same without the header row: neither Chromium nor the engine repeats the 18 pt header on the 36 pt area (more than a quarter of it), and both print the box's line on page 2; on the 72 pt area both repeat it and Chromium cuts the row on page 1 (listed) | `PageBreakProgressTests`, `HeaderRepeatTests` (`UnitTests.Extensions.Documents.Fluent`) |
| `fr-pad-*`, `fr-border-*` | bottom padding and borders that do not fit below a box's content (page areas 60, 54, 44, 96 and 818.25 pt; `figure.png` is a 7 × 10 px picture): the box breaks before them and they start the next page; lower on a page the box moves whole; a box with a breakpoint inside breaks there and keeps that break against orphans, widows or a keep-with-next inside it (a box or paragraph kept together moves whole instead, cases `kb-*`); a box that continues moves only its border | `BottomPaddingTests` (`UnitTests.Extensions.Documents.Fluent`) |
| `fr-keep-*` | keep rules next to content that continues from the page before (page areas 45 and 90 pt): they never reach back into a continued paragraph or box; inside a box at a page end the paragraph before the keep is split | `BottomPaddingTests` (`UnitTests.Extensions.Documents.Fluent`) |
| `h-default-page`, `h-kerning-*`, `h-page-*`, `h-root-display-none`, `h-char-*`, `h-break-after-last*`, `h-font-url-sheet` | facts the HTML front-end takes from Chromium's print: the page without an `@page` rule (US Letter, 612 × 792 pt, no margins, with the settings of `measure.mjs`); `font-kerning: auto` and `normal` print the same kerned text, `none` does not; page margins that are not whole CSS pixels (11, 11.5 and 11.75 pt) put the page area's left and top edge at a whole pixel, rounded. `h-page-size-*`, `h-page-area-*`, `h-page-margin-half`: the sheet of named sizes and lengths (whole points, then 1/300 inch) and where the page area ends (its size rounded up to whole pixels: right-aligned and justified text, a background, the last line of a page, half a pixel). `h-page-size-auto`, `h-page-landscape`, `h-page-portrait`, `h-page-default-media`: the page and the media of a document without a size of its own are the paper of the print call. `h-media-page-size-*`: media queries see that paper also where `@page` sets another size. `h-page-a4-*`: A4 without margins, whose page area reaches past the sheet (listed), and with 1 px margins (equal). `h-root-display-none`: one empty page of that paper. `h-char-*`: characters the HTML parser lets through (form feed prints as a missing glyph, the line and paragraph separators as a space that does not collapse; carriage return and tab as a space). `h-break-after-last*`: no page after a forced break after the last box. `h-font-url-sheet`: a font URL is resolved against the sheet that declares it (`cases/sheets/`). All cases are also read through the HTML front-end, one status line each in `html-status.txt` | `BoxGenerationTests`, `CaseStatusTests` (`UnitTests.Extensions.Documents.Html`) |
| `hb-*`, `hi-*`, `hw-*` | `br`, `img` and `white-space` through the HTML front-end (page width 300 pt, Lato 12 pt): a `br` first in a block makes an empty line, last in a block none; two and three in a row; between and inside spans of other sizes; with white space around it; alone in a block (one line); with `display: none`; between block boxes; in justified text. `img` sized by the `width` and `height` attributes (`figure.png`, 7 × 10 px), one with only a width, one inside a line, and a width and a height in another ratio than the file's, block-level and in a line (`hi-stretch`: Chromium stretches the image; refused). `white-space: pre-line` (spaces collapse, each line feed starts a line), `pre`, `pre-wrap`, `nowrap` (a line wider than the page: Chromium shrinks the whole page) and tabs under `pre` (refused: tab stops are not built). One status line each in `html-status.txt` | `LineBreakAndImageTests`, `CaseStatusTests` (`UnitTests.Extensions.Documents.Html`) |
| `kb-n*`, `kb-m*`, `kb-v8-*`, `kb-v9-*`, `kb-t*`, `kb-s*` | a break inside a box or paragraph kept together against a better break before the box. Form A (page area 150 pt, 18 pt lines, `orphans` and `widows` 1, `n12` 2): "i" with a bottom margin, then a kept box (or a kept paragraph, in a padded box, in a table cell, three paragraphs, a box around a padded box) whose content fits and whose bottom padding or border does not, then "z": Chromium moves the box whole (`i | a0 a1 a2 z`); the controls (not kept `n9`, fitting `n1c`, a kept table that ends above the padding `n11`) break inside. The same where the box has bottom padding 12 pt around a kept box (`m1`) or a kept paragraph (`m2`) whose bottom margin of 30 pt passes the page end: Chromium moves the box whole (`i | a0 a1 a2 z`). Form A in a table (`kb-t*`): the padded box holds a table of three rows whose row group is kept together; the best break lies between two rows of the group, and Chromium moves the box whole (`t1`: `i | r0 r1 r2 z`); a break before the kept group's first row (`t2`: `i r0 | r1 r2 z`) and a group not kept (`t3`: `i r0 r1 | r2 z`) stay inside. Form B (page area 180 pt, `orphans` and `widows` 2): a kept box whose best break lies before a box with keep-with-next inside it; Chromium breaks before the kept box (or inside the paragraph kept with it), and keeps the inner break where the outer box is not kept (`s1`, `s8`, `s9`). Fonts from `assets/` | `KeptBoxBreakTests` (`UnitTests.Extensions.Documents.Fluent`) |
| `fr-kwn-pad-*` | keep-with-next on the last paragraph inside two boxes with bottom padding (15 pt inside, 27 pt outside) that goes to a page of its own, then a paragraph of three lines and "z" (page area 54 pt, 18 pt lines, `orphans` and `widows` 2, or 1 where the name says so): Chromium breaks before the paragraph and page 3 holds only the padding, the engine holds the keep across the padding and breaks the paragraph (listed); the same pages with the keep on the outer box, with `orphans` 1, without padding or without the keep | `ListedDifferenceTests` (`UnitTests.Extensions.Documents.Fluent`) |
| `fr-moved-para-*` | two lines, then a paragraph of five lines with `widows` 4 (or 3, the control) that moves to page 2 whole and breaks there (page area 54 pt, 18 pt lines, `orphans` 2): Chromium counts the widows on that page too and breaks where it is full (`a0 a1 a2 | a3 a4`), the engine counts only the orphans (`a0 a1 | a2 a3 a4`; listed); with `widows` 3 both print the same | `ListedDifferenceTests` (`UnitTests.Extensions.Documents.Fluent`) |
| `fr-row-later-page-*` | a full first page ("i" and a row of seven lines), then a row of seven lines with 12 pt top and bottom padding that is 0.75 pt taller than the 150 pt page area, in one column or beside a second padded cell: Chromium prints all its lines on page 2 and lets the padding overflow, the engine cuts the row before its last line (listed) | `ListedDifferenceTests` (`UnitTests.Extensions.Documents.Fluent`) |
| `fr-f4-*` … `fr-f9-*` | where tables break (page area 276 × 150 pt, 18 pt lines, 0.75 pt lines split at breaks): a row moves whole when a cell's lines fit and only its bottom padding or grid line does not (at the top of a page Chromium leaves the first page blank, the engine cuts: listed); a keep rule never reaches into a continued table; inside a kept row group the rows break between them; a kept row keeps the rows its spanning cell reaches into; a spanning cell fills the page; a box or a cell keeps the break it chose against orphans | `TableBreakReferenceTests` (`UnitTests.Extensions.Documents.Fluent`) |
| `fr-empty-span*`, `fr-lh-*` | line boxes (page width 300 pt, Lato): an inline box without a glyph on the line (an empty span, a span whose space collapses at the line end) counts for the line height; two font sizes on a line under a 15 pt line height (Chromium 1 page, the engine 2: a listed difference); the first baseline under `line-height: 1.5` at 10 pt (the engine 0.87 pt lower: listed) | `LineBoxReferenceTests` (`UnitTests.Extensions.Documents.Fluent`) |
| `ii-*` | an image in a line of text (Lato 12 pt on 18 pt lines; `cases/figure.png`, 7 × 10 px, at its own aspect ratio, and `cases/wide.png`, 16 × 4 px, written by `tools/generate-test-images.py`): its margin box on the baseline, lower and taller than the text, alone on a line, with margins, padding and a border (`ii-baseline`); a break opportunity before and after it, also between letters, beside a no-break space and before closing punctuation, in a paragraph 6 pt wide (`ii-breaks`); a hyphen before a letter after an image, after a space and after a letter (`ii-hyphen`: Chromium breaks after the hyphen in all three, where UAX #14 LB20a has no break after a space or an image; the HTML front-end's line-break rules break there too); a word joiner, a zero width joiner, a narrow no-break space and a figure space on both sides of an image (`ii-joiners`: Chromium breaks on both sides of the image, where CSS Text 3 §5.5 asks for no break beside classes GL, WJ and ZWJ other than U+00A0; the engine follows Chromium, a deliberate deviation); first and last on a line, wrapping, wider than the paragraph, horizontal margins at a line start (`ii-wrap`); justified, right and centred lines, where the image is no expansion opportunity (`ii-align`); the minimum and maximum widths of automatic table columns (`ii-table`); a tall line that moves to the next page whole (`ii-page`); heights that are not whole pixels (`ii-height`: Chromium paints an image with its edges rounded to whole pixels, and the text of a line at its line box's top rounded to a whole pixel) | `InlineImageTests` (`UnitTests.Extensions.Documents.Fluent`) |
| `lb-*` | where a line may end, in paragraphs of ordinary documents (Lato 10.5 pt on 15 pt lines, each text at two or three widths): a long address (`lb-url`), paths with slashes and with backslashes (`lb-path`), dates and reference codes with hyphens (`lb-date`), `and/or`, `he/she`, a bar and `C++` (`lb-slash-word`), amounts with pound, euro and dollar signs after a slash and before a bracket (`lb-amount`), phone numbers and a minus sign (`lb-phone`), punctuation after a space before a closing bracket, a semicolon, an exclamation mark and a middle dot (`lb-space-closer`), a dash before a no-break space and a no-break hyphen and a soft hyphen after a no-break space (`lb-hyphens`, the text layer a listed difference as in `ws-soft`), an en dash and a figure dash after a space before a word (`lb-dash-space`), the same texts in table cells with automatic layout, whose column widths follow the breaks (`lb-table`), in a justified paragraph (`lb-justify`) and in list items (`lb-list`), middle dots beside brackets, a dollar sign, an exclamation mark, a dash and a slash (`lb-middle-dot`), a dash after a space and a soft hyphen after a no-break space before `§`, `½` and `×`, and a double hyphen before an accented letter (`lb-dash-before-sign`). In each, UAX #14 alone ends lines elsewhere; the line-break rules of the HTML front-end (`LineBreakRules.Chromium`) end them where Chromium does, but for one line of `lb-dash-before-sign`: in its 30 pt paragraph Chromium starts a line with the second hyphen of `x--Ωmega` and keeps the letter with it (`x-` / `-Ωmega`), the engine breaks again (`x-` / `-` / `Ωmega`), the limit of the line-break rules (docs/architecture.md); that case is listed for this line and for the same text layer as `lb-hyphens`. Tables 1 pt wide with automatic layout whose first cell holds a double hyphen or `?-` before an accented letter, and a control with ASCII letters (`lb-line-start-width`, listed): every line is Chromium's, and the first column is narrower by the hyphen's width, the same limit's second effect; with ASCII letters the table is equal. So three `lb-*` cases are listed, the others equal | `CaseStatusTests` (`UnitTests.Extensions.Documents.Html`); the rules: `ChromiumLineBreakingTests` (`UnitTests.Extensions.Documents.Typesetting`) |
| `ws-*` | white-space modes and `nowrap` (Lato 12 pt on 18 pt lines): per value of the `white-space` shorthand (`ws-pre`, `ws-pre-wrap`, `ws-pre-line`, `ws-nowrap`, `ws-break-spaces`, `ws-normal`) several spaces between words, spaces at the start and the end, a line feed, a line feed and spaces, an empty line, a text that ends with a line feed, a paragraph of a line feed and one of spaces only; preserved spaces at a line end, left, right, centred and justified, where `pre-wrap` hangs them at a soft wrap and keeps the part that fits before a forced break or at the paragraph end, and `break-spaces` keeps them and wraps them (`ws-hang-*`, `ws-forced`, `ws-justify`); spaces at the start of a narrow paragraph (`ws-lead`); runs with different modes side by side, with the space or the hyphen at the border on either side (`ws-border`); `nowrap` wider than its paragraph (`ws-overflow`); automatic table columns (`ws-table`, `ws-intrinsic`); a soft hyphen and a zero width space in `nowrap` (`ws-soft`); an image beside preserved spaces and in `nowrap` (`ws-image`), and at a border of wrap modes (`ws-image-border`: Chromium breaks on both sides of the image in all four rows); a justified line that ends in a no-break space, which gets no share (`ws-justify-nbsp`); kerning across a border where only the mode differs (`ws-kern`); a tab (`ws-tab`, for the record: tab stops are not built); the longhands `white-space-collapse` and `text-wrap-mode` and the two-value shorthand, where Chromium 159 prints `preserve-spaces` and `discard` as `collapse` (`ws-longhands`) | `WhiteSpaceTests` (`UnitTests.Extensions.Documents.Fluent`) |
| `dl-*` | text decoration lines, all with `text-decoration-skip-ink: none` but `dl-skip` (Chromium paints a solid line as a filled rectangle, so the rectangles of the print are the lines): underline, line-through and overline at 12 pt and 24 pt in each font a case uses (`dl-lato`, `dl-lato-bold`, `dl-lato-italic`, `dl-theano`); two and three lines on one text, a colour of its own and the text colour (`dl-lines`); whose font decides, with a decorating element around text of another size, weight or style, and the paragraph as decorating box (`dl-whose`); nesting, an inner `text-decoration: none`, underline outside and line-through inside (`dl-nest`); neighbouring runs of one decorating element, one rectangle per run, touching (`dl-join`); the space between words, a collapsed space at a soft wrap, line starts and ends left, right, centred and justified, preserved spaces that hang under `pre-wrap` (`dl-space`); an image in a decorated line, which gets no line (`dl-image`); the line box keeps its height (`dl-height`); the initial `text-decoration-skip-ink: auto`, whose gaps are even-odd clip paths around the line, not separate rectangles (`dl-skip`, with its gaps in `dl-skip.ink.txt`; `SkipInkTests`); a soft wrap after "AV ", which Lato kerns with the space, with the space inside and outside the underlined element and at a width where the kerning decides the fit: Chromium shapes the end again only when the space lies in the decorated element (`dl-end`); line tops off the whole pixel (a block 10.5 px high, lines 18.4 px high), each line at 12 pt and 24 pt, where Chromium draws each line from its baseline painted at a whole pixel (`dl-fraction`, listed) | `TextDecorationTests` (`UnitTests.Extensions.Documents.Fluent`); through the HTML front-end one status line each in `html-status.txt` (`CaseStatusTests`, `TextDecorationMappingTests`) |
| `sk-*` | the gaps an underline or overline leaves around a glyph's ink, `text-decoration-skip-ink: auto` (the initial value; read back by `ink.py` into `<case>.ink.txt`), all line tops on whole pixels: descenders and letters without one, an overline over accented capitals and a line-through, at 12 pt and 24 pt, in each font (`sk-lato`, `sk-lato-bold`, `sk-lato-italic`, `sk-theano`); a decorating box of another font size than the text inside it (`sk-size`); pieces that touch, after a change of weight, style, colour or size (`sk-touch`); `none` on the text inside an element decorated with `auto` and the other way round (`sk-whose`); a justified line and hanging preserved spaces (`sk-space`); an image, a soft hyphen shown at a line end, ligatures (`sk-misc`); the bowl of "g" and the dot under "ạọụ" at nine sizes and two more faces (`sk-extreme`); two lines on one text, nested (`sk-nest`); an earlier line whose clip reaches only part of a later line's height, in both orders, a later line wholly inside it, the overline pair in Theano Didot (Lato's overlines are never cut), underline with line-through of one box, a mark below "g" (`sk-part`); and through the HTML front-end, underlines and links over descenders at 10.5 and 12 pt on lines whose top lies 0, 0.25, 0.5 and 0.75 px past a whole pixel (`dw-gap-fraction`), in a table cell with padding in points, after a margin in points and on a second page (`dw-gap-places`), inside an inline box with a top padding of 2.3 and 0.4 pt (`dw-gap-box`): Chromium draws the text from the line's rounded top and cuts the gaps at the unrounded one | `SkipInkTests` (`UnitTests.Extensions.Documents.Fluent`); through the HTML front-end one status line each in `html-status.txt`, each clipped line read as its pieces (`CaseStatusTests`) |
| `sr-*` | shaping across the borders of inline elements (Lato 12 pt on 18 pt lines): a kerning pair and a ligature split by a change of colour only, a space on either side of the border, three runs in a row (`sr-same-font`: Chromium kerns and forms the ligature across the border, and its print reads `f<span>i</span>x` as "fx"); a change of weight, style, size or family, and of line height only (`sr-font-changes`: kerned only for the line height); twenty "To" split T + o over 117 pt, left and justified (`sr-line-left`, `sr-line-justify`: a wrapped line's first "To" is not kerned, its T shaped again without the o); a zero width non-joiner inside a text, at the start and at the end of an element (`sr-zwnj`: only at the start it breaks the kerning); `counter(page)` and generated "1" next to letters (`sr-counter`: `counter(page)` prints 0 in the page body; Lato kerns none of these digit pairs) | `ShapingAcrossRunsTests` (`UnitTests.Extensions.Documents.Fluent`) |
| `f-*` | Chromium's whole-pixel font metrics (page area 276 × 180 pt, 240 px; 40 lines each, so 1/64 px per line would show): Lato and Theano Didot at 9, 10, 11 and 13 pt with `line-height: normal` (ascent, descent and line gap rounded on both sides of half a pixel), three sizes and two fonts on one line (`f-mixed`), `1.3` at 11 pt and 13 pt (`f-number`, `f-number-theano`), 13.3 pt at 10 pt (`f-length`). Normal lines: every baseline is whole pixels from the page top, as rounding each metric and flooring the half-leading predicts; numbers and lengths: Chromium's line height is in 1/64 px and its baselines are painted at whole pixels | `FontMetricRoundingTests` (`UnitTests.Extensions.Documents.Fluent`; the Theano cases and `f-mixed` with the USE_TYPO_METRICS change of the layout backlog branch) |
| `f-mixed-lato`, `f-tiny`, `f-tiny-038` | Lato 11 pt with a 13 pt word and a 9 pt bold word on every line (40 lines); fifty lines of Lato at 0.37 and 0.38 pt, then a 12 pt line: Chromium prints none of the tiny text and gives its lines no height | `FontMetricRoundingTests` |
| `f-theano-13-ab` | one line "Ab" in Theano Didot 13 pt, `line-height: normal` (page 200 × 100 pt, 10 pt margins, printed as 13 px): the line is 22 px (16.5 pt), from the OS/2 typographic metrics rounded (13 + 4 + 5 px), the baseline 2 + 13 px below the page area's top | `HalfLeadingTests` (`UnitTests.Extensions.Documents.Layout`) |
| `f-length-three`, `f-length-nine`, `f-letter-length`, `f-letter-percent`, `f-letter-number`, `f-length-15004`, `f-number-1501`, `f-length-floor` | line heights given as a length, a percentage or a number (20 pt on page areas of 60 and 180 pt; 14.4 pt, 120 % and 1.2 at 12 pt on US Letter with 36 pt margins; 15.004 pt and 1.501 at 10 pt; 14.245 pt at 11 pt): Chromium keeps them in 1/64 px, a length or a percentage rounded, a number times the font size floored | `ChromiumLineHeightTests` (`UnitTests.Extensions.Documents.Fluent`) |
| `tf-*` | footer groups (`tfoot`) through the HTML front-end (Lato 10.5 pt, collapsed borders): after the body, before it in the source, with a header group, two footer groups (the first is drawn last, the second in its place), an empty one, the invoice's shape (a 1.5 pt top border on the footer row, grey bottom borders); a table that breaks over four pages (page area 276 × 150 pt), where Chromium repeats the footer at the end of every page (`tf-pages`, listed), and the same with `break-inside: auto` on the footer, which Chromium does not repeat (`tf-pages-auto`) | `CaseStatusTests`, `HtmlListedDifferenceTests` (`UnitTests.Extensions.Documents.Html`) |
| `tp-*` | percent columns (`col` of `width: <percentage>`) under `table-layout: fixed`, collapsed borders, through the HTML front-end (page area 276 pt, 368 px; Lato 10.5 pt): percentages that sum to 100 (the timesheet's 14.29, 17.14, 57.14, 11.43), to 50 and to 130 (scaled to fill the table), 33.3 / 33.3 / 33.4; beside a column without a width (keeps its percentage, the other takes the rest) and beside a 60 pt column (Chromium widens the length column to what the percentages leave: refused); a `col` of span 2 and a `colgroup` of span 2 at 25 % (each column 25 %); a 3 pt table border (the percentages are of the width less the outer half borders); a table of width 240 pt (the same rule). Read from the grid lines in `lines.txt` | `CaseStatusTests` (`UnitTests.Extensions.Documents.Html`) |
| `tpo-*` | the order in which a table is painted (page area 276 × 180 pt, Lato 10.5 pt, `tall.png`, fixed layout, cells without padding): a table background and a row background under a repeated header and an image sliced over pages (`tpo-row`: the table's background, the row's, the grid lines, then the image, which covers the bottom line); a cell background beside an image (`tpo-beside`); boxes with a background and a 3 pt border inside cells beside a cell with a background (`tpo-nested`: in tree order, then the grid lines); a cell over two rows and one over two columns, each with a background (`tpo-span`); separated borders, each cell's background and border before the image (`tpo-separated`) | `TablePaintOrderTests` |
| `sz-*` | widths and heights of block boxes through the HTML front-end (page area 276 pt, 368 px, or 276 × 180 pt; Lato 10.5 pt; a grey background on each box): a length (`sz-width-length`), a percentage of the page area and of a parent with a width (`sz-width-percent`, `sz-width-percent-parent`), `min-width` and `max-width` against `width` both ways, the minimum over the maximum, a percentage minimum (`sz-min-max`), `box-sizing` with padding and a border (`sz-box-sizing`), `margin: 0 auto`, `margin-left: auto`, an auto right margin, both margins given, an odd width left over (`sz-margin-auto`), boxes wider than their parent, also with auto margins (`sz-width-overflow`), a box with a width over three pages (`sz-width-break`), lengths and percentages that are not a whole number of 1/64 px (`sz-width-fraction`); a height larger and smaller than the content (`sz-height`), with `box-sizing` (`sz-height-box-sizing`), over a page break (`sz-height-break`), with a rest on the next page shorter than a line (`sz-height-rest-short`), with `box-sizing: border-box` (`sz-height-box-sizing-break`), with content that passes the box's end and the page end (`sz-height-overflow-page`), with a forced break inside (`sz-height-forced`); `min-height` over a page break (`sz-min-height-break`), `max-height` below and above the content (`sz-max-height`), `min-height` against `height` and `max-height` (`sz-min-max-height`), percentage heights of a parent with a height and of one without (`sz-height-percent`). Chromium cuts a length toward zero to 1/64 px and floors a percentage and the half of the width two auto margins share; a box wider than its parent starts at its left margin (auto margins 0) and passes the parent's right edge; a height smaller than the content lets the text pass the box's end, and the next box starts at that end; a height cut by a page break goes on on the next page, as tall as what the page before did not take (also `min-height`); content that goes on after the box's height ends goes on on the next page, while what follows the box stays below the box's end; a percentage height is of the parent's height, floored to 1/64 px, and `auto` where the parent has none | `CaseStatusTests` (`UnitTests.Extensions.Documents.Html`) |
| `lk-*` | links (`a href`) through the HTML front-end (Lato 10.5 pt, 18 pt margins, targets under `https://example.com/`): a link on one line (`lk-one-line`), over two lines (`lk-two-lines`, one rectangle per line part), around a bold and a 15 pt run (`lk-larger-run`: one rectangle, as tall as the `a`'s own font), around an image (`lk-image`: one rectangle at the text and one for the image), over a page break (`lk-page-break`: one rectangle on page 1, two on page 2), `mailto:` and `tel:` (`lk-mail-tel`), in a header row that repeats on page 2 (`lk-header-row`: Chromium writes the link twice on each page; the engine once, from the first copy; listed), an `a` with `href` and no content and an `a` without `href` (`lk-empty`: no annotation). Links inside the document (`href="#…"`): to the paragraph around the link (`lk-fragment`), to a heading on the next page (`lk-later-heading`), to a paragraph and to an `a name` further down the page (`lk-same-page`), `#` and `#top` with no element of that id (`lk-top`: both lead to the top of the first page's page area), to a block inside a table cell (`lk-cell`); a name no element has (`lk-missing`: Chromium writes no link; refused). Refused, with what Chromium writes: `javascript:` (`lk-javascript`, written as given), a relative URL in a file read from disk (`lk-relative`: `file:///…/cases/other.html`, a path of the printing machine). Each link's rectangle and target in `links.txt` | `CaseStatusTests`, `LinkMappingTests`, `HtmlListedDifferenceTests` (`UnitTests.Extensions.Documents.Html`) |
| `ib-*` | inline boxes on one line through the HTML front-end (Lato 10.5 pt, 18 pt margins): a background on a span, in a tall line, on `mark`, on an 18 pt span in 9 pt text (`ib-background`: the font's content area, not the line height); horizontal and vertical padding, a tall box between two lines (`ib-padding`: it covers the line above and the line below is drawn over it); a border of one colour, on one side, of two colours (`ib-border`); margins alone, all four edges, uneven sides (`ib-margin`); boxes inside a box, two side by side, sizes inside a box (`ib-nested`); justified, centred and right-aligned lines (`ib-align`); spaces inside a box, a box at the line's start, an empty box, a box of a space, spaces at both edges (`ib-space`); `code` and `kbd` with Lato (`ib-code-kbd`); top paddings of 2.3 and 0.4 pt at 10.5 and 12 pt, a bottom padding (`ib-fraction`: the box's edges on whole pixels, the text drawn from its rounded top); kerning across an edge with padding, an edge with only a background, and a left border (`ib-kerning`); refused at layout, at the element: a box broken at a soft hyphen (`ib-break-hyphen`: Chromium paints the hyphen on the box's background); justified lines that a box goes on from, with padding at its start only, its end only and none (`ib-justify-padding`), two boxes (`ib-justify-two`), the box's part at a line's start, a whole line and its end (`ib-justify-place`): Chromium widens these lines by their room, to 102 pt within 0.008 pt, as the engine does; a box over two lines of a justified paragraph and one that ends on a justified line (`ib-break-justify`: the second box ends 1/64 px past the page area, so Chromium shrinks the page by 112/112.015625 and justifies its lines to 113 px, each space 0.25 pt wider; listed); boxes and links: a box inside a link, with padding and a border, at the link's start in a colour of its own (`ib-link-span-inside`: the link's underline under the text only, not under padding or border, in the link's colour; Chromium writes three rectangles on such a line, the engine one: listed), a link inside a box (`ib-link-inside-span`), links with a box of their own as buttons, underlined, framed (`ib-link-button`: the link's rectangle is its border box, from the page area's top where the box reaches above it), over two lines and a box inside such a link (`ib-link-button-break`), in a table cell and a link around a box only (`ib-link-cell`), `:visited`, `:hover`, `:focus`, `:active` and `:focus-visible` styles that do not print (`ib-link-states`); images inside a box, taller than the text and with padding and a border (`ib-image-span`: the background is the font's content area, not the image's height), at the box's end, alone in it, in its middle (`ib-image-edges`). Links in `links.txt` | `CaseStatusTests`, `InlineBoxMappingTests` (`UnitTests.Extensions.Documents.Html`), `InlineBoxTests` (`UnitTests.Extensions.Documents.Layout`) |
| `iblk-*` | `display: inline-block` through the HTML front-end (Lato 10.5 pt, `@page` margin 12 pt): one line of text inside a box with padding, a border and a background, at 16 and 7 pt, with a line height, bold (`iblk-badge`: its last line's baseline on the line's, its margin box above and below the baseline); text that wraps inside at a given width, centred and right-aligned inside, shrunk to the line, wider than the line, moved to the next line (`iblk-wrap`); `width`, `min-width`, `max-width`, `height` larger and smaller than the text, `box-sizing` (`iblk-sizes`); margins on all sides and on one (`iblk-margin`); boxes with and without spaces between them (`iblk-row`); empty boxes as swatches (`iblk-swatch`: the bottom margin edge on the baseline); a list, an image, a nested box, a styled span, a link and generated text inside one (`iblk-inside`: the list's last item gives the baseline, its bullets on whole pixels); a box whose line moves to the next page (`iblk-page`); in a table cell, a list item, under `text-transform`, `letter-spacing` and the initial family (`iblk-context`); refused: `vertical-align` top, middle and bottom, a negative margin, `font-size: 0` on the parent, a table inside one (Chromium: the box's bottom edge on the baseline) and one taller than a page (Chromium slices it over two pages) (`iblk-align`; the negative margin is a case of its own, `iblk-align-margin`). Chromium paints each box's rectangle on whole pixels of the page, as it paints a block box | `CaseStatusTests`, `InlineBlockMappingTests` (`UnitTests.Extensions.Documents.Html`), `InlineBlockLayoutTests` (`UnitTests.Extensions.Documents.Layout`) |
| `iblk-align-baseline`, `iblk-align-middle`, `iblk-align-bottom`, `iblk-align-zero`, `iblk-align-table`, `iblk-align-tall` | the parts of `iblk-align` other than its refused one (`vertical-align: top`), one case each, so a refusal of one part no longer hides the others: an inline-block of two lines aligned `baseline` (equal), `middle` and `bottom`; inline-blocks under a parent of font size 0; a table inside an inline-block; an inline-block taller than a page. The last five refused, each for its own subject (`vertical-align`, `font-size: 0pt`, an inline box of `display: table`, an inline box 637.5 pt high) | one status line each in `measured/<case>.status.txt` (`CaseStatusTests`) |
| `br-*` | `border-radius` on block boxes through the HTML front-end (Lato 10.5 pt, `@page` margin 12 pt): backgrounds at radii of 3, 6, 8 and 20 px; radii past a side (40 px on a box 44 px high, a pill of 999 px, 30 px on a box 62 px wide); 50% on a square and a rectangle and 30%; four, three and two values and two longhands; solid borders of 1 and 3 px with a radius larger than, equal to and smaller than the width, each without and with a background (Chromium strokes the first two and fills a ring for the third); a rounded box inside a table cell and inside a list item beside a square one; text that reaches into a corner of 30 and 24 px; a rounded background over a page break | `BorderRadiusMappingTests`, `HtmlListedDifferenceTests` (`UnitTests.Extensions.Documents.Html`), `RoundedBoxTests` (`UnitTests.Extensions.Documents.Layout`); all equal but `br-boxes-inside`, listed: Chromium paints the list bullet after the rounded box in its item |
| `bri-*` | `border-radius` on inline boxes, inline-blocks, table cells, tables and list items (Lato 10.5 pt, `@page` margin 12 pt): pills of 999 px and badges of 3 px and 2.5 pt on inline boxes with and without rings of 1 and 2 px, on lines that start between pixels; inline boxes with a background broken over two and three lines, and one with a border (refused); the badges of an invoice, minutes and a product sheet as inline-blocks (padding of 1 mm and 2 mm, a 2 px ring), and inline-blocks between pixels; cells and a table in the separate border model; a table and cells in the collapsed model; rounded list items | `BorderRadiusMappingTests`, `HtmlListedDifferenceTests` (`UnitTests.Extensions.Documents.Html`), `RoundedBoxTests` (`UnitTests.Extensions.Documents.Layout`); all equal but `bri-broken-ring`, refused, and `bri-list`, listed: Chromium paints the bullets after every rounded item |
| `li-padding` | outside bullets and numbers of list items with left padding (3, 6, 7.3, 10 px), a left border (2, 5 px) and a left margin: the label keeps its place from the item's border box | equal |
| `bd-*` | `border-style: dashed` on block boxes: all four sides at 1, 2, 3 and 4 px; lone top sides of 0 to 233 px at each width; a dashed side beside solid ones, one alone, two in a corner, dashes over a background; widths of 1.5 and 2.6 px and boxes between pixels; a dashed box over a page break | `DashedBorderMappingTests`, `HtmlListedDifferenceTests` (`UnitTests.Extensions.Documents.Html`), `DashedBorderTests` (`UnitTests.Extensions.Documents.Layout`, every measured side's count); all equal but `bd-lengths-thick`, listed: one dash's edge lies on a sample of the comparison |
| `mf4-line-*` | 3 pt lines (4 px, not snapped), Lato 12 pt, no padding; the page area ends at the centre of row 8's bottom line plus 0, 0.75, 1.5 or 2.25 pt | `TableBreakLineTests.A_row_that_fits_down_to_its_bottom_line_s_centre_stays_and_the_line_is_split_like_Chromium` |
| `ta-*` | text at font sizes that are not a whole number of CSS pixels (Lato, one line per size, `white-space: nowrap`, page 612 × 432 pt): seven sizes in points (`ta-sizes`), sizes given in pixels (`ta-px`), right-aligned (`ta-right`), `letter-spacing: 0` (`ta-kerning`) and `font-kerning: none` (`ta-kerning-none`), the kerning of 30 "AV" pairs (`ta-kerning-scale`; without kerning, `ta-kerning-scale-none`), combining marks (`ta-marks`), 30 inline elements per line: left-aligned, right-aligned and in a block that fits only the unrounded widths (`ta-items`, `ta-items-right`, `ta-items-fit`). Chromium shapes at the font size floored to 1/100 px and advances at that size truncated to 1/64 px ("Where Chromium is not exact") | `ShapingSizeTests`, `TextItemWidthTests` (`UnitTests.Extensions.Documents.Typesetting`), `TextAdvanceTests`; one status line each in `html-status.txt` (`CaseStatusTests`) |
| `te-*` | the table's outer border where the lines along one edge differ (Lato 10.5 pt, two fixed columns in 200 pt, 1.5 pt lines, one 6 pt border in red): a wider left or right border in the first or in a later row (`te-left-first`, `te-left-later`, `te-right-first`, `te-right-later`, which also has a wider line between two columns), a wider top border over one cell of the first row (`te-top`), a wider bottom border under one cell of the last row (`te-bottom`), a 3 pt and a 0.75 pt border on the table itself (`te-table-border`), a wider left border on the second page (`te-break`). Chromium centres every row's outer line half of the widest line at that edge inside the table, on every page, and insets each cell by half of its own line; the wider line is painted inside the table's border box | `CollapsedCellInsetTests`; one status line each in `html-status.txt` (`CaseStatusTests`) |
| `gc-*` | text generated by `::before` and `::after` (Lato 10.5 pt, `@page` 300 × 300 pt, margin 12 pt unless the case says otherwise): a string before a paragraph's text (`gc-string-block`), after an inline span's, in its own colour (`gc-string-inline`), bold and upright over an italic green span (`gc-string-style`), before a heading's (`gc-string-heading`); around the first and last child elements (`gc-string-children`); white space across the join: a string before text that starts with spaces, a string of spaces at the line start, a line feed with `white-space: pre-line` on the pseudo-element (`gc-string-space`); no break at the join in a paragraph 60 pt wide (`gc-string-nobreak`, "Unbrokenword" overflows); a kerning pair across the join (`gc-string-kern`); `attr()` of a data attribute, of `title`, and of a missing attribute (`gc-attr`); after the marker of an `ol` item (`gc-list-item`); in a table cell (`gc-cell`); and what draws nothing: the universal `box-sizing` reset, `img::before` and `br::after` with content, `content: none` and `normal`, a block pseudo-element with padding and background but no content (`gc-nothing`); counters: the numbered headings of a report on two levels (`gc-counter-headings`), reset, increment and set on one element, three counters and a name written twice in one declaration, the defaults, `counter-increment: none` (`gc-counter-order`), counters made without a reset by an increment, by a read and on a pseudo-element (`gc-counter-implicit`), which siblings see a counter: a reset in a later sibling's subtree, resets on siblings, a sibling of the element that made it (`gc-counter-scope`), `counters()` over nested lists with a style and in `::after` after a nested list (`gc-counters-nested`), `display: none` on an element, a subtree and a pseudo-element, an increment on the pseudo-element itself (`gc-counter-hidden`), `counter-set` (`gc-counter-set`), the counter styles for −1, 0, 1, 2 and at the ends of their ranges (`gc-counter-styles`), `counter(list-item)` and `counters(list-item)` (`gc-counter-list-item`), and an increment past 32 bits, which Chromium stops at 2147483647 (`gc-counter-bound`, refused). |
| `li-*` | lists (Lato 10.5 pt, `@page` margin 12 pt unless the case says otherwise): `ul` levels with disc, circle and square (`li-ul-levels`); an `ol` of twelve items (`li-ol-12`); `start`, `value`, `reversed`, `type` (`li-ol-attrs`); counter styles and their ranges, decimal, lower-alpha and upper-roman to 4000 and 0, and the two of them whose marker is wider than the space left of the item, so that it starts left of the sheet (`li-types-wide`), decimal-leading-zero, upper-alpha, upper-latin, lower-latin, lower-roman to 3999 and past it (`li-counter-styles`); the marker on a first line with a larger span, an image, a paragraph, a taller line, an empty item and a block image (`li-first-line`); an item over a page break (`li-page-break`); the marker's font, size, weight and colour, and text alignment (`li-font`); circle, square and disc at 7.5, 10.5 and 16 pt in Lato, and circle and square in Theano Didot (`li-symbol-sizes`); nested `ol`, a `ul` in an `ol` and an `ol` in a `ul` (`li-ol-nested`); `list-style-type: none` on a list and on one item (`li-none`); markers left of the page area, where Chromium leaves them out, and one across its edge, cut by the body's clip (`li-marker-clip`); the same on a page without margins, left of the sheet and across its edge (`li-marker-sheet`); an `li` outside a list (`li-bare`) and `display: list-item` on a `div` and a `p` (`li-div-list-item`); `list-style-position: inside` (`li-inside`); lists that start between pixels: after a collapsed and a separated table with cell padding in points (`li-after-table`), after a paragraph with a line height in points, a box with a border and padding in points and an image (`li-after-block`), with the content edge between pixels, in a table cell, and items with a line height in points (`li-after-edge`), on a second page (`li-after-page`). Chromium draws disc and circle as paths (`path` lines), the square as a filled rectangle, and a number as text in the item's font. One status line each in `html-status.txt`: equal but `li-inside` (refused by `list-style-position`), `li-marker-sheet` and `li-types-wide` (refused: a label left of the sheet) (`li-page-break`: its sheet is 201 pt high, 837.5 units of 1/300 inch, which Chromium prints as 837: the units are computed in single precision, `PageRules.Printed`) | `CaseStatusTests` (`UnitTests.Extensions.Documents.Html`) |
| `tpa-*` | widths as percentages in the automatic table layout, in both border models (separated: class `s`, spacing 3 pt, table border and padding 1.5 pt) and some in the fixed layout (class `f`), Lato 10.5 pt, cells of 0.75 pt in blue, page area 276 pt: a table of 80% and 50% (`tpa-table`); a cell or `col` percentage in a table of width auto (`tpa-auto`), of 100% (`tpa-full`) and of 200 pt (`tpa-length`); percentages that sum over 100 and a percent column whose word needs more (`tpa-sum`); a percent column beside a length column and beside a column without a width (`tpa-beside`); a width on a `colgroup` of span 2 (`tpa-colgroup`), and on one with `col` elements (`tpa-colgroup-cols`, refused); percentages that are not a whole number of 1/64 px (`tpa-fraction`) | `TablePercentTests`; one status line each in `html-status.txt` (`CaseStatusTests`) |
| `tc-*` | table captions in both border models (separated: class `s`, spacing 3 pt, table border and padding 1.5 pt; class `b`: `caption-side: bottom`), Lato 10.5 pt, cells of 0.75 pt in blue: a caption above and below (`tc-side`); a caption longer than the table, which wraps, and one word longer than it, which widens a table of width auto, of 100 pt and of 40% (`tc-wrap`); a caption's margins, padding, border, background and text alignment, in a table with a margin (`tc-box`); tables of width auto, 100% and 200 pt (`tc-width`); two caption elements, which Chromium draws both (`tc-two`); a caption that fits at the end of a page while the first row does not, and one below the last row (`tc-break-first`, page 300 × 200 pt); a table with a header row that breaks, the caption above (`tc-break-rows`) or below (`tc-break-bottom`): not repeated | `TableCaptionTests`; one status line each in `html-status.txt` (`CaseStatusTests`) |
| `tc-two-separated`, `tc-break-first-separated`, `tc-break-first-bottom` | the later parts of `tc-two` and `tc-break-first`, one case each: two captions in the separated model (refused: the second caption); a caption that fits at the page end above a first row that does not, separated, with the paragraph before it 148.75 pt down so the table stands where it stood in `tc-break-first` (Chromium carries the caption to the next page with the table; refused: a table break); a caption below a table whose one row fits at the page end and the caption does not (equal) | one status line each in `measured/<case>.status.txt` (`CaseStatusTests`) |
| `ts-*` | tables with separated borders (`border-collapse: separate`), on one page and over pages (Lato 10.5 pt, cells of 0.75 pt in blue, table borders in red): the user agent's defaults alone, 2 px spacing and 1 px cell padding (`ts-plain`); the table's own border (`ts-table-border`) and padding (`ts-table-padding`); width 100% (`ts-width-100`); `border-spacing` with one value (`ts-spacing-one`) and with two (`ts-spacing-two`); a cell over two columns wider than both, and one over two rows (`ts-span`); the table's background under its border, padding and spacing, a cell's own background, a cell without a border and one with a 6 pt border (`ts-paint`). Chromium puts one spacing between the cells and between the outer cells and the table's padding edge, and a spanning cell covers the spacing it spans. Over pages (`ts-break-*`, a page of 300 by 160 pt, spacing 6 pt, table padding and border 3 pt, a yellow table background): a break between rows (`ts-break-rows`), inside a row with a cell of ten lines beside one that ended (`ts-break-cut`), the same with the cells at the user agent's middle (`ts-break-cut-middle`) and with one of them at the bottom (`ts-break-cut-bottom`), below a repeated header row (`ts-break-header`), a row of four lines that does not fit the rest of the page (`ts-break-move`), a last row that fits the page but not with the spacing, padding and border below it (`ts-break-end`, a page of 152 pt), a cell over three rows across the break (`ts-break-span`), a table whose first row does not fit below eight lines of text (`ts-break-first-row`), an image of 204 pt in a cell (`ts-break-image`) | `TableSeparatedTests`; one status line each in `html-status.txt` (`CaseStatusTests`) |
| `twd-*` | widths of tables and cells as lengths, in both border models (separated: class `s`, spacing 3 pt, table border and padding 1.5 pt) and both table layouts (fixed: class `f`), Lato 10.5 pt, cells of 0.75 pt in blue: a table width wider than its content needs (`twd-table-wide`, 200 pt) and narrower (`twd-table-narrow`, 40 pt); a cell width in the first row and in a later row (`twd-cell-row`); two cells of one column with different widths (`twd-cell-two`); a cell width beside a `col` width (`twd-cell-col`); a width on a cell over two columns (`twd-cell-span`); a table width with cell widths that add up to more and to less (`twd-sum`); lengths that are not a whole number of 1/64 px (`twd-fraction`) | `TableLengthTests`; one status line each in `html-status.txt` (`CaseStatusTests`) |
| `twd-cell-span-auto`, `twd-cell-span-fixed`, `twd-cell-span-second` | the parts of `twd-cell-span`, one case each: a width of 150 pt on a cell over two columns in the first row of an automatic collapsed table (equal), in the first row of a fixed table (refused: the width; it repeats the refusal of `twd-cell-span`, whose refused part it is) and in the second row of an automatic table (equal) | one status line each in `measured/<case>.status.txt` (`CaseStatusTests`) |
| `wg-*` | where the readers of the print join two words with no white space between them into one (Lato 10.5 pt, a word in each of two cells side by side, no padding but the second cell's left padding): collapsed borders, the gap the 0.75 pt grid line plus a left padding of 0 to 3 pt (`wg-cell-gap`); separated borders without cell borders, the gap a spacing of 0.75, 1.5 or 2.25 pt plus a left padding of 0 to 0.5625 pt (`wg-spacing-gap`) | `ReadBackAgreementTests`; one status line each in `html-status.txt` (`CaseStatusTests`) |
| `tg-*` | heights in tables, both border models (separated: class `s`, spacing 3 pt, table border and padding 1.5 pt), Lato 10.5 pt, cells of 0.75 pt in blue, padding 2 pt: a row's height, more and less than its content, with cells aligned middle and bottom (`tg-row`); a cell's height, of its content box and under `box-sizing: border-box`, beside a row's (`tg-cell`); `min-height` and `max-height` on rows and cells, which Chromium does not draw (`tg-min`); a table's height over rows with and without a height, a header row and rows of one to three lines (`tg-table`), and less than its rows (`tg-table-small`); percentages, printed as `auto` (`tg-percent`); heights that are not whole sixty-fourths of a pixel (`tg-fraction`); a tall row at a page break and one taller than the page (`tg-break`, page 300 × 200 pt) | one status line each in `html-status.txt` (`CaseStatusTests`) |
| `tg-min-cell`, `tg-min-max-row`, `tg-min-max-cell`, `tg-percent-cell`, `tg-percent-table` | the later parts of `tg-min` and `tg-percent`, one case each: a cell of `min-height: 40pt`, a row and a cell of `max-height: 6pt`, a cell and a table of `height: 50%` with no container of a fixed height. All five refused, each for its own property | one status line each in `measured/<case>.status.txt` (`CaseStatusTests`) |
| `tj-*` | the corners where the grid lines of a collapsed table meet (Lato 10.5 pt, fixed columns in 200 pt, solid lines of 0.75 to 4.5 pt in several colours): each side of every cell in its own colour (`tj-same-cell`); equal lines of different cells at a corner, the cell above right against the one below left and the left against the right (`tj-order`); a table's line against a cell's of the same width (`tj-cell-table`); a wider line at each of the four outer corners (`tj-outer`); four lines of four widths at two inner corners (`tj-four`); wide left lines in later rows and the right edge (`tj-right-edge`); wider outer side lines where a wider line elsewhere sets the top and bottom border (`tj-top-edge`); the half lines at a page break, 3 pt and 1.5 pt, with coloured lines below them (`tj-break`). Chromium gives each corner to the edge that wins there (wider, then cell over row over row group over table, then the earlier box in the table) and to every edge of that box as wide as it; the others stop at the corner. At a page break the vertical lines end and start at the line's centre | `CollapsedJointTests`; one status line each in `html-status.txt` (`CaseStatusTests`) |
| `bs-*`, `hr-*` | `border-style: inset` and `outset` on block boxes, and the horizontal rule (Lato 10.5 pt, border widths in whole pixels): 1, 2, 3 and 6 px in the default colour, and 3 px under `color: gray` (`bs-widths`); 3 px in 14 given colours (`bs-colours`) and in 19 colours near the edges of the colour bands below (`bs-colour-bands`); corners of equal and unequal widths and beside a solid side (`bs-corners`); some sides only (`bs-sides`); twelve lines over two pages (`bs-break`); solid sides beside inset and outset sides, a solid bottom, a solid left, a solid top and bottom of two colours and a solid top narrower than its neighbours (`bs-solid-order`); solid borders of four colours at 1, 3 and 8 px and on a box whose edges are off the whole pixel (`bs-solid-colours`), of four colours and unequal widths (`bs-solid-widths`), of one colour and unequal widths (`bs-solid-one-colour`), two sides of one colour beside two of another, and a side of width 0 or of style `none` beside sides of other colours (`bs-solid-pairs`), of four colours around twelve lines over two pages (`bs-solid-break`); `hr` by default (`hr-default`), with `color`, `noshade`, `size` and `border: 0; border-top: 1px solid` (`hr-attrs`), with a width, `align` and a height (`hr-sizes`). Inset paints the top and left side dark and the bottom and right side light, outset the other way round. A border colour of `currentcolor` (the initial value) is taken as #eeeeee whatever `color` is. With v the largest channel of the colour (0 to 1), dark(c) scales each channel by max(0, (v − 0.33) / v) and light(c) by min(1, v + 0.33) / v (light of black is #545454), each truncated to a byte; by the colour's relative luminance Y: up to Y(#202020) ≈ 0.01444 the pair is light(c) and light(light(c)), from Y(#ececec) ≈ 0.8388 it is dark(c) and c, between them dark(c) and light(c) (34 colours, none off; colours of equal largest channel fall in different bands, so Y decides). Chromium fills each side as a path of its own, in the order top, bottom, right, left; a side that meets a side of another colour is cut on the line from the outer to the inner corner (45 degrees where the widths are equal, also at 1 px), a polygon that `print.txt` holds as a `path` line (the area it paints, so the cut shows) and `lines.txt` leaves out; a side between sides of its own colour, or beside a side of width 0, is a filled rectangle (`bs-sides`); a solid side beside inset sides is painted after them (`bs-corners`); the border box is painted on whole pixels (`bs-colours`). Solid sides of more than one colour are painted by the same rule (top, bottom, right, left, cut at a corner where a side painted before it has another colour, the border box on whole pixels: `bs-solid-colours`, `bs-solid-widths`, `bs-solid-pairs`, `bs-solid-break`), and solid sides come after inset and outset sides, each group in that order (`bs-solid-order`). A solid border of one colour whose widths differ is filled as one shape, the border box with the padding box cut out of it: `print.txt` holds it as one `path` line over the border box, with no pixel painted inside the padding box (`bs-solid-one-colour`) | `CutBorderTests`, `BorderShadesTests` (`UnitTests.Extensions.Documents.Layout`); one status line each in `html-status.txt` (`CaseStatusTests`) |
| `va-*` | `vertical-align` on inline text and the `sup` and `sub` elements. Super raises the baseline by the parent's font size in whole 1/64 px (rounded) divided by 3 and cut to 1/64 px, plus 1 px; sub lowers it by that size divided by 5, cut, plus 1 px: `va-shift` (10.5 and 11 pt, 18pt and normal line heights: 4.242 and 4.418 pt up, 2.848 and 2.941 pt down), `va-sizes` (8, 14 and 16 pt; 14 pt sub, 3.551 pt, tells this from the size divided by 5 plus 1 px, cut afterwards); the line box reaches from the highest to the lowest of its boxes, each shifted with its text. `va-elements`: `sup` and `sub` at `smaller` (the parent's size divided by 1.2: 8.745 pt at 10.5 pt, 9.165 pt at 11 pt, as the PDF writes the size), shifted by the parent's size. `va-length`: a length and an em cut toward zero to 1/64 px (2.35pt and −2.35pt move 2.344 pt), a percentage of the element's own line height (30% of 18pt, of normal 17 px, of a span's own 30pt), `baseline`. `va-decorated`: an underline or line-through of the shifted element on its shifted text, a coloured sup, a link in a sup, a raised span at a line's start and across a wrap; under 18pt lines a sup keeps the inherited line height (not the HTML Standard's `line-height: normal`). `va-nested` (refused, kept as measured): a sup in a sup and shifted spans inside a 16 pt and an 8 pt span, where Chromium paints the outer element's text at a whole pixel from the line's top (`small` 0.41 pt above the words beside it), and a paragraph's underline across a sup and a sub, drawn on the paragraph's baseline. `va-box`: a background, padding and a border on a `sup` and on a raised span move with the shifted text (the `sup` '2' on the baseline 21 pt, 4.242 pt above the line's, painted 12 to 22.5 pt: its font's ascent and descent at whole pixels around its own baseline), each edge on a whole pixel of the page, also with a padding of 1.3 pt. `va-link`: Chromium's rectangle of a link inside a `sup` lies around the raised text, 54.75 to 60 pt by 12 to 22.5 pt for the footnote mark '1' at 55.043 to 60.115 pt (each edge at a whole pixel; the engine's area is the exact 55.043 to 60.115 by 12 to 22.5), and its destination is the footnote's paragraph; a link around text without a raised element keeps its rectangle on the line. `va-sub`: a background on a `sub`, a link inside a `sub`, a link lowered itself (`vertical-align: sub`), and a span lowered 3pt with 0.6pt padding, whose text Chromium draws from its box's top at a whole pixel, 2.848 pt below the line's baseline (a space before it: PyMuPDF reads text of one face, size and colour without a space between as one span, on the first character's baseline) | `CaseStatusTests` (`UnitTests.Extensions.Documents.Html`) |
| `fn-*` | `font-variant-numeric` and `font-feature-settings` through the HTML front-end (Lato 10.5 pt and 11 pt): every figure value, `ordinal` and settings on and off on the same digits (`fn-numeric`: Lato's default figures are tabular and lining, so `tabular-nums` and `lining-nums` print as the default; `proportional-nums` and `oldstyle-nums` change the widths, `ordinal` changes every letter, `"tnum" on, "onum"` prints oldstyle figures); amounts in right-aligned cells with the default, proportional and tabular figures (`fn-table`). Measured once and left out of the case, as refused: `diagonal-fractions` (Lato's `frac` is a contextual substitution: "1/2" 8.484 pt wide at 10.5 pt instead of 16.926) and `slashed-zero` (no change: Lato has no `zero`) | `SpacingMappingTests`, `CaseStatusTests` (`UnitTests.Extensions.Documents.Html`) |
| `ls-*` | `letter-spacing` and `word-spacing` through the HTML front-end (Lato 10.5 pt and 11 pt, 18 pt lines): 1px after each letter with kerning (AV, To) and ligatures (fi, ffi), the word after an element whose last letter is spaced (`ls-letters`: kerning stays, no ligature is formed, the spacing follows every character, spaces too); −0.5pt, 0.1em, 0.3pt (0.4 px) and 0.37pt after 46 characters (`ls-values`: nothing is rounded per character); right-aligned, centred and justified lines that wrap in 90 pt (`ls-align`: the spacing after a line's last letter stays and counts); word-spacing on spaces, a no-break space, collapsed spaces, an em space, negative, in em, 0.3pt, in a justified paragraph and with letter-spacing (`ls-word-spacing`: the no-break space gets it, the em space does not). At 3px a reader of the PDF reads letter-spaced words as single letters (PyMuPDF where the gap after a glyph passes 0.15 of the font size, pdftotext at its own gap), so the cases keep to 1px | `SpacingMappingTests`, `CaseStatusTests` (`UnitTests.Extensions.Documents.Html`) |
| `mx-*` | features measured together, one small case each (Lato 10.5 pt, 12 pt margins): an inline box and a link in a list item, in a table cell with a height and in a caption (`mx-list-cell`); text-transform and letter-spacing on generated text, capitalize on a paragraph with a `::before` (`mx-gen-spacing`); generated text in a family of its own (`mx-gen-family`, with its twin in a generic family mapped to it: `GenericFamilyTests`); a link around generated text (`mx-gen-link`: Chromium writes two link rectangles per link, one around the generated text and one around the element's own, 33.75 to 52.5 and 52.5 to 74.25 pt; the engine one, their union; listed); generated text inside a span with a box (`mx-link-gen`: Chromium draws the `::before` text 'from' on the line's baseline, 78.75 pt, and the element's 'inside' 0.246 pt below it, moved with the box's 1pt padding; refused at the `content` declaration); letter-spacing across the edges of an inline box (`mx-spacing-box`); a `sup` and a `sub` in a table cell a page break cuts (`mx-shift-cut`); captions over tables with percent columns (`mx-caption-percent`); rows with heights and row backgrounds over a page break, separated borders (`mx-height-separated`); generated text in a caption at the top and at the bottom (`mx-gen-caption`); a `::before` and an `::after` of `display: block` with a width, a height, a percent width and a minimum height (`mx-gen-block-size`); an inline box and a link in a table cell a page break cuts, one of each on both pages and a link over the break (`mx-box-link-cut`); generated text, a string and a counter, in a table with row and cell heights (`mx-gen-heights`); generated text with a character Lato has no glyph for beside another in the element's own text (`mx-gen-missing`: Chromium takes both from fonts of the system; refused, each at its own place, `MissingGlyphTests`); a block `::before` and `::after` in a table cell and in a list item (`mx-gen-block-hosts`: refused at the `display` declaration, a block pseudo-element is drawn on a block element only) | `CaseStatusTests`, `HtmlListedDifferenceTests`, `GenericFamilyTests` (`UnitTests.Extensions.Documents.Html`) |
| `mx-link-gen-after`, `mx-link-gen-lang`, `mx-link-gen-box` | the later lines of `mx-link-gen`, one case each: a link with an `::after` (listed: `A_link_around_generated_text_has_one_area_where_Chromium_writes_one_for_the_generated_text_and_one_for_the_rest`, 2 areas written by Chromium, 1 by the engine; it repeats the difference of `mx-gen-link`); a span with a language and a `::before` (equal; it repeats what `mx-gen-link` shows of generated text in a link); a span with a background and a `::before` (refused: the `content` value; it repeats the refusal of `mx-link-gen`, whose refused part it is) | `CaseStatusTests`, `HtmlListedDifferenceTests` (`UnitTests.Extensions.Documents.Html`) |
| `tt-*` | `text-transform` through the HTML front-end (Lato 10.5 pt and 11 pt, 18 pt lines): the four values on plain text, kerned capitals (`tt-values`; the print's text is the mapped text); capitalize after brackets, slashes, digits, apostrophes, hyphens, dashes, full stops, colons, commas, underscores, quotes and a no-break space (`tt-capitalize`: a letter after a letter, a digit, an underscore or an apostrophe after a letter goes on the word, `e.g.` prints `E.G.`); across inline elements, at a `br` and at a soft wrap (`tt-inline`: `wo<span>rd</span>` prints `Wo` `rd`); letters whose mapping is longer or follows a language (`tt-special`: ß prints SS and in capitalize Ss, ﬁ FI and Fi, ŉ ʼN, ǆ Ǆ and ǅ, i İ under `lang=tr` and in capitalize, Greek drops its accents under `lang=el`, a capital sigma lowercases to ς at a word end, Dutch ij capitalizes to IJ; refused at Straße). A lowercase İ outside Turkish printed i and a combining dot that PyMuPDF reads on a baseline of its own, so that line is not kept in the case. `tt-groups`: capitalize across the edge of a link, a span with a language, a span with a background, padding, a border or a margin, and a `sup`, each starting and ending inside a word, prints the letter after the edge as the rest of the word (`wo<a href>rd</a>` prints `Word`; an edge that takes room starts no word either: `Wo` `rd`); generated text is the text before the element's own (`::before` "xy" before "ab" prints `Xyab`), and a transform on the generated text alone maps it alone (`PREgh`); uppercase and lowercase across the same edges (a capital sigma alone in a span lowercases to σ, as Chromium maps each text on its own). A text in a span with a language is shaped apart from the text before it: no kerning pair across that edge (the space before `<span lang="nl">wo` keeps its whole advance). Open: the underline of a link around generated text, on a line whose top lies 0.258 pt off a whole pixel (below the 'sup' paragraph), skips the ink of 'y' at 91.170 to 94.311 pt in Chromium and 0.118 pt further left in the engine | `TextTransformMappingTests`, `CaseStatusTests` (`UnitTests.Extensions.Documents.Html`) |

What the `mf4-line-*` cases show, read from `words.txt` and `lines.txt`: in all four, rows 1–8 are
on page 1; the last line on page 1 is 1.5 pt high (the upper half of the 3 pt line); the first line on page 2 is 1.5
pt high (its lower half); and row 9's text on page 2 is 1.5 pt higher than row 1's on page 1. Chromium's rows are 17.25
pt apart where the engine's are 17.4 pt (Chromium snaps the 14.4 pt line height to whole pixels), so the test applies
the same rule at the engine's own row pitch rather than copying Chromium's numbers.
