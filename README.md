# YouTube MP3 Downloader

[![CI](https://github.com/ayinmursalin/youtube-mp3-downloader/actions/workflows/ci.yml/badge.svg)](https://github.com/ayinmursalin/youtube-mp3-downloader/actions/workflows/ci.yml)
[![Latest release](https://img.shields.io/github/v/release/ayinmursalin/youtube-mp3-downloader)](https://github.com/ayinmursalin/youtube-mp3-downloader/releases/latest)

A small Windows app that saves the audio of a YouTube video as an MP3.
Built with WinUI 3 (Windows App SDK) and C# / .NET 10, using
[yt-dlp](https://github.com/yt-dlp/yt-dlp) to download and [ffmpeg](https://ffmpeg.org/) to convert.

## Features

- **Song list, up to 10.** The window starts with one empty row: paste a link (or use Paste) and the
  row loads the thumbnail, a cleaned title, the estimated MP3 size and a status. **Add link** adds
  another row, up to 10. Pasting a link that is already in the list highlights the existing row.
- **Playlists.** A playlist link opens a picker with a checkbox per song (the first 100 songs, and it
  says when there are more). You can tick as many songs as there are free rows; nothing is added until
  you confirm. A link to one video that also names a playlist adds just that video, with a
  **Choose songs from this playlist** action on its row.
- **One quality and one folder per batch.** Low (128 kbps), Medium (192) or High (320), each showing
  the estimated size, and one save folder (defaults to your Music folder).
- **Sequential downloads.** **Download all** saves the rows one at a time, in list order. A failed row
  doesn't stop the batch and can be retried; **Cancel** stops the current song, removes its partial
  files and lets Download all pick the rest up again. The list is locked while a batch runs. Existing
  files are checked up front and you are asked once whether to replace them, skip them or cancel.
  Saved rows stay in the list until you choose **Clear finished**.
- **Download history.** Saved songs are remembered by video ID. Rows and the picker show "Downloaded
  7 Dec, Low" (or "Downloaded before, file not found"), and already-downloaded songs start unticked in
  the picker. It is a reminder only: you can always download again. **Clear download history** is in
  the ⋯ menu (`%APPDATA%\YouTubeMP3Downloader\history.json`).
- **Clean names and tags.** Titles lose things like "(Official Video)" and "| Channel", all-caps titles
  are re-capitalised, and the cleaned name fills the editable file name box. The MP3 gets ID3 artist
  and title (from "Artist - Title") and the video thumbnail as cover art.
- **Keeps itself working.** About once a week, on start, the bundled yt-dlp updates itself in the
  background (you are told only when it actually updated). **Update downloader** in the ⋯ menu does it
  on demand.
- ⋯ menu: Theme (Same as Windows / Light / Dark), Update downloader and Clear download history.
- Remembers your folder, quality, theme and open-folder choice
  (`%APPDATA%\YouTubeMP3Downloader\settings.json`).
- Ships as a per-user installer (see below).

## Install

Run `YouTubeMP3Downloader-Setup-<version>.exe` (built as described below, or one you were given).
It installs for your user only (no admin prompt) into
`%LOCALAPPDATA%\Programs\YouTube MP3 Downloader`, adds a Start menu entry (and an optional
desktop shortcut) and appears in Windows' installed apps with an uninstaller. ffmpeg and yt-dlp
are included, so nothing else needs installing. Installing a newer version over an older one
upgrades it in place (the running app is closed first). Uninstalling removes the app but keeps
your settings and history in `%APPDATA%\YouTubeMP3Downloader`.

The installer isn't code-signed yet, so Windows SmartScreen may say "Windows protected your PC"
or "unknown publisher": choose **More info**, then **Run anyway**.

## Run without installing

Open `publish\YouTubeMP3Downloader.exe` after building.

The whole `publish` folder (~100 MB) is the app: to move it, copy the folder, not just the .exe.
It needs ffmpeg: either `winget install Gyan.FFmpeg`, or put `ffmpeg.exe` (and its DLLs, for a
shared build) in `publish\ffmpeg`.

## Build

Needs the .NET 10 SDK (`winget install Microsoft.DotNet.SDK.10`).
Double-click `build.bat` (it downloads the pinned `yt-dlp.exe` into `tools\` the first time), or
run `tools\get-yt-dlp.ps1` once and then:

```
dotnet publish src\App\YouTubeMP3Downloader.csproj -c Release -o publish
```

## Build installer

Needs Inno Setup 6 (`winget install JRSoftware.InnoSetup`) and the .NET 10 SDK. Run:

```
powershell -ExecutionPolicy Bypass -File installer\build-installer.ps1
```

It runs `build.bat`, downloads the pinned LGPL ffmpeg build (`installer\get-ffmpeg.ps1`, SHA-256
verified, checked for MP3, Opus and AAC support), reads the version from the published exe and
writes `installer\output\YouTubeMP3Downloader-Setup-<version>.exe`. The version comes from
`<Version>` in `src\App\YouTubeMP3Downloader.csproj`.

To sign the installer later, uncomment `SignTool=` in `installer\YouTubeMP3Downloader.iss` and
pass `-SignCommand '<signtool command ending in $f>'` to `build-installer.ps1`.

## Releasing

Releases are built by GitHub Actions (`.github/workflows/release.yml`):

1. Set the new `<Version>` in `src\App\YouTubeMP3Downloader.csproj` and commit it.
2. Tag that commit with the same version and push the tag:
   ```
   git tag -a v1.2.0 -m "v1.2.0"
   git push origin v1.2.0
   ```

The workflow checks that the tag matches `<Version>` and that `installer\THIRD-PARTY-NOTICES.txt`
names the pinned yt-dlp and ffmpeg builds, then runs the CI workflow (unit tests and app build).
If both pass, it builds the installer, downloads the matching yt-dlp and FFmpeg source code
(`installer\get-sources.ps1`), and publishes a release with the installer, both source archives
and `SHA256SUMS.txt`. A tag with a hyphen,
such as `v1.2.0-beta.1`, becomes a pre-release. Running the workflow by hand from the Actions tab
is a dry run: it builds the same files as a downloadable artifact but publishes nothing.

## Files

- `src\App`: the WinUI 3 app (`YouTubeMP3Downloader.csproj`)
  - `MainWindow.xaml` / `.xaml.cs`, `Views\` (song row, playlist picker): the UI, kept thin
  - `Services\`: Windows implementations of dialogs, shell and UI-thread dispatch
  - `App.xaml`, `AccentButtons.xaml`: app-wide colours (the amber accent) and styles
  - `Assets\`: app icon and images
- `src\Core`: UI-free logic (class library, trim-safe): view models and the download queue
  (`ViewModels`), `YtDlp` (runs `yt-dlp.exe`), `Naming` (title cleaning), `Links` (video ID parsing),
  `Storage` (settings and history), `Audio` (quality, size estimate), `Testing\FakeYtDlp.cs` (fake
  backend used by the unit tests and, with `YTMP3_FAKE_BACKEND=1`, by the UI tests)
- `tests\Core.Tests`: unit tests (`dotnet test YouTubeMP3Downloader.slnx`); the three tests that need
  the network run only with `YTMP3_ONLINE_TESTS=1`
- `tests\ui\ui-tests.ps1`: UI tests against the published app with a fake backend
  (`pwsh tests\ui\ui-tests.ps1 -Target local`; needs the `winapp` CLI)
- `installer\`: Inno Setup script, ffmpeg and third-party source download scripts, installer build
  script, third-party notices
- `.github\workflows\`: CI (`ci.yml`, build and unit tests) and releases (`release.yml`)
- `assets\`: icon artwork and the script that renders it
- `tools\get-yt-dlp.ps1`: downloads the pinned official `yt-dlp.exe` (SHA-256 verified) into `tools\`,
  from where the build copies it next to the app; `build.bat` runs it when the file is missing

## Troubleshooting

YouTube changes often. If downloads start failing, open the **⋯** menu (More options) next to **Download all**
and choose **Update downloader**.

## Third-party source and updating the bundled tools

The installer bundles an LGPL ffmpeg build and the official `yt-dlp.exe`, which is licensed under
GPLv3+ (yt-dlp's source is Unlicense, but its Windows executable bundles GPL code). Their source code
has to go out with the installer. Releases built by the workflow attach it automatically. If you
share an installer you built yourself, run `installer\get-sources.ps1` and share the two archives it
writes to `installer\output\sources\` along with it. BtbN deletes old dated builds, so also keep the
BtbN build scripts for that release, so you can honour the written offer in the notices.

To move to a newer yt-dlp release, update the tag and SHA-256 in
`tools\get-yt-dlp.ps1` and `installer\THIRD-PARTY-NOTICES.txt`, run
`tools\get-yt-dlp.ps1 -Force`, and refresh `installer\licenses\yt-dlp-THIRD_PARTY_LICENSES.txt`
and `yt-dlp-LICENSE.txt` from that tag.

## Third-party notices

The installer bundles FFmpeg (an LGPL build from
[BtbN/FFmpeg-Builds](https://github.com/BtbN/FFmpeg-Builds); source at
[ffmpeg.org](https://ffmpeg.org/download.html)) and the official yt-dlp Windows executable (GPLv3+;
yt-dlp's own source code is Unlicense). Licences, build details and source locations are in
`installer\THIRD-PARTY-NOTICES.txt` (installed next to the app), `ffmpeg\LICENSE.txt` and the
`licenses` folder (GPLv3 text and yt-dlp's licence files) in the install folder.

Only download content you have the right to download.

## License

The app's own code is under the [MIT License](LICENSE). yt-dlp and FFmpeg keep their own licences
(see above).
