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
        breaks-digits | open | boxes 2370.325/21043.964 (0 -8382.752 -0 -8779.894) text 382.968/1048.536 (0 -1022.328); fills 36, clips 72, texts 72 | where a line may end per character between digits (README, Break places per character) is not built; the boxes below move with it; line ends and the cut of a word are a later job
        breaks-digits-no-break-hyphen | open | boxes 14.184/42.551 (0 0 0 -14.184) text 0; fills 1, clips 2, texts 2 | the no-break hyphen, which Lato lacks: the reference draws it with another font, wider, and cuts the word after it; the engine keeps the line whole; line ends and the cut of a word are a later job
        breaks-letters | open | boxes 2370.325/19085.283 (0 -7730.288 0 -8099.062) text 771.336/2417.328 (0 -2417.328); fills 36, clips 72, texts 74 | where a line may end per character (README, Break places per character) is not built: the engine breaks or cuts other characters than the reference, and the boxes below move with it; line ends and the cut of a word are a later job
        breaks-letters-no-break-hyphen | open | boxes 14.184/42.551 (0 0 0 -14.184) text 0; fills 1, clips 2, texts 2 | the no-break hyphen, which Lato lacks: the reference draws it with another font, wider, and cuts the word after it; the engine keeps the line whole; line ends and the cut of a word are a later job
        breaks-long-words | open | boxes 184.391/1671.959 (0 -439.705 0 -538.99) text 224.136/265.752 (0 265.752); fills 9, clips 18, texts 24 | words wider than the box at hyphens and soft hyphens (README, Break places per character) are cut elsewhere; the boxes below move with it; line ends and the cut of a word are a later job
        breaks-soft-hyphen-widths | open | boxes 56.736/255.313 (0 -42.553 0 -70.92) text 69.984/125.784 (0 125.784); fills 3, clips 6, texts 14 | a soft hyphen counts as wide as a hyphen where a line may end (README, Break places per character): the engine ends the lines elsewhere and the boxes below move; line ends and the cut of a word are a later job
        breaks-space | open | boxes 618.32/3038.172 (0 -723.391 0 -765.935) text 629.496/2187.72 (0 -1419.768); fills 30, clips 60, texts 62 | a character before a space (README, Break places per character): the engine ends some lines elsewhere; the boxes below move with it; line ends and the cut of a word are a later job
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
        data-group-key-decimal-int32 | open | boxes 10.608/84.864 (0 0 0 0) text 0; clips 8, texts 2 | a value of 19 digits wider than its box: the reference cuts it between characters (README, Break places) and keeps the row, the engine keeps the word whole and the row grows by a line; line ends and the cut of a word are a later job
        data-group-key-decimal-int64 | open | boxes 10.608/84.864 (0 0 0 0) text 0; clips 8, texts 2 | a value of 19 digits wider than its box: the reference cuts it between characters (README, Break places) and keeps the row, the engine keeps the word whole and the row grows by a line; line ends and the cut of a word are a later job
        data-group-key-double-decimal | refused | Documents.Rdl.Invalid.Expression | the reference refuses it (Cannot compare data of types); so does the evaluator
        data-group-key-double-int32 | open | boxes 10.608/84.864 (0 0 0 0) text 0; clips 8, texts 2 | a value of 19 digits wider than its box: the reference cuts it between characters (README, Break places) and keeps the row, the engine keeps the word whole and the row grows by a line; line ends and the cut of a word are a later job
        data-group-key-double-int64 | refused | Documents.Rdl.Invalid.Expression | the reference refuses it (Cannot compare data of types); so does the evaluator
        data-group-key-int32-decimal | open | boxes 10.608/84.864 (0 0 0 0) text 0; clips 8, texts 2 | a value of 19 digits wider than its box: the reference cuts it between characters (README, Break places) and keeps the row, the engine keeps the word whole and the row grows by a line; line ends and the cut of a word are a later job
        data-group-key-int32-double | open | boxes 10.608/84.864 (0 0 0 0) text 0; clips 8, texts 2 | a value of 19 digits wider than its box: the reference cuts it between characters (README, Break places) and keeps the row, the engine keeps the word whole and the row grows by a line; line ends and the cut of a word are a later job
        data-group-key-int32-int64 | open | boxes 10.608/84.864 (0 0 0 0) text 0; clips 8, texts 2 | a value of 19 digits wider than its box: the reference cuts it between characters (README, Break places) and keeps the row, the engine keeps the word whole and the row grows by a line; line ends and the cut of a word are a later job
        data-group-key-int64-decimal | open | boxes 10.608/84.864 (0 0 0 0) text 0; clips 8, texts 2 | a value of 19 digits wider than its box: the reference cuts it between characters (README, Break places) and keeps the row, the engine keeps the word whole and the row grows by a line; line ends and the cut of a word are a later job
        data-group-key-int64-double | refused | Documents.Rdl.Invalid.Expression | the reference refuses it (Cannot compare data of types); so does the evaluator
        data-group-key-int64-int32 | open | boxes 10.608/84.864 (0 0 0 0) text 0; clips 8, texts 2 | a value of 19 digits wider than its box: the reference cuts it between characters (README, Break places) and keeps the row, the engine keeps the word whole and the row grows by a line; line ends and the cut of a word are a later job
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
        drift-list | open | boxes 0.05/5.212 (0 1.704 0 1.755) text 0.073/2.718 (0 0.966); fills 99, clips 100, texts 38 | the drift between table rows (README, The drift): about 0.0001 mm per row, by no known rule (rows of two lines stop rising at row 179 under the table top, rows of three do not); not built
        drift-page | equal | 0
        drift-rectangle | open | boxes 0 text 0.073/0.146 (0 -0.146); texts 2 | the drift as the README gives it (GrowthDrift, 0.0001 mm per grown box): every box within the tolerance; 2 baseline(s) whose top lies near half a thousandth of an inch go to the other point of the grid by one thousandth (0.072 pt): the print's drift wobbles between 0.000283 and 0.000312 per box (README), which no constant follows
        drift-reverse | open | boxes 0 text 0.072/0.072 (0 -0.072); texts 1 | the drift as the README gives it (GrowthDrift, 0.0001 mm per grown box): every box within the tolerance; 1 baseline(s) whose top lies near half a thousandth of an inch go to the other point of the grid by one thousandth (0.072 pt): the print's drift wobbles between 0.000283 and 0.000312 per box (README), which no constant follows
        drift-table | open | boxes 0.162/42.144 (0 -10.527 0 -10.581) text 0.074/21.362 (0 -21.362); fills 249, clips 496, texts 293 | the drift between table rows (README, The drift): about 0.0001 mm per row, by no known rule (rows of two lines stop rising at row 179 under the table top, rows of three do not); not built
        drift-table-fixed-rows | open | boxes 0 text 0.072/0.36 (0 0.36); texts 5 | the drift between table rows (README, Between table rows: a single-precision sum in millimetres from the table's top, 0.0001 mm per row that grows to its text) is not built; the rows below move with it
        drift-table-mixed-rows | open | boxes 0.138/31.389 (0 -7.831 0 -7.888) text 0.074/19.774 (0 -19.774); fills 212, clips 422, texts 271 | the drift between table rows (README, Between table rows: a single-precision sum in millimetres from the table's top, 0.0001 mm per row that grows to its text) is not built; the rows below move with it
        drift-table-offset | open | boxes 0.122/27.062 (0 -6.754 0 -6.81) text 0.074/13.34 (0 -13.34); fills 181, clips 360, texts 183 | the drift between table rows (README, The drift): about 0.0001 mm per row, by no known rule (rows of two lines stop rising at row 179 under the table top, rows of three do not); not built
        drift-table-one-grows | open | boxes 0.162/83.902 (0 -20.971 0 -21.025) text 0.074/32.007 (-0 -32.007); fills 496, clips 990, texts 439 | the drift between table rows (README, Between table rows: a single-precision sum in millimetres from the table's top, 0.0001 mm per row that grows to its text) is not built; the rows below move with it
        drift-table-page-2 | open | boxes 0.093/13.125 (0 -3.281 0 -3.328) text 0.073/6.771 (0 -6.771); fills 116, clips 228, texts 94 | the drift between table rows (README, Between table rows: a single-precision sum in millimetres from the table's top, 0.0001 mm per row that grows to its text) is not built; the rows below move with it
        drift-table-tall-fixed | open | boxes 0.028/2.87 (0 0.715 0 0.729) text 0.071/2.982 (0 2.982); fills 61, clips 120, texts 42 | the drift between table rows (README, Between table rows: a single-precision sum in millimetres from the table's top, 0.0001 mm per row that grows to its text) is not built; the rows below move with it
        drift-table-tall-rows | open | boxes 0.092/13.855 (0 -3.451 0 -3.496) text 0.073/10.705 (0 -10.705); fills 128, clips 254, texts 148 | the drift between table rows (README, The drift): about 0.0001 mm per row, by no known rule (rows of two lines stop rising at row 179 under the table top, rows of three do not); not built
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
        order-many-17-left | open | boxes 0 text 0; order 1 | past 16 items the reference draws in the order two introspective sorts leave, by top and left, then by ZIndex (README, Drawing order); the engine draws by ZIndex, top and left
        order-many-17-left-reverse | open | boxes 0 text 0; order 1 | past 16 items the reference draws in the order two introspective sorts leave, by top and left, then by ZIndex (README, Drawing order); the engine draws by ZIndex, top and left
        order-many-17-mixed | open | boxes 0 text 0; order 1 | past 16 items the reference draws in the order two introspective sorts leave, by top and left, then by ZIndex (README, Drawing order); the engine draws by ZIndex, top and left
        order-many-17-mixed-zindex | open | boxes 0 text 0; order 1 | past 16 items the reference draws in the order two introspective sorts leave, by top and left, then by ZIndex (README, Drawing order); the engine draws by ZIndex, top and left
        order-many-17-tie | equal | 0
        order-many-17-top | open | boxes 0 text 0; order 1 | past 16 items the reference draws in the order two introspective sorts leave, by top and left, then by ZIndex (README, Drawing order); the engine draws by ZIndex, top and left
        order-many-17-top-reverse | open | boxes 0 text 0; order 1 | past 16 items the reference draws in the order two introspective sorts leave, by top and left, then by ZIndex (README, Drawing order); the engine draws by ZIndex, top and left
        order-many-17-zindex-reverse | equal | 0
        order-many-17-zindex-tie | equal | 0
        order-many-200-left | open | boxes 0 text 0; order 1 | past 16 items the reference draws in the order two introspective sorts leave, by top and left, then by ZIndex (README, Drawing order); the engine draws by ZIndex, top and left
        order-many-200-left-reverse | open | boxes 0 text 0; order 1 | past 16 items the reference draws in the order two introspective sorts leave, by top and left, then by ZIndex (README, Drawing order); the engine draws by ZIndex, top and left
        order-many-200-mixed | open | boxes 0 text 0; order 1 | past 16 items the reference draws in the order two introspective sorts leave, by top and left, then by ZIndex (README, Drawing order); the engine draws by ZIndex, top and left
        order-many-200-mixed-zindex | open | boxes 0 text 0; order 1 | past 16 items the reference draws in the order two introspective sorts leave, by top and left, then by ZIndex (README, Drawing order); the engine draws by ZIndex, top and left
        order-many-200-tie | open | boxes 0 text 0; order 1 | past 16 items the reference draws in the order two introspective sorts leave, by top and left, then by ZIndex (README, Drawing order); the engine draws by ZIndex, top and left
        order-many-200-top | open | boxes 0 text 0; order 1 | past 16 items the reference draws in the order two introspective sorts leave, by top and left, then by ZIndex (README, Drawing order); the engine draws by ZIndex, top and left
        order-many-200-top-reverse | open | boxes 0 text 0; order 1 | past 16 items the reference draws in the order two introspective sorts leave, by top and left, then by ZIndex (README, Drawing order); the engine draws by ZIndex, top and left
        order-many-200-zindex-reverse | equal | 0
        order-many-200-zindex-tie | open | boxes 0 text 0; order 1 | past 16 items the reference draws in the order two introspective sorts leave, by top and left, then by ZIndex (README, Drawing order); the engine draws by ZIndex, top and left
        order-many-40-left | open | boxes 0 text 0; order 1 | past 16 items the reference draws in the order two introspective sorts leave, by top and left, then by ZIndex (README, Drawing order); the engine draws by ZIndex, top and left
        order-many-40-left-reverse | open | boxes 0 text 0; order 1 | past 16 items the reference draws in the order two introspective sorts leave, by top and left, then by ZIndex (README, Drawing order); the engine draws by ZIndex, top and left
        order-many-40-mixed | open | boxes 0 text 0; order 1 | past 16 items the reference draws in the order two introspective sorts leave, by top and left, then by ZIndex (README, Drawing order); the engine draws by ZIndex, top and left
        order-many-40-mixed-zindex | open | boxes 0 text 0; order 1 | past 16 items the reference draws in the order two introspective sorts leave, by top and left, then by ZIndex (README, Drawing order); the engine draws by ZIndex, top and left
        order-many-40-tie | open | boxes 0 text 0; order 1 | past 16 items the reference draws in the order two introspective sorts leave, by top and left, then by ZIndex (README, Drawing order); the engine draws by ZIndex, top and left
        order-many-40-top | open | boxes 0 text 0; order 1 | past 16 items the reference draws in the order two introspective sorts leave, by top and left, then by ZIndex (README, Drawing order); the engine draws by ZIndex, top and left
        order-many-40-top-reverse | open | boxes 0 text 0; order 1 | past 16 items the reference draws in the order two introspective sorts leave, by top and left, then by ZIndex (README, Drawing order); the engine draws by ZIndex, top and left
        order-many-40-zindex-reverse | equal | 0
        order-many-40-zindex-tie | open | boxes 0 text 0; order 1 | past 16 items the reference draws in the order two introspective sorts leave, by top and left, then by ZIndex (README, Drawing order); the engine draws by ZIndex, top and left
        overlap-kinds | listed | boxes 42/84 (0 0 0 0) text 0; clips 2 | every image is equal in place and size; the print draws each image inside a clip, its box less its padding (measured in clips.txt), and every image lies inside its clip, so the clip cuts nothing; the engine draws no clip around an image
        overlap-order | equal | 0
        overlap-push | equal | 0
        page-body-grow-end | equal | 0
        page-body-grow-end-consume-false | equal | 0
        page-body-space | equal | 0
        page-body-space-consume-false | equal | 0
        page-body-space-items | equal | 0
        page-body-space-items-consume-false | equal | 0
        page-body-wide-full | refused | Documents.Rdl.Unsupported.Layout | refused by rule (Aad's decision): a body wider than the page area, which the reference prints on pages across
        page-body-wide-high | refused | Documents.Rdl.Unsupported.Layout | refused by rule (Aad's decision): a body wider than the page area, which the reference prints on pages across
        page-body-wide-little | refused | Documents.Rdl.Unsupported.Layout | refused by rule (Aad's decision): a body wider than the page area, which the reference prints on pages across
        page-cell-grown | open | boxes 80.552/166.92 (0 60.368 0 -6.183) text 0; fills 3, clips 1, texts 14 | a rectangle in a cell beside a growing cell follows the row's height in the reference (README, Tables (one page)); the engine keeps the rectangle's own height, and over the page end draws its part of the row and the lines beside it otherwise
        page-cell-keep-all | equal | 0
        page-cell-keep-box | equal | 0
        page-cell-keep-box-none | equal | 0
        page-cell-keep-group | equal | 0
        page-cell-keep-group-none | equal | 0
        page-cell-keep-growth | equal | 0
        page-cell-keep-header | open | boxes 214.736/2031.826 (0 542.92 0 340.599) text 0; pages 1, fills 18, clips 16, texts 31 | KeepWithGroup After does not move the row after the run to a later page end than the one its run crosses (README, KeepTogether on the textbox of a cell); the engine moves the ten-line row to the next page end, where the reference splits or cuts it
        page-cell-keep-header-after | open | boxes 287.632/2762.36 (0 719.078 0 553.237) text 143.856/1582.416 (0 1582.416); pages 1, fills 18, clips 17, texts 42 | KeepWithGroup After does not move the row after the run to a later page end than the one its run crosses (README, KeepTogether on the textbox of a cell); the engine moves the ten-line row to the next page end, where the reference splits or cuts it
        page-cell-keep-header-alone | equal | 0
        page-cell-keep-limit-01 | open | boxes 160.01/2098.02 (0 -279.95 0 68.05) text 0; fills 18, clips 14, texts 9 | KeepTogether moves an item up to the body height on a page plus 0.01 mm (README, KeepTogether true on a textbox); the engine's limit is the body height itself, so it splits or cuts what the reference moves
        page-cell-keep-limit-02 | open | boxes 160.02/2098.04 (0 -279.9 0 68.1) text 0; fills 18, clips 14, texts 9 | KeepTogether moves an item up to the body height on a page plus 0.01 mm (README, KeepTogether true on a textbox); the engine's limit is the body height itself, so it splits or cuts what the reference moves
        page-cell-keep-limit-025 | open | boxes 160.025/2098.05 (0 -279.875 0 68.125) text 0; fills 18, clips 14, texts 9 | KeepTogether moves an item up to the body height on a page plus 0.01 mm (README, KeepTogether true on a textbox); the engine's limit is the body height itself, so it splits or cuts what the reference moves
        page-cell-keep-limit-027 | open | boxes 160.027/2098.054 (0 -279.865 0 68.135) text 0; fills 18, clips 14, texts 9 | KeepTogether moves an item up to the body height on a page plus 0.01 mm (README, KeepTogether true on a textbox); the engine's limit is the body height itself, so it splits or cuts what the reference moves
        page-cell-keep-limit-028 | open | boxes 160.028/2098.056 (0 -279.86 0 68.14) text 0; fills 18, clips 14, texts 9 | KeepTogether moves an item up to the body height on a page plus 0.01 mm (README, KeepTogether true on a textbox); the engine's limit is the body height itself, so it splits or cuts what the reference moves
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
        page-cell-keep-lines-eleven | open | boxes 160.024/236.024 (0 -30 0 154.024) text 2.016/24.192 (0 -24.192); fills 6, clips 4, texts 12 | KeepTogether moves an item up to the body height on a page plus 0.01 mm (README, KeepTogether true on a textbox); the engine's limit is the body height itself, so it splits or cuts what the reference moves
        page-cell-keep-lines-ten | equal | 0
        page-cell-keep-list | equal | 0
        page-cell-keep-list-none | open | boxes 20.737/86.394 (0 10.368 0 55.289) text 10.368/10.368 (0 10.368); fills 5, clips 2, texts 1 | the growth of a textbox at a page end inside a rectangle in a list block does not reach the rectangle nor the block in the reference (README, KeepTogether on the textbox of a cell); the engine grows both, and the item under the list moves
        page-cell-keep-none | equal | 0
        page-cell-keep-one | equal | 0
        page-cell-keep-other | equal | 0
        page-cell-keep-other-short | equal | 0
        page-cell-keep-tall | open | boxes 3.976/27.832 (0 0 0 11.928) text 0; fills 3, clips 4 | a row cut by two page ends: the reference draws it on the middle page at its height before the second move (README, An item that crosses a page end); the engine at its final height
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
        page-hf-push | open | boxes 0 text 0; fills 4 | an item pushed below the bottom of a header or footer is left out by the reference (README, Page header and footer); the engine draws it, cut
        page-hf-push-partial | equal | 0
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
        page-keep-limit-hf-h | equal | 0
        page-keep-limit-hf-over | equal | 0
        page-keep-limit-over | equal | 0
        page-keep-limit-rect-02 | open | boxes 162/762 (0 -300 0 -300) text 0; pages 1, fills 5, lines 8, clips 2, texts 2 | KeepTogether moves an item up to the body height on a page plus 0.01 mm (README, KeepTogether true on a textbox); the engine's limit is the body height itself, so it splits or cuts what the reference moves
        page-keep-limit-rect-025 | open | boxes 162/762 (0 -300 0 -300) text 0; pages 1, fills 5, lines 8, clips 2, texts 2 | KeepTogether moves an item up to the body height on a page plus 0.01 mm (README, KeepTogether true on a textbox); the engine's limit is the body height itself, so it splits or cuts what the reference moves
        page-keep-limit-rect-028 | open | boxes 162/762 (0 -300 0 -300) text 0; pages 1, fills 5, lines 8, clips 2, texts 2 | KeepTogether moves an item up to the body height on a page plus 0.01 mm (README, KeepTogether true on a textbox); the engine's limit is the body height itself, so it splits or cuts what the reference moves
        page-keep-limit-rect-029 | equal | 0
        page-keep-limit-rect-03 | equal | 0
        page-keep-limit-rect-035 | equal | 0
        page-keep-limit-rect-036 | equal | 0
        page-keep-limit-rect-04 | equal | 0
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
        sub-body-across | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the subreports job: a subreport
        sub-body-across-narrow | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the subreports job: a subreport
        sub-body-border | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the subreports job: a subreport
        sub-body-double-border | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the subreports job: a subreport
        sub-body-empty | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the subreports job: a subreport
        sub-body-grid | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the subreports job: a subreport
        sub-body-grow | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the subreports job: a subreport
        sub-body-high | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the subreports job: a subreport
        sub-body-inner-border | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the subreports job: a subreport
        sub-body-no-rows | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the subreports job: a subreport
        sub-body-order | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the subreports job: a subreport
        sub-body-place | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the subreports job: a subreport
        sub-body-rows | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the subreports job: a subreport
        sub-body-wide | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the subreports job: a subreport
        sub-body-zindex | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the subreports job: a subreport
        sub-consume-hidden | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the subreports job: a subreport
        sub-consume-hidden-false | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the subreports job: a subreport
        sub-consume-inner-false | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the subreports job: a subreport
        sub-consume-parent-false | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the subreports job: a subreport
        sub-language | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the subreports job: a subreport
        sub-language-nested | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the subreports job: a subreport
        sub-language-none | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the subreports job: a subreport
        sub-list | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the subreports job: a subreport
        sub-list-consume-false | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the subreports job: a subreport
        sub-msg-cell | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the subreports job: a subreport
        sub-msg-sizes | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the subreports job: a subreport
        sub-name-unknown | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the subreports job: a subreport
        sub-nested | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the subreports job: a subreport
        sub-nodata-both-empty | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the subreports job: a subreport
        sub-nodata-first-empty | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the subreports job: a subreport
        sub-nodata-one-empty | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the subreports job: a subreport
        sub-nodata-static | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the subreports job: a subreport
        sub-nodata-unused | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the subreports job: a subreport
        sub-page-content-cross | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the subreports and pages jobs: a subreport, a body higher than the page area
        sub-page-content-cross-keep | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the subreports and pages jobs: a subreport, a body higher than the page area
        sub-page-cross | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the subreports and pages jobs: a subreport, a body higher than the page area
        sub-page-cross-keep | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the subreports and pages jobs: a subreport, a body higher than the page area
        sub-page-master | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the subreports job: a subreport (its page header and footer are laid out)
        sub-page-own-small | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the subreports and pages jobs: a subreport, a body higher than the page area
        sub-page-rows | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the subreports job: a subreport
        sub-page-rows-keep | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the subreports job: a subreport
        sub-page-rows-keep-tall | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the subreports job: a subreport
        sub-page-tall | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the subreports job: a subreport
        sub-page-tall-cross | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the subreports and pages jobs: a subreport, a body higher than the page area
        sub-page-tall-cross-keep | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the subreports and pages jobs: a subreport, a body higher than the page area
        sub-page-tall-keep | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the subreports job: a subreport
        sub-page-wide | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the subreports job: a subreport
        sub-param-default | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the subreports job: a subreport
        sub-param-missing | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the subreports job: a subreport
        sub-param-undeclared | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the subreports job: a subreport
        sub-param-values | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the subreports job: a subreport
        sub-side-table-width | equal | 0
        sub-table-rows | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the subreports job: a subreport
        sub-table-rows-border | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the subreports job: a subreport
        sub-wide-cell | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the subreports job: a subreport
        sub-wide-cell-mixed | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the subreports job: a subreport
        sub-wide-list | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the subreports job: a subreport
        sub-wide-rect | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the subreports job: a subreport
        sub-wide-rect-apart | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the subreports job: a subreport
        sub-wide-rect-apart-consume-false | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the subreports job: a subreport
        sub-wide-rect-consume-false | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the subreports job: a subreport
        t1-width-10 | equal | 0
        t1-width-12 | equal | 0
        t1-width-14 | equal | 0
        t1-width-8 | equal | 0
        t1-width-9 | equal | 0
        t2-breaks | refused | Documents.Rdl.Unsupported.Function | refused by rule, outside the reader's subset: The function or name 'vbLf' is outside the expression subset
        t2-digits-8 | open | boxes 2622.528/90105.402 (0 0 0 0) text 1703.664/45270.641 (0 -45270.641); clips 188, texts 548 | a group of digits wider than its box is cut between digits in the reference, where the line breaker has no break place inside a word (no profile value expresses it); digits also keep their last group in narrower boxes (listed rule)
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
        t2-wrap-sentences-8-3 | listed | boxes 20.52/3335.014 (0 0 0 0) text 110.519/3777.081 (0 -1242.297); clips 294, texts 262 | the reference keeps the word in a narrower box; no rule known: 'WWWW MMMM' (verify.py); the boxes below move with it, their clips too
        t2-wrap-sentences-9-1 | equal | 0
        t2-wrap-sentences-9-2 | equal | 0
        t2-wrap-sentences-9-3 | listed | boxes 83.162/3156.573 (0 0 0 0) text 799.991/12323.786 (0 9663.082); clips 294, texts 264 | the reference keeps the word in a narrower box; no rule known: 'Wave To Ty Yo Va', 'WWWW MMMM' (verify.py); the boxes below move with it, their clips too
        t3-lines | equal | 0
        t4-box | refused | Documents.Rdl.Unsupported.Expression | refused by rule, outside the reader's subset: The literal '1234.5' is outside the expression subset: it takes whole numbers in decimal digits only
        t5-faces | refused | Documents.Font.NotFound | refused by rule: no bold italic face, none is synthesised (the reference slants the bold face)
        table-borders | equal | 0
        table-borders-plain | equal | 0
        table-cell-grown | open | boxes 26.368/26.368 (0 0 0 -26.368) text 0; fills 1 | a rectangle in a cell beside a growing cell follows the row's height in the reference (README, Tables (one page)); the engine keeps the rectangle's own height, and over the page end draws its part of the row and the lines beside it otherwise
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
        text-kern-runs | equal | 0
        text-soft-hyphen-inside | open | boxes 0 text 0; texts 1 | a soft hyphen inside a line: the reference prints it as a hyphen, the engine leaves it out; line ends and the cut of a word are a later job
        text-table-no-grow | equal | 0
        text-table-null-row | equal | 0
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
