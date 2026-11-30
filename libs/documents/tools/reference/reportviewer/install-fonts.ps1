<#
.SYNOPSIS
    Installs the Lato fonts of the family's assets/fonts/lato for the current user only, or removes them again.
.DESCRIPTION
    ReportViewer does not see a font that the rig adds to its own process (AddFontResourceEx with FR_PRIVATE), nor
    one added to the session without a registry entry: it falls back to Microsoft Sans Serif. It does see a font
    installed for the user: a copy in %LOCALAPPDATA%\Microsoft\Windows\Fonts and a value under
    HKCU\Software\Microsoft\Windows NT\CurrentVersion\Fonts. No administrator rights are needed.
.EXAMPLE
    pwsh -NoProfile -File install-fonts.ps1
    pwsh -NoProfile -File install-fonts.ps1 -Uninstall
#>
param([switch]$Uninstall)

$ErrorActionPreference = 'Stop'
$source = Join-Path $PSScriptRoot '../../../assets/fonts/lato'
$target = Join-Path $env:LOCALAPPDATA 'Microsoft/Windows/Fonts'
$key = 'HKCU:\Software\Microsoft\Windows NT\CurrentVersion\Fonts'
$fonts = @{ 'Lato-Regular.ttf' = 'Lato Regular (TrueType)'; 'Lato-Bold.ttf' = 'Lato Bold (TrueType)'; 'Lato-Italic.ttf' = 'Lato Italic (TrueType)' }

if (-not (Test-Path $key)) { New-Item -Path $key -Force | Out-Null }
foreach ($file in $fonts.Keys | Sort-Object) {
    $path = Join-Path $target $file
    if ($Uninstall) {
        # Removes only a file equal to the family's file, and only the value that points at it.
        $own = (Get-FileHash (Join-Path $source $file) -Algorithm SHA256).Hash
        if (-not (Test-Path $path)) { Write-Output "not installed: $file"; continue }
        if ((Get-FileHash $path -Algorithm SHA256).Hash -ne $own) { Write-Output "kept, differs from the family's file: $path"; continue }
        if ((Get-ItemProperty -Path $key -Name $fonts[$file] -ErrorAction SilentlyContinue).($fonts[$file]) -eq $path) {
            Remove-ItemProperty -Path $key -Name $fonts[$file]
        }
        Remove-Item $path
        Write-Output "removed $file"
    }
    else {
        New-Item -ItemType Directory -Force $target | Out-Null
        Copy-Item (Join-Path $source $file) $path -Force
        Set-ItemProperty -Path $key -Name $fonts[$file] -Value $path
        Write-Output "installed $file"
    }
}
