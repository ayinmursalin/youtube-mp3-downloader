# Renders assets/icon.svg (and icon-small.svg for the small sizes) with Inkscape and packs
# src/App/Assets/AppIcon.ico (PNG frames). Only needed when the artwork changes; the .ico is committed.
param(
    [string]$Inkscape = 'C:\Program Files\Inkscape\bin\inkscape.com',
    [string]$PngDir = (Join-Path $PSScriptRoot 'out')
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$icoPath = Join-Path $root 'src\App\Assets\AppIcon.ico'
New-Item -ItemType Directory -Force $PngDir | Out-Null

$sizes = 16, 20, 24, 32, 40, 48, 64, 256
$frames = foreach ($s in $sizes) {
    $svg = if ($s -le 24) { 'icon-small.svg' } else { 'icon.svg' }
    $png = Join-Path $PngDir "icon-$s.png"
    & $Inkscape (Join-Path $PSScriptRoot $svg) --export-type=png --export-width=$s --export-height=$s --export-filename=$png | Out-Null
    if (-not (Test-Path $png)) { throw "Inkscape did not produce $png" }
    [pscustomobject]@{ Size = $s; Data = [IO.File]::ReadAllBytes($png) }
}

$fs = [IO.File]::Create($icoPath)
$w = New-Object IO.BinaryWriter($fs)
try {
    $w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$frames.Count)   # ICONDIR
    $offset = 6 + 16 * $frames.Count
    foreach ($f in $frames) {                                                    # ICONDIRENTRY
        $dim = if ($f.Size -ge 256) { 0 } else { $f.Size }
        $w.Write([byte]$dim); $w.Write([byte]$dim); $w.Write([byte]0); $w.Write([byte]0)
        $w.Write([uint16]1); $w.Write([uint16]32)
        $w.Write([uint32]$f.Data.Length); $w.Write([uint32]$offset)
        $offset += $f.Data.Length
    }
    foreach ($f in $frames) { $w.Write($f.Data) }
} finally { $w.Dispose() }
Write-Host "Wrote $icoPath ($($frames.Count) frames)"
