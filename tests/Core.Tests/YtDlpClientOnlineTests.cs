using System.Diagnostics;
using Mp3Downloader.Core.Naming;
using Mp3Downloader.Core.YtDlp;
using Xunit;

namespace Mp3Downloader.Core.Tests;

/// <summary>Hits real YouTube. Skipped unless YTMP3_ONLINE_TESTS=1.</summary>
[Trait("Category", "Online")]
public sealed class YtDlpClientOnlineTests : IDisposable
{
    private const string ZooId = "jNQXAC9IVRw";

    private readonly string _root = Path.Combine(Path.GetTempPath(), "ytonline-" + Guid.NewGuid().ToString("N"));
    private string Dest => Path.Combine(_root, "dest");
    private string Work => Path.Combine(_root, "work");

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { /* best effort */ }
    }

    private static void RequireOnline() =>
        Assert.SkipUnless(Environment.GetEnvironmentVariable("YTMP3_ONLINE_TESTS") == "1",
            "Online test: set YTMP3_ONLINE_TESTS=1 to run.");

    private YtDlpClient Client()
    {
        RequireOnline();
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "tools", "yt-dlp.exe")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        var ffmpegDir = FfmpegLocator.FindDir(AppContext.BaseDirectory, Environment.GetEnvironmentVariable("PATH"));
        Directory.CreateDirectory(Work);
        return new YtDlpClient(Path.Combine(dir.FullName, "tools", "yt-dlp.exe"), ffmpegDir, Work);
    }

    private sealed class NullProgress : IProgress<DownloadProgress>
    {
        public void Report(DownloadProgress value) { }
    }

    [Fact]
    public async Task GetVideo_returns_metadata()
    {
        var info = await Client().GetVideoAsync(ZooId, CancellationToken.None);
        Assert.Equal(ZooId, info.Id);
        Assert.Equal("Me at the zoo", info.Title);
        Assert.Equal(19, info.Duration);
        Assert.EndsWith("mqdefault.jpg", info.ThumbnailUrl!.Split('?')[0]);
    }

    [Fact]
    public async Task Download_writes_tagged_mp3_with_cover_and_cleans_work_dir()
    {
        var client = Client();
        var tags = new TrackName("jawed", "Me at the zoo");
        var path = await client.DownloadAsync(
            new DownloadRequest(ZooId, Dest, "jawed - Me at the zoo", 128, tags), new NullProgress(), CancellationToken.None);

        Assert.Equal(Path.Combine(Dest, "jawed - Me at the zoo.mp3"), path);
        Assert.True(File.Exists(path));
        Assert.Empty(Directory.GetDirectories(Work));

        var probe = Ffprobe(path);
        Assert.Contains("TAG:title=Me at the zoo", probe);
        Assert.Contains("TAG:artist=jawed", probe);
        Assert.Contains("DISPOSITION:attached_pic=1", probe);
    }

    [Fact]
    public async Task Cancel_leaves_nothing_behind()
    {
        var client = Client();
        using var cts = new CancellationTokenSource(300);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.DownloadAsync(
            new DownloadRequest(ZooId, Dest, "x", 128, new TrackName("a", "t")), new NullProgress(), cts.Token));

        Assert.True(!Directory.Exists(Dest) || Directory.GetFiles(Dest).Length == 0);
        Assert.Empty(Directory.GetDirectories(Work));
    }

    private static string Ffprobe(string file)
    {
        var psi = new ProcessStartInfo("ffprobe")
        {
            RedirectStandardOutput = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (var a in new[] { "-v", "error", "-show_format", "-show_streams", file }) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        var output = p.StandardOutput.ReadToEnd();
        p.WaitForExit();
        return output;
    }
}
