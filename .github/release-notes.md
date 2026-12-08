## Download

**YouTubeMP3Downloader-Setup-{{VERSION}}.exe** is the installer for Windows 10/11 x64. It installs for your user only (no admin rights needed) and includes ffmpeg and yt-dlp, so there is nothing else to install. Installing it over an older version upgrades in place and keeps your settings and history.

The installer isn't code-signed yet, so Windows SmartScreen may say "Windows protected your PC". If it does, choose **More info**, then **Run anyway**.

## Third-party source code

The installer bundles FFmpeg (an LGPL build from [BtbN/FFmpeg-Builds](https://github.com/BtbN/FFmpeg-Builds)) and the official yt-dlp Windows executable (GPLv3+). Their source code is attached:

- `{{FFMPEG_SOURCE}}`: FFmpeg at the commit the bundled build was made from
- `{{YTDLP_SOURCE}}`: the yt-dlp release bundled in the installer

For full licence details, see `THIRD-PARTY-NOTICES.txt` in the install folder.

## Checksums

The SHA-256 of every file is in `SHA256SUMS.txt`. The installer's is `{{SHA256}}`.
