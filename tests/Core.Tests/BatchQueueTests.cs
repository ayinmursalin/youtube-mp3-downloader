using System.Globalization;
using Microsoft.Extensions.Time.Testing;
using Mp3Downloader.Core.Naming;
using Mp3Downloader.Core.Storage;
using Mp3Downloader.Core.Testing;
using Mp3Downloader.Core.Tests.TestDoubles;
using Mp3Downloader.Core.ViewModels;
using Mp3Downloader.Core.YtDlp;
using Xunit;

namespace Mp3Downloader.Core.Tests;

public sealed class BatchQueueTests : IDisposable
{
    private readonly CultureInfo _savedCulture = CultureInfo.CurrentCulture;
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "mp3dl-" + Guid.NewGuid().ToString("N"));
    private readonly FakeYtDlp _yt = new();
    private readonly InMemoryHistory _history = new();
    private readonly InMemorySettingsStore _settings = new();
    private readonly FakeDialogs _dialogs = new();
    private readonly FakeShell _shell = new();
    private readonly FakeTimeProvider _time = new();
    private readonly BatchViewModel _vm;
    private readonly List<string> _started = [];
    private readonly Dictionary<string, TaskCompletionSource> _gates = [];
    private readonly Dictionary<string, TaskCompletionSource> _startSignals = [];
    private int _maxDownloading;

    public BatchQueueTests()
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
        _vm = new BatchViewModel(_yt, _history, _settings, _dialogs, _shell,
            new ImmediateDispatcher(), _time, File.Exists);
        _vm.Folder = _folder;
        _yt.OnDownload = async request =>
        {
            _started.Add(request.VideoId);
            _maxDownloading = Math.Max(_maxDownloading, _vm.Items.Count(i => i.State is SongState.Downloading or SongState.Converting));
            if (_startSignals.TryGetValue(request.VideoId, out var started)) started.TrySetResult();
            if (_gates.TryGetValue(request.VideoId, out var gate)) await gate.Task;
        };
    }

    public void Dispose()
    {
        _vm.Dispose();
        CultureInfo.CurrentCulture = _savedCulture;
        try { if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true); }
        catch (IOException) { }
    }

    private static string Id(int i) => $"vid{i:D8}"[..11];

    private async Task LoadRowsAsync(int count)
    {
        for (var i = 1; i <= count; i++)
        {
            _yt.Videos[Id(i)] = new VideoInfo(Id(i), $"Song {i}", 100, $"Chan {i}", null);
            var row = _vm.Items.Last();
            row.Url = $"https://www.youtube.com/watch?v={Id(i)}";
            await _vm.OnUrlCommittedAsync(row);
            if (i < count) _vm.AddRowCommand.Execute(null);
        }
    }

    private TaskCompletionSource Gate(int i)
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _gates[Id(i)] = gate;
        return gate;
    }

    private Task Started(int i)
    {
        var signal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _startSignals[Id(i)] = signal;
        return signal.Task;
    }

    [Fact]
    public async Task Downloads_run_one_at_a_time_in_list_order()
    {
        await LoadRowsAsync(3);
        var gate2 = Gate(2);
        var row2Started = Started(2);

        var run = _vm.DownloadAllCommand.ExecuteAsync(null);
        await row2Started.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        Assert.Equal("Song 2 of 3, downloading…", _vm.BatchStatusText);
        Assert.Equal([Id(1), Id(2)], _started);
        Assert.Equal(SongState.Saved, _vm.Items[0].State);
        Assert.Equal(SongState.Downloading, _vm.Items[1].State);
        Assert.Equal(SongState.Waiting, _vm.Items[2].State);
        Assert.True(_vm.IsBusy);

        gate2.SetResult();
        await run;

        Assert.Equal([Id(1), Id(2), Id(3)], _started);
        Assert.Equal(1, _maxDownloading);
        Assert.All(_vm.Items, i => Assert.Equal(SongState.Saved, i.State));
        Assert.False(_vm.IsBusy);
        Assert.Equal(NoticeKind.Success, _vm.CurrentNotice!.Kind);
        Assert.Equal("3 saved.", _vm.CurrentNotice.Text);
    }

    [Fact]
    public async Task A_failing_row_does_not_stop_the_batch()
    {
        await LoadRowsAsync(3);
        _yt.Failures.Remove(Id(2));
        _yt.OnDownload = request =>
            request.VideoId == Id(2) ? throw new IOException("disk full") : Task.CompletedTask;

        await _vm.DownloadAllCommand.ExecuteAsync(null);

        Assert.Equal(SongState.Saved, _vm.Items[0].State);
        Assert.Equal(SongState.Failed, _vm.Items[1].State);
        Assert.Equal("Failed: disk full", _vm.Items[1].StatusText);
        Assert.Equal(SongState.Saved, _vm.Items[2].State);
        Assert.False(_vm.IsBusy);
        Assert.Equal(NoticeKind.Warning, _vm.CurrentNotice!.Kind);
        Assert.Equal("2 saved, 1 failed. Select Download all to retry.", _vm.CurrentNotice.Text);
        Assert.True(_vm.DownloadAllCommand.CanExecute(null));
    }

    [Fact]
    public async Task Cancel_stops_the_current_row_and_resets_the_rest()
    {
        await LoadRowsAsync(3);
        Gate(2);
        var row2Started = Started(2);

        var run = _vm.DownloadAllCommand.ExecuteAsync(null);
        await row2Started.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        Assert.True(_vm.CancelCommand.CanExecute(null));
        _vm.CancelCommand.Execute(null);
        await run;

        Assert.Equal(SongState.Saved, _vm.Items[0].State);
        Assert.Equal(SongState.Cancelled, _vm.Items[1].State);
        Assert.Equal(SongState.Ready, _vm.Items[2].State);
        Assert.False(_vm.IsBusy);
        Assert.Equal("Cancelled", _vm.CurrentNotice!.Title);
        Assert.Equal("1 saved before cancelling.", _vm.CurrentNotice.Text);

        _gates.Clear();
        _started.Clear();
        await _vm.DownloadAllCommand.ExecuteAsync(null);

        Assert.Equal([Id(2), Id(3)], _started);
        Assert.All(_vm.Items, i => Assert.Equal(SongState.Saved, i.State));
    }

    [Fact]
    public async Task Existing_files_ask_once_and_skip_leaves_those_rows_ready()
    {
        await LoadRowsAsync(3);
        Directory.CreateDirectory(_folder);
        File.WriteAllText(Path.Combine(_folder, _vm.Items[0].FileName + ".mp3"), "old");
        File.WriteAllText(Path.Combine(_folder, _vm.Items[1].FileName + ".mp3"), "old");
        _dialogs.ReplaceChoice = ConflictChoice.Skip;

        await _vm.DownloadAllCommand.ExecuteAsync(null);

        Assert.Equal(1, _dialogs.ReplaceCalls);
        Assert.Equal(["Song 1.mp3", "Song 2.mp3"], _dialogs.LastReplaceNames);
        Assert.Equal([Id(3)], _started);
        Assert.Equal(SongState.Ready, _vm.Items[0].State);
        Assert.Equal(SongState.Ready, _vm.Items[1].State);
        Assert.Equal(SongState.Saved, _vm.Items[2].State);
    }

    [Fact]
    public async Task Existing_files_replace_downloads_everything()
    {
        await LoadRowsAsync(2);
        Directory.CreateDirectory(_folder);
        File.WriteAllText(Path.Combine(_folder, "Song 1.mp3"), "old");
        _dialogs.ReplaceChoice = ConflictChoice.Replace;

        await _vm.DownloadAllCommand.ExecuteAsync(null);

        Assert.Equal([Id(1), Id(2)], _started);
    }

    [Fact]
    public async Task Existing_files_cancel_runs_nothing()
    {
        await LoadRowsAsync(2);
        Directory.CreateDirectory(_folder);
        File.WriteAllText(Path.Combine(_folder, "Song 1.mp3"), "old");
        _dialogs.ReplaceChoice = ConflictChoice.Cancel;

        await _vm.DownloadAllCommand.ExecuteAsync(null);

        Assert.Empty(_started);
        Assert.All(_vm.Items, i => Assert.Equal(SongState.Ready, i.State));
        Assert.False(_vm.IsBusy);
    }

    [Fact]
    public async Task Same_final_file_name_blocks_the_batch()
    {
        await LoadRowsAsync(3);
        _vm.Items[0].FileName = "Same: Name";
        _vm.Items[1].FileName = "same_ name";

        await _vm.DownloadAllCommand.ExecuteAsync(null);

        Assert.Empty(_started);
        Assert.True(_vm.Items[0].HasNameConflict);
        Assert.True(_vm.Items[1].HasNameConflict);
        Assert.False(_vm.Items[2].HasNameConflict);
        Assert.Equal(NoticeKind.Warning, _vm.CurrentNotice!.Kind);
        Assert.Equal("Same file name", _vm.CurrentNotice.Title);
        Assert.Equal("Two songs would be saved as Same_ Name.mp3. Rename one.", _vm.CurrentNotice.Text);
        Assert.All(_vm.Items, i => Assert.Equal(SongState.Ready, i.State));

        _vm.Items[1].FileName = "Different";
        await _vm.DownloadAllCommand.ExecuteAsync(null);

        Assert.All(_vm.Items, i => Assert.False(i.HasNameConflict));
        Assert.Equal(3, _started.Count);
    }

    [Fact]
    public async Task Unwritable_folder_shows_an_error_and_changes_no_rows()
    {
        await LoadRowsAsync(2);
        const string bad = @"C:\bad<>folder";
        _vm.Folder = bad;

        await _vm.DownloadAllCommand.ExecuteAsync(null);

        Assert.Empty(_started);
        Assert.Equal(NoticeKind.Error, _vm.CurrentNotice!.Kind);
        Assert.Equal($"Can't save to {bad}", _vm.CurrentNotice.Title);
        Assert.All(_vm.Items, i => Assert.Equal(SongState.Ready, i.State));
        Assert.False(_vm.IsBusy);
    }

    [Fact]
    public async Task Saved_rows_are_recorded_and_tags_come_from_the_file_name()
    {
        await LoadRowsAsync(2);
        _vm.Kbps = 320;
        _vm.Items[0].FileName = "Artist - Track";
        var requests = new List<DownloadRequest>();
        var inner = _yt.OnDownload;
        _yt.OnDownload = r => { requests.Add(r); return inner!(r); };
        _time.SetUtcNow(new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero));

        await _vm.DownloadAllCommand.ExecuteAsync(null);

        var first = _vm.Items[0];
        var entry = _history.Find(Id(1))!;
        Assert.Equal(Path.Combine(Path.GetFullPath(_folder), "Artist - Track.mp3"), entry.FilePath);
        Assert.Equal(first.SavedPath, entry.FilePath);
        Assert.Equal(320, entry.Kbps);
        Assert.Equal(_time.GetUtcNow(), entry.DownloadedAt);
        Assert.Equal("Song 1", entry.Title);
        Assert.Equal(TitleCleaner.Split("Artist - Track", "Chan 1"), requests[0].Tags);
        Assert.Equal(TitleCleaner.Split("Song 2", "Chan 2"), requests[1].Tags);
        Assert.Equal(320, requests[0].Kbps);
        Assert.NotNull(_history.Find(Id(2)));
    }

    [Fact]
    public async Task Open_folder_shows_the_last_saved_file_once()
    {
        _settings.Current = _settings.Current with { OpenFolder = true };
        var vm = new BatchViewModel(_yt, _history, _settings, _dialogs, _shell,
            new ImmediateDispatcher(), _time, File.Exists) { Folder = _folder };
        _yt.Videos[Id(1)] = new VideoInfo(Id(1), "Song 1", 100, "Chan", null);
        _yt.Videos[Id(2)] = new VideoInfo(Id(2), "Song 2", 100, "Chan", null);
        vm.Items[0].Url = "https://www.youtube.com/watch?v=" + Id(1);
        await vm.OnUrlCommittedAsync(vm.Items[0]);
        vm.AddRowCommand.Execute(null);
        vm.Items[1].Url = "https://www.youtube.com/watch?v=" + Id(2);
        await vm.OnUrlCommittedAsync(vm.Items[1]);

        await vm.DownloadAllCommand.ExecuteAsync(null);

        Assert.Equal([vm.Items[1].SavedPath!], _shell.Shown);
        vm.Dispose();
    }

    [Fact]
    public async Task Download_all_saves_folder_and_quality_to_settings()
    {
        _settings.Current = _settings.Current with { OpenFolder = false, Theme = "dark" };
        await LoadRowsAsync(1);
        _vm.Kbps = 128;

        await _vm.DownloadAllCommand.ExecuteAsync(null);

        Assert.Equal(Path.GetFullPath(_folder), _settings.Current.Folder);
        Assert.Equal(128, _settings.Current.Kbps);
        Assert.Equal("dark", _settings.Current.Theme);
    }

    [Fact]
    public async Task A_settings_file_that_cannot_be_read_does_not_stop_the_batch_or_lose_settings()
    {
        _settings.Current = _settings.Current with { OpenFolder = false, Theme = "dark", Folder = @"G:\Musics" };
        _settings.ReadError = new IOException("The file is in use.");
        await LoadRowsAsync(1);

        await _vm.DownloadAllCommand.ExecuteAsync(null);

        Assert.Equal(SongState.Saved, _vm.Items[0].State);
        Assert.Equal(@"G:\Musics", _settings.Current.Folder);
        Assert.Equal("dark", _settings.Current.Theme);
    }

    [Theory]
    [InlineData(typeof(IOException))]
    [InlineData(typeof(UnauthorizedAccessException))]
    public async Task A_history_file_that_cannot_be_written_still_counts_the_song_as_saved(Type error)
    {
        await LoadRowsAsync(2);
        _history.RecordError = (Exception)Activator.CreateInstance(error)!;

        await _vm.DownloadAllCommand.ExecuteAsync(null);

        Assert.All(_vm.Items, r =>
        {
            Assert.Equal(SongState.Saved, r.State);
            Assert.Equal("Saved", r.StatusText);
            Assert.True(File.Exists(r.SavedPath));
        });
        Assert.Equal(NoticeKind.Success, _vm.CurrentNotice!.Kind);
        Assert.Equal("2 saved.", _vm.BatchStatusText);
    }

    [Fact]
    public async Task The_quality_is_fixed_for_the_whole_batch()
    {
        await LoadRowsAsync(2);
        var requests = new List<DownloadRequest>();
        var inner = _yt.OnDownload;
        _yt.OnDownload = r => { requests.Add(r); return inner!(r); };
        var gate = Gate(1);
        var started = Started(1);

        var run = _vm.DownloadAllCommand.ExecuteAsync(null);
        await started;
        _vm.Kbps = 320;
        gate.SetResult();
        await run;

        Assert.Equal([192, 192], requests.Select(r => r.Kbps));
        Assert.Equal(192, _history.Find(Id(2))!.Kbps);
    }

    [Fact]
    public async Task Download_all_needs_a_runnable_row_and_is_blocked_while_updating()
    {
        Assert.False(_vm.DownloadAllCommand.CanExecute(null));
        await LoadRowsAsync(1);
        Assert.True(_vm.DownloadAllCommand.CanExecute(null));
        _vm.IsUpdating = true;
        Assert.False(_vm.DownloadAllCommand.CanExecute(null));
        _vm.IsUpdating = false;
        Assert.True(_vm.DownloadAllCommand.CanExecute(null));
        Assert.False(_vm.CancelCommand.CanExecute(null));
    }
}
