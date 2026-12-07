using Mp3Downloader.Core.YtDlp;
using Xunit;

namespace Mp3Downloader.Core.Tests;

public sealed class FfmpegLocatorTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "ffloc-" + Guid.NewGuid().ToString("N"));

    public FfmpegLocatorTests() => Directory.CreateDirectory(_root);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string Make(string relativeDir)
    {
        var dir = Path.Combine(_root, relativeDir);
        Directory.CreateDirectory(dir);
        File.WriteAllBytes(Path.Combine(dir, "ffmpeg.exe"), []);
        return dir;
    }

    [Fact]
    public void Prefers_ffmpeg_subfolder()
    {
        var app = Path.Combine(_root, "app");
        var sub = Make(@"app\ffmpeg");
        Make("app");
        var onPath = Make("path");
        Assert.Equal(sub, FfmpegLocator.FindDir(app, onPath));
    }

    [Fact]
    public void Then_app_folder()
    {
        var app = Make("app");
        var onPath = Make("path");
        Assert.Equal(app, FfmpegLocator.FindDir(app, onPath));
    }

    [Fact]
    public void Then_path()
    {
        var app = Path.Combine(_root, "app");
        Directory.CreateDirectory(app);
        var onPath = Make("path");
        Assert.Equal(onPath, FfmpegLocator.FindDir(app, @"C:\nowhere;" + onPath));
    }

    [Fact]
    public void Otherwise_null()
    {
        var app = Path.Combine(_root, "app");
        Directory.CreateDirectory(app);
        Assert.Null(FfmpegLocator.FindDir(app, null));
        Assert.Null(FfmpegLocator.FindDir(app, @"C:\nowhere"));
    }
}
