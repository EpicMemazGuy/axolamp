# AXOLA Media Player (AMP) - builds the Microsoft Store MSIX package.
#
# The Microsoft Store re-signs MSIX packages during publishing, so this script
# makes an unsigned package. To install it locally for a test, sign it with a
# self-signed test certificate first (not included here).
#
# Usage (from any folder):
#   powershell -ExecutionPolicy Bypass -File store\build-store-package.ps1
#   powershell -ExecutionPolicy Bypass -File store\build-store-package.ps1 `
#       -IdentityName '12345AxolaInnovative.AXOLA' `
#       -Publisher 'CN=00000000-0000-0000-0000-000000000000'
#
# The Identity, Publisher, PublisherDisplayName and DisplayName defaults are
# placeholders. Replace them with the values from Partner Center before you
# upload the package to the Microsoft Store.

param(
    [string]$IdentityName = 'AxolaInnovative.AXOLAMediaPlayer',
    [string]$Publisher = 'CN=Axola Innovative',
    [string]$PublisherDisplayName = 'Axola Innovative',
    [string]$DisplayName = 'AXOLA Media Player',
    [string]$Version = '1.0.0.0',
    [string]$Configuration = 'Release',
    [string]$OutputDir = ''
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if (-not $OutputDir) { $OutputDir = Join-Path $root 'dist\store' }
$payload = Join-Path $PSScriptRoot 'payload'

if ($Version -notmatch '^\d+\.\d+\.\d+\.\d+$') { throw "Version must have four numbers, like 1.0.0.0." }

# Locate makeappx.exe from the Windows SDK.
$makeappx = $null
$cmd = Get-Command makeappx.exe -ErrorAction SilentlyContinue
if ($cmd) { $makeappx = $cmd.Source }
if (-not $makeappx) {
    $kits = Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10\bin'
    if (Test-Path $kits) {
        $candidates = Get-ChildItem $kits -Directory | Sort-Object Name -Descending |
            ForEach-Object { Join-Path $_.FullName 'x64\makeappx.exe' } |
            Where-Object { Test-Path $_ }
        if ($candidates) { $makeappx = @($candidates)[0] }
    }
}
if (-not $makeappx) { throw 'makeappx.exe was not found. Install the Windows SDK packaging tools.' }
Write-Output "Using $makeappx"

# 1. Publish the self-contained app into the package payload folder.
if (Test-Path $payload) { Remove-Item -Recurse -Force $payload }
$proj = Join-Path $root 'src\AXOLA.App\AXOLA.App.csproj'
& dotnet publish $proj -c $Configuration -p:Platform=x64 -o $payload --nologo
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed ($LASTEXITCODE)." }

# Debug symbol files for the wrapper libraries are not needed in the package.
Get-ChildItem $payload -Filter *.pdb -Recurse -File | Remove-Item -Force

# 2. Add Store tile images.
$assetDir = Join-Path $payload 'Assets\Store'
New-Item -ItemType Directory -Force -Path $assetDir | Out-Null
Copy-Item -Path (Join-Path $PSScriptRoot 'Assets\*.png') -Destination $assetDir -Force

# 3. Fill in the manifest template.
$manifestPath = Join-Path $PSScriptRoot 'AppxManifest.template.xml'
$manifest = [System.IO.File]::ReadAllText($manifestPath)
# Drop the template comments from the packaged manifest.
$manifest = [regex]::Replace($manifest, '(?s)<!--.*?-->', '').Trim()
$esc = [System.Security.SecurityElement]
$manifest = $manifest.Replace('{{IDENTITY_NAME}}', $esc::Escape($IdentityName))
$manifest = $manifest.Replace('{{PUBLISHER}}', $esc::Escape($Publisher))
$manifest = $manifest.Replace('{{PUBLISHER_DISPLAY_NAME}}', $esc::Escape($PublisherDisplayName))
$manifest = $manifest.Replace('{{DISPLAY_NAME}}', $esc::Escape($DisplayName))
$manifest = $manifest.Replace('{{VERSION}}', $Version)
$utf8NoBom = New-Object System.Text.UTF8Encoding($false)
[System.IO.File]::WriteAllText((Join-Path $payload 'AppxManifest.xml'), $manifest, $utf8NoBom)

# 4. Pack the MSIX.
New-Item -ItemType Directory -Force -Path $OutputDir | Out-Null
$outName = 'AXOLA-Media-Player-{0}-x64.msix' -f $Version
$msix = Join-Path $OutputDir $outName
if (Test-Path $msix) { Remove-Item -Force $msix }
& $makeappx pack /d $payload /p $msix /o
if ($LASTEXITCODE -ne 0) { throw "makeappx pack failed ($LASTEXITCODE)." }

# 5. Remove the temporary payload folder (about 250 MB).
Remove-Item -Recurse -Force $payload

$size = [math]::Round((Get-Item $msix).Length / 1MB, 1)
Write-Output ("MSIX created: {0} ({1} MB)" -f $msix, $size)
Write-Output ("Identity: Name={0} Publisher={1} Version={2}" -f $IdentityName, $Publisher, $Version)
Write-Output "Before Store upload, make sure Name and Publisher match Partner Center > Product identity."
