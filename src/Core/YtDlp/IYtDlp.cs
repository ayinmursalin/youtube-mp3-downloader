using Mp3Downloader.Core.Naming;

namespace Mp3Downloader.Core.YtDlp;

public sealed record VideoInfo(string Id, string Title, double? Duration, string? Channel, string? ThumbnailUrl);

public sealed record PlaylistEntry(string VideoId, string Title, double? Duration, string? ThumbnailUrl);

public sealed record PlaylistInfo(string Id, string? Title, IReadOnlyList<PlaylistEntry> Entries, bool Truncated);

public sealed record DownloadRequest(string VideoId, string DestinationFolder, string FileName, int Kbps, TrackName Tags);

public sealed record DownloadProgress(double Percent, double? SpeedBytesPerSec, bool Converting);

public sealed record UpdateResult(bool Updated, string Message);

public class YtDlpException(string message) : Exception(message);

/// <summary>The process-facing layer: everything the view models need from yt-dlp.</summary>
public interface IYtDlp
{
    Task<VideoInfo> GetVideoAsync(string videoId, CancellationToken ct);

    Task<PlaylistInfo> GetPlaylistAsync(string playlistId, int maxEntries, CancellationToken ct);

    /// <summary>Downloads, tags and moves the MP3 into the destination folder; returns the final path.</summary>
    Task<string> DownloadAsync(DownloadRequest request, IProgress<DownloadProgress> progress, CancellationToken ct);

    Task<UpdateResult> UpdateAsync(CancellationToken ct);
}
