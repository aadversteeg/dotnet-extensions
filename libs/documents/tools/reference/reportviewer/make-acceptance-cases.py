"""Writes the acceptance cases of cases/: small generic cases of five situations that real reports show and the other
cases do not: a line that wraps at a space after a digit (`text-digit-space`), a body a hair wider than the printable
width (`page-body-hair-*`), a text that ends with a line break (`text-trailing-break*`), a subreport whose datasets
are all empty inside a container (`sub-empty-*`, and `layout-*-hidden-right*` for a hidden child), and a subreport in
a table cell that spans columns (`sub-span-*`); `text-space-further` and `text-digit-space-end-*` add further spaces and
a word that ends in a digit, `text-space-only-lines` a line of spaces only, and `text-break-*` the lines of a value that
holds a line break.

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


def digit_space_case(front=""):
    """`front`: a text in front of each value of `SPACE_VALUES` (a line break: the line comes after a break); with a
    front the case has no `Break` rows and is `text-break-digit-space`."""
    items, boxes = [], []
    row = 0
    for index, (first, separator, rest) in enumerate(SPACE_VALUES):
        for kind, extra in SPACE_EXTRAS.items():
            inner = REGULAR.width(first, 10, True) + extra
            for column, align in enumerate(ALIGNS):
                name = f"Box{index + 1}{kind.capitalize()}{align}"
                left, top = column * COLUMN, 10 + row * ROW
                value = front + first + separator + rest
                items.append(text_cases.textbox(name, left, top, float(pt(inner + 4)[:-2]), 36, value, align=align))
                boxes.append(dict(name=name, left=left, top=top, width=float(pt(inner + 4)[:-2]), value=value,
                                  first=first, separator=separator, rest=rest, align=align, kind=kind))
                if front:
                    boxes[-1]["front"] = front
            row += 1
    if front:
        DESIGNS["text-break-digit-space"] = boxes
        return text_cases.report(items, 3 * COLUMN, 20 + row * ROW)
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


# Further spaces at a wrap: two and three spaces after a digit and after a letter, in boxes whose spare room beyond the
# first line tells where a further space must lie to stay: each spare is the room for the spaces before it (one space
# width `s` per space) and a little less or more than none, half or all of the next space; left, right and centre
# aligned. The spares of two spaces: s - 0.2, s + 0.2, 1.5 s - 0.2, 1.5 s + 0.2, 2 s - 0.2; of three spaces: 0.05,
# s + 0.2, 2 s - 0.2, 2 s + 0.2, 2.5 s - 0.2, 2.5 s + 0.2, 3 s + 0.2.
FURTHER_VALUES = [("item 12", "  ", "boxes"), ("item boxes", "  ", "twelve"), ("item 12", "   ", "boxes"),
                  ("item boxes", "   ", "twelve")]
FURTHER_SPARES = {2: [(1, -0.2), (1, 0.2), (1.5, -0.2), (1.5, 0.2), (2, -0.2)],
                  3: [(0, 0.05), (1, 0.2), (2, -0.2), (2, 0.2), (2.5, -0.2), (2.5, 0.2), (3, 0.2)]}


def further_space_case():
    items, boxes = [], []
    row = 0
    space = REGULAR.width(" ", 10, True)
    for index, (first, separator, rest) in enumerate(FURTHER_VALUES):
        for step, (spaces, extra) in enumerate(FURTHER_SPARES[len(separator)]):
            inner = float(pt(REGULAR.width(first, 10, True) + spaces * space + extra)[:-2])
            for column, align in enumerate(ALIGNS):
                name = f"Further{index + 1}Step{step + 1}{align}"
                left, top = column * COLUMN, 10 + row * ROW
                value = first + separator + rest
                items.append(text_cases.textbox(name, left, top, inner + 4, 36, value, align=align))
                boxes.append(dict(name=name, left=left, top=top, width=inner + 4, value=value, first=first,
                                  separator=separator, rest=rest, align=align, kind="further"))
            row += 1
    DESIGNS["text-space-further"] = boxes
    return text_cases.report(items, 3 * COLUMN, 20 + row * ROW)


# One word, one space and a word of letters, left aligned, at 8 and 10 pt: the first word ends in a digit after letters
# and digits (`AB12CD3456`), in a letter (`AB12CD345E`), or is all digits (`1234567890`). Inner widths from 0.1 pt more
# than the first word and its space down to 0.1 pt less than the first word without its last glyph, by 0.1; one column
# per value.
END_VALUES = [("AB12CD3456", " ", "boxes"), ("AB12CD345E", " ", "boxes"), ("1234567890", " ", "boxes")]


def end_steps(size):
    span = REGULAR.width(" ", size, True) + REGULAR.width("6", size, True) + 0.2
    return [0.1 - n * 0.1 for n in range(int(span / 0.1 + 0.5) + 1)]


def digit_space_end(size):
    items, boxes = [], []
    pitch = 26 if size == 8 else 30
    space = REGULAR.width(" ", size, True)
    steps = end_steps(size)
    for index, (first, separator, rest) in enumerate(END_VALUES):
        measured = REGULAR.width(first, size, True)
        for row, step in enumerate(steps):
            inner = float(pt(measured + space + step)[:-2])
            name = f"End{index + 1}Step{row + 1}"
            left, top = index * 90, 10 + row * pitch
            items.append(text_cases.textbox(name, left, top, inner + 4, pitch - 4, first + separator + rest, size=size))
            boxes.append(dict(name=name, left=left, top=top, width=inner + 4, value=first + separator + rest,
                              first=first, separator=separator, rest=rest, align="Left", kind="end", size=size))
    DESIGNS[f"text-digit-space-end-{size}"] = boxes
    return text_cases.report(items, len(END_VALUES) * 90, 20 + len(steps) * pitch,
                             page_height=len(steps) * (40 if size == 8 else 50) + 100)


# The same shape in a page header or footer: a left-aligned textbox of three lines that wrap by soft wraps only, line 2
# ending in `AB12CD3456` (or `AB12CD345E`) before one space and `boxes`; inner widths from 0.1 pt more than that word
# and its space down to 0.1 pt less than the word without its last glyph, by 0.1. The boxes have room for three lines
# (and CanGrow); columns of 22 boxes; the body holds one box, at 50.
SECTION_VALUES = [("item twelve", "AB12CD3456", "boxes"), ("item twelve", "AB12CD345E", "boxes")]
SECTION_ROWS = 22
SECTION_AREAS = {}  # case -> the page height and the heights of its header and footer, for the grids of verify.py


def digit_space_section(tag, size, front=""):
    """`front`: a line break in front of each value (`text-break-digit-space-<section>-<size>`; room for four lines)."""
    items, boxes = [], []
    pitch = (40 if size == 8 else 50) + (12 if front else 0)
    case = f"text-{'break-' if front else ''}digit-space-{tag[4:].lower()}-{size}"
    space = REGULAR.width(" ", size, True)
    steps = end_steps(size)
    columns = 0
    for index, (head, word, rest) in enumerate(SECTION_VALUES):
        measured = REGULAR.width(word, size, True)
        for n, step in enumerate(steps):
            inner = float(pt(measured + space + step)[:-2])
            column = columns + n // SECTION_ROWS
            name = f"{tag[4:]}{index + 1}Step{n + 1}"
            left, top = column * 100, 5 + (n % SECTION_ROWS) * pitch
            value = f"{front}{head} {word} {rest}"
            items.append(text_cases.textbox(name, left, top, inner + 4, pitch - 2, value, size=size))
            boxes.append(dict(name=name, left=left, top=top, width=inner + 4, value=value, first=word, separator=" ",
                              rest=rest, align="Left", kind="section", size=size, head=head))
            if front:
                boxes[-1]["front"] = front
        columns += -(-len(steps) // SECTION_ROWS)
    DESIGNS[case] = boxes
    height = 10 + SECTION_ROWS * pitch
    width = columns * 100
    SECTION_AREAS[case] = dict(
        page_height=height + 20 + 2 * MARGIN + 20, header=height if tag == "PageHeader" else 0,
        footer=height if tag == "PageFooter" else 0)
    section = (f"    <{tag}><Height>{pt(height)}</Height><PrintOnFirstPage>true</PrintOnFirstPage>"
               f"<PrintOnLastPage>true</PrintOnLastPage><ReportItems>{''.join(items)}</ReportItems></{tag}>\n")
    body = text_cases.textbox("Body1", 50, 0, 40, 20, "body")  # apart from the columns of the section
    return (text_cases.HEADER + "  <Body>\n    <ReportItems>\n" + body + "    </ReportItems>\n"
            + "    <Height>20pt</Height>\n  </Body>\n" + f"  <Width>{pt(width)}</Width>\n  <Page>\n" + section
            + f"    <PageHeight>{pt(height + 20 + 2 * MARGIN + 20)}</PageHeight>\n"
            + f"    <PageWidth>{pt(width + 2 * MARGIN)}</PageWidth>\n"
            + "".join(f"    <{side}Margin>{pt(MARGIN)}</{side}Margin>\n" for side in ("Left", "Right", "Top", "Bottom"))
            + "  </Page>\n</Report>\n")


# ---------------------------------------------------------------------------------------------------------------------
# Lines of a value that holds a line break. The values of `text-digit-space-end-*` with a line break in front
# (`\n`: the value starts with the break), with a first line and then the break (`item\n`), and with a
# break and a last line after them (`\nlast`: the line is the value's first); the same inner widths, left aligned;
# one column per value. Each box has room for three lines (and CanGrow).
BREAK_FRONTS = [("\n", ""), ("item\n", ""), ("", "\nlast")]


def break_digit_end(size):
    items, boxes = [], []
    pitch = 48 if size == 8 else 56
    space = REGULAR.width(" ", size, True)
    steps = end_steps(size)
    column = 0
    for front, back in BREAK_FRONTS:
        for first, separator, rest in END_VALUES:
            measured = REGULAR.width(first, size, True)
            for row, step in enumerate(steps):
                inner = float(pt(measured + space + step)[:-2])
                name = f"After{column + 1}Step{row + 1}"
                left, top = column * 90, 10 + row * pitch
                value = front + first + separator + rest + back
                items.append(text_cases.textbox(name, left, top, inner + 4, pitch - 4, value, size=size))
                boxes.append(dict(name=name, left=left, top=top, width=inner + 4, value=value, first=first,
                                  separator=separator, rest=rest, align="Left", kind="after-break", size=size,
                                  front=front, back=back))
            column += 1
    DESIGNS[f"text-break-digit-space-end-{size}"] = boxes
    return text_cases.report(items, column * 90, 20 + len(steps) * pitch, page_height=len(steps) * pitch + 100)


# The fit of a first line before a space, at 10 pt, finer: inner widths from 0.4 pt below the line's measured width to
# 0.3 above it, in steps of 0.02, left aligned; each value without a break and after one (`\n` in front). Each box has
# room for four lines.
FIT_VALUES = [("AB12CD3456", " ", "boxes"), ("AB12CD345E", " ", "boxes"), ("1234567890", " ", "boxes"),
              ("item 12", " ", "boxes"), ("on 15/03/2026", " ", "shipped"), ("total 1250.50", " ", "kg"),
              ("12 34", " ", "56"), ("item abcd", " ", "boxes")]
FIT_STEPS = [n * 0.02 - 0.4 for n in range(36)]


def break_fit():
    items, boxes = [], []
    column = 0
    for front in ("", "\n"):
        for first, separator, rest in FIT_VALUES:
            measured = REGULAR.width(first, 10, True)
            for row, step in enumerate(FIT_STEPS):
                inner = float(pt(measured + step)[:-2])
                name = f"Fit{column + 1}Step{row + 1}"
                left, top = column * 110, 10 + row * 66
                value = front + first + separator + rest
                items.append(text_cases.textbox(name, left, top, inner + 4, 62, value))
                boxes.append(dict(name=name, left=left, top=top, width=inner + 4, value=value, first=first,
                                  separator=separator, rest=rest, align="Left", kind="fit", size=10, front=front))
            column += 1
    DESIGNS["text-break-fit-10"] = boxes
    return text_cases.report(items, column * 110, 20 + len(FIT_STEPS) * 66, page_height=len(FIT_STEPS) * 66 + 200)


# What the print writes for a line after a line break: texts on one line each (inner 300, Lato 10 pt), left, right and
# centre aligned, without a break, after a break, after a first line and a break, after two breaks, and before a break.
PIECE_TEXTS = ["item twelve AB12CD3456 boxes", "item twelve abcdef boxes", "item 12.5, (34) 56% x-7 AV", "1234567890",
               "12 34 56", "AV To 12AV"]
PIECE_FRONTS = [("", ""), ("\n", ""), ("head\n", ""), ("\n\n", ""), ("one\ntwo\n", ""), ("", "\nlast")]


def break_pieces_case():
    items, boxes = [], []
    row = 0
    for index, text in enumerate(PIECE_TEXTS):
        for kind, (front, back) in enumerate(PIECE_FRONTS):
            for column, align in enumerate(ALIGNS):
                name = f"Piece{index + 1}Front{kind + 1}{align}"
                left, top = column * 320, 10 + row * 50
                value = front + text + back
                items.append(text_cases.textbox(name, left, top, 304, 46, value, align=align))
                boxes.append(dict(name=name, left=left, top=top, width=304, value=value, text=text, front=front,
                                  back=back, align=align, kind="pieces", size=10))
            row += 1
    DESIGNS["text-break-pieces"] = boxes
    return text_cases.report(items, 3 * 320, 20 + row * 50, page_height=row * 50 + 100)


# Which characters next to digits belong to a number: texts on one line each (inner 300, Lato 10 pt, left aligned),
# without a break and after one: a comma between digits, a full stop then a comma, a minus and a plus sign before a
# number, a colon and a hyphen between digits, currency signs before and after, a number sign, digits in brackets, and
# a space and a non-breaking space between digit groups.
NUMBER_TEXTS = ["1,250 and 1,250.50", "1.250,50", "-12 +12 x -12", "12:30", "2026-03-15", "$12 12$", "\u20ac12 12\u20ac",
                "#12", "(12)", "1 250", "1\u00a0250"]


def break_number_pieces_case():
    items, boxes = [], []
    for index, text in enumerate(NUMBER_TEXTS):
        for column, front in enumerate(("", "\n")):
            name = f"Number{index + 1}Front{column + 1}"
            left, top = column * 320, 10 + index * 50
            value = front + text
            items.append(text_cases.textbox(name, left, top, 304, 46, value, align="Left"))
            boxes.append(dict(name=name, left=left, top=top, width=304, value=value, text=text, front=front, back="",
                              align="Left", kind="pieces", size=10))
    DESIGNS["text-break-number-pieces"] = boxes
    return text_cases.report(items, 2 * 320, 20 + len(NUMBER_TEXTS) * 50, page_height=len(NUMBER_TEXTS) * 50 + 100)


# Three spaces after a number and after a letter in a value that holds a line break (a line feed in front), Lato 10 pt,
# left aligned, in boxes whose spare room beyond the first line (its width without the break) is the spares of
# `text-space-further` for three spaces and 1.5 space widths: none, between one and two space widths, and between two
# and three. Room for three lines.
BREAK_FURTHER_VALUES = [("item 12", "   ", "boxes"), ("item boxes", "   ", "twelve")]
BREAK_FURTHER_SPARES = [(0, 0.05), (1, 0.2), (1.5, 0), (2, -0.2), (2, 0.2), (2.5, 0), (3, 0.2)]


def break_further_case():
    items, boxes = [], []
    space = REGULAR.width(" ", 10, True)
    for column, (first, separator, rest) in enumerate(BREAK_FURTHER_VALUES):
        for row, (spaces, extra) in enumerate(BREAK_FURTHER_SPARES):
            inner = float(pt(REGULAR.width(first, 10, True) + spaces * space + extra)[:-2])
            name = f"Further{column + 1}Step{row + 1}"
            left, top = column * 110, 10 + row * 56
            value = "\n" + first + separator + rest
            items.append(text_cases.textbox(name, left, top, inner + 4, 52, value, align="Left"))
            boxes.append(dict(name=name, left=left, top=top, width=inner + 4, value=value, first=first,
                              separator=separator, rest=rest, align="Left", kind="further", size=10, front="\n"))
    DESIGNS["text-break-space-further"] = boxes
    return text_cases.report(items, 2 * 110, 20 + len(BREAK_FURTHER_SPARES) * 56,
                             page_height=len(BREAK_FURTHER_SPARES) * 56 + 200)


# A line of spaces only: `a`, 40, 200 or 1000 spaces and `b`, Lato 10 pt, left aligned, in growing boxes 100 wide
# (designed 20 high), without a break and after a line feed in front; one column per box.
SPACE_RUNS = [40, 200, 1000]


def space_only_case():
    items, boxes = [], []
    column = 0
    for front in ("", "\n"):
        for count in SPACE_RUNS:
            name = f"Spaces{column + 1}"
            left = column * 110
            value = front + "a" + " " * count + "b"
            items.append(text_cases.textbox(name, left, 10, 100, 20, value, align="Left"))
            boxes.append(dict(name=name, left=left, top=10, width=100, value=value, count=count, front=front,
                              align="Left", kind="spaces", size=10))
            column += 1
    DESIGNS["text-space-only-lines"] = boxes
    return text_cases.report(items, column * 110, 40, page_height=1400)


# Where it holds: `item twelve AB12CD3456 boxes` after a line break at 10 pt in boxes whose inner width is the first two
# lines' width plus one space less 0.3 (`Next`: the space does not fit) or plus 0.1 (`End`: it fits): the break as a
# line feed in a constant, as vbCrLf in an expression, as a line feed in a data value (a box and a table's detail
# rows), and without a break. Body; the page header and footer have `text-break-digit-space-header-*` / `-footer-*`.
PLACE_LINE = "item twelve AB12CD3456"
PLACE_REST = "boxes"
PLACE_ROWS = ["\n" + PLACE_LINE + " " + PLACE_REST, "head\n" + PLACE_LINE + " " + PLACE_REST,
              PLACE_LINE + " " + PLACE_REST]


def place_widths():
    line = REGULAR.width(PLACE_LINE, 10, True) + REGULAR.width(" ", 10, True)
    return {"Next": float(pt(line - 0.3 + 4)[:-2]), "End": float(pt(line + 0.1 + 4)[:-2])}


def break_places(s):
    widths = place_widths()
    sources = [("Constant", "\n" + PLACE_LINE + " " + PLACE_REST),
               ("Expression", f'=vbCrLf & "{PLACE_LINE} {PLACE_REST}"'),
               ("Data", '=First(Fields!Text.Value, "Rows")'),
               ("Plain", PLACE_LINE + " " + PLACE_REST)]
    items = []
    for row, (source, value) in enumerate(sources):
        for column, (kind, width) in enumerate(widths.items()):
            items.append(s.text(f"{source}{kind}", column * 160, row * 60, width, 50, value=value, background=False))
    columns = tuple(widths.values())
    items.append(tablix(s, "T", 0, 260, columns,
                        [(20, [Cell("=Fields!Text.Value", background=False),
                               Cell("=Fields!Text.Value", background=False)])],
                        [layout.detail_member("T")], background=False))
    return items, 500


def places_data():
    rows = layout.rows(len(PLACE_ROWS), text=dict(enumerate(PLACE_ROWS)))
    return {"Rows": {"fields": ROW_FIELDS, "rows": rows}}


# ---------------------------------------------------------------------------------------------------------------------
# A body a hair wider than the printable width. The small page (300 x 200, margins 20: 260 x 160 printable), a body
# 100 high with a fill and a box at its left. `pt`: the body's Width is 260 plus the excess; `item`: the body is 260
# wide and a box's right edge passes it by the excess; `table`: the body is 260 wide, a table's `Width` 200 and its
# columns 130 and 130 plus the excess. `cm`: a page of 21 x 10 cm with margins of 1.5 cm (18 cm printable) and a body
# whose Width is written in centimetres with five decimals.

HAIR_PT = ["0", "0.0005", "0.001", "0.002", "0.005", "0.01", "0.02", "0.028", "0.0283", "0.0284", "0.0285", "0.029", "0.05", "0.1", "0.5",
           "0.02834", "0.02835", "0.02836", "0.02838"]
HAIR_ITEM = ["0.001", "0.01", "0.028", "0.029", "0.05", "0.5", "0.0283", "0.0284", "0.0285"]
HAIR_CM = ["18.00000", "18.00004", "18.00010", "18.00050", "18.00098", "18.00100", "18.00102", "18.00110",
           "18.00200", "18.01000",
           "18.000995", "18.001001", "18.001005", "18.001006", "18.001009"]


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


SIZES = {}  # case -> the written sizes whose sum is how far the body's content reaches across


def hair_cases():
    result = {}
    for excess in HAIR_PT:
        width = f"{260 + float(excess):.5f}".rstrip("0").rstrip(".") + "pt"
        result[f"page-body-hair-{excess}"] = (hair_report(width, [hair_box("Left", "0pt", "100pt")]), {}, width)
        SIZES[f"page-body-hair-{excess}"] = [width]
    for excess in HAIR_ITEM:
        width = f"{100 + float(excess):.5f}".rstrip("0").rstrip(".") + "pt"
        result[f"page-body-hair-item-{excess}"] = (
            hair_report("260pt", [hair_box("Left", "0pt", "100pt"), hair_box("Right", "160pt", width)]), {},
            f"item right 160pt + {width}")
        SIZES[f"page-body-hair-item-{excess}"] = ["160pt", width]
        scene = layout.Scene()
        table = tablix(scene, "T", 0, 40, (130, 130 + float(excess)), [(20, [Cell("a"), Cell("b")])],
                       [layout.member()], width=200)
        result[f"page-body-hair-table-{excess}"] = (
            hair_report("260pt", [hair_box("Left", "0pt", "100pt"), table], data=True),
            {"Rows": {"fields": ROW_FIELDS, "rows": layout.rows(1)}}, f"columns 130pt + {130 + float(excess)}pt")
        SIZES[f"page-body-hair-table-{excess}"] = ["130pt", pt(130 + float(excess))]
    for width in HAIR_CM:
        result[f"page-body-hair-cm-{width}"] = (
            hair_report(f"{width}cm", [hair_box("Left", "0cm", "3cm")], page=("21cm", "10cm"), margin="1.5cm"), {},
            f"{width}cm")
        SIZES[f"page-body-hair-cm-{width}"] = [f"{width}cm"]
    for name, (_, _, width) in result.items():
        # How far the body's content passes the printable width, in points (a centimetre is 72 / 2.54 points).
        tail = name.rsplit("-", 1)[1]
        excess = (float(tail) - 18) * 72 / 2.54 if "-cm-" in name else float(tail)
        DESIGNS[name] = dict(width=width, excess=excess, margin=1.5 * 72 / 2.54 if "-cm-" in name else MARGIN,
                             sizes=SIZES[name], page=("21cm", "1.5cm") if "-cm-" in name else ("300pt", "20pt"))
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
# A subreport in a table cell that spans columns. Columns 60, 80, 80, 60, 60 (or as given); a header row and a footer
# row of five cells; the detail row: the Name, the subreport spanning `span` columns, and a cell for each column after
# it. X right of the table, B under it. The subreport's body is `width` wide (a table over `Lines` with two equal
# columns).

def span_inner(width):
    def items(s):
        return [subs.lines_table(s, "T", 0, 0, hidden="=(CountRows() = 0)", columns=(width / 2, width / 2))]
    return subs.Inner(items, 20, width, data_sets={"Lines": (subs.LINE_FIELDS, subs.KEY_FILTER)},
                      parameters=subs.KEY_PARAMETER, header=None, footer=None)


def span_case(span, width, columns=(60, 80, 80, 60, 60)):
    def build(c):
        s = c.scene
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
        return [subs.in_cell(xml, "Tr1c1", sub), s.text("X", sum(columns) + 20, 10, 60), s.text("B", 0, 100)], 160, {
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

# The right edge of a container whose children change width. Rectangles R with N at 5, 5, the subreport S at 120, 30
# (150 x 30, Key r1, no rows: it takes no room), P at 5, 70, and: `-right`: Q (50 wide) at 280, 30, right of S and
# beside it, R 360 wide; `-right-two`: Q and Z (20 wide) at 340, 70, right of Q, R 380 wide; `-under`: W at 200, 70, 100
# wide, under S and reaching past it, R 300 wide. X right of R, B under it. `layout-rect-hidden-right`: no subreport; R
# 300 wide with N, M at 120, 40 (100 wide) and H at 160, 5 (110 wide), hidden by an expression, the rightmost child;
# `-item`: R 360 wide with Q (50 wide) at 280, 5, right of H. `sub-empty-list-right`: a list block 360 wide with N, S, Q
# at 280, 30, M at 120, 70 and P; X right of the list. Each but `-item` also with the main report's
# `ConsumeContainerWhitespace` false (`-consume-false`).

def right_rect(kind):
    def build(c):
        s = c.scene
        width = {"right": 360, "right-two": 380, "under": 300}[kind]

        def children(at):
            xml = (s.text("N", 5, 5, 100, 20, offset=at)
                   + subs.subreport(c, "S", "Detail", 120, 30, 150, 30, detail_inner(), parameters=[("Key", "r1")],
                                    offset=at)
                   + s.text("P", 5, 70, 100, 20, offset=at))
            if kind in ("right", "right-two"):
                xml += s.text("Q", 280, 30, 50, 20, offset=at)
            if kind == "right-two":
                xml += s.text("Z", 340, 70, 20, 20, offset=at)
            if kind == "under":
                xml += s.text("W", 200, 70, 100, 20, offset=at)
            return xml
        return [s.rectangle("R", 0, 10, width, 90, children), s.text("X", width + 20, 10, 60),
                s.text("B", 0, 110)], 160, {}
    return build


def hidden_right_rect(item):
    def build(c):
        s = c.scene
        width = 360 if item else 300

        def children(at):
            xml = (s.text("N", 5, 5, 100, 20, offset=at) + s.text("M", 120, 40, 100, 20, offset=at)
                   + s.text("H", 160, 5, 110, 20, hidden=layout.HIDE, offset=at))
            return xml + (s.text("Q", 280, 5, 50, 20, offset=at) if item else "")
        return [s.rectangle("R", 0, 10, width, 90, children), s.text("X", width + 20, 10, 60),
                s.text("B", 0, 110)], 160, {}
    return build


def empty_list_right(c):
    s = c.scene

    def block(scene):
        scene.design.parents.append("Lr0c0")
        xml = (scene.text("N", 5, 5, 100, 20, value="=Fields!Name.Value")
               + subs.subreport(c, "S", "Detail", 120, 30, 150, 30, detail_inner(),
                                parameters=[("Key", "=Fields!Name.Value")])
               + scene.text("Q", 280, 30, 50, 20, value="q")
               + scene.text("M", 120, 70, 100, 20, value="m") + scene.text("P", 5, 70, 100, 20, value="p"))
        scene.design.parents.pop()
        return xml
    xml = tablix(s, "L", 0, 10, (360,), [(90, [Cell(None, rectangle=block)])], [layout.detail_member("L")])
    return [xml, s.text("X", 380, 10, 60), s.text("U", 0, 110)], 160, {"data": {"Rows": (ROW_FIELDS, None)}}


# A textbox hidden by an expression with an item right of it, directly in the body and in a list block (three rows).
def hidden_right_body(c):
    s = c.scene
    return [s.text("N", 5, 15, 100, 20), s.text("H", 160, 15, 110, 20, hidden=layout.HIDE), s.text("Q", 280, 15, 50, 20),
            s.text("X", 350, 15, 60), s.text("M", 120, 50, 100, 20), s.text("B", 0, 110)], 160, {}


def hidden_right_list(c):
    s = c.scene

    def block(scene):
        scene.design.parents.append("Lr0c0")
        xml = (scene.text("N", 5, 5, 100, 20, value="=Fields!Name.Value")
               + scene.text("H", 160, 5, 110, 20, value="h", hidden=layout.HIDE)
               + scene.text("Q", 280, 5, 50, 20, value="q") + scene.text("M", 120, 40, 100, 20, value="m"))
        scene.design.parents.pop()
        return xml
    xml = tablix(s, "L", 0, 10, (360,), [(70, [Cell(None, rectangle=block)])], [layout.detail_member("L")])
    return [xml, s.text("X", 380, 10, 60), s.text("U", 0, 110)], 160, {"data": {"Rows": (ROW_FIELDS, None)}}


RIGHT_EDGE_DEFINITIONS = {}
for _kind in ("right", "right-two", "under"):
    RIGHT_EDGE_DEFINITIONS[f"sub-empty-rect-{_kind}"] = (right_rect(_kind), True)
    RIGHT_EDGE_DEFINITIONS[f"sub-empty-rect-{_kind}-consume-false"] = (right_rect(_kind), False)
RIGHT_EDGE_DEFINITIONS.update({
    "layout-rect-hidden-right": (hidden_right_rect(False), True),
    "layout-rect-hidden-right-consume-false": (hidden_right_rect(False), False),
    "layout-rect-hidden-right-item": (hidden_right_rect(True), True),
    "layout-body-hidden-right-item": (hidden_right_body, True),
    "layout-list-hidden-right-item": (hidden_right_list, True),
    "sub-empty-list-right": (empty_list_right, True), "sub-empty-list-right-consume-false": (empty_list_right, False),
})
# Spans whose last column is the widest of them, and neither the widest nor the narrowest.
SPAN_DEFINITIONS = {
    "sub-span-2-last-widest": (span_case(2, 200, (60, 60, 100, 60, 60)), True),
    "sub-span-3-last-widest": (span_case(3, 280, (60, 60, 80, 100, 60)), True),
    "sub-span-3-last-middle": (span_case(3, 280, (60, 60, 100, 80, 60)), True),
}
ROWS_3 = {"Rows": {"fields": ROW_FIELDS, "rows": layout.rows(3)}}
LINES_ALL = {"Lines": {"fields": subs.LINE_FIELDS, "rows": subs.lines({"r1": ["one"], "r2": ["two"], "r3": ["three"]})}}
LINES_NONE = {"Lines": {"fields": subs.LINE_FIELDS, "rows": []}}


def sub_cases():
    for name, (build, consume) in {**SUB_DEFINITIONS, **RIGHT_EDGE_DEFINITIONS, **SPAN_DEFINITIONS}.items():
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
    files += [("text-space-further.rdlc", further_space_case()),
              ("text-space-further.json", case_json("text-space-further", {}))]
    for size in (8, 10):
        name = f"text-digit-space-end-{size}"
        files += [(name + ".rdlc", digit_space_end(size)), (name + ".json", case_json(name, {}))]
    for tag in ("PageFooter", "PageHeader"):
        for size in (8, 10):
            name = f"text-digit-space-{tag[4:].lower()}-{size}"
            files += [(name + ".rdlc", digit_space_section(tag, size)), (name + ".json", case_json(name, {}))]
    for size in (8, 10):
        name = f"text-break-digit-space-end-{size}"
        files += [(name + ".rdlc", break_digit_end(size)), (name + ".json", case_json(name, {}))]
    files += [("text-break-digit-space.rdlc", digit_space_case("\n")),
              ("text-break-digit-space.json", case_json("text-break-digit-space", {})),
              ("text-break-pieces.rdlc", break_pieces_case()),
              ("text-break-pieces.json", case_json("text-break-pieces", {})),
              ("text-break-fit-10.rdlc", break_fit()), ("text-break-fit-10.json", case_json("text-break-fit-10", {})),
              ("text-break-number-pieces.rdlc", break_number_pieces_case()),
              ("text-break-number-pieces.json", case_json("text-break-number-pieces", {})),
              ("text-break-space-further.rdlc", break_further_case()),
              ("text-break-space-further.json", case_json("text-break-space-further", {})),
              ("text-space-only-lines.rdlc", space_only_case()),
              ("text-space-only-lines.json", case_json("text-space-only-lines", {}))]
    for tag in ("PageFooter", "PageHeader"):
        name = f"text-break-digit-space-{tag[4:].lower()}-8"
        files += [(name + ".rdlc", digit_space_section(tag, 8, "\n")), (name + ".json", case_json(name, {}))]
    scene = layout.Scene()
    items, height = break_places(scene)
    DESIGNS["text-break-digit-space-places"] = scene.design.items
    files += [("text-break-digit-space-places.rdlc", layout.report(items, height, design=scene.design, data=True)),
              ("text-break-digit-space-places.json", case_json("text-break-digit-space-places", places_data()))]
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
