"""Writes the wide body cases of cases/ (`page-body-wide-*`, `page-body-sub-*`): a body whose `Width` is written
wider than the printable width while its content ends narrower (or wider) than that `Width`: a subreport item whose
own body is narrower or wider than the item, a textbox hidden by an expression, and content that does not change
width (a textbox, a rectangle, a table, a line). The question they answer: which width decides whether the body
prints a page across.

Usage: python make-wide-body-cases.py [cases folder]

Every case prints on a page of 21 x 10 cm with margins of 1 cm, so the printable width is 19 cm; the main report's
body is 21 cm wide (unless a case says otherwise) and 4 cm high, with a fill. Each case comes with
`ConsumeContainerWhitespace` true, and most with a `-consume-false` copy. The subreport's own body (`Inner`) is 2 cm
high with a fill and two boxes: Start at its left edge and End, right aligned, ending at its right edge (in the
`-inner-` cases End ends at 14 cm, well inside the body, so that only the body's `Width` passes the printable width;
in the `-end-` cases the body is 19 cm and End passes it). Names and texts are neutral. `DESIGNS` keeps, per case,
what verify.py needs: the body's written `Width`, the setting, and the items as written (kind, left, width, the
subreport's body width and its boxes, children).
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
HEADER = layout.HEADER
ROW_FIELDS = layout.ROW_FIELDS
LINE_FIELDS = {"Key": "String", "Name": "String", "Text": "String"}

PAGE = ("21cm", "10cm")
MARGIN = "1cm"
BODY_FILL, INNER_FILL, BOX_FILL, RECT_FILL = "#E0E0A0", "#A0C0E0", "#A0E060", "#E0B0B0"
BORDER = "<Border><Color>Black</Color><Style>Solid</Style></Border>"

DESIGNS = {}


def cm(value):
    return f"{value}cm"


def box(name, left, top, width, align=None, hidden=False):
    """A growing textbox 0.8 cm high (Lato 10 pt, padding 2 pt) whose value is its name."""
    paragraph_style = f"<Style><TextAlign>{align}</TextAlign></Style>" if align else "<Style />"
    visibility = '<Visibility><Hidden>=("a" = "a")</Hidden></Visibility>' if hidden else ""
    return (f'<Textbox Name="{name}"><CanGrow>true</CanGrow><Paragraphs><Paragraph><TextRuns><TextRun>'
            f"<Value>{name}</Value><Style><FontFamily>Lato</FontFamily></Style></TextRun></TextRuns>{paragraph_style}"
            f"</Paragraph></Paragraphs><Top>{cm(top)}</Top><Left>{cm(left)}</Left><Height>0.8cm</Height>"
            f"<Width>{cm(width)}</Width>{visibility}<Style><BackgroundColor>{BOX_FILL}</BackgroundColor>"
            "<PaddingLeft>2pt</PaddingLeft><PaddingRight>2pt</PaddingRight><PaddingTop>2pt</PaddingTop>"
            "<PaddingBottom>2pt</PaddingBottom></Style></Textbox>\n")


def subreport(name, left, top, width, border=False):
    style = f"<Style>{BORDER}</Style>" if border else "<Style />"
    return (f'<Subreport Name="{name}"><ReportName>Inner</ReportName><Top>{cm(top)}</Top><Left>{cm(left)}</Left>'
            f"<Height>2cm</Height><Width>{cm(width)}</Width>{style}</Subreport>\n")


def rectangle(name, left, top, width, height, children):
    return (f'<Rectangle Name="{name}"><ReportItems>\n{"".join(children)}</ReportItems><Top>{cm(top)}</Top>'
            f"<Left>{cm(left)}</Left><Height>{cm(height)}</Height><Width>{cm(width)}</Width>"
            f"<Style><BackgroundColor>{RECT_FILL}</BackgroundColor></Style></Rectangle>\n")


def line(name, left, top, width):
    return (f'<Line Name="{name}"><Top>{cm(top)}</Top><Left>{cm(left)}</Left><Height>0cm</Height>'
            f"<Width>{cm(width)}</Width><Style>{BORDER}</Style></Line>\n")


def cell(name):
    return (f'<TablixCell><CellContents><Textbox Name="{name}"><CanGrow>true</CanGrow><Paragraphs><Paragraph>'
            f"<TextRuns><TextRun><Value>{name}</Value><Style><FontFamily>Lato</FontFamily></Style></TextRun>"
            "</TextRuns><Style /></Paragraph></Paragraphs><Style><BackgroundColor>#A0E0E0</BackgroundColor>"
            "<PaddingLeft>2pt</PaddingLeft><PaddingRight>2pt</PaddingRight><PaddingTop>2pt</PaddingTop>"
            "<PaddingBottom>2pt</PaddingBottom></Style></Textbox></CellContents></TablixCell>")


def table(name, left, top, columns):
    """A table over `Rows` of one static row, 0.8 cm high, one cell per column."""
    return (f'<Tablix Name="{name}"><TablixBody><TablixColumns>'
            + "".join(f"<TablixColumn><Width>{cm(width)}</Width></TablixColumn>" for width in columns)
            + "</TablixColumns><TablixRows><TablixRow><Height>0.8cm</Height><TablixCells>"
            + "".join(cell(f"{name}{index + 1}") for index in range(len(columns)))
            + "</TablixCells></TablixRow></TablixRows></TablixBody><TablixColumnHierarchy><TablixMembers>"
            + "<TablixMember />" * len(columns)
            + "</TablixMembers></TablixColumnHierarchy><TablixRowHierarchy><TablixMembers><TablixMember />"
            + f"</TablixMembers></TablixRowHierarchy><DataSetName>Rows</DataSetName><Top>{cm(top)}</Top>"
            + f"<Left>{cm(left)}</Left><Height>0.8cm</Height><Width>{cm(sum(columns))}</Width><Style /></Tablix>\n")


def page_xml():
    return (f"  <Page>\n    <PageHeight>{PAGE[1]}</PageHeight>\n    <PageWidth>{PAGE[0]}</PageWidth>\n"
            + "".join(f"    <{side}Margin>{MARGIN}</{side}Margin>\n" for side in ("Left", "Right", "Top", "Bottom"))
            + "  </Page>\n")


def main_report(items, consume, width="21cm", border=False, data=False):
    style = f"<Style><BackgroundColor>{BODY_FILL}</BackgroundColor>{BORDER if border else ''}</Style>"
    return (HEADER + f"  <ConsumeContainerWhitespace>{'true' if consume else 'false'}</ConsumeContainerWhitespace>\n"
            + "  <Body>\n    <ReportItems>\n" + "".join(items) + "    </ReportItems>\n    <Height>4cm</Height>\n"
            + f"    {style}\n  </Body>\n  <Width>{width}</Width>\n" + page_xml()
            + (layout.data_xml(ROW_FIELDS) if data else "") + "</Report>\n")


def end_box(width):
    """End's left and width in cm as written: right aligned, 4 cm wide, ending at the body's right edge."""
    return f"{float(width[:-2]) - 4:.5f}".rstrip("0").rstrip("."), "4"


def inner_report(width, end):
    """The subreport's definition: a body `width` wide and 2 cm high with Start and End (`end`: its left and width
    in cm); a dataset `Lines` that no item uses (given without rows, the subreport prints nothing)."""
    items = box("Start", 0, 0.5, 4) + box("End", end[0], 0.5, end[1], align="Right")
    data = layout.data_xml(LINE_FIELDS).replace('<DataSet Name="Rows">', '<DataSet Name="Lines">')
    return (HEADER + "  <Body>\n    <ReportItems>\n" + items + "    </ReportItems>\n    <Height>2cm</Height>\n"
            + f"    <Style><BackgroundColor>{INNER_FILL}</BackgroundColor></Style>\n  </Body>\n"
            + f"  <Width>{width}</Width>\n" + page_xml() + data + "</Report>\n")


# Each case: (main items, design items, subreport body width or None, options). A design item is a dict: kind (box,
# hidden, rect, table, line, sub), left and width as written in cm, `inner` (the subreport's body width), `children`.

def item(kind, left, width, **more):
    if "inner" in more:
        more.setdefault("end", end_box(more["inner"]))
        more["inner_items"] = [("0cm", "4cm"), (cm(more["end"][0]), cm(more["end"][1]))]
    return dict(kind=kind, left=cm(left), width=cm(width), **more)


def case_sub_narrows():
    return ([subreport("Sub", 0, 0.5, 21, border=True)], [item("sub", 0, 21, inner="19cm")], "19cm",
            dict(border=True))


def case_wide_text():
    return [box("Text", 0, 0.5, 6)], [item("box", 0, 6)], None, {}


def case_wide_rect():
    return ([rectangle("R", 0, 0.5, 21, 2, [box("Text", 0.5, 0.5, 6)])],
            [item("rect", 0, 21, children=[item("box", 0.5, 6)])], None, {})


def case_wide_table():
    return [table("T", 0, 0.5, (6, 6))], [item("table", 0, 12)], None, dict(data=True)


def case_wide_line():
    return [line("L", 0, 1, 5)], [item("line", 0, 5)], None, {}


def case_wide_hidden():
    return ([box("Text", 0, 0.5, 6), box("Hidden", 7, 0.5, 14, hidden=True)],
            [item("box", 0, 6), item("hidden", 7, 14)], None, {})


def case_sub_under(end):
    return ([subreport("Sub", 0, 0.5, 21), box("Under", end - 6, 2.8, 6)],
            [item("sub", 0, 21, inner="19cm"), item("box", end - 6, 6)], "19cm", {})


def case_sub_item_narrow():
    return [subreport("Sub", 0, 0.5, 10)], [item("sub", 0, 10, inner="19cm")], "19cm", {}


def case_sub_item_small(width=1):
    return [subreport("Sub", 0, 0.5, width)], [item("sub", 0, width, inner="19cm")], "19cm", {}


def case_sub_body(width):
    return [subreport("Sub", 0, 0.5, 21)], [item("sub", 0, 21, inner=width)], width, {}


def case_sub_inner(width):
    """The subreport's body a hair wider than the printable width while End ends at 14 cm."""
    return ([subreport("Sub", 0, 0.5, 21)], [item("sub", 0, 21, inner=width, end=("10", "4"))], width, {})


def case_sub_end(end_width):
    """The subreport's body 19 cm and End from 15 cm `end_width` wide: only End passes the printable width."""
    return ([subreport("Sub", 0, 0.5, 21)], [item("sub", 0, 21, inner="19cm", end=("15", end_width))], "19cm", {})


def list_(name, left, top, width, height, children):
    """A list over `Rows` (one row): one column `width` wide whose cell holds a rectangle with `children`."""
    return (f'<Tablix Name="{name}"><TablixBody><TablixColumns><TablixColumn><Width>{cm(width)}</Width>'
            f"</TablixColumn></TablixColumns><TablixRows><TablixRow><Height>{cm(height)}</Height><TablixCells>"
            f'<TablixCell><CellContents><Rectangle Name="{name}Cell"><ReportItems>\n{"".join(children)}'
            f"</ReportItems><Style><BackgroundColor>{RECT_FILL}</BackgroundColor></Style></Rectangle></CellContents>"
            "</TablixCell></TablixCells></TablixRow></TablixRows></TablixBody><TablixColumnHierarchy><TablixMembers>"
            "<TablixMember /></TablixMembers></TablixColumnHierarchy><TablixRowHierarchy><TablixMembers>"
            f'<TablixMember><Group Name="{name}Details" /></TablixMember></TablixMembers></TablixRowHierarchy>'
            f"<DataSetName>Rows</DataSetName><Top>{cm(top)}</Top><Left>{cm(left)}</Left><Height>{cm(height)}</Height>"
            f"<Width>{cm(width)}</Width><Style /></Tablix>\n")


def case_sub_in_list():
    return ([list_("L", 0, 0.5, 21, 3, [subreport("Sub", 0, 0.5, 21)])],
            [item("list", 0, 21, children=[item("sub", 0, 21, inner="19cm")])], "19cm", dict(data=True))


def case_sub_in_rect():
    return ([rectangle("R", 0, 0.5, 21, 3, [subreport("Sub", 0, 0.5, 21)])],
            [item("rect", 0, 21, children=[item("sub", 0, 21, inner="19cm")])], "19cm", {})


def case_sub_no_rows():
    return [subreport("Sub", 0, 0.5, 21)], [item("sub", 0, 21, inner="19cm", rows=False)], "19cm", {}


def case_sub_no_rows_box():
    return ([subreport("Sub", 0, 0.5, 21), box("Under", 0, 2.8, 6)],
            [item("sub", 0, 21, inner="19cm", rows=False), item("box", 0, 6)], "19cm", {})


# The subreport's body a hair wider than the printable width (the item 21 cm, written in centimetres, five decimals).
SUB_HAIR = ["19.00001", "19.00002", "19.00004", "19.00010", "19.00050", "19.00098", "19.00100", "19.00102",
            "19.000995"]
# The same with End well inside the body (`-inner-`): in centimetres between 19.000995 and 19.00100, and in millimetres
# where five decimals keep the excess as written (190.00997 mm is 0.00997 mm over).
SUB_INNER = ["19.00099cm", "19.000995cm", "19.0009951cm", "19.0009953cm", "19.0009955cm", "19.0009957cm",
             "19.0009959cm", "19.00100cm", "19.00101cm", "19.00102cm",
             "190.00995mm", "190.00997mm", "190.00999mm", "190.01000mm", "190.01001mm", "190.01002mm"]
# End's width in the `-end-` cases (from 15 cm, the body 19 cm): it ends at 19.00099, 19.0009955 and 19.00100 cm.
SUB_END = ["4.00099", "4.0009955", "4.00100"]

CASES = {
    "page-body-sub-narrows": (case_sub_narrows, True),
    "page-body-wide-text": (case_wide_text, False),
    "page-body-wide-rect": (case_wide_rect, True),
    "page-body-wide-table": (case_wide_table, True),
    "page-body-wide-line": (case_wide_line, True),
    "page-body-wide-hidden": (case_wide_hidden, True),
    "page-body-sub-under-inside": (lambda: case_sub_under(17), True),
    "page-body-sub-under-outside": (lambda: case_sub_under(20), True),
    "page-body-sub-item-narrow": (case_sub_item_narrow, True),
    "page-body-sub-body-19.5": (lambda: case_sub_body("19.5cm"), True),
    "page-body-sub-in-rect": (case_sub_in_rect, True),
    "page-body-sub-no-rows": (case_sub_no_rows, True),
    "page-body-sub-no-rows-box": (case_sub_no_rows_box, False),
    "page-body-sub-item-small": (case_sub_item_small, True),
    "page-body-sub-item-1.5": (lambda: case_sub_item_small(1.5), True),
    "page-body-sub-in-list": (case_sub_in_list, False),
    **{f"page-body-sub-hair-{width}": ((lambda width=width: case_sub_body(width + "cm")), False) for width in SUB_HAIR},
    **{f"page-body-sub-inner-{width}": ((lambda width=width: case_sub_inner(width)), False) for width in SUB_INNER},
    **{f"page-body-sub-end-{width}": ((lambda width=width: case_sub_end(width)), False) for width in SUB_END},
}  # name -> (build, whether a `-consume-false` copy is written too)


def _subs(items):
    for entry in items:
        if entry["kind"] == "sub":
            yield entry
        yield from _subs(entry.get("children", []))


def case_json(name, data_sets, subreports=None):
    case = {"report": name + ".rdlc", "culture": "en-US", "parameters": {}, "dataSets": data_sets}
    if subreports is not None:
        case["subreports"] = subreports
    return json.dumps(case, indent=2, ensure_ascii=False) + "\n"


def build_all():
    """Every file of the wide body cases as (file name, text); fills `DESIGNS`."""
    files = []
    for base, (build, with_false) in CASES.items():
        for consume in (True, False) if with_false else (True,):
            name = base if consume else base + "-consume-false"
            items, design, inner, options = build()
            files.append((name + ".rdlc", main_report(items, consume, **options)))
            data = {"Rows": {"fields": ROW_FIELDS, "rows": layout.rows(1)}} if options.get("data") else {}
            subreports = None
            if inner is not None:
                rows = [] if any(entry.get("rows") is False for entry in design) else [
                    {"Key": "r1", "Name": "one", "Text": "one"}]
                end = next(entry for entry in _subs(design))["end"]
                files.append((name + ".Inner.rdlc", inner_report(inner, end)))
                subreports = {"Inner": {"report": name + ".Inner.rdlc",
                                        "dataSets": {"Lines": {"fields": LINE_FIELDS, "rows": rows}}}}
            files.append((name + ".json", case_json(name, data, subreports)))
            DESIGNS[name] = dict(width="21cm", consume=consume, items=design, page=PAGE, margin=MARGIN)
    return files


FILES = build_all()


def main():
    folder = sys.argv[1] if len(sys.argv) > 1 else os.path.join(HERE, "cases")
    os.makedirs(folder, exist_ok=True)
    for file, text in FILES:
        with open(os.path.join(folder, file), "w", encoding="utf-8", newline="\n") as handle:
            handle.write(text)


if __name__ == "__main__":
    main()
