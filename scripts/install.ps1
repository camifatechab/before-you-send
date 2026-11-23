# Builds Before You Send and installs it for Revit 2026 (current Windows user only). For development.
# Testers do not need this: they use the zip made by scripts\package.ps1.
# Usage, from the repository folder:  powershell -ExecutionPolicy Bypass -File scripts\install.ps1
# -Target is for testing the script: it installs into another folder instead of Revit's Addins folder.
param(
    [string]$Target = (Join-Path $env:APPDATA 'Autodesk\Revit\Addins\2026')
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$addins = $Target

if (Get-Process Revit -ErrorAction SilentlyContinue) {
    Write-Host 'Revit is open. Close Revit first, then run this again.' -ForegroundColor Yellow
    exit 1
}

Write-Host 'Building...'
dotnet build (Join-Path $repo 'src\ModelChecker.Revit') -c Release --nologo -v q
if ($LASTEXITCODE -ne 0) { Write-Host 'Build failed.' -ForegroundColor Red; exit 1 }

# Remove the copy installed under the project's earlier name, "Model Checker" (same add-in id).
$old = Join-Path $addins 'ModelChecker.addin'
if (Test-Path $old) {
    Remove-Item $old -Force
    Remove-Item (Join-Path $addins 'ModelChecker') -Recurse -Force -ErrorAction SilentlyContinue
    Write-Host 'Removed the earlier "Model Checker" install.'
}

# The same copy step testers use, so an edited rules.json is kept here too.
$copy = @{}
if ($PSBoundParameters.ContainsKey('Target')) { $copy.Target = $Target }
& (Join-Path $PSScriptRoot 'tester\install.ps1') @copy `
    -PluginFolder (Join-Path $repo 'src\ModelChecker.Revit\bin\Release\net8.0-windows') `
    -AddinFile (Join-Path $repo 'src\ModelChecker.Revit\BeforeYouSend.addin')
exit $LASTEXITCODE
