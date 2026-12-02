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
/// table says fails, in either
/// direction, so progress has to be written down.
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
        breaks-digits | open | boxes 2370.326/21044.149 (0 -8382.941 -0 -8780.093) text 382.968/1048.536 (0 -1022.328); fills 36, clips 72, order 1, texts 72 | where a line may end per character between digits (README, Break places per character) is not built; the boxes below move with it; line ends and the cut of a word are a later job
        breaks-digits-no-break-hyphen | open | boxes 14.184/42.552 (0 0 0 -14.184) text 0; fills 1, clips 2, texts 2 | the no-break hyphen, which Lato lacks: the reference draws it with another font, wider, and cuts the word after it; the engine keeps the line whole; line ends and the cut of a word are a later job
        breaks-letters | open | boxes 2370.326/19085.653 (0 -7730.477 0 -8099.261) text 771.336/2417.328 (0 -2417.328); fills 36, clips 72, order 1, texts 74 | where a line may end per character (README, Break places per character) is not built: the engine breaks or cuts other characters than the reference, and the boxes below move with it; line ends and the cut of a word are a later job
        breaks-letters-no-break-hyphen | open | boxes 14.184/42.552 (0 0 0 -14.184) text 0; fills 1, clips 2, texts 2 | the no-break hyphen, which Lato lacks: the reference draws it with another font, wider, and cuts the word after it; the engine keeps the line whole; line ends and the cut of a word are a later job
        breaks-long-words | open | boxes 184.396/1671.974 (0 -439.715 0 -539.003) text 224.136/265.752 (0 265.752); fills 9, clips 18, texts 24 | words wider than the box at hyphens and soft hyphens (README, Break places per character) are cut elsewhere; the boxes below move with it; line ends and the cut of a word are a later job
        breaks-soft-hyphen-widths | open | boxes 56.74/255.332 (0 -42.557 0 -70.925) text 69.984/125.784 (0 125.784); fills 3, clips 6, texts 14 | a soft hyphen counts as wide as a hyphen where a line may end (README, Break places per character): the engine ends the lines elsewhere and the boxes below move; line ends and the cut of a word are a later job
        breaks-space | open | boxes 618.336/3038.461 (0 -723.574 0 -766.126) text 629.496/2187.72 (0 -1420.056); fills 30, clips 60, order 1, texts 62 | a character before a space (README, Break places per character): the engine ends some lines elsewhere; the boxes below move with it; line ends and the cut of a word are a later job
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
        data-edges | refused | Documents.Layout.DoesNotFit | refused by rule until the pages job: with lines by the Windows metrics the content grows past the page area, where the reference prints a second page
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
        data-table-groups-subset | refused | Documents.Layout.DoesNotFit | refused by rule until the pages job: content that grows past the page area (the body does not break)
        data-table-scopes | refused | Documents.Rdl.Unsupported.Expression | refused by rule, outside the reader's subset: The scope 'Scoped' of Sum names a tablix or a group
        data-table-scopes-subset | refused | Documents.Rdl.Data.Expression | refused by rule: a value expression fails where the reference prints #Error
        data-visibility | equal | 0
        drift-10-alternate | open | boxes 0.172/51.356 (0 -12.837 0 -12.837) text 0.146/23.078 (0 -23.078); fills 267, clips 534, order 1, texts 301 | the drift (README, The drift), not built: each box designed one line high grows to its text plus about 0.0001 mm (0.000283 pt), and every box it pushes moves by that; the engine grows it to its text only
        drift-10-five | open | boxes 0.074/9.093 (0 -2.271 0 -2.272) text 0.074/17.496 (0 -17.496); fills 94, clips 188, order 1, texts 240 | the drift (README, The drift), not built: each box designed one line high grows to its text plus about 0.0001 mm (0.000283 pt), and every box it pushes moves by that; the engine grows it to its text only
        drift-10-none | open | boxes 0.17/50.416 (0 -12.598 0 -12.598) text 0.145/15.278 (0 -15.278); fills 262, clips 524, order 1, texts 201 | the drift (README, The drift), not built: each box designed one line high grows to its text plus about 0.0001 mm (0.000283 pt), and every box it pushes moves by that; the engine grows it to its text only
        drift-10-none-gap-0 | open | boxes 0.172/50.406 (0 -12.595 0 -12.595) text 0.144/12.82 (0 -12.82); fills 262, clips 524, order 1, texts 174 | the drift (README, The drift), not built: each box designed one line high grows to its text plus about 0.0001 mm (0.000283 pt), and every box it pushes moves by that; the engine grows it to its text only
        drift-10-none-gap-10-5 | open | boxes 0.172/51.113 (0 -12.774 0 -12.775) text 0.145/12.101 (0 -12.101); fills 263, clips 526, order 1, texts 164 | the drift (README, The drift), not built: each box designed one line high grows to its text plus about 0.0001 mm (0.000283 pt), and every box it pushes moves by that; the engine grows it to its text only
        drift-10-two | open | boxes 0.168/47.491 (0 -11.869 0 -11.874) text 0.146/28.751 (0 -28.751); fills 255, clips 510, order 1, texts 378 | the drift (README, The drift), not built: each box designed one line high grows to its text plus about 0.0001 mm (0.000283 pt), and every box it pushes moves by that; the engine grows it to its text only
        drift-10-two-gap-0 | open | boxes 0.174/51.556 (0 -12.891 0 -12.895) text 0.146/25.982 (0 -25.982); fills 267, clips 534, order 1, texts 348 | the drift (README, The drift), not built: each box designed one line high grows to its text plus about 0.0001 mm (0.000283 pt), and every box it pushes moves by that; the engine grows it to its text only
        drift-10-two-gap-10-5 | open | boxes 0.134/30.419 (0 -7.604 0 -7.607) text 0.074/14.18 (0 -14.18); fills 198, clips 396, order 1, texts 194 | the drift (README, The drift), not built: each box designed one line high grows to its text plus about 0.0001 mm (0.000283 pt), and every box it pushes moves by that; the engine grows it to its text only
        drift-14-alternate | open | boxes 0.16/43.905 (0 -10.975 0 -10.966) text 0.146/19.75 (0 -19.75); fills 246, clips 492, order 1, texts 267 | the drift (README, The drift), not built: each box designed one line high grows to its text plus about 0.0001 mm (0.000283 pt), and every box it pushes moves by that; the engine grows it to its text only
        drift-14-five | open | boxes 0.058/4.871 (0 -1.218 0 -1.217) text 0.074/9.88 (0 -9.88); fills 63, clips 126, order 1, texts 135 | the drift (README, The drift), not built: each box designed one line high grows to its text plus about 0.0001 mm (0.000283 pt), and every box it pushes moves by that; the engine grows it to its text only
        drift-14-none | open | boxes 0.172/50.664 (0 -12.661 0 -12.661) text 0.145/15.231 (0 -15.231); fills 264, clips 528, order 1, texts 200 | the drift (README, The drift), not built: each box designed one line high grows to its text plus about 0.0001 mm (0.000283 pt), and every box it pushes moves by that; the engine grows it to its text only
        drift-14-two | open | boxes 0.126/27.004 (0 -6.747 0 -6.743) text 0.074/17.324 (0 -17.324); fills 188, clips 376, order 1, texts 238 | the drift (README, The drift), not built: each box designed one line high grows to its text plus about 0.0001 mm (0.000283 pt), and every box it pushes moves by that; the engine grows it to its text only
        drift-8-alternate | open | boxes 0.172/50.504 (0 -12.622 0 -12.622) text 0.145/22.862 (0 -22.862); fills 264, clips 528, order 1, texts 301 | the drift (README, The drift), not built: each box designed one line high grows to its text plus about 0.0001 mm (0.000283 pt), and every box it pushes moves by that; the engine grows it to its text only
        drift-8-five | open | boxes 0.094/14.206 (0 -3.548 0 -3.548) text 0.074/24.774 (0 -24.774); fills 126, clips 252, order 1, texts 340 | the drift (README, The drift), not built: each box designed one line high grows to its text plus about 0.0001 mm (0.000283 pt), and every box it pushes moves by that; the engine grows it to its text only
        drift-8-none | open | boxes 0.17/50.256 (0 -12.561 0 -12.561) text 0.145/15.266 (0 -15.266); fills 263, clips 526, order 1, texts 201 | the drift (README, The drift), not built: each box designed one line high grows to its text plus about 0.0001 mm (0.000283 pt), and every box it pushes moves by that; the engine grows it to its text only
        drift-8-two | open | boxes 0.172/51.432 (0 -12.854 0 -12.854) text 0.145/30.858 (0 -30.858); fills 268, clips 536, order 1, texts 402 | the drift (README, The drift), not built: each box designed one line high grows to its text plus about 0.0001 mm (0.000283 pt), and every box it pushes moves by that; the engine grows it to its text only
        drift-empty | open | boxes 0 text 0; order 1 | boxes and texts equal (a box that keeps its designed height does not drift, README The drift); the print draws the 200 boxes in the order .NET's unstable sort leaves equal keys (Array.Sort of 200 equal keys in definition order gives the print's order exactly), the engine by place; not built
        drift-fixed | open | boxes 0 text 0; order 1 | boxes and texts equal (a box that keeps its designed height does not drift, README The drift); the print draws the 200 boxes in the order .NET's unstable sort leaves equal keys (Array.Sort of 200 equal keys in definition order gives the print's order exactly), the engine by place; not built
        drift-list | open | boxes 0.162/63.038 (0 -20.971 0 -21.031) text 0.074/21.366 (0 -21.366); fills 496, clips 496, texts 293 | the drift between table rows (README, The drift): about 0.0001 mm per row, by no known rule (rows of two lines stop rising at row 179 under the table top, rows of three do not); not built
        drift-page | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body higher than the page area
        drift-rectangle | open | boxes 0.118/22.932 (0 -5.722 0 -5.78) text 0.074/14.776 (0 -14.776); fills 169, clips 336, order 1, texts 203 | the drift (README, The drift), not built: each box designed one line high grows to its text plus about 0.0001 mm (0.000283 pt), and every box it pushes moves by that; the engine grows it to its text only
        drift-reverse | open | boxes 0.114/21.91 (0 -5.476 0 -5.476) text 0.072/7.261 (0 -7.261); fills 162, clips 324, order 1, texts 101 | the drift (README, The drift), not built: each box designed one line high grows to its text plus about 0.0001 mm (0.000283 pt), and every box it pushes moves by that; the engine grows it to its text only (defined from the lowest box up, it drifts as from the top)
        drift-table | open | boxes 0.162/42.144 (0 -10.527 0 -10.581) text 0.074/21.362 (0 -21.362); fills 249, clips 496, texts 293 | the drift between table rows (README, The drift): about 0.0001 mm per row, by no known rule (rows of two lines stop rising at row 179 under the table top, rows of three do not); not built
        drift-table-offset | open | boxes 0.122/27.062 (0 -6.754 0 -6.81) text 0.074/13.34 (0 -13.34); fills 181, clips 360, texts 183 | the drift between table rows (README, The drift): about 0.0001 mm per row, by no known rule (rows of two lines stop rising at row 179 under the table top, rows of three do not); not built
        drift-table-tall-rows | open | boxes 0.092/13.855 (0 -3.451 0 -3.496) text 0.073/10.705 (0 -10.705); fills 128, clips 254, texts 148 | the drift between table rows (README, The drift): about 0.0001 mm per row, by no known rule (rows of two lines stop rising at row 179 under the table top, rows of three do not); not built
        drift-tall | open | boxes 0 text 0; order 1 | boxes and texts equal (a box that keeps its designed height does not drift, README The drift); the print draws the 200 boxes in the order .NET's unstable sort leaves equal keys (Array.Sort of 200 equal keys in definition order gives the print's order exactly), the engine by place; not built
        drift-two-columns | open | boxes 0.114/23.124 (0 -5.779 0 -5.779) text 0.072/8.332 (0 -8.332); fills 184, clips 368, order 1, texts 116 | the drift (README, The drift), not built: each box designed one line high grows to its text plus about 0.0001 mm (0.000283 pt), and every box it pushes moves by that; the engine grows it to its text only (each column by its own boxes)
        fill-colours | equal | 0
        image-sizing | open | boxes 323/1328.104 (0 0 -70 0) text 0; images 2, clips 7 | Fit stretches the picture to the box, the image algorithm keeps its proportions; the reference clips each image to its box, the engine does not (image sizing, not built)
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
        overlap-kinds | open | boxes 42/124 (0 0 0 -40) text 0; images 2, clips 2 | Fit stretches the picture to the box, the image algorithm keeps its proportions; the reference clips each image to its box, the engine does not (image sizing, not built)
        overlap-order | equal | 0
        overlap-push | equal | 0
        page-body-grow-end | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body higher than the page area
        page-body-grow-end-consume-false | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body higher than the page area
        page-body-space | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body higher than the page area
        page-body-space-consume-false | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body higher than the page area
        page-body-space-items | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body higher than the page area
        page-body-space-items-consume-false | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body higher than the page area
        page-body-wide-full | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body wider than the page area
        page-body-wide-high | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body higher than the page area, a body wider than the page area
        page-body-wide-little | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body wider than the page area
        page-free-below | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body higher than the page area
        page-free-below-a4 | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body higher than the page area
        page-free-cross | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body higher than the page area
        page-free-cross-a4 | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body higher than the page area
        page-free-cross-keep | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body higher than the page area
        page-grow-cross | refused | Documents.Layout.DoesNotFit | refused by rule until the pages job: content that grows past the page area (the body does not break)
        page-grow-cross-keep | refused | Documents.Layout.DoesNotFit | refused by rule until the pages job: content that grows past the page area (the body does not break)
        page-grow-push | refused | Documents.Layout.DoesNotFit | refused by rule until the pages job: content that grows past the page area (the body does not break)
        page-grow-second | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body higher than the page area
        page-hf-1 | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a page header or footer
        page-hf-3 | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a page header or footer, a body higher than the page area
        page-hf-content | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a page header or footer
        page-hf-first-only-1 | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a page header or footer
        page-hf-flow | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a page header or footer, a body higher than the page area
        page-hf-last-only-1 | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a page header or footer
        page-hf-none-1 | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a page header or footer
        page-hf-none-2 | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a page header or footer
        page-hf-none-3 | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a page header or footer, a body higher than the page area
        page-hf-split-2 | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a page header or footer
        page-hf-split-3 | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a page header or footer, a body higher than the page area
        page-hf-swap-2 | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a page header or footer
        page-hf-swap-3 | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a page header or footer, a body higher than the page area
        page-image-cell-cross | refused | Documents.Rdl.Unsupported.Element | refused by rule, outside the reader's subset: The element 'Image' in 'CellContents'
        page-image-cross | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body higher than the page area
        page-image-list-cross | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body higher than the page area
        page-image-proportional-cross | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body higher than the page area
        page-image-tall | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body higher than the page area
        page-keep-beside | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body higher than the page area
        page-keep-limit-h | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body higher than the page area
        page-keep-limit-hf-h | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a page header or footer, a body higher than the page area
        page-keep-limit-hf-over | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a page header or footer, a body higher than the page area
        page-keep-limit-over | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body higher than the page area
        page-line-end | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body higher than the page area
        page-line-end-fine | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body higher than the page area
        page-list-blocks | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body higher than the page area, a table whose printed rows end below the page area
        page-list-tall | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body higher than the page area, a table whose printed rows end below the page area
        page-list-tall-keep-block | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body higher than the page area, a table whose printed rows end below the page area
        page-list-tall-keep-member | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body higher than the page area, a table whose printed rows end below the page area
        page-moved-beside | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body higher than the page area
        page-no-grow-cut | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body higher than the page area
        page-rect-below | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body higher than the page area
        page-rect-cross | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body higher than the page area
        page-rect-cross-consume-false | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body higher than the page area
        page-rect-cross-keep | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body higher than the page area
        page-rect-grow-end | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body higher than the page area
        page-rect-grow-end-consume-false | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body higher than the page area
        page-rect-tall | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body higher than the page area
        page-rect-tall-keep | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body higher than the page area
        page-row-beside | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body higher than the page area, a table whose printed rows end below the page area
        page-rules | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body higher than the page area
        page-side-cross | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body higher than the page area
        page-side-cut | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body higher than the page area
        page-table-footer-cross | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body higher than the page area, a table whose printed rows end below the page area
        page-table-footer-cross-keep | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body higher than the page area, a table whose printed rows end below the page area
        page-table-footer-start | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body higher than the page area, a table whose printed rows end below the page area
        page-table-footer-start-keep | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body higher than the page area, a table whose printed rows end below the page area
        page-table-group-between | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body higher than the page area, a table whose printed rows end below the page area
        page-table-group-inside | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body higher than the page area, a table whose printed rows end below the page area
        page-table-group-split | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body higher than the page area, a table whose printed rows end below the page area
        page-table-grow | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body higher than the page area, a table whose printed rows end below the page area
        page-table-header-both | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body higher than the page area, a table whose printed rows end below the page area
        page-table-header-cross | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body higher than the page area, a table whose printed rows end below the page area
        page-table-header-end | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body higher than the page area, a table whose printed rows end below the page area
        page-table-header-end-keep | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body higher than the page area, a table whose printed rows end below the page area
        page-table-header-first | refused | Documents.Rdl.Unsupported.Layout | the reference refuses it (The TablixMember must have the same value set for the KeepWithGroup property); the reader takes it, the engine refuses it by rule until the pages job (content below the page area)
        page-table-header-second | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body higher than the page area, a table whose printed rows end below the page area
        page-table-header-tall | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body higher than the page area, a table whose printed rows end below the page area
        page-table-header-tall-keep | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body higher than the page area, a table whose printed rows end below the page area
        page-table-keep-details | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body higher than the page area, a table whose printed rows end below the page area
        page-table-keep-details-cross | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body higher than the page area, a table whose printed rows end below the page area
        page-table-keep-fits | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body higher than the page area, a table whose printed rows end below the page area
        page-table-keep-tall | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body higher than the page area, a table whose printed rows end below the page area
        page-table-rows | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body higher than the page area, a table whose printed rows end below the page area
        page-tall-text | refused | Documents.Layout.DoesNotFit | refused by rule until the pages job: content that grows past the page area (the body does not break)
        page-tall-text-keep | refused | Documents.Layout.DoesNotFit | refused by rule until the pages job: content that grows past the page area (the body does not break)
        page-tall-text-long | refused | Documents.Layout.DoesNotFit | refused by rule until the pages job: content that grows past the page area (the body does not break)
        page-tall-text-low | refused | Documents.Layout.DoesNotFit | refused by rule until the pages job: content that grows past the page area (the body does not break)
        page-tall-text-low-keep | refused | Documents.Layout.DoesNotFit | refused by rule until the pages job: content that grows past the page area (the body does not break)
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
        sub-page-master | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the subreports and pages jobs: a subreport, a page header or footer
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
        t2-digits-8 | open | boxes 2622.57/90108.264 (0 0 0 0) text 1703.664/45272.649 (0 -45272.649); clips 244, texts 558 | a group of digits wider than its box is cut between digits in the reference, where the line breaker has no break place inside a word (no profile value expresses it); digits also keep their last group in narrower boxes (listed rule)
        t2-glyph-path | equal | 0
        t2-glyphs-8-1 | open | boxes 0.043/7.978 (0 0 0 0) text 0.073/9.976 (0 -9.976); clips 304, texts 138 | the drift (README, The drift), not built: a growing box whose text needs its designed height or more grows to its text plus about 0.0001 mm (0.000283 pt) and moves what it pushes by that, the same at every size (t2-wrap-6: +0.050 pt after 172 grown boxes), so box tops and clips drift and a baseline that the drift carries across half a thousandth of an inch goes to the next point of the grid
        t2-glyphs-8-2 | listed | boxes 31.781/1086.506 (0 0 0 0) text 447.048/3203.807 (0 2367.957); clips 304, texts 171 | the reference keeps the word in a narrower box; no rule known: two groups of sixteen W (and eight W, which wrap half a thousandth early) (verify.py); the boxes below move with it, their clips too; above its first exception box also the the drift (README, The drift), not built: a growing box whose text needs its designed height or more grows to its text plus about 0.0001 mm (0.000283 pt) and moves what it pushes by that, the same at every size (t2-wrap-6: +0.050 pt after 172 grown boxes), so box tops and clips drift and a baseline that the drift carries across half a thousandth of an inch goes to the next point of the grid
        t2-glyphs-8-3 | listed | boxes 10.653/1990.42 (0 0 0 0) text 640.081/4500.423 (0 292.687); clips 304, texts 224 | every box has the lines of the print, but at an exact tie of the wrap rule (box S85, 'iiii iiii', content width 241.5 thousandths) the reference makes the box two lines high and draws one line in it, so every box below is one line lower; no rule known; above its first exception box also the the drift (README, The drift), not built: a growing box whose text needs its designed height or more grows to its text plus about 0.0001 mm (0.000283 pt) and moves what it pushes by that, the same at every size (t2-wrap-6: +0.050 pt after 172 grown boxes), so box tops and clips drift and a baseline that the drift carries across half a thousandth of an inch goes to the next point of the grid
        t2-glyphs-8-4 | open | boxes 0.043/7.978 (0 0 0 0) text 0.073/9.976 (0 -9.976); clips 304, texts 138 | the drift (README, The drift), not built: a growing box whose text needs its designed height or more grows to its text plus about 0.0001 mm (0.000283 pt) and moves what it pushes by that, the same at every size (t2-wrap-6: +0.050 pt after 172 grown boxes), so box tops and clips drift and a baseline that the drift carries across half a thousandth of an inch goes to the next point of the grid
        t2-glyphs-8-5 | listed | boxes 954.701/24884.113 (0 0 0 0) text 1008.719/24840.419 (0 24723.055); clips 306, texts 289 | the reference keeps the word in a narrower box; no rule known: the digits 00 00, 0000 0000, 00000000 00000000 and 32 digits (verify.py); the boxes below move with it, their clips too; above its first exception box also the the drift (README, The drift), not built: a growing box whose text needs its designed height or more grows to its text plus about 0.0001 mm (0.000283 pt) and moves what it pushes by that, the same at every size (t2-wrap-6: +0.050 pt after 172 grown boxes), so box tops and clips drift and a baseline that the drift carries across half a thousandth of an inch goes to the next point of the grid
        t2-size-10.0 | refused | Documents.Input.Invalid.PageSize | refused by rule: the page is higher than the document model allows (14400 pt), at the page size of the definition
        t2-size-10.5 | refused | Documents.Input.Invalid.PageSize | refused by rule: the page is higher than the document model allows (14400 pt), at the page size of the definition
        t2-size-11.0 | refused | Documents.Input.Invalid.PageSize | refused by rule: the page is higher than the document model allows (14400 pt), at the page size of the definition
        t2-size-11.5 | refused | Documents.Input.Invalid.PageSize | refused by rule: the page is higher than the document model allows (14400 pt), at the page size of the definition
        t2-size-12.0 | refused | Documents.Input.Invalid.PageSize | refused by rule: the page is higher than the document model allows (14400 pt), at the page size of the definition
        t2-size-12.5 | refused | Documents.Input.Invalid.PageSize | refused by rule: the page is higher than the document model allows (14400 pt), at the page size of the definition
        t2-size-13.0 | refused | Documents.Input.Invalid.PageSize | refused by rule: the page is higher than the document model allows (14400 pt), at the page size of the definition
        t2-size-13.5 | refused | Documents.Input.Invalid.PageSize | refused by rule: the page is higher than the document model allows (14400 pt), at the page size of the definition
        t2-size-14.0 | open | boxes 0.02/1.36 (0 0 0 0) text 0.073/2.882 (0 -2.882); clips 92, texts 40 | the drift (README, The drift), not built: a growing box whose text needs its designed height or more grows to its text plus about 0.0001 mm (0.000283 pt) and moves what it pushes by that, the same at every size (t2-wrap-6: +0.050 pt after 172 grown boxes), so box tops and clips drift and a baseline that the drift carries across half a thousandth of an inch goes to the next point of the grid
        t2-size-6.0 | refused | Documents.Input.Invalid.PageSize | refused by rule: the page is higher than the document model allows (14400 pt), at the page size of the definition
        t2-size-6.5 | refused | Documents.Input.Invalid.PageSize | refused by rule: the page is higher than the document model allows (14400 pt), at the page size of the definition
        t2-size-7.0 | refused | Documents.Input.Invalid.PageSize | refused by rule: the page is higher than the document model allows (14400 pt), at the page size of the definition
        t2-size-7.5 | refused | Documents.Input.Invalid.PageSize | refused by rule: the page is higher than the document model allows (14400 pt), at the page size of the definition
        t2-size-8.0 | refused | Documents.Input.Invalid.PageSize | refused by rule: the page is higher than the document model allows (14400 pt), at the page size of the definition
        t2-size-8.5 | refused | Documents.Input.Invalid.PageSize | refused by rule: the page is higher than the document model allows (14400 pt), at the page size of the definition
        t2-size-9.0 | refused | Documents.Input.Invalid.PageSize | refused by rule: the page is higher than the document model allows (14400 pt), at the page size of the definition
        t2-size-9.5 | refused | Documents.Input.Invalid.PageSize | refused by rule: the page is higher than the document model allows (14400 pt), at the page size of the definition
        t2-wrap-10 | open | boxes 0.025/4.31 (0 0 0 0) text 0.076/10.184 (0 -10.184); clips 232, texts 144 | the drift (README, The drift), not built: a growing box whose text needs its designed height or more grows to its text plus about 0.0001 mm (0.000283 pt) and moves what it pushes by that, the same at every size (t2-wrap-6: +0.050 pt after 172 grown boxes), so box tops and clips drift and a baseline that the drift carries across half a thousandth of an inch goes to the next point of the grid
        t2-wrap-12 | refused | Documents.Input.Invalid.PageSize | refused by rule: the page is higher than the document model allows (14400 pt), at the page size of the definition
        t2-wrap-14 | refused | Documents.Input.Invalid.PageSize | refused by rule: the page is higher than the document model allows (14400 pt), at the page size of the definition
        t2-wrap-6 | open | boxes 0.051/11.16 (0 0 0 0) text 0.073/12.871 (0 -12.871); clips 362, texts 178 | the drift (README, The drift), not built: a growing box whose text needs its designed height or more grows to its text plus about 0.0001 mm (0.000283 pt) and moves what it pushes by that, the same at every size (t2-wrap-6: +0.050 pt after 172 grown boxes), so box tops and clips drift and a baseline that the drift carries across half a thousandth of an inch goes to the next point of the grid
        t2-wrap-7 | listed | boxes 365.469/6402.21 (0 0 0 0) text 1696.32/57080.917 (0 54864.687); clips 352, texts 315 | the reference keeps the word in a narrower box; no rule known: all three sentences at 7 pt (verify.py); the boxes below move with it, their clips too; above its first exception box also the the drift (README, The drift), not built: a growing box whose text needs its designed height or more grows to its text plus about 0.0001 mm (0.000283 pt) and moves what it pushes by that, the same at every size (t2-wrap-6: +0.050 pt after 172 grown boxes), so box tops and clips drift and a baseline that the drift carries across half a thousandth of an inch goes to the next point of the grid
        t2-wrap-7.5 | open | boxes 0.051/11.076 (0 0 0 0) text 0.074/9.466 (0 -9.466); clips 362, texts 130 | the drift (README, The drift), not built: a growing box whose text needs its designed height or more grows to its text plus about 0.0001 mm (0.000283 pt) and moves what it pushes by that, the same at every size (t2-wrap-6: +0.050 pt after 172 grown boxes), so box tops and clips drift and a baseline that the drift carries across half a thousandth of an inch goes to the next point of the grid
        t2-wrap-8 | listed | boxes 222.75/4221.825 (0 0 0 0) text 1050.625/42195.375 (0 41863.639); clips 328, texts 232 | the reference keeps the word in a narrower box; no rule known: all three sentences at 8 pt (verify.py); the boxes below move with it, their clips too
        t2-wrap-8.5 | listed | boxes 259.809/3829.956 (0 0 0 0) text 608.039/26623.33 (0 26622.182); clips 352, texts 295 | the reference keeps the word in a narrower box; no rule known: all three sentences at 8.5 pt (verify.py); the boxes below move with it, their clips too; above its first exception box also the the drift (README, The drift), not built: a growing box whose text needs its designed height or more grows to its text plus about 0.0001 mm (0.000283 pt) and moves what it pushes by that, the same at every size (t2-wrap-6: +0.050 pt after 172 grown boxes), so box tops and clips drift and a baseline that the drift carries across half a thousandth of an inch goes to the next point of the grid
        t2-wrap-9 | open | boxes 0.023/3.916 (0 0 0 0) text 0.074/3.973 (0 -3.973); clips 222, texts 56 | the drift (README, The drift), not built: a growing box whose text needs its designed height or more grows to its text plus about 0.0001 mm (0.000283 pt) and moves what it pushes by that, the same at every size (t2-wrap-6: +0.050 pt after 172 grown boxes), so box tops and clips drift and a baseline that the drift carries across half a thousandth of an inch goes to the next point of the grid
        t2-wrap-sentences-8-1 | listed | boxes 243.955/3687.065 (0 0 0 0) text 1052.424/44952.199 (0 44802.101); clips 258, texts 240 | the reference keeps the word in a narrower box; no rule known: 'a b c d e g h k', 'minimum unknown' (verify.py); the boxes below move with it, their clips too; above its first exception box also the the drift (README, The drift), not built: a growing box whose text needs its designed height or more grows to its text plus about 0.0001 mm (0.000283 pt) and moves what it pushes by that, the same at every size (t2-wrap-6: +0.050 pt after 172 grown boxes), so box tops and clips drift and a baseline that the drift carries across half a thousandth of an inch goes to the next point of the grid
        t2-wrap-sentences-8-2 | listed | boxes 742.546/12025.614 (0 0 0 0) text 998.279/52287.775 (0 52286.029); clips 254, texts 233 | the reference keeps the word in a narrower box; no rule known: 'AVAVAV WAVE AVAVAV', '1234 5678 9012 3456', 'Order 2026 08 15 sum 99', 'nnnn mmmm uuuu' (verify.py); the boxes below move with it, their clips too; above its first exception box also the the drift (README, The drift), not built: a growing box whose text needs its designed height or more grows to its text plus about 0.0001 mm (0.000283 pt) and moves what it pushes by that, the same at every size (t2-wrap-6: +0.050 pt after 172 grown boxes), so box tops and clips drift and a baseline that the drift carries across half a thousandth of an inch goes to the next point of the grid
        t2-wrap-sentences-8-3 | listed | boxes 20.487/3339.899 (0 0 0 0) text 110.519/3787.017 (0 -1253.241); clips 294, texts 262 | the reference keeps the word in a narrower box; no rule known: 'WWWW MMMM' (verify.py); the boxes below move with it, their clips too
        t2-wrap-sentences-9-1 | open | boxes 0.034/4.73 (0 0 0 0) text 0.073/5.189 (0 -5.189); clips 208, texts 72 | the drift (README, The drift), not built: a growing box whose text needs its designed height or more grows to its text plus about 0.0001 mm (0.000283 pt) and moves what it pushes by that, the same at every size (t2-wrap-6: +0.050 pt after 172 grown boxes), so box tops and clips drift and a baseline that the drift carries across half a thousandth of an inch goes to the next point of the grid
        t2-wrap-sentences-9-2 | open | boxes 0.034/4.644 (0 0 0 0) text 0.073/5.201 (0 -5.201); clips 206, texts 72 | the drift (README, The drift), not built: a growing box whose text needs its designed height or more grows to its text plus about 0.0001 mm (0.000283 pt) and moves what it pushes by that, the same at every size (t2-wrap-6: +0.050 pt after 172 grown boxes), so box tops and clips drift and a baseline that the drift carries across half a thousandth of an inch goes to the next point of the grid
        t2-wrap-sentences-9-3 | listed | boxes 83.128/3159.742 (0 0 0 0) text 799.991/12323.57 (0 9658.258); clips 294, texts 264 | the reference keeps the word in a narrower box; no rule known: 'Wave To Ty Yo Va', 'WWWW MMMM' (verify.py); the boxes below move with it, their clips too
        t3-lines | open | boxes 0 text 0; order 1 | drawing order: one fill is drawn before the item the print draws before it
        t4-box | refused | Documents.Rdl.Unsupported.Expression | refused by rule, outside the reader's subset: The literal '1234.5' is outside the expression subset: it takes whole numbers in decimal digits only
        t5-faces | refused | Documents.Font.NotFound | refused by rule: no bold italic face, none is synthesised (the reference slants the bold face)
        table-borders | equal | 0
        table-borders-plain | equal | 0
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
