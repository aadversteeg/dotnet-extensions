"""Writes the table and page cases of cases/ that follow the page cases: `KeepTogether` on a textbox in a table cell at
a page end (page-cell-keep-*), a cell that does not grow in a row that grows (table-cell-grown-*), the drawing order of
many items (order-many-*), the drift between table rows (drift-table-*), and page headers and footers
(page-hf-missing-*, page-hf-keep, page-hf-push). One .rdlc (schema 2008/01) and one .json per case.

Usage: python make-table-page-cases.py [cases folder]

The helpers come from make-layout-cases.py (items with a background, tables, lists, rectangles), make-page-cases.py
(the small page of 300 x 200 pt with margins of 20, so the body height on a page is 160) and make-follow-up-cases.py
(tall pages for the drift). Every box has a background of its own, so its box reads back as a fill (`shapes.txt`).
`DESIGNS` keeps, per case with a page header or footer, its sections, for verify.py.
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


layout = _load("make_layout_cases", "make-layout-cases.py")
paged = _load("make_page_cases", "make-page-cases.py")
follow = _load("make_follow_up_cases", "make-follow-up-cases.py")
pt = layout.pt
Cell, Scene, tablix, rows, ROW_FIELDS = layout.Cell, layout.Scene, layout.tablix, layout.rows, layout.ROW_FIELDS
static, details = paged.static, paged.details

LINES3 = "one\r\ntwo\r\nthree"


def lines_of(count):
    return "\r\n".join(f"line {n}" for n in range(1, count + 1))


def keep_cells(xml, *names):
    """`xml` with `KeepTogether` true on the textboxes of the cells `names` (as `Tr1c1`: table, row, column)."""
    for name in names:
        opening = f'<Textbox Name="{name}">'
        if opening not in xml:
            raise ValueError(f"no cell {name}")
        xml = xml.replace(opening, opening + "<KeepTogether>true</KeepTogether>", 1)
    return xml


def no_grow(xml, name):
    """`xml` without `CanGrow` on the cell textbox `name`."""
    grown = f'<Textbox Name="{name}"><CanGrow>true</CanGrow>'
    if grown not in xml:
        raise ValueError(f"no growing cell {name}")
    return xml.replace(grown, f'<Textbox Name="{name}">', 1)


def write(folder, name, rdlc, data=None, parameters=None, fails=None):
    with open(os.path.join(folder, name + ".rdlc"), "w", encoding="utf-8", newline="\n") as file:
        file.write(rdlc)
    case = {"report": name + ".rdlc", "culture": "en-US", "parameters": parameters or {},
            "dataSets": {"Rows": {"fields": ROW_FIELDS, "rows": data}} if data is not None else {}}
    if fails:
        case["fails"] = fails
    with open(os.path.join(folder, name + ".json"), "w", encoding="utf-8", newline="\n") as file:
        file.write(json.dumps(case, indent=2, ensure_ascii=False) + "\n")


def small(scene, items, height, **options):
    """A report on the small page (300 x 200, margins 20: the body height on a page is 160)."""
    return paged.report(scene, items, height, **options)


# ---------------------------------------------------------------------------------------------------------------------
# KeepTogether on a textbox in a table cell. The table T has a header row, a detail row and a footer row (columns 80
# and 100); the detail row shows Name in its first cell (Tr1c0) and Text in its second (Tr1c1). A is a box at the top
# of the body, U a box under the table.

def keep_table(top, kept, row=20, header_value="H2", members=None):
    """The table at `top` with KeepTogether on the cells `kept`; the detail row `row` high."""
    def build(scene):
        table = tablix(scene, "T", 0, top, (80, 100),
                       [(20, [Cell("H1"), Cell(header_value)]),
                        (row, [Cell("=Fields!Name.Value"), Cell("=Fields!Text.Value")]),
                        (20, [Cell("F1"), Cell("F2")])],
                       members or [static(), details("T"), static()])
        table = keep_cells(table, *kept)
        return small(scene, [scene.text("A", 0, 0), table, scene.text("U", 0, top + row + 50)], top + row + 80,
                     data=True)
    return build


def keep_header(keep_with, kept):
    """A header row at 120 whose second cell holds three lines (46.552, crossing the page end) with `KeepWithGroup`
    `keep_with` and KeepTogether on the cells `kept`; the first detail row holds ten lines (145.84), so header and row
    together are higher than a page."""
    return keep_table(120, kept, header_value="=\"one\" & vbCrLf & \"two\" & vbCrLf & \"three\"",
                      members=[static(keep_with), details("T"), static()])


def keep_group(kept):
    """One group on Kind (a group header row showing the first Text and CountRows, a group footer row), a table header
    and footer row, at 50: the header row of the third group (from 150) holds three lines and crosses the page end."""
    def build(scene):
        table = tablix(scene, "T", 0, 50, (100, 100),
                       [(20, [Cell("H1"), Cell("H2")]),
                        (20, [Cell("=First(Fields!Text.Value)"), Cell("=CountRows()")]),
                        (20, [Cell("gf1"), Cell("gf2")]),
                        (20, [Cell("F1"), Cell("F2")])],
                       [static(), layout.group_member("ByKind", "=Fields!Kind.Value", [static(), static()]), static()])
        table = keep_cells(table, *kept)
        return small(scene, [scene.text("A", 0, 0), table, scene.text("U", 0, 150)], 180, data=True)
    return build


def keep_list(kept):
    """A list of blocks 60 high (from 0): each block holds a rectangle Inner (at 5, 5; 150 x 50) holding the textbox
    Kept (at 5, 5; 100 x 20) of three lines (46.552). Kept of the third block (from 130) crosses the page end."""
    def build(scene):
        def block(s):
            def inner(at):
                kept_xml = s.text("Kept", 5, 5, 100, 20, lines=3, offset=at, record=False)
                return kept_xml.replace('<Textbox Name="Kept">',
                                        '<Textbox Name="Kept"><KeepTogether>true</KeepTogether>') if kept else kept_xml
            return s.rectangle("Inner", 5, 5, 150, 50, inner)
        table = tablix(scene, "L", 0, 0, (200,), [(60, [Cell(None, rectangle=block)])], [details("L")])
        return small(scene, [table, scene.text("U", 0, 70)], 100, data=True)
    return build


KEEP_CASES = {
    # The detail row r2 (three lines) from 150 crosses the page end (designed 150 to 170 and grown to 196.552).
    "page-cell-keep-none": (keep_table(110, []), rows(4, {1: LINES3})),
    "page-cell-keep-one": (keep_table(110, ["Tr1c1"]), rows(4, {1: LINES3})),
    "page-cell-keep-all": (keep_table(110, ["Tr1c0", "Tr1c1"]), rows(4, {1: LINES3})),
    # Kept is the one-line cell: from 150 its line ends at 166.184 and crosses too; in the second form r2 starts at
    # 140 and holds five lines, so the kept cell's line ends at 156.184, before the page end, and the other cell's
    # second line crosses it.
    "page-cell-keep-other": (keep_table(110, ["Tr1c0"]), rows(4, {1: LINES3})),
    "page-cell-keep-other-short": (keep_table(100, ["Tr1c0"]), rows(4, {1: lines_of(5)})),
    # The row r2 designed 140 to 160 fits; grown to three lines it crosses.
    "page-cell-keep-growth": (keep_table(100, ["Tr1c1"]), rows(4, {1: LINES3})),
    # Rows designed 40 high, one line each: r1 from 130 to 170 crosses, its lines end at 148.184.
    "page-cell-keep-box": (keep_table(110, ["Tr1c1"], row=40), rows(3)),
    "page-cell-keep-box-none": (keep_table(110, [], row=40), rows(3)),
    # A kept row higher than a page (fifteen lines, 216.76).
    "page-cell-keep-tall": (keep_table(110, ["Tr1c1"]), rows(3, {1: lines_of(15)})),
    # The limit: rows designed 160 and 160.5 high from 120 (one line each), and a kept cell of ten and of eleven
    # lines (145.84 and 160.024) from 150.
    "page-cell-keep-limit-h": (keep_table(100, ["Tr1c1"], row=160), rows(2)),
    "page-cell-keep-limit-over": (keep_table(100, ["Tr1c1"], row=160.5), rows(2)),
    "page-cell-keep-lines-ten": (keep_table(110, ["Tr1c1"]), rows(3, {1: lines_of(10)})),
    "page-cell-keep-lines-eleven": (keep_table(110, ["Tr1c1"]), rows(3, {1: lines_of(11)})),
    # Rows designed a little higher than a page (one line each), from 120.
    **{f"page-cell-keep-limit-{extra}": (keep_table(100, ["Tr1c1"], row=160 + float("0." + extra)), rows(2))
       for extra in ("01", "02", "025", "027", "028", "029", "03", "035", "036", "04", "05", "1", "25")},
    # A header row with KeepWithGroup After, with and without a kept cell.
    "page-cell-keep-header": (keep_header("After", ["Tr0c1"]), rows(2, {0: lines_of(10)})),
    "page-cell-keep-header-after": (keep_header("After", []), rows(2, {0: lines_of(10)})),
    "page-cell-keep-header-alone": (keep_header(None, ["Tr0c1"]), rows(2, {0: lines_of(10)})),
    # A group header row: the third group's first Text has three lines.
    "page-cell-keep-group": (keep_group(["Tr1c0"]), rows(6, {2: LINES3}, kinds=list("abcdef"))),
    "page-cell-keep-group-none": (keep_group([]), rows(6, {2: LINES3}, kinds=list("abcdef"))),
    # A kept textbox in a rectangle in a list block.
    "page-cell-keep-list": (keep_list(True), rows(3)),
    "page-cell-keep-list-none": (keep_list(False), rows(3)),
}


# ---------------------------------------------------------------------------------------------------------------------
# A cell that does not grow in a row that another cell makes higher (one page). Columns of 60: c0 without CanGrow
# holding six lines and a border, c1 growing to three lines (the row 46.552), c2 a rectangle with a fill holding a box
# Mark (at 5, 2; 40 x 10), c3 without CanGrow holding one line.

def grown_row(page_end=False):
    def build(scene):
        def mark(s):
            return s.text("Mark", 5, 2, 40, 10, value="m", record=False)
        top = 130 if page_end else 0
        table = tablix(scene, "T", 0, top, (60, 60, 60, 60),
                       [(20, [Cell("=Fields!Text.Value", border=layout.SOLID_BLACK), Cell("=Fields!Kind.Value"),
                              Cell(None, rectangle=mark), Cell("=Fields!Name.Value")])],
                       [details("T")])
        table = no_grow(no_grow(table, "Tr0c0"), "Tr0c3")
        return small(scene, [table, scene.text("U", 0, top + 30)], top + 60, data=True)
    return build


def keep_rectangle(height):
    """A rectangle with KeepTogether, `height` high, from 100 (as page-keep-limit-h of make-page-cases.py)."""
    def build(scene):
        items, body, options = paged.keep_limit(height)(scene)
        return small(scene, items, body, **options)
    return build


RECTANGLE_CASES = {f"page-keep-limit-rect-{extra}": keep_rectangle(160 + float("0." + extra))
                   for extra in ("02", "025", "028", "029", "03", "035", "036", "04")}


GROWN_ROWS = [{"Name": "r1", "Text": lines_of(6), "Kind": LINES3, "Colour": None},
              {"Name": "r2", "Text": lines_of(6), "Kind": "k", "Colour": None}]

GROWN_CASES = {
    "table-cell-grown": (grown_row(), GROWN_ROWS),
    "page-cell-grown": (grown_row(True), GROWN_ROWS),
}


# ---------------------------------------------------------------------------------------------------------------------
# The drawing order of many items: boxes 40 x 20 that overlap, each with a colour of its own (`order_colour`), so the
# order of the fills in shapes.txt is the drawing order. One A4 page.

def order_colour(index):
    """A colour per box index (red 0x10, green 0x40 and up, blue the low byte): never grey."""
    return f"#10{0x40 + (index >> 8):02X}{index & 0xFF:02X}"


def lcg(seed):
    while True:
        seed = (seed * 1103515245 + 12345) % 2 ** 31
        yield seed


def order_places(count, form):
    """(left, top, zindex) per box in definition order."""
    numbers = lcg(count * 7 + len(form))
    if form == "tie":
        return [(0, 0, None)] * count
    if form == "left":
        return [(index, 0, None) for index in range(count)]
    if form == "left-reverse":
        return [(count - 1 - index, 0, None) for index in range(count)]
    if form == "top":
        return [(0, index, None) for index in range(count)]
    if form == "top-reverse":
        return [(0, count - 1 - index, None) for index in range(count)]
    if form == "zindex-tie":
        return [(0, 0, 1)] * count
    if form == "zindex-reverse":
        return [(0, 0, count - index) for index in range(count)]
    if form == "mixed":
        return [(next(numbers) % 4 * 10, next(numbers) % 3 * 5, None) for _ in range(count)]
    if form == "mixed-zindex":
        return [(next(numbers) % 4 * 10, next(numbers) % 3 * 5, (None, 1, 2)[next(numbers) % 3]) for _ in range(count)]
    raise ValueError(form)


ORDER_FORMS = ("tie", "left", "left-reverse", "top", "top-reverse", "zindex-tie", "zindex-reverse", "mixed",
               "mixed-zindex")
ORDER_COUNTS = (16, 17, 40, 200)


def order_case(count, form):
    scene = Scene()
    items = [scene.text(f"B{index}", left, top, 40, 20, value=str(index), background=order_colour(index),
                        zindex=zindex, record=False)
             for index, (left, top, zindex) in enumerate(order_places(count, form))]
    return layout.report(items, 260, body_background="#E0E0A0")


# ---------------------------------------------------------------------------------------------------------------------
# The drift between table rows: a table of 280 detail rows on a tall page (follow.tall_report), U under it.

DRIFT_ROWS = 280


def drift_rows_table(columns, row, page, top=0, filler=None):
    """A table at `top` whose detail row is `row` high with the cells `columns` (values); U under it; pages `page`
    high (under 10000, see make-follow-up-cases.py)."""
    scene = Scene()
    cells = [Cell(value, background=colour) for value, colour in zip(columns, ("#60A0E0", "#E0A060", "#A060E0"))]
    table = tablix(scene, "T", 0, top, (100,) * len(columns), [(row, cells)], [layout.detail_member("T")],
                   background="#20A060")
    under = scene.text("U", 0, top + row + 2, 100, 18.184, value="u", background="#A020E0", record=False)
    items = ([filler] if filler else []) + [table, under]
    body = top + row + 2 + 18.184
    return follow.tall_report(items, 100 * len(columns) + 20, body, page, data=ROW_FIELDS)


def drift_data(texts, count=DRIFT_ROWS):
    return [{"Name": f"r{index + 1}", "Text": texts(index), "Kind": "k", "Colour": None} for index in range(count)]


def drift_cases(folder):
    two = lambda index: follow.lines_text(2)
    # Rows designed 20 holding one line (18.184): no cell grows.
    write(folder, "drift-table-fixed-rows", drift_rows_table(["=Fields!Name.Value"], 20, 5800),
          drift_data(two))
    # Two cells: one line (keeps the designed 18.184) and Text of two lines (grows).
    write(folder, "drift-table-one-grows", drift_rows_table(["=Fields!Name.Value", "=Fields!Text.Value"], 18.184, 9300),
          drift_data(two))
    # Rows of two and three lines in turn (240 rows).
    write(folder, "drift-table-mixed-rows", drift_rows_table(["=Fields!Text.Value"], 18.184, 9700),
          drift_data(lambda index: follow.lines_text(2 if index % 2 == 0 else 3), 240))
    # Rows designed 40 holding two lines (32.368): no cell grows, rows higher than their text (240 rows).
    write(folder, "drift-table-tall-fixed", drift_rows_table(["=Fields!Text.Value"], 40, 9800), drift_data(two, 240))
    # The table starts on page 2: pages of 5000 (body height 4960), the table at 4960 under a box at the top.
    scene = Scene()
    filler = scene.text("A", 0, 0, 100, 18.184, value="a", background="#E06020", record=False)
    write(folder, "drift-table-page-2",
          drift_rows_table(["=Fields!Text.Value"], 18.184, 5000, top=4960, filler=filler),
          drift_data(two, 150))


# ---------------------------------------------------------------------------------------------------------------------
# Page header and footer.

DESIGNS = {}


def missing_flags(xml):
    """`xml` with neither `PrintOnFirstPage` nor `PrintOnLastPage` on the header and the footer."""
    for tag in ("PrintOnFirstPage", "PrintOnLastPage"):
        for value in ("true", "false"):
            xml = xml.replace(f"<{tag}>{value}</{tag}>", "")
    return xml


def hf_missing(pages):
    def build(scene):
        header, footer = paged.hf()
        items = [scene.text(f"P{n + 1}", 0, n * 105, 100, 20) for n in range(pages)]
        rdlc = paged.report(scene, items, (pages - 1) * 105 + 40, header=header, footer=footer,
                            parameters=paged.TITLE_PARAMETER)
        return missing_flags(rdlc)
    return build


def hf_keep(scene):
    """A header of 30: Passes (from 10, 30 high) passes its bottom and Grows (three lines) grows past it, both with
    KeepTogether; a footer of 25: FootPasses (from 5, 30 high) with KeepTogether. Two pages."""
    def head(s):
        return (paged.keep(s, s.text("Passes", 90, 10, 60, 30), "Passes", "Textbox")
                + paged.keep(s, s.text("Grows", 0, 0, 80, 20, lines=3), "Grows", "Textbox"))

    def foot(s):
        return paged.keep(s, s.text("FootPasses", 10, 5, 100, 30), "FootPasses", "Textbox")
    header = paged.Section(30, items=head, background="#C0C0C0")
    footer = paged.Section(25, items=foot, background="#909090")
    return paged.report(scene, [scene.text("P1", 0, 0), scene.text("P2", 0, 105)], 145, header=header, footer=footer)


def hf_push(scene):
    """A header of 40: Grows (from 0, three lines: 46.552) pushes Under (designed 22 to 38) past the header's bottom;
    a footer of 40 the same with FootGrows and FootUnder. Two pages."""
    def head(s):
        return s.text("Grows", 0, 0, 80, 20, lines=3) + s.text("Under", 0, 22, 80, 16, value="under")

    def foot(s):
        return s.text("FootGrows", 0, 0, 80, 20, lines=3) + s.text("FootUnder", 0, 22, 80, 16, value="foot")
    header = paged.Section(40, items=head, background="#C0C0C0")
    footer = paged.Section(40, items=foot, background="#909090")
    return paged.report(scene, [scene.text("P1", 0, 0), scene.text("P2", 0, 80)], 100, header=header, footer=footer)


def hf_push_partial(scene):
    """A header of 40: Grows (from 0, two lines: 32.368) pushes Under (designed 22 to 38) to 34.368, so that it crosses
    the header's bottom. One page."""
    def head(s):
        return s.text("Grows", 0, 0, 80, 20, lines=2) + s.text("Under", 0, 22, 80, 16, value="under")
    header = paged.Section(40, items=head, background="#C0C0C0")
    return paged.report(scene, [scene.text("P1", 0, 0)], 40, header=header)


HF_CASES = {"page-hf-missing-1": hf_missing(1), "page-hf-missing-3": hf_missing(3), "page-hf-keep": hf_keep,
            "page-hf-push": hf_push,
            "page-hf-push-partial": hf_push_partial}


def hf_definitions():
    for name, build in HF_CASES.items():
        scene = Scene()
        rdlc = build(scene)
        DESIGNS[name] = scene.design.items
        yield name, rdlc


# ---------------------------------------------------------------------------------------------------------------------

def main():
    folder = sys.argv[1] if len(sys.argv) > 1 else os.path.join(HERE, "cases")
    os.makedirs(folder, exist_ok=True)
    for name, (build, data) in {**KEEP_CASES, **GROWN_CASES}.items():
        write(folder, name, build(Scene()), data)
    for name, build in RECTANGLE_CASES.items():
        write(folder, name, build(Scene()))
    for count in ORDER_COUNTS:
        for form in ORDER_FORMS:
            write(folder, f"order-many-{count}-{form}", order_case(count, form))
    drift_cases(folder)
    for name, rdlc in hf_definitions():
        write(folder, name, rdlc, parameters=paged.PARAMETERS if "Parameters!Title" in rdlc else None)


for _name, _rdlc in hf_definitions():
    pass

if __name__ == "__main__":
    main()
