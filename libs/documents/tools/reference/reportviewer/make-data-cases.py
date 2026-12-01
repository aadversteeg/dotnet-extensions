"""Writes the data and expression cases of cases/ (data-*): one .rdlc (schema 2008/01) per definition and one .json per
case; several cases may print one definition under different thread cultures.

Usage: python make-data-cases.py [cases folder]

Every case is a column of rows: a constant label textbox that says what is measured, then the textbox that prints it,
in the order of the definition (top to bottom, left to right), every box wide enough that nothing wraps. The values
are Lato 8 pt. The expressions use only field and parameter references, First, Sum, CountRows, CStr, the operators
& + - * / = and Not, brackets, string and whole-number constants, vbNewLine and vbCrLf.
"""

import importlib.util
import json
import os
import re
import sys
from xml.sax.saxutils import escape, quoteattr

HERE = os.path.dirname(os.path.abspath(__file__))
_spec = importlib.util.spec_from_file_location("make_cases", os.path.join(HERE, "make-cases.py"))
_text_cases = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(_text_cases)
pt, HEADER, MARGIN = _text_cases.pt, _text_cases.HEADER, _text_cases.MARGIN

SIZE = 8
ROW = 16
LABEL_WIDTH = 230
VALUE_LEFT = 240
VALUE_WIDTH = 330
WIDTH = VALUE_LEFT + VALUE_WIDTH
CULTURES = ("en-US", "nl-NL", "de-CH")


def xml_text(text):
    return escape(text, {chr(13): "&#13;", chr(10): "&#10;", chr(9): "&#9;"})


def style_xml(style):
    return "".join(f"<{key}>{xml_text(str(value))}</{key}>" for key, value in (style or {}).items())


def textbox(name, left, top, width, value, run_style=None, box_style=None, height=ROW, hidden=None, align=None):
    """One textbox of one text run in Lato 8 pt. `run_style` and `box_style` add elements to the style of the text run
    and of the textbox (Format, Language, ...); `hidden` is the Hidden expression of the box."""
    run = {"FontFamily": "Lato", "FontSize": f"{SIZE}pt"}
    run.update(run_style or {})
    box = {f"Padding{side}": "2pt" for side in ("Left", "Right", "Top", "Bottom")}
    box.update(box_style or {})
    paragraph = f"<Style><TextAlign>{align}</TextAlign></Style>" if align else "<Style />"
    visibility = f"\n        <Visibility><Hidden>{xml_text(hidden)}</Hidden></Visibility>" if hidden is not None else ""
    position = (f"\n        <Top>{pt(top)}</Top>\n        <Left>{pt(left)}</Left>\n        <Height>{pt(height)}</Height>"
                f"\n        <Width>{pt(width)}</Width>") if top is not None else ""
    return (f"""      <Textbox Name="{name}">
        <CanGrow>true</CanGrow>
        <KeepTogether>true</KeepTogether>
        <Paragraphs><Paragraph><TextRuns><TextRun><Value>{xml_text(value)}</Value><Style>{style_xml(run)}</Style></TextRun></TextRuns>{paragraph}</Paragraph></Paragraphs>{position}{visibility}
        <Style>{style_xml(box)}</Style>
      </Textbox>
""")


class Row:
    """A measured value: its label, its Value, and the style of its text run and of its box."""

    def __init__(self, label, value, run_style=None, box_style=None, hidden=None):
        self.label, self.value, self.run_style, self.box_style, self.hidden = label, value, run_style, box_style, hidden


def column(rows, top=0, prefix="R"):
    """The label and value boxes of `rows`, one row per ROW points from `top`; returns (items, bottom)."""
    items = []
    for index, row in enumerate(rows):
        y = top + index * ROW
        items.append(textbox(f"{prefix}{index}Label", 0, y, LABEL_WIDTH, row.label))
        items.append(textbox(f"{prefix}{index}Value", VALUE_LEFT, y, VALUE_WIDTH, row.value, row.run_style,
                             row.box_style, hidden=row.hidden))
    return items, top + len(rows) * ROW


def data_sources():
    return ("  <DataSources>\n    <DataSource Name=\"Local\">\n      <ConnectionProperties>\n"
            "        <DataProvider>System.Data.DataSet</DataProvider>\n"
            "        <ConnectString>/* Local Connection */</ConnectString>\n      </ConnectionProperties>\n"
            "      <rd:DataSourceID>00000000-0000-0000-0000-000000000001</rd:DataSourceID>\n    </DataSource>\n"
            "  </DataSources>\n")


def filters_xml(filters, indent):
    if not filters:
        return ""
    body = "".join(f"{indent}  <Filter><FilterExpression>{xml_text(expression)}</FilterExpression><Operator>Equal</Operator>"
                   f"<FilterValues><FilterValue>{xml_text(value)}</FilterValue></FilterValues></Filter>\n"
                   for expression, value in filters)
    return f"{indent}<Filters>\n{body}{indent}</Filters>\n"


def data_sets_xml(data_sets):
    """`data_sets`: name -> (fields as name -> type name, filters as [(expression, value)])."""
    if not data_sets:
        return ""
    text = data_sources() + "  <DataSets>\n"
    for name, (fields, filters) in data_sets.items():
        text += (f"    <DataSet Name=\"{name}\">\n      <Query>\n        <DataSourceName>Local</DataSourceName>\n"
                 "        <CommandText>/* Local Query */</CommandText>\n      </Query>\n      <Fields>\n")
        text += "".join(f"        <Field Name=\"{field}\"><DataField>{field}</DataField>"
                        f"<rd:TypeName>System.{kind}</rd:TypeName></Field>\n" for field, kind in fields.items())
        text += "      </Fields>\n" + filters_xml(filters, "      ") + "    </DataSet>\n"
    return text + "  </DataSets>\n"


# A default value written as a null (`<Value xsi:nil="true" />`).
NIL = object()


def parameters_xml(parameters):
    """`parameters`: [(name, data type, nullable, allow blank, default or None or NIL)]."""
    if not parameters:
        return ""
    text = "  <ReportParameters>\n"
    for name, kind, nullable, allow_blank, default in parameters:
        text += f"    <ReportParameter Name=\"{name}\">\n      <DataType>{kind}</DataType>\n"
        if nullable:
            text += "      <Nullable>true</Nullable>\n"
        if default is NIL:
            text += ("      <DefaultValue><Values><Value xsi:nil=\"true\" "
                     "xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\" /></Values></DefaultValue>\n")
        elif default is not None:
            text += f"      <DefaultValue><Values><Value>{xml_text(default)}</Value></Values></DefaultValue>\n"
        if allow_blank:
            text += "      <AllowBlank>true</AllowBlank>\n"
        text += f"      <Prompt>{name}</Prompt>\n    </ReportParameter>\n"
    return text + "  </ReportParameters>\n"


def report(items, height, data_sets=None, parameters=None, language=None, page_height=None):
    if page_height is None:
        page_height = height + 2 * MARGIN + 200
    header = HEADER + (f"  <Language>{language}</Language>\n" if language else "")
    return (header + "  <Body>\n    <ReportItems>\n" + "".join(items) + "    </ReportItems>\n"
            + f"    <Height>{pt(height)}</Height>\n  </Body>\n  <Width>{pt(WIDTH)}</Width>\n"
            + f"  <Page>\n    <PageHeight>{pt(page_height)}</PageHeight>\n"
            + f"    <PageWidth>{pt(WIDTH + 2 * MARGIN)}</PageWidth>\n"
            + "".join(f"    <{side}Margin>{pt(MARGIN)}</{side}Margin>\n" for side in ("Left", "Right", "Top", "Bottom"))
            + "  </Page>\n" + parameters_xml(parameters) + data_sets_xml(data_sets) + "</Report>\n")


def write_definition(folder, name, rdlc):
    with open(os.path.join(folder, name + ".rdlc"), "w", encoding="utf-8", newline="\n") as file:
        file.write(rdlc)


def write_case(folder, name, definition, culture="en-US", parameters=None, data_sets=None, fails=None):
    case = {"report": definition + ".rdlc", "culture": culture, "parameters": parameters or {},
            "dataSets": data_sets or {}}
    if fails:
        case["fails"] = fails
    with open(os.path.join(folder, name + ".json"), "w", encoding="utf-8", newline="\n") as file:
        file.write(json.dumps(case, indent=2, ensure_ascii=False) + "\n")


def first(field, scope="Values"):
    return f'First(Fields!{field}.Value, "{scope}")'


# The one row of dataset Values that the format and operator cases print from.
VALUES = {
    "DecZero": ("Decimal", "0"), "DecNegative": ("Decimal", "-1234.5"), "DecValue": ("Decimal", "1234.5"),
    "DecLarge": ("Decimal", "1234567.891"), "Dec2345": ("Decimal", "2.345"), "Dec2355": ("Decimal", "2.355"),
    "Dec25": ("Decimal", "2.5"), "Dec0125": ("Decimal", "0.125"), "DecTrailing": ("Decimal", "1234.50"),
    "DecSeven": ("Decimal", "7"), "DecOne": ("Decimal", "1"), "DecNull": ("Decimal", None),
    "DecMinus2345": ("Decimal", "-2.345"), "DecMinus2355": ("Decimal", "-2.355"), "DecMinus25": ("Decimal", "-2.5"),
    "DecMinus0125": ("Decimal", "-0.125"),
    "DblZero": ("Double", 0.0), "DblNegative": ("Double", -1234.5), "DblValue": ("Double", 1234.5),
    "DblLarge": ("Double", 1234567.891), "Dbl2345": ("Double", 2.345), "Dbl2355": ("Double", 2.355),
    "Dbl25": ("Double", 2.5), "Dbl0125": ("Double", 0.125), "DblTenth": ("Double", 0.1), "DblFifth": ("Double", 0.2),
    "DblSum": ("Double", 0.30000000000000004), "DblHuge": ("Double", 1e20), "DblSeven": ("Double", 7.0),
    "DblNull": ("Double", None),
    "DblMinus2345": ("Double", -2.345), "DblMinus2355": ("Double", -2.355), "DblMinus25": ("Double", -2.5),
    "DblMinus0125": ("Double", -0.125), "DblSixteen": ("Double", 0.1234567890123456),
    "DblLongDigits": ("Double", 123456789.123456789), "DblTwoThirds": ("Double", 2 / 3),
    "IntZero": ("Int32", 0), "IntNegative": ("Int32", -1234), "IntValue": ("Int32", 1234), "IntSeven": ("Int32", 7),
    "IntTwo": ("Int32", 2), "IntTwelve": ("Int32", 12), "IntMax": ("Int32", 2147483647), "IntNull": ("Int32", None),
    "LongValue": ("Int64", 1234567890123), "LongNegative": ("Int64", -42), "LongZero": ("Int64", 0),
    "LongSeven": ("Int64", 7), "LongNull": ("Int64", None),
    "Text": ("String", "abc"), "TextUpper": ("String", "ABC"), "TextNumber": ("String", "12"),
    "TextDecimal": ("String", "1234.5"), "TextDate": ("String", "2026-03-15"), "TextEmpty": ("String", ""),
    "TextNull": ("String", None),
    "Yes": ("Boolean", True), "No": ("Boolean", False), "BoolNull": ("Boolean", None),
    "DateJan": ("DateTime", "2026-01-05T00:00:00"), "DateMar": ("DateTime", "2026-03-15T14:30:05"),
    "DateMay": ("DateTime", "2026-05-31T00:00:00"), "DateAug": ("DateTime", "2026-08-09T09:05:00"),
    "DateDec": ("DateTime", "2026-12-24T23:59:59"), "DateNull": ("DateTime", None),
}
VALUE_FIELDS = {name: kind for name, (kind, _) in VALUES.items()}
VALUE_DATA = {"Values": {"fields": VALUE_FIELDS, "rows": [{name: value for name, (_, value) in VALUES.items()}]}}
VALUE_SETS = {"Values": (VALUE_FIELDS, None)}

def shown(value):
    """A value as a label shows it: a null as `null`."""
    return "null" if value is None else value


NUMBER_FIELDS = ["DecZero", "DecNegative", "DecValue", "DecLarge", "Dec2345", "Dec2355", "Dec25", "Dec0125", "DecNull",
                 "DecMinus2345", "DecMinus2355", "DecMinus25", "DecMinus0125",
                 "DblZero", "DblNegative", "DblValue", "DblLarge", "Dbl2345", "Dbl2355", "Dbl25", "Dbl0125", "DblNull",
                 "DblMinus2345", "DblMinus2355", "DblMinus25", "DblMinus0125",
                 "IntZero", "IntNegative", "IntValue", "IntNull", "LongValue", "LongNegative", "LongNull",
                 "TextDecimal", "Text", "TextNull"]
DATE_FIELDS = ["DateJan", "DateMar", "DateMay", "DateAug", "DateDec", "DateNull", "TextDate"]


def numbers_rows():
    return [Row(f"{fmt} {field} {VALUES[field][0]} {shown(VALUES[field][1])}", f"={first(field)}", {"Format": fmt})
            for fmt in ("n2", "n3", "n4", "f2") for field in NUMBER_FIELDS]


def dates_rows():
    rows = [Row(f"{fmt} {field} {VALUES[field][0]} {shown(VALUES[field][1])}", f"={first(field)}", {"Format": fmt})
            for fmt in ("yyyy-MM-dd", "MMMM yyyy", "MM-dd-yyyy", "dd/MM/yyyy") for field in DATE_FIELDS]
    defaults = ["Text", "TextEmpty", "Yes", "No", "IntValue", "IntNegative", "LongValue", "DecTrailing", "DecValue",
                "DecLarge", "DecZero", "DblValue", "DblSum", "DblTenth", "DblHuge", "DblLarge", "DateJan", "DateMar",
                "DecNull", "DblNull", "IntNull", "TextNull", "DateNull", "BoolNull"]
    defaults += ["DblSixteen", "DblLongDigits", "DblTwoThirds"]
    rows += [Row(f"default {field} {VALUES[field][0]} {shown(VALUES[field][1])}", f"={first(field)}")
             for field in defaults]
    rows += [Row("default IntTwo / 3", f"={first('IntTwo')} / 3"), Row("default 2 / 3", "=2 / 3"),
             Row("CStr(DblSixteen)", f"=CStr({first('DblSixteen')})"),
             Row("CStr(DblLongDigits)", f"=CStr({first('DblLongDigits')})"),
             Row("DblSixteen & empty", f"={first('DblSixteen')} & \"\"")]
    rows.append(Row("default DblTenth + DblFifth", f"={first('DblTenth')} + {first('DblFifth')}"))
    rows += [Row(f"n2 DecLarge NumeralLanguage nl-NL Variant {variant}", f"={first('DecLarge')}",
                 {"Format": "n2", "NumeralLanguage": "nl-NL", "NumeralVariant": variant}) for variant in (1, 2)]
    rows.append(Row("default DecLarge NumeralLanguage nl-NL Variant 2", f"={first('DecLarge')}",
                    {"NumeralLanguage": "nl-NL", "NumeralVariant": 2}))
    cstr = [("DecValue", first("DecValue")), ("DecTrailing", first("DecTrailing")), ("DblValue", first("DblValue")),
            ("DblSum", first("DblSum")), ("IntValue", first("IntValue")), ("LongValue", first("LongValue")),
            ("DecValue * 3", f"{first('DecValue')} * 3"), ("DblValue * 3", f"{first('DblValue')} * 3"),
            ("DateMar", first("DateMar")), ("DateJan", first("DateJan")), ("Yes", first("Yes")),
            ("DecNull", first("DecNull"))]
    rows += [Row(f"CStr({label})", f"=CStr({expression})") for label, expression in cstr]
    rows += [Row(f"CStr({label}) & |", f"=CStr({expression}) & \"|\"") for label, expression in cstr[-1:]]
    return rows


def language_rows():
    """Per Language of the box and of the text run (absent, en-US, nl-NL): a number, two dates, defaults, CStr."""
    rows = []
    for box in (None, "en-US", "nl-NL"):
        for run in (None, "en-US", "nl-NL"):
            run_style = {"Language": run} if run else {}
            box_style = {"Language": box} if box else None
            where = f"box {box or 'none'} run {run or 'none'}"
            rows += [
                Row(f"{where} n2 DecLarge", f"={first('DecLarge')}", dict(run_style, Format="n2"), box_style),
                Row(f"{where} MMMM yyyy DateMar", f"={first('DateMar')}", dict(run_style, Format="MMMM yyyy"), box_style),
                Row(f"{where} dd/MM/yyyy DateMar", f"={first('DateMar')}", dict(run_style, Format="dd/MM/yyyy"), box_style),
                Row(f"{where} default DecLarge", f"={first('DecLarge')}", run_style, box_style),
                Row(f"{where} default DateMar", f"={first('DateMar')}", run_style, box_style),
                Row(f"{where} CStr(DecLarge)", f"=CStr({first('DecLarge')})", run_style, box_style),
                Row(f"{where} CStr(DateMar)", f"=CStr({first('DateMar')})", run_style, box_style),
                Row(f"{where} DecLarge & empty", f"={first('DecLarge')} & \"\"", run_style, box_style),
            ]
    return rows


def f(field):
    return first(field)


def operator_rows():
    rows = []
    joined = ["Text", "IntSeven", "DecValue", "DblValue", "DblSum", "DateMar", "Yes", "TextNull", "IntNull", "DecNull"]
    rows += [Row(f"[ & {name} & ]", f"=\"[\" & {f(name)} & \"]\"") for name in joined]
    rows += [Row(f"{name} & |", f"={f(name)} & \"|\"") for name in ("IntNull", "TextNull", "DateNull", "BoolNull")]
    rows += [Row(f"| & {name}", f"=\"|\" & {f(name)}") for name in ("IntNull", "TextNull")]
    rows += [Row("IntNull & DecNull & |", f"={f('IntNull')} & {f('DecNull')} & \"|\""),
             Row("IntSeven & DecValue", f"={f('IntSeven')} & {f('DecValue')}"),
             Row("Yes & No", f"={f('Yes')} & {f('No')}")]
    plus = [("Text + TextUpper", "Text", "TextUpper"), ("TextNumber + IntSeven", "TextNumber", "IntSeven"),
            ("IntSeven + TextNumber", "IntSeven", "TextNumber"), ("IntSeven + IntTwo", "IntSeven", "IntTwo"),
            ("IntNull + IntSeven", "IntNull", "IntSeven"), ("IntSeven + IntNull", "IntSeven", "IntNull"),
            ("TextNull + Text", "TextNull", "Text"), ("Text + TextNull", "Text", "TextNull"),
            ("DecNull + DecValue", "DecNull", "DecValue"), ("TextNumber + DecValue", "TextNumber", "DecValue"),
            ("TextDecimal + IntSeven", "TextDecimal", "IntSeven"), ("Text + IntSeven", "Text", "IntSeven"),
            ("IntSeven + Text", "IntSeven", "Text")]
    rows += [Row(label, f"={f(a)} + {f(b)}") for label, a, b in plus]
    rows.append(Row("Text + vbNewLine + TextUpper", f"={f('Text')} + vbNewLine + {f('TextUpper')}"))
    arithmetic = [("IntSeven - IntTwo", "-"), ("IntSeven * IntTwo", "*"), ("IntSeven / IntTwo", "/"),
                  ("LongValue * IntTwo", "*"), ("LongSeven / IntTwo", "/"), ("DecValue * IntSeven", "*"),
                  ("DecValue * DblValue", "*"), ("DecValue / IntTwo", "/"), ("DecSeven / IntTwo", "/"),
                  ("DblValue / IntTwo", "/"), ("DecValue - DblValue", "-"), ("IntTwo - DecValue", "-"),
                  ("DblTenth * IntSeven", "*"), ("IntMax * IntTwo", "*"), ("IntMax + IntSeven", "+"),
                  ("LongValue * LongValue", "*"), ("DecSeven / IntSeven", "/"), ("IntTwelve / IntTwo", "/"),
                  ("DecOne / IntSeven", "/"), ("IntSeven / DecSeven", "/"), ("DblSeven / IntTwelve", "/"),
                  ("IntSeven / IntTwelve", "/"), ("IntMax * IntMax", "*")]
    for label, op in arithmetic:
        a, b = label.split(f" {op} ")
        rows.append(Row(label, f"={f(a)} {op} {f(b)}"))
    zeros = [("IntSeven", "IntZero"), ("LongSeven", "LongZero"), ("DecSeven", "DecZero"), ("DblSeven", "DblZero"),
             ("IntSeven", "DecZero"), ("IntSeven", "DblZero"), ("DecSeven", "IntZero"), ("DblSeven", "IntZero"),
             ("DecSeven", "DblZero"), ("DblSeven", "DecZero"), ("IntNegative", "IntZero"), ("DblNegative", "DblZero"),
             ("IntZero", "IntZero"), ("LongZero", "LongZero"), ("DecZero", "DecZero"), ("DblZero", "DblZero"),
             ("IntZero", "DblZero"), ("DecZero", "IntZero"), ("IntSeven", "IntNull"), ("IntNull", "IntZero")]
    rows += [Row(f"{a} / {b}", f"={f(a)} / {f(b)}") for a, b in zeros]
    rows += [Row(f"{a} / {b} & |", f"=({f(a)} / {f(b)}) & \"|\"") for a, b in (("IntSeven", "IntZero"),
                                                                                  ("IntZero", "IntZero"))]
    equals = [("IntSeven", "DblSeven"), ("IntSeven", "DecSeven"), ("IntSeven", "LongSeven"), ("DecSeven", "DblSeven"),
              ("IntSeven", "IntTwo"), ("Text", "TextUpper"), ("Text", "Text"), ("IntNull", "DecNull"),
              ("TextNull", "TextNull"), ("IntNull", "IntZero"), ("TextNull", "TextEmpty"), ("IntNull", "TextEmpty"),
              ("TextNumber", "IntTwelve"), ("IntTwelve", "TextNumber"), ("TextDecimal", "DecValue"),
              ("Text", "IntSeven"), ("DateMar", "TextDate"), ("Yes", "IntSeven")]
    rows += [Row(f"{a} = {b}", f"={f(a)} = {f(b)}") for a, b in equals]
    rows += [Row(f"Not {name}", f"=Not {f(name)}") for name in ("Yes", "No", "BoolNull", "IntSeven", "IntZero", "Text")]
    precedence = [
        ("IntSeven + IntTwo * IntSeven", f"={f('IntSeven')} + {f('IntTwo')} * {f('IntSeven')}"),
        ("IntSeven & IntTwo + IntSeven", f"={f('IntSeven')} & {f('IntTwo')} + {f('IntSeven')}"),
        ("IntSeven = IntTwo & IntSeven", f"={f('IntSeven')} = {f('IntTwo')} & {f('IntSeven')}"),
        ("IntTwelve = IntTwelve & empty", f"={f('IntTwelve')} = {f('IntTwelve')} & \"\""),
        ("Not IntSeven = IntTwo", f"=Not {f('IntSeven')} = {f('IntTwo')}"),
        ("Not Yes = No", f"=Not {f('Yes')} = {f('No')}"),
        ("(IntSeven - IntTwo) / IntTwo * 3", f"=({f('IntSeven')} - {f('IntTwo')}) / {f('IntTwo')} * 3"),
        ("IntSeven - IntTwo - IntTwo", f"={f('IntSeven')} - {f('IntTwo')} - {f('IntTwo')}"),
        ("IntTwelve / IntTwo / IntTwo", f"={f('IntTwelve')} / {f('IntTwo')} / {f('IntTwo')}"),
        ("((IntSeven + (IntTwo * (IntSeven - IntTwo))))",
         f"=(({f('IntSeven')} + ({f('IntTwo')} * ({f('IntSeven')} - {f('IntTwo')}))))"),
        ("0 - IntSeven + 3", f"=0 - {f('IntSeven')} + 3"),
        ("(IntMax * IntTwo) / IntSeven", f"=({f('IntMax')} * {f('IntTwo')}) / {f('IntSeven')}"),
        ("(IntMax * IntTwo) * DecOne / IntSeven", f"=({f('IntMax')} * {f('IntTwo')}) * {f('DecOne')} / {f('IntSeven')}"),
        ("constant 7 / 2", "=7 / 2"), ("constant 7 * 3", "=7 * 3"),
    ]
    rows += [Row(label, value) for label, value in precedence]
    lexical = [
        ("vbNEwLine casing", "=\"a\" & vbNEwLine & \"b\""),
        ("VBCRLF casing", "=\"a\" & VBCRLF & \"b\""),
        ("FIRST and fields!x.VALUE casing", "=FIRST(fields!IntSeven.VALUE, \"Values\")"),
        ("line feed and tabs in an expression", "=First(Fields!IntSeven.Value,\n\t\"Values\")\n\t+ 1"),
        ("doubled quote in a string", "=\"say \"\"yes\"\" now\""),
        ("value: equals sign, space, 1 + 2", "= 1 + 2"),
        ("plain text", "plain 1 + 2"),
        ("plain text with spaces around", "  padded  "),
        ("plain text starting with a space and =", " =1 + 2"),
        ("string with a line feed constant", "=\"a\" & vbCrLf & \"b\" & vbNewLine & \"c\""),
    ]
    rows += [Row(label, value) for label, value in lexical]
    rows += [Row("Sum of a String field", "=Sum(Fields!Text.Value, \"Values\")"),
             Row("Text * 2", f"={f('Text')} * 2"),
             Row("after the failing boxes", "=\"still printed\"")]
    return rows


# The rows of dataset Lines that the table, scope, filter and visibility cases print from.
LINE_FIELDS = {"Kind": "String", "Qty": "Int32", "Price": "Decimal", "Weight": "Double", "Big": "Int64",
               "Code": "Decimal"}
LINE_ROWS = [
    {"Kind": "b", "Qty": 2, "Price": "1.50", "Weight": 0.25, "Big": 2, "Code": "1"},
    {"Kind": "a", "Qty": 3, "Price": "2.25", "Weight": 0.5, "Big": 3, "Code": "1.0"},
    {"Kind": "B", "Qty": 1, "Price": "10", "Weight": 1.25, "Big": 1, "Code": "2"},
    {"Kind": None, "Qty": 4, "Price": "0.75", "Weight": None, "Big": 4, "Code": "2.00"},
    {"Kind": "a", "Qty": 5, "Price": None, "Weight": 2.0, "Big": 5, "Code": None},
    {"Kind": "b", "Qty": 6, "Price": "3.10", "Weight": 0.125, "Big": 6, "Code": "1"},
]
LINE_DATA = {"Lines": {"fields": LINE_FIELDS, "rows": LINE_ROWS}}
EMPTY_DATA = {"Empty": {"fields": LINE_FIELDS, "rows": []}}
TABLE_COLUMNS = (195, 90, 195, 90)


def line(field):
    return f"Fields!{field}.Value"


def cells(name, row_index, values):
    """The cells of one table row: label and value boxes alternate (None: an empty box)."""
    return "".join(f"<TablixCell><CellContents>\n{textbox(f'{name}r{row_index}c{index}', 0, None, 0, value or '')}"
                   f"        </CellContents></TablixCell>" for index, value in enumerate(values))


def member(keep=None, hidden=None):
    parts = []
    if keep:
        parts.append(f"<KeepWithGroup>{keep}</KeepWithGroup>")
    if hidden is not None:
        parts.append(f"<Visibility><Hidden>{xml_text(hidden)}</Hidden></Visibility>")
    return f"<TablixMember>{''.join(parts)}</TablixMember>"


def table(name, data_set, top, header=(), detail=(), footer=(), group=None, filters=None, hidden=None,
          row_hidden=None):
    """A table of four columns (label, value, label, value) over `data_set`. `header`, `detail` and `footer` are lists
    of rows (four values each); `group` is (group name, group expression, header rows, footer rows): one row group
    around the detail rows. `row_hidden` maps a row's place ("footer0", "gheader0", ...) to its Hidden expression."""
    row_hidden = row_hidden or {}
    rows, members = [], []

    def add(role, index, values, keep):
        rows.append(f"<TablixRow><Height>{pt(ROW)}</Height><TablixCells>{cells(name, len(rows), values)}"
                    f"</TablixCells></TablixRow>\n")
        return member(keep, row_hidden.get(f"{role}{index}"))

    members += [add("header", i, values, "After") for i, values in enumerate(header)]
    group_name, expression, group_header, group_footer = group or (None, None, (), ())
    inner = [add("gheader", i, values, "After") for i, values in enumerate(group_header)]
    detail_members = [add("detail", i, values, None) for i, values in enumerate(detail)]
    if detail_members:
        inner.append(f"<TablixMember><Group Name=\"{name}Details\" />"
                     + (f"<TablixMembers>{''.join(detail_members)}</TablixMembers>" if len(detail_members) > 1 else "")
                     + "</TablixMember>")
    inner += [add("gfooter", i, values, "Before") for i, values in enumerate(group_footer)]
    if group:
        members.append(f"<TablixMember><Group Name=\"{group_name}\"><GroupExpressions><GroupExpression>"
                       f"{xml_text(expression)}</GroupExpression></GroupExpressions></Group>"
                       f"<TablixMembers>{''.join(inner)}</TablixMembers></TablixMember>")
    else:
        members += inner
    members += [add("footer", i, values, "Before") for i, values in enumerate(footer)]
    columns = "".join(f"<TablixColumn><Width>{pt(width)}</Width></TablixColumn>" for width in TABLE_COLUMNS)
    visibility = f"\n        <Visibility><Hidden>{xml_text(hidden)}</Hidden></Visibility>" if hidden is not None else ""
    return (f"""      <Tablix Name="{name}">
        <TablixBody>
          <TablixColumns>{columns}</TablixColumns>
          <TablixRows>
{''.join(rows)}          </TablixRows>
        </TablixBody>
        <TablixColumnHierarchy><TablixMembers>{member() * len(TABLE_COLUMNS)}</TablixMembers></TablixColumnHierarchy>
        <TablixRowHierarchy><TablixMembers>{''.join(members)}</TablixMembers></TablixRowHierarchy>
        <DataSetName>{data_set}</DataSetName>
{filters_xml(filters, "        ")}        <Top>{pt(top)}</Top>
        <Left>0pt</Left>
        <Height>{pt(ROW * len(rows))}</Height>
        <Width>{pt(sum(TABLE_COLUMNS))}</Width>{visibility}
        <Style />
      </Tablix>
"""), top + ROW * len(rows)


def body_and_tables(rows, tables):
    """Body rows first, then each table below the last item."""
    items, bottom = column(rows)
    for build in tables:
        item, bottom = build(bottom + ROW)
        items.append(item)
    return items, bottom


ALL_NULL_FIELDS = {"Qty": "Int32", "Price": "Decimal"}
ALL_NULL_DATA = {"AllNull": {"fields": ALL_NULL_FIELDS, "rows": [{"Qty": None, "Price": None}] * 2}}
TABLE_DATA = dict(LINE_DATA, **EMPTY_DATA, **ALL_NULL_DATA)


def lines_sets(lines_filters=None):
    return {"Lines": (LINE_FIELDS, lines_filters), "Empty": (LINE_FIELDS, None), "AllNull": (ALL_NULL_FIELDS, None)}


def labelled(prefix, rows):
    """Table rows of (label, expression, label, expression) with `prefix` before each label."""
    return [[f"{prefix} {cell}" if index % 2 == 0 and cell else cell for index, cell in enumerate(row)] for row in rows]


DATA_SET_NAMES = ("Lines", "Empty", "AllNull", "Values", "Items", "Large")


def named_scope(expression):
    """The scope argument of an aggregate in the expression that is no dataset name (a table or a group), or None."""
    for scope in re.findall(r',\s*"([^"]*)"\)', expression or ""):
        if scope not in DATA_SET_NAMES:
            return scope
    return None


def dataset_scopes_only(rows):
    """Table rows of (label, expression, label, expression) where each pair whose aggregate names a table or a group as
    its scope is emptied: both boxes stay, without text, so that nothing else of the definition changes."""
    result = []
    for row in rows:
        row = list(row)
        for index in range(1, len(row), 2):
            if named_scope(row[index]):
                row[index - 1] = row[index] = ""
        result.append(row)
    return result


def scopes_case(subset=False):
    """Aggregates in table header, detail and footer rows; named scopes in the body and inside the table; no rows."""
    keep = (lambda *rows: [dataset_scopes_only(r) for r in rows]) if subset else (lambda *rows: list(rows))
    rows = [Row("body First(Kind, Lines)", '=First(Fields!Kind.Value, "Lines")'),
            Row("body Sum(Qty, Lines)", '=Sum(Fields!Qty.Value, "Lines")'),
            Row("body CountRows(Lines)", '=CountRows("Lines")'),
            Row("body Sum(Qty * Price, Lines)", '=Sum(Fields!Qty.Value * Fields!Price.Value, "Lines")'),
            Row("body Sum(Price, Lines) with a null", '=Sum(Fields!Price.Value, "Lines")'),
            Row("body Sum(Weight, Lines) with a null", '=Sum(Fields!Weight.Value, "Lines")'),
            Row("body Sum(Big, Lines) Int64", '=Sum(Fields!Big.Value, "Lines")'),
            Row("body Sum(Qty * Weight, Lines)", '=Sum(Fields!Qty.Value * Fields!Weight.Value, "Lines")'),
            Row("body Sum(Qty, AllNull)", '=Sum(Fields!Qty.Value, "AllNull")'),
            Row("body Sum(Qty, AllNull) & |", '=Sum(Fields!Qty.Value, "AllNull") & "|"'),
            Row("body Sum(Qty, Empty)", '=Sum(Fields!Qty.Value, "Empty")'),
            Row("body Sum(Qty, Empty) & |", '=Sum(Fields!Qty.Value, "Empty") & "|"'),
            Row("body First(Kind, Empty) & |", '=First(Fields!Kind.Value, "Empty") & "|"'),
            Row("body CountRows(Empty)", '=CountRows("Empty")')]
    aggregates = [["Sum(Qty)", "=Sum(Fields!Qty.Value)", "Sum(Qty * Price)", "=Sum(Fields!Qty.Value * Fields!Price.Value)"],
                  ["CountRows()", "=CountRows()", "First(Kind)", "=First(Fields!Kind.Value)"],
                  ["Sum(Qty, Lines)", '=Sum(Fields!Qty.Value, "Lines")', "First(Kind, Lines)",
                   '=First(Fields!Kind.Value, "Lines")'],
                  ["Sum(Qty, table)", '=Sum(Fields!Qty.Value, "Scoped")', "First(Qty)", "=First(Fields!Qty.Value)"]]
    footer = labelled("footer", aggregates + [["Sum(Price)", "=Sum(Fields!Price.Value)", "Sum(Weight)",
                                               "=Sum(Fields!Weight.Value)"]])
    detail = labelled("detail", [["Qty", "=Fields!Qty.Value", "Qty * Price", "=Fields!Qty.Value * Fields!Price.Value"],
                                 ["Sum(Qty)", "=Sum(Fields!Qty.Value)", "CountRows()", "=CountRows()"],
                                 ["Sum(Qty, Lines)", '=Sum(Fields!Qty.Value, "Lines")', "First(Kind, Lines)",
                                  '=First(Fields!Kind.Value, "Lines")']])
    empty_header = labelled("empty header", [["Sum(Qty)", "=Sum(Fields!Qty.Value)", "CountRows()", "=CountRows()"]])
    empty_detail = labelled("empty detail", [["Qty", "=Fields!Qty.Value", "Kind", "=Fields!Kind.Value"]])
    empty_footer = labelled("empty footer", [["Sum(Qty)", "=Sum(Fields!Qty.Value)", "First(Kind)",
                                              "=First(Fields!Kind.Value)"],
                                             ["CountRows()", "=CountRows()", "Sum(Qty) & |",
                                              '=Sum(Fields!Qty.Value) & "|"']])
    return body_and_tables(rows, [
        lambda top: table("Scoped", "Lines", top, *keep(labelled("header", aggregates), detail, footer)),
        lambda top: table("EmptyTable", "Empty", top, *keep(empty_header, empty_detail, empty_footer))])


def groups_case(subset=False):
    """One group per table, on one field, with static rows only (each group prints its rows once): a group on Kind (a
    null key, keys that differ in case) and one on Code (decimal 1 against 1.0)."""
    keep = (lambda *rows: [dataset_scopes_only(r) for r in rows]) if subset else (lambda *rows: list(rows))
    header = labelled("table header", [["Sum(Qty)", "=Sum(Fields!Qty.Value)", "CountRows()", "=CountRows()"]])
    group_rows = labelled("group", [
        ["First(Kind)", "=First(Fields!Kind.Value)", "Sum(Qty)", "=Sum(Fields!Qty.Value)"],
        ["Sum(Qty, group)", '=Sum(Fields!Qty.Value, "ByKind")', "Sum(Qty, table)", '=Sum(Fields!Qty.Value, "KindTable")'],
        ["Sum(Qty, Lines)", '=Sum(Fields!Qty.Value, "Lines")', "CountRows()", "=CountRows()"],
        ["plain Kind", "=Fields!Kind.Value", "plain Qty", "=Fields!Qty.Value"],
        ["First(Qty)", "=First(Fields!Qty.Value)", "First(Kind, Lines)", '=First(Fields!Kind.Value, "Lines")']])
    footer = labelled("table footer", [["Sum(Qty)", "=Sum(Fields!Qty.Value)", "CountRows()", "=CountRows()"]])
    code_rows = labelled("code group", [["First(Code)", "=First(Fields!Code.Value)", "Sum(Qty)", "=Sum(Fields!Qty.Value)"],
                                        ["plain Code", "=Fields!Code.Value", "CountRows()", "=CountRows()"]])
    return body_and_tables([Row("rows in data order", "Kind: b a B null a b; Qty: 2 3 1 4 5 6"),
                            Row("rows in data order", "Code: 1 1.0 2 2.00 null 1")], [
        lambda top: table("KindTable", "Lines", top, *keep(header, [], footer),
                          group=("ByKind", "=Fields!Kind.Value", keep(group_rows)[0], [])),
        lambda top: table("CodeTable", "Lines", top, [], [], [],
                          group=("ByCode", "=Fields!Code.Value", keep(code_rows)[0], []))])


FILTER_DETAIL = labelled("detail", [["Kind", "=Fields!Kind.Value", "Qty", "=Fields!Qty.Value"]])
FILTER_FOOTER = labelled("footer", [["Sum(Qty)", "=Sum(Fields!Qty.Value)", "Sum(Qty, Lines)", '=Sum(Fields!Qty.Value, "Lines")'],
                                    ["CountRows()", "=CountRows()", "CountRows(Lines)", '=CountRows("Lines")']])
FILTER_PARAMETERS = [("Kind", "String", True, False, None), ("Count", "Integer", True, False, None),
                     ("Nothing", "String", True, False, None)]
FILTER_VALUES = {"Kind": "b", "Count": "3", "Nothing": None}


def filter_dataset_case():
    """A dataset filter Kind = parameter Kind: does it apply before First, Sum and CountRows of the dataset scope?"""
    rows = [Row("body First(Kind, Lines)", '=First(Fields!Kind.Value, "Lines")'),
            Row("body Sum(Qty, Lines)", '=Sum(Fields!Qty.Value, "Lines")'),
            Row("body CountRows(Lines)", '=CountRows("Lines")')]
    items, bottom = body_and_tables(rows, [lambda top: table("Filtered", "Lines", top, [], FILTER_DETAIL, FILTER_FOOTER)])
    return items, bottom, lines_sets([("=Fields!Kind.Value", "=Parameters!Kind.Value")])


def filter_table_case():
    """Table filters: Int32 field = Integer parameter, Int64 field = Integer parameter, String = String, = a null."""
    rows = [Row("body Sum(Qty, Lines)", '=Sum(Fields!Qty.Value, "Lines")'),
            Row("body CountRows(Lines)", '=CountRows("Lines")')]
    specs = [("ByQty", "=Fields!Qty.Value", "=Parameters!Count.Value", "Qty = Count 3"),
             ("ByBig", "=Fields!Big.Value", "=Parameters!Count.Value", "Big Int64 = Count 3"),
             ("ByKind", "=Fields!Kind.Value", "=Parameters!Kind.Value", "Kind = Kind b"),
             ("ByNothing", "=Fields!Kind.Value", "=Parameters!Nothing.Value", "Kind = Nothing null")]
    builders = [lambda top, spec=spec: table(spec[0], "Lines", top, [[f"table filter {spec[3]}", "", "", ""]],
                                             FILTER_DETAIL, FILTER_FOOTER, filters=[(spec[1], spec[2])])
                for spec in specs]
    return body_and_tables(rows, builders)


def visibility_case():
    """Hidden by expression: textboxes, whole tables, static footer rows and group header rows."""
    rows = [Row(f"box hidden {label}", "printed", hidden=f"={value}") for label, value in (
        ("Not Yes", f"Not {first('Yes')}"), ("Yes", first("Yes")), ("No", first("No")))]
    group_rows = [["group row hidden when Sum(Qty) = First(Qty, Lines) * 4: First(Kind)", "=First(Fields!Kind.Value)",
                   "Sum(Qty)", "=Sum(Fields!Qty.Value)"]]
    footer = [["footer hidden Sum(Qty) = Sum(Qty, Lines)", "=Sum(Fields!Qty.Value)", "", ""],
              ["footer hidden Sum(Qty) = First(Qty, Lines)", "=Sum(Fields!Qty.Value)", "", ""],
              ["footer hidden true", "=Sum(Fields!Qty.Value)", "", ""]]
    row_hidden = {"gheader0": '=(Sum(Fields!Qty.Value) = First(Fields!Qty.Value, "Lines") * 4)',
                  "footer0": '=(Sum(Fields!Qty.Value) = Sum(Fields!Qty.Value, "Lines"))',
                  "footer1": '=(Sum(Fields!Qty.Value) = First(Fields!Qty.Value, "Lines"))',
                  "footer2": "true"}
    return body_and_tables(rows, [
        lambda top: table("RowsTable", "Lines", top, [["table over Lines hidden CountRows() = 0", "", "", ""]], [], [],
                          hidden="=(CountRows() = 0)"),
        lambda top: table("EmptyTable", "Empty", top, [["table over Empty hidden CountRows() = 0", "", "", ""]], [], [],
                          hidden="=(CountRows() = 0)"),
        lambda top: table("GroupTable", "Lines", top, [], [], footer,
                          group=("ByKind", "=Fields!Kind.Value", group_rows, []), row_hidden=row_hidden)])


PARAMETERS = [("Text", "String", False, False, "fallback"), ("Count", "Integer", False, False, "5"),
              ("Maybe", "Integer", True, False, "7"), ("Blank", "String", False, True, None),
              ("NullCount", "Integer", True, False, None)]
PARAMETER_VALUES = {"Text": "given", "Count": "12", "Blank": "", "NullCount": None}


def parameters_rows():
    p = lambda name: f"Parameters!{name}.Value"
    return [Row("Text (given)", f"={p('Text')}"), Row("Count (given 12)", f"={p('Count')}"),
            Row("Count + 1", f"={p('Count')} + 1"), Row("Count / 5", f"={p('Count')} / 5"),
            Row("Count + Count", f"={p('Count')} + {p('Count')}"), Row("Text + Text", f"={p('Text')} + {p('Text')}"),
            Row("Count & |", f"={p('Count')} & \"|\""), Row("Maybe (not given, default 7)", f"={p('Maybe')}"),
            Row("[ & Blank & ] (given empty)", f"=\"[\" & {p('Blank')} & \"]\""),
            Row("NullCount (given null)", f"={p('NullCount')}"),
            Row("[ & NullCount & ]", f"=\"[\" & {p('NullCount')} & \"]\""),
            Row("NullCount = 0", f"={p('NullCount')} = 0")]


EDGE_FIELDS = {"Name": "String", "Amount": "Int32"}
EDGE_ROWS = [{"Name": "line\nfeed", "Amount": 1}, {"Name": "tab\there", "Amount": 2}, {"Name": "", "Amount": 3},
             {"Name": "   ", "Amount": 4}, {"Name": "  padded  ", "Amount": 5}]


def edges_case():
    """String values with a line feed, a tab, empty, only spaces, one row each; a column the report does not declare;
    a column whose type differs from the declared one (Amount: given as String, declared Int32)."""
    detail = labelled("detail", [["[Name]", '="[" & Fields!Name.Value & "]"', "Name", "=Fields!Name.Value"],
                                 ["Amount", "=Fields!Amount.Value", "Amount * 2", "=Fields!Amount.Value * 2"],
                                 ["Amount + Amount", "=Fields!Amount.Value + Fields!Amount.Value", "", ""]])
    return body_and_tables([], [lambda top: table("Edges", "Items", top, [], detail, [])])


def single_cases():
    """Cases of one question each, whose answer may be a refusal: name -> (items, height, data sets of the definition,
    parameters of the definition, data given, parameters given)."""
    values = (VALUE_SETS, None, VALUE_DATA, None)
    lines_only = ({"Lines": (LINE_FIELDS, None)}, None, LINE_DATA, None)
    two_sets = ({"Lines": (LINE_FIELDS, None), "Empty": (LINE_FIELDS, None)}, None, dict(LINE_DATA, **EMPTY_DATA), None)
    large = ({"Large": ({"Qty": "Int32"}, None)}, None,
             {"Large": {"fields": {"Qty": "Int32"}, "rows": [{"Qty": 2147483647}, {"Qty": 2147483647}]}}, None)
    cases = {
        "data-hidden-integer": ([Row("box hidden IntSeven", "printed", hidden=f"={first('IntSeven')}")], values),
        "data-hidden-null": ([Row("box hidden BoolNull", "printed", hidden=f"={first('BoolNull')}")], values),
        "data-hidden-error": ([Row("box hidden Text * 2 = 1", "printed", hidden=f"={first('Text')} * 2 = 1")], values),
        "data-lexical-spaces": ([Row("spaces around ! and .", '=First(Fields ! IntSeven . Value, "Values")')], values),
        "data-lexical-leading": ([Row("value: tab, then =1 + 1", "\t=1 + 1"),
                                  Row("value: line feed, then =1 + 1", "\n=1 + 1"),
                                  Row("value: carriage return and line feed, then =1 + 1", "\r\n=1 + 1")], values),
        "data-parameter-nil-default": ([Row("Nil (default null, not given)", "=Parameters!Nil.Value"),
                                        Row("Nil & x", '=Parameters!Nil.Value & "x"'),
                                        Row("[ & Nil & ]", '="[" & Parameters!Nil.Value & "]"')],
                                       (None, [("Nil", "String", True, False, NIL)], None, None)),
        "data-body-field": ([Row("body Qty, one dataset", "=Fields!Qty.Value")], lines_only),
        "data-body-aggregate": ([Row("body Sum(Qty), one dataset", "=Sum(Fields!Qty.Value)"),
                                 Row("body CountRows(), one dataset", "=CountRows()")], lines_only),
        "data-body-field-two": ([Row("body Qty, two datasets", "=Fields!Qty.Value")], two_sets),
        "data-sum-overflow": ([Row("Sum(Qty, Large) of two Int32 maximums", '=Sum(Fields!Qty.Value, "Large")'),
                               Row("Sum(Qty, Large) / 7", '=Sum(Fields!Qty.Value, "Large") / 7')], large),
        "data-constant-overflow": ([Row("constant 2147483647 + 1", "=2147483647 + 1")], values),
        "data-parameter-undeclared": ([Row("Count", "=Parameters!Count.Value")],
                                      (None, [("Count", "Integer", False, False, "5")], None,
                                       {"Count": "1", "Undeclared": "x"})),
        "data-parameter-missing": ([Row("Count", "=Parameters!Count.Value")],
                                   (None, [("Count", "Integer", False, False, None)], None, None)),
        "data-dataset-missing": ([Row("Sum(Qty, Lines)", '=Sum(Fields!Qty.Value, "Lines")')],
                                 ({"Lines": (LINE_FIELDS, None)}, None, None, None)),
        "data-field-missing": ([Row("First(Missing, Lines)", '=First(Fields!Missing.Value, "Lines")'),
                                Row("First(Qty, Lines)", '=First(Fields!Qty.Value, "Lines")')],
                               ({"Lines": (dict(LINE_FIELDS, Missing="String"), None)}, None, LINE_DATA, None)),
    }
    built = {}
    for name, (rows, (sets, declared, data, given)) in cases.items():
        items, bottom = column(rows)
        built[name] = (items, bottom, sets, declared, data, given)
    footer = [["footer hidden First(Kind) * 2 = 1", "=Sum(Fields!Qty.Value)", "", ""]]
    item, bottom = table("Failing", "Lines", 0, [], [], footer, row_hidden={"footer0": "=(First(Fields!Kind.Value) * 2 = 1)"})
    built["data-row-hidden-error"] = ([item], bottom, {"Lines": (LINE_FIELDS, None)}, None, LINE_DATA, None)
    mismatch = [["table filter Qty = Kind 3 (String)", "", "", ""]]
    item, bottom = table("Mismatch", "Lines", 0, mismatch, FILTER_DETAIL, [],
                         filters=[("=Fields!Qty.Value", "=Parameters!Kind.Value")])
    built["data-filter-mismatch"] = ([item], bottom, {"Lines": (LINE_FIELDS, None)},
                                     [("Kind", "String", False, False, None)], LINE_DATA, {"Kind": "3"})
    return built


# The single cases that the reference refuses (an exception instead of a print), with a fragment of the innermost
# message that the program checks: measured/<case>.error.txt.
REFUSED = {
    "data-hidden-integer": "returned a data type that is not valid",
    "data-hidden-error": "The Hidden expression for the text box",
    "data-row-hidden-error": "The Hidden expression for the tablix",
    "data-lexical-spaces": "System.InvalidOperationException: processing",
    "data-body-field-two": "without specifying a dataset aggregate",
    "data-parameter-undeclared": "that is not defined in this report",
    "data-parameter-missing": "have not been specified",
    "data-dataset-missing": "Cannot create a data reader for dataset",
    "data-filter-mismatch": "Cannot compare data of types",
    "data-constant-overflow": "BC30439",
}


def main():
    folder = sys.argv[1] if len(sys.argv) > 1 else os.path.join(HERE, "cases")
    os.makedirs(folder, exist_ok=True)

    for name, rows in (("data-format-numbers", numbers_rows()), ("data-format-dates", dates_rows())):
        items, bottom = column(rows)
        write_definition(folder, name, report(items, bottom, VALUE_SETS))
        for culture in CULTURES:
            write_case(folder, f"{name}-{culture.lower()}", name, culture, data_sets=VALUE_DATA)

    for language in (None, "en-US", "nl-NL"):
        name = f"data-language-report-{(language or 'none').lower()}"
        items, bottom = column(language_rows())
        write_definition(folder, name, report(items, bottom, VALUE_SETS, language=language))
        for culture in CULTURES:
            write_case(folder, f"{name}-{culture.lower()}", name, culture, data_sets=VALUE_DATA)

    items, bottom = column(operator_rows())
    write_definition(folder, "data-operators", report(items, bottom, VALUE_SETS))
    for culture in ("en-US", "nl-NL"):
        write_case(folder, f"data-operators-{culture.lower()}", "data-operators", culture, data_sets=VALUE_DATA)
    write_definition(folder, "data-operators-report-nl-nl", report(items, bottom, VALUE_SETS, language="nl-NL"))
    write_case(folder, "data-operators-report-nl-nl", "data-operators-report-nl-nl", data_sets=VALUE_DATA)

    # Each twice: as measured first, and with only dataset names as scopes (the engine's subset).
    for suffix, subset in (("", False), ("-subset", True)):
        items, bottom = scopes_case(subset)
        write_definition(folder, "data-table-scopes" + suffix, report(items, bottom, lines_sets()))
        write_case(folder, "data-table-scopes" + suffix, "data-table-scopes" + suffix, data_sets=TABLE_DATA)
        items, bottom = groups_case(subset)
        write_definition(folder, "data-table-groups" + suffix, report(items, bottom, lines_sets()))
        write_case(folder, "data-table-groups" + suffix, "data-table-groups" + suffix, data_sets=TABLE_DATA)

    items, bottom, data_sets = filter_dataset_case()
    write_definition(folder, "data-filter-dataset", report(items, bottom, data_sets, FILTER_PARAMETERS))
    write_case(folder, "data-filter-dataset", "data-filter-dataset", parameters=FILTER_VALUES, data_sets=TABLE_DATA)
    items, bottom = filter_table_case()
    write_definition(folder, "data-filter-table", report(items, bottom, lines_sets(), FILTER_PARAMETERS))
    write_case(folder, "data-filter-table", "data-filter-table", parameters=FILTER_VALUES, data_sets=TABLE_DATA)

    items, bottom = visibility_case()
    write_definition(folder, "data-visibility", report(items, bottom, dict(lines_sets(), **VALUE_SETS)))
    write_case(folder, "data-visibility", "data-visibility", data_sets=dict(TABLE_DATA, **VALUE_DATA))

    items, bottom = column(parameters_rows())
    write_definition(folder, "data-parameters", report(items, bottom, parameters=PARAMETERS))
    write_case(folder, "data-parameters", "data-parameters", parameters=PARAMETER_VALUES)

    items, bottom = edges_case()
    write_definition(folder, "data-edges", report(items, bottom, {"Items": (EDGE_FIELDS, None)}))
    # Given: one column more than declared, and Amount as a String column where the report declares Int32.
    given = {"Items": {"fields": {"Name": "String", "Amount": "String", "Unused": "Int32"},
                       "rows": [dict(row, Amount=f"0{row['Amount']}0", Unused=index)
                                for index, row in enumerate(EDGE_ROWS)]}}
    write_case(folder, "data-edges", "data-edges", data_sets=given)

    for name, (items, bottom, sets, declared, data, given) in single_cases().items():
        write_definition(folder, name, report(items, bottom, sets, declared))
        write_case(folder, name, name, parameters=given, data_sets=data, fails=REFUSED.get(name))


if __name__ == "__main__":
    main()
