using Mp3Downloader.Core.Links;

namespace Mp3Downloader.Core.YtDlp;

/// <summary>Builds yt-dlp argument lists (passed through ProcessStartInfo.ArgumentList, so no quoting).</summary>
public static class YtDlpArgs
{
    public static IReadOnlyList<string> Video(string videoId) =>
        ["--dump-single-json", "--no-playlist", "--skip-download", "--no-warnings", "--", YouTubeLinks.WatchUrl(videoId)];

    public static IReadOnlyList<string> Playlist(string playlistId, int maxEntries) =>
    [
        "--flat-playlist", "--dump-single-json",
        "--playlist-items", $"1:{maxEntries + 1}",
        "--no-warnings", "--", YouTubeLinks.PlaylistUrl(playlistId),
    ];

    public static IReadOnlyList<string> Download(DownloadRequest request, string workDir, string? ffmpegDir)
    {
        var args = new List<string>
        {
            "-f", "bestaudio/best",
            "-x", "--audio-format", "mp3", "--audio-quality", request.Kbps + "K",
            "--embed-thumbnail", "--convert-thumbnails", "jpg",
            "--embed-metadata",
            "--no-playlist", "--force-overwrites", "--no-warnings",
            "--newline", "--progress",
            "--progress-template",
            "download:[prog] %(progress.status)s|%(progress.downloaded_bytes)s|%(progress.total_bytes)s|%(progress.total_bytes_estimate)s|%(progress.speed)s",
            "--print", "after_move:[file] %(filepath)s",
            "-o", Path.Combine(workDir, "audio.%(ext)s"),
        };
        if (ffmpegDir is not null)
        {
            args.Add("--ffmpeg-location");
            args.Add(ffmpegDir);
        }
        args.Add("--");
        args.Add(YouTubeLinks.WatchUrl(request.VideoId));
        return args;
    }

    public static IReadOnlyList<string> Update() => ["-U"];
}
