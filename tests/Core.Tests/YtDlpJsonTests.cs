using System.Text;
using Mp3Downloader.Core.YtDlp;
using Xunit;

namespace Mp3Downloader.Core.Tests;

public class YtDlpJsonTests
{
    private const string Mq = "https://i.ytimg.com/vi/aaaaaaaaaaa/mqdefault.jpg";

    [Fact]
    public void Video_prefers_channel()
    {
        var v = YtDlpJson.ParseVideo("""{"id":"aaaaaaaaaaa","title":"T","duration":19,"channel":"C","uploader":"U"}""", "x");
        Assert.Equal(new VideoInfo("aaaaaaaaaaa", "T", 19, "C", null), v);
    }

    [Fact]
    public void Video_falls_back_to_uploader_then_null()
    {
        Assert.Equal("U", YtDlpJson.ParseVideo("""{"id":"a","title":"T","uploader":"U"}""", "x").Channel);
        Assert.Null(YtDlpJson.ParseVideo("""{"id":"a","title":"T"}""", "x").Channel);
    }

    [Fact]
    public void Video_thumbnail_prefers_mqdefault_else_last_jpg()
    {
        var withMq = $$"""{"id":"a","thumbnails":[{"url":"https://x/a.jpg"},{"url":"{{Mq}}"},{"url":"https://x/z.jpg"}]}""";
        Assert.Equal(Mq, YtDlpJson.ParseVideo(withMq, "x").ThumbnailUrl);
        var without = """{"id":"a","thumbnails":[{"url":"https://x/a.jpg"},{"url":"https://x/b.webp"},{"url":"https://x/z.jpg?s=1"}]}""";
        Assert.Equal("https://x/z.jpg?s=1", YtDlpJson.ParseVideo(without, "x").ThumbnailUrl);
    }

    private static string Playlist(IEnumerable<string> ids)
    {
        var sb = new StringBuilder("""{"id":"PLx","title":"My list","entries":[""");
        sb.Append(string.Join(",", ids.Select(id => $$"""{"id":"{{id}}","title":"t{{id}}","duration":5}""")));
        return sb.Append("]}").ToString();
    }

    private static string Id(int i) => i.ToString("D11", System.Globalization.CultureInfo.InvariantCulture);

    [Fact]
    public void Playlist_skips_invalid_ids()
    {
        var json = Playlist([Id(1), "short", Id(2), Id(3)]).Replace("]}", ",null]}");
        var p = YtDlpJson.ParsePlaylist(json, "PLx", 100);
        Assert.Equal([Id(1), Id(2), Id(3)], p.Entries.Select(e => e.VideoId));
        Assert.Equal("My list", p.Title);
        Assert.Equal("PLx", p.Id);
        Assert.False(p.Truncated);
    }

    [Fact]
    public void Playlist_entry_thumbnail_uses_mqdefault_when_listed()
    {
        var url = $"https://i.ytimg.com/vi/{Id(1)}/mqdefault.jpg?sqp=abc";
        var json = $$"""{"id":"PLx","entries":[{"id":"{{Id(1)}}","thumbnails":[{"url":"https://x/other.jpg"},{"url":"{{url}}"}]}]}""";
        Assert.Equal(url, YtDlpJson.ParsePlaylist(json, "PLx", 100).Entries[0].ThumbnailUrl);
    }

    [Fact]
    public void Playlist_entry_thumbnail_without_mqdefault_is_constructed_never_another_jpg()
    {
        var json = $$"""{"id":"PLx","entries":[{"id":"{{Id(1)}}","thumbnails":[{"url":"https://x/hq.jpg"}]},{"id":"{{Id(2)}}"}]}""";
        var p = YtDlpJson.ParsePlaylist(json, "PLx", 100);
        Assert.Equal($"https://i.ytimg.com/vi/{Id(1)}/mqdefault.jpg", p.Entries[0].ThumbnailUrl);
        Assert.Equal($"https://i.ytimg.com/vi/{Id(2)}/mqdefault.jpg", p.Entries[1].ThumbnailUrl);
    }

    [Fact]
    public void Playlist_over_max_keeps_first_and_is_truncated()
    {
        var p = YtDlpJson.ParsePlaylist(Playlist(Enumerable.Range(1, 102).Select(Id)), "PLx", 100);
        Assert.Equal(100, p.Entries.Count);
        Assert.Equal(Id(1), p.Entries[0].VideoId);
        Assert.Equal(Id(100), p.Entries[^1].VideoId);
        Assert.True(p.Truncated);
    }

    [Fact]
    public void Playlist_exactly_max_is_not_truncated()
    {
        var p = YtDlpJson.ParsePlaylist(Playlist(Enumerable.Range(1, 100).Select(Id)), "PLx", 100);
        Assert.Equal(100, p.Entries.Count);
        Assert.False(p.Truncated);
    }

    [Fact]
    public void Malformed_json_throws_YtDlpException()
    {
        Assert.Throws<YtDlpException>(() => YtDlpJson.ParseVideo("not json", "x"));
        Assert.Throws<YtDlpException>(() => YtDlpJson.ParsePlaylist("{", "PLx", 100));
    }
}
