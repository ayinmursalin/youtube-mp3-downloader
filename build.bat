@echo off
rem Builds the app into publish\ (run YouTubeMP3Downloader.exe from there).
cd /d "%~dp0"
if not exist tools\yt-dlp.exe (
    powershell -NoProfile -ExecutionPolicy Bypass -File tools\get-yt-dlp.ps1
    if errorlevel 1 (
        echo Could not download yt-dlp.exe. Put it in tools\ from https://github.com/yt-dlp/yt-dlp/releases
        exit /b 1
    )
)
dotnet publish src\App\YouTubeMP3Downloader.csproj -c Release -o publish || goto :error
echo.
echo Done: publish\YouTubeMP3Downloader.exe
exit /b 0
:error
echo Build failed. Make sure the .NET 10 SDK is installed (winget install Microsoft.DotNet.SDK.10).
exit /b 1
