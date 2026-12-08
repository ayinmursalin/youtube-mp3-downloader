<#
.SYNOPSIS
  Downloads the pinned official yt-dlp.exe into tools\, where the build picks it up.

.DESCRIPTION
  Source: the yt-dlp GitHub release named by -ReleaseTag. The file's SHA-256 is checked against
  the release's SHA2-256SUMS file AND against the pinned hash before it is kept.

  To move to a newer release, update -ReleaseTag and -Sha256 here, and the tag and SHA-256 in
  installer\THIRD-PARTY-NOTICES.txt, then refresh installer\licenses\yt-dlp-*.txt from that tag.
#>
param(
    [string]$ReleaseTag = '2026.12.06',
    [string]$Sha256     = 'ac8abef21e2c2a6a341cff7969b05497aad40390b22beb5ab1bd1cdcf8792df5',
    [string]$OutFile    = (Join-Path $PSScriptRoot 'yt-dlp.exe'),
    [switch]$Force
)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

if (-not $Force -and (Test-Path $OutFile)) {
    Write-Host "yt-dlp.exe already present ($OutFile)."
    return
}

$base = "https://github.com/yt-dlp/yt-dlp/releases/download/$ReleaseTag"
$work = Join-Path ([IO.Path]::GetTempPath()) ("yt-dlp-dl-" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null
try {
    $exe = Join-Path $work 'yt-dlp.exe'
    Write-Host "Downloading yt-dlp.exe ($ReleaseTag)..."
    Invoke-WebRequest "$base/yt-dlp.exe" -OutFile $exe -UseBasicParsing
    $sums = Join-Path $work 'SHA2-256SUMS'
    Invoke-WebRequest "$base/SHA2-256SUMS" -OutFile $sums -UseBasicParsing

    # .NET hashing rather than Get-FileHash: Windows PowerShell started from PowerShell 7 can't load it.
    $sha = [Security.Cryptography.SHA256]::Create()
    $stream = [IO.File]::OpenRead($exe)
    try { $actual = -join ($sha.ComputeHash($stream) | ForEach-Object { $_.ToString('x2') }) }
    finally { $stream.Dispose(); $sha.Dispose() }
    $line = Get-Content $sums | Where-Object { $_ -match '\s\*?yt-dlp\.exe$' } | Select-Object -First 1
    if (-not $line) { throw "yt-dlp.exe is not listed in the release's SHA2-256SUMS." }
    $published = ($line -split '\s+')[0].ToLowerInvariant()
    if ($actual -ne $published) { throw "SHA-256 mismatch against the release checksums: expected $published, got $actual." }
    if ($Sha256 -and $actual -ne $Sha256.ToLowerInvariant()) { throw "SHA-256 mismatch against the pinned hash: expected $Sha256, got $actual." }
    Write-Host "SHA-256 verified: $actual"

    Move-Item $exe $OutFile -Force
    Write-Host "yt-dlp.exe ready: $OutFile"
}
finally {
    Remove-Item $work -Recurse -Force -ErrorAction SilentlyContinue
}
