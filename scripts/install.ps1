# Builds the plugin and installs it for Revit 2026 (current Windows user only).
# Usage, from the repository folder:  powershell -ExecutionPolicy Bypass -File scripts\install.ps1
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$addins = Join-Path $env:APPDATA 'Autodesk\Revit\Addins\2026'
$target = Join-Path $addins 'ModelChecker'

if (Get-Process Revit -ErrorAction SilentlyContinue) {
    Write-Host 'Revit is open. Close Revit first, then run this again.' -ForegroundColor Yellow
    exit 1
}

Write-Host 'Building...'
dotnet build (Join-Path $repo 'src\ModelChecker.Revit') -c Release --nologo -v q
if ($LASTEXITCODE -ne 0) { Write-Host 'Build failed.' -ForegroundColor Red; exit 1 }

$out = Join-Path $repo 'src\ModelChecker.Revit\bin\Release\net10.0-windows'
New-Item -ItemType Directory -Force $target | Out-Null
Copy-Item (Join-Path $out '*') $target -Recurse -Force
Copy-Item (Join-Path $repo 'src\ModelChecker.Revit\ModelChecker.addin') $addins -Force

Write-Host "Installed to $target" -ForegroundColor Green
Write-Host 'Start Revit. The first time, Revit asks whether to load the plugin: choose "Always Load".'
