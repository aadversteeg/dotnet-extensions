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

HERE = os.path.dirname(os.path.abspath(__file__))
MEASURED = os.path.join(HERE, "measured")

_spec = importlib.util.spec_from_file_location("make_cases", os.path.join(HERE, "make-cases.py"))
cases = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(cases)
FONT = cases.REGULAR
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
            align_good += same(found[0][0], right_start(clip[0], clip[2] - clip[0], w))
            if wrapped_right:
                clip, found = wrapped_right
                first = min(found, key=lambda item: item[1])
                align_total += 1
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
        x = inside(clip, measured)[0][0]
        inner = clip[2] - clip[0]
        expected = right_start(clip[0], inner, w) if "Right" in name else centre_start(clip[0], inner, w)
        total += 1
        good += same(x, expected)
    report("T2: trailing space in right and centre alignment", good, total)


def check_lines():
    measured = lines("t3-lines")
    units = FONT.units
    ascent, descent = 2233, 599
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


def main():
    if FONT.units != 2000:
        print("unexpected Lato file", file=sys.stderr)
        return 1
    check_grid()
    check_width()
    check_wrap()
    check_trailing_spaces()
    check_lines()
    if failures:
        print("FAILED: " + "; ".join(failures))
        return 1
    print("all rules hold")
    return 0


if __name__ == "__main__":
    sys.exit(main())
