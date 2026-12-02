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
    scene.design.add(f"{label}.{tag}", "section", colour, 0, 0, None, height)
    text = scene.text(f"{label}{tag}Text", 5, 2, 100, 12, value=tag, record=False)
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
                     page=inner.page, margin=inner.margin)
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
                              report=report_name, border=border, keep=keep, zindex=zindex)
    values = "".join(f'<Parameter Name="{key}"><Value>{xml_text(value)}</Value></Parameter>'
                     for key, value in parameters)
    return (f'<Subreport Name="{name}"><ReportName>{report_name}</ReportName>'
            + (f"<Parameters>{values}</Parameters>" if parameters else "")
            + ("<KeepTogether>true</KeepTogether>" if keep else "")
            + f"{position_xml(left, top, width, height)}{zindex_xml(zindex)}{style_xml(None, border)}</Subreport>\n")


def lines_table(scene, name, left, top, hidden=None, columns=(60, 80), border=None):
    """A table over `Lines` (header row, detail row Name | Text, rows 20 high)."""
    cell = (lambda value: Cell(value, border=border)) if border else Cell
    xml = tablix(scene, name, left, top, columns,
                 [(20, [cell("=Fields!Name.Value"), cell("=Fields!Text.Value")])],
                 [layout.detail_member(name)], hidden=hidden)
    return xml.replace("<DataSetName>Rows</DataSetName>", "<DataSetName>Lines</DataSetName>")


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
    """Two subreports with a border: S1 holds content lower than the item (60 in 80), S2 higher (120 in 80); B1, B2
    under them."""
    return [subreport(c, "S1", "Low", 0, 40, 200, 80, plain_inner(60), border=SOLID_BLACK),
            subreport(c, "S2", "High", 240, 40, 200, 80, plain_inner(120), border=SOLID_BLACK),
            c.scene.text("B1", 0, 130), c.scene.text("B2", 240, 130)], 200, {}


def body_zindex(c):
    """Boxes overlapping a subreport's content: X1 above S1 (drawn first by its top), X2 below S1's top; S2 with
    ZIndex 2 under X3 with ZIndex 1."""
    return [subreport(c, "S1", "Inner", 40, 40, 200, 60, plain_inner(60)), c.scene.text("X1", 0, 30, 100, 40),
            c.scene.text("X2", 150, 70, 100, 40),
            subreport(c, "S2", "Inner", 40, 140, 200, 60, zindex=2), c.scene.text("X3", 0, 150, 100, 40, zindex=1)], \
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
    return [subreport(c, "S1", "Values", 0, 0, 150, 60, inner, parameters=[("Key", "r2")]),
            subreport(c, "S2", "Values", 160, 0, 150, 60, parameters=[("Key", "=Parameters!Title.Value")]),
            subreport(c, "S3", "Values", 320, 0, 150, 60,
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
        return [s.text("N", 0, 0, 140, 20, value="=1234.5").replace(
            "<FontFamily>Lato</FontFamily>", "<FontFamily>Lato</FontFamily><Format>n2</Format>")]
    return Inner(items, 20, 150, language=language, header=None, footer=None)


def language_case(c):
    """The parent with Language nl-NL prints 1234.5 with n2; S1's definition has no Language, S2's en-US, S3's
    de-CH."""
    own = c.scene.text("P", 0, 0, 140, 20, value="=1234.5").replace(
        "<FontFamily>Lato</FontFamily>", "<FontFamily>Lato</FontFamily><Format>n2</Format>")
    return [own, subreport(c, "S1", "NoLanguage", 0, 30, 150, 20, language_inner(None)),
            subreport(c, "S2", "English", 0, 60, 150, 20, language_inner("en-US")),
            subreport(c, "S3", "Swiss", 0, 90, 150, 20, language_inner("de-CH"))], 120, {"language": "nl-NL"}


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
}

# Subreport datasets per case (every subreport of the case gets these; none: no datasets).
SUB_DATA = {}
PARENT_DATA = {"sub-param-values": ROW_DATA}
PARAMETERS = {"sub-param-values": {"Title": "r3"}}
FAILS = {}
CULTURE = {}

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
