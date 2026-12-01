"""Writes the page cases of cases/ (page-*): reports of more than one page, with page headers and footers.

Usage: python make-page-cases.py [cases folder]

Most cases print on a small page, 300 x 200 pt with margins of 20 pt, so that the printable area is 260 x 160 pt and a
case stays small; the `-a4` cases print the same design on an A4 page. As in the layout cases every item has a
background colour of its own (or a border), so that the read-back shows each part of its box as a filled path of that
colour on its page (`shapes.txt`). A textbox that grows holds lines broken by `vbCrLf` in Lato 10 pt with padding 2
(n lines: 4 + n x 14.184 pt). `DESIGNS` keeps, per definition, every item with its colour, its designed box (in
points from the top left corner of the body, of the page header or of the page footer, plus the page margin) and the
page, for verify.py.
"""

import importlib.util
import json
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
_spec = importlib.util.spec_from_file_location("make_layout_cases", os.path.join(HERE, "make-layout-cases.py"))
layout = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(layout)
pt, HEADER, MARGIN = layout.pt, layout.HEADER, layout.MARGIN
Scene, Cell, Member, tablix, rows, ROW_FIELDS = (layout.Scene, layout.Cell, layout.Member, layout.tablix, layout.rows,
                                                 layout.ROW_FIELDS)
detail_member, group_member, xml_text = layout.detail_member, layout.group_member, layout.xml_text
style_xml, grown, SOLID_BLACK = layout.style_xml, layout.grown, layout.SOLID_BLACK

SMALL = (300, 200)  # page width and height
A4 = (layout.PAGE_WIDTH, layout.PAGE_HEIGHT)
BODY_WIDTH = 240

TITLE_PARAMETER = ("  <ReportParameters>\n    <ReportParameter Name=\"Title\">\n      <DataType>String</DataType>\n"
                   "      <Prompt>Title</Prompt>\n    </ReportParameter>\n  </ReportParameters>\n")


def keep(scene, xml, name, tag):
    """`xml` with `KeepTogether` true on the element `tag` named `name`; the design notes it on the item (on the list,
    for the rectangle of a list cell)."""
    opening = f'<{tag} Name="{name}">'
    if opening not in xml:
        raise ValueError(f"no {tag} {name}")
    items = {item["name"]: item for item in scene.design.items}
    if name in items:
        items[name]["keep"] = True
    else:
        [item for item in scene.design.items if item["kind"] == "tablix"][-1]["keep_block"] = True
    return xml.replace(opening, opening + "<KeepTogether>true</KeepTogether>", 1)


def static(keep_with=None, keep_together=False):
    """A static row member with `KeepWithGroup` and `KeepTogether` as given."""
    parts = (f"<KeepWithGroup>{keep_with}</KeepWithGroup>" if keep_with else "") + (
        "<KeepTogether>true</KeepTogether>" if keep_together else "")
    return Member(f"<TablixMember>{parts}</TablixMember>" if parts else "<TablixMember />", kind="static",
                  hidden=None, keep_with=keep_with, keep_together=keep_together)


def details(name, keep_together=False):
    """The detail member, with `KeepTogether` when asked."""
    inner = "<KeepTogether>true</KeepTogether>" if keep_together else ""
    return Member(f'<TablixMember><Group Name="{name}Details" />{inner}</TablixMember>', kind="detail",
                  hidden=None, keep_together=keep_together)


class Section:
    """A page header or footer: its height, `PrintOnFirstPage`, `PrintOnLastPage`, its items (a function of the scene
    giving their XML), its background and border."""

    def __init__(self, height, first=True, last=True, items=None, background=None, border=None):
        self.height, self.first, self.last = height, first, last
        self.items, self.background, self.border = items, background, border


def section_xml(scene, tag, section):
    if section is None:
        return ""
    scene.design.parents.append(tag)
    inner = section.items(scene) if section.items else ""
    scene.design.parents.pop()
    items = f"<ReportItems>{inner}</ReportItems>" if inner else ""
    scene.design.add(tag, "section", section.background, 0, 0, None, section.height, first=section.first,
                     last=section.last, border=section.border)
    return (f"    <{tag}><Height>{pt(section.height)}</Height>"
            f"<PrintOnFirstPage>{'true' if section.first else 'false'}</PrintOnFirstPage>"
            f"<PrintOnLastPage>{'true' if section.last else 'false'}</PrintOnLastPage>{items}"
            f"{style_xml(section.background, section.border)}</{tag}>\n")


def report(scene, items, height, page=SMALL, body_width=BODY_WIDTH, header=None, footer=None, consume=True,
           data=False, parameters="", images=None, body_background=True, body_border=None):
    """A report on pages of `page` (width, height) with margins of 20 pt; the body `body_width` wide, `height`
    high."""
    colour = scene.design.colour() if body_background is True else body_background
    scene.design.add("Body", "body", colour, 0, 0, body_width, height, body_border=body_border, page=page,
                     consume=consume)
    sections = section_xml(scene, "PageHeader", header) + section_xml(scene, "PageFooter", footer)
    consume_xml = f"  <ConsumeContainerWhitespace>{'true' if consume else 'false'}</ConsumeContainerWhitespace>\n"
    image_xml = ""
    if images:
        image_xml = ("  <EmbeddedImages>\n" + "".join(
            f'    <EmbeddedImage Name="{name}"><MIMEType>image/png</MIMEType><ImageData>{data_}</ImageData>'
            f"</EmbeddedImage>\n" for name, data_ in images.items()) + "  </EmbeddedImages>\n")
    return (HEADER + consume_xml + "  <Body>\n    <ReportItems>\n" + "".join(items) + "    </ReportItems>\n"
            + f"    <Height>{pt(height)}</Height>\n    {style_xml(colour, body_border)}\n  </Body>\n"
            + f"  <Width>{pt(body_width)}</Width>\n  <Page>\n" + sections
            + f"    <PageHeight>{pt(page[1])}</PageHeight>\n    <PageWidth>{pt(page[0])}</PageWidth>\n"
            + "".join(f"    <{side}Margin>{pt(MARGIN)}</{side}Margin>\n" for side in ("Left", "Right", "Top", "Bottom"))
            + "  </Page>\n" + parameters + (layout.data_xml(ROW_FIELDS) if data else "") + image_xml + "</Report>\n")


# ---------------------------------------------------------------------------------------------------------------------
# The page and the body.

def free_below(s):
    """Items that do not grow: A at the top, B wholly below the first page's end (160), C and D further down."""
    return [s.text("A", 0, 0), s.text("B", 0, 170), s.text("C", 120, 330), s.text("D", 0, 500)], 520, {}


def free_cross(keep_x):
    """X (40 high) crosses the first page's end, 20 pt on each side of it; Y lies 10 under X, Z far below."""
    def build(s):
        x = s.text("X", 0, 140, 100, 40)
        return [s.text("A", 0, 0), keep(s, x, "X", "Textbox") if keep_x else x, s.text("Y", 0, 190),
                s.text("Z", 0, 300)], 320, {}
    return build


def tall_text(keep_t, top=20):
    """T, a growing box of 20 lines (287.68 pt), higher than a page, with a border; U 10 under its designed bottom."""
    def build(s):
        t = s.text("T", 0, top, 100, 20, lines=20, border=SOLID_BLACK)
        return [s.text("A", 0, 0), keep(s, t, "T", "Textbox") if keep_t else t, s.text("U", 0, top + 30)], top + 60, {}
    return build


def side_cross(s):
    """X crosses the page end; Z beside it ends above the page end; V beside it starts below the page end; W under X."""
    return [s.text("A", 0, 0), s.text("X", 0, 140, 100, 40), s.text("Z", 120, 100, 100, 40),
            s.text("V", 120, 170, 100, 20), s.text("W", 0, 190)], 240, {}


def side_cut(s):
    """T, designed 288 high, holds 20 lines (287.68 pt) and is cut by the page end; S1 beside it ends above the page
    end, S2 crosses it, S3 lies below it; U lies 10 under T's designed bottom."""
    return [s.text("T", 0, 0, 100, 288, lines=20), s.text("S1", 120, 100, 100, 40), s.text("S2", 120, 140, 100, 40),
            s.text("S3", 120, 190, 100, 20), s.text("U", 0, 298)], 330, {}


def grow_cross(keep_x):
    """X at 100 grows to five lines (74.92 pt, fits a page) and crosses the page end; Y lies 10 under its designed
    bottom."""
    def build(s):
        x = s.text("X", 0, 100, 100, 20, lines=5)
        return [s.text("A", 0, 0), keep(s, x, "X", "Textbox") if keep_x else x, s.text("Y", 0, 130)], 160, {}
    return build


def long_text(s):
    """T, a growing box of 40 lines (571.36 pt) at the top: four pages."""
    return [s.text("T", 0, 0, 100, 20, lines=40), s.text("U", 0, 30)], 60, {}


def grow_push(s):
    """A grows to 8 lines (117.472 pt) on the first page: B ends above the page end after the push, C crosses it, D
    lies wholly below it."""
    return [s.text("A", 0, 0, 100, 20, lines=8), s.text("B", 0, 30, 100, 10), s.text("C", 0, 50),
            s.text("D", 0, 90)], 120, {}


def grow_second(s):
    """B, on the second page, grows to three lines and pushes C."""
    return [s.text("A", 0, 0), s.text("B", 0, 180, lines=3), s.text("C", 0, 210)], 240, {}


def body_space(s):
    """The last item ends at 20; the body is 400 high (more than two pages), with a border."""
    return [s.text("A", 0, 0)], 400, {"body_border": ("Solid", "Green")}


def body_space_items(s):
    """Items on the first and second page; the body is 400 high, with a border: the third page holds no item."""
    return [s.text("A", 0, 0), s.text("B", 0, 200)], 400, {"body_border": ("Solid", "Green")}


def body_wide(width):
    """A body `width` wide, wider than the printable width (260): items at its left and right edges."""
    def build(s):
        return [s.text("Left", 0, 0), s.text("Right", width - 100, 0), s.text("Under", 0, 40)], 100, {
            "body_width": width}
    return build


def a4(build):
    """The same design on an A4 page, with the body 480 wide: every top lies 640 pt lower, so that the page end falls
    at the same place of the design (printable height 801.89 instead of 160)."""
    def wrapped(s):
        items, height, options = build(Shifted(s))
        return items, height + 641.89, dict(options, page=A4, body_width=480)
    return wrapped


class Shifted:
    """A scene whose top-level items lie 641.89 pt lower (A4 printable height less the small one)."""

    def __init__(self, scene):
        self.scene, self.design = scene, scene.design

    def text(self, name, left, top, *args, **kwargs):
        return self.scene.text(name, left, top + 641.89, *args, **kwargs)


# ---------------------------------------------------------------------------------------------------------------------
# Rectangles.

def rect_children(s, name, keep_r=False, top=100, height=120, children=((10, 10), (10, 50), (10, 80))):
    """Rectangle `name` (200 x `height`) with a background and a border, holding a textbox per child place."""
    def inner(at):
        return "".join(s.text(f"{name}C{index + 1}", left, ctop, 100, 20, offset=at)
                       for index, (left, ctop) in enumerate(children))
    xml = s.rectangle(name, 0, top, 200, height, inner, border=SOLID_BLACK)
    return keep(s, xml, name, "Rectangle") if keep_r else xml


def rect_cross(keep_r):
    """R (100 to 220) crosses the page end: C1 ends above it, C2 crosses it, C3 lies below it; U under R."""
    def build(s):
        return [s.text("A", 0, 0), rect_children(s, "R", keep_r), s.text("U", 0, 230)], 260, {}
    return build


def rect_tall(keep_r):
    """R (20 to 270, 250 high: higher than a page) holding children at 10, 100, 140 and 200; U under R."""
    def build(s):
        return [s.text("A", 0, 0),
                rect_children(s, "R", keep_r, 20, 250, ((10, 10), (10, 100), (10, 140), (10, 200))),
                s.text("U", 0, 280)], 310, {}
    return build


def rect_below(s):
    """R wholly below the page end (170 to 250) with children at 10 and 50."""
    return [s.text("A", 0, 0), rect_children(s, "R", False, 170, 80, ((10, 10), (10, 50)))], 260, {}


def rules(s):
    """Rectangles 1 pt high with a fill (rules) at 158.5, 159, 159.5 and 160 on the body; items under them."""
    items = [s.text("A", 0, 0)]
    for index, top in enumerate((158.5, 159, 159.5, 160)):
        items.append(s.rectangle(f"Rule{index + 1}", index * 60, top, 50, 1, None))
    items.append(s.text("Under", 0, 170))
    return items, 200, {}


# ---------------------------------------------------------------------------------------------------------------------
# Tables. One dataset "Rows"; rows 20 high unless said otherwise.

def plain_table(s, name, top, members=None, text_cell=False, borders=False, table_border=None):
    """Header, detail and footer rows of 20 (columns 80 and 100)."""
    cell = (lambda value: Cell(value, border=SOLID_BLACK)) if borders else Cell
    detail = cell("=Fields!Text.Value" if text_cell else "d")
    members = members or [static(), details(name), static()]
    return tablix(s, name, 0, top, (80, 100),
                  [(20, [cell("H1"), cell("H2")]), (20, [cell("=Fields!Name.Value"), detail]),
                   (20, [cell("F1"), cell("F2")])], members, border=table_border)


def table_rows(s):
    """A table at 10 with a header row, twelve detail rows and a footer row, cell borders and a border of its own; U
    10 under its designed bottom."""
    return [plain_table(s, "T", 10, borders=True, table_border=("Solid", "Green")), s.text("U", 0, 80)], 100, {
        "data": True}


def table_grow(s):
    """Detail rows hold Text: row 6 three lines (46.552), row 9 fifteen lines (216.76, higher than a page)."""
    return [plain_table(s, "T", 10, text_cell=True), s.text("U", 0, 80)], 100, {"data": True}


def table_header_end(keep_with):
    """The header row ends at 150 (top 130): the first detail row would cross the page end."""
    def build(s):
        members = [static(keep_with), details("T"), static()]
        return [s.text("A", 0, 0), plain_table(s, "T", 130, members)], 200, {"data": True}
    return build


def table_footer_start(keep_with):
    """Seven detail rows end exactly at the page end (top 0): the footer row would be alone on the next page."""
    def build(s):
        members = [static(), details("T"), static(keep_with)]
        return [plain_table(s, "T", 0, members), s.text("U", 0, 70)], 100, {"data": True}
    return build


def table_keep(top):
    """KeepTogether on the tablix at `top`."""
    def build(s):
        xml = keep(s, plain_table(s, "T", top), "T", "Tablix")
        return [s.text("A", 0, 0), xml, s.text("U", 0, top + 70)], top + 100, {"data": True}
    return build


def table_keep_details(top):
    """KeepTogether on the detail member; the table starts at `top`."""
    def build(s):
        members = [static(), details("T", keep_together=True), static()]
        return [s.text("A", 0, 0), plain_table(s, "T", top, members), s.text("U", 0, top + 70)], top + 100, {
            "data": True}
    return build


def table_footer_cross(keep_with):
    """Six detail rows end at 150 (top 10): the footer row crosses the page end."""
    def build(s):
        members = [static(), details("T"), static(keep_with)]
        return [plain_table(s, "T", 10, members), s.text("U", 0, 80)], 100, {"data": True}
    return build


def table_group(top):
    """One group on Kind with a group header and a group footer row (static rows, 20 high), one group per row; a
    table header and footer. At 0 the first page end falls between the two rows of one group, at 20 between two
    groups, at 10 inside the header row of a group."""
    def build(s):
        table = tablix(s, "T", 0, top, (100, 100),
                       [(20, [Cell("H1"), Cell("H2")]),
                        (20, [Cell("=First(Fields!Kind.Value)"), Cell("=CountRows()")]),
                        (20, [Cell("gf1"), Cell("gf2")]),
                        (20, [Cell("F1"), Cell("F2")])],
                       [static(), group_member("ByKind", "=Fields!Kind.Value", [static(), static()]), static()])
        return [table, s.text("U", 0, top + 90, 200)], top + 120, {"data": True}
    return build


BLOCK_CHILD = dict(left=5, top=5, width=100, height=20, colour="#F0F0F0")


def block(scene):
    """A list cell: a rectangle with one textbox (the Name) at 5, 5 (`BLOCK_CHILD`)."""
    return scene.text("N", BLOCK_CHILD["left"], BLOCK_CHILD["top"], BLOCK_CHILD["width"], BLOCK_CHILD["height"],
                      value="=Fields!Name.Value", background=BLOCK_CHILD["colour"], record=False)


def table_list(height, keep_block=False, keep_member=False, top=0):
    """A list of blocks `height` high (one per row)."""
    def build(s):
        xml = tablix(s, "L", 0, top, (200,), [(height, [Cell(None, rectangle=block)])],
                     [details("L", keep_together=keep_member)])
        if keep_block:
            xml = keep(s, xml, "Lr0c0", "Rectangle")
        return [xml, s.text("U", 0, top + height + 10)], top + height + 40, {"data": True}
    return build


# ---------------------------------------------------------------------------------------------------------------------
# Page header and footer.

def header_items(s):
    return s.text("HeaderText", 10, 5, 150, 20, value="=Parameters!Title.Value")


def footer_items(s):
    return s.text("FooterText", 10, 2, 150, 20, value="footer")


def hf(first=True, last=True, header_height=30, footer_height=25, items=True, footer_flags=None):
    """A page header and a page footer; `footer_flags` (first, last) gives the footer settings of its own."""
    footer_first, footer_last = footer_flags or (first, last)
    header = Section(header_height, first, last, header_items if items else None, "#C0C0C0", ("Solid", "Green"))
    footer = Section(footer_height, footer_first, footer_last, footer_items if items else None, "#909090",
                     ("Solid", "Green"))
    return header, footer


def hf_pages(pages, first=True, last=True, footer_flags=None):
    """A body of `pages` pages (items at the top of each page, as 105 pt fit between header 30 and footer 25)."""
    def build(s):
        header, footer = hf(first, last, footer_flags=footer_flags)
        items = [s.text(f"P{n + 1}", 0, n * 105, 100, 20) for n in range(pages)]
        return items, (pages - 1) * 105 + 40, {"header": header, "footer": footer, "parameters": TITLE_PARAMETER}
    return build


def hf_flow(s):
    """Items every 30 pt over 300 pt of body under a header of 30 and a footer of 25: how high the body is on a page."""
    header, footer = hf()
    items = [s.text(f"I{n}", 0, n * 30, 100, 20) for n in range(10)]
    return items, 300, {"header": header, "footer": footer, "parameters": TITLE_PARAMETER}


def hf_content(s):
    """A header with a growing box of three lines (header 30 high), a box passing the header's bottom, a rectangle with
    an image; a footer with a box passing its bottom."""
    def head(scene):
        return (scene.text("Grows", 0, 0, 80, 20, lines=3)
                + scene.text("Passes", 90, 10, 60, 30)
                + scene.rectangle("Frame", 160, 2, 60, 26,
                                  lambda at: scene.image("Picture", 5, 3, 40, 20, "Wide", "Fit", offset=at)))

    def foot(scene):
        return scene.text("FootPasses", 10, 5, 100, 30)
    header = Section(30, items=head, background="#C0C0C0", border=("Solid", "Green"))
    footer = Section(25, items=foot, background="#909090")
    return [s.text("A", 0, 0), s.text("B", 0, 120)], 140, {"header": header, "footer": footer,
                                                              "images": layout.pictures()}


# ---------------------------------------------------------------------------------------------------------------------
# Leftovers of one page.

def zindex(s):
    """Overlapping boxes: ZIndex 0 and absent, in pairs, each order of place; ZIndex 0 against ZIndex 1."""
    return [s.text("NoneFirst", 0, 0, 80, 40), s.text("ZeroSecond", 40, 20, 80, 40, zindex=0),
            s.text("ZeroFirst", 130, 0, 80, 40, zindex=0), s.text("NoneSecond", 170, 20, 80, 40),
            s.text("OneFirst", 0, 80, 80, 40, zindex=1), s.text("ZeroThird", 40, 100, 80, 40, zindex=0)], 160, {}


def zindex_negative(s):
    """A box with ZIndex -1: the schema refuses it (an unsigned whole number)."""
    return [s.text("Minus", 0, 0, 80, 40, zindex=-1)], 160, {}


def no_grow_cut(s):
    """A box without CanGrow (40 high, five lines) crossing the page end; B under it."""
    return [s.text("A", 0, 0), s.text("X", 0, 140, 100, 40, lines=5, can_grow=False), s.text("B", 0, 190)], 220, {}


# ---------------------------------------------------------------------------------------------------------------------
# Second set: keeps beside other columns, KeepWithGroup shapes, growth near the page end, limits.

def keep_beside(s):
    """X (KeepTogether, 140 to 180) moves to the page end; B beside it ends above the page end; C lies under X's
    designed bottom in another column."""
    x = keep(s, s.text("X", 0, 140, 100, 40), "X", "Textbox")
    return [s.text("A", 0, 0), x, s.text("B", 120, 145, 100, 10), s.text("C", 120, 190)], 240, {}


def moved_beside(s):
    """X (designed 80 high, five lines: 74.92) at 100 moves its fifth line by 1.264 and grows to 81.264; B beside it,
    C under its designed bottom in another column."""
    return [s.text("A", 0, 0), s.text("X", 0, 100, 100, 80, lines=5), s.text("B", 120, 110),
            s.text("C", 120, 190)], 240, {}


def row_beside(s):
    """A table at 130 (header, one detail row, footer) whose detail row splits at the page end; B beside the table,
    C under its designed bottom in another column."""
    return [plain_table(s, "T", 130), s.text("B", 190, 140, 50), s.text("C", 190, 200, 50)], 240, {"data": True}


def header_rows(keeps, top=110):
    """Two static header rows (keeps: KeepWithGroup of each), then the detail rows and a footer row."""
    def build(s):
        members = [static(keeps[0]), static(keeps[1]), details("T"), static()]
        table = tablix(s, "T", 0, top, (80, 100),
                       [(20, [Cell("H1"), Cell("H2")]), (20, [Cell("K1"), Cell("K2")]),
                        (20, [Cell("=Fields!Name.Value"), Cell("d")]), (20, [Cell("F1"), Cell("F2")])], members)
        return [s.text("A", 0, 0), table, s.text("U", 0, top + 90)], top + 120, {"data": True}
    return build


def header_tall_row(keep_with):
    """The header row (100 to 120) and a first detail row of ten lines (145.84): together higher than a page."""
    def build(s):
        members = [static(keep_with), details("T"), static()]
        return [s.text("A", 0, 0), plain_table(s, "T", 100, members, text_cell=True)], 200, {"data": True}
    return build


def rect_grow_end(s):
    """R (60 to 170) holds C at 10 (20 high) that grows to seven lines and moves its last line past the page end; free
    space under C inside R; U under R."""
    inner = lambda at: s.text("C", 10, 10, 100, 20, lines=7, offset=at)
    return [s.rectangle("R", 0, 60, 200, 110, inner), s.text("U", 0, 180)], 220, {}


def body_grow_end(s):
    """The last item A (at 100) grows to ten lines past the page end; the body is 300 high, free space under A."""
    return [s.text("A", 0, 100, 100, 20, lines=10)], 300, {}


def keep_limit(height, top=100, headed=False):
    """A rectangle with KeepTogether, `height` high at `top`, crossing the page end; U under it."""
    def build(s):
        r = keep(s, s.rectangle("R", 0, top, 200, height, None, border=SOLID_BLACK), "R", "Rectangle")
        options = {}
        if headed:
            header, footer = hf(items=False)
            options = {"header": header, "footer": footer}
        return [s.text("A", 0, 0), r, s.text("U", 0, top + height + 10)], top + height + 40, options
    return build


def image_cross(s):
    """An image (Fit, 80 x 40) from 140 to 180 crossing the page end; B under it."""
    return [s.text("A", 0, 0), s.image("Picture", 0, 140, 80, 40, "Wide", "Fit"), s.text("B", 0, 190)], 220, {
        "images": layout.pictures()}


def line_end(s):
    """Twelve one-line boxes 20 wide side by side, at tops from 143.806 by 0.01: the bottom of the line (top + 2 +
    14.184) lands from 0.01 above to 0.1 below the page end."""
    return [s.text(chr(97 + k), 20 * k, 143.806 + 0.01 * k, 20, 20) for k in range(12)], 200, {}


def image_tall(s):
    """An image (Fit, 80 x 180) higher than a page, from 20; B under it."""
    return [s.text("A", 0, 0), s.image("Picture", 0, 20, 80, 180, "Tall", "Fit"), s.text("B", 0, 210)], 240, {
        "images": layout.pictures()}


def wide_high(s):
    """A body 400 wide and 300 high: one item in each quarter, so it prints on two pages across and two down."""
    return [s.text("TopLeft", 0, 0), s.text("TopRight", 280, 0), s.text("BottomLeft", 0, 200),
            s.text("BottomRight", 280, 200)], 300, {"body_width": 400}


DEFINITIONS = {
    "page-free-below": free_below, "page-free-cross": free_cross(False), "page-free-cross-keep": free_cross(True),
    "page-tall-text": tall_text(False), "page-tall-text-keep": tall_text(True),
    "page-tall-text-low": tall_text(False, 100), "page-tall-text-low-keep": tall_text(True, 100),
    "page-side-cross": side_cross, "page-side-cut": side_cut, "page-grow-push": grow_push,
    "page-grow-second": grow_second,
    "page-grow-cross": grow_cross(False), "page-grow-cross-keep": grow_cross(True), "page-tall-text-long": long_text,
    "page-body-space": body_space, "page-body-space-items": body_space_items,
    "page-body-wide-little": body_wide(280), "page-body-wide-full": body_wide(560),
    "page-free-cross-a4": a4(free_cross(False)), "page-free-below-a4": a4(free_below),
    "page-rect-cross": rect_cross(False), "page-rect-cross-keep": rect_cross(True),
    "page-rect-tall": rect_tall(False), "page-rect-tall-keep": rect_tall(True), "page-rect-below": rect_below,
    "page-rules": rules,
    "page-table-rows": table_rows, "page-table-grow": table_grow,
    "page-table-header-end": table_header_end(None), "page-table-header-end-keep": table_header_end("After"),
    "page-table-footer-start": table_footer_start(None), "page-table-footer-start-keep": table_footer_start("Before"),
    "page-table-keep-fits": table_keep(100), "page-table-keep-tall": table_keep(30),
    "page-table-keep-details": table_keep_details(100),
    "page-table-keep-details-cross": table_keep_details(110),
    "page-table-footer-cross": table_footer_cross(None), "page-table-footer-cross-keep": table_footer_cross("Before"),
    "page-table-group-inside": table_group(0), "page-table-group-between": table_group(20),
    "page-table-group-split": table_group(10),
    "page-list-blocks": table_list(50), "page-list-tall": table_list(120),
    "page-list-tall-keep-block": table_list(120, keep_block=True),
    "page-list-tall-keep-member": table_list(120, keep_member=True),
    "page-hf-1": hf_pages(1), "page-hf-3": hf_pages(3), "page-hf-flow": hf_flow,
    "page-hf-none-1": hf_pages(1, False, False), "page-hf-none-2": hf_pages(2, False, False),
    "page-hf-none-3": hf_pages(3, False, False), "page-hf-first-only-1": hf_pages(1, True, False),
    "page-hf-last-only-1": hf_pages(1, False, True), "page-hf-content": hf_content,
    "page-hf-split-2": hf_pages(2, True, False, (False, True)),
    "page-hf-split-3": hf_pages(3, True, False, (False, True)),
    "page-hf-swap-2": hf_pages(2, False, True, (True, False)),
    "page-hf-swap-3": hf_pages(3, False, True, (True, False)),
    "page-keep-beside": keep_beside, "page-moved-beside": moved_beside, "page-row-beside": row_beside,
    "page-table-header-second": header_rows((None, "After")), "page-table-header-first": header_rows(("After", None)),
    "page-table-header-both": header_rows(("After", "After")),
    "page-table-header-cross": header_rows(("After", "After"), 150),
    "page-table-header-tall": header_tall_row(None), "page-table-header-tall-keep": header_tall_row("After"),
    "page-rect-grow-end": rect_grow_end, "page-body-grow-end": body_grow_end,
    "page-keep-limit-h": keep_limit(160), "page-keep-limit-over": keep_limit(160.5),
    "page-keep-limit-hf-h": keep_limit(105, 50, True), "page-keep-limit-hf-over": keep_limit(105.5, 50, True),
    "page-image-cross": image_cross, "page-image-tall": image_tall, "page-line-end": line_end,
    "page-body-wide-high": wide_high,
    "page-zindex": zindex, "page-zindex-negative": zindex_negative, "page-no-grow-cut": no_grow_cut,
}

CONSUME_FALSE = ["page-body-space", "page-body-space-items", "page-rect-cross", "page-rect-grow-end",
                 "page-body-grow-end"]

LINES3 = "one\r\ntwo\r\nthree"
TEN_LINES = "\r\n".join(f"line {n}" for n in range(1, 11))

CASE_DATA = {
    "page-table-rows": rows(12),
    "page-table-grow": rows(12, {5: LINES3, 8: "\r\n".join(f"line {n}" for n in range(1, 16))}),
    "page-table-header-end": rows(4), "page-table-header-end-keep": rows(4),
    "page-table-footer-start": rows(7), "page-table-footer-start-keep": rows(7),
    "page-table-keep-fits": rows(2), "page-table-keep-tall": rows(12), "page-table-keep-details": rows(6),
    "page-table-keep-details-cross": rows(6), "page-table-footer-cross": rows(6),
    "page-table-footer-cross-keep": rows(6),
    "page-row-beside": rows(1), "page-table-header-second": rows(3), "page-table-header-first": rows(3),
    "page-table-header-both": rows(3), "page-table-header-cross": rows(3),
    "page-table-header-tall": rows(2, {0: TEN_LINES}), "page-table-header-tall-keep": rows(2, {0: TEN_LINES}),
    "page-table-group-inside": rows(8, kinds=list("abcdefgh")),
    "page-table-group-between": rows(8, kinds=list("abcdefgh")),
    "page-table-group-split": rows(8, kinds=list("abcdefgh")),
    "page-list-blocks": rows(7), "page-list-tall": rows(3), "page-list-tall-keep-block": rows(3),
    "page-list-tall-keep-member": rows(3),
}

PARAMETERS = {"Title": "Title"}

# Cases the reference refuses: the fragment of the innermost exception's message.
FAILS = {"page-zindex-negative": "The string '-1' is not a valid UInt32 value",
         "page-table-header-first": "The TablixMember must have the same value set for the KeepWithGroup property"}

DESIGNS = {}


def build(name, consume=True):
    scene = Scene()
    items, height, options = DEFINITIONS[name](scene)
    rdlc = report(scene, items, height, consume=consume, **options)
    return rdlc, scene.design.items


def all_definitions():
    for name in DEFINITIONS:
        rdlc, design = build(name)
        yield name, rdlc, design
    for name in CONSUME_FALSE:
        rdlc, design = build(name, consume=False)
        yield name + "-consume-false", rdlc, design


for _name, _rdlc, _design in all_definitions():
    DESIGNS[_name] = _design


def cases():
    """case name -> (definition name, data sets given)."""
    result = {}
    for name in DESIGNS:
        data = CASE_DATA.get(name)
        result[name] = (name, {"Rows": {"fields": ROW_FIELDS, "rows": data}} if data is not None else {})
    return result


def main():
    folder = sys.argv[1] if len(sys.argv) > 1 else os.path.join(HERE, "cases")
    os.makedirs(folder, exist_ok=True)
    titled = set()
    for name, rdlc, _ in all_definitions():
        if "Parameters!Title" in rdlc:
            titled.add(name)
        with open(os.path.join(folder, name + ".rdlc"), "w", encoding="utf-8", newline="\n") as file:
            file.write(rdlc)
    for name, (definition, data) in cases().items():
        parameters = PARAMETERS if definition in titled else {}
        case = {"report": definition + ".rdlc", "culture": "en-US", "parameters": parameters, "dataSets": data}
        if name in FAILS:
            case["fails"] = FAILS[name]
        with open(os.path.join(folder, name + ".json"), "w", encoding="utf-8", newline="\n") as file:
            file.write(json.dumps(case, indent=2, ensure_ascii=False) + "\n")


if __name__ == "__main__":
    main()
