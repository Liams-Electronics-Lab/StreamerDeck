# Builds dist\: the self contained StreamerDeck.exe, the Moonlight and ViGEmBus installers in redist\, and the docs.
param([string]$Version = '')
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$dist = Join-Path $root 'dist'
$dotnet = if (Test-Path "$env:ProgramFiles\dotnet\dotnet.exe") { "$env:ProgramFiles\dotnet\dotnet.exe" } else { 'dotnet' }

# redist\ in the published source, vendor\ in the working tree
$from = Join-Path $root 'redist'
if (-not (Test-Path $from)) { $from = Join-Path $root 'vendor' }
# Only the installers and their licences; other files kept there are not shipped
$files = Get-ChildItem $from -Recurse -File -Include MoonlightSetup-6.2.0.exe, ViGEmBus*
foreach ($f in 'MoonlightSetup-6.2.0.exe', 'ViGEmBus*.exe') {
    if (-not ($files | Where-Object { $_.Name -like $f })) { throw "missing in ${from}: $f" }
}

if (Test-Path $dist) { Remove-Item $dist -Recurse -Force }
New-Item -ItemType Directory -Force (Join-Path $dist 'redist') | Out-Null

$props = @()
$Version = $Version.TrimStart('v')
if ($Version) { $props = @("-p:Version=$Version") }

& $dotnet publish (Join-Path $root 'src\StreamerDeck.App') -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:DebugType=none @props -o $dist --nologo -v quiet
if ($LASTEXITCODE) { throw 'publish failed' }

$files | Copy-Item -Destination (Join-Path $dist 'redist')
foreach ($f in 'LICENSE', 'LICENSE-MIT.txt', 'NOTICES.txt', 'README.md') {
    if (Test-Path (Join-Path $root $f)) { Copy-Item (Join-Path $root $f) $dist }
}
