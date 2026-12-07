using Xunit;
using Mp3Downloader.Core.Storage;

namespace Mp3Downloader.Core.Tests;

public sealed class JsonDownloadHistoryTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ytmp3-tests-" + Guid.NewGuid().ToString("N"));
    private string FilePath => Path.Combine(_dir, "history.json");

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { }
    }

    private static HistoryEntry Entry(string id, string title = "Song", int kbps = 192, int day = 7) =>
        new(id, title, @"C:\Music\" + title + ".mp3", kbps, new DateTimeOffset(new DateTime(2026, 12, day, 12, 0, 0, DateTimeKind.Local)));

    [Fact]
    public void Record_then_Find_returns_the_entry()
    {
        var h = new JsonDownloadHistory(FilePath);
        var e = Entry("abc123DEF_-");

        h.Record(e);

        Assert.Equal(e, h.Find("abc123DEF_-"));
        Assert.Null(h.Find("other"));
    }

    [Fact]
    public void Find_is_case_sensitive()
    {
        var h = new JsonDownloadHistory(FilePath);
        h.Record(Entry("AbC"));

        Assert.Null(h.Find("abc"));
    }

    [Fact]
    public void Recording_the_same_id_twice_keeps_the_newest()
    {
        var h = new JsonDownloadHistory(FilePath);
        h.Record(Entry("id1", "Old", 128, 1));
        h.Record(Entry("id1", "New", 320, 2));

        Assert.Equal("New", h.Find("id1")!.Title);
        Assert.Equal(320, h.Find("id1")!.Kbps);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(FilePath), "\"videoId\""));
    }

    [Fact]
    public void Clear_empties_history_and_file()
    {
        var h = new JsonDownloadHistory(FilePath);
        h.Record(Entry("id1"));

        h.Clear();

        Assert.Null(h.Find("id1"));
        Assert.Null(new JsonDownloadHistory(FilePath).Find("id1"));
        Assert.True(File.Exists(FilePath));
        Assert.Contains("\"entries\": []", File.ReadAllText(FilePath));
    }

    [Fact]
    public void A_new_instance_sees_earlier_records()
    {
        var e = Entry("id1");
        new JsonDownloadHistory(FilePath).Record(e);

        Assert.Equal(e, new JsonDownloadHistory(FilePath).Find("id1"));
    }

    [Fact]
    public void File_uses_the_documented_format()
    {
        new JsonDownloadHistory(FilePath).Record(Entry("id1"));

        var text = File.ReadAllText(FilePath);
        Assert.Contains("\"version\": 1", text);
        foreach (var key in new[] { "videoId", "title", "filePath", "kbps", "downloadedAt" })
            Assert.Contains("\"" + key + "\"", text);
        Assert.Contains("2026-12-07T12:00:00", text);
    }

    [Fact]
    public void Damaged_file_gives_empty_history_and_next_Record_rewrites_it()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(FilePath, "{ not json");
        var h = new JsonDownloadHistory(FilePath);

        Assert.Null(h.Find("id1"));
        h.Record(Entry("id1"));

        Assert.NotNull(new JsonDownloadHistory(FilePath).Find("id1"));
    }

    [Fact]
    public void Describe_shows_date_and_quality_when_the_file_exists()
    {
        var e = Entry("id1", kbps: 128);

        var text = HistoryText.Describe(e, _ => true, System.Globalization.CultureInfo.GetCultureInfo("en-US"));

        Assert.Equal("Downloaded 7 Dec, Low", text);
    }

    [Fact]
    public void Describe_says_file_not_found_when_missing()
    {
        var text = HistoryText.Describe(Entry("id1"), _ => false, System.Globalization.CultureInfo.GetCultureInfo("en-US"));

        Assert.Equal("Downloaded before, file not found", text);
    }

    [Fact]
    public void Describe_null_entry_gives_null()
    {
        Assert.Null(HistoryText.Describe(null, _ => true, System.Globalization.CultureInfo.GetCultureInfo("en-US")));
    }
}
