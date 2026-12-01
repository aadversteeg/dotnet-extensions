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
subreports.

A case may also hold `"fails": true`: the reference refuses it (an exception instead of a print). The program then
counts the case as printed only when ReportViewer throws, and writes the message of the exception and of each inner
exception, one per line, outermost first, to `out/<case>.error.txt`; `measure.ps1` copies that file to
`measured/<case>.error.txt` instead of reading a print back. A case with `"fails": true` that prints counts as failed.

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
feeds.

It does not check: Kerning by font (fonts of the machine), Drawing, Break places, Spaces other than the trailing space,
Line breaks, Clip, the default alignment of numbers, the width of bold italic, Mixed sizes, the rest of "The PDF"
(version, fonts, operators, the glyph-number font) and the other values of `data-null-decimal`.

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
  left. A text the PDF draws belongs to the clip path that holds its origin (the origin of its first glyph): the
  smallest such clip, where an origin up to half a mil (0.036 pt) outside a clip counts as inside, because origins lie
  on the mil grid and clips do not. The outermost clip (the body area) counts only when no other clip holds the text.
  A line that a box without `CanGrow` cuts is drawn with its origin below the box (`t4-box`): when no clip but the
  outermost holds its origin, the text belongs to the smallest clip that holds the top of its glyphs (the origin
  raised by the ascent the PDF gives the font). `left top` is the top left corner of that clip, which is the content
  box of the textbox (the box less its padding). Texts on one baseline are joined from left to right; the lines of one box are
  joined by `\n` written as the two characters backslash and n, and a backslash is written `\\`. A box that prints
  nothing has no record. An empty line draws nothing, so it does not show (`"a" & vbCrLf & vbCrLf & "b"` reads
  `a\nb`); spaces that are drawn are kept, leading and trailing ones included. This file has no layout: it is what
  tests without layout read;
- `<case>.error.txt`, only for a case with `"fails": true`: the messages of the refusal (see "The program");
- `<case>.shapes.txt`: `fill page x0 y0 x1 y1 #rrggbb` per filled path, `stroke page x0 y0 x1 y1 #rrggbb width` per
  stroked path (its bounding rectangle), in drawing order;
- `<case>.clips.txt`: `clip page level x0 y0 x1 y1` per clip path, in drawing order (level 0 is the outermost, the
  body area inside the page margins): the bounding rectangle of the item's own clip path (from its first point on),
  not as the clip around it cuts it;
- `<case>.images.txt`, only for a print with an image: `image page x0 y0 x1 y1 width height` (pixels);
- `<case>.fonts.txt`: `font <name> <type> <encoding> embedded|not-embedded subset|whole <bytes> <family>` per font
  (`<family>`: the family name inside the embedded font program), then `operators` with the count of the text spacing
  operators `TJ Tc Tw Tz Ts` in the page contents, outside string literals and comments.

## The cases

`make-cases.py` writes every case except `schema-2008-prints`; run it again after a change and measure again. A case
is one page of Lato textboxes; the body starts at the page margin, 20 pt from the top left.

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
- Spaces: spaces stay where they are: two spaces stay two, the spaces at a break stay at the end of the line, leading
  spaces indent, and a trailing space counts in the width that a right or centre alignment places (`t2-breaks`).
- Line breaks: a line feed and a carriage return with line feed start a new line, both from an expression (`vbLf`,
  `vbCrLf`) and in the value itself (`LiteralBreak` holds `&#10;`, `LiteralCrLf` holds `&#13;&#10;`); two `vbCrLf`
  make an empty line; one at the end adds an empty last line; a lone carriage return (`vbCr`) breaks nothing and takes
  no width; a tab prints as one space (`t2-breaks`). The cases write every carriage return and line feed in a value as
  a character reference, and `.gitattributes` keeps the folder in LF, so that no checkout changes a value.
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
  `=-7` right, `1234.5` as text left).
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
