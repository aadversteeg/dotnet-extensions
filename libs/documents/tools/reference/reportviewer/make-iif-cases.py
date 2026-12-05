"""Writes the cases of cases/ that measure the function `IIf`, the constant `Nothing`, the operator `Or` and the
comparison `=` in a value (data-iif-*), in the form of make-data-cases.py: a column of rows, a constant label that says
what is measured, then the textbox that prints it. One .rdlc (schema 2008/01) and one .json per case.

Usage: python make-iif-cases.py [cases folder]

The guards of `data-iif-guards` are the form a report author writes against a division by a zero sum:

    =IIf(Sum(A, R1) = 0, Nothing, (Sum(A, R1) - Sum(B, R1)) / IIf(Sum(A, R1) = 0, 1, Sum(A, R1)) * 100)

and the difference of two such percentages, guarded by `Sum(A, R2) = 0 Or Sum(A, R1) = 0`. The cases of CASES
also print as `<case>-report-nl-nl` with report language nl-NL; `data-iif-in-sum` and the cases with data of their own
(`data-iif-rules`, `-sum-mixed`, `-table`) print once.
"""

import importlib.util
import os
import re
import sys

HERE = os.path.dirname(os.path.abspath(__file__))


def _load(name, file):
    spec = importlib.util.spec_from_file_location(name, os.path.join(HERE, file))
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


data = _load("make_data_cases", "make-data-cases.py")
Row = data.Row

# The one row of dataset Values.
VALUES = {
    "Dec": ("Decimal", "1234.5"), "DecZero": ("Decimal", "0.00"), "DecThree": ("Decimal", "3"),
    "DecSeven": ("Decimal", "7"), "DecHalf": ("Decimal", "0.5"), "DecNull": ("Decimal", None),
    "Dbl": ("Double", 1234.5), "DblZero": ("Double", 0.0), "DblThree": ("Double", 3.0), "DblSeven": ("Double", 7.0),
    "DblHalf": ("Double", 0.5), "DblNull": ("Double", None),
    "Int": ("Int32", 1234), "IntZero": ("Int32", 0), "IntOne": ("Int32", 1), "IntMinusOne": ("Int32", -1),
    "IntTwo": ("Int32", 2), "IntThree": ("Int32", 3), "IntSeven": ("Int32", 7), "IntTwelve": ("Int32", 12),
    "IntNull": ("Int32", None),
    "Text": ("String", "abc"), "TextUpper": ("String", "ABC"), "TextNumber": ("String", "12"),
    "TextZero": ("String", "0"), "TextTrue": ("String", "True"), "TextEmpty": ("String", ""), "TextNull": ("String", None),
    "Yes": ("Boolean", True), "No": ("Boolean", False), "BoolNull": ("Boolean", None),
    "Date": ("DateTime", "2026-03-15T14:30:05"), "DateNull": ("DateTime", None),
}
VALUE_DATA = {"Values": {"fields": {name: kind for name, (kind, _) in VALUES.items()},
                         "rows": [{name: value for name, (_, value) in VALUES.items()}]}}

# The rows the guards sum, per field type: A and B of each dataset <kind><shape>.
SHAPES = {
    "Zero": [(0, 5), (0, 3)],            # Sum(A) 0
    "Some": [(2, 1), (1, 0)],            # Sum(A) 3, Sum(B) 1: 66.67 %
    "Other": [(3, 1), (1, 0)],           # Sum(A) 4, Sum(B) 1: 75 %
    "Null": [(None, 1), (None, None)],   # Sum(A) of nulls only
    "Empty": [],                         # no rows
}
KINDS = {"Dec": "Decimal", "Dbl": "Double", "Int": "Int32"}


def typed(kind, value):
    if value is None:
        return None
    return {"Decimal": f"{value}.00", "Double": float(value), "Int32": value}[kind]


GUARD_DATA = {f"{prefix}{shape}": {"fields": {"A": kind, "B": kind},
                                   "rows": [{"A": typed(kind, a), "B": typed(kind, b)} for a, b in rows]}
              for prefix, kind in KINDS.items() for shape, rows in SHAPES.items()}


def v(field):
    return data.first(field, "Values")


def sums(field, scope):
    return f'Sum(Fields!{field}.Value, "{scope}")'


def percentage(scope):
    a, b = sums("A", scope), sums("B", scope)
    return f"({a} - {b}) / IIf({a} = 0, 1, {a}) * 100"


def guard(scope):
    return f"=IIf({sums('A', scope)} = 0, Nothing, {percentage(scope)})"


def guard_difference(second, first):
    return (f"=IIf({sums('A', second)} = 0 Or {sums('A', first)} = 0, Nothing, "
            f"({percentage(second)}) - ({percentage(first)}))")


NL = {"Format": "f2", "Language": "nl-NL"}
EN = {"Format": "f2", "Language": "en-US"}
STYLES = (("f2 nl-NL", NL), ("f2 en-US", EN), ("no Format", None))


def guard_rows():
    rows = []
    for prefix in KINDS:
        for shape in ("Zero", "Some", "Null", "Empty"):
            for label, style in STYLES:
                rows.append(Row(f"guard {prefix}{shape} {label}", guard(prefix + shape), style))
        for second, first in (("Other", "Some"), ("Zero", "Some"), ("Other", "Zero"), ("Zero", "Zero"), ("Null", "Some")):
            for label, style in STYLES:
                rows.append(Row(f"difference {prefix}{second} - {prefix}{first} {label}",
                                guard_difference(prefix + second, prefix + first), style))
    return rows


FORMATS = ("f2", "n2", "0.00", "d", None)
TYPED = (("Decimal 1234.5", "Dec"), ("Double 1234.5", "Dbl"), ("Int32 1234", "Int"), ("String abc", "Text"),
         ("Boolean true", "Yes"), ("DateTime 2026-03-15 14:30:05", "Date"))


def branch_rows():
    rows = []
    # Both branches are evaluated.
    for label, a, d in (("Decimal", "DecSeven", "DecZero"), ("Double", "DblSeven", "DblZero"),
                        ("Int32", "IntSeven", "IntZero"), ("Decimal, D 3", "DecSeven", "DecThree")):
        rows.append(Row(f"IIf(D = 0, Nothing, A / D) {label}", f"=IIf({v(d)} = 0, Nothing, {v(a)} / {v(d)})"))
        rows.append(Row(f"IIf(D = 0, Nothing, A / D) {label} f2 nl-NL", f"=IIf({v(d)} = 0, Nothing, {v(a)} / {v(d)})", NL))
    rows += [Row("IIf(True, 1, Text + 7) (Text abc)", f"=IIf({v('Yes')}, 1, {v('Text')} + 7)"),
             Row("IIf(False, Text + 7, 1)", f"=IIf({v('No')}, {v('Text')} + 7, 1)"),
             Row("IIf(True, 1, DecSeven / DecZero)", f"=IIf({v('Yes')}, 1, {v('DecSeven')} / {v('DecZero')})"),
             Row("IIf(True, 1, IntSeven / IntZero)", f"=IIf({v('Yes')}, 1, {v('IntSeven')} / {v('IntZero')})"),
             Row("IIf(Text + 7 = 0, 1, 2)", f"=IIf({v('Text')} + 7 = 0, 1, 2)")]
    # What IIf returns, under each Format, beside the field itself.
    for fmt in FORMATS:
        style = {"Format": fmt} if fmt else None
        shown = fmt or "no Format"
        for label, field in TYPED:
            rows.append(Row(f"{shown} IIf(True, {label})", f"=IIf({v('Yes')}, {v(field)}, {v(field)})", style))
            rows.append(Row(f"{shown} {label} itself", f"={v(field)}", style))
        rows.append(Row(f"{shown} IIf(True, Nothing, Dec)", f"=IIf({v('Yes')}, Nothing, {v('Dec')})", style))
    # Branches of different types: the taken branch decides the division.
    for label, a in (("DecSeven", "DecSeven"), ("IntSeven", "IntSeven"), ("DblSeven", "DblSeven")):
        rows.append(Row(f"{label} / IIf(True, 3, DecThree)", f"={v(a)} / IIf({v('Yes')}, 3, {v('DecThree')})"))
        rows.append(Row(f"{label} / IIf(False, 3, DecThree)", f"={v(a)} / IIf({v('No')}, 3, {v('DecThree')})"))
    rows += [Row("7 / IIf(True, 3, DecThree)", f"=7 / IIf({v('Yes')}, 3, {v('DecThree')})"),
             Row("IIf(True, 3, DecThree)", f"=IIf({v('Yes')}, 3, {v('DecThree')})"),
             Row("IIf(False, 3, DecThree)", f"=IIf({v('No')}, 3, {v('DecThree')})"),
             Row("Sum(A, DecSome) / IIf(.. = 0, 1, Sum(A, DecSome))",
                 f"={sums('A', 'DecSome')} / IIf({sums('A', 'DecSome')} = 0, 1, {sums('A', 'DecSome')})"),
             Row("1 / IIf(Sum(A, DecZero) = 0, 1, Sum(A, DecZero))",
                 f"=1 / IIf({sums('A', 'DecZero')} = 0, 1, {sums('A', 'DecZero')})"),
             Row("IntSeven / IIf(Sum(A, IntZero) = 0, 3, Sum(A, IntZero))",
                 f"={v('IntSeven')} / IIf({sums('A', 'IntZero')} = 0, 3, {sums('A', 'IntZero')})"),
             Row("DecSeven / IIf(Sum(A, DecZero) = 0, 3, Sum(A, DecZero))",
                 f"={v('DecSeven')} / IIf({sums('A', 'DecZero')} = 0, 3, {sums('A', 'DecZero')})")]
    # In arithmetic, in &, in CStr, nested.
    dec = f"IIf({v('Yes')}, {v('Dec')}, 0)"
    nothing = f"IIf({v('Yes')}, Nothing, 1)"
    rows += [Row("IIf(True, Dec, 0) * 100", f"={dec} * 100"), Row("IIf(True, Dec, 0) + 1", f"={dec} + 1"),
             Row("IIf(True, Dec, 0) & |", f'={dec} & "|"'), Row("CStr(IIf(True, Dec, 0))", f"=CStr({dec})"),
             Row("IIf(True, Nothing, 1) * 100", f"={nothing} * 100"), Row("IIf(True, Nothing, 1) + 1", f"={nothing} + 1"),
             Row("IIf(True, Nothing, 1) & |", f'={nothing} & "|"'), Row("CStr(IIf(True, Nothing, 1)) & |",
                                                                          f'=CStr({nothing}) & "|"'),
             Row("CStr(IIf(True, Yes, No))", f"=CStr(IIf({v('Yes')}, {v('Yes')}, {v('No')}))"),
             Row("IIf(False, 1, IIf(True, 2, 3))", f"=IIf({v('No')}, 1, IIf({v('Yes')}, 2, 3))"),
             Row("IIf(IIf(True, False, True), 1, 2)", f"=IIf(IIf({v('Yes')}, {v('No')}, {v('Yes')}), 1, 2)"),
             Row("IIf(True, Dec, 0) f2 nl-NL", f"={dec}", NL),
             Row("IIf(True, Dec, 0) * 100 f2 nl-NL", f"={dec} * 100", NL)]
    # The type of the condition.
    for label, field in (("Int32 0", "IntZero"), ("Int32 1", "IntOne"), ("Int32 -1", "IntMinusOne"),
                         ("Int32 2", "IntTwo"), ("Decimal 0.5", "DecHalf"), ("Double 0.5", "DblHalf"),
                         ("Decimal 0.00", "DecZero"), ("String True", "TextTrue"), ("String abc", "Text"),
                         ("String 12", "TextNumber"), ("String 0", "TextZero"), ("String empty", "TextEmpty"),
                         ("null Decimal", "DecNull"), ("null String", "TextNull"), ("null Boolean", "BoolNull"),
                         ("DateTime", "Date")):
        rows.append(Row(f"IIf({label}, yes, no)", f'=IIf({v(field)}, "yes", "no")'))
    # A comparison as Hidden and as a value.
    for label, expression in (("DecZero = IntZero", f"={v('DecZero')} = {v('IntZero')}"),
                              ("Text = TextUpper", f"={v('Text')} = {v('TextUpper')}"),
                              ("IIf(True, True, False)", f"=IIf({v('Yes')}, {v('Yes')}, {v('No')})")):
        rows.append(Row(f"{label} as a value", expression))
        rows.append(Row(f"shown unless Hidden {label}", "shown", hidden=expression))
    return rows


def nothing_rows():
    """`Nothing` beside fields (no constant expression): a null field against the constant."""
    rows = []
    for label, field in (("null Decimal", "DecNull"), ("null Int32", "IntNull"), ("null String", "TextNull"),
                         ("null DateTime", "DateNull"), ("null Boolean", "BoolNull"), ("Decimal 0.00", "DecZero"),
                         ("Int32 0", "IntZero"), ("Double 0", "DblZero"), ("String empty", "TextEmpty"),
                         ("String abc", "Text"), ("Boolean false", "No"), ("DateTime", "Date")):
        rows.append(Row(f"{label} = Nothing", f"={v(field)} = Nothing"))
    rows += [Row("Nothing * DecSeven", f"=Nothing * {v('DecSeven')}"), Row("Nothing + DecSeven", f"=Nothing + {v('DecSeven')}"),
             Row("DecSeven / Nothing", f"={v('DecSeven')} / Nothing"), Row("IntSeven / Nothing", f"={v('IntSeven')} / Nothing"),
             Row("DblSeven / Nothing", f"={v('DblSeven')} / Nothing"), Row("Nothing - DecSeven", f"=Nothing - {v('DecSeven')}"),
             Row("Nothing & Text", f"=Nothing & {v('Text')}"), Row("DecNull * 100", f"={v('DecNull')} * 100"),
             Row("DecNull * 100 f2 nl-NL", f"={v('DecNull')} * 100", NL), Row("Nothing * DecSeven f2 nl-NL",
                                                                                f"=Nothing * {v('DecSeven')}", NL),
             Row("IIf(DecNull = 0, Nothing, 1)", f"=IIf({v('DecNull')} = 0, Nothing, 1)"),
             Row("IIf(DecNull = Nothing, 1, 2)", f"=IIf({v('DecNull')} = Nothing, 1, 2)")]
    return rows


def constant_rows():
    """Expressions of constants only (`Nothing`, numbers, strings): the definition compiles them."""
    rows = []
    for fmt in FORMATS:
        rows.append(Row(f"Nothing {fmt or 'no Format'}", "=Nothing", {"Format": fmt} if fmt else None))
    rows += [Row("Nothing f2 nl-NL", "=Nothing", NL), Row("Nothing & |", '=Nothing & "|"')]
    for expression in ("Nothing * 100", "Nothing + 1", "1 / Nothing", "Nothing - Nothing", "Nothing = 0", 'Nothing = ""',
                       "Nothing = Nothing", "True Or True", "True Or False", "False Or True", "False Or False", "1 Or 2",
                       "Nothing Or True", "Nothing Or False", "0 = 0 Or 1 = 0", "1 = 0 Or 0 = 0", "2 Or 1 = 1",
                       "1 = 1 Or 2", "1 + 1 = 2 Or False", "1 & 2 Or 1"):
        rows.append(Row(expression, "=" + expression))
    for label, condition in (("0", "0"), ("1", "1"), ("-1", "0 - 1"), ("2", "2"), ('"True"', '"True"'),
                             ('"abc"', '"abc"'), ("Nothing", "Nothing")):
        rows.append(Row(f"IIf({label}, yes, no)", f'=IIf({condition}, "yes", "no")'))
    rows += [Row("IIf(1 = 1, Nothing, 1) & |", '=IIf(1 = 1, Nothing, 1) & "|"'),
             Row("True Or False f2 nl-NL", "=True Or False", NL), Row("1 Or 2 f2 nl-NL", "=1 Or 2", NL)]
    return rows


def compare_or_rows():
    rows = []
    pairs = (("DecZero = IntZero", "DecZero", "IntZero"), ("DblZero = IntZero", "DblZero", "IntZero"),
             ("DecZero = DblZero", "DecZero", "DblZero"), ("DecSeven = IntSeven", "DecSeven", "IntSeven"),
             ("DecSeven = IntZero", "DecSeven", "IntZero"), ("Text = TextUpper", "Text", "TextUpper"),
             ("Text = Text", "Text", "Text"), ("Date = Date", "Date", "Date"), ("TextNumber = IntTwelve", "TextNumber", "IntTwelve"),
             ("Text = IntZero", "Text", "IntZero"))
    for label, a, b in pairs:
        rows.append(Row(label, f"={v(a)} = {v(b)}"))
    for label, a, b in pairs[:2]:
        rows.append(Row(f"{label} f2 nl-NL", f"={v(a)} = {v(b)}", NL))
        rows.append(Row(f"{label} Language nl-NL", f"={v(a)} = {v(b)}", {"Language": "nl-NL"}))
    for a in ("Yes", "No"):
        for b in ("Yes", "No"):
            rows.append(Row(f"{a} Or {b}", f"={v(a)} Or {v(b)}"))
    rows += [Row("Yes Or No Language nl-NL", f"={v('Yes')} Or {v('No')}", {"Language": "nl-NL"}),
             Row("No Or No Language nl-NL", f"={v('No')} Or {v('No')}", {"Language": "nl-NL"}),
             Row("IntOne Or IntTwo", f"={v('IntOne')} Or {v('IntTwo')}"),
             Row("IntOne Or IntTwo f2 nl-NL", f"={v('IntOne')} Or {v('IntTwo')}", NL),
             Row("IntTwelve Or IntThree", f"={v('IntTwelve')} Or {v('IntThree')}"),
             Row("DecThree Or IntTwelve", f"={v('DecThree')} Or {v('IntTwelve')}"),
             Row("Nothing Or Yes", f"=Nothing Or {v('Yes')}"), Row("Nothing Or No", f"=Nothing Or {v('No')}"),
             Row("BoolNull Or No", f"={v('BoolNull')} Or {v('No')}"), Row("BoolNull Or Yes", f"={v('BoolNull')} Or {v('Yes')}"),
             Row("IntNull Or IntTwo", f"={v('IntNull')} Or {v('IntTwo')}"),
             Row("Yes Or IntTwo", f"={v('Yes')} Or {v('IntTwo')}"), Row("No Or IntTwo", f"={v('No')} Or {v('IntTwo')}"),
             Row("Yes Or (Text + 7 = 0)", f"={v('Yes')} Or ({v('Text')} + 7 = 0)"),
             Row("(Text + 7 = 0) Or Yes", f"=({v('Text')} + 7 = 0) Or {v('Yes')}"),
             Row("Yes Or Text", f"={v('Yes')} Or {v('Text')}"), Row("Yes Or TextTrue", f"={v('Yes')} Or {v('TextTrue')}"),
             Row("No Or TextNumber", f"={v('No')} Or {v('TextNumber')}"),
             Row("Yes Or DecSeven / DecZero", f"={v('Yes')} Or {v('DecSeven')} / {v('DecZero')}"),
             # Precedence, without brackets.
             Row("IntZero = 0 Or IntOne = 0", f"={v('IntZero')} = 0 Or {v('IntOne')} = 0"),
             Row("IntOne = 0 Or IntZero = 0", f"={v('IntOne')} = 0 Or {v('IntZero')} = 0"),
             Row("IntOne = 0 Or IntTwo = 0", f"={v('IntOne')} = 0 Or {v('IntTwo')} = 0"),
             Row("IntTwo Or IntOne = 1", f"={v('IntTwo')} Or {v('IntOne')} = 1"),
             Row("IntOne = 1 Or IntTwo", f"={v('IntOne')} = 1 Or {v('IntTwo')}"),
             Row("IntOne + 1 = 2 Or No", f"={v('IntOne')} + 1 = 2 Or {v('No')}"),
             Row("IntOne Or IntTwo + 4", f"={v('IntOne')} Or {v('IntTwo')} + 4"),
             Row("IntOne Or IntTwo * 4", f"={v('IntOne')} Or {v('IntTwo')} * 4"),
             Row("IntOne & IntTwo Or IntOne", f"={v('IntOne')} & {v('IntTwo')} Or {v('IntOne')}"),
             Row("IntOne Or IntTwo & |", f'={v("IntOne")} Or {v("IntTwo")} & "|"'),
             Row("Not No Or No", f"=Not {v('No')} Or {v('No')}"),
             Row("Not IntOne Or IntTwo", f"=Not {v('IntOne')} Or {v('IntTwo')}"),
             Row("IntSeven - IntSeven = 0 Or IntOne / IntZero = 0",
                 f"={v('IntSeven')} - {v('IntSeven')} = 0 Or {v('IntOne')} / {v('IntZero')} = 0"),
             Row("Sum(A, DecZero) = 0 Or Sum(A, DecSome) = 0",
                 f"={sums('A', 'DecZero')} = 0 Or {sums('A', 'DecSome')} = 0"),
             Row("Sum(A, DecSome) = 0 Or Sum(A, DecOther) = 0",
                 f"={sums('A', 'DecSome')} = 0 Or {sums('A', 'DecOther')} = 0")]
    return rows


def in_sum_rows():
    rows = []
    for scope in ("DecZero", "DecSome", "IntZero"):
        rows.append(Row(f"Sum(IIf(A = 0, 1, A), {scope})", f'=Sum(IIf(Fields!A.Value = 0, 1, Fields!A.Value), "{scope}")'))
    return rows


# Later cases with data of their own; the data of the cases above is unchanged.
POINTS = {"DecPointThree": ("Decimal", "0.3"), "DblPointOne": ("Double", 0.1), "DblPointTwo": ("Double", 0.2),
          "DblPointThree": ("Double", 0.3), "DateMin": ("DateTime", "0001-01-01T00:00:00")}
POINT_DATA = {"Points": {"fields": {name: kind for name, (kind, _) in POINTS.items()},
                         "rows": [{name: value for name, (_, value) in POINTS.items()}]}}
NULLS = ("DecNull", "IntNull", "DblNull", "TextNull", "DateNull", "BoolNull")

# Precedence: (expression, the reading the rule gives, the other reading); the two readings print different texts.
PRECEDENCE = (
    ("1 + 2 & 3", "(1 + 2) & 3", "1 + (2 & 3)"), ("2 * 3 & 4", "(2 * 3) & 4", "2 * (3 & 4)"),
    ("1 + 1 = 2", "(1 + 1) = 2", "1 + (1 = 2)"), ("2 * 3 = 6", "(2 * 3) = 6", "2 * (3 = 6)"),
    ("1 & 2 = 12", "(1 & 2) = 12", "1 & (2 = 12)"), ('"a" & "b" = "ab"', '("a" & "b") = "ab"', '"a" & ("b" = "ab")'),
    ("Not 0 = 1", "Not (0 = 1)", "(Not 0) = 1"), ("Not 1 = 2", "Not (1 = 2)", "(Not 1) = 2"),
    ("Not 1 Or 2", "(Not 1) Or 2", "Not (1 Or 2)"), ("Not 0 Or 1", "(Not 0) Or 1", "Not (0 Or 1)"),
    ("Not True Or True", "(Not True) Or True", "Not (True Or True)"),
    ("0 = 1 Or 1", "(0 = 1) Or 1", "0 = (1 Or 1)"), ("2 Or 0 = 1", "2 Or (0 = 1)", "(2 Or 0) = 1"),
    ("1 & 2 Or 4", "(1 & 2) Or 4", "1 & (2 Or 4)"), ("2 Or 1 & 4", "2 Or (1 & 4)", "(2 Or 1) & 4"),
    ("2 Or 1 + 1", "2 Or (1 + 1)", "(2 Or 1) + 1"), ("3 * 2 Or 1", "(3 * 2) Or 1", "3 * (2 Or 1)"),
)
# The same with fields: (label, expression of Values fields, its bracketed reading, the other reading).
PRECEDENCE_FIELDS = (
    ("IntOne + IntTwo & IntThree", "{IntOne} + {IntTwo} & {IntThree}"),
    ("IntOne & IntTwo = IntTwelve", "{IntOne} & {IntTwo} = {IntTwelve}"),
    ("Not IntZero = IntOne", "Not {IntZero} = {IntOne}"),
    ("Not IntZero Or IntOne", "Not {IntZero} Or {IntOne}"),
)
STRING_OR = ('"12" Or 1', '1 Or "12"', '"0" Or 1', '"12" Or "3"', '"True" Or 1', 'True Or "abc"', '"abc" Or True',
             '"0" Or False', 'False Or "0"', '"12" Or False', '"True" Or False', '"False" Or True')


def fields(text):
    return "=" + re.sub(r"\{(\w+)\}", lambda match: v(match.group(1)), text)


def rule_rows():
    rows = []
    # A null or Nothing against a Boolean (true and false), in both orders; against a DateTime and its minimum.
    for b in ("Yes", "No"):
        for n in NULLS:
            rows.append(Row(f"{n} = {b}", f"={v(n)} = {v(b)}"))
            rows.append(Row(f"{b} = {n}", f"={v(b)} = {v(n)}"))
        rows.append(Row(f"Nothing = {b}", f"=Nothing = {v(b)}"))
        rows.append(Row(f"{b} = Nothing", f"={v(b)} = Nothing"))
    for b in ("True", "False"):
        rows.append(Row(f"Nothing = {b} (constants)", f"=Nothing = {b}"))
        rows.append(Row(f"{b} = Nothing (constants)", f"={b} = Nothing"))
    for n in ("DateNull", "DecNull"):
        for d in ("Date", "DateMin"):
            source = "Points" if d == "DateMin" else "Values"
            rows.append(Row(f"{n} = {d}", f"={v(n)} = {data.first(d, source)}"))
            rows.append(Row(f"{d} = {n}", f"={data.first(d, source)} = {v(n)}"))
    rows.append(Row("Nothing = DateMin", f"=Nothing = {data.first('DateMin', 'Points')}"))
    rows.append(Row("DateMin itself", f"={data.first('DateMin', 'Points')}"))
    # Precedence: each pair of neighbouring operators by expressions whose two readings print differently.
    for expression, rule, other in PRECEDENCE:
        rows.append(Row(expression, "=" + expression))
        rows.append(Row(f"{expression} as {rule}", "=" + rule))
        rows.append(Row(f"{expression} as {other}", "=" + other))
    for label, expression in PRECEDENCE_FIELDS:
        rows.append(Row(label, fields(expression)))
    # A string operand of Or beside a Boolean, a number and a string.
    for expression in STRING_OR:
        rows.append(Row(expression, "=" + expression))
    rows += [Row("TextNumber Or IntOne", f"={v('TextNumber')} Or {v('IntOne')}"),
             Row("TextZero Or No", f"={v('TextZero')} Or {v('No')}"),
             Row("TextNumber Or Yes", f"={v('TextNumber')} Or {v('Yes')}")]
    # The type of Or on numbers: Format d prints a whole-number type and fails on a Decimal or a Double.
    for label, expression in (("1 Or 2", "1 Or 2"), ("DecThree Or IntTwelve", f"{v('DecThree')} Or {v('IntTwelve')}"),
                              ('"12" Or 1', '"12" Or 1'), ("DecSeven", v("DecSeven")), ("DblSeven", v("DblSeven"))):
        rows.append(Row(f"{label} d", "=" + expression, {"Format": "d"}))
        rows.append(Row(f"({label}) / 7", f"=({expression}) / 7"))
    # The condition: nulls of the other types.
    for n in ("IntNull", "DblNull", "DateNull"):
        rows.append(Row(f"IIf({n}, yes, no)", f'=IIf({v(n)}, "yes", "no")'))
    # Decimal against Double away from zero.
    p = {name: data.first(name, "Points") for name in POINTS}
    rows += [Row("DecPointThree = DblPointOne + DblPointTwo", f"={p['DecPointThree']} = {p['DblPointOne']} + {p['DblPointTwo']}"),
             Row("DblPointOne + DblPointTwo = DecPointThree", f"={p['DblPointOne']} + {p['DblPointTwo']} = {p['DecPointThree']}"),
             Row("DecPointThree = DblPointThree", f"={p['DecPointThree']} = {p['DblPointThree']}"),
             Row("DblPointOne + DblPointTwo = DblPointThree", f"={p['DblPointOne']} + {p['DblPointTwo']} = {p['DblPointThree']}"),
             Row("DblPointOne + DblPointTwo", f"={p['DblPointOne']} + {p['DblPointTwo']}"),
             Row("DecHalf = DblHalf", f"={v('DecHalf')} = {v('DblHalf')}")]
    # Nothing in both branches; a Decimal and Nothing as branches, taken either way, under each Format.
    for condition in ("True", "False"):
        rows.append(Row(f"IIf({condition}, Nothing, Nothing) f2", f"=IIf({v('Yes' if condition == 'True' else 'No')}, Nothing, Nothing)",
                        {"Format": "f2"}))
        rows.append(Row(f"IIf({condition}, Nothing, Nothing) & |",
                        f'=IIf({v("Yes" if condition == "True" else "No")}, Nothing, Nothing) & "|"'))
    for fmt in FORMATS:
        style = {"Format": fmt} if fmt else None
        for condition, field in (("True", "Yes"), ("False", "No")):
            rows.append(Row(f"{fmt or 'no Format'} IIf({condition}, Dec, Nothing)", f"=IIf({v(field)}, {v('Dec')}, Nothing)", style))
            rows.append(Row(f"{fmt or 'no Format'} IIf({condition}, Nothing, Dec)", f"=IIf({v(field)}, Nothing, {v('Dec')})", style))
    return rows


# Sum over IIf whose rows give different types: Decimal, Double and Int32 rows of which one is zero.
PART_SHAPE = (0, 2)
PART_DATA = {f"{prefix}Part": {"fields": {"A": kind}, "rows": [{"A": typed(kind, a)} for a in PART_SHAPE]}
             for prefix, kind in KINDS.items()}
SUM_FORMS = (("IIf(A = 0, 1, A)", "IIf(Fields!A.Value = 0, 1, Fields!A.Value)"),
             ("IIf(A = 0, A + 1, A)", "IIf(Fields!A.Value = 0, Fields!A.Value + 1, Fields!A.Value)"),
             ("IIf(A = 0, Nothing, A)", "IIf(Fields!A.Value = 0, Nothing, Fields!A.Value)"),
             ("IIf(A = 0, 0, A)", "IIf(Fields!A.Value = 0, 0, Fields!A.Value)"),
             ("A", "Fields!A.Value"))


def sum_mixed_rows():
    rows = []
    for prefix in KINDS:
        for label, expression in SUM_FORMS:
            total = f'Sum({expression}, "{prefix}Part")'
            rows.append(Row(f"Sum({label}, {prefix}Part)", f"={total}"))
            rows.append(Row(f"Sum({label}, {prefix}Part) / 7", f"={total} / 7"))
            rows.append(Row(f"Sum({label}, {prefix}Part) f2 nl-NL", f"={total}", NL))
    return rows


# IIf in the detail row of a table: Decimal fields A and B per row, A zero, not zero and null.
TABLE_ROWS = (("first", "0.00", "5.00"), ("second", "4.00", "1.00"), ("third", None, "2.00"))
TABLE_DATA = {"Parts": {"fields": {"Name": "String", "A": "Decimal", "B": "Decimal"},
                        "rows": [{"Name": name, "A": a, "B": b} for name, a, b in TABLE_ROWS]}}
TABLE_DETAIL = (("IIf(A = 0, Nothing, B / A)", "=IIf(Fields!A.Value = 0, Nothing, Fields!B.Value / Fields!A.Value)"),
                ("B / IIf(A = 0, 1, A)", "=Fields!B.Value / IIf(Fields!A.Value = 0, 1, Fields!A.Value)"),
                ("IIf(A = 0, Nothing, A) & |", '=IIf(Fields!A.Value = 0, Nothing, Fields!A.Value) & "|"'),
                ("IIf(A = 0, 1, 2)", "=IIf(Fields!A.Value = 0, 1, 2)"))


def table_items():
    detail = [[f'=Fields!Name.Value & " {label}"', expression] for label, expression in TABLE_DETAIL]
    rows = [Row("a table over Parts below", "rows first, second, third")]
    return data.body_and_tables(rows, [lambda top: data.table("PartsTable", "Parts", top, detail=detail,
                                                              columns=(data.VALUE_LEFT, data.VALUE_WIDTH))])


RULE_CASES = {"data-iif-rules": rule_rows, "data-iif-sum-mixed": sum_mixed_rows}


CASES = {"data-iif-guards": guard_rows, "data-iif-branches": branch_rows, "data-iif-nothing": nothing_rows,
         "data-iif-constants": constant_rows, "data-iif-compare-or": compare_or_rows}
# Cases the reference refuses: name -> a fragment of the innermost message.
REFUSED = {}


def write(folder, name, rows, language=None, extra=None, items=None):
    items, bottom = items or data.column(rows)
    given = dict(VALUE_DATA, **GUARD_DATA, **(extra or {}))
    sets = {set_name: (spec["fields"], None) for set_name, spec in given.items()}
    data.write_definition(folder, name, data.report(items, bottom, sets, language=language))
    data.write_case(folder, name, name, data_sets=given, fails=REFUSED.get(name))


def main():
    folder = sys.argv[1] if len(sys.argv) > 1 else os.path.join(HERE, "cases")
    os.makedirs(folder, exist_ok=True)
    for name, build in CASES.items():
        for suffix, language in (("", None), ("-report-nl-nl", "nl-NL")):
            write(folder, name + suffix, build(), language)
    write(folder, "data-iif-in-sum", in_sum_rows())
    extra = dict(POINT_DATA, **PART_DATA, **TABLE_DATA)
    for name, build in RULE_CASES.items():
        write(folder, name, build(), extra=extra)
    write(folder, "data-iif-table", None, extra=extra, items=table_items())


if __name__ == "__main__":
    main()
