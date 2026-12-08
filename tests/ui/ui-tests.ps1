<#
.SYNOPSIS
  UI tests for the published app, driven with `winapp ui` against the built-in fake backend.

.DESCRIPTION
  Builds (build.bat) unless -SkipBuild, then launches publish\YouTubeMP3Downloader.exe itself for each
  scenario with YTMP3_FAKE_BACKEND=1 and a fresh YTMP3_DATA_DIR (the real %APPDATA% data is never touched),
  points the save folder at a fresh temp folder, and closes only the processes it started.
  Prints a results table and exits non-zero on any failure. Artifacts (screenshots, test-results.json) go
  to -ArtifactDirectory (default: ui-test-artifacts\<run id>, git-ignored).
#>
param(
    [ValidateSet('local')][string]$Target = 'local',
    [switch]$SkipBuild,
    [ValidateNotNullOrEmpty()][string]$WorkflowId = [guid]::NewGuid().ToString('N'),
    [string]$ArtifactDirectory = (Join-Path '.\ui-test-artifacts' (Get-Date -Format 'yyyyMMdd-HHmmss'))
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$repoRoot = Resolve-Path (Join-Path $PSScriptRoot '..\..')
$exe = Join-Path $repoRoot 'publish\YouTubeMP3Downloader.exe'
$ScopeArgs = @()
$previousWorkflowId = $env:WINAPP_UI_WORKFLOW_ID
$env:WINAPP_UI_WORKFLOW_ID = $WorkflowId
$results = [Collections.Generic.List[object]]::new()
$screenshots = [Collections.Generic.List[string]]::new()
$uiStarted = $false
$script:AppPid = 0
$script:proc = $null
$hwnd = $null

# Fake backend content (see App.xaml.cs)
$videoUrl = 'https://www.youtube.com/watch?v=pAcoBnUr1p0'
$videoTitle = 'Denny Caknan feat. Eri Pras - Pacobaning Urip'
$secondUrl = 'https://www.youtube.com/watch?v=jNQXAC9IVRw'
$playlistUrl = 'https://www.youtube.com/playlist?list=PLfakeDennyCaknan12'

function Invoke-WinAppChecked {
    param([string[]]$Arguments)
    $global:LASTEXITCODE = $null
    $output = @(& winapp @Arguments)
    $code = $global:LASTEXITCODE
    if ($null -eq $code -or $code -ne 0) {
        throw "winapp $($Arguments -join ' ') failed (exit $code). $($output -join "`n")"
    }
    $output
}

function Invoke-Ui {
    param([string[]]$Arguments, [string]$Window)
    $selector = if ($Window) { @('-w', $Window) } else { @('-a', "$($script:AppPid)") }
    Invoke-WinAppChecked (@('ui') + $Arguments + $ScopeArgs + $selector)
}

function Test-UI {
    param([string]$Name, [scriptblock]$Script)
    try {
        & $Script | Out-Null
        $results.Add(@{ name = $Name; status = 'PASS' })
    } catch {
        $results.Add(@{ name = $Name; status = 'FAIL'; detail = "$_" })
        # Keep a picture of what the failure looked like.
        try { Save-Screenshot ("FAIL-{0:D2}.png" -f $results.Count) } catch { }
    }
}

function Save-Screenshot {
    param([string]$Name)
    $path = Join-Path $ArtifactDirectory $Name
    if (Test-Path -LiteralPath $path) { throw "Choose a new evidence path: $path" }
    Invoke-Ui @('screenshot', '--output', $path) -Window $script:hwnd | Out-Null
    if (-not (Test-Path -LiteralPath $path -PathType Leaf) -or (Get-Item -LiteralPath $path).Length -eq 0) {
        throw "Screenshot was not delivered to the host: $path"
    }
    $screenshots.Add($path)
}

# ---------- App lifecycle ----------

function New-TempDir {
    param([string]$Prefix)
    $dir = Join-Path ([IO.Path]::GetTempPath()) ("ytmp3-ui-$Prefix-" + [guid]::NewGuid().ToString('N').Substring(0, 8))
    New-Item -ItemType Directory -Force -Path $dir | Out-Null
    $dir
}

function Stop-App {
    if ($script:proc -and -not $script:proc.HasExited) {
        try { Stop-Process -Id $script:proc.Id -Force } catch { }
        try { $script:proc.WaitForExit(5000) | Out-Null } catch { }
    }
    $script:proc = $null
}

# Starts the published app with the fake backend and the given data dir, then sets the save folder.
function Start-App {
    param([Parameter(Mandatory)][string]$DataDir, [Parameter(Mandatory)][string]$SaveDir)
    Stop-App
    $env:YTMP3_FAKE_BACKEND = '1'
    $env:YTMP3_DATA_DIR = $DataDir
    try { $script:proc = Start-Process -FilePath $exe -PassThru } finally {
        Remove-Item Env:YTMP3_FAKE_BACKEND, Env:YTMP3_DATA_DIR -ErrorAction SilentlyContinue
    }
    $script:AppPid = $script:proc.Id
    $script:uiStarted = $true

    $deadline = [DateTime]::UtcNow.AddSeconds(30)
    $script:hwnd = $null
    while (-not $script:hwnd -and [DateTime]::UtcNow -lt $deadline) {
        Start-Sleep -Milliseconds 500
        if ($script:proc.HasExited) { throw 'The app exited during startup.' }
        try {
            $windows = @(Invoke-Ui @('list-windows', '--json') | ConvertFrom-Json)
            $main = $windows | Where-Object { $_.hwnd -and "$($_.hwnd)" -ne '0' -and $_.title -ne 'PopupHost' } |
                Select-Object -First 1
            if ($main) { $script:hwnd = [string]$main.hwnd }
        } catch { }
    }
    if (-not $script:hwnd) { throw 'No app window found.' }
    Invoke-Ui @('wait-for', 'AddLinkButton', '-t', '15000') | Out-Null
    Invoke-Ui @('set-value', 'FolderBox', $SaveDir) | Out-Null
    Invoke-Ui @('wait-for', 'FolderBox', '--value', $SaveDir, '-t', '3000') | Out-Null
    # A typed folder is committed (and saved) on Enter or when the box loses focus.
    Invoke-Ui @('send-keys', 'enter', '--target', 'FolderBox') | Out-Null
    # Safety guard: the view model must have committed the folder (it saves it to settings.json) before
    # anything can download; otherwise the fake backend would write into the owner's Music folder.
    $settingsFile = Join-Path $DataDir 'settings.json'
    try {
        Wait-Until {
            (Test-Path -LiteralPath $settingsFile) -and
            ((Get-Content -LiteralPath $settingsFile -Raw | ConvertFrom-Json).folder -eq $SaveDir)
        } 'the save folder to be committed to settings.json' 5
    } catch {
        Stop-App
        throw "Save-folder guard failed; app stopped before any test ran. $_"
    }
}

# ---------- Row helpers (rows are list items; AutomationIds repeat per row) ----------

function Get-Elements($nodes) {
    foreach ($node in $nodes) {
        if ($null -ne $node) { $node; Get-Elements $node.children }
    }
}

# One object per list item: Title, Status, History, plus its selector slug.
function Get-Rows {
    $json = Invoke-Ui @('inspect', 'SongList', '--depth', '12', '--json') | ConvertFrom-Json
    $items = @(Get-Elements @($json.windows | ForEach-Object { $_.elements }) | Where-Object { $_.type -eq 'ListItem' })
    foreach ($item in $items) {
        $kids = @(Get-Elements $item.children)
        $text = { param($id) ($kids | Where-Object { $_.automationId -eq $id } | Select-Object -First 1).name }
        [pscustomobject]@{
            Slug = $item.selector; Title = & $text 'RowTitle'; Status = & $text 'RowStatus'
            History = & $text 'RowHistory'; HasUrlBox = [bool]($kids | Where-Object { $_.automationId -eq 'RowUrlBox' })
        }
    }
}

function Wait-Until {
    param([scriptblock]$Condition, [string]$What, [int]$TimeoutSec = 20)
    $deadline = [DateTime]::UtcNow.AddSeconds($TimeoutSec)
    $last = $null
    do {
        try { $last = & $Condition; if ($last -eq $true) { return } } catch { $last = "$_" }
        Start-Sleep -Milliseconds 300
    } while ([DateTime]::UtcNow -lt $deadline)
    throw "Timed out after ${TimeoutSec}s waiting for $What. Last: $last"
}

# Types a link into the first empty row's URL box; the typing pause commits it.
function Add-Link {
    param([string]$Url)
    Invoke-Ui @('wait-for', 'RowUrlBox', '-t', '5000') | Out-Null
    Invoke-Ui @('set-value', 'RowUrlBox', $Url) | Out-Null
}

function Get-ElementProperty {
    param([string]$Selector, [string]$Property)
    $r = Invoke-Ui @('get-property', $Selector, '-p', $Property, '--json') | ConvertFrom-Json
    $r
}

try {
    $ArtifactDirectory = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($ArtifactDirectory)
    New-Item -ItemType Directory -Force -Path $ArtifactDirectory | Out-Null
    Write-Host "Artifacts: $ArtifactDirectory"

    if (-not $SkipBuild) {
        Write-Host 'Building (build.bat)...'
        $buildOut = & cmd /c "`"$(Join-Path $repoRoot 'build.bat')`" 2>&1"
        if ($LASTEXITCODE -ne 0) { throw "build.bat failed:`n$($buildOut | Select-Object -Last 15 | Out-String)" }
    }
    if (-not (Test-Path -LiteralPath $exe)) { throw "Missing $exe; run build.bat." }

    $dataB = New-TempDir 'data-b'
    $saveB = New-TempDir 'save-b'

    # ===== Launch 1: single video, then fill the list =====
    Start-App -DataDir (New-TempDir 'data-a') -SaveDir (New-TempDir 'save-a')
    Test-UI 'Initial screenshot delivered' { Save-Screenshot '01-initial.png' }

    Test-UI 'Video link: RowTitle is the cleaned fake title, RowStatus is Ready' {
        Add-Link $videoUrl
        Invoke-Ui @('wait-for', 'RowTitle', '--value', $videoTitle, '-t', '8000')
        Invoke-Ui @('wait-for', 'RowStatus', '--value', 'Ready', '-t', '5000')
        $rows = @(Get-Rows)
        if ($rows.Count -ne 1) { throw "Expected 1 row, found $($rows.Count)." }
        if ($rows[0].Title -ne $videoTitle -or $rows[0].Status -ne 'Ready') {
            throw "Row 1 is '$($rows[0].Title)' / '$($rows[0].Status)'."
        }
        Save-Screenshot '02-video-ready.png'
    }

    Test-UI 'Add link until 10 rows: AddLinkButton is disabled' {
        for ($i = 2; $i -le 10; $i++) { Invoke-Ui @('invoke', 'AddLinkButton') | Out-Null }
        Wait-Until { @(Get-Rows).Count -eq 10 } 'ten rows'
        Invoke-Ui @('wait-for', 'AddLinkButton', '-p', 'IsEnabled', '--value', 'False', '-t', '3000')
        Save-Screenshot '03-ten-rows.png'
    }

    # ===== Launch 2: playlist picker, then the batch (data dir B is reused by launch 3) =====
    Start-App -DataDir $dataB -SaveDir $saveB

    Test-UI 'Playlist: picker shows "10 of 10 selected"; confirming adds 10 rows and disables AddLinkButton' {
        Add-Link $playlistUrl
        Invoke-Ui @('wait-for', 'PickerLimitText', '-t', '10000')
        Invoke-Ui @('wait-for', 'PickerLimitText', '--value', '10 of 10 selected', '-t', '3000')
        Save-Screenshot '04-picker.png'
        Invoke-Ui @('invoke', 'PickerConfirm')
        Invoke-Ui @('wait-for', 'PickerLimitText', '--gone', '-t', '5000')
        Wait-Until {
            $rows = @(Get-Rows)
            $rows.Count -eq 10 -and @($rows | Where-Object { $_.Status -ne 'Ready' }).Count -eq 0
        } 'ten Ready rows' 40
        Invoke-Ui @('wait-for', 'AddLinkButton', '-p', 'IsEnabled', '--value', 'False', '-t', '3000')
        Save-Screenshot '05-playlist-rows.png'
    }

    Test-UI 'Download all: every row reaches Saved and BatchStatus shows the summary' {
        Invoke-Ui @('invoke', 'DownloadAllButton')
        Wait-Until { @(Get-Rows | Where-Object { $_.Status -match '^Downloading' }).Count -ge 1 } 'a row downloading' 15
        Save-Screenshot '06-downloading.png'
        Wait-Until {
            $rows = @(Get-Rows)
            $rows.Count -eq 10 -and @($rows | Where-Object { $_.Status -ne 'Saved' }).Count -eq 0
        } 'all ten rows Saved' 180
        Invoke-Ui @('wait-for', 'BatchStatus', '--value', '10 saved.', '-t', '5000')
        $files = @(Get-ChildItem -LiteralPath $saveB -Filter '*.mp3')
        if ($files.Count -ne 10) { throw "Expected 10 mp3 files in $saveB, found $($files.Count)." }
        Save-Screenshot '07-all-saved.png'
    }

    # ===== Launch 3: same data dir, history survives a restart =====
    Start-App -DataDir $dataB -SaveDir $saveB

    Test-UI 'Relaunch: a re-pasted downloaded link shows RowHistory starting with "Downloaded"' {
        Add-Link 'https://www.youtube.com/watch?v=fakeSong000'
        Wait-Until {
            $r = @(Get-Rows)
            $r.Count -ge 1 -and $r[0].Status -eq 'Ready' -and $r[0].History -like 'Downloaded*'
        } 'RowHistory "Downloaded ..."' 10
        Save-Screenshot '08-history.png'
    }

    # ===== Launch 4: cancel mid-batch, then the theme =====
    $dataD = New-TempDir 'data-d'
    Start-App -DataDir $dataD -SaveDir (New-TempDir 'save-d')

    Test-UI 'Cancel mid-batch: a row shows Cancelled' {
        Add-Link $videoUrl
        Invoke-Ui @('wait-for', 'RowStatus', '--value', 'Ready', '-t', '8000')
        Invoke-Ui @('invoke', 'AddLinkButton')
        Wait-Until { @(Get-Rows | Where-Object { $_.HasUrlBox }).Count -eq 1 } 'second empty row'
        Add-Link $secondUrl
        Wait-Until { @(Get-Rows | Where-Object { $_.Status -eq 'Ready' }).Count -eq 2 } 'two Ready rows' 10
        Invoke-Ui @('invoke', 'DownloadAllButton')
        Wait-Until { @(Get-Rows | Where-Object { $_.Status -match '^Downloading' }).Count -ge 1 } 'a row downloading' 15
        Invoke-Ui @('invoke', 'CancelButton')
        Wait-Until { @(Get-Rows | Where-Object { $_.Status -eq 'Cancelled' }).Count -ge 1 } 'a Cancelled row' 15
        Invoke-Ui @('wait-for', 'BatchStatus', '--contains', '--value', 'saved before cancelling', '-t', '5000')
        Save-Screenshot '09-cancelled.png'
    }

    Test-UI 'Theme: More options > Theme > Light is checked and remembered' {
        Invoke-Ui @('invoke', 'MoreButton')
        Invoke-Ui @('wait-for', 'ThemeMenu', '-t', '3000')
        Invoke-Ui @('invoke', 'ThemeMenu')
        Invoke-Ui @('wait-for', 'ThemeLightItem', '-t', '3000')
        Invoke-Ui @('invoke', 'ThemeLightItem')
        Invoke-Ui @('wait-for', 'ThemeLightItem', '--gone', '-t', '3000')
        Start-Sleep -Milliseconds 500
        Save-Screenshot '10-light-theme.png'
        # Observable results: the settings file, and the radio item's checked state when the menu is reopened.
        $settings = Get-Content -LiteralPath (Join-Path $dataD 'settings.json') -Raw | ConvertFrom-Json
        if ($settings.theme -ne 'light') { throw "settings.json theme is '$($settings.theme)', expected 'light'." }
        Invoke-Ui @('invoke', 'MoreButton')
        Invoke-Ui @('invoke', 'ThemeMenu')
        Invoke-Ui @('wait-for', 'ThemeLightItem', '-t', '3000')
        $inspect = Invoke-Ui @('inspect', 'ThemeLightItem', '--json') | ConvertFrom-Json
        $item = Get-Elements @($inspect.windows | ForEach-Object { $_.elements }) |
            Where-Object { $_.automationId -eq 'ThemeLightItem' } | Select-Object -First 1
        if ($item.toggleState -ne 'on') { throw "Light item toggleState is '$($item.toggleState)', expected 'on'." }
        Save-Screenshot '11-theme-menu.png'
        Invoke-Ui @('send-keys', 'esc', '--via', 'send-input')
    }
} catch {
    $results.Add(@{ name = 'Target setup / test execution'; status = 'FAIL'; detail = "$_" })
} finally {
    Stop-App
    try {
        if ($uiStarted) { Invoke-WinAppChecked (@('ui', 'yield') + $ScopeArgs) | Out-Null }
    } catch {
        $results.Add(@{ name = 'Release UI workflow'; status = 'FAIL'; detail = "$_" })
    } finally {
        $env:WINAPP_UI_WORKFLOW_ID = $previousWorkflowId
    }
}

$failed = @($results | Where-Object { $_.status -eq 'FAIL' }).Count
$report = [ordered]@{
    target = $Target; workflowId = $WorkflowId
    passed = $results.Count - $failed; failed = $failed
    results = @($results.ToArray()); screenshots = @($screenshots.ToArray())
}
$report | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $ArtifactDirectory 'test-results.json') -Encoding utf8

Write-Host ''
$results | ForEach-Object {
    [pscustomobject]@{ Result = $_.status; Test = $_.name; Detail = $_.detail }
} | Format-Table -AutoSize -Wrap | Out-String -Width 200 | Write-Host
Write-Host "Passed: $($report.passed) | Failed: $failed | Results: $(Join-Path $ArtifactDirectory 'test-results.json')"
if ($failed) { exit 1 }
exit 0
