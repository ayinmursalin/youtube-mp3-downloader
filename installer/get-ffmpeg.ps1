<#
.SYNOPSIS
  Downloads a pinned LGPL (shared) ffmpeg build for Windows x64 into installer\ffmpeg\.

.DESCRIPTION
  Source: BtbN/FFmpeg-Builds GitHub releases. The zip's SHA-256 is checked against the
  release's checksums.sha256 file AND against an optional pinned hash before anything is
  extracted. Only ffmpeg.exe, ffprobe.exe, the DLLs and the licence files are kept.
  Fails unless the build can encode MP3 (libmp3lame) and decode Opus and AAC.

  BtbN prunes old dated "autobuild-*" releases after a while. If the pinned release is gone,
  pick a newer one (https://github.com/BtbN/FFmpeg-Builds/releases), update -ReleaseTag and
  -AssetName, and the pinned hash (or pass -Sha256 '' to trust the release's checksums file).
#>
param(
    [string]$ReleaseTag = 'autobuild-2026-12-07-13-42',
    [string]$AssetName  = 'ffmpeg-n8.1.4-4-g49be4137df-win64-lgpl-shared-8.1.zip',
    [string]$Sha256     = '3bdd93b78ae63c8a03a9d1c8196d134b6755d1aa24e128309443080a9d690d73',
    [string]$OutDir     = (Join-Path $PSScriptRoot 'ffmpeg'),
    [switch]$Force
)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

$base = "https://github.com/BtbN/FFmpeg-Builds/releases/download/$ReleaseTag"
$stamp = Join-Path $OutDir 'BUILD.txt'

function Test-Build([string]$dir) {
    $exe = Join-Path $dir 'ffmpeg.exe'
    if (-not (Test-Path $exe)) { throw "ffmpeg.exe missing in $dir" }
    $enc = (& $exe -hide_banner -encoders 2>&1) -join "`n"
    $dec = (& $exe -hide_banner -decoders 2>&1) -join "`n"
    if ($enc -notmatch '\blibmp3lame\b') { throw 'This ffmpeg build has no libmp3lame encoder.' }
    if ($dec -notmatch '(?m)^\s*\S+\s+opus\b') { throw 'This ffmpeg build has no opus decoder.' }
    if ($dec -notmatch '(?m)^\s*\S+\s+aac\b')  { throw 'This ffmpeg build has no aac decoder.' }
    Write-Host 'ffmpeg check passed: libmp3lame encoder, opus and aac decoders present.'
}

if (-not $Force -and (Test-Path $stamp) -and ((Get-Content $stamp -Raw) -match [regex]::Escape($AssetName))) {
    Write-Host "ffmpeg already present ($AssetName)."
    Test-Build $OutDir
    return
}

$work = Join-Path ([IO.Path]::GetTempPath()) ("ffmpeg-dl-" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null
try {
    $zip = Join-Path $work $AssetName
    Write-Host "Downloading $AssetName ($ReleaseTag)..."
    Invoke-WebRequest "$base/$AssetName" -OutFile $zip -UseBasicParsing
    $sums = Join-Path $work 'checksums.sha256'
    Invoke-WebRequest "$base/checksums.sha256" -OutFile $sums -UseBasicParsing

    $actual = (Get-FileHash $zip -Algorithm SHA256).Hash.ToLowerInvariant()
    $line = Get-Content $sums | Where-Object { $_ -match ('\s\*?' + [regex]::Escape($AssetName) + '$') } | Select-Object -First 1
    if (-not $line) { throw "$AssetName is not listed in the release's checksums.sha256." }
    $published = ($line -split '\s+')[0].ToLowerInvariant()
    if ($actual -ne $published) { throw "SHA-256 mismatch against the release checksums: expected $published, got $actual." }
    if ($Sha256 -and $actual -ne $Sha256.ToLowerInvariant()) { throw "SHA-256 mismatch against the pinned hash: expected $Sha256, got $actual." }
    Write-Host "SHA-256 verified: $actual"

    $x = Join-Path $work 'x'
    Expand-Archive $zip -DestinationPath $x
    $root = Get-ChildItem $x -Directory | Select-Object -First 1
    if (-not $root) { throw 'Unexpected zip layout.' }

    if (Test-Path $OutDir) { Remove-Item $OutDir -Recurse -Force }
    New-Item -ItemType Directory -Path $OutDir | Out-Null
    $bin = Join-Path $root.FullName 'bin'
    foreach ($f in 'ffmpeg.exe', 'ffprobe.exe') { Copy-Item (Join-Path $bin $f) $OutDir }
    Copy-Item (Join-Path $bin '*.dll') $OutDir
    $lic = Get-ChildItem $root.FullName -File | Where-Object { $_.Name -match '^(LICENSE|COPYING)' }
    if (-not $lic) { throw 'No licence file found in the ffmpeg archive.' }
    $lic | Copy-Item -Destination $OutDir

    Test-Build $OutDir
    Set-Content $stamp "$AssetName`r`nrelease: $base`r`nsha256: $actual`r`n"
    $mb = [math]::Round(((Get-ChildItem $OutDir -File | Measure-Object Length -Sum).Sum) / 1MB, 1)
    Write-Host "ffmpeg ready in $OutDir ($mb MB)."
}
catch {
    if (Test-Path $OutDir) { Remove-Item $OutDir -Recurse -Force -ErrorAction SilentlyContinue }
    throw
}
finally {
    Remove-Item $work -Recurse -Force -ErrorAction SilentlyContinue
}
