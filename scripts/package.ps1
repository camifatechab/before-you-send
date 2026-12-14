# Builds Before You Send and makes the zip that testers install from: dist\BeforeYouSend-Revit2026.zip
# Usage, from the repository folder:
#   powershell -ExecutionPolicy Bypass -File scripts\package.ps1 -Contact "how testers reach you"
# -Contact replaces the contact placeholder in the packaged guides only; the repository files keep it.
# -OutDir puts the zip in another folder (default: dist in the repository).
# Every message is printed in English and in Spanish.
param(
    [string]$Contact,
    [string]$OutDir
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot

function Say([string]$en, [string]$es, [string]$colour = '') {
    if ($colour) {
        Write-Host $en -ForegroundColor $colour
        Write-Host $es -ForegroundColor $colour
    } else {
        Write-Host $en
        Write-Host $es
    }
}

if ([string]::IsNullOrWhiteSpace($Contact)) {
    Say 'Give the contact testers should send feedback to, for example: -Contact "name@example.com". The guides in the zip would otherwise only say "the person who gave you the plugin". Nothing was packaged.' `
        'Indique el contacto al que los evaluadores deben enviar sus comentarios, por ejemplo: -Contact "nombre@example.com". Si no, las guías del zip dirían que el contacto aún falta. No se creó ningún paquete.' 'Yellow'
    exit 1
}

if ($OutDir) { $dist = [IO.Path]::GetFullPath($OutDir) } else { $dist = Join-Path $repo 'dist' }
$stage = Join-Path $dist 'BeforeYouSend-Revit2026'
$zip = Join-Path $dist 'BeforeYouSend-Revit2026.zip'

Say 'Building...' 'Compilando...'
dotnet build (Join-Path $repo 'src\ModelChecker.Revit') -c Release --nologo -v q
if ($LASTEXITCODE -ne 0) { Say 'Build failed.' 'La compilación falló.' 'Red'; exit 1 }
$out = Join-Path $repo 'src\ModelChecker.Revit\bin\Release\net8.0-windows'

# The DLLs must not carry this computer's user name or folders (see Directory.Build.props).
$dlls = 'ModelChecker.Revit.dll', 'ModelChecker.Core.dll'
$privateWords = @('\Users\', (Split-Path -Leaf $repo))
if ($env:USERNAME -and $env:USERNAME.Length -ge 3) { $privateWords += $env:USERNAME }
foreach ($name in $dlls) {
    $bytes = [IO.File]::ReadAllBytes((Join-Path $out $name))
    $texts = [Text.Encoding]::GetEncoding(28591).GetString($bytes), [Text.Encoding]::Unicode.GetString($bytes)
    foreach ($word in $privateWords) {
        foreach ($text in $texts) {
            if ($text.IndexOf($word, [StringComparison]::OrdinalIgnoreCase) -ge 0) {
                Say "$name contains a folder or user name of this computer. Check Directory.Build.props, then build again. Nothing was packaged." `
                    "$name contiene una carpeta o un nombre de usuario de este equipo. Revise Directory.Build.props y vuelva a compilar. No se creó ningún paquete." 'Red'
                exit 1
            }
        }
    }
}

New-Item -ItemType Directory -Force $dist | Out-Null
if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
if (Test-Path $zip) { Remove-Item $zip -Force }
$plugin = Join-Path $stage 'BeforeYouSend'
New-Item -ItemType Directory -Force $plugin | Out-Null

foreach ($name in ($dlls + 'ModelChecker.Revit.deps.json', 'rules.json')) {
    Copy-Item (Join-Path $out $name) $plugin
}
Copy-Item (Join-Path $repo 'src\ModelChecker.Revit\BeforeYouSend.addin') $stage
Copy-Item (Join-Path $PSScriptRoot 'tester\*') $stage
# The sample model with three planted mistakes, which the guides ask testers to open first.
Copy-Item (Join-Path $repo 'samples\BYS test model.rvt') $stage

# The guides, with the contact filled in, as .md and as .txt (Notepad opens .txt on double-click).
$placeholders = 'the person who gave you the plugin', 'la persona que le dio el complemento'
$utf8Bom = New-Object Text.UTF8Encoding $true
foreach ($guide in 'INSTALL-TESTERS.md', 'INSTALL-TESTERS.es.md') {
    $text = [IO.File]::ReadAllText((Join-Path $repo "docs\$guide"))
    $found = $false
    foreach ($placeholder in $placeholders) {
        if ($text.Contains($placeholder)) { $text = $text.Replace($placeholder, $Contact); $found = $true }
    }
    if (-not $found) {
        Say "The contact placeholder was not found in docs\$guide. Nothing was packaged." `
            "No se encontró el marcador del contacto en docs\$guide. No se creó ningún paquete." 'Red'
        Remove-Item $stage -Recurse -Force
        exit 1
    }
    $text = $text -replace "`r?`n", "`r`n"
    [IO.File]::WriteAllText((Join-Path $stage $guide), $text, $utf8Bom)
    [IO.File]::WriteAllText((Join-Path $stage ([IO.Path]::ChangeExtension($guide, '.txt'))), $text, $utf8Bom)
}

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
Say "Package ready: $zip" "Paquete listo: $zip" 'Green'
