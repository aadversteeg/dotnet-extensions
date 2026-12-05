# ReportViewer reference cases

The RDL front-end must print what Microsoft's ReportViewer prints from the same report definition and the same data.
This folder holds everything needed to measure that from a clone: the cases (`.rdlc` in schema 2008/01 with their
data), the program that prints them with ReportViewer, the script that reads the prints back, and the text it produced
the last time (`measured/`).

Nothing here is part of the engine or its build: the program is in no solution file, the repository build and CI do not
build it, and the tests will pin the measured numbers without running ReportViewer. The folder holds a package
reference to ReportViewer, never a Microsoft binary.

## Run it

Windows only, with the .NET SDK (10 or later, with the .NET Framework 4.8 targeting pack), Python 3 with PyMuPDF and
fontTools. Once per user, install the family's Lato fonts for the current user (no administrator rights needed; see
"Fonts" for why):

```
pwsh -NoProfile -File install-fonts.ps1
```

Then:

```
pwsh -NoProfile -File measure.ps1                       # every case
pwsh -NoProfile -File measure.ps1 t1-width-10 t2-breaks # named cases
pwsh -NoProfile -File measure.ps1 -Feed objects -Suffix .objects data-null-decimal
```

`measure.ps1` builds `rig/` (restoring the pinned packages), prints each `cases/<case>.json` to `out/<case>.pdf`
(rendering warnings in `out/<case>.log` and `out/<case>.warnings.txt`; an error fails the case), and runs `readback.py`
over the prints, which writes `measured/<case>.*.txt`; it copies the warnings and the messages of a refusal to
`measured/` too. `out/` is ignored by git. `-Feed objects` feeds the rows as objects instead of `DataTable`s
(see "Data"); `-Suffix` keeps those prints apart. `-PrintOnly` skips the read-back.

`install-fonts.ps1 -Uninstall` removes the fonts again.

Pinned versions:

| What | Version |
|---|---|
| `Microsoft.ReportingServices.ReportViewerControl.WinForms` | 150.1652.0 (prints as "Microsoft Reporting Services PDF Rendering Extension 15.0.0.0") |
| `Microsoft.SqlServer.Types` (its dependency) | 14.0.314.76 |
| .NET Framework of the program | 4.8 |
| PyMuPDF / fontTools used for `measured/` | 2.1 / 4.68.0 |

## The program (`rig/`)

For each case, `ReportViewerReference.exe` reads `cases/<case>.json`, loads the definition it names into a
`LocalReport`, loads every subreport definition of the case (`LoadSubreportDefinition`) and gives every subreport
instance its datasets from one `SubreportProcessing` handler, sets the thread's culture and UI culture and the report
parameters, and writes `Render("PDF")` without device information.

The case file (`<case>.json`, UTF-8, beside the definitions it names):

```json
{
  "report": "letter.rdlc",
  "culture": "en-US",
  "parameters": { "Title": "Letter", "Copy": null },
  "dataSets": {
    "Letter": {
      "fields": { "Number": "String", "Date": "DateTime", "Amount": "Decimal", "Sent": "Boolean" },
      "rows": [ { "Number": "L-1", "Date": "2026-01-31T00:00:00", "Amount": "1250.50", "Sent": true } ]
    }
  },
  "subreports": { "Lines": { "report": "letter-lines.rdlc", "dataSets": { } } }
}
```

Parameters are strings or null. Field types are `String`, `Boolean`, `Int32`, `Int64`, `Decimal` (written as a string
in the invariant culture, so no digit is lost), `Double` and `DateTime` (`yyyy-MM-ddTHH:mm:ss`, a fraction only when
not zero); every value may be null. `subreports` is keyed by the name in `<ReportName>`, also for subreports of
subreports. Local mode asks the program for a subreport's data once per instance, after it resolved the instance's
parameters; the program gives every instance the same datasets, whole, and the subreport's own dataset filter on its
parameter picks the rows, as real reports do it. A case's subreport definitions lie beside it as
`<case>.<ReportName>.rdlc`: a `.rdlc` without a `.json` of the same name is a subreport definition, not a case.

A case may also hold `"fails": "<fragment>"`: the reference refuses it (an exception instead of a print). The program
then counts the case as done only when ReportViewer throws its own processing exception (`LocalProcessingException`)
and its innermost exception, written `<type name>: <message>`, holds the fragment (ordinal comparison), so a fragment
may name the type of that exception too (`data-lexical-spaces`: `System.InvalidOperationException: processing`, the
whole of it, because the reference gives no longer message). It writes one line per exception,
outermost first, `<type name>: <message>` (the type names come from the exception objects at run time; a message of
several lines is joined into one), to `out/<case>.error.txt`; `measure.ps1` copies that file to
`measured/<case>.error.txt` instead of reading a print back. Any other exception (a missing definition, case data that
cannot be read, a file that cannot be written) fails the case as an error of the program, as does a refusal whose
innermost exception lacks the fragment, or a print. `measure.ps1` removes the measured files of the other kind when a
case changes between a print and a refusal.

Every printed case with warnings gets `out/<case>.warnings.txt`, copied to `measured/<case>.warnings.txt`: one line
per warning in the order ReportViewer gives them, `<severity> <code> <object type> <object name> <message>` (fields
separated by one space; the message is last and may hold spaces; a message of several lines is joined into one). A
warning has no field for the property: the object name and the message name it (`R3Value.Paragraphs[0].TextRuns[0]`,
"The Value expression for the textrun ..."). No warning of these cases holds a path, a time or anything else that
changes per run or per machine.

### Data

By default each dataset reaches the report as a `DataTable` (a null as `DBNull`). `--feed objects` (`-Feed objects`)
feeds a list of objects of a class compiled at run time, one property per field, a nullable type for a value type.
`data-null-decimal` prints the same report both ways: the two prints have the same words and lines
(`measured/data-null-decimal.*` and `measured/data-null-decimal.objects.*`): `TypeName` of a null field is `Nothing`
both ways, a decimal stays `Decimal`, a decimal divided by a decimal zero prints `#Error`, by a double zero `∞`.

### Fonts

The cases use the family's Lato (`assets/fonts/lato`: Regular, Bold, Italic). ReportViewer needs a font in two places:
it measures with GDI+, which knows only installed fonts, and it writes the PDF with GDI. A font that the program adds to
its own process only (`AddFontResourceEx` with `FR_PRIVATE`) is not seen at all: the print uses Microsoft Sans Serif.
A font installed for the user but not yet loaded into the session (installed after the last sign-in) is measured, but
GDI substitutes another font: the PDF then names the font `Lato` while the embedded font program and the widths are
those of the substitute. So the program checks that Lato is installed and that every installed Lato file (for the
user or the machine: every font registry value whose name or file name holds `Lato`, in any casing) equals one of the
family's files by content and each of them is installed (it stops otherwise), and also adds the three files to its
own process, which works in any session. `install-fonts.ps1
-Uninstall` removes only files equal to the family's files. `readback.py` fails when the family name inside an embedded font
program differs from the font's name in the PDF.

## Check the rules

```
python verify.py
```

recomputes rules of "What the reference does" from `measured/` and the Lato files (fontTools: advance widths, GPOS
kerning, usWinAscent and usWinDescent), prints one count line per check and each known exception by name, and exits
with 1 when a measured value breaks its rule, a listed exception follows the rule after all, or a value is missing.

It checks: Places (the mil grid); Width and Alignment (left, right and centre starts in `t1-width-*`, right-aligned
starts in `t2-wrap-*`, the trailing space of `t2-breaks`); Wrapping, Wrapping over the size and Repeated glyphs (the
rule, or the listed first width of each exception); the break place between groups of digits; Line height (`t3-lines`
and the 7.5 pt line height of `t2-wrap-7.5`); Growth; Padding (starts with padding 2 and 0 for each alignment in
`t4-box`, the default alignment of a string included); No `CanGrow` (the number of lines drawn); Faces (left and right
starts of regular, bold and italic); the font size the PDF writes; `#Error` and `∞` of `data-null-decimal` from both
feeds; and of "How the reference places things", each predicted from the design and the data: the place, width and
height of every item with a background (by `#RRGGBB`, by name or from a field) in every layout case and as many fills
of its colour as items and cells show it (growth, pushing, each kind of hiding, rectangles with both settings of
`ConsumeContainerWhitespace`, tables and the items under them); the rows every table prints (number, order, height),
each cell's fill and text; the blocks of the list; every stroke of `border-solid`, `border-body`, `border-body-right`,
`border-body-right-full`, `border-rect-edges`, `border-rect-edges-plain`, `image-sizing`, `table-borders` and
`table-borders-plain`, and no other stroke there; the images of `image-sizing`; the drawing order
of `overlap-order`, `overlap-kinds`, `border-solid` and `table-borders`; the thin rules and the colour that is no
colour of `fill-colours`; and of "How the reference breaks pages", each predicted from the design and the data: the
number of pages and every fill on every page of the page cases (the body area, the page header and footer where they
print, every item, table cell, list block and table as far as each page shows it), every line drawn and no other
(page, baseline, box and text of textboxes, table cells, list blocks, header and footer), the outermost clips of
every page in their order, and every image on every page; on the mil grid, the header and the footer have grids of
their own; and of "How the reference places subreports", each predicted from the designs of the parent and of every
subreport definition and from the case data (class `SubLayout`): every fill and every stroke of the one-page
subreport cases and no other (the content at the item's corner, the item as large as the subreport's body, the
pushes down and to the right, rectangles, lists and table columns that widen, table rows, list blocks, nesting, the
main report's `ConsumeContainerWhitespace`, no rows, the borders); the message where the reference prints one
instead of a subreport (its font and size, the place of every line, its text, which lines show, its clip) and no
other text that is not Lato; the drawing order of `sub-body-order` and `sub-body-zindex`; the page count and every
fill of the subreport page cases on every page as far as the body area shows it, the parent's header and footer and
the fills of their text, and no fill wholly outside the body area; every line of the subreport page cases on its
page and no other line; the parameter values and the language of the subreport cases; and of the follow-up cases:
the number of boxes of every drift chain and the page, the top and the height of each (0.0001 mm per box above that
grows to its text, tops within 0.0025, read from the page's bottom), also in a rectangle, over a page end, for boxes
that keep their height, a chain defined from the lowest box up and two columns side by side; the lines of every
`breaks-*` box against the table of break places, the cut at the no-break hyphen from the width of Lato's glyph 0,
and the lines of `breaks-soft-hyphen-widths`; the start of every line of `text-kern-runs` (runs measured each on its
own), the alignment of every value of `text-align-general`, the row heights of `text-table-null-row`, the page of
every line of `page-line-end-fine`, and the top of every item of `layout-zero-height` and `layout-zero-height-ties`; of
the table and page cases where the row of a kept cell (or a kept textbox in a list block, or a kept rectangle at H of
105, 160 and 800) starts on page 2, the height of a moved row, every cell of the crossing row on every page, where the
row after it starts, the growth of the list case's rectangle and the box under it, the page count and the first detail
row's page of the header cases; the boxes, clips and lines of a cell without `CanGrow` in a grown row (at the page end
the lines on each page); the drawing order of every `order-many-*` case against the two sorts; every row top of the nine
tables and lists of "Between table rows" against the model (within 0.0021) and of the rows of 20 holding one line
(within 0.004); the pages of a header and footer without their two settings, the places of kept items in a header and a
footer, and whether a pushed item in a header or footer is drawn, where, whether its text line is, and the section's
cut; and of the acceptance cases: the spaces at every wrap of the eleven space cases (`text-digit-space*`,
`text-space-further`, the header and footer cases) and the start of every line of them by the alignment rule, with its spaces at either end (43
starts are listed one mil off, no rule found), the bracket of every first line of the digit sweeps against the
whole-mil sum of its glyphs (a partial rule: 14 lines it gives, 7 it misses by one mil, listed), the pieces of every
line of the `text-break-*` cases (numbers apart, only in a value with a line break), the start of every piece and every
line of them (each piece's width to the nearest mil; 18 centred starts listed one mil off), the fit of every first
line with a digit of their sweeps, the place where every word with a digit that does not fit is cut, and where the
spaces after it go (two words at 8 pt listed), where the space after the number goes in every box of
`text-break-digit-space-places`, the lines and height of every box of `text-space-only-lines`, the page count of
every `page-body-hair-*`, `page-body-sub-*` and new `page-body-wide-*` case by one rule (the body's right edge after
its content moved it, compared in single precision) with each body fill over the body area, the height of every box and table row of the two
`text-trailing-break` cases and the top of every box under them by the rule of one page, the heights of the list
blocks and of the rectangle, the places of the items under the subreport, the rectangle's right edge and the rows of
the `sub-empty-*` cases, every cell of every row and the item right of the table of the `sub-span-*` cases, and every
fill of the `sub-empty-*`, `sub-span-*`, `sub-empty-rect-*` and `layout-*-hidden-right*` cases by the subreport
layout model; and of the `data-iif-*` cases: every guard of `data-iif-guards` from its data (nothing for a
zero, null or empty sum, else the percentage by the Decimal or the Double arithmetic and its print), that
`IIf(True, X, X)` prints as X itself under every `Format`, that report language nl-NL changes only the separators
(six date rows listed), and tables of the type of `IIf`'s condition, of `Or` and of the comparison with `Nothing`;
and of `data-iif-rules`, `-sum-mixed` and `-table`: a null or `Nothing` against a value by the empty value of that
value's type, that each precedence expression prints the reading of the rule and that its two readings differ, `Or`
with a string operand, the type of `Or` on numbers, Decimal against Double, the branches of a Decimal-or-`Nothing`
`IIf`, `Sum` over `IIf` with rows of mixed types, and `IIf` in a detail row.

It does not check: Kerning by font (fonts of the machine), Drawing, Break places, Spaces other than the trailing space,
Line breaks, Clip, the default alignment of numbers, the width of bold italic, Mixed sizes, the rest of "The PDF"
(version, fonts, operators, the glyph-number font), the other values of `data-null-decimal`, and nothing else of "What
the reference prints" (the other `data-*` cases, `texts.txt`, `warnings.txt`, `error.txt`); of the page cases not
the strokes, the drawing order, the clips of single items, `page-zindex`, the shapes drawn beyond the cut of the
body area (what a page draws of a box past its edges: see "An item that crosses a page end"), and the messages of
the two page cases the reference refuses (their `error.txt`); of the subreport cases not the drawing order but in
`sub-body-order` and `sub-body-zindex`, the clips but those of a message, the strokes of the page cases, the warnings
(`warnings.txt`), the lines of the one-page cases (only their mil grid, and the texts named above: parameter values,
language, messages), the words (`words.txt`), how a message wraps (its line breaks come from the reference's
Helvetica; the check holds only that the lines read the message's start), and the shapes drawn beyond the cut of the
body area; of the table and page cases not the strokes, the fills of rows other than the crossing row and the row after
it, the height on page 2 of a row that splits (54.552 for three lines, the moved line included), the lines of the
kept-row, order and drift cases (only their mil grid), the clips but those of a grown-row cell and of a section, where a
pushed item's text line is drawn (only whether it is), the texts, and of the row drift only the bound, not the printed
digits (the model gives 768 of 2,121 of them); of the follow-up cases not the lines of `breaks-long-words` and
`text-soft-hyphen-inside`, `text-table-no-grow`, the `page-image-*-cross` cases, and the data cases (see "What the
reference prints"); of the acceptance cases not where a line ends but by the partial rule (the fit: see Wrapping), the
strokes, the texts, the part of a hair-wide body that the page across shows, and the bodies of the subreports.

## What the measured files hold

Points with three decimals, origin top left of the page, pages from 1:

- `<case>.pages.txt`: `pdf <version>`, `pages <count>`, then `page <n> <width> <height>`;
- `<case>.words.txt`: every word as `page xMin yMin xMax yMax text` (PyMuPDF's words; PyMuPDF leaves out a character
  that its text clip hides, as the last `.` of a right-aligned line that runs past the box);
- a glyph that the PDF draws without a character for it, or as a ligature, reads back as its characters, found
  through the font: the family's font file that the embedded subset was made from (same full name and number of
  glyphs), by its cmap, its ligatures (a ligature gives its letters) and single substitutions, or the glyph's name; a
  glyph that gives no character stops the read-back with a message. A no-break space is drawn with the space glyph and
  reads back as a space or as a no-break space, as the character map of that print gives it (`t2-glyph-path`: a space;
  `t2-breaks`: a no-break space). This holds for `words.txt` and `lines.txt`;
- `<case>.lines.txt`: every text the PDF draws, as `page x baseline fontname size text`: the origin of its first glyph,
  the font name (without the subset tag, spaces as `_`) and the size as the PDF sets them. ReportViewer draws a line as
  one text in most cases, but not always: `t4-box` draws `Row1 Hxg` as three texts (`Row`, `1`, ` Hxg`) where
  `t3-lines` draws `Line1 Hxg` as one, and `t2-breaks` splits a line at a lone carriage return;
- `<case>.texts.txt`: the text of each textbox that prints text, as `page left top text`, in the order page, top,
  left. A text the PDF draws belongs to the smallest textbox clip (any clip but the outermost, which is the body
  area) that holds its origin, the origin of its first glyph; an origin up to 0.037 pt outside a clip counts as inside
  (half a mil, 0.036 pt, because origins lie on the mil grid and clips do not, plus 0.001 for the three decimals of the
  PDF). Two kinds of text have their origin outside their own clip: a line that a box without `CanGrow` cuts is drawn
  with its origin below the box (`t4-box`), and a right-aligned line wider than its box starts left of it
  (`t2-wrap-sentences-*`, the wrapped first lines). A text whose origin no textbox clip holds belongs to the textbox
  clip nearest to its origin among those that start above its baseline and span the middle of the text horizontally
  (then the smallest); only when there is none, to the outermost clip (no committed text). `left top` is the top left
  corner of that clip, which is the content box of the textbox (the box less its padding). Texts on one baseline are joined from left to right; the lines of one box are
  joined by `\n` written as the two characters backslash and n, and a backslash is written `\\`. A box that prints
  nothing has no record. An empty line draws nothing, so it does not show (`"a" & vbCrLf & vbCrLf & "b"` reads
  `a\nb`); spaces that are drawn are kept, leading and trailing ones included. This file has no layout: it is what
  tests without layout read;
- `<case>.error.txt`, only for a case with `"fails"`: the exceptions of the refusal, `<type name>: <message>`
  outermost first (see "The program");
- `<case>.warnings.txt`, only for a printed case with warnings: `<severity> <code> <object type> <object name>
  <message>` per warning (see "The program");
- `<case>.shapes.txt`: `fill page x0 y0 x1 y1 #rrggbb` per filled path, `stroke page x0 y0 x1 y1 #rrggbb width` per
  stroked path (its bounding rectangle), in drawing order;
- `<case>.clips.txt`: `clip page level x0 y0 x1 y1` per clip path, in drawing order (level 0 is the outermost, the
  body area inside the page margins): the bounding rectangle of the item's own clip path (from its first point on),
  not as the clip around it cuts it;
- `<case>.images.txt`, only for a print with an image: `image page x0 y0 x1 y1 width height` (pixels);
- `<case>.order.txt`, only for a print with a stroked path or an image: `page shape <n>`, `page text <n>` or `page
  image <n>` per fill, stroke, text and image, in the order the page contents draw them (PyMuPDF's box log of the page,
  whose counts are checked against the other files); `<n>` is the line in `shapes.txt`, `lines.txt` or `images.txt`;
- `<case>.fonts.txt`: `font <name> <type> <encoding> embedded|not-embedded subset|whole <bytes> <family>` per font
  (`<family>` is `unnamed` when the embedded font program has no `name` table, as some other writers embed subsets;
  such a font is not compared with the font's name in the PDF, and a ligature it draws without a character reads back
  as the ligature character, because the subset cannot be matched to a font file of the family)
  (`<family>`: the family name inside the embedded font program), then `operators` with the count of the text spacing
  operators `TJ Tc Tw Tz Ts` in the page contents, outside string literals and comments.

## The cases

`make-cases.py` writes the text cases and `data-null-decimal`, `make-data-cases.py` the other `data-*` cases,
`make-layout-cases.py` the layout cases (`layout-*`, `table-*`, `border-*`, `fill-*`, `image-*`, `overlap-*`),
`make-page-cases.py` the page cases (`page-*`), `make-subreport-cases.py` the subreport cases (`sub-*`),
`make-follow-up-cases.py` the cases that answer questions the others left (`drift-*`, `breaks-*`, `text-*`,
`layout-zero-height`, `layout-zero-height-ties`, `page-image-*-cross`, `page-line-end-fine`, and the data cases
`data-guessed-values`, `data-parameter-not-nullable-null`, `-not-blank-empty`, `-integer-spaces`,
`data-filter-decimal-integer`, `data-background-transparent`, `data-currency-key-kinds`, `data-group-key-*`, in the
form of `make-data-cases.py`), `make-table-page-cases.py` the table and page cases that follow the page cases
(`page-cell-*`, `page-keep-limit-rect-*`, `page-keep-limit-hf-0*`, `page-keep-limit-tall-*`, `table-cell-grown`,
`order-many-*`, `drift-table-*` but `-offset` and `-tall-rows`, `page-hf-missing-*`, `page-hf-keep`, `page-hf-push*`),
`make-acceptance-cases.py` small cases of what real reports showed and the others did not (`text-digit-space*`,
`text-space-further`, `text-space-only-lines`, `text-break-*`, `page-body-hair-*`, `text-trailing-break*`, `sub-empty-*`, `sub-span-*`,
`layout-*-hidden-right*`), `make-wide-body-cases.py` the bodies written wider than the printable width whose content
ends narrower or wider (`page-body-sub-*`, and `page-body-wide-*` but `-little`, `-full` and `-high`),
`make-iif-cases.py` the cases of `IIf`, `Nothing`, `Or` and `=` in a value (`data-iif-*`, in the form of
`make-data-cases.py`); none writes `schema-2008-prints`. Run them again after a change and measure again. A text case is one page of Lato
textboxes; the body starts at the page margin, 20 pt from the top left.

A layout case is one A4 page with a body 480 pt wide. Every item has a background colour of its own (or a border),
so its box reads back as a fill of that colour in `shapes.txt`; the body has one too. A textbox that grows holds
lines broken by `vbCrLf` in Lato 10 pt with padding 2, so n lines make a box 4 + n × 14.184 pt high (three lines:
46.552, five: 74.92); a box that does not grow is 20 pt high and holds one line (18.184 pt). Tables print the rows of
one dataset `Rows` (Name, Text, Kind, Colour). `ConsumeContainerWhitespace` is true unless the case name ends in
`-consume-false`.

A data case is a column of rows in Lato 8 pt: a constant label that says what is measured, then the box that prints
it, in the order of the definition (top to bottom, left to right), every box wide enough that nothing wraps; tables
alternate label and value cells. `data-decimal-sum-place` is the one exception, on purpose: its reading order is not
its definition order, to show that the place on the page decides. Several cases may print one definition:
`<definition>-<culture>` prints it under that thread culture; the folding cases use the thread culture tr-TR only to
show that it changes nothing. The values come from small datasets of the generator (`Values`: one row with a field per type and
value; `Lines`: six rows of kinds, quantities, prices, weights and codes; `Empty`: no rows; `AllNull`: two rows of
nulls; `Kinds`: one row of values at the edges of their types, of strings and of letters outside ASCII; small datasets
per case for `Sum`, groups and filters). Every column of a dataset has one type, so one column cannot hold an Int32 in
some rows and a Decimal or Double in others. Only field and parameter references, `First`, `Sum`, `CountRows`, `CStr`, the operators `& + - * / =` and
`Not`, brackets, string and whole-number constants, `vbNewLine` and `vbCrLf` are used.

A subreport case is a parent definition and one definition per subreport (`<case>.<ReportName>.rdlc`), named in
the case file under `subreports`. The parent prints on A4 with a body 480 pt wide (one page), or the `sub-page-*`
cases on the small page of the page cases. As in the layout cases every item has a background colour of its own,
and so has the body of every subreport definition; a subreport item itself has no fill (only a border, in some
cases). Each subreport definition has a page of its own (400 × 300 pt with margins of 30, A4 with margins of 50 in
`sub-page-master`), some a page header and footer of their own, each with a fill and a text that names it. A
subreport's dataset is `Lines` (Key, Name, Text), filtered with `Equal` on its parameter `Key`; the parent's is `Rows`
of the layout cases.

| Case | Shows |
|---|---|
| `schema-2008-prints` | a schema 2008/01 definition loads and prints |
| `t1-width-<size>` (8, 9, 10, 12, 14) | where a left, right and centre aligned single line starts (14 strings, kerning pairs, digits, euro sign, accents) |
| `t2-wrap-<size>` (6, 7, 7.5, 8, 8.5, 9, 10, 12, 14) | three sentences: per sentence its right-aligned start, then boxes in steps of 0.02 pt around its width plus padding |
| `t2-wrap-sentences-<size>-<n>` (8, 9; 1 to 3) | the same for twelve more sentences (word counts 2 to 8, with many, few or no kerning pairs, with digits), and per sentence its first line when the last word wraps, right-aligned |
| `t2-size-<size>` (6.0, 6.5, … 14.0) | wrapping over the size: two sentences at five sizes each, by 0.1 pt, in boxes by 0.02 pt from 0.7 pt below to 0.06 pt above the width plus padding |
| `t2-glyphs-8-<n>` (1 to 5) | wrapping of `g×N g×N` at 8 pt for the glyphs n, W, i, o, 0 and N = 2, 4, 8, 16 |
| `t2-digits-8` | groups of digits (and two letter pairs) in boxes 1 pt narrower each time, down to 6 pt |
| `t2-breaks` | where a line may break and what happens to spaces and line breaks (one value per box, 10 pt) |
| `t2-glyph-path` | texts that the PDF draws by glyph number: ligatures, a no-break space, a character outside WinAnsi, accented letters |
| `t3-lines` | per size one, two and three lines: growing boxes with padding 2 and 0 and a tall box (the background is the box) |
| `t4-box` | padding 2 and 0 with each `TextAlign`, `General` alignment of numbers and strings, boxes without `CanGrow` |
| `t5-faces` | regular, bold, italic and bold italic at 10 and 14 pt; text runs of two sizes in one paragraph |
| `data-null-decimal` | a null and a decimal from a `DataTable` and from objects |
| `data-format-numbers-<culture>` (en-us, nl-nl, de-ch) | `n2`, `n3`, `n4`, `f2` on Decimal, Double, Int32, Int64, String and null values, midpoints included |
| `data-format-dates-<culture>` | `yyyy-MM-dd`, `MMMM yyyy`, `MM-dd-yyyy`, `dd/MM/yyyy` on five dates, null and a String; the default print of every type; `NumeralLanguage`/`NumeralVariant`; `CStr` |
| `data-language-report-<language>-<culture>` (report language none, en-us, nl-nl) | a number, two dates, default prints, `CStr` and a join under each `Language` of the textbox and of the text run (absent, en-US, nl-NL) |
| `data-operators-<culture>` (en-us, nl-nl), `data-operators-report-nl-nl` | `&`, `+`, `-`, `*`, `/`, `=`, `Not`, division by zero, precedence, brackets, casing and other lexical forms, failing expressions; the last with report language nl-NL |
| `data-table-scopes` | aggregates in table header, detail and footer rows; named scopes in the body and in the table; nulls; no rows |
| `data-table-groups` | one group per table with static rows only, on a string key (null key, keys that differ in case) and on a decimal key (1 and 1.0): order, aggregates, named scopes, a plain field in a group row |
| `data-table-scopes-subset`, `data-table-groups-subset` | the same definitions and data with only dataset names as scopes: the boxes whose aggregate names a table or a group as its scope, and their labels, stay but hold no text; everything else prints as in the originals |
| `data-filter-dataset`, `data-filter-table` | `Equal` filters on a dataset and on tables: Integer against Int32 and Int64, String, null; which aggregates they change |
| `data-visibility`, `data-hidden-null` | `Hidden` by expression on textboxes, tables, static footer rows and a group row |
| `data-parameters` | String and Integer parameters: given, default, blank, null |
| `data-parameter-nil-default` | a parameter whose default is a null, not given |
| `data-lexical-leading` | a tab, a line feed and a carriage return with line feed before `=1 + 1` |
| `data-edges`, `data-field-missing` | strings with a line feed, a tab, empty and only spaces; a column more than declared; a column of another type; a declared field the data lacks |
| `data-body-field`, `data-body-aggregate`, `data-sum-overflow` | a field and aggregates without scope in the body with one dataset; `Sum` past the Int32 maximum, and divided |
| `data-decimal-overflow`, `data-decimal-sum-order` | Decimal `*`, `+` and `-` past the Decimal range; `Sum` of two Decimal maximums, used three times in one order and four times in the other |
| `data-decimal-sum-rows`, `data-decimal-sum-place` | `Sum` over the rows 2, 3, the Decimal maximum, 4, used three times; in the second the box defined first is placed lowest (the one data case whose reading order is not its definition order) |
| `data-boolean-arithmetic` | a Boolean field true and false in `+ 1`, `* 2`, `- itself`, `/ 2`; `Sum` of a Boolean field; `True + True` |
| `data-date-operators` | a DateTime at midnight in `+ 1`, `- itself`, `* 2`, `Not`, `= itself`, `= 5`, and `=` a string in `yyyy-MM-dd`, in the short date of en-US and of nl-NL, and no date |
| `data-null-strings` | a null with a numeric and a non-numeric string in `-`, `*`, `/`, both orders |
| `data-date-prints` | DateTime at 00:00:00, 00:00:01, 09:05:07, 12:00:00, 14:30:05 and 23:59:59: default print, `CStr` and `&` |
| `data-string-boolean` | the strings `"True"`, `"true"`, `"1"`, `"0"`, `"-1"`, `"2"`, `"0.0"`, `"abc"` and `""` `=` a Boolean true and false, both orders |
| `data-not-kinds` | `Not` on Decimal and Double 2.5, 3.5, -2.5, the Double 1E+20, and the strings `"5"`, `"2.5"`, `"3.5"`, `"-2.5"`, `"4.5"`, `"abc"`, `""` |
| `data-numeric-strings` | fifteen strings (spaces, a sign, separators, an exponent, `&H`, a currency sign, brackets, a trailing minus, letters, empty, `Infinity`, 30 digits, `€5`, `5 €`) in `+ 7`, `* 2` and `= 12`; strings of 28, 29 and 30 digits, of 20 digits and a fraction, and `"12"`, in `+ 7` and `/ 7` |
| `data-sum-kinds` | `Sum` of Int32 inside its range and past it, past the Int64 range, of Doubles, of Decimal × Double and Int32 × Decimal products, of numeric strings and of Booleans, each also divided by 7 |
| `data-format-mismatch` | `n2` on a DateTime and a Boolean, `yyyy-MM-dd` on Int32, Decimal and Double, `MMMM yyyy` on a Boolean; `f2` and `n2` on a DateTime with and without a fraction of a second; the four date patterns on the Int32 12 and -12 and the Decimal 1234.5 and -1234.5 |
| `data-format-edges` | `n2` and `f2` of infinity, minus infinity, not-a-number, -0.001, -0.004 and -0.005 as Decimal and as Double, and of negative zero; the default print of the last seven; `n3` of -0.0004 and `n4` of -0.00004 as Decimal and as Double |
| `<case>-report-nl-nl` | the definitions of the thirteen cases above but `data-decimal-sum-place` with report language nl-NL |
| `data-case-folding`, `-report-nl-nl` | `=` between é and É, ß and SS or ss, i, I and İ, the dz digraph forms; groups on those letters and on σ, ς and Σ; `Equal` filters with `="É"`, `="ß"`, `="İ"`, `="i"` |
| `data-case-folding-<culture>`, `data-case-folding-report-nl-nl-<culture>` (nl-nl, tr-tr) | the two definitions above under the thread cultures nl-NL and tr-TR |
| `data-filter-constant-string`, `-text` | a constant filter value (no `=`): `5` against a String field, `abc` against a String field holding `ABC` |
| `layout-push-gap-<n>` (0, 3, 37) | B under a growing A, n pt below A's designed bottom |
| `layout-push-other-column`, `-beside`, `-overlap`, `-partial` | B under A in another column; B beside A; B overlapping A; B under A, overlapping it across by 40 pt |
| `layout-push-two-above`, `layout-push-above-fixed`, `-above-fixed-passed` | B under two growing items; B under a growing item and one that does not grow, which ends lower (until the growing one passes it) |
| `layout-push-chain` | A pushes B, B pushes C, C also under a box that does not grow; an item far below |
| `layout-push-chain-pure` | the same chain with nothing beside it |
| `layout-hidden-fixed-<kind>`, `layout-hidden-grow-<kind>` (constant, expression) | a hidden box beside a growing item that ends lower than it, over B; a hidden box of five lines with `CanGrow` over B |
| `layout-hidden-textbox-true`, `-false`, `-data-false` | `Hidden` as `=True`, `=False` and an expression that gives false from data |
| `layout-push-no-grow` | a box of three lines without `CanGrow` over another |
| `layout-empty-values` | an empty value and a null, in boxes 8 and 20 pt high, each over another box |
| `layout-hidden-<item>`, `layout-hidden-<item>-expression` (textbox, rectangle, tablix) | an item hidden by the constant `true` and by an expression, between two others |
| `layout-body-*` | the body's fill with its last item as designed, grown or hidden, near its top and near its bottom |
| `layout-rect-grow`, `-nested`, `-children-push` | a rectangle with a growing child and free space under it; three rectangles one in another; children that push each other |
| `layout-rect-beside` | rectangles beside and under (in another column) a growing item |
| `layout-rect-hidden-child`, `-hidden-child-expression`, `-hidden-last` | a rectangle whose child is hidden by the constant and by an expression; whose last child is hidden |
| `<case>-consume-false` | the same definition with `ConsumeContainerWhitespace` false |
| `table-geometry` | header, detail and footer rows over four rows, columns 60, 100, 140, `Width` 320 and `Height` 70 against their sums |
| `table-grow` | one cell of a detail row with three lines; the item under the table |
| `table-repeat-<n>` (0, 1, 4) | header, detail and footer rows over n rows; the item under the table |
| `table-spans` | cells spanning 2, 3 and 5 of five columns; a growing spanning cell |
| `table-group` | one group with a group header and a group footer row |
| `table-hidden-rows` | a group row hidden for one group; footer rows hidden by the constant and by an expression |
| `table-hidden-whole-rows`, `-none` | a table hidden by `=(CountRows() = 0)`, with rows and without |
| `table-borders` | cell borders side by side and one above the other, a `BottomBorder` on header cells, a border on the table |
| `table-borders-plain` | three by three cells with borders, no border on the table |
| `table-geometry-small` | `Width` 250 and `Height` 40, smaller than the sums of the columns (300) and rows (60) |
| `table-list` | a list: one cell holding a rectangle with three textboxes, one of them growing |
| `table-in-rectangle` | a table in a rectangle, an item under the rectangle |
| `border-solid` | `Border` Solid in LightGrey, Green, Black on textboxes and rectangles, at the body's edge and inside it; a `BottomBorder`; a shared edge; a grown box; boxes with a background and a border, nested |
| `border-body` | a body with a background and a border |
| `border-rect-edges`, `-plain` | a rectangle well inside the body, with and without a border of its own, holding bordered boxes on each edge, in two corners and in the middle |
| `border-body-right`, `-full` | a bordered box on the body's right edge, the body 480 wide and as wide as the printable area |
| `fill-colours` | backgrounds by name, by `#RRGGBB`, from a field (name, `#RRGGBB`, a text that is no colour); rectangles 1 and 0.5 pt high |
| `image-sizing` | two embedded PNG pictures (40 × 20 px without alpha, 20 × 40 px with alpha) with `FitProportional` and `Fit`, padding and a border, in a rectangle, under a growing box |
| `overlap-order`, `overlap-push` | overlapping boxes with and without `ZIndex`, in and against the definition order; an overlapping box and pushing |
| `overlap-kinds` | an overlapping textbox, rectangle with a child, table and image, without `ZIndex` and with it |
| `page-free-below`, `page-free-below-a4` | items that do not grow, wholly below the first, second and third page end; the same on A4 |
| `page-free-cross`, `-keep`, `-a4` | an item crossing the page end, an item 10 under it and one far below; with `KeepTogether`; on A4 |
| `page-tall-text`, `-keep`, `-low`, `-low-keep`, `page-tall-text-long` | a growing textbox of 20 lines (higher than a page) with a border, at 20 and at 100, with and without `KeepTogether`; one of 40 lines |
| `page-side-cross`, `page-side-cut` | items beside an item that crosses the page end, and beside a textbox cut between its lines |
| `page-grow-push`, `page-grow-second`, `page-grow-cross`, `-keep` | growth on page 1 pushing items to and past the page end; growth on page 2; a growing box crossing the page end, with `KeepTogether` |
| `page-no-grow-cut` | a textbox without `CanGrow` whose lines pass the page end |
| `page-body-space`, `page-body-space-items`, and their `-consume-false` | a body 400 high with a border, its items ending on page 1 and on page 2 |
| `page-body-wide-little`, `-full` | a body 280 and 560 wide on a printable width of 260 |
| `page-rect-cross`, `-keep`, `-consume-false`, `page-rect-tall`, `-keep`, `page-rect-below` | a rectangle with a border and three children crossing the page end; with `KeepTogether`; higher than a page; wholly below the page end |
| `page-rules` | rectangles 1 pt high from 158.5, 159, 159.5 and 160 |
| `page-table-rows`, `page-table-grow` | a header row, twelve detail rows and a footer row with cell borders and a table border; rows of three and fifteen lines |
| `page-table-header-end`, `-keep` | the header row ends 10 above the page end; `KeepWithGroup` `After` |
| `page-table-footer-start`, `-keep`, `page-table-footer-cross`, `-keep` | the detail rows end at the page end, or the footer row crosses it; `KeepWithGroup` `Before` |
| `page-table-keep-fits`, `-tall`, `page-table-keep-details`, `-cross` | `KeepTogether` on a table that fits a page and on one that does not; on the detail member, with a page end between rows and inside one |
| `page-table-group-inside`, `-between`, `-split` | one group per row with a group header and footer row; the page end between the rows of a group, between groups, inside a group's first row |
| `page-list-blocks`, `page-list-tall`, `-keep-block`, `-keep-member` | lists of blocks 50 and 120 high; `KeepTogether` on the block's rectangle and on the detail member |
| `page-hf-1`, `page-hf-3`, `page-hf-flow` | a page header (30, with a parameter) and footer (25), both with a fill and a border, on one and three pages; items every 30 pt over three pages |
| `page-hf-none-<n>` (1, 2, 3), `page-hf-first-only-1`, `page-hf-last-only-1` | `PrintOnFirstPage` and `PrintOnLastPage` false on one, two and three pages; true for one of them on one page |
| `page-hf-content` | a growing box, a box passing the bottom and a rectangle with an image in the header; a box passing the footer's bottom |
| `page-zindex` | overlapping boxes with `ZIndex` 0, 1 and without |
| `sub-body-place`, `-high`, `-grow`, `-wide` | a subreport (item 200 × 80) whose body is 150 × 60, 150 × 120, 150 × 60 with a box growing to three lines, 300 × 60; items beside it, under it, right of it; its own page, margins, page header and footer |
| `sub-body-inner-border`, `sub-body-border` | a border on the subreport's body; a border on the subreport item, content lower and higher than the item |
| `sub-body-across`, `-narrow` | a subreport whose body is 300 and 100 wide in an item 200 wide; items right of it above, beside and under it, one under it overlapping it across, one beside it overlapping it by 10 across |
| `sub-body-zindex`, `sub-body-grid` | boxes overlapping a subreport's content, by top and by `ZIndex`; a subreport at 100.05, 40.03 holding a box at 10.02, 5.01 |
| `sub-body-rows`, `sub-body-empty`, `sub-body-no-rows` | a subreport whose table (hidden by `=(CountRows() = 0)`) shows three rows, none after its filter, and none because its dataset has no rows |
| `sub-param-values`, `sub-param-default` | `Key` as a constant, the parent's parameter, the first Name of the parent's dataset; not given, with a default |
| `sub-param-missing`, `sub-param-undeclared`, `sub-name-unknown` | `Key` declared without a default and not given; a parameter given that the subreport does not declare; a `ReportName` the case does not give |
| `sub-language` | under the thread de-CH, the parent with `Language` nl-NL; subreports without `Language` and with en-US, each printing 1234.5 with `n2` |
| `sub-language-none`, `sub-language-nested` | the parent and its subreport without `Language`; the parent nl-NL with a subreport en-US and one without, each holding a subreport without `Language` (thread de-CH) |
| `sub-table-rows`, `-border` | a table whose detail row (30 high) holds the subreport in its second cell, `Key` from the row: one, two, no and one three-line row per instance; with a border on the subreport |
| `sub-list`, `-consume-false` | a list whose block (60 high) holds a box, the subreport and a box under the subreport |
| `sub-nested` | a subreport holding a subreport that gets its parent's `Key` |
| `sub-page-master` | the master shape: a parent with page header and footer whose body holds only a subreport with a table of 14 rows |
| `sub-page-cross`, `-keep`, `sub-page-tall`, `-keep` | a subreport whose body (60 high, and 245, higher than a page) crosses the page end, with and without `KeepTogether`; an item under it and one beside it |
| `sub-page-rows`, `-keep` | a subreport per table row (three rows each) over two page ends, with and without `KeepTogether` on the subreport |
| `sub-page-wide` | a subreport whose body (400) is wider than the parent's body (240) and printable width (260) |
| `sub-consume-inner-false`, `sub-consume-parent-false`, `sub-consume-hidden`, `-hidden-false` | `ConsumeContainerWhitespace` false in the subreport's definition and in the parent: a body of 100 with a box growing to 76.552; a body whose lowest box is hidden by an expression |
| `sub-page-tall-cross`, `-keep`, `sub-page-content-cross`, `-keep` | a subreport whose designed box crosses the page end and whose body (245) is higher than a page; one whose designed box (100 to 120) does not cross but whose body (80) does |
| `sub-page-rows-keep-tall` | `KeepTogether` on a subreport per row whose third instance (ten rows, 200) is higher than a page |
| `sub-nodata-one-empty`, `-first-empty`, `-both-empty`, `sub-nodata-static`, `-unused` | two datasets, the second, the first or both given without rows; one dataset without rows beside a static textbox; a dataset without rows that no item uses |
| `sub-body-order` | a box left of a subreport whose top lies between the subreport's top and its item's top, without `ZIndex` and with `ZIndex` 1 |
| `sub-msg-sizes`, `sub-msg-cell` | messages in an item smaller than the message and in one larger than it; in table cells |
| `sub-wide-rect`, `sub-wide-list`, `sub-wide-cell` | a subreport whose body (250, 200) is wider than its item in a rectangle, in a list block and in a table cell, with items right of them |
| `sub-side-table-width` | tables whose `Width` is larger and smaller than the sum of their columns, with an item right of each |
| `sub-page-own-small` | a subreport whose own page (180 × 100, margins 20) is smaller than its body and than the parent's page |
| `sub-body-double-border` | a border on the subreport item and one on its body |
| `drift-<size>-<kind>` (8, 10, 14; `two`, `five`, `none`, `alternate`) | a chain of up to 300 boxes 2 pt apart, each designed one line high, growing to two lines, to five, none growing, every second one growing; the page ends 30 pt under the chain, below 10000 pt |
| `drift-10-<kind>-gap-<gap>` (`none`, `two`; 0, 10.5) | the same chains with other gaps |
| `drift-rectangle`, `drift-table`, `drift-list`, `drift-page` | 200 growing boxes in a rectangle; 280 table rows and list blocks of two lines; two chains of 60, the second pushed onto page 2 |
| `breaks-<form>` (`letters`, `space`, `digits`) | per character (ASCII punctuation, en dash, em dash, soft hyphen, zero-width space, tab): `aaaa` c `bbbb`, `aaaa` c space `bbbb`, `1111` c `2222` in a box that holds the text up to two characters after c |
| `drift-tall`, `drift-fixed`, `drift-empty` | chains of 200 boxes of 10 pt that keep their designed height: 20 high for one line (18.184), one line without `CanGrow`, an empty value |
| `drift-reverse`, `drift-two-columns` | a chain of 200 one-line boxes defined from the lowest up; a column of 200 and, beside it and defined after it, a column of 60 at the same tops |
| `drift-table-offset`, `drift-table-tall-rows` | 211 table rows of two lines in a table that starts at 1000; 160 rows of three lines |
| `breaks-<form>-no-break-hyphen` | the same for the no-break hyphen, which Lato lacks: drawn as Lato's missing-glyph box (glyph 0, 1063 units wide) |
| `breaks-soft-hyphen-widths` | `Extraordinary` soft hyphen `wordlength` in inner widths 60, 61.5, 63, 64.5; `Extra` soft hyphen `ordinary` soft hyphen `wordlength` in 64, 65.5, 67.5 |
| `text-table-null-row` | a detail row 8 high whose growing cell holds an empty string, a null and `x` |
| `layout-zero-height-ties` | an item of no height at the top and left of a growing item and defined after it; one defined before it and one defined after it at another |
| `data-currency-key-kinds`, `-report-nl-nl` | `"$5" + 7`, `"€5" + 7`; per row a key that is a Decimal 1.0, an Int32 1, an Int64 1 or a Double 1, plus the Int32 and the Int64 maximum; a group on keys of Int32, Int64 and Double |
| `data-group-key-<first>-<second>` (`int32`, `int64`, `double`, `decimal`) | a group on two rows whose keys are 1 of two number types, in each order |
| `sub-wide-rect-apart`, `-consume-false` | `sub-wide-rect` with a child under the subreport left of Y and a rightmost child under both: the subreport widens by 150, Y moves by 145, the children's right edge by 130 |
| `breaks-long-words` | words wider than the box: plain, with a hyphen, with soft hyphens, after a short word, before one |
| `text-kern-runs` | right-aligned `AV` and `To` as one run and as two runs, regular and bold |
| `text-align-general` | no `TextAlign`: a DateTime, a Boolean, a numeric String, joins of a number and a string, `"12" + 7`, a Decimal, `CStr` |
| `text-table-no-grow`, `text-soft-hyphen-inside` | a cell without `CanGrow` holding two lines; rows of 8 with growing empty cells; a soft hyphen inside a line |
| `layout-zero-height` | items of no height that grow to one line at the same top as other items, left and right of them, defined before and after them |
| `page-image-proportional-cross`, `page-image-cell-cross`, `page-image-list-cross` | a `FitProportional` picture crossing the page end as an item, in a table cell and in a list block |
| `page-line-end-fine` | lines passing the page end by 0.030 to 0.040 in steps of 0.002, and by 0.0345, 0.035 and 0.0355 |
| `data-guessed-values`, `-report-nl-nl` | a DateTime against strings holding a date and a time; a null against a Boolean and a DateTime; `+` of a DateTime and a string; a Decimal division past the Decimal range; numeric strings with a tab, with a space after the currency sign, `&h`, `&H` past `&H7FFFFFFF`; `Sum` of Int64 and of Int32 + Int64; a background colour that is null, empty or `="Transparent"`; failing expressions in hidden boxes; a group on keys of three number types; tables with a filter hidden by `CountRows()` |
| `data-parameter-not-nullable-null`, `-not-blank-empty`, `-integer-spaces` | a String parameter, neither `Nullable` nor `AllowBlank`, given null and given empty; an Integer parameter given `" 12 "` |
| `data-filter-decimal-integer`, `data-background-transparent` | a dataset filter of a Decimal field (3, 3.0, 3.5, 4) against an Integer parameter 3; the constant `BackgroundColor` `Transparent` |
| `sub-wide-rect-consume-false`, `sub-wide-cell-mixed` | `sub-wide-rect` with the main report's `ConsumeContainerWhitespace` false; subreport instances of different widths in one column |
| `page-cell-keep-none`, `-one`, `-all`, `-other`, `-other-short` | a table at 110 whose detail row r2 (three lines, from 150) crosses the page end: no cell kept, the text cell kept, both kept, the one-line cell kept; r2 from 140 with five lines, so that only the other cell's lines cross |
| `page-cell-keep-growth`, `-box`, `-box-none`, `-tall` | a kept row designed 140 to 160 that crosses only when grown; rows 40 high from 130 whose lines end before the page end, kept and not; a kept row of fifteen lines |
| `page-cell-keep-limit-h`, `-over`, `-limit-<n>`, `-lines-ten`, `-lines-eleven` | kept rows from 120 designed 160, 160.5 and 160.01 to 160.25 high; kept rows of ten and eleven lines (145.84, 160.024) from 150 |
| `page-keep-limit-rect-<n>` | a kept rectangle (as `page-keep-limit-h`) 160.02 to 160.04 high |
| `page-cell-keep-header`, `-header-after`, `-header-alone` | a header row of three lines from 120 with `KeepWithGroup` `After` and a kept cell, with `After` only, with the kept cell only; a first detail row of ten lines |
| `page-cell-keep-group`, `-group-none` | a group header row of three lines crossing the page end, its cell kept and not |
| `page-cell-keep-list`, `-list-none` | a list block holding a rectangle holding a growing textbox that crosses the page end, kept and not |
| `page-cell-keep-pushed`, `-pushed-none` | a row designed 120 to 140 pushed across the page end by the three lines of the row above it, kept and not |
| `page-cell-keep-header-fits`, `-header-run`, `-header-run-alone` | a kept header row of three lines with `After` and a first detail row of one line: from 120 (it crosses), from 100 (only the detail row crosses), from 100 without `After` |
| `page-cell-keep-limit-0285`, `page-keep-limit-rect-0285`, `page-keep-limit-hf-<n>`, `page-keep-limit-tall-<n>` | a kept row and a kept rectangle 160.0285 high; kept rectangles 105.018 to 105.029 high under a header of 30 and a footer of 25; kept rectangles 800.028 to 800.15 high on a page 840 high |
| `table-cell-grown`, `page-cell-grown` | a row designed 20: a cell without `CanGrow` of six lines with a border, a cell growing to three lines, a rectangle cell with a box, a cell without `CanGrow` of one line; on one page and across the page end |
| `order-many-<n>-<form>` (16, 17, 40, 200; `tie`, `left`, `left-reverse`, `top`, `top-reverse`, `zindex-tie`, `zindex-reverse`, `mixed`, `mixed-zindex`) | n overlapping boxes 40 × 20, each with a colour of its own: at one place, at lefts or tops one apart in and against the definition order, all with `ZIndex` 1, with `ZIndex` against the definition order, at a few tops and lefts with many ties, the same with `ZIndex` absent, 1 or 2 |
| `order-many-17-left-rect`, `-40-mixed-rect`, `-20-kinds`, `-17-step-<n>` | `-17-left` and `-40-mixed` inside a rectangle; 20 items at lefts one apart, in turn a textbox, an empty rectangle and a rectangle holding a textbox; 17 boxes whose tops lie 0.01 pt, 0.001 pt or 0.0001 mm apart, at lefts against that order |
| `drift-table-exact-rows` | 280 rows designed 18.184 holding one line, exactly their text |
| `drift-table-fixed-rows`, `-one-grows`, `-mixed-rows`, `-tall-fixed`, `-page-2` | 280 rows designed 20 holding one line; a cell of one line beside a cell of two; 240 rows of two and three lines in turn; 240 rows designed 40 holding two lines; 150 rows of two lines in a table that starts at the top of page 2 |
| `page-hf-missing-1`, `-3`, `page-hf-keep`, `page-hf-push`, `-partial` | a header and a footer without `PrintOnFirstPage` and `PrintOnLastPage` on one and three pages; `KeepTogether` on items in a header and a footer that pass their bottom; an item in a header and in a footer pushed past their bottom by a growing item, and one pushed across it |
| `page-hf-push-at`, `-edge`, `-to-<header>-<footer>` | a header and a footer of 40 whose item a growing item pushes by 12.368: to 40 in both; to 39.999 in the header and 34.368 in the footer; to the new tops of the name (36 and 38 up to 39.98 and 39.985) |
| `text-digit-space` | fifteen values in boxes as wide as their first line plus 0.05 pt and plus 4 pt, left, right and centre aligned: the first line ends after a digit (`item 12 boxes`, `12 34 56`, `a1 b2 c3`, a date `on 15/03/2026 shipped`, an amount `total 1250.50 kg`), a letter, a full stop, a comma, a closing parenthesis, a digit and a full stop, comma, parenthesis or percent sign, and two spaces after a digit and after a letter; and a space before a `vbCrLf` after a digit and after a letter, in boxes 120 wide |
| `text-digit-space-sweep-8`, `-10` | four values (`1234 5678 boxes`, `item 12345678 boxes`, `item abcdefgh boxes`, `total 1250.50 kg`) at 8 and 10 pt in boxes from 0.7 pt below the first line's measured width to 0.1 above it, by 0.02, left and right aligned |
| `text-space-further` | `item 12` and `item boxes` with two and with three spaces before the last word, left, right and centre aligned, in boxes whose spare room beyond the first line is a little less or more than none, half or all of the next space (two spaces: 0.92, 1.08, 1.42, 1.58, 1.92 space widths; three: 0.05 pt, 1.08, 1.92, 2.08, 2.42, 2.58, 3.08) |
| `text-digit-space-end-8`, `-10` | `AB12CD3456 boxes`, `AB12CD345E boxes` and `1234567890 boxes` at 8 and 10 pt, left aligned, in boxes from 0.1 pt more than the first word and its space down to 0.1 pt less than the first word without its last glyph, by 0.1 |
| `text-digit-space-header-8`, `-10`, `text-digit-space-footer-8`, `-10` | the same sweep in a page header or footer: `item twelve AB12CD3456 boxes` and `item twelve AB12CD345E boxes`, left aligned, three lines (line 2 the second word), boxes with room for three lines and `CanGrow`, columns of 22; the body holds one box |
| `layout-body-hidden-right-item`, `layout-list-hidden-right-item` | a textbox hidden by an expression (160 to 270) with Q (280 to 330) right of it and M (120 to 220) lower, directly in the body (X at 350 right of Q) and in the block of a list over three rows (X right of the list) |
| `text-break-digit-space-end-8`, `-10` | the values of `text-digit-space-end-*` with a line feed in front, with `item` and a line feed in front, and with a line feed and `last` after them; the same inner widths, boxes with room for three lines |
| `text-break-fit-10` | `AB12CD3456`, `AB12CD345E`, `1234567890`, `item 12`, `on 15/03/2026`, `total 1250.50`, `12 34` and `item abcd`, each with a last word, at 10 pt, without a break and after a line feed, in boxes from 0.4 pt below the first line's width to 0.3 above it, by 0.02, with room for four lines |
| `text-break-digit-space` | the values of `text-digit-space` (both spare widths, left, right and centre aligned) after a line feed, without its `Break` rows |
| `text-break-pieces` | `item twelve AB12CD3456 boxes`, `item twelve abcdef boxes`, `item 12.5, (34) 56% x-7 AV`, `1234567890`, `12 34 56` and `AV To 12AV` on one line of 300, left, right and centre aligned: without a break, after one, after `head` and one, after two, after `one` and `two`, and before one (`last` after it) |
| `text-break-number-pieces` | `1,250 and 1,250.50`, `1.250,50`, `-12 +12 x -12`, `12:30`, `2026-03-15`, `$12 12$`, the euro sign before and after 12, `#12`, `(12)`, `1 250` and 1, a non-breaking space and 250, on one line of 300, left aligned, without a break and after a line feed |
| `text-break-space-further` | `item 12` and `item boxes` with three spaces before the last word, after a line feed, left aligned, in boxes whose spare room beyond the first line is 0.05 pt, 1.08, 1.5, 1.92, 2.08, 2.5 and 3.08 space widths, with room for three lines |
| `text-space-only-lines` | `a`, 40, 200 or 1,000 spaces and `b` in growing boxes 100 wide, left aligned, without a break and after a line feed |
| `text-break-digit-space-header-8`, `-footer-8` | the sweeps of `text-digit-space-header-8` and `-footer-8` after a line feed, boxes with room for four lines |
| `text-break-digit-space-places` | `item twelve AB12CD3456 boxes` at 10 pt in boxes where the space after the number does not fit (`Next`) and where it does (`End`): after a line feed in the value, after `vbCrLf` in an expression, after a line feed in a data value, without a break; a table of both widths whose detail rows hold the text after a line feed, after `head` and a line feed, and without a break |
| `text-digit-space-wide-10` | eight values (`item 12`, `12 34`, `a1 b2`, `item 1`, `item 1234`, `1234 5678`, `item abcd`, `item 12.`, each with a last word) at 10 pt in boxes from 0.1 pt below the first line's width to 3 pt above it, by 0.05 |
| `page-body-hair-<n>`, `-item-<n>`, `-table-<n>`, `-cm-<width>` | on the small page (260 printable), a body whose `Width` passes the printable width by n pt (0 to 0.5), a body of 260 holding a box whose right edge passes it by n, or a table whose columns do (its `Width` 200); the item and table at 0.001 to 0.5 pt with 0.0283, 0.0284 and 0.0285; the body by `Width` also at 0.02834, 0.02835, 0.02836 and 0.02838; a page of 21 × 10 cm with margins of 1.5 cm and a body `Width` of 18.00000 to 18.01000 cm, and 18.000995, 18.001001, 18.001005, 18.001006 and 18.001009 |
| `page-body-sub-narrows`, `-under-inside`, `-under-outside`, `-in-rect`, `-body-19.5`, `-item-narrow`, `-item-small`, `-no-rows` (each also `-consume-false`), `-no-rows-box` | a page of 21 × 10 cm with margins of 1 cm (19 cm printable), a body `Width` of 21 cm, 4 cm high with a fill, holding a subreport item whose body (2 cm high, a fill, a box at its left and a right-aligned box at its right edge) is 19 cm wide: the item 21 cm (`-narrows`: also borders on the body and the item); a box under it ending at 17 or 20 cm; inside a rectangle of 21 cm; the body 19.5 cm; the item 10 or 1 cm; every dataset of the subreport empty, alone or with a box of 6 cm under it |
| `page-body-sub-hair-<width>` | the item 21 cm and its subreport's body 19.00001 to 19.00102 cm, with 19.000995; End ends at the body's right edge |
| `page-body-sub-inner-<width>` | the item 21 cm and its subreport's body 19.00099 to 19.00102 cm (with 19.000995 and 19.0009951 to 19.0009959) or 190.00995 to 190.01002 mm, End ending at 14 cm |
| `page-body-sub-end-<width>` | the item 21 cm, its subreport's body 19 cm and End from 15 cm, 4.00099, 4.0009955 or 4.00100 cm wide |
| `page-body-sub-item-1.5` (also `-consume-false`), `page-body-sub-in-list` | the item 1.5 cm with a body of 19 cm; a list of 21 cm (one row of 3 cm over `Rows`) whose cell holds the item of 21 cm with a body of 19 cm |
| `page-body-wide-text`, `-rect`, `-table`, `-line`, `-hidden` (each also `-consume-false` but `-text`) | the same page and body without a subreport: a box of 6 cm; a rectangle of 21 cm holding a box of 6 cm; a table of two columns of 6 cm; a line of 5 cm; a box of 6 cm and a box from 7 to 21 cm hidden by an expression |
| `text-trailing-break`, `-crlf` | growing boxes whose value ends with `vbCrLf`, two `vbCrLf`, `"one" & vbCrLf & "two" & vbCrLf`, a data value (the first row's) ending with a line feed or with a carriage return and line feed, a literal carriage return and line feed, none; right-aligned `one ` and `one` before a `vbCrLf`; a box under each; a table whose rows hold `one` with a line feed, without, with a carriage return and line feed, with two of each, and `one`, line feed, `two`, line feed |
| `sub-empty-list`, `-rect`, `-cell` (each also `-rows`, `-consume-false`, `-rows-consume-false`) | a subreport item 150 × 30 whose body (150 × 20) holds a table over `Lines`, in a list block of 90 and in a rectangle of 90 with a box above it and two under it, and in a table cell beside two cells in a row of 40; every dataset of the subreport empty, or (`-rows`) one row for each key |
| `sub-span-2-wide`, `-3-wide`, `-2-narrow`, `-2-exact` | a table with columns 60, 80, 80, 60, 60 whose detail row holds a subreport in a cell spanning two (three) columns, with a body 200 wide (260; 120; 160); a box right of the table |
| `sub-span-2-last-widest`, `-3-last-widest`, `-3-last-middle` | the same with columns 60, 60, 100, 60, 60 and a body of 200 spanning two; 60, 60, 80, 100, 60 and 60, 60, 100, 80, 60 with a body of 280 spanning three: the last spanned column the widest, the widest, neither |
| `sub-empty-rect-right`, `-right-two`, `-under` (each also `-consume-false`) | a rectangle with a box N, the subreport without rows (120 to 270) and a box P under them, and: Q right of the subreport (280 to 330, rectangle 360); Q and Z right of Q (340 to 360, rectangle 380); W under the subreport reaching past it (200 to 300, rectangle 300); a box X right of the rectangle |
| `layout-rect-hidden-right`, `-consume-false`, `-item` | a rectangle of 300 with N, M (120 to 220) and H (160 to 270) hidden by an expression, the rightmost child, X right of it; `-item`: 360 wide with Q right of H |
| `sub-empty-list-right`, `-consume-false` | a list block of 360 with N, the subreport without rows, Q right of it (280 to 330), M and P; X right of the list |
| `data-iif-guards`, `-report-nl-nl` | the two guards against a division by a zero sum (`IIf(Sum(A) = 0, Nothing, ...)` and the difference of two percentages guarded by `... = 0 Or ... = 0`) over Decimal, Double and Int32 fields whose sum of A is 0, 3, 4, of nulls only and of no rows, each under `f2` with run language nl-NL and en-US and without `Format` |
| `data-iif-branches`, `-report-nl-nl` | `IIf(D = 0, Nothing, A / D)` with D a Decimal, Double and Int32 zero; failing branches not taken and a failing condition; `IIf(True, X, X)` and X itself under `f2`, `n2`, `0.00`, `d` and no `Format` for six types; branches of two types under a division; `IIf` in arithmetic, in `&`, in `CStr`, nested; conditions of each type; a comparison and an `IIf` as `Hidden` beside the same as a value |
| `data-iif-nothing`, `-report-nl-nl` | fields of each type (null, zero, empty, not) against `Nothing`; `Nothing` beside Decimal, Int32 and Double fields in `*`, `+`, `-`, `/` and `&`; a null Decimal times 100 |
| `data-iif-constants`, `-report-nl-nl` | expressions of constants only: `=Nothing` under each `Format`, in arithmetic, `&` and `=`; `Or` of Booleans, numbers and `Nothing`; precedence of `Or`; `IIf` on constant conditions |
| `data-iif-compare-or`, `-report-nl-nl` | `=` in a value for numbers of three types, strings, dates, a numeric and a non-numeric string against a number, under `f2` and run language nl-NL; `Or` of Boolean fields, of numbers, with a null, a string, a failing operand; `Or` against `=`, `+`, `*`, `&` and `Not` without brackets |
| `data-iif-in-sum` | `Sum(IIf(A = 0, 1, A), ...)` over Decimal zeros, Decimals 2.00 and 1.00, and Int32 zeros |
| `data-iif-rules` | a null field of each type and `Nothing` against a true and a false Boolean, a DateTime and the DateTime minimum, in both orders; for each pair of neighbouring operators expressions whose two readings print differently, each beside both readings in brackets, and four with fields; a string operand of `Or` beside a Boolean, a number and a string; `Or` on numbers under `Format` `d` and divided by 7; null Int32, Double and DateTime as the condition of `IIf`; Decimal 0.3 against Double 0.1 + 0.2; `IIf` with `Nothing` in both branches, and with a Decimal and `Nothing`, taken either way, under each `Format` |
| `data-iif-sum-mixed` | `Sum` over `IIf(A = 0, 1, A)`, `IIf(A = 0, A + 1, A)`, `IIf(A = 0, Nothing, A)`, `IIf(A = 0, 0, A)` and A, over Decimal, Double and Int32 rows 0 and 2: alone, divided by 7 and under `f2` nl-NL |
| `data-iif-table` | `IIf` in the detail rows of a table over Decimal A and B per row (A 0.00, 4.00 and null) |
| `data-parameter-not-nullable-null`, `data-parameter-not-blank-empty`, `data-background-transparent`, `data-hidden-integer`, `data-hidden-error`, `data-row-hidden-error`, `data-lexical-spaces`, `data-body-field-two`, `data-filter-mismatch`, `data-parameter-undeclared`, `data-parameter-missing`, `data-dataset-missing`, `data-constant-overflow`, `data-filter-constant-int32`, `-int64`, `-decimal`, `page-zindex-negative`, `data-group-key-int64-double`, `data-group-key-double-int64`, `data-group-key-double-decimal`, `data-group-key-decimal-double` | refusals (`"fails": "<fragment>"`): the exceptions are in `measured/<case>.error.txt` |

## What the reference does

The unit of every place is the thousandth of an inch (0.072 pt, written "a mil" here); "to the nearest mil" ties go
away from zero.

- Places: the origin of every text (its left start and its baseline) lies on the mil grid measured from the body's top
  left corner; boxes and clips are not on that grid (`t4-box`: content left at 22, 152, 282 and 412 pt starts the text
  at 22.016, 151.976, 282.008 and 411.968). On a page thousands of points high the PDF keeps fewer digits: it writes
  each place as a single-precision number of about seven significant digits.
- Width: a line is measured as the sum of the font's advance widths plus the pair adjustments of its GPOS `kern`
  feature, to the nearest mil (`t1-width-*`).
- Kerning by font (not shown by any case of this folder and not repeatable from it: measured once at 10 pt with nine
  fonts of the machine, which are not kept here): a font with a `kern` table is measured without any kerning, even
  when it also has GPOS kerning; a font without a `kern` table (as Lato) is measured with its GPOS `kern` pairs;
  whether the PDF writes the font as a standard font without embedding or embeds a subset does not decide. With one of
  them, whose last glyph reaches past its advance width, the line was measured to the end of that glyph's outline,
  within one mil.
- Alignment: a left-aligned line starts at the content left to the nearest mil; a right-aligned one at the content left
  to the nearest mil, plus the content width to the nearest mil, minus the line width; a centred one at the content left
  to the nearest mil plus half the free width (content width less line width) to the nearest mil (`t1-width-*`: 210 of
  210 starts; `t2-wrap-*`: 75 of 75 right-aligned starts, also of the first line of a wrapped paragraph at 8 and 9 pt;
  `t2-breaks`: with a trailing space).
- Drawing: the PDF draws each line as one text without kerning, with the advance widths in thousandths of an em cut to
  whole numbers, so a kerned line is drawn wider than it was measured, and a right-aligned kerned line runs past the
  content box and is cut by its clip (`t1-width-14`: `AVAVAV` is measured 53.064 wide, so it starts 53.032 before the
  clip edge, is drawn 56.864 wide and ends 3.83 pt past the clip).
- Wrapping: a line keeps its last word when the content width, to the nearest mil, is at least the line's measured
  width. 33 of 51 sweeps switch exactly there, inside one 0.02 pt step: all at 6, 7.5, 10, 12 and 14 pt, 13 of 15 at
  9 pt, 5 of 15 at 8 pt, none at 7 and 8.5 pt. In the other 18 the line keeps its last word in a narrower box, 0.06 to
  0.49 pt narrower (one 8 pt line of digits in every box of its sweep, 0.56 pt and more): all three sentences at 7, 8 and 8.5 pt, at 8 pt
  also sentences without any kerning pair, and two at 9 pt. No simple rule fits these yet: not a size limit, not the
  word count, not kerning (dropped or scaled), not advance widths fitted per glyph or per word to a grid of 96, 120,
  150, 200, 300, 600, 1000 or 1200 per inch, not the hinted widths of GDI or GDI+ (the font has no `hdmx` table).
  The alignment of the same lines follows the measured width (see Alignment). `verify.py` names each of the 18.
- Wrapping, digits at 10 pt (`text-digit-space-wide-10`, `-sweep-10`), in a value without a line break (with one, see
  "Lines of a value that holds a line break"): a first line that ends in a group of digits keeps its last word only in
  a box wider than its measured width: `12 34` and `a1 b2` from 2 mils above it
  (0.144 pt), `1234 5678` from 4 mils, `item 1234` from 1 mil, where `item 12`, `item 1` and `item 12.` keep it at
  their width, as the rule says, and `item abcd` 1 mil below it. The sum of each glyph's advance width to the nearest
  mil (and the kerning) gives the threshold of `12 34`, `a1 b2` and `1234 5678` exactly, and lies 0.047 to 0.049 pt
  above it for the five lines that start with `item`: no rule found. At 8 pt (`text-digit-space-sweep-8`) the lines of digits keep it in a box narrower by
  0.288 and 0.216 pt, the line of letters by 0.072, as "Repeated glyphs at 8 pt" says; their space stays at the end
  of the line though the line then ends past the box.
- A partial rule for lines with digits, not a rule: take each glyph's advance width to the nearest mil, add the
  kerning, and the line keeps its last word when that sum is not more than the inner width to the nearest mil. It goes
  both ways for digits: a digit of 1160 units is 80.56 mils at 10 pt, taken as 81 (wider), and 64.44 mils at 8 pt,
  taken as 64 (narrower), about 0.03 pt per digit. It agrees with 8 of the 15 lines of the two sweeps and
  `text-digit-space-wide-10`: every line that does not start with `item` at both sizes, and `item 12345678` at 8 and
  at 10 pt; it lies one mil too wide for `item abcdefgh` (at both sizes), `item 12`, `item 1`, `item 1234`,
  `item abcd` and `item 12.`. `item 12345678` and `total 1250.50` at 10 pt are never kept in their sweep (it ends
  0.1 pt above the measured width), so there the rule meets only a lower bound (the line is cut up to 68.544 and
  59.904, the rule says 68.688 and 60.120), not a bracket.
  It gives all six thresholds of `text-digit-space-end-8` and `-10` (one word: `AB12CD3456` 49.680 and 62.568,
  `AB12CD345E` 49.680 and 62.496, `1234567890` 46.080 and 58.320, at 8 and 10 pt); three of these brackets are two
  mils wide (`1234567890` at 8 pt, cut at 45.936, kept from 46.080; at 10 pt 58.248 and 58.392; `AB12CD345E` at
  10 pt 62.424 and 62.568), the other three one mil. The two 8 pt lines `AB12CD3456` and `AB12CD345E` rest on a tie:
  Lato's `D` is 1521 units, exactly 84.5 mils at 8 pt; taken away from zero, as everywhere in this folder, it gives
  49.680, where half to even would give 49.608, a width at which the case cuts both words. Measured once with the advances
  that GDI gives at 1000 per inch, hinted, with each kerning pair to the nearest mil (not repeatable from this
  folder), the rule decides 784 of the 791 boxes of the two digit sweeps and `-wide-10`, missing seven boxes of the
  `item` lines at 10 pt by one mil, but only 20 of the 162 sweeps of `t2-size-*` (the rule above: 99) and 15 of the 20
  of `t2-glyphs-8-*`. `verify.py` holds the whole-mil sum to the 14 lines it gives and to the 7 it misses, by how much.
- Wrapping over the size (`t2-size-*`, two sentences without digits, 6 to 14 pt by 0.1 pt): the rule holds in 99 of
  162 sweeps. In the other 63 the line keeps its last word in a box narrower by a whole number of mils:
  1 mil in 30, 2 in 18, 3 in 11, 4 in 1, 5 in 2, 6 in 1 (up to 0.43 pt). The difference has no period in the size and
  does not grow with it; it is zero at some sizes for both sentences (6.0, 6.4, 6.5, 6.8, 6.9, 7.2 to 7.5, 9.0, 9.5,
  9.6, 10.0, 10.1, 11.0, 14.0, …) and not at others, and the two sentences differ at the same size. No rule is known;
  `verify.py` holds each of the 63 to its measured width.
- Repeated glyphs at 8 pt (`t2-glyphs-8-*`): `n`, `i` and `o` repeated 2 to 16 times keep the rule, `W` keeps it at 2
  and 4. Two groups of sixteen `W` keep the last group in a box 0.068 pt narrower. Two groups of eight `W` go the
  other way, the only sweep that does: they take two lines in a box 134.316 pt wide, which is half a mil below their
  width of 134.352 and so equals it to the nearest mil, and one line from 134.336. Digits do not keep the rule: `00 00`,
  `0000 0000` and `00000000 00000000` keep their last group in a box 0.128, 0.284 and 0.576 pt narrower, about
  0.034 pt per digit, and 32 digits keep it in every box of the sweep. So at 8 pt the fit test measures a digit
  narrower than its advance width, glyph by glyph, while the alignment does not.
- A space between two groups of digits is a break place like any other (`t2-digits-8`: `1234 5678 9012 3456` breaks
  before `3456` at an inner width of 79.38 pt, then into two groups per line, then one; a group wider than the box is
  cut between digits).
- Break places: a line breaks after a space and after a hyphen, not after a slash, a comma or a no-break space; a word
  wider than the box is cut between characters, filling each line, and a word that does not fit after other words
  first moves to a new line (`t2-breaks`).
- Break places per character (`breaks-*`, `verify.py` checks each), in `aaaa` c `bbbb` | `1111` c `2222`: the line
  ends after `!`, `-`, `?`, `|`, `}`, the en dash, the em dash, the soft hyphen, the zero-width space and the tab, in
  both; before `(`, `[` and `{` in both, and before `$`, `%`, `+` and `\` between letters only; nowhere at `"`, `#`,
  `&`, `'`, `)`, `*`, `,`, `.`, `/`, `:`, `;`, `<`, `=`, `>`, `@`, `]`, `^`, `_`, `` ` ``, `~` and the no-break
  hyphen, nor at `$`, `%`, `+` and `\` between digits: there the word is cut between characters, filling the line.
  With a space after c the line always ends after the space. Lato has no no-break hyphen: the reference measures and
  draws it as Lato's missing-glyph box (glyph 0, 1063 units: 5.315 pt at 10 pt, where a hyphen is 3.715), so the
  line holds one character less before the cut (`breaks-*-no-break-hyphen`: `aaaa`, the box, `b`; `verify.py` derives
  the cut from that width). A word wider than its box is cut where the line is full; at a hyphen or a soft hyphen
  inside it the line may end there instead (`breaks-long-words`: `Extra-|ordinaryword|length`,
  `Extra-|ordinary-|wordlength` in 60 pt).
- A soft hyphen counts as wide as a hyphen, inside a line and at its end: a line ends at a soft hyphen only when the
  text up to it plus a hyphen fits; else the word is cut, and the soft hyphen starts the next line
  (`breaks-soft-hyphen-widths`: `Extraordinary` is 59.33 wide, with the hyphen 63.045: at inner widths 60, 61.5 and
  63 the lines are `Extraordinary` and soft hyphen `wordlength`, at 64.5 `Extraordinary` soft hyphen and
  `wordlength`; `Extra-ordinary-` needs 66.76: at 64 and 65.5 the line ends at the first soft hyphen, at 67.5 at the
  second; `verify.py` predicts every line).
- A soft hyphen prints as a hyphen, at the end of a line and inside one (`breaks-long-words`, `text-soft-hyphen-inside`:
  `Extra` soft hyphen `ordinary` is drawn 63.094 wide, with the hyphen glyph, where `Extraordinary` is 59.584).
- Kerning stops at a text run: a line of several runs is as wide as the sum of its runs, each measured on its own
  (kerned inside the run) to the nearest mil, also when the runs have the same font and style (`text-kern-runs`: `AV`
  as one run of 14 pt 18.216 wide, as two runs 19.008, the pair's 0.792 not taken).
- Spaces: spaces stay where they are: two spaces stay two, the spaces at a break stay at the end of the line, leading
  spaces indent, and a trailing space counts in the width that a right or centre alignment places (`t2-breaks`).
- A space at a wrap, in a value without a line break: the first space after the line's last word stays at the end of
  the line, whatever character stands before it (a digit, a letter, a full stop, a comma, a closing parenthesis, a percent sign), even when the box
  has no room for it; it is drawn and counts in the width a right or centre alignment places, and the next line starts
  without it (`text-digit-space`: `item 12 boxes`, `12 34 56`, `a1 b2 c3`, `on 15/03/2026 shipped` and `total 1250.50 kg`
  wrap like `item boxes twelve`; right-aligned, `item 12 ` starts 2.512 pt left of the content box when the box has
  0.05 pt to spare, and 1.448 pt right of its left edge with 4 pt to spare, where the space takes 2.56). Each further
  space stays at the end of the line only when it starts inside the content width, however little of it is inside;
  the first that does not starts the next line, with the spaces after it, and that line is then that much wider
  (`item 12  boxes` and `item boxes  twelve`, two spaces: with 0.05 pt to spare the lines are `item 12 ` and ` boxes`,
  with 4 pt `item 12  ` and `boxes`; after a digit and after a letter alike). `text-space-further` tells "starts
  inside" from "its middle lies inside" and "it ends inside": with the second space starting 0.2 pt outside (a spare
  of 0.92 space widths) it starts the next line; starting 0.2 pt inside (1.08), with its middle 1.08 pt outside, it
  stays, and so it does at 1.42, 1.58 and 1.92. Three spaces (`item 12   boxes`, `item boxes   twelve`): with 0.05 pt
  to spare one stays and two start the next line; with 1.08 and 1.92 space widths two stay and one starts it; from
  2.08 on (the third starting 0.2 pt inside) all three stay; left, right and centre aligned alike.
  A line of spaces only wraps by the same rule, space by space (`text-space-only-lines`: `a`, 40, 200 or 1,000 spaces
  and `b` in growing boxes 100 wide, an inner width of 96, a space 2.56): the first line holds `a` and 36 spaces (the
  36th starts at 94.570, inside; the 37th would start at 97.130), each further line 38 spaces only (the 38th starts at
  94.720), and `b` ends the last line after the rest (4, 12 and 14 spaces); no space is dropped and every line counts in
  growth: 2, 6 and 27 lines, boxes 32.368, 89.104 and 386.968 high. With a line feed in front the lines are the same
  below an empty first line (46.552, 103.288 and 401.152 high).
  A word that ends in a digit, one space and a word of letters (`text-digit-space-end-8`, `-10`: `AB12CD3456 boxes`,
  and `AB12CD345E boxes` and `1234567890 boxes` beside it, left aligned, in boxes from 0.1 pt more than the word and
  its space down to 0.1 pt less than the word without its last glyph, by 0.1): while the word fits, the space stays at
  the end of the line, also where it passes the content width by less than its own width, and the next line starts at
  the content's left edge with `boxes`; once the word does not fit it is cut between characters. A digit, a letter
  and a word of digits only do the same; only where the word stops fitting differs (see the partial rule under
  Wrapping). The same sweep, measured once with Arial, a font of the machine, gave the same: the space stays at the
  end of the line in every box where the word fits (not repeatable from this folder). In a page header and a page
  footer the same holds (`text-digit-space-header-8`, `-10`, `text-digit-space-footer-8`, `-10`: `item twelve
  AB12CD3456 boxes` and `item twelve AB12CD345E boxes` in boxes with room for three lines, line 2 the second word):
  while that word fits, its space stays at the end of line 2, also where it passes the content width by less than its
  own width, and line 3 starts at the content's left edge with `boxes`; at 8 pt the word is kept in a box 0.152 pt
  narrower than its measured width and cut at 0.252, at 10 pt kept from 0.26 pt wider and cut at 0.16, as in the body; Arial, measured once in the header and the
  footer, gave the same (not repeatable from this folder). `verify.py` checks every wrap of the eleven space cases
  (2,688) and the start of every line by the alignment rule with its spaces at either end; 43 of
  the 5,842 starts lie one mil off, right or centre aligned (17 of them centred lines of `text-space-further`), with no
  rule found (the widths of the boxes as single-precision numbers would leave 20 of the first 26; neither the inner
  width, the line's width nor half the free width to the nearest mil first fits the centred ones); it lists them. In
  these cases, whose values hold no line break, no space is sent to the next line by a digit before it: what a digit
  changes is where the line ends (see "Wrapping": digits at 10 pt). In a value that holds a line break a digit does
  send it there (see "Lines of a value that holds a line break").
- A space before a line break is drawn at the end of its line and counts in the width of a right-aligned or centred
  line (`text-digit-space`: `item 12 ` and `item boxes ` before `vbCrLf`, right-aligned in 120, end at the content's
  right edge with their space; after a digit the space is a text of its own in `lines.txt`: `item `, `12`, ` `, as
  the value holds a line break (see the next but one bullet); `text-trailing-break`: `one ` right-aligned).
- Line breaks: a line feed and a carriage return with line feed start a new line, both from an expression (`vbLf`,
  `vbCrLf`) and in the value itself (`LiteralBreak` holds `&#10;`, `LiteralCrLf` holds `&#13;&#10;`); two `vbCrLf`
  make an empty line; one at the end adds an empty last line, which counts in growth as any line (`text-trailing-break`
  and `-crlf`: a growing box designed 20 whose value ends with `vbCrLf`, a literal carriage return and line
  feed, or whose data value ends with a line feed or with a carriage return and line feed is 32.368 high, two lines,
  and with two breaks 46.552, three, as is `"one" & vbCrLf & "two" & vbCrLf`; the boxes under them move by the
  rule of one page, by the lowest new bottom of the boxes above less their lowest designed bottom, in any column: Under1
  under `Text1` (32.368) moves 26.552, not 12.368, to 76.552, because `Text2` and `Text3` in the same row end at
  46.552; the second row moves 26.552 with it, and Under6 under the unchanged `Text6` moves 38.920 (26.552 and 12.368,
  because `Text5`, `Text7` and `Text8` beside `Text6` grow by 12.368); table rows holding `one` with a line feed,
  without, with a carriage return and line feed, with two of each, and `one` line feed `two` line feed are 32.368, 20,
  32.368, 46.552, 46.552 and 46.552 high); a lone carriage return (`vbCr`) breaks nothing and takes
  no width; a tab prints as one space (`t2-breaks`). A value that ends in `vbLf` is outside the reader's subset,
  so no case ends an expression with it; a data value that ends in a lone line feed is there
  (`text-trailing-break`: `Text4` and the first table row hold `one` and a line feed), and a literal lone line feed at
  the end of a value is not measured. The cases write every carriage return and line feed in a value as
  a character reference, and `.gitattributes` keeps the folder in LF, so that no checkout changes a value.
- Lines of a value that holds a line break (`text-break-*`; `verify.py` checks every piece, start, fit, cut and space):
  - Pieces: every line of such a value that holds a digit is written as several texts: each number is one text, and so
    is each text between numbers, its spaces included (`text-break-pieces`: `item twelve AB12CD3456 boxes` as
    `item twelve AB`, `12`, `CD`, `3456`, ` boxes`; `item 12.5, (34) 56% x-7 AV` as `item `, `12.5`, `, (`, `34`,
    `) `, `56%`, ` x-`, `7`, ` AV`; `12 34 56` as `12`, ` `, `34`, ` `, `56`). A number is digits with one full stop,
    comma, slash, colon, hyphen or non-breaking space between two digits, and with the signs `#`, `$`, `%` and the euro
    sign before or after them; a minus or plus sign before digits, a bracket, a space between digit groups, and a full
    stop or comma after the digits stay outside it, as far as the cases go (`text-break-number-pieces`, after a line
    feed: `1,250`, `1,250.50`, `1.250,50`, `12:30`, `2026-03-15`, `$12`, `12$`, the euro sign before and after 12, `#12`
    and 1, a non-breaking space and 250 are one text each; `-12 +12 x -12` is `-`, `12`, ` +`, `12`, ` x -`, `12`;
    `(12)` is `(`, `12`, `)`; `1 250` is `1`, ` `, `250`; without the break each line is one text). It does not matter where the break
    stands: at the start, after a first line, after two breaks, or after the line (the value's first line, with a
    later break) give the same pieces. A line without a digit (`item twelve abcdef boxes`) and a line that is one number
    (`1234567890`) stay one text, and so does every line of a value without a break.
  - Widths: each piece starts where the one before it starts plus that piece's width to the nearest mil (kerned inside
    the piece), and a right or centre alignment places the line by the sum of those widths (`text-break-pieces`:
    `item twelve AB12CD3456 boxes` right-aligned in 300 starts at 498.224 with a break and at 498.152 without, one mil
    narrower; `12 34 56` at 602.048 against 602.120, one mil wider; 450 of 450 starts of the case's 180 lines).
  - Spaces: in such a value a space after a number starts the piece after it. The first space decides: when it does
    not fit (the line's width and the space's width, each to the nearest mil, beyond the inner width to the nearest
    mil) the line ends after the number and the next line starts with all the spaces (`text-break-digit-space-end-8`:
    `AB12CD3456`, 49.896 wide, keeps its space at an inner width of 51.904 and starts the next line with it from
    51.804 down to 49.804; `1234567890` at 48.348 and from 48.248; at 10 pt 64.880 and 64.780, 60.660 and 60.560;
    `text-break-digit-space`: two spaces after `item 12` both start the next line with 0.05 pt to spare). When it
    fits, it stays, and each further space stays when it starts inside the inner width, as in a value without a break
    (`text-break-digit-space`: both of two spaces stay with 4 pt to spare, the second ending past the box;
    `text-break-space-further`, three spaces after `item 12` after a line feed: with 0.05 pt to spare all three start
    the next line, where `item boxes` keeps one; with 1.08, 1.5 and 1.92 space widths two stay and one starts the
    next line; with 2.08, 2.5 and 3.08 all three stay; `item boxes` the same from 1.08 on). After a letter, also one after digits
    (`AB12CD345E`), and after a full stop, a comma or a closing parenthesis after digits (`item 12.`, `item 12,`,
    `item (12)`) the space ends the piece before it and keeps the rule of a value without a break; a percent sign
    after digits belongs to the number, so `item 12%` sends its space on. A moved space counts in the width of the
    line it starts and not in the line before: right-aligned in 33.675, `item 12` starts at 192.080 and ` boxes` at
    197.768; centred lines follow the same widths, 18 of them one mil off as without a break (listed).
  - Fit: the line keeps its last word when the inner width to the nearest mil holds the sum of its pieces' widths to
    the nearest mil, where a last piece that is a number after a space counts each glyph's width to the nearest mil
    (and the kerning) (`text-break-fit-10`, after a line feed: `AB12CD3456`, `AB12CD345E` and `1234567890` from
    62.280, 62.280 and 58.032, the sum of their pieces; `item 12`, `12 34`, `total 1250.50` and `on 15/03/2026` from
    33.696, 25.848, 59.976 and 69.552, 1, 1, 3 and 4 mils above it). Without the break the same lines need 62.568,
    62.496, 58.320, 33.624, 25.920, 60.048 and more than 69.552 (never kept in the sweep), so a word that ends in
    digits fits up to 0.29 pt narrower after a break; `item abcd`, without a digit, needs 42.840 in both. At 8 pt, as
    without a break, there is no simple rule: `AB12CD3456` is kept from 49.824 (the sum of its pieces is 49.896) and
    `1234567890` from 46.080 (46.368, the sum of its pieces; 46.080 is the sum of its glyphs' widths, each to the
    nearest mil), and `AB12CD345E` is cut at 49.752 and kept from 49.896, a bracket of two mils that holds the sum of
    its pieces, 49.824; `verify.py` lists the two. A word that does not fit is cut after the most pieces whose widths,
    each to the nearest mil, add up to no more than the inner width to the nearest mil, and the next line starts with
    the rest (`AB12CD` and `3456 boxes`, `AB12CD345` and `E boxes`): at 8 pt `AB12CD345E` is cut to `AB12CD` at 45.072
    and to `AB12CD345` from 45.216, the sum of `AB`, `12`, `CD` and `345` (the sum of the glyphs, 45.072, would keep
    `AB12CD345` at 45.072); at 10 pt to `AB12CD` at 56.448 and to `AB12CD345` from 56.520 (the glyphs give 56.736).
    A number alone is cut between characters, after the most characters whose glyph widths, each to the nearest mil,
    and kerning add up to no more than the inner width to the nearest mil (`text-break-digit-space-end-10`:
    `12345678` and `90 boxes` up to 52.344, `123456789` and `0 boxes` from 52.488, the glyph sum of `123456789`; its
    width, 52.200, would keep it at 52.344); at 8 pt `123456789` is kept in the narrowest box, 41.616, which its glyph
    sum (41.472) allows and its width (41.760) would not, so 8 pt gives only that lower side. The whole number fits
    by its width (58.032 at 10 pt), not by the sum of its glyphs (58.320). Both rules give every cut box of the
    `text-break-*` sweeps: 864 of 864 words of pieces (475 at 8 pt, 389 at 10 pt; the glyph sums miss 11) and 332 of
    332 numbers alone (132 and 200; their widths miss 9). In a value without a break the 418 cut boxes of these words
    (`text-digit-space-end-*`, `text-break-fit-10`) are cut between characters (`123456789`, `AB12CD345`, `AB12CD34`),
    not at pieces.
  - Where: the same in the body, in a table cell (detail rows from a data value), in a page header and in a page
    footer (`text-break-digit-space-header-8`, `-footer-8`: the brackets of the body, the space at the end down to
    51.904, on the next line from 51.804, the word cut from 49.704), and for a line feed in a constant, `vbCrLf` in an
    expression and a line feed in a data value alike (`text-break-digit-space-places`: every `Next` box with a break
    moves the space, every `End` box and every box without a break keeps it).
  - The earlier digit sweeps (`text-digit-space-*`, `text-space-further`) hold no line break in their values and keep
    the rules stated for them; the `Break` rows of `text-digit-space` hold one and are written in pieces.
- Line height: baseline to baseline is usWinAscent × size / unitsPerEm to the nearest mil plus usWinDescent × size /
  unitsPerEm to the nearest mil, each part on its own; the first baseline is at the content top plus usWinAscent ×
  size / unitsPerEm to the nearest mil, the sum again to the nearest mil (`t3-lines`: 90 of 90 baselines; 8, 9, 10,
  12, 14 pt give 11.304, 12.744, 14.184, 16.992, 19.8 pt). At those sizes the sum of the two parts to the nearest mil
  gives the same; `t2-wrap-7.5` tells them apart: its two-line boxes have their baselines 10.584 pt apart (116 + 31
  mils), where the sum would give 10.656 (148 mils). The `hhea`
  and `OS/2` typo values (1974, −426, gap 0) play no part.
- Growth: a growing box is as high as its lines times the line height plus the top and bottom padding as given
  (`t3-lines`: 10 pt with padding 2 gives 18.184, 32.368, 46.552 pt).
- Padding: the text starts at the box edge plus the padding, both sides alike; with padding 0 the text starts at the
  box edge (`t4-box`).
- Clip: every textbox draws its lines inside a clip that is its content box (the box less its padding) (`t4-box`).
- `TextAlign` absent (`General`): a number is right-aligned and a string left-aligned (`t4-box`: `=1234.5`, `=42`,
  `=-7` right, `1234.5` as text left). A DateTime and a Decimal are right-aligned, and so is `="12" + 7`; a Boolean,
  a String field holding `1234.5`, `="1234.5"`, a number joined with a string (`& "x"`, `& ""`) and `CStr` of a number
  are left-aligned (`text-align-general`).
- In a table, a cell without `CanGrow` whose text needs two lines leaves its row at the designed height (20) and
  draws the lines by the rule of a box without `CanGrow` (both, the second cut); a row of 8 whose growing cells hold
  an empty string stays 8 high (`text-table-no-grow`, its header row). A detail row of 8 whose growing cell holds an
  empty string or a null stays 8 high, and one holding `x` grows to 18.184 (`text-table-null-row`: rows 8, 8, 8,
  18.184, 8; `verify.py` checks them).
- No `CanGrow`: a line is drawn when its top lies inside the content box, and is then cut at the content box; the lines
  after it are not drawn (`t4-box`: content heights 8, 14, 18 and 26 pt draw 1, 1, 2 and 2 lines of 14.184 pt).
- Faces: bold and italic use the Bold and Italic files; bold italic, which has no file, is the Bold font slanted by a
  text matrix with skew 0.3333 and is measured about a quarter em wider than bold (`t5-faces`, measured widths by the
  alignment rule: 98.424 against 95.976 at 10 pt, 0.245 em; 137.808 against 134.352 at 14 pt, 0.247 em).
- Mixed sizes: each line of a paragraph is as high as the largest line height of the runs on it, and its baseline is
  the largest ascent of those runs below its top (`t5-faces`: 8 pt with 14 pt gives one line 19.8 high; wrapped, the
  first line of only 8 pt text is 11.304 high and the next 19.8).
- The PDF: version 1.3; each face of Lato is embedded as a subset-tagged TrueType font with WinAnsi encoding; some
  texts are drawn by glyph number with a second, Type0 Identity-H font of the same file, whose ToUnicode map lacks the
  ligature glyphs and some others: texts with a ligature, with a no-break space, with a character outside WinAnsi and
  with accented letters (`t2-glyph-path`: `fit office flow`, `alpha beta` with a no-break space, `∞`, `Ééèêë àçñ öüß`;
  also `t2-breaks`, `data-null-decimal`, `t1-width-*`); which texts take that path has no simple rule yet.
  No `TJ`, `Tc`, `Tw`, `Tz` or `Ts` operator appears. Font sizes below 8 pt are written as asked, from 8 pt on 0.001
  below the size asked (`t2-size-*`: 6.0 to 7.9 as asked, 8.0 to 14.0 written as 7.999 to 13.999; 10 pt as `9.999`).

## How the reference places things

Places are read from the fills of the layout cases (`shapes.txt`); "moves" means "is placed lower (or higher) than
designed by". Growth: three lines make a box 26.552 pt higher than its designed 20, five lines 54.92 pt.

### Growing and pushing (one page)

- An item moves down by as much as the lowest bottom of the items above it moved; an item is above it when its
  designed bottom is not below the item's designed top, wherever it lies across the page. Its top is then its designed
  top plus (the lowest new bottom of those items less their lowest designed bottom); with no item above, it stays
  (`verify.py` checks every item of every layout case against this). So:
  - B keeps its gap to a growing A, whatever the gap: 0, 3 and 37 pt all move B by 26.552 (`layout-push-gap-*`).
  - Horizontal place plays no part: B under A's bottom in another column moves by 26.552 too
    (`layout-push-other-column`, `layout-rect-beside` Q); B whose top lies above A's designed bottom (beside A, or
    overlapping it) does not move (`layout-push-beside`, `layout-push-overlap`, `layout-rect-beside` R).
  - Under two growing items B moves with the lower new bottom: 54.92, not 26.552 (`layout-push-two-above`).
  - Under a growing A (bottom 40 → 66.552) and a D that does not grow and ends at 80, B does not move; when A grows to
    94.92, B moves by 14.92, so it keeps its gap to the lowest bottom, D's 10 pt, not A's 50 pt
    (`layout-push-above-fixed`, `-passed`). The same with an overlapping box: C moves by 16.552
    (`overlap-push`).
  - Moves add up along a chain: A moves B by 26.552 and B grows by 26.552 too, so C under B moves by 53.105, and E far
    below C by the same 53.105 (`layout-push-chain-pure`). With a box D that does not grow beside B and ends below B's
    designed bottom, D takes up part of it: C moves by 33.105, B's new bottom 123.105 less D's bottom 90, and E by the
    same (`layout-push-chain`).
- Microsoft's description, "an item moves down to keep its gap to the items that end above it", holds only for the
  lowest of them: the gap to any higher item can shrink (`layout-push-above-fixed`), and an item in another column
  counts as above.
- A box without `CanGrow` keeps its height and moves nothing (`layout-push-no-grow`). A box whose value is empty or
  null keeps its designed height, also when that is less than one line (8 pt), and moves nothing
  (`layout-empty-values`).
- `Hidden` with the constant value `true` (no `=`) on a textbox, a rectangle or a table: the item draws nothing and
  is placed as if shown but without growth: it keeps its designed height and takes part in the rule above with that
  box. So the items under it stay (`layout-hidden-textbox`, `-rectangle`, `-tablix`); a hidden box beside a growing A
  that ends lower than A holds B as a box that does not grow would: B stays at 90 while A ends at 66.552
  (`layout-hidden-fixed-constant`); a hidden box of five lines with `CanGrow` stays 20 high and B under it stays
  (`layout-hidden-grow-constant`).
- `Hidden` by an expression (a value starting with `=`) that gives true, `=True` included: the item is a box of no
  height at the top it would get, and takes part in the rule with that box: its new bottom is that top, while its
  designed bottom still counts in full among the designed bottoms of the items above. So the items under it move up by its
  height (40, 40 and 20 pt: `layout-hidden-*-expression`, `layout-hidden-textbox-true`, `table-hidden-whole-none`); a
  box of five lines grows nothing and B moves up by its 20 (`layout-hidden-grow-expression`); beside a growing A, the
  hidden box counts with its top (20 on the page): B moves by 66.552 − 80 = −13.448 to 76.552
  (`layout-hidden-fixed-expression`). An expression that gives false, constant or from data, shows the item as if it
  had no `Hidden` (`layout-hidden-textbox-false`, `-data-false`).
- In a table, a row hidden by the constant `true` is left out as one hidden by an expression that gives true is
  (`table-hidden-rows`).
- The body's background fills the printable area of the page (the page less its margins: 20, 20 to 575.276, 821.89)
  in every layout case; all of them have a body smaller than that area (480 wide, 100 to 400 high) and no page header
  or footer (`layout-body-*`). The body's border is four lines 0.5 pt wide, each 0.25 pt inside an edge of the
  printable area (x 20.25 and 575.026, y 20.25 and 821.64), each ending on the lines across it: the border rule below
  with every side on the edge of the printable area (`border-body`). So on one page the body's own height does not
  show.

- An item of no height counts as above an item at the same top when it comes first in the order of top, left and
  definition: it is left of it, or at the same left and defined before it (`layout-zero-height`: Z1 left of B1 at one
  top moves B1 by its growth, 44.737 in all; Z5, defined after Q but left of it, moves Q; Z4 at H's left, defined
  before it, moves H; Z3 and Z6, right of G and R, do not move them). At the same top and left the definition decides,
  also for an item of no height defined after the other (`layout-zero-height-ties`: Z7, defined after J at J's top
  and left, does not move J; of Z8, L and Z9 at one top and left, Z8 moves L and Z9 by its 18.184, Z9 does not move
  L). `verify.py` predicts every top of both cases.
- The drift: a growing textbox whose text needs its designed height or more grows to its text plus about 0.0001 mm
  (0.000283 pt), and so moves every item it pushes by that much; a box that keeps its designed height adds nothing.
  In a chain of boxes designed exactly one line high, each box lies about 0.0001 mm lower per box above it, whether
  it grows or not (`drift-*`: 300 boxes of one line end 0.085 to 0.086 lower, 0.000284 to 0.000288 per box; boxes
  that grow to two and five lines 0.000288 to 0.000312 per box; gaps of 0, 2 and 10.5 pt the same; inside a rectangle
  0.000291; over a page end it carries on: the second chain on page 2 ends 0.034 lower after 119 boxes). Chains of
  200 boxes that keep their designed height do not drift at all: 20 high for one line of 18.184, one line without
  `CanGrow`, an empty value (`drift-tall`, `drift-fixed`, `drift-empty`: every top exact). The drift follows the push,
  not the definition or the neighbours: a chain defined from the lowest box up drifts as one defined from the top
  (`drift-reverse`: 0.057 after 199 boxes), and a column of 60 beside a column of 200 adds nothing to it
  (`drift-two-columns`: both 0.0001 mm per box of their own column; the push takes the furthest of the items above,
  not their sum). Whether the box itself is higher does not show: 0.0003 is below what the PDF writes. No formula
  reproduces every top within 0.001: 0.0001 mm per box that grows to its text holds all 16443 counts, pages, tops and
  heights that `verify.py` checks, tops within 0.0025 (the worst is 0.0021).
- Between table rows a model puts every row top within 0.0021 pt for the tables whose rows grow; it is a model, not a
  law: each row adds its height in millimetres as a single-precision number, plus 0.0001 mm when its text needs its
  designed height or more, and the sum, from the table's top, is kept as a single-precision number. What the cases pin,
  each with what its alternative misses by: single precision (a sum in double precision misses by 0.025), millimetres
  (the same sum in points misses by 0.020), from the table's top (from the page's or the body's top misses by 0.012 in
  `drift-table-offset`), and the 0.0001 mm only on rows that grow (on no row the model misses by 0.062 on the first
  eight tables and by 0.090 with `drift-table-exact-rows`, on every row by 0.111). What they do not pin: the constant
  (about 0.974 to 1.053 times 0.0001 mm stay within the bound; at 0.971 and below `drift-table-exact-rows` misses by
  0.0148, at 0.972 `drift-table-mixed-rows` by 0.0027, from 1.054 to 1.115 `drift-table-exact-rows` by 0.0021 to
  0.0025; and 1.05 gives more of the printed digits), whether the 0.0001 is added before or after the step is made
  single precision, and whether the row height itself is single precision. The model gives the printed digits of only
  768 of the 2,121 tops of the nine first tables and lists, and its misses lean one way (the print about 0.0007 lower
  on tables whose rows grow). Rows of exactly their text add the 0.0001 mm too, so "or more" holds: rows designed
  18.184 holding one line drift 0.094 after 279 rows, 0.000337 pt per row from the end point, 0.000330 fitted over rows
  0 to 178 and 0.000348 over all 280 (`drift-table-exact-rows`: within 0.0011 with the 0.0001 mm, 0.090 off without
  it). Fitted by least squares over rows 0 to 178, rows of two lines drift 0.000319 pt per row (0.000315 from
  the end point) and stop rising at row 179, 2044 mm under the table's top, where the steps of a single-precision
  millimetre number turn coarse (`drift-table`, `drift-table-offset`, `drift-table-one-grows`: a cell of one line beside
  the growing one changes nothing; `drift-list`: list blocks the same); rows of three lines keep rising past it (0.045
  at row 159, `drift-table-tall-rows`), and the model gives that too; rows of two and three lines in turn drift 0.000286
  pt per row (`drift-table-mixed-rows`). Rows of 40 holding two lines add nothing and drift down by 0.014 after 239
  rows, as the model's single-precision steps give (it gives 0.0149, `drift-table-tall-fixed`). A table that starts on page 2
  drifts from its own top as one on page 1 (`drift-table-page-2`: 0.031 at row 100, as `drift-table`). `verify.py`
  checks every top of these nine within 0.0021 (the worst is 0.0020).
- Rows of 20 holding one line are not explained (`drift-table-fixed-rows`): measured against row 0 they first drift up,
  0.002 at row 72 and 0.001 at row 100, then down, 0.001 at row 150 and 0.006 at row 279; the model's steps drift down
  all the way, 0.0012, 0.0023, 0.0040 and 0.009. `verify.py` checks these rows apart, within 0.004 (the worst is
  0.0038).
- The PDF writes each place measured from the page bottom with seven significant digits and at most three decimals, so
  a page higher than 10000 pt shows places only to 0.01: these cases stay below it. Some pages are written 0.001
  higher than designed (6993, 7969, 8250 and the higher pages of these cases; 3000 to 6954, 7588 and 7808 exact), so
  a place read from the page's top can be 0.001 too low on the page: `verify.py` reads the drift chains from the
  page's bottom.

### Rectangles and `ConsumeContainerWhitespace`

- Inside a rectangle the children push each other as in the body (`layout-rect-grow`, `layout-rect-children-push`),
  and a rectangle moves like any item (`layout-rect-beside`).
- Let d be how far the lowest bottom of the children moved (their lowest new bottom less their lowest designed bottom;
  a child hidden by an expression counts as a box of no height at its top). With `ConsumeContainerWhitespace` false
  the rectangle's bottom moves by d. With it true, the rectangle's new bottom is whichever of these lies lower on the
  page: its designed bottom moved by d when d is negative (else its designed bottom), or the lowest new bottom of its
  children. So growth first fills the free space under the lowest child, and a hidden child shrinks the rectangle
  under both settings (`verify.py` checks every rectangle against this):
  - true: `layout-rect-grow`: T2 ends at 96.552 inside 120, the rectangle stays 100 high and U stays;
    `layout-rect-nested`: R3 grows by 24.92 to its child's bottom, R2 and R1 keep their size; `table-list`: a block
    of 60 holding a child that ends at 76.552 becomes 76.552 high; `table-in-rectangle`;
  - false: `layout-rect-grow-consume-false`: 26.552, U too; `layout-rect-nested-consume-false`: all three rectangles
    and U 54.92;
  - a child hidden by an expression, both settings: the lowest bottom of the children moves up by 40, and the
    rectangle with it (`layout-rect-hidden-child-expression`: T3 moves up; `-hidden-last`: the hidden child is the
    lowest itself, so no child moves, but the lowest bottom does: T1 ends at 50, the hidden T2 counts at its top, 60,
    against its designed bottom 100); a child hidden by the constant changes nothing (`layout-rect-hidden-child`).
- So the setting changes only growth: true lets growth fill the free space under the lowest child before the
  rectangle grows, false grows the rectangle by the full amount. On the body it changes nothing visible on one page
  (`layout-body-grow-free`, `layout-body-end-grow`, `layout-body-last-hidden` and their `-consume-false`).

### Tables (one page)

- A table is as wide as the sum of its columns and as high as the rows it prints; its `Width` and `Height` play no
  part, larger or smaller: with columns of 60, 100 and 140 and `Width` 320 or 250, the table and its rows are 300
  wide; with `Height` 70 or 40 over rows of 60, the item under the table keeps its gap to the table's top plus the sum
  of its designed rows (15 under `Height` 70: a gap of 25 pt to the real bottom, `table-geometry`; 35 under `Height` 40:
  15 pt, `table-geometry-small`). An item under a table moves like an item under any other item.
- A cell's textbox is the cell: its background fills the cell, its text lies in a clip of the cell less its padding
  (`table-geometry`: content 22 to 78 in a cell 20 to 80).
- A row is as high as its designed height or as its tallest cell, whichever is higher: a detail row of 18 holding one
  line (18.184) is 18.184 high; a row with a cell of three lines is 46.552 high, and every cell of the row is that high
  (`table-geometry`, `table-grow`, `table-spans`).
- A cell without `CanGrow` in a row that another cell makes higher is as high as the row: its fill, its border and its
  clip (the row less the padding) follow the row's real height, not the designed one, and it draws the lines whose top
  lies inside that clip (`table-cell-grown`: in a row designed 20 and grown to 46.552 the cell of six lines draws
  three, clipped at 42.552, where its designed height would allow two; in the second row, 20.184 high, its clip of
  16.184 draws line 2, whose top lies inside it and whose bottom does not; `verify.py` checks it). A rectangle in a cell
  beside a growing cell follows the row too: its fill is 46.552 high, its box keeps its own place. At a page end the
  same holds with the row's growth there (`page-cell-grown`: the row grows to 60.368, the cell draws its first line on
  page 1 and two on page 2; line 4 starts at the clip's bottom and is not drawn; `verify.py` counts the lines on each
  page).
- The detail row repeats once per data row; with no rows a table prints its header and footer rows only, and the item
  under it moves up by the detail row's height (`table-repeat-0`: 20 pt up; `-1`: as designed; `-4`: 60 pt down).
- A cell spanning n columns is as wide as those n columns (`table-spans`: 100, 150, 250).
- A group with static rows prints its group header and footer once per group, groups in the order of their first row
  (`table-group`: header, then b, a, c, each with its two rows, then the footer).
- A table hidden by an expression that gives true takes no space; with rows the same table prints (`table-hidden-whole-*`).
- A list (one column, one detail row whose cell holds a rectangle) repeats that rectangle per row; inside it the
  children grow and push as in a rectangle, and the blocks follow each other (`table-list`: 60, 76.552, 60).

### Borders and fills

- A `Border` Solid without a width is 1 pt wide and centred on the box's edge. One rule covers the three containers:
  the box of the container an item is in is the body's box (from the top left of the printable area, as wide as the
  body's `Width`), a rectangle's box, or, for a cell, the table's box. When no side of the item lies on an edge of that
  box, its border is one rectangle path. Else it is four lines: each side that lies on an edge of the container's box
  is drawn 0.5 pt wide, 0.25 pt inside that edge, the other sides 1 pt wide on the item's edge; the lines reach
  0.125 pt past the corners, and an end at a cut side stops on that side's line. Shown on every side of a rectangle
  (`border-rect-edges`, `-plain`: a rectangle 120 to 360 by 60 to 200 on the page; boxes on its left, top, right and
  bottom edges and in two corners draw their sides on those edges at 120.25, 60.25, 359.75 and 199.75, 0.5 pt wide,
  with and without a border on the rectangle; the box in the middle draws one rectangle), on every side of a table
  (`table-borders`, `table-borders-plain`: outer cell sides at 30.25, 269.75, 30.25 and 89.75, with and without a border
  on the table; the middle cell one rectangle), and on the body's left, top and right edges (`border-solid`: 20.25;
  `border-body-right`: a body 480 wide cuts at its own right edge, 499.75, not at the printable area's 575.276;
  `border-body-right-full`: a body as wide as the printable area, 575.026); the body's bottom edge does not show on one
  page. The PDF has no clip path for a rectangle or a table (`clips.txt`): the cut is in the line itself. The
  rectangle's and the table's own border is one rectangle path (`border-rect-edges`, `table-borders`). Two cells side
  by side both draw their shared edge, at the same place (`table-borders`).
- A `BottomBorder` alone is one line along the bottom edge, 1 pt wide, from the left to the right edge
  (`border-solid`, `table-borders`). A box that grew has its border around its grown box (`border-solid`).
- The PDF writes the colour names as .NET names them: LightGrey `#d3d3d3`, Green `#008000`, Black `#000000`, Red
  `#ff0000`; the line width 1 (`border-solid`, `fill-colours`).
- A background fills the box exactly, by name, by `#RRGGBB`, and from an expression that gives a name or `#RRGGBB`; a
  rectangle 1 pt or 0.5 pt high without children draws a fill that high, so it works as a rule. An expression that
  gives a text that is no colour draws no fill and gives the warning `rsInvalidColor` (`fill-colours`).

### Images

- `FitProportional` scales the picture to the largest size that fits the box less its padding and puts it at the top
  left, not centred (`image-sizing`: 40 × 20 px in 120 × 30 pt is drawn 60 × 30; in 60 × 60, 60 × 30; 20 × 40 px in
  80 × 40, 20 × 40). `Fit` fills the box less its padding. An image without padding starts at its box's corner
  (`image-sizing`: WideInWide at 20, 20, the box's top left, where a textbox's default padding of 2 would give 22,
  22); padding 5 places the picture 5 pt inside the box, and the border lies on the box. An image moves like any item
  (`image-sizing`: Under).

### Drawing order

- Items are drawn by `ZIndex` (items without one before items with `ZIndex` 1 and more; 0 and negative values were
  not tried), then by their top, then by their left; the order of the definition plays no part: of two overlapping
  boxes without `ZIndex` the higher one is drawn first, under the lower one, even when the lower one comes first in
  the definition (`overlap-order`, from the order of the fills). This holds between items of different kinds too: a
  textbox, a rectangle (drawn with its children before the next item), a table (with its cells) and an image, at one
  top, are drawn from left to right against their definition order, and with `ZIndex` 1 to 4 against their lefts by
  `ZIndex` (`overlap-kinds`, `order.txt`).
- That holds for up to 16 items in one container. The order of more is reproduced exactly by two sorts after each other:
  an introspective sort of the items in definition order by top, then left (an insertion sort when there are 16 or
  fewer, else a quicksort partition on the median of the first, middle and last item, with the parts sorted the same
  way), then an introspective sort of that result by `ZIndex` (absent counts as 0). The second sort keeps no order among
  items of equal `ZIndex`, so past 16 items the order by top and left is lost even when no item has a `ZIndex`: of 17
  boxes at lefts 0 to 16 the boxes are drawn in the order of their lefts 0, 14, 13, 12, 11, 10, 9, 15, 8, 6, 5, 4, 3, 2,
  1, 7, 16, whatever their order in the definition, so the box at left 14, drawn second, lies under the box at left 1,
  drawn fifteenth (`order-many-*`: 36 cases of 16, 17, 40 and 200 boxes, all as the two sorts give them; 17 boxes at one
  place are drawn in definition order, as both sorts leave it so; `verify.py` checks every case). So the visible order
  of overlapping items does go against top and left past 16 items; it never goes against `ZIndex`. The same holds inside
  a rectangle (`order-many-17-left-rect`: the order of 17 above; `order-many-40-mixed-rect`) and for items of mixed
  kinds (`order-many-20-kinds`: textboxes, empty rectangles and rectangles holding a textbox, at lefts 0 to 19, drawn in
  the order of 20 boxes, each rectangle with its child before the next item). Tops are compared finer than 0.0001 mm: 17
  boxes whose tops lie 0.01 pt, 0.001 pt or 0.0001 mm apart, at lefts against that order, are sorted by top, not by left
  (`order-many-17-step-*`).
- A box draws its fill, its text, then its border; a rectangle draws its fill, its children, then its border; the body
  is drawn first (`border-solid`, `order.txt`).
- A table draws each cell's fill and text, cell by cell, then the borders of all cells, then its own border
  (`table-borders`, `order.txt`).

## How the reference breaks pages

Read from the page cases (`page-*`): their fills per page (`shapes.txt`), their lines (`lines.txt`) and their pages
(`pages.txt`). Most print on a page of 300 × 200 pt with margins of 20 pt, so the printable area is 260 × 160 pt; the
`-a4` cases print the same design 641.89 pt lower on A4, where the page end falls at the same place of the design.
"The body height on a page" is H: the page height less the top and bottom margins, less the page header's and the page
footer's `Height` (160 on the small page, 105 with a header of 30 and a footer of 25, 801.89 on A4). `verify.py`
predicts every fill on every page and every line of the textboxes outside tables from these rules (class `Paging`).

### The page and the body

- Page n shows the part of the body from (n − 1) × H to n × H, at the top left corner of the body area (the top
  margin, plus the header's height). The places on the body are those of one long page, found with the rules of one
  page; the page ends add only what this section says. So an item that does not grow lands at its designed top less
  (n − 1) × H: `page-free-below` B at 170 prints on page 2 at 10 below the body area's top, C at 330 on page 3 at 10,
  D at 500 on page 4 at 20; `page-free-below-a4` the same with H = 801.89.
- An item that crosses a page end is not moved: it is drawn on both pages, and the body area cuts it: every page
  draws its body inside a clip of the body area (`clips.txt`, the first clip of each page)
  (`page-free-cross`: X from 140 to 180 is drawn on page 1 from 160 to 200 on the page, cut at 180, and on page 2 from 0
  to 40, cut at 20; Y, 10 under X, prints at 190 − 160 = 30 on page 2 and keeps its gap). The same for a rectangle
  (`page-rect-cross`), a rule (`page-rules`: a rule 1 pt high from 159.5 shows 0.5 pt on each page; from 159 and 158.5
  on page 1, from 160 on page 2), a list block and a table row's fills (below). Each page draws the item's box as far
  as that page knows it, which differs only beyond the cut: a box cut once is drawn at its final height on both pages
  (`page-tall-text`: 298.024), a box cut twice at its height so far (`page-tall-text-low`: 288.944 on page 1, 292.888
  on pages 2 and 3), a split table row at its height before the move on the page it starts on (`page-table-rows`: 20
  on page 1, 28 on page 2). Its border is drawn with the box, so its top side shows on the first page, its bottom side
  on the last, its other sides on every page, and no line marks the page end (`page-tall-text`).
- Text lines move. A line of a textbox whose bottom would pass a page end by half a mil (0.036) or more starts at
  that page end, at the top of the next page (no padding there: its baseline is 11.16 below the body area's top at
  10 pt), and the lines after it follow it. A textbox with `CanGrow` grows by the distance its lines moved: its
  height is the larger of its designed height and its lines plus padding, plus that distance (`page-tall-text`: 20
  lines, 287.68 high, nine on page 1 and
  the tenth moved by 10.344, so 298.024; `page-side-cut`: designed 288, 287.68 of lines, moved 1.976, so 289.976;
  `page-grow-cross`: 74.92, moved 1.264, so 76.184; `page-grow-push`: C, one line of 20 pushed to 155.657, moved
  2.343, so 22.343). That growth moves the items under the box as any growth does (`page-tall-text`: U to 328.024, on
  page 3 at 8.024; `page-grow-push`: D). A textbox without `CanGrow` keeps its height; its lines still move, and those
  whose top lies inside its content box are drawn (`page-no-grow-cut`: X 1 on page 1, X 2 and X 3 on page 2 from the
  top of the body area, cut at the box). Half a mil: `page-line-end` puts twelve one-line boxes 0.01 apart around the
  page end; the bottoms of the lines (top + 2 + 14.184) lie 0.01 before it to 0.1 after it: those up to 0.03 after it
  stay on page 1 (baselines 176.96 and 177.032 on the page), those from 0.04 after it move (baseline 31.16 on page 2,
  the box 14.144 higher). A line's place on the mil grid does not decide it: the box whose line passes by 0.02 has its
  baseline on the next mil (177.032, so the line ends 0.056 after the page end) and stays. `page-line-end-fine`:
  lines passing it by 0.030 to 0.034, 0.0345, 0.035 and 0.0355 stay, by 0.036 to 0.040 move.
- A box cut by two page ends or more is a few hundredths of a point off this rule, with no rule known:
  `page-tall-text-low` (T at 100, moved 1.264 and 3.976 by the rule) is 292.888 high, not 292.92;
  `page-tall-text-long` (40 lines, moved 1.976, 3.976 and 3.976 by the rule) shows the box 573.336, 577.344 and
  581.296 high on its pages, so the second and third moves count 4.008 and 3.952. The lines themselves are where the
  rule puts them. `verify.py` holds the two boxes to their measured height.
- `KeepTogether` true on a textbox, a rectangle, a table or the rectangle of a list cell: an item that crosses a page
  end and, as it would be without page ends, is not higher than H starts at that page end; the items under it move with
  it (`page-free-cross-keep`: X from 140 to 160, Y from 190 to 210, so Z, 300 to 320, lands at the top of page 3;
  `page-grow-cross-keep`: the box of five lines; `page-rect-cross-keep`: R from 100 to 160, its children with it, U from
  230 to 290; `page-table-keep-fits`; `page-list-tall-keep-block`: blocks 2 and 3 to 160 and 320). An item higher than H
  is cut as without it (`page-tall-text-keep`, `-low-keep`, `page-rect-tall-keep`, `page-table-keep-tall`: the same
  prints as without `KeepTogether`). The limit is H plus a fixed allowance between 0.028 and 0.0285 pt, the same at
  every H; 0.01 mm (0.0283 pt) fits it: a rectangle exactly 160 high moves, one 160.5 high does not
  (`page-keep-limit-h`, `-over`); 160.02, 160.025 and 160.028 move, 160.0285, 160.029 and more do not
  (`page-keep-limit-rect-*`); under a header of 30 and a footer of 25 (H = 105) 105, 105.018, 105.019, 105.02, 105.025
  and 105.028 move, 105.0285, 105.029 and 105.5 do not (`page-keep-limit-hf-*`); on a page 840 high (H = 800) 800.028
  moves, 800.0285, 800.029, 800.1, 800.14 and 800.15 do not (`page-keep-limit-tall-*`). So the allowance is not 0.0004
  inch (0.0288 pt: 160.0285 would move) and not relative to H (H × 1.00018, which fits at 160, would refuse 105.028 and
  move 800.1 and 800.14). Whether exactly H + 0.01 mm moves is not shown. The same limit holds for a row, below;
  `verify.py` checks both, the rectangles at the three heights.
- An image moves as an item with `KeepTogether` does, without it: an image that crosses a page end and is not higher
  than H starts at that page end and moves the items under it (`page-image-cross`: 80 × 40 from 140 to 160, B from 190
  to 210); one higher than H is cut and drawn on both pages (`page-image-tall`: 180 high from 20, on page 1 from 40 and
  on page 2 from −120 on the page, B stays at 210). `FitProportional` does the same
  (`page-image-proportional-cross`: the picture, 80 × 40, prints at the top of page 2, B at 210). A table row holding
  a picture in a cell moves to the page end whole (`page-image-cell-cross`: the row from 140 to 160, nothing of the
  table on page 1); in a list block the picture moves to the page end inside the block, which grows by that move (the
  block from 140 to 200, 20 higher, B at 210: `page-image-list-cross`).
- What moves or grows at a page end moves the other items by the rule of one page, as growth does: an item beside it
  (its top above the item's designed bottom) stays, an item under its designed bottom moves, also in another column.
  `page-side-cross`: Z beside X ends at 140 on page 1, V at 170 prints on page 2 at 10; `page-side-cut`: S1, S2 and S3
  beside T keep their places, S2 crosses the page end and is cut. A move by `KeepTogether` (`page-keep-beside`: X from
  140 to 160; B beside it stays at 145, C under it in another column moves from 190 to 210), lines that moved
  (`page-moved-beside`: X grows by 1.264; B beside it stays at 110, C in another column moves from 190 to 191.264) and
  a split table row (`page-row-beside`: the row grows by 8; B beside the table stays at 140, C in another column under
  its designed bottom moves from 200 to 208).
- The body prints on as many pages as its height needs, found like a rectangle's: the smallest n with n × H at least
  its new bottom. With `ConsumeContainerWhitespace` true that is its height or the lowest bottom of its items,
  whichever is lower on the body; with false its height plus how far the lowest bottom of its items moved
  (`page-body-space`: a body 400 high whose one item ends at 20 prints 3 pages; its `-consume-false` copy prints the
  same, as nothing grows there; `page-body-grow-end`: a body 300 high whose last item at 100 grows to 147.104 and
  ends at 247.104 prints 2 pages with true and 3 with false, 300 + 127.104). On every page the body's fill fills the
  body area and its border is four lines 0.5 pt wide, 0.25 pt inside the body area's edges, the bottom one included
  (`page-body-space`); a body left without width (its only item a subreport without rows) draws no fill at all
  (`page-body-sub-no-rows`).
- A body wider than the printable width W prints on pages across, one after the other: page k across shows the part
  from (k − 1) × W to k × W at the left margin (`page-body-wide-little`, 280 wide: two pages, Right from 180 to 280
  on page 1 from 200, cut at 280, and on page 2 from −60 to 40; `page-body-wide-full`, 560 wide: three pages). A
  line of a box that crosses into the next page across is drawn on both, cut there (Right's text on page 2 from
  −57.976).
  A body whose right edge passes the printable width by at most 0.01 mm prints no page across;
  from a little more on it prints a page across. The comparison, as far as the cases show it: each size as written,
  taken to five decimals (half to even), as a single-precision number, times the millimetres of its unit as a
  single-precision number (see the moved edge below for why that order); the printable width is the page less both
  margins, the body's edge the sum of the sizes that make it (its `Width`; an item's left and width; a table's
  columns), each step in single precision; a page across only when the edge passes the printable width by more than
  0.01 mm. In points
  (`page-body-hair-<n>`, by `Width`): 0.0005 to 0.028 and 0.0283 pt print one page, 0.02834, 0.02835, 0.02836,
  0.02838, 0.0284 and up two, so 0.02834 pt, which is 0.0099978 mm and less than 0.01 mm, already prints two: as
  single-precision millimetres 260.02834 pt less 260 pt is more than 0.01. The same bracket when an item's right edge
  passes it (`-item-<n>`) and when a table's columns pass it while its `Width` does not (`-table-<n>`): 0.0283 one
  page, 0.0284 and 0.0285 two, so 0.0004 in (0.0288 pt) does not fit them either. In centimetres (`-cm-<width>`, 18 cm
  printable): 18.000995, 18.00100, 18.001001 and 18.001005 cm print one page, 18.001006, 18.001009 and 18.00102 two:
  18.001005 is 0.01005 mm over and still prints one page, because to five decimals, half to even, it is 18.00100;
  18.001006 is 18.00101. What does not fit: double precision with any tolerance (0.02834 pt prints two pages at
  0.0099978 mm, 18.00100 cm one at 0.01000000000002 mm); the written numbers without the five decimals (18.001001 and
  18.001005 would print two); five decimals half away from zero (18.001005 would print two) or toward zero (18.001006
  would print one); 0.0004 in; 1/36 pt. Whether the last subtraction and the comparison are single or double
  precision the cases do not tell (the sizes being single-precision); `verify.py` takes single precision throughout.
  What each page shows: by `Width` (`page-body-hair-0.029` to `-0.5`, `-cm-18.00102`) the first page has the body's
  fill over the printable width and the box, the page across only the body's fill over the whole printable width,
  nothing of the part past it; by an item (`-item-0.029`) the box is drawn to 280.029 and cut at 280 by the body area's
  clip on page 1, and the page across draws it from −80 to 20.029, so only that 0.029 sliver shows; by a table
  (`-table-0.029`) the table and its second cell end at 280.029, cut at 280, and the page across draws them from −110
  to 20.029, the same sliver. It is the allowance of the keep limit, 0.01 mm. The same comparison judges an edge that
  the body's content moved, as the next paragraphs say.
  The width that decides is the body's right edge after the rules of one page, not its written `Width`: the body
  follows the rectangle's right-edge rule (under "How the reference places subreports", "A rectangle's right edge
  follows one rule"), starting from its reach: the further of its `Width` and its items' written right edges. Let d
  be the rightmost new right edge of its items less their rightmost written right edge; with
  `ConsumeContainerWhitespace` true the body ends at the further of its reach (moved by d when d is negative) and its
  rightmost item's new right edge, with false at its reach moved by d. The older hair cases are the case d = 0 under
  false: by `Width` the reach is the `Width`, by an item or a table's columns (`-item-<n>`, `-table-<n>`, the body 260)
  it is that item's right edge. Only what changes width moves the edge: a subreport whose body (its reach: its `Width`
  or its items' right edges, the further) is narrower or wider than its item, a subreport without rows and a textbox
  hidden by an expression (no width at their left), and a rectangle that holds them. A list that holds such a
  subreport does not: a list of 21 cm whose cell holds the subreport of 21 cm with a body of 19 cm keeps 21 cm (its
  cell's fill is 21 cm, the subreport's body 19) and the body prints two pages (`page-body-sub-in-list`). On a page of 21 × 10 cm with margins of 1 cm
  (19 cm printable) and a body `Width` of 21 cm (`page-body-sub-*`, `page-body-wide-*`, each also `-consume-false` but
  `-wide-text`, `-no-rows-box` and the hair cases, with the same pages under both settings unless said): a subreport item
  of 21 cm whose body is 19 cm prints one page (`page-body-sub-narrows`); with a box under it that ends at 17 cm one
  (`-under-inside`), at 20 cm two (`-under-outside`: the edge is 20 cm); inside a rectangle of 21 cm one
  (`-in-rect`); its body 19.5 cm two (`-body-19.5`); without rows one page that draws nothing, not even the body's
  fill (`-no-rows`; with a box of 6 cm under it the body is 6 cm wide and its fill is drawn, `-no-rows-box`); no
  subreport, a box of 6 cm beside a box from 7 to 21 cm hidden by an expression, one (`page-body-wide-hidden`). An item
  narrower than its subreport's body widens the edge with false only: an item of 10 cm with a body of 19 cm prints two
  pages (`-item-narrow`: the edge 21 cm with true, 30 with false), one of 1 cm two with true and three with false
  (`-item-small`: 21 + 18 = 39 cm), and so does one of 1.5 cm (`-item-1.5`: 21 + 17.5 = 38.5 cm). Content that changes no width leaves the edge at `Width` and prints a page across
  that shows only the body's fill: a box of 6 cm (`page-body-wide-text`; with false the hair cases and
  `page-body-wide-little` already show it), a rectangle of 21 cm holding a box of 6 cm, a table of 12 cm, a line of
  5 cm (`-wide-rect`, `-wide-table`, `-wide-line`). On a narrowed body the fill still fills the body area (19 cm on
  the page of `-wide-hidden`, whose body is 7 cm wide); a border on the body lies on the body area and one on the
  subreport item on its new box (`page-body-sub-narrows`: both left and right sides 0.25 inside the body area, at
  28.596 and 566.679).
  A moved edge takes the same comparison and the same allowance, 0.01 mm, the edge being the sum of the sizes that
  make it. With the item at 21 cm and End ending at 14 cm, well inside the subreport's body, so that only that body's
  `Width` passes the printable width (`page-body-sub-inner-<width>`): 19.00099, 19.000995, 19.0009951 to 19.0009959
  and 19.00100 cm print one page, 19.00101 and 19.00102 cm two; in millimetres, where five decimals keep the excess as
  written, 190.00995, 190.00997, 190.00999 and 190.01000 mm one page, 190.01001 and 190.01002 mm two. So 0.00997 mm
  over prints one page, and the bracket is (0.01000, 0.01001] mm as written: the allowance of a `Width`. An item inside
  the subreport carries the edge the same way (`page-body-sub-end-<width>`: the body 19 cm, End from 15 cm and 4.00099,
  4.0009955 or 4.00100 cm wide, one page each; its right edge drawn at 566.957, as far as the body's of 19.00100 cm).
  In `page-body-sub-hair-<width>` End ends at the body's right edge, written as its left (the width less 4 cm, to five
  decimals) and 4 cm: 19.00001 to 19.00098 cm and 19.000995 cm (End from 15.00099) print one page, 19.00100 and
  19.00102 cm two. 19.00100 prints two not by its `Width` but by End: 15.001 as a single-precision number is
  15.0010004, times 10 it is 150.0100098 mm, and with 40 mm End ends at 190.0100098 mm, 0.0100098 mm over (End's right
  edge is drawn at 566.958, the body's at 566.957). That is why a size is taken as a single-precision number before it
  is multiplied: 15.001 × 10 in double precision, then single, gives 150.0099945 mm and one page. Double precision for
  the edge does not fit (19.00100 cm is 0.0100000000000193 mm over in double and prints one page). Whether the five
  decimals are taken half to even on the written decimal or on its binary value, and whether the comparison is "more
  than" or "at least" 0.01 mm, these cases do not tell. `verify.py` checks the pages of every `page-body-hair-*`,
  `page-body-sub-*` and `page-body-wide-*` case but `-little`, `-full` and `-high` by this one rule, and that each page
  draws one body fill over the body area (none for a body without width).
  A body both wider and higher goes across first: `page-body-wide-high` (400 × 300) prints its top left, top right,
  bottom left and bottom right parts on pages 1, 2, 3 and 4.
- The mil grid of the text origins starts on every page at the top left corner of the body area (`page-hf-flow`: I4
  at 133 on the body prints its baseline at 91.184, 41.184 below the body area's top at 50).

### Rectangles over a page end

- A rectangle's children are placed by the same rules: a child that crosses the page end is cut, or its lines move
  and it grows, and that growth pushes the children under it (`page-rect-cross`: C2 at 150 moves its line by 8 to
  160 and grows to 28, C3 moves from 180 to 188). The rectangle then follows the rule of
  `ConsumeContainerWhitespace` with that growth: true keeps it 120 high (C3 now ends at 208 inside 220), false makes it
  128 and moves U by 8 (`page-rect-cross-consume-false`). When the growth at the page end passes the free space under
  the lowest child, true ends the rectangle at that child (`page-rect-grow-end`: C at 70 grows to seven lines and
  moves its last line by 2.896 to end at 176.184, past R's designed bottom 170; R ends at 176.184 and U moves from 180
  to 186.184), false moves its bottom by the child's whole move (`-consume-false`: R ends at 256.184, U at 266.184).
- A rectangle wholly below the page end prints on the next page with its children at their places less H
  (`page-rect-below`); a rectangle higher than a page is cut, each child on the page its place gives
  (`page-rect-tall`).

### Tables over a page end

- No row moves to the next page by itself: a row that crosses a page end is split as its cells' lines are, and the row
  takes the largest growth of its cells (`page-table-rows`: the detail row at 150 holds a line that moves by 8, so it
  is 28 high and the rows under it move by 8; `page-table-grow`: a row of three lines, 46.552 high at 130, moves its
  second line by 13.816 and is 60.368 high; a row of fifteen lines, 216.76 high and higher than a page, is split
  between lines and is 219.288 high). Groups change nothing: a page end between the two rows of one group, between two
  groups, or inside a group's first row is the same (`page-table-group-inside`, `-between`, `-split`: the row from
  150 to 170 splits to 150 to 178). The header row does not print again on the next page (no `RepeatOnNewPage`). An
  item under the table moves by the table's growth.
- On each page the table draws its own fill and border from the top of the first row it shows there to the bottom of
  the last one, and each cell's border follows the border rule with that box as the table's box; so at a page end the
  outer sides fall outside the body area and no line shows (`page-table-rows`: on page 1 the split row's cells end at
  189.75 with 0.5 pt lines and the table's border at 190, on page 2 they start at 10.25 and 10). Where rows moved to the
  next page, the table's fill leaves the rest of the page empty (`page-table-keep-details-cross`,
  `page-list-tall-keep-block`).
- `KeepWithGroup` `After` on static rows: take the run of static rows with `After` that follow each other and the row
  after the run. When these, as they would lie without page ends, cross a page end (any of them: the header row itself
  too), the run starts at that page end and the row follows it, when together they are not higher than H; when they
  are higher, the run stays and the row after it starts at the page end instead (when it is not higher than H itself).
  `page-table-header-end-keep`: one header row at 130, the first detail row crosses: the table from 130 to 160 (without
  `After` the header row stays on page 1 and the first detail row splits, `page-table-header-end`);
  `page-table-header-second`: two header rows at 110 and 130, only the second with `After`: the first stays on page 1,
  the second moves to 160 with the detail row; `page-table-header-both`: both with `After`: both move, the table from
  110 to 160; `page-table-header-cross`: both with `After` from 150, the first crossing the page end itself: the table
  from 150 to 160, not split; `page-table-header-tall-keep`: a header row at 100 and a detail row of ten lines (145.84,
  together 165.84): the header row stays at 100, the detail row moves from 120 to 160 whole (without `After` it splits,
  `page-table-header-tall`). `After` on the first of two header rows and not on the second is refused when the
  definition is read: "The TablixMember must have the same value set for the KeepWithGroup property as those following
  or preceding the dynamic TablixMember" (`page-table-header-first`). Not tried: a run whose row after it is higher
  than H.
- `KeepWithGroup` `Before` on the footer row changes nothing in these cases: a footer row alone at the top of the next
  page stays alone (`page-table-footer-start`, `-keep`: the detail rows end at 160), and a footer row that crosses the
  page end splits (`page-table-footer-cross`, `-keep`).
- `KeepTogether` on the textbox of a cell keeps its row whole: when the row's box, as laid out without page ends (grown,
  and pushed by what lies above it), crosses a page end and is not higher than H plus 0.01 mm, the whole row starts at
  that page end, all its cells with it, and the rows under it follow; else it splits as without `KeepTogether`. The test
  is the row's box, not the kept cell's lines: it does not matter which cell is kept, whether its lines cross or whether
  any line crosses (`page-cell-keep-one`, `-all`, `-other`: r2 from 150 to 196.552 moves to 160 and is 46.552 high,
  without `KeepTogether` it splits and is 54.552 high, `page-cell-keep-none`; `-other-short`: the kept cell's line ends
  at 156.184, only the other cell's lines cross, the row moves; `-box`: a row of 40 from 130 whose lines end at 148.184
  moves to 160, without `KeepTogether` it is cut and drawn on both pages, `-box-none`; `-growth`: a row designed 140 to
  160 that crosses only when grown to three lines moves; `-pushed`: r2, designed 120 to 140 and pushed to 146.552 by the
  three lines of the row above it, moves to 160, without `KeepTogether` it splits, `-pushed-none`). The limit is that of
  other items: rows of 160, 160.01 to 160.028 and of eleven lines (160.024) move, rows of 160.0285, 160.029 and more
  stay and split (`page-cell-keep-limit-*`, `-lines-eleven`); a row of fifteen lines splits as without
  (`page-cell-keep-tall`). It is the same for a header row and a group header row (`page-cell-keep-header-alone`: the
  header row of three lines from 120 moves to 160; `page-cell-keep-group`: the third group's header row from 150 moves
  to 160), and for a header row with `KeepWithGroup` `After` whose run with the next row is higher than H: the kept cell
  still moves the header row, the next row then follows it and splits (`page-cell-keep-header`), where `After` alone
  leaves the header row to split (`page-cell-keep-header-after`). In both the run of the header row and the next row
  (ten lines, 145.84) is higher than H, so `After` moves nothing at either page end: the next row splits at 320 from
  206.553, or is cut there from 176.185 (its last line passes 320 by less than half a mil); both print three pages. When
  the run fits, `After` acts beside the kept cell: a kept header row of three lines from 120, which crosses, moves to
  160 with the next row (`page-cell-keep-header-fits`), and one from 100, which ends at 146.552, moves to 160 as well,
  because its run with the next row (one line) crosses (`page-cell-keep-header-run`); without `After` that header row
  stays and the next row splits (`page-cell-keep-header-run-alone`). A run that fits ends before the second page end
  after such a move, so what `After` does at a second page end is not shown. A row that moved to the page end with the
  0.024 over H of eleven lines does not push the next row: it starts at the next page end, not 0.024 below it
  (`page-cell-keep-lines-eleven`, `-limit-028`). A kept textbox in a rectangle in a list block moves alone to the page
  end inside its rectangle, which grows by that move, and the block with it, as an image does there
  (`page-cell-keep-list`: the textbox from 130 to 160, the block from 120 to 206.552). Without `KeepTogether` its lines
  move and it grows by 13.816 to 60.368, but that growth does not reach its rectangle nor the block: the rectangle ends
  at 176.552 and the block at 180 as without a page end, the textbox is drawn past them, and U under the list does not
  move (`page-cell-keep-list-none`). `verify.py` checks where every crossing row or textbox starts on page 2, the
  height of a moved row, every cell of the row, where the row after it starts, the list's rectangle and U, and the
  pages of the header cases.
- `KeepTogether` on the detail member: when a detail row crosses a page end and it and the detail rows after it are
  together not higher than H, it starts at that page end (`page-table-keep-details-cross`: rows of 20 from 130, the
  second row from 150 to 160 and the four after it with it, the first stays on page 1; `page-list-tall-keep-member`:
  blocks of 120, the second crosses at 160 with the third after it, 240, so it is cut; the third crosses at 320 alone,
  so it moves from 240 to 320). When no row crosses a page end it does nothing (`page-table-keep-details`).
- A list's blocks are cut like rectangles (`page-list-blocks`, `page-list-tall`); with `KeepTogether` on the block's
  rectangle a block that crosses a page end starts at it (`page-list-tall-keep-block`).

### Page header and footer

- The page header lies at the top margin and the page footer ends at the bottom margin, both as wide as the printable
  area; the body area lies between them, on every page (`page-hf-1`, `page-hf-3`: header 20 to 50, body 50 to 155,
  footer 155 to 180). On a last page that the body does not fill, the footer still lies at the bottom (`page-hf-1`).
- Their height is kept on every page, also on a page that does not print them (`page-hf-none-*`: the body area is 50
  to 155 on every page).
- Each of them, with its own two settings: on the first page of a report of two or more pages it prints when its
  `PrintOnFirstPage` is true, on the last page when its `PrintOnLastPage` is true, on every page between always; on a
  report of one page the header prints when its `PrintOnFirstPage` is true and the footer when its `PrintOnLastPage`
  is true (the other setting plays no part). `page-hf-split-2`, `-3` (header first only, footer last only): page 1
  the header, the last page the footer, page 2 of three both; `page-hf-swap-2`, `-3` (header last only, footer first
  only): page 1 the footer, the last page the header, page 2 of three both; `page-hf-first-only-1`: header, no footer;
  `page-hf-last-only-1`: footer, no header; `page-hf-none-3`: both on page 2 only. Where it prints, its own clip
  follows the body's in `clips.txt`: the footer's, then the header's, then one of the printable area.
- Their height is fixed: an item in them is placed and grows by the rules of one page and is cut at the edge of the
  header or footer, and the body does not move (`page-hf-content`: a box of three lines with `CanGrow` in a header of 30
  grows to 46.552 and shows two lines, cut at 50; a box from 10 to 40 is cut at 30 below the header's top; a box in the
  footer is cut at the footer's bottom). A parameter prints (`=Parameters!Title.Value`), an image in a rectangle
  prints. The header's and footer's own fill fills them; their border follows the border rule with their own box
  as the container: four lines 0.5 pt wide, 0.25 pt inside the edges. The mil grid of their text starts at their own
  top left corner (`page-hf-1`: the footer's baseline at 170.192, 15.192 below its top).
- Without `PrintOnFirstPage` and `PrintOnLastPage` a header and a footer print as with both false, as the RDL
  specification gives them: on the page between of three, on no page of one (`page-hf-missing-3`, `-1`).
- `KeepTogether` on an item in a header or a footer changes nothing: an item passing their bottom stays and is cut, a
  growing one grows and is cut (`page-hf-keep`, the same as `page-hf-content`).
- An item that a growing item in a header or a footer pushes is drawn, cut at their bottom, when its new top lies more
  than about 0.028 above that bottom, and left out otherwise; 0.01 mm (0.0283), the allowance of `KeepTogether`, fits.
  In sections of 40, pushed to 34.368, 36, 38, 39, 39.5, 39.9, 39.93, 39.95, 39.96 and 39.97 it is drawn, to 39.9725,
  39.975, 39.98, 39.985, 39.99, 39.999, 40 and 48.552 it is not (`page-hf-push-partial`, `-edge`, `-to-*`, `-at`,
  `page-hf-push`; the new top includes the 0.0003 that a grown box adds). The header's cases alone put the cut between
  0.027 and 0.050 above the bottom, the footer's alone between 0.025 and 0.030; one cut fits both, and the two together
  put it between 0.027 and 0.030. Its text line is drawn only when the line's top,
  under the padding, lies above the bottom: pushed to 36 its line shows, pushed to 38 only its fill does (`verify.py`
  checks these and the two before).
- Each page draws the body first, then the footer, then the header, each with its items before its own border
  (`page-hf-1`, `page-hf-3`, `order.txt`).

### Small things of one page

- `ZIndex` 0 is the same as no `ZIndex`: such items are drawn by their top and their left among each other, before
  items with `ZIndex` 1 (`page-zindex`). A negative `ZIndex` is refused when the definition is read: the schema types
  it as an unsigned whole number (`page-zindex-negative`).
- A textbox without `CanGrow` whose lines pass its box at a page end: see "Text lines move" (`page-no-grow-cut`).

### Where this is not what Microsoft's documentation says

- "An item that fits on a page but not on the rest of the page starts on the next page": only with `KeepTogether`,
  for an image, and for rows held by `KeepWithGroup` `After`. Otherwise a textbox moves its lines and a table row
  splits; every other item is cut and drawn on both pages.
- "KeepWithGroup Before keeps the footer row with the group": not seen (`page-table-footer-*`).
- An item higher than a page is cut at the page end as documented, but a textbox is cut between lines, and the space
  under the last line on a page is added to its height.
- Header and footer have a fixed height, their content is cut, and their height is kept on a page that does not print
  them, as documented; on a report of one page the header follows only `PrintOnFirstPage` and the footer only
  `PrintOnLastPage`.

## How the reference places subreports

Read from the subreport cases (`sub-*`): their fills, strokes, texts and pages, as for layout and pages. "The
subreport's body" is the `Body` of the subreport's own definition, with the `Width` of that definition; "the main
report" is the report the program renders, the parent of every subreport, nested ones included. `verify.py` predicts
every fill and stroke from these rules (class `SubLayout`).

### A subreport in the body

- Only the subreport's body prints, at the subreport item's top left corner: its items at their places on it, its
  fill and its border. Its own page size, margins, page header and page footer play no part (`sub-body-place`: the
  body, 150 × 60, with its fill at 120, 60, the item's corner; the definition's page of 400 × 300 with margins of 30,
  and its header and footer with fills, print nothing), also when that page is smaller than the body
  (`sub-page-own-small`: a page of 180 × 100 with margins of 20, a body of 140 high prints whole on the parent's page).
- The item takes the size of the subreport's body, larger or smaller than designed. Its height is the body's height
  after the body's own items grew and pushed, by the rule of a rectangle with the main report's
  `ConsumeContainerWhitespace`, not the definition's own: a body of 100 whose box grows to end at 76.552 stays 100 when
  the main report says true, whatever the definition says (`sub-consume-inner-false`), and is 126.552 when the main
  report says false and the definition true (`sub-consume-parent-false`); a body whose lowest box is hidden by an
  expression is 80 under both settings of the definition (`sub-consume-hidden`, `-hidden-false`). Its width is the body's `Width`, or the right
  edge of its rightmost item when that lies further out. `sub-body-place`: an item of 200 × 80 holding a body of
  150 × 60 is 150 × 60; `sub-body-high`: 150 × 120; `sub-body-grow`: a box of three lines makes the body 76.552 high;
  `sub-body-wide`: 300 wide; `sub-body-across-narrow`: a body with `Width` 100 whose item ends at 120 is 120 wide.
- That size moves the items under the subreport by the rule of one page, up as well as down (`sub-body-place`: B from
  150 to 130, 20 up; `sub-body-high`: to 190; `sub-body-grow`: to 146.552). It moves the items right of it by the
  same rule turned on its side: an item moves right by the rightmost new right edge of the items that end left of it
  (their designed right edge not right of its designed left edge, at any height) less their rightmost designed right
  edge (`sub-body-place`: C and D from 340 to 290, 50 left; `sub-body-wide`: to 440; `sub-body-across`: the body 100
  wider moves R1, R2 and R4 from 330 to 420, 90, because R3, which does not move, also ends at 330; R1 lies wholly above
  the subreport and moves too; `sub-body-across-narrow`: they stay, R3 holds them). An item whose left edge lies left
  of the subreport's designed right edge does not move across (R5, overlapping it by 10; `sub-body-border`: Sub2 moves
  from 260 to 210 because Sub1 is 50 narrower).
- Only a change of width moves items across, and only a subreport, a textbox hidden by an expression (it has no
  width, see below), or a rectangle or list whose children change width changes width: a table whose `Width` differs from the sum of its columns is as wide as its columns and moves nothing across,
  larger or smaller (`sub-side-table-width`: `Width` 400 on columns of 200 and `Width` 200 on columns of 300; C1 and C2
  stay at 440 and 340).
- A rectangle holding a subreport whose body is wider than the subreport item widens to its rightmost child, and moves
  the items right of it by that (`sub-wide-rect`: the body 250 wide in an item of 100 moves Y inside the rectangle from
  140 to 290; the rectangle ends at 350, not 220, and X right of it moves from 240 to 370). A list widens the same way
  (`sub-wide-list`: blocks and list 260 wide, not 200; X from 240 to 300), and a table column holding a subreport
  widens to a body wider than the column, on every row, and moves the columns after it (`sub-wide-cell`: every
  instance's body is 200 wide in a column of 160; the column is 200 on every row, and the third column moves from 240
  to 280). Instances of different widths in one column: the column takes the widest, on every row
  (`sub-wide-cell-mixed`: a body 200 wide whose item W, 200 to 260, shows only for r2; the column is 260 on every row,
  the bodies 200 but r2's 260; an item hidden in an instance does not widen it). With the main report's
  `ConsumeContainerWhitespace` false, the rectangle's right edge moves by as much as the rightmost right edge of its
  children moved, as its bottom does down the page (all places on the page: `sub-wide-rect-consume-false`: Y moves by
  150, the rectangle ends at 370 instead of 350, X moves from 240 to 390; `sub-wide-rect-apart-consume-false`, where
  the subreport widens by 150, Y moves by 145 and the children's right edge by 130, from 215 to 345: the rectangle ends
  at 350, its designed 220 plus 130, and X moves from 240 to 370; with true, `sub-wide-rect-apart`, it ends at its
  rightmost child, 345, and X moves to 365).
- A border on the subreport item lies on its new box, by the border rule of "Borders and fills" (`sub-body-border`:
  Sub1, 150 × 60 on the body's left edge, four lines with the cut side at 20.25; Sub2 one rectangle from 210, 60 to
  360, 180, around a body higher than the item). A border on the subreport's body is four lines 0.5 pt wide, 0.25 pt
  inside that body's edges: the body is the box that cuts them (`sub-body-inner-border`: 120.25, 60.25, 269.75,
  119.75). With both, the body's lines come first and the item's rectangle after them, on the same box
  (`sub-body-double-border`).
- The subreport is drawn as one item among its siblings, by `ZIndex`, top and left: its body and items, then its own
  border, before the next sibling. A box whose top lies between the subreport's top and its item's top is drawn after
  that item, not between the body and the item (`sub-body-order`: the subreport at 60, its item at 100, X1 at 80 drawn
  after the item; with `ZIndex` 1 on X2 the same). `sub-body-zindex`: X1 at 30 is drawn before the subreport at 40, X2
  at 70 after it and over it; with `ZIndex` 2 against 1 the subreport is drawn after X3, though it lies higher.
- The text inside a subreport lies on the mil grid of the parent's body, not of the subreport's corner
  (`sub-body-grid`: a box at 130.07 starts its text at 132.104, 1557 mils from the body's left at 20; from the
  subreport's corner at 120.05 the grid would give 132.074).
- When every dataset the subreport is given has no rows, it prints nothing, not even its body or its static items, and
  takes no height: it is a box of no height at its top, as an item hidden by an expression (`sub-body-no-rows`: B
  moves 40 up; `sub-nodata-both-empty`: two datasets, both empty; `sub-nodata-static`: a textbox that uses no data
  beside the empty table; `sub-nodata-unused`: an empty dataset that no item uses, beside a textbox). When one of its
  datasets has rows it prints (`sub-nodata-one-empty`, `-first-empty`: the table of the empty one is hidden by
  `=(CountRows() = 0)` and the body shrinks by the rectangle rule, 50 to 30). A subreport without any dataset prints
  (`sub-body-place`). A filter that leaves no row is not "no rows": the body prints and its hidden table takes no
  height (`sub-body-empty`: a body of 40 holding a table of 20 is 20 high, B moves 20 up; with three rows the body grows
  to 60, `sub-body-rows`).
- That box of no height counts as any item in a container: in a list block and in a rectangle the items under the
  subreport move up by its designed height, and the container gets lower by as much, under both settings of the main
  report's `ConsumeContainerWhitespace` (`sub-empty-list`, `sub-empty-rect` and their `-consume-false` copies: the item
  150 × 30 at 30; blocks and rectangle 90 high become 60, the two boxes under it move from 70 to 40 in the block; with
  a row for each key, `-rows`, the item is as high as its body, 20, so they become 80 and the boxes move 10 up). It is
  also a box of no width at its left, and so is a textbox hidden by an expression: an item right of it moves left by
  the rule of one page turned on its side (by the rightmost new right edge of the items that end left of it less their
  rightmost designed right edge). `sub-empty-rect-right`: Q (280 to 330) right of the subreport (120 to 270) moves 150
  left, to 130, as N and P end at 105; `sub-empty-list-right`: in a list block Q moves 50 left, to 230, as M ends at
  220; `layout-rect-hidden-right-item`, no subreport: Q right of a hidden H (160 to 270) moves 50 left, to 230, as M
  ends at 220; the same directly in the body (`layout-body-hidden-right-item`: Q to 230, and X from 350 to 300 right of
  Q) and in each block of a list (`layout-list-hidden-right-item`: Q to 230 in all three blocks; X right of the list
  stays, as the block keeps its column's width). An item that starts left of the subreport's designed right edge does not move across
  (`sub-empty-rect-under`: W from 200 to 300 under the subreport stays). In a table cell the row keeps its designed
  height, with and without rows, beside the other cells (`sub-empty-cell`: rows of 40, a body of 20).
- A rectangle's right edge follows one rule, `ConsumeContainerWhitespace` turned on its side: let d be the rightmost
  new right edge of its children less their rightmost designed right edge; with true the rectangle ends at the further
  of its designed right edge moved by d when d is negative, and its rightmost child's new right edge; with false at its
  designed right edge moved by d. It holds for a rectangle that widens (`sub-wide-rect`: ends at 350, its child;
  `sub-wide-rect-apart`, d 130: the further of 220 and its child at 345, so 345; `-consume-false`: 220 plus 130, 350)
  and for one that narrows, under both settings (`sub-empty-rect`: d −50, the subreport ending at 270 is the
  rightmost child and without it a box ending at 220 is, so 300 becomes 250; `sub-empty-rect-right`: d −150, 360
  becomes 210; `-right-two`, with Z right of Q moving 150 too: 380 becomes 230; `-under`: W still ends at 300, d 0, it
  stays 300; `layout-rect-hidden-right`, no subreport, a hidden H the rightmost child: d −50, 300 becomes 250;
  `layout-rect-hidden-right-item`: 360 becomes 310). The item right of the rectangle moves by as much (X: 380 to 230,
  400 to 250, 320 to 270, 380 to 330). A list block keeps its column's width when its children move left: it widens
  to a wider child but does not narrow (`sub-empty-list`, `sub-empty-list-right`: the blocks stay 300 and 360 wide, X
  right of the list stays at 380). `verify.py` checks these places, and predicts every fill of the `sub-empty-*`, `sub-span-*`,
  `sub-empty-rect-*` and `layout-*-hidden-right*` cases with its subreport layout model. The main report's body
  follows the same rule, and its new right edge, not its `Width`, decides whether it prints pages across (under "How
  the reference breaks pages", "The page and the body": `page-body-sub-*`, `page-body-wide-hidden`).

### Parameters, messages, language

- A parameter takes a constant, the parent's parameter and the parent's first row (`sub-param-values`: `key r2`,
  `key r3`, `key r1`, each with the rows of its key: 2, 3 and 1); a parameter the parent does not give takes the
  subreport's default (`sub-param-default`: `r2`). The subreport's dataset filter on it picks the rows of each instance.
- When the reference cannot print a subreport it prints a message in its place. A declared parameter without a
  default that the parent does not give: "One or more parameters were not specified for the subreport, 'S', located
  at: Values." (`sub-param-missing`); a parameter the parent gives that the subreport does not declare: "Error:
  Subreport could not be shown." (`sub-param-undeclared`); a `ReportName` without a definition: "The subreport 'S'
  could not be found at the specified location Nowhere. Please verify that the subreport has been published and that
  the name is correct." (`sub-name-unknown`). The print does not fail; it gives the warning
  `rsWarningExecutingSubreport`, and for the missing parameter and the missing definition also
  `rsErrorExecutingSubreport` with the reason (`warnings.txt`).
- The message is Helvetica 10 pt (not embedded), from the item's left edge on the mil grid without padding; its first
  baseline lies 9.072 (126 mils) below the item's top, to the nearest mil, and its lines 11.16 apart. It wraps to the
  item's designed width, and the lines whose top lies inside the item's designed box are drawn, cut by a clip of that
  box; the item keeps its designed size, whatever the size of the message (`sub-msg-sizes`: an item 120 × 20 shows two
  lines of the message, an item 300 × 100 three, with B under them not moved). In a
  table cell the message lies in the cell, and the row keeps its designed height (`sub-msg-cell`: rows of 30 show three
  lines each).
- A subreport whose definition has no `Language` formats with the main report's, not with the thread's culture nor
  with that of a subreport holding it; one with a `Language` of its own uses that; a main report without `Language`
  formats as en-US (`sub-language`: thread de-CH, main report nl-NL: 1234.5 with `n2` prints `1.234,50` in the main
  report and in the subreport without `Language`, `1,234.50` in the one with en-US; `sub-language-nested`: a subreport
  without `Language` inside one with en-US prints `1.234,50`; `sub-language-none`: `1,234.50` in both).

### Table rows and list blocks

- In a table cell the subreport's body prints at the cell's top left, and the row is as high as the larger of its
  designed height and that body: rows of 30 whose instances hold one, two, no and one three-line row are 30, 40, 30
  and 46.552 high, and every cell of the row takes that height (`sub-table-rows`). A body narrower than its cell keeps
  its own width (150 in a cell 160 wide); a wider one widens the column (see above). An empty instance (no row after
  its filter) prints nothing. A border on the subreport in a cell lies on the cell's box, not on the body, on every
  row, the empty ones too, and follows the border rule with the table's box (`sub-table-rows-border`: 80 to 240, the
  right side at 239.75).
- In a list block the subreport is a child of the block's rectangle like any other: it pushes the child under it, and
  the block follows `ConsumeContainerWhitespace` (`sub-list`: M moves by 20 under an instance 40 high; blocks 60, 70,
  60 and 76.552 high; `-consume-false`: 60, 80, 60 and 86.552). An empty instance moves nothing up, because N, beside
  it, ends as low as the subreport's designed bottom.
- A subreport holding a table prints one table row per data row of its key (`sub-table-rows`, `sub-param-values`).
- In a cell that spans columns, a subreport whose body is wider than those columns together widens the last of them by
  the difference, on every row, and the columns after it and the items right of the table move by as much
  (`sub-span-2-wide`: columns 60, 80, 80, 60, 60 and a body of 200 in a cell spanning 80 and 80: the third column is 120
  wide on the header and footer rows too, the fourth starts at 260, the box right of the table moves 40;
  `sub-span-3-wide`: 260 in a span of 80, 80 and 60, the fourth column 60 becomes 100). It is the last whether it is
  the narrowest, the widest or neither: `sub-span-2-last-widest` (columns 60, 60, 100, 60, 60, a body of 200 over 60
  and 100: the third column 100 becomes 140), `sub-span-3-last-widest` (60, 60, 80, 100, 60, a body of 280 over 60, 80
  and 100: the fourth 100 becomes 140), `sub-span-3-last-middle` (60, 60, 100, 80, 60, 280 over 60, 100 and 80: the
  fourth 80, neither the widest nor the narrowest, becomes 120); the header, detail and footer cells of every column
  follow, and the box right of the table moves 40. A body as wide as the spanned columns or narrower changes nothing
  (`sub-span-2-exact`, `-narrow`). `verify.py` checks every cell of every row and predicts every fill.

### Nesting

- A subreport inside a subreport follows the same rules, one level inside the other: Outer at 0, 30 holds Inner at
  20, 25, whose body of a label and three rows (80 high) pushes U in Outer by 60, so Outer is 130 high and B under it
  moves by 50; Inner gets Outer's `Key` through `=Parameters!Key.Value` (`sub-nested`). The main report's
  `ConsumeContainerWhitespace` was not varied with nesting.

### Over pages

- Only the parent's page counts: its size, margins, header and footer, on every page (`sub-page-master`: a parent with
  a header of 30 and a footer of 25, so H = 105, whose body holds only a subreport with a table of 14 rows: 3 pages,
  the parent's header and footer on each, the rows in the body area of each page; the subreport's A4 page, margins of
  50, header and footer print nothing; `sub-page-own-small`). The table inside the subreport breaks as a table in the
  body does: a row that crosses a page end moves its line there and grows (row 6 by 3, row 11 by 5).
- A subreport in the body that crosses a page end is cut as a rectangle is: it is drawn on both pages and its items
  follow the page rules (`sub-page-cross`: the body from 130 to 190 on pages 1 and 2; `sub-page-tall`: a body of 245,
  higher than a page: its box at 145 moves its line by 13 to the page end, grows and pushes the boxes under it; the
  body stays 245, as its free space takes the growth).
- `KeepTogether` on a subreport is decided by its body as laid out, not by the designed item: when the body crosses a
  page end and is not higher than H, the subreport starts at that page end and the items under it move with it
  (`sub-page-cross-keep`: from 130 to 160, U from 200, where it lies in `sub-page-cross`, to 230; its designed top is
  180; `sub-page-content-cross-keep`: an item designed from 100 to 120, which crosses nothing, holding a body of 80
  that crosses 160, moves to 160). A body higher than H is cut as without it, whether the designed item crosses the
  page end or not (`sub-page-tall-keep`, `sub-page-tall-cross-keep`: the same prints as without `KeepTogether`).
- Subreports per table row: an instance that crosses a page end is split through its own rows, each row moving its
  line as a table row does (`sub-page-rows`: the third instance from 150; its first row grows by 8, so the instance
  is 68 high). With `KeepTogether` on the subreport, the row whose instance crosses a page end moves whole to it, the
  other cells with it, when the instance is not higher than H (`sub-page-rows-keep`: the third row from 150 to 160,
  the fifth from 280 to 320); an instance higher than H is split as without it (`sub-page-rows-keep-tall`: ten rows,
  200 high, from 70; its fifth row grows by 8). The table's fill on a page ends at the last row it shows there.
- A subreport wider than the parent's body widens the body, and the pages go across as for a wide body
  (`sub-page-wide`: a body 400 wide at 20 in a parent body of 240: two pages across, the second showing it from −220).

### Left open

- How a host gives a subreport its data per instance. The program gives every instance the same datasets, whole, and
  the subreport's filter on its parameter picks the rows. A host that runs a query per instance with the parameter
  gives an instance with no match an empty dataset: by the rule above that instance then prints nothing and takes no
  height, where the filter of these cases prints its body. Which of the two a front-end must follow depends on how its
  host gives the data; these cases do not decide it.

### Where this is not what Microsoft's documentation says

- "Only the body of the subreport is rendered": yes. But the definition's `Width`, which the RDL specification lists
  among the report properties that do not apply to a subreport, does apply: it is the subreport's width, unless an
  item lies further right. Its `ConsumeContainerWhitespace` does not apply: the main report's does.
- "Subreports can grow to the size of the body": they also shrink to it, in both directions, and the items under them
  and right of them move up and left by the difference (not documented).
- "Each item moves to the right to maintain the minimum distance from items that end to the left of it": only from the
  rightmost of them, as down the page (`sub-body-across`: 90, not 100), and only when a subreport, a hidden textbox
  or a container whose children do changes width.
- A subreport in a cell: the specification gives it the cell's height; the row grows to the subreport's body instead,
  the body keeps its own width, and a wider body widens the column.
- "Failure to process a subreport results in a text box ... 'Error: Subreport could not be shown'": only for a
  parameter the subreport does not declare; a missing parameter and a missing definition print messages of their own.
- No rows: without a `NoRowsMessage` (outside the subset) a subreport whose datasets all have no rows prints nothing,
  its static items included, and takes no height; a filter that leaves no row is not "no rows" for this.
- Language: the documentation says that without `Language` the machine's locale is used; a subreport without one uses
  the main report's, and a main report without one formats as en-US under a de-CH thread.

## What the reference prints

The text each data case prints is in `measured/<case>.texts.txt`, its warnings in `measured/<case>.warnings.txt`, a
refusal in `measured/<case>.error.txt`. One sentence per rule, with the case that shows it. "Prints nothing" means the
box has no record in `texts.txt`. The expressions of these cases stay inside one subset: field and parameter
references, `First`, `Sum`, `CountRows`, `CStr`, `IIf`, `& + - * / =` (`=` also in a value, not only in `Hidden`),
`Not`, `Or`, brackets, string and whole-number constants, the constant `Nothing`, `vbNewLine`, `vbCrLf`; no unary minus; a table has at most one member with a `Group` (the detail group, or one group
on one field whose children are static rows). Beyond that subset, `data-guessed-values`, `data-currency-key-kinds`
and `data-group-key-*` group on a sum of three or four fields, and `data-guessed-values` hides a box by the constant
`=True`; the engine's reader takes both.

### Values the evaluator guesses (`data-guessed-values`, en-US and `-report-nl-nl`)

- A DateTime against a string that holds a date and a time reads the string in the report language: 14:30:05 on
  2026-03-15 equals `"2026-03-15 14:30:05"` in both languages, `"3/15/2026 2:30:05 PM"` only in en-US and
  `"15-3-2026 14:30:05"` only in nl-NL; the other prints `#Error` ("Conversion from string ... to type 'Date' is not
  valid").
- A null against a true Boolean or a DateTime prints `False`, in either order, a null Boolean, DateTime or String
  alike (`NullBool = Yes`, `NullDate = D`, `NullText = D`); a null DateTime against itself prints `True`. Against a
  false Boolean a null prints `True` (the rule is under "`IIf`, `Nothing`, `Or` and `=` in a value").
- `+` of a DateTime and a string joins them, the DateTime in its default print of the language (`3/15/2026 2:30:05
  PMx`, `x3/15/2026 2:30:05 PM`; nl-NL `15-3-2026 14:30:05x`).
- A Decimal division whose result passes the Decimal range prints a number of seven significant digits:
  Decimal maximum / 0.5 prints `1.584563E+29`, / 0.1 `7.922816E+29` (nl-NL `1,584563E+29`); a Decimal `*` or `+` past
  the range gives 15 digits (see "Types at their edges").
- A numeric string with a tab before or after it reads as the number (`"\t12" + 7` and `"12\t" + 7` print `19`); a
  currency sign before the digits is allowed for the language's own sign only, with or without a space (`"$ 5" + 7`
  and `"$5" + 7` print `12` in en-US and `#Error` in nl-NL, `"€ 5" + 7` and `"€5" + 7` print `#Error` in en-US and
  `12` in nl-NL: `data-guessed-values`, `data-currency-key-kinds`).
- `&h` in lower case reads as `&H` (`"&h1F" + 7` prints `38`); `&H` values are not signed 32-bit: `&H7FFFFFFF`,
  `&H80000000`, `&HFFFFFFFF` and `&H100000000` plus 7 print `2147483654`, `2147483655`, `4294967302` and `4294967303`.
- `Sum` of an Int64 field inside its range is a Double, as `Sum` of Int32 is: 3037000500 and 1 sum to `3037000501`,
  divided by 7 `433857214.428571` (15 digits), times itself `9.22337204307425E+18`; `Sum(Small + Big)` over an Int32
  and an Int64 field prints `3037000504` and divided by 7 `433857214.857143`, a Double too.
- A background colour from an expression that gives a null draws no fill and gives no warning; one that gives `""` or
  `"Transparent"` draws no fill and gives `rsInvalidColor`; the constant `Transparent` makes the definition invalid
  ("The value of the BackgroundColor property for the text box ... is “#00ffffff”, which is not a valid
  BackgroundColor.", `data-background-transparent`).
- A failing expression in a textbox hidden by the constant `true` or by `=True` gives no warning
  (`warnings.txt` names only the shown boxes).
- Group keys of different number types that are equal as numbers are one group: an Int32 1, an Int64 1 and a Double
  1 (the key `=Fields!I.Value + Fields!L.Value + Fields!Dbl.Value` with the other two fields null) print one group of
  four rows, whose `First(Name)` is the first row's. The keys keep their types, as a print shows: plus the Int64
  maximum a Double 1 prints `9.22337203685478E+18`, an Int32 1 and an Int64 1 `9223372036854775808`, a Decimal 1.0
  `9223372036854775808.0`; plus the Int32 maximum the Int32 1 prints `2147483648` (no print tells an Int32 from an
  Int64: both widen past their range) (`data-currency-key-kinds`). Equal as numbers, not as strings: a Decimal 1.0 and
  an Int32 1 are one group, and the group prints its first row's key (`data-group-key-decimal-int32`: `1.0`;
  `-int32-decimal`: `1`). Not every pair of types compares: a group whose keys hold an Int64 and a Double, or a Double
  and a Decimal, in either order, makes the rendering fail ("Cannot compare data of types System.Int64 and
  System.Double."); an Int32 with any of the others, and an Int64 with a Decimal, group (`data-group-key-<first>-<second>`).
- `CountRows()` in the `Hidden` of a table with a filter counts the rows after the filter: with `Kind = "b"` (three of
  six rows), `Hidden` `=(CountRows() = 6)` shows the table and `=(CountRows() = 3)` hides it.
- Parameters (`data-parameter-*`): a String parameter that is not `Nullable` given null, and one that is not
  `AllowBlank` given an empty string, make the rendering fail ("One or more parameters required to run the report
  have not been specified."); both parameters are neither `Nullable` nor `AllowBlank`, so the cases do not tell which
  property refuses. An Integer parameter given `" 12 "` is 12 (`P + 1` prints `13`).
- A dataset filter of a Decimal field against an Integer parameter compares by value: 3 keeps 3 and 3.0, not 3.5
  (`CountRows` `2`, `Sum` `6.0`: `data-filter-decimal-integer`).

### Language and culture

- The thread culture of the case changes nothing: every definition prints the same text under en-US, nl-NL and de-CH
  (`data-format-*-<culture>`, `data-language-report-*-<culture>`, `data-operators-en-us` against `-nl-nl`).
- The format of a printed value, with or without `Format`, follows the `Language` of the text run, else the `Language`
  of the report, else en-US; a `Language` in the style of the textbox changes nothing (`data-language-report-*`).
- A value turned into text or read from text inside an expression (`&`, `CStr`, a string used as a number) follows the
  `Language` of the report, else en-US, and never the text run's: with report language nl-NL, `CStr` of 1234567.891
  prints `1234567,891` even in a text run of en-US, `"1234.5" + 7` prints `12352` and `"1234.5" = 1234.5` prints
  `False` (`data-language-report-nl-nl-*`, `data-operators-report-nl-nl`).
- `NumeralLanguage` nl-NL with `NumeralVariant` 1 or 2 leaves the en-US separators and the digits as they are
  (`1,234,567.89`; `data-format-dates-*`).

### Formats (report language absent, so en-US)

- `n2`, `n3`, `n4` print that many decimals with group separators, `f2` two decimals without; an Int32 or Int64 prints
  its decimals as zeros (`1,234.00`, `1,234.0000`, `1,234,567,890,123.00`) (`data-format-numbers-*`).
- Midpoints go away from zero for Decimal and for Double alike, as `n2` and as `f2`: 2.345 prints `2.35`, 2.355
  `2.36`, 0.125 `0.13`, and -2.345 `-2.35`, -2.355 `-2.36`, -0.125 `-0.13` (`data-format-numbers-*`).
- A `Format` on a String prints the string as it is; on a null it prints nothing (`data-format-numbers-*`,
  `data-format-dates-*`).
- In a date pattern `/` is the date separator of the language and the month names are the language's: `dd/MM/yyyy`
  prints `15/03/2026` in en-US and `15-03-2026` in nl-NL, `MMMM yyyy` prints `March 2026` and `maart 2026`
  (`data-format-dates-*`, `data-language-report-*`).
- Without `Format`: a String as it is (empty prints nothing), a Boolean `True`/`False`, an Int32 or Int64 without
  separators, a Decimal with its own scale (1234.50 prints `1234.50`), a DateTime as short date and long time of the
  language (`3/15/2026 2:30:05 PM`, midnight `1/5/2026 12:00:00 AM`; nl-NL `15-3-2026 14:30:05`), a null nothing
  (`data-format-dates-*`, `data-language-report-*`).
- A Double prints with 15 significant digits, the 15th to the nearest, trailing zeros dropped:
  0.1234567890123456 prints `0.123456789012346`, 123456789.12345679 `123456789.123457`, 2/3 `0.666666666666667`
  (as a field and as `2 / 3`), 0.30000000000000004 and 0.1 + 0.2 `0.3`, 1E20 `1E+20`; `CStr` and `&` print the same
  digits (`data-format-dates-*`).
- `CStr` prints as the default print, but a DateTime at midnight without its time (`1/5/2026`); `CStr` of a null is
  the empty string (`data-format-dates-*`).

### Operators and types (`data-operators-*`)

- `&` joins a null as the empty string, a number in its default print in the report language (`71234.5`; with report
  language nl-NL `71234,5`), a Boolean as `True`/`False`, a DateTime in its default print.
- `+` joins two strings; a String and a number add when the string reads as a number (`"12" + 7` prints `19`) and
  print `#Error` when it does not, in either order (`"abc" + 7`, `7 + "abc"`); a null in `+` counts as 0 or the empty
  string (`7 + null` prints `7`).
- `/` with a Decimal and an Int32 divides as Decimal (1 / 7 as Decimal by Int32 prints
  `0.1428571428571428571428571429`, 28 decimals); every `/` without a Decimal divides as Double (7 / 12 with Int32 or
  Double prints `0.583333333333333`, 15 digits; 7 / 2 prints `3.5`).
- An Int32 result past the Int32 range prints the whole number, without overflow (2147483647 * 2 prints `4294967294`,
  2147483647 * 2147483647 prints `4611686014132420609`, all 19 digits, so not a Double). (2147483647 * 2) / 7, an Int32
  divisor, prints 15 digits (`613566756.285714`), so that product is not a Decimal either: an Int64. The same product
  times a Decimal 1 and then divided by 7 prints `613566756.28571428571428571429`. `Sum` of two Int32 maximums prints
  `4294967294` and divided by 7 `613566756.285714`: 15 digits rule out a Decimal; it is a Double, as every `Sum` of Int32
  (`data-sum-overflow`, `data-sum-kinds`). An Int64 result past its range prints all digits as a Decimal
  (1234567890123 * 1234567890123 prints `1524157875322755800955129`, where a Double would print 15 digits).
- The constant expression `=2147483647 + 1` is refused when the definition is compiled: "[BC30439] Constant expression
  not representable in type 'Integer'" (`data-constant-overflow`).
- Division by zero: a Decimal divided by a zero Decimal or Int32, or an Int32 by a zero Decimal, prints `#Error`, with
  the warning `rsRuntimeErrorInExpression` "Attempted to divide by zero" for that text run; every other pair prints
  `∞`, `-∞`, and `NaN` for zero by zero, the same with report language nl-NL; a null divisor counts as 0
  (`7 / null` prints `∞`).
- `=` compares numbers by value across types (7 = 7.0 = 7 as Decimal = 7 as Int64), strings case-sensitively
  (`"abc" = "ABC"` prints `False`), a null as equal to a null, to 0 and to `""`, a numeric string as a number
  (`"12" = 12` prints `True`); a non-numeric string against a number prints `#Error`; `True = 7` prints `False`; a
  DateTime with a time against a date string prints `False`.
- `Not` negates a Boolean; on a number it works bit by bit (`Not 7` prints `-8`, `Not 0` `-1`), on a null it prints
  `-1`, on a non-numeric string `#Error`.
- Precedence: `*` and `/` before `+` and `-`, those before `&`, `&` before `=`, `=` before `Not`; equal levels from
  left to right (`7 + 2 * 7` prints `21`, `7 & 2 + 7` prints `79`, `7 = 2 & 7` prints `False`, `Not 7 = 2` prints
  `True`, `12 / 2 / 2` prints `3`, `0 - 7 + 3` prints `-4`).
- Keywords, functions, `Fields` and `Value` take any casing (`vbNEwLine`, `FIRST`, `fields!x.VALUE`); line feeds and
  tabs inside an expression are allowed; `""` in a string constant is one quote; a value whose first character that is
  not a space is `=` is an expression (`= 1 + 2` and ` =1 + 2` print `3`); any other value prints as written, leading
  and trailing spaces kept; a tab, a line feed or a carriage return with line feed before the `=` counts as such a
  space (`"\t=1 + 1"`, `"\n=1 + 1"` and `"\r\n=1 + 1"` print `2`: `data-lexical-leading`). Spaces around `!` and `.`
  make the whole rendering fail with an internal error whose innermost exception is a
  `System.InvalidOperationException` with the message "processing" and nothing more (`data-lexical-spaces`).
- An expression that fails prints `#Error` in its own box only; the rendering succeeds with one warning per failing
  text run, naming it (`rsRuntimeErrorInExpression` with the message of the failure; `Sum` of a String field:
  `rsAggregateOfNonNumericData`).

### Aggregates, scopes, groups, filters

- In a table, header and footer rows aggregate the whole table and a detail row aggregates its own row
  (`Sum(Qty)` is the row's Qty, `CountRows()` is 1) (`data-table-scopes`).
- The dataset scope (`"Lines"`) gives the whole dataset in the body, in table header, detail and footer rows and in
  group rows; the table scope gives the whole table in table header and footer rows and in group rows (21 against the
  group's 9); the group scope in a group row gives the group (`data-table-scopes`, `data-table-groups`).
- In the body with one dataset, a field without aggregate prints the first row's value, and `Sum` and `CountRows`
  without scope cover the dataset (`data-body-field`, `data-body-aggregate`); with two datasets a field without
  aggregate is refused (`data-body-field-two`).
- `Sum` leaves nulls out; `Sum` of only nulls (in the body) and of no rows (in the body and in a table footer) prints
  nothing (`& "|"` prints `|`), `First` of no rows prints nothing, `CountRows` of no rows prints `0`
  (`data-table-scopes`).
- `Sum` of Int32 prints a whole number (`21`), of Decimal keeps the scale (`17.60`), of Double prints `4.125`
  (`data-table-scopes`).
- A field times a null field prints `0` in a detail row; `Sum(Qty * Price)` over Int32 quantities and a null Decimal
  price prints `#Error` with the warning `rsAggregateOfMixedDataTypes` (the product of the null row is not a Decimal),
  while `Sum(Qty * Weight)` over a null Double prints `14` (`data-table-scopes`).
- A group (one group on one field, static rows only) prints its rows once per key, in the order in which the key first
  appears in the data (b, a, then the null key); string keys that differ only in case are one group (b holds b, B, b:
  `Sum(Qty)` 9, `CountRows()` 3); Decimal keys 1 and 1.0 are one group, and so are 2 and 2.00; a null key is a group of
  its own (`data-table-groups`).
- In a group row, `First(F)` and a plain `F` both print the value of the group's first row in data order (`b` and `2`
  for the group b, `a` and `3` for a, nothing and `4` for the null key; the Code group of 1 and 1.0 prints `1`)
  (`data-table-groups`).
- A filter with `Equal` compares strings case-insensitively (`Kind = "b"` keeps `b`, `B`, `b`), an Int32 or Int64
  field equals an Integer parameter, and a null parameter keeps the rows whose field is null (`data-filter-table`).
- A dataset filter applies before `Sum` and `CountRows` of the dataset (`Sum(Qty, "Lines")` 9 and `CountRows("Lines")`
  3 in the body and in the table footer); a table filter does not change `Sum(F, "Lines")` (`data-filter-dataset`,
  `data-filter-table`).
- A String parameter against an Int32 field in a filter makes the whole rendering fail ("Cannot compare data of types
  System.Int32 and System.String") (`data-filter-mismatch`).

### Visibility and parameters

- A textbox, a table, a static row or a group row whose `Hidden` is true prints nothing, also when it holds an
  aggregate; `Hidden` `=(CountRows() = 0)` hides only the table without rows; a group row is hidden per group (the
  group a, whose `Sum(Qty)` is 8, prints nothing) (`data-visibility`).
- A `Hidden` that gives a null shows the item (`data-hidden-null`); a `Hidden` that gives an Int32, and a `Hidden`
  that fails, make the whole rendering fail, also on a table row (`data-hidden-integer`, `data-hidden-error`,
  `data-row-hidden-error`).
- An Integer parameter given as "12" is a number: `P + P` prints `24` (a String parameter joins: `givengiven`), and
  `12 / 5` prints `2.4`; a parameter the caller does not give takes its `DefaultValue`; an `AllowBlank` String given
  empty and a `Nullable` parameter given null join as the empty string, and the null prints nothing and equals 0
  (`data-parameters`). A `Nullable` parameter whose default is a null (`<Value xsi:nil="true" />`) and that the
  caller does not give is that null: it prints nothing, `& "x"` prints `x` (`data-parameter-nil-default`).
- A parameter the caller gives but the report does not declare, and a declared one without default that the caller
  does not give, make the rendering fail (`data-parameter-undeclared`, `data-parameter-missing`).

### Data

- A column the report does not declare is ignored; a column of another type than the report declares keeps the type
  it is given: a String "010" in a field declared Int32 prints `010`, `F + F` joins (`010010`) and `F * 2` reads it as
  a number (`20`) (`data-edges`).
- A field the report declares but the data lacks prints nothing, with the warnings `rsMissingFieldInDataSet` and
  `rsErrorReadingDataSetField` (`data-field-missing`); a dataset the report uses but the caller does not give makes the
  rendering fail ("Cannot create a data reader for dataset 'Lines'") (`data-dataset-missing`).
- In a string value a line feed breaks the line, a tab prints as one space, an empty string prints nothing and a string
  of spaces prints its spaces (`data-edges`).

### Types at their edges (report language absent, and nl-NL where the text differs)

Each case but `data-filter-constant-*` and `data-decimal-sum-place` also prints as `<case>-report-nl-nl`. With report
language nl-NL a text differs where the rules name the language: the separators of printed numbers and the dates; and
a string read as a number or a date reads by the language, so the value itself can change (`"1.5" + 7` prints `8.5`
and `22`, `Not "2.5"` prints `-3` and `-26`, `"$5" + 7` prints `12` and `#Error`, `"3/15/2026"` equals the date only
in en-US: `data-numeric-strings`, `data-not-kinds`, `data-date-operators`).

- A Decimal `*`, `+` or `-` whose result passes the Decimal range gives a Double: the Decimal maximum times 2 and the
  maximum plus itself print `1.58456325028529E+29` (nl-NL `1,58456325028529E+29`), half of the maximum plus one, added to
  itself, `7.92281625142643E+28`, and the Double divides as a Double (`2.26366178612184E+28`) (`data-decimal-overflow`).
- A `Sum` of Decimals that passes the Decimal range prints `#Error` in the box that is highest on the page among those
  that use it, with the warning `rsRuntimeErrorInExpression` "Value was either too large or too small for a Decimal";
  every other box that uses the same `Sum` gets the sum of the rows before the row that overflowed, the rows after it
  left out: over 2, 3, the Decimal maximum, 4 they print `5|` and `0.7142857142857142857142857143` (5 / 7)
  (`data-decimal-sum-rows`). The order of the definition does not decide it: in `data-decimal-sum-place` the box
  defined first is placed lowest and prints `5`, the highest box (defined second) prints `#Error`. The form does not
  matter (the plain `Sum` fails in `data-decimal-overflow`, `Sum / 7` in `data-decimal-sum-order`).
- In arithmetic a Boolean true is -1 and false is 0: `F + 1` prints `0` and `1`, `F * 2` `-2` and `0`, `F - F` `0`,
  `F / 2` `-0.5` and `0`; the constant `True + True` prints `-2`. `Sum` of a Boolean field prints `#Error` with
  `rsAggregateOfNonNumericData`, also divided (`data-boolean-arithmetic`, `data-sum-kinds`).
- A DateTime takes no arithmetic: `D + 1`, `D * 2`, `Not D` and `D = 5` print `#Error`, with "Operator '+' is not
  defined for type 'Date' and type 'Integer'", "Operator '*' is not defined for type 'Date' and type 'Integer'",
  "Operator 'Not' is not defined for type 'Date'" and "Operator '=' is not defined for type 'Date' and type
  'Integer'"; `D - D` is a time span and prints `00:00:00`; `D = D` prints `True`. A string against a DateTime is read
  as a date in the report language: `"2026-03-15"` equals midnight of that day in both languages, `"3/15/2026"` only in
  en-US and `"15-3-2026"` only in nl-NL; a string that is no date of the language prints `#Error` ("Conversion from
  string "abc" to type 'Date' is not valid") (`data-date-operators`).
- A null beside a string in `-`, `*` and `/` counts as 0 when the string reads as a number (`null - "12"` prints
  `-12`, `"12" - null` `12`, `null * "12"` `0`, `null / "12"` `0`, `"12" / null` `∞`) and prints `#Error` when it does
  not ("Input string was not in a correct format"), in either order (`data-null-strings`).
- A DateTime's default print is the short date and the long time of the language (en-US `3/15/2026 9:05:07 AM`,
  `12:00:01 AM`, `12:00:00 PM`, `11:59:59 PM`; nl-NL `15-3-2026 09:05:07`, `00:00:01`, `12:00:00`, `23:59:59`);
  `CStr` and `&` print the same, except at exactly midnight, where both give the date alone (`3/15/2026`,
  `[15-3-2026]`); one second past midnight keeps the time (`data-date-prints`).
- A string against a Boolean with `=` is read as a Boolean: `"True"` and `"true"` are true, a string that reads as a
  number is true unless it is zero (`"1"`, `"-1"` and `"2"` true, `"0"` and `"0.0"` false), in either order; `"abc"` and
  `""` print `#Error` ("Input string was not in a correct format") (`data-string-boolean`).
- `Not` on a Decimal, a Double or a numeric string first makes it a whole number, a half going to the even neighbour,
  then works bit by bit: 2.5 gives `-3` (from 2), 3.5 `-5` (from 4), -2.5 `1` (from -2) as Decimal, as Double and as
  the strings `"2.5"`, `"3.5"`, `"-2.5"`; `"4.5"` gives `-5` (from 4), `"5"` `-6`. nl-NL reads `"2.5"` as 25 (`-26`),
  `"3.5"` as 35, `"-2.5"` as -25 (`24`). The Double 1E+20 prints `#Error` ("Arithmetic operation resulted in an
  overflow"), `"abc"` and `""` print `#Error` (`data-not-kinds`).
- A string reads as a number in the report language when it holds digits with any of: spaces around them, a leading
  `+`, group separators (en-US `"1,234"` is 1234; nl-NL `"1.234"` is 1234 and `"1.5"` 15), the decimal separator
  (en-US `"1.5"`, nl-NL `"1,5"`), an exponent (`"1e3"` is 1000), the `&H` hexadecimal form (`"&H10"` is 16), the
  currency sign of the language before or after the digits (en-US `"$5"` is 5 and `"€5"`, `"5 €"` print `#Error`; nl-NL
  `"€5"` and `"5 €"` are 5 and `"$5"` prints `#Error`), brackets or a trailing minus for a negative number (`"(5)"` and
  `"5-"` are -5). `"12abc"`, `""` and `"Infinity"` print `#Error` in `+`, `*` and `=`. The number is a Double, whatever
  its digits: `"12" / 7` prints `1.71428571428571`, strings of 28, 29 and 30 digits plus 7 print
  `1.23456789012346E+27`, `E+28`, `E+29`, and `"12345678901234567890.5" + 7` prints `1.23456789012346E+19`
  (`data-numeric-strings`).
- `Sum` of an Int32 field is a Double, inside the Int32 range and past it: 1 and 2 sum to `3`, and `3 * 2147483647 *
  2147483647` prints `1.38350580423973E+19` (an Int32 or Int64 would give all 20 digits as a Decimal); Int32
  maximum, maximum and 1 sum to `4294967295`, times 1000000000 print `4.294967295E+18` and times itself
  `1.84467440651196E+19`. `Sum` of an Int64 field past the Int64 range is a Double: Int64 maximum and 1 print
  `9.22337203685478E+18`. `Sum` of Doubles is a Double (0.1 and 0.2: `0.3`, divided by 7 15 digits); `Sum` of
  Decimal × Double products is a Double (`4.125`, divided by 7 `0.589285714285714`) and of Int32 × Decimal products a
  Decimal with the scale of the products (`13.50`, divided by 7 28 decimals). `Sum` of a String field, even of numeric
  strings, prints `#Error` with `rsAggregateOfNonNumericData` (`data-sum-kinds`).
- A `Format` that does not fit the type works as a pattern of the value's own type, not as text: `f2` on a DateTime
  is tenths of a second and a 2 (14:30:05.7 prints `72`, 14:30:05 `02`); `n2` on a DateTime prints `n2`; a date
  pattern on a number has no digit in it, so it prints as written, with a minus for a negative number (`MM-dd-yyyy`
  on 12 and 1234.5 prints `MM-dd-yyyy`, on -12 and -1234.5 `-MM-dd-yyyy`; the same for `yyyy-MM-dd`, `MMMM yyyy`,
  `dd/MM/yyyy`); a Boolean ignores every `Format` and prints `True` (`data-format-mismatch`).
- `n2` and `f2` print infinity, minus infinity and not-a-number as `∞`, `-∞` and `NaN` in both languages. A negative
  value that prints as zero loses its minus, as Decimal and as Double: -0.001 and -0.004 print `0.00` under `n2` and
  `f2`, -0.0004 prints `0.000` under `n3`, -0.00004 `0.0000` under `n4`; -0.005 prints `-0.01`; negative zero prints
  `0.00`, and `0` without `Format`. Without `Format` -0.001, -0.004 and -0.005 print as they are (`data-format-edges`).
- `=` compares strings with letters outside ASCII exactly: é = É, ß = SS, ß = ss, i = İ, I = İ, i = I and the dz digraph
  forms all print `False`, é = é `True` (`data-case-folding`).
- A group key ignores case letter by letter, as the upper case of each letter: é and É are one group (2 rows), the dz
  digraph forms ǆ, ǅ and Ǆ are one group (3), i and I are one (2), σ, ς and Σ are one (3), while ß and SS (or ss) stay
  apart and İ stays apart from i and I. Lower case would give other groups: in the simple case mapping of Unicode the lower case of İ is i, and ς stays ς.
  An `Equal` filter, ignoring case, matches more pairs: `="É"` keeps é and É, `="ß"` keeps ß, SS and ss, `="İ"` and
  `="i"` both keep i, I and İ (`data-case-folding`). Neither the report language (absent or nl-NL) nor the thread
  culture (en-US, nl-NL, tr-TR) changes any of these texts (`data-case-folding-*`).
- A filter value without `=` is a String constant: against a String field it compares as a string (`5` keeps `"5"`,
  not `"05"`; `abc` keeps `ABC` and `abc`, ignoring case), against an Int32, Int64 or Decimal field the whole
  rendering fails ("Cannot compare data of types System.Int32 and System.String", `System.Int64`, `System.Decimal`)
  (`data-filter-constant-*`).

### `IIf`, `Nothing`, `Or` and `=` in a value (`data-iif-*`)

Every case but `data-iif-in-sum`, `data-iif-rules`, `data-iif-sum-mixed` and `data-iif-table` also prints as
`<case>-report-nl-nl`; the report language changes only the
separators of the rows whose text run has no `Language`, and the date prints (`3/15/2026` and `15-3-2026`; `0.00` on
a DateTime prints `0.00` in both languages, its `.` a literal).
Fields: A and B per dataset; "Decimal 3" means a Decimal field holding 3, and so on.

- The guards print nothing when the guarded sum is 0, holds only nulls or has no rows, also under `f2`: the box is
  empty, not `0,00`; the second guard prints nothing when either sum is such. Otherwise, over Decimal fields (A 2.00
  and 1.00, B 1.00 and 0.00), the first guard prints `66,67` (`f2`, run language nl-NL), `66.67` (en-US) and without
  `Format` `66.666666666666666666666666670` (report nl-NL: `66,666666666666666666666666670`); the difference of 75 %
  and that prints `8,33`, `8.33` and `8.333333333333333333333333330`. Over Double and Int32 fields (a `Sum` of Int32
  is a Double) they print `66,67`, `66.67`, `66.6666666666667` and `8,33`, `8.33`, `8.33333333333334`
  (`data-iif-guards`). The Decimal digits are the .NET decimal arithmetic: 2.00 / 3.00 is
  `0.6666666666666666666666666667`, times 100 keeps 27 decimals (28 do not fit 96 bits), 3.00 / 4.00 is 0.75; the
  Double digits are the Double arithmetic (75 − 66.666666666666657).
- `IIf` evaluates its condition and both branches before it takes one: `IIf(D = 0, Nothing, A / D)` with D a
  Decimal zero prints `#Error` (`rsRuntimeErrorInExpression` "Attempted to divide by zero"); with a Double or an Int32
  zero it prints nothing (A / D is `∞`, no error, and is left). A failing branch that is not taken makes the whole
  `IIf` fail: `IIf(True, 1, Text + 7)` and `IIf(False, Text + 7, 1)` with Text `abc` print `#Error` ("Input string was
  not in a correct format"), `IIf(True, 1, DecSeven / DecZero)` `#Error`, `IIf(True, 1, IntSeven / IntZero)` `1`; a
  failing condition prints `#Error` (`data-iif-branches`). So in the guards it is the inner `IIf(... = 0, 1, Sum(...))`
  that keeps the division away from a Decimal zero, not the outer `IIf`.
- `IIf` gives the value of the branch it takes, with its type: under `f2`, `n2`, `0.00`, `d` and no `Format` it prints
  what that branch prints alone (Decimal 1234.5: `1234.50`, `1,234.50`, `1234.50`, `#Error`, `1234.5`; Int32 1234:
  `1234.00`, `1,234.00`, `1234.00`, `1234`, `1234`; a String and a Boolean as they are; a DateTime `02`, `n2`, `0.00`,
  `3/15/2026`, `3/15/2026 2:30:05 PM`), and a `Nothing` branch prints nothing under every `Format`
  (`data-iif-branches`). An `IIf` of a Decimal and `Nothing` prints the branch it takes, whichever side holds it, under
  each of these Formats: the Decimal as alone (`1234.50`, `1,234.50`, `1234.50`, `#Error`, `1234.5`), `Nothing` as
  nothing; with `Nothing` in both branches it prints nothing under `f2`, taken either way, and `& "|"` prints `|`
  (`data-iif-rules`). `Format` `d` on a Decimal or a Double prints `#Error` with the warning `rsInvalidFormatString`
  ("Format specifier was invalid"), on an Int32 the number, on a DateTime the short date.
- Branches of two types: the branch taken decides the type of what follows. `IntSeven / IIf(True, 3, DecThree)`
  divides Int32 by Int32 as Double (`2.33333333333333`), `IntSeven / IIf(False, 3, DecThree)` as Decimal
  (`2.3333333333333333333333333333`); a Decimal divided by either prints 28 decimals, a Double by either 15 digits,
  `7 / IIf(True, 3, DecThree)` `2.33333333333333`; `IIf(False, 3, DecThree)` alone prints `3`. In the guards over
  Decimal fields with a zero sum the inner `IIf` gives the Int32 1, and Decimal / Int32 divides as Decimal.
- In arithmetic, `&` and `CStr` an `IIf` is its value: `IIf(True, Dec, 0) * 100` prints `123450.0` (`f2` nl-NL
  `123450,00`), `+ 1` `1235.5`, `& "|"` `1234.5|`, `CStr(...)` `1234.5`; `IIf(True, Nothing, 1) * 100` prints `0`,
  `+ 1` `1`, `& "|"` `|`, `CStr(...) & "|"` `|`; `IIf(False, 1, IIf(True, 2, 3))` prints `2`, an `IIf` as the
  condition of an `IIf` works (`data-iif-branches`). Inside `Sum` the reference takes it: `Sum(IIf(A = 0, 1, A))` over
  two Decimal zeros prints `2` (an Int32 1 per row), over Decimals 2.00 and 1.00 `3.00`, over two Int32 zeros `2`
  (`data-iif-in-sum`). Over Decimal rows of which one is zero (0.00 and 2.00) the rows give an Int32 1 and a Decimal
  2.00, and `Sum(IIf(A = 0, 1, A))` prints `#Error` with the warning `rsAggregateOfMixedDataTypes`, alone, divided by
  7 and under `f2` (`IIf(A = 0, 0, A)` the same), as "Aggregates, scopes, groups, filters" says of rows of mixed
  types. Over Double rows 0 and 2 the Int32 1 and the Double 2 sum without error to `3`, divided by 7
  `0.428571428571429` (a Double); over Int32 rows `3`, a Double too. The subset has no Decimal constant (its number
  constants are whole numbers, Int32), but `IIf(A = 0, A + 1, A)` gives the Decimal 1.00 for the zero row: `3.00`,
  divided by 7 `0.4285714285714285714285714286` (a Decimal); `IIf(A = 0, Nothing, A)` leaves the zero row out:
  `2.00`, divided by 7 `0.2857142857142857142857142857`, as `Sum(A)` itself (`data-iif-sum-mixed`).
- In a table's detail row an `IIf` works per row as in the body (Decimal A and B; rows A 0.00 B 5.00, A 4.00 B 1.00,
  A null B 2.00): `IIf(A = 0, Nothing, B / A)` prints `#Error`, `0.25`, `#Error` (the division is evaluated, and a
  null A equals 0 and divides as a Decimal zero); `B / IIf(A = 0, 1, A)` prints `5.00`, `0.25`, `2.00` (B divided by
  the Int32 1 keeps its scale); `IIf(A = 0, Nothing, A) & "|"` prints `|`, `4.00|`, `|`; `IIf(A = 0, 1, 2)` `1`, `2`,
  `1` (`data-iif-table`).
- The condition: a Boolean as it is; a number is true unless it is zero (Int32 1, -1, 2, Decimal 0.5 and Double 0.5
  give `yes`, Int32 0 and Decimal 0.00 `no`); a string is read as a Boolean or a number (`"True"` and `"12"` `yes`,
  `"0"` `no`, `"abc"` and `""` `#Error`, "Input string was not in a correct format"); a null and the constant
  `Nothing` are false (null Decimal, Int32, Double, String, Boolean and DateTime, each measured); a DateTime prints
  `#Error` ("Conversion from type 'Date' to type 'Boolean' is not valid"). Constant conditions give the same
  (`data-iif-branches`, `data-iif-constants`, `data-iif-rules`). Unlike `Hidden`, where an Int32 makes the whole
  rendering fail (`data-hidden-integer`), the condition of `IIf` takes a number.
- `Nothing` as the value prints nothing under `f2`, `n2`, `0.00`, `d`, no `Format` and run language nl-NL; `Nothing &
  "|"` prints `|`. In arithmetic `Nothing` is a zero of the other operand's type: `Nothing * 100` prints `0`, `Nothing +
  1` `1`, `1 / Nothing` `∞`, `Nothing - Nothing` `0`; beside a Decimal it is a Decimal zero: `DecSeven / Nothing`
  prints `#Error` ("Attempted to divide by zero"), `Nothing * DecSeven` `0` (`f2` nl-NL `0,00`), `Nothing - DecSeven`
  `-7`; `IntSeven / Nothing` and `DblSeven / Nothing` print `∞`. A null field is the same: `DecNull * 100` prints `0`
  and under `f2` `0,00`, so only a value that is itself `Nothing` (or null) leaves the box empty
  (`data-iif-constants`, `data-iif-nothing`).
- `=` with a null or `Nothing`, one rule: against a value that is not null, a null field of any type and the
  constant `Nothing` count as the empty value of that value's type (0, `""`, `False`, the DateTime 1/1/0001 00:00:00),
  so `=` prints `True` exactly when the value is that empty value, in either order. Against a false Boolean they print
  `True` and against a true Boolean `False` (null Decimal, Int32, Double, String, DateTime and Boolean fields, and
  `Nothing`, beside Boolean fields and beside the constants `True` and `False`); against a DateTime `False` and
  against the DateTime minimum `True` (null DateTime, null Decimal and `Nothing`) (`data-iif-rules`); against a number
  `True` for 0 (Decimal 0.00, Int32, Double), against a string `True` for `""` and `False` for `"abc"`
  (`data-iif-nothing`). Two nulls are equal: `Nothing = Nothing` prints `True`, and so do `Nothing = 0` and `Nothing =
  ""` (`data-iif-constants`). `IIf(DecNull = 0, Nothing, 1)` prints nothing, `IIf(DecNull = Nothing, 1, 2)` `1`. The
  sentences on null fields already said that a null equals a null, 0 and `""`, counts as 0 in `+` and as the divisor
  (`7 / null` prints `∞`), joins as `""`, and against a true Boolean or a DateTime is `False`; the constant `Nothing`
  follows the same rule.
- `=` in a value prints `True` or `False`, also under `Format` `f2`, under run language nl-NL and with report
  language nl-NL (never `Waar` or `Onwaar`): Decimal 0.00 = Int32 0, Double 0 = Int32 0, Decimal 0.00 = Double 0 and
  Decimal 7 = Int32 7 print `True`, Decimal 7 = Int32 0 `False`, `abc` = `ABC` `False`, a DateTime against itself
  `True`, `"12"` = Int32 12 `True`, `"abc"` = Int32 0 `#Error` (`data-iif-compare-or`), as "Operators and types" says
  for the other operand pairs. A Decimal and a Double compare as Doubles: Decimal 0.3 against Double 0.1 + 0.2 (which
  prints `0.3`) prints `False` in both orders, as the Double sum against Double 0.3 does, while Decimal 0.3 = Double
  0.3 and Decimal 0.5 = Double 0.5 print `True` (`data-iif-rules`); as Decimals the two would be equal, the Double sum
  converting to the Decimal 0.3.
- `Or` of two Booleans is the logical or (`True Or False` `True`, `False Or False` `False`, for fields and constants);
  with a number it works bit by bit, a Boolean then counting as -1 or 0: `1 Or 2` prints `3` (`f2` nl-NL `3,00`), 12
  Or 3 `15`, Decimal 3 Or Int32 12 `15`, Boolean true Or 2 `-1`, false Or 2 `2`. The result is a whole number: under
  `Format` `d`, which prints `#Error` for a Decimal or a Double, `1 Or 2` prints `3`, Decimal 3 `Or` Int32 12 `15` and
  `"12" Or 1` `13`, and divided by 7 they print 15 digits (`0.428571428571429`, `2.14285714285714`,
  `1.85714285714286`), not the 28 decimals of a Decimal; whether Int32 or Int64 is not told (`data-iif-rules`).
  `Nothing` and a null count as false or 0: `Nothing Or True` `True`, `Nothing Or False` and null Boolean `Or` false
  `False`, null Int32 `Or` 2 `2`. A string operand takes the type of the other operand. Beside a Boolean it becomes a
  Boolean (`"True"`, `"False"`, a number true unless 0) and so does the result: false `Or "12"` and `"12" Or False`
  `True`, `"0" Or False` and `False Or "0"` `False`, true `Or "True"` and `"False" Or True` `True`, true `Or "abc"`
  and `"abc" Or True` `#Error`. Beside a number or another string it becomes a whole number and the result is a
  number: `"12" Or 1` and `1 Or "12"` `13`, `"0" Or 1` `1`, `"12" Or "3"` `15`, `"True" Or 1` `#Error` ("Input string
  was not in a correct format"). With fields: `"12"` `Or` Int32 1 `13`, `"0"` `Or` false `False`, `"12"` `Or` true
  `True` (`data-iif-rules`). Both operands are evaluated: true `Or` a failing comparison and true `Or` a Decimal
  divided by a Decimal zero print `#Error`, where an `Or` that stops after a true first operand would print `True`; a
  failing first operand prints `#Error` too (`data-iif-compare-or`).
- Precedence: arithmetic before `&`, `&` before `=`, `=` before `Not`, `Not` before `Or`. Each pair of neighbours is
  told by expressions whose two readings print different texts; each is printed beside both readings in brackets
  (`data-iif-rules`). Arithmetic before `&`: `1 + 2 & 3` prints `33` (the other reading `24`), `2 * 3 & 4` `64` (not
  `68`). `&` before `=`: `1 & 2 = 12` `True` (not `1False`), `"a" & "b" = "ab"` `True` (not `aFalse`). `=` before
  `Not`: `Not 0 = 1` and `Not 1 = 2` `True` (not `False`). `Not` before `Or`: `Not 1 Or 2` `-2` (not `-4`), `Not 0 Or
  1` `-1` (not `-2`), `Not True Or True` `True` (not `False`). With Int32 fields: 1 + 2 `&` 3 `33`, 1 `&` 2 = 12
  `True`, `Not` 0 = 1 `True`, `Not` 0 `Or` 1 `-1`. Across more than one level: arithmetic before `=`, `1 + 1 = 2` and
  `2 * 3 = 6` `True` (not `1`, `0`); `=` before `Or`, `0 = 1 Or 1` `1` and `2 Or 0 = 1` `2` (not `False`), `2 Or 1 = 1`
  and `1 = 1 Or 2` `-1` (not `False`, `data-iif-constants`); `&` before `Or`, `1 & 2 Or 4` `12` (not `16`), `2 Or 1 &
  4` `14` (not `34`); arithmetic before `Or`, `2 Or 1 + 1` `2` (not `4`), `3 * 2 Or 1` `7` (not `9`). So the second
  guard's condition `Sum(A, R2) = 0 Or Sum(A, R1) = 0` is true when either sum is zero.
- A comparison gives the same Boolean in `Hidden` as in a value: Decimal 0.00 = Int32 0 prints `True` and hides its
  box, `abc` = `ABC` prints `False` and shows it, and an `IIf` that gives true hides it (`data-iif-branches`). The
  sentences on `Hidden` said only that a Boolean decides, a null shows the item and an Int32 or a failure makes the
  rendering fail; with these cases a comparison in `Hidden` and in a value are known to agree.
