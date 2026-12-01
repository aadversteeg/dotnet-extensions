"""Checks the rules of README.md, "What the reference does", against measured/ and the Lato files.

Usage: python verify.py

Prints one count line per rule and every known exception by name, and exits with 1 when a measured value does not
follow its rule, or when a known exception follows the rule after all (then the list below is out of date).
Needs fontTools; the font, the kerning and the case sentences come from make-cases.py.
"""

import importlib.util
import math
import os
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
            for x, baseline, _ in lines(case):
                total += 2
                good += same(placed(x), x) + (abs(placed(baseline) - baseline) <= precision(baseline))
    report("Grid: text origins (x and baseline) on the mil grid of the body, within the digits the PDF writes", good,
           total)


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


def table_rows(case, table):
    """The rows a table prints, in order: (design row, data row, rows of its group, height). A static row hidden by
    the constant or by an expression that gives true is left out; the detail row repeats per data row; a group prints
    its rows once per key, keys in the order they first appear; a row is as high as designed or as its tallest cell."""
    data = case_rows(case)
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
    if failures:
        print("FAILED: " + "; ".join(failures))
        return 1
    print("all rules hold")
    return 0


if __name__ == "__main__":
    sys.exit(main())
