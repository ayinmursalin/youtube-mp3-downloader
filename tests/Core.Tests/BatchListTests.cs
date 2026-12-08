using System.Globalization;
using Microsoft.Extensions.Time.Testing;
using Mp3Downloader.Core.Links;
using Mp3Downloader.Core.Storage;
using Mp3Downloader.Core.Testing;
using Mp3Downloader.Core.Tests.TestDoubles;
using Mp3Downloader.Core.ViewModels;
using Mp3Downloader.Core.YtDlp;
using Xunit;

namespace Mp3Downloader.Core.Tests;

public sealed class BatchListTests : IDisposable
{
    private readonly CultureInfo _savedCulture = CultureInfo.CurrentCulture;
    private readonly FakeYtDlp _yt = new();
    private readonly InMemoryHistory _history = new();
    private readonly InMemorySettingsStore _settings = new();
    private readonly FakeDialogs _dialogs = new();
    private readonly FakeTimeProvider _time = new();
    private readonly BatchViewModel _vm;

    public BatchListTests()
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
        _vm = new BatchViewModel(_yt, _history, _settings, _dialogs, new FakeShell(),
            new ImmediateDispatcher(), _time, _ => true);
    }

    public void Dispose()
    {
        _vm.Dispose();
        CultureInfo.CurrentCulture = _savedCulture;
    }

    private static string Id(int i) => $"vid{i:D8}"[..11];

    private void AddVideo(int i) => _yt.Videos[Id(i)] = new VideoInfo(Id(i), $"Song {i}", 100, "Chan", null);

    private void AddPlaylist(string id, int count, bool truncated = false)
    {
        for (var i = 1; i <= count; i++) AddVideo(i);
        _yt.Playlists[id] = new PlaylistInfo(id, "Mix",
            [.. Enumerable.Range(1, count).Select(i => new PlaylistEntry(Id(i), $"Song {i}", 100, null))], truncated);
    }

    private async Task<SongItemViewModel> CommitAsync(string url, SongItemViewModel? row = null)
    {
        row ??= _vm.Items.Last();
        row.Url = url;
        await _vm.OnUrlCommittedAsync(row);
        return row;
    }

    [Fact]
    public void Starts_with_one_empty_row_and_adds_up_to_ten()
    {
        Assert.Single(_vm.Items);
        Assert.Equal(SongState.Empty, _vm.Items[0].State);
        Assert.Equal(10, _vm.FreeSlots);

        for (var i = 0; i < 12; i++) _vm.AddRowCommand.Execute(null);

        Assert.Equal(10, _vm.Items.Count);
        Assert.False(_vm.CanAddRow);
        Assert.False(_vm.AddRowCommand.CanExecute(null));
    }

    [Fact]
    public async Task Free_slots_count_rows_that_are_in_use()
    {
        AddVideo(1);
        await CommitAsync("https://youtu.be/" + Id(1));
        _vm.AddRowCommand.Execute(null);

        Assert.Equal(9, _vm.FreeSlots);
        Assert.Equal(SongState.Ready, _vm.Items[0].State);
    }

    [Fact]
    public async Task A_duplicate_video_clears_the_new_row_and_highlights_the_existing_one_for_two_seconds()
    {
        AddVideo(1);
        var first = await CommitAsync(YouTubeLinks.WatchUrl(Id(1)));
        _vm.AddRowCommand.Execute(null);
        var second = _vm.Items[1];

        await CommitAsync(YouTubeLinks.WatchUrl(Id(1)) + "&list=PLx", second);

        Assert.Equal(SongState.Empty, second.State);
        Assert.Equal("", second.Url);
        Assert.True(first.IsHighlighted);

        _time.Advance(TimeSpan.FromSeconds(2.1));
        await WaitUntil(() => !first.IsHighlighted);
        Assert.False(first.IsHighlighted);
    }

    [Fact]
    public async Task An_invalid_link_shows_the_row_error()
    {
        var row = await CommitAsync("not a link");

        Assert.Equal(SongState.LoadFailed, row.State);
        Assert.Equal("Not a YouTube link", row.StatusText);
    }

    [Fact]
    public async Task A_playlist_link_opens_the_picker_with_the_free_slots_and_confirming_fills_rows_in_order()
    {
        AddPlaylist("PL1", 5);
        _vm.AddRowCommand.Execute(null);
        _vm.Items[0].Url = YouTubeLinks.WatchUrl(Id(5));
        await _vm.OnUrlCommittedAsync(_vm.Items[0]);
        _dialogs.Pick = p => [.. p.Items.Take(3).Select(i => i.Entry)];

        var target = _vm.Items[1];
        await CommitAsync(YouTubeLinks.PlaylistUrl("PL1"), target);

        Assert.Equal(5, _dialogs.LastPicker!.Items.Count);
        Assert.Equal("4 of 9 selected", _dialogs.LastPicker.LimitText);
        Assert.Equal(4, _vm.Items.Count(i => i.State == SongState.Ready));
        Assert.Equal([Id(5), Id(1), Id(2), Id(3)], _vm.Items.Select(i => i.VideoId));
        Assert.Equal("Song 1", _vm.Items[1].Title);
        Assert.Equal(6, _vm.FreeSlots);
    }

    [Fact]
    public async Task Cancelling_the_picker_leaves_the_row_empty()
    {
        AddPlaylist("PL1", 3);

        var row = await CommitAsync(YouTubeLinks.PlaylistUrl("PL1"));

        Assert.Equal(1, _dialogs.PickerCalls);
        Assert.Equal(SongState.Empty, row.State);
        Assert.Equal("", row.Url);
        Assert.Single(_vm.Items);
    }

    [Fact]
    public async Task A_playlist_that_fails_to_load_marks_the_row_failed()
    {
        var row = await CommitAsync(YouTubeLinks.PlaylistUrl("PLmissing"));

        Assert.Equal(SongState.LoadFailed, row.State);
        Assert.Equal("Couldn't load this playlist: Playlist unavailable", row.StatusText);
        Assert.Equal(0, _dialogs.PickerCalls);
    }

    private const string BusyPlaylistText = "Playlist not opened: songs are downloading. Press Enter to try again when they finish.";

    [Fact]
    public async Task A_batch_that_starts_while_a_playlist_loads_keeps_the_picker_closed()
    {
        AddPlaylist("PL1", 3);
        _yt.OnGetPlaylist = () => { _vm.IsBusy = true; return Task.CompletedTask; };

        var row = await CommitAsync(YouTubeLinks.PlaylistUrl("PL1"));

        Assert.Equal(0, _dialogs.PickerCalls);
        Assert.Single(_vm.Items);
        Assert.Equal(SongState.LoadFailed, row.State);
        Assert.Equal(BusyPlaylistText, row.StatusText);
        Assert.Equal(YouTubeLinks.PlaylistUrl("PL1"), row.Url);
    }

    [Fact]
    public async Task A_batch_that_starts_while_the_picker_is_open_adds_no_rows()
    {
        AddPlaylist("PL1", 3);
        _dialogs.Pick = p => { _vm.IsBusy = true; return p.Selected; };

        var row = await CommitAsync(YouTubeLinks.PlaylistUrl("PL1"));

        Assert.Single(_vm.Items);
        Assert.Equal(SongState.LoadFailed, row.State);
        Assert.Equal(BusyPlaylistText, row.StatusText);
    }

    [Fact]
    public async Task A_picker_that_fails_marks_the_row_failed_instead_of_throwing()
    {
        AddPlaylist("PL1", 3);
        _dialogs.Pick = _ => throw new InvalidOperationException("Only one dialog can be open.");

        var row = await CommitAsync(YouTubeLinks.PlaylistUrl("PL1"));

        Assert.Equal(SongState.LoadFailed, row.State);
        Assert.Equal("Couldn't load this playlist: Only one dialog can be open.", row.StatusText);
    }

    [Fact]
    public async Task ChoosePlaylistSongs_opens_no_picker_and_adds_no_rows_once_a_batch_has_started()
    {
        AddPlaylist("PL1", 4);
        var row = await CommitAsync(YouTubeLinks.WatchUrl(Id(2)) + "&list=PL1");
        var choose = (CommunityToolkit.Mvvm.Input.IAsyncRelayCommand<SongItemViewModel>)_vm.ChoosePlaylistSongsCommand;

        _yt.OnGetPlaylist = () => { _vm.IsBusy = true; return Task.CompletedTask; };
        await choose.ExecuteAsync(row);
        Assert.Equal(0, _dialogs.PickerCalls);

        _vm.IsBusy = false;
        _yt.OnGetPlaylist = null;
        _dialogs.Pick = p => { _vm.IsBusy = true; return p.Selected; };
        await choose.ExecuteAsync(row);
        Assert.Equal(1, _dialogs.PickerCalls);
        Assert.Equal([row], _vm.Items);
        Assert.Equal(SongState.Ready, row.State);
    }

    [Fact]
    public async Task ChoosePlaylistSongs_with_a_failing_picker_does_not_throw()
    {
        AddPlaylist("PL1", 4);
        var row = await CommitAsync(YouTubeLinks.WatchUrl(Id(2)) + "&list=PL1");
        _dialogs.Pick = _ => throw new InvalidOperationException("Only one dialog can be open.");

        await ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand<SongItemViewModel>)_vm.ChoosePlaylistSongsCommand)
            .ExecuteAsync(row);

        Assert.Equal([row], _vm.Items);
        Assert.Equal(SongState.Ready, row.State);
    }

    [Fact]
    public async Task Picker_selection_never_pushes_the_list_past_ten_rows()
    {
        AddPlaylist("PL1", 10);
        for (var i = 0; i < 9; i++) _vm.AddRowCommand.Execute(null);
        _dialogs.Pick = p => [.. p.Items.Select(i => i.Entry)];

        await CommitAsync(YouTubeLinks.PlaylistUrl("PL1"), _vm.Items[0]);

        Assert.Equal(10, _vm.Items.Count);
        Assert.All(_vm.Items, i => Assert.Equal(SongState.Ready, i.State));
    }

    [Fact]
    public async Task ChoosePlaylistSongs_on_a_video_in_playlist_row_offers_the_rest_with_its_own_video_unticked()
    {
        AddPlaylist("PL1", 4);
        var row = await CommitAsync(YouTubeLinks.WatchUrl(Id(2)) + "&list=PL1");
        Assert.Equal("PL1", row.PlaylistId);
        _dialogs.Pick = p => [p.Items[2].Entry];

        await ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand<SongItemViewModel>)_vm.ChoosePlaylistSongsCommand)
            .ExecuteAsync(row);

        var own = _dialogs.LastPicker!.Items[1];
        Assert.False(own.IsChecked);
        Assert.False(own.IsEnabled);
        Assert.Equal(3, _dialogs.LastPicker.Items.Count(i => i.IsChecked));
        Assert.Equal("3 of 9 selected", _dialogs.LastPicker.LimitText);
        Assert.Equal([Id(2), Id(3)], _vm.Items.Select(i => i.VideoId));
    }

    [Fact]
    public async Task ChoosePlaylistSongs_cannot_run_for_a_row_without_a_playlist()
    {
        AddVideo(1);
        var row = await CommitAsync(YouTubeLinks.WatchUrl(Id(1)));

        Assert.False(_vm.ChoosePlaylistSongsCommand.CanExecute(row));
    }

    [Fact]
    public async Task ClearFinished_removes_only_saved_rows_and_keeps_one_empty_row_when_nothing_is_left()
    {
        AddVideo(1);
        AddVideo(2);
        var a = await CommitAsync(YouTubeLinks.WatchUrl(Id(1)));
        _vm.AddRowCommand.Execute(null);
        var b = await CommitAsync(YouTubeLinks.WatchUrl(Id(2)));
        a.State = SongState.Saved;

        _vm.ClearFinishedCommand.Execute(null);
        Assert.Equal([b], _vm.Items);

        b.State = SongState.Saved;
        _vm.ClearFinishedCommand.Execute(null);
        Assert.Single(_vm.Items);
        Assert.Equal(SongState.Empty, _vm.Items[0].State);
    }

    [Fact]
    public async Task RemoveRow_removes_it_and_keeps_one_empty_row_when_the_list_would_be_empty()
    {
        AddVideo(1);
        var a = await CommitAsync(YouTubeLinks.WatchUrl(Id(1)));

        _vm.RemoveRowCommand.Execute(a);

        Assert.Single(_vm.Items);
        Assert.NotSame(a, _vm.Items[0]);
        Assert.Equal(SongState.Empty, _vm.Items[0].State);
        Assert.Equal(10, _vm.FreeSlots);
    }

    [Fact]
    public async Task While_busy_the_list_commands_cannot_execute()
    {
        AddVideo(1);
        var row = await CommitAsync(YouTubeLinks.WatchUrl(Id(1)) + "&list=PL1");
        Assert.True(_vm.AddRowCommand.CanExecute(null));
        Assert.True(_vm.RemoveRowCommand.CanExecute(row));
        Assert.True(_vm.ClearFinishedCommand.CanExecute(null));
        Assert.True(_vm.ChoosePlaylistSongsCommand.CanExecute(row));
        var changed = 0;
        _vm.AddRowCommand.CanExecuteChanged += (_, _) => changed++;

        _vm.IsBusy = true;

        Assert.True(changed > 0);
        Assert.False(_vm.AddRowCommand.CanExecute(null));
        Assert.False(_vm.RemoveRowCommand.CanExecute(row));
        Assert.False(_vm.ClearFinishedCommand.CanExecute(null));
        Assert.False(_vm.ChoosePlaylistSongsCommand.CanExecute(row));
    }

    [Fact]
    public async Task Kbps_comes_from_settings_and_changes_reach_every_row()
    {
        var store = new InMemorySettingsStore(AppSettings.Default with { Kbps = 320 });
        using var vm = new BatchViewModel(_yt, _history, store, _dialogs, new FakeShell(),
            new ImmediateDispatcher(), _time, _ => true);
        Assert.Equal(320, vm.Kbps);

        AddVideo(1);
        vm.Items[0].Url = YouTubeLinks.WatchUrl(Id(1));
        await vm.OnUrlCommittedAsync(vm.Items[0]);
        var at320 = vm.Items[0].SizeText;
        vm.Kbps = 128;

        Assert.NotEqual(at320, vm.Items[0].SizeText);
    }

    private static async Task WaitUntil(Func<bool> condition)
    {
        for (var i = 0; i < 100 && !condition(); i++) await Task.Delay(10);
    }
}
