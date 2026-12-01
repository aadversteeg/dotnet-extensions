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
        border-body | open | boxes 0 text 1.338/1.338 (-0.024 -1.314); texts 1 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        border-body-right | open | boxes 0 text 1.298/1.298 (-0.032 -1.266); texts 1 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        border-body-right-full | open | boxes 0 text 1.27/1.27 (0.004 -1.266); texts 1 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        border-rect-edges | open | boxes 0 text 1.338/9.222 (-0.168 -9.054); texts 7 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        border-rect-edges-plain | open | boxes 0 text 1.338/9.222 (-0.168 -9.054); texts 7 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        border-solid | open | boxes 13.104/26.208 (0 -6.552 0 -19.656) text 5.65/20.918 (-0.016 -20.726); lines 3, texts 11 | text rules: a growing box is as high as its lines by the Windows metrics, so the boxes it pushes move
        data-body-aggregate | open | boxes 0 text 1.072/4.232 (-0.072 -4.16); texts 4 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        data-body-field | open | boxes 0 text 1.088/2.152 (-0.056 -2.096); texts 2 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        data-body-field-two | refused | Documents.Rdl.Invalid.Reference | the reference refuses it (without specifying a dataset aggregate); so does the reader
        data-boolean-arithmetic | refused | Documents.Rdl.Data.Expression | refused by rule: a value expression fails where the reference prints #Error
        data-boolean-arithmetic-report-nl-nl | refused | Documents.Rdl.Data.Expression | refused by rule: a value expression fails where the reference prints #Error
        data-case-folding | open | boxes 0 text 305.072/1197.84 (-0.032 -633.376); texts 97 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        data-case-folding-nl-nl | open | boxes 0 text 305.072/1197.84 (-0.032 -633.376); texts 97 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        data-case-folding-report-nl-nl | open | boxes 0 text 305.072/1197.84 (-0.032 -633.376); texts 97 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        data-case-folding-report-nl-nl-nl-nl | open | boxes 0 text 305.072/1197.84 (-0.032 -633.376); texts 97 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        data-case-folding-report-nl-nl-tr-tr | open | boxes 0 text 305.072/1197.84 (-0.032 -633.376); texts 97 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        data-case-folding-tr-tr | open | boxes 0 text 305.072/1197.84 (-0.032 -633.376); texts 97 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        data-constant-overflow | refused | Documents.Rdl.Invalid.Expression | the reference refuses it (BC30439); so does the reader
        data-dataset-missing | refused | Documents.Rdl.Data.DataSet | the reference refuses it (Cannot create a data reader for dataset); so does the reader
        data-date-operators | refused | Documents.Rdl.Data.Expression | refused by rule: a value expression fails where the reference prints #Error
        data-date-operators-report-nl-nl | refused | Documents.Rdl.Data.Expression | refused by rule: a value expression fails where the reference prints #Error
        data-date-prints | open | boxes 0 text 1.08/37.664 (-0.224 -37.152); texts 36 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        data-date-prints-report-nl-nl | open | boxes 0 text 1.08/37.728 (-0.384 -37.152); texts 36 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        data-decimal-overflow | refused | Documents.Rdl.Data.Expression | refused by rule: a value expression fails where the reference prints #Error
        data-decimal-overflow-report-nl-nl | refused | Documents.Rdl.Data.Expression | refused by rule: a value expression fails where the reference prints #Error
        data-decimal-sum-order | refused | Documents.Rdl.Data.Expression | refused by rule: a value expression fails where the reference prints #Error
        data-decimal-sum-order-report-nl-nl | refused | Documents.Rdl.Data.Expression | refused by rule: a value expression fails where the reference prints #Error
        data-decimal-sum-place | refused | Documents.Rdl.Data.Expression | refused by rule: a value expression fails where the reference prints #Error
        data-decimal-sum-rows | refused | Documents.Rdl.Data.Expression | refused by rule: a value expression fails where the reference prints #Error
        data-decimal-sum-rows-report-nl-nl | refused | Documents.Rdl.Data.Expression | refused by rule: a value expression fails where the reference prints #Error
        data-edges | open | boxes 0 text 4.544/201.552 (0.464 -200.64); pages 1, texts 53 | text rules: a growing box is as high as its lines by the Windows metrics, so the boxes it pushes move; with that growth the reference needs a second page (pages job)
        data-field-missing | open | boxes 0 text 1.072/3.184 (-0.072 -3.112); texts 3 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        data-filter-constant-decimal | refused | Documents.Rdl.Invalid.Expression | the reference refuses it (Cannot compare data of types System.Decimal and System.String); so does the reader
        data-filter-constant-int32 | refused | Documents.Rdl.Invalid.Expression | the reference refuses it (Cannot compare data of types System.Int32 and System.String); so does the reader
        data-filter-constant-int64 | refused | Documents.Rdl.Invalid.Expression | the reference refuses it (Cannot compare data of types System.Int64 and System.String); so does the reader
        data-filter-constant-string | open | boxes 0 text 1.088/13.608 (0.032 -13.416); texts 13 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        data-filter-constant-text | open | boxes 0 text 1.096/21.992 (0.16 -21.608); texts 21 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        data-filter-dataset | open | boxes 0 text 1.096/27.416 (0.04 -26.96); texts 26 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        data-filter-mismatch | refused | Documents.Rdl.Invalid.Expression | the reference refuses it (Cannot compare data of types); so does the reader
        data-filter-table | open | boxes 0 text 1.136/66.464 (0.464 -65.28); texts 63 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        data-format-dates-de-ch | open | boxes 0 text 1.088/148.724 (-1.532 -146.592); texts 142 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        data-format-dates-en-us | open | boxes 0 text 1.088/148.724 (-1.532 -146.592); texts 142 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        data-format-dates-nl-nl | open | boxes 0 text 1.088/148.724 (-1.532 -146.592); texts 142 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        data-format-edges | open | boxes 0 text 1.104/65.048 (-0.616 -63.92); texts 62 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        data-format-edges-report-nl-nl | open | boxes 0 text 1.104/65.048 (-0.616 -63.92); texts 62 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        data-format-mismatch | open | boxes 0 text 1.104/52.616 (-0.776 -51.584); texts 50 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        data-format-mismatch-report-nl-nl | open | boxes 0 text 1.104/52.616 (-0.776 -51.584); texts 50 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        data-format-numbers-de-ch | open | boxes 0 text 1.104/280.992 (-2.608 -276.48); texts 268 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        data-format-numbers-en-us | open | boxes 0 text 1.104/280.992 (-2.608 -276.48); texts 268 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        data-format-numbers-nl-nl | open | boxes 0 text 1.104/280.992 (-2.608 -276.48); texts 268 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        data-hidden-error | refused | Documents.Rdl.Invalid.Expression | the reference refuses it (The Hidden expression for the text box); so does the reader
        data-hidden-integer | refused | Documents.Rdl.Invalid.Expression | the reference refuses it (returned a data type that is not valid); so does the reader
        data-hidden-null | open | boxes 0 text 1.064/2.12 (-0.008 -2.096); texts 2 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        data-language-report-en-us-de-ch | open | boxes 0 text 1.096/150.768 (-1.152 -148.608); texts 144 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        data-language-report-en-us-en-us | open | boxes 0 text 1.096/150.768 (-1.152 -148.608); texts 144 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        data-language-report-en-us-nl-nl | open | boxes 0 text 1.096/150.768 (-1.152 -148.608); texts 144 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        data-language-report-nl-nl-de-ch | open | boxes 0 text 1.096/150.876 (-1.26 -148.608); texts 144 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        data-language-report-nl-nl-en-us | open | boxes 0 text 1.096/150.876 (-1.26 -148.608); texts 144 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        data-language-report-nl-nl-nl-nl | open | boxes 0 text 1.096/150.876 (-1.26 -148.608); texts 144 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        data-language-report-none-de-ch | open | boxes 0 text 1.096/150.768 (-1.152 -148.608); texts 144 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        data-language-report-none-en-us | open | boxes 0 text 1.096/150.768 (-1.152 -148.608); texts 144 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        data-language-report-none-nl-nl | open | boxes 0 text 1.096/150.768 (-1.152 -148.608); texts 144 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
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
        data-parameter-missing | refused | Documents.Rdl.Data.Parameter | the reference refuses it (have not been specified); so does the reader
        data-parameter-nil-default | open | boxes 0 text 1.064/5.208 (-0.032 -5.144); texts 5 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        data-parameter-undeclared | refused | Documents.Rdl.Data.Parameter | the reference refuses it (that is not defined in this report); so does the reader
        data-parameters | open | boxes 0 text 1.08/24.016 (-0.2 -23.72); texts 23 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        data-row-hidden-error | refused | Documents.Rdl.Invalid.Expression | the reference refuses it (The Hidden expression for the tablix); so does the reader
        data-string-boolean | refused | Documents.Rdl.Data.Expression | refused by rule: a value expression fails where the reference prints #Error
        data-string-boolean-report-nl-nl | refused | Documents.Rdl.Data.Expression | refused by rule: a value expression fails where the reference prints #Error
        data-sum-kinds | refused | Documents.Rdl.Data.Expression | refused by rule: a value expression fails where the reference prints #Error
        data-sum-kinds-report-nl-nl | refused | Documents.Rdl.Data.Expression | refused by rule: a value expression fails where the reference prints #Error
        data-sum-overflow | open | boxes 0 text 1.088/4.232 (-0.072 -4.16); texts 4 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        data-table-groups | refused | Documents.Rdl.Unsupported.Expression | refused by rule, outside the reader's subset: The scope 'ByKind' of Sum names a tablix or a group
        data-table-groups-subset | refused | Documents.Layout.DoesNotFit | refused by rule until the pages job: content that grows past the page area (the body does not break)
        data-table-scopes | refused | Documents.Rdl.Unsupported.Expression | refused by rule, outside the reader's subset: The scope 'Scoped' of Sum names a tablix or a group
        data-table-scopes-subset | refused | Documents.Rdl.Data.Expression | refused by rule: a value expression fails where the reference prints #Error
        data-visibility | open | boxes 0 text 1.12/15.896 (0.136 -15.536); texts 15 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        fill-colours | open | boxes 0 text 1.338/3.942 (-0.048 -3.894); texts 3 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        image-sizing | open | boxes 60/89.656 (0 -6.552 -70 -13.104) text 5.698/10.542 (0.096 -10.446); fills 1, images 3, texts 3 | text rules: a growing box is as high as its lines by the Windows metrics, so the boxes it pushes move; Fit stretches the picture, the image algorithm keeps its proportions
        layout-body-end-grow | open | boxes 6.552/6.552 (0 0 0 -6.552) text 5.69/10.518 (-0.048 -10.47); fills 1, texts 3 | text rules: a growing box is as high as its lines by the Windows metrics, so the boxes it pushes move
        layout-body-end-grow-consume-false | open | boxes 6.552/6.552 (0 0 0 -6.552) text 5.69/10.518 (-0.048 -10.47); fills 1, texts 3 | text rules: a growing box is as high as its lines by the Windows metrics, so the boxes it pushes move
        layout-body-end-hidden | open | boxes 0 text 1.322/1.322 (-0.016 -1.306); texts 1 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        layout-body-end-plain | open | boxes 0 text 1.322/1.322 (-0.016 -1.306); texts 1 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        layout-body-grow-free | open | boxes 6.552/6.552 (0 0 0 -6.552) text 5.65/11.72 (-0.064 -11.656); fills 1, texts 4 | text rules: a growing box is as high as its lines by the Windows metrics, so the boxes it pushes move
        layout-body-grow-free-consume-false | open | boxes 6.552/6.552 (0 0 0 -6.552) text 5.65/11.72 (-0.064 -11.656); fills 1, texts 4 | text rules: a growing box is as high as its lines by the Windows metrics, so the boxes it pushes move
        layout-body-last-grow | open | boxes 6.552/6.552 (0 0 0 -6.552) text 5.666/11.768 (-0.064 -11.704); fills 1, texts 4 | text rules: a growing box is as high as its lines by the Windows metrics, so the boxes it pushes move
        layout-body-last-hidden | open | boxes 0 text 1.322/2.596 (-0.032 -2.564); texts 2 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        layout-body-last-hidden-consume-false | open | boxes 0 text 1.322/2.596 (-0.032 -2.564); texts 2 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        layout-empty-values | open | boxes 0 text 1.322/5.176 (-0.032 -5.112); texts 4 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        layout-hidden-fixed-constant | open | boxes 6.552/6.552 (0 0 0 -6.552) text 5.69/11.824 (-0.064 -11.76); fills 1, texts 4 | text rules: a growing box is as high as its lines by the Windows metrics, so the boxes it pushes move
        layout-hidden-fixed-expression | open | boxes 13.104/19.656 (0 -6.552 0 -13.104) text 7.842/18.36 (-0.064 -18.296); fills 2, texts 4 | text rules: a growing box is as high as its lines by the Windows metrics, so the boxes it pushes move
        layout-hidden-grow-constant | open | boxes 0 text 1.274/1.274 (-0.016 -1.258); texts 1 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        layout-hidden-grow-expression | open | boxes 0 text 1.33/1.33 (-0.016 -1.314); texts 1 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        layout-hidden-rectangle | open | boxes 0 text 1.322/2.636 (-0.032 -2.604); texts 2 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        layout-hidden-rectangle-expression | open | boxes 0 text 1.322/2.604 (-0.032 -2.572); texts 2 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        layout-hidden-tablix | open | boxes 0 text 1.322/2.636 (-0.032 -2.604); texts 2 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        layout-hidden-tablix-expression | open | boxes 0 text 1.322/2.62 (-0.032 -2.588); texts 2 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        layout-hidden-textbox | open | boxes 0 text 1.322/3.958 (-0.008 -3.902); texts 3 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        layout-hidden-textbox-data-false | open | boxes 0 text 1.322/5.232 (-0.024 -5.16); texts 4 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        layout-hidden-textbox-expression | open | boxes 0 text 1.322/3.894 (-0.008 -3.838); texts 3 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        layout-hidden-textbox-false | open | boxes 0 text 1.322/5.232 (-0.024 -5.16); texts 4 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        layout-hidden-textbox-true | open | boxes 0 text 1.322/3.894 (-0.008 -3.838); texts 3 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        layout-push-above-fixed | open | boxes 6.552/6.552 (0 0 0 -6.552) text 5.69/13.154 (-0.088 -13.066); fills 1, texts 5 | text rules: a growing box is as high as its lines by the Windows metrics, so the boxes it pushes move
        layout-push-above-fixed-passed | open | boxes 21.84/32.76 (0 -10.92 0 -21.84) text 5.69/10.518 (-0.048 -10.47); fills 2, texts 9 | text rules: a growing box is as high as its lines by the Windows metrics, so the boxes it pushes move
        layout-push-beside | open | boxes 6.552/6.552 (0 0 0 -6.552) text 5.69/11.856 (-0.024 -11.784); fills 1, texts 4 | text rules: a growing box is as high as its lines by the Windows metrics, so the boxes it pushes move
        layout-push-chain | open | boxes 26.21/78.63 (0 -32.763 0 -45.867) text 5.69/11.848 (-0.024 -11.776); fills 4, texts 12 | text rules: a growing box is as high as its lines by the Windows metrics, so the boxes it pushes move
        layout-push-chain-pure | open | boxes 26.21/78.63 (0 -32.763 0 -45.867) text 5.69/10.518 (-0.048 -10.47); fills 4, texts 11 | text rules: a growing box is as high as its lines by the Windows metrics, so the boxes it pushes move
        layout-push-gap-0 | open | boxes 13.104/19.656 (0 -6.552 0 -13.104) text 7.834/18.352 (-0.064 -18.288); fills 2, texts 4 | text rules: a growing box is as high as its lines by the Windows metrics, so the boxes it pushes move
        layout-push-gap-3 | open | boxes 13.104/19.656 (0 -6.552 0 -13.104) text 7.858/18.376 (-0.064 -18.312); fills 2, texts 4 | text rules: a growing box is as high as its lines by the Windows metrics, so the boxes it pushes move
        layout-push-gap-37 | open | boxes 13.104/19.656 (0 -6.552 0 -13.104) text 7.842/18.36 (-0.064 -18.296); fills 2, texts 4 | text rules: a growing box is as high as its lines by the Windows metrics, so the boxes it pushes move
        layout-push-no-grow | open | boxes 0 text 3.506/6.102 (-0.048 -6.054); texts 4 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        layout-push-other-column | open | boxes 13.104/19.656 (0 -6.552 0 -13.104) text 7.85/18.368 (-0.024 -18.296); fills 2, texts 4 | text rules: a growing box is as high as its lines by the Windows metrics, so the boxes it pushes move
        layout-push-overlap | open | boxes 6.552/6.552 (0 0 0 -6.552) text 5.69/11.84 (-0.04 -11.784); fills 1, texts 4 | text rules: a growing box is as high as its lines by the Windows metrics, so the boxes it pushes move
        layout-push-partial | open | boxes 13.104/19.656 (0 -6.552 0 -13.104) text 7.834/18.352 (-0.04 -18.296); fills 2, texts 4 | text rules: a growing box is as high as its lines by the Windows metrics, so the boxes it pushes move
        layout-push-two-above | open | boxes 21.84/39.312 (0 -10.92 0 -28.392) text 5.706/21.084 (-0.12 -20.964); fills 3, texts 11 | text rules: a growing box is as high as its lines by the Windows metrics, so the boxes it pushes move
        layout-rect-beside | open | boxes 21.84/54.6 (0 -21.84 0 -32.76) text 5.69/10.518 (-0.048 -10.47); fills 3, texts 9 | text rules: a growing box is as high as its lines by the Windows metrics, so the boxes it pushes move
        layout-rect-children-push | open | boxes 13.104/19.656 (0 -6.552 0 -13.104) text 7.858/21.1 (-0.136 -20.964); fills 2, texts 6 | text rules: a growing box is as high as its lines by the Windows metrics, so the boxes it pushes move
        layout-rect-grow | open | boxes 13.104/19.656 (0 -6.552 0 -13.104) text 7.85/19.754 (-0.112 -19.642); fills 2, texts 5 | text rules: a growing box is as high as its lines by the Windows metrics, so the boxes it pushes move
        layout-rect-grow-consume-false | open | boxes 13.104/39.312 (0 -13.104 0 -26.208) text 7.85/26.25 (-0.112 -26.138); fills 4, texts 5 | text rules: a growing box is as high as its lines by the Windows metrics, so the boxes it pushes move
        layout-rect-hidden-child | open | boxes 0 text 1.338/3.958 (-0.064 -3.894); texts 3 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        layout-rect-hidden-child-consume-false | open | boxes 0 text 1.338/3.958 (-0.064 -3.894); texts 3 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        layout-rect-hidden-child-expression | open | boxes 0 text 1.338/3.966 (-0.064 -3.902); texts 3 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        layout-rect-hidden-child-expression-consume-false | open | boxes 0 text 1.338/3.966 (-0.064 -3.902); texts 3 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        layout-rect-hidden-last | open | boxes 0 text 1.338/2.644 (-0.04 -2.604); texts 2 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        layout-rect-hidden-last-consume-false | open | boxes 0 text 1.338/2.644 (-0.04 -2.604); texts 2 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        layout-rect-nested | open | boxes 10.92/21.84 (0 0 0 -21.84) text 5.658/10.422 (0.096 -10.326); fills 2, texts 8 | text rules: a growing box is as high as its lines by the Windows metrics, so the boxes it pushes move
        layout-rect-nested-consume-false | open | boxes 21.84/65.52 (0 -10.92 0 -54.6) text 5.658/10.422 (0.096 -10.326); fills 5, texts 8 | text rules: a growing box is as high as its lines by the Windows metrics, so the boxes it pushes move
        overlap-kinds | open | boxes 20/40 (0 0 0 -40) text 1.346/7.956 (0.16 -7.796); images 2, texts 6 | text rules: a growing box is as high as its lines by the Windows metrics, so the boxes it pushes move; Fit stretches the picture, the image algorithm keeps its proportions
        overlap-order | open | boxes 0 text 1.346/15.864 (0.048 -15.656); texts 12 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        overlap-push | open | boxes 13.104/19.656 (0 -6.552 0 -13.104) text 7.85/19.69 (-0.056 -19.618); fills 2, texts 5 | text rules: a growing box is as high as its lines by the Windows metrics, so the boxes it pushes move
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
        page-image-cross | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body higher than the page area
        page-image-tall | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body higher than the page area
        page-keep-beside | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body higher than the page area
        page-keep-limit-h | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body higher than the page area
        page-keep-limit-hf-h | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a page header or footer, a body higher than the page area
        page-keep-limit-hf-over | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a page header or footer, a body higher than the page area
        page-keep-limit-over | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body higher than the page area
        page-line-end | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body higher than the page area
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
        page-zindex | open | boxes 0 text 1.346/7.98 (0.032 -7.868); texts 6 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        page-zindex-negative | refused | Documents.Rdl.Invalid.Value | the reference refuses it (The string '-1' is not a valid UInt32 value); so does the reader
        schema-2008-prints | open | boxes 0 text 1.338/1.338 (-0.024 -1.314); texts 1 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        t1-width-10 | open | boxes 0 text 1.345/54.581 (-0.286 -53.844); texts 42 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        t1-width-12 | open | boxes 0 text 1.628/65.747 (-0.435 -64.992); texts 42 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        t1-width-14 | open | boxes 0 text 1.895/76.81 (-0.656 -75.924); texts 42 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        t1-width-8 | open | boxes 0 text 1.128/44.358 (-0.786 -43.344); texts 42 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        t1-width-9 | open | boxes 0 text 1.292/51.303 (-0.644 -50.322); texts 42 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        t2-breaks | refused | Documents.Rdl.Unsupported.Function | refused by rule, outside the reader's subset: The function or name 'vbLf' is outside the expression subset
        t2-digits-8 | open | boxes 0 text 2150/73299.176 (-1.824 -72977.698); texts 612 | text rules: wrapping, line height and baselines by the Windows metrics, starts on the mil grid
        t2-glyph-path | open | boxes 0 text 1.322/5.216 (-0.064 -5.152); texts 4 | text rules: wrapping, line height and baselines by the Windows metrics, starts on the mil grid
        t2-glyphs-8-1 | open | boxes 0 text 774.032/22237.78 (-3.904 -20635.206); texts 344 | text rules: wrapping, line height and baselines by the Windows metrics, starts on the mil grid
        t2-glyphs-8-2 | open | boxes 0 text 787.281/27473.325 (-3.776 -26019.957); texts 344 | text rules: wrapping, line height and baselines by the Windows metrics, starts on the mil grid
        t2-glyphs-8-3 | open | boxes 0 text 755.913/32393.821 (-3.824 -31052.961); texts 344 | text rules: wrapping, line height and baselines by the Windows metrics, starts on the mil grid
        t2-glyphs-8-4 | open | boxes 0 text 774.032/22237.78 (-3.904 -20635.206); texts 344 | text rules: wrapping, line height and baselines by the Windows metrics, starts on the mil grid
        t2-glyphs-8-5 | open | boxes 0 text 710.256/9600.182 (-2.368 9089.776); texts 344 | text rules: wrapping, line height and baselines by the Windows metrics, starts on the mil grid
        t2-size-10.0 | refused | Documents.Input.Invalid.PageSize | refused by rule: the page is higher than the document model allows (14400 pt), at the page size of the definition
        t2-size-10.5 | refused | Documents.Input.Invalid.PageSize | refused by rule: the page is higher than the document model allows (14400 pt), at the page size of the definition
        t2-size-11.0 | refused | Documents.Input.Invalid.PageSize | refused by rule: the page is higher than the document model allows (14400 pt), at the page size of the definition
        t2-size-11.5 | refused | Documents.Input.Invalid.PageSize | refused by rule: the page is higher than the document model allows (14400 pt), at the page size of the definition
        t2-size-12.0 | refused | Documents.Input.Invalid.PageSize | refused by rule: the page is higher than the document model allows (14400 pt), at the page size of the definition
        t2-size-12.5 | refused | Documents.Input.Invalid.PageSize | refused by rule: the page is higher than the document model allows (14400 pt), at the page size of the definition
        t2-size-13.0 | refused | Documents.Input.Invalid.PageSize | refused by rule: the page is higher than the document model allows (14400 pt), at the page size of the definition
        t2-size-13.5 | refused | Documents.Input.Invalid.PageSize | refused by rule: the page is higher than the document model allows (14400 pt), at the page size of the definition
        t2-size-14.0 | open | boxes 0 text 1412.438/26928.138 (-2.304 -26134.922); texts 148 | text rules: wrapping, line height and baselines by the Windows metrics, starts on the mil grid
        t2-size-6.0 | refused | Documents.Input.Invalid.PageSize | refused by rule: the page is higher than the document model allows (14400 pt), at the page size of the definition
        t2-size-6.5 | refused | Documents.Input.Invalid.PageSize | refused by rule: the page is higher than the document model allows (14400 pt), at the page size of the definition
        t2-size-7.0 | refused | Documents.Input.Invalid.PageSize | refused by rule: the page is higher than the document model allows (14400 pt), at the page size of the definition
        t2-size-7.5 | refused | Documents.Input.Invalid.PageSize | refused by rule: the page is higher than the document model allows (14400 pt), at the page size of the definition
        t2-size-8.0 | refused | Documents.Input.Invalid.PageSize | refused by rule: the page is higher than the document model allows (14400 pt), at the page size of the definition
        t2-size-8.5 | refused | Documents.Input.Invalid.PageSize | refused by rule: the page is higher than the document model allows (14400 pt), at the page size of the definition
        t2-size-9.0 | refused | Documents.Input.Invalid.PageSize | refused by rule: the page is higher than the document model allows (14400 pt), at the page size of the definition
        t2-size-9.5 | refused | Documents.Input.Invalid.PageSize | refused by rule: the page is higher than the document model allows (14400 pt), at the page size of the definition
        t2-wrap-10 | open | boxes 0 text 1437.314/24395.7 (-4.072 -22753.54); texts 276 | text rules: wrapping, line height and baselines by the Windows metrics, starts on the mil grid
        t2-wrap-12 | refused | Documents.Input.Invalid.PageSize | refused by rule: the page is higher than the document model allows (14400 pt), at the page size of the definition
        t2-wrap-14 | refused | Documents.Input.Invalid.PageSize | refused by rule: the page is higher than the document model allows (14400 pt), at the page size of the definition
        t2-wrap-6 | open | boxes 0 text 1606.047/54578.413 (-5.736 -52778.419); texts 396 | text rules: wrapping, line height and baselines by the Windows metrics, starts on the mil grid
        t2-wrap-7 | open | boxes 0 text 1255.317/15536.235 (-5.012 12134.977); texts 396 | text rules: wrapping, line height and baselines by the Windows metrics, starts on the mil grid
        t2-wrap-7.5 | open | boxes 0 text 1917.785/63436.928 (-5.826 -61178.801); texts 397 | text rules: wrapping, line height and baselines by the Windows metrics, starts on the mil grid
        t2-wrap-8 | open | boxes 0 text 973.412/19707.157 (-3.688 17739.337); texts 276 | text rules: wrapping, line height and baselines by the Windows metrics, starts on the mil grid
        t2-wrap-8.5 | open | boxes 0 text 1860.157/21640.501 (-5.574 -15848.728); texts 396 | text rules: wrapping, line height and baselines by the Windows metrics, starts on the mil grid
        t2-wrap-9 | open | boxes 0 text 1275.965/22206.244 (-4.076 -20322.76); texts 276 | text rules: wrapping, line height and baselines by the Windows metrics, starts on the mil grid
        t2-wrap-sentences-8-1 | open | boxes 0 text 850.367/10874.114 (-40.22 3231.46); texts 276 | text rules: wrapping, line height and baselines by the Windows metrics, starts on the mil grid
        t2-wrap-sentences-8-2 | open | boxes 0 text 811.199/30884.203 (-0.792 30456.827); texts 276 | text rules: wrapping, line height and baselines by the Windows metrics, starts on the mil grid
        t2-wrap-sentences-8-3 | open | boxes 0 text 918.825/21957.475 (-44.008 -19305.733); texts 276 | text rules: wrapping, line height and baselines by the Windows metrics, starts on the mil grid
        t2-wrap-sentences-9-1 | open | boxes 0 text 938.549/24720.112 (-44.578 -22178.533); texts 276 | text rules: wrapping, line height and baselines by the Windows metrics, starts on the mil grid
        t2-wrap-sentences-9-2 | open | boxes 0 text 869.574/23906.367 (-2.382 -21792.985); texts 276 | text rules: wrapping, line height and baselines by the Windows metrics, starts on the mil grid
        t2-wrap-sentences-9-3 | open | boxes 0 text 933.174/20145.724 (-48.514 -16884.918); texts 276 | text rules: wrapping, line height and baselines by the Windows metrics, starts on the mil grid
        t3-lines | open | boxes 9/137.088 (0 0 0 -137.088) text 7.838/262.951 (-0.24 -261.751); fills 30, order 1, texts 90 | text rules: a growing box is as high as its lines by the Windows metrics, so the boxes it pushes move
        t4-box | refused | Documents.Rdl.Unsupported.Expression | refused by rule, outside the reader's subset: The literal '1234.5' is outside the expression subset: it takes whole numbers in decimal digits only
        t5-faces | refused | Documents.Font.NotFound | refused by rule: no bold italic face, none is synthesised (the reference slants the bold face)
        table-borders | open | boxes 0 text 1.338/7.812 (-0.12 -7.692); texts 6 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        table-borders-plain | open | boxes 0 text 1.338/11.634 (-0.048 -11.538); texts 9 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        table-geometry | open | boxes 1.474/15.483 (0 -6.269 0 -9.214) text 2.074/31.15 (-0.064 -30.99); fills 17, texts 19 | text rules: a row of one line is 18.184 high by the Windows metrics, above its designed 18
        table-geometry-small | open | boxes 0 text 1.338/16.914 (-0.048 -16.802); texts 13 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        table-group | open | boxes 0 text 1.354/22.298 (-0.168 -21.938); texts 17 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        table-grow | open | boxes 13.104/157.248 (0 -65.52 0 -91.728) text 7.882/99.354 (-0.048 -99.178); fills 14, texts 21 | text rules: a growing box is as high as its lines by the Windows metrics, so the boxes it pushes move
        table-hidden-rows | open | boxes 0 text 1.354/9.23 (-0.024 -9.078); texts 7 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        table-hidden-whole-none | open | boxes 0 text 1.322/2.604 (-0.032 -2.572); texts 2 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        table-hidden-whole-rows | open | boxes 0 text 1.33/10.416 (-0.152 -10.264); texts 8 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        table-in-rectangle | open | boxes 0 text 1.346/11.826 (-0.24 -11.586); texts 9 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        table-list | open | boxes 13.104/98.28 (0 -39.312 0 -58.968) text 7.89/55.192 (0.208 -54.952); fills 9, texts 12 | text rules: a growing box is as high as its lines by the Windows metrics, so the boxes it pushes move
        table-repeat-0 | open | boxes 0 text 1.346/6.626 (-0.096 -6.53); texts 5 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        table-repeat-1 | open | boxes 0 text 1.346/9.214 (-0.136 -9.078); texts 7 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        table-repeat-4 | open | boxes 0 text 1.346/17.098 (-0.256 -16.842); texts 13 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        table-spans | open | boxes 13.104/58.968 (0 -19.656 0 -39.312) text 7.85/48.562 (-0.296 -48.218); fills 6, texts 17 | text rules: a growing box is as high as its lines by the Windows metrics, so the boxes it pushes move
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
