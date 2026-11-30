"""Reads ReportViewer's PDF prints back into text files (PyMuPDF).

Usage: python readback.py <folder> <case>.pdf ...

Writes, per print, into <folder> (points, three decimals, origin top left of the page, pages from 1):

- <case>.pages.txt: `pdf <version>`, `pages <count>`, then `page <n> <width> <height>` per page;
- <case>.words.txt: every word as `page xMin yMin xMax yMax text` (PyMuPDF's words);
- <case>.lines.txt: every text the PDF draws (one per text line in ReportViewer's prints) as
  `page x baseline fontname size text`: the origin of its first glyph, the font and size the PDF sets;
- <case>.shapes.txt: `fill page x0 y0 x1 y1 colour` per filled path, `stroke page x0 y0 x1 y1 colour width` per
  stroked path (its bounding rectangle), in drawing order;
- <case>.clips.txt: `clip page level x0 y0 x1 y1` per clip path, in drawing order (level 0 = outermost);
- <case>.images.txt: `image page x0 y0 x1 y1 width height` per image (place in points, size in pixels);
- <case>.fonts.txt: `font <base name> <type> <encoding> embedded|not-embedded subset|whole <bytes>` per font, then
  `operators` with the count of each text spacing operator (TJ Tc Tw Tz Ts) over all content streams.
"""

import io
import os
import re
import sys

import pymupdf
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


def words(document, out):
    for index, page in enumerate(document, 1):
        for x0, y0, x1, y1, text, *_ in page.get_text("words", sort=False):
            out.append(f"{index} {number(x0)} {number(y0)} {number(x1)} {number(y1)} {text}")


def lines(document, out):
    for index, page in enumerate(document, 1):
        for span in page.get_texttrace():
            chars = span["chars"]
            if not chars:
                continue
            text = "".join(chr(char[0]) for char in chars)
            x, baseline = chars[0][2]
            out.append(f"{index} {number(x)} {number(baseline)} {span['font'].replace(' ', '_')} {number(span['size'])} {text}")


def shapes(document, shape_out, clip_out):
    for index, page in enumerate(document, 1):
        for drawing in page.get_drawings(extended=True):
            kind = drawing["type"]
            if kind == "clip":
                r = drawing["scissor"]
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


def images(document, out):
    for index, page in enumerate(document, 1):
        for info in page.get_image_info():
            x0, y0, x1, y1 = info["bbox"]
            out.append(f"image {index} {number(x0)} {number(y0)} {number(x1)} {number(y1)} {info['width']} {info['height']}")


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
                    program = TTFont(io.BytesIO(data))["name"].getDebugName(1)
                    family = re.sub(r"^[A-Z]{6}\+", "", base).split(",")[0]
                    if program != family:
                        problems.append(f"{base}: the embedded font program is {program}, not {family}")
            embedded = "embedded" if ext != "n/a" else "not-embedded"
            subset = "subset" if re.match(r"^[A-Z]{6}\+", base) else "whole"
            out.append(f"font {base} {kind} {encoding or 'none'} {embedded} {subset} {size} {program.replace(' ', '_')}")
    counts = dict.fromkeys(("TJ", "Tc", "Tw", "Tz", "Ts"), 0)
    for page in document:
        content = page.read_contents().decode("latin-1")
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
        files = {kind: [] for kind in ("pages", "words", "lines", "shapes", "clips", "images", "fonts")}
        pages(document, files["pages"])
        words(document, files["words"])
        lines(document, files["lines"])
        shapes(document, files["shapes"], files["clips"])
        images(document, files["images"])
        fonts(document, files["fonts"], problems)
        for kind, content in files.items():
            if kind == "images" and not content:
                continue
            with open(os.path.join(folder, f"{name}.{kind}.txt"), "w", encoding="utf-8", newline="\n") as file:
                file.write("".join(line + "\n" for line in content))


if __name__ == "__main__":
    main()
