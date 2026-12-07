using Mp3Downloader.Core.Naming;
using Mp3Downloader.Core.Testing;
using Mp3Downloader.Core.YtDlp;
using Xunit;

namespace Mp3Downloader.Core.Tests;

public sealed class FakeYtDlpTests : IDisposable
{
    private readonly string _dest = Path.Combine(Path.GetTempPath(), "fake-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dest)) Directory.Delete(_dest, recursive: true);
    }

    private DownloadRequest Request(string id = "aaaaaaaaaaa") =>
        new(id, _dest, "Song", 192, new TrackName("A", "Song"));

    private sealed class Collect : IProgress<DownloadProgress>
    {
        public List<DownloadProgress> Items { get; } = [];
        public void Report(DownloadProgress value) => Items.Add(value);
    }

    [Fact]
    public async Task Download_reports_progress_then_converting_and_writes_file()
    {
        var progress = new Collect();
        var path = await new FakeYtDlp().DownloadAsync(Request(), progress, CancellationToken.None);
        Assert.Equal(Path.Combine(_dest, "Song.mp3"), path);
        Assert.True(File.Exists(path));
        Assert.True(progress.Items.Count >= 3);
        Assert.True(progress.Items[^1].Converting);
    }

    [Fact]
    public async Task Cancelled_download_throws_and_writes_nothing()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            new FakeYtDlp().DownloadAsync(Request(), new Collect(), cts.Token));
        Assert.False(Directory.Exists(_dest));
    }

    [Fact]
    public async Task Failure_applies_to_info_and_download()
    {
        var fake = new FakeYtDlp();
        fake.Failures["aaaaaaaaaaa"] = "Private video";
        var ex1 = await Assert.ThrowsAsync<YtDlpException>(() => fake.GetVideoAsync("aaaaaaaaaaa", CancellationToken.None));
        var ex2 = await Assert.ThrowsAsync<YtDlpException>(() => fake.DownloadAsync(Request(), new Collect(), CancellationToken.None));
        Assert.Equal("Private video", ex1.Message);
        Assert.Equal("Private video", ex2.Message);
    }

    [Fact]
    public async Task Missing_video_and_playlist_are_unavailable()
    {
        var fake = new FakeYtDlp();
        Assert.Equal("Video unavailable",
            (await Assert.ThrowsAsync<YtDlpException>(() => fake.GetVideoAsync("x", CancellationToken.None))).Message);
        Assert.Equal("Playlist unavailable",
            (await Assert.ThrowsAsync<YtDlpException>(() => fake.GetPlaylistAsync("x", 100, CancellationToken.None))).Message);
    }

    [Fact]
    public async Task Known_video_and_update_are_returned()
    {
        var fake = new FakeYtDlp();
        var info = new VideoInfo("aaaaaaaaaaa", "T", 10, "C", null);
        fake.Videos["aaaaaaaaaaa"] = info;
        Assert.Same(info, await fake.GetVideoAsync("aaaaaaaaaaa", CancellationToken.None));
        Assert.False((await fake.UpdateAsync(CancellationToken.None)).Updated);
    }
}
