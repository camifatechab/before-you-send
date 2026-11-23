# Installs Before You Send for Revit 2026 (current Windows user only). It only copies files: no build.
# Testers: double-click install.cmd in the unzipped folder.
# -Target is for testing the script: it installs into another folder instead of Revit's Addins folder.
param(
    [string]$Target = (Join-Path $env:APPDATA 'Autodesk\Revit\Addins\2026'),
    [string]$PluginFolder = (Join-Path $PSScriptRoot 'BeforeYouSend'),
    [string]$AddinFile = (Join-Path $PSScriptRoot 'BeforeYouSend.addin')
)
$ErrorActionPreference = 'Stop'

function Stop-Install([string]$message) {
    Write-Host $message -ForegroundColor Yellow
    Write-Host 'Nothing was installed.'
    exit 1
}

if (-not (Test-Path (Join-Path $PluginFolder 'ModelChecker.Revit.dll')) -or -not (Test-Path $AddinFile)) {
    Stop-Install 'The plugin files were not found next to this script. Unzip the whole zip file first (right-click > Extract All), then run install.cmd from the unzipped folder.'
}

if (Get-Process Revit -ErrorAction SilentlyContinue) {
    Stop-Install 'Revit is open. Save your work, close Revit, then run this again.'
}

# Only Revit 2026 is supported. Skipped when -Target is given (testing).
if (-not $PSBoundParameters.ContainsKey('Target')) {
    $revit2026 = Join-Path $env:ProgramFiles 'Autodesk\Revit 2026\Revit.exe'
    if (-not (Test-Path $revit2026) -and -not (Test-Path $Target)) {
        $found = Get-ChildItem (Join-Path $env:ProgramFiles 'Autodesk') -Directory -Filter 'Revit 20*' -ErrorAction SilentlyContinue |
            Where-Object { Test-Path (Join-Path $_.FullName 'Revit.exe') } | ForEach-Object { $_.Name }
        if ($found) { $list = $found -join ', ' } else { $list = 'none' }
        Stop-Install "Revit 2026 was not found on this computer (Revit versions found: $list). Before You Send works only in Revit 2026."
    }
}

$dest = Join-Path $Target 'BeforeYouSend'
New-Item -ItemType Directory -Force $dest | Out-Null

# Keep the tester's own rules.json if they changed it; the new default goes beside it.
$newRules = Join-Path $PluginFolder 'rules.json'
$oldRules = Join-Path $dest 'rules.json'
$defaultRules = Join-Path $dest 'rules.default.json'
# Compared as text without line endings, so a file that only differs in CRLF/LF counts as unchanged.
function Read-Rules([string]$path) { ([IO.File]::ReadAllText($path) -replace "`r", '').Trim() }
$keptRules = $false
if ((Test-Path $oldRules) -and (Test-Path $newRules) -and (Read-Rules $oldRules) -ne (Read-Rules $newRules)) {
    Copy-Item $newRules $defaultRules -Force
    $keptRules = $true
} elseif (Test-Path $newRules) {
    Copy-Item $newRules $oldRules -Force
    if (Test-Path $defaultRules) { Remove-Item $defaultRules -Force }
}

Get-ChildItem $PluginFolder -File | Where-Object { $_.Name -ne 'rules.json' } |
    ForEach-Object { Copy-Item $_.FullName $dest -Force }
Copy-Item $AddinFile $Target -Force

# Files from a downloaded zip are marked as coming from the internet; clear that on the installed copy.
Get-ChildItem $dest -File | Unblock-File -ErrorAction SilentlyContinue
Unblock-File (Join-Path $Target 'BeforeYouSend.addin') -ErrorAction SilentlyContinue

Write-Host "Installed to $dest" -ForegroundColor Green
if ($keptRules) {
    Write-Host 'Your own rules.json was kept. The new default rules were saved beside it as rules.default.json.' -ForegroundColor Yellow
}

$shared = Join-Path $env:ProgramData 'Autodesk\Revit\Addins\2026\BeforeYouSend.addin'
if (-not $PSBoundParameters.ContainsKey('Target') -and (Test-Path $shared)) {
    Write-Host "Another copy is installed for all users at $shared. Remove it, or Revit will warn about a duplicate add-in." -ForegroundColor Yellow
}

Write-Host 'Start Revit 2026. The first time, Revit asks whether to load "Before You Send": choose "Always Load".'
