"""Writes the follow-up cases of cases/: the drift of grown boxes (drift-*), where a line may end (breaks-*), and
smaller questions of text, layout, values and subreports (text-*, layout-*, value-*, sub-*) that the earlier cases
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
# The PDF writes every place with seven significant digits, measured from the page's bottom: under 10000 pt that is
# three decimals or more, so every page of these cases stays below it, and each chain ends near the page's bottom,
# where the last boxes are written with four or five decimals.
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


def drift_table(list_=False):
    """A table of one column whose detail row (one line, 18.184) holds Text of two lines, 300 rows; U under it. As a
    list: the row's cell holds a rectangle with that box at 0, 0 (block 20 high)."""
    scene = layout.Scene()
    if list_:
        def block(s):
            return s.text("B", 0, 0, 100, 18.184, value="=Fields!Text.Value", background="#60A0E0", record=False)
        cells = [(20, [layout.Cell(None, rectangle=block)])]
        row = 20
    else:
        cells = [(18.184, [layout.Cell("=Fields!Text.Value", background="#60A0E0")])]
        row = 18.184
    table = layout.tablix(scene, "T", 0, 0, (100,), cells, [layout.detail_member("T")], background="#20A060")
    under = scene.text("U", 0, row + GAP, 100, 18.184, value="u", background="#A020E0", record=False)
    body = row + GAP + 18.184
    page = int(DRIFT_ROWS * (row + PITCH[10]) + 2 * MARGIN + 100)
    return tall_report([table, under], 120, body, page, data=layout.ROW_FIELDS)


def drift_table_rows():
    return [{"Name": f"r{index + 1}", "Text": lines_text(2), "Kind": "k", "Colour": None} for index in range(DRIFT_ROWS)]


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
    """The measured width (kerned), a tab counted as a space, the no-break hyphen (not in Lato) as a hyphen."""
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
        # Lato has no no-break hyphen (U+2011): another font draws it, in a case of its own.
        write(folder, f"breaks-{form}-no-break-hyphen", break_case(["‑"], form))
    write(folder, "breaks-long-words", long_word_case())


def main():
    folder = sys.argv[1] if len(sys.argv) > 1 else os.path.join(HERE, "cases")
    os.makedirs(folder, exist_ok=True)
    drift_cases(folder)
    break_cases(folder)


if __name__ == "__main__":
    main()
