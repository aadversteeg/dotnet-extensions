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
/// named in the reason), both held to the kind of their largest difference (<c>text</c> when only text lines differ, so
/// the boxes are equal, else <c>boxes</c>) and its number; <c>refused</c> (the reference refuses the case, or
/// the engine refuses it by rule: the code is held). A case in another state than the table says fails, in either
/// direction, so progress has to be written down.
/// </summary>
public class RenderingCaseTests(ITestOutputHelper output)
{
    /// <summary>The states, one line per case: <c>case | state | largest difference or code | reason</c>.</summary>
    internal const string States = """
        border-body | open | text 1.314 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        border-body-right | open | text 1.266 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        border-body-right-full | open | text 1.266 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        border-rect-edges | open | text 1.314 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        border-rect-edges-plain | open | text 1.314 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        border-solid | open | boxes 6.552 | text rules: a growing box is as high as its lines by the Windows metrics, so the boxes it pushes move
        data-body-aggregate | open | text 1.048 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        data-body-field | open | text 1.048 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        data-body-field-two | refused | Documents.Rdl.Invalid.Reference | the reference refuses it (without specifying a dataset aggregate); so does the reader
        data-boolean-arithmetic | refused | Documents.Rdl.Data.Expression | refused by rule: a value expression fails where the reference prints #Error
        data-boolean-arithmetic-report-nl-nl | refused | Documents.Rdl.Data.Expression | refused by rule: a value expression fails where the reference prints #Error
        data-case-folding | open | text count | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        data-case-folding-nl-nl | open | text count | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        data-case-folding-report-nl-nl | open | text count | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        data-case-folding-report-nl-nl-nl-nl | open | text count | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        data-case-folding-report-nl-nl-tr-tr | open | text count | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        data-case-folding-tr-tr | open | text count | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        data-constant-overflow | refused | Documents.Rdl.Invalid.Expression | the reference refuses it (BC30439); so does the reader
        data-dataset-missing | refused | Documents.Rdl.Data.DataSet | the reference refuses it (Cannot create a data reader for dataset); so does the reader
        data-date-operators | refused | Documents.Rdl.Data.Expression | refused by rule: a value expression fails where the reference prints #Error
        data-date-operators-report-nl-nl | refused | Documents.Rdl.Data.Expression | refused by rule: a value expression fails where the reference prints #Error
        data-date-prints | open | text 1.064 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        data-date-prints-report-nl-nl | open | text 1.064 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        data-decimal-overflow | refused | Documents.Rdl.Data.Expression | refused by rule: a value expression fails where the reference prints #Error
        data-decimal-overflow-report-nl-nl | refused | Documents.Rdl.Data.Expression | refused by rule: a value expression fails where the reference prints #Error
        data-decimal-sum-order | refused | Documents.Rdl.Data.Expression | refused by rule: a value expression fails where the reference prints #Error
        data-decimal-sum-order-report-nl-nl | refused | Documents.Rdl.Data.Expression | refused by rule: a value expression fails where the reference prints #Error
        data-decimal-sum-place | refused | Documents.Rdl.Data.Expression | refused by rule: a value expression fails where the reference prints #Error
        data-decimal-sum-rows | refused | Documents.Rdl.Data.Expression | refused by rule: a value expression fails where the reference prints #Error
        data-decimal-sum-rows-report-nl-nl | refused | Documents.Rdl.Data.Expression | refused by rule: a value expression fails where the reference prints #Error
        data-edges | open | boxes count | text rules: a growing box is as high as its lines by the Windows metrics, so the boxes it pushes move; with that growth the reference needs a second page (pages job)
        data-field-missing | open | text 1.048 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        data-filter-constant-decimal | refused | Documents.Rdl.Invalid.Expression | the reference refuses it (Cannot compare data of types System.Decimal and System.String); so does the reader
        data-filter-constant-int32 | refused | Documents.Rdl.Invalid.Expression | the reference refuses it (Cannot compare data of types System.Int32 and System.String); so does the reader
        data-filter-constant-int64 | refused | Documents.Rdl.Invalid.Expression | the reference refuses it (Cannot compare data of types System.Int64 and System.String); so does the reader
        data-filter-constant-string | open | text 1.056 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        data-filter-constant-text | open | text 1.056 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        data-filter-dataset | open | text 1.064 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        data-filter-mismatch | refused | Documents.Rdl.Invalid.Expression | the reference refuses it (Cannot compare data of types); so does the reader
        data-filter-table | open | text 1.064 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        data-format-dates-de-ch | open | text 1.064 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        data-format-dates-en-us | open | text 1.064 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        data-format-dates-nl-nl | open | text 1.064 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        data-format-edges | open | text 1.064 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        data-format-edges-report-nl-nl | open | text 1.064 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        data-format-mismatch | open | text 1.064 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        data-format-mismatch-report-nl-nl | open | text 1.064 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        data-format-numbers-de-ch | open | text 1.064 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        data-format-numbers-en-us | open | text 1.064 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        data-format-numbers-nl-nl | open | text 1.064 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        data-hidden-error | refused | Documents.Rdl.Invalid.Expression | the reference refuses it (The Hidden expression for the text box); so does the reader
        data-hidden-integer | refused | Documents.Rdl.Invalid.Expression | the reference refuses it (returned a data type that is not valid); so does the reader
        data-hidden-null | open | text 1.048 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        data-language-report-en-us-de-ch | open | text 1.064 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        data-language-report-en-us-en-us | open | text 1.064 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        data-language-report-en-us-nl-nl | open | text 1.064 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        data-language-report-nl-nl-de-ch | open | text 1.064 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        data-language-report-nl-nl-en-us | open | text 1.064 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        data-language-report-nl-nl-nl-nl | open | text 1.064 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        data-language-report-none-de-ch | open | text 1.064 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        data-language-report-none-en-us | open | text 1.064 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        data-language-report-none-nl-nl | open | text 1.064 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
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
        data-parameter-nil-default | open | text 1.048 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        data-parameter-undeclared | refused | Documents.Rdl.Data.Parameter | the reference refuses it (that is not defined in this report); so does the reader
        data-parameters | open | text 1.064 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        data-row-hidden-error | refused | Documents.Rdl.Invalid.Expression | the reference refuses it (The Hidden expression for the tablix); so does the reader
        data-string-boolean | refused | Documents.Rdl.Data.Expression | refused by rule: a value expression fails where the reference prints #Error
        data-string-boolean-report-nl-nl | refused | Documents.Rdl.Data.Expression | refused by rule: a value expression fails where the reference prints #Error
        data-sum-kinds | refused | Documents.Rdl.Data.Expression | refused by rule: a value expression fails where the reference prints #Error
        data-sum-kinds-report-nl-nl | refused | Documents.Rdl.Data.Expression | refused by rule: a value expression fails where the reference prints #Error
        data-sum-overflow | open | text 1.048 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        data-table-groups | refused | Documents.Rdl.Unsupported.Expression | refused by rule, outside the reader's subset: The scope 'ByKind' of Sum names a tablix or a group
        data-table-groups-subset | refused | Documents.Layout.DoesNotFit | refused by rule until the pages job: content that grows past the page area (the body does not break)
        data-table-scopes | refused | Documents.Rdl.Unsupported.Expression | refused by rule, outside the reader's subset: The scope 'Scoped' of Sum names a tablix or a group
        data-table-scopes-subset | refused | Documents.Rdl.Data.Expression | refused by rule: a value expression fails where the reference prints #Error
        data-visibility | open | text 1.064 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        fill-colours | open | text 1.322 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        image-sizing | open | boxes 60 | text rules: a growing box is as high as its lines by the Windows metrics, so the boxes it pushes move; Fit stretches the picture, the image algorithm keeps its proportions
        layout-body-end-grow | open | boxes 6.552 | text rules: a growing box is as high as its lines by the Windows metrics, so the boxes it pushes move
        layout-body-end-grow-consume-false | open | boxes 6.552 | text rules: a growing box is as high as its lines by the Windows metrics, so the boxes it pushes move
        layout-body-end-hidden | open | text 1.306 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        layout-body-end-plain | open | text 1.306 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        layout-body-grow-free | open | boxes 6.552 | text rules: a growing box is as high as its lines by the Windows metrics, so the boxes it pushes move
        layout-body-grow-free-consume-false | open | boxes 6.552 | text rules: a growing box is as high as its lines by the Windows metrics, so the boxes it pushes move
        layout-body-last-grow | open | boxes 6.552 | text rules: a growing box is as high as its lines by the Windows metrics, so the boxes it pushes move
        layout-body-last-hidden | open | text 1.306 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        layout-body-last-hidden-consume-false | open | text 1.306 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        layout-empty-values | open | text 1.29 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        layout-hidden-fixed-constant | open | boxes 6.552 | text rules: a growing box is as high as its lines by the Windows metrics, so the boxes it pushes move
        layout-hidden-fixed-expression | open | boxes 7.826 | text rules: a growing box is as high as its lines by the Windows metrics, so the boxes it pushes move
        layout-hidden-grow-constant | open | text 1.258 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        layout-hidden-grow-expression | open | text 1.314 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        layout-hidden-rectangle | open | text 1.306 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        layout-hidden-rectangle-expression | open | text 1.306 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        layout-hidden-tablix | open | text 1.306 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        layout-hidden-tablix-expression | open | text 1.306 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        layout-hidden-textbox | open | text 1.306 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        layout-hidden-textbox-data-false | open | text 1.306 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        layout-hidden-textbox-expression | open | text 1.306 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        layout-hidden-textbox-false | open | text 1.306 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        layout-hidden-textbox-true | open | text 1.306 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        layout-push-above-fixed | open | boxes 6.552 | text rules: a growing box is as high as its lines by the Windows metrics, so the boxes it pushes move
        layout-push-above-fixed-passed | open | boxes count | text rules: a growing box is as high as its lines by the Windows metrics, so the boxes it pushes move
        layout-push-beside | open | boxes 6.552 | text rules: a growing box is as high as its lines by the Windows metrics, so the boxes it pushes move
        layout-push-chain | open | boxes count | text rules: a growing box is as high as its lines by the Windows metrics, so the boxes it pushes move
        layout-push-chain-pure | open | boxes count | text rules: a growing box is as high as its lines by the Windows metrics, so the boxes it pushes move
        layout-push-gap-0 | open | boxes 7.818 | text rules: a growing box is as high as its lines by the Windows metrics, so the boxes it pushes move
        layout-push-gap-3 | open | boxes 7.842 | text rules: a growing box is as high as its lines by the Windows metrics, so the boxes it pushes move
        layout-push-gap-37 | open | boxes 7.826 | text rules: a growing box is as high as its lines by the Windows metrics, so the boxes it pushes move
        layout-push-no-grow | open | text count | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        layout-push-other-column | open | boxes 7.826 | text rules: a growing box is as high as its lines by the Windows metrics, so the boxes it pushes move
        layout-push-overlap | open | boxes 6.552 | text rules: a growing box is as high as its lines by the Windows metrics, so the boxes it pushes move
        layout-push-partial | open | boxes 7.826 | text rules: a growing box is as high as its lines by the Windows metrics, so the boxes it pushes move
        layout-push-two-above | open | boxes count | text rules: a growing box is as high as its lines by the Windows metrics, so the boxes it pushes move
        layout-rect-beside | open | boxes count | text rules: a growing box is as high as its lines by the Windows metrics, so the boxes it pushes move
        layout-rect-children-push | open | boxes 7.834 | text rules: a growing box is as high as its lines by the Windows metrics, so the boxes it pushes move
        layout-rect-grow | open | boxes 7.826 | text rules: a growing box is as high as its lines by the Windows metrics, so the boxes it pushes move
        layout-rect-grow-consume-false | open | boxes 7.826 | text rules: a growing box is as high as its lines by the Windows metrics, so the boxes it pushes move
        layout-rect-hidden-child | open | text 1.314 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        layout-rect-hidden-child-consume-false | open | text 1.314 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        layout-rect-hidden-child-expression | open | text 1.314 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        layout-rect-hidden-child-expression-consume-false | open | text 1.314 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        layout-rect-hidden-last | open | text 1.314 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        layout-rect-hidden-last-consume-false | open | text 1.314 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        layout-rect-nested | open | boxes count | text rules: a growing box is as high as its lines by the Windows metrics, so the boxes it pushes move
        layout-rect-nested-consume-false | open | boxes count | text rules: a growing box is as high as its lines by the Windows metrics, so the boxes it pushes move
        overlap-kinds | open | boxes 20 | text rules: a growing box is as high as its lines by the Windows metrics, so the boxes it pushes move; Fit stretches the picture, the image algorithm keeps its proportions
        overlap-order | open | text 1.322 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        overlap-push | open | boxes 7.834 | text rules: a growing box is as high as its lines by the Windows metrics, so the boxes it pushes move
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
        page-list-blocks | refused | Documents.Layout.DoesNotFit | refused by rule until the pages job: content that grows past the page area (the body does not break)
        page-list-tall | refused | Documents.Layout.DoesNotFit | refused by rule until the pages job: content that grows past the page area (the body does not break)
        page-list-tall-keep-block | refused | Documents.Layout.DoesNotFit | refused by rule until the pages job: content that grows past the page area (the body does not break)
        page-list-tall-keep-member | refused | Documents.Layout.DoesNotFit | refused by rule until the pages job: content that grows past the page area (the body does not break)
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
        page-row-beside | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body higher than the page area
        page-rules | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body higher than the page area
        page-side-cross | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body higher than the page area
        page-side-cut | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body higher than the page area
        page-table-footer-cross | refused | Documents.Layout.DoesNotFit | refused by rule until the pages job: content that grows past the page area (the body does not break)
        page-table-footer-cross-keep | refused | Documents.Layout.DoesNotFit | refused by rule until the pages job: content that grows past the page area (the body does not break)
        page-table-footer-start | refused | Documents.Layout.DoesNotFit | refused by rule until the pages job: content that grows past the page area (the body does not break)
        page-table-footer-start-keep | refused | Documents.Layout.DoesNotFit | refused by rule until the pages job: content that grows past the page area (the body does not break)
        page-table-group-between | refused | Documents.Layout.DoesNotFit | refused by rule until the pages job: content that grows past the page area (the body does not break)
        page-table-group-inside | refused | Documents.Layout.DoesNotFit | refused by rule until the pages job: content that grows past the page area (the body does not break)
        page-table-group-split | refused | Documents.Layout.DoesNotFit | refused by rule until the pages job: content that grows past the page area (the body does not break)
        page-table-grow | refused | Documents.Layout.DoesNotFit | refused by rule until the pages job: content that grows past the page area (the body does not break)
        page-table-header-both | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body higher than the page area
        page-table-header-cross | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body higher than the page area
        page-table-header-end | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body higher than the page area
        page-table-header-end-keep | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body higher than the page area
        page-table-header-first | refused | Documents.Rdl.Unsupported.Layout | the reference refuses it (The TablixMember must have the same value set for the KeepWithGroup property); so does the reader
        page-table-header-second | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body higher than the page area
        page-table-header-tall | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body higher than the page area
        page-table-header-tall-keep | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body higher than the page area
        page-table-keep-details | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body higher than the page area
        page-table-keep-details-cross | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body higher than the page area
        page-table-keep-fits | refused | Documents.Rdl.Unsupported.Layout | refused by rule until the pages job: a body higher than the page area
        page-table-keep-tall | refused | Documents.Layout.DoesNotFit | refused by rule until the pages job: content that grows past the page area (the body does not break)
        page-table-rows | refused | Documents.Layout.DoesNotFit | refused by rule until the pages job: content that grows past the page area (the body does not break)
        page-tall-text | refused | Documents.Layout.DoesNotFit | refused by rule until the pages job: content that grows past the page area (the body does not break)
        page-tall-text-keep | refused | Documents.Layout.DoesNotFit | refused by rule until the pages job: content that grows past the page area (the body does not break)
        page-tall-text-long | refused | Documents.Layout.DoesNotFit | refused by rule until the pages job: content that grows past the page area (the body does not break)
        page-tall-text-low | refused | Documents.Layout.DoesNotFit | refused by rule until the pages job: content that grows past the page area (the body does not break)
        page-tall-text-low-keep | refused | Documents.Layout.DoesNotFit | refused by rule until the pages job: content that grows past the page area (the body does not break)
        page-zindex | open | text 1.322 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        page-zindex-negative | refused | Documents.Rdl.Invalid.Value | the reference refuses it (The string '-1' is not a valid UInt32 value); so does the reader
        schema-2008-prints | open | text 1.314 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        t1-width-10 | open | text 1.306 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        t1-width-12 | open | text 1.58 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        t1-width-14 | open | text 1.838 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        t1-width-8 | open | text 1.064 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        t1-width-9 | open | text 1.229 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        t2-breaks | refused | Documents.Rdl.Unsupported.Function | refused by rule, outside the reader's subset: The function or name 'vbLf' is outside the expression subset
        t2-digits-8 | open | text count | text rules: wrapping, line height and baselines by the Windows metrics, starts on the mil grid
        t2-glyph-path | open | text 1.306 | text rules: wrapping, line height and baselines by the Windows metrics, starts on the mil grid
        t2-glyphs-8-1 | open | text count | text rules: wrapping, line height and baselines by the Windows metrics, starts on the mil grid
        t2-glyphs-8-2 | open | text count | text rules: wrapping, line height and baselines by the Windows metrics, starts on the mil grid
        t2-glyphs-8-3 | open | text count | text rules: wrapping, line height and baselines by the Windows metrics, starts on the mil grid
        t2-glyphs-8-4 | open | text count | text rules: wrapping, line height and baselines by the Windows metrics, starts on the mil grid
        t2-glyphs-8-5 | open | text count | text rules: wrapping, line height and baselines by the Windows metrics, starts on the mil grid
        t2-size-10.0 | refused | Documents.Input.Invalid.PageSize | refused by rule: the page is higher than the document model allows (14400 pt)
        t2-size-10.5 | refused | Documents.Input.Invalid.PageSize | refused by rule: the page is higher than the document model allows (14400 pt)
        t2-size-11.0 | refused | Documents.Input.Invalid.PageSize | refused by rule: the page is higher than the document model allows (14400 pt)
        t2-size-11.5 | refused | Documents.Input.Invalid.PageSize | refused by rule: the page is higher than the document model allows (14400 pt)
        t2-size-12.0 | refused | Documents.Input.Invalid.PageSize | refused by rule: the page is higher than the document model allows (14400 pt)
        t2-size-12.5 | refused | Documents.Input.Invalid.PageSize | refused by rule: the page is higher than the document model allows (14400 pt)
        t2-size-13.0 | refused | Documents.Input.Invalid.PageSize | refused by rule: the page is higher than the document model allows (14400 pt)
        t2-size-13.5 | refused | Documents.Input.Invalid.PageSize | refused by rule: the page is higher than the document model allows (14400 pt)
        t2-size-14.0 | open | text count | text rules: wrapping, line height and baselines by the Windows metrics, starts on the mil grid
        t2-size-6.0 | refused | Documents.Input.Invalid.PageSize | refused by rule: the page is higher than the document model allows (14400 pt)
        t2-size-6.5 | refused | Documents.Input.Invalid.PageSize | refused by rule: the page is higher than the document model allows (14400 pt)
        t2-size-7.0 | refused | Documents.Input.Invalid.PageSize | refused by rule: the page is higher than the document model allows (14400 pt)
        t2-size-7.5 | refused | Documents.Input.Invalid.PageSize | refused by rule: the page is higher than the document model allows (14400 pt)
        t2-size-8.0 | refused | Documents.Input.Invalid.PageSize | refused by rule: the page is higher than the document model allows (14400 pt)
        t2-size-8.5 | refused | Documents.Input.Invalid.PageSize | refused by rule: the page is higher than the document model allows (14400 pt)
        t2-size-9.0 | refused | Documents.Input.Invalid.PageSize | refused by rule: the page is higher than the document model allows (14400 pt)
        t2-size-9.5 | refused | Documents.Input.Invalid.PageSize | refused by rule: the page is higher than the document model allows (14400 pt)
        t2-wrap-10 | open | text count | text rules: wrapping, line height and baselines by the Windows metrics, starts on the mil grid
        t2-wrap-12 | refused | Documents.Input.Invalid.PageSize | refused by rule: the page is higher than the document model allows (14400 pt)
        t2-wrap-14 | refused | Documents.Input.Invalid.PageSize | refused by rule: the page is higher than the document model allows (14400 pt)
        t2-wrap-6 | open | text count | text rules: wrapping, line height and baselines by the Windows metrics, starts on the mil grid
        t2-wrap-7 | open | text count | text rules: wrapping, line height and baselines by the Windows metrics, starts on the mil grid
        t2-wrap-7.5 | open | text count | text rules: wrapping, line height and baselines by the Windows metrics, starts on the mil grid
        t2-wrap-8 | open | text count | text rules: wrapping, line height and baselines by the Windows metrics, starts on the mil grid
        t2-wrap-8.5 | open | text count | text rules: wrapping, line height and baselines by the Windows metrics, starts on the mil grid
        t2-wrap-9 | open | text count | text rules: wrapping, line height and baselines by the Windows metrics, starts on the mil grid
        t2-wrap-sentences-8-1 | open | text count | text rules: wrapping, line height and baselines by the Windows metrics, starts on the mil grid
        t2-wrap-sentences-8-2 | open | text count | text rules: wrapping, line height and baselines by the Windows metrics, starts on the mil grid
        t2-wrap-sentences-8-3 | open | text count | text rules: wrapping, line height and baselines by the Windows metrics, starts on the mil grid
        t2-wrap-sentences-9-1 | open | text count | text rules: wrapping, line height and baselines by the Windows metrics, starts on the mil grid
        t2-wrap-sentences-9-2 | open | text count | text rules: wrapping, line height and baselines by the Windows metrics, starts on the mil grid
        t2-wrap-sentences-9-3 | open | text count | text rules: wrapping, line height and baselines by the Windows metrics, starts on the mil grid
        t3-lines | open | boxes 9 | text rules: a growing box is as high as its lines by the Windows metrics, so the boxes it pushes move
        t4-box | refused | Documents.Rdl.Unsupported.Expression | refused by rule, outside the reader's subset: The literal '1234.5' is outside the expression subset: it takes whole numbers in decimal digits only
        t5-faces | refused | Documents.Font.NotFound | refused by rule: no bold italic face, none is synthesised (the reference slants the bold face)
        table-borders | open | text 1.314 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        table-borders-plain | open | text 1.314 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        table-geometry | open | boxes 2.058 | text rules: a row of one line is 18.184 high by the Windows metrics, above its designed 18
        table-geometry-small | open | text 1.322 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        table-group | open | text 1.322 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        table-grow | open | boxes 7.866 | text rules: a growing box is as high as its lines by the Windows metrics, so the boxes it pushes move
        table-hidden-rows | open | text 1.322 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        table-hidden-whole-none | open | text 1.306 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        table-hidden-whole-rows | open | text 1.314 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        table-in-rectangle | open | text 1.314 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        table-list | open | boxes 7.874 | text rules: a growing box is as high as its lines by the Windows metrics, so the boxes it pushes move
        table-repeat-0 | open | text 1.322 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        table-repeat-1 | open | text 1.322 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        table-repeat-4 | open | text 1.322 | text rules: baselines by the Windows metrics, starts on the mil grid; the boxes are equal
        table-spans | open | boxes 7.834 | text rules: a growing box is as high as its lines by the Windows metrics, so the boxes it pushes move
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
            return ("refused", code, [new ReferencePrint.Difference(rendered.Error.Message, double.PositiveInfinity)]);
        }

        if (fails is not null)
        {
            return ("differs", "printed", [new ReferencePrint.Difference($"the reference refuses: {fails}", double.PositiveInfinity)]);
        }

        var differences = ReferencePrint.Read(ReferenceData.MeasuredFolder, name).Compare(rendered.Value.Output);
        if (differences.Count == 0)
        {
            return ("equal", "0", differences);
        }

        // The kind of the largest difference: "text" when only text lines differ (the boxes are equal), else "boxes".
        var kind = differences.All(difference => difference.OfText) ? "text" : "boxes";
        var largest = differences.Max(difference => difference.By);
        return ("differs", $"{kind} {(double.IsPositiveInfinity(largest) ? "count" : largest.ToString("0.###", CultureInfo.InvariantCulture))}", differences);
    }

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
