"""Writes the subreport cases of cases/ (sub-*): reports whose body, table rows or list blocks hold subreports.

Usage: python make-subreport-cases.py [cases folder]

A case is a parent definition `<case>.rdlc` and one definition per subreport, `<case>.<ReportName>.rdlc`, which the
case file names under `subreports`. The parent prints on A4 with a body 480 pt wide (one page), or, for the cases of
more than one page (`sub-page-*`), on the small page of the page cases (300 x 200 pt, margins 20). As in the layout
cases every item has a background colour of its own (or a border), and so has the body of every subreport, so that
the read-back shows each box as a filled path of that colour (`shapes.txt`). A textbox that grows holds lines broken
by `vbCrLf` in Lato 10 pt with padding 2 (n lines: 4 + n x 14.184 pt).

A subreport's datasets reach every instance whole; the subreport filters them on its parameter `Key` (an `Equal`
filter on the dataset), as a real report does. The dataset of a subreport is `Lines` (Key, Name, Text); the parent's
is `Rows` (Name, Text, Kind, Colour) of the layout cases.

`DESIGNS` keeps, per case, every item with its colour and its designed box, for verify.py: the parent's items on the
page (points from the top left corner of the page), and the items of each subreport definition as `subreports[name]`,
in points from the top left corner of that subreport's body.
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
datacases = _load("make_data_cases", "make-data-cases.py")
pt, HEADER, MARGIN = layout.pt, layout.HEADER, layout.MARGIN
Scene, Cell, Member, tablix, ROW_FIELDS = layout.Scene, layout.Cell, layout.Member, layout.tablix, layout.ROW_FIELDS
xml_text, style_xml, position_xml, zindex_xml = layout.xml_text, layout.style_xml, layout.position_xml, layout.zindex_xml
SOLID_BLACK = ("Solid", "Black")
data_sets_xml, parameters_xml = datacases.data_sets_xml, datacases.parameters_xml

A4 = (layout.PAGE_WIDTH, layout.PAGE_HEIGHT)
SMALL = (300, 200)
LINE_FIELDS = {"Key": "String", "Name": "String", "Text": "String"}
KEY_FILTER = [("=Fields!Key.Value", "=Parameters!Key.Value")]
KEY_PARAMETER = [("Key", "String", False, False, None)]


class Inner:
    """A subreport definition: its page (width, height), margins, body width and height, its items (a function of the
    scene giving their XML), datasets, parameters, page header and footer heights, language, body background and
    border."""

    def __init__(self, items, height, width=150, page=(400, 300), margin=30, data_sets=None, parameters=None,
                 header=None, footer=None, language=None, background=True, border=None, consume=True):
        self.items, self.height, self.width, self.page, self.margin = items, height, width, page, margin
        self.data_sets, self.parameters = data_sets, parameters
        self.header, self.footer, self.language = header, footer, language
        self.background, self.border, self.consume = background, border, consume


class Case:
    """The scene of one case: the parent's design (`scene.design.items`) and the subreport definitions it collects."""

    def __init__(self):
        self.scene = Scene()
        self.definitions = {}  # ReportName -> rdlc
        self.inner_designs = {}  # ReportName -> design items


def section(scene, tag, height, label):
    """A page header or footer `height` high holding one textbox, with a fill of its own."""
    colour = scene.design.colour()
    text_colour = scene.design.colour()
    scene.design.add(f"{label}.{tag}", "section", colour, 0, 0, None, height, text=f"{label} {tag}",
                     text_colour=text_colour)
    text = scene.text(f"{label}{tag}Text", 5, 2, 100, 12, value=f"{label} {tag}", background=text_colour,
                      record=False)
    return (f"    <{tag}><Height>{pt(height)}</Height><PrintOnFirstPage>true</PrintOnFirstPage>"
            f"<PrintOnLastPage>true</PrintOnLastPage><ReportItems>{text}</ReportItems>{style_xml(colour)}</{tag}>\n")


def define(case, name, inner):
    """Writes the subreport definition `name` from `inner`; its items are recorded in a design of their own (points from
    the top left corner of its body, as the layout designs record them from the page margin)."""
    if name in case.definitions:
        return
    scene = case.scene
    saved = scene.design.items
    scene.design.items = []
    colour = scene.design.colour() if inner.background is True else inner.background
    scene.design.add("Body", "body", colour, 0, 0, inner.width, inner.height, border=inner.border,
                     page=inner.page, margin=inner.margin, consume=inner.consume, language=inner.language,
                     defaults={name: default for name, _, _, _, default in (inner.parameters or [])})
    items = inner.items(scene)
    sections = ""
    if inner.header:
        sections += section(scene, "PageHeader", inner.header, name)
    if inner.footer:
        sections += section(scene, "PageFooter", inner.footer, name)
    for item in scene.design.items:
        item["left"] -= MARGIN
        item["top"] -= MARGIN
    case.inner_designs[name] = scene.design.items
    scene.design.items = saved
    language = f"  <Language>{inner.language}</Language>\n" if inner.language else ""
    consume = f"  <ConsumeContainerWhitespace>{'true' if inner.consume else 'false'}</ConsumeContainerWhitespace>\n"
    case.definitions[name] = (
        HEADER + language + consume + "  <Body>\n    <ReportItems>\n" + "".join(items) + "    </ReportItems>\n"
        + f"    <Height>{pt(inner.height)}</Height>\n    {style_xml(colour, inner.border)}\n  </Body>\n"
        + f"  <Width>{pt(inner.width)}</Width>\n  <Page>\n" + sections
        + f"    <PageHeight>{pt(inner.page[1])}</PageHeight>\n    <PageWidth>{pt(inner.page[0])}</PageWidth>\n"
        + "".join(f"    <{side}Margin>{pt(inner.margin)}</{side}Margin>\n"
                  for side in ("Left", "Right", "Top", "Bottom"))
        + "  </Page>\n" + parameters_xml(inner.parameters) + data_sets_xml(inner.data_sets) + "</Report>\n")


def subreport(case, name, report_name, left, top, width, height, inner=None, parameters=(), keep=False, border=None,
              zindex=None, offset=(0, 0), record=True):
    """A subreport item; `inner` defines `report_name` (None: the case does not define it)."""
    if inner is not None:
        define(case, report_name, inner)
    if record:
        case.scene.design.add(name, "subreport", None, offset[0] + left, offset[1] + top, width, height,
                              report=report_name, border=border, keep=keep, zindex=zindex,
                              parameters=list(parameters))
    values = "".join(f'<Parameter Name="{key}"><Value>{xml_text(value)}</Value></Parameter>'
                     for key, value in parameters)
    return (f'<Subreport Name="{name}"><ReportName>{report_name}</ReportName>'
            + (f"<Parameters>{values}</Parameters>" if parameters else "")
            + ("<KeepTogether>true</KeepTogether>" if keep else "")
            + f"{position_xml(left, top, width, height)}{zindex_xml(zindex)}{style_xml(None, border)}</Subreport>\n")


def lines_table(scene, name, left, top, hidden=None, columns=(60, 80), border=None, data_set="Lines"):
    """A table over `data_set` (fields of `Lines`): one detail row Name | Text, 20 high."""
    cell = (lambda value: Cell(value, border=border)) if border else Cell
    xml = tablix(scene, name, left, top, columns,
                 [(20, [cell("=Fields!Name.Value"), cell("=Fields!Text.Value")])],
                 [layout.detail_member(name)], hidden=hidden)
    scene.design.items[-1]["data_set"] = data_set
    return xml.replace("<DataSetName>Rows</DataSetName>", f"<DataSetName>{data_set}</DataSetName>")


def lines(spec):
    """Rows of `Lines`: `spec` maps a key to its texts (a text may hold CR LF line breaks)."""
    return [{"Key": key, "Name": f"{key}-{index + 1}", "Text": text}
            for key, texts in spec.items() for index, text in enumerate(texts)]


def report(case, items, height, page=A4, body_width=480, header=None, footer=None, data=None, parameters=None,
           language=None, consume=True):
    """The parent definition: a body `body_width` wide and `height` high with a fill of its own, margins 20."""
    scene = case.scene
    colour = scene.design.colour()
    scene.design.add("Body", "body", colour, 0, 0, body_width, height, page=page, consume=consume)
    sections = ""
    if header:
        sections += section(scene, "PageHeader", header, "Parent")
    if footer:
        sections += section(scene, "PageFooter", footer, "Parent")
    lang = f"  <Language>{language}</Language>\n" if language else ""
    consume_xml = f"  <ConsumeContainerWhitespace>{'true' if consume else 'false'}</ConsumeContainerWhitespace>\n"
    return (HEADER + lang + consume_xml + "  <Body>\n    <ReportItems>\n" + "".join(items) + "    </ReportItems>\n"
            + f"    <Height>{pt(height)}</Height>\n    {style_xml(colour)}\n  </Body>\n"
            + f"  <Width>{pt(body_width)}</Width>\n  <Page>\n" + sections
            + f"    <PageHeight>{pt(page[1])}</PageHeight>\n    <PageWidth>{pt(page[0])}</PageWidth>\n"
            + "".join(f"    <{side}Margin>{pt(MARGIN)}</{side}Margin>\n" for side in ("Left", "Right", "Top", "Bottom"))
            + "  </Page>\n" + parameters_xml(parameters) + data_sets_xml(data) + "</Report>\n")


# ---------------------------------------------------------------------------------------------------------------------
# A subreport in the body (one page).

def plain_inner(height=60, width=150, grow=1, wide=False, header=15, footer=15, border=None):
    """Two textboxes on a body `width` x `height` with a fill: I1 at 10, 5; I2 at 20, `height` - 30, of `grow` lines;
    with `wide` a third, I3, whose right edge is the body's. Its own page (400 x 300, margins 30), page header and
    footer with fills."""
    def items(s):
        result = [s.text("I1", 10, 5), s.text("I2", 20, height - 30, lines=grow)]
        if wide:
            result.append(s.text("I3", width - 100, 5))
        return result
    return Inner(items, height, width, header=header, footer=footer, border=border)


def body_place(inner, border=None):
    """A at the top; the subreport S (200 x 80) at 100, 40; B under S's designed bottom, C beside S, D under C."""
    def build(c):
        return [c.scene.text("A", 0, 0), subreport(c, "S", "Inner", 100, 40, 200, 80, inner, border=border),
                c.scene.text("B", 100, 130), c.scene.text("C", 320, 40), c.scene.text("D", 320, 130)], 200, {}
    return build


def body_border(c):
    """Two subreports with a border: Sub1 holds content lower than the item (60 in 80), Sub2 higher (120 in 80); B1, B2
    under them."""
    return [subreport(c, "Sub1", "Low", 0, 40, 200, 80, plain_inner(60), border=SOLID_BLACK),
            subreport(c, "Sub2", "High", 240, 40, 200, 80, plain_inner(120), border=SOLID_BLACK),
            c.scene.text("B1", 0, 130), c.scene.text("B2", 240, 130)], 200, {}


def body_zindex(c):
    """Boxes overlapping a subreport's content: X1 above Sub1 (drawn first by its top), X2 below Sub1's top; Sub2 with
    ZIndex 2 under X3 with ZIndex 1."""
    return [subreport(c, "Sub1", "Inner", 40, 40, 200, 60, plain_inner(60)), c.scene.text("X1", 0, 30, 100, 40),
            c.scene.text("X2", 150, 70, 100, 40),
            subreport(c, "Sub2", "Inner", 40, 140, 200, 60, zindex=2), c.scene.text("X3", 0, 150, 100, 40, zindex=1)], \
        220, {}


def body_grid(c):
    """The subreport at 100.05, 40.03 holding I1 at 10.02, 5.01: where the mil grid of its text starts."""
    def items(s):
        return [s.text("I1", 10.02, 5.01), s.text("I2", 20, 30)]
    return [subreport(c, "S", "Inner", 100.05, 40.03, 200, 80, Inner(items, 60, header=None, footer=None)),
            c.scene.text("B", 0, 0.03)], 140, {}


def empty_inner(lines_given=True):
    """A table over `Lines` filtered on Key, hidden by `=(CountRows() = 0)`, at 0, 0, and nothing else; body 40."""
    def items(s):
        return [lines_table(s, "T", 0, 0, hidden="=(CountRows() = 0)")]
    return Inner(items, 40, 150, data_sets={"Lines": (LINE_FIELDS, KEY_FILTER)}, parameters=KEY_PARAMETER,
                 header=None, footer=None)


def body_rows(key):
    """S (200 x 40) holding `empty_inner` with Key `key`; B under it."""
    def build(c):
        return [c.scene.text("A", 0, 0), subreport(c, "S", "Inner", 0, 30, 200, 40, empty_inner(),
                                                   parameters=[("Key", key)]),
                c.scene.text("B", 0, 80)], 140, {}
    return build


# ---------------------------------------------------------------------------------------------------------------------
# Parameters and language.

def value_inner(parameters=KEY_PARAMETER):
    """Prints `key ` & the parameter Key in K, and the table of `Lines` filtered on Key under it."""
    def items(s):
        return [s.text("K", 0, 0, 140, 20, value='="key " & Parameters!Key.Value'), lines_table(s, "T", 0, 20)]
    return Inner(items, 60, 150, data_sets={"Lines": (LINE_FIELDS, KEY_FILTER)}, parameters=parameters,
                 header=None, footer=None)


TITLE = [("Title", "String", False, False, None)]


def param_values(c):
    """Three instances of one subreport: Key the constant r2, the parent's parameter Title (r3), and the first Name of
    the parent's dataset (r1)."""
    inner = value_inner()
    return [subreport(c, "Sub1", "Values", 0, 0, 150, 60, inner, parameters=[("Key", "r2")]),
            subreport(c, "Sub2", "Values", 160, 0, 150, 60, parameters=[("Key", "=Parameters!Title.Value")]),
            subreport(c, "Sub3", "Values", 320, 0, 150, 60,
                      parameters=[("Key", '=First(Fields!Name.Value, "Rows")')])], 100, {
        "data": {"Rows": (ROW_FIELDS, None)}, "parameters": TITLE}


def param_case(given, declared):
    """One instance: `given` the parameters the parent gives, `declared` those the subreport declares."""
    def build(c):
        return [c.scene.text("A", 0, 0),
                subreport(c, "S", "Values", 0, 30, 150, 60, value_inner(declared), parameters=given),
                c.scene.text("B", 0, 100)], 140, {}
    return build


def name_unknown(c):
    """The subreport names a definition the case does not give."""
    return [c.scene.text("A", 0, 0), subreport(c, "S", "Nowhere", 0, 30, 150, 60), c.scene.text("B", 0, 100)], 140, {}


def language_inner(language):
    def items(s):
        return [s.text("N", 0, 0, 140, 20, value="=12345 / 10").replace(
            "<FontFamily>Lato</FontFamily>", "<FontFamily>Lato</FontFamily><Format>n2</Format>")]
    return Inner(items, 20, 150, language=language, header=None, footer=None)


def language_case(c):
    """The parent with Language nl-NL prints 12345 / 10 (1234.5) with n2; Sub1's definition has no Language, Sub2's
    en-US. The thread's culture is de-CH (see CULTURE), so each of the three formats differs."""
    own = c.scene.text("P", 0, 0, 140, 20, value="=12345 / 10").replace(
        "<FontFamily>Lato</FontFamily>", "<FontFamily>Lato</FontFamily><Format>n2</Format>")
    return [own, subreport(c, "Sub1", "NoLanguage", 0, 30, 150, 20, language_inner(None)),
            subreport(c, "Sub2", "English", 0, 60, 150, 20, language_inner("en-US"))], 120, {"language": "nl-NL"}


def body_across(width):
    """S (200 x 80 at 100, 40) holds a body `width` wide: R1 right of S and above it, R2 right of S beside it, R3 under
    S overlapping it across, R4 right of S and under it, R5 beside S overlapping it by 10 across, L left of S."""
    def build(c):
        s = c.scene
        return [subreport(c, "S", "Inner", 100, 40, 200, 80, plain_inner(60, width=width, header=None, footer=None)),
                s.text("R1", 310, 0, 60), s.text("R2", 310, 50, 60), s.text("R3", 250, 130, 60),
                s.text("R4", 310, 200, 60), s.text("R5", 290, 90, 60), s.text("L", 0, 50, 60)], 240, {}
    return build


# ---------------------------------------------------------------------------------------------------------------------
# A subreport per table row and per list block.

def in_cell(xml, cell_name, sub_xml):
    """`xml` with the textbox of the cell `cell_name` replaced by `sub_xml`."""
    start = xml.index(f'<Textbox Name="{cell_name}">')
    end = xml.index("</Textbox>", start) + len("</Textbox>")
    return xml[:start] + sub_xml.rstrip("\n") + xml[end:]


def rows_inner(border=None):
    """The table of `Lines` filtered on Key (one detail row of 20, columns 60 and 80), hidden when it has no rows, on a
    body 150 x 20 with a fill."""
    def items(s):
        return [lines_table(s, "T", 0, 0, hidden="=(CountRows() = 0)", border=border)]
    return Inner(items, 20, 150, data_sets={"Lines": (LINE_FIELDS, KEY_FILTER)}, parameters=KEY_PARAMETER,
                 header=None, footer=None)


def table_rows(row_height=30, top=10, keep=False, columns=(60, 160), border=None, report_name="Lines",
               inner=None):
    """A table at `top` over `Rows`: a header row (20), a detail row (`row_height`) whose second cell holds the
    subreport with Key = the row's Name, a footer row (20); cell borders; U under the table."""
    def build(c):
        s = c.scene
        b = SOLID_BLACK
        extra = len(columns) - 2
        xml = tablix(s, "T", 0, top, columns,
                     [(20, [Cell("H1", border=b), Cell("H2", border=b)] + [Cell(f"H{3 + n}", border=b)
                                                                          for n in range(extra)]),
                      (row_height, [Cell("=Fields!Name.Value", border=b), Cell("sub", border=b)]
                       + [Cell(f"d{3 + n}", border=b) for n in range(extra)]),
                      (20, [Cell("F1", border=b), Cell("F2", border=b)] + [Cell(f"F{3 + n}", border=b)
                                                                          for n in range(extra)])],
                     [layout.member(), layout.detail_member("T"), layout.member()])
        given = (rows_inner() if inner is None else inner) if report_name == "Lines" or inner else None
        sub = subreport(c, "S", report_name, None, None, None, None, given, keep=keep, border=border,
                        parameters=[("Key", "=Fields!Name.Value")], record=False)
        s.design.items.append(dict(name="S", kind="subreport", report=report_name, cell=("T", 1, 1), keep=keep,
                                   border=border, parent="T", colour=None,
                                   parameters=[("Key", "=Fields!Name.Value")]))
        return [in_cell(xml, "Tr1c1", sub), s.text("U", 0, top + row_height + 50)], top + row_height + 80, {
            "data": {"Rows": (ROW_FIELDS, None)}}
    return build


def list_blocks(consume=True):
    """A list over `Rows` (one column 300 wide, blocks of 60): the block's rectangle holds N (the Name) at 5, 5, the
    subreport at 120, 5 (150 x 20, Key = the Name) and M at 120, 30 under it; U under the list."""
    def build(c):
        s = c.scene

        def block(scene):
            scene.design.parents.append("Lr0c0")
            xml = (scene.text("N", 5, 5, 100, 20, value="=Fields!Name.Value", background="#F0F0F0")
                   + subreport(c, "S", "Lines", 120, 5, 150, 20, rows_inner(), parameters=[("Key", "=Fields!Name.Value")])
                   + scene.text("M", 120, 30, 100, 20, value="m", background="#D0D0D0"))
            scene.design.parents.pop()
            return xml
        xml = tablix(s, "L", 0, 10, (300,), [(60, [Cell(None, rectangle=block)])], [layout.detail_member("L")])
        return [xml, s.text("U", 0, 80)], 110, {"data": {"Rows": (ROW_FIELDS, None)}, "consume": consume}
    return build


# ---------------------------------------------------------------------------------------------------------------------
# Nesting.

def nested(c):
    """S (Outer, Key r2) at 0, 30; Outer prints `outer ` & its Key in K, holds S (Inner, Key = Outer's Key) at 20, 25
    and U at 0, 50 under it; Inner is `value_inner`. B under S in the parent."""
    def outer_items(s):
        return [s.text("K", 0, 0, 140, 20, value='="outer " & Parameters!Key.Value'),
                subreport(c, "S", "Values", 20, 25, 150, 20, value_inner(), parameters=[("Key", "=Parameters!Key.Value")]),
                s.text("U", 0, 50, 140, 20)]
    outer = Inner(outer_items, 80, 200, parameters=KEY_PARAMETER, header=None, footer=None)
    return [c.scene.text("A", 0, 0), subreport(c, "S", "Outer", 0, 30, 200, 80, outer, parameters=[("Key", "r3")]),
            c.scene.text("B", 0, 120)], 160, {}


# ---------------------------------------------------------------------------------------------------------------------
# Pages (the small page: 300 x 200, margins 20, body 240 wide; H = 160, or 105 under a header of 30 and a footer of 25).

def master(c):
    """The master shape: a header (30) and a footer (25) with fills; the body holds only S (240 x 40) at 0, 0, whose
    definition has its own page (A4, margins 50), page header and footer, and a table over `Lines` with Key m: 14 rows
    of 20 with cell borders."""
    def items(s):
        return [lines_table(s, "T", 0, 0, border=SOLID_BLACK)]
    inner = Inner(items, 20, 240, page=A4, margin=50, data_sets={"Lines": (LINE_FIELDS, KEY_FILTER)},
                  parameters=KEY_PARAMETER, header=20, footer=20)
    return [subreport(c, "S", "Content", 0, 0, 240, 40, inner, parameters=[("Key", "m")])], 40, {
        "page": SMALL, "body_width": 240, "header": 30, "footer": 25}


def tall_inner(height, step=40):
    """A body 200 wide and `height` high with a fill and a border, holding a textbox every `step` from 5."""
    def items(s):
        return [s.text(f"I{n + 1}", 10, 5 + n * step, 100, 20) for n in range(int((height - 5) // step) + 0)
                if 5 + n * step + 20 <= height]
    return Inner(items, height, 200, header=None, footer=None, border=SOLID_BLACK)


def page_cross(top, height, keep=False, item=40):
    """A at 0; S (200 x `item`) at `top` holding a body `height` high; U 10 under S's designed bottom, V beside S."""
    def build(c):
        return [c.scene.text("A", 0, 0, 60),
                subreport(c, "S", "Inner", 0, top, 200, item, tall_inner(height), keep=keep),
                c.scene.text("U", 0, top + item + 10, 60), c.scene.text("V", 210, top + 10, 30)], top + item + 50, {
            "page": SMALL, "body_width": 240}
    return build


def page_rows(keep=False):
    """`table_rows` on the small page: rows of 60 (three lines each) from 30; the third row crosses the page end."""
    def build(c):
        items, height, options = table_rows(row_height=20, top=10, keep=keep, columns=(60, 160))(c)
        return items, height, dict(options, page=SMALL, body_width=240)
    return build


def page_wide(c):
    """S (200 x 40) at 20, 0 holding a body 400 wide: wider than the parent's body (240) and printable width (260)."""
    return [subreport(c, "S", "Inner", 20, 0, 200, 40, plain_inner(40, width=400, wide=True, header=None, footer=None)),
            c.scene.text("U", 0, 50, 60)], 80, {"page": SMALL, "body_width": 240}


# ---------------------------------------------------------------------------------------------------------------------
# Second set: whose ConsumeContainerWhitespace, KeepTogether limits, no rows, drawing order, messages, widening,
# language, borders.

def consume_inner(consume, hidden=False):
    """A body 100 high with `ConsumeContainerWhitespace` `consume`: I1 at 5; I2 at 30 growing to three lines (to
    76.552), free space under it; with `hidden` instead I2 of one line and I3 at 70, the lowest item, hidden by an
    expression."""
    def items(s):
        if hidden:
            return [s.text("I1", 10, 5), s.text("I2", 10, 30), s.text("I3", 10, 70, hidden="=(1 = 1)")]
        return [s.text("I1", 10, 5), s.text("I2", 10, 30, lines=3)]
    return Inner(items, 100, 150, header=None, footer=None, consume=consume)


def consume_case(inner_consume, parent_consume, hidden=False):
    """S (200 x 100) at 0, 30 holding `consume_inner`; B under it; the parent's own setting `parent_consume`."""
    def build(c):
        return [c.scene.text("A", 0, 0),
                subreport(c, "S", "Inner", 0, 30, 200, 100, consume_inner(inner_consume, hidden)),
                c.scene.text("B", 0, 140)], 200, {"consume": parent_consume}
    return build


def two_sets_inner(kind):
    """`two`: tables over Lines (at 0) and Extra (at 25), each hidden when it has no rows; `static`: a textbox X at 0
    and the table over Lines at 25; `unused`: Lines declared, only a textbox X. A body 150 x 50."""
    def items(s):
        if kind == "two":
            return [lines_table(s, "T", 0, 0, hidden="=(CountRows() = 0)"),
                    lines_table(s, "E", 0, 25, hidden="=(CountRows() = 0)", data_set="Extra")]
        if kind == "static":
            return [s.text("X", 0, 0, 140, 20, value="static"), lines_table(s, "T", 0, 25, hidden="=(CountRows() = 0)")]
        return [s.text("X", 0, 0, 140, 20, value="static")]
    sets = {"Lines": (LINE_FIELDS, KEY_FILTER)}
    if kind == "two":
        sets["Extra"] = (LINE_FIELDS, KEY_FILTER)
    return Inner(items, 50, 150, data_sets=sets, parameters=KEY_PARAMETER, header=None, footer=None)


def no_data(kind):
    """S (200 x 50) at 0, 30 holding `two_sets_inner(kind)` with Key r1; B under it."""
    def build(c):
        return [c.scene.text("A", 0, 0), subreport(c, "S", "Inner", 0, 30, 200, 50, two_sets_inner(kind),
                                                   parameters=[("Key", "r1")]),
                c.scene.text("B", 0, 90)], 140, {}
    return build


def body_order(c):
    """S1 (Sub1, 200 x 100 at 100, 40) whose body holds I1 at 0, 40 (on the page at 80); X1 left of it at 0, 60,
    between the subreport's top and I1's; the same with ZIndex 1 on X2 against Sub2 without."""
    def items(s):
        return [s.text("I1", 0, 40)]
    inner = Inner(items, 100, 150, header=None, footer=None)
    return [subreport(c, "Sub1", "Inner", 100, 40, 200, 100, inner), c.scene.text("X1", 0, 60, 80),
            subreport(c, "Sub2", "Inner", 100, 160, 200, 100), c.scene.text("X2", 0, 180, 80, zindex=1)], 280, {}


def msg_sizes(c):
    """Two subreports without a definition: Sub1 120 x 20 (smaller than its message), Sub2 300 x 100 (larger than the
    message and than any body); B under both."""
    return [subreport(c, "Sub1", "Nowhere", 0, 30, 120, 20), subreport(c, "Sub2", "Elsewhere", 150, 30, 300, 100),
            c.scene.text("B", 0, 140)], 180, {}


def wide_inner(width):
    return plain_inner(40, width=width, wide=True, header=None, footer=None)


def wide_in_rect(c):
    """R (200 x 60 at 0, 30) holds S (100 x 40 at 10, 10) whose body is 250 wide, and Y right of S inside R; X right of
    R; B under R."""
    s = c.scene

    def children(at):
        return (subreport(c, "S", "Inner", 10, 10, 100, 40, wide_inner(250), offset=at)
                + s.text("Y", 120, 10, 60, 20, offset=at))
    return [s.rectangle("R", 0, 30, 200, 60, children), s.text("X", 220, 40, 60), s.text("B", 0, 100)], 140, {}


def wide_in_list(c):
    """A list (one column 200) whose block holds S (100 x 20 at 10, 5) with a body 250 wide; X right of the list."""
    s = c.scene

    def block(scene):
        scene.design.parents.append("Lr0c0")
        xml = subreport(c, "S", "Inner", 10, 5, 100, 20, wide_inner(250))
        scene.design.parents.pop()
        return xml
    xml = tablix(s, "L", 0, 10, (200,), [(50, [Cell(None, rectangle=block)])], [layout.detail_member("L")])
    return [xml, s.text("X", 220, 10, 60), s.text("B", 0, 140)], 180, {"data": {"Rows": (ROW_FIELDS, None)}}


def wide_cell_inner():
    def items(s):
        return [lines_table(s, "T", 0, 0, hidden="=(CountRows() = 0)", columns=(100, 100))]
    return Inner(items, 20, 200, data_sets={"Lines": (LINE_FIELDS, KEY_FILTER)}, parameters=KEY_PARAMETER,
                 header=None, footer=None)


def wide_in_rect_consume_false(c):
    """`sub-wide-rect` with the main report's `ConsumeContainerWhitespace` false."""
    items, height, options = wide_in_rect(c)
    return items, height, dict(options, consume=False)


def wide_apart(consume):
    """R (200 x 110 at 0, 30) holds S (100 x 40 at 10, 10) whose body is 250 wide, Y right of S (120 to 180), Q under S
    and left of Y (10 to 115), and Z under Q, the rightmost child (10 to 195), right of nothing: S widens by 150, Y moves
    by 145 (260 less Q's 115) and the children's rightmost edge by 130 (195 to 325). X right of R; B under R."""
    def case(c):
        s = c.scene

        def children(at):
            return (subreport(c, "S", "Inner", 10, 10, 100, 40, wide_inner(250), offset=at)
                    + s.text("Y", 120, 10, 60, 20, offset=at) + s.text("Q", 10, 55, 105, 20, offset=at)
                    + s.text("Z", 10, 80, 185, 20, offset=at))
        items = [s.rectangle("R", 0, 30, 200, 110, children), s.text("X", 220, 40, 60), s.text("B", 0, 150)]
        return items, 190, ({} if consume else {"consume": False})
    return case


def mixed_cell_inner():
    """The table of `Lines` (columns 100 + 100) and W, right of it from 200 to 260, shown only for the key r2: the
    instances of one column are 200 wide, and 260 for r2."""
    def items(s):
        return [lines_table(s, "T", 0, 0, hidden="=(CountRows() = 0)", columns=(100, 100)),
                s.text("W", 200, 0, 60, 20, hidden='=Not (Parameters!Key.Value = "r2")')]
    return Inner(items, 20, 200, data_sets={"Lines": (LINE_FIELDS, KEY_FILTER)}, parameters=KEY_PARAMETER,
                 header=None, footer=None)


def side_table_width(c):
    """T1 (columns 100 + 100, Width 400) with C1 right of its Width; T2 (columns 150 + 150, Width 200) with C2 right
    of its columns: does a table push sideways by its columns against its Width?"""
    s = c.scene
    t1 = tablix(s, "T1", 0, 0, (100, 100), [(20, [Cell("a"), Cell("b")])], [layout.member()], width=400)
    t2 = tablix(s, "T2", 0, 100, (150, 150), [(20, [Cell("c"), Cell("d")])], [layout.member()], width=200)
    return [t1, s.text("C1", 420, 0, 50), t2, s.text("C2", 320, 100, 50)], 160, {
        "data": {"Rows": (ROW_FIELDS, None)}}


def own_page_small(c):
    """S (200 x 40) at 0, 0 on the small page (H 160) holding a body 150 x 140 whose own page (180 x 100, margins
    20: 140 x 60 printable) is smaller than the parent's: I1 to I4 every 30 from 5."""
    def items(s):
        return [s.text(f"I{n + 1}", 10, 5 + 30 * n, 100, 20) for n in range(4)]
    inner = Inner(items, 140, 150, page=(180, 100), margin=20, header=None, footer=None)
    return [subreport(c, "S", "Inner", 0, 0, 200, 40, inner), c.scene.text("U", 0, 150, 60)], 180, {
        "page": SMALL, "body_width": 240}


def n2_box(s, name, top):
    return s.text(name, 0, top, 140, 20, value="=12345 / 10").replace(
        "<FontFamily>Lato</FontFamily>", "<FontFamily>Lato</FontFamily><Format>n2</Format>")


def language_none(c):
    """The parent and its subreport both without Language, under the thread de-CH."""
    return [n2_box(c.scene, "P", 0), subreport(c, "Sub1", "NoLanguage", 0, 30, 150, 20, language_inner(None))], 60, {}


def language_nested(c):
    """The parent nl-NL; Sub1 (OuterEnglish, en-US) and Sub2 (OuterPlain, no Language) each print n2 and hold Inner
    (no Language), which prints n2 too; the thread de-CH."""
    def outer(language):
        def items(s):
            return [n2_box(s, "N", 0), subreport(c, "S", "Plain", 0, 25, 150, 20, language_inner(None))]
        return Inner(items, 45, 150, language=language, header=None, footer=None)
    return [n2_box(c.scene, "P", 0), subreport(c, "Sub1", "OuterEnglish", 0, 30, 150, 45, outer("en-US")),
            subreport(c, "Sub2", "OuterPlain", 0, 90, 150, 45, outer(None))], 150, {"language": "nl-NL"}


# ---------------------------------------------------------------------------------------------------------------------
# The cases.

LINES = lines({"r1": ["one"], "r2": ["two a", "two b"], "r3": ["three a", "three b", "three c"]})
LINE_DATA = {"Lines": {"fields": LINE_FIELDS, "rows": LINES}}
ROW_DATA = {"Rows": {"fields": ROW_FIELDS, "rows": layout.rows(3)}}

DEFINITIONS = {
    "sub-body-place": body_place(plain_inner(60)),
    "sub-body-high": body_place(plain_inner(120)),
    "sub-body-grow": body_place(plain_inner(60, grow=3)),
    "sub-body-wide": body_place(plain_inner(60, width=300, wide=True)),
    "sub-body-inner-border": body_place(plain_inner(60, border=("Solid", "Green"))),
    "sub-body-border": body_border,
    "sub-body-zindex": body_zindex,
    "sub-body-grid": body_grid,
    "sub-body-empty": body_rows("none"),
    "sub-body-rows": body_rows("r3"),
    "sub-param-values": param_values,
    "sub-param-default": param_case([], [("Key", "String", False, False, "r2")]),
    "sub-param-missing": param_case([], KEY_PARAMETER),
    "sub-param-undeclared": param_case([("Key", "r1"), ("Extra", "x")], KEY_PARAMETER),
    "sub-name-unknown": name_unknown,
    "sub-language": language_case,
    "sub-body-no-rows": body_rows("r3"),
    "sub-body-across": body_across(300),
    "sub-body-across-narrow": body_across(100),
    "sub-table-rows": table_rows(),
    "sub-table-rows-border": table_rows(border=SOLID_BLACK),
    "sub-list": list_blocks(),
    "sub-list-consume-false": list_blocks(False),
    "sub-nested": nested,
    "sub-page-master": master,
    "sub-page-cross": page_cross(130, 60),
    "sub-page-cross-keep": page_cross(130, 60, keep=True),
    "sub-page-tall": page_cross(20, 245),
    "sub-page-tall-keep": page_cross(20, 245, keep=True),
    "sub-page-rows": page_rows(),
    "sub-page-rows-keep": page_rows(keep=True),
    "sub-page-wide": page_wide,
    "sub-consume-inner-false": consume_case(False, True),
    "sub-consume-parent-false": consume_case(True, False),
    "sub-consume-hidden-false": consume_case(False, True, hidden=True),
    "sub-consume-hidden": consume_case(True, True, hidden=True),
    "sub-page-tall-cross": page_cross(130, 245),
    "sub-page-tall-cross-keep": page_cross(130, 245, keep=True),
    "sub-page-content-cross": page_cross(100, 80, item=20),
    "sub-page-content-cross-keep": page_cross(100, 80, keep=True, item=20),
    "sub-page-rows-keep-tall": page_rows(keep=True),
    "sub-nodata-one-empty": no_data("two"),
    "sub-nodata-both-empty": no_data("two"),
    "sub-nodata-first-empty": no_data("two"),
    "sub-nodata-static": no_data("static"),
    "sub-nodata-unused": no_data("unused"),
    "sub-body-order": body_order,
    "sub-msg-sizes": msg_sizes,
    "sub-msg-cell": table_rows(report_name="Missing"),
    "sub-wide-rect": wide_in_rect,
    "sub-wide-list": wide_in_list,
    "sub-wide-cell": table_rows(columns=(60, 160, 60), inner=wide_cell_inner()),
    "sub-side-table-width": side_table_width,
    "sub-wide-rect-consume-false": wide_in_rect_consume_false,
    "sub-wide-cell-mixed": table_rows(columns=(60, 160, 60), inner=mixed_cell_inner()),
    "sub-page-own-small": own_page_small,
    "sub-language-none": language_none,
    "sub-language-nested": language_nested,
    "sub-body-double-border": body_place(plain_inner(60, border=("Solid", "Green")), border=SOLID_BLACK),
    "sub-wide-rect-apart": wide_apart(True),
    "sub-wide-rect-apart-consume-false": wide_apart(False),
}

THREE = "\r\n".join(("a", "b", "c"))
# Lines per key for the table cases: r1 one row, r2 two, r3 none, r4 one row of three lines.
TABLE_LINES = lines({"r1": ["one"], "r2": ["two a", "two b"], "r4": [THREE]})
TABLE_DATA = {"Rows": {"fields": ROW_FIELDS, "rows": layout.rows(4)}}
PAGE_ROW_LINES = lines({f"r{n}": ["x", "y", "z"] for n in range(1, 6)})
# Subreport datasets per case (every subreport of the case gets these; absent: LINES when it declares a dataset).
SUB_DATA = {
    "sub-body-no-rows": {"Lines": {"fields": LINE_FIELDS, "rows": []}},
    "sub-table-rows": {"Lines": {"fields": LINE_FIELDS, "rows": TABLE_LINES}},
    "sub-table-rows-border": {"Lines": {"fields": LINE_FIELDS, "rows": TABLE_LINES}},
    "sub-list": {"Lines": {"fields": LINE_FIELDS, "rows": TABLE_LINES}},
    "sub-list-consume-false": {"Lines": {"fields": LINE_FIELDS, "rows": TABLE_LINES}},
    "sub-page-master": {"Lines": {"fields": LINE_FIELDS, "rows": lines({"m": [f"m{n}" for n in range(1, 15)]})}},
    "sub-page-rows": {"Lines": {"fields": LINE_FIELDS, "rows": PAGE_ROW_LINES}},
    "sub-page-rows-keep": {"Lines": {"fields": LINE_FIELDS, "rows": PAGE_ROW_LINES}},
}
PARENT_DATA = {"sub-param-values": ROW_DATA, "sub-table-rows": TABLE_DATA, "sub-table-rows-border": TABLE_DATA,
               "sub-list": TABLE_DATA,
               "sub-list-consume-false": TABLE_DATA,
               "sub-page-rows": {"Rows": {"fields": ROW_FIELDS, "rows": layout.rows(5)}},
               "sub-page-rows-keep": {"Rows": {"fields": ROW_FIELDS, "rows": layout.rows(5)}}}
EMPTY = {"fields": LINE_FIELDS, "rows": []}
R1 = {"fields": LINE_FIELDS, "rows": lines({"r1": ["one"]})}
SUB_DATA.update({
    "sub-page-rows-keep-tall": {"Lines": {"fields": LINE_FIELDS, "rows": lines(
        {"r1": ["x"], "r2": ["x"], "r3": [f"t{n}" for n in range(1, 11)], "r4": ["x"], "r5": ["x"]})}},
    "sub-nodata-one-empty": {"Lines": R1, "Extra": EMPTY},
    "sub-nodata-both-empty": {"Lines": EMPTY, "Extra": EMPTY},
    "sub-nodata-first-empty": {"Lines": EMPTY, "Extra": R1},
    "sub-nodata-static": {"Lines": EMPTY},
    "sub-nodata-unused": {"Lines": EMPTY},
    "sub-msg-cell": {},
    "sub-wide-cell": {"Lines": {"fields": LINE_FIELDS, "rows": TABLE_LINES}},
    "sub-wide-cell-mixed": {"Lines": {"fields": LINE_FIELDS, "rows": TABLE_LINES}},
})
PARENT_DATA.update({"sub-msg-cell": TABLE_DATA, "sub-wide-cell": TABLE_DATA, "sub-wide-cell-mixed": TABLE_DATA, "sub-wide-list": ROW_DATA,
                    "sub-side-table-width": {"Rows": {"fields": ROW_FIELDS, "rows": layout.rows(1)}},
                    "sub-page-rows-keep-tall": {"Rows": {"fields": ROW_FIELDS, "rows": layout.rows(5)}}})
PARAMETERS = {"sub-param-values": {"Title": "r3"}}
FAILS = {}
CULTURE = {"sub-language": "de-CH", "sub-language-none": "de-CH", "sub-language-nested": "de-CH"}

DESIGNS = {}


def build(name):
    case = Case()
    items, height, options = DEFINITIONS[name](case)
    rdlc = report(case, items, height, **options)
    return case, rdlc


def all_cases():
    for name in DEFINITIONS:
        case, rdlc = build(name)
        yield name, case, rdlc


for _name, _case, _rdlc in all_cases():
    DESIGNS[_name] = {"items": _case.scene.design.items, "subreports": _case.inner_designs}


def main():
    folder = sys.argv[1] if len(sys.argv) > 1 else os.path.join(HERE, "cases")
    os.makedirs(folder, exist_ok=True)
    for name, case, rdlc in all_cases():
        files = {name + ".rdlc": rdlc}
        subreports = {}
        for report_name, definition in case.definitions.items():
            file = f"{name}.{report_name}.rdlc"
            files[file] = definition
            data = SUB_DATA.get(name, LINE_DATA if "<DataSet " in definition else {})
            subreports[report_name] = {"report": file, "dataSets": data}
        for file, text in files.items():
            with open(os.path.join(folder, file), "w", encoding="utf-8", newline="\n") as handle:
                handle.write(text)
        json_case = {"report": name + ".rdlc", "culture": CULTURE.get(name, "en-US"),
                     "parameters": PARAMETERS.get(name, {}), "dataSets": PARENT_DATA.get(name, {}),
                     "subreports": subreports}
        if name in FAILS:
            json_case["fails"] = FAILS[name]
        with open(os.path.join(folder, name + ".json"), "w", encoding="utf-8", newline="\n") as handle:
            handle.write(json.dumps(json_case, indent=2, ensure_ascii=False) + "\n")


if __name__ == "__main__":
    main()
