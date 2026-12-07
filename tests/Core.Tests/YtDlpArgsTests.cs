using Mp3Downloader.Core.Naming;
using Mp3Downloader.Core.YtDlp;
using Xunit;

namespace Mp3Downloader.Core.Tests;

public class YtDlpArgsTests
{
    private static readonly DownloadRequest Request =
        new("jNQXAC9IVRw", @"D:\Music", "Artist - Title", 128, new TrackName("Artist", "Title"));

    private static void AssertPair(IReadOnlyList<string> args, string flag, string value)
    {
        var i = args.ToList().IndexOf(flag);
        Assert.True(i >= 0 && i + 1 < args.Count, $"missing {flag}");
        Assert.Equal(value, args[i + 1]);
    }

    [Fact]
    public void Download_has_expected_options()
    {
        var args = YtDlpArgs.Download(Request, @"C:\work\abc", @"C:\ffmpeg");
        AssertPair(args, "-f", "bestaudio/best");
        AssertPair(args, "--audio-format", "mp3");
        AssertPair(args, "--audio-quality", "128K");
        AssertPair(args, "--convert-thumbnails", "jpg");
        AssertPair(args, "-o", @"C:\work\abc\audio.%(ext)s");
        AssertPair(args, "--ffmpeg-location", @"C:\ffmpeg");
        foreach (var flag in new[] { "-x", "--embed-thumbnail", "--embed-metadata", "--no-playlist", "--newline" })
            Assert.Contains(flag, args);
    }

    [Fact]
    public void Download_ends_with_separator_and_watch_url()
    {
        var args = YtDlpArgs.Download(Request, @"C:\work\abc", null);
        Assert.Equal("--", args[^2]);
        Assert.Equal("https://www.youtube.com/watch?v=jNQXAC9IVRw", args[^1]);
        Assert.DoesNotContain("--ffmpeg-location", args);
    }

    [Fact]
    public void Download_never_mentions_the_destination_folder()
    {
        var args = YtDlpArgs.Download(Request, @"C:\work\abc", null);
        Assert.DoesNotContain(args, a => a.Contains(@"D:\Music"));
    }

    [Fact]
    public void Playlist_asks_for_one_more_than_max()
    {
        var args = YtDlpArgs.Playlist("PLx", 100);
        Assert.Contains("--flat-playlist", args);
        Assert.Contains("--dump-single-json", args);
        AssertPair(args, "--playlist-items", "1:101");
        Assert.Equal("https://www.youtube.com/playlist?list=PLx", args[^1]);
    }

    [Fact]
    public void Video_uses_single_json_without_playlist()
    {
        var args = YtDlpArgs.Video("jNQXAC9IVRw");
        Assert.Contains("--dump-single-json", args);
        Assert.Contains("--no-playlist", args);
        Assert.Contains("--skip-download", args);
        Assert.Equal("https://www.youtube.com/watch?v=jNQXAC9IVRw", args[^1]);
    }

    [Fact]
    public void Tagger_omits_empty_artist()
    {
        var args = Mp3Tagger.Args("in.mp3", "out.mp3", new TrackName("", "Song"));
        Assert.Contains("title=Song", args);
        Assert.DoesNotContain(args, a => a.StartsWith("artist=", StringComparison.Ordinal));
        Assert.Equal("out.mp3", args[^1]);
    }

    [Fact]
    public void Tagger_writes_artist_and_title()
    {
        var args = Mp3Tagger.Args("in.mp3", "out.mp3", new TrackName("Band", "Song"));
        Assert.Contains("artist=Band", args);
        Assert.Contains("title=Song", args);
        Assert.Contains("-map", args);
    }
}
