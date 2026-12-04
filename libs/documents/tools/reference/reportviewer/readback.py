"""Reads ReportViewer's PDF prints back into text files (PyMuPDF).

Usage: python readback.py <folder> <case>.pdf ...

Writes, per print, into <folder> (points, three decimals, origin top left of the page, pages from 1):

- <case>.pages.txt: `pdf <version>`, `pages <count>`, then `page <n> <width> <height>` per page;
- <case>.words.txt: every word as `page xMin yMin xMax yMax text` (PyMuPDF's words);
- <case>.lines.txt: every text the PDF draws (one per text line in ReportViewer's prints) as
  `page x baseline fontname size text`: the origin of its first glyph, the font and size the PDF sets;
- <case>.texts.txt: per textbox that prints text, `page left top text` of the clip path that holds its texts (see
  texts()), in the order page, top, left; its lines joined by backslash and n, a backslash written as two;
- <case>.shapes.txt: `fill page x0 y0 x1 y1 colour` per filled path, `stroke page x0 y0 x1 y1 colour width` per
  stroked path (its bounding rectangle), in drawing order;
- <case>.clips.txt: `clip page level x0 y0 x1 y1` per clip path, in drawing order (level 0 = outermost);
- <case>.images.txt: `image page x0 y0 x1 y1 width height` per image (place in points, size in pixels);
- <case>.order.txt, only for a print with a stroked path or an image: `page shape <n>`, `page text <n>` or
  `page image <n>` (line n of shapes.txt, lines.txt or images.txt) per fill, stroke, text and image, in the order the
  page contents draw them;
- <case>.fonts.txt: `font <base name> <type> <encoding> embedded|not-embedded subset|whole <bytes> <family>` per font
  (`unnamed` when the embedded font program has no name table), then
  `operators` with the count of each text spacing operator (TJ Tc Tw Tz Ts) over all content streams.
"""

import glob
import io
import os
import re
import sys

import pymupdf
from fontTools.agl import toUnicode
from fontTools.ttLib import TTFont


def number(value):
    text = f"{value:.3f}"
    return "0.000" if text == "-0.000" else text


def colour(rgb):
    if rgb is None:
        return "none"
    return "#" + "".join(f"{int(part * 255 + 0.5):02x}" for part in rgb)


def pages(document, out):
    out.append(f"pdf {document.metadata['format'].split()[-1]}")
    out.append(f"pages {document.page_count}")
    for index, page in enumerate(document, 1):
        out.append(f"page {index} {number(page.rect.width)} {number(page.rect.height)}")


FONTS = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "..", "assets", "fonts")
# The character PyMuPDF gives a glyph that the PDF draws without a character for it.
UNMAPPED = 0xFFFD
# The ligatures of Unicode's alphabetic presentation forms (ff, fi, fl, ffi, ffl, long st, st): read back as their letters.
LIGATURES = range(0xFB00, 0xFB07)


class GlyphText:
    """The characters of a glyph that the PDF draws without a character for it (a glyph-number font whose ToUnicode map
    lacks it): through the embedded font program, by its cmap, by the ligatures of its GSUB table (a ligature gives its
    letters), or by the glyph's name. A glyph that none of these gives stops the read-back."""

    def __init__(self, document):
        self.document = document
        self.programs = {}

    def program(self, name):
        if name not in self.programs:
            self.programs[name] = None
            for page in self.document:
                for xref, _, _, base, *_ in page.get_fonts(full=True):
                    if re.sub(r"^[A-Z]{6}\+", "", base).replace(" ", "") != name.replace(" ", ""):
                        continue
                    holder = xref
                    descendants = self.document.xref_get_key(xref, "DescendantFonts")
                    if descendants[0] == "array":
                        holder = int(descendants[1].strip("[] ").split()[0])
                    descriptor = self.document.xref_get_key(holder, "FontDescriptor")
                    if descriptor[0] != "xref":
                        continue
                    stream = self.document.xref_get_key(int(descriptor[1].split()[0]), "FontFile2")
                    if stream[0] == "xref":
                        embedded = TTFont(io.BytesIO(self.document.xref_stream(int(stream[1].split()[0]))))
                        self.programs[name] = self.tables(self.original(embedded) or embedded)
                        return self.programs[name]
        return self.programs[name]

    @staticmethod
    def original(embedded):
        """The family's font file that the embedded subset was made from (same full name, same number of glyphs): the
        subset keeps the glyph numbers but drops most glyph names and characters."""
        if "name" not in embedded:
            return None
        name, count = embedded["name"].getDebugName(4), len(embedded.getGlyphOrder())
        for path in sorted(glob.glob(os.path.join(FONTS, "**", "*.ttf"), recursive=True)):
            font = TTFont(path, lazy=True)
            if font["name"].getDebugName(4) == name and len(font.getGlyphOrder()) == count:
                return TTFont(path)
        return None

    @staticmethod
    def tables(font):
        order = font.getGlyphOrder()
        characters = {}
        for code, glyph in sorted((font.getBestCmap() or {}).items(), reverse=True):
            characters[glyph] = chr(code)
        ligatures = {}
        sources = {}
        if "GSUB" in font:
            for lookup in font["GSUB"].table.LookupList.Lookup:
                for subtable in lookup.SubTable:
                    subtable = getattr(subtable, "ExtSubTable", subtable)
                    for first, entries in getattr(subtable, "ligatures", {}).items():
                        for entry in entries:
                            ligatures.setdefault(entry.LigGlyph, [first] + list(entry.Component))
                    for source, target in sorted(getattr(subtable, "mapping", {}).items()):
                        sources.setdefault(target, source)
        return order, characters, ligatures, sources

    def text(self, name, glyph_id):
        tables = self.program(name)
        if tables is None:
            raise ValueError(f"no embedded font program for {name}")
        order, characters, ligatures, sources = tables

        def of(glyph, depth=0):
            if glyph in ligatures and depth < 4:
                parts = [of(part, depth + 1) for part in ligatures[glyph]]
                if all(parts):
                    return "".join(parts)
            if glyph in characters:
                return characters[glyph]
            if glyph in sources and depth < 4:
                return of(sources[glyph], depth + 1)
            named = toUnicode(glyph.split(".")[0])
            return named if named and not glyph.startswith("glyph") else None

        found = of(order[glyph_id]) if 0 <= glyph_id < len(order) else None
        if not found:
            raise ValueError(f"glyph {glyph_id} of {name} has no character")
        return found


def traced(document, glyphs):
    """Per page, the texts the PDF draws: (span, characters per glyph), with glyphs without a character resolved."""
    for index, page in enumerate(document, 1):
        spans = []
        for span in page.get_texttrace():
            texts = [glyphs.text(span["font"], char[1]) if char[0] == UNMAPPED or char[0] in LIGATURES else chr(char[0])
                     for char in span["chars"]]
            spans.append((span, texts))
        yield index, page, spans


def words(document, out, glyphs):
    """PyMuPDF's words (their boxes, their text, and which glyphs a clip hides); a word that holds a glyph drawn without
    a character, or a ligature, takes the text of the glyphs the PDF draws inside its box instead."""
    for index, page, spans in traced(document, glyphs):
        drawn = [(char[2][0], char[2][1], text, char[0] == UNMAPPED or char[0] in LIGATURES)
                 for span, texts in spans for char, text in zip(span["chars"], texts)]
        for x0, y0, x1, y1, text, *_ in page.get_text("words", sort=False):
            inside = sorted((x, t, resolved) for x, y, t, resolved in drawn
                            if x0 - 0.01 <= x < x1 - 0.001 and y0 <= y <= y1 and t.strip())
            if chr(UNMAPPED) in text or any(resolved for _, _, resolved in inside):
                if not inside:
                    raise ValueError(f"page {index}: no drawn glyphs inside the word {text!r}")
                text = "".join(t for _, t, _ in inside)
            out.append(f"{index} {number(x0)} {number(y0)} {number(x1)} {number(y1)} {text}")


def lines(document, out, glyphs):
    for index, page, spans in traced(document, glyphs):
        for span, texts in spans:
            chars = span["chars"]
            if not chars:
                continue
            x, baseline = chars[0][2]
            out.append(f"{index} {number(x)} {number(baseline)} {span['font'].replace(' ', '_')} {number(span['size'])} {''.join(texts)}")


def clip_box(drawing):
    """The bounding rectangle of a clip path, from its first point or rectangle on (its scissor when it has neither)."""
    box = None
    for item in drawing["items"]:
        for part in item[1:]:
            if isinstance(part, pymupdf.Rect):
                part_box = pymupdf.Rect(part)
            elif isinstance(part, pymupdf.Point):
                part_box = pymupdf.Rect(part, part)
            else:
                continue
            box = part_box if box is None else box | part_box
    return box if box is not None else pymupdf.Rect(drawing["scissor"])


HALF_MIL = 0.036 + 0.001


def distance(box, x, y):
    """How far the point lies outside the box (0 inside)."""
    return max(0.0, box.x0 - x, x - box.x1, box.y0 - y, y - box.y1)


def nearest_above(clips, x, baseline):
    """Of the clips that span x and start above the baseline, the one nearest to the point (then the smallest)."""
    holding = [(distance(clip, x, baseline), clip.width * clip.height, clip.y0, clip.x0, clip) for clip in clips
               if clip.x0 - HALF_MIL <= x <= clip.x1 + HALF_MIL and clip.y0 <= baseline]
    return min(holding, key=lambda entry: entry[:4])[4] if holding else None


def escaped(text):
    return text.replace("\\", "\\\\").replace("\n", "\\n")


def texts(document, out, glyphs):
    """Per textbox, the text it prints, as `page left top text` of its clip path, in the order page, top, left.

    A text the PDF draws belongs to the smallest item clip (below the outermost one) that holds its origin, where an
    origin up to half a mil outside counts as inside (origins lie on the mil grid, clips do not). A line that a box
    without growth cuts has its origin below its clip, and a right-aligned line wider than its box starts left of it:
    such a text belongs to the item clip nearest to its baseline among those that span the middle of the text
    horizontally and start above the baseline. Texts on one baseline are joined from left to right; the
    lines of one box are joined by a line feed, written as backslash and n (a backslash as two backslashes). A box that
    draws no text has no record."""
    records = []
    for index, page, spans in traced(document, glyphs):
        clips = [(drawing["level"], clip_box(drawing)) for drawing in page.get_drawings(extended=True)
                 if drawing["type"] == "clip"]
        items = [clip for level, clip in clips if level > 0]

        def smallest(candidates, x, y):
            holding = [(clip.width * clip.height, clip.y0, clip.x0, clip) for clip in candidates
                       if distance(clip, x, y) <= HALF_MIL]
            return min(holding, key=lambda entry: entry[:3])[3] if holding else None

        boxes = {}
        for span, characters in spans:
            if not span["chars"]:
                continue
            x, baseline = span["chars"][0][2]
            middle = (span["bbox"][0] + span["bbox"][2]) / 2
            clip = (smallest(items, x, baseline) or nearest_above(items, middle, baseline)
                    or smallest([clip for _, clip in clips], x, baseline))
            if clip is None:
                raise ValueError(f"page {index}: no clip holds the text {''.join(characters)!r} at {x:.3f} {baseline:.3f}")
            key = tuple(float(number(value)) for value in (clip.y0, clip.x0, clip.y1, clip.x1))
            boxes.setdefault(key, []).append((baseline, x, "".join(characters)))
        for (top, left, _, _), parts in boxes.items():
            lines = []
            for baseline, x, text in sorted(parts):
                if lines and abs(lines[-1][0] - baseline) < 0.01:
                    lines[-1][1].append((x, text))
                else:
                    lines.append((baseline, [(x, text)]))
            text = "\n".join("".join(t for _, t in sorted(line)) for _, line in lines)
            records.append((index, top, left, text))
    for index, top, left, text in sorted(records):
        out.append(f"{index} {number(left)} {number(top)} {escaped(text)}")


def shapes(document, shape_out, clip_out):
    for index, page in enumerate(document, 1):
        for drawing in page.get_drawings(extended=True):
            kind = drawing["type"]
            if kind == "clip":
                # The item's own clip path (its bounding rectangle), not as cut by the clip around it.
                r = clip_box(drawing)
                clip_out.append(f"clip {index} {drawing['level']} {number(r.x0)} {number(r.y0)} {number(r.x1)} {number(r.y1)}")
                continue
            if kind == "group":
                continue
            r = drawing["rect"]
            place = f"{index} {number(r.x0)} {number(r.y0)} {number(r.x1)} {number(r.y1)}"
            if "f" in kind:
                shape_out.append(f"fill {place} {colour(drawing.get('fill'))}")
            if "s" in kind:
                shape_out.append(f"stroke {place} {colour(drawing.get('color'))} {number(drawing.get('width') or 0)}")


def order(document, out):
    """The drawing order of fills, strokes, texts and images: `page shape <n>` (line n of shapes.txt), `page text <n>`
    (line n of lines.txt) or `page image <n>` (line n of images.txt), as the page contents draw them (PyMuPDF's box log
    of the page, whose fills, strokes, texts and images are counted against the other files). Written only for a print
    with a stroked path or an image."""
    shape_number = text_number = image_number = strokes = 0
    entries = []
    for index, page in enumerate(document, 1):
        queues = {"fill-path": [], "stroke-path": [], "fill-text": [], "fill-image": []}
        for drawing in page.get_drawings(extended=True):
            if drawing["type"] in ("clip", "group"):
                continue
            for part, kind in (("f", "fill-path"), ("s", "stroke-path")):
                if part in drawing["type"]:
                    shape_number += 1
                    queues[kind].append(f"{index} shape {shape_number}")
        for span in page.get_texttrace():
            if span["chars"]:
                text_number += 1
                queues["fill-text"].append(f"{index} text {text_number}")
        for _ in page.get_image_info():
            image_number += 1
            queues["fill-image"].append(f"{index} image {image_number}")
        strokes += len(queues["stroke-path"])
        logged = [kind for kind, _ in page.get_bboxlog()]
        for kind in logged:
            if kind not in queues:
                raise ValueError(f"page {index}: unexpected drawing kind {kind} in the box log")
        counts = {kind: logged.count(kind) for kind in queues}
        if any(counts[kind] != len(queue) for kind, queue in queues.items()):
            raise ValueError(f"page {index}: the box log counts {counts}, the other files differ")
        for kind in logged:
            entries.append(queues[kind].pop(0))
    if strokes or image_number:
        out += entries


def images(document, out):
    for index, page in enumerate(document, 1):
        for info in page.get_image_info():
            x0, y0, x1, y1 = info["bbox"]
            out.append(f"image {index} {number(x0)} {number(y0)} {number(x1)} {number(y1)} {info['width']} {info['height']}")


def outside_strings(content):
    """The content stream without its string literals ((...), with nesting and escapes, and <hex>) and comments, so that
    a drawn word is not taken for an operator."""
    kept = []
    i = 0
    while i < len(content):
        char = content[i]
        if char == "(":
            depth = 1
            i += 1
            while i < len(content) and depth:
                if content[i] == "\\":
                    i += 1
                elif content[i] == "(":
                    depth += 1
                elif content[i] == ")":
                    depth -= 1
                i += 1
            kept.append(" ")
        elif char == "<" and content[i + 1:i + 2] != "<" and (i == 0 or content[i - 1] != "<"):
            end = content.find(">", i)
            i = len(content) if end < 0 else end + 1
            kept.append(" ")
        elif char == "%":
            end = content.find("\n", i)
            i = len(content) if end < 0 else end
        else:
            kept.append(char)
            i += 1
    return "".join(kept)


def fonts(document, out, problems):
    seen = set()
    for page in document:
        for xref, ext, kind, base, _, encoding, *_ in page.get_fonts(full=True):
            if xref in seen:
                continue
            seen.add(xref)
            size = 0
            program = "none"
            holder = xref
            descendants = document.xref_get_key(xref, "DescendantFonts")
            if descendants[0] == "array":
                holder = int(descendants[1].strip("[] ").split()[0])
            descriptor = document.xref_get_key(holder, "FontDescriptor")
            if descriptor[0] == "xref":
                stream = document.xref_get_key(int(descriptor[1].split()[0]), "FontFile2")
                if stream[0] == "xref":
                    data = document.xref_stream(int(stream[1].split()[0]))
                    size = len(data)
                    program_font = TTFont(io.BytesIO(data))
                    if "name" in program_font:
                        program = program_font["name"].getDebugName(1)
                        family = re.sub(r"^[A-Z]{6}\+", "", base).split(",")[0]
                        if program != family:
                            problems.append(f"{base}: the embedded font program is {program}, not {family}")
                    else:
                        # Some writers embed subsets without a name table: nothing to compare the family with.
                        program = "unnamed"
            embedded = "embedded" if ext != "n/a" else "not-embedded"
            subset = "subset" if re.match(r"^[A-Z]{6}\+", base) else "whole"
            out.append(f"font {base} {kind} {encoding or 'none'} {embedded} {subset} {size} {program.replace(' ', '_')}")
    counts = dict.fromkeys(("TJ", "Tc", "Tw", "Tz", "Ts"), 0)
    for page in document:
        content = outside_strings(page.read_contents().decode("latin-1"))
        for operator in counts:
            counts[operator] += len(re.findall(r"(?<![A-Za-z])" + operator + r"(?![A-Za-z*])", content))
    out.append("operators " + " ".join(f"{operator}={count}" for operator, count in counts.items()))


def main():
    folder = sys.argv[1]
    os.makedirs(folder, exist_ok=True)
    problems = []
    for path in sys.argv[2:]:
        name = os.path.splitext(os.path.basename(path))[0]
        document = pymupdf.open(path)
        files = {kind: [] for kind in ("pages", "words", "lines", "texts", "shapes", "clips", "images", "order", "fonts")}
        pages(document, files["pages"])
        glyphs = GlyphText(document)
        words(document, files["words"], glyphs)
        lines(document, files["lines"], glyphs)
        texts(document, files["texts"], glyphs)
        shapes(document, files["shapes"], files["clips"])
        images(document, files["images"])
        order(document, files["order"])
        fonts(document, files["fonts"], problems)
        for kind, content in files.items():
            if kind in ("images", "order") and not content:
                continue
            with open(os.path.join(folder, f"{name}.{kind}.txt"), "w", encoding="utf-8", newline="\n") as file:
                file.write("".join(line + "\n" for line in content))
    if problems:
        sys.exit("\n".join(problems))


if __name__ == "__main__":
    main()
