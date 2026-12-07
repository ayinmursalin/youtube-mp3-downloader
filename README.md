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

## Run

Open `publish\YouTubeMP3Downloader.exe`.

The whole `publish` folder (~100 MB) is the app: to move it, copy the folder, not just the .exe.
Nothing needs installing to run it except ffmpeg (`winget install Gyan.FFmpeg`), or put
`ffmpeg.exe` in the `publish` folder to make a portable copy for another PC.

## Build

Needs the .NET 10 SDK (`winget install Microsoft.DotNet.SDK.10`).
Double-click `build.bat`, or run:

```
dotnet publish src\App\YouTubeMP3Downloader.csproj -c Release -o publish
```

## Files

- `src\App\MainWindow.xaml` / `MainWindow.xaml.cs`: the window and its logic
- `src\App\App.xaml`: app-wide colours (the amber accent) and styles
- `src\App\YtDlp.cs`: runs `yt-dlp.exe` (load video info, download and convert, update)
- `src\App\Settings.cs`: saved choices
- `src\Core`: UI-free logic (class library)
- `tests\Core.Tests`: unit tests (`dotnet test YouTubeMP3Downloader.slnx`)
- `tools\yt-dlp.exe`: official yt-dlp, copied next to the app when building

## Troubleshooting

YouTube changes often. If downloads start failing, open the **⋯** menu next to Download MP3
and choose **Update downloader**.

Only download content you have the right to download.
