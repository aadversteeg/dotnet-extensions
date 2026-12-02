"""Writes the follow-up cases of cases/: the drift of grown boxes (drift-*), where a line may end (breaks-*), and
smaller questions of text, layout, values and subreports (text-*, layout-*, page-*, data-*) that the earlier cases
left open. One .rdlc (schema 2008/01) and one .json per case.

Usage: python make-follow-up-cases.py [cases folder]

The helpers come from make-cases.py (text boxes at any size) and make-layout-cases.py (items with a background, tables,
lists, rectangles). Every box has a background of its own, so its box reads back as a fill (`shapes.txt`).
"""

import importlib.util
import json
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))


def _load(name, file):
    spec = importlib.util.spec_from_file_location(name, os.path.join(HERE, file))
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


text_cases = _load("make_cases", "make-cases.py")
layout = _load("make_layout_cases", "make-layout-cases.py")
pt, HEADER, MARGIN = text_cases.pt, text_cases.HEADER, text_cases.MARGIN

# Baseline to baseline of Lato at the sizes of the drift cases ("Line height" of the README).
PITCH = {8: 11.304, 10: 14.184, 14: 19.8}
PADDING = 2
GAP = 2
# The PDF writes every place with seven significant digits and at most three decimals, measured from the page's
# bottom: under 10000 pt that is three decimals, so every page of these cases stays below it.
PAGE_LIMIT = 9990
COLOURS = ("#E0A060", "#60A0E0")


def tall_report(items, body_width, body_height, page_height, data=None, consume=True, parameters=""):
    """One page `page_height` high (margins 20), the body `body_width` wide with a background of its own (#E0E0A0)."""
    return (HEADER + f"  <ConsumeContainerWhitespace>{'true' if consume else 'false'}</ConsumeContainerWhitespace>\n"
            + "  <Body>\n    <ReportItems>\n" + "".join(items) + "    </ReportItems>\n"
            + f"    <Height>{pt(body_height)}</Height>\n    {layout.style_xml('#E0E0A0')}\n  </Body>\n"
            + f"  <Width>{pt(body_width)}</Width>\n"
            + f"  <Page>\n    <PageHeight>{pt(page_height)}</PageHeight>\n"
            + f"    <PageWidth>{pt(body_width + 2 * MARGIN)}</PageWidth>\n"
            + "".join(f"    <{side}Margin>{pt(MARGIN)}</{side}Margin>\n" for side in ("Left", "Right", "Top", "Bottom"))
            + "  </Page>\n" + parameters + (layout.data_xml(data) if data else "") + "</Report>\n")


def write(folder, name, rdlc, data_sets=None, parameters=None, culture="en-US", extra=None):
    with open(os.path.join(folder, name + ".rdlc"), "w", encoding="utf-8", newline="\n") as file:
        file.write(rdlc)
    case = {"report": name + ".rdlc", "culture": culture, "parameters": parameters or {}, "dataSets": data_sets or {}}
    case.update(extra or {})
    with open(os.path.join(folder, name + ".json"), "w", encoding="utf-8", newline="\n") as file:
        file.write(json.dumps(case, indent=2, ensure_ascii=False) + "\n")


# ---------------------------------------------------------------------------------------------------------------------
# The drift of grown boxes: chains of boxes one under another, each designed one line high (padding 2), GAP apart.

def lines_text(count):
    return "\r\n".join("abcdefghij"[index] for index in range(count))


# kind -> lines of box i
DRIFT_KINDS = {
    "two": lambda index: 2,
    "five": lambda index: 5,
    "none": lambda index: 1,
    "alternate": lambda index: 2 if index % 2 == 0 else 1,
}


def chain_plan(size, kind, gap=GAP):
    """(count, lines per box, grown bottom): as many boxes as a page under PAGE_LIMIT holds, at most 300."""
    pitch, height = PITCH[size], PITCH[size] + 2 * PADDING
    lines = DRIFT_KINDS[kind]
    count, bottom = 0, -gap
    while count < 300:
        next_bottom = bottom + gap + height + (lines(count) - 1) * pitch
        if next_bottom + 2 * MARGIN + 30 > PAGE_LIMIT:
            break
        bottom, count = next_bottom, count + 1
    return count, [lines(index) for index in range(count)], bottom


def drift_chain(size, kind, gap=GAP):
    """A chain of boxes `gap` apart; the page ends 30 pt under the grown chain (the body ends at its last box)."""
    count, lines, grown_bottom = chain_plan(size, kind, gap)
    height = PITCH[size] + 2 * PADDING
    items = [text_cases.textbox(f"C{index}", 0, index * (height + gap), 100, height, lines_text(lines[index]), size,
                                background=COLOURS[index % 2]) for index in range(count)]
    body = count * (height + gap) - gap
    return tall_report(items, 120, body, int(grown_bottom + 2 * MARGIN + 30))


def drift_rectangle():
    """200 boxes of 10 pt growing to two lines inside a rectangle R (no gap under the last), then U under R."""
    height = PITCH[10] + 2 * PADDING
    count = 200
    inner = "".join(text_cases.textbox(f"C{index}", 0, index * (height + GAP), 100, height, lines_text(2), 10,
                                       background=COLOURS[index % 2]) for index in range(count))
    rect_height = count * (height + GAP)
    rect = (f'<Rectangle Name="R"><ReportItems>{inner}</ReportItems>{layout.position_xml(0, 0, 110, rect_height)}'
            f"{layout.style_xml('#20A060')}</Rectangle>\n")
    under = text_cases.textbox("U", 0, rect_height + GAP, 100, height, "u", 10, background="#A020E0")
    body = rect_height + GAP + height
    return tall_report([rect, under], 120, body, int(body + count * PITCH[10] + 2 * MARGIN + 60))


DRIFT_ROWS = 280


def drift_table(list_=False, top=0, lines=2, count=DRIFT_ROWS):
    """A table of one column at `top` whose detail row (one line, 18.184) holds Text of `lines` lines, `count` rows
    (280 by default); U under it. As a list: the row's cell holds a rectangle with that box at 0, 0 (block 20 high)."""
    scene = layout.Scene()
    if list_:
        def block(s):
            return s.text("B", 0, 0, 100, 18.184, value="=Fields!Text.Value", background="#60A0E0", record=False)
        cells = [(20, [layout.Cell(None, rectangle=block)])]
        row = 20
    else:
        cells = [(18.184, [layout.Cell("=Fields!Text.Value", background="#60A0E0")])]
        row = 18.184
    table = layout.tablix(scene, "T", 0, top, (100,), cells, [layout.detail_member("T")], background="#20A060")
    under = scene.text("U", 0, top + row + GAP, 100, 18.184, value="u", background="#A020E0", record=False)
    body = top + row + GAP + 18.184
    page = int(top + count * (row + (lines - 1) * PITCH[10]) + 2 * MARGIN + 100)
    return tall_report([table, under], 120, body, page, data=layout.ROW_FIELDS)


def drift_table_rows(lines=2, count=DRIFT_ROWS):
    return [{"Name": f"r{index + 1}", "Text": lines_text(lines), "Kind": "k", "Colour": None} for index in range(count)]


def drift_page():
    """A page of 3000 (body area 2960 high): 60 boxes of 10 pt growing to two lines; a second chain of 60 designed at
    2120, which their growth pushes past the page end onto page 2."""
    height = PITCH[10] + 2 * PADDING
    items = []
    for chain, start in ((0, 0.0), (1, 2120.0)):
        for index in range(60):
            items.append(text_cases.textbox(f"P{chain}x{index}", 0, start + index * (height + GAP), 100, height,
                                            lines_text(2), 10, background=COLOURS[index % 2]))
    return tall_report(items, 120, 2120 + 60 * (height + GAP), 3000)


def drift_cases(folder):
    for size in (8, 10, 14):
        for kind in DRIFT_KINDS:
            write(folder, f"drift-{size}-{kind}", drift_chain(size, kind))
    for gap in (0, 10.5):
        for kind in ("none", "two"):
            write(folder, f"drift-10-{kind}-gap-{gap}".replace(".", "-"), drift_chain(10, kind, gap))
    write(folder, "drift-rectangle", drift_rectangle())
    write(folder, "drift-table", drift_table(), {"Rows": {"fields": layout.ROW_FIELDS, "rows": drift_table_rows()}})
    write(folder, "drift-list", drift_table(list_=True),
          {"Rows": {"fields": layout.ROW_FIELDS, "rows": drift_table_rows()}})
    write(folder, "drift-page", drift_page())


# ---------------------------------------------------------------------------------------------------------------------
# Where a line may end: per character c, `aaaa` c `bbbb` (and the two other forms) in a box whose content holds the
# text up to two letters after c, but not the whole: the break after c, before c, or a cut between letters each give
# other lines.

PUNCTUATION = list("!\"#$%&'()*+,-./:;<=>?@[\\]^_`{|}~")
OTHER_BREAK_CHARACTERS = ["–", "—", "­", "​", "\t"]
BREAK_FORMS = {
    "letters": lambda c: ("aaaa" + c + "bbbb", "aaaa" + c + "bb"),
    "space": lambda c: ("aaaa" + c + " bbbb", "aaaa" + c + " bb"),
    "digits": lambda c: ("1111" + c + "2222", "1111" + c + "22"),
}


def text_width(text, size=10):
    """The measured width (kerned), a tab counted as a space; the no-break hyphen, which Lato lacks, is sized here as a
    hyphen (the box widths of the cases rest on that); the reference measures and draws it as Lato's missing-glyph box
    (glyph 0)."""
    return text_cases.REGULAR.width(text.replace("\t", " ").replace("‑", "-"), size, kerning=True)


def break_case(characters, form, row=20):
    items = []
    for index, character in enumerate(characters):
        whole, held = BREAK_FORMS[form](character)
        inner = text_width(held) + 0.5
        assert inner < text_width(whole), (whole, inner)
        items.append(text_cases.textbox(f"B{index}", 0, index * row, inner + 4, 18.184, whole, 10,
                                        background=COLOURS[index % 2]))
    return text_cases.report(items, 200, len(characters) * row)


# Words wider than their box: plain, with a hyphen inside, with a soft hyphen inside, with a no-break space inside.
LONG_WORDS = [
    ("Extraordinarywordlength", 60), ("Extraordinarywordlength", 41.3), ("Extra-ordinarywordlength", 60),
    ("Extraordinary-wordlength", 60), ("Extra­ordinary­wordlength", 60), ("Extra­ordinarywordlength", 90),
    ("ab Extraordinarywordlength", 60), ("Extraordinarywordlength cd", 60), ("Extra ordinary", 30),
]


def long_word_case():
    items = [text_cases.textbox(f"W{index}", 0, index * 70, inner + 4, 18.184, text, 10, background=COLOURS[index % 2])
             for index, (text, inner) in enumerate(LONG_WORDS)]
    return text_cases.report(items, 200, len(LONG_WORDS) * 70)


def break_cases(folder):
    for form in BREAK_FORMS:
        write(folder, f"breaks-{form}", break_case(PUNCTUATION + OTHER_BREAK_CHARACTERS, form))
        # Lato has no no-break hyphen (U+2011): it is drawn as Lato's missing-glyph box (glyph 0), in a case of its own.
        write(folder, f"breaks-{form}-no-break-hyphen", break_case(["‑"], form))
    write(folder, "breaks-long-words", long_word_case())


# ---------------------------------------------------------------------------------------------------------------------
# Text: kerning across text runs, the default alignment of more kinds of value, table cells without growth.

def runs_box(name, top, runs, align="Right", size=14, width=100):
    """A textbox with one paragraph of text runs (text, weight)."""
    xml_runs = "".join(
        f"<TextRun><Value>{layout.xml_text(text)}</Value><Style><FontFamily>Lato</FontFamily>"
        f"<FontSize>{size}pt</FontSize>{f'<FontWeight>{weight}</FontWeight>' if weight else ''}</Style></TextRun>"
        for text, weight in runs)
    return (f'<Textbox Name="{name}"><CanGrow>true</CanGrow><Paragraphs><Paragraph><TextRuns>{xml_runs}</TextRuns>'
            f"<Style><TextAlign>{align}</TextAlign></Style></Paragraph></Paragraphs>"
            f"{layout.position_xml(0, top, width, 24)}{layout.style_xml(COLOURS[0], padding=2)}</Textbox>\n")


KERN_RUNS = [
    [("A", None), ("V", None)], [("A", None), ("V", "Bold")], [("AV", None)], [("AV", "Bold")],
    [("A", "Bold"), ("V", None)], [("T", None), ("o", "Bold")], [("To", None)], [("T", None), ("o", None)],
]


def kern_runs_case():
    items = [runs_box(f"K{index}", index * 30, runs) for index, runs in enumerate(KERN_RUNS)]
    return text_cases.report(items, 200, len(KERN_RUNS) * 30)


VALUE_FIELDS = {"D": "DateTime", "B": "Boolean", "N": "Int32", "S": "String", "M": "Decimal"}
VALUE_ROW = {"D": "2026-03-15T14:30:05", "B": True, "N": 7, "S": "1234.5", "M": "12.5"}
ALIGN_VALUES = ["=Fields!D.Value", "=Fields!B.Value", "=Fields!S.Value", '="1234.5"', '=Fields!N.Value & "x"',
                '=Fields!N.Value & ""', '="12" + 7', "=Fields!M.Value", "=CStr(Fields!N.Value)"]


def data_set_xml(name, fields):
    return layout.data_xml(fields).replace('<DataSet Name="Rows">', f'<DataSet Name="{name}">')


def align_case():
    """`TextAlign` absent: one box 200 wide per value."""
    scene = layout.Scene()
    items = [scene.text(f"V{index}", 0, index * 25, 200, value=value, background=COLOURS[index % 2], record=False)
             for index, value in enumerate(ALIGN_VALUES)]
    items = [item.replace("Fields!", "First(Fields!").replace(".Value", '.Value, "Values")')
             if "Fields!" in item else item for item in items]
    return tall_report(items, 220, len(ALIGN_VALUES) * 25, 400, data=VALUE_FIELDS).replace(
        '<DataSet Name="Rows">', '<DataSet Name="Values">')


def no_grow_cell_case():
    """A table: a detail row of 20 whose first cell, without `CanGrow`, holds two lines; a header row of 8 whose
    growing cell holds an empty string; a detail row of 8 per data row (Text: an empty string, a null); U under it."""
    scene = layout.Scene()
    table = layout.tablix(scene, "T", 0, 0, (100, 100),
                          [(8, [layout.Cell(""), layout.Cell("")]),
                           (20, [layout.Cell("=Fields!Text.Value"), layout.Cell("=Fields!Name.Value")]),
                           (8, [layout.Cell(""), layout.Cell("=Fields!Kind.Value")])],
                          [layout.member(), layout.detail_member("T"), layout.member()], background="#20A060")
    table = table.replace('<Textbox Name="Tr1c0"><CanGrow>true</CanGrow>', '<Textbox Name="Tr1c0">')
    under = scene.text("U", 0, 60, 200, value="u", background="#A020E0", record=False)
    return tall_report([table, under], 220, 100, 300, data=layout.ROW_FIELDS)


NO_GROW_ROWS = [{"Name": "r1", "Text": "one\r\ntwo", "Kind": "", "Colour": None},
                {"Name": "r2", "Text": "", "Kind": None, "Colour": None}]


def text_cases_(folder):
    write(folder, "text-kern-runs", kern_runs_case())
    write(folder, "text-align-general", align_case(), {"Values": {"fields": VALUE_FIELDS, "rows": [VALUE_ROW]}})
    write(folder, "text-table-no-grow", no_grow_cell_case(),
          {"Rows": {"fields": layout.ROW_FIELDS, "rows": NO_GROW_ROWS}})
    write(folder, "text-soft-hyphen-inside", text_cases.report(
        [text_cases.textbox("W0", 0, 0, 154, 18.184, "Extra­ordinary", 10, background=COLOURS[0])], 200, 40))


# ---------------------------------------------------------------------------------------------------------------------
# Layout: items of no height, images over a page end, the half mil at a page end.

page_cases = _load("make_page_cases", "make-page-cases.py")


def zero_height_case():
    """A grows from 20 to three lines. Z1 (height 0, grows to one line) at A's designed bottom in another column; B1
    at the same top as Z1. G (grows to three lines) with Z3 (height 0) at its top in another column, C under G; Z4
    (height 0) at the top of H (grows) in H's column, K under H. At one top: Q, then Z5 (height 0) left of it in the
    definition after it; Z6 (height 0) right of R, defined before it."""
    s = layout.Scene()
    items = [s.text("A", 0, 0, lines=3), s.text("Z1", 130, 20, height=0, value="z1"), s.text("B1", 260, 20),
             s.text("G", 0, 150, lines=3), s.text("Z3", 130, 150, height=0, value="z3"), s.text("C", 0, 180),
             s.text("Z4", 0, 250, height=0, value="z4"), s.text("H", 0, 250, lines=3), s.text("K", 0, 280),
             s.text("Q", 130, 400), s.text("Z5", 0, 400, height=0, value="z5"),
             s.text("Z6", 260, 500, height=0, value="z6"), s.text("R", 130, 500)]
    return layout.report(items, 600, design=s.design)


def image_page_case(where):
    """On the small page (H 160): a picture (Wide, 40 x 20 px) crossing the page end at 140 to 180, `FitProportional`
    in an image item (80 x 40), in a table cell (80 x 40, row from 140) or in a list block (rectangle 80 x 40); B
    under it."""
    s = layout.Scene()
    image = ('<Image Name="Picture"><Source>Embedded</Source><Value>Wide</Value><Sizing>FitProportional</Sizing>'
             "{position}<Style /></Image>")
    if where == "item":
        items = [s.text("A", 0, 0), image.format(position=layout.position_xml(0, 140, 80, 40)) + "\n"]
        data = False
    else:
        if where == "cell":
            cells = [(40, [layout.Cell("x"), layout.Cell("=Fields!Name.Value")])]
        else:
            def block(scene):
                return image.format(position=layout.position_xml(0, 0, 80, 40))
            cells = [(40, [layout.Cell(None, rectangle=block), layout.Cell("=Fields!Name.Value")])]
        table = layout.tablix(s, "T", 0, 140, (80, 80), cells, [layout.detail_member("T")], background="#20A060")
        if where == "cell":
            start = table.index('<Textbox Name="Tr0c0">')
            end = table.index("</Textbox>", start) + len("</Textbox>")
            table = table[:start] + image.format(position="") + table[end:]
        items = [s.text("A", 0, 0), table]
        data = True
    items.append(s.text("B", 0, 190))
    return page_cases.report(s, items, 240, data=data, images=layout.pictures())


def line_end_fine_case():
    """Nine one-line boxes 20 wide side by side whose line bottoms (top + 2 + 14.184) pass the page end (160) by 0.030 to
    0.040 in steps of 0.002, and by 0.0345, 0.035 and 0.0355."""
    s = layout.Scene()
    passes = [0.030 + 0.002 * k for k in range(6)] + [0.0345, 0.035, 0.0355]
    items = [s.text(chr(97 + k), 20 * k, 160 + passed - 16.184, 20, 20) for k, passed in enumerate(passes)]
    return page_cases.report(s, items, 200)


def layout_cases_(folder):
    write(folder, "layout-zero-height", zero_height_case())
    rows_ = {"Rows": {"fields": layout.ROW_FIELDS, "rows": layout.rows(1)}}
    write(folder, "page-image-proportional-cross", image_page_case("item"))
    write(folder, "page-image-cell-cross", image_page_case("cell"), rows_)
    write(folder, "page-image-list-cross", image_page_case("list"), rows_)
    write(folder, "page-line-end-fine", line_end_fine_case())


# ---------------------------------------------------------------------------------------------------------------------
# Values: data cases in the form of make-data-cases.py (label, then the box that prints it, Lato 8 pt).

data = _load("make_data_cases", "make-data-cases.py")
Row = data.Row

MORE = {
    "D": ("DateTime", "2026-03-15T14:30:05"), "Yes": ("Boolean", True),
    "NullBool": ("Boolean", None), "NullDate": ("DateTime", None), "NullText": ("String", None),
    "DecMax": ("Decimal", data.DEC_MAX), "DecHalf": ("Decimal", "0.5"), "DecTenth": ("Decimal", "0.1"),
    "TabBefore": ("String", "\t12"), "TabAfter": ("String", "12\t"), "DollarSpace": ("String", "$ 5"),
    "EuroSpace": ("String", "€ 5"), "HexLower": ("String", "&h1F"), "HexMax": ("String", "&H7FFFFFFF"),
    "HexPast": ("String", "&H80000000"), "HexAll": ("String", "&HFFFFFFFF"), "HexLong": ("String", "&H100000000"),
    "DateIso": ("String", "2026-03-15 14:30:05"), "DateEn": ("String", "3/15/2026 2:30:05 PM"),
    "DateNl": ("String", "15-3-2026 14:30:05"),
}
MORE_FIELDS = {name: kind for name, (kind, _) in MORE.items()}
BIG_FIELDS = {"Small": "Int32", "Big": "Int64"}
KEY_FIELDS = {"I": "Int32", "L": "Int64", "Dbl": "Double", "Name": "String"}
VALUE_DATA = {
    "More": {"fields": MORE_FIELDS, "rows": [{name: value for name, (_, value) in MORE.items()}]},
    "Bigs": {"fields": BIG_FIELDS, "rows": [{"Small": 1, "Big": 3037000500}, {"Small": 2, "Big": 1}]},
    "Keys": {"fields": KEY_FIELDS, "rows": [{"I": 1, "L": None, "Dbl": None, "Name": "int32"},
                                            {"I": None, "L": 1, "Dbl": None, "Name": "int64"},
                                            {"I": None, "L": None, "Dbl": 1.0, "Name": "double"},
                                            {"I": 1, "L": None, "Dbl": None, "Name": "int32 again"}]},
}


def m(field):
    return data.first(field, "More")


def value_rows():
    big = 'Sum(Fields!Big.Value, "Bigs")'
    both = 'Sum(Fields!Small.Value + Fields!Big.Value, "Bigs")'
    return [
        Row("D (14:30:05) = DateIso", f"={m('D')} = {m('DateIso')}"),
        Row("D = DateEn", f"={m('D')} = {m('DateEn')}"),
        Row("D = DateNl", f"={m('D')} = {m('DateNl')}"),
        Row("D = constant 2026-03-15 14:30:05", f'={m("D")} = "2026-03-15 14:30:05"'),
        Row("NullBool = Yes", f"={m('NullBool')} = {m('Yes')}"),
        Row("Yes = NullBool", f"={m('Yes')} = {m('NullBool')}"),
        Row("NullText = Yes", f"={m('NullText')} = {m('Yes')}"),
        Row("NullDate = D", f"={m('NullDate')} = {m('D')}"),
        Row("D = NullDate", f"={m('D')} = {m('NullDate')}"),
        Row("NullText = D", f"={m('NullText')} = {m('D')}"),
        Row("NullDate = NullDate", f"={m('NullDate')} = {m('NullDate')}"),
        Row("D + x", f'={m("D")} + "x"'),
        Row("x + D", f'="x" + {m("D")}'),
        Row("D + DateIso", f"={m('D')} + {m('DateIso')}"),
        Row("DecMax / DecHalf (0.5)", f"={m('DecMax')} / {m('DecHalf')}"),
        Row("DecMax / DecTenth (0.1)", f"={m('DecMax')} / {m('DecTenth')}"),
        Row("DecMax / DecHalf & |", f"={m('DecMax')} / {m('DecHalf')} & \"|\""),
        Row("TabBefore (tab 12) + 7", f"={m('TabBefore')} + 7"),
        Row("TabAfter (12 tab) + 7", f"={m('TabAfter')} + 7"),
        Row("$ 5 + 7", f"={m('DollarSpace')} + 7"),
        Row("euro space 5 + 7", f"={m('EuroSpace')} + 7"),
        Row("&h1F + 7", f"={m('HexLower')} + 7"),
        Row("&H7FFFFFFF + 7", f"={m('HexMax')} + 7"),
        Row("&H80000000 + 7", f"={m('HexPast')} + 7"),
        Row("&HFFFFFFFF + 7", f"={m('HexAll')} + 7"),
        Row("&H100000000 + 7", f"={m('HexLong')} + 7"),
        Row("Sum(Big Int64: 3037000500, 1)", f"={big}"),
        Row("Sum(Big) / 7", f"={big} / 7"),
        Row("Sum(Big) * Sum(Big)", f"={big} * {big}"),
        Row("Sum(Small Int32 + Big Int64)", f"={both}"),
        Row("Sum(Small + Big) / 7", f"={both} / 7"),
        Row("BackgroundColor null", "x", box_style={"BackgroundColor": f"={m('NullText')}"}),
        Row("BackgroundColor empty string", "x", box_style={"BackgroundColor": '=""'}),
        Row("BackgroundColor =Transparent", "x", box_style={"BackgroundColor": '="Transparent"'}),
        Row("hidden true, abc + 7 inside", '="abc" + 7', hidden="true"),
        Row("hidden =True, abc * 2 inside", '="abc" * 2', hidden="=True"),
    ]


def value_tables(top):
    """A group on I + L + Dbl, whose key is an Int32 1, an Int64 1 or a Double 1 per row; two tables over Lines with
    the filter Kind = b (three of six rows) hidden by CountRows() = 6 and by CountRows() = 3."""
    items = []
    group_rows = data.labelled("group", [["First(Name)", "=First(Fields!Name.Value)", "CountRows()", "=CountRows()"]])
    item, top = data.table("KeyTable", "Keys", top + data.ROW, [], [], [],
                           group=("ByKey", "=Fields!I.Value + Fields!L.Value + Fields!Dbl.Value", group_rows, []))
    items.append(item)
    for name, count in (("HiddenSix", 6), ("HiddenThree", 3)):
        detail = data.labelled(f"{name} detail", [["Kind", "=Fields!Kind.Value", "CountRows()", "=CountRows()"]])
        item, top = data.table(name, "Lines", top + data.ROW, [], detail, [], filters=[("=Fields!Kind.Value", "=\"b\"")],
                               hidden=f"=(CountRows() = {count})")
        items.append(item)
    return items, top


def value_case(language):
    items, bottom = data.column(value_rows())
    tables, bottom = value_tables(bottom)
    sets = {"More": (MORE_FIELDS, None), "Bigs": (BIG_FIELDS, None), "Keys": (KEY_FIELDS, None),
            "Lines": (data.LINE_FIELDS, None)}
    return data.report(items + tables, bottom, sets, language=language)


PARAMETER_CASES = {
    # name: (parameter (name, type, nullable, allow blank, default), value given)
    "data-parameter-not-nullable-null": (("P", "String", False, False, None), None),
    "data-parameter-not-blank-empty": (("P", "String", False, False, None), ""),
    "data-parameter-integer-spaces": (("P", "Integer", False, False, None), " 12 "),
}


def parameter_case(parameter):
    rows = [Row("[ & P & ]", '="[" & Parameters!P.Value & "]"'), Row("P + 1", "=Parameters!P.Value + 1")]
    items, bottom = data.column(rows)
    return data.report(items, bottom, parameters=[parameter])


def filter_decimal_case():
    """A dataset filter of a Decimal field (3, 3.0, 3.5, 4) against an Integer parameter (3)."""
    rows = [Row("CountRows(Amounts)", '=CountRows("Amounts")'), Row("Sum(A, Amounts)", '=Sum(Fields!A.Value, "Amounts")')]
    items, bottom = data.column(rows)
    return data.report(items, bottom, {"Amounts": ({"A": "Decimal"}, [("=Fields!A.Value", "=Parameters!Count.Value")])},
                       parameters=[("Count", "Integer", False, False, None)])


def value_cases(folder, fails=None):
    fails = fails or {}
    given = dict(VALUE_DATA, Lines=data.LINE_DATA["Lines"])
    for suffix, language in (("", None), ("-report-nl-nl", "nl-NL")):
        data.write_definition(folder, "data-guessed-values" + suffix, value_case(language))
        data.write_case(folder, "data-guessed-values" + suffix, "data-guessed-values" + suffix, data_sets=given)
    for name, (parameter, value) in PARAMETER_CASES.items():
        data.write_definition(folder, name, parameter_case(parameter))
        data.write_case(folder, name, name, parameters={"P": value}, fails=fails.get(name))
    data.write_definition(folder, "data-background-transparent", transparent_case())
    data.write_case(folder, "data-background-transparent", "data-background-transparent",
                    fails=fails.get("data-background-transparent"))
    data.write_definition(folder, "data-filter-decimal-integer", filter_decimal_case())
    data.write_case(folder, "data-filter-decimal-integer", "data-filter-decimal-integer", parameters={"Count": "3"},
                    data_sets={"Amounts": {"fields": {"A": "Decimal"}, "rows": [{"A": "3"}, {"A": "3.0"}, {"A": "3.5"},
                                                                                {"A": "4"}]}},
                    fails=fails.get("data-filter-decimal-integer"))


def transparent_case():
    """The constant BackgroundColor Transparent on a textbox."""
    items, bottom = data.column([Row("BackgroundColor Transparent", "x", box_style={"BackgroundColor": "Transparent"})])
    return data.report(items, bottom)


# Cases the reference refuses: the innermost exception's fragment.
REQUIRED = "One or more parameters required to run the report have not been specified."
FAILS = {
    "data-parameter-not-nullable-null": REQUIRED,
    "data-parameter-not-blank-empty": REQUIRED,
    "data-background-transparent": "which is not a valid BackgroundColor.",
}


# ---------------------------------------------------------------------------------------------------------------------
# Cases that tell readings apart: chains whose boxes do not grow to fit (designed higher than their text, without
# `CanGrow`, empty), chains whose order or neighbours differ, tables at another place and with other rows; a soft
# hyphen at a line end in boxes of several widths; a null in a detail row of 8; items of no height that tie in left;
# currency strings without a space and number keys whose prints differ.

TELL_COUNT = 200


def chain_report(boxes, body_width=120):
    """`boxes`: (name, left, top, height, value, can grow) in definition order; the page ends 30 pt under the lowest."""
    items = [text_cases.textbox(name, left, top, 100, height, value, 10, can_grow=grow, background=COLOURS[index % 2])
             for index, (name, left, top, height, value, grow) in enumerate(boxes)]
    bottom = max(top + height for _, _, top, height, _, _ in boxes)
    return tall_report(items, body_width, bottom, int(bottom + 2 * MARGIN + 30))


def tell_chain(kind):
    """TELL_COUNT boxes of 10 pt one under another, GAP apart: `tall` designed 20 high (one line needs 18.184),
    `fixed` one line without `CanGrow`, `empty` an empty value, `reverse` one line, defined from the lowest up."""
    height = 20 if kind == "tall" else PITCH[10] + 2 * PADDING
    value = "" if kind == "empty" else "a"
    boxes = [(f"C{index}", 0, index * (height + GAP), height, value, kind != "fixed") for index in range(TELL_COUNT)]
    return chain_report(boxes[::-1] if kind == "reverse" else boxes)


BESIDE_COUNT = 60


def tell_two_columns():
    """Column L (TELL_COUNT boxes at left 0, defined first) and column R beside it (BESIDE_COUNT boxes at left 130,
    defined after L) at the same tops: R ends above most of L."""
    height = PITCH[10] + 2 * PADDING
    boxes = [(f"L{index}", 0, index * (height + GAP), height, "a", True) for index in range(TELL_COUNT)]
    boxes += [(f"R{index}", 130, index * (height + GAP), height, "b", True) for index in range(BESIDE_COUNT)]
    return chain_report(boxes, body_width=240)


# The table rows of the 2048 mm question: a table that starts lower, and rows that grow to three lines.
TABLE_OFFSET = {"top": 1000, "count": 211}
TABLE_TALL = {"lines": 3, "count": 160}

# A soft hyphen at a line end: (text, inner width). Lato at 10 pt, kerned: `Extraordinary` 59.33, a hyphen 3.715.
SOFT_HYPHEN_WIDTHS = [
    ("Extraordinary­wordlength", 60), ("Extraordinary­wordlength", 61.5),
    ("Extraordinary­wordlength", 63), ("Extraordinary­wordlength", 64.5),
    ("Extra­ordinary­wordlength", 64), ("Extra­ordinary­wordlength", 65.5),
    ("Extra­ordinary­wordlength", 67.5),
]


def soft_hyphen_widths_case():
    items = [text_cases.textbox(f"W{index}", 0, index * 70, inner + 4, 18.184, text, 10, background=COLOURS[index % 2])
             for index, (text, inner) in enumerate(SOFT_HYPHEN_WIDTHS)]
    return text_cases.report(items, 200, len(SOFT_HYPHEN_WIDTHS) * 70)


def null_row_case():
    """A table of one column whose detail row is 8 high, its growing cell holding Text; U under it."""
    scene = layout.Scene()
    table = layout.tablix(scene, "T", 0, 0, (100,), [(8, [layout.Cell("=Fields!Text.Value")])],
                          [layout.detail_member("T")], background="#20A060")
    under = scene.text("U", 0, 20, 100, value="u", background="#A020E0", record=False)
    return tall_report([table, under], 120, 40, 300, data=layout.ROW_FIELDS)


NULL_ROWS = [{"Name": "r1", "Text": "", "Kind": "k", "Colour": None},
             {"Name": "r2", "Text": None, "Kind": "k", "Colour": None},
             {"Name": "r3", "Text": None, "Kind": "k", "Colour": None},
             {"Name": "r4", "Text": "x", "Kind": "k", "Colour": None},
             {"Name": "r5", "Text": None, "Kind": "k", "Colour": None}]

# (name, left, top, height, lines) in definition order: J then Z7 at one top and left; Z8, L, Z9 at another.
ZERO_TIES = [("J", 0, 0, 20, 3), ("Z7", 0, 0, 0, 1), ("K", 0, 30, 20, 1),
             ("Z8", 0, 200, 0, 1), ("L", 0, 200, 20, 3), ("Z9", 0, 200, 0, 1), ("M", 0, 230, 20, 1)]


def zero_ties_case():
    s = layout.Scene()
    items = [s.text(name, left, top, height=height, lines=lines, value=(name.lower() if height == 0 else None))
             for name, left, top, height, lines in ZERO_TIES]
    return layout.report(items, 600, design=s.design)


KIND_FIELDS = {"I": "Int32", "L": "Int64", "Dbl": "Double", "Dec": "Decimal", "Max32": "Int32", "Max64": "Int64",
               "Name": "String"}


def kind_rows(*kinds):
    """One row per (name, field, value): that field holds the value, the other three key fields are null."""
    return [dict({"I": None, "L": None, "Dbl": None, "Dec": None, "Max32": 2147483647, "Max64": 9223372036854775807},
                 Name=name, **{field: value}) for name, field, value in kinds]


DECIMAL_ONE, INT32_ONE, INT64_ONE, DOUBLE_ONE = (("decimal", "Dec", "1.0"), ("int32", "I", 1), ("int64", "L", 1),
                                                 ("double", "Dbl", 1.0))
KIND_DATA = {
    # The key per row, printed with the Int32 and the Int64 maximum added.
    "Kinds": kind_rows(DECIMAL_ONE, INT32_ONE, INT64_ONE, DOUBLE_ONE),
    # A group on keys of Int32, Int64 and Double, the Int32 first (as `data-guessed-values`): the group prints the
    # first row's key.
    "Numbers": kind_rows(INT32_ONE, INT64_ONE, DOUBLE_ONE, ("int32 again", "I", 1)),
}
KEY = "Fields!I.Value + Fields!L.Value + Fields!Dbl.Value + Fields!Dec.Value"
CURRENCY_FIELDS = {"DollarNoSpace": "String", "EuroNoSpace": "String"}
CURRENCY_DATA = {"Currency": {"fields": CURRENCY_FIELDS, "rows": [{"DollarNoSpace": "$5", "EuroNoSpace": "€5"}]}}


def key_group_table(name, data_set, top):
    group_rows = data.labelled("group", [["First(Name)", "=First(Fields!Name.Value)", "CountRows()", "=CountRows()"],
                                         ["key", f"={KEY}", "key + Max64", f"={KEY} + Fields!Max64.Value"]])
    return data.table(name, data_set, top + data.ROW, [], [], [], group=(f"{name}Key", f"={KEY}", group_rows, []))


def currency_kinds_case(language):
    """`"$5" + 7` and `"€5" + 7`; per row of Kinds the key (a Decimal 1.0, an Int32 1, an Int64 1, a Double 1, the
    other three fields null) and the key plus the Int32 and the Int64 maximum; a group on that key over Numbers."""
    rows = [Row("$5 + 7", f"={data.first('DollarNoSpace', 'Currency')} + 7"),
            Row("euro 5 + 7", f"={data.first('EuroNoSpace', 'Currency')} + 7")]
    items, top = data.column(rows)
    detail = data.labelled("row", [["Name", "=Fields!Name.Value", "key", f"={KEY}"],
                                   ["key + Max32", f"={KEY} + Fields!Max32.Value", "key + Max64",
                                    f"={KEY} + Fields!Max64.Value"]])
    item, top = data.table("RowTable", "Kinds", top + data.ROW, [], detail, [])
    items.append(item)
    item, top = key_group_table("KeyTable", "Numbers", top)
    items.append(item)
    return data.report(items, top, {"Currency": (CURRENCY_FIELDS, None), "Kinds": (KIND_FIELDS, None),
                                    "Numbers": (KIND_FIELDS, None)}, language=language)


def decimal_key_case():
    """A group on the key over Keys alone."""
    item, top = key_group_table("KeyTable", "Keys", 0)
    return data.report([item], top, {"Keys": (KIND_FIELDS, None)})


# Groups on two rows whose keys are of two number types, in both orders: data-group-key-<first>-<second>.
KEY_KINDS = {"int32": INT32_ONE, "int64": INT64_ONE, "double": DOUBLE_ONE, "decimal": DECIMAL_ONE}
KEY_PAIR_CASES = {f"data-group-key-{first}-{second}": kind_rows(KEY_KINDS[first], KEY_KINDS[second])
                  for first in KEY_KINDS for second in KEY_KINDS if first != second}


def telling_cases(folder, fails=None):
    for kind in ("tall", "fixed", "empty", "reverse"):
        write(folder, f"drift-{kind}", tell_chain(kind))
    write(folder, "drift-two-columns", tell_two_columns())
    write(folder, "drift-table-offset", drift_table(**TABLE_OFFSET),
          {"Rows": {"fields": layout.ROW_FIELDS, "rows": drift_table_rows(count=TABLE_OFFSET["count"])}})
    write(folder, "drift-table-tall-rows", drift_table(**TABLE_TALL),
          {"Rows": {"fields": layout.ROW_FIELDS, "rows": drift_table_rows(**TABLE_TALL)}})
    write(folder, "breaks-soft-hyphen-widths", soft_hyphen_widths_case())
    write(folder, "text-table-null-row", null_row_case(), {"Rows": {"fields": layout.ROW_FIELDS, "rows": NULL_ROWS}})
    write(folder, "layout-zero-height-ties", zero_ties_case())
    given = dict(CURRENCY_DATA, **{name: {"fields": KIND_FIELDS, "rows": rows} for name, rows in KIND_DATA.items()})
    for suffix, language in (("", None), ("-report-nl-nl", "nl-NL")):
        data.write_definition(folder, "data-currency-key-kinds" + suffix, currency_kinds_case(language))
        data.write_case(folder, "data-currency-key-kinds" + suffix, "data-currency-key-kinds" + suffix,
                        data_sets=given)
    for name, rows in KEY_PAIR_CASES.items():
        data.write_definition(folder, name, decimal_key_case())
        data.write_case(folder, name, name, data_sets={"Keys": {"fields": KIND_FIELDS, "rows": rows}},
                        fails=(fails or {}).get(name))


# Group keys that the reference cannot compare: the innermost exception's fragment.
TELLING_FAILS = {f"data-group-key-{a}-{b}": f"Cannot compare data of types System.{kinds[1]} and System.{kinds[0]}."
                 for a, b, kinds in (("decimal", "double", ("Decimal", "Double")), ("double", "decimal", ("Double", "Decimal")),
                                     ("double", "int64", ("Double", "Int64")), ("int64", "double", ("Int64", "Double")))}


def main():
    folder = sys.argv[1] if len(sys.argv) > 1 else os.path.join(HERE, "cases")
    os.makedirs(folder, exist_ok=True)
    drift_cases(folder)
    break_cases(folder)
    text_cases_(folder)
    layout_cases_(folder)
    value_cases(folder, FAILS)
    telling_cases(folder, TELLING_FAILS)


if __name__ == "__main__":
    main()
