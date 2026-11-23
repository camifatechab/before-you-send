# Builds Before You Send and makes the zip that testers install from: dist\BeforeYouSend-Revit2026.zip
# Usage, from the repository folder:  powershell -ExecutionPolicy Bypass -File scripts\package.ps1
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$dist = Join-Path $repo 'dist'
$stage = Join-Path $dist 'BeforeYouSend-Revit2026'
$zip = Join-Path $dist 'BeforeYouSend-Revit2026.zip'

Write-Host 'Building...'
dotnet build (Join-Path $repo 'src\ModelChecker.Revit') -c Release --nologo -v q
if ($LASTEXITCODE -ne 0) { Write-Host 'Build failed.' -ForegroundColor Red; exit 1 }
$out = Join-Path $repo 'src\ModelChecker.Revit\bin\Release\net8.0-windows'

if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
if (Test-Path $zip) { Remove-Item $zip -Force }
$plugin = Join-Path $stage 'BeforeYouSend'
New-Item -ItemType Directory -Force $plugin | Out-Null

foreach ($name in 'ModelChecker.Revit.dll', 'ModelChecker.Core.dll', 'ModelChecker.Revit.deps.json', 'rules.json') {
    Copy-Item (Join-Path $out $name) $plugin
}
Copy-Item (Join-Path $repo 'src\ModelChecker.Revit\BeforeYouSend.addin') $stage
Copy-Item (Join-Path $PSScriptRoot 'tester\*') $stage
Copy-Item (Join-Path $repo 'docs\INSTALL-TESTERS.md') $stage
Copy-Item (Join-Path $repo 'docs\INSTALL-TESTERS.es.md') $stage

# Entries are added one by one with '/' in their paths: Windows PowerShell's Compress-Archive
# and ZipFile.CreateFromDirectory write '\', which some unzip tools do not read as folders.
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
$archive = [System.IO.Compression.ZipFile]::Open($zip, 'Create')
try {
    foreach ($file in Get-ChildItem $stage -File -Recurse) {
        $entry = $file.FullName.Substring($stage.Length + 1).Replace('\', '/')
        [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $file.FullName, $entry) | Out-Null
    }
} finally {
    $archive.Dispose()
}

Remove-Item $stage -Recurse -Force
Write-Host "Package ready: $zip" -ForegroundColor Green
