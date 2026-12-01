<#
.SYNOPSIS
    Prints the reference cases with Microsoft's ReportViewer and reads the prints back into measured/.
.DESCRIPTION
    Windows only (the rig runs on the .NET Framework 4.8). Builds rig/ (restores the pinned ReportViewer package),
    prints cases/<case>.json to out/<case>.pdf (warnings in out/<case>.log) and runs readback.py over every print,
    which writes measured/<case>.*.txt. Without case names every case is printed.
.EXAMPLE
    pwsh -NoProfile -File measure.ps1
    pwsh -NoProfile -File measure.ps1 t1-width-10 t2-wrap-10
#>
[CmdletBinding(PositionalBinding = $false)]
param(
    # Prints only; the read-back is skipped.
    [switch]$PrintOnly,
    # How the rows reach the report: a DataTable per dataset (table) or a list of objects (objects).
    [ValidateSet('table', 'objects')]
    [string]$Feed = 'table',
    # Appended to the name of each output file.
    [string]$Suffix = '',
    [Parameter(Position = 0, ValueFromRemainingArguments = $true)]
    [string[]]$Cases = @()
)

$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot
$env:MSBUILDDISABLENODEREUSE = '1'

dotnet build (Join-Path $here 'rig/ReportViewerReference.csproj') -c Release -nologo -v q
if ($LASTEXITCODE -ne 0) { throw 'the rig did not build' }

$exe = Join-Path $here 'rig/bin/Release/net48/ReportViewerReference.exe'
$arguments = @('--feed', $Feed)
if ($Suffix) { $arguments += @('--suffix', $Suffix) }
& $exe @arguments @Cases
if ($LASTEXITCODE -ne 0) { throw 'a case failed: see out/<case>.log' }

if ($PrintOnly) { return }

if ($Cases.Count -eq 0) {
    $Cases = Get-ChildItem (Join-Path $here 'cases') -Filter '*.json' | ForEach-Object { $_.BaseName } | Sort-Object
}
# A case that expects a failure has no print: its messages (out/<case>.error.txt) are its measured file.
$pdfs = @()
foreach ($case in $Cases) {
    $definition = Get-Content (Join-Path $here "cases/$case.json") -Raw -Encoding utf8 | ConvertFrom-Json
    if ($definition.PSObject.Properties['fails'] -and $definition.fails) {
        Copy-Item (Join-Path $here "out/$case$Suffix.error.txt") (Join-Path $here "measured/$case$Suffix.error.txt")
    }
    else {
        $pdfs += Join-Path $here "out/$case$Suffix.pdf"
    }
}
if ($pdfs.Count -gt 0) {
    python (Join-Path $here 'readback.py') (Join-Path $here 'measured') @pdfs
    if ($LASTEXITCODE -ne 0) { throw 'the read-back failed' }
}
