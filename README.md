# YouTube MP3 Downloader

A small Windows app that saves the audio of a YouTube video as an MP3.
Built with WinUI 3 (Windows App SDK) and C# / .NET 10, using
[yt-dlp](https://github.com/yt-dlp/yt-dlp) to download and [ffmpeg](https://ffmpeg.org/) to convert.

## Features

- Paste a YouTube link (or use the Paste button): the app loads the video's thumbnail, title, channel and length
- The file name is filled in from the title, and you can edit it
- Choose the save folder (defaults to your Music folder)
- Pick audio quality: Low, Medium or High, each showing the estimated MP3 size
- Progress bar and status while downloading and converting
- "Saved" message with a Show in folder button, plus an option to open the folder automatically
- ⋯ menu: Theme (Same as Windows / Light / Dark) and Update downloader
- Remembers your folder, quality, theme and open-folder choice
  (`%APPDATA%\YouTubeMP3Downloader\settings.json`)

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
Double-click `build.bat`, or run:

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

## Files

- `src\App\MainWindow.xaml` / `MainWindow.xaml.cs`: the window and its logic
- `src\App\App.xaml`: app-wide colours (the amber accent) and styles
- `src\App\YtDlp.cs`: runs `yt-dlp.exe` (load video info, download and convert, update)
- `src\App\Settings.cs`: saved choices
- `src\Core`: UI-free logic (class library)
- `tests\Core.Tests`: unit tests (`dotnet test YouTubeMP3Downloader.slnx`)
- `tools\yt-dlp.exe`: official yt-dlp, copied next to the app when building
- `installer\`: Inno Setup script, ffmpeg download script, installer build script, third-party notices

## Troubleshooting

YouTube changes often. If downloads start failing, open the **⋯** menu next to Download MP3
and choose **Update downloader**.

## Before sharing publicly

The installer bundles an LGPL ffmpeg build, and BtbN deletes old dated builds. Before giving the
installer to other people, archive the matching FFmpeg source (git tag/commit named in
`installer\THIRD-PARTY-NOTICES.txt`) and the BtbN build scripts for that release, so you can honour
the written offer in the notices (source on request).

## Third-party notices

The installer bundles FFmpeg (an LGPL build from
[BtbN/FFmpeg-Builds](https://github.com/BtbN/FFmpeg-Builds); source at
[ffmpeg.org](https://ffmpeg.org/download.html)) and yt-dlp (Unlicense). Licences, build details
and source locations are in `installer\THIRD-PARTY-NOTICES.txt` (installed next to the app) and
`ffmpeg\LICENSE.txt` in the install folder.

Only download content you have the right to download.
