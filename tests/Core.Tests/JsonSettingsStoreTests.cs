using Xunit;
using Mp3Downloader.Core.Storage;

namespace Mp3Downloader.Core.Tests;

public sealed class JsonSettingsStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ytmp3-tests-" + Guid.NewGuid().ToString("N"));
    private string FilePath => Path.Combine(_dir, "settings.json");

    public JsonSettingsStoreTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { }
    }

    [Fact]
    public void Loads_the_owners_current_file()
    {
        File.WriteAllText(FilePath, "{\"folder\":\"G:\\\\Musics\",\"quality\":\"128\",\"theme\":\"dark\",\"open_folder\":true}");

        var s = new JsonSettingsStore(FilePath).Load();

        Assert.Equal("G:\\Musics", s.Folder);
        Assert.Equal(128, s.Kbps);
        Assert.Equal("dark", s.Theme);
        Assert.True(s.OpenFolder);
        Assert.Null(s.LastUpdateCheck);
    }

    [Fact]
    public void Missing_file_gives_defaults()
    {
        var s = new JsonSettingsStore(FilePath).Load();

        Assert.Equal(new AppSettings(null, 192, false, "system", null), s);
    }

    [Fact]
    public void Damaged_file_gives_defaults()
    {
        File.WriteAllText(FilePath, "{broken");

        var s = new JsonSettingsStore(FilePath).Load();

        Assert.Equal(new AppSettings(null, 192, false, "system", null), s);
    }

    [Fact]
    public void Accepts_numeric_quality_and_rejects_unknown_values()
    {
        File.WriteAllText(FilePath, "{\"quality\":320,\"theme\":\"purple\"}");
        var s = new JsonSettingsStore(FilePath).Load();
        Assert.Equal(320, s.Kbps);
        Assert.Equal("system", s.Theme);

        File.WriteAllText(FilePath, "{\"quality\":\"999\"}");
        Assert.Equal(192, new JsonSettingsStore(FilePath).Load().Kbps);
    }

    [Fact]
    public void Round_trips_all_fields_including_last_update_check()
    {
        var store = new JsonSettingsStore(FilePath);
        var when = new DateTimeOffset(2026, 12, 7, 10, 30, 0, TimeSpan.FromHours(2));
        var saved = new AppSettings("D:\\Tunes", 320, true, "light", when);

        store.Save(saved);

        Assert.Equal(saved, store.Load());
        Assert.Contains("\"last_update_check\"", File.ReadAllText(FilePath));
        Assert.Contains("\"quality\": \"320\"", File.ReadAllText(FilePath));
    }

    [Fact]
    public void Unparseable_last_update_check_is_null()
    {
        File.WriteAllText(FilePath, "{\"last_update_check\":\"yesterday-ish\"}");

        Assert.Null(new JsonSettingsStore(FilePath).Load().LastUpdateCheck);
    }

    [Fact]
    public void Save_keeps_unknown_keys()
    {
        File.WriteAllText(FilePath, "{\"x\":1}");
        var store = new JsonSettingsStore(FilePath);

        store.Save(new AppSettings(null, 192, false, "system", null));

        Assert.Contains("\"x\": 1", File.ReadAllText(FilePath));
    }

    [Fact]
    public void Save_creates_the_folder_and_leaves_no_temp_file()
    {
        var path = Path.Combine(_dir, "nested", "settings.json");

        new JsonSettingsStore(path).Save(new AppSettings("C:\\m", 128, false, "dark", null));

        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(path)!, "*.tmp"));
        using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(path));
        Assert.Equal("C:\\m", doc.RootElement.GetProperty("folder").GetString());
    }

    private const string OwnersFile = "{\"folder\":\"G:\\\\Musics\",\"quality\":\"128\",\"theme\":\"dark\",\"future_key\":7}";

    /// <summary>Another program holds the file open without sharing reads (sharing only delete/replace).</summary>
    private FileStream HoldUnreadable(FileShare share) =>
        new(FilePath, FileMode.Open, FileAccess.Read, share);

    [Fact]
    public void Save_never_writes_over_a_file_it_could_not_read()
    {
        File.WriteAllText(FilePath, OwnersFile);
        var store = new JsonSettingsStore(FilePath);

        using (HoldUnreadable(FileShare.Delete))
            Assert.ThrowsAny<IOException>(() => store.Save(AppSettings.Default with { Kbps = 320 }));

        Assert.Equal(OwnersFile, File.ReadAllText(FilePath));
    }

    [Fact]
    public void Load_of_a_locked_file_gives_defaults_without_throwing()
    {
        File.WriteAllText(FilePath, OwnersFile);

        using (HoldUnreadable(FileShare.None))
            Assert.Equal(AppSettings.Default, new JsonSettingsStore(FilePath).Load());
    }

    [Fact]
    public void Update_of_a_locked_file_throws_and_writes_nothing()
    {
        File.WriteAllText(FilePath, OwnersFile);
        var store = new JsonSettingsStore(FilePath);

        using (HoldUnreadable(FileShare.None))
            Assert.ThrowsAny<IOException>(() => store.Update(s => s with { Kbps = 320 }));
        using (HoldUnreadable(FileShare.Delete))
            Assert.ThrowsAny<IOException>(() => store.Update(s => s with { Kbps = 320 }));

        Assert.Equal(OwnersFile, File.ReadAllText(FilePath));
    }

    [Fact]
    public void Update_changes_one_setting_and_keeps_the_rest_and_unknown_keys()
    {
        File.WriteAllText(FilePath, OwnersFile);

        var result = new JsonSettingsStore(FilePath).Update(s => s with { Kbps = 320 });

        var expected = new AppSettings(@"G:\Musics", 320, false, "dark", null);
        Assert.Equal(expected, result);
        Assert.Equal(expected, new JsonSettingsStore(FilePath).Load());
        Assert.Contains("\"future_key\": 7", File.ReadAllText(FilePath));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("{broken")]
    public void Update_treats_a_missing_or_damaged_file_as_defaults(string? content)
    {
        if (content is not null) File.WriteAllText(FilePath, content);

        var result = new JsonSettingsStore(FilePath).Update(s => s with { Theme = "light" });

        Assert.Equal(AppSettings.Default with { Theme = "light" }, result);
        Assert.Equal(result, new JsonSettingsStore(FilePath).Load());
    }
}
