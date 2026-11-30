"""Writes the text cases of cases/: one .rdlc (schema 2008/01) and one .json per case.

Usage: python make-cases.py [cases folder]

Every case is one page of textboxes in Lato. Positions and sizes are in points. The sweeps (t2-wrap-*) take their
box widths from the font's advance widths (fontTools), so the generator needs the family's assets/fonts/lato.
"""

import json
import os
import sys
from xml.sax.saxutils import escape

from fontTools.ttLib import TTFont

HERE = os.path.dirname(os.path.abspath(__file__))
FONTS = os.path.join(HERE, "..", "..", "..", "assets", "fonts", "lato")
SIZES = (8, 9, 10, 12, 14)
MARGIN = 20

HEADER = """<?xml version="1.0" encoding="utf-8"?>
<Report xmlns="http://schemas.microsoft.com/sqlserver/reporting/2008/01/reportdefinition" xmlns:rd="http://schemas.microsoft.com/SQLServer/reporting/reportdesigner">
"""


def pt(value):
    text = f"{value:.4f}".rstrip("0").rstrip(".")
    return f"{text}pt"


class Font:
    def __init__(self, file):
        font = TTFont(os.path.join(FONTS, file))
        self.units = font["head"].unitsPerEm
        self.cmap = font.getBestCmap()
        self.hmtx = font["hmtx"]
        table = font["GPOS"].table
        indices = sorted({index for record in table.FeatureList.FeatureRecord if record.FeatureTag == "kern"
                          for index in record.Feature.LookupListIndex})
        self.kern_tables = [table.LookupList.Lookup[index] for index in indices]

    def kern(self, left, right):
        """The x advance adjustment of the pair in the font's GPOS `kern` feature (pair positioning), in font units."""
        first, second = self.cmap[ord(left)], self.cmap[ord(right)]
        for entry in self.kern_tables:
            for subtable in entry.SubTable:
                if entry.LookupType == 9:
                    subtable = subtable.ExtSubTable
                coverage = subtable.Coverage.glyphs
                if first not in coverage:
                    continue
                if subtable.Format == 1:
                    for record in subtable.PairSet[coverage.index(first)].PairValueRecord:
                        if record.SecondGlyph == second:
                            return getattr(record.Value1, "XAdvance", 0) or 0
                    continue
                value = (subtable.Class1Record[subtable.ClassDef1.classDefs.get(first, 0)]
                         .Class2Record[subtable.ClassDef2.classDefs.get(second, 0)].Value1)
                return (getattr(value, "XAdvance", 0) or 0) if value else 0
        return 0

    def width(self, text, size, kerning=False):
        """The sum of the advance widths in points, with the GPOS pair adjustments when `kerning`."""
        units = sum(self.hmtx[self.cmap[ord(char)]][0] for char in text)
        if kerning:
            units += sum(self.kern(text[i], text[i + 1]) for i in range(len(text) - 1))
        return units * size / self.units


REGULAR = Font("Lato-Regular.ttf")


# A carriage return or line feed in a value is written as a character reference, so that no checkout can change it.
def textbox(name, left, top, width, height, value, size=None, align=None, padding=2, can_grow=True,
            background=None, weight=None, italic=False, runs=None, vertical=None):
    """One textbox. `runs` (a list of (value, size)) makes one paragraph of several text runs."""
    def run(text, run_size):
        style = ["<FontFamily>Lato</FontFamily>"]
        if run_size is not None and run_size != 10:
            style.append(f"<FontSize>{run_size}pt</FontSize>")
        if weight:
            style.append(f"<FontWeight>{weight}</FontWeight>")
        if italic:
            style.append("<FontStyle>Italic</FontStyle>")
        return (f"<TextRun><Value>{escape(text, {chr(13): '&#13;', chr(10): '&#10;'})}</Value><Style>{''.join(style)}</Style></TextRun>")

    text_runs = "".join(run(text, run_size) for text, run_size in (runs or [(value, size)]))
    paragraph_style = f"<Style><TextAlign>{align}</TextAlign></Style>" if align else "<Style />"
    box_style = [f"<Padding{side}>{pt(padding)}</Padding{side}>" for side in ("Left", "Right", "Top", "Bottom")]
    if background:
        box_style.insert(0, f"<BackgroundColor>{background}</BackgroundColor>")
    if vertical:
        box_style.insert(0, f"<VerticalAlign>{vertical}</VerticalAlign>")
    return (f"""      <Textbox Name="{name}">
        <CanGrow>{'true' if can_grow else 'false'}</CanGrow>
        <KeepTogether>true</KeepTogether>
        <Paragraphs><Paragraph><TextRuns>{text_runs}</TextRuns>{paragraph_style}</Paragraph></Paragraphs>
        <Top>{pt(top)}</Top>
        <Left>{pt(left)}</Left>
        <Height>{pt(height)}</Height>
        <Width>{pt(width)}</Width>
        <Style>{''.join(box_style)}</Style>
      </Textbox>
""")


def report(items, width, height, data_sets="", page_height=None):
    # By default the page is twice the body plus 300 pt: the body grows with the items that grow, and stays on one page.
    if page_height is None:
        page_height = 2 * height + 2 * MARGIN + 300
    return (HEADER + "  <Body>\n    <ReportItems>\n" + "".join(items) + "    </ReportItems>\n"
            + f"    <Height>{pt(height)}</Height>\n  </Body>\n  <Width>{pt(width)}</Width>\n"
            + f"  <Page>\n    <PageHeight>{pt(page_height)}</PageHeight>\n"
            + f"    <PageWidth>{pt(width + 2 * MARGIN)}</PageWidth>\n"
            + "".join(f"    <{side}Margin>{pt(MARGIN)}</{side}Margin>\n" for side in ("Left", "Right", "Top", "Bottom"))
            + "  </Page>\n" + data_sets + "</Report>\n")


def write(folder, name, rdlc, data_sets=None):
    with open(os.path.join(folder, name + ".rdlc"), "w", encoding="utf-8", newline="\n") as file:
        file.write(rdlc)
    case = {"report": name + ".rdlc", "culture": "en-US", "parameters": {}, "dataSets": data_sets or {}}
    with open(os.path.join(folder, name + ".json"), "w", encoding="utf-8", newline="\n") as file:
        file.write(json.dumps(case, indent=2, ensure_ascii=False) + "\n")


WIDTH_STRINGS = ["AV", "To", "Ty", "AVAVAV", "Tokyo Type", "0123456789", "1.234,56 €", "€",
                 "Ééèêëàçñöüß", "Hello World", "iiiiiiiiii",
                 "WWWWW", "a b c d", "Yes, Valid."]


def width_case(size):
    """T1: each string in three boxes 160 pt wide: Left, Right, Center."""
    row = size * 2 + 10
    items = []
    for index, text in enumerate(WIDTH_STRINGS):
        for column, align in enumerate(("Left", "Right", "Center")):
            items.append(textbox(f"S{index}{align}", column * 170, index * row, 160, size * 1.5 + 4, text, size, align))
    return report(items, 500, len(WIDTH_STRINGS) * row)


WRAP_SENTENCES = ["The quick brown fox jumps", "Totals and Values at Year end", "Seven wide words cover it"]


def wrap_case(size, sentences=None, step=0.02, low=-0.6, high=0.6, wrapped_right=False, tall=False):
    """T2: each sentence right-aligned in a wide box (its measured width), then in boxes of growing width around its
    kerned advance width plus padding. With `wrapped_right`, also each sentence right-aligned in a box 1 pt wider than
    its words but the last, so that the first line of the wrapped paragraph shows where it starts."""
    sentences = sentences or WRAP_SENTENCES
    items = []
    row = size * 3 + 6
    top = 0
    for index, text in enumerate(sentences):
        items.append(textbox(f"W{index}Right", 0, top, 250, size * 1.5 + 4, text, size, "Right"))
        top += row
    if wrapped_right:
        for index, text in enumerate(sentences):
            first = text[:text.rindex(" ")]
            width = REGULAR.width(first, size, True) + 4 + 1
            items.append(textbox(f"W{index}WrappedRight", 0, top, width, size * 1.5 + 4, text, size, "Right"))
            top += row
    count = int((high - low) / step + 0.5) + 1
    for index, text in enumerate(sentences):
        base = REGULAR.width(text, size, True) + 4
        for k in range(count):
            items.append(textbox(f"W{index}x{k}", 0, top, base + low + k * step, size * 1.5 + 4, text, size))
            top += row
    # `tall`: the page is the body plus room for every box to grow by one line.
    page_height = top + 2 * MARGIN + len(items) * size * 1.6 + 100 if tall else None
    return report(items, 260, top, page_height=page_height)


# Sentences for the wrapping at small sizes: different word counts, with many, few or no kerning pairs, with digits.
# None has an f (Lato's ligatures) or a t before an i.
WRAP_MORE_SENTENCES = ["a b c d e g h k", "minimum unknown", "one two three our seven nine ten", "Award Vote Yearly Tower",
                       "AVAVAV WAVE AVAVAV", "1234 5678 9012 3456", "Order 2026 08 15 sum 99", "nnnn mmmm uuuu",
                       "Wave To Ty Yo Va", "the end", "iiii llll iiii llll", "WWWW MMMM"]


SIZE_SENTENCES = ["The quick brown fox jumps", "Seven wide words cover it"]
GLYPH_VALUES = [f"{glyph * count} {glyph * count}" for glyph in "nWio0" for count in (2, 4, 8, 16)]
DIGIT_VALUES = ["1234 5678 9012 3456", "1234 5678", "12 34", "ab cd"]


def sweep_case(values, sizes, low, high, step=0.02):
    """Boxes of growing width, per size and value, from `low` to `high` points around the kerned advance width plus
    padding. The boxes follow each other closely: a box that grows pushes the boxes below it down."""
    items = []
    top = 0
    count = int((high - low) / step + 0.5) + 1
    for size in sizes:
        for index, text in enumerate(values):
            base = REGULAR.width(text, size, True) + 4
            for k in range(count):
                items.append(textbox(f"S{len(items)}", 0, top, base + low + k * step, size * 1.5 + 4, text, size))
                top += size * 1.5 + 6
    return report(items, 300, top, page_height=top + 2 * MARGIN + len(items) * 14 * 1.6 + 100)


def narrowing_case(values, size):
    """Each value in boxes 1 pt narrower each time, from its kerned width plus padding plus 1 pt down to 6 pt."""
    items = []
    top = 0
    for text in values:
        width = REGULAR.width(text, size, True) + 5
        while width >= 6:
            items.append(textbox(f"N{len(items)}", 0, top, width, size * 1.5 + 4, text, size))
            top += size * 1.5 + 6
            width -= 1
    return report(items, 300, top, page_height=top + 2 * MARGIN + len(items) * size * 1.6 * 4 + 100)


GLYPH_PATH_VALUES = [("Ligatures", "fit office flow"), ("NoBreakSpace", "alpha beta"),
                     ("OutsideWinAnsi", "one ∞ two"), ("Accents", "Ééèêë àçñ öüß")]


def glyph_path_case():
    """Texts that the PDF draws by glyph number (a second, Type0 font): ligatures, a no-break space, a character outside
    WinAnsi, accented letters; 10 pt, one value per box."""
    items = [textbox(name, 0, index * 30, 250, 19, value) for index, (name, value) in enumerate(GLYPH_PATH_VALUES)]
    return report(items, 260, len(items) * 30)


def break_rows():
    """The rows of t2-breaks: name, value, box width, TextAlign."""
    w = lambda text: REGULAR.width(text, 10) + 4
    return [
        ("Hyphen", "alpha-beta gamma", w("alpha-beta") - 3, None),
        ("Slash", "alpha/beta gamma", w("alpha/beta") - 3, None),
        ("Long", "Extraordinarywordlength word", 50, None),
        ("LongFirst", "ab Extraordinarywordlength", 50, None),
        ("TwoSpaces", "one  two", 200, None),
        ("TwoSpacesAtBreak", "aaaa  bbbb", w("aaaa ") + 1, None),
        ("TrailingRight", "right ", 200, "Right"),
        ("NoTrailingRight", "right", 200, "Right"),
        ("TrailingCenter", "middle ", 200, "Center"),
        ("LeadingLeft", "  lead", 200, None),
        ("LiteralBreak", "upper\nlower", 200, None),
        ("LiteralCrLf", "upper\r\nlower", 200, None),
        ("ExprCrLf", '="upper" & vbCrLf & "lower"', 200, None),
        ("ExprLf", '="upper" & vbLf & "lower"', 200, None),
        ("ExprCr", '="upper" & vbCr & "lower"', 200, None),
        ("ExprTwoCrLf", '="upper" & vbCrLf & vbCrLf & "lower"', 200, None),
        ("ExprEndCrLf", '="upper" & vbCrLf', 200, None),
        ("SpaceAtEdge", "abc defgh", w("abc "), None),
        ("SpaceJustOver", "abc defgh", w("abc") + 0.5, None),
        ("Comma", "alpha,beta,gamma", w("alpha,beta") - 3, None),
        ("NoBreakSpace", "alpha beta gamma", w("alpha beta") - 3, None),
        ("Tab", "one\ttwo", 200, None),
    ]


def breaks_case():
    """T2 break kinds at 10 pt: each value in a box chosen so that a break is needed at a known place."""
    items = []
    top = 0
    for name, value, width, align in break_rows():
        items.append(textbox(name, 0, top, width, 18, value, None, align, background="#E0E0E0"))
        top += 60
    return report(items, 260, top)


def lines_case():
    """T3: per size, boxes 5 pt high that grow to one, two and three lines; the background shows their height."""
    items = []
    top = 0
    for size in SIZES:
        for count in (1, 2, 3):
            value = "=" + " & vbCrLf & ".join(f'"Line{n} Hxg"' for n in range(1, count + 1))
            items.append(textbox(f"L{size}n{count}", 0, top, 120, 5, value, size, background="#E0E0E0"))
            items.append(textbox(f"L{size}n{count}tall", 140, top, 120, 80, value, size, background="#E0E0E0"))
            items.append(textbox(f"L{size}n{count}nopad", 280, top, 120, 5, value, size, padding=0, background="#E0E0E0"))
            top += 90
    return report(items, 420, top)


def box_case():
    """T4: padding, alignment of a number and a string, a box without CanGrow whose text does not fit."""
    items = []
    top = 0
    for padding in (2, 0):
        for column, align in enumerate(("Left", "Right", "Center", None)):
            items.append(textbox(f"P{padding}{align or 'General'}", column * 130, top, 120, 20, "Mid Text", None, align,
                                 padding=padding, background="#E0E0E0"))
        top += 30
    for column, (name, value) in enumerate((("Number", "=1234.5"), ("String", "1234.5"), ("Integer", "=42"),
                                            ("Negative", "=-7"))):
        items.append(textbox(f"General{name}", column * 130, top, 120, 20, value, background="#E0E0E0"))
    top += 30
    value = "=" + " & vbCrLf & ".join(f'"Row{n} Hxg"' for n in range(1, 5))
    for column, height in enumerate((12, 18, 22, 30)):
        items.append(textbox(f"Cut{height}", column * 130, top, 120, height, value, can_grow=False, background="#E0E0E0"))
    top += 80
    long_text = "Words that wrap over several lines in a narrow box without growth"
    items.append(textbox("CutWrap", 0, top, 80, 30, long_text, can_grow=False, background="#E0E0E0"))
    items.append(textbox("CutWide", 130, top, 60, 20, "Unbreakablewordsowide", can_grow=False, background="#E0E0E0"))
    items.append(textbox("CutWideRight", 260, top, 60, 20, "Unbreakablewordsowide", align="Right", can_grow=False, background="#E0E0E0"))
    top += 60
    return report(items, 520, top)


def faces_case():
    """T5: regular, bold, italic and bold italic at 10 and 14 pt; two runs of different sizes in one paragraph."""
    items = []
    top = 0
    faces = (("Regular", None, False), ("Bold", "Bold", False), ("Italic", None, True), ("BoldItalic", "Bold", True))
    for size in (10, 14):
        for name, weight, italic in faces:
            for column, align in enumerate(("Left", "Right")):
                items.append(textbox(f"{name}{size}{align}", column * 170, top, 160, size * 1.5 + 4, "Hollow Type AV 0123",
                                     size, align, weight=weight, italic=italic))
            top += size * 2 + 10
    for column, runs in enumerate(([("Small ", 8), ("Large", 14)], [("Large ", 14), ("Small", 8)],
                                   [("Ten ", 10), ("Twelve", 12)])):
        items.append(textbox(f"Runs{column}", column * 170, top, 160, 5, None, runs=runs, background="#E0E0E0"))
    top += 40
    items.append(textbox("RunsWrap", 0, top, 70, 5, None, runs=[("Small words ", 8), ("Large words", 14)],
                         background="#E0E0E0"))
    top += 60
    return report(items, 520, top)


DATA_FIELDS = {"Total": "Decimal", "Zero": "Decimal", "Missing": "Decimal", "Name": "String", "Count": "Int32",
               "Ratio": "Double", "When": "DateTime"}


def data_case():
    """Data feed: a null and a Decimal reach the report the same from a DataTable and from objects."""
    sources = ("  <DataSources>\n    <DataSource Name=\"Local\">\n      <ConnectionProperties>\n"
               "        <DataProvider>System.Data.DataSet</DataProvider>\n"
               "        <ConnectString>/* Local Connection */</ConnectString>\n      </ConnectionProperties>\n"
               "      <rd:DataSourceID>00000000-0000-0000-0000-000000000001</rd:DataSourceID>\n    </DataSource>\n"
               "  </DataSources>\n  <DataSets>\n    <DataSet Name=\"Values\">\n      <Query>\n"
               "        <DataSourceName>Local</DataSourceName>\n        <CommandText>/* Local Query */</CommandText>\n"
               "      </Query>\n      <Fields>\n"
               + "".join(f"        <Field Name=\"{name}\"><DataField>{name}</DataField>"
                         f"<rd:TypeName>System.{kind}</rd:TypeName></Field>\n" for name, kind in DATA_FIELDS.items())
               + "      </Fields>\n    </DataSet>\n  </DataSets>\n")
    first = lambda field: f'First(Fields!{field}.Value, "Values")'
    expressions = [
        ("TotalType", f"=TypeName({first('Total')})"),
        ("MissingType", f"=TypeName({first('Missing')})"),
        ("NameType", f"=TypeName({first('Name')})"),
        ("CountType", f"=TypeName({first('Count')})"),
        ("WhenType", f"=TypeName({first('When')})"),
        ("MissingIsNothing", f"=IsNothing({first('Missing')})"),
        ("NameIsNothing", f"=IsNothing({first('Name')})"),
        ("CountIsNothing", f"=IsNothing({first('Count')})"),
        ("DecimalByZero", f"={first('Total')} / {first('Zero')}"),
        ("DecimalByDoubleZero", f"={first('Total')} / {first('Ratio')}"),
        ("MissingPlusOne", f"={first('Missing')} + 1"),
        ("NameAndBar", f"={first('Name')} & \"|\""),
        ("Total", f"={first('Total')}"),
        ("TotalTimesThree", f"={first('Total')} * 3"),
        ("SumMissing", "=Sum(Fields!Missing.Value, \"Values\")"),
        ("CountMissing", "=Count(Fields!Missing.Value, \"Values\")"),
        ("When", f"={first('When')}"),
    ]
    items = [textbox(name, 0, index * 20, 300, 16, value) for index, (name, value) in enumerate(expressions)]
    rows = [{"Total": "10.50", "Zero": "0", "Missing": None, "Name": None, "Count": None, "Ratio": 0.0, "When": None},
            {"Total": "2.25", "Zero": "0", "Missing": "1.5", "Name": "x", "Count": 3, "Ratio": 1.5,
             "When": "2026-01-31T00:00:00"}]
    return report(items, 320, len(expressions) * 20, sources), {"Values": {"fields": DATA_FIELDS, "rows": rows}}


def main():
    folder = sys.argv[1] if len(sys.argv) > 1 else os.path.join(HERE, "cases")
    os.makedirs(folder, exist_ok=True)
    for size in SIZES:
        write(folder, f"t1-width-{size}", width_case(size))
        write(folder, f"t2-wrap-{size}", wrap_case(size))
    for size in (6, 7, 7.5, 8.5):
        write(folder, f"t2-wrap-{size}", wrap_case(size, low=-1.2, high=0.2, tall=True))
    for size in (8, 9):
        for part in range(3):
            write(folder, f"t2-wrap-sentences-{size}-{part + 1}",
                  wrap_case(size, WRAP_MORE_SENTENCES[part * 4:part * 4 + 4], low=-0.6, high=0.1, wrapped_right=True,
                            tall=True))
    for first in range(60, 141, 5):
        sizes = [tenths / 10 for tenths in range(first, min(first + 5, 141))]
        write(folder, f"t2-size-{first / 10}", sweep_case(SIZE_SENTENCES, sizes, -0.7, 0.06))
    for glyph_index, glyph in enumerate("nWio0"):
        write(folder, f"t2-glyphs-8-{glyph_index + 1}", sweep_case(GLYPH_VALUES[glyph_index * 4:glyph_index * 4 + 4],
                                                                   [8], -0.8, 0.1))
    write(folder, "t2-digits-8", narrowing_case(DIGIT_VALUES, 8))
    write(folder, "t2-breaks", breaks_case())
    write(folder, "t2-glyph-path", glyph_path_case())
    write(folder, "t3-lines", lines_case())
    write(folder, "t4-box", box_case())
    write(folder, "t5-faces", faces_case())
    rdlc, data_sets = data_case()
    write(folder, "data-null-decimal", rdlc, data_sets)


if __name__ == "__main__":
    main()
