using Microsoft.Extensions.Time.Testing;
using Mp3Downloader.Core.Storage;
using Mp3Downloader.Core.Testing;
using Mp3Downloader.Core.Tests.TestDoubles;
using Mp3Downloader.Core.ViewModels;
using Mp3Downloader.Core.YtDlp;
using Xunit;

namespace Mp3Downloader.Core.Tests;

public sealed class BatchMaintenanceTests : IDisposable
{
    private readonly FakeYtDlp _yt = new();
    private readonly InMemoryHistory _history = new();
    private readonly InMemorySettingsStore _settings = new();
    private readonly FakeDialogs _dialogs = new();
    private readonly FakeTimeProvider _time = new();
    private readonly BatchViewModel _vm;

    public BatchMaintenanceTests()
    {
        _time.SetUtcNow(new DateTimeOffset(2026, 12, 8, 12, 0, 0, TimeSpan.Zero));
        _vm = new BatchViewModel(_yt, _history, _settings, _dialogs, new FakeShell(),
            new ImmediateDispatcher(), _time, File.Exists);
    }

    public void Dispose() => _vm.Dispose();

    private void CheckedAgo(TimeSpan ago) =>
        _settings.Current = _settings.Current with { LastUpdateCheck = _time.GetUtcNow() - ago };

    private async Task LoadRunnableRowAsync(string id = "abcdefghijk")
    {
        _yt.Videos[id] = new VideoInfo(id, "Song", 100, "Chan", null);
        var row = _vm.Items.Last();
        row.Url = "https://www.youtube.com/watch?v=" + id;
        await _vm.OnUrlCommittedAsync(row);
    }

    [Fact]
    public async Task Startup_never_checked_updates_once()
    {
        await _vm.StartupAsync();
        Assert.Equal(1, _yt.UpdateCalls);
    }

    [Fact]
    public async Task Startup_checked_seven_days_ago_updates()
    {
        CheckedAgo(TimeSpan.FromDays(7));
        await _vm.StartupAsync();
        Assert.Equal(1, _yt.UpdateCalls);
    }

    [Fact]
    public async Task Startup_checked_recently_does_nothing()
    {
        CheckedAgo(TimeSpan.FromDays(7) - TimeSpan.FromMinutes(1));
        var before = _settings.Current;
        await _vm.StartupAsync();
        Assert.Equal(0, _yt.UpdateCalls);
        Assert.Equal(before, _settings.Current);
        Assert.Null(_vm.CurrentNotice);
    }

    [Fact]
    public async Task While_updating_downloads_are_blocked_and_status_shown()
    {
        await LoadRunnableRowAsync();
        Assert.True(_vm.DownloadAllCommand.CanExecute(null));
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _yt.OnUpdate = () => gate.Task;

        var startup = _vm.StartupAsync();

        Assert.True(_vm.IsUpdating);
        Assert.Equal("Updating downloader…", _vm.BatchStatusText);
        Assert.False(_vm.DownloadAllCommand.CanExecute(null));
        Assert.False(_vm.UpdateDownloaderCommand.CanExecute(null));

        gate.SetResult();
        await startup;

        Assert.False(_vm.IsUpdating);
        Assert.Equal("", _vm.BatchStatusText);
        Assert.True(_vm.DownloadAllCommand.CanExecute(null));
        Assert.True(_vm.UpdateDownloaderCommand.CanExecute(null));
    }

    [Fact]
    public async Task Startup_updated_shows_success_notice_and_saves_time()
    {
        _yt.NextUpdate = new UpdateResult(true, "Updated to 2026.12.01");
        await _vm.StartupAsync();

        Assert.Equal(new Notice(NoticeKind.Success, "Downloader updated", "Updated to 2026.12.01"), _vm.CurrentNotice);
        Assert.Equal(_time.GetUtcNow(), _settings.Current.LastUpdateCheck);
    }

    [Fact]
    public async Task Startup_already_current_is_silent_but_saves_time()
    {
        _yt.NextUpdate = new UpdateResult(false, "up to date");
        await _vm.StartupAsync();

        Assert.Null(_vm.CurrentNotice);
        Assert.Equal(_time.GetUtcNow(), _settings.Current.LastUpdateCheck);
    }

    [Fact]
    public async Task Startup_failure_is_silent_and_keeps_old_check_time()
    {
        var old = _time.GetUtcNow() - TimeSpan.FromDays(10);
        _settings.Current = _settings.Current with { LastUpdateCheck = old };
        _yt.UpdateFailure = "offline";

        await _vm.StartupAsync();

        Assert.Null(_vm.CurrentNotice);
        Assert.Equal(old, _settings.Current.LastUpdateCheck);
        Assert.False(_vm.IsUpdating);
        Assert.Equal("", _vm.BatchStatusText);
    }

    [Fact]
    public async Task Manual_update_reports_updated()
    {
        _yt.NextUpdate = new UpdateResult(true, "Updated to X");
        await _vm.UpdateDownloaderCommand.ExecuteAsync(null);

        Assert.Equal(new Notice(NoticeKind.Success, "Downloader updated", "Updated to X"), _vm.CurrentNotice);
        Assert.Equal(_time.GetUtcNow(), _settings.Current.LastUpdateCheck);
    }

    [Fact]
    public async Task Manual_update_with_an_unreadable_settings_file_reports_updated_and_keeps_the_settings()
    {
        _settings.Current = _settings.Current with { Folder = @"G:\Musics", Theme = "dark", Kbps = 320 };
        _settings.ReadError = new IOException("The file is in use.");
        _yt.NextUpdate = new UpdateResult(true, "Updated to X");

        await _vm.UpdateDownloaderCommand.ExecuteAsync(null);

        Assert.Equal(new Notice(NoticeKind.Success, "Downloader updated", "Updated to X"), _vm.CurrentNotice);
        Assert.Equal(AppSettings.Default with { Folder = @"G:\Musics", Theme = "dark", Kbps = 320 }, _settings.Current);
    }

    [Fact]
    public async Task Manual_update_reports_up_to_date()
    {
        _yt.NextUpdate = new UpdateResult(false, "Already latest");
        await _vm.UpdateDownloaderCommand.ExecuteAsync(null);

        Assert.Equal(new Notice(NoticeKind.Info, "Downloader is up to date", "Already latest"), _vm.CurrentNotice);
        Assert.Equal(_time.GetUtcNow(), _settings.Current.LastUpdateCheck);
    }

    [Fact]
    public async Task Manual_update_failure_shows_error_and_keeps_check_time()
    {
        _yt.UpdateFailure = "no network";
        await _vm.UpdateDownloaderCommand.ExecuteAsync(null);

        Assert.Equal(new Notice(NoticeKind.Error, "Couldn't update the downloader", "no network"), _vm.CurrentNotice);
        Assert.Null(_settings.Current.LastUpdateCheck);
        Assert.False(_vm.IsUpdating);
    }

    [Fact]
    public void Manual_update_is_disabled_while_busy()
    {
        _vm.IsBusy = true;
        Assert.False(_vm.UpdateDownloaderCommand.CanExecute(null));
        Assert.False(_vm.ClearHistoryCommand.CanExecute(null));
        _vm.IsBusy = false;
        Assert.True(_vm.UpdateDownloaderCommand.CanExecute(null));
        Assert.True(_vm.ClearHistoryCommand.CanExecute(null));
    }

    [Fact]
    public async Task Clear_history_declined_changes_nothing()
    {
        _history.Record(new HistoryEntry("abcdefghijk", "Song", "x.mp3", 192, _time.GetUtcNow()));
        await LoadRunnableRowAsync();
        var before = _vm.Items[0].HistoryText;
        Assert.NotNull(before);
        _dialogs.ClearHistoryAnswer = false;

        await _vm.ClearHistoryCommand.ExecuteAsync(null);

        Assert.NotNull(_history.Find("abcdefghijk"));
        Assert.Equal(before, _vm.Items[0].HistoryText);
        Assert.Null(_vm.CurrentNotice);
    }

    [Fact]
    public async Task Clear_history_confirmed_clears_and_refreshes_rows()
    {
        _history.Record(new HistoryEntry("abcdefghijk", "Song", "x.mp3", 192, _time.GetUtcNow()));
        await LoadRunnableRowAsync();
        Assert.NotNull(_vm.Items[0].HistoryText);

        await _vm.ClearHistoryCommand.ExecuteAsync(null);

        Assert.Null(_history.Find("abcdefghijk"));
        Assert.All(_vm.Items, row => Assert.Null(row.HistoryText));
        Assert.Equal(new Notice(NoticeKind.Info, "Download history cleared",
            "Songs are no longer marked as downloaded."), _vm.CurrentNotice);
    }
}
