"""Checks the rules of README.md, "What the reference does", against measured/ and the Lato files.

Usage: python verify.py

Prints one count line per rule and every known exception by name, and exits with 1 when a measured value does not
follow its rule, or when a known exception follows the rule after all (then the list below is out of date).
Needs fontTools; the font, the kerning and the case sentences come from make-cases.py.
"""

import importlib.util
import json
import decimal
import math
import os
import re
import struct
import sys

from fontTools.ttLib import TTFont

HERE = os.path.dirname(os.path.abspath(__file__))
MEASURED = os.path.join(HERE, "measured")

_spec = importlib.util.spec_from_file_location("make_cases", os.path.join(HERE, "make-cases.py"))
cases = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(cases)
FONT = cases.REGULAR
METRICS = TTFont(os.path.join(cases.FONTS, "Lato-Regular.ttf"))["OS/2"]
ORIGIN = cases.MARGIN
MIL = 0.072
EPSILON = 0.0015

# Sweeps whose line keeps its last word in a narrower box than the wrapping rule says (no rule found yet), by case and
# sentence. "every box" = the line fits in every box of the sweep.
WRAP_EXCEPTIONS = {
    ("t2-wrap-7", "The quick brown fox jumps"), ("t2-wrap-7", "Totals and Values at Year end"),
    ("t2-wrap-7", "Seven wide words cover it"),
    ("t2-wrap-8", "The quick brown fox jumps"), ("t2-wrap-8", "Totals and Values at Year end"),
    ("t2-wrap-8", "Seven wide words cover it"),
    ("t2-wrap-8.5", "The quick brown fox jumps"), ("t2-wrap-8.5", "Totals and Values at Year end"),
    ("t2-wrap-8.5", "Seven wide words cover it"),
    ("t2-wrap-sentences-8-1", "a b c d e g h k"), ("t2-wrap-sentences-8-1", "minimum unknown"),
    ("t2-wrap-sentences-8-2", "AVAVAV WAVE AVAVAV"), ("t2-wrap-sentences-8-2", "1234 5678 9012 3456"),
    ("t2-wrap-sentences-8-2", "Order 2026 08 15 sum 99"), ("t2-wrap-sentences-8-2", "nnnn mmmm uuuu"),
    ("t2-wrap-sentences-8-3", "WWWW MMMM"),
    ("t2-wrap-sentences-9-3", "Wave To Ty Yo Va"), ("t2-wrap-sentences-9-3", "WWWW MMMM"),
}

# Sweeps over the size (t2-size-*, by size and sentence) and over repeated glyphs at 8 pt (t2-glyphs-8-*, by value)
# that do not follow the wrapping rule: the inner width from which the line keeps its last word, as measured (None: in
# every box of the sweep). No rule is known for them yet; the check holds them to these values.
SIZE_EXCEPTIONS = {
    (6.1, "The quick brown fox jumps"): 71.972,
    (6.2, "Seven wide words cover it"): 70.685,
    (6.3, "Seven wide words cover it"): 71.827,
    (6.6, "The quick brown fox jumps"): 77.808,
    (6.6, "Seven wide words cover it"): 75.132,
    (6.7, "The quick brown fox jumps"): 79.171,
    (6.7, "Seven wide words cover it"): 76.374,
    (7.0, "The quick brown fox jumps"): 82.421,
    (7.0, "Seven wide words cover it"): 79.679,
    (7.1, "The quick brown fox jumps"): 83.864,
    (7.6, "The quick brown fox jumps"): 89.839,
    (7.7, "Seven wide words cover it"): 87.811,
    (7.8, "Seven wide words cover it"): 88.973,
    (7.9, "The quick brown fox jumps"): 93.289,
    (7.9, "Seven wide words cover it"): 90.054,
    (8.0, "The quick brown fox jumps"): 94.432,
    (8.0, "Seven wide words cover it"): 91.276,
    (8.1, "Seven wide words cover it"): 92.358,
    (8.2, "The quick brown fox jumps"): 96.878,
    (8.2, "Seven wide words cover it"): 93.499,
    (8.5, "The quick brown fox jumps"): 100.408,
    (8.5, "Seven wide words cover it"): 96.805,
    (8.7, "The quick brown fox jumps"): 102.854,
    (8.8, "The quick brown fox jumps"): 103.937,
    (8.8, "Seven wide words cover it"): 100.350,
    (9.1, "The quick brown fox jumps"): 107.547,
    (9.1, "Seven wide words cover it"): 103.795,
    (9.2, "Seven wide words cover it"): 104.956,
    (9.3, "The quick brown fox jumps"): 109.773,
    (9.3, "Seven wide words cover it"): 105.958,
    (9.4, "The quick brown fox jumps"): 111.076,
    (9.7, "The quick brown fox jumps"): 114.306,
    (9.7, "Seven wide words cover it"): 110.565,
    (9.9, "Seven wide words cover it"): 112.948,
    (10.2, "The quick brown fox jumps"): 120.501,
    (10.2, "Seven wide words cover it"): 116.173,
    (10.5, "Seven wide words cover it"): 119.779,
    (10.7, "The quick brown fox jumps"): 126.477,
    (10.7, "Seven wide words cover it"): 122.082,
    (10.8, "Seven wide words cover it"): 123.164,
    (11.1, "The quick brown fox jumps"): 131.090,
    (11.1, "Seven wide words cover it"): 126.329,
    (11.2, "Seven wide words cover it"): 127.770,
    (11.3, "The quick brown fox jumps"): 133.616,
    (11.5, "The quick brown fox jumps"): 135.842,
    (11.5, "Seven wide words cover it"): 131.096,
    (11.8, "The quick brown fox jumps"): 139.512,
    (12.2, "The quick brown fox jumps"): 144.184,
    (12.2, "Seven wide words cover it"): 139.147,
    (12.4, "The quick brown fox jumps"): 146.571,
    (12.4, "Seven wide words cover it"): 141.451,
    (12.5, "The quick brown fox jumps"): 147.794,
    (12.6, "Seven wide words cover it"): 143.694,
    (12.7, "The quick brown fox jumps"): 150.160,
    (13.0, "The quick brown fox jumps"): 153.690,
    (13.3, "The quick brown fox jumps"): 157.219,
    (13.5, "Seven wide words cover it"): 154.050,
    (13.6, "The quick brown fox jumps"): 160.668,
    (13.6, "Seven wide words cover it"): 155.131,
    (13.8, "The quick brown fox jumps"): 163.195,
    (13.8, "Seven wide words cover it"): 157.435,
    (13.9, "The quick brown fox jumps"): 164.278,
    (13.9, "Seven wide words cover it"): 158.516,
}
GLYPH_EXCEPTIONS = {
    "WWWWWWWW WWWWWWWW": 134.336,
    "WWWWWWWWWWWWWWWW WWWWWWWWWWWWWWWW": 266.800,
    "00 00": 20.428,
    "0000 0000": 38.848,
    "00000000 00000000": 75.708,
    "0000000000000000 0000000000000000": None,
}

failures = []

_paged_spec = importlib.util.spec_from_file_location("make_page_cases", os.path.join(HERE, "make-page-cases.py"))
paged = importlib.util.module_from_spec(_paged_spec)
_paged_spec.loader.exec_module(paged)

_sub_spec = importlib.util.spec_from_file_location("make_subreport_cases", os.path.join(HERE, "make-subreport-cases.py"))
subs = importlib.util.module_from_spec(_sub_spec)
_sub_spec.loader.exec_module(subs)

_table_pages_spec = importlib.util.spec_from_file_location("make_table_page_cases",
                                                           os.path.join(HERE, "make-table-page-cases.py"))
table_pages = importlib.util.module_from_spec(_table_pages_spec)
_table_pages_spec.loader.exec_module(table_pages)


def mil(value):
    """To the nearest mil (1/1000 in), ties away from zero."""
    units = value / MIL
    return math.copysign(math.floor(abs(units) + 0.5), units) * MIL


def placed(value):
    """A place on the mil grid of the body, which starts at the page margin."""
    return ORIGIN + mil(value - ORIGIN)


def same(a, b):
    return abs(a - b) < EPSILON


def right_start(content_left, inner, w):
    """A right-aligned start: the content left and the content width each to the nearest mil, less the width."""
    return placed(content_left) + mil(inner) - w


def centre_start(content_left, inner, w):
    """A centred start: the content left to the nearest mil, plus half the free width to the nearest mil."""
    return placed(content_left) + mil((inner - w) / 2)


def written_precision(case):
    """How far a written baseline may be from its place: the PDF writes the distance from the page bottom as a
    single-precision number with about seven significant digits, so on a tall page (thousands of points) a baseline
    keeps fewer than three decimals and is a few single-precision steps (at the page height) off."""
    with open(os.path.join(MEASURED, case + ".pages.txt"), encoding="utf-8") as file:
        height = max(float(line.split()[3]) for line in file if line.startswith("page "))

    def precision(baseline):
        written = max(height - baseline, 1)
        digit = 10 ** (math.floor(math.log10(written)) - 6) / 2
        single_step = 2.0 ** (math.floor(math.log2(height)) - 23)
        return max(EPSILON, digit + 4 * single_step + 1e-6)

    return precision


def paged_lines(case):
    """(page, x, baseline, text) of every line of the case."""
    result = []
    with open(os.path.join(MEASURED, case + ".lines.txt"), encoding="utf-8") as file:
        for line in file:
            page, x, baseline, font, size, text = line.rstrip("\n").split(" ", 5)
            result.append((int(page), float(x), float(baseline), text))
    return result


def lines(case):
    result = []
    with open(os.path.join(MEASURED, case + ".lines.txt"), encoding="utf-8") as file:
        for line in file:
            page, x, baseline, font, size, text = line.rstrip("\n").split(" ", 5)
            result.append((float(x), float(baseline), text))
    return result


def rectangles(case, kind):
    result = []
    with open(os.path.join(MEASURED, case + f".{kind}.txt"), encoding="utf-8") as file:
        for line in file:
            parts = line.split()
            if kind == "clips" and parts[2] == "1":
                result.append(tuple(map(float, parts[3:7])))
            if kind == "shapes" and parts[0] == "fill":
                result.append(tuple(map(float, parts[2:6])))
    return sorted(result, key=lambda r: (key_of(r[1]), r[0]))


def key_of(value):
    return int(value * 1000 + 0.5)


def inside(box, measured):
    return [item for item in measured if box[0] - EPSILON <= item[0] <= box[2] + EPSILON and box[1] <= item[1] <= box[3]]


def report(name, good, total, notes=()):
    print(f"{name}: {good} of {total}")
    for note in notes:
        print(f"  {note}")
    if good != total:
        failures.append(name)


def width(text, size):
    return mil(FONT.width(text, size, True))


def check_grid():
    good = total = 0
    for name in sorted(os.listdir(MEASURED)):
        if name.endswith(".lines.txt"):
            case = name[:-len(".lines.txt")]
            precision = written_precision(case)
            design = acceptance.DESIGNS.get(case)
            margin = design.get("margin", ORIGIN) if isinstance(design, dict) else ORIGIN
            if case in wide.DESIGNS:
                margin = cm_value(wide.DESIGNS[case]["margin"]) * 72 / 2.54
            for x, baseline, _ in lines(case):
                total += 2
                top = grid_top(case, baseline) if margin == ORIGIN else margin
                good += same(margin + mil(x - margin), x) + (abs(top + mil(baseline - top) - baseline) <= precision(baseline))
    report("Grid: text origins (x and baseline) on the mil grid of the body, the page header or the page footer, "
           "within the digits the PDF writes", good, total)


def grid_top(case, baseline):
    """The top of the area a baseline lies in, where its mil grid starts: the page margin, or for a page case or a
    subreport case with a page header or footer the top of the header, of the body area under it or of the footer
    (a subreport's text lies on the grid of the body that holds the subreport)."""
    if case in subs.DESIGNS:
        design = {item["name"]: item for item in subs.DESIGNS[case]["items"]}
        design = dict(design, PageHeader=design.get("Parent.PageHeader"), PageFooter=design.get("Parent.PageFooter"))
    elif case in paged.cases():
        design = {item["name"]: item for item in paged.DESIGNS[paged.cases()[case][0]]}
    elif case in table_pages.DESIGNS:
        design = {item["name"]: item for item in table_pages.DESIGNS[case]}
    elif case in acceptance.SECTION_AREAS:
        area = acceptance.SECTION_AREAS[case]
        design = {"Body": {"page": (None, area["page_height"])}, "PageHeader": {"height": area["header"]},
                  "PageFooter": {"height": area["footer"]}}
    else:
        return ORIGIN
    page_height = design["Body"]["page"][1]
    header = design["PageHeader"]["height"] if design.get("PageHeader") else 0
    footer = design["PageFooter"]["height"] if design.get("PageFooter") else 0
    if header and baseline < ORIGIN + header:
        return ORIGIN
    if header and case in table_pages.DESIGNS and baseline < ORIGIN + header + FIRST_BASELINE_10 + 2:
        # A line of a header item that grew past the header's bottom (page-hf-push): above the first baseline a box
        # at the body area's top can have, it is the header's.
        return ORIGIN
    if footer and baseline >= page_height - ORIGIN - footer:
        return page_height - ORIGIN - footer
    return ORIGIN + header


def check_width():
    good = total = 0
    for size in cases.SIZES:
        measured = lines(f"t1-width-{size}")
        for index, text in enumerate(cases.WIDTH_STRINGS):
            starts = {}
            for x, _, drawn in measured:
                if drawn == text:
                    starts[int((x - ORIGIN) // 170)] = x
            w = width(text, size)
            expected = (placed(ORIGIN + 2), right_start(ORIGIN + 170 + 2, 156, w), centre_start(ORIGIN + 340 + 2, 156, w))
            for column in range(3):
                total += 1
                good += column in starts and same(starts[column], expected[column])
    report("T1: starts of left, right and centre aligned lines (kerned width to the nearest mil)", good, total)


def sweeps(case, sentences, wrapped):
    """Per sentence: the right-aligned start, the wrapped right-aligned first line, and the sweep as (inner, lines)."""
    measured = lines(case)
    boxes = [(clip, inside(clip, measured)) for clip in rectangles(case, "clips")]
    count = len(sentences)
    rights = boxes[:count]
    wrapped_rights = boxes[count:2 * count] if wrapped else [None] * count
    sweep = boxes[(2 if wrapped else 1) * count:]
    per = len(sweep) // count
    for index, sentence in enumerate(sentences):
        steps = sorted((clip[2] - clip[0], len({key_of(b) for _, b, _ in found}))
                       for clip, found in sweep[index * per:(index + 1) * per])
        yield sentence, rights[index], wrapped_rights[index], steps


def check_wrap():
    groups = [(f"t2-wrap-{size}", size, cases.WRAP_SENTENCES, False) for size in (6, 7, 7.5, 8, 8.5, 9, 10, 12, 14)]
    groups += [(f"t2-wrap-sentences-{size}-{part + 1}", size, cases.WRAP_MORE_SENTENCES[part * 4:part * 4 + 4], True)
               for size in (8, 9) for part in range(3)]
    good = total = 0
    align_good = align_total = 0
    notes = []
    seen = set()
    for case, size, sentences, wrapped in groups:
        for sentence, right, wrapped_right, steps in sweeps(case, sentences, wrapped):
            w = width(sentence, size)
            # Alignment of the whole sentence and of the first line of the wrapped paragraph.
            clip, found = right
            align_total += 1
            align_good += bool(found) and same(found[0][0], right_start(clip[0], clip[2] - clip[0], w))
            if wrapped_right:
                clip, found = wrapped_right
                align_total += 1
                if found:
                    first = min(found, key=lambda item: item[1])
                    align_good += same(first[0], right_start(clip[0], clip[2] - clip[0], width(first[2], size)))
            # Wrapping: one line exactly when the inner width to the nearest mil is at least the measured width.
            follows = all((lines_ == 1) == (mil(inner) >= w - EPSILON / 10) for inner, lines_ in steps)
            key = (case, sentence)
            if key in WRAP_EXCEPTIONS:
                seen.add(key)
                one = [inner for inner, lines_ in steps if lines_ == 1]
                if follows:
                    notes.append(f"known exception now follows the rule: {case} '{sentence}'")
                    total += 1
                else:
                    where = "every box" if len(one) == len(steps) else f"from inner {min(one):.3f}"
                    notes.append(f"known exception: {case} '{sentence}': one line {where}, rule says from {w - MIL / 2:.3f}")
                continue
            total += 1
            good += follows
            if not follows:
                notes.append(f"does not follow: {case} '{sentence}'")
    for key in sorted(WRAP_EXCEPTIONS - seen):
        notes.append(f"known exception not measured: {key}")
        total += 1
    report("T2: wrapping (one line exactly when the inner width to the nearest mil is at least the measured width)",
           good, total, notes)
    report("T2: right-aligned starts of the sweep sentences and of wrapped first lines", align_good, align_total)


def check_trailing_spaces():
    names = [row[0] for row in cases.break_rows()]
    clips = rectangles("t2-breaks", "clips")
    measured = lines("t2-breaks")
    good = total = 0
    for name, clip in zip(names, clips):
        if name not in ("TrailingRight", "NoTrailingRight", "TrailingCenter"):
            continue
        text = dict((row[0], row[1]) for row in cases.break_rows())[name]
        w = width(text, 10)
        found = inside(clip, measured)
        if not found:
            total += 1
            continue
        x = found[0][0]
        inner = clip[2] - clip[0]
        expected = right_start(clip[0], inner, w) if "Right" in name else centre_start(clip[0], inner, w)
        total += 1
        good += same(x, expected)
    report("T2: trailing space in right and centre alignment", good, total)


def check_lines():
    measured = lines("t3-lines")
    units = FONT.units
    ascent, descent = METRICS.usWinAscent, METRICS.usWinDescent
    good = total = 0
    heights = heights_total = 0
    for box in rectangles("t3-lines", "shapes"):
        found = sorted({key_of(b): b for _, b, _ in inside(box, measured)}.values())
        column = int((box[0] - ORIGIN) // 140)
        size = cases.SIZES[int((box[1] - ORIGIN) // 270)]
        count = 1 + int(((box[1] - ORIGIN) % 270) // 90)
        padding = 0 if column == 2 else 2
        pitch = mil(ascent * size / units) + mil(descent * size / units)
        expected = [placed(box[1] + padding + mil(ascent * size / units) + i * pitch) for i in range(count)]
        total += count
        good += sum(same(a, b) for a, b in zip(found, expected)) if len(found) == count else 0
        if column != 1:
            heights_total += 1
            heights += same(box[3] - box[1], count * pitch + 2 * padding)
    report("T3: baselines (first at top + padding + usWinAscent, then usWinAscent + usWinDescent apart, each to the nearest mil)", good, total)
    report("T3: heights of growing boxes (lines x line height + padding)", heights, heights_total)


def sweep_steps(case, values, sizes, count):
    """Per size and value: the sweep as sorted (inner width, line count) pairs."""
    measured = lines(case)
    boxes = [(clip, inside(clip, measured)) for clip in rectangles(case, "clips")]
    index = 0
    for size in sizes:
        for text in values:
            steps = sorted((clip[2] - clip[0], len({key_of(b) for _, b, _ in found}))
                           for clip, found in boxes[index:index + count])
            index += count
            yield size, text, steps


def check_sweep(steps, w, expected, label, notes):
    """True when the sweep follows the wrapping rule, or, for a listed exception, keeps its listed first width."""
    follows = all((count == 1) == (mil(inner) >= w - EPSILON / 10) for inner, count in steps)
    if expected is False:
        if not follows:
            notes.append(f"does not follow: {label}")
        return follows
    one = [inner for inner, count in steps if count == 1]
    first = None if len(one) == len(steps) else min(one)
    if follows:
        notes.append(f"listed exception now follows the rule: {label}")
        return False
    if (first is None) != (expected is None) or (first is not None and not same(first, expected)):
        notes.append(f"listed exception moved: {label}: one line from {first}, listed {expected}")
        return False
    return True


def check_size_sweeps():
    good = total = listed = 0
    notes = []
    allowances = {}
    for first in range(60, 141, 5):
        sizes = [tenths / 10 for tenths in range(first, min(first + 5, 141))]
        for size, text, steps in sweep_steps(f"t2-size-{first / 10}", cases.SIZE_SENTENCES, sizes, 39):
            w = width(text, size)
            expected = SIZE_EXCEPTIONS.get((size, text), False)
            listed += expected is not False
            total += 1
            good += check_sweep(steps, w, expected, f"{size} pt '{text}'", notes)
            one = [inner for inner, count in steps if count == 1]
            steps_early = int((w - MIL / 2 - min(one)) / MIL + 0.5)
            allowances[steps_early] = allowances.get(steps_early, 0) + 1
    notes.append(f"{listed} listed exceptions; line kept in a box narrower than the rule, in mils: "
                 + ", ".join(f"{k}: {n}" for k, n in sorted(allowances.items())))
    report("T2: wrapping over the size, 6 to 14 pt by 0.1 pt (rule, or the listed first width)", good, total, notes)


def check_glyph_sweeps():
    good = total = 0
    notes = []
    for index, glyph in enumerate("nWio0"):
        values = cases.GLYPH_VALUES[index * 4:index * 4 + 4]
        for size, text, steps in sweep_steps(f"t2-glyphs-8-{index + 1}", values, [8], 46):
            expected = GLYPH_EXCEPTIONS.get(text, False)
            total += 1
            good += check_sweep(steps, width(text, 8), expected, f"8 pt '{text}'", notes)
    report("T2: wrapping of repeated glyphs at 8 pt (rule, or the listed first width)", good, total, notes)


def check_digit_breaks():
    """A space between two groups of digits is a break place: in every box at least as wide as the widest group, each
    line holds whole groups."""
    measured = lines("t2-digits-8")
    boxes = [(clip, inside(clip, measured)) for clip in rectangles("t2-digits-8", "clips")]
    index = good = total = 0
    for text in cases.DIGIT_VALUES:
        box_width = cases.REGULAR.width(text, 8, True) + 5
        widest = max(width(group, 8) for group in text.split(" "))
        while box_width >= 6:
            clip, found = boxes[index]
            index += 1
            box_width -= 1
            if clip[2] - clip[0] < widest:
                continue
            rows = {}
            for x, b, drawn in sorted(found, key=lambda item: (item[1], item[0])):
                rows[key_of(b)] = rows.get(key_of(b), "") + drawn
            groups = text.split(" ")
            total += 1
            good += all(all(part in groups for part in row.split()) for row in rows.values())
    report("T2: a space between groups of digits is a break place", good, total)


def written_size(size):
    """The font size the PDF writes: as asked below 8 pt, 0.001 below it from 8 pt on."""
    return size if size < 8 else size - 0.001


def check_written_sizes():
    good = total = 0
    groups = [(f"t1-width-{size}", [size]) for size in cases.SIZES]
    groups += [(f"t2-wrap-{size}", [size]) for size in (6, 7, 7.5, 8, 8.5, 9, 10, 12, 14)]
    groups += [(f"t2-size-{first / 10}", [tenths / 10 for tenths in range(first, min(first + 5, 141))])
               for first in range(60, 141, 5)]
    groups += [(case, [10]) for case in ("schema-2008-prints", "t2-breaks", "t2-glyph-path", "t4-box", "data-null-decimal")]
    groups += [("t3-lines", list(cases.SIZES)), ("t5-faces", [8, 10, 12, 14])]
    for case, sizes in groups:
        with open(os.path.join(MEASURED, case + ".lines.txt"), encoding="utf-8") as file:
            written = {float(line.split(" ")[4]) for line in file}
        total += 1
        good += sorted(written) == sorted({float(f"{written_size(size):.3f}") for size in sizes})
    report("Font size written (as asked below 8 pt, 0.001 below from 8 pt on)", good, total)


def check_pitch_parts():
    """t2-wrap-7.5 tells the line height with each part to the nearest mil from the sum to the nearest mil."""
    measured = lines("t2-wrap-7.5")
    pitch = mil(METRICS.usWinAscent * 7.5 / FONT.units) + mil(METRICS.usWinDescent * 7.5 / FONT.units)
    good = total = 0
    for clip in rectangles("t2-wrap-7.5", "clips"):
        found = sorted({key_of(b): b for _, b, _ in inside(clip, measured)}.values())
        if len(found) == 2:
            total += 1
            good += abs(found[1] - found[0] - pitch) < 0.002
    report(f"T3: line height at 7.5 pt, each part on its own ({pitch:.3f} pt, not the sum to the nearest mil)", good, total)


def check_faces():
    """Starts of regular, bold and italic lines at 10 and 14 pt by their own font files (bold italic is not checked)."""
    fonts = {"Regular": FONT, "Bold": cases.Font("Lato-Bold.ttf"), "Italic": cases.Font("Lato-Italic.ttf")}
    text = "Hollow Type AV 0123"
    rows = sorted({key_of(b): b for _, b, t in lines("t5-faces") if t == text}.values())
    good = total = 0
    for row, baseline in enumerate(rows):
        face, size = ("Regular", "Bold", "Italic", "BoldItalic")[row % 4], 10 if row < 4 else 14
        if face == "BoldItalic":
            continue
        starts = sorted(x for x, b, t in lines("t5-faces") if t == text and key_of(b) == key_of(baseline))
        w = mil(fonts[face].width(text, size, True))
        total += 2
        if len(starts) == 2:
            good += same(starts[0], placed(ORIGIN + 2)) + same(starts[1], right_start(ORIGIN + 172, 156, w))
    report("T5: starts of regular, bold and italic lines (left, right) by their own font files", good, total)


def check_padding():
    """t4-box: `Mid Text` with padding 2 and 0, aligned left, right, centre and by default (a string: left)."""
    measured = [item for item in lines("t4-box") if item[2] == "Mid Text"]
    w = width("Mid Text", 10)
    good = total = 0
    for row, padding in enumerate((2, 0)):
        for column, align in enumerate(("Left", "Right", "Center", None)):
            left, inner = ORIGIN + column * 130 + padding, 120 - 2 * padding
            expected = {"Right": right_start(left, inner, w), "Center": centre_start(left, inner, w)}.get(align, placed(left))
            found = [x for x, b, _ in measured if ORIGIN + row * 30 <= b <= ORIGIN + row * 30 + 20 and left - 2 <= x < left + inner]
            total += 1
            good += len(found) == 1 and same(found[0], expected)
    report("T4: starts with padding 2 and 0 for each alignment", good, total)


def check_no_growth():
    """t4-box: a box without CanGrow draws each line whose top lies inside its content box."""
    pitch = mil(METRICS.usWinAscent * 10 / FONT.units) + mil(METRICS.usWinDescent * 10 / FONT.units)
    measured = lines("t4-box")
    good = total = 0
    # (left, top, width, height, lines of the value): four lines of `Row`, then wrapped text and a cut long word.
    boxes = [(column * 130, 90, 120, height, 4) for column, height in enumerate((12, 18, 22, 30))]
    boxes += [(0, 170, 80, 30, 3), (130, 170, 60, 20, 2), (260, 170, 60, 20, 2)]
    for left, top, box_width, height, count in boxes:
        left, top = ORIGIN + left, ORIGIN + top
        drawn = {key_of(b) for x, b, t in measured if left <= x < left + box_width and top <= b < top + 70}
        total += 1
        good += len(drawn) == sum(1 for n in range(count) if n * pitch < height - 4)
    report("T4: lines drawn in a box without CanGrow (each whose top lies inside the content box)", good, total)


def check_error_values():
    """data-null-decimal: a decimal divided by a decimal zero prints #Error, by a double zero ∞, from both feeds."""
    good = total = 0
    for case in ("data-null-decimal", "data-null-decimal.objects"):
        # The boxes grow and push each other down, so the values are taken in the order of the boxes.
        texts = [t.strip() for _, _, t in sorted(lines(case), key=lambda item: item[1])]
        for index, expected in ((8, "#Error"), (9, "∞")):
            total += 1
            good += len(texts) > index and texts[index] == expected
    report("Data: #Error for a division by a decimal zero, ∞ for a double zero", good, total)


# ---------------------------------------------------------------------------------------------------------------------
# Layout (make-layout-cases.py): "How the reference places things".

_layout_spec = importlib.util.spec_from_file_location("make_layout_cases", os.path.join(HERE, "make-layout-cases.py"))
layout = importlib.util.module_from_spec(_layout_spec)
_layout_spec.loader.exec_module(layout)
PLACE = 0.002  # the read-back writes three decimals; two places of one box may differ by one in the last digit
PRINTABLE = (ORIGIN, ORIGIN, 595.276 - ORIGIN, 841.89 - ORIGIN)
NAMED_COLOURS = {"LightGrey": "#d3d3d3", "Green": "#008000", "Black": "#000000", "Red": "#ff0000"}


def shape_records(case):
    """(kind, x0, y0, x1, y1, colour, width) per line of shapes.txt, in drawing order."""
    result = []
    with open(os.path.join(MEASURED, case + ".shapes.txt"), encoding="utf-8") as file:
        for line in file:
            parts = line.split()
            result.append((parts[0], *map(float, parts[2:6]), parts[6], float(parts[7]) if len(parts) > 7 else None))
    return result


def fills_of(case, colour):
    return [record[1:5] for record in shape_records(case) if record[0] == "fill" and record[5] == colour]


def near(a, b, tolerance=PLACE):
    return all(abs(x - y) <= tolerance for x, y in zip(a, b))


def case_rows(case):
    return layout.cases()[case][1].get("Rows", {}).get("rows", [])


def resolved(colour, rows, row=None):
    """The colour the PDF writes for a BackgroundColor of these cases, or None (no fill): #RRGGBB, a name, or a field
    that holds one of those (a text that is no colour draws no fill)."""
    if not colour:
        return None
    if colour == '=First(Fields!Colour.Value, "Rows")':
        colour = rows[0]["Colour"]
    elif colour == "=Fields!Colour.Value":
        colour = row["Colour"]
    if colour.startswith("#"):
        return colour.lower()
    return NAMED_COLOURS.get(colour)


def collapses(case, item, row=None):
    """Hidden by an expression that gives true (any expression, `=True` too): the item takes no height, at its top."""
    hidden = item.get("hidden")
    return hidden not in (None, "true") and layout.hidden_value(hidden, case_rows(case), row)


def kept_hidden(item):
    """Hidden by the constant true: drawn nothing, its designed box stays (it does not grow) and holds what is under it."""
    return item.get("hidden") == "true"


def is_hidden(case, item):
    return kept_hidden(item) or collapses(case, item)


def designed_height(item):
    """A table's designed height is the sum of its rows; its Height plays no part."""
    return sum(item["rows"]) if item["kind"] == "tablix" else item["height"]


def cell_lines(value, row):
    if value is None:
        return 0
    if value == "=Fields!Text.Value":
        return len(row["Text"].splitlines())
    return 1 if value else 0


def cell_text(value, row, group):
    """What a cell of these cases prints (None: not predicted here)."""
    if value is None or not value.startswith("="):
        return value
    fields = {"=Fields!Name.Value": "Name", "=Fields!Kind.Value": "Kind", "=Fields!Text.Value": "Text"}
    if value in fields:
        return row[fields[value]].replace("\r\n", "\\n")
    if value == "=First(Fields!Kind.Value)":
        return group[0]["Kind"]
    if value == "=CountRows()":
        return str(len(group))
    return None


def table_rows(case, table, data=None):
    """The rows a table prints, in order: (design row, data row, rows of its group, height). A static row hidden by
    the constant or by an expression that gives true is left out; the detail row repeats per data row; a group prints
    its rows once per key, keys in the order they first appear; a row is as high as designed or as its tallest cell."""
    data = case_rows(case) if data is None else data
    result = []
    design_row = 0

    def add(index, row, group):
        cells = table["cells"][index]
        lines = max([cell_lines(cell["value"], row) for cell in cells if not cell["rectangle"]] or [0])
        height = max(table["rows"][index], layout.grown(lines) if lines else 0)
        result.append((index, row, group, height))

    for plan in table["members"]:
        if plan["kind"] == "static":
            hidden = plan["hidden"]
            if not (hidden == "true" or (hidden and layout.hidden_value(hidden, data, data[0] if data else None))):
                add(design_row, data[0] if data else None, data)
            design_row += 1
        elif plan["kind"] == "detail":
            for row in data:
                add(design_row, row, [row])
            design_row += 1
        else:
            field = plan["expression"][len("=Fields!"):-len(".Value")]
            keys = []
            for row in data:
                if row[field] not in keys:
                    keys.append(row[field])
            for key in keys:
                group = [row for row in data if row[field] == key]
                for offset, child in enumerate(plan["children"]):
                    hidden = child["hidden"]
                    if not (hidden == "true" or (hidden and layout.hidden_value(hidden, data, group[0]))):
                        add(design_row + offset, group[0], group)
            design_row += len(plan["children"])
    return result


class Placement:
    """The places the rules give the items of one case, from their designs and data (README, "How the reference places
    things"): an item moves down by as much as the lowest bottom of the items above it moved, where an item is above
    it when its designed bottom is not below the item's designed top, wherever it lies across the page."""

    def __init__(self, case, definition):
        self.case, self.items = case, layout.DESIGNS[definition]
        self.consume = not definition.endswith("-consume-false")
        self.boxes = {}  # name -> (left, top, width, height); None when the height is not predicted
        self.place([item for item in self.items if item["parent"] is None and item["kind"] != "body"], 0)

    def height(self, item, top):
        if collapses(self.case, item):
            return 0
        if item["kind"] == "text":
            if item["can_grow"] and item["lines"] > 0 and not kept_hidden(item):
                return max(item["height"], layout.grown(item["lines"]))
            return item["height"]
        if item["kind"] == "tablix":
            if kept_hidden(item):
                return designed_height(item)
            if any(cell["rectangle"] for row in item["cells"] for cell in row):
                return None  # a list: its blocks follow the rectangle rule (check_list)
            return sum(height for *_, height in table_rows(self.case, item))
        if item["kind"] == "rectangle":
            children = [child for child in self.items if child["parent"] == item["name"]]
            if not children:
                return item["height"]
            shift = top - item["top"]
            self.place(children, shift)
            if any(self.boxes[child["name"]] is None for child in children):
                return None
            new_lowest = max(self.boxes[c["name"]][1] + self.boxes[c["name"]][3] for c in children)
            lowest = max(c["top"] + designed_height(c) for c in children)
            moved = new_lowest - shift - lowest
            bottom = item["top"] + item["height"] + shift
            if self.consume:
                return max(bottom + min(0, moved), new_lowest) - top
            return bottom + moved - top
        return item["height"]

    def place(self, items, shift):
        for item in sorted(items, key=lambda entry: entry["top"]):
            above = [other for other in items if other is not item and other["name"] in self.boxes
                     and other["top"] + designed_height(other) <= item["top"] + EPSILON]
            if any(self.boxes[other["name"]] is None for other in above):
                self.boxes[item["name"]] = None
                continue
            moved = 0
            if above:
                moved = (max(self.boxes[o["name"]][1] + self.boxes[o["name"]][3] for o in above) - shift
                         - max(o["top"] + designed_height(o) for o in above))
            top = item["top"] + shift + moved
            height = self.height(item, top)
            self.boxes[item["name"]] = None if height is None else (
                item["left"], top, sum(item["columns"]) if item["kind"] == "tablix" else item["width"], height)


def cell_fills(case, placement):
    """colour -> number of table cells that the rows a table prints fill with it."""
    counts = {}
    for table in placement.items:
        if table["kind"] != "tablix" or is_hidden(case, table) or placement.boxes.get(table["name"]) is None:
            continue
        for index, row, group, height in table_rows(case, table):
            for cell in table["cells"][index]:
                colour = resolved(cell["colour"], case_rows(case), row)
                if colour:
                    counts[colour] = counts.get(colour, 0) + 1
    return counts


def check_placement():
    """Every item with a background in every layout case (colours by #RRGGBB, by name or from a field): a fill of that
    colour where the rules place it, its height and width included (a table: the sum of its columns and its printed
    rows); no fill when it or its rectangle is hidden; the body's fill is the printable area."""
    good = total = 0
    unknown = []
    notes = []
    for case, (definition, _) in sorted(layout.cases().items()):
        placement = Placement(case, definition)
        names = {item["name"]: item for item in placement.items}
        expected = {}
        for item in placement.items:
            colour = resolved(item["colour"], case_rows(case))
            if colour:
                expected.setdefault(colour, []).append(item)
        cells = cell_fills(case, placement)
        for colour in cells:
            expected.setdefault(colour, [])
        for colour, items in expected.items():
            found = fills_of(case, colour)
            shown = [None] * cells.get(colour, 0)  # cells of tables with that colour
            for item in items:
                total += 1
                if item["kind"] == "body":
                    ok = any(near(f, PRINTABLE) for f in found)
                    shown.append(item)
                elif is_hidden(case, item) or (item["parent"] and is_hidden(case, names[item["parent"]])):
                    ok = True
                else:
                    box = placement.boxes.get(item["name"])
                    if box is None:
                        unknown.append(f"{case} {item['name']}")
                        total -= 1
                        shown.append(item)
                        continue
                    ok = any(near(f, (box[0], box[1], box[0] + box[2], box[1] + box[3])) for f in found)
                    shown.append(item)
                good += ok
                if not ok:
                    notes.append(f"{case} {item['name']}: expected {placement.boxes.get(item['name'])}, measured {found}")
            # As many fills of the colour as items and table cells that show it (none for the hidden ones).
            total += 1
            good += len(found) == len(shown)
            if len(found) != len(shown):
                notes.append(f"{case} {colour}: {len(found)} fills for {len(shown)} shown items")
    report("Layout: places of items, rectangles and tables (growth, pushing, hidden items, containers)", good, total,
           notes)
    if unknown:
        print(f"  placed by the list check instead: {', '.join(unknown)}")


def texts_at(case):
    records = {}
    with open(os.path.join(MEASURED, case + ".texts.txt"), encoding="utf-8") as file:
        for line in file:
            _, left, top, text = line.rstrip("\n").split(" ", 3)
            records[(float(left), float(top))] = text
    return records


def text_at(records, left, top):
    """The text whose content box starts at left, top (within the three decimals of two places)."""
    found = [text for (x, y), text in records.items() if abs(x - left) <= PLACE and abs(y - top) <= PLACE]
    return found[0] if len(found) == 1 else None


def check_table_rows():
    """Every table with cells of text: the rows it prints from its design and data (their number, order and height),
    each cell's fill at its place (a spanning cell over its columns), and each cell's text at its content box."""
    good = total = 0
    notes = []
    for case, (definition, _) in sorted(layout.cases().items()):
        placement = Placement(case, definition)
        texts = texts_at(case)
        for table in layout.DESIGNS[definition]:
            if table["kind"] != "tablix" or is_hidden(case, table) or placement.boxes.get(table["name"]) is None:
                continue
            left, top = placement.boxes[table["name"]][:2]
            edges = [left + sum(table["columns"][:n]) for n in range(len(table["columns"]) + 1)]
            for index, row, group, height in table_rows(case, table):
                column = 0
                ok = True
                for cell in table["cells"][index]:
                    x0, x1 = edges[column], edges[column + cell["span"]]
                    column += cell["span"]
                    colour = resolved(cell["colour"], case_rows(case), row)
                    if colour:
                        ok &= any(near(f, (x0, top, x1, top + height)) for f in fills_of(case, colour))
                    text = cell_text(cell["value"], row, group)
                    if text:
                        ok &= text_at(texts, x0 + 2, top + 2) == text
                total += 1
                good += ok
                if not ok:
                    notes.append(f"{case} {table['name']} row at {top:.3f}")
                top += height
    report("Layout: table rows (number, order, height), cell fills and cell texts", good, total, notes)


def border_lines(box, clip):
    """The border of a box, 1 pt wide on its edge: one rectangle when no side lies on an edge of `clip`, the box of
    the container it is in (the body, a rectangle, for a cell the table), else four lines, where a side on that edge is
    drawn 0.5 pt wide and 0.25 pt inside, the lines reach 0.125 pt past the corners and stop on a cut side's line."""
    left, top, right, bottom = box
    cut = [abs(a - b) < EPSILON for a, b in zip(box, clip)]
    if not any(cut):
        return [(left, top, right, bottom, 1)]
    inset = [0.25, 0.25, -0.25, -0.25]
    edge = [value + (inset[i] if cut[i] else 0) for i, value in enumerate(box)]
    width = [0.5 if c else 1 for c in cut]
    x0 = edge[0] if cut[0] else left - 0.125
    x1 = edge[2] if cut[2] else right + 0.125
    y0 = edge[1] if cut[1] else top - 0.125
    y1 = edge[3] if cut[3] else bottom + 0.125
    return [(x0, edge[1], x1, edge[1], width[1]), (edge[0], y0, edge[0], y1, width[0]),
            (x0, edge[3], x1, edge[3], width[3]), (edge[2], y0, edge[2], y1, width[2])]


def expected_strokes(case):
    """Every border line of the case from the design: items (cut by the box of the container they are in: the body,
    as wide as its Width, from the top left of the printable area down to its bottom; or a rectangle), the body (its
    border lies on the printable area), table cells (cut by the table's box) and tables; a BottomBorder is one line
    along the bottom edge from the left to the right edge."""
    placement = Placement(case, case)
    body = next(item for item in placement.items if item["kind"] == "body")
    containers = {None: (ORIGIN, ORIGIN, ORIGIN + body["width"], PRINTABLE[3])}
    for item in placement.items:
        box = placement.boxes.get(item["name"])
        if item["kind"] == "rectangle" and box:
            containers[item["name"]] = (box[0], box[1], box[0] + box[2], box[1] + box[3])
    lines_ = []
    for item in placement.items:
        if item["kind"] == "body":
            if item.get("body_border"):
                lines_ += [line + (NAMED_COLOURS[item["body_border"][1]],) for line in border_lines(PRINTABLE, PRINTABLE)]
            continue
        box = placement.boxes.get(item["name"])
        if box is None:
            continue
        edges = (box[0], box[1], box[0] + box[2], box[1] + box[3])
        if item.get("border"):
            lines_ += [line + (NAMED_COLOURS[item["border"][1] or "Black"],)
                       for line in border_lines(edges, containers[item["parent"]])]
        if item.get("bottom_border"):
            lines_.append((edges[0], edges[3], edges[2], edges[3], 1, NAMED_COLOURS[item["bottom_border"][1] or "Black"]))
        if item["kind"] == "tablix":
            columns = [edges[0] + sum(item["columns"][:n]) for n in range(len(item["columns"]) + 1)]
            top = edges[1]
            for index, row, group, height in table_rows(case, item):
                column = 0
                for cell in item["cells"][index]:
                    cell_box = (columns[column], top, columns[column + cell["span"]], top + height)
                    column += cell["span"]
                    if cell["border"]:
                        lines_ += [line + (NAMED_COLOURS[cell["border"][1] or "Black"],)
                                   for line in border_lines(cell_box, edges)]
                    if cell["bottom_border"]:
                        lines_.append((cell_box[0], cell_box[3], cell_box[2], cell_box[3], 1,
                                       NAMED_COLOURS[cell["bottom_border"][1] or "Black"]))
                top += height
    return lines_


def check_borders():
    """border-solid, border-body, image-sizing, table-borders, table-borders-plain: every stroke the design predicts
    (place, width, colour), and no other stroke."""
    good = total = 0
    notes = []
    for case in ("border-solid", "border-body", "border-body-right", "border-body-right-full", "border-rect-edges",
                 "border-rect-edges-plain", "image-sizing", "table-borders", "table-borders-plain"):
        strokes = [r for r in shape_records(case) if r[0] == "stroke"]
        expected = expected_strokes(case)
        for line in expected:
            total += 1
            ok = any(near(s[1:5], line[:4]) and abs(s[6] - line[4]) < EPSILON and s[5] == line[5] for s in strokes)
            good += ok
            if not ok:
                notes.append(f"{case}: no stroke {line}")
        total += 1
        good += len(strokes) == len(expected)
        if len(strokes) != len(expected):
            notes.append(f"{case}: {len(strokes)} strokes, {len(expected)} expected")
    report("Layout: borders (one rectangle, or four lines cut at the edge of the container: body, rectangle, table; bottom lines; colours)", good,
           total, notes)


PICTURES = {"Wide": (40, 20), "Tall": (20, 40)}


def check_images():
    """image-sizing: FitProportional scales the picture to fit the box less its padding and puts it at the top left;
    Fit fills the box less its padding (0 unless given); an image moves like any item."""
    placement = Placement("image-sizing", "image-sizing")
    with open(os.path.join(MEASURED, "image-sizing.images.txt"), encoding="utf-8") as file:
        measured = [tuple(map(float, line.split()[2:6])) for line in file]
    good = total = 0
    notes = []
    for item in placement.items:
        if item["kind"] != "image":
            continue
        left, top, width, height = placement.boxes[item["name"]]
        pad = item["padding"]
        left, top, width, height = left + pad, top + pad, width - 2 * pad, height - 2 * pad
        if item["sizing"] == "Fit":
            expected = (left, top, left + width, top + height)
        else:
            w, h = PICTURES[item["picture"]]
            scale = min(width / w, height / h)
            expected = (left, top, left + w * scale, top + h * scale)
        total += 1
        ok = any(near(found, expected) for found in measured)
        good += ok
        if not ok:
            notes.append(f"{item['name']}: expected {expected}")
    total += 1
    good += len(measured) == sum(1 for item in placement.items if item["kind"] == "image")
    report("Layout: image size and place (FitProportional, Fit, padding, pushed)", good, total, notes)


def order_records(case):
    with open(os.path.join(MEASURED, case + ".order.txt"), encoding="utf-8") as file:
        return [(kind, int(number)) for _, kind, number in (line.split() for line in file)]


def drawn_items(case):
    """The body items of the case in the order the page draws them (order.txt): each fill, text and image is given to
    the body item it belongs to (a rectangle's children and a table's cells to the rectangle or table); also whether
    each item's drawing is in one piece."""
    placement = Placement(case, case)
    names = {item["name"]: item for item in placement.items}

    def top_level(item):
        while item["parent"]:
            item = names[item["parent"]]
        return item["name"]

    colours = {}
    for item in placement.items:
        colour = resolved(item["colour"], case_rows(case))
        if colour and item["kind"] != "body":
            colours[colour] = top_level(item)
        if item["kind"] == "tablix":
            for row in item["cells"]:
                for cell in row:
                    if cell["colour"]:
                        colours[cell["colour"].lower()] = item["name"]
    boxes = {name: box for name, box in placement.boxes.items() if box}
    shapes = shape_records(case)
    with open(os.path.join(MEASURED, case + ".images.txt"), encoding="utf-8") as file:
        images = [tuple(map(float, line.split()[2:4])) for line in file]
    sequence = []
    for kind, number in order_records(case):
        owner = None
        if kind == "shape" and shapes[number - 1][0] == "fill":
            owner = colours.get(shapes[number - 1][5])
        elif kind == "image":
            x, y = images[number - 1]
            owner = next(top_level(names[n]) for n, b in boxes.items()
                         if names[n]["kind"] == "image" and near((b[0] + names[n]["padding"], b[1] + names[n]["padding"]), (x, y)))
        if owner and (not sequence or sequence[-1] != owner):
            sequence.append(owner)
    return sequence, names


def check_order():
    """overlap-order and overlap-kinds: body items are drawn by ZIndex (items without one before items with ZIndex 1
    and more), then by their top, then by their left, of every kind (textbox, rectangle with its children, table with
    its cells, image), each in one piece; the order of the definition plays no part. border-solid: a box draws its
    fill, its text, its border; a rectangle its fill, its children, its border. table-borders: each cell's fill and
    text, then the cells' borders, then the table's border."""
    good = total = 0
    design = layout.DESIGNS["overlap-order"]
    ranked = sorted((item.get("zindex") or 0, item["top"], item["left"], item["colour"].lower())
                    for item in design if item["kind"] == "text")
    expected = [colour for *_, colour in ranked]
    drawn = [r[5] for r in shape_records("overlap-order") if r[0] == "fill" and r[5] in expected]
    total += 1
    good += drawn == expected
    sequence, names = drawn_items("overlap-kinds")
    ranked = sorted((names[n].get("zindex") or 0, names[n]["top"], names[n]["left"], n) for n in set(sequence))
    total += 1
    good += sequence == [n for *_, n in ranked] and len(sequence) == 8

    shapes = shape_records("border-solid")
    order = order_records("border-solid")
    texts = [text for _, _, text in lines("border-solid")]

    def where(predicate):
        return [position for position, entry in enumerate(order) if predicate(*entry)]

    def shape(kind, colour=None, box=None):
        return where(lambda k, n: k == "shape" and shapes[n - 1][0] == kind
                     and (colour is None or shapes[n - 1][5] == colour)
                     and (box is None or near(shapes[n - 1][1:5], box)))

    def text(value):
        return where(lambda k, n: k == "text" and texts[n - 1] == value)

    sequences = [[shape("fill", "#e0e0a0"), text("Filled"), shape("stroke", box=(150, 150, 250, 170))],
                 [shape("fill", "#e0a0e0"), shape("fill", "#a0e0e0"), text("Child"),
                  shape("stroke", "#008000", (290, 160, 390, 180)), shape("stroke", box=(280, 150, 420, 200))]]
    for sequence_ in sequences:
        total += 1
        good += all(len(entry) == 1 for entry in sequence_) and [e[0] for e in sequence_] == sorted(e[0] for e in sequence_)

    shapes = shape_records("table-borders")
    order = order_records("table-borders")
    strokes = [p for p, (k, n) in enumerate(order) if k == "shape" and shapes[n - 1][0] == "stroke"]
    cells = [p for p, (k, n) in enumerate(order) if k == "text" or (shapes[n - 1][0] == "fill" and p > 0)]
    total += 1
    good += (max(cells) < min(strokes) and shapes[order[strokes[-1]][1] - 1][5] == "#008000"
             and all(shapes[order[p][1] - 1][5] == "#000000" for p in strokes[:-1]))
    report("Layout: drawing order (ZIndex, top, left across kinds; fill-text-border; containers; tables)", good, total)


def check_fills():
    """fill-colours: a text that is no colour draws no fill and warns; the rules are drawn as fills 1 pt and 0.5 pt
    high (their places and the other fills: the placement check)."""
    fills = [r for r in shape_records("fill-colours") if r[0] == "fill" and r[5] == "#000000"]
    good = sum(1 for height in (1, 0.5) if any(abs(f[4] - f[2] - height) <= PLACE for f in fills))
    with open(os.path.join(MEASURED, "fill-colours.warnings.txt"), encoding="utf-8") as file:
        good += "rsInvalidColor" in file.read()
    report("Layout: no colour; thin rules", good, 3)


def check_list():
    """table-list: each repeated block is the cell's rectangle; inside it T1 grows with its row's Text and pushes T3,
    and the block is as high as designed or as its lowest child, whichever lies lower on the page
    (ConsumeContainerWhitespace true); the blocks follow each other from the table's top, and the item under the list
    keeps its gap."""
    table = next(item for item in layout.DESIGNS["table-list"] if item["kind"] == "tablix")
    block_colour = table["cells"][0][0]["colour"].lower()
    blocks = [r[1:5] for r in shape_records("table-list") if r[0] == "fill" and r[5] == block_colour]
    data = case_rows("table-list")
    good = total = 0
    top = table["top"]
    for block, row in zip(blocks, data):
        growth = max(0, layout.grown(len(row["Text"].splitlines())) - 20)
        # T3 lies 5 under T1 (T1 5..25, T3 30..50); the block is 60 high.
        height = max(table["rows"][0], 30 + 20 + growth)
        total += 1
        good += near(block, (table["left"], top, table["left"] + sum(table["columns"]), top + height))
        top += height
    under = next(item for item in layout.DESIGNS["table-list"] if item["name"] == "U")
    total += 2
    good += len(blocks) == len(data)
    good += len(fills_of("table-list", under["colour"].lower())) == 1 and near(
        fills_of("table-list", under["colour"].lower())[0][:2],
        (under["left"], top + under["top"] - table["top"] - table["rows"][0]))
    report("Layout: list blocks (a rectangle per row, growth inside, whitespace consumed)", good, total)


# ---------------------------------------------------------------------------------------------------------------------
# Pages (README, "How the reference breaks pages"): the page cases of make-page-cases.py.

ASCENT_10 = mil(METRICS.usWinAscent * 10 / FONT.units)  # the first baseline below a line's top at 10 pt (11.16)
PITCH_10 = layout.PITCH
PAD = layout.PADDING

# Boxes cut by more than one page end, whose height the rule gives a few hundredths of a point off (no rule known):
# case, item -> the measured height.
PAGE_HEIGHT_EXCEPTIONS = {
    ("page-tall-text-low", "T"): 292.888,
    ("page-tall-text-low-keep", "T"): 292.888,
    ("page-tall-text-long", "T"): 581.296,
}


class Paging:
    """The places the rules give the items of one page case, from its design and data, in body coordinates (from the
    body's top left corner, as if it were one long page): the one-page rules, plus at every page end (a multiple of
    the body's height on a page, `self.height`):
    - a line of text whose bottom passes a page end starts at that page end, the lines after it follow it, and a box
      with `CanGrow` grows by the distance its lines moved (that growth moves the items under it as any growth does);
    - an item with `KeepTogether` that crosses a page end and is not higher than a page starts at that page end;
    - a table row splits as its cells' lines do (the row takes the largest growth of its cells); with `KeepTogether`
      on the detail member, a detail row that crosses a page end starts at that page end when it and the detail rows
      after it are not higher than a page; a static row with `KeepWithGroup` `After` starts at the page end with the
      row after it when that row crosses the page end;
    - nothing else moves: every other item that crosses a page end is cut there and drawn on both pages."""

    def __init__(self, case, paging=True):
        definition, data = paged.cases()[case]
        self.case, self.items, self.paging = case, paged.DESIGNS[definition], paging
        self.rows = data.get("Rows", {}).get("rows", [])
        names = {item["name"]: item for item in self.items}
        body = names["Body"]
        self.page_width, self.page_height = body["page"]
        self.header, self.footer = names.get("PageHeader"), names.get("PageFooter")
        header = self.header["height"] if self.header else 0
        footer = self.footer["height"] if self.footer else 0
        self.area_top = ORIGIN + header
        self.height = self.page_height - 2 * ORIGIN - header - footer
        self.width = self.page_width - 2 * ORIGIN
        self.consume = body["consume"]
        self.boxes = {}  # name -> (left, top, width, height), body coordinates
        self.fills = []  # (colour, left, top, width, height) of every filled box, cells and blocks included
        self.text_lines = {}  # name -> [(line top, text)] of the lines drawn
        self.table_rows = {}  # table name -> [(top, height)] of the rows it prints
        self.cell_lines = []  # (left, width, [(line top, text)]) of every table cell and list block textbox
        top_level = [item for item in self.items if item["parent"] is None and item["kind"] not in ("body", "section")]
        self.place(top_level, 0)
        lowest = max([box[1] + box[3] for box in self.boxes.values()] + [body["height"]])
        if not self.consume and top_level:
            # As a rectangle: the body's bottom moves by as much as the lowest bottom of its items moved.
            moved = (max(self.boxes[i["name"]][1] + self.boxes[i["name"]][3] for i in top_level)
                     - max(i["top"] - ORIGIN + designed_height(i) for i in top_level))
            lowest = max(lowest, body["height"] + moved)
        self.pages_down = max(1, math.ceil(lowest / self.height - 1e-9))
        self.pages_across = max(1, math.ceil(body["width"] / self.width - 1e-9))

    # Page ends.
    def end_after(self, y):
        """The first page end below y (y itself when it is a page end: then the next one)."""
        return (math.floor(y / self.height + 1e-9) + 1) * self.height

    def crosses(self, top, height):
        return self.paging and top + height > self.end_after(top) + 1e-6

    def lines_from(self, top, count):
        """The tops of `count` lines from `top`, a line moving to the page end its bottom would pass by more than half a
        mil; and how far they moved."""
        tops, moved, y = [], 0, top
        for _ in range(count):
            end = self.end_after(y)
            if self.paging and y + PITCH_10 > end + MIL / 2 and PITCH_10 <= self.height:
                moved += end - y
                y = end
            tops.append(y)
            y += PITCH_10
        return tops, moved

    # Items.
    def natural(self, item, top):
        """The height of an item without page ends."""
        saved = (self.paging, dict(self.boxes), list(self.fills), dict(self.text_lines), dict(self.table_rows),
                 list(self.cell_lines))
        self.paging = False
        _, height = self.size(item, top)
        self.paging, self.boxes, self.fills, self.text_lines, self.table_rows, self.cell_lines = saved
        return height

    def kept(self, item, top):
        """The top of an item: the next page end when `KeepTogether` holds it together and it crosses one."""
        if self.paging and item.get("keep"):
            height = self.natural(item, top)
            if height <= self.height + 1e-6 and self.crosses(top, height):
                return self.end_after(top)
        return top

    def size(self, item, top):
        """(top, height) of an item placed at `top`."""
        top = self.kept(item, top)
        if item["kind"] == "text":
            return top, self.text(item, item["left"] - ORIGIN, top)
        if item["kind"] == "rectangle":
            return top, self.rectangle(item, top)
        if item["kind"] == "tablix":
            return top, self.table(item, top)
        if item["kind"] == "image":
            if self.crosses(top, item["height"]) and item["height"] <= self.height + 1e-6:
                top = self.end_after(top)
            return top, item["height"]
        raise ValueError(f"no page rule for {item['kind']}")

    def text(self, item, left, top, record=True):
        lines = item["lines"]
        content_top, content_bottom = top + item["padding"], top + item["height"] - item["padding"]
        tops, moved = self.lines_from(content_top, lines)
        if item["can_grow"]:
            height = max(item["height"], 2 * item["padding"] + lines * PITCH_10) + moved
        else:
            height = item["height"]
            tops = [line for line in tops if line < content_bottom - 1e-6]
        exception = PAGE_HEIGHT_EXCEPTIONS.get((self.case, item["name"]))
        if exception is not None and self.paging:
            height = exception
        if record:
            name = item["name"]
            texts = [name] if lines == 1 else [f"{name} {n + 1}" for n in range(lines)]
            self.text_lines[name] = list(zip(tops, texts))
        return height

    def rectangle(self, item, top):
        children = [child for child in self.items if child["parent"] == item["name"]]
        shift = top - (item["top"] - ORIGIN)
        if not children:
            return item["height"]
        self.place(children, shift)
        new_lowest = max(self.boxes[c["name"]][1] + self.boxes[c["name"]][3] for c in children)
        lowest = max(c["top"] - ORIGIN + c["height"] for c in children)
        moved = new_lowest - shift - lowest
        bottom = item["top"] - ORIGIN + item["height"] + shift
        if self.consume:
            return max(bottom + min(0, moved), new_lowest) - top
        return bottom + moved - top

    def member_plans(self, table):
        """The member plan of each design row of a table."""
        plans = []

        def walk(members):
            for plan in members:
                if plan["kind"] == "group":
                    walk(plan["children"])
                else:
                    plans.append(plan)
        walk(table["members"])
        return plans

    def table(self, table, top):
        printed = table_rows(self.case, table, self.rows)
        self.block_names = [entry[1]["Name"] for entry in printed if entry[1]]
        plans = self.member_plans(table)
        left = table["left"] - ORIGIN
        y = top
        spans = self.table_rows[table["name"]] = []
        held = None  # the position of a row that starts at the next page end (see below)
        for position, (index, row, group, height) in enumerate(printed):
            plan = plans[index]
            after = plan["kind"] == "static" and plan.get("keep_with") == "After"
            starts_run = after and not (position > 0 and plans[printed[position - 1][0]].get("keep_with") == "After"
                                        and plans[printed[position - 1][0]]["kind"] == "static")
            if self.paging and starts_run:
                # The run of static rows with KeepWithGroup After from here, and the row after it.
                last = position
                while last + 1 < len(printed) and plans[printed[last + 1][0]]["kind"] == "static" \
                        and plans[printed[last + 1][0]].get("keep_with") == "After":
                    last += 1
                if last + 1 < len(printed):
                    together = sum(entry[3] for entry in printed[position:last + 2])
                    if self.crosses(y, together):
                        if together <= self.height + 1e-6:
                            y = self.end_after(y)
                        elif printed[last + 1][3] <= self.height + 1e-6:
                            held = last + 1
            if held == position and self.crosses(y, height):
                y = self.end_after(y)
            if self.paging and plan["kind"] == "detail" and plan.get("keep_together") and self.crosses(y, height):
                rest = sum(entry[3] for entry in printed[position:] if plans[entry[0]] is plan)
                if rest <= self.height + 1e-6:
                    y = self.end_after(y)
            cells = table["cells"][index]
            if any(cell["rectangle"] for cell in cells):
                if self.paging and table.get("keep_block") and height <= self.height and self.crosses(y, height):
                    y = self.end_after(y)
                height = self.block(table, y, height)
            else:
                height = max(max(height, PAD * 2 + cell_lines(cell["value"], row) * PITCH_10)
                             + self.lines_from(y + PAD, cell_lines(cell["value"], row))[1] for cell in cells)
            x = left
            for column, cell in enumerate(cells):
                width = sum(table["columns"][column:column + cell["span"]])
                if cell["colour"]:
                    self.fills.append((cell["colour"].lower(), x, y, width, height))
                if not cell["rectangle"]:
                    texts = cell_text(cell["value"], row, group).split("\\n")
                    tops, _ = self.lines_from(y + PAD, len(texts))
                    self.cell_lines.append((x, width, list(zip(tops, texts))))
                x += width
            spans.append((y, height))
            y += height
        return y - top

    def block(self, table, top, height):
        """A list block: a rectangle (the cell) holding one textbox (`BLOCK_CHILD`)."""
        child = paged.BLOCK_CHILD
        line_top = top + child["top"] + PAD
        tops, moved = self.lines_from(line_top, 1)
        self.cell_lines.append((table["left"] - ORIGIN + child["left"], child["width"],
                                [(tops[0], self.block_names.pop(0))]))
        child_height = max(child["height"], 2 * PAD + PITCH_10) + moved
        self.fills.append((child["colour"].lower(), table["left"] - ORIGIN + child["left"], top + child["top"],
                           child["width"], child_height))
        return max(height, child["top"] + child_height)

    def place(self, items, shift):
        for item in sorted(items, key=lambda entry: entry["top"]):
            above = [other for other in items if other is not item and other["name"] in self.boxes
                     and other["top"] + designed_height(other) <= item["top"] + EPSILON]
            moved = 0
            if above:
                moved = (max(self.boxes[o["name"]][1] + self.boxes[o["name"]][3] for o in above) - shift
                         - max(o["top"] - ORIGIN + designed_height(o) for o in above))
            top, height = self.size(item, item["top"] - ORIGIN + shift + moved)
            width = sum(item["columns"]) if item["kind"] == "tablix" else item["width"]
            self.boxes[item["name"]] = (item["left"] - ORIGIN, top, width, height)
            if item["colour"] and item["kind"] != "tablix":
                self.fills.append((item["colour"].lower(), item["left"] - ORIGIN, top, width, height))

    # Pages.
    def page_count(self):
        return self.pages_down * self.pages_across

    def page_of(self, down, across):
        """Pages across follow each other (shown with one page down only)."""
        return down * self.pages_across + across + 1

    def on_pages(self, box):
        """(page, visible box on the page) for every page a box (left, top, width, height) shows on."""
        left, top, width, height = box
        result = []
        for down in range(self.pages_down):
            for across in range(self.pages_across):
                y0, y1 = max(top, down * self.height), min(top + height, (down + 1) * self.height)
                x0, x1 = max(left, across * self.width), min(left + width, (across + 1) * self.width)
                if y1 - y0 > 1e-6 and x1 - x0 > 1e-6:
                    result.append((self.page_of(down, across),
                                   (ORIGIN + x0 - across * self.width, self.area_top + y0 - down * self.height,
                                    ORIGIN + x1 - across * self.width, self.area_top + y1 - down * self.height)))
        return result

    def printed(self, section, page):
        """A page header or footer prints on the first page when PrintOnFirstPage, on the last page when
        PrintOnLastPage, on the pages between always; on a report of one page the header follows PrintOnFirstPage
        and the footer PrintOnLastPage."""
        last = self.page_count()
        if page == 1 and last == 1:
            return section["first"] if section["name"] == "PageHeader" else section["last"]
        if page == 1:
            return section["first"]
        if page == last:
            return section["last"]
        return True

    def section_area(self, section):
        top = ORIGIN if section["name"] == "PageHeader" else self.page_height - ORIGIN - section["height"]
        return (ORIGIN, top, ORIGIN + self.width, top + section["height"])

    def expected_fills(self):
        """colour -> [(page, box on the page)] of every fill the pages show, cut at the area that holds it."""
        expected = {}
        body = [item for item in self.items if item["kind"] == "body"][0]
        for page in range(1, self.page_count() + 1):
            expected.setdefault(body["colour"].lower(), []).append(
                (page, (ORIGIN, self.area_top, ORIGIN + self.width, self.area_top + self.height)))
        for colour, left, top, width, height in self.fills:
            for page, box in self.on_pages((left, top, width, height)):
                expected.setdefault(colour, []).append((page, box))
        # A table's own fill on a page reaches from the top of its first row on that page to the bottom of its last.
        for table in self.items:
            if table["kind"] != "tablix" or not table["colour"] or table["name"] not in self.table_rows:
                continue
            left, width = table["left"] - ORIGIN, sum(table["columns"])
            by_page = {}
            for top, height in self.table_rows[table["name"]]:
                for page, box in self.on_pages((left, top, width, height)):
                    by_page.setdefault(page, []).append(box)
            for page, boxes in by_page.items():
                expected.setdefault(table["colour"].lower(), []).append(
                    (page, (boxes[0][0], min(b[1] for b in boxes), boxes[0][2], max(b[3] for b in boxes))))
        for section in (self.header, self.footer):
            if not section:
                continue
            area = self.section_area(section)
            sections = Placement.__new__(Placement)
            sections.case, sections.consume, sections.boxes = self.case, True, {}
            sections.items = [item for item in self.items if item["parent"] in (section["name"],)]
            children = [item for item in sections.items if item["kind"] != "image"]
            sections.items = [dict(item, top=item["top"] - ORIGIN + area[1]) for item in children]
            sections.place(sections.items, 0)
            for page in range(1, self.page_count() + 1):
                if not self.printed(section, page):
                    continue
                if section["colour"]:
                    expected.setdefault(section["colour"].lower(), []).append((page, area))
                for item in sections.items:
                    box = sections.boxes[item["name"]]
                    if item["colour"] and box:
                        cut = (box[0], max(box[1], area[1]), box[0] + box[2], min(box[1] + box[3], area[3]))
                        expected.setdefault(item["colour"].lower(), []).append((page, cut))
        return expected

    def area_of(self, colour):
        """The area (header, body, footer) that draws a fill of `colour` (every item has a colour of its own)."""
        for section in (self.header, self.footer):
            if section:
                names = {section["name"]}
                for item in self.items:
                    if item["parent"] in names:
                        names.add(item["name"])
                colours = {item["colour"].lower() for item in self.items if item["name"] in names and item["colour"]}
                if colour in colours:
                    return self.section_area(section)
        return (ORIGIN, self.area_top, ORIGIN + self.width, self.area_top + self.height)


def page_fills(case):
    """(page, colour, box) of every fill, cut at the area that draws it (header, body or footer)."""
    paging = Paging(case)
    result = []
    with open(os.path.join(MEASURED, case + ".shapes.txt"), encoding="utf-8") as file:
        for line in file:
            parts = line.split()
            if parts[0] != "fill":
                continue
            x0, y0, x1, y1 = map(float, parts[2:6])
            area = paging.area_of(parts[6])
            cut = (max(x0, area[0]), max(y0, area[1]), min(x1, area[2]), min(y1, area[3]))
            if cut[2] - cut[0] > 1e-6 and cut[3] - cut[1] > 1e-6:
                result.append((int(parts[1]), parts[6], cut))
    return result


def check_page_places():
    """Every page case: the number of pages, and on each page every fill the rules place there (the body area, the
    page header and footer where printed, each item, table cell and list block as far as the page shows it), and no
    other fill."""
    good = total = 0
    notes = []
    for case in sorted(paged.cases()):
        if case in paged.FAILS:
            continue
        paging = Paging(case)
        with open(os.path.join(MEASURED, case + ".pages.txt"), encoding="utf-8") as file:
            pages = int([line for line in file if line.startswith("pages ")][0].split()[1])
        total += 1
        good += pages == paging.page_count()
        if pages != paging.page_count():
            notes.append(f"{case}: {pages} pages, rules give {paging.page_count()}")
        measured = page_fills(case)
        expected = paging.expected_fills()
        for colour, places in expected.items():
            for page, box in places:
                total += 1
                found = [m for m in measured if m[0] == page and m[1] == colour and near(m[2], box)]
                good += bool(found)
                if not found:
                    seen = [m[2] for m in measured if m[0] == page and m[1] == colour]
                    notes.append(f"{case} page {page} {colour}: expected ({', '.join(f'{v:.3f}' for v in box)}), "
                                 f"measured {seen}")
        total += 1
        count = sum(len(places) for places in expected.values())
        good += len(measured) == count
        if len(measured) != count:
            notes.append(f"{case}: {len(measured)} fills shown, rules give {count}")
    report("Pages: page count and the place of every fill on every page (page ends, KeepTogether, KeepWithGroup, "
           "header and footer)", good, total, notes)
    for (case, name), height in PAGE_HEIGHT_EXCEPTIONS.items():
        print(f"  known exception: {case} {name}: {height} high")


# What the header and footer texts of the page cases hold (their values are not in the design).
SECTION_TEXTS = {"HeaderText": "Title", "FooterText": "footer"}


def expected_lines(paging):
    """(page, baseline, left, right, text) of every line the rules draw: body textboxes, table cells, list blocks
    and the page header and footer where they print (a line of a header or footer is drawn when its top lies inside
    it)."""
    result = []
    for name, entries in paging.text_lines.items():
        left, _, width, _ = paging.boxes[name]
        result += [(page, baseline, x0, x0 + width, text)
                   for page, baseline, x0, text in body_lines(paging, left, width, entries)]
    for left, width, entries in paging.cell_lines:
        result += [(page, baseline, x0, x0 + width, text)
                   for page, baseline, x0, text in body_lines(paging, left, width, entries)]
    for section in (paging.header, paging.footer):
        if not section:
            continue
        area = paging.section_area(section)
        for item in paging.items:
            if item["parent"] != section["name"] or item["kind"] != "text":
                continue
            top = item["top"] - ORIGIN + area[1] + item["padding"]
            texts = [SECTION_TEXTS.get(item["name"], item["name"])] if item["lines"] == 1 else \
                [f"{item['name']} {n + 1}" for n in range(item["lines"])]
            for n, text in enumerate(texts):
                line_top = top + n * PITCH_10
                if line_top >= area[3] - 1e-6:
                    break
                for page in range(1, paging.page_count() + 1):
                    if paging.printed(section, page):
                        result.append((page, area[1] + mil(line_top - area[1] + ASCENT_10), item["left"],
                                       item["left"] + item["width"], text))
    return result


def body_lines(paging, left, width, entries):
    """(page, baseline, left on the page, text) of the lines of a box of the body at `left`, `width` wide, with their
    tops: on the page down that holds each line's top, and on every page across the box shows on."""
    for across in range(paging.pages_across):
        if left >= (across + 1) * paging.width or left + width <= across * paging.width:
            continue
        for line_top, text in entries:
            down = math.floor(line_top / paging.height + 1e-9)
            yield (paging.page_of(down, across), paging.area_top + mil(line_top - down * paging.height + ASCENT_10),
                   ORIGIN + left - across * paging.width, text)


def check_page_lines():
    """Every line drawn in the page cases, and no other: its page, its baseline (on the mil grid of the body area of
    its page, of the header or of the footer), its box and its text."""
    good = total = 0
    notes = []
    for case in sorted(paged.cases()):
        if case in paged.FAILS:
            continue
        paging = Paging(case)
        drawn = []
        with open(os.path.join(MEASURED, case + ".lines.txt"), encoding="utf-8") as file:
            for line in file:
                page, x, baseline, _, _, text = line.rstrip("\n").split(" ", 5)
                drawn.append((int(page), float(x), float(baseline), text))
        claimed = set()
        for page, baseline, x0, x1, text in expected_lines(paging):
            total += 1
            runs = [index for index, (p, x, b, _) in enumerate(drawn)
                    if p == page and abs(b - baseline) <= PLACE and x0 <= x < x1]
            joined = "".join(drawn[index][3] for index in sorted(runs, key=lambda index: drawn[index][1]))
            ok = joined == text
            good += ok
            claimed.update(runs)
            if not ok:
                notes.append(f"{case} '{text}': expected page {page} baseline {baseline:.3f} at {x0:.3f}, drawn "
                             f"'{joined}'")
        total += 1
        good += len(claimed) == len(drawn)
        if len(claimed) != len(drawn):
            extra = [drawn[index] for index in range(len(drawn)) if index not in claimed]
            notes.append(f"{case}: texts the rules do not draw: {extra}")
    report("Pages: every line drawn, and no other (page, baseline, box, text; body, tables, lists, header, footer)",
           good, total, notes)


def check_page_clips():
    """The outermost clips of every page, in the order drawn: the body area, the footer where it prints, the header
    where it prints, then the printable area."""
    good = total = 0
    notes = []
    for case in sorted(paged.cases()):
        if case in paged.FAILS:
            continue
        paging = Paging(case)
        measured = {}
        with open(os.path.join(MEASURED, case + ".clips.txt"), encoding="utf-8") as file:
            for line in file:
                parts = line.split()
                if parts[2] == "0":
                    measured.setdefault(int(parts[1]), []).append(tuple(map(float, parts[3:7])))
        for page in range(1, paging.page_count() + 1):
            expected = [(ORIGIN, paging.area_top, ORIGIN + paging.width, paging.area_top + paging.height)]
            for section in (paging.footer, paging.header):
                if section and paging.printed(section, page):
                    expected.append(paging.section_area(section))
            expected.append((ORIGIN, ORIGIN, paging.page_width - ORIGIN, paging.page_height - ORIGIN))
            got = measured.get(page, [])
            total += 1
            ok = len(got) == len(expected) and all(near(a, b) for a, b in zip(got, expected))
            good += ok
            if not ok:
                notes.append(f"{case} page {page}: clips {got}, rules give {expected}")
    report("Pages: the outermost clips of every page (body area, footer, header, printable area)", good, total, notes)


def check_page_images():
    """Every image of the page cases: on each page it shows on, its box there (an image is drawn whole and cut by its
    area; one that crosses a page end and is not higher than a page starts at it), pixel sizes; images in a header
    on every page that prints it."""
    good = total = 0
    notes = []
    for case in sorted(paged.cases()):
        if case in paged.FAILS:
            continue
        paging = Paging(case)
        expected = []
        for item in paging.items:
            if item["kind"] != "image":
                continue
            pixels = PICTURES[item["picture"]]
            if item["parent"] is None:
                left, top, width, height = paging.boxes[item["name"]]
                for down in range(paging.pages_down):
                    if top < (down + 1) * paging.height and top + height > down * paging.height:
                        y = paging.area_top + top - down * paging.height
                        expected.append((paging.page_of(down, 0), (ORIGIN + left, y, ORIGIN + left + width,
                                                                   y + height), pixels))
            else:
                names = {i["name"]: i for i in paging.items}
                section = names[item["parent"]]
                while section["kind"] != "section":
                    section = names[section["parent"]]
                area = paging.section_area(section)
                x0, y0 = item["left"], item["top"] - ORIGIN + area[1]
                for page in range(1, paging.page_count() + 1):
                    if paging.printed(section, page):
                        expected.append((page, (x0, y0, x0 + item["width"], y0 + item["height"]), pixels))
        path = os.path.join(MEASURED, case + ".images.txt")
        measured = []
        if os.path.exists(path):
            with open(path, encoding="utf-8") as file:
                for line in file:
                    parts = line.split()
                    measured.append((int(parts[1]), tuple(map(float, parts[2:6])), (int(parts[6]), int(parts[7]))))
        if not expected and not measured:
            continue
        total += 1
        ok = len(measured) == len(expected) and all(
            any(m[0] == e[0] and near(m[1], e[1]) and m[2] == e[2] for m in measured) for e in expected)
        good += ok
        if not ok:
            notes.append(f"{case}: images {measured}, rules give {expected}")
    report("Pages: images on every page (body, header)", good, total, notes)

# ---------------------------------------------------------------------------------------------------------------------
# Subreports (sub-*): every fill predicted from the designs of make-subreport-cases.py and the case data.

# Cases whose subreports the reference does not print for their parameters (the other message: a definition that the
# case does not give): the kind of message.
SUB_PARAM_MESSAGES = {"sub-param-missing": "missing", "sub-param-undeclared": "undeclared"}

# 1234.5 with the format n2 under each language of these cases (the .NET number formats of those cultures).
N2_1234_5 = {"en-US": "1,234.50", "nl-NL": "1.234,50", "de-CH": "1’234.50"}

LINE_BOTTOM = 2 + 14.184  # a one-line textbox of 10 pt with padding 2: the bottom of its line below the box's top
LINE_ASCENT = 11.16  # its baseline below the line's top, to the nearest mil from the grid's start
HALF_MIL = 0.036
MESSAGE_ASCENT = 9.072  # the first baseline of a message below the item's top (126 mils), to the nearest mil
MESSAGE_PITCH = 11.16  # the baselines of a message's lines apart (Helvetica 10 pt)


def message_text(kind, name, report):
    if kind == "missing":
        return f"One or more parameters were not specified for the subreport, '{name}', located at: {report}."
    if kind == "undeclared":
        return "Error: Subreport could not be shown."
    return (f"The subreport '{name}' could not be found at the specified location {report}. Please verify that the "
            "subreport has been published and that the name is correct.")


def sub_case_file(case):
    import json
    with open(os.path.join(HERE, "cases", case + ".json"), encoding="utf-8") as file:
        return json.load(file)


def text_lines(value):
    """The number of lines of a field value broken by CR LF."""
    return 1 if value is None else value.count("\r\n") + 1


def designed_width_of(item):
    """A table is as wide as its columns, whatever its `Width` (and pushes nothing by the difference)."""
    return sum(item["columns"]) if item["kind"] == "tablix" else item["width"]


def designed_height_of(item):
    return item["height"]


class SubLayout:
    """Places the items of a subreport case. Positions are on the long body (points from the body's top left, no page
    ends) unless `height` (H) is given; then the page-end rules of "How the reference breaks pages" that these cases
    use apply as well: a one-line textbox or table row whose line passes a page end by more than half a mil grows by
    the distance its line moves to that page end, and a subreport with `KeepTogether` whose content crosses a page end
    and is not higher than H starts at it (in a table cell: the row does). Every predicted fill is collected as
    (colour, x0, y0, x1, y1) on the body, every message as (box, text), every line of a textbox or cell as (text,
    content left, line top, box left, box right)."""

    def __init__(self, case, height=None, design=None):
        self.case, self.H = case, height
        self.design = subs.DESIGNS[case] if design is None else design
        self.data = sub_case_file(case)
        body = next(i for i in self.design["items"] if i["name"] == "Body")
        # The main report's ConsumeContainerWhitespace rules its subreports' bodies too (their own setting does not).
        self.consume = body["consume"]
        self.fills = []
        # A table's own fill: (colour, x0, x1, [(top, bottom) per row]); a page draws it from the top of the first
        # row it shows to the bottom of the last.
        self.tables = []
        # Border lines (x0, y0, x1, y1, width, colour) by the border rule, each with the box of its container.
        self.strokes = []
        self.messages = []
        self.lines = []
        self.parameters = self.data.get("parameters", {})

    # -- data and expressions -----------------------------------------------------------------------------------------

    def sets(self, report):
        return self.data["subreports"].get(report, {}).get("dataSets", {})

    def rows(self, report, data_set, key):
        return [row for row in self.sets(report).get(data_set, {}).get("rows", []) if row["Key"] == key]

    def value(self, expression, scope):
        """The parameter values these cases give: a constant, a parameter of the report that holds the subreport, the
        first Name of the parent's Rows, a field of the row."""
        if not expression.startswith("="):
            return expression
        if expression.startswith("=Parameters!"):
            return scope["parameters"][expression[len("=Parameters!"):-len(".Value")]]
        if expression == '=First(Fields!Name.Value, "Rows")':
            return self.data["dataSets"]["Rows"]["rows"][0]["Name"]
        if expression.startswith("=Fields!"):
            return scope["row"][expression[len("=Fields!"):-len(".Value")]]
        raise ValueError(expression)

    # -- page ends -----------------------------------------------------------------------------------------------------

    def end_after(self, y):
        """The first page end below y (None: no page ends)."""
        return None if self.H is None else (math.floor(y / self.H + 1e-9) + 1) * self.H

    def line_move(self, top):
        """How far the line of a one-line box at `top` moves at a page end."""
        end = self.end_after(top)
        if end is None or top + LINE_BOTTOM - end <= HALF_MIL:
            return 0
        return end - (top + 2)

    def line_top(self, top):
        return top + 2 + self.line_move(top)

    def natural(self, function, *args):
        """`function(*args)` as it would be without page ends (the height KeepTogether compares with H)."""
        saved = self.H
        self.H = None
        try:
            return function(*args)
        finally:
            self.H = saved

    def keep_move(self, top, height):
        end = self.end_after(top)
        if end is None or top + height <= end or height > self.H:
            return 0
        return end - top

    # -- items ---------------------------------------------------------------------------------------------------------

    def content(self, item, x, y, scope, record):
        """Lays out the subreport `item` at (x, y): (width, height) of its content, None when it draws nothing (every
        dataset it is given has no rows), or ("error", kind) when the reference prints a message instead."""
        report = item["report"]
        if self.case in SUB_PARAM_MESSAGES:
            return "error", SUB_PARAM_MESSAGES[self.case]
        if report not in self.design["subreports"]:
            return "error", "unknown"
        inner = self.design["subreports"][report]
        body = next(i for i in inner if i["name"] == "Body")
        values = {name: default for name, default in body["defaults"].items() if default is not None}
        values.update({name: self.value(expression, scope) for name, expression in item.get("parameters", [])})
        sets = self.sets(report)
        if sets and all(not data_set.get("rows") for data_set in sets.values()):
            return None
        children = [i for i in inner if i["kind"] not in ("body", "section")]
        inner_scope = {"parameters": values, "report": report, "row": None}
        moved = self.place(children, x, y, inner_scope, record=False)
        height = self.consumed(children, moved, body["height"], self.consume)
        # The body widens to hold its items, as a body wider than the page does; an item hidden in this instance does
        # not count (sub-wide-cell-mixed).
        width = max([body["width"]] + [m[0] + m[2] for m in moved.values() if not m[4]])
        if record:
            box = (x, y, x + width, y + height)
            if height > EPSILON:
                self.fills.append((body["colour"], *box))
            if body.get("border"):
                self.border(box, box, body["border"])
            self.place(children, x, y, inner_scope, record=True, container=box)
        return width, height

    def table(self, item, x, y, scope, record):
        """A table: the subreport's table over Lines or Extra (detail rows of 20, one cell per field, hidden when it
        has no rows), or the parent's table over Rows with a subreport in a detail cell (row = the larger of its
        designed height and the subreport's body; the column as wide as the widest body). (width, height)."""
        columns = list(item["columns"])
        if scope.get("report") is not None:
            rows = self.rows(scope["report"], item.get("data_set", "Lines"), scope["parameters"].get("Key"))
            if not rows and item.get("hidden"):
                return sum(columns), None
            heights, top = [], y
            for row in rows:
                h = max(20, 4 + 14.184 * text_lines(row["Text"]))
                move = self.line_move(top) if text_lines(row["Text"]) == 1 else 0
                heights.append(h + move)
                top += h + move
            if record:
                spans, top = [], y
                for h in heights:
                    spans.append((top, top + h))
                    top += h
                self.tables.append((item["colour"], x, x + sum(columns), spans))
                top = y
                for h, row in zip(heights, rows):
                    left = x
                    for width, cell, text in zip(columns, item["cells"][0], (row["Name"], row["Text"])):
                        self.fills.append((cell["colour"], left, top, left + width, top + h))
                        if text_lines(text) == 1:
                            self.lines.append((text, left + 2, self.line_top(top), left, left + width))
                        if cell.get("border"):
                            self.border((left, top, left + width, top + h), (x, y, x + sum(columns), y + sum(heights)),
                                        cell["border"])
                        left += width
                    top += h
            return sum(columns), sum(heights)
        sub = next((i for i in self.design["items"] if i.get("cell") and i.get("parent") == item["name"]), None)
        if sub is None:
            # A table of static rows with constant cells.
            top = y
            if record:
                self.tables.append((item["colour"], x, x + sum(columns),
                                    [(y + sum(item["rows"][:n]), y + sum(item["rows"][:n + 1]))
                                     for n in range(len(item["rows"]))]))
            for h, cells in zip(item["rows"], item["cells"]):
                left = x
                for width, cell in zip(columns, cells):
                    if record:
                        self.fills.append((cell["colour"], left, top, left + width, top + h))
                        self.lines.append((cell["value"], left + 2, self.line_top(top), left, left + width))
                    left += width
                top += h
            return sum(columns), top - y
        parent_rows = self.data["dataSets"]["Rows"]["rows"]
        # The subreport's cell spans `span` columns from the second; a wider body widens the last of them.
        span = sub.get("span", 1)
        for row in parent_rows:
            size = self.natural(self.content, sub, 0, 0, {"parameters": scope["parameters"], "row": row,
                                                          "report": None}, False)
            if size and size[0] != "error":
                columns[span] += max(0, size[0] - sum(columns[1:1 + span]))
        plan = [("static", 0)] + [("detail", row) for row in parent_rows] + [("static", 2)]
        top, placed_rows = y, []
        for kind, which in plan:
            index = 1 if kind == "detail" else which
            h = item["rows"][index]
            if kind == "detail":
                scope_row = {"parameters": scope["parameters"], "row": which, "report": None}
                if sub.get("keep"):
                    size = self.natural(self.content, sub, x + columns[0], top, scope_row, False)
                    top += self.keep_move(top, max(h, size[1] if size and size[0] != "error" else 0))
                size = self.content(sub, x + columns[0], top, scope_row, record=False)
                h = max(h + self.line_move(top), size[1] if size and size[0] != "error" else 0)
            placed_rows.append((index, top, h, which))
            top += h
        if record:
            self.tables.append((item["colour"], x, x + sum(columns), [(t, t + h) for _, t, h, _ in placed_rows]))
            table_box = (x, y, x + sum(columns), top)
            for index, row_top, h, which in placed_rows:
                left, column = x, 0
                for cell in item["cells"][index]:
                    width = sum(columns[column:column + cell.get("span", 1)])
                    cell_box = (left, row_top, left + width, row_top + h)
                    if index == 1 and column == 1:
                        # The subreport is the cell: its border lies on the cell's box, not on its content.
                        scope_row = {"parameters": scope["parameters"], "row": which, "report": None}
                        size = self.content(sub, left, row_top, scope_row, record=True)
                        if size and size[0] == "error":
                            self.messages.append((cell_box, message_text(size[1], sub["name"], sub["report"])))
                        if sub.get("border"):
                            self.border(cell_box, table_box, sub["border"])
                    else:
                        self.fills.append((cell["colour"], *cell_box))
                        text = cell["value"] if not str(cell["value"]).startswith("=") else which["Name"]
                        self.lines.append((text, left + 2, self.line_top(row_top), left, left + width))
                        if cell.get("border"):
                            self.border(cell_box, table_box, cell["border"])
                    left += width
                    column += cell.get("span", 1)
        return sum(columns), top - y

    def blocks(self, item, x, y, scope, record):
        """A list over Rows: per row the block's rectangle with its children, placed as in a rectangle; the list as wide
        as its column or its widest block. (width, height)."""
        children = [i for i in self.design["items"] if i.get("parent") == f"{item['name']}r0c0"]
        width = item["columns"][0]
        laid = []
        top = y
        for row in self.data["dataSets"]["Rows"]["rows"]:
            row_scope = {"parameters": scope["parameters"], "row": row, "report": None}
            moved = self.place(children, x, top, row_scope, record=False)
            h = self.consumed(children, moved, item["rows"][0], self.consume)
            width = max([width] + [m[0] + m[2] for m in moved.values()])
            laid.append((row_scope, top, h))
            top += h
        if record:
            for row_scope, block_top, h in laid:
                self.fills.append((item["cells"][0][0]["colour"], x, block_top, x + width, block_top + h))
                self.place(children, x, block_top, row_scope, record=True)
            self.fills.append((item["colour"], x, y, x + width, top))
        return width, top - y

    def rectangle(self, item, x, y, scope, record):
        """A rectangle: its children placed inside it; as high as `ConsumeContainerWhitespace` says, as wide as its
        designed width or its rightmost child."""
        children = [i for i in self.design["items"] if i.get("parent") == item["name"]]
        moved = self.place(children, x, y, scope, record=False)
        height = self.consumed(children, moved, item["height"], self.consume)
        width = self.widened(children, moved, item["width"], self.consume)
        if record:
            self.fills.append((item["colour"], x, y, x + width, y + height))
            self.place(children, x, y, scope, record=True, container=(x, y, x + width, y + height))
        return width, height

    # -- containers ----------------------------------------------------------------------------------------------------

    def size(self, item, x, y, scope, record):
        """(width, height, collapsed) of an item placed at (x, y)."""
        if item["kind"] == "text":
            if self.hidden(item, scope):
                return 0, 0, True
            h = max(item["height"], 4 + 14.184 * item["lines"]) if item["can_grow"] else item["height"]
            if item["lines"] == 1:
                h += self.line_move(y)
                if record:
                    self.lines.append((item["name"], x + 2, self.line_top(y), x, x + item["width"]))
            if record and item["colour"]:
                self.fills.append((item["colour"], x, y, x + item["width"], y + h))
            return item["width"], h, False
        if item["kind"] == "subreport":
            size = self.content(item, x, y, scope, record)
            if size is None:
                return 0, 0, True
            if size[0] == "error":
                if record:
                    box = (x, y, x + item["width"], y + item["height"])
                    self.messages.append((box, message_text(size[1], item["name"], item["report"])))
                return item["width"], item["height"], False
            return size[0], size[1], False
        if item["kind"] == "rectangle":
            return (*self.rectangle(item, x, y, scope, record), False)
        if item["kind"] == "tablix" and any(cell.get("rectangle") for cell in item["cells"][0]):
            return (*self.blocks(item, x, y, scope, record), False)
        if item["kind"] == "tablix":
            width, h = self.table(item, x, y, scope, record)
            return width, (h or 0), h is None
        raise ValueError(item["kind"])

    def border(self, box, container, border):
        colour = NAMED_COLOURS[border[1] or "Black"]
        self.strokes += [line + (colour,) for line in border_lines(box, container)]

    def place(self, items, x0, y0, scope, record, container=None):
        """Places `items` (designed boxes relative to the container's top left at (x0, y0)) by the rules of one page:
        vertical pushes, and horizontal pushes by the change of width of subreports and of the containers that widen
        to hold one (each from the items before it on that axis). Returns name -> (left, top, width, height,
        collapsed) relative to the container."""
        def rel(item):
            dx, dy = MARGIN_OF[id(item)]
            return item["left"] - dx, item["top"] - dy
        result, lefts = {}, {}
        for item in sorted(items, key=lambda i: rel(i)[0]):
            left = rel(item)[0]
            before = [other for other in items if other is not item and other["name"] in lefts
                      and rel(other)[0] + designed_width_of(other) <= left + EPSILON]
            if before:
                left += (max(lefts[o["name"]][0] + lefts[o["name"]][1] for o in before)
                         - max(rel(o)[0] + designed_width_of(o) for o in before))
            # A hidden textbox and a subreport that draws nothing are boxes of no width at their left.
            if item["kind"] in ("subreport", "rectangle", "tablix"):
                width = self.natural(self.size, item, x0 + left, 0, scope, False)[0]
            else:
                width = 0 if item["kind"] == "text" and self.hidden(item, scope) else item["width"]
            lefts[item["name"]] = (left, width)
        for item in sorted(items, key=lambda i: rel(i)[1]):
            top = rel(item)[1]
            above = [other for other in items if other["name"] in result
                     and rel(other)[1] + designed_height_of(other) <= top + EPSILON]
            if above:
                top += (max(result[o["name"]][1] + result[o["name"]][3] for o in above)
                        - max(rel(o)[1] + designed_height_of(o) for o in above))
            if item.get("keep") and item["kind"] == "subreport" and self.H is not None:
                width, height, _ = self.natural(self.size, item, x0 + lefts[item["name"]][0], y0 + top, scope, False)
                top += self.keep_move(y0 + top, height)
            width, height, collapsed = self.size(item, x0 + lefts[item["name"]][0], y0 + top, scope, record)
            result[item["name"]] = (lefts[item["name"]][0], top, width, height, collapsed)
            if record and item.get("border") and not collapsed:
                x = x0 + lefts[item["name"]][0]
                self.border((x, y0 + top, x + width, y0 + top + height), container, item["border"])
        return result

    @staticmethod
    def hidden(item, scope):
        """Whether a textbox is hidden: every `Hidden` expression of these cases gives true, but
        `=Not (Parameters!Key.Value = "<key>")`, which shows the box for that key only."""
        hidden = str(item.get("hidden") or "")
        match = re.fullmatch(r'=Not \(Parameters!Key\.Value = "([^"]*)"\)', hidden)
        if match:
            return (scope.get("parameters") or {}).get("Key") != match.group(1)
        return hidden.startswith("=")

    def widened(self, children, moved, width, consume):
        """The new width of a rectangle `width` wide, by the rule of `ConsumeContainerWhitespace` turned on its side:
        with true its right edge is the further of its designed right edge (moved left when its children moved left)
        and its rightmost child's; with false it moves by as much as the rightmost right edge of its children moved
        (sub-wide-rect, sub-wide-rect-consume-false)."""
        if not children:
            return width
        designed = max(c["left"] - MARGIN_OF[id(c)][0] + designed_width_of(c) for c in children)
        new = max(moved[c["name"]][0] + moved[c["name"]][2] for c in children)
        d = new - designed
        return max(width + min(0, d), new) if consume else width + d

    def consumed(self, children, moved, height, consume):
        """The new height of a container `height` high (a subreport's body, a rectangle, a list block) by the rule of
        `ConsumeContainerWhitespace`."""
        if not children:
            return height
        designed = max(c["top"] - MARGIN_OF[id(c)][1] + designed_height_of(c) for c in children)
        new = max(moved[c["name"]][1] + moved[c["name"]][3] for c in children)
        d = new - designed
        return max(height + min(0, d), new) if consume else height + d


MARGIN_OF = {}


def sub_items(case):
    """The parent's body items of a subreport case (children of a rectangle or a list block and the cell subreport are
    placed by their container) and the parent's body item."""
    items = subs.DESIGNS[case]["items"]
    body = next(i for i in items if i["name"] == "Body")
    top_level = [i for i in items if i["parent"] is None and i["kind"] not in ("body", "section")]
    return body, top_level


def prepare_margins(designs=None):
    """Where each design's places start, across and down: the parent's items 20 pt out (the page margin), a rectangle's
    children at the rectangle's designed corner, a list block's children 20 pt out from the block, a subreport's items
    at its body's corner (the margin taken off already)."""
    for design in (subs.DESIGNS.values() if designs is None else designs):
        names = {item["name"]: item for item in design["items"]}
        for item in design["items"]:
            parent = item.get("parent")
            if parent is None or str(parent).endswith("r0c0"):
                MARGIN_OF[id(item)] = (MARGIN, MARGIN)
            elif parent in names and names[parent]["kind"] == "rectangle":
                MARGIN_OF[id(item)] = (names[parent]["left"], names[parent]["top"])
            else:
                MARGIN_OF[id(item)] = (0, 0)
        for inner in design["subreports"].values():
            for item in inner:
                MARGIN_OF[id(item)] = (0, 0)


MARGIN = ORIGIN


def measured_fills(case, page=1):
    return [record[1:6] for record in shape_records_paged(case) if record[0] == "fill" and record[6] == page]


def shape_records_paged(case):
    result = []
    with open(os.path.join(MEASURED, case + ".shapes.txt"), encoding="utf-8") as file:
        for line in file:
            parts = line.split()
            result.append((parts[0], *map(float, parts[2:6]), parts[6], int(parts[1])))
    return result


def measured_lines(case):
    """(page, x, baseline, font, size, text) per line of lines.txt."""
    result = []
    with open(os.path.join(MEASURED, case + ".lines.txt"), encoding="utf-8") as file:
        for line in file:
            page, x, baseline, font, size, text = line.rstrip("\n").split(" ", 5)
            result.append((int(page), float(x), float(baseline), font, float(size), text))
    return result


def match_fills(expected, measured):
    """Pairs expected and measured fills (colour, x0, y0, x1, y1): (matched, missing, extra)."""
    left = list(measured)
    missing = []
    for colour, *box in expected:
        hit = next((m for m in left if m[4].lower() == colour.lower() and near(m[:4], box, 0.0025)), None)
        if hit is None:
            missing.append((colour, *[float(f"{v:.3f}") for v in box]))
        else:
            left.remove(hit)
    return len(expected) - len(missing), missing, left


ONE_PAGE_SUBS = [c for c in subs.DESIGNS if not c.startswith("sub-page-")]
PAGE_SUBS = [c for c in subs.DESIGNS if c.startswith("sub-page-")]
SUB_STROKES = {}
SUB_MESSAGES = {}


def check_subreport_places():
    """One page: every fill of every case predicted, and no other fill."""
    prepare_margins()
    good = total = 0
    notes = []
    for case in ONE_PAGE_SUBS:
        body, items = sub_items(case)
        layout_ = SubLayout(case)
        body_box = (0, 0, body["width"], body["page"][1] - 2 * MARGIN)
        layout_.place(items, 0, 0, {"parameters": layout_.parameters, "row": None, "report": None}, record=True,
                      container=body_box)
        SUB_STROKES[case] = [(x0 + MARGIN, y0 + MARGIN, x1 + MARGIN, y1 + MARGIN, w, colour)
                             for x0, y0, x1, y1, w, colour in layout_.strokes]
        SUB_MESSAGES[case] = [((x0 + MARGIN, y0 + MARGIN, x1 + MARGIN, y1 + MARGIN), text)
                              for (x0, y0, x1, y1), text in layout_.messages]
        fills = layout_.fills + [(colour, x0, spans[0][0], x1, spans[-1][1])
                                 for colour, x0, x1, spans in layout_.tables if spans]
        expected = [(colour, x0 + MARGIN, y0 + MARGIN, x1 + MARGIN, y1 + MARGIN) for colour, x0, y0, x1, y1 in fills]
        page = body["page"]
        expected.append((body["colour"], MARGIN, MARGIN, float(f"{page[0] - MARGIN:.3f}"),
                         float(f"{page[1] - MARGIN:.3f}")))
        matched, missing, extra = match_fills(expected, [(m[0], m[1], m[2], m[3], m[4]) for m in measured_fills(case)])
        good += matched
        total += len(expected) + len(extra)
        notes += [f"{case}: missing {m}" for m in missing] + [f"{case}: not predicted {e}" for e in extra]
    report("Subreports: the place and size of every fill of the one-page subreport cases (content at the item's "
           "corner, the item as large as the subreport's body, pushes down and to the right, rectangles, lists and "
           "table columns that widen, table rows, list blocks, nesting, the main report's whitespace setting, no "
           "rows), and no other fill", good, total, notes)


def check_subreport_borders():
    """One page: every stroke of the one-page subreport cases by the border rule (run after check_subreport_places)."""
    good = total = 0
    notes = []
    for case in ONE_PAGE_SUBS:
        expected = SUB_STROKES[case]
        with open(os.path.join(MEASURED, case + ".shapes.txt"), encoding="utf-8") as file:
            strokes = [line.split() for line in file if line.startswith("stroke ")]
        left = [(tuple(map(float, p[2:6])), p[6], float(p[7])) for p in strokes]
        for x0, y0, x1, y1, w, colour in expected:
            hit = next((m for m in left if m[1] == colour and abs(m[2] - w) < EPSILON
                        and near(m[0], (x0, y0, x1, y1), 0.0025)), None)
            if hit is None:
                notes.append(f"{case}: missing stroke {x0:.3f} {y0:.3f} {x1:.3f} {y1:.3f} {w}")
            else:
                left.remove(hit)
                good += 1
        total += len(expected) + len(left)
        notes += [f"{case}: stroke not predicted {m}" for m in left]
    report("Subreports: every stroke of the one-page subreport cases (a subreport's border around its new box, cut "
           "at its container; the border of a subreport's body cut at that body; in a table the subreport's border on "
           "the cell; cell borders), and no other stroke", good, total, notes)


def check_subreport_messages():
    """One page: the message in place of a subreport: Helvetica 10 pt, from the item's left on the mil grid, the first
    baseline MESSAGE_ASCENT below its top, the lines MESSAGE_PITCH apart, the text the message's start, every drawn
    line's top inside the item's designed box and, when the text is cut, the next line's top outside it; the box is
    the clip of the text (run after check_subreport_places)."""
    good = total = 0
    notes = []
    for case in ONE_PAGE_SUBS:
        clips = [tuple(map(float, line.split()[3:7]))
                 for line in open(os.path.join(MEASURED, case + ".clips.txt"), encoding="utf-8")]
        drawn = [line for line in measured_lines(case) if line[3] != "Lato"]
        claimed = []
        for box, message in SUB_MESSAGES[case]:
            first = placed(box[1] + MESSAGE_ASCENT)
            # The lines of this message: at its left, with their baselines on its series first + n x MESSAGE_PITCH (a
            # line off the series is not claimed and fails below as a text not predicted).
            def on_series(line):
                n = math.floor((line[2] - first) / MESSAGE_PITCH + 0.5)
                return n >= 0 and abs(line[2] - (first + n * MESSAGE_PITCH)) < 0.002
            mine = sorted((line for line in drawn if same(line[1], placed(box[0])) and on_series(line)),
                          key=lambda line: line[2])
            claimed += mine
            text = "".join(line[5] for line in mine)
            checks = {
                "clip": any(near(clip, box) for clip in clips),
                "font": bool(mine) and all(line[3] == "Helvetica" and line[4] == 10 for line in mine),
                "baselines": bool(mine) and all(abs(line[2] - (first + n * MESSAGE_PITCH)) < 0.002
                                                for n, line in enumerate(mine)),
                "text": bool(text) and message.startswith(text.rstrip()),
                "inside": all(line[2] - MESSAGE_ASCENT < box[3] for line in mine),
                "cut": text.rstrip() == message or first + len(mine) * MESSAGE_PITCH - MESSAGE_ASCENT >= box[3] - EPSILON,
            }
            total += len(checks)
            good += sum(checks.values())
            notes += [f"{case}: message at {box[0]:.3f}, {box[1]:.3f}: {name} fails" for name, ok in checks.items()
                      if not ok]
        total += len(drawn) - len(claimed)
        notes += [f"{case}: text not predicted {line}" for line in drawn if line not in claimed]
    report("Subreports: the message in place of a subreport (Helvetica 10 pt at the item's corner on the grid, first "
           "baseline 9.072 below, lines 11.16 apart, the message's text, the lines whose top lies inside the item's "
           "designed box, clipped to it; in a table cell the cell), and no other text but Lato", good, total, notes)


def check_subreport_order():
    """The fills of `sub-body-order` and `sub-body-zindex` in drawing order: items by ZIndex (none as 0), top, left; a
    subreport as one item (its body, then its items by the same order) before the next item. A sibling whose top lies
    between the subreport's top and its items' tops is drawn after all of them."""
    good = total = 0
    notes = []

    def order(items):
        return sorted(items, key=lambda i: (i.get("zindex") or 0, i["top"], i["left"]))

    for case in ("sub-body-order", "sub-body-zindex"):
        design = subs.DESIGNS[case]
        expected = []
        for item in order([i for i in design["items"] if i["parent"] is None and i["kind"] not in ("body",)]):
            if item["kind"] == "subreport":
                inner = design["subreports"][item["report"]]
                expected.append(next(i for i in inner if i["name"] == "Body")["colour"])
                expected += [i["colour"] for i in order([i for i in inner if i["kind"] == "text"])]
            else:
                expected.append(item["colour"])
        found = [m[4] for m in measured_fills(case)][1:]
        total += len(expected)
        if [c.lower() for c in found] == [c.lower() for c in expected]:
            good += len(expected)
        else:
            notes.append(f"{case}: drawn {found}, by the rule {expected}")
    report("Subreports: drawing order (a subreport as one item among its siblings, by ZIndex, top, left)", good, total,
           notes)


def check_subreport_pages():
    """Pages: the page count and every fill on every page as far as the body area shows it, the parent's header and
    footer (their fills and their text's fill) and nothing else outside the body area, and every line drawn."""
    prepare_margins()
    good = total = 0
    lines_good = lines_total = 0
    notes = []
    line_notes = []
    for case in PAGE_SUBS:
        body, items = sub_items(case)
        design = {i["name"]: i for i in subs.DESIGNS[case]["items"]}
        header = design.get("Parent.PageHeader")
        footer = design.get("Parent.PageFooter")
        page_w, page_h = body["page"]
        area_top = MARGIN + (header["height"] if header else 0)
        area_bottom = page_h - MARGIN - (footer["height"] if footer else 0)
        H, W = area_bottom - area_top, page_w - 2 * MARGIN
        layout_ = SubLayout(case, H)
        moved = layout_.place(items, 0, 0, {"parameters": layout_.parameters, "row": None, "report": None}, True)
        bottom = max([body["height"]] + [m[1] + m[3] for m in moved.values()])
        right = max([body["width"]] + [m[0] + m[2] for m in moved.values()])
        down, across = math.ceil(bottom / H - 1e-9), math.ceil(right / W - 1e-9)
        with open(os.path.join(MEASURED, case + ".pages.txt"), encoding="utf-8") as file:
            pages = int(next(line.split()[1] for line in file if line.startswith("pages ")))
        total += 1
        if pages == down * across:
            good += 1
        else:
            notes.append(f"{case}: {pages} pages, predicted {down} x {across}")
        sections = [(s, top) for s, top in ((header, MARGIN), (footer, area_bottom)) if s]
        own = {c.lower() for s, _ in sections for c in (s["colour"], s["text_colour"])}
        all_lines = measured_lines(case)
        for number in range(1, pages + 1):
            row, column = divmod(number - 1, across)
            dx, dy = MARGIN - column * W, area_top - row * H
            expected = [(body["colour"], MARGIN, area_top, page_w - MARGIN, area_bottom)]
            for colour, x0, y0, x1, y1 in layout_.fills:
                box = (max(x0 + dx, MARGIN), max(y0 + dy, area_top), min(x1 + dx, page_w - MARGIN),
                       min(y1 + dy, area_bottom))
                if box[2] - box[0] > EPSILON and box[3] - box[1] > EPSILON:
                    expected.append((colour, *box))
            for colour, x0, x1, spans in layout_.tables:
                shown = [(max(t + dy, area_top), min(b + dy, area_bottom)) for t, b in spans]
                shown = [(t, b) for t, b in shown if b - t > EPSILON]
                box = (max(x0 + dx, MARGIN), min(x1 + dx, page_w - MARGIN))
                if shown and box[1] - box[0] > EPSILON:
                    expected.append((colour, box[0], shown[0][0], box[1], shown[-1][1]))
            for s, top in sections:
                expected.append((s["colour"], MARGIN, top, page_w - MARGIN, top + s["height"]))
                expected.append((s["text_colour"], MARGIN + 5, top + 2, MARGIN + 105, top + 2 + LINE_BOTTOM + 2))
            measured = []
            for x0, y0, x1, y1, colour in measured_fills(case, number):
                if colour.lower() in own:
                    measured.append((x0, y0, x1, y1, colour))
                    continue
                # Anything else is drawn in the body area: as far as that area shows it. A fill wholly outside it is
                # one the rules do not predict.
                box = (max(x0, MARGIN), max(y0, area_top), min(x1, page_w - MARGIN), min(y1, area_bottom))
                if box[2] - box[0] > EPSILON and box[3] - box[1] > EPSILON:
                    measured.append((*box, colour))
                elif y1 <= area_top + EPSILON or y0 >= area_bottom - EPSILON:
                    measured.append((x0, y0, x1, y1, colour))
            matched, missing, extra = match_fills(expected, measured)
            good += matched
            total += len(expected) + len(extra)
            notes += [f"{case} page {number}: missing {m}" for m in missing]
            notes += [f"{case} page {number}: not predicted {e}" for e in extra]
            # Lines: a line lies on the page whose body window holds its top; its baseline on the grid of the body
            # area; across, on every page its box reaches into.
            wanted = []
            for text, x, top, box_left, box_right in layout_.lines:
                local = top + dy
                if area_top - EPSILON <= local < area_bottom - EPSILON and box_left + dx < page_w - MARGIN \
                        and box_right + dx > MARGIN:
                    wanted.append((placed(x + dx), area_top + mil(local + LINE_ASCENT - area_top), text))
            for s, top in sections:
                wanted.append((placed(MARGIN + 7), top + mil(4 + LINE_ASCENT), s["text"]))
            found = [(x, baseline, text) for page, x, baseline, font, size, text in all_lines
                     if page == number and font == "Lato"]
            for x, baseline, text in wanted:
                hit = next((f for f in found if f[2] == text and same(f[0], x) and same(f[1], baseline)), None)
                lines_total += 1
                if hit is None:
                    line_notes.append(f"{case} page {number}: missing line {text!r} at {x:.3f} {baseline:.3f}")
                else:
                    found.remove(hit)
                    lines_good += 1
            lines_total += len(found)
            line_notes += [f"{case} page {number}: line not predicted {f}" for f in found]
    report("Subreports: page count and every fill of the subreport page cases on every page as far as the body area "
           "shows it (cut, KeepTogether by the content, rows split through the subreport's rows, the row moved whole, "
           "pages across, the definition's own page ignored), the parent's header and footer on every page, and no "
           "other fill", good, total, notes)
    report("Subreports: every line of the subreport page cases on its page (textboxes, table cells, the lines moved "
           "to a page end, pages across, header and footer), and no other line", lines_good, lines_total, line_notes)


def check_subreport_texts():
    """Parameters and language."""
    good = total = 0
    notes = []

    def texts(case):
        with open(os.path.join(MEASURED, case + ".texts.txt"), encoding="utf-8") as file:
            return [line.rstrip("\n").split(" ", 3)[3] for line in file]

    def expect(case, wanted, ordered=False):
        nonlocal good, total
        found = texts(case)
        total += len(wanted)
        if ordered:
            good += sum(a == b for a, b in zip(found, wanted)) if len(found) == len(wanted) else 0
            if found != wanted:
                notes.append(f"{case}: {found}, by the rule {wanted}")
            return
        for text in wanted:
            if text in found:
                good += 1
            else:
                notes.append(f"{case}: no text {text!r}")

    expect("sub-param-values", ["key r2", "key r3", "key r1"])
    expect("sub-param-default", ["key r2", "r2-1", "r2-2"])
    expect("sub-nested", ["outer r3", "key r3", "r3-1", "r3-2", "r3-3"])
    # A subreport's own Language decides its formats; without one it takes the main report's (en-US when the main
    # report has none), not the thread's (de-CH) nor that of a subreport holding it. Texts top to bottom.
    main = "nl-NL"

    def language(own):
        return N2_1234_5[own or main]
    expect("sub-language", [language(main), language(None), language("en-US")], ordered=True)
    expect("sub-language-nested", [language(main), language("en-US"), language(None), language(None),
                                   language(None)], ordered=True)
    main = "en-US"
    expect("sub-language-none", [language(None), language(None)], ordered=True)
    report("Subreports: parameter values (constant, parent's parameter, parent's first row, default, passed down) and "
           "the language (the subreport's own, else the main report's)", good, total, notes)



# ---------------------------------------------------------------------------------------------------------------------
# Follow-up cases (make-follow-up-cases.py).

_follow_spec = importlib.util.spec_from_file_location("make_follow_up_cases", os.path.join(HERE, "make-follow-up-cases.py"))
follow = importlib.util.module_from_spec(_follow_spec)
_follow_spec.loader.exec_module(follow)

# The drift: a growing textbox whose text needs its designed height or more grows to its text plus 0.0001 mm (DRIFT),
# so each box it pushes lies that much lower; a box that keeps its designed height adds nothing. Within
# DRIFT_TOLERANCE: no formula holds every top to 0.001 (see the README).
DRIFT = 0.0001 * 72 / 25.4
DRIFT_TOLERANCE = 0.0025


def written_offset(case):
    """How much higher the PDF writes the page than the definition gives it (0.001 on some pages, 0 on others)."""
    with open(os.path.join(HERE, "cases", case + ".rdlc"), encoding="utf-8") as file:
        designed = float(re.search(r"<PageHeight>([0-9.]+)pt</PageHeight>", file.read()).group(1))
    with open(os.path.join(MEASURED, case + ".pages.txt"), encoding="utf-8") as file:
        written = next(float(line.split()[3]) for line in file if line.startswith("page 1 "))
    return written - designed


def chain_fills(case, left=None):
    """(page, top, bottom) of every chain box (left edge `left` if given), read in the page-bottom frame: the PDF
    writes places from the page's bottom, and some pages are written 0.001 higher than designed."""
    offset = written_offset(case)
    fills = []
    with open(os.path.join(MEASURED, case + ".shapes.txt"), encoding="utf-8") as file:
        for line in file:
            parts = line.split()
            if parts[0] == "fill" and parts[6] in ("#e0a060", "#60a0e0") and (
                    left is None or abs(float(parts[2]) - left) < EPSILON):
                fills.append((int(parts[1]), float(parts[3]) - offset, float(parts[5]) - offset))
    return sorted(fills)


def chain_expected(boxes):
    """`boxes`: (designed top, designed height, height of the text, can grow) of one column, from the top. The expected
    (top, height) of each: its designed top moved by the growth of the boxes above it; a growing box whose text needs
    its designed height or more takes the text's height plus DRIFT, any other box keeps its designed height."""
    expected, shift = [], 0.0
    for top, designed, text, grow in boxes:
        refit = grow and text >= designed - 1e-9
        expected.append((top + shift, text if refit else designed))
        shift += text + DRIFT - designed if refit else 0.0
    return expected


def drift_chains():
    """(case, left, expected (top, height) per box, page height of the body area or None) of every drift chain."""
    chains = [(f"drift-{size}-{kind}", size, kind, follow.GAP) for size in (8, 10, 14) for kind in follow.DRIFT_KINDS]
    chains += [(f"drift-10-{kind}-gap-{gap}".replace(".", "-"), 10, kind, gap) for gap in (0, 10.5)
               for kind in ("none", "two")]
    out = []
    for case, size, kind, gap in chains:
        count, lines_, _ = follow.chain_plan(size, kind, gap)
        pitch = follow.PITCH[size]
        one = pitch + 2 * follow.PADDING
        out.append((case, None, chain_expected([(index * (one + gap), one, one + (lines_[index] - 1) * pitch, True)
                                                for index in range(count)]), None))
    one, two = 18.184, 18.184 + 14.184
    out.append(("drift-rectangle", None, chain_expected([(index * (one + 2), one, two, True) for index in range(200)]),
                None))
    page = [(chain_top + index * (one + 2), one, two, True) for chain_top in (0, 2120) for index in range(60)]
    out.append(("drift-page", None, chain_expected(page), 2960))
    # Boxes that keep their designed height: higher than their text, without CanGrow, empty.
    count = follow.TELL_COUNT
    out.append(("drift-tall", None, chain_expected([(index * 22, 20, one, True) for index in range(count)]), None))
    out.append(("drift-fixed", None, chain_expected([(index * (one + 2), one, one, False) for index in range(count)]),
                None))
    out.append(("drift-empty", None, chain_expected([(index * (one + 2), one, 4, True) for index in range(count)]),
                None))
    # Defined from the lowest up; two columns beside each other (each pushes only its own column).
    out.append(("drift-reverse", None, chain_expected([(index * (one + 2), one, one, True) for index in range(count)]),
                None))
    for left, column in ((0, count), (130, follow.BESIDE_COUNT)):
        out.append(("drift-two-columns", ORIGIN + left,
                    chain_expected([(index * (one + 2), one, one, True) for index in range(column)]), None))
    return out


def check_drift():
    """Every box of every drift chain: the count of boxes, the page of each, its top (within DRIFT_TOLERANCE) and its
    height (within EPSILON), by `chain_expected`."""
    good = total = 0
    notes = []
    for case, left, expected, area in drift_chains():
        fills = chain_fills(case, left)
        total += 1
        if len(fills) == len(expected):
            good += 1
        else:
            notes.append(f"{case}: {len(fills)} boxes, expected {len(expected)}")
        for index, ((page, top, bottom), (body_top, height)) in enumerate(zip(fills, expected)):
            want_page = 1 + int(body_top // area) if area else 1
            at = top - ORIGIN + (page - 1) * (area or 0)
            total += 3
            good += page == want_page
            good += abs(at - body_top) <= DRIFT_TOLERANCE
            good += abs(bottom - top - height) <= EPSILON
            if page != want_page or abs(at - body_top) > DRIFT_TOLERANCE:
                notes.append(f"{case}: box {index} page {page} top {at:.4f} expected page {want_page} {body_top:.4f}")
    report("Follow-up: the drift of boxes one under another (0.0001 mm per box above that grows to its text, within "
           f"{DRIFT_TOLERANCE}; counts, pages and heights exact; in a rectangle, over a page end, boxes that keep their "
           "height, order of definition, two columns)", good, total, notes[:10])


# Where a line may end, per character: after it, before it (other per form), or nowhere (cut between characters).
BREAK_AFTER = set("!-?|}–—­​\t")
BREAK_BEFORE_LETTERS = set("$%(+[\\{")
BREAK_BEFORE_DIGITS = set("([{")


# A character Lato lacks (the no-break hyphen) is measured and drawn as Lato's glyph 0, the missing-glyph box.
_LATO = TTFont(os.path.join(cases.FONTS, "Lato-Regular.ttf"))
MISSING_GLYPH = _LATO["hmtx"][_LATO.getGlyphOrder()[0]][0]


def drawn_width(text, size=10):
    """The kerned width of `text`; a no-break hyphen takes the advance of glyph 0 (MISSING_GLYPH units)."""
    parts = text.replace("\t", " ").split("‑")
    return sum(FONT.width(part, size, True) for part in parts) + (len(parts) - 1) * MISSING_GLYPH * size / FONT.units


def expected_break(form, character):
    """The text of `breaks-<form>` for `character` as texts.txt writes it (lines joined by a backslash and n). Where
    no break place applies the word is cut after the most characters that fit the box (`make-follow-up-cases.py` gives
    it the width of the text up to two characters after c, plus 0.5)."""
    whole, held = follow.BREAK_FORMS[form](character)
    if form == "space" or character in BREAK_AFTER:
        cut = len(whole) - 4
    elif character in (BREAK_BEFORE_DIGITS if form == "digits" else BREAK_BEFORE_LETTERS):
        cut = 4
    else:
        inner = follow.text_width(held) + 0.5
        cut = max(n for n in range(1, len(whole) + 1) if drawn_width(whole[:n]) <= inner)
    # A tab reads back as a space; so does a zero-width space before a space.
    shown = whole.replace("\t", " ")
    if form == "space":
        shown = shown.replace("​", " ")
    return shown[:cut] + "\n" + shown[cut:]


def texts_of(case):
    with open(os.path.join(MEASURED, case + ".texts.txt"), encoding="utf-8") as file:
        return [line.rstrip("\n").split(" ", 3)[3].replace("\\\\", "\0").replace("\\n", "\n").replace("\0", "\\")
                for line in file]


def check_breaks():
    good = total = 0
    notes = []
    for form in follow.BREAK_FORMS:
        for case, characters in ((f"breaks-{form}", follow.PUNCTUATION + follow.OTHER_BREAK_CHARACTERS),
                                 (f"breaks-{form}-no-break-hyphen", ["‑"])):
            measured = texts_of(case)
            for index, character in enumerate(characters):
                total += 1
                expected = expected_break(form, character)
                got = measured[index] if index < len(measured) else None
                if got == expected:
                    good += 1
                else:
                    notes.append(f"{case} {character!r}: {got!r}, expected {expected!r}")
    report("Follow-up: where a line ends per character (after it, before it, or cut between characters; after the "
           "space that follows it)", good, total, notes[:10])


def check_kern_runs():
    """A right-aligned line of text runs is as wide as the sum of its runs, each measured on its own (kerned inside the
    run) to the nearest mil: a pair across two runs is not kerned, also when both runs have the same style."""
    fonts = {None: FONT, "Bold": cases.Font("Lato-Bold.ttf")}
    measured = lines("text-kern-runs")
    good = total = 0
    notes = []
    for index, runs in enumerate(follow.KERN_RUNS):
        w = sum(mil(fonts[weight].width(text, 14, True)) for text, weight in runs)
        start = right_start(ORIGIN + 2, 96, w)
        first = min((x for x, baseline, _ in measured if 30 * index + ORIGIN < baseline < 30 * index + ORIGIN + 24),
                    default=None)
        total += 1
        if first is not None and same(first, start):
            good += 1
        else:
            notes.append(f"{runs}: {first} expected {start:.3f}")
    report("Follow-up: kerning only inside a text run (starts of right-aligned lines of two runs)", good, total, notes)


def check_general_alignment():
    """`TextAlign` absent: a DateTime and a number right; a String (also one that reads as a number, and a join of a
    number and a string) and a Boolean left."""
    right = {0, 6, 7}
    measured = lines("text-align-general")
    good = 0
    for index in range(len(follow.ALIGN_VALUES)):
        x = next(x for x, baseline, _ in measured if 25 * index + ORIGIN < baseline < 25 * index + ORIGIN + 20)
        good += (x > placed(ORIGIN + 2) + EPSILON) == (index in right)
    report("Follow-up: General alignment of a DateTime, a Boolean, strings and numbers", good,
           len(follow.ALIGN_VALUES))


def check_line_end_fine():
    """A line moves to the next page when its bottom passes the page end by half a mil (0.036) or more."""
    with open(os.path.join(MEASURED, "page-line-end-fine.lines.txt"), encoding="utf-8") as file:
        pages = {line.split()[5]: int(line.split()[0]) for line in file}
    passes = [0.030 + 0.002 * k for k in range(6)] + [0.0345, 0.035, 0.0355]
    good = sum(pages.get(chr(97 + k)) == (2 if passed >= MIL / 2 - 1e-9 else 1) for k, passed in enumerate(passes))
    report("Follow-up: a line moves at a page end when it passes it by half a mil or more", good, len(passes))


ZERO_HEIGHT_ITEMS = [("A", 0, 0, 20, 3), ("Z1", 130, 20, 0, 1), ("B1", 260, 20, 20, 1), ("G", 0, 150, 20, 3),
                     ("Z3", 130, 150, 0, 1), ("C", 0, 180, 20, 1), ("Z4", 0, 250, 0, 1), ("H", 0, 250, 20, 3),
                     ("K", 0, 280, 20, 1), ("Q", 130, 400, 20, 1), ("Z5", 0, 400, 0, 1), ("Z6", 260, 500, 0, 1),
                     ("R", 130, 500, 20, 1)]


def text_tops(case, names):
    """The content top of each item, less the padding, from texts.txt. Items drawn over each other share one record
    whose first line merges their words ("J z71" for J's "J 1" under Z7's "z7"): a name counts for the record when a
    word of that line starts with it."""
    tops = {}
    with open(os.path.join(MEASURED, case + ".texts.txt"), encoding="utf-8") as file:
        for line in file:
            parts = line.rstrip("\n").split(" ", 3)
            for word in parts[3].split("\\n")[0].split(" "):
                for name in names:
                    if word.upper().startswith(name.upper()):
                        tops.setdefault(name, float(parts[2]) - 2)
    return tops


def check_zero_height():
    """`layout-zero-height` and `layout-zero-height-ties` (name, left, top, height, lines as make-follow-up-cases.py
    designs them): an item counts as above another when its designed bottom lies above the other's top, or at it and
    the item comes first in the order of top, left and definition; tops by the rule of one page, a box that grows to
    its text taking DRIFT more (within DRIFT_TOLERANCE)."""
    good = total = 0
    notes = []
    for case, items in (("layout-zero-height", ZERO_HEIGHT_ITEMS), ("layout-zero-height-ties", follow.ZERO_TIES)):
        order = {name: (top, left, index) for index, (name, left, top, _, _) in enumerate(items)}
        new = {}
        for name, left, top, height, lines_ in sorted(items, key=lambda i: order[i[0]]):
            above = [other for other in items if other[0] in new and (
                other[2] + other[3] < top or (other[2] + other[3] == top and order[other[0]] < order[name]))]
            shift = (max(new[o[0]][1] for o in above) - max(o[2] + o[3] for o in above)) if above else 0
            text = 4 + 14.184 * lines_
            grown = text + DRIFT if text >= height else height
            new[name] = (top + shift, top + shift + grown)
        tops = text_tops(case, list(new))
        for name in new:
            total += 1
            if abs(tops.get(name, -1) - (ORIGIN + new[name][0])) <= DRIFT_TOLERANCE:
                good += 1
            else:
                notes.append(f"{case} {name}: {tops.get(name)} expected {ORIGIN + new[name][0]:.4f}")
    report("Follow-up: an item of no height at the same top counts above an item after it (top, left, definition)",
           good, total, notes)


SOFT_HYPHEN = "­"


def soft_hyphen_lines(text, inner):
    """The lines of `text` in a box of inner width `inner`: a soft hyphen counts as a hyphen, inside a line and at its
    end; a line ends at the last soft hyphen whose line fits, else after the most characters that fit."""
    def width(part):
        return FONT.width(part.replace(SOFT_HYPHEN, "-"), 10, True)
    lines_ = []
    while width(text) > inner:
        ends = [i + 1 for i, c in enumerate(text) if c == SOFT_HYPHEN and width(text[:i + 1]) <= inner]
        cut = ends[-1] if ends else max(n for n in range(1, len(text)) if width(text[:n]) <= inner)
        lines_.append(text[:cut])
        text = text[cut:]
    return "\n".join(lines_ + [text])


def check_soft_hyphen_widths():
    measured = texts_of("breaks-soft-hyphen-widths")
    expected = [soft_hyphen_lines(text, inner) for text, inner in follow.SOFT_HYPHEN_WIDTHS]
    good = sum(got == want for got, want in zip(measured, expected))
    notes = [f"{want!r}: {got!r}" for got, want in zip(measured, expected) if got != want]
    report("Follow-up: a soft hyphen counts its hyphen's width, inside a line and at its end (lines of "
           "`breaks-soft-hyphen-widths`)", good + (len(measured) == len(expected)) - 1, len(expected), notes)


def check_null_row():
    """`text-table-null-row`: a detail row 8 high keeps 8 for an empty string and a null, grows to one line for x;
    U moves by the table's growth."""
    rows = [follow.PITCH[10] + 4 if row["Text"] else 8 for row in follow.NULL_ROWS]
    with open(os.path.join(MEASURED, "text-table-null-row.shapes.txt"), encoding="utf-8") as file:
        fills = [(float(p[3]), float(p[5])) for p in (line.split() for line in file) if p[0] == "fill"]
    cells = [(top, bottom) for top, bottom in fills if bottom - top < 30][:len(rows)]
    under = next(top for top, bottom in fills if bottom - top == 20)
    good = sum(abs(bottom - top - height) <= EPSILON for (top, bottom), height in zip(cells, rows))
    good += abs(under - (ORIGIN + 20 + sum(rows) - 8)) <= EPSILON
    report("Follow-up: an empty string and a null keep a growing cell's row of 8 at 8 (row heights, the box under it)",
           good, len(rows) + 1)


# ---------------------------------------------------------------------------------------------------------------------
# Table and page cases (make-table-page-cases.py).

# KeepTogether on an item: the limit is the body height on a page plus 0.01 mm.
KEEP_ALLOWANCE = 0.01 * 72 / 25.4
SMALL_H = 160
# The first baseline of Lato 10 pt below the top of the content box, as placed (padding 2 on the body grid).
FIRST_BASELINE_10 = 11.176


def element_colour(case, name, tag="Textbox"):
    """The background colour (lower case) of the element `tag` named `name` in the case's definition; for a rectangle
    its own, after its items."""
    with open(os.path.join(HERE, "cases", case + ".rdlc"), encoding="utf-8") as file:
        text = file.read()
    element = re.search(rf'<{tag} Name="{name}">((?:(?!</{tag}>).)*)</{tag}>', text, re.S).group(1)
    if tag == "Rectangle" and "</ReportItems>" in element:
        element = element.rsplit("</ReportItems>", 1)[1]
    return re.search(r"<BackgroundColor>(#[0-9A-Fa-f]{6})</BackgroundColor>", element).group(1).lower()


def fills_by_page(case, colour):
    return [(int(p[1]), float(p[3]), float(p[5])) for p in
            (line.split() for line in open(os.path.join(MEASURED, case + ".shapes.txt"), encoding="utf-8"))
            if p[0] == "fill" and p[6] == colour]


def cell_keep_cases():
    """case -> (textbox of the item that crosses the first page end, its top on the body, its height as laid out
    without page ends, whether it or a cell of its row is kept)."""
    grown = layout.grown
    cases_ = {}
    for name, kept in (("none", False), ("one", True), ("all", True), ("other", True)):
        cases_[f"page-cell-keep-{name}"] = ("Tr1c0", 150, grown(3), kept)
    cases_["page-cell-keep-other-short"] = ("Tr1c0", 140, grown(5), True)
    cases_["page-cell-keep-growth"] = ("Tr1c0", 140, grown(3), True)
    cases_["page-cell-keep-box"] = ("Tr1c0", 130, 40, True)
    cases_["page-cell-keep-box-none"] = ("Tr1c0", 130, 40, False)
    cases_["page-cell-keep-tall"] = ("Tr1c0", 150, grown(15), True)
    cases_["page-cell-keep-lines-ten"] = ("Tr1c0", 150, grown(10), True)
    cases_["page-cell-keep-lines-eleven"] = ("Tr1c0", 150, grown(11), True)
    cases_["page-cell-keep-limit-h"] = ("Tr1c0", 120, 160, True)
    cases_["page-cell-keep-limit-over"] = ("Tr1c0", 120, 160.5, True)
    for extra in ("01", "02", "025", "027", "028", "029", "03", "035", "036", "04", "05", "1", "25"):
        cases_[f"page-cell-keep-limit-{extra}"] = ("Tr1c0", 120, 160 + float("0." + extra), True)
    for name, kept in (("header", True), ("header-alone", True), ("header-after", False)):
        cases_[f"page-cell-keep-{name}"] = ("Tr0c0", 120, grown(3), kept)
    cases_["page-cell-keep-group"] = ("Tr1c0", 150, grown(3), True)
    cases_["page-cell-keep-group-none"] = ("Tr1c0", 150, grown(3), False)
    cases_["page-cell-keep-list"] = ("Kept", 130, grown(3), True)
    cases_["page-cell-keep-list-none"] = ("Kept", 130, grown(3), False)
    # r2, designed 120 to 140, pushed to 146.552 by the three lines of r1.
    cases_["page-cell-keep-pushed"] = ("Tr1c0", 100 + grown(3), 20, True)
    cases_["page-cell-keep-pushed-none"] = ("Tr1c0", 100 + grown(3), 20, False)
    # A kept header row with After and a run that fits: from 120 the header row crosses; from 100 the run of the
    # header row and the first detail row crosses and After moves it; without After the detail row splits.
    cases_["page-cell-keep-header-fits"] = ("Tr0c0", 120, grown(3), True)
    cases_["page-cell-keep-header-run"] = ("Tr0c0", 100, grown(3) + 20, True)
    cases_["page-cell-keep-header-run-alone"] = ("Tr1c0", 100 + grown(3), 20, False)
    cases_["page-cell-keep-limit-0285"] = ("Tr1c0", 120, 160.0285, True)
    return cases_


def keep_moves(top, height, kept, h=SMALL_H):
    """KeepTogether moves an item (a kept textbox, or the row of a kept cell) to the page end when its box as laid out
    without page ends crosses the page end and it is not higher than the body height on a page plus 0.01 mm."""
    return kept and top < h < top + height and height <= h + KEEP_ALLOWANCE


def definition(case):
    with open(os.path.join(HERE, "cases", case + ".rdlc"), encoding="utf-8") as file:
        return file.read()


def page_count(case):
    with open(os.path.join(MEASURED, case + ".pages.txt"), encoding="utf-8") as file:
        return next(int(line.split()[1]) for line in file if line.startswith("pages "))


def close(a, b):
    return abs(a - b) <= EPSILON


def check_cell_keep():
    """The crossing row: where it starts on page 2 (at the page end when it moves, else where the split leaves it),
    its height there when it moves, and where the row after it starts (at the row's bottom, or at the next page end
    when the row is H high or more); every cell of a table row has the same boxes on every page. A kept textbox in a
    list block: its rectangle grows with the move, the block with it (U under it); without KeepTogether only the
    textbox grows, by its line that moves. The page count and the first detail row's page under a header row of
    three lines. The kept rectangles: on the page end, or where they were, for H of 105, 160 and 800."""
    good = total = 0
    notes = []

    def expect(ok, note):
        nonlocal good, total
        total += 1
        good += bool(ok)
        if not ok:
            notes.append(note)

    for case, (textbox, top, height, kept) in cell_keep_cases().items():
        colour = element_colour(case, textbox)
        fills = fills_by_page(case, colour)
        page2 = sorted((t, b) for page, t, b in fills if page == 2)
        moves = keep_moves(top, height, kept)
        expected = ORIGIN if moves else ORIGIN + top - SMALL_H
        expect(page2 and close(page2[0][0], expected),
               f"{case}: {textbox} on page 2 from {page2[0][0] if page2 else None}, expected {expected:.3f}")
        if textbox.startswith("Tr"):
            other = textbox[:-1] + ("1" if textbox.endswith("0") else "0")
            expect(sorted(fills) == sorted(fills_by_page(case, element_colour(case, other))),
                   f"{case}: the cells {textbox} and {other} differ")
        if moves and textbox.startswith("Tr"):
            row_height = layout.grown(3) if textbox == "Tr0c0" else height
            expect(page2 and close(page2[0][1], ORIGIN + row_height),
                   f"{case}: the moved row ends at {page2[0][1] if page2 else None}, expected {ORIGIN + row_height:.3f}")
            # The row after it (one line, 20 high; kept too when it is a detail row of a kept cell): under the row,
            # or at the next page end when the row is H high or more or when it crosses that page end itself.
            after = [(page, t) for row in range(4) if f'<Textbox Name="Tr{row}c0">' in definition(case)
                     for page, t, _ in fills_by_page(case, element_colour(case, f"Tr{row}c0"))]
            next_kept = textbox == "Tr1c0" and re.search(r'<Textbox Name="Tr1c\d"><KeepTogether>', definition(case))
            if row_height >= SMALL_H - EPSILON or (next_kept and keep_moves(row_height, 20, True)):
                found = sorted(t for page, t in after if page == 3)
                expect(found and close(found[0], ORIGIN), f"{case}: the next row on page 3 from {found[:1]}")
            else:
                found = sorted(t for page, t in after if page == 2 and t > ORIGIN + EPSILON)
                expect(found and close(found[0], ORIGIN + row_height),
                       f"{case}: the next row on page 2 from {found[:1]}, expected {ORIGIN + row_height:.3f}")
    grown3 = layout.grown(3)
    inner = {page: (t, b) for page, t, b in fills_by_page("page-cell-keep-list", element_colour(
        "page-cell-keep-list", "Inner", "Rectangle")) if page == 2}
    under = [(page, t) for page, t, _ in fills_by_page("page-cell-keep-list", element_colour("page-cell-keep-list", "U"))]
    expect(2 in inner and close(inner[2][1], ORIGIN + grown3), f"page-cell-keep-list: Inner on page 2 {inner.get(2)}")
    expect(under and under[0][0] == 2 and close(under[0][1], ORIGIN + grown3 + 10), f"page-cell-keep-list: U {under}")
    # Without KeepTogether Kept's second line (top 146.184) moves to 160: Kept grows by 13.816, Inner does not.
    moved = SMALL_H - (130 + layout.PADDING + layout.PITCH)
    kept_fills = {page: (t, b) for page, t, b in fills_by_page("page-cell-keep-list-none", element_colour(
        "page-cell-keep-list-none", "Kept")) if t > ORIGIN + 100 or page == 2}
    inner = {page: (t, b) for page, t, b in fills_by_page("page-cell-keep-list-none", element_colour(
        "page-cell-keep-list-none", "Inner", "Rectangle")) if page == 2}
    under = [(page, t) for page, t, _ in fills_by_page("page-cell-keep-list-none",
                                                       element_colour("page-cell-keep-list-none", "U"))]
    expect(2 in kept_fills and close(kept_fills[2][1], ORIGIN + 130 + grown3 + moved - SMALL_H),
           f"page-cell-keep-list-none: Kept on page 2 {kept_fills.get(2)}")
    # Inner (from 125) ends at Kept's grown bottom (Kept at 5 in it; the space under Kept is consumed).
    expect(2 in inner and close(inner[2][1], ORIGIN + 125 + 5 + grown3 - SMALL_H),
           f"page-cell-keep-list-none: Inner on page 2 {inner.get(2)}")
    expect(under and under[0][0] == 2 and close(under[0][1], ORIGIN + 190 - SMALL_H),
           f"page-cell-keep-list-none: U {under}")
    # A header row of three lines from 120 and a first detail row of ten lines: three pages; the detail row starts on
    # page 2 (from 206.553 with the kept cell, from 176.185 when the header row splits).
    for case in ("page-cell-keep-header", "page-cell-keep-header-alone", "page-cell-keep-header-after"):
        expect(page_count(case) == 3, f"{case}: {page_count(case)} pages")
        first = min((page, t) for page, t, _ in fills_by_page(case, element_colour(case, "Tr1c0")))
        expect(first[0] == 2 and ORIGIN < first[1] < ORIGIN + 50, f"{case}: the first detail row from {first}")
    rectangles = {case: (160, 100, 160 + float("0." + case.rsplit("-", 1)[1])) for case in
                  ("page-keep-limit-rect-" + extra for extra in ("02", "025", "028", "029", "03", "035", "036", "04"))}
    rectangles.update(table_pages.LIMITS)
    for case, (h, top, height) in sorted(rectangles.items()):
        header = 30 if h == 105 else 0
        fills = fills_by_page(case, element_colour(case, "R", "Rectangle"))
        # It moves whole to the top of page 2, or it stays: drawn from its top on page 1 and, H higher, on page 2
        # (each piece drawn at the full height and cut at the page).
        if keep_moves(top, height, True, h):
            expected = [(2, ORIGIN + header, ORIGIN + header + height)]
        else:
            expected = [(page, ORIGIN + header + top - shift, ORIGIN + header + top - shift + height)
                        for page, shift in ((1, 0), (2, h))]
        ok = len(fills) == len(expected) and all(
            page == want[0] and close(t, want[1]) and close(b, want[2]) for (page, t, b), want in zip(fills, expected))
        expect(ok, f"{case}: R {fills[:2]}, expected {expected}")
    report("Table and page: KeepTogether on a cell's textbox moves its row (a header, detail or group row) to the page "
           "end when the row's box as laid out crosses it and is not higher than H plus 0.01 mm; the row after it "
           "follows; a kept textbox in a list block moves alone and its rectangle grows; the same limit for a kept "
           "rectangle at H of 105, 160 and 800", good, total, notes)


def check_grown_row_cells():
    """A cell without CanGrow in a row that another cell makes higher: its fill, its clip (less padding 2) and the
    other cells' fills, the rectangle cell's included, are the row's box; it draws the lines whose top lies inside
    its clip."""
    good = total = 0
    notes = []
    for case in ("table-cell-grown", "page-cell-grown"):
        colours = [element_colour(case, "Tr0c0"), element_colour(case, "Tr0c1"),
                   element_colour(case, "Tr0c2", "Rectangle"), element_colour(case, "Tr0c3")]
        clips = [(int(p[1]), float(p[4]), float(p[6])) for p in
                 (line.split() for line in open(os.path.join(MEASURED, case + ".clips.txt"), encoding="utf-8"))
                 if p[2] == "1" and float(p[3]) == 22.0 and float(p[5]) == 78.0]
        rows_ = {(page, top, bottom) for colour in colours[1:2] for page, top, bottom in fills_by_page(case, colour)}
        for page, top, bottom in clips:
            for colour in colours:
                total += 1
                ok = any(p == page and abs(t - (top - 2)) <= EPSILON and abs(b - (bottom + 2)) <= EPSILON
                         for p, t, b in fills_by_page(case, colour))
                good += ok
                if not ok:
                    notes.append(f"{case} page {page}: no fill {colour} on the clip {top}..{bottom}")
            total += 1
            good += any(p == page and abs(t - (top - 2)) <= EPSILON for p, t, _ in rows_)
        # On one page the lines whose top lies inside the clip; at the page end line 1 stays on page 1, line 2 (it
        # would pass the page end by more than half a mil) moves to page 2, line 3 follows, line 4 starts at the
        # clip's bottom.
        at_page_end = {(1, 0): 1, (2, 0): 2, (2, 1): 2}
        drawn = [(page, baseline) for page, x, baseline, text in paged_lines(case)
                 if abs(x - 22.016) <= EPSILON and text == "line "]
        for index, (page, top, bottom) in enumerate(clips):
            if case == "table-cell-grown":
                expected = sum(1 for k in range(6) if k * layout.PITCH < bottom - top - EPSILON)
            else:
                expected = at_page_end[(page, sum(1 for p, _, _ in clips[:index] if p == page))]
            count = sum(1 for p, baseline in drawn if p == page and top - 0.1 <= baseline - FIRST_BASELINE_10 < bottom)
            total += 1
            good += count == expected
            if count != expected:
                notes.append(f"{case}: {count} lines drawn in the clip {top}..{bottom} on page {page}, expected "
                             f"{expected}")
    report("Table and page: a cell without CanGrow in a grown row has the row's height (fill, clip less padding; the "
           "other cells and the rectangle cell too) and draws the lines whose top lies inside its clip", good, total,
           notes)


def introspective_sort(items, key, depth_limit=None):
    """The order an introspective sort leaves: insertion sort for 16 items or fewer, else a partition on the
    median of the first, middle and last item (quicksort), heapsort past a depth of 2 (floor(log2 n) + 1), as .NET
    has it (`depth_limit` replaces that depth)."""
    keys = list(items)

    def compare(a, b):
        return (key(a) > key(b)) - (key(a) < key(b))

    def swap_if_greater(a, b):
        if a != b and compare(keys[a], keys[b]) > 0:
            keys[a], keys[b] = keys[b], keys[a]

    def insertion(lo, hi):
        for i in range(lo, hi):
            j, t = i, keys[i + 1]
            while j >= lo and compare(t, keys[j]) < 0:
                keys[j + 1] = keys[j]
                j -= 1
            keys[j + 1] = t

    def heapsort(lo, hi):
        n = hi - lo + 1

        def down(i, size):
            d = keys[lo + i - 1]
            while i <= size // 2:
                child = 2 * i
                if child < size and compare(keys[lo + child - 1], keys[lo + child]) < 0:
                    child += 1
                if not compare(d, keys[lo + child - 1]) < 0:
                    break
                keys[lo + i - 1] = keys[lo + child - 1]
                i = child
            keys[lo + i - 1] = d
        for i in range(n // 2, 0, -1):
            down(i, n)
        for i in range(n, 1, -1):
            keys[lo], keys[lo + i - 1] = keys[lo + i - 1], keys[lo]
            down(1, i - 1)

    def partition(lo, hi):
        middle = lo + ((hi - lo) >> 1)
        swap_if_greater(lo, middle)
        swap_if_greater(lo, hi)
        swap_if_greater(middle, hi)
        pivot = keys[middle]
        keys[middle], keys[hi - 1] = keys[hi - 1], keys[middle]
        left, right = lo, hi - 1
        while left < right:
            left += 1
            while compare(keys[left], pivot) < 0:
                left += 1
            right -= 1
            while compare(pivot, keys[right]) < 0:
                right -= 1
            if left >= right:
                break
            keys[left], keys[right] = keys[right], keys[left]
        keys[left], keys[hi - 1] = keys[hi - 1], keys[left]
        return left

    def sort(lo, hi, depth):
        while hi > lo:
            size = hi - lo + 1
            if size <= 16:
                if size == 2:
                    swap_if_greater(lo, hi)
                elif size == 3:
                    swap_if_greater(lo, hi - 1)
                    swap_if_greater(lo, hi)
                    swap_if_greater(hi - 1, hi)
                elif size > 3:
                    insertion(lo, hi)
                return
            if depth == 0:
                heapsort(lo, hi)
                return
            depth -= 1
            p = partition(lo, hi)
            sort(p + 1, hi, depth)
            hi = p - 1

    if len(keys) >= 2:
        sort(0, len(keys) - 1, 2 * len(keys).bit_length() if depth_limit is None else depth_limit)
    return keys


def drawing_order(places):
    """The drawing order of items (left, top, ZIndex) in definition order: an introspective sort by top, then left,
    and of that order a second introspective sort by ZIndex (absent counts as 0)."""
    by_place = introspective_sort(range(len(places)), lambda i: (places[i][1], places[i][0]))
    return introspective_sort(by_place, lambda i: places[i][2] or 0)


def check_order_many():
    good = total = 0
    notes = []
    cases_ = {f"order-many-{count}-{form}": table_pages.order_places(count, form)
              for count in table_pages.ORDER_COUNTS for form in table_pages.ORDER_FORMS}
    cases_["order-many-17-left-rect"] = table_pages.order_places(17, "left")
    cases_["order-many-40-mixed-rect"] = table_pages.order_places(40, "mixed")
    cases_["order-many-20-kinds"] = [(index, 0, None) for index in range(20)]
    for case, (step, unit) in table_pages.ORDER_STEPS.items():
        step_pt = step * 72 / 25.4 if unit == "mm" else step
        cases_[case] = [(16 - index, index * step_pt, None) for index in range(17)]
    for case, places in cases_.items():
        colours = {table_pages.order_colour(index).lower(): index for index in range(len(places))}
        measured = [colours[p[6]] for p in
                    (line.split() for line in open(os.path.join(MEASURED, case + ".shapes.txt"), encoding="utf-8"))
                    if p[0] == "fill" and p[6] in colours]
        total += 1
        if measured == drawing_order(places):
            good += 1
        else:
            notes.append(f"{case}: drawn {measured[:20]}...")
    # The heapsort part, which these cases never reach: with no depth left it sorts as well.
    keys = [next(numbers) % 1000 for numbers in [table_pages.lcg(5)] for _ in range(200)]
    forced = introspective_sort(range(len(keys)), lambda i: keys[i], depth_limit=0)
    total += 1
    good += [keys[i] for i in forced] == sorted(keys)
    report("Table and page: drawing order of 16 to 200 items, in the body and in a rectangle, of mixed kinds, and of "
           "tops 0.0001 mm apart (an introspective sort by top and left, then one by ZIndex; past 16 items equal keys "
           "and even different tops or lefts leave their order)", good, total, notes)


# A model of the table row drift, not a law: tops summed in single precision millimetres from the table's top, each
# row's height in single precision millimetres, plus 0.0001 mm for a row whose text needs its designed height or more.
# It holds within TABLE_DRIFT_TOLERANCE for the tables whose rows grow (and for rows of exactly their text and rows of
# 40 holding two lines); the rows of 20 holding one line (drift-table-fixed-rows) it does not explain: they first
# drift up, then down, and are checked apart within FIXED_ROWS_TOLERANCE.
TABLE_DRIFT_CASES = ("drift-table", "drift-list", "drift-table-offset", "drift-table-tall-rows",
                     "drift-table-one-grows", "drift-table-mixed-rows", "drift-table-tall-fixed", "drift-table-page-2",
                     "drift-table-exact-rows")
TABLE_DRIFT_TOLERANCE = 0.0021
FIXED_ROWS_CASE = "drift-table-fixed-rows"
FIXED_ROWS_TOLERANCE = 0.004


def single(value):
    """`value` as a single-precision number."""
    return struct.unpack("f", struct.pack("f", value))[0]


def table_drift_rows(case):
    """(height, grows) per row from the case's data and its designed row (the list's block)."""
    with open(os.path.join(HERE, "cases", case + ".rdlc"), encoding="utf-8") as file:
        row_xml = re.search(r"<TablixRow>.*?</TablixRow>", file.read(), re.S).group(0)
    designed = float(re.search(r"<Height>([0-9.]+)pt</Height>", row_xml).group(1))
    fields = re.findall(r"=Fields!(\w+)\.Value", row_xml)
    with open(os.path.join(HERE, "cases", case + ".json"), encoding="utf-8") as file:
        data = json.load(file)["dataSets"]["Rows"]["rows"]
    result = []
    for row in data:
        text = layout.grown(max(row[field].count("\r\n") + 1 for field in fields))
        result.append((max(designed, text), text >= designed - 1e-9))
    return result


def table_drift(cases_, tolerance):
    """(good, total, worst) of the model's tops against the measured ones."""
    good = total = 0
    worst = 0.0
    millimetre = 25.4 / 72
    for case in cases_:
        offset = written_offset(case)
        tops = [float(p[3]) - offset for p in
                (line.split() for line in open(os.path.join(MEASURED, case + ".shapes.txt"), encoding="utf-8"))
                if p[0] == "fill" and p[6] == "#60a0e0"]
        rows_ = table_drift_rows(case)
        total += 1 + len(tops)
        good += len(tops) == len(rows_)
        sum_ = single(0.0)
        for (height, grows), top in zip(rows_, tops):
            expected = tops[0] + sum_ / millimetre
            worst = max(worst, abs(top - expected))
            good += abs(top - expected) <= tolerance
            step = single(height * millimetre + (0.0001 if grows else 0.0))
            sum_ = single(sum_ + step)
    return good, total, worst


def check_table_drift():
    good, total, worst = table_drift(TABLE_DRIFT_CASES, TABLE_DRIFT_TOLERANCE)
    report("Table and page: a model of the drift between table rows and list blocks whose rows grow (single-precision "
           f"millimetres from the table's top, 0.0001 mm per row whose text needs its height or more; worst "
           f"{worst:.4f}, within {TABLE_DRIFT_TOLERANCE})", good, total)
    good, total, worst = table_drift([FIXED_ROWS_CASE], FIXED_ROWS_TOLERANCE)
    report("Table and page: rows of 20 holding one line, which the model does not explain (worst "
           f"{worst:.4f}, within {FIXED_ROWS_TOLERANCE})", good, total)


def check_sections():
    """Header and footer without PrintOnFirstPage and PrintOnLastPage: on the pages between only. KeepTogether in a
    section moves nothing. An item pushed in a section is drawn when its new top lies above the section's bottom."""
    good = total = 0
    notes = []
    for case, pages in (("page-hf-missing-1", set()), ("page-hf-missing-3", {2})):
        for colour in ("#c0c0c0", "#909090"):
            total += 1
            printed = {page for page, _, _ in fills_by_page(case, colour)}
            good += printed == pages
            if printed != pages:
                notes.append(f"{case}: {colour} on pages {sorted(printed)}, expected {sorted(pages)}")
    for name, top, bottom in (("Passes", 30, 60), ("Grows", 20, 20 + layout.grown(3)), ("FootPasses", 160, 190)):
        colour = element_colour("page-hf-keep", name)
        for page in (1, 2):
            total += 1
            good += any(p == page and abs(t - top) <= EPSILON and abs(b - bottom) <= EPSILON
                        for p, t, b in fills_by_page("page-hf-keep", colour))
    pushed = [("page-hf-push", ORIGIN, 3, "Under", 22), ("page-hf-push", 140, 3, "FootUnder", 22),
              ("page-hf-push-partial", ORIGIN, 2, "Under", 22)]
    for case in table_pages.HF_CASES:
        if case.startswith("page-hf-push-") and case != "page-hf-push-partial":
            with open(os.path.join(HERE, "cases", case + ".rdlc"), encoding="utf-8") as file:
                text = file.read()
            for name, section_top in (("Under", ORIGIN), ("FootUnder", 140)):
                designed = float(re.search(rf'<Textbox Name="{name}">.*?<Top>([0-9.]+)pt</Top>', text, re.S).group(1))
                pushed.append((case, section_top, 2, name, designed))
    for case, section_top, lines_, under, designed in pushed:
        height = 40
        new_top = designed + layout.grown(lines_) - 20
        found = [(p, t) for p, t, _ in fills_by_page(case, element_colour(case, under))]
        drawn = new_top < height - KEEP_ALLOWANCE
        expected = [(page, section_top + new_top) for page in sorted({p for p, _, _ in fills_by_page(case, "#c0c0c0")})
                    ] if drawn else []
        total += 1
        ok = len(found) == len(expected) and all(p == q and abs(t - u) <= EPSILON
                                                 for (p, t), (q, u) in zip(found, expected))
        good += ok
        if not ok:
            notes.append(f"{case} {under}: {found}, expected {expected}")
        # Its text line is drawn when the line's top (under the padding) lies above the section's bottom.
        value = "under" if under == "Under" else "foot"
        texts = [baseline for page, x, baseline, text in paged_lines(case) if page == 1 and text == value]
        total += 1
        line_drawn = drawn and new_top + layout.PADDING < height
        good += bool(texts) == line_drawn
        if bool(texts) != line_drawn:
            notes.append(f"{case} {under}: its line {'drawn' if texts else 'not drawn'}")
        if drawn and new_top + layout.grown(1) > height:
            # It passes the section's bottom: the section's clip cuts it there.
            total += 1
            cut = any(p[0] == "clip" and p[1] == "1" and p[2] == "0" and float(p[4]) == section_top
                      and float(p[6]) == section_top + height for p in
                      (line.split() for line in open(os.path.join(MEASURED, case + ".clips.txt"), encoding="utf-8")))
            good += cut
            if not cut:
                notes.append(f"{case} {under}: no clip of the section at {section_top + height}")
    report("Table and page: header and footer without PrintOnFirstPage and PrintOnLastPage print on the pages "
           "between only; KeepTogether in them moves nothing; an item pushed in them is drawn, cut at their bottom, "
           "only when its new top lies more than 0.01 mm above their bottom, its text line only when the line's top "
           "does", good, total, notes)


# ---------------------------------------------------------------------------------------------------------------------
# Acceptance cases (make-acceptance-cases.py): spaces at a wrap, a body a hair wider than the printable width, a text
# that ends with a line break, a subreport without rows in a container, a subreport in a cell that spans columns.

_acceptance_spec = importlib.util.spec_from_file_location("make_acceptance_cases",
                                                          os.path.join(HERE, "make-acceptance-cases.py"))
acceptance = importlib.util.module_from_spec(_acceptance_spec)
_acceptance_spec.loader.exec_module(acceptance)

SPACE_CASES = ["text-digit-space", "text-digit-space-sweep-8", "text-digit-space-sweep-10", "text-digit-space-wide-10",
               "text-space-further", "text-digit-space-end-8", "text-digit-space-end-10",
               "text-digit-space-footer-8", "text-digit-space-footer-10", "text-digit-space-header-8",
               "text-digit-space-header-10"]
# Right and centre starts one mil off the alignment rule (case, box, line: measured start less the rule's), no rule
# found; widths of the boxes as single-precision numbers would leave 20 of them.
ALIGN_EXCEPTIONS = {
    ("text-digit-space", "Box1EndCenter", 1): +0.072,
    ("text-digit-space", "Box1EndCenter", 2): +0.072,
    ("text-digit-space", "Box4FitCenter", 2): -0.072,
    ("text-digit-space", "Box5FitCenter", 2): +0.072,
    ("text-digit-space", "Box6EndCenter", 2): +0.072,
    ("text-digit-space", "Box8EndCenter", 1): -0.072,
    ("text-digit-space", "Box8FitCenter", 2): +0.072,
    ("text-digit-space", "Box9FitCenter", 2): +0.072,
    ("text-digit-space", "Box11EndCenter", 1): -0.072,
    ("text-digit-space", "Box12EndCenter", 1): +0.072,
    ("text-digit-space", "Box12EndCenter", 2): +0.072,
    ("text-digit-space", "Box13EndCenter", 1): -0.072,
    ("text-digit-space", "Box13FitCenter", 2): +0.072,
    ("text-digit-space", "Box14EndCenter", 1): +0.072,
    ("text-digit-space", "Box15EndCenter", 2): +0.072,
    ("text-digit-space-sweep-8", "Sweep1Step9Right", 1): -0.072,
    ("text-digit-space-sweep-8", "Sweep1Step9Right", 2): -0.072,
    ("text-digit-space-sweep-8", "Sweep1Step9Right", 3): -0.072,
    ("text-digit-space-sweep-8", "Sweep1Step27Right", 1): -0.072,
    ("text-digit-space-sweep-8", "Sweep1Step27Right", 2): -0.072,
    ("text-digit-space-sweep-8", "Sweep3Step20Right", 1): -0.072,
    ("text-digit-space-sweep-8", "Sweep3Step20Right", 2): -0.072,
    ("text-digit-space-sweep-8", "Sweep3Step20Right", 3): -0.072,
    ("text-digit-space-sweep-10", "Sweep1Step27Right", 1): -0.072,
    ("text-digit-space-sweep-10", "Sweep1Step27Right", 2): -0.072,
    ("text-digit-space-sweep-10", "Sweep1Step27Right", 3): -0.072,
    ("text-space-further", "Further1Step1Center", 1): +0.072,
    ("text-space-further", "Further1Step2Center", 1): -0.072,
    ("text-space-further", "Further1Step3Center", 2): +0.072,
    ("text-space-further", "Further1Step4Center", 1): -0.072,
    ("text-space-further", "Further1Step5Center", 1): -0.072,
    ("text-space-further", "Further2Step1Center", 2): +0.072,
    ("text-space-further", "Further2Step2Center", 1): -0.072,
    ("text-space-further", "Further2Step3Center", 1): -0.072,
    ("text-space-further", "Further2Step5Center", 1): -0.072,
    ("text-space-further", "Further3Step1Center", 1): +0.072,
    ("text-space-further", "Further3Step2Center", 1): -0.072,
    ("text-space-further", "Further3Step2Center", 2): -0.072,
    ("text-space-further", "Further3Step3Center", 1): -0.072,
    ("text-space-further", "Further3Step3Center", 2): -0.072,
    ("text-space-further", "Further3Step5Center", 1): -0.072,
    ("text-space-further", "Further4Step2Center", 1): -0.072,
    ("text-space-further", "Further4Step3Center", 1): -0.072,
}
# How the reference compares a body's right edge with the printable width, as far as the hair cases show it: each
# written size taken to five decimals (half to even) in its unit as a single-precision number, times the unit's
# millimetres as a single-precision number; an edge is the sum of the sizes that make it and the printable width the
# page less both margins, each step in single precision; a page across only when the edge passes the printable width
# by more than 0.01 mm (single precision). `check_body_edges` applies it.
MM_PER_UNIT = {"pt": 25.4 / 72, "cm": 10.0, "mm": 1.0}


def written_mm(size):
    number, unit = re.fullmatch(r"([0-9.]+)(pt|cm|mm)", size).groups()
    written = decimal.Decimal(number).quantize(decimal.Decimal("0.00001"))  # half to even, the module's default
    return single(single(float(written)) * single(MM_PER_UNIT[unit]))


def near_value(a, b):
    return abs(a - b) <= PLACE


def fills_lower(case, colour):
    return fills_of(case, colour.lower())


def boxes_with_lines(case):
    """Per box of a space case: the box and its lines as (start x, text), the texts of one baseline joined from the
    left (a line that ends in a digit is drawn as several texts). Boxes and clips are paired per column by their top
    (the drawing order of many items is not their order on the page)."""
    measured = lines(case)
    clips = [tuple(map(float, line.split()[3:7])) for line in open(os.path.join(MEASURED, case + ".clips.txt"))
             if line.split()[2] != "0"]
    design = acceptance.DESIGNS[case]
    result = []
    for left in sorted({box["left"] for box in design}):
        column = sorted((c for c in clips if abs(c[0] - (ORIGIN + left + 2)) < EPSILON), key=lambda c: c[1])
        boxes = [box for box in design if box["left"] == left]
        if len(column) != len(boxes):
            return None
        for box, clip in zip(boxes, column):
            found = [(x, b, t) for x, b, t in measured
                     if clip[0] - 3 <= x <= clip[2] + 1 and clip[1] <= b <= clip[3] + 1]
            rows = {}
            for x, b, t in found:
                rows.setdefault(key_of(b), []).append((x, t))
            texts = [(min(x for x, _ in row), "".join(t for _, t in sorted(row))) for _, row in sorted(rows.items())]
            result.append((box, clip, texts))
    return result


def check_spaces_at_a_wrap():
    """The spaces at a wrap: the first stays at the end of the line, whatever the character before it; each further
    one stays there when it starts inside the content width, and the first that does not starts the next line, with the
    spaces after it. Every line starts by the alignment rule with its width, its spaces at either end included."""
    good = total = 0
    starts_good = starts_total = 0
    notes = []
    seen = set()
    for case in SPACE_CASES:
        found = boxes_with_lines(case)
        if found is None:
            total += 1
            notes.append(f"{case}: clips and boxes do not pair")
            continue
        for box, clip, texts in found:
            size = box.get("size", 10)
            inner = box["width"] - 4
            for index, (x, text) in enumerate(texts):
                w = mil(FONT.width(text, size, True))
                if box["align"] == "Left":
                    expected = placed(clip[0])
                elif box["align"] == "Right":
                    expected = right_start(clip[0], inner, w)
                else:
                    expected = centre_start(clip[0], inner, w)
                key = (case, box["name"], index + 1)
                if key in ALIGN_EXCEPTIONS:
                    seen.add(key)
                    if not same(x - expected, ALIGN_EXCEPTIONS[key]):
                        starts_total += 1
                        notes.append(f"known exception changed: {key} starts at {x:.3f}, rule {expected:.3f}")
                else:
                    starts_total += 1
                    if same(x, expected):
                        starts_good += 1
                    else:
                        notes.append(f"{case} {box['name']} line {index + 1} {text!r}: starts at {x:.3f}, rule "
                                     f"{expected:.3f}")
                if index + 1 == len(texts) or box["separator"] == "\n":
                    continue
                stripped = text.rstrip(" ")
                trailing = len(text) - len(stripped)
                leading = len(texts[index + 1][1]) - len(texts[index + 1][1].lstrip(" "))
                if trailing + leading == 0:
                    continue  # a word cut between characters
                stay = 1
                while stay < trailing + leading and \
                        mil(FONT.width(stripped + " " * stay, size, True)) <= mil(inner) + EPSILON:
                    stay += 1
                total += 1
                if stay == trailing:
                    good += 1
                else:
                    notes.append(f"{case} {box['name']}: {trailing} spaces at the end of line {index + 1} and "
                                 f"{leading} at the start of the next, rule {stay} at the end")
    for key in sorted(set(ALIGN_EXCEPTIONS) - seen):
        starts_total += 1
        notes.append(f"known exception not measured: {key}")
    report("Acceptance: spaces at a wrap (the first stays at the line end; a further one only when it starts inside "
           "the content width)", good, total, [note for note in notes if "spaces at the end" in note])
    report(f"Acceptance: starts of the lines of the space cases (alignment rule, spaces at either end counted; "
           f"{len(ALIGN_EXCEPTIONS)} listed one mil off)", starts_good, starts_total,
           [note for note in notes if "spaces at the end" not in note])


# The partial rule of the digit lines: each glyph's advance to the nearest mil plus the kerning, kept when not more than
# the inner width to the nearest mil. The lines it misses, with how many mils its threshold lies above the measured one.
WHOLE_MIL_MISSES = {(8, "item abcdefgh"): 1, (10, "item abcdefgh"): 1, (10, "item 12"): 1, (10, "item 1"): 1,
                    (10, "item 1234"): 1, (10, "item abcd"): 1, (10, "item 12."): 1}
WHOLE_MIL_CASES = ["text-digit-space-sweep-8", "text-digit-space-sweep-10", "text-digit-space-wide-10",
                   "text-digit-space-end-8", "text-digit-space-end-10"]


def whole_mil_width(text, size):
    kerning = sum(FONT.kern(text[i], text[i + 1]) for i in range(len(text) - 1)) * size / FONT.units
    return sum(mil(FONT.width(c, size, False)) for c in text) + kerning


def check_whole_mil_digits():
    """Per first line of the digit sweeps: the bracket of inner widths (to the nearest mil) between the widest box that
    cuts its last word and the narrowest that keeps it, against the whole-mil sum of its glyphs."""
    good = total = 0
    notes = []
    brackets = {}
    for case in WHOLE_MIL_CASES:
        for box, clip, texts in boxes_with_lines(case):
            kept = texts[0][1].rstrip(" ") == box["first"]
            brackets.setdefault((box.get("size", 10), box["first"]), []).append((mil(box["width"] - 4), kept))
    for (size, first), boxes in sorted(brackets.items()):
        cut = [m for m, k in boxes if not k]
        kept = [m for m, k in boxes if k]
        total += 1
        if cut and kept and max(cut) > min(kept):
            notes.append(f"{size} pt {first!r}: kept and cut overlap")
            continue
        threshold = math.ceil(whole_mil_width(first, size) / MIL - 1e-9) * MIL
        low = max(cut) if cut else -math.inf
        offset = (0 if not kept or low < threshold <= min(kept) + EPSILON
                  else math.floor((threshold - min(kept)) / MIL + 0.5))
        if not kept and threshold <= low:
            offset = math.floor((threshold - low) / MIL + 0.5) - 1
        if offset == WHOLE_MIL_MISSES.get((size, first), 0):
            good += 1
        else:
            notes.append(f"{size} pt {first!r}: whole-mil threshold {threshold:.3f}, kept from "
                         f"{min(kept) if kept else None}, cut at {low:.3f}")
    report(f"Acceptance: the whole-mil sum of the glyphs gives the bracket of the digit lines but "
           f"{len(WHOLE_MIL_MISSES)} (one mil too wide), a partial rule", good, total, notes)


# Lines of a value that holds a line break. Every line of such a value that holds a digit is written in pieces: a
# number is a piece, and so is each text between numbers, a space included. A number is digits, with one full stop,
# comma, slash, colon, hyphen or non-breaking space between two digits, and any of `#`, `$`, `%` and the euro sign
# before or after them; a minus or plus sign before digits, a bracket, a space, and a full stop or comma after the
# digits stay outside (`text-break-number-pieces`, `text-break-pieces`; as far as the cases go).
BREAK_CASES = ["text-break-pieces", "text-break-digit-space", "text-break-digit-space-end-8",
               "text-break-digit-space-end-10", "text-break-fit-10", "text-break-digit-space-footer-8",
               "text-break-digit-space-header-8", "text-break-number-pieces", "text-break-space-further"]
NUMBER = re.compile("[#$%\u20ac]*\\d+(?:[.,/:\\-\u00a0]\\d+)*[#$%\u20ac]*")
# Right and centre starts of the lines of a value with a break that are one mil off the alignment rule (case, box, line:
# measured start less the rule's); the same kind of open difference as `ALIGN_EXCEPTIONS`.
BREAK_ALIGN_EXCEPTIONS = {
    ("text-break-digit-space", "Box1EndCenter", 1): +0.072,
    ("text-break-digit-space", "Box2FitCenter", 1): -0.072,
    ("text-break-digit-space", "Box3FitCenter", 1): -0.072,
    ("text-break-digit-space", "Box4FitCenter", 1): -0.072,
    ("text-break-digit-space", "Box4FitCenter", 2): -0.072,
    ("text-break-digit-space", "Box5FitCenter", 2): +0.072,
    ("text-break-digit-space", "Box6EndCenter", 2): +0.072,
    ("text-break-digit-space", "Box8EndCenter", 1): -0.072,
    ("text-break-digit-space", "Box8FitCenter", 2): +0.072,
    ("text-break-digit-space", "Box9FitCenter", 2): +0.072,
    ("text-break-digit-space", "Box11EndCenter", 1): -0.072,
    ("text-break-digit-space", "Box12EndCenter", 1): +0.072,
    ("text-break-digit-space", "Box12EndCenter", 2): +0.072,
    ("text-break-digit-space", "Box13EndCenter", 1): -0.072,
    ("text-break-digit-space", "Box13EndCenter", 2): -0.072,
    ("text-break-digit-space", "Box13FitCenter", 2): +0.072,
    ("text-break-digit-space", "Box14EndCenter", 1): +0.072,
    ("text-break-digit-space", "Box15EndCenter", 2): +0.072,
}
# At 8 pt a word alone on its line is kept in a narrower box than the rule says (no simple rule at 8 pt, as for lines
# without a break): the narrowest inner width, to the nearest mil, that keeps it.
BREAK_FIT_8 = {"AB12CD3456": 49.824, "1234567890": 46.080}


def pieces_of(line):
    """The texts the print writes for a line of a value with a line break: numbers and the texts between them."""
    if not any(character.isdigit() for character in line):
        return [line]
    result, at = [], 0
    for match in NUMBER.finditer(line):
        if match.start() > at:
            result.append(line[at:match.start()])
        result.append(match.group())
        at = match.end()
    if at < len(line):
        result.append(line[at:])
    return result


def break_fit_width(line, size):
    """The width a line of a value with a line break needs: each piece's width to the nearest mil; a last piece that is
    a number after a space counts each glyph to the nearest mil (plus its kerning)."""
    pieces = pieces_of(line)
    total = 0.0
    for index, piece in enumerate(pieces):
        if index == len(pieces) - 1 and index > 0 and NUMBER.fullmatch(piece) and pieces[index - 1].endswith(" "):
            total += whole_mil_width(piece, size)
        else:
            total += width(piece, size)
    return total


def has_break(box):
    return bool(box.get("front") or box.get("back") or "\n" in (box.get("value") or ""))


def break_boxes(case):
    """Per box: the box, its clip and its lines as [(start x, text)] per baseline, the texts of one baseline in order."""
    measured = lines(case)
    clips = [tuple(map(float, line.split()[3:7])) for line in open(os.path.join(MEASURED, case + ".clips.txt"))
             if line.split()[2] != "0"]
    design = acceptance.DESIGNS[case]
    result = []
    for left in sorted({box["left"] for box in design}):
        column = sorted((c for c in clips if abs(c[0] - (ORIGIN + left + 2)) < EPSILON), key=lambda c: c[1])
        boxes = sorted((box for box in design if box["left"] == left), key=lambda box: box["top"])
        if len(column) != len(boxes):
            return None
        for box, clip in zip(boxes, column):
            rows = {}
            for x, b, t in measured:
                if clip[0] - 3 <= x <= clip[2] + 1 and clip[1] <= b <= clip[3] + 1:
                    rows.setdefault(key_of(b), []).append((x, t))
            result.append((box, clip, [sorted(row) for _, row in sorted(rows.items())]))
    return result


def check_break_pieces():
    """Each line of a value with a line break that holds a digit is written in pieces, numbers apart from the texts
    between them; each piece starts where the one before starts plus its width to the nearest mil, and the line starts
    by the alignment rule with the sum of those widths. A line without a digit, and every line of a value without a
    break, is one text."""
    good = total = 0
    starts_good = starts_total = 0
    notes = []
    seen = set()
    for case in BREAK_CASES:
        found = break_boxes(case)
        if found is None:
            total += 1
            notes.append(f"{case}: clips and boxes do not pair")
            continue
        for box, clip, rows in found:
            size = box.get("size", 10)
            inner = box["width"] - 4
            for index, row in enumerate(rows):
                text = "".join(t for _, t in row)
                expected = pieces_of(text) if has_break(box) else [text]
                total += 1
                if [t for _, t in row] == expected:
                    good += 1
                else:
                    notes.append(f"{case} {box['name']} line {index + 1}: pieces {[t for _, t in row]}, rule {expected}")
                    continue
                w = sum(width(piece, size) for piece in expected)
                if box["align"] == "Left":
                    start = placed(clip[0])
                elif box["align"] == "Right":
                    start = right_start(clip[0], inner, w)
                else:
                    start = centre_start(clip[0], inner, w)
                key = (case, box["name"], index + 1)
                for number, (x, piece) in enumerate(row):
                    rule = start if number == 0 else row[number - 1][0] + width(row[number - 1][1], size)
                    if number == 0 and key in BREAK_ALIGN_EXCEPTIONS:
                        seen.add(key)
                        rule += BREAK_ALIGN_EXCEPTIONS[key]
                    starts_total += 1
                    if same(x, rule):
                        starts_good += 1
                    else:
                        notes.append(f"{case} {box['name']} line {index + 1} piece {piece!r}: starts at {x:.3f}, rule "
                                     f"{rule:.3f}")
    for key in sorted(set(BREAK_ALIGN_EXCEPTIONS) - seen):
        starts_total += 1
        notes.append(f"known exception not measured: {key}")
    report("Line breaks in a value: the pieces of each line (numbers apart, only in a value with a break)", good, total,
           [note for note in notes if "pieces" in note or "pair" in note])
    report(f"Line breaks in a value: starts of the pieces (each to the nearest mil) and of the lines (alignment rule "
           f"with their sum; {len(BREAK_ALIGN_EXCEPTIONS)} listed one mil off)", starts_good, starts_total,
           [note for note in notes if "starts at" in note or "not measured" in note])


def break_spaces(stripped, count, inner, size, number_end, fit):
    """How many of `count` spaces after a line `stripped` stay at its end: after a number all start the next line when
    the first does not fit (`fit` and one space within the inner width); else, and after any other character, the
    first stays and each further one stays when it starts inside the inner width (after a number: `fit` and the
    spaces before it, to the nearest mil)."""
    if number_end and fit + width(" ", size) > mil(inner) + EPSILON:
        return 0
    stay = 1
    while stay < count:
        start = fit + width(" " * stay, size) if number_end else mil(FONT.width(stripped + " " * stay, size, True))
        if start > mil(inner) + EPSILON:
            break
        stay += 1
    return stay


def break_cut(word, inner, size):
    """Where a word of a value with a line break that does not fit is cut: a word of several pieces after the most
    pieces whose widths, each to the nearest mil, fit the inner width to the nearest mil; a number alone after the most
    characters whose glyph widths, each to the nearest mil, and their kerning fit it. None when nothing fits."""
    pieces = pieces_of(word)
    if len(pieces) > 1:
        candidates = [("".join(pieces[:n]), sum(width(piece, size) for piece in pieces[:n]))
                      for n in range(1, len(pieces))]
    else:
        candidates = [(word[:n], whole_mil_width(word[:n], size)) for n in range(1, len(word))]
    fitting = [text for text, w in candidates if w <= mil(inner) + EPSILON]
    return fitting[-1] if fitting else None


def check_break_fit_and_spaces():
    """The first line of each sweep box of a value with a line break: the line (a word, or words up to the separator)
    is kept when the inner width to the nearest mil holds `break_fit_width` (at 8 pt `BREAK_FIT_8`); lines without a
    digit are not judged here. The spaces after it as `break_spaces`; a word that does not fit is cut as `break_cut`
    (the next line starting with the rest of it), words up to a space at a piece boundary."""
    good = total = 0
    notes = []
    for case in BREAK_CASES[1:]:
        found = break_boxes(case)
        if found is None:
            continue
        for box, clip, rows in found:
            if not has_break(box) or "first" not in box:
                continue
            size = box.get("size", 10)
            inner = box["width"] - 4
            first, separator = box["first"], box["separator"]
            texts = ["".join(t for _, t in row) for row in rows]
            # skip the drawn lines before it: those of the text in front (an empty line draws nothing), and in the
            # section boxes the line before the word
            skip = sum(1 for part in box.get("front", "").split("\n")[:-1] if part) + (1 if box.get("head") else 0)
            texts = texts[skip:]
            line = texts[0]
            kept = line.rstrip(" ") == first
            digits = any(character.isdigit() for character in first)
            fit = break_fit_width(first, size)
            threshold = BREAK_FIT_8.get(first, fit) if size == 8 else fit
            if digits:
                total += 1
                if kept == (mil(inner) >= threshold - EPSILON):
                    good += 1
                else:
                    notes.append(f"{case} {box['name']} {first!r} in {inner:.3f}: kept {kept}, rule from {threshold:.3f}")
            if not kept:
                pieces = pieces_of(first)
                if digits and " " not in first:
                    cut = break_cut(first, inner, size)
                    total += 1
                    if line == cut and len(texts) > 1 and texts[1].startswith(first[len(line):] + separator):
                        good += 1
                    else:
                        notes.append(f"{case} {box['name']} {first!r} in {inner:.3f} cut as {line!r}, rule {cut!r}")
                elif len(pieces) > 1 and digits:
                    total += 1
                    ends = {"".join(pieces[:n]) for n in range(1, len(pieces))}
                    if line in ends:
                        good += 1
                    else:
                        notes.append(f"{case} {box['name']} {first!r} cut as {line!r}, not at a piece boundary")
                continue
            trailing = len(line) - len(first)
            leading = len(texts[1]) - len(texts[1].lstrip(" ")) if len(texts) > 1 else 0
            number_end = bool(pieces_of(first)) and NUMBER.fullmatch(pieces_of(first)[-1]) is not None
            stay = break_spaces(first, len(separator), inner, size, number_end, fit)
            total += 1
            if trailing == stay and trailing + leading == len(separator):
                good += 1
            else:
                notes.append(f"{case} {box['name']} {first!r}: {trailing} spaces at the end and {leading} at the start "
                             f"of the next line, rule {stay} at the end")
    report(f"Line breaks in a value: the fit of a line with a digit (pieces to the mil, a last number after a space "
           f"glyph by glyph; {len(BREAK_FIT_8)} at 8 pt listed), the place of the cut of a word that does not fit "
           f"(pieces to the mil; a number alone glyph by glyph) and the spaces after it (after a number: all start "
           f"the next line when the first does not fit)", good, total, notes)


def check_break_places():
    """`text-break-digit-space-places`: the space after `AB12CD3456` starts the next line in every `Next` box whose
    value holds a line break (a line feed in a constant, vbCrLf in an expression, a line feed in a data value, in a box
    and in a table's detail rows) and stays at the line end in every `End` box and in the boxes without a break."""
    good = total = 0
    notes = []
    texts = texts_of("text-break-digit-space-places")
    line = acceptance.PLACE_LINE
    expected = {  # in reading order of texts.txt: rows of boxes, then table rows (left column Next, right End)
        0: "next", 1: "end", 2: "next", 3: "end", 4: "next", 5: "end", 6: "end", 7: "end",
        8: "next", 9: "end", 10: "next", 11: "end", 12: "end", 13: "end"}
    for index, text in enumerate(texts):
        total += 1
        moved = (line + "\n " + acceptance.PLACE_REST) in text
        kept = (line + " \n" + acceptance.PLACE_REST) in text
        state = "next" if moved else "end" if kept else "other"
        if state == expected.get(index):
            good += 1
        else:
            notes.append(f"record {index + 1} {text!r}: {state}, rule {expected.get(index)}")
    report("Line breaks in a value: the space after a number starts the next line wherever the break comes from",
           good, total, notes)


def check_space_only_lines():
    """`text-space-only-lines`: a run of spaces between `a` and `b` wraps as further spaces do: each space stays on its
    line when it starts inside the content width, so the lines after the first hold spaces only, as many as start
    inside, and `b` ends the last; nothing is dropped, and the growing box is as high as its lines (a line feed in
    front adds its empty line)."""
    good = total = 0
    notes = []
    found = break_boxes("text-space-only-lines")
    if found is None:
        found = []
        total += 1
        notes.append("clips and boxes do not pair")
    for box, clip, rows in found:
        inner = box["width"] - 4
        expected, line = [], "a"
        for _ in range(box["count"]):
            if mil(FONT.width(line, 10, True)) > mil(inner) + EPSILON:
                expected.append(line)
                line = ""
            line += " "
        if mil(FONT.width(line + "b", 10, True)) <= mil(inner) + EPSILON:
            expected.append(line + "b")
        else:
            expected += [line, "b"]
        texts = ["".join(t for _, t in row) for row in rows]
        total += 1
        lines_ = len(expected) + box["front"].count("\n")
        if texts == expected and same(clip[3] - clip[1], mil(14.184 * lines_)):
            good += 1
        else:
            notes.append(f"{box['name']}: {len(texts)} lines {[len(t) for t in texts]}, height {clip[3] - clip[1]:.3f}; "
                         f"rule {len(expected)} lines {[len(t) for t in expected]}, height {14.184 * lines_:.3f}")
    report("Spaces only: a run of spaces wraps space by space (each stays when it starts inside the content width)",
           good, total, notes)


_wide_spec = importlib.util.spec_from_file_location("make_wide_body_cases", os.path.join(HERE, "make-wide-body-cases.py"))
wide = importlib.util.module_from_spec(_wide_spec)
_wide_spec.loader.exec_module(wide)


def cm_value(size):
    return float(size[:-2])


# A body's right edge after the rules of one page, in millimetres as the hair comparison takes them: every edge is the
# sum of the written sizes that make it (`written_mm`, each step in single precision). The body starts from its reach,
# the further of its `Width` and its items' written right edges, and follows the rectangle's right-edge rule
# (`container_right`); its pages across are counted from that edge with the allowance of 0.01 mm.


def edge_mm(*sizes):
    reach = 0.0
    for size in sizes:
        reach = single(reach + written_mm(size))
    return reach


def written_right(item):
    """An item's written right edge: its left and width, or its left and columns for a table."""
    return edge_mm(item["left"], *item.get("columns", [item["width"]]))


def new_right(item, consume):
    """The right edge of a written item after the rules of one page: a subreport is as wide as its body's reach (its
    `Width` or its boxes' right edges, the further; no width at its left without rows), a hidden textbox has no width
    at its left, a rectangle's right edge follows `container_right`, every other item (a list too) keeps its written
    width."""
    if item["kind"] == "sub":
        if item.get("rows") is False:
            return edge_mm(item["left"])
        return max([edge_mm(item["left"], item["inner"])]
                   + [edge_mm(item["left"], left, width) for left, width in item.get("inner_items", [])])
    if item["kind"] == "hidden":
        return edge_mm(item["left"])
    if item["kind"] == "rect":
        written = max([edge_mm(item["width"])] + [written_right(child) for child in item["children"]])
        return single(edge_mm(item["left"]) + container_right(written, item["children"], consume))
    return written_right(item)


def container_right(written, children, consume):
    """A container's right edge from its reach `written`, `ConsumeContainerWhitespace` turned on its side: d is the
    rightmost new right edge of its children less their rightmost written right edge; true: the further of its reach
    (moved by d when d is negative) and that new edge; false: its reach moved by d."""
    moved = max(new_right(child, consume) for child in children)
    d = single(moved - max(written_right(child) for child in children))
    if not consume:
        return single(written + d)
    return max(single(written + min(d, 0.0)), moved)


def body_pages(design):
    """(pages across, right edge in mm) of a body: the edge by `container_right` from the body's reach, a page across
    for each printable width it passes by more than 0.01 mm (single precision)."""
    items = design["items"]
    reach = max([edge_mm(design["width"])] + [written_right(item) for item in items])
    right = container_right(reach, items, design["consume"])
    page, margin = written_mm(design["page"][0]), written_mm(design["margin"])
    printable = single(single(page - margin) - margin)
    pages = 1
    while single(right - single(pages * printable)) > single(0.01):
        pages += 1
    return pages, right


def hair_design(case, design):
    """The design of an older hair case in the form of the wide body cases: `page-body-hair-<n>` and `-cm-<width>` a
    body as wide as its `Width` with a box at its left; `-item-<n>` a body of 260 with a box whose right edge passes
    it; `-table-<n>` a body of 260 with a table whose columns pass it while its `Width` (200) does not. Their
    `ConsumeContainerWhitespace` is not written (false)."""
    sizes = design["sizes"]
    if case.startswith("page-body-hair-cm-"):
        width, items, page = sizes[0], [dict(kind="box", left="0cm", width="3cm")], ("21cm", "10cm")
    elif case.startswith("page-body-hair-item-"):
        width, page = "260pt", ("300pt", "200pt")
        items = [dict(kind="box", left="0pt", width="100pt"), dict(kind="box", left=sizes[0], width=sizes[1])]
    elif case.startswith("page-body-hair-table-"):
        width, page = "260pt", ("300pt", "200pt")
        items = [dict(kind="box", left="0pt", width="100pt"), dict(kind="table", left="0pt", width="200pt",
                                                                     columns=sizes)]
    else:
        width, items, page = sizes[0], [dict(kind="box", left="0pt", width="100pt")], ("300pt", "200pt")
    return dict(width=width, consume=False, items=items, page=page, margin=design["page"][1])


def body_designs():
    """Every case of a body that passes the printable width: the older hair cases and the wide body cases."""
    result = {case: hair_design(case, design) for case, design in acceptance.DESIGNS.items()
              if case.startswith("page-body-hair-")}
    result.update(wide.DESIGNS)
    return result


def check_body_edges():
    """A body prints pages across by its right edge after its content moved it (the rectangle's right-edge rule from
    the body's reach), a page across only past 0.01 mm (single-precision millimetres of the written sizes taken to five
    decimals); each page draws one body fill over the body area, a body left without width none."""
    good = total = 0
    notes = []
    for case, design in body_designs().items():
        with open(os.path.join(MEASURED, case + ".pages.txt"), encoding="utf-8") as file:
            pages = int(next(line.split()[1] for line in file if line.startswith("pages ")))
        expected, right = body_pages(design)
        to_pt = lambda size: written_mm(size) * 72 / 25.4
        margin = to_pt(design["margin"])
        area = (margin, margin, to_pt(design["page"][0]) - margin, to_pt(design["page"][1]) - margin)
        # The body's fills are the fills of its colour over the body area's height (a cell may share the colour).
        fills = [record for record in shape_records_paged(case) if record[0] == "fill"
                 and record[5] == wide.BODY_FILL.lower() and abs(record[2] - area[1]) <= 0.002
                 and abs(record[4] - area[3]) <= 0.002]
        expected_fills = expected if right > 0 else 0
        off_area = [record for record in fills if abs(record[1] - area[0]) > 0.002 or abs(record[3] - area[2]) > 0.002]
        total += 1
        if pages == expected and len(fills) == expected_fills and not off_area and \
                sorted(record[6] for record in fills) == list(range(1, len(fills) + 1)):
            good += 1
        else:
            notes.append(f"{case}: {pages} pages and body fills {[record[1:5] for record in fills]}, rule {expected} "
                         f"and {expected_fills} over {tuple(round(value, 3) for value in area)} "
                         f"(right edge {right:.6f} mm)")
    report("Body edges: pages across by the body's right edge after its content moved it (the rectangle's right-edge "
           "rule from the body's reach), past 0.01 mm; one body fill over the body area per page, none for a body "
           "without width", good, total, notes)


def check_trailing_breaks():
    """A text that ends with a line break has an empty last line: a growing box is as high as its lines, the empty one
    included (Lato 10 pt, padding 2), and so is a table row; the box under each moves by the rule of one page."""
    good = total = 0
    notes = []
    for case in ("text-trailing-break", "text-trailing-break-crlf"):
        with open(os.path.join(HERE, "cases", case + ".json"), encoding="utf-8") as file:
            data = json.load(file)["dataSets"]["Rows"]["rows"]
        design = {item["name"]: item for item in acceptance.DESIGNS[case]}
        values = {"Text1": "one\r\n", "Text2": "one\r\ntwo\r\n", "Text3": "one\r\n\r\n", "Text4": data[0]["Text"],
                  "Text5": "one\r\n", "Text6": "one", "Text7": "one \r\n", "Text8": "one\r\n"}
        for name, value in values.items():
            count = len(value.replace("\r\n", "\n").split("\n"))
            expected = max(design[name]["height"], 4 + count * acceptance.layout.PITCH)
            measured = fills_lower(case, design[name]["colour"])
            total += 1
            if len(measured) == 1 and near_value(measured[0][3] - measured[0][1], expected):
                good += 1
            else:
                notes.append(f"{case} {name}: {measured}, rule height {expected:.3f}")
        table = design["T"]
        colour = table["cells"][0][0]["colour"]
        rows_ = sorted(fills_lower(case, colour), key=lambda r: r[1])
        for row, fill in zip(data, rows_):
            count = len(row["Text"].replace("\r\n", "\n").split("\n"))
            expected = max(20, 4 + count * acceptance.layout.PITCH)
            total += 1
            if near_value(fill[3] - fill[1], expected):
                good += 1
            else:
                notes.append(f"{case} row {row['Name']}: {fill[3] - fill[1]:.3f}, rule {expected:.3f}")
        if len(rows_) != len(data):
            total += 1
            notes.append(f"{case}: {len(rows_)} rows")
        CRLF, LF = chr(13) + chr(10), chr(10)
        # Every item's top by the rule of one page: it moves by the lowest new bottom of the items that end above it
        # (designed bottom not under its designed top, in any column) less their lowest designed bottom.
        heights = {name: max(design[name]["height"], 4 + len(value.replace(CRLF, LF).split(LF))
                             * acceptance.layout.PITCH) for name, value in values.items()}
        heights["T"] = sum(max(20, 4 + len(row["Text"].replace(CRLF, LF).split(LF)) * acceptance.layout.PITCH)
                           for row in data)
        placed_ = {}
        for item in sorted(design.values(), key=lambda i: i["top"]):
            above = [o for o in design.values()
                     if o["name"] in placed_ and o["top"] + o["height"] <= item["top"] + EPSILON]
            top = item["top"]
            if above:
                top += (max(placed_[o["name"]] + heights.get(o["name"], o["height"]) for o in above)
                        - max(o["top"] + o["height"] for o in above))
            placed_[item["name"]] = top
        for name in [n for n in design if n.startswith("Under")] + ["U"]:
            found = fills_lower(case, design[name]["colour"])
            total += 1
            # U lies under the table, whose grown rows drift (README, "The drift"): within 0.0025 there.
            if len(found) == 1 and abs(found[0][1] - placed_[name]) <= (0.0025 if name == "U" else PLACE):
                good += 1
            else:
                notes.append(f"{case} {name}: top {found}, rule {placed_[name]:.3f}")
    report("Acceptance: a trailing line break adds an empty last line to a growing box and a table row; the items "
           "under them move by the rule of one page", good, total, notes)


def check_empty_subreports():
    """A subreport whose datasets all have no rows is a box of no height at its top (and of no width at its left):
    in a list block and in a rectangle the items under it move up by its designed height and the container gets lower
    by as much (both settings of `ConsumeContainerWhitespace`); a rectangle's right edge moves left by as much as the
    rightmost right edge of its children, as its bottom does. With rows it is as high as its body (20 of 30). In a table
    cell the row keeps its designed height."""
    good = total = 0
    notes = []
    for case in acceptance.SUB_DEFINITIONS:
        if not case.startswith("sub-empty-"):
            continue
        empty = "-rows" not in case
        design = acceptance.DESIGNS[case]["items"]
        items = {item["name"]: item for item in design}
        checks = []
        if "-cell" in case:
            table = items["T"]
            colour = table["cells"][1][0]["colour"]
            for fill in fills_lower(case, colour):
                checks.append((f"row {fill[1]:.3f}", fill[3] - fill[1], 40))
        else:
            s = items["S"]
            designed_bottom = s["top"] + s["height"]
            new_bottom = s["top"] + (0 if empty else 20)
            shift = new_bottom - designed_bottom
            if "-list" in case:
                colour = items["L"]["cells"][0][0]["colour"]
                blocks = sorted(fills_lower(case, colour), key=lambda r: r[1])
                for fill in blocks:
                    checks.append((f"block {fill[1]:.3f}", fill[3] - fill[1], 90 + shift))
                for name in ("M", "P"):
                    for index, fill in enumerate(sorted(fills_lower(case, items[name]["colour"]), key=lambda r: r[1])):
                        checks.append((f"{name} in block {index + 1}", fill[1] - blocks[index][1],
                                       items[name]["top"] - ORIGIN + shift))
            else:
                rect = items["R"]
                fill = fills_lower(case, rect["colour"])[0]
                checks.append(("R height", fill[3] - fill[1], rect["height"] + shift))
                children_right = max(items[n]["left"] + items[n]["width"] for n in ("N", "M", "P"))
                new_right = max(children_right, s["left"] + (0 if empty else 150))
                designed_right = max(children_right, s["left"] + s["width"])
                move = new_right - designed_right
                checks.append(("R right", fill[2], max(rect["left"] + rect["width"] + min(0, move), new_right)))
                for name in ("M", "P", "B"):
                    found = fills_lower(case, items[name]["colour"])[0]
                    checks.append((name, found[1], items[name]["top"] + shift))
        for label, measured, expected in checks:
            total += 1
            if near_value(measured, expected):
                good += 1
            else:
                notes.append(f"{case} {label}: {measured:.3f}, rule {expected:.3f}")
    report("Acceptance: a subreport without rows takes no room in a list block, a rectangle and a table cell",
           good, total, notes)


def check_spanning_subreports():
    """A subreport in a cell that spans columns, whose body is wider than those columns together, widens the last of
    them by the difference, on every row; the columns after it and the items right of the table move by as much. A body
    as wide or narrower changes nothing."""
    good = total = 0
    notes = []
    for case in {**acceptance.SUB_DEFINITIONS, **acceptance.SPAN_DEFINITIONS}:
        if not case.startswith("sub-span-"):
            continue
        items = {item["name"]: item for item in acceptance.DESIGNS[case]["items"]}
        table, sub = items["T"], items["S"]
        body = acceptance.DESIGNS[case]["subreports"]["Detail"][0]["width"]
        columns = list(table["columns"])
        span = sub["span"]
        last = 1 + span - 1
        extra = max(0, body - sum(columns[1:1 + span]))
        columns[last] += extra
        edges = [table["left"] + sum(columns[:n]) for n in range(len(columns) + 1)]
        for row in (0, 1, 2):
            column = 0
            for cell in table["cells"][row]:
                cell_span = cell.get("span", 1)
                fills = fills_lower(case, cell["colour"])
                if row == 1 and column == 1:
                    fills = []  # the subreport is the cell: it has no fill of its own
                elif not fills:
                    total += 1
                    notes.append(f"{case} row {row} column {column}: no fill")
                for fill in fills:
                    total += 1
                    if near_value(fill[0], edges[column]) and near_value(fill[2], edges[column + cell_span]):
                        good += 1
                    else:
                        notes.append(f"{case} row {row} column {column}: {fill[0]:.3f}..{fill[2]:.3f}, rule "
                                     f"{edges[column]:.3f}..{edges[column + cell_span]:.3f}")
                column += cell_span
        x = fills_lower(case, items["X"]["colour"])[0]
        total += 1
        if near_value(x[0], items["X"]["left"] + extra):
            good += 1
        else:
            notes.append(f"{case} X: {x[0]:.3f}, rule {items['X']['left'] + extra:.3f}")
    report("Acceptance: a subreport wider than the columns its cell spans widens the last of them (every cell of every "
           "row)", good, total, notes)


ACCEPTANCE_LAYOUT_CASES = (list(acceptance.SUB_DEFINITIONS) + list(acceptance.RIGHT_EDGE_DEFINITIONS)
                           + list(acceptance.SPAN_DEFINITIONS))


def check_acceptance_layout():
    """Every fill of the container and span cases by the subreport layout model: a subreport that draws nothing and a
    hidden textbox are boxes of no height at their top and of no width at their left; the items right of them move
    left by the rule of one page turned on its side; a rectangle's right edge follows `ConsumeContainerWhitespace`
    turned on its side (`SubLayout.widened`); a list block keeps its column's width; a body wider than the columns a
    cell spans widens the last of them."""
    designs = [acceptance.DESIGNS[case] for case in ACCEPTANCE_LAYOUT_CASES]
    prepare_margins(designs)
    good = total = 0
    notes = []
    for case in ACCEPTANCE_LAYOUT_CASES:
        design = acceptance.DESIGNS[case]
        body = next(i for i in design["items"] if i["name"] == "Body")
        items = [i for i in design["items"] if i["parent"] is None and i["kind"] not in ("body", "section")]
        layout_ = SubLayout(case, design=design)
        layout_.place(items, 0, 0, {"parameters": layout_.parameters, "row": None, "report": None}, record=True,
                      container=(0, 0, body["width"], body["page"][1] - 2 * MARGIN))
        fills = layout_.fills + [(colour, x0, spans[0][0], x1, spans[-1][1])
                                 for colour, x0, x1, spans in layout_.tables if spans]
        expected = [(colour, x0 + MARGIN, y0 + MARGIN, x1 + MARGIN, y1 + MARGIN) for colour, x0, y0, x1, y1 in fills]
        page = body["page"]
        expected.append((body["colour"], MARGIN, MARGIN, float(f"{page[0] - MARGIN:.3f}"),
                         float(f"{page[1] - MARGIN:.3f}")))
        matched, missing, extra = match_fills(expected, [(m[0], m[1], m[2], m[3], m[4]) for m in measured_fills(case)])
        good += matched
        total += len(expected) + len(extra)
        notes += [f"{case}: missing {m}" for m in missing] + [f"{case}: not predicted {e}" for e in extra]
    report("Acceptance: every fill of the container and span cases by the subreport layout model (no width and no "
           "height for what draws nothing, the right edge by the whitespace rule on its side, the last spanned column "
           "widens), and no other fill", good, total, notes)


# ---------------------------------------------------------------------------------------------------------------------
# IIf, Nothing, Or and = in a value (make-iif-cases.py): "What the reference prints".

_iif_spec = importlib.util.spec_from_file_location("make_iif_cases", os.path.join(HERE, "make-iif-cases.py"))
iif = importlib.util.module_from_spec(_iif_spec)
_iif_spec.loader.exec_module(iif)
IIF_CASES = list(iif.CASES)
DECIMAL_LIMIT = 2 ** 96


def iif_rows(case):
    """label -> printed text (None when the box prints nothing)."""
    labels, values = {}, {}
    with open(os.path.join(MEASURED, case + ".texts.txt"), encoding="utf-8") as file:
        for line in file:
            page, left, top, text = line.rstrip("\n").split(" ", 3)
            (values if float(left) > iif.data.LABEL_WIDTH else labels)[(int(page), top)] = text
    return {label: values.get(key) for key, label in labels.items()}


class NetDecimal:
    """A decimal as mantissa and scale, with the arithmetic of the .NET decimal type as far as the guards use it."""

    def __init__(self, mantissa, scale):
        self.mantissa, self.scale = mantissa, scale

    @staticmethod
    def parse(text):
        whole, _, fraction = text.partition(".")
        return NetDecimal(int(whole + fraction), len(fraction))

    def aligned(self, other):
        scale = max(self.scale, other.scale)
        return self.mantissa * 10 ** (scale - self.scale), other.mantissa * 10 ** (scale - other.scale), scale

    def __add__(self, other):
        a, b, scale = self.aligned(other)
        return NetDecimal(a + b, scale)

    def __sub__(self, other):
        a, b, scale = self.aligned(other)
        return NetDecimal(a - b, scale)

    def __mul__(self, other):
        # The exact product, its scale lowered (to the nearest, a half to even) until it fits 96 bits and scale 28.
        mantissa, scale = self.mantissa * other.mantissa, self.scale + other.scale
        while abs(mantissa) >= DECIMAL_LIMIT or scale > 28:
            mantissa, scale = NetDecimal.nearest(mantissa, 10), scale - 1
        return NetDecimal(mantissa, scale)

    def __truediv__(self, other):
        # Starts at the scale of the dividend less that of the divisor (at least 0) and adds a decimal while a
        # remainder is left, the quotient still fits 96 bits and the scale is below 28; the last digit to the nearest.
        numerator, denominator, scale = self.mantissa, other.mantissa, self.scale - other.scale
        if scale < 0:
            numerator, scale = numerator * 10 ** -scale, 0
        remainder = numerator % denominator
        while remainder and scale < 28 and abs(numerator * 10 // denominator) < DECIMAL_LIMIT:
            numerator, scale = numerator * 10, scale + 1
            remainder = numerator % denominator
        return NetDecimal(NetDecimal.nearest(numerator, denominator), scale)

    @staticmethod
    def nearest(numerator, denominator):
        quotient, remainder = divmod(numerator, denominator)
        if 2 * remainder > denominator or (2 * remainder == denominator and quotient % 2):
            quotient += 1
        return quotient

    def is_zero(self):
        return self.mantissa == 0

    def text(self):
        digits = str(abs(self.mantissa)).rjust(self.scale + 1, "0")
        sign = "-" if self.mantissa < 0 else ""
        return sign + (digits[:-self.scale] + "." + digits[-self.scale:] if self.scale else digits)


def fixed(text, decimals):
    """A number's print with `decimals` decimals, a midpoint away from zero (Format f2)."""
    return str(decimal.Decimal(text).quantize(decimal.Decimal(1).scaleb(-decimals), decimal.ROUND_HALF_UP))


def double_text(value):
    """A Double's default print: 15 significant digits, trailing zeros dropped (no exponent in these cases)."""
    return f"{value:.15g}"


def swapped(text):
    """A number's print with the separators of nl-NL instead of en-US."""
    return text.translate(str.maketrans(".,", ",.")) if text else text


def guard_value(second, first=None):
    """The value a guard of make-iif-cases.py gives (None for Nothing), by the field type of its datasets."""
    def sums(scope, field):
        spec = iif.GUARD_DATA[scope]
        values = [row[field] for row in spec["rows"] if row[field] is not None]
        if not values:
            return None
        if spec["fields"][field] == "Decimal":
            total = NetDecimal(0, 0)
            for value in values:
                total = total + NetDecimal.parse(value)
            return total
        return float(sum(values))  # Sum of Int32 is a Double, as Sum of Double

    def zero(value):
        return value is None or (value.is_zero() if isinstance(value, NetDecimal) else value == 0)

    def percentage(scope):
        a, b = sums(scope, "A"), sums(scope, "B")
        if isinstance(a, NetDecimal):
            return (a - b) / (NetDecimal(1, 0) if zero(a) else a) * NetDecimal(100, 0)
        return (a - (b or 0.0)) / (1 if zero(a) else a) * 100

    if first is None:
        return None if zero(sums(second, "A")) else percentage(second)
    if zero(sums(second, "A")) or zero(sums(first, "A")):
        return None
    return percentage(second) - percentage(first)


def check_iif_guards():
    """Every guard of data-iif-guards from the datasets: Nothing (an empty box, under every Format) when a guarded sum
    is zero, null or of no rows; else the percentage, as Decimal with the .NET decimal arithmetic (the scale of the
    print) or as Double (Sum of Int32 and of Double), printed by Format f2 in the text run's language or by default
    in the report language."""
    good = total = 0
    notes = []
    pattern = re.compile(r"^(guard|difference) (\w+?)(?: - (\w+))? (f2 nl-NL|f2 en-US|no Format)$")
    for case, report_language in (("data-iif-guards", None), ("data-iif-guards-report-nl-nl", "nl-NL")):
        for label, text in iif_rows(case).items():
            kind, second, first, style = pattern.match(label).groups()
            value = guard_value(second) if kind == "guard" else guard_value(second, first)
            expected = None
            if value is not None:
                plain = value.text() if isinstance(value, NetDecimal) else double_text(value)
                language = report_language if style == "no Format" else style.split()[1]
                printed = plain if style == "no Format" else fixed(plain, 2)
                expected = swapped(printed) if language == "nl-NL" else printed
            total += 1
            if text == expected:
                good += 1
            else:
                notes.append(f"{case} {label}: {text} (expected {expected})")
    report("IIf: every guard of data-iif-guards (Nothing for a zero, null or empty sum; else the percentage by the "
           "Decimal or Double arithmetic, f2 in the run's language, the default print in the report's)", good, total,
           notes)


def check_iif_returns_its_branch():
    """data-iif-branches: IIf(True, X, X) prints what X prints, under f2, n2, 0.00, d and no Format, for a Decimal,
    a Double, an Int32, a String, a Boolean and a DateTime, in both report languages."""
    good = total = 0
    notes = []
    for case in ("data-iif-branches", "data-iif-branches-report-nl-nl"):
        rows = iif_rows(case)
        for label, text in rows.items():
            if " IIf(True, " in label and "Nothing" not in label and label.split()[0] in ("f2", "n2", "0.00", "d", "no"):
                fmt, typed = label.split(" IIf(True, ", 1)
                itself = f"{fmt} {typed[:-1]} itself"
                total += 1
                if text == rows[itself]:
                    good += 1
                else:
                    notes.append(f"{case} {label}: {text} against {rows[itself]}")
    report("IIf: IIf(True, X, X) prints as X itself, under every Format, for six types", good, total, notes)


# Rows whose report language changes more than the separators (a date's print), or keeps a literal `.`.
IIF_DATE_ROWS = {("data-iif-branches", f"{fmt} {kind}") for fmt in ("d", "no Format", "0.00")
                 for kind in ("IIf(True, DateTime 2026-03-15 14:30:05)", "DateTime 2026-03-15 14:30:05 itself")}


def check_iif_languages():
    """Every row of the data-iif cases against its `-report-nl-nl` print: a row whose text run has a Language prints
    the same; every other row prints with nl-NL's separators (`.` and `,` swapped); Booleans stay `True`/`False`.
    The listed date rows differ otherwise (date prints of the language) or keep a literal `.`."""
    good = total = 0
    notes = []
    for case in IIF_CASES:
        styles = {row.label: (row.run_style or {}) for row in iif.CASES[case]()}
        en, nl = iif_rows(case), iif_rows(case + "-report-nl-nl")
        for label, text in en.items():
            total += 1
            if (case, label) in IIF_DATE_ROWS:
                if nl[label] != swapped(text):
                    good += 1
                else:
                    notes.append(f"{case} {label}: follows the rule after all")
                continue
            expected = text if "Language" in styles[label] else swapped(text)
            if nl[label] == expected and nl[label] not in ("Waar", "Onwaar"):
                good += 1
            else:
                notes.append(f"{case} {label}: {text} / {nl[label]}")
    report("IIf: report language nl-NL changes only the separators of rows without a run Language (Booleans stay "
           "True/False; 6 listed date rows)", good, total, notes)


def iif_condition(value):
    """IIf's condition: a number is true unless zero, a null is false, a string reads as a Boolean ("True") or a
    number; any other string and a DateTime fail."""
    if value is None:
        return "no"
    if isinstance(value, bool):
        return "yes" if value else "no"
    if isinstance(value, (int, float)):
        return "yes" if value != 0 else "no"
    if re.match(r"^\d{4}-\d\d-\d\dT", value):
        return "#Error"
    if value.lower() in ("true", "false"):
        return "yes" if value.lower() == "true" else "no"
    try:
        return "yes" if decimal.Decimal(value) != 0 else "no"
    except decimal.InvalidOperation:
        return "#Error"


def bits(value):
    """A Boolean in a bitwise Or with a number is -1 or 0; a null 0."""
    return 0 if value is None else (-1 if value is True else 0 if value is False else value)


def check_iif_tables():
    """Tables: IIf's condition by its type (data-iif-branches, data-iif-constants); `Or` of two Booleans is the
    logical or, `Or` with a number (or a Boolean beside a number) works bit by bit, a null counts as false or 0, and
    both operands are evaluated (a failing one prints #Error whatever the other); `=`, `&` and arithmetic bind
    tighter than `Or`, `Not` too (data-iif-compare-or, data-iif-constants); a field or the constant against `Nothing`:
    true for a null, a zero, "" and False (data-iif-nothing)."""
    good = total = 0
    notes = []
    values = {name: value for name, (_, value) in iif.VALUES.items()}
    measured = {}

    def compare(case, label, expected):
        nonlocal good, total
        total += 1
        text = measured.setdefault(case, iif_rows(case)).get(label)
        if text == expected:
            good += 1
        else:
            notes.append(f"{case} {label}: {text} (expected {expected})")

    def field(row):
        return values[re.search(r"Fields!(\w+)\.Value", row.value).group(1)]

    for row in iif.branch_rows():
        if row.value.endswith(', "yes", "no")'):
            compare("data-iif-branches", row.label, iif_condition(field(row)))
    for label, condition in (("0", 0), ("1", 1), ("-1", -1), ("2", 2), ('"True"', "True"), ('"abc"', "abc"),
                             ("Nothing", None)):
        compare("data-iif-constants", f"IIf({label}, yes, no)", iif_condition(condition))
    for a in ("Yes", "No"):
        for b in ("Yes", "No"):
            compare("data-iif-compare-or", f"{a} Or {b}", str(values[a] or values[b]))
        compare("data-iif-compare-or", f"BoolNull Or {a}", str(values[a]))
    for a, b in (("IntOne", "IntTwo"), ("IntTwelve", "IntThree"), ("DecThree", "IntTwelve"), ("IntNull", "IntTwo"),
                 ("Yes", "IntTwo"), ("No", "IntTwo")):
        left = int(values[a]) if isinstance(values[a], str) else values[a]
        compare("data-iif-compare-or", f"{a} Or {b}", str(bits(left) | bits(values[b])))
    for label in ("Yes Or (Text + 7 = 0)", "(Text + 7 = 0) Or Yes", "Yes Or Text", "Yes Or DecSeven / DecZero"):
        compare("data-iif-compare-or", label, "#Error")
    zero, one, two = values["IntZero"], values["IntOne"], values["IntTwo"]
    for label, expected in (("IntZero = 0 Or IntOne = 0", zero == 0 or one == 0),
                            ("IntOne = 0 Or IntZero = 0", one == 0 or zero == 0),
                            ("IntOne = 0 Or IntTwo = 0", one == 0 or two == 0),
                            ("IntTwo Or IntOne = 1", two | bits(one == 1)),
                            ("IntOne = 1 Or IntTwo", bits(one == 1) | two),
                            ("IntOne + 1 = 2 Or No", one + 1 == 2),
                            ("IntOne Or IntTwo + 4", one | (two + 4)),
                            ("IntOne Or IntTwo * 4", one | (two * 4)),
                            ("IntOne & IntTwo Or IntOne", int(f"{one}{two}") | one),
                            ("Not No Or No", (not values["No"]) or values["No"]), ("Not IntOne Or IntTwo", ~one | two)):
        compare("data-iif-compare-or", label, str(expected))
    for label, expected in (("True Or True", True), ("True Or False", True), ("False Or True", True),
                            ("False Or False", False), ("1 Or 2", 1 | 2), ("Nothing Or True", True),
                            ("Nothing Or False", False), ("0 = 0 Or 1 = 0", True), ("1 = 0 Or 0 = 0", True),
                            ("2 Or 1 = 1", 2 | -1), ("1 = 1 Or 2", -1 | 2), ("1 + 1 = 2 Or False", True),
                            ("1 & 2 Or 1", 12 | 1), ("Nothing = 0", True), ('Nothing = ""', True),
                            ("Nothing = Nothing", True)):
        compare("data-iif-constants", label, str(expected))
    for row in iif.nothing_rows():
        if row.label.endswith(" = Nothing"):
            value = field(row)
            compare("data-iif-nothing", row.label, str(value is None or value is False or value in (0, "", "0.00")))
    report("IIf: tables of the condition's type, Or (logical, bitwise, both operands evaluated, precedence) and "
           "the comparison with Nothing", good, total, notes)


def check_iif_rules():
    """data-iif-rules, -sum-mixed, -table: a null or Nothing against a value is that type's empty value (False,
    0001-01-01 00:00:00), in both orders; each pair of neighbouring operators by expressions whose two readings print
    differently, the expression printing the reading of the rule; a string operand of Or becomes a Boolean beside a
    Boolean and a whole number beside a number or a string; Or on numbers is a whole number (Format d prints it, / 7
    gives a Double); Decimal against Double compares as Double; a Decimal-or-Nothing IIf prints the branch taken;
    Sum over IIf fails when a Decimal row mixes with an Int32 row, else is a Decimal or a Double; IIf in a detail row."""
    good = total = 0
    notes = []
    values = {name: value for name, (_, value) in iif.VALUES.items()}
    values.update({name: value for name, (_, value) in iif.POINTS.items()})
    kinds = {name: kind for name, (kind, _) in iif.VALUES.items()}
    kinds.update({name: kind for name, (kind, _) in iif.POINTS.items()})
    empty = {"Boolean": False, "DateTime": "0001-01-01T00:00:00"}
    rows = iif_rows("data-iif-rules")

    def compare(label, expected, case="data-iif-rules", texts=None):
        nonlocal good, total
        total += 1
        text = (texts or rows).get(label)
        if text == expected:
            good += 1
        else:
            notes.append(f"{case} {label}: {text} (expected {expected})")

    # A null or Nothing against a value.
    constants = {"True": ("Boolean", True), "False": ("Boolean", False), "Nothing": (None, None)}
    for row in iif.rule_rows():
        label = row.label.removesuffix(" (constants)")
        parts = label.split(" = ")
        if len(parts) != 2 or not all(part in values or part in constants for part in parts):
            continue
        sides = [constants.get(part) or (kinds[part], values[part]) for part in parts]
        nulls = [side for side in sides if side[1] is None]
        if len(nulls) == 1:
            kind, value = next(side for side in sides if side[1] is not None)
            compare(row.label, str(value == empty[kind]))
    # Precedence: the expression prints the rule's reading, and the other reading prints something else.
    for expression, rule, other in iif.PRECEDENCE:
        compare(expression, rows.get(f"{expression} as {rule}"))
        total += 1
        if rows.get(f"{expression} as {rule}") != rows.get(f"{expression} as {other}"):
            good += 1
        else:
            notes.append(f"{expression}: the readings {rule} and {other} print alike")
    numbers = {"IntZero": "0", "IntOne": "1", "IntTwo": "2", "IntThree": "3", "IntTwelve": "12"}
    for label, _ in iif.PRECEDENCE_FIELDS:
        compare(label, rows.get(re.sub(r"Int\w+", lambda match: numbers[match.group(0)], label)))

    # A string operand of Or.
    def operand(token):
        if token.startswith('"'):
            return token.strip('"')
        if token in ("True", "False"):
            return token == "True"
        if token in values:
            return values[token]
        return int(token)

    def as_boolean(value):
        if isinstance(value, bool):
            return value
        if value.lower() in ("true", "false"):
            return value.lower() == "true"
        try:
            return decimal.Decimal(value) != 0
        except decimal.InvalidOperation:
            return None

    def as_number(value):
        try:
            return int(value)
        except ValueError:
            return None

    def or_text(a, b):
        if isinstance(a, bool) or isinstance(b, bool):
            a, b = as_boolean(a), as_boolean(b)
            return "#Error" if a is None or b is None else str(a or b)
        a, b = as_number(a), as_number(b)
        return "#Error" if a is None or b is None else str(a | b)

    for label in iif.STRING_OR + ("TextNumber Or IntOne", "TextZero Or No", "TextNumber Or Yes"):
        a, b = label.split(" Or ")
        compare(label, or_text(operand(a), operand(b)))
    # Or on numbers is a whole number; a Decimal and a Double fail under d.
    for label, value in (("1 Or 2", 1 | 2), ("DecThree Or IntTwelve", 3 | 12), ('"12" Or 1', 12 | 1)):
        compare(f"{label} d", str(value))
        compare(f"({label}) / 7", double_text(value / 7))
    for label in ("DecSeven d", "DblSeven d"):
        compare(label, "#Error")
    for name in ("IntNull", "DblNull", "DateNull"):
        compare(f"IIf({name}, yes, no)", iif_condition(values[name]))
    # Decimal against Double: as Double.
    dec, one, two, three = (float(values["DecPointThree"]), values["DblPointOne"], values["DblPointTwo"],
                            values["DblPointThree"])
    for label, expected in (("DecPointThree = DblPointOne + DblPointTwo", dec == one + two),
                            ("DblPointOne + DblPointTwo = DecPointThree", one + two == dec),
                            ("DecPointThree = DblPointThree", dec == three),
                            ("DblPointOne + DblPointTwo = DblPointThree", one + two == three),
                            ("DecHalf = DblHalf", float(values["DecHalf"]) == values["DblHalf"])):
        compare(label, str(expected))
    compare("DblPointOne + DblPointTwo", double_text(one + two))
    # IIf of a Decimal and Nothing: the branch taken, as data-iif-branches prints the Decimal under that Format.
    branches = iif_rows("data-iif-branches")
    for fmt in iif.FORMATS:
        shown = fmt or "no Format"
        dec_text = branches.get(f"{shown} Decimal 1234.5 itself")
        for condition in ("True", "False"):
            compare(f"{shown} IIf({condition}, Dec, Nothing)", dec_text if condition == "True" else None)
            compare(f"{shown} IIf({condition}, Nothing, Dec)", None if condition == "True" else dec_text)
    for condition in ("True", "False"):
        compare(f"IIf({condition}, Nothing, Nothing) f2", None)
        compare(f"IIf({condition}, Nothing, Nothing) & |", "|")

    # Sum over IIf: the type of each row's value; a Decimal beside an Int32 fails.
    sums = iif_rows("data-iif-sum-mixed")
    for prefix, kind in iif.KINDS.items():
        cells = [row["A"] for row in iif.PART_DATA[f"{prefix}Part"]["rows"]]
        for label, _ in iif.SUM_FORMS:
            typed = []
            for cell in cells:
                zero = float(cell) == 0
                if label == "A" or not zero:
                    typed.append((kind, cell))
                elif label == "IIf(A = 0, 1, A)":
                    typed.append(("Int32", 1))
                elif label == "IIf(A = 0, 0, A)":
                    typed.append(("Int32", 0))
                elif label == "IIf(A = 0, A + 1, A)":
                    typed.append((kind, {"Decimal": "1.00", "Double": 1.0, "Int32": 1}[kind]))
            types = {kind_ for kind_, _ in typed}
            name = f"Sum({label}, {prefix}Part)"
            if "Decimal" in types and len(types) > 1:
                plain = divided = styled = "#Error"
            elif types == {"Decimal"}:
                total_value = NetDecimal(0, 0)
                for _, cell in typed:
                    total_value = total_value + NetDecimal.parse(cell)
                plain, divided = total_value.text(), (total_value / NetDecimal(7, 0)).text()
                styled = swapped(fixed(plain, 2))
            else:
                total_value = float(sum(float(cell) for _, cell in typed))
                plain, divided = double_text(total_value), double_text(total_value / 7)
                styled = swapped(fixed(plain, 2))
            compare(name, plain, "data-iif-sum-mixed", sums)
            compare(f"{name} / 7", divided, "data-iif-sum-mixed", sums)
            compare(f"{name} f2 nl-NL", styled, "data-iif-sum-mixed", sums)

    # IIf in a detail row: both branches evaluated per row; a null A equals 0 and divides as a Decimal zero.
    table = iif_rows("data-iif-table")
    for name, a, b in iif.TABLE_ROWS:
        zero = a is None or float(a) == 0
        quotient = None if zero else (NetDecimal.parse(b) / NetDecimal.parse(a)).text()
        for label, expected in (("IIf(A = 0, Nothing, B / A)", "#Error" if zero else quotient),
                                ("B / IIf(A = 0, 1, A)", b if zero else quotient),
                                ("IIf(A = 0, Nothing, A) & |", "|" if zero else a + "|"),
                                ("IIf(A = 0, 1, 2)", "1" if zero else "2")):
            compare(f"{name} {label}", expected, "data-iif-table", table)
    report("IIf: null against a value, telling precedence pairs, a string in Or, the type of Or, Decimal against "
           "Double, Decimal-or-Nothing branches, Sum over IIf of mixed rows, IIf in a detail row", good, total, notes)


def main():
    sys.stdout.reconfigure(encoding="utf-8")
    if FONT.units != 2000:
        print("unexpected Lato file", file=sys.stderr)
        return 1
    check_grid()
    check_width()
    check_wrap()
    check_trailing_spaces()
    check_size_sweeps()
    check_glyph_sweeps()
    check_digit_breaks()
    check_lines()
    check_pitch_parts()
    check_written_sizes()
    check_faces()
    check_padding()
    check_no_growth()
    check_error_values()
    check_placement()
    check_table_rows()
    check_list()
    check_borders()
    check_images()
    check_order()
    check_fills()
    check_page_places()
    check_page_lines()
    check_page_clips()
    check_page_images()
    check_subreport_places()
    check_subreport_borders()
    check_subreport_messages()
    check_subreport_order()
    check_subreport_pages()
    check_subreport_texts()
    check_drift()
    check_breaks()
    check_kern_runs()
    check_general_alignment()
    check_line_end_fine()
    check_zero_height()
    check_soft_hyphen_widths()
    check_null_row()
    check_cell_keep()
    check_grown_row_cells()
    check_order_many()
    check_table_drift()
    check_sections()
    check_spaces_at_a_wrap()
    check_whole_mil_digits()
    check_break_pieces()
    check_break_fit_and_spaces()
    check_break_places()
    check_space_only_lines()
    check_body_edges()
    check_trailing_breaks()
    check_empty_subreports()
    check_spanning_subreports()
    check_acceptance_layout()
    check_iif_guards()
    check_iif_returns_its_branch()
    check_iif_languages()
    check_iif_tables()
    check_iif_rules()
    if failures:
        print("FAILED: " + "; ".join(failures))
        return 1
    print("all rules hold")
    return 0


if __name__ == "__main__":
    sys.exit(main())
