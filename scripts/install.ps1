# Builds Before You Send and installs it for Revit 2026 (current Windows user only). For development.
# Testers do not need this: they use the zip made by scripts\package.ps1.
# Usage, from the repository folder:  powershell -ExecutionPolicy Bypass -File scripts\install.ps1
# -Target is for testing the script: it installs into another folder instead of Revit's Addins folder.
# Every message is printed in English and in Spanish.
param(
    [string]$Target = (Join-Path $env:APPDATA 'Autodesk\Revit\Addins\2026')
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$addins = $Target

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
    Say 'Revit is open. Close Revit first, then run this again.' 'Revit está abierto. Primero cierre Revit y vuelva a ejecutar esto.' 'Yellow'
    exit 1
}

Say 'Building...' 'Compilando...'
dotnet build (Join-Path $repo 'src\ModelChecker.Revit') -c Release --nologo -v q
if ($LASTEXITCODE -ne 0) { Say 'Build failed.' 'La compilación falló.' 'Red'; exit 1 }

# Remove the copy installed under the project's earlier name, "Model Checker" (same add-in id).
$old = Join-Path $addins 'ModelChecker.addin'
if (Test-Path $old) {
    Remove-Item $old -Force
    Remove-Item (Join-Path $addins 'ModelChecker') -Recurse -Force -ErrorAction SilentlyContinue
    Say 'Removed the earlier "Model Checker" install.' 'Se quitó la instalación anterior de "Model Checker".'
}

# The same copy step testers use, so rules.json is handled the same way here: a default copy
# (current, hidden rules.shipped.json, or an earlier shipped default) is replaced; an edited one is kept.
$copy = @{}
if ($PSBoundParameters.ContainsKey('Target')) { $copy.Target = $Target }
& (Join-Path $PSScriptRoot 'tester\install.ps1') @copy `
    -PluginFolder (Join-Path $repo 'src\ModelChecker.Revit\bin\Release\net8.0-windows') `
    -AddinFile (Join-Path $repo 'src\ModelChecker.Revit\BeforeYouSend.addin')
exit $LASTEXITCODE
