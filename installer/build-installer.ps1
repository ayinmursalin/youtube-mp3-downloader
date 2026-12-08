<#
.SYNOPSIS
  Builds installer\output\YouTubeMP3Downloader-Setup-<version>.exe (needs Inno Setup 6).

.PARAMETER SignCommand
  Optional code-signing command passed to ISCC as a sign tool, e.g.
  'signtool.exe sign /fd SHA256 /tr http://timestamp.digicert.com /td SHA256 /a $f'.
  Also uncomment the "SignTool=" line in YouTubeMP3Downloader.iss.
#>
param([string]$SignCommand)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent

# Always package a clean publish: anything left in publish\ from earlier (for example a GPL ffmpeg
# copied into publish\ffmpeg by hand) would otherwise be packed into the installer.
$publish = Join-Path $root 'publish'
if (Test-Path -LiteralPath $publish) { Remove-Item -LiteralPath $publish -Recurse -Force }

& cmd.exe /c "`"$root\build.bat`""
if ($LASTEXITCODE -ne 0) { throw 'build.bat failed.' }

& (Join-Path $PSScriptRoot 'get-ffmpeg.ps1')

$exe = Join-Path $root 'publish\YouTubeMP3Downloader.exe'
$vi = (Get-Item $exe).VersionInfo
$raw = if ($vi.ProductVersion) { $vi.ProductVersion } else { $vi.FileVersion }
if ($raw -notmatch '^(\d+)\.(\d+)(?:\.(\d+))?') { throw "Cannot read a version from $exe ($raw)." }
$version = '{0}.{1}.{2}' -f $Matches[1], $Matches[2], $(if ($Matches[3]) { $Matches[3] } else { '0' })
Write-Host "App version: $version"

$candidates = @(
    "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
    "$env:ProgramFiles\Inno Setup 6\ISCC.exe",
    "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"
)
$iscc = $candidates | Where-Object { $_ -and (Test-Path $_) } | Select-Object -First 1
if (-not $iscc) { throw 'Inno Setup 6 not found. Install it with: winget install JRSoftware.InnoSetup' }

$out = Join-Path $PSScriptRoot "output\YouTubeMP3Downloader-Setup-$version.exe"
$isccArgs = @("/DAppVersion=$version")
if ($SignCommand) { $isccArgs += "/Ssigntool=$SignCommand" }
$isccArgs += (Join-Path $PSScriptRoot 'YouTubeMP3Downloader.iss')
if (Test-Path $out) { Remove-Item $out -Force }
& $iscc @isccArgs
if ($LASTEXITCODE -ne 0) { throw "ISCC failed ($LASTEXITCODE)." }

if (-not (Test-Path $out)) { throw "Expected output not found: $out" }
Write-Host "Installer: $out ($([math]::Round((Get-Item $out).Length / 1MB, 1)) MB)"
