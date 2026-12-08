<#
.SYNOPSIS
  Downloads the source code of the bundled yt-dlp and FFmpeg into installer\output\sources\.

.DESCRIPTION
  The installer ships yt-dlp.exe (GPLv3+) and an LGPL FFmpeg build, so their source code goes out
  with every release. The versions are read from the pins in tools\get-yt-dlp.ps1 (-ReleaseTag)
  and installer\get-ffmpeg.ps1 (the commit in -AssetName), so there is one place to change them.

  yt-dlp:  yt-dlp.tar.gz of that release, checked against the release's SHA2-256SUMS.
  FFmpeg:  a tarball of that commit from the official GitHub mirror (github.com/FFmpeg/FFmpeg).
#>
param(
    [string]$OutDir = (Join-Path $PSScriptRoot 'output\sources')
)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$root = Split-Path $PSScriptRoot -Parent

function Get-ParamDefault([string]$script, [string]$name) {
    $ast = [Management.Automation.Language.Parser]::ParseFile($script, [ref]$null, [ref]$null)
    $p = $ast.ParamBlock.Parameters | Where-Object { $_.Name.VariablePath.UserPath -eq $name }
    if (-not $p -or -not $p.DefaultValue) { throw "No default for -$name in $script." }
    $p.DefaultValue.SafeGetValue()
}

function Get-Sha256([string]$path) {
    # .NET hashing rather than Get-FileHash: Windows PowerShell started from PowerShell 7 can't load it.
    $sha = [Security.Cryptography.SHA256]::Create()
    $stream = [IO.File]::OpenRead($path)
    try { -join ($sha.ComputeHash($stream) | ForEach-Object { $_.ToString('x2') }) }
    finally { $stream.Dispose(); $sha.Dispose() }
}

$ytTag = Get-ParamDefault (Join-Path $root 'tools\get-yt-dlp.ps1') 'ReleaseTag'
$ffAsset = Get-ParamDefault (Join-Path $PSScriptRoot 'get-ffmpeg.ps1') 'AssetName'
if ($ffAsset -notmatch '-g([0-9a-f]{7,40})-') { throw "Cannot find an FFmpeg commit in '$ffAsset'." }
$ffShort = $Matches[1]

if (Test-Path $OutDir) { Remove-Item $OutDir -Recurse -Force }
New-Item -ItemType Directory -Path $OutDir | Out-Null

# yt-dlp
$ytBase = "https://github.com/yt-dlp/yt-dlp/releases/download/$ytTag"
$ytFile = Join-Path $OutDir "yt-dlp-$ytTag-source.tar.gz"
Write-Host "Downloading yt-dlp source ($ytTag)..."
Invoke-WebRequest "$ytBase/yt-dlp.tar.gz" -OutFile $ytFile -UseBasicParsing
$sumsFile = Join-Path $OutDir 'SHA2-256SUMS'
Invoke-WebRequest "$ytBase/SHA2-256SUMS" -OutFile $sumsFile -UseBasicParsing
$sums = Get-Content $sumsFile
Remove-Item $sumsFile
$line = $sums | Where-Object { $_ -match '\s\*?yt-dlp\.tar\.gz\s*$' } | Select-Object -First 1
if (-not $line) { throw "yt-dlp.tar.gz is not listed in the release's SHA2-256SUMS." }
$expected = ($line -split '\s+')[0].ToLowerInvariant()
$actual = Get-Sha256 $ytFile
if ($actual -ne $expected) { throw "yt-dlp source SHA-256 mismatch: expected $expected, got $actual." }
Write-Host "yt-dlp source verified: $actual"

# FFmpeg
$headers = @{ Accept = 'application/vnd.github+json' }
if ($env:GITHUB_TOKEN) { $headers.Authorization = "Bearer $env:GITHUB_TOKEN" }
$full = [string](Invoke-RestMethod "https://api.github.com/repos/FFmpeg/FFmpeg/commits/$ffShort" -Headers $headers).sha
if ($full -notmatch '^[0-9a-f]{40}$' -or -not $full.StartsWith($ffShort)) { throw "Cannot resolve FFmpeg commit $ffShort." }
$ffFile = Join-Path $OutDir "ffmpeg-$ffShort-source.tar.gz"
Write-Host "Downloading FFmpeg source ($full)..."
Invoke-WebRequest "https://codeload.github.com/FFmpeg/FFmpeg/tar.gz/$full" -OutFile $ffFile -UseBasicParsing
if ((Get-Item $ffFile).Length -lt 5MB) { throw "The FFmpeg source archive looks too small." }

Get-ChildItem $OutDir -File | ForEach-Object { Write-Host ("{0} ({1} MB)" -f $_.Name, [math]::Round($_.Length / 1MB, 1)) }
