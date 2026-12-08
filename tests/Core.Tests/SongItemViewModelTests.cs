using System.Globalization;
using Mp3Downloader.Core.Naming;
using Mp3Downloader.Core.Storage;
using Mp3Downloader.Core.Testing;
using Mp3Downloader.Core.Tests.TestDoubles;
using Mp3Downloader.Core.YtDlp;
using Mp3Downloader.Core.ViewModels;
using Xunit;

namespace Mp3Downloader.Core.Tests;

public sealed class SongItemViewModelTests : IDisposable
{
    private const string Id = "dQw4w9WgXcQ";
    private const string WatchUrl = "https://www.youtube.com/watch?v=" + Id;

    private readonly CultureInfo _savedCulture = CultureInfo.CurrentCulture;
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ytmp3-song-" + Guid.NewGuid().ToString("N"));
    private readonly FakeYtDlp _yt = new();
    private readonly JsonDownloadHistory _history;

    public SongItemViewModelTests()
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
        _history = new JsonDownloadHistory(Path.Combine(_dir, "history.json"));
        _yt.Videos[Id] = new VideoInfo(Id, "ARTIST - Song [Official Video]", 342, "Chan", "http://t/x.jpg");
    }

    public void Dispose()
    {
        CultureInfo.CurrentCulture = _savedCulture;
        try { Directory.Delete(_dir, recursive: true); } catch { }
    }

    private SongItemViewModel Make(Func<string, bool>? fileExists = null) =>
        new(_yt, _history, new ImmediateDispatcher(), fileExists ?? (_ => true));

    [Fact]
    public async Task DisplayTitle_is_the_cleaned_title_while_Title_stays_raw()
    {
        var vm = Make();
        vm.Url = WatchUrl;
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        await vm.LoadAsync(CancellationToken.None);

        Assert.Equal("ARTIST - Song [Official Video]", vm.Title);
        Assert.Equal(TitleCleaner.Clean("ARTIST - Song [Official Video]"), vm.DisplayTitle);
        Assert.Equal("ARTIST - Song", vm.DisplayTitle); // mixed case is not re-cased (R2)
        Assert.Contains(nameof(vm.DisplayTitle), changed);
    }

    [Fact]
    public void DisplayTitle_falls_back_to_the_raw_title_when_cleaning_leaves_nothing()
    {
        var vm = Make();

        vm.Title = "[Official Video]";

        Assert.Equal("[Official Video]", vm.DisplayTitle);
    }

    [Fact]
    public async Task Loading_a_video_goes_Loading_then_Ready_with_cleaned_file_name_and_size()
    {
        var vm = Make();
        vm.ApplyQuality(128);
        vm.Url = WatchUrl;
        var states = new List<SongState>();
        vm.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(vm.State)) states.Add(vm.State); };

        await vm.LoadAsync(CancellationToken.None);

        Assert.Equal([SongState.Loading, SongState.Ready], states);
        Assert.Equal(Id, vm.VideoId);
        Assert.Equal("ARTIST - Song [Official Video]", vm.Title);
        Assert.Equal("Chan", vm.Channel);
        Assert.Equal(342, vm.Duration);
        Assert.Equal("http://t/x.jpg", vm.ThumbnailUrl);
        Assert.Equal(FileNames.Sanitize(TitleCleaner.Clean(vm.Title)), vm.FileName);
        Assert.Equal("About 5.2 MB", vm.SizeText);
        Assert.Equal("Ready", vm.StatusText);
    }

    [Fact]
    public async Task An_invalid_link_fails_with_a_plain_message()
    {
        var vm = Make();
        vm.Url = "not a link";

        await vm.LoadAsync(CancellationToken.None);

        Assert.Equal(SongState.LoadFailed, vm.State);
        Assert.Equal("Not a YouTube link", vm.StatusText);
    }

    [Fact]
    public async Task A_failing_video_reports_the_reason()
    {
        _yt.Failures[Id] = "Video unavailable";
        var vm = Make();
        vm.Url = WatchUrl;

        await vm.LoadAsync(CancellationToken.None);

        Assert.Equal(SongState.LoadFailed, vm.State);
        Assert.Equal("Couldn't load this link: Video unavailable", vm.StatusText);
    }

    [Fact]
    public async Task An_empty_url_is_Empty()
    {
        var vm = Make();
        vm.Url = "  ";

        await vm.LoadAsync(CancellationToken.None);

        Assert.Equal(SongState.Empty, vm.State);
    }

    [Fact]
    public async Task A_pure_playlist_link_is_left_alone()
    {
        var vm = Make();
        vm.Url = "https://www.youtube.com/playlist?list=PLabcdefghijk123";

        await vm.LoadAsync(CancellationToken.None);

        Assert.Equal(SongState.Empty, vm.State);
        Assert.Null(vm.VideoId);
    }

    [Fact]
    public async Task Cancelling_returns_to_Empty_without_throwing()
    {
        var vm = Make();
        vm.Url = WatchUrl;
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await vm.LoadAsync(cts.Token);

        Assert.Equal(SongState.Empty, vm.State);
    }

    [Fact]
    public async Task A_video_in_a_playlist_keeps_the_playlist_id_and_a_plain_video_does_not()
    {
        var vm = Make();
        vm.Url = WatchUrl + "&list=PLabcdefghijk123";
        await vm.LoadAsync(CancellationToken.None);
        Assert.Equal("PLabcdefghijk123", vm.PlaylistId);

        vm.Url = WatchUrl;
        await vm.LoadAsync(CancellationToken.None);
        Assert.Null(vm.PlaylistId);
    }

    [Fact]
    public async Task A_history_hit_sets_the_history_text()
    {
        var entry = new HistoryEntry(Id, "Song", @"C:\Music\Song.mp3", 192,
            new DateTimeOffset(new DateTime(2026, 12, 7, 12, 0, 0, DateTimeKind.Local)));
        _history.Record(entry);
        var vm = Make();
        vm.Url = WatchUrl;

        await vm.LoadAsync(CancellationToken.None);

        Assert.Equal(HistoryText.Describe(entry, _ => true, CultureInfo.CurrentCulture), vm.HistoryText);
        Assert.StartsWith("Downloaded", vm.HistoryText);
    }

    [Fact]
    public async Task No_history_leaves_the_history_text_null()
    {
        var vm = Make();
        vm.Url = WatchUrl;

        await vm.LoadAsync(CancellationToken.None);

        Assert.Null(vm.HistoryText);
    }

    [Fact]
    public async Task ApplyQuality_recomputes_the_size()
    {
        var vm = Make();
        vm.Url = WatchUrl;
        await vm.LoadAsync(CancellationToken.None);
        var before = vm.SizeText;

        vm.ApplyQuality(320);

        Assert.NotEqual(before, vm.SizeText);
        Assert.StartsWith("About ", vm.SizeText);
    }

    [Fact]
    public async Task Editing_the_file_name_does_not_change_the_title()
    {
        var vm = Make();
        vm.Url = WatchUrl;
        await vm.LoadAsync(CancellationToken.None);
        var title = vm.Title;

        vm.FileName = "My own name";

        Assert.Equal(title, vm.Title);
    }
}
