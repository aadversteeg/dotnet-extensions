"""Writes the acceptance cases of cases/: small generic cases of five situations that real reports show and the other
cases do not: a line that wraps at a space after a digit (`text-digit-space`), a body a hair wider than the printable
width (`page-body-hair-*`), a text that ends with a line break (`text-trailing-break*`), a subreport whose datasets
are all empty inside a container (`sub-empty-*`), and a subreport in a table cell that spans columns (`sub-span-*`).

Usage: python make-acceptance-cases.py [cases folder]

Names and texts are neutral. Positions and sizes are in points unless a case says otherwise. `DESIGNS` keeps, per
case, what verify.py needs: the boxes of `text-digit-space` (their texts and places), the widths of the hair cases,
and the designs of the other cases as the layout and subreport generators record them.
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
subs = _load("make_subreport_cases", "make-subreport-cases.py")
pt, HEADER, MARGIN = layout.pt, layout.HEADER, layout.MARGIN
Cell, tablix, ROW_FIELDS = layout.Cell, layout.tablix, layout.ROW_FIELDS
REGULAR = text_cases.REGULAR

DESIGNS = {}

# ---------------------------------------------------------------------------------------------------------------------
# A line that wraps at a space: what the character before the space does. Each value is (first line, separator, rest):
# the box is as wide as the first line plus a little (`end`: 0.05 pt, so even the space does not fit; `fit`: 4 pt, so
# the space fits and the rest does not). Lato 10 pt, padding 2; three columns: left, right and centre aligned.

SPACE_VALUES = [
    ("item 12", " ", "boxes"),          # a digit before the space
    ("12 34", " ", "56"),               # digits only
    ("a1 b2", " ", "c3"),               # letter digit pairs
    ("on 15/03/2026", " ", "shipped"),  # a date
    ("total 1250.50", " ", "kg"),       # an amount with a unit
    ("item boxes", " ", "twelve"),      # a letter before the space
    ("item boxes.", " ", "twelve"),     # a full stop
    ("item boxes,", " ", "twelve"),     # a comma
    ("(item)", " ", "boxes"),           # a closing parenthesis after a letter
    ("item 12.", " ", "boxes"),         # a digit and a full stop
    ("item 12,", " ", "boxes"),         # a digit and a comma
    ("item (12)", " ", "boxes"),        # a digit and a closing parenthesis
    ("item 12%", " ", "boxes"),         # a digit and a percent sign
    ("item 12", "  ", "boxes"),         # two spaces after a digit
    ("item boxes", "  ", "twelve"),     # two spaces after a letter
]
SPACE_EXTRAS = {"end": 0.05, "fit": 4}
# A space at the end of a line that ends with a line break (before the break): after a digit and after a letter.
BREAK_VALUES = [("item 12 ", "boxes"), ("item boxes ", "twelve"), ("item 12", "boxes")]
ALIGNS = ("Left", "Right", "Center")
COLUMN = 170
ROW = 40


def digit_space_case():
    items, boxes = [], []
    row = 0
    for index, (first, separator, rest) in enumerate(SPACE_VALUES):
        for kind, extra in SPACE_EXTRAS.items():
            inner = REGULAR.width(first, 10, True) + extra
            for column, align in enumerate(ALIGNS):
                name = f"Box{index + 1}{kind.capitalize()}{align}"
                left, top = column * COLUMN, 10 + row * ROW
                value = first + separator + rest
                items.append(text_cases.textbox(name, left, top, float(pt(inner + 4)[:-2]), 36, value, align=align))
                boxes.append(dict(name=name, left=left, top=top, width=float(pt(inner + 4)[:-2]), value=value,
                                  first=first, separator=separator, rest=rest, align=align, kind=kind))
            row += 1
    for index, (first, rest) in enumerate(BREAK_VALUES):
        inner = 120
        for column, align in enumerate(ALIGNS):
            name = f"Break{index + 1}{align}"
            left, top = column * COLUMN, 10 + row * ROW
            value = f'="{first}" & vbCrLf & "{rest}"'
            items.append(text_cases.textbox(name, left, top, inner + 4, 36, value, align=align))
            boxes.append(dict(name=name, left=left, top=top, width=inner + 4, value=None, first=first,
                              separator="\n", rest=rest, align=align, kind="break"))
        row += 1
    height = 20 + row * ROW
    DESIGNS["text-digit-space"] = boxes
    return text_cases.report(items, 3 * COLUMN, height)


# The same around the width of the first line: inner widths from 0.7 pt below the first line's measured width to 0.1
# above it, in steps of 0.02, left and right aligned; at 8 pt a line of digits keeps its last word in a narrower box
# (see "Repeated glyphs at 8 pt"), so its space starts past the box.
SWEEP_VALUES = [("1234 5678", " ", "boxes"), ("item 12345678", " ", "boxes"), ("item abcdefgh", " ", "boxes"),
                ("total 1250.50", " ", "kg")]
SWEEP_STEPS = [n * 0.02 - 0.7 for n in range(41)]


def digit_space_sweep(size):
    items, boxes = [], []
    row = 0
    pitch_height = 26 if size == 8 else 30
    for index, (first, separator, rest) in enumerate(SWEEP_VALUES):
        measured = REGULAR.width(first, size, True)
        for step in SWEEP_STEPS:
            inner = float(pt(measured + step)[:-2])
            for column, align in enumerate(ALIGNS[:2]):
                name = f"Sweep{index + 1}Step{row % len(SWEEP_STEPS) + 1}{align}"
                left, top = column * COLUMN, 10 + row * pitch_height
                value = first + separator + rest
                items.append(text_cases.textbox(name, left, top, inner + 4, pitch_height - 4, value, size=size,
                                                align=align))
                boxes.append(dict(name=name, left=left, top=top, width=inner + 4, value=value, first=first,
                                  separator=separator, rest=rest, align=align, kind="sweep", size=size))
            row += 1
    height = 20 + row * pitch_height
    DESIGNS[f"text-digit-space-sweep-{size}"] = boxes
    return text_cases.report(items, 2 * COLUMN, height, page_height=row * (40 if size == 8 else 50) + 100)


# At 10 pt a first line that ends in a digit needs more than its measured width: inner widths from 0.1 pt below it to
# 3 pt above it, in steps of 0.05, left aligned, one column per value.
WIDE_VALUES = [("item 12", " ", "boxes"), ("12 34", " ", "56"), ("a1 b2", " ", "c3"), ("item 1", " ", "boxes"),
               ("item 1234", " ", "boxes"), ("1234 5678", " ", "boxes"), ("item abcd", " ", "boxes"),
               ("item 12.", " ", "boxes")]
WIDE_STEPS = [n * 0.05 - 0.1 for n in range(63)]


def digit_space_wide():
    items, boxes = [], []
    for index, (first, separator, rest) in enumerate(WIDE_VALUES):
        measured = REGULAR.width(first, 10, True)
        for row, step in enumerate(WIDE_STEPS):
            inner = float(pt(measured + step)[:-2])
            name = f"Wide{index + 1}Step{row + 1}"
            left, top = index * 90, 10 + row * 30
            items.append(text_cases.textbox(name, left, top, inner + 4, 26, first + separator + rest))
            boxes.append(dict(name=name, left=left, top=top, width=inner + 4, value=first + separator + rest,
                              first=first, separator=separator, rest=rest, align="Left", kind="wide", size=10))
    DESIGNS["text-digit-space-wide-10"] = boxes
    return text_cases.report(items, len(WIDE_VALUES) * 90, 20 + len(WIDE_STEPS) * 30, page_height=3300)


# ---------------------------------------------------------------------------------------------------------------------
# A body a hair wider than the printable width. The small page (300 x 200, margins 20: 260 x 160 printable), a body
# 100 high with a fill and a box at its left. `pt`: the body's Width is 260 plus the excess; `item`: the body is 260
# wide and a box's right edge passes it by the excess; `table`: the body is 260 wide, a table's `Width` 200 and its
# columns 130 and 130 plus the excess. `cm`: a page of 21 x 10 cm with margins of 1.5 cm (18 cm printable) and a body
# whose Width is written in centimetres with five decimals.

HAIR_PT = ["0", "0.0005", "0.001", "0.002", "0.005", "0.01", "0.02", "0.028", "0.0283", "0.0284", "0.0285", "0.029", "0.05", "0.1", "0.5"]
HAIR_ITEM = ["0.001", "0.01", "0.028", "0.029", "0.05", "0.5"]
HAIR_CM = ["18.00000", "18.00004", "18.00010", "18.00050", "18.00098", "18.00100", "18.00102", "18.00110",
           "18.00200", "18.01000"]


def hair_report(body_width, items, page=("300pt", "200pt"), margin="20pt", data=False):
    return (HEADER + "  <Body>\n    <ReportItems>\n" + "".join(items) + "    </ReportItems>\n"
            + "    <Height>100pt</Height>\n    <Style><BackgroundColor>#E0E0A0</BackgroundColor></Style>\n  </Body>\n"
            + f"  <Width>{body_width}</Width>\n  <Page>\n    <PageHeight>{page[1]}</PageHeight>\n"
            + f"    <PageWidth>{page[0]}</PageWidth>\n"
            + "".join(f"    <{side}Margin>{margin}</{side}Margin>\n" for side in ("Left", "Right", "Top", "Bottom"))
            + "  </Page>\n" + (layout.data_xml(ROW_FIELDS) if data else "") + "</Report>\n")


def hair_box(name, left, width):
    return (f'<Textbox Name="{name}"><CanGrow>true</CanGrow><Paragraphs><Paragraph><TextRuns><TextRun>'
            f"<Value>{name}</Value><Style><FontFamily>Lato</FontFamily></Style></TextRun></TextRuns><Style />"
            f"</Paragraph></Paragraphs><Top>10pt</Top><Left>{left}</Left><Height>20pt</Height><Width>{width}</Width>"
            "<Style><BackgroundColor>#A0E060</BackgroundColor><PaddingLeft>2pt</PaddingLeft><PaddingRight>2pt"
            "</PaddingRight><PaddingTop>2pt</PaddingTop><PaddingBottom>2pt</PaddingBottom></Style></Textbox>\n")


def hair_cases():
    result = {}
    for excess in HAIR_PT:
        width = f"{260 + float(excess):.4f}".rstrip("0").rstrip(".") + "pt"
        result[f"page-body-hair-{excess}"] = (hair_report(width, [hair_box("Left", "0pt", "100pt")]), {}, width)
    for excess in HAIR_ITEM:
        width = f"{100 + float(excess):.4f}".rstrip("0").rstrip(".") + "pt"
        result[f"page-body-hair-item-{excess}"] = (
            hair_report("260pt", [hair_box("Left", "0pt", "100pt"), hair_box("Right", "160pt", width)]), {},
            f"item right 160pt + {width}")
        scene = layout.Scene()
        table = tablix(scene, "T", 0, 40, (130, 130 + float(excess)), [(20, [Cell("a"), Cell("b")])],
                       [layout.member()], width=200)
        result[f"page-body-hair-table-{excess}"] = (
            hair_report("260pt", [hair_box("Left", "0pt", "100pt"), table], data=True),
            {"Rows": {"fields": ROW_FIELDS, "rows": layout.rows(1)}}, f"columns 130pt + {130 + float(excess)}pt")
    for width in HAIR_CM:
        result[f"page-body-hair-cm-{width}"] = (
            hair_report(f"{width}cm", [hair_box("Left", "0cm", "3cm")], page=("21cm", "10cm"), margin="1.5cm"), {},
            f"{width}cm")
    for name, (_, _, width) in result.items():
        # How far the body's content passes the printable width, in points (a centimetre is 72 / 2.54 points).
        tail = name.rsplit("-", 1)[1]
        excess = (float(tail) - 18) * 72 / 2.54 if "-cm-" in name else float(tail)
        DESIGNS[name] = dict(width=width, excess=excess, margin=1.5 * 72 / 2.54 if "-cm-" in name else MARGIN)
    return result


# ---------------------------------------------------------------------------------------------------------------------
# A text that ends with a line break. Growing boxes (Lato 10 pt, padding 2) with a box under each, and a table whose
# detail cell prints the row's Text. The first row's Text ends with a line feed (`text-trailing-break`) or with a
# carriage return and line feed (`-crlf`).

TRAILING_ROWS = ["one\n", "one", "one\r\n", "one\n\n", "one\r\n\r\n", "one\ntwo\n"]


def trailing_case(s):
    first = '=First(Fields!Text.Value, "Rows")'
    items = [
        s.text("Text1", 0, 0, 100, 20, value='="one" & vbCrLf'), s.text("Under1", 0, 30, 100, 20),
        s.text("Text2", 120, 0, 100, 20, value='="one" & vbCrLf & "two" & vbCrLf'), s.text("Under2", 120, 30, 100, 20),
        s.text("Text3", 240, 0, 100, 20, value='="one" & vbCrLf & vbCrLf'), s.text("Under3", 240, 30, 100, 20),
        s.text("Text4", 360, 0, 100, 20, value=first), s.text("Under4", 360, 30, 100, 20),
        s.text("Text5", 0, 100, 100, 20, value="one\r\n"), s.text("Under5", 0, 130, 100, 20),
        s.text("Text6", 120, 100, 100, 20, value='="one"'), s.text("Under6", 120, 130, 100, 20),
        s.text("Text7", 240, 100, 100, 20, value='="one " & vbCrLf', align="Right"), s.text("Under7", 240, 130, 100, 20),
        s.text("Text8", 360, 100, 100, 20, value='="one" & vbCrLf', align="Right"), s.text("Under8", 360, 130, 100, 20),
    ]
    items.append(tablix(s, "T", 0, 200, (60, 100), [(20, [Cell("=Fields!Name.Value"), Cell("=Fields!Text.Value")])],
                        [layout.detail_member("T")]))
    items.append(s.text("U", 0, 360, 100, 20))
    return items, 420


def trailing_data(first):
    rows = layout.rows(len(TRAILING_ROWS), text={i: (first if i == 0 else t) for i, t in enumerate(TRAILING_ROWS)})
    return {"Rows": {"fields": ROW_FIELDS, "rows": rows}}


# ---------------------------------------------------------------------------------------------------------------------
# A subreport whose datasets all have no rows, in a container with items above and under it. The subreport `Detail`
# (body 150 x 20) holds a table over `Lines` filtered on Key; the item is 150 x 30, so with rows it shrinks by 10 and
# without rows it takes no height. `-rows`: every key has one row. The main report's ConsumeContainerWhitespace true,
# or false (`-consume-false`).

def detail_inner():
    return subs.rows_inner()


def empty_list(c):
    """A list over `Rows` (one column 300, blocks of 90): N at 5, 5 above the subreport, S at 120, 30 (150 x 30), M at
    120, 70 under S and P at 5, 70 under S's designed bottom in the other column; U under the list."""
    s = c.scene

    def block(scene):
        scene.design.parents.append("Lr0c0")
        xml = (scene.text("N", 5, 5, 100, 20, value="=Fields!Name.Value")
               + subs.subreport(c, "S", "Detail", 120, 30, 150, 30, detail_inner(),
                                parameters=[("Key", "=Fields!Name.Value")])
               + scene.text("M", 120, 70, 100, 20, value="m") + scene.text("P", 5, 70, 100, 20, value="p"))
        scene.design.parents.pop()
        return xml
    xml = tablix(s, "L", 0, 10, (300,), [(90, [Cell(None, rectangle=block)])], [layout.detail_member("L")])
    return [xml, s.text("U", 0, 110)], 160, {"data": {"Rows": (ROW_FIELDS, None)}}


def empty_cell(c):
    """A table over `Rows`: header (20), a detail row of 40 whose second cell holds the subreport (Key = Name) beside
    the Name and a third cell, footer (20); U under it."""
    s = c.scene
    xml = tablix(s, "T", 0, 10, (60, 160, 60),
                 [(20, [Cell("H1"), Cell("H2"), Cell("H3")]),
                  (40, [Cell("=Fields!Name.Value"), Cell("sub"), Cell("d")]),
                  (20, [Cell("F1"), Cell("F2"), Cell("F3")])],
                 [layout.member(), layout.detail_member("T"), layout.member()])
    sub = subs.subreport(c, "S", "Detail", None, None, None, None, detail_inner(),
                         parameters=[("Key", "=Fields!Name.Value")], record=False)
    s.design.items.append(dict(name="S", kind="subreport", report="Detail", cell=("T", 1, 1), keep=False,
                               border=None, parent="T", colour=None, parameters=[("Key", "=Fields!Name.Value")]))
    return [subs.in_cell(xml, "Tr1c1", sub), s.text("U", 0, 110)], 160, {"data": {"Rows": (ROW_FIELDS, None)}}


def empty_rect(c):
    """R (300 x 90 at 0, 10) holding N at 5, 5, S at 120, 30 (150 x 30, Key r1), M at 120, 70 and P at 5, 70; B under
    R."""
    s = c.scene

    def children(at):
        return (s.text("N", 5, 5, 100, 20, offset=at)
                + subs.subreport(c, "S", "Detail", 120, 30, 150, 30, detail_inner(), parameters=[("Key", "r1")],
                                 offset=at)
                + s.text("M", 120, 70, 100, 20, offset=at) + s.text("P", 5, 70, 100, 20, offset=at))
    return [s.rectangle("R", 0, 10, 300, 90, children), s.text("B", 0, 110)], 160, {}


# ---------------------------------------------------------------------------------------------------------------------
# A subreport in a table cell that spans columns. Columns 60, 80, 80, 60, 60; a header row and a footer row of five
# cells; the detail row: the Name, the subreport spanning `span` columns, and a cell for each column after it. X right
# of the table, B under it. The subreport's body is `width` wide (a table over `Lines` with two equal columns).

def span_inner(width):
    def items(s):
        return [subs.lines_table(s, "T", 0, 0, hidden="=(CountRows() = 0)", columns=(width / 2, width / 2))]
    return subs.Inner(items, 20, width, data_sets={"Lines": (subs.LINE_FIELDS, subs.KEY_FILTER)},
                      parameters=subs.KEY_PARAMETER, header=None, footer=None)


def span_case(span, width):
    def build(c):
        s = c.scene
        columns = (60, 80, 80, 60, 60)
        detail = ([Cell("=Fields!Name.Value"), Cell("sub", span=span)]
                  + [Cell(f"d{n + 1}") for n in range(1 + span, len(columns))])
        xml = tablix(s, "T", 0, 10, columns,
                     [(20, [Cell(f"H{n + 1}") for n in range(len(columns))]), (30, detail),
                      (20, [Cell(f"F{n + 1}") for n in range(len(columns))])],
                     [layout.member(), layout.detail_member("T"), layout.member()])
        sub = subs.subreport(c, "S", "Detail", None, None, None, None, span_inner(width),
                             parameters=[("Key", "=Fields!Name.Value")], record=False)
        s.design.items.append(dict(name="S", kind="subreport", report="Detail", cell=("T", 1, 1), keep=False,
                                   border=None, parent="T", colour=None, span=span,
                                   parameters=[("Key", "=Fields!Name.Value")]))
        return [subs.in_cell(xml, "Tr1c1", sub), s.text("X", 360, 10, 60), s.text("B", 0, 100)], 160, {
            "data": {"Rows": (ROW_FIELDS, None)}}
    return build


SUB_DEFINITIONS = {
    "sub-empty-list": (empty_list, True), "sub-empty-list-rows": (empty_list, True),
    "sub-empty-list-consume-false": (empty_list, False), "sub-empty-list-rows-consume-false": (empty_list, False),
    "sub-empty-cell": (empty_cell, True), "sub-empty-cell-rows": (empty_cell, True),
    "sub-empty-cell-consume-false": (empty_cell, False), "sub-empty-cell-rows-consume-false": (empty_cell, False),
    "sub-empty-rect": (empty_rect, True), "sub-empty-rect-rows": (empty_rect, True),
    "sub-empty-rect-consume-false": (empty_rect, False), "sub-empty-rect-rows-consume-false": (empty_rect, False),
    "sub-span-2-wide": (span_case(2, 200), True), "sub-span-3-wide": (span_case(3, 260), True),
    "sub-span-2-narrow": (span_case(2, 120), True), "sub-span-2-exact": (span_case(2, 160), True),
}
ROWS_3 = {"Rows": {"fields": ROW_FIELDS, "rows": layout.rows(3)}}
LINES_ALL = {"Lines": {"fields": subs.LINE_FIELDS, "rows": subs.lines({"r1": ["one"], "r2": ["two"], "r3": ["three"]})}}
LINES_NONE = {"Lines": {"fields": subs.LINE_FIELDS, "rows": []}}


def sub_cases():
    for name, (build, consume) in SUB_DEFINITIONS.items():
        case = subs.Case()
        items, height, options = build(case)
        rdlc = subs.report(case, items, height, consume=consume, **options)
        DESIGNS[name] = {"items": case.scene.design.items, "subreports": case.inner_designs}
        parent = ROWS_3 if "data" in options else {}
        data = LINES_NONE if name.startswith("sub-empty-") and "-rows" not in name else LINES_ALL
        yield name, case, rdlc, parent, data


def write(folder, file, text):
    with open(os.path.join(folder, file), "w", encoding="utf-8", newline="\n") as handle:
        handle.write(text)


def case_json(name, data_sets, subreports=None):
    case = {"report": name + ".rdlc", "culture": "en-US", "parameters": {}, "dataSets": data_sets}
    if subreports is not None:
        case["subreports"] = subreports
    return json.dumps(case, indent=2, ensure_ascii=False) + "\n"


def build_all():
    """Every file of the acceptance cases as (file name, text); fills `DESIGNS`."""
    files = [("text-digit-space.rdlc", digit_space_case()), ("text-digit-space.json", case_json("text-digit-space", {}))]
    for size in (8, 10):
        name = f"text-digit-space-sweep-{size}"
        files += [(name + ".rdlc", digit_space_sweep(size)), (name + ".json", case_json(name, {}))]
    files += [("text-digit-space-wide-10.rdlc", digit_space_wide()),
              ("text-digit-space-wide-10.json", case_json("text-digit-space-wide-10", {}))]
    for name, (rdlc, data, _) in hair_cases().items():
        files += [(name + ".rdlc", rdlc), (name + ".json", case_json(name, data))]
    for name, first in (("text-trailing-break", "one\n"), ("text-trailing-break-crlf", "one\r\n")):
        scene = layout.Scene()
        items, height = trailing_case(scene)
        rdlc = layout.report(items, height, design=scene.design, data=True)
        DESIGNS[name] = scene.design.items
        files += [(name + ".rdlc", rdlc), (name + ".json", case_json(name, trailing_data(first)))]
    for name, case, rdlc, parent, data in sub_cases():
        files.append((name + ".rdlc", rdlc))
        subreports = {}
        for report_name, definition in case.definitions.items():
            file = f"{name}.{report_name}.rdlc"
            files.append((file, definition))
            subreports[report_name] = {"report": file, "dataSets": data}
        files.append((name + ".json", case_json(name, parent, subreports)))
    return files


FILES = build_all()


def main():
    folder = sys.argv[1] if len(sys.argv) > 1 else os.path.join(HERE, "cases")
    os.makedirs(folder, exist_ok=True)
    for file, text in FILES:
        write(folder, file, text)


if __name__ == "__main__":
    main()
