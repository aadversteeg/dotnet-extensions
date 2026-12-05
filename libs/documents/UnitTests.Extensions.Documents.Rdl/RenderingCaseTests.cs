using System.Globalization;
using System.IO;
using Ave.Extensions.Documents;
using Ave.Extensions.Documents.Fonts;
using Ave.Extensions.Documents.Rdl;
using Ave.Extensions.Documents.TestSupport;
using Xunit.Abstractions;

namespace UnitTests.Extensions.Documents.Rdl;

/// <summary>
/// Every reference case (tools/reference/reportviewer/cases) rendered by <see cref="RdlRendering.ToPages"/> with the
/// family's Lato files and compared with ReportViewer's print (<see cref="ReferencePrint"/>). Every case is in exactly one
/// state, written down in <see cref="States"/>: <c>equal</c> (no difference above <see cref="ReferencePrint.Tolerance"/>);
/// <c>listed</c> (a difference by rule that stays); <c>open</c> (not equal, not yet explained or waiting for a later job,
/// named in the reason), both held to the largest and the sum of their box differences and of their text differences
/// apart, and to the number of differences of each kind (<see cref="Held"/>); <c>refused</c> (the reference refuses the
/// case, or the engine refuses it by rule: the codes are held). A case in another state, or with other numbers, than the
/// table says fails, in either direction, so progress has to be written down. The drawing order is compared only
/// between things whose areas overlap: the order of things that do not overlap does not show on a page.
/// </summary>
public class RenderingCaseTests(ITestOutputHelper output)
{
    /// <summary>The states, one line per case: <c>case | state | what it is held to (<see cref="Held"/>) or the codes | reason</c>.</summary>
    internal const string States = """
        border-body | equal | 0
        border-body-right | equal | 0
        border-body-right-full | equal | 0
        border-rect-edges | equal | 0
        border-rect-edges-plain | equal | 0
        border-solid | equal | 0
        breaks-digits | listed | boxes 0 text 0; texts 1 | every line, box and clip is the print's (ReportViewerLineBreaking, the cut of OverflowWrap.Anywhere); left: the print reads the zero-width space of one box back as a character, where the engine draws nothing for it, so that box's text differs
        breaks-digits-no-break-hyphen | listed | boxes 0 text 0; texts 2 | Lato has no no-break hyphen: the reference measures and draws it as Lato's missing-glyph box (glyph 0, 1063 units, 5.315 pt), the engine with the hyphen's glyph as Chromium does (Shaper.StandIn), narrower, so its line holds one more character before the cut
        breaks-letters | listed | boxes 0 text 0; texts 1 | every line, box and clip is the print's (ReportViewerLineBreaking, the cut of OverflowWrap.Anywhere); left: the print reads the zero-width space of one box back as a character, where the engine draws nothing for it, so that box's text differs
        breaks-letters-no-break-hyphen | listed | boxes 0 text 0; texts 2 | Lato has no no-break hyphen: the reference measures and draws it as Lato's missing-glyph box (glyph 0, 1063 units, 5.315 pt), the engine with the hyphen's glyph as Chromium does (Shaper.StandIn), narrower, so its line holds one more character before the cut
        breaks-long-words | equal | 0
        breaks-soft-hyphen-widths | equal | 0
        breaks-space | listed | boxes 0 text 34.2/34.2 (0 34.2); texts 3 | every line, box and clip is the print's (ReportViewerLineBreaking: after the space); left: the print reads a zero-width space before a space back as a space, where the engine draws nothing for it, so that box's text differs and the comparison pairs it with the next box
        breaks-space-no-break-hyphen | equal | 0
        data-background-transparent | refused | Documents.Rdl.Invalid.Value | the reference refuses it (not a valid BackgroundColor); so does the reader
        data-body-aggregate | equal | 0
        data-body-field | equal | 0
        data-body-field-two | refused | Documents.Rdl.Invalid.Reference | the reference refuses it (without specifying a dataset aggregate); so does the reader
        data-boolean-arithmetic | refused | Documents.Rdl.Data.Expression | refused by rule: a value expression fails where the reference prints #Error
        data-boolean-arithmetic-report-nl-nl | refused | Documents.Rdl.Data.Expression | refused by rule: a value expression fails where the reference prints #Error
        data-case-folding | listed | boxes 80/640 (0 0 0 0) text 304.056/1135.8 (-0 -560.232); clips 20, texts 49 | the evaluator's known difference (EvaluationCaseTests, FilterFolding): an Equal filter on the key keeps other rows than the reference, which ignores case by the language's rules (Key = ß keeps ß, SS, ss there, ß here; Key = İ and Key = i keep i, I, İ there); the groups are equal in order and membership; the rows below move with it, their clips too
        data-case-folding-nl-nl | listed | boxes 80/640 (0 0 0 0) text 304.056/1135.8 (-0 -560.232); clips 20, texts 49 | the evaluator's known difference (EvaluationCaseTests, FilterFolding): an Equal filter on the key keeps other rows than the reference, which ignores case by the language's rules (Key = ß keeps ß, SS, ss there, ß here; Key = İ and Key = i keep i, I, İ there); the groups are equal in order and membership; the rows below move with it, their clips too
        data-case-folding-report-nl-nl | listed | boxes 80/640 (0 0 0 0) text 304.056/1135.8 (-0 -560.232); clips 20, texts 49 | the evaluator's known difference (EvaluationCaseTests, FilterFolding): an Equal filter on the key keeps other rows than the reference, which ignores case by the language's rules (Key = ß keeps ß, SS, ss there, ß here; Key = İ and Key = i keep i, I, İ there); the groups are equal in order and membership; the rows below move with it, their clips too
        data-case-folding-report-nl-nl-nl-nl | listed | boxes 80/640 (0 0 0 0) text 304.056/1135.8 (-0 -560.232); clips 20, texts 49 | the evaluator's known difference (EvaluationCaseTests, FilterFolding): an Equal filter on the key keeps other rows than the reference, which ignores case by the language's rules (Key = ß keeps ß, SS, ss there, ß here; Key = İ and Key = i keep i, I, İ there); the groups are equal in order and membership; the rows below move with it, their clips too
        data-case-folding-report-nl-nl-tr-tr | listed | boxes 80/640 (0 0 0 0) text 304.056/1135.8 (-0 -560.232); clips 20, texts 49 | the evaluator's known difference (EvaluationCaseTests, FilterFolding): an Equal filter on the key keeps other rows than the reference, which ignores case by the language's rules (Key = ß keeps ß, SS, ss there, ß here; Key = İ and Key = i keep i, I, İ there); the groups are equal in order and membership; the rows below move with it, their clips too
        data-case-folding-tr-tr | listed | boxes 80/640 (0 0 0 0) text 304.056/1135.8 (-0 -560.232); clips 20, texts 49 | the evaluator's known difference (EvaluationCaseTests, FilterFolding): an Equal filter on the key keeps other rows than the reference, which ignores case by the language's rules (Key = ß keeps ß, SS, ss there, ß here; Key = İ and Key = i keep i, I, İ there); the groups are equal in order and membership; the rows below move with it, their clips too
        data-constant-overflow | refused | Documents.Rdl.Invalid.Expression | the reference refuses it (BC30439); so does the reader
        data-currency-key-kinds | refused | Documents.Rdl.Data.Expression | refused by rule: a value expression fails where the reference prints #Error
        data-currency-key-kinds-report-nl-nl | refused | Documents.Rdl.Data.Expression | refused by rule: a value expression fails where the reference prints #Error
        data-dataset-missing | refused | Documents.Rdl.Data.DataSet | the reference refuses it (Cannot create a data reader for dataset); so does the reader
        data-date-operators | refused | Documents.Rdl.Data.Expression | refused by rule: a value expression fails where the reference prints #Error
        data-date-operators-report-nl-nl | refused | Documents.Rdl.Data.Expression | refused by rule: a value expression fails where the reference prints #Error
        data-date-prints | equal | 0
        data-date-prints-report-nl-nl | equal | 0
        data-decimal-overflow | refused | Documents.Rdl.Data.Expression | refused by rule: a value expression fails where the reference prints #Error
        data-decimal-overflow-report-nl-nl | refused | Documents.Rdl.Data.Expression | refused by rule: a value expression fails where the reference prints #Error
        data-decimal-sum-order | refused | Documents.Rdl.Data.Expression | refused by rule: a value expression fails where the reference prints #Error
        data-decimal-sum-order-report-nl-nl | refused | Documents.Rdl.Data.Expression | refused by rule: a value expression fails where the reference prints #Error
        data-decimal-sum-place | refused | Documents.Rdl.Data.Expression | refused by rule: a value expression fails where the reference prints #Error
        data-decimal-sum-rows | refused | Documents.Rdl.Data.Expression | refused by rule: a value expression fails where the reference prints #Error
        data-decimal-sum-rows-report-nl-nl | refused | Documents.Rdl.Data.Expression | refused by rule: a value expression fails where the reference prints #Error
        data-edges | equal | 0
        data-field-missing | equal | 0
        data-filter-constant-decimal | refused | Documents.Rdl.Invalid.Expression | the reference refuses it (Cannot compare data of types System.Decimal and System.String); so does the reader
        data-filter-constant-int32 | refused | Documents.Rdl.Invalid.Expression | the reference refuses it (Cannot compare data of types System.Int32 and System.String); so does the reader
        data-filter-constant-int64 | refused | Documents.Rdl.Invalid.Expression | the reference refuses it (Cannot compare data of types System.Int64 and System.String); so does the reader
        data-filter-constant-string | equal | 0
        data-filter-constant-text | equal | 0
        data-filter-dataset | equal | 0
        data-filter-decimal-integer | equal | 0
        data-filter-mismatch | refused | Documents.Rdl.Invalid.Expression | the reference refuses it (Cannot compare data of types); so does the reader
        data-filter-table | equal | 0
        data-format-dates-de-ch | equal | 0
        data-format-dates-en-us | equal | 0
        data-format-dates-nl-nl | equal | 0
        data-format-edges | equal | 0
        data-format-edges-report-nl-nl | equal | 0
        data-format-mismatch | equal | 0
        data-format-mismatch-report-nl-nl | equal | 0
        data-format-numbers-de-ch | equal | 0
        data-format-numbers-en-us | equal | 0
        data-format-numbers-nl-nl | equal | 0
        data-group-key-decimal-double | refused | Documents.Rdl.Invalid.Expression | the reference refuses it (Cannot compare data of types); so does the evaluator
        data-group-key-decimal-int32 | equal | 0
        data-group-key-decimal-int64 | equal | 0
        data-group-key-double-decimal | refused | Documents.Rdl.Invalid.Expression | the reference refuses it (Cannot compare data of types); so does the evaluator
        data-group-key-double-int32 | equal | 0
        data-group-key-double-int64 | refused | Documents.Rdl.Invalid.Expression | the reference refuses it (Cannot compare data of types); so does the evaluator
        data-group-key-int32-decimal | equal | 0
        data-group-key-int32-double | equal | 0
        data-group-key-int32-int64 | equal | 0
        data-group-key-int64-decimal | equal | 0
        data-group-key-int64-double | refused | Documents.Rdl.Invalid.Expression | the reference refuses it (Cannot compare data of types); so does the evaluator
        data-group-key-int64-int32 | equal | 0
        data-guessed-values | refused | Documents.Rdl.Data.Expression | refused by rule: a value expression fails where the reference prints #Error
        data-guessed-values-report-nl-nl | refused | Documents.Rdl.Data.Expression | refused by rule: a value expression fails where the reference prints #Error
        data-hidden-error | refused | Documents.Rdl.Invalid.Expression | the reference refuses it (The Hidden expression for the text box); so does the reader
        data-hidden-integer | refused | Documents.Rdl.Invalid.Expression | the reference refuses it (returned a data type that is not valid); so does the reader
        data-hidden-null | equal | 0
        data-language-report-en-us-de-ch | equal | 0
        data-language-report-en-us-en-us | equal | 0
        data-language-report-en-us-nl-nl | equal | 0
        data-language-report-nl-nl-de-ch | equal | 0
        data-language-report-nl-nl-en-us | equal | 0
        data-language-report-nl-nl-nl-nl | equal | 0
        data-language-report-none-de-ch | equal | 0
        data-language-report-none-en-us | equal | 0
        data-language-report-none-nl-nl | equal | 0
        data-lexical-leading | refused | Documents.Rdl.Unsupported.Expression | refused by rule, outside the reader's subset: The value of 'Value' has a tab or a line break before its '='
        data-lexical-spaces | refused | Documents.Rdl.Invalid.Expression | the reference refuses it (System.InvalidOperationException: processing); so does the reader
        data-not-kinds | refused | Documents.Rdl.Data.Expression | refused by rule: a value expression fails where the reference prints #Error
        data-not-kinds-report-nl-nl | refused | Documents.Rdl.Data.Expression | refused by rule: a value expression fails where the reference prints #Error
        data-null-decimal | refused | Documents.Rdl.Unsupported.Function | refused by rule, outside the reader's subset: The function or name 'TypeName' is outside the expression subset
        data-null-strings | refused | Documents.Rdl.Data.Expression | refused by rule: a value expression fails where the reference prints #Error
        data-null-strings-report-nl-nl | refused | Documents.Rdl.Data.Expression | refused by rule: a value expression fails where the reference prints #Error
        data-numeric-strings | refused | Documents.Rdl.Data.Expression | refused by rule: a value expression fails where the reference prints #Error
        data-numeric-strings-report-nl-nl | refused | Documents.Rdl.Data.Expression | refused by rule: a value expression fails where the reference prints #Error
        data-operators-en-us | refused | Documents.Rdl.Data.Expression | refused by rule: a value expression fails where the reference prints #Error
        data-operators-nl-nl | refused | Documents.Rdl.Data.Expression | refused by rule: a value expression fails where the reference prints #Error
        data-operators-report-nl-nl | refused | Documents.Rdl.Data.Expression | refused by rule: a value expression fails where the reference prints #Error
        data-parameter-integer-spaces | equal | 0
        data-parameter-missing | refused | Documents.Rdl.Data.Parameter | the reference refuses it (have not been specified); so does the reader
        data-parameter-nil-default | equal | 0
        data-parameter-not-blank-empty | refused | Documents.Rdl.Data.Parameter | the reference refuses it (have not been specified); so does the evaluator
        data-parameter-not-nullable-null | refused | Documents.Rdl.Data.Parameter | the reference refuses it (have not been specified); so does the evaluator
        data-parameter-undeclared | refused | Documents.Rdl.Data.Parameter | the reference refuses it (that is not defined in this report); so does the reader
        data-parameters | equal | 0
        data-row-hidden-error | refused | Documents.Rdl.Invalid.Expression | the reference refuses it (The Hidden expression for the tablix); so does the reader
        data-string-boolean | refused | Documents.Rdl.Data.Expression | refused by rule: a value expression fails where the reference prints #Error
        data-string-boolean-report-nl-nl | refused | Documents.Rdl.Data.Expression | refused by rule: a value expression fails where the reference prints #Error
        data-sum-kinds | refused | Documents.Rdl.Data.Expression | refused by rule: a value expression fails where the reference prints #Error
        data-sum-kinds-report-nl-nl | refused | Documents.Rdl.Data.Expression | refused by rule: a value expression fails where the reference prints #Error
        data-sum-overflow | equal | 0
        data-table-groups | refused | Documents.Rdl.Unsupported.Expression | refused by rule, outside the reader's subset: The scope 'ByKind' of Sum names a tablix or a group
        data-table-groups-subset | equal | 0
        data-table-scopes | refused | Documents.Rdl.Unsupported.Expression | refused by rule, outside the reader's subset: The scope 'Scoped' of Sum names a tablix or a group
        data-table-scopes-subset | refused | Documents.Rdl.Data.Expression | refused by rule: a value expression fails where the reference prints #Error
        data-visibility | equal | 0
        drift-10-alternate | open | boxes 0 text 0.072/0.072 (0 -0.072); texts 1 | the drift as the README gives it (GrowthDrift, 0.0001 mm per grown box): every box within the tolerance; 1 baseline(s) whose top lies near half a thousandth of an inch go to the other point of the grid by one thousandth (0.072 pt): the print's drift wobbles between 0.000283 and 0.000312 per box (README), which no constant follows
        drift-10-five | open | boxes 0 text 0.072/0.36 (0 -0.36); texts 5 | the drift as the README gives it (GrowthDrift, 0.0001 mm per grown box): every box within the tolerance; 5 baseline(s) whose top lies near half a thousandth of an inch go to the other point of the grid by one thousandth (0.072 pt): the print's drift wobbles between 0.000283 and 0.000312 per box (README), which no constant follows
        drift-10-none | open | boxes 0 text 0.072/0.072 (0 -0.072); texts 1 | the drift as the README gives it (GrowthDrift, 0.0001 mm per grown box): every box within the tolerance; 1 baseline(s) whose top lies near half a thousandth of an inch go to the other point of the grid by one thousandth (0.072 pt): the print's drift wobbles between 0.000283 and 0.000312 per box (README), which no constant follows
        drift-10-none-gap-0 | open | boxes 0 text 0.072/0.144 (0 -0.144); texts 2 | the drift as the README gives it (GrowthDrift, 0.0001 mm per grown box): every box within the tolerance; 2 baseline(s) whose top lies near half a thousandth of an inch go to the other point of the grid by one thousandth (0.072 pt): the print's drift wobbles between 0.000283 and 0.000312 per box (README), which no constant follows
        drift-10-none-gap-10-5 | equal | 0
        drift-10-two | open | boxes 0 text 0.073/0.292 (0 -0.292); texts 4 | the drift as the README gives it (GrowthDrift, 0.0001 mm per grown box): every box within the tolerance; 4 baseline(s) whose top lies near half a thousandth of an inch go to the other point of the grid by one thousandth (0.072 pt): the print's drift wobbles between 0.000283 and 0.000312 per box (README), which no constant follows
        drift-10-two-gap-0 | open | boxes 0 text 0.074/0.294 (0 -0.294); texts 4 | the drift as the README gives it (GrowthDrift, 0.0001 mm per grown box): every box within the tolerance; 4 baseline(s) whose top lies near half a thousandth of an inch go to the other point of the grid by one thousandth (0.072 pt): the print's drift wobbles between 0.000283 and 0.000312 per box (README), which no constant follows
        drift-10-two-gap-10-5 | equal | 0
        drift-14-alternate | open | boxes 0 text 0.073/0.073 (0 -0.073); texts 1 | the drift as the README gives it (GrowthDrift, 0.0001 mm per grown box): every box within the tolerance; 1 baseline(s) whose top lies near half a thousandth of an inch go to the other point of the grid by one thousandth (0.072 pt): the print's drift wobbles between 0.000283 and 0.000312 per box (README), which no constant follows
        drift-14-five | open | boxes 0 text 0.072/0.36 (0 -0.36); texts 5 | the drift as the README gives it (GrowthDrift, 0.0001 mm per grown box): every box within the tolerance; 5 baseline(s) whose top lies near half a thousandth of an inch go to the other point of the grid by one thousandth (0.072 pt): the print's drift wobbles between 0.000283 and 0.000312 per box (README), which no constant follows
        drift-14-none | equal | 0
        drift-14-two | open | boxes 0 text 0.073/0.289 (0 -0.289); texts 4 | the drift as the README gives it (GrowthDrift, 0.0001 mm per grown box): every box within the tolerance; 4 baseline(s) whose top lies near half a thousandth of an inch go to the other point of the grid by one thousandth (0.072 pt): the print's drift wobbles between 0.000283 and 0.000312 per box (README), which no constant follows
        drift-8-alternate | open | boxes 0 text 0.072/0.072 (0 -0.072); texts 1 | the drift as the README gives it (GrowthDrift, 0.0001 mm per grown box): every box within the tolerance; 1 baseline(s) whose top lies near half a thousandth of an inch go to the other point of the grid by one thousandth (0.072 pt): the print's drift wobbles between 0.000283 and 0.000312 per box (README), which no constant follows
        drift-8-five | open | boxes 0 text 0.073/0.361 (0 -0.361); texts 5 | the drift as the README gives it (GrowthDrift, 0.0001 mm per grown box): every box within the tolerance; 5 baseline(s) whose top lies near half a thousandth of an inch go to the other point of the grid by one thousandth (0.072 pt): the print's drift wobbles between 0.000283 and 0.000312 per box (README), which no constant follows
        drift-8-none | open | boxes 0 text 0.072/0.072 (0 -0.072); texts 1 | the drift as the README gives it (GrowthDrift, 0.0001 mm per grown box): every box within the tolerance; 1 baseline(s) whose top lies near half a thousandth of an inch go to the other point of the grid by one thousandth (0.072 pt): the print's drift wobbles between 0.000283 and 0.000312 per box (README), which no constant follows
        drift-8-two | open | boxes 0 text 0.073/0.145 (0 -0.145); texts 2 | the drift as the README gives it (GrowthDrift, 0.0001 mm per grown box): every box within the tolerance; 2 baseline(s) whose top lies near half a thousandth of an inch go to the other point of the grid by one thousandth (0.072 pt): the print's drift wobbles between 0.000283 and 0.000312 per box (README), which no constant follows
        drift-empty | equal | 0
        drift-fixed | equal | 0
        drift-list | equal | 0
        drift-page | equal | 0
        drift-rectangle | open | boxes 0 text 0.073/0.146 (0 -0.146); texts 2 | the drift as the README gives it (GrowthDrift, 0.0001 mm per grown box): every box within the tolerance; 2 baseline(s) whose top lies near half a thousandth of an inch go to the other point of the grid by one thousandth (0.072 pt): the print's drift wobbles between 0.000283 and 0.000312 per box (README), which no constant follows
        drift-reverse | open | boxes 0 text 0.072/0.072 (0 -0.072); texts 1 | the drift as the README gives it (GrowthDrift, 0.0001 mm per grown box): every box within the tolerance; 1 baseline(s) whose top lies near half a thousandth of an inch go to the other point of the grid by one thousandth (0.072 pt): the print's drift wobbles between 0.000283 and 0.000312 per box (README), which no constant follows
        drift-table | equal | 0
        drift-table-exact-rows | equal | 0
        drift-table-fixed-rows | open | boxes 0 text 0.072/0.648 (0 -0.648); texts 9 | rows that keep their designed height do not follow the single-precision sum (README, Between table rows): the print's tops first rise, then fall, where the sum falls steadily, so every row lies within 0.004 but 9 baselines go to the other point of the mil grid (0.072 pt); nothing is fitted to it
        drift-table-mixed-rows | equal | 0
        drift-table-offset | open | boxes 0 text 0.073/0.073 (0 -0.073); texts 1 | every row as the single-precision sum gives it (README, Between table rows); the item under the table, moved by the same sum in double precision, lies within the tolerance, but its baseline goes to the other point of the mil grid (0.073 pt)
        drift-table-one-grows | equal | 0
        drift-table-page-2 | equal | 0
        drift-table-tall-fixed | equal | 0
        drift-table-tall-rows | equal | 0
        drift-tall | equal | 0
        drift-two-columns | open | boxes 0 text 0.072/0.072 (0 -0.072); texts 1 | the drift as the README gives it (GrowthDrift, 0.0001 mm per grown box): every box within the tolerance; 1 baseline(s) whose top lies near half a thousandth of an inch go to the other point of the grid by one thousandth (0.072 pt): the print's drift wobbles between 0.000283 and 0.000312 per box (README), which no constant follows
        fill-colours | equal | 0
        image-sizing | listed | boxes 323/1258.104 (0 0 0 0) text 0; clips 7 | every image is equal in place and size; the print draws each image inside a clip, its box less its padding (measured in clips.txt), and every image lies inside its clip, so the clip cuts nothing; the engine draws no clip around an image
        layout-body-end-grow | equal | 0
        layout-body-end-grow-consume-false | equal | 0
        layout-body-end-hidden | equal | 0
        layout-body-end-plain | equal | 0
        layout-body-grow-free | equal | 0
        layout-body-grow-free-consume-false | equal | 0
        layout-body-hidden-right-item | equal | 0
        layout-body-last-grow | equal | 0
        layout-body-last-hidden | equal | 0
        layout-body-last-hidden-consume-false | equal | 0
        layout-empty-values | equal | 0
        layout-hidden-fixed-constant | equal | 0
        layout-hidden-fixed-expression | equal | 0
        layout-hidden-grow-constant | equal | 0
        layout-hidden-grow-expression | equal | 0
        layout-hidden-rectangle | equal | 0
        layout-hidden-rectangle-expression | equal | 0
        layout-hidden-tablix | equal | 0
        layout-hidden-tablix-expression | equal | 0
        layout-hidden-textbox | equal | 0
        layout-hidden-textbox-data-false | equal | 0
        layout-hidden-textbox-expression | equal | 0
        layout-hidden-textbox-false | equal | 0
        layout-hidden-textbox-true | equal | 0
        layout-list-hidden-right-item | equal | 0
        layout-push-above-fixed | equal | 0
        layout-push-above-fixed-passed | equal | 0
        layout-push-beside | equal | 0
        layout-push-chain | equal | 0
        layout-push-chain-pure | equal | 0
        layout-push-gap-0 | equal | 0
        layout-push-gap-3 | equal | 0
        layout-push-gap-37 | equal | 0
        layout-push-no-grow | equal | 0
        layout-push-other-column | equal | 0
        layout-push-overlap | equal | 0
        layout-push-partial | equal | 0
        layout-push-two-above | equal | 0
        layout-rect-beside | equal | 0
        layout-rect-children-push | equal | 0
        layout-rect-grow | equal | 0
        layout-rect-grow-consume-false | equal | 0
        layout-rect-hidden-child | equal | 0
        layout-rect-hidden-child-consume-false | equal | 0
        layout-rect-hidden-child-expression | equal | 0
        layout-rect-hidden-child-expression-consume-false | equal | 0
        layout-rect-hidden-last | equal | 0
        layout-rect-hidden-last-consume-false | equal | 0
        layout-rect-hidden-right | equal | 0
        layout-rect-hidden-right-consume-false | equal | 0
        layout-rect-hidden-right-item | equal | 0
        layout-rect-nested | equal | 0
        layout-rect-nested-consume-false | equal | 0
        layout-zero-height | equal | 0
        layout-zero-height-ties | equal | 0
        order-many-16-left | equal | 0
        order-many-16-left-reverse | equal | 0
        order-many-16-mixed | equal | 0
        order-many-16-mixed-zindex | equal | 0
        order-many-16-tie | equal | 0
        order-many-16-top | equal | 0
        order-many-16-top-reverse | equal | 0
        order-many-16-zindex-reverse | equal | 0
        order-many-16-zindex-tie | equal | 0
        order-many-17-left | equal | 0
        order-many-17-left-rect | equal | 0
        order-many-17-left-reverse | equal | 0
        order-many-17-mixed | equal | 0
        order-many-17-mixed-zindex | equal | 0
        order-many-17-step-00001mm | equal | 0
        order-many-17-step-0001pt | equal | 0
        order-many-17-step-001pt | equal | 0
        order-many-17-tie | equal | 0
        order-many-17-top | equal | 0
        order-many-17-top-reverse | equal | 0
        order-many-17-zindex-reverse | equal | 0
        order-many-17-zindex-tie | equal | 0
        order-many-20-kinds | equal | 0
        order-many-200-left | equal | 0
        order-many-200-left-reverse | equal | 0
        order-many-200-mixed | equal | 0
        order-many-200-mixed-zindex | equal | 0
        order-many-200-tie | equal | 0
        order-many-200-top | equal | 0
        order-many-200-top-reverse | equal | 0
        order-many-200-zindex-reverse | equal | 0
        order-many-200-zindex-tie | equal | 0
        order-many-40-left | equal | 0
        order-many-40-left-reverse | equal | 0
        order-many-40-mixed | equal | 0
        order-many-40-mixed-rect | equal | 0
        order-many-40-mixed-zindex | equal | 0
        order-many-40-tie | equal | 0
        order-many-40-top | equal | 0
        order-many-40-top-reverse | equal | 0
        order-many-40-zindex-reverse | equal | 0
        order-many-40-zindex-tie | equal | 0
        overlap-kinds | listed | boxes 42/84 (0 0 0 0) text 0; clips 2 | every image is equal in place and size; the print draws each image inside a clip, its box less its padding (measured in clips.txt), and every image lies inside its clip, so the clip cuts nothing; the engine draws no clip around an image
        overlap-order | equal | 0
        overlap-push | equal | 0
        page-body-grow-end | equal | 0
        page-body-grow-end-consume-false | equal | 0
        page-body-hair-0 | equal | 0
        page-body-hair-0.0005 | equal | 0
        page-body-hair-0.001 | equal | 0
        page-body-hair-0.002 | equal | 0
        page-body-hair-0.005 | equal | 0
        page-body-hair-0.01 | equal | 0
        page-body-hair-0.02 | equal | 0
        page-body-hair-0.028 | equal | 0
        page-body-hair-0.0283 | equal | 0
        page-body-hair-0.02834 | refused | Documents.Rdl.Unsupported.Layout | refused by rule (Aad's decision): a body wider than the page area by more than 0.01 mm (written sizes to five decimals, single-precision millimetres), which the reference prints on pages across
        page-body-hair-0.02835 | refused | Documents.Rdl.Unsupported.Layout | refused by rule (Aad's decision): a body wider than the page area by more than 0.01 mm (written sizes to five decimals, single-precision millimetres), which the reference prints on pages across
        page-body-hair-0.02836 | refused | Documents.Rdl.Unsupported.Layout | refused by rule (Aad's decision): a body wider than the page area by more than 0.01 mm (written sizes to five decimals, single-precision millimetres), which the reference prints on pages across
        page-body-hair-0.02838 | refused | Documents.Rdl.Unsupported.Layout | refused by rule (Aad's decision): a body wider than the page area by more than 0.01 mm (written sizes to five decimals, single-precision millimetres), which the reference prints on pages across
        page-body-hair-0.0284 | refused | Documents.Rdl.Unsupported.Layout | refused by rule (Aad's decision): a body wider than the page area, which the reference prints on pages across
        page-body-hair-0.0285 | refused | Documents.Rdl.Unsupported.Layout | refused by rule (Aad's decision): a body wider than the page area, which the reference prints on pages across
        page-body-hair-0.029 | refused | Documents.Rdl.Unsupported.Layout | refused by rule (Aad's decision): a body wider than the page area, which the reference prints on pages across
        page-body-hair-0.05 | refused | Documents.Rdl.Unsupported.Layout | refused by rule (Aad's decision): a body wider than the page area, which the reference prints on pages across
        page-body-hair-0.1 | refused | Documents.Rdl.Unsupported.Layout | refused by rule (Aad's decision): a body wider than the page area, which the reference prints on pages across
        page-body-hair-0.5 | refused | Documents.Rdl.Unsupported.Layout | refused by rule (Aad's decision): a body wider than the page area, which the reference prints on pages across
        page-body-hair-cm-18.00000 | equal | 0
        page-body-hair-cm-18.00004 | equal | 0
        page-body-hair-cm-18.00010 | equal | 0
        page-body-hair-cm-18.00050 | equal | 0
        page-body-hair-cm-18.00098 | equal | 0
        page-body-hair-cm-18.000995 | equal | 0
        page-body-hair-cm-18.00100 | equal | 0
        page-body-hair-cm-18.001001 | equal | 0
        page-body-hair-cm-18.001005 | equal | 0
        page-body-hair-cm-18.001006 | refused | Documents.Rdl.Unsupported.Layout | refused by rule (Aad's decision): a body wider than the page area by more than 0.01 mm (written sizes to five decimals, single-precision millimetres), which the reference prints on pages across
        page-body-hair-cm-18.001009 | refused | Documents.Rdl.Unsupported.Layout | refused by rule (Aad's decision): a body wider than the page area by more than 0.01 mm (written sizes to five decimals, single-precision millimetres), which the reference prints on pages across
        page-body-hair-cm-18.00102 | refused | Documents.Rdl.Unsupported.Layout | refused by rule (Aad's decision): a body wider than the page area, which the reference prints on pages across
        page-body-hair-cm-18.00110 | refused | Documents.Rdl.Unsupported.Layout | refused by rule (Aad's decision): a body wider than the page area, which the reference prints on pages across
        page-body-hair-cm-18.00200 | refused | Documents.Rdl.Unsupported.Layout | refused by rule (Aad's decision): a body wider than the page area, which the reference prints on pages across
        page-body-hair-cm-18.01000 | refused | Documents.Rdl.Unsupported.Layout | refused by rule (Aad's decision): a body wider than the page area, which the reference prints on pages across
        page-body-hair-item-0.001 | equal | 0
        page-body-hair-item-0.01 | equal | 0
        page-body-hair-item-0.028 | equal | 0
        page-body-hair-item-0.0283 | equal | 0
        page-body-hair-item-0.0284 | refused | Documents.Rdl.Unsupported.Layout | refused by rule (Aad's decision): an item whose right edge passes the page area by more than 0.01 mm, which the reference prints on pages across
        page-body-hair-item-0.0285 | refused | Documents.Rdl.Unsupported.Layout | refused by rule (Aad's decision): an item whose right edge passes the page area by more than 0.01 mm, which the reference prints on pages across
        page-body-hair-item-0.029 | refused | Documents.Rdl.Unsupported.Layout | refused by rule (Aad's decision): an item whose right edge passes the page area by more than 0.01 mm, which the reference prints on pages across
        page-body-hair-item-0.05 | refused | Documents.Rdl.Unsupported.Layout | refused by rule (Aad's decision): an item whose right edge passes the page area by more than 0.01 mm, which the reference prints on pages across
        page-body-hair-item-0.5 | refused | Documents.Rdl.Unsupported.Layout | refused by rule (Aad's decision): an item whose right edge passes the page area by more than 0.01 mm, which the reference prints on pages across
        page-body-hair-table-0.001 | equal | 0
        page-body-hair-table-0.01 | equal | 0
        page-body-hair-table-0.028 | equal | 0
        page-body-hair-table-0.0283 | equal | 0
        page-body-hair-table-0.0284 | refused | Documents.Rdl.Unsupported.Layout | refused by rule (Aad's decision): a table whose columns pass the page area by more than 0.01 mm, which the reference prints on pages across
        page-body-hair-table-0.0285 | refused | Documents.Rdl.Unsupported.Layout | refused by rule (Aad's decision): a table whose columns pass the page area by more than 0.01 mm, which the reference prints on pages across
        page-body-hair-table-0.029 | refused | Documents.Rdl.Unsupported.Layout | refused by rule (Aad's decision): a table whose columns pass the page area by more than 0.01 mm, which the reference prints on pages across
        page-body-hair-table-0.05 | refused | Documents.Rdl.Unsupported.Layout | refused by rule (Aad's decision): a table whose columns pass the page area by more than 0.01 mm, which the reference prints on pages across
        page-body-hair-table-0.5 | refused | Documents.Rdl.Unsupported.Layout | refused by rule (Aad's decision): a table whose columns pass the page area by more than 0.01 mm, which the reference prints on pages across
        page-body-space | equal | 0
        page-body-space-consume-false | equal | 0
        page-body-space-items | equal | 0
        page-body-space-items-consume-false | equal | 0
        page-body-sub-body-19.5 | refused | Documents.Rdl.Unsupported.Layout | the reference decides pages across by the body's right edge after its content moved it, with its own allowance (README, The page and the body); the engine still compares the written Width and refuses a body more than 0.01 mm past the page area; not built yet
        page-body-sub-body-19.5-consume-false | refused | Documents.Rdl.Unsupported.Layout | the reference decides pages across by the body's right edge after its content moved it, with its own allowance (README, The page and the body); the engine still compares the written Width and refuses a body more than 0.01 mm past the page area; not built yet
        page-body-sub-hair-19.00001 | refused | Documents.Rdl.Unsupported.Layout | the reference decides pages across by the body's right edge after its content moved it, with its own allowance (README, The page and the body); the engine still compares the written Width and refuses a body more than 0.01 mm past the page area; not built yet
        page-body-sub-hair-19.00002 | refused | Documents.Rdl.Unsupported.Layout | the reference decides pages across by the body's right edge after its content moved it, with its own allowance (README, The page and the body); the engine still compares the written Width and refuses a body more than 0.01 mm past the page area; not built yet
        page-body-sub-hair-19.00004 | refused | Documents.Rdl.Unsupported.Layout | the reference decides pages across by the body's right edge after its content moved it, with its own allowance (README, The page and the body); the engine still compares the written Width and refuses a body more than 0.01 mm past the page area; not built yet
        page-body-sub-hair-19.00010 | refused | Documents.Rdl.Unsupported.Layout | the reference decides pages across by the body's right edge after its content moved it, with its own allowance (README, The page and the body); the engine still compares the written Width and refuses a body more than 0.01 mm past the page area; not built yet
        page-body-sub-hair-19.00050 | refused | Documents.Rdl.Unsupported.Layout | the reference decides pages across by the body's right edge after its content moved it, with its own allowance (README, The page and the body); the engine still compares the written Width and refuses a body more than 0.01 mm past the page area; not built yet
        page-body-sub-hair-19.00098 | refused | Documents.Rdl.Unsupported.Layout | the reference decides pages across by the body's right edge after its content moved it, with its own allowance (README, The page and the body); the engine still compares the written Width and refuses a body more than 0.01 mm past the page area; not built yet
        page-body-sub-hair-19.000995 | refused | Documents.Rdl.Unsupported.Layout | the reference decides pages across by the body's right edge after its content moved it, with its own allowance (README, The page and the body); the engine still compares the written Width and refuses a body more than 0.01 mm past the page area; not built yet
        page-body-sub-hair-19.000997 | refused | Documents.Rdl.Unsupported.Layout | the reference decides pages across by the body's right edge after its content moved it, with its own allowance (README, The page and the body); the engine still compares the written Width and refuses a body more than 0.01 mm past the page area; not built yet
        page-body-sub-hair-19.000998 | refused | Documents.Rdl.Unsupported.Layout | the reference decides pages across by the body's right edge after its content moved it, with its own allowance (README, The page and the body); the engine still compares the written Width and refuses a body more than 0.01 mm past the page area; not built yet
        page-body-sub-hair-19.000999 | refused | Documents.Rdl.Unsupported.Layout | the reference decides pages across by the body's right edge after its content moved it, with its own allowance (README, The page and the body); the engine still compares the written Width and refuses a body more than 0.01 mm past the page area; not built yet
        page-body-sub-hair-19.00100 | refused | Documents.Rdl.Unsupported.Layout | the reference decides pages across by the body's right edge after its content moved it, with its own allowance (README, The page and the body); the engine still compares the written Width and refuses a body more than 0.01 mm past the page area; not built yet
        page-body-sub-hair-19.00102 | refused | Documents.Rdl.Unsupported.Layout | the reference decides pages across by the body's right edge after its content moved it, with its own allowance (README, The page and the body); the engine still compares the written Width and refuses a body more than 0.01 mm past the page area; not built yet
        page-body-sub-in-rect | refused | Documents.Rdl.Unsupported.Layout | the reference decides pages across by the body's right edge after its content moved it, with its own allowance (README, The page and the body); the engine still compares the written Width and refuses a body more than 0.01 mm past the page area; not built yet
        page-body-sub-in-rect-consume-false | refused | Documents.Rdl.Unsupported.Layout | the reference decides pages across by the body's right edge after its content moved it, with its own allowance (README, The page and the body); the engine still compares the written Width and refuses a body more than 0.01 mm past the page area; not built yet
        page-body-sub-item-narrow | refused | Documents.Rdl.Unsupported.Layout | the reference decides pages across by the body's right edge after its content moved it, with its own allowance (README, The page and the body); the engine still compares the written Width and refuses a body more than 0.01 mm past the page area; not built yet
        page-body-sub-item-narrow-consume-false | refused | Documents.Rdl.Unsupported.Layout | the reference decides pages across by the body's right edge after its content moved it, with its own allowance (README, The page and the body); the engine still compares the written Width and refuses a body more than 0.01 mm past the page area; not built yet
        page-body-sub-item-small | refused | Documents.Rdl.Unsupported.Layout | the reference decides pages across by the body's right edge after its content moved it, with its own allowance (README, The page and the body); the engine still compares the written Width and refuses a body more than 0.01 mm past the page area; not built yet
        page-body-sub-item-small-consume-false | refused | Documents.Rdl.Unsupported.Layout | the reference decides pages across by the body's right edge after its content moved it, with its own allowance (README, The page and the body); the engine still compares the written Width and refuses a body more than 0.01 mm past the page area; not built yet
        page-body-sub-narrows | refused | Documents.Rdl.Unsupported.Layout | the reference decides pages across by the body's right edge after its content moved it, with its own allowance (README, The page and the body); the engine still compares the written Width and refuses a body more than 0.01 mm past the page area; not built yet
        page-body-sub-narrows-consume-false | refused | Documents.Rdl.Unsupported.Layout | the reference decides pages across by the body's right edge after its content moved it, with its own allowance (README, The page and the body); the engine still compares the written Width and refuses a body more than 0.01 mm past the page area; not built yet
        page-body-sub-no-rows | refused | Documents.Rdl.Unsupported.Layout | the reference decides pages across by the body's right edge after its content moved it, with its own allowance (README, The page and the body); the engine still compares the written Width and refuses a body more than 0.01 mm past the page area; not built yet
        page-body-sub-no-rows-box | refused | Documents.Rdl.Unsupported.Layout | the reference decides pages across by the body's right edge after its content moved it, with its own allowance (README, The page and the body); the engine still compares the written Width and refuses a body more than 0.01 mm past the page area; not built yet
        page-body-sub-no-rows-consume-false | refused | Documents.Rdl.Unsupported.Layout | the reference decides pages across by the body's right edge after its content moved it, with its own allowance (README, The page and the body); the engine still compares the written Width and refuses a body more than 0.01 mm past the page area; not built yet
        page-body-sub-under-inside | refused | Documents.Rdl.Unsupported.Layout | the reference decides pages across by the body's right edge after its content moved it, with its own allowance (README, The page and the body); the engine still compares the written Width and refuses a body more than 0.01 mm past the page area; not built yet
        page-body-sub-under-inside-consume-false | refused | Documents.Rdl.Unsupported.Layout | the reference decides pages across by the body's right edge after its content moved it, with its own allowance (README, The page and the body); the engine still compares the written Width and refuses a body more than 0.01 mm past the page area; not built yet
        page-body-sub-under-outside | refused | Documents.Rdl.Unsupported.Layout | the reference decides pages across by the body's right edge after its content moved it, with its own allowance (README, The page and the body); the engine still compares the written Width and refuses a body more than 0.01 mm past the page area; not built yet
        page-body-sub-under-outside-consume-false | refused | Documents.Rdl.Unsupported.Layout | the reference decides pages across by the body's right edge after its content moved it, with its own allowance (README, The page and the body); the engine still compares the written Width and refuses a body more than 0.01 mm past the page area; not built yet
        page-body-wide-full | refused | Documents.Rdl.Unsupported.Layout | refused by rule (Aad's decision): a body wider than the page area, which the reference prints on pages across
        page-body-wide-hidden | refused | Documents.Rdl.Unsupported.Layout | the reference decides pages across by the body's right edge after its content moved it, with its own allowance (README, The page and the body); the engine still compares the written Width and refuses a body more than 0.01 mm past the page area; not built yet
        page-body-wide-hidden-consume-false | refused | Documents.Rdl.Unsupported.Layout | the reference decides pages across by the body's right edge after its content moved it, with its own allowance (README, The page and the body); the engine still compares the written Width and refuses a body more than 0.01 mm past the page area; not built yet
        page-body-wide-high | refused | Documents.Rdl.Unsupported.Layout | refused by rule (Aad's decision): a body wider than the page area, which the reference prints on pages across
        page-body-wide-line | refused | Documents.Rdl.Unsupported.Element | the reader refuses a line item (outside its subset); the reference decides pages across by the body's right edge after its content moved it (README, The page and the body), not built yet
        page-body-wide-line-consume-false | refused | Documents.Rdl.Unsupported.Element | the reader refuses a line item (outside its subset); the reference decides pages across by the body's right edge after its content moved it (README, The page and the body), not built yet
        page-body-wide-little | refused | Documents.Rdl.Unsupported.Layout | refused by rule (Aad's decision): a body wider than the page area, which the reference prints on pages across
        page-body-wide-rect | refused | Documents.Rdl.Unsupported.Layout | the reference decides pages across by the body's right edge after its content moved it, with its own allowance (README, The page and the body); the engine still compares the written Width and refuses a body more than 0.01 mm past the page area; not built yet
        page-body-wide-rect-consume-false | refused | Documents.Rdl.Unsupported.Layout | the reference decides pages across by the body's right edge after its content moved it, with its own allowance (README, The page and the body); the engine still compares the written Width and refuses a body more than 0.01 mm past the page area; not built yet
        page-body-wide-table | refused | Documents.Rdl.Unsupported.Layout | the reference decides pages across by the body's right edge after its content moved it, with its own allowance (README, The page and the body); the engine still compares the written Width and refuses a body more than 0.01 mm past the page area; not built yet
        page-body-wide-table-consume-false | refused | Documents.Rdl.Unsupported.Layout | the reference decides pages across by the body's right edge after its content moved it, with its own allowance (README, The page and the body); the engine still compares the written Width and refuses a body more than 0.01 mm past the page area; not built yet
        page-body-wide-text | refused | Documents.Rdl.Unsupported.Layout | the reference decides pages across by the body's right edge after its content moved it, with its own allowance (README, The page and the body); the engine still compares the written Width and refuses a body more than 0.01 mm past the page area; not built yet
        page-cell-grown | equal | 0
        page-cell-keep-all | equal | 0
        page-cell-keep-box | equal | 0
        page-cell-keep-box-none | equal | 0
        page-cell-keep-group | equal | 0
        page-cell-keep-group-none | equal | 0
        page-cell-keep-growth | equal | 0
        page-cell-keep-header | equal | 0
        page-cell-keep-header-after | equal | 0
        page-cell-keep-header-alone | equal | 0
        page-cell-keep-header-fits | equal | 0
        page-cell-keep-header-run | equal | 0
        page-cell-keep-header-run-alone | equal | 0
        page-cell-keep-limit-01 | equal | 0
        page-cell-keep-limit-02 | equal | 0
        page-cell-keep-limit-025 | equal | 0
        page-cell-keep-limit-027 | equal | 0
        page-cell-keep-limit-028 | equal | 0
        page-cell-keep-limit-0285 | equal | 0
        page-cell-keep-limit-029 | equal | 0
        page-cell-keep-limit-03 | equal | 0
        page-cell-keep-limit-035 | equal | 0
        page-cell-keep-limit-036 | equal | 0
        page-cell-keep-limit-04 | equal | 0
        page-cell-keep-limit-05 | equal | 0
        page-cell-keep-limit-1 | equal | 0
        page-cell-keep-limit-25 | equal | 0
        page-cell-keep-limit-h | equal | 0
        page-cell-keep-limit-over | equal | 0
        page-cell-keep-lines-eleven | equal | 0
        page-cell-keep-lines-ten | equal | 0
        page-cell-keep-list | equal | 0
        page-cell-keep-list-none | equal | 0
        page-cell-keep-none | equal | 0
        page-cell-keep-one | equal | 0
        page-cell-keep-other | equal | 0
        page-cell-keep-other-short | equal | 0
        page-cell-keep-pushed | equal | 0
        page-cell-keep-pushed-none | equal | 0
        page-cell-keep-tall | equal | 0
        page-free-below | equal | 0
        page-free-below-a4 | equal | 0
        page-free-cross | equal | 0
        page-free-cross-a4 | equal | 0
        page-free-cross-keep | equal | 0
        page-grow-cross | equal | 0
        page-grow-cross-keep | equal | 0
        page-grow-push | equal | 0
        page-grow-second | equal | 0
        page-hf-1 | equal | 0
        page-hf-3 | equal | 0
        page-hf-content | listed | boxes 73/146 (0 0 0 0) text 0; clips 2 | the header and footer are equal, the grown box cut at the header with its third line not drawn; the print draws the picture in the header's rectangle inside a clip, its box (measured in clips.txt), which cuts nothing; the engine draws no clip around an image (as image-sizing)
        page-hf-first-only-1 | equal | 0
        page-hf-flow | equal | 0
        page-hf-keep | equal | 0
        page-hf-last-only-1 | equal | 0
        page-hf-missing-1 | equal | 0
        page-hf-missing-3 | equal | 0
        page-hf-none-1 | equal | 0
        page-hf-none-2 | equal | 0
        page-hf-none-3 | equal | 0
        page-hf-push | equal | 0
        page-hf-push-at | equal | 0
        page-hf-push-edge | equal | 0
        page-hf-push-partial | equal | 0
        page-hf-push-to-36-38 | equal | 0
        page-hf-push-to-39-395 | equal | 0
        page-hf-push-to-399-3999 | equal | 0
        page-hf-push-to-3993-3996 | equal | 0
        page-hf-push-to-3995-3997 | equal | 0
        page-hf-push-to-39972-39975 | equal | 0
        page-hf-push-to-3998-39985 | equal | 0
        page-hf-split-2 | equal | 0
        page-hf-split-3 | equal | 0
        page-hf-swap-2 | equal | 0
        page-hf-swap-3 | equal | 0
        page-image-cell-cross | refused | Documents.Rdl.Unsupported.Element | refused by rule, outside the reader's subset: The element 'Image' in 'CellContents'
        page-image-cross | open | boxes 52/52 (0 0 0 0) text 0; clips 1 | the print clips a picture to its box on the page that draws it, which the engine does not draw (the image algorithm, as image-sizing); the places are equal
        page-image-list-cross | open | boxes 52/52 (0 0 0 0) text 0; clips 1 | as page-image-cross: the print's clip of the picture in the list's block is not drawn; the places are equal
        page-image-proportional-cross | open | boxes 52/52 (0 0 0 0) text 0; clips 1 | as page-image-cross: the print's clip of the picture is not drawn; the places are equal
        page-image-tall | open | boxes 180/360 (0 0 0 0) text 0; clips 2 | as page-image-cross: a picture higher than a page, stretched to its box of 80 x 180 pt and cut on both pages at the places of the print; only the print's clip of the picture is not drawn
        page-keep-beside | equal | 0
        page-keep-limit-h | equal | 0
        page-keep-limit-hf-018 | equal | 0
        page-keep-limit-hf-019 | equal | 0
        page-keep-limit-hf-02 | equal | 0
        page-keep-limit-hf-025 | equal | 0
        page-keep-limit-hf-028 | equal | 0
        page-keep-limit-hf-0285 | equal | 0
        page-keep-limit-hf-029 | equal | 0
        page-keep-limit-hf-h | equal | 0
        page-keep-limit-hf-over | equal | 0
        page-keep-limit-over | equal | 0
        page-keep-limit-rect-02 | equal | 0
        page-keep-limit-rect-025 | equal | 0
        page-keep-limit-rect-028 | equal | 0
        page-keep-limit-rect-0285 | equal | 0
        page-keep-limit-rect-029 | equal | 0
        page-keep-limit-rect-03 | equal | 0
        page-keep-limit-rect-035 | equal | 0
        page-keep-limit-rect-036 | equal | 0
        page-keep-limit-rect-04 | equal | 0
        page-keep-limit-tall-028 | equal | 0
        page-keep-limit-tall-0285 | equal | 0
        page-keep-limit-tall-029 | equal | 0
        page-keep-limit-tall-1 | equal | 0
        page-keep-limit-tall-14 | equal | 0
        page-keep-limit-tall-15 | equal | 0
        page-line-end | equal | 0
        page-line-end-fine | equal | 0
        page-list-blocks | equal | 0
        page-list-tall | equal | 0
        page-list-tall-keep-block | equal | 0
        page-list-tall-keep-member | equal | 0
        page-moved-beside | equal | 0
        page-no-grow-cut | equal | 0
        page-rect-below | equal | 0
        page-rect-cross | equal | 0
        page-rect-cross-consume-false | equal | 0
        page-rect-cross-keep | equal | 0
        page-rect-grow-end | equal | 0
        page-rect-grow-end-consume-false | equal | 0
        page-rect-tall | equal | 0
        page-rect-tall-keep | equal | 0
        page-row-beside | equal | 0
        page-rules | equal | 0
        page-side-cross | equal | 0
        page-side-cut | equal | 0
        page-table-footer-cross | equal | 0
        page-table-footer-cross-keep | equal | 0
        page-table-footer-start | equal | 0
        page-table-footer-start-keep | equal | 0
        page-table-group-between | equal | 0
        page-table-group-inside | equal | 0
        page-table-group-split | equal | 0
        page-table-grow | equal | 0
        page-table-header-both | equal | 0
        page-table-header-cross | equal | 0
        page-table-header-end | equal | 0
        page-table-header-end-keep | equal | 0
        page-table-header-first | refused | Documents.Rdl.Invalid.Value | a table over a page end: rows that split through their lines and the table per page are not built yet
        page-table-header-second | equal | 0
        page-table-header-tall | equal | 0
        page-table-header-tall-keep | equal | 0
        page-table-keep-details | equal | 0
        page-table-keep-details-cross | equal | 0
        page-table-keep-fits | equal | 0
        page-table-keep-tall | equal | 0
        page-table-rows | equal | 0
        page-tall-text | equal | 0
        page-tall-text-keep | equal | 0
        page-tall-text-long | listed | boxes 0.032/0.095 (0 0 0 -0.032) text 0.072/0.072 (0 -0.072); fills 1, clips 2, texts 1 | a box cut by three page ends: the print counts the second and third moves 4.008 and 3.952 where the rule gives 3.976 each (README), so the box and the item under it are 0.032 off; no known rule
        page-tall-text-low | listed | boxes 0.065/0.581 (0 0.097 0 0.291) text 0; fills 3, lines 6, clips 6 | a box cut by two page ends: the print is a few hundredths of a point off the line rule by no known rule (README, The page and the body: 292.888 where the rule gives 292.92); the engine follows the rule, every line where the print has it
        page-tall-text-low-keep | listed | boxes 0.065/0.581 (0 0.097 0 0.291) text 0; fills 3, lines 6, clips 6 | as page-tall-text-low (KeepTogether on a box higher than a page changes nothing): 292.888 where the rule gives 292.92
        page-zindex | equal | 0
        page-zindex-negative | refused | Documents.Rdl.Invalid.Value | the reference refuses it (The string '-1' is not a valid UInt32 value); so does the reader
        schema-2008-prints | equal | 0
        sub-body-across | equal | 0
        sub-body-across-narrow | equal | 0
        sub-body-border | equal | 0
        sub-body-double-border | equal | 0
        sub-body-empty | equal | 0
        sub-body-grid | equal | 0
        sub-body-grow | equal | 0
        sub-body-high | equal | 0
        sub-body-inner-border | equal | 0
        sub-body-no-rows | equal | 0
        sub-body-order | equal | 0
        sub-body-place | equal | 0
        sub-body-rows | equal | 0
        sub-body-wide | equal | 0
        sub-body-zindex | equal | 0
        sub-consume-hidden | equal | 0
        sub-consume-hidden-false | equal | 0
        sub-consume-inner-false | equal | 0
        sub-consume-parent-false | equal | 0
        sub-empty-cell | equal | 0
        sub-empty-cell-consume-false | equal | 0
        sub-empty-cell-rows | equal | 0
        sub-empty-cell-rows-consume-false | equal | 0
        sub-empty-list | equal | 0
        sub-empty-list-consume-false | equal | 0
        sub-empty-list-right | equal | 0
        sub-empty-list-right-consume-false | equal | 0
        sub-empty-list-rows | equal | 0
        sub-empty-list-rows-consume-false | equal | 0
        sub-empty-rect | equal | 0
        sub-empty-rect-consume-false | equal | 0
        sub-empty-rect-right | equal | 0
        sub-empty-rect-right-consume-false | equal | 0
        sub-empty-rect-right-two | equal | 0
        sub-empty-rect-right-two-consume-false | equal | 0
        sub-empty-rect-rows | equal | 0
        sub-empty-rect-rows-consume-false | equal | 0
        sub-empty-rect-under | equal | 0
        sub-empty-rect-under-consume-false | equal | 0
        sub-language | equal | 0
        sub-language-nested | equal | 0
        sub-language-none | equal | 0
        sub-list | equal | 0
        sub-list-consume-false | equal | 0
        sub-msg-cell | refused | Documents.Rdl.Data.Subreport | refused by rule: a subreport that cannot be shown is an error, where the reference prints a message in the item's box and goes on (a subreport name the data does not give, in a table cell)
        sub-msg-sizes | refused | Documents.Rdl.Data.Subreport | refused by rule: a subreport that cannot be shown is an error, where the reference prints a message in the item's box and goes on (here two subreport names the data does not give)
        sub-name-unknown | refused | Documents.Rdl.Data.Subreport | refused by rule: a subreport that cannot be shown is an error, where the reference prints a message in the item's box and goes on (a subreport name the data does not give)
        sub-nested | equal | 0
        sub-nodata-both-empty | equal | 0
        sub-nodata-first-empty | equal | 0
        sub-nodata-one-empty | equal | 0
        sub-nodata-static | equal | 0
        sub-nodata-unused | equal | 0
        sub-page-content-cross | equal | 0
        sub-page-content-cross-keep | equal | 0
        sub-page-cross | equal | 0
        sub-page-cross-keep | equal | 0
        sub-page-master | listed | boxes 160/205 (0 0 0 205) text 0; fills 2 | every difference lies below the body area, where the page clips it; what shows is equal: the reference draws the body of the subreport, which runs over three pages, on each page down to a height whose rule one case does not give (120, 243 and 288 high: to the last row its table shows on pages 1 and 3, 20 lower on page 2), the engine at its full height on every page (280, 288, 288)
        sub-page-own-small | equal | 0
        sub-page-rows | equal | 0
        sub-page-rows-keep | equal | 0
        sub-page-rows-keep-tall | listed | boxes 95.886/423.487 (0 47.943 0 279.658) text 0; fills 3, lines 3, clips 2 | every difference lies below the body area, where the page clips it; what shows is equal: the row whose instance (208 high) is higher than a page and splits as without KeepTogether is drawn on its first page 160.057 high in the reference (a page and its drift, a rule one case does not give), whole in the engine, with its cells, their lines and clip
        sub-page-tall | equal | 0
        sub-page-tall-cross | equal | 0
        sub-page-tall-cross-keep | equal | 0
        sub-page-tall-keep | equal | 0
        sub-page-wide | refused | Documents.Rdl.Unsupported.Layout | refused by rule: the subreport widens the body past the page less its margins, which needs pages across
        sub-param-default | equal | 0
        sub-param-missing | refused | Documents.Rdl.Data.Subreport | refused by rule: a subreport that cannot be shown is an error, where the reference prints a message in the item's box and goes on (a parameter declared without a default that the item does not pass)
        sub-param-undeclared | refused | Documents.Rdl.Data.Subreport | refused by rule: a subreport that cannot be shown is an error, where the reference prints a message in the item's box and goes on (a parameter the item passes that the subreport does not declare)
        sub-param-values | equal | 0
        sub-side-table-width | equal | 0
        sub-span-2-exact | equal | 0
        sub-span-2-last-widest | equal | 0
        sub-span-2-narrow | equal | 0
        sub-span-2-wide | equal | 0
        sub-span-3-last-middle | equal | 0
        sub-span-3-last-widest | equal | 0
        sub-span-3-wide | equal | 0
        sub-table-rows | equal | 0
        sub-table-rows-border | equal | 0
        sub-wide-cell | equal | 0
        sub-wide-cell-mixed | equal | 0
        sub-wide-list | equal | 0
        sub-wide-rect | equal | 0
        sub-wide-rect-apart | equal | 0
        sub-wide-rect-apart-consume-false | refused | Documents.Rdl.Unsupported.Layout | refused by rule: with ConsumeContainerWhitespace false the body widens by as much as the items right of the subreport move, past the page less its margins, which needs pages across (the reference prints a second page across)
        sub-wide-rect-consume-false | refused | Documents.Rdl.Unsupported.Layout | refused by rule: with ConsumeContainerWhitespace false the body widens by as much as the items right of the subreport move, past the page less its margins, which needs pages across (the reference prints a second page across)
        t1-width-10 | equal | 0
        t1-width-12 | equal | 0
        t1-width-14 | equal | 0
        t1-width-8 | equal | 0
        t1-width-9 | equal | 0
        t2-breaks | refused | Documents.Rdl.Unsupported.Function | refused by rule, outside the reader's subset: The function or name 'vbLf' is outside the expression subset
        t2-digits-8 | listed | boxes 0 text 995.328/1995.27 (0 507.46); texts 20 | a group of digits wider than its box is cut between digits as in the print (OverflowWrap.Anywhere); left: one box differs in its lines, both of two: the print draws '1234 5678 9012 ' / '3456', the engine '1234 5678 ' / '9012 3456', as digits keep their last group in narrower boxes by no known rule (README, Repeated glyphs: the fit test measures a digit narrower than its advance; verify.py); no box moves, and the other text differences come from the comparison pairing equal texts one box later
        t2-glyph-path | equal | 0
        t2-glyphs-8-1 | equal | 0
        t2-glyphs-8-2 | listed | boxes 31.825/1079.779 (0 0 0 0) text 447.12/3198.749 (0 2377.911); clips 110, texts 93 | the reference keeps the word in a narrower box; no rule known: two groups of sixteen W (and eight W, which wrap half a thousandth early) (verify.py); the boxes below move with it, their clips too; above its first exception box also the drift (README, The drift), not built: a growing box whose text needs its designed height or more grows to its text plus about 0.0001 mm (0.000283 pt) and moves what it pushes by that, the same at every size (t2-wrap-6: +0.050 pt after 172 grown boxes), so box tops and clips drift and a baseline that the drift carries across half a thousandth of an inch goes to the next point of the grid
        t2-glyphs-8-3 | listed | boxes 10.61/1984.755 (0 0 0 0) text 640.009/4496.963 (0 303.347); clips 198, texts 175 | every box has the lines of the print, but at an exact tie of the wrap rule (box S85, 'iiii iiii', content width 241.5 thousandths) the reference makes the box two lines high and draws one line in it, so every box below is one line lower; no rule known; above its first exception box also the drift (README, The drift), not built: a growing box whose text needs its designed height or more grows to its text plus about 0.0001 mm (0.000283 pt) and moves what it pushes by that, the same at every size (t2-wrap-6: +0.050 pt after 172 grown boxes), so box tops and clips drift and a baseline that the drift carries across half a thousandth of an inch goes to the next point of the grid
        t2-glyphs-8-4 | equal | 0
        t2-glyphs-8-5 | listed | boxes 954.746/24885.575 (0 0 0 0) text 1008.791/24842.362 (0 24726.728); clips 306, texts 279 | the reference keeps the word in a narrower box; no rule known: the digits 00 00, 0000 0000, 00000000 00000000 and 32 digits (verify.py); the boxes below move with it, their clips too; above its first exception box also the drift (README, The drift), not built: a growing box whose text needs its designed height or more grows to its text plus about 0.0001 mm (0.000283 pt) and moves what it pushes by that, the same at every size (t2-wrap-6: +0.050 pt after 172 grown boxes), so box tops and clips drift and a baseline that the drift carries across half a thousandth of an inch goes to the next point of the grid
        t2-size-10.0 | refused | Documents.Input.Invalid.PageSize | refused by rule: the page is higher than the document model allows (14400 pt), at the page size of the definition
        t2-size-10.5 | refused | Documents.Input.Invalid.PageSize | refused by rule: the page is higher than the document model allows (14400 pt), at the page size of the definition
        t2-size-11.0 | refused | Documents.Input.Invalid.PageSize | refused by rule: the page is higher than the document model allows (14400 pt), at the page size of the definition
        t2-size-11.5 | refused | Documents.Input.Invalid.PageSize | refused by rule: the page is higher than the document model allows (14400 pt), at the page size of the definition
        t2-size-12.0 | refused | Documents.Input.Invalid.PageSize | refused by rule: the page is higher than the document model allows (14400 pt), at the page size of the definition
        t2-size-12.5 | refused | Documents.Input.Invalid.PageSize | refused by rule: the page is higher than the document model allows (14400 pt), at the page size of the definition
        t2-size-13.0 | refused | Documents.Input.Invalid.PageSize | refused by rule: the page is higher than the document model allows (14400 pt), at the page size of the definition
        t2-size-13.5 | refused | Documents.Input.Invalid.PageSize | refused by rule: the page is higher than the document model allows (14400 pt), at the page size of the definition
        t2-size-14.0 | equal | 0
        t2-size-6.0 | refused | Documents.Input.Invalid.PageSize | refused by rule: the page is higher than the document model allows (14400 pt), at the page size of the definition
        t2-size-6.5 | refused | Documents.Input.Invalid.PageSize | refused by rule: the page is higher than the document model allows (14400 pt), at the page size of the definition
        t2-size-7.0 | refused | Documents.Input.Invalid.PageSize | refused by rule: the page is higher than the document model allows (14400 pt), at the page size of the definition
        t2-size-7.5 | refused | Documents.Input.Invalid.PageSize | refused by rule: the page is higher than the document model allows (14400 pt), at the page size of the definition
        t2-size-8.0 | refused | Documents.Input.Invalid.PageSize | refused by rule: the page is higher than the document model allows (14400 pt), at the page size of the definition
        t2-size-8.5 | refused | Documents.Input.Invalid.PageSize | refused by rule: the page is higher than the document model allows (14400 pt), at the page size of the definition
        t2-size-9.0 | refused | Documents.Input.Invalid.PageSize | refused by rule: the page is higher than the document model allows (14400 pt), at the page size of the definition
        t2-size-9.5 | refused | Documents.Input.Invalid.PageSize | refused by rule: the page is higher than the document model allows (14400 pt), at the page size of the definition
        t2-wrap-10 | equal | 0
        t2-wrap-12 | refused | Documents.Input.Invalid.PageSize | refused by rule: the page is higher than the document model allows (14400 pt), at the page size of the definition
        t2-wrap-14 | refused | Documents.Input.Invalid.PageSize | refused by rule: the page is higher than the document model allows (14400 pt), at the page size of the definition
        t2-wrap-6 | equal | 0
        t2-wrap-7 | listed | boxes 365.518/6403.96 (0 0 0 0) text 1696.392/57083.365 (0 54872.319); clips 346, texts 307 | the reference keeps the word in a narrower box; no rule known: all three sentences at 7 pt (verify.py); the boxes below move with it, their clips too; above its first exception box also the drift (README, The drift), not built: a growing box whose text needs its designed height or more grows to its text plus about 0.0001 mm (0.000283 pt) and moves what it pushes by that, the same at every size (t2-wrap-6: +0.050 pt after 172 grown boxes), so box tops and clips drift and a baseline that the drift carries across half a thousandth of an inch goes to the next point of the grid
        t2-wrap-7.5 | equal | 0
        t2-wrap-8 | listed | boxes 222.775/4222.521 (0 0 0 0) text 1050.697/42195.879 (0 41868.751); clips 328, texts 232 | the reference keeps the word in a narrower box; no rule known: all three sentences at 8 pt (verify.py); the boxes below move with it, their clips too
        t2-wrap-8.5 | listed | boxes 259.859/3836.776 (0 0 0 0) text 608.039/26630.82 (0 26630.82); clips 322, texts 287 | the reference keeps the word in a narrower box; no rule known: all three sentences at 8.5 pt (verify.py); the boxes below move with it, their clips too; above its first exception box also the drift (README, The drift), not built: a growing box whose text needs its designed height or more grows to its text plus about 0.0001 mm (0.000283 pt) and moves what it pushes by that, the same at every size (t2-wrap-6: +0.050 pt after 172 grown boxes), so box tops and clips drift and a baseline that the drift carries across half a thousandth of an inch goes to the next point of the grid
        t2-wrap-9 | equal | 0
        t2-wrap-sentences-8-1 | listed | boxes 243.99/3689.42 (0 0 0 0) text 1052.496/44960.834 (0 44815.066); clips 258, texts 232 | the reference keeps the word in a narrower box; no rule known: 'a b c d e g h k', 'minimum unknown' (verify.py); the boxes below move with it, their clips too; above its first exception box also the drift (README, The drift), not built: a growing box whose text needs its designed height or more grows to its text plus about 0.0001 mm (0.000283 pt) and moves what it pushes by that, the same at every size (t2-wrap-6: +0.050 pt after 172 grown boxes), so box tops and clips drift and a baseline that the drift carries across half a thousandth of an inch goes to the next point of the grid
        t2-wrap-sentences-8-2 | listed | boxes 742.579/12026.834 (0 0 0 0) text 998.351/52289.206 (0 52289.206); clips 254, texts 221 | the reference keeps the word in a narrower box; no rule known: 'AVAVAV WAVE AVAVAV', '1234 5678 9012 3456', 'Order 2026 08 15 sum 99', 'nnnn mmmm uuuu' (verify.py); the boxes below move with it, their clips too; above its first exception box also the drift (README, The drift), not built: a growing box whose text needs its designed height or more grows to its text plus about 0.0001 mm (0.000283 pt) and moves what it pushes by that, the same at every size (t2-wrap-6: +0.050 pt after 172 grown boxes), so box tops and clips drift and a baseline that the drift carries across half a thousandth of an inch goes to the next point of the grid
        t2-wrap-sentences-8-3 | listed | boxes 31.824/152.496 (0 0 0 0) text 121.823/852.761 (0 852.761); clips 20, texts 13 | the reference keeps the word in a narrower box; no rule known: 'WWWW MMMM' (verify.py); the boxes below move with it, their clips too
        t2-wrap-sentences-9-1 | equal | 0
        t2-wrap-sentences-9-2 | equal | 0
        t2-wrap-sentences-9-3 | listed | boxes 95.906/1786.131 (0 0 0 0) text 812.735/11564.674 (0 11564.674); clips 236, texts 207 | the reference keeps the word in a narrower box; no rule known: 'Wave To Ty Yo Va', 'WWWW MMMM' (verify.py); the boxes below move with it, their clips too
        t3-lines | equal | 0
        t4-box | refused | Documents.Rdl.Unsupported.Expression | refused by rule, outside the reader's subset: The literal '1234.5' is outside the expression subset: it takes whole numbers in decimal digits only
        t5-faces | refused | Documents.Font.NotFound | refused by rule: no bold italic face, none is synthesised (the reference slants the bold face)
        table-borders | equal | 0
        table-borders-plain | equal | 0
        table-cell-grown | equal | 0
        table-geometry | equal | 0
        table-geometry-small | equal | 0
        table-group | equal | 0
        table-grow | equal | 0
        table-hidden-rows | equal | 0
        table-hidden-whole-none | equal | 0
        table-hidden-whole-rows | equal | 0
        table-in-rectangle | equal | 0
        table-list | equal | 0
        table-repeat-0 | equal | 0
        table-repeat-1 | equal | 0
        table-repeat-4 | equal | 0
        table-spans | equal | 0
        text-align-general | equal | 0
        text-break-digit-space | listed | boxes 0 text 0.072/1.296 (-0.144 -0); texts 18 | pieces, their widths, the spaces after a number and the fit follow the rule (README, Lines of a value that holds a line break); 18 centred line starts lie one mil off, as the README lists them, by no rule found; nothing fitted
        text-break-digit-space-end-10 | equal | 0
        text-break-digit-space-end-8 | listed | boxes 0 text 2388.024/3305.376 (990 2292.768); texts 21 | pieces, places, the spaces after a number, the fit and the cuts follow the rule (README, Lines of a value that holds a line break); at 8 pt AB12CD3456 and 1234567890 are kept in boxes narrower than the sum of their pieces, by no stated rule (README, listed); nothing fitted
        text-break-digit-space-footer-8 | listed | boxes 0 text 832.032/3564.36 (400.032 2651.976); texts 26 | pieces, places, the spaces after a number, the fit and the cuts follow the rule (README, Lines of a value that holds a line break); at 8 pt AB12CD3456 and 1234567890 are kept in boxes narrower than the sum of their pieces, by no stated rule (README, listed); nothing fitted
        text-break-digit-space-header-8 | listed | boxes 0 text 832.032/3564.36 (400.032 2651.976); texts 26 | pieces, places, the spaces after a number, the fit and the cuts follow the rule (README, Lines of a value that holds a line break); at 8 pt AB12CD3456 and 1234567890 are kept in boxes narrower than the sum of their pieces, by no stated rule (README, listed); nothing fitted
        text-break-digit-space-places | equal | 0
        text-break-fit-10 | listed | boxes 0 text 2105.568/75738.096 (13941.648 -35276.688); texts 434 | the boxes after a line feed follow the rule (README, Lines of a value that holds a line break); the boxes without a break end their lines of digits as text-digit-space-* do, by no rule (README, Wrapping: digits at 10 pt), and texts paired after them differ with them; nothing fitted
        text-break-number-pieces | equal | 0
        text-break-pieces | equal | 0
        text-break-space-further | equal | 0
        text-digit-space | listed | boxes 10.552/1709.397 (0 0 0 0) text 389.232/2180.494 (172.584 -1560.066); clips 162, texts 183 | the spaces at every wrap follow the rule (README, A space at a wrap); a first line that ends in digits ends where no rule says (README, Wrapping: digits at 10 pt): the print wraps `on 15/03/2026 shipped` after `on`, so the boxes under it lie one line lower, and 2 starts lie one mil off (listed there); nothing fitted
        text-digit-space-end-10 | listed | boxes 0 text 290.952/2181.961 (-0 2109.241); texts 60 | the spaces at every wrap follow the rule (README, A space at a wrap); where the word that ends in digits stops fitting differs (README, Wrapping: the partial rule of whole-mil glyph advances gives these thresholds, but as the engine's fit it changes seven cases that are equal today, t2-wrap-6, -7.5, -9, -10, t2-size-14.0, t2-wrap-sentences-9-1, -9-2); nothing fitted
        text-digit-space-end-8 | listed | boxes 0 text 765.216/3698.352 (90 -3367.008); texts 39 | the spaces at every wrap follow the rule (README, A space at a wrap); where the word that ends in digits stops fitting differs (README, Wrapping: the partial rule of whole-mil glyph advances gives these thresholds, but as the engine's fit it changes seven cases that are equal today, t2-wrap-6, -7.5, -9, -10, t2-size-14.0, t2-wrap-sentences-9-1, -9-2); nothing fitted
        text-digit-space-footer-10 | listed | boxes 0 text 800.064/3899.952 (799.992 2800.008); texts 43 | the spaces at every wrap follow the rule (README, A space at a wrap); where the word that ends in digits stops fitting differs (README, Wrapping: the partial rule of whole-mil glyph advances gives these thresholds, but as the engine's fit it changes seven cases that are equal today, t2-wrap-6, -7.5, -9, -10, t2-size-14.0, t2-wrap-sentences-9-1, -9-2); nothing fitted
        text-digit-space-footer-8 | listed | boxes 0 text 640.008/6740.424 (-699.984 2239.992); texts 54 | the spaces at every wrap follow the rule (README, A space at a wrap); where the word that ends in digits stops fitting differs (README, Wrapping: the partial rule of whole-mil glyph advances gives these thresholds, but as the engine's fit it changes seven cases that are equal today, t2-wrap-6, -7.5, -9, -10, t2-size-14.0, t2-wrap-sentences-9-1, -9-2); nothing fitted
        text-digit-space-header-10 | listed | boxes 0 text 800.064/3899.952 (799.992 2800.008); texts 43 | the spaces at every wrap follow the rule (README, A space at a wrap); where the word that ends in digits stops fitting differs (README, Wrapping: the partial rule of whole-mil glyph advances gives these thresholds, but as the engine's fit it changes seven cases that are equal today, t2-wrap-6, -7.5, -9, -10, t2-size-14.0, t2-wrap-sentences-9-1, -9-2); nothing fitted
        text-digit-space-header-8 | listed | boxes 0 text 640.008/6740.424 (-699.984 2239.992); texts 54 | the spaces at every wrap follow the rule (README, A space at a wrap); where the word that ends in digits stops fitting differs (README, Wrapping: the partial rule of whole-mil glyph advances gives these thresholds, but as the engine's fit it changes seven cases that are equal today, t2-wrap-6, -7.5, -9, -10, t2-size-14.0, t2-wrap-sentences-9-1, -9-2); nothing fitted
        text-digit-space-sweep-10 | listed | boxes 226.946/8136.252 (0 0 0 0) text 1537.632/130214.052 (-781.92 -112028.528); clips 520, texts 728 | the spaces at every wrap follow the rule (README, A space at a wrap); at 10 pt a first line that ends in digits keeps its last word only in a box wider than its width (README, Wrapping: digits at 10 pt), by no rule, and 3 starts lie one mil off; nothing fitted
        text-digit-space-sweep-8 | listed | boxes 339.119/8282.333 (0 0 0 0) text 1148.184/128663.225 (-546.84 111178.481); clips 580, texts 765 | the spaces at every wrap follow the rule (README, A space at a wrap); at 8 pt the lines of digits keep their last word in boxes narrower than their width (README, Wrapping: digits at 10 pt, and Repeated glyphs at 8 pt), by no rule, and 3 starts lie one mil off; nothing fitted
        text-digit-space-wide-10 | listed | boxes 85.104/12804.494 (0 0 0 0) text 1539.864/67517.64 (-540 -64359.576); clips 966, texts 989 | the spaces at every wrap follow the rule (README, A space at a wrap); a first line that ends in digits keeps its last word only in a box 1 to 4 mils wider than its width (README, Wrapping: digits at 10 pt), by no rule; nothing fitted
        text-kern-runs | equal | 0
        text-soft-hyphen-inside | equal | 0
        text-space-further | listed | boxes 0 text 0.072/1.224 (0.648 -0); texts 17 | the spaces at every wrap follow the rule (README, A space at a wrap); 17 centred line starts lie one mil off, as the README lists them, by no rule found; nothing fitted
        text-space-only-lines | equal | 0
        text-table-no-grow | equal | 0
        text-table-null-row | equal | 0
        text-trailing-break | equal | 0
        text-trailing-break-crlf | equal | 0
        """;

    internal sealed record Expected(string State, string Largest, string Reason);

    internal static Dictionary<string, Expected> Table() =>
        States.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(line => line.Split('|', 4, StringSplitOptions.TrimEntries))
            .ToDictionary(parts => parts[0], parts => new Expected(parts[1], parts[2], parts.Length > 3 ? parts[3] : string.Empty), StringComparer.Ordinal);

    internal static string[] CaseNames() =>
        [.. Directory.GetFiles(ReferenceCaseTests.CasesFolder, "*.json").Select(Path.GetFileNameWithoutExtension).OfType<string>().Order(StringComparer.Ordinal)];

    public static TheoryData<string> Cases => [.. CaseNames()];

    private static readonly RdlRenderOptions Options = new() { Fonts = new FontSet([TestFonts.Regular, TestFonts.Bold, TestFonts.Italic]) };

    /// <summary>What the engine does with a case: its state as far as the comparison can tell (<c>equal</c>,
    /// <c>differs</c> or <c>refused</c>), the largest difference or the refusal's code, and the differences.</summary>
    internal static (string State, string Largest, List<ReferencePrint.Difference> Differences) Run(string name)
    {
        var (reportFile, data, fails) = ReferenceData.Read(name);
        var parsed = RdlReport.Parse(File.ReadAllText(Path.Combine(ReferenceCaseTests.CasesFolder, reportFile)), reportFile);
        var rendered = parsed.IsFailure ? Ave.Extensions.Functional.Result<RdlRendered<Ave.Extensions.Documents.PageModel.PageDocument>, Ave.Extensions.ErrorPaths.Error>.Failure(parsed.Error) : RdlRendering.ToPages(parsed.Value, data, Options);
        if (rendered.IsFailure)
        {
            var code = string.Join(",", rendered.Error.Parts().Select(part => part.Code.ToString()).Distinct());
            return ("refused", code, [new ReferencePrint.Difference(rendered.Error.Message, double.PositiveInfinity, "pages")]);
        }

        if (fails is not null)
        {
            return ("differs", "printed", [new ReferencePrint.Difference($"the reference refuses: {fails}", double.PositiveInfinity, "pages")]);
        }

        var differences = ReferencePrint.Read(ReferenceData.MeasuredFolder, name).Compare(rendered.Value.Output);
        if (differences.Count == 0)
        {
            return ("equal", "0", differences);
        }

        return ("differs", Held(differences), differences);
    }

    /// <summary>What an open or listed case is held to: for the boxes and for the text lines apart, the largest and the
    /// sum of the differences that have a size, then the number of differences of each kind (those one side has and the
    /// other has not included). The size of a difference is the sum of its edge differences (the four edges of a box, its
    /// ring's width; the start and the baseline of a text line), and beside the sizes stands the signed sum of each edge
    /// apart (left, top, right, bottom; start, baseline), so a change of any one edge of a box or a line that already
    /// differs, of a place or of a count changes it.</summary>
    internal static string Held(List<ReferencePrint.Difference> differences)
    {
        static string Sizes(IEnumerable<ReferencePrint.Difference> part, int edges)
        {
            var list = part.ToList();
            var sizes = list.Select(difference => difference.By).Where(by => !double.IsPositiveInfinity(by)).ToList();
            if (sizes.Count == 0)
            {
                return "0";
            }

            // The signed sum of each edge apart: an edge that moves changes its sum, also where it brings a box nearer the
            // print on one edge and farther on another, which the sizes alone would not show.
            var signed = Enumerable.Range(0, edges).Select(edge => list.Where(difference => difference.Signed.Length == edges).Sum(difference => difference.Signed[edge]));
            return FormattableString.Invariant($"{sizes.Max():0.###}/{sizes.Sum():0.###} ({string.Join(" ", signed.Select(sum => sum.ToString("0.###", CultureInfo.InvariantCulture)))})");
        }

        var counts = differences.GroupBy(difference => difference.Kind).OrderBy(group => Array.IndexOf(Kinds, group.Key)).Select(group => $"{group.Key} {group.Count()}");
        return $"boxes {Sizes(differences.Where(difference => !difference.OfText), 4)} text {Sizes(differences.Where(difference => difference.OfText), 2)}; {string.Join(", ", counts)}";
    }

    /// <summary>The kinds of difference, in the order the table writes their counts.</summary>
    private static readonly string[] Kinds = ["pages", "fills", "lines", "images", "clips", "order", "texts", "fonts"];


    [Theory]
    [MemberData(nameof(Cases))]
    public void A_case_is_in_the_state_the_table_says(string name)
    {
        var (state, largest, differences) = Run(name);
        foreach (var difference in differences.Take(12))
        {
            output.WriteLine(difference.ToString());
        }

        Table().TryGetValue(name, out var expected).Should().BeTrue("every case is in the table ({0}: {1} {2})", name, state, largest);
        var states = expected!.State switch
        {
            "listed" or "open" => "differs",
            var other => other,
        };
        state.Should().Be(states, "{0} is {1} in the table: {2}", name, expected.State, expected.Reason);
        if (expected.State != "equal")
        {
            // A listed or open case holds the kind of its largest difference (text when the boxes are equal) and its
            // number, a refused one its codes: a change in either direction is written down.
            largest.Should().Be(expected.Largest, "{0} is {1} with {2}", name, expected.State, expected.Largest);
        }
    }

    [Fact]
    public void The_table_names_every_case_once_and_prints_the_counts()
    {
        var table = Table();
        table.Keys.Should().BeEquivalentTo(CaseNames());
        table.Values.Select(expected => expected.State).Should().OnlyContain(state => state == "equal" || state == "listed" || state == "open" || state == "refused");
        table.Values.Where(expected => expected.State != "equal").Should().OnlyContain(expected => expected.Reason.Length > 0, "a case that is not equal says why");
        foreach (var group in table.GroupBy(entry => entry.Value.State).OrderBy(group => group.Key, StringComparer.Ordinal))
        {
            output.WriteLine($"{group.Key}: {group.Count()}");
        }
    }

    /// <summary>Writes the state of every case to the file the variable <c>RDL_CASE_STATES</c> names, in the form of
    /// <see cref="States"/> (with the first differences), to write the table down; does nothing without it.</summary>
    [Fact]
    public void The_states_can_be_written_down()
    {
        if (Environment.GetEnvironmentVariable("RDL_CASE_STATES") is not { Length: > 0 } path)
        {
            return;
        }

        var runs = CaseNames().AsParallel().AsOrdered().Select(name => (Name: name, Run: Run(name))).ToList();
        File.WriteAllLines(path, runs.Select(run => $"{run.Name} | {run.Run.State} | {run.Run.Largest} | {string.Join(" ;; ", run.Run.Differences.Take(4).Select(difference => difference.ToString().Replace('\n', ' ')))}"));
        File.WriteAllLines(path + ".all", runs.SelectMany(run => run.Run.Differences.Select(difference => $"{run.Name} | {difference.ToString().Replace('\n', ' ')}")));
    }
}
