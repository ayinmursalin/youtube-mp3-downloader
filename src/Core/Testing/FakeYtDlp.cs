using Mp3Downloader.Core.YtDlp;

namespace Mp3Downloader.Core.Testing;

/// <summary>Deterministic IYtDlp for unit and UI tests: no network, no processes.</summary>
public sealed class FakeYtDlp : IYtDlp
{
    public Dictionary<string, VideoInfo> Videos { get; } = [];
    public Dictionary<string, PlaylistInfo> Playlists { get; } = [];

    /// <summary>videoId to error message; fails both info and download.</summary>
    public Dictionary<string, string> Failures { get; } = [];

    /// <summary>Delay per progress step; zero means no waiting.</summary>
    public TimeSpan StepDelay { get; set; }

    /// <summary>Awaited at the start of each download so a test can hold it open.</summary>
    public Func<DownloadRequest, Task>? OnDownload { get; set; }

    public UpdateResult NextUpdate { get; set; } = new(false, "yt-dlp is up to date");

    /// <summary>Awaited at the start of each video info fetch so a test can hold it open.</summary>
    public Func<string, Task>? OnGetVideo { get; set; }

    public async Task<VideoInfo> GetVideoAsync(string videoId, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (OnGetVideo is not null) await OnGetVideo(videoId).WaitAsync(ct);
        if (Failures.TryGetValue(videoId, out var message)) throw new YtDlpException(message);
        return Videos.TryGetValue(videoId, out var info)
            ? info
            : throw new YtDlpException("Video unavailable");
    }

    /// <summary>Awaited at the start of each playlist fetch so a test can act while it loads.</summary>
    public Func<Task>? OnGetPlaylist { get; set; }

    public async Task<PlaylistInfo> GetPlaylistAsync(string playlistId, int maxEntries, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (OnGetPlaylist is not null) await OnGetPlaylist().WaitAsync(ct);
        return Playlists.TryGetValue(playlistId, out var info)
            ? info
            : throw new YtDlpException("Playlist unavailable");
    }

    public async Task<string> DownloadAsync(
        DownloadRequest request, IProgress<DownloadProgress> progress, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (OnDownload is not null) await OnDownload(request).WaitAsync(ct);
        if (Failures.TryGetValue(request.VideoId, out var message)) throw new YtDlpException(message);

        foreach (var percent in new[] { 10.0, 40.0, 70.0, 100.0 })
        {
            if (StepDelay > TimeSpan.Zero) await Task.Delay(StepDelay, ct);
            ct.ThrowIfCancellationRequested();
            progress.Report(new DownloadProgress(percent, 1_000_000, Converting: false));
        }
        if (StepDelay > TimeSpan.Zero) await Task.Delay(StepDelay, ct);
        ct.ThrowIfCancellationRequested();
        progress.Report(new DownloadProgress(100, null, Converting: true));

        Directory.CreateDirectory(request.DestinationFolder);
        var target = Path.Combine(request.DestinationFolder, request.FileName + ".mp3");
        await File.WriteAllBytesAsync(target, "ID3 placeholder"u8.ToArray(), ct);
        return target;
    }

    /// <summary>When set, UpdateAsync throws a YtDlpException with this message.</summary>
    public string? UpdateFailure { get; set; }

    /// <summary>Awaited at the start of each update so a test can hold it open.</summary>
    public Func<Task>? OnUpdate { get; set; }

    public int UpdateCalls { get; private set; }

    public async Task<UpdateResult> UpdateAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        UpdateCalls++;
        if (OnUpdate is not null) await OnUpdate().WaitAsync(ct);
        if (UpdateFailure is not null) throw new YtDlpException(UpdateFailure);
        return NextUpdate;
    }
}
