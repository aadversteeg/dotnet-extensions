"""Writes the layout cases of cases/ (layout-*, table-*, border-*, fill-*, image-*, overlap-*): one .rdlc (schema
2008/01) per definition and one .json per case; several cases may print one definition with other data.

Usage: python make-layout-cases.py [cases folder]

Every case is one A4 page. Every item has a background colour of its own (or a border), so that the read-back shows
its box as a filled path of that colour (`shapes.txt`). A textbox that grows holds lines broken by `vbCrLf` in Lato
10 pt with padding 2, so its height is known from the measured line height: n lines are 4 + n x 14.184 pt high. A box
that does not grow is 20 pt high and holds one line (18.184 pt). Positions are in points from the top left corner of
the body (of the rectangle, for the items inside a rectangle). `DESIGNS` keeps, per definition, every item with its
colour and its designed box on the page, for verify.py.
"""

import base64
import importlib.util
import json
import os
import struct
import sys
import zlib
from xml.sax.saxutils import escape

HERE = os.path.dirname(os.path.abspath(__file__))
_spec = importlib.util.spec_from_file_location("make_cases", os.path.join(HERE, "make-cases.py"))
_text_cases = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(_text_cases)
pt, HEADER, MARGIN = _text_cases.pt, _text_cases.HEADER, _text_cases.MARGIN

PAGE_WIDTH = 595.276  # A4: 210 mm
PAGE_HEIGHT = 841.89  # A4: 297 mm
BODY_WIDTH = 480
PRINTABLE_WIDTH = float(f"{PAGE_WIDTH - 2 * MARGIN:.3f}")  # 555.276, to three decimals
PITCH = 14.184
PADDING = 2


def grown(lines):
    """The height of a growing box of `lines` lines (Lato 10 pt, padding 2)."""
    return 2 * PADDING + lines * PITCH


def xml_text(text):
    return escape(text, {chr(13): "&#13;", chr(10): "&#10;", chr(9): "&#9;"})


def colours():
    """Distinct colours whose parts are 0x20, 0x60, 0xA0 or 0xE0, darkest last; none is grey."""
    steps = (0xE0, 0xA0, 0x60, 0x20)
    for r in steps:
        for g in steps:
            for b in steps:
                if not r == g == b:
                    yield f"#{r:02X}{g:02X}{b:02X}"


class Design:
    """The items of one definition: name, kind, colour, designed box on the page (left, top, width, height)."""

    def __init__(self):
        self.items = []
        self.palette = colours()
        # The rectangle the items being added lie in (None: the body).
        self.parents = []

    def colour(self):
        return next(self.palette)

    def add(self, name, kind, colour, left, top, width, height, **extra):
        self.items.append(dict(name=name, kind=kind, colour=colour, left=MARGIN + left, top=MARGIN + top,
                               width=width, height=height, parent=self.parents[-1] if self.parents else None,
                               **extra))


def lines_value(name, lines):
    if lines == 1:
        return name
    return "=" + " & vbCrLf & ".join(f'"{name} {n}"' for n in range(1, lines + 1))


def border_xml(border, element="Border"):
    """`border`: (style, colour or None)."""
    if not border:
        return ""
    style, colour = border
    return f"<{element}>" + (f"<Color>{colour}</Color>" if colour else "") + f"<Style>{style}</Style></{element}>"


def style_xml(background=None, border=None, bottom_border=None, padding=None):
    parts = []
    if border:
        parts.append(border_xml(border))
    if bottom_border:
        parts.append(border_xml(bottom_border, "BottomBorder"))
    if background:
        parts.append(f"<BackgroundColor>{xml_text(background)}</BackgroundColor>")
    if padding is not None:
        parts += [f"<Padding{side}>{pt(padding)}</Padding{side}>" for side in ("Left", "Right", "Top", "Bottom")]
    return f"<Style>{''.join(parts)}</Style>" if parts else "<Style />"


def position_xml(left, top, width, height):
    if top is None:
        return ""
    return f"<Top>{pt(top)}</Top><Left>{pt(left)}</Left><Height>{pt(height)}</Height><Width>{pt(width)}</Width>"


def hidden_xml(hidden):
    return f"<Visibility><Hidden>{xml_text(hidden)}</Hidden></Visibility>" if hidden is not None else ""


def zindex_xml(zindex):
    return f"<ZIndex>{zindex}</ZIndex>" if zindex is not None else ""


class Scene:
    """Builds the items of one definition and records their designed boxes."""

    def __init__(self):
        self.design = Design()

    def text(self, name, left, top, width=100, height=20, lines=1, value=None, can_grow=True, hidden=None,
             background=True, border=None, bottom_border=None, padding=PADDING, align=None, offset=(0, 0),
             zindex=None, record=True):
        """A textbox of `lines` lines broken by vbCrLf (or `value`). `offset`: the container's place, for the design."""
        colour = self.design.colour() if background is True else background
        if record:
            self.design.add(name, "text", colour if background else None, offset[0] + left, offset[1] + top, width,
                            height, lines=lines, can_grow=can_grow, hidden=hidden, border=border,
                            bottom_border=bottom_border, padding=padding, zindex=zindex)
        value = lines_value(name, lines) if value is None else value
        paragraph = f"<Style><TextAlign>{align}</TextAlign></Style>" if align else "<Style />"
        grow = "<CanGrow>true</CanGrow>" if can_grow else ""
        return (f'<Textbox Name="{name}">{grow}<Paragraphs><Paragraph><TextRuns><TextRun>'
                f"<Value>{xml_text(value)}</Value><Style><FontFamily>Lato</FontFamily></Style></TextRun></TextRuns>"
                f"{paragraph}</Paragraph></Paragraphs>{position_xml(left, top, width, height)}{zindex_xml(zindex)}"
                f"{hidden_xml(hidden)}"
                f"{style_xml(colour if background else None, border, bottom_border, padding)}</Textbox>\n")

    def rectangle(self, name, left, top, width, height, children, hidden=None, background=True, border=None,
                  offset=(0, 0), zindex=None):
        """`children`: a function of the rectangle's place on the body, giving the items inside it."""
        colour = self.design.colour() if background is True else background
        self.design.add(name, "rectangle", colour if background else None, offset[0] + left, offset[1] + top, width,
                        height, hidden=hidden, border=border, zindex=zindex)
        self.design.parents.append(name)
        inner = children((offset[0] + left, offset[1] + top)) if children else ""
        self.design.parents.pop()
        items = f"<ReportItems>{inner}</ReportItems>" if inner else ""
        return (f'<Rectangle Name="{name}">{items}{position_xml(left, top, width, height)}{zindex_xml(zindex)}'
                f"{hidden_xml(hidden)}{style_xml(colour if background else None, border)}</Rectangle>\n")

    def image(self, name, left, top, width, height, picture, sizing, padding=None, border=None, offset=(0, 0),
              zindex=None):
        self.design.add(name, "image", None, offset[0] + left, offset[1] + top, width, height, picture=picture,
                        sizing=sizing, padding=padding or 0, border=border, zindex=zindex)
        return (f'<Image Name="{name}"><Source>Embedded</Source><Value>{picture}</Value><Sizing>{sizing}</Sizing>'
                f"{position_xml(left, top, width, height)}{zindex_xml(zindex)}"
                f"{style_xml(None, border, None, padding)}</Image>\n")


# Tables: one dataset "Rows" (Name, Text with forced lines, Kind, Colour); the columns are static.
ROW_FIELDS = {"Name": "String", "Text": "String", "Kind": "String", "Colour": "String"}


def rows(count, text=None, kinds=None):
    """`count` rows; `text` maps a row index to its Text (lines joined by CR LF); `kinds` gives the Kind per row."""
    text = text or {}
    return [{"Name": f"r{index + 1}", "Text": text.get(index, f"t{index + 1}"),
             "Kind": (kinds[index] if kinds else "k"), "Colour": None} for index in range(count)]


def data_xml(fields):
    return ("  <DataSources>\n    <DataSource Name=\"Local\">\n      <ConnectionProperties>\n"
            "        <DataProvider>System.Data.DataSet</DataProvider>\n"
            "        <ConnectString>/* Local Connection */</ConnectString>\n      </ConnectionProperties>\n"
            "      <rd:DataSourceID>00000000-0000-0000-0000-000000000001</rd:DataSourceID>\n    </DataSource>\n"
            "  </DataSources>\n  <DataSets>\n    <DataSet Name=\"Rows\">\n      <Query>\n"
            "        <DataSourceName>Local</DataSourceName>\n        <CommandText>/* Local Query */</CommandText>\n"
            "      </Query>\n      <Fields>\n"
            + "".join(f"        <Field Name=\"{name}\"><DataField>{name}</DataField>"
                      f"<rd:TypeName>System.{kind}</rd:TypeName></Field>\n" for name, kind in fields.items())
            + "      </Fields>\n    </DataSet>\n  </DataSets>\n")


class Cell:
    """A table cell: a textbox (value, colour, border, bottom border), or a rectangle (`rectangle`: a function of the
    scene giving its items), spanning `span` columns."""

    def __init__(self, value, span=1, background=True, border=None, bottom_border=None, rectangle=None):
        self.value, self.span, self.background = value, span, background
        self.border, self.bottom_border, self.rectangle = border, bottom_border, rectangle


def tablix(scene, name, left, top, columns, table_rows, members, width=None, height=None, hidden=None,
           background=True, border=None, offset=(0, 0), zindex=None):
    """A tablix over "Rows". `table_rows`: (height, [Cell]) per row; `members`: the row hierarchy as XML (see
    `member`, `group_member`, `detail_member`). The design records the tablix and each cell's colour by row."""
    colour = scene.design.colour() if background is True else background
    width = sum(columns) if width is None else width
    height = sum(h for h, _ in table_rows) if height is None else height
    cells_by_row = []
    xml_rows = []
    for row_index, (row_height, cells) in enumerate(table_rows):
        xml_cells = []
        row_colours = []
        for column_index, cell in enumerate(cells):
            cell_name = f"{name}r{row_index}c{column_index}"
            if cell.rectangle:
                cell_colour = scene.design.colour()
                inner = cell.rectangle(scene)
                content = (f'<Rectangle Name="{cell_name}"><ReportItems>{inner}</ReportItems>'
                           f"{style_xml(cell_colour)}</Rectangle>")
            else:
                cell_colour = scene.design.colour() if cell.background is True else cell.background
                content = scene.text(cell_name, None, None, value=cell.value, background=cell_colour or False,
                                     border=cell.border, bottom_border=cell.bottom_border, record=False)
            row_colours.append(dict(colour=cell_colour, span=cell.span, rectangle=cell.rectangle is not None,
                                    value=cell.value, border=cell.border, bottom_border=cell.bottom_border))
            span = f"<ColSpan>{cell.span}</ColSpan>" if cell.span > 1 else ""
            xml_cells.append(f"<TablixCell><CellContents>{content}{span}</CellContents></TablixCell>"
                             + "<TablixCell />" * (cell.span - 1))
        cells_by_row.append(row_colours)
        xml_rows.append(f"<TablixRow><Height>{pt(row_height)}</Height><TablixCells>{''.join(xml_cells)}"
                        f"</TablixCells></TablixRow>\n")
    scene.design.add(name, "tablix", colour if background else None, offset[0] + left, offset[1] + top, width, height,
                     columns=list(columns), rows=[h for h, _ in table_rows], cells=cells_by_row, hidden=hidden,
                     members=[m.plan for m in members], border=border, zindex=zindex)
    column_xml = "".join(f"<TablixColumn><Width>{pt(w)}</Width></TablixColumn>" for w in columns)
    return (f'<Tablix Name="{name}"><TablixBody><TablixColumns>{column_xml}</TablixColumns>'
            f"<TablixRows>\n{''.join(xml_rows)}</TablixRows></TablixBody>"
            f"<TablixColumnHierarchy><TablixMembers>{'<TablixMember />' * len(columns)}</TablixMembers>"
            f"</TablixColumnHierarchy><TablixRowHierarchy><TablixMembers>{''.join(members)}</TablixMembers>"
            f"</TablixRowHierarchy><DataSetName>Rows</DataSetName>{position_xml(left, top, width, height)}"
            f"{zindex_xml(zindex)}{hidden_xml(hidden)}{style_xml(colour if background else None, border)}</Tablix>\n")


class Member(str):
    """The XML of a row member, with its plan for the design: kind (static, detail, group), Hidden, group expression,
    child plans."""

    def __new__(cls, xml, **plan):
        member_ = super().__new__(cls, xml)
        member_.plan = plan
        return member_


def member(hidden=None, keep=None):
    parts = (f"<KeepWithGroup>{keep}</KeepWithGroup>" if keep else "") + hidden_xml(hidden)
    return Member(f"<TablixMember>{parts}</TablixMember>" if parts else "<TablixMember />", kind="static",
                  hidden=hidden)


def detail_member(name):
    return Member(f'<TablixMember><Group Name="{name}Details" /></TablixMember>', kind="detail")


def group_member(name, expression, inner):
    return Member(f'<TablixMember><Group Name="{name}"><GroupExpressions><GroupExpression>{xml_text(expression)}'
                  f"</GroupExpression></GroupExpressions></Group><TablixMembers>{''.join(inner)}</TablixMembers>"
                  f"</TablixMember>", kind="group", expression=expression, children=[m.plan for m in inner])


def report(items, height, body_background=True, body_border=None, design=None, consume=True, data=False,
           parameters="", images=None, body_width=BODY_WIDTH):
    """One A4 page; the body `BODY_WIDTH` wide and `height` high, with a background colour of its own."""
    colour = design.colour() if body_background is True else body_background
    if design is not None:
        design.add("Body", "body", colour, 0, 0, body_width, height, body_border=body_border)
    consume_xml = f"  <ConsumeContainerWhitespace>{'true' if consume else 'false'}</ConsumeContainerWhitespace>\n" \
        if consume is not None else ""
    image_xml = ""
    if images:
        image_xml = ("  <EmbeddedImages>\n" + "".join(
            f'    <EmbeddedImage Name="{name}"><MIMEType>image/png</MIMEType><ImageData>{data_}</ImageData>'
            f"</EmbeddedImage>\n" for name, data_ in images.items()) + "  </EmbeddedImages>\n")
    return (HEADER + consume_xml + "  <Body>\n    <ReportItems>\n" + "".join(items) + "    </ReportItems>\n"
            + f"    <Height>{pt(height)}</Height>\n    {style_xml(colour, body_border)}\n  </Body>\n"
            + f"  <Width>{pt(body_width)}</Width>\n"
            + f"  <Page>\n    <PageHeight>297mm</PageHeight>\n    <PageWidth>210mm</PageWidth>\n"
            + "".join(f"    <{side}Margin>{pt(MARGIN)}</{side}Margin>\n" for side in ("Left", "Right", "Top", "Bottom"))
            + "  </Page>\n" + parameters + (data_xml(ROW_FIELDS) if data else "") + image_xml + "</Report>\n")


# ---------------------------------------------------------------------------------------------------------------------
# Pictures: small PNG files of coloured blocks, written here (no real picture).

def png(width, height, pixel, alpha):
    """A PNG of `width` x `height` pixels; `pixel(x, y)` gives (r, g, b, a). RGBA when `alpha`, else RGB."""
    def chunk(kind, data):
        return struct.pack(">I", len(data)) + kind + data + struct.pack(">I", zlib.crc32(kind + data) & 0xFFFFFFFF)
    raw = b""
    for y in range(height):
        raw += b"\x00" + b"".join(bytes(pixel(x, y)[:4 if alpha else 3]) for x in range(width))
    header = struct.pack(">IIBBBBB", width, height, 8, 6 if alpha else 2, 0, 0, 0)
    return (b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", header) + chunk(b"IDAT", zlib.compress(raw, 9))
            + chunk(b"IEND", b""))


def blocks(x, y, width, height):
    """Four blocks: red top left, green top right, blue bottom left, yellow bottom right."""
    top, left = y < height // 2, x < width // 2
    return {(True, True): (224, 32, 32), (True, False): (32, 160, 32), (False, True): (32, 32, 224),
            (False, False): (224, 224, 32)}[(top, left)]


def pictures():
    """Wide: 40 x 20 pixels without alpha; Tall: 20 x 40 with alpha (the bottom right block half transparent)."""
    wide = png(40, 20, lambda x, y: blocks(x, y, 40, 20) + (255,), alpha=False)

    def tall_pixel(x, y):
        r, g, b = blocks(x, y, 20, 40)
        return r, g, b, 128 if (x >= 10 and y >= 20) else 255
    tall = png(20, 40, tall_pixel, alpha=True)
    return {"Wide": base64.b64encode(wide).decode("ascii"), "Tall": base64.b64encode(tall).decode("ascii")}


# ---------------------------------------------------------------------------------------------------------------------
# The definitions. Each returns (items, body height, report options) and fills the scene's design.

def push(gap):
    """A grows from 20 to three lines (46.552); B lies under it, `gap` below A's designed bottom."""
    def build(s):
        return [s.text("A", 0, 0, lines=3), s.text("B", 0, 20 + gap)], 200, {}
    return build


def other_column(s):
    """B under A's designed bottom but in another column (no horizontal overlap)."""
    return [s.text("A", 0, 0, lines=3), s.text("B", 130, 30)], 200, {}


def beside(s):
    """B beside A: its top above A's designed bottom, no overlap."""
    return [s.text("A", 0, 0, lines=3), s.text("B", 130, 10)], 200, {}


def overlap(s):
    """B overlaps A's designed box (from 10 pt right of A's left and 10 pt below its top)."""
    return [s.text("A", 0, 0, lines=3), s.text("B", 60, 10)], 200, {}


def partial(s):
    """B under A, overlapping it horizontally by 40 pt only."""
    return [s.text("A", 0, 0, lines=3), s.text("B", 60, 30)], 200, {}


def two_above(s):
    """B under Three (grows by 26.552, gap 20) and Five (grows by 54.92, gap 10)."""
    return [s.text("Three", 0, 0, 80, lines=3), s.text("Five", 100, 10, 80, lines=5), s.text("B", 0, 40, 180)], 200, {}


def above_fixed(lines):
    """B under a growing A (gap 50) and a box D that does not grow and ends at 60 (gap 10)."""
    def build(s):
        return [s.text("A", 0, 0, 80, lines=lines), s.text("D", 100, 0, 80, 60), s.text("B", 0, 70, 180)], 200, {}
    return build


def chain(s):
    """A pushes B, B pushes C; C is also under D, which does not grow; E lies far below C."""
    return [s.text("A", 0, 0, lines=3), s.text("B", 0, 30, lines=3), s.text("D", 130, 0, 100, 70),
            s.text("C", 0, 80, 230), s.text("E", 0, 300, 230)], 400, {}


def no_grow(s):
    """A holds three lines but has no CanGrow; B lies under it."""
    return [s.text("A", 0, 0, lines=3, can_grow=False), s.text("B", 0, 30)], 200, {}


HIDE = '=("a" = "a")'


NULL_PARAMETER = ("  <ReportParameters>\n    <ReportParameter Name=\"Missing\">\n      <DataType>String</DataType>\n"
                  "      <Nullable>true</Nullable>\n      <Prompt>Missing</Prompt>\n    </ReportParameter>\n"
                  "  </ReportParameters>\n")


def empty_values(s):
    """Boxes 8 pt high (less than one line) and 20 pt high: an empty value and a null (a parameter given null); a box
    under each."""
    items = []
    for column, (label, value) in enumerate((("Empty", ""), ("Null", "=Parameters!Missing.Value"))):
        for row, height in enumerate((8, 20)):
            x, y = column * 230 + row * 110, 0
            items.append(s.text(f"{label}{height}", x, y, 100, height, lines=0, value=value))
            items.append(s.text(f"Under{label}{height}", x, y + height + 5, 100))
    return items, 200, {"parameters": NULL_PARAMETER}


def hidden_textbox(expression, data=False):
    def build(s):
        return [s.text("A", 0, 0), s.text("H", 0, 30, 100, 40, hidden=expression), s.text("B", 0, 80),
                s.text("Side", 130, 80)], 200, {"data": data}
    return build


def hidden_rectangle(expression):
    def build(s):
        inner = lambda at: s.text("Inside", 10, 10, offset=at)
        return [s.text("A", 0, 0), s.rectangle("H", 0, 30, 120, 40, inner, hidden=expression), s.text("B", 0, 80)],             200, {}
    return build


def hidden_tablix(expression):
    def build(s):
        table = tablix(s, "H", 0, 30, (60, 60), [(20, [Cell("x"), Cell("=Fields!Name.Value")])],
                       [detail_member("H")], hidden=expression)
        return [s.text("A", 0, 0), table, s.text("B", 0, 80)], 200, {"data": True}
    return build


def body_end(kind):
    """The last item 20 pt high at the top of a body 200 pt high: as designed, grown to three lines, or hidden."""
    def build(s):
        if kind == "grow":
            return [s.text("A", 0, 0, lines=3)], 200, {}
        if kind == "hidden":
            return [s.text("A", 0, 0), s.text("H", 0, 100, hidden="true")], 200, {}
        return [s.text("A", 0, 0)], 200, {}
    return build


def body_end_last(kind):
    """Items near the bottom of the body: the last one 30 pt above the body's bottom; it grows, or a hidden item lies
    under it."""
    def build(s):
        if kind == "grow":
            return [s.text("A", 0, 0), s.text("Last", 0, 150, lines=3)], 200, {}
        return [s.text("A", 0, 0), s.text("Last", 0, 120), s.text("H", 0, 160, hidden="true")], 200, {}
    return build


def rect_grow(s):
    """Rectangle R (200 x 100) holding T1, which grows by 26.552, and T2 under it; 50 pt free under T2; U under R."""
    inner = lambda at: s.text("T1", 10, 10, lines=3, offset=at) + s.text("T2", 10, 30, offset=at)
    return [s.rectangle("R", 0, 0, 200, 100, inner), s.text("U", 0, 110, 200)], 300, {}


def rect_nested(s):
    """Three rectangles one in another; the deepest holds T growing by 54.92; U under the outermost."""
    def r3(at):
        return s.text("T", 10, 10, lines=5, offset=at)

    def r2(at):
        return s.rectangle("R3", 10, 10, 240, 60, r3, offset=at)

    def r1(at):
        return s.rectangle("R2", 10, 10, 260, 100, r2, offset=at)
    return [s.rectangle("R1", 0, 0, 280, 140, r1), s.text("U", 0, 150, 280)], 300, {}


def rect_beside(s):
    """A grows by 54.92; rectangle R beside it (its top above A's designed bottom) and rectangle Q under it in another
    column."""
    inner = lambda name: (lambda at: s.text(name, 10, 10, offset=at))
    return [s.text("A", 0, 0, lines=5), s.rectangle("R", 130, 10, 120, 60, inner("InR")),
            s.rectangle("Q", 270, 30, 120, 60, inner("InQ"))], 200, {}


def rect_hidden_child(expression):
    """Rectangle R holding T1, a hidden T2 (40 high) and T3 under it; U under R."""
    def build(s):
        inner = lambda at: (s.text("T1", 10, 10, offset=at)
                            + s.text("T2", 10, 40, 100, 40, hidden=expression, offset=at)
                            + s.text("T3", 10, 90, offset=at))
        return [s.rectangle("R", 0, 0, 200, 130, inner), s.text("U", 0, 140, 200)], 300, {}
    return build


def rect_hidden_last(s):
    """Rectangle R holding T1 and, under it, a T2 hidden by an expression, the last child; U under R."""
    inner = lambda at: s.text("T1", 10, 10, offset=at) + s.text("T2", 10, 40, 100, 40, hidden=HIDE, offset=at)
    return [s.rectangle("R", 0, 0, 200, 100, inner), s.text("U", 0, 110, 200)], 300, {}


def rect_children_push(s):
    """Rectangle R holding T1 (grows by 26.552), T2 beside T1 and T3 under both; U under R."""
    inner = lambda at: (s.text("T1", 10, 10, 80, lines=3, offset=at) + s.text("T2", 100, 10, 80, offset=at)
                        + s.text("T3", 10, 40, 170, offset=at))
    return [s.rectangle("R", 0, 0, 200, 100, inner), s.text("U", 0, 110, 200)], 300, {}


def body_grow_free(s):
    """A body 200 high whose last item ends at 60 and grows by 26.552."""
    return [s.text("A", 0, 0), s.text("Last", 0, 40, lines=3)], 200, {}


# Tables.

def table_geometry(s):
    """Header (20 high), a detail row (18 high) and a footer (22 high); columns 60, 100, 140 (sum 300) with Width 320
    and Height 70; U 15 under the designed bottom."""
    table = tablix(s, "T", 0, 0, (60, 100, 140),
                   [(20, [Cell("H1"), Cell("H2"), Cell("H3")]),
                    (18, [Cell("=Fields!Name.Value"), Cell("=Fields!Kind.Value"), Cell("d")]),
                    (22, [Cell("F1"), Cell("F2"), Cell("F3")])],
                   [member(keep="After"), detail_member("T"), member(keep="Before")], width=320, height=70)
    return [table, s.text("U", 0, 85, 300)], 300, {"data": True}


def table_grow(s):
    """Detail rows of 20 with one cell holding Text (row 2: three lines); U 10 under the designed bottom."""
    table = tablix(s, "T", 0, 0, (60, 100, 140),
                   [(20, [Cell("H1"), Cell("H2"), Cell("H3")]),
                    (20, [Cell("=Fields!Name.Value"), Cell("=Fields!Text.Value"), Cell("d")]),
                    (20, [Cell("F1"), Cell("F2"), Cell("F3")])],
                   [member(keep="After"), detail_member("T"), member(keep="Before")])
    return [table, s.text("U", 0, 70, 300)], 300, {"data": True}


def table_repeat(s):
    """Header, detail and footer rows of 20; U 10 under the designed bottom; printed with 0, 1 and 4 rows."""
    table = tablix(s, "T", 0, 0, (100, 100),
                   [(20, [Cell("H1"), Cell("H2")]), (20, [Cell("=Fields!Name.Value"), Cell("d")]),
                    (20, [Cell("F1"), Cell("F2")])],
                   [member(keep="After"), detail_member("T"), member(keep="Before")])
    return [table, s.text("U", 0, 70, 200)], 300, {"data": True}


def table_spans(s):
    """Five columns of 50; rows with cells spanning 2, 3 and 5 columns; the 5-column cell of the last detail row holds
    Text (three lines in row 2)."""
    c = lambda value, span=1: Cell(value, span)
    table = tablix(s, "T", 0, 0, (50, 50, 50, 50, 50),
                   [(20, [c("S2", 2), c("x"), c("y"), c("z")]),
                    (20, [c("a"), c("S3", 3), c("b")]),
                    (20, [c("S5", 5)]),
                    (20, [c("=Fields!Name.Value", 2), c("=Fields!Text.Value", 3)])],
                   [member(), member(), member(), detail_member("T")])
    return [table, s.text("U", 0, 90, 250)], 300, {"data": True}


def table_group(s):
    """One group on Kind with a group header row and a group footer row (static rows); a table header and footer."""
    table = tablix(s, "T", 0, 0, (100, 100),
                   [(20, [Cell("H1"), Cell("H2")]),
                    (20, [Cell("=First(Fields!Kind.Value)"), Cell("=CountRows()")]),
                    (20, [Cell("gf1"), Cell("gf2")]),
                    (20, [Cell("F1"), Cell("F2")])],
                   [member(keep="After"),
                    group_member("ByKind", "=Fields!Kind.Value", [member(keep="After"), member(keep="Before")]),
                    member(keep="Before")])
    return [table, s.text("U", 0, 90, 200)], 300, {"data": True}


def table_hidden_rows(s):
    """Group header rows hidden for the group b; a footer hidden by a constant and one by an expression; a footer
    shown."""
    table = tablix(s, "T", 0, 0, (100, 100),
                   [(20, [Cell("=First(Fields!Kind.Value)"), Cell("=CountRows()")]),
                    (20, [Cell("F1 hidden"), Cell("true")]),
                    (20, [Cell("F2 hidden"), Cell("expression")]),
                    (20, [Cell("F3"), Cell("shown")])],
                   [group_member("ByKind", "=Fields!Kind.Value", [member('=(Fields!Kind.Value = "b")', "After")]),
                    member("true", "Before"), member('=("a" = "a")', "Before"), member(keep="Before")])
    return [table, s.text("U", 0, 90, 200)], 300, {"data": True}


def table_hidden_whole(s):
    """A table hidden when it has no rows (`=(CountRows() = 0)`); printed with rows and without."""
    table = tablix(s, "T", 0, 30, (100, 100),
                   [(20, [Cell("H1"), Cell("H2")]), (20, [Cell("=Fields!Name.Value"), Cell("d")])],
                   [member(keep="After"), detail_member("T")], hidden="=(CountRows() = 0)")
    return [s.text("A", 0, 0, 200), table, s.text("U", 0, 80, 200)], 300, {"data": True}


SOLID_BLACK = ("Solid", "Black")


def table_borders(s):
    """Cells with Border Solid side by side and one above the other (with backgrounds); a BottomBorder on the header
    cells (no background); a Border on the tablix."""
    b = lambda value: Cell(value, border=SOLID_BLACK)
    table = tablix(s, "T", 10, 10, (80, 100),
                   [(20, [Cell("H1", background=False, bottom_border=("Solid", None)),
                          Cell("H2", background=False, bottom_border=("Solid", None))]),
                    (20, [b("=Fields!Name.Value"), b("d")])],
                   [member(keep="After"), detail_member("T")], background=False, border=("Solid", "Green"))
    return [table], 200, {"data": True}


def table_list(s):
    """A list: one column, one detail row (60 high) whose cell holds a rectangle with three textboxes at free places;
    T1 holds Text (three lines in row 2), T2 lies beside T1, T3 under T1."""
    def block(scene):
        return (scene.text("T1", 5, 5, 100, value="=Fields!Text.Value", record=False)
                + scene.text("T2", 120, 5, 100, value="=Fields!Name.Value", record=False)
                + scene.text("T3", 5, 30, 200, value="under", record=False))
    table = tablix(s, "L", 0, 0, (240,), [(60, [Cell(None, rectangle=block)])], [detail_member("L")])
    return [table, s.text("U", 0, 70, 240)], 400, {"data": True}


def table_in_rectangle(s):
    """A table (header and detail rows of 20) inside rectangle R (260 x 80) at 10, 10; U under R."""
    def inner(at):
        return tablix(s, "T", 10, 10, (100, 100),
                      [(20, [Cell("H1"), Cell("H2")]), (20, [Cell("=Fields!Name.Value"), Cell("d")])],
                      [member(keep="After"), detail_member("T")], offset=at)
    return [s.rectangle("R", 0, 0, 260, 80, inner), s.text("U", 0, 90, 260)], 300, {"data": True}


# Borders, fills, images, overlap.

def borders(s):
    """Border Solid in LightGrey, Green and Black on textboxes and rectangles (no background); a BottomBorder only;
    two boxes sharing an edge; a growing box with a border; a box with a background and a border; a rectangle with a
    background and a border holding a textbox with both."""
    items = []
    for column, colour in enumerate(("LightGrey", "Green", "Black")):
        items.append(s.text(f"Text{colour}", column * 130, 0, background=False, border=("Solid", colour)))
        items.append(s.rectangle(f"Rect{colour}", column * 130, 40, 100, 30, None, background=False,
                                 border=("Solid", colour)))
    items.append(s.text("Bottom", 0, 90, background=False, bottom_border=("Solid", None)))
    items.append(s.text("Left", 130, 90, background=False, border=SOLID_BLACK))
    items.append(s.text("Right", 230, 90, background=False, border=SOLID_BLACK))
    items.append(s.text("Grown", 0, 130, lines=3, background=False, border=SOLID_BLACK))
    items.append(s.text("Filled", 130, 130, background="#E0E0A0", border=SOLID_BLACK))
    child = lambda at: s.text("Child", 10, 10, background="#A0E0E0", border=("Solid", "Green"), offset=at)
    items.append(s.rectangle("Holder", 260, 130, 140, 50, child, background="#E0A0E0", border=SOLID_BLACK))
    return items, 260, {"body_background": False}


FILL_FIELDS = {"Name": "String", "Text": "String", "Kind": "String", "Colour": "String"}


def fills(s):
    """Rectangle backgrounds: a name, #RRGGBB, from a field holding a name, one holding #RRGGBB, one holding a text that
    is no colour; empty rectangles 1 pt and 0.5 pt high as rules."""
    items = [s.rectangle("Named", 0, 0, 100, 30, None, background="Green"),
             s.rectangle("Hex", 130, 0, 100, 30, None, background="#20A060"),
             s.rectangle("FromField", 260, 0, 100, 30, None, background='=First(Fields!Colour.Value, "Rows")')]
    # The Colour field of the rows: "Red", "#2060E0", "no colour"; one detail row each, whose cell takes it as its
    # background.
    table = tablix(s, "Colours", 0, 50, (100,), [(30, [Cell("=Fields!Name.Value", background="=Fields!Colour.Value")])],
                   [detail_member("Colours")], background=False)
    items.append(table)
    items.append(s.rectangle("Rule1", 0, 150, 300, 1, None, background="Black"))
    items.append(s.rectangle("Rule05", 0, 170, 300, 0.5, None, background="Black"))
    return items, 220, {"data": True, "body_background": False}


def body_style(s):
    """A body with a border and a background; one textbox."""
    return [s.text("A", 10, 10)], 100, {"body_background": "#F0E0C0", "body_border": ("Solid", "Green")}


def images_case(s):
    """Wide (40 x 20 px, no alpha) and Tall (20 x 40 px, alpha) in boxes wider and taller than their ratio, FitProportional
    and Fit; one with padding 5 and a border; one in a rectangle; one under a growing textbox."""
    items = [s.image("WideInWide", 0, 0, 120, 30, "Wide", "FitProportional"),
             s.image("WideInTall", 140, 0, 60, 60, "Wide", "FitProportional"),
             s.image("TallInWide", 220, 0, 80, 40, "Tall", "FitProportional"),
             s.image("WideFit", 320, 0, 120, 30, "Wide", "Fit"),
             s.image("Padded", 0, 80, 80, 40, "Wide", "Fit", padding=5, border=SOLID_BLACK),
             s.rectangle("R", 140, 80, 120, 60, lambda at: s.image("InRect", 10, 10, 60, 30, "Wide", "Fit", offset=at)),
             s.text("Grows", 300, 80, lines=3),
             s.image("Under", 300, 110, 60, 30, "Tall", "FitProportional")]
    return items, 220, {"images": pictures()}


def overlap_order(s):
    """Pairs of overlapping boxes: by definition order alone, ZIndex in definition order, ZIndex against it; then pairs
    whose definition order is against their place: the lower one first, the right one first (same top), and the lower
    one first with the same ZIndex."""
    return [s.text("First", 0, 0, 80, 40), s.text("Second", 40, 20, 80, 40),
            s.text("LowZ", 150, 0, 80, 40, zindex=1), s.text("HighZ", 190, 20, 80, 40, zindex=2),
            s.text("TopZ", 300, 0, 80, 40, zindex=2), s.text("BottomZ", 340, 20, 80, 40, zindex=1),
            s.text("Lower", 0, 120, 80, 40), s.text("Upper", 40, 100, 80, 40),
            s.text("SameTopRight", 190, 100, 80, 40), s.text("SameTopLeft", 150, 100, 80, 40),
            s.text("LowerZ", 300, 120, 80, 40, zindex=3), s.text("UpperZ", 340, 100, 80, 40, zindex=3)], 200, {}


def overlap_push(s):
    """A grows by 26.552; B overlaps A's designed box; C lies under both A and B."""
    return [s.text("A", 0, 0, lines=3), s.text("B", 60, 10), s.text("C", 0, 50, 200)], 200, {}


def chain_pure(s):
    """A pushes B, B grows too and pushes C, C pushes E; nothing beside them."""
    return [s.text("A", 0, 0, lines=3), s.text("B", 0, 30, lines=3), s.text("C", 0, 80, 230),
            s.text("E", 0, 300, 230)], 400, {}


DATA_FALSE = '=(First(Fields!Kind.Value, "Rows") = "x")'


def hidden_fixed(expression):
    """A grows from 20 to 46.552 (ends at 66.552 on the body, 40 designed); H, hidden, lies beside it and ends at 60
    (80 on the page); B lies under both, 10 under H."""
    def build(s):
        return [s.text("A", 0, 0, 80, lines=3), s.text("H", 100, 0, 80, 60, hidden=expression),
                s.text("B", 0, 70, 180)], 200, {}
    return build


def hidden_grow(expression):
    """H, hidden, holds five lines with CanGrow (74.92 if it grew); B lies 10 under its designed bottom."""
    def build(s):
        return [s.text("H", 0, 0, lines=5, hidden=expression), s.text("B", 0, 30)], 200, {}
    return build


def table_borders_plain(s):
    """Three columns and three rows of cells with Border Solid Black, no background; the tablix has no border."""
    b = lambda value: Cell(value, background=False, border=SOLID_BLACK)
    table = tablix(s, "T", 10, 10, (60, 80, 100),
                   [(20, [b("a"), b("b"), b("c")]), (20, [b("=Fields!Name.Value"), b("d"), b("e")]),
                    (20, [b("f"), b("g"), b("h")])],
                   [member(keep="After"), detail_member("T"), member(keep="Before")], background=False)
    return [table], 200, {"data": True}


def table_geometry_small(s):
    """Header, detail (two rows) and footer rows of 20; columns 60, 100, 140 (sum 300) with Width 250 and Height 40
    (rows: 60); U 15 under the sum of the rows, 35 under Height."""
    table = tablix(s, "T", 0, 0, (60, 100, 140),
                   [(20, [Cell("H1"), Cell("H2"), Cell("H3")]),
                    (20, [Cell("=Fields!Name.Value"), Cell("d"), Cell("e")]),
                    (20, [Cell("F1"), Cell("F2"), Cell("F3")])],
                   [member(keep="After"), detail_member("T"), member(keep="Before")], width=250, height=40)
    return [table, s.text("U", 0, 75, 300)], 300, {"data": True}


def overlap_kinds(s):
    """A textbox, a rectangle with a child, a table and an image overlapping one another; top row: same top, lefts
    against the definition order, no ZIndex; bottom row: the same with ZIndex against the lefts."""
    items = []
    for row, top, zindex in ((0, 0, None), (1, 100, True)):
        z = (lambda n: n) if zindex else (lambda n: None)
        child = lambda at, row=row: s.text(f"Child{row}", 5, 5, 60, offset=at)
        items.append(s.text(f"Text{row}", 120, top, 80, 60, zindex=z(1)))
        items.append(s.rectangle(f"Rect{row}", 80, top, 80, 60, child, zindex=z(2)))
        items.append(tablix(s, f"Table{row}", 40, top, (80,), [(20, [Cell("=Fields!Name.Value")])],
                            [detail_member(f"Table{row}")], zindex=z(3)))
        items.append(s.image(f"Image{row}", 0, top, 80, 60, "Wide", "Fit", zindex=z(4)))
    return items, 300, {"data": True, "images": pictures()}


def hidden_value(expression, rows, row=None):
    """The value of a Hidden expression of these cases: over the rows of the item's dataset, or the row of a table row
    (the first row of its group). None: no Hidden."""
    if expression is None:
        return False
    values = {"true": True, HIDE: True, "=True": True, "=False": False}
    if expression in values:
        return values[expression]
    if expression == DATA_FALSE:
        return rows[0]["Kind"] == "x"
    if expression == "=(CountRows() = 0)":
        return not rows
    if expression == '=(Fields!Kind.Value = "b")':
        return row["Kind"] == "b"
    raise ValueError(f"no value known for the Hidden expression {expression}")


def rect_edges(framed):
    """A rectangle (240 x 140, at 100, 40, well inside the body), with a border of its own when `framed`, holding boxes
    with Border Solid Black (no background) on its left, top, right and bottom edges, in its top left and bottom right
    corners, and one in the middle."""
    def build(s):
        def inner(at):
            boxes = [("OnLeft", 0, 60), ("OnTop", 90, 0), ("OnRight", 180, 60), ("OnBottom", 90, 120),
                     ("CornerTopLeft", 0, 0), ("CornerBottomRight", 180, 120), ("Middle", 90, 60)]
            return "".join(s.text(name, left, top, 60, 20, value="e", background=False, border=SOLID_BLACK,
                                  offset=at)
                           for name, left, top in boxes)
        return [s.rectangle("R", 100, 40, 240, 140, inner, background=False,
                            border=SOLID_BLACK if framed else None)], 260, {"body_background": False}
    return build


def body_right_edge(width):
    """A box with Border Solid Black whose right side lies on the body's right edge; the body `width` wide."""
    def build(s):
        return [s.text("OnBodyRight", width - 100, 40, 100, 20, background=False, border=SOLID_BLACK)], 100, {
            "body_background": False, "body_width": width}
    return build


DEFINITIONS = {
    # Growth and pushing in the body.
    "layout-push-gap-0": push(0), "layout-push-gap-3": push(3), "layout-push-gap-37": push(37),
    "layout-push-other-column": other_column, "layout-push-beside": beside, "layout-push-overlap": overlap,
    "layout-push-partial": partial, "layout-push-two-above": two_above,
    "layout-push-above-fixed": above_fixed(3), "layout-push-above-fixed-passed": above_fixed(5),
    "layout-push-chain": chain, "layout-push-chain-pure": chain_pure,
    "layout-hidden-fixed-constant": hidden_fixed("true"), "layout-hidden-fixed-expression": hidden_fixed(HIDE),
    "layout-hidden-grow-constant": hidden_grow("true"), "layout-hidden-grow-expression": hidden_grow(HIDE),
    "layout-hidden-textbox-true": hidden_textbox("=True"), "layout-hidden-textbox-false": hidden_textbox("=False"),
    "layout-hidden-textbox-data-false": hidden_textbox(DATA_FALSE, data=True), "layout-push-no-grow": no_grow, "layout-empty-values": empty_values,
    "layout-hidden-textbox": hidden_textbox("true"), "layout-hidden-textbox-expression": hidden_textbox(HIDE),
    "layout-hidden-rectangle": hidden_rectangle("true"), "layout-hidden-rectangle-expression": hidden_rectangle(HIDE),
    "layout-hidden-tablix": hidden_tablix("true"), "layout-hidden-tablix-expression": hidden_tablix(HIDE),
    "layout-body-end-plain": body_end("plain"), "layout-body-end-grow": body_end("grow"),
    "layout-body-end-hidden": body_end("hidden"), "layout-body-last-grow": body_end_last("grow"),
    "layout-body-last-hidden": body_end_last("hidden"),
    # Rectangles; ConsumeContainerWhitespace.
    "layout-rect-grow": rect_grow, "layout-rect-nested": rect_nested, "layout-rect-beside": rect_beside,
    "layout-rect-hidden-child": rect_hidden_child("true"),
    "layout-rect-hidden-child-expression": rect_hidden_child(HIDE), "layout-rect-hidden-last": rect_hidden_last,
    "layout-rect-children-push": rect_children_push,
    "layout-body-grow-free": body_grow_free,
    # Tables on one page.
    "table-geometry": table_geometry, "table-grow": table_grow, "table-repeat": table_repeat, "table-spans": table_spans,
    "table-group": table_group, "table-hidden-rows": table_hidden_rows, "table-hidden-whole": table_hidden_whole,
    "table-borders": table_borders, "table-borders-plain": table_borders_plain,
    "table-geometry-small": table_geometry_small, "table-list": table_list, "table-in-rectangle": table_in_rectangle,
    # Borders, fills, images, overlap.
    "border-solid": borders, "border-rect-edges": rect_edges(True), "border-rect-edges-plain": rect_edges(False),
    "border-body-right": body_right_edge(BODY_WIDTH), "border-body-right-full": body_right_edge(PRINTABLE_WIDTH),
    "fill-colours": fills, "border-body": body_style, "image-sizing": images_case,
    "overlap-order": overlap_order, "overlap-kinds": overlap_kinds, "overlap-push": overlap_push,
}

# Definitions printed a second time with ConsumeContainerWhitespace false.
CONSUME_FALSE = ["layout-rect-grow", "layout-rect-hidden-child", "layout-rect-hidden-child-expression",
                 "layout-rect-hidden-last", "layout-body-grow-free", "layout-body-end-grow",
                 "layout-rect-nested", "layout-body-last-hidden"]

LINES3 = "one\r\ntwo\r\nthree"

# Data per case (definition, rows of "Rows"); cases not named here print their definition without data.
CASE_DATA = {
    "layout-hidden-tablix": ("layout-hidden-tablix", rows(2)),
    "layout-hidden-tablix-expression": ("layout-hidden-tablix-expression", rows(2)),
    "table-geometry": ("table-geometry", rows(4)),
    "table-grow": ("table-grow", rows(4, {1: LINES3})),
    "table-repeat-0": ("table-repeat", rows(0)),
    "table-repeat-1": ("table-repeat", rows(1)),
    "table-repeat-4": ("table-repeat", rows(4)),
    "table-spans": ("table-spans", rows(3, {1: LINES3})),
    "table-group": ("table-group", rows(5, kinds=["b", "a", "b", "c", "a"])),
    "table-hidden-rows": ("table-hidden-rows", rows(5, kinds=["b", "a", "b", "c", "a"])),
    "table-hidden-whole-rows": ("table-hidden-whole", rows(2)),
    "table-hidden-whole-none": ("table-hidden-whole", rows(0)),
    "table-borders": ("table-borders", rows(2)),
    "table-borders-plain": ("table-borders-plain", rows(1)),
    "table-geometry-small": ("table-geometry-small", rows(2)),
    "overlap-kinds": ("overlap-kinds", rows(1)),
    "layout-hidden-textbox-data-false": ("layout-hidden-textbox-data-false", rows(1)),
    "table-list": ("table-list", rows(3, {1: LINES3})),
    "table-in-rectangle": ("table-in-rectangle", rows(3)),
    "fill-colours": ("fill-colours", [dict(r, Colour=c) for r, c in zip(rows(3), ("Red", "#2060E0", "no colour"))]),
}

DESIGNS = {}


def build(name, consume=True):
    scene = Scene()
    items, height, options = DEFINITIONS[name](scene)
    rdlc = report(items, height, design=scene.design, consume=consume, **options)
    return rdlc, scene.design.items


def all_definitions():
    """(definition name, rdlc, design) for every definition."""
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
        if name in ("table-repeat", "table-hidden-whole"):
            continue
        result[name] = (name, {})
    for name, (definition, data) in CASE_DATA.items():
        result[name] = (definition, {"Rows": {"fields": ROW_FIELDS, "rows": data}})
    return result


def main():
    folder = sys.argv[1] if len(sys.argv) > 1 else os.path.join(HERE, "cases")
    os.makedirs(folder, exist_ok=True)
    for name, rdlc, _ in all_definitions():
        with open(os.path.join(folder, name + ".rdlc"), "w", encoding="utf-8", newline="\n") as file:
            file.write(rdlc)
    for name, (definition, data) in cases().items():
        parameters = {"Missing": None} if definition == "layout-empty-values" else {}
        case = {"report": definition + ".rdlc", "culture": "en-US", "parameters": parameters, "dataSets": data}
        with open(os.path.join(folder, name + ".json"), "w", encoding="utf-8", newline="\n") as file:
            file.write(json.dumps(case, indent=2, ensure_ascii=False) + "\n")


if __name__ == "__main__":
    main()
