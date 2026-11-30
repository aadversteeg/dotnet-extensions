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
(rendering warnings in `out/<case>.log`; an error fails the case), and runs `readback.py` over the prints, which writes
`measured/<case>.*.txt`. `out/` is ignored by git. `-Feed objects` feeds the rows as objects instead of `DataTable`s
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
  "report": "invoice.rdlc",
  "culture": "en-US",
  "parameters": { "Title": "Invoice", "Copy": null },
  "dataSets": {
    "Invoice": {
      "fields": { "Number": "String", "Date": "DateTime", "Total": "Decimal", "Paid": "Boolean" },
      "rows": [ { "Number": "A-1", "Date": "2026-01-31T00:00:00", "Total": "1250.50", "Paid": true } ]
    }
  },
  "subreports": { "Lines": { "report": "invoice-lines.rdlc", "dataSets": { } } }
}
```

Parameters are strings or null. Field types are `String`, `Boolean`, `Int32`, `Int64`, `Decimal` (written as a string
in the invariant culture, so no digit is lost), `Double` and `DateTime` (`yyyy-MM-ddTHH:mm:ss`, a fraction only when
not zero); every value may be null. `subreports` is keyed by the name in `<ReportName>`, also for subreports of
subreports.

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
those of the substitute. So the program checks that Lato is installed (it stops otherwise) and also adds the three files
to its own process, which works in any session. `readback.py` fails when the family name inside an embedded font
program differs from the font's name in the PDF.

## What the measured files hold

Points with three decimals, origin top left of the page, pages from 1:

- `<case>.pages.txt`: `pdf <version>`, `pages <count>`, then `page <n> <width> <height>`;
- `<case>.words.txt`: every word as `page xMin yMin xMax yMax text` (PyMuPDF's words; PyMuPDF leaves out a character
  that its text clip hides, as the last `.` of a right-aligned line that runs past the box);
- `<case>.lines.txt`: every text the PDF draws, as `page x baseline fontname size text`: the origin of its first glyph,
  the font name (without the subset tag, spaces as `_`) and the size as the PDF sets them. ReportViewer draws one text
  per line, except that it splits a line where a run of digits starts or ends (`Row1 Hxg` is `Row`, `1`, ` Hxg`) and
  at a lone carriage return;
- `<case>.shapes.txt`: `fill page x0 y0 x1 y1 #rrggbb` per filled path, `stroke page x0 y0 x1 y1 #rrggbb width` per
  stroked path (its bounding rectangle), in drawing order;
- `<case>.clips.txt`: `clip page level x0 y0 x1 y1` per clip path, in drawing order (level 0 is the outermost, the
  body area inside the page margins);
- `<case>.images.txt`, only for a print with an image: `image page x0 y0 x1 y1 width height` (pixels);
- `<case>.fonts.txt`: `font <name> <type> <encoding> embedded|not-embedded subset|whole <bytes> <family>` per font
  (`<family>`: the family name inside the embedded font program), then `operators` with the count of the text spacing
  operators `TJ Tc Tw Tz Ts` in the page contents.

## The cases

`make-cases.py` writes every case except `schema-2008-prints`; run it again after a change and measure again. A case
is one page of Lato textboxes; the body starts at the page margin, 20 pt from the top left.

| Case | Shows |
|---|---|
| `schema-2008-prints` | a schema 2008/01 definition loads and prints |
| `t1-width-<size>` (8, 9, 10, 12, 14) | where a left, right and centre aligned single line starts (14 strings, kerning pairs, digits, euro sign, accents) |
| `t2-wrap-<size>` | per sentence its right-aligned start, then boxes in steps of 0.02 pt around its width plus padding |
| `t2-breaks` | where a line may break and what happens to spaces and line breaks (one value per box, 10 pt) |
| `t3-lines` | per size one, two and three lines: growing boxes with padding 2 and 0 and a tall box (the background is the box) |
| `t4-box` | padding 2 and 0 with each `TextAlign`, `General` alignment of numbers and strings, boxes without `CanGrow` |
| `t5-faces` | regular, bold, italic and bold italic at 10 and 14 pt; text runs of two sizes in one paragraph |
| `data-null-decimal` | a null and a decimal from a `DataTable` and from objects |

## What the reference does

The unit of every place is the thousandth of an inch (0.072 pt, written "a mil" here); "to the nearest mil" ties go
away from zero.

- Places: the origin of every text (its left start and its baseline) lies on the mil grid measured from the body's top
  left corner; boxes and clips are not on that grid (`t4-box`: content left at 22, 152, 282 and 412 pt starts the text
  at 22.016, 151.976, 282.008 and 411.968).
- Width: a line is measured as the sum of the font's advance widths plus the pair adjustments of its GPOS `kern`
  feature, to the nearest mil; a right-aligned line starts at the content right minus that width, a centred one at the
  content left plus half the free width, both to the nearest mil (`t1-width-*`: 210 of 210 starts).
- Drawing: the PDF draws each line as one text without kerning, with the advance widths in thousandths of an em cut to
  whole numbers, so a kerned line is drawn wider than it was measured, and a right-aligned kerned line runs past the
  content box and is cut by its clip (`t1-width-14`: `AVAVAV` is placed 53.032 wide, drawn 56.864 wide, ends 3.83 pt
  past the clip).
- Wrapping: at 9 to 14 pt a line keeps its last word exactly when the content width, to the nearest mil, is at least
  the line's measured width (`t2-wrap-9` to `t2-wrap-14`: 12 of 12 sweeps switch inside one 0.02 pt step there).
  At 8 pt no simple rule fits: the line still fits in a content width 0.09 to 0.25 pt narrower (`t2-wrap-8`).
- Break places: a line breaks after a space and after a hyphen, not after a slash, a comma or a no-break space; a word
  wider than the box is cut between characters, filling each line, and a word that does not fit after other words
  first moves to a new line (`t2-breaks`).
- Spaces: spaces stay where they are: two spaces stay two, the spaces at a break stay at the end of the line, leading
  spaces indent, and a trailing space counts in the width that a right or centre alignment places (`t2-breaks`).
- Line breaks: a line feed, a carriage return with line feed (`vbCrLf`, `vbLf`, or literal in the value) start a new
  line; two make an empty line; one at the end adds an empty last line; a lone carriage return (`vbCr`) breaks nothing
  and takes no width; a tab prints as one space (`t2-breaks`).
- Line height: baseline to baseline is (usWinAscent + usWinDescent) × size / unitsPerEm to the nearest mil; the first
  baseline is at the content top plus usWinAscent × size / unitsPerEm to the nearest mil, the sum again to the nearest
  mil (`t3-lines`: 90 of 90 baselines; 8, 9, 10, 12, 14 pt give 11.304, 12.744, 14.184, 16.992, 19.8 pt). The `hhea`
  and `OS/2` typo values (1974, −426, gap 0) play no part.
- Growth: a growing box is as high as its lines times the line height plus the top and bottom padding as given
  (`t3-lines`: 10 pt with padding 2 gives 18.184, 32.368, 46.552 pt).
- Padding: the text starts at the box edge plus the padding, both sides alike; with padding 0 the text starts at the
  box edge (`t4-box`).
- Clip: every textbox draws its lines inside a clip that is its content box (the box less its padding) (`t4-box`).
- `TextAlign` absent (`General`): a number is right-aligned and a string left-aligned (`t4-box`: `=1234.5`, `=42`,
  `=-7` right, `1234.5` as text left).
- No `CanGrow`: a line is drawn when its top lies inside the content box, and is then cut at the content box; the lines
  after it are not drawn (`t4-box`: content heights 8, 14, 18 and 26 pt draw 1, 1, 2 and 2 lines of 14.184 pt).
- Faces: bold and italic use the Bold and Italic files; bold italic, which has no file, is the Bold font slanted by a
  text matrix with skew 0.3333 and is measured about a quarter em wider than bold (`t5-faces`: 98.392 against 95.944
  at 10 pt, 0.245 em; 137.776 against 134.320 at 14 pt, 0.247 em).
- Mixed sizes: each line of a paragraph is as high as the largest line height of the runs on it, and its baseline is
  the largest ascent of those runs below its top (`t5-faces`: 8 pt with 14 pt gives one line 19.8 high; wrapped, the
  first line of only 8 pt text is 11.304 high and the next 19.8).
- The PDF: version 1.3; each face of Lato is embedded as a subset-tagged TrueType font with WinAnsi encoding; some
  texts are drawn by glyph number with a second, Type0 Identity-H font of the same file, whose ToUnicode map lacks the
  ligature glyphs and some others: texts with a ligature (`t2-breaks`: `fit fifth office`), with a no-break space
  (`t2-breaks`), with a character outside WinAnsi (`data-null-decimal`: `∞`) and the accented string of `t1-width-*`;
  which texts take that path has no simple rule yet. No `TJ`, `Tc`, `Tw`, `Tz` or `Ts` operator appears; font sizes
  are written 0.001 below the size asked (`9.999`).
