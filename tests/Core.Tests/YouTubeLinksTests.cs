using Mp3Downloader.Core.Links;
using Xunit;

namespace Mp3Downloader.Core.Tests;

public class YouTubeLinksTests
{
    [Theory]
    [InlineData("https://www.youtube.com/watch?v=sDjaM7jRyn0", LinkKind.Video, "sDjaM7jRyn0", null)]
    [InlineData("youtu.be/jNQXAC9IVRw?si=abc", LinkKind.Video, "jNQXAC9IVRw", null)]
    [InlineData("https://m.youtube.com/watch?v=jNQXAC9IVRw&t=10s", LinkKind.Video, "jNQXAC9IVRw", null)]
    [InlineData("https://music.youtube.com/watch?v=jNQXAC9IVRw", LinkKind.Video, "jNQXAC9IVRw", null)]
    [InlineData("https://www.youtube.com/shorts/jNQXAC9IVRw", LinkKind.Video, "jNQXAC9IVRw", null)]
    [InlineData("https://www.youtube.com/watch?v=sDjaM7jRyn0&list=RDMM1O-mroKpNc&index=5", LinkKind.VideoInPlaylist, "sDjaM7jRyn0", "RDMM1O-mroKpNc")]
    [InlineData("https://www.youtube.com/playlist?list=PLabc123", LinkKind.Playlist, null, "PLabc123")]
    [InlineData("  https://youtu.be/jNQXAC9IVRw  ", LinkKind.Video, "jNQXAC9IVRw", null)]
    [InlineData("https://vimeo.com/123", LinkKind.Invalid, null, null)]
    [InlineData("hello", LinkKind.Invalid, null, null)]
    [InlineData("", LinkKind.Invalid, null, null)]
    [InlineData(null, LinkKind.Invalid, null, null)]
    [InlineData("https://youtube.com/watch?v=short", LinkKind.Invalid, null, null)]
    [InlineData("https://www.youtube.com/watch?v=short&list=PLabc123", LinkKind.Invalid, null, null)]
    [InlineData("https://notyoutube.com/watch?v=sDjaM7jRyn0", LinkKind.Invalid, null, null)]
    [InlineData("https://www.youtube.com/watch?v=sDjaM7jRyn0%0A", LinkKind.Invalid, null, null)]
    [InlineData("youtu.be/jNQXAC9IVRw?list=PLabc123", LinkKind.VideoInPlaylist, "jNQXAC9IVRw", "PLabc123")]
    [InlineData("youtu.be/jNQXAC9IVRw?si=x&list=PLabc123", LinkKind.VideoInPlaylist, "jNQXAC9IVRw", "PLabc123")]
    public void Parse_classifies_links(string? input, LinkKind kind, string? videoId, string? playlistId)
    {
        var info = YouTubeLinks.Parse(input);

        Assert.Equal(kind, info.Kind);
        Assert.Equal(videoId, info.VideoId);
        Assert.Equal(playlistId, info.PlaylistId);
    }

    [Fact]
    public void Builds_canonical_urls()
    {
        Assert.Equal("https://www.youtube.com/watch?v=sDjaM7jRyn0", YouTubeLinks.WatchUrl("sDjaM7jRyn0"));
        Assert.Equal("https://www.youtube.com/playlist?list=PLabc123", YouTubeLinks.PlaylistUrl("PLabc123"));
    }
}
