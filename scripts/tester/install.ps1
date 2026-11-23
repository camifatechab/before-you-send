# Installs Before You Send for Revit 2026 (current Windows user only). It only copies files: no build.
# Testers: double-click install.cmd in the unzipped folder.
# -Target is for testing the script: it installs into another folder instead of Revit's Addins folder.
# Every message is printed in English and in Spanish.
param(
    [string]$Target = (Join-Path $env:APPDATA 'Autodesk\Revit\Addins\2026'),
    [string]$PluginFolder = (Join-Path $PSScriptRoot 'BeforeYouSend'),
    [string]$AddinFile = (Join-Path $PSScriptRoot 'BeforeYouSend.addin')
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

function Stop-Install([string]$en, [string]$es) {
    Say $en $es 'Yellow'
    Say 'Nothing was installed.' 'No se instaló nada.'
    exit 1
}

if (-not (Test-Path (Join-Path $PluginFolder 'ModelChecker.Revit.dll')) -or -not (Test-Path $AddinFile)) {
    Stop-Install 'The plugin files were not found next to this script. Unzip the whole zip file first (right-click > Extract All), then run install.cmd from the unzipped folder.' `
        'No se encontraron los archivos del complemento junto a este script. Primero descomprima todo el archivo zip (clic derecho > Extraer todo) y luego ejecute install.cmd desde la carpeta descomprimida.'
}

if (Get-Process Revit -ErrorAction SilentlyContinue) {
    Stop-Install 'Revit is open. Save your work, close Revit, then run this again.' `
        'Revit está abierto. Guarde su trabajo, cierre Revit y vuelva a ejecutar esto.'
}

# Whether Revit 2026 is installed: the default folder, Autodesk's registry key, or an entry in the
# Windows list of installed programs (so an install in another folder or drive is found too).
function Test-Revit2026 {
    if (Test-Path (Join-Path $env:ProgramFiles 'Autodesk\Revit 2026\Revit.exe')) { return $true }
    if (Test-Path 'HKLM:\SOFTWARE\Autodesk\Revit\2026') { return $true }
    foreach ($key in 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\*',
                     'HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\*') {
        $hit = Get-ItemProperty $key -ErrorAction SilentlyContinue |
            Where-Object { $_.PSObject.Properties['DisplayName'] -and $_.DisplayName -match '^(Autodesk )?Revit 2026\b' }
        if ($hit) { return $true }
    }
    return $false
}

# Only Revit 2026 is supported. Skipped when -Target is given (testing).
if (-not $PSBoundParameters.ContainsKey('Target')) {
    if (-not (Test-Revit2026) -and -not (Test-Path $Target)) {
        $found = Get-ChildItem (Join-Path $env:ProgramFiles 'Autodesk') -Directory -Filter 'Revit 20*' -ErrorAction SilentlyContinue |
            Where-Object { Test-Path (Join-Path $_.FullName 'Revit.exe') } | ForEach-Object { $_.Name }
        if ($found) { $list = $found -join ', '; $lista = $list } else { $list = 'none'; $lista = 'ninguna' }
        Stop-Install "Revit 2026 was not found on this computer (Revit versions found: $list). Before You Send works only in Revit 2026." `
            "No se encontró Revit 2026 en este equipo (versiones de Revit encontradas: $lista). Before You Send funciona solo en Revit 2026."
    }
}

$dest = Join-Path $Target 'BeforeYouSend'
New-Item -ItemType Directory -Force $dest | Out-Null

# rules.json: the tester's own copy is kept only if they really edited it. A copy that is one of the
# defaults this add-in has shipped is replaced by the new default.
#   rules.shipped.json (hidden) is the default that came with the installed version.
#   KnownDefaults are the defaults shipped before rules.shipped.json existed, as SHA-256 of the text
#   read the way Read-Rules reads it (line endings removed, outer spaces trimmed).
$KnownDefaults = @(
    '10479185b45b5aeb36bb51c11d07e7eebbde1aea9ee8875147c98e772b8d13ac',
    '105f4a213da2150a974b56f2dff78f0f7f696c5351ab51c5fe8edbd4befe8ea3',
    '771104941e5619f036ea8c74c2abfae168b37bf9f46b831df85d4c2e814786f2',
    '95f3e2358e538c80d7641b9780898cd6c4cf86248a28a4b773e9365312770792',
    'a385c60d1629d40a9fca3ef0f3e6f856d1743d217a8a1995e662cd15158f1fed',
    '1099c949e64ac896a33ad21761e2dd097216c75a410fd915c05b9d88c2ca110c'
)
$newRules = Join-Path $PluginFolder 'rules.json'
$oldRules = Join-Path $dest 'rules.json'
$defaultRules = Join-Path $dest 'rules.default.json'
$shippedRules = Join-Path $dest 'rules.shipped.json'
$keepNames = 'rules.json', 'rules.default.json', 'rules.shipped.json'

# Compared as text without line endings, so a file that only differs in CRLF/LF counts as unchanged.
function Read-Rules([string]$path) { ([IO.File]::ReadAllText($path) -replace "`r", '').Trim() }
function Get-TextHash([string]$text) {
    $sha = [Security.Cryptography.SHA256]::Create()
    try { ($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($text)) | ForEach-Object { $_.ToString('x2') }) -join '' }
    finally { $sha.Dispose() }
}
function Test-IsDefault([string]$path) {
    $text = Read-Rules $path
    if ((Test-Path $newRules) -and $text -eq (Read-Rules $newRules)) { return $true }
    if ((Test-Path $shippedRules) -and $text -eq (Read-Rules $shippedRules)) { return $true }
    return $KnownDefaults -contains (Get-TextHash $text)
}

$keptRules = $false
if (Test-Path $newRules) {
    if ((Test-Path $oldRules) -and -not (Test-IsDefault $oldRules)) {
        Copy-Item $newRules $defaultRules -Force
        $keptRules = $true
    } else {
        Copy-Item $newRules $oldRules -Force
        if (Test-Path $defaultRules) { Remove-Item $defaultRules -Force }
    }
    # The new default, kept hidden, so the next install can tell whether rules.json was edited.
    if (Test-Path $shippedRules) { (Get-Item $shippedRules -Force).Attributes = 'Normal' }
    Copy-Item $newRules $shippedRules -Force
    (Get-Item $shippedRules -Force).Attributes = 'Hidden'
}

$packageFiles = @(Get-ChildItem $PluginFolder -File | Where-Object { $_.Name -ne 'rules.json' })
$packageFiles | ForEach-Object { Copy-Item $_.FullName $dest -Force }
Copy-Item $AddinFile $Target -Force

# Files an earlier version installed that this version no longer has are removed.
$packageNames = @($packageFiles | ForEach-Object { $_.Name })
Get-ChildItem $dest -File -Force |
    Where-Object { $keepNames -notcontains $_.Name -and $packageNames -notcontains $_.Name } |
    ForEach-Object { Remove-Item $_.FullName -Force }

# Files from a downloaded zip are marked as coming from the internet; clear that on the installed copy.
Get-ChildItem $dest -File -Force | Unblock-File -ErrorAction SilentlyContinue
Unblock-File (Join-Path $Target 'BeforeYouSend.addin') -ErrorAction SilentlyContinue

Say "Installed to $dest" "Instalado en $dest" 'Green'
if ($keptRules) {
    Say 'Your own rules.json was kept. The new default rules were saved beside it as rules.default.json.' `
        'Se conservó su propio rules.json. Las nuevas reglas predeterminadas se guardaron a su lado como rules.default.json.' 'Yellow'
}

$shared = Join-Path $env:ProgramData 'Autodesk\Revit\Addins\2026\BeforeYouSend.addin'
if (-not $PSBoundParameters.ContainsKey('Target') -and (Test-Path $shared)) {
    Say "Another copy is installed for everyone on this computer at $shared. Remove it, or Revit will warn about a duplicate add-in." `
        "Hay otra copia instalada para todas las personas de este equipo en $shared. Quítela, o Revit avisará de un complemento duplicado." 'Yellow'
}

Say 'Start Revit 2026. The first time, Revit asks whether to load "Before You Send": choose "Always Load".' `
    'Inicie Revit 2026. La primera vez, Revit pregunta si desea cargar "Before You Send": elija "Cargar siempre".'
