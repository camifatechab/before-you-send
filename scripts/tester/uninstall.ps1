# Removes Before You Send from Revit 2026 (current Windows user only).
# Testers: double-click uninstall.cmd.
# -Target is for testing the script: it removes from another folder instead of Revit's Addins folder.
# Every message is printed in English and in Spanish.
param(
    [string]$Target = (Join-Path $env:APPDATA 'Autodesk\Revit\Addins\2026')
)
$ErrorActionPreference = 'Stop'

function Say([string]$en, [string]$es, [string]$colour = '') {
    if ($colour) {
        Write-Host $en -ForegroundColor $colour
        Write-Host $es -ForegroundColor $colour
    } else {
        Write-Host $en
        Write-Host $es
    }
}

if (Get-Process Revit -ErrorAction SilentlyContinue) {
    Say 'Revit is open. Close Revit, then run this again.' 'Revit está abierto. Cierre Revit y vuelva a ejecutar esto.' 'Yellow'
    Say 'Nothing was removed.' 'No se quitó nada.'
    exit 1
}

$addin = Join-Path $Target 'BeforeYouSend.addin'
$folder = Join-Path $Target 'BeforeYouSend'
if (-not (Test-Path $addin) -and -not (Test-Path $folder)) {
    Say 'Before You Send is not installed. Nothing to remove.' 'Before You Send no está instalado. No hay nada que quitar.'
    exit 0
}

if (Test-Path $addin) { Remove-Item $addin -Force }
if (Test-Path $folder) { Remove-Item $folder -Recurse -Force }
Say 'Before You Send was removed. Your CSV reports in Documents\Before You Send were not touched.' `
    'Se quitó Before You Send. Sus informes CSV en Documentos\Before You Send no se tocaron.' 'Green'
