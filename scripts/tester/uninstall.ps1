# Removes Before You Send from Revit 2026 (current Windows user only).
# Testers: double-click uninstall.cmd.
# -Target is for testing the script: it removes from another folder instead of Revit's Addins folder.
param(
    [string]$Target = (Join-Path $env:APPDATA 'Autodesk\Revit\Addins\2026')
)
$ErrorActionPreference = 'Stop'

if (Get-Process Revit -ErrorAction SilentlyContinue) {
    Write-Host 'Revit is open. Close Revit, then run this again.' -ForegroundColor Yellow
    Write-Host 'Nothing was removed.'
    exit 1
}

$addin = Join-Path $Target 'BeforeYouSend.addin'
$folder = Join-Path $Target 'BeforeYouSend'
if (-not (Test-Path $addin) -and -not (Test-Path $folder)) {
    Write-Host 'Before You Send is not installed. Nothing to remove.'
    exit 0
}

if (Test-Path $addin) { Remove-Item $addin -Force }
if (Test-Path $folder) { Remove-Item $folder -Recurse -Force }
Write-Host 'Before You Send was removed. Your CSV reports in Documents\Before You Send were not touched.' -ForegroundColor Green
