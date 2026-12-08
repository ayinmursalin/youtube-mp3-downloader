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

    private void AddPlaylist(string id, int count, bool truncated = false, int first = 1)
    {
        for (var i = first; i < first + count; i++) AddVideo(i);
        _yt.Playlists[id] = new PlaylistInfo(id, "Mix",
            [.. Enumerable.Range(first, count).Select(i => new PlaylistEntry(Id(i), $"Song {i}", 100, null))], truncated);
    }

    /// <summary>Holds the info fetch of one video open until the returned gate is released.</summary>
    private TaskCompletionSource HoldVideo(int i)
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _yt.OnGetVideo = id => id == Id(i) ? gate.Task : Task.CompletedTask;
        return gate;
    }

    private static TaskCompletionSource NewGate() => new(TaskCreationOptions.RunContinuationsAsynchronously);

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

    // ----- Songs added from a playlist wait their turn to load, but already count as in the list -----

    [Fact]
    public async Task Songs_waiting_to_load_show_it_and_count_against_a_second_picker()
    {
        AddPlaylist("PL1", 3);
        AddPlaylist("PL2", 3, first: 11);
        var hold = HoldVideo(1);
        _dialogs.Pick = p => p.Selected;
        var first = CommitAsync(YouTubeLinks.PlaylistUrl("PL1"), _vm.Items[0]);

        Assert.Equal([Id(1), Id(2), Id(3)], _vm.Items.Select(i => i.VideoId));
        Assert.All(_vm.Items.Skip(1), r =>
        {
            Assert.Equal(SongState.Loading, r.State);
            Assert.Equal("Waiting to load…", r.StatusText);
        });
        Assert.Equal(7, _vm.FreeSlots);

        _vm.AddRowCommand.Execute(null);
        await CommitAsync(YouTubeLinks.PlaylistUrl("PL2"), _vm.Items[3]);
        Assert.Equal("3 of 7 selected", _dialogs.LastPicker!.LimitText);

        hold.SetResult();
        await first;
        Assert.Equal(6, _vm.Items.Count(i => i.State == SongState.Ready));
    }

    [Fact]
    public async Task Making_room_for_a_playlist_never_removes_songs_waiting_to_load()
    {
        AddPlaylist("PL1", 9);
        AddPlaylist("PL2", 3, first: 21);
        var hold = HoldVideo(1);
        _dialogs.Pick = p => p.Selected;
        var first = CommitAsync(YouTubeLinks.PlaylistUrl("PL1"), _vm.Items[0]);
        _vm.AddRowCommand.Execute(null);

        _dialogs.Pick = p => [.. p.Items.Select(i => i.Entry)];
        await CommitAsync(YouTubeLinks.PlaylistUrl("PL2"), _vm.Items[9]);

        Assert.Equal([.. Enumerable.Range(1, 9).Select(Id), Id(21)], _vm.Items.Select(i => i.VideoId));
        hold.SetResult();
        await first;
        Assert.All(_vm.Items, i => Assert.Equal(SongState.Ready, i.State));
    }

    [Fact]
    public async Task Pasting_a_song_that_is_waiting_to_load_highlights_it_instead()
    {
        AddPlaylist("PL1", 3);
        var hold = HoldVideo(1);
        _dialogs.Pick = p => p.Selected;
        var first = CommitAsync(YouTubeLinks.PlaylistUrl("PL1"), _vm.Items[0]);
        _vm.AddRowCommand.Execute(null);

        var pasted = await CommitAsync(YouTubeLinks.WatchUrl(Id(3)), _vm.Items[3]);

        Assert.Equal(SongState.Empty, pasted.State);
        Assert.Equal("", pasted.Url);
        Assert.True(_vm.Items[2].IsHighlighted);
        hold.SetResult();
        await first;
    }

    [Fact]
    public async Task The_picker_marks_songs_waiting_to_load_as_already_in_the_list()
    {
        AddPlaylist("PL1", 3);
        var hold = HoldVideo(1);
        _dialogs.Pick = p => p.Selected;
        var first = CommitAsync(YouTubeLinks.PlaylistUrl("PL1"), _vm.Items[0]);
        _vm.AddRowCommand.Execute(null);

        _dialogs.Pick = _ => null;
        await CommitAsync(YouTubeLinks.PlaylistUrl("PL1"), _vm.Items[3]);

        Assert.All(_dialogs.LastPicker!.Items, i =>
        {
            Assert.Equal("Already in the list", i.HistoryText);
            Assert.False(i.IsChecked);
        });
        hold.SetResult();
        await first;
    }

    [Fact]
    public async Task A_song_removed_while_waiting_to_load_is_not_loaded()
    {
        AddPlaylist("PL1", 3);
        var hold = HoldVideo(1);
        var fetched = new List<string>();
        var inner = _yt.OnGetVideo!;
        _yt.OnGetVideo = id => { fetched.Add(id); return inner(id); };
        _dialogs.Pick = p => p.Selected;
        var first = CommitAsync(YouTubeLinks.PlaylistUrl("PL1"), _vm.Items[0]);

        _vm.RemoveRowCommand.Execute(_vm.Items[1]);
        hold.SetResult();
        await first;

        Assert.Equal([Id(1), Id(3)], fetched);
        Assert.Equal([Id(1), Id(3)], _vm.Items.Select(i => i.VideoId));
    }

    // ----- Pickers that waited behind another dialog -----

    private async Task RunTwoOverlappingPickersAsync(string secondPlaylist)
    {
        var gate1 = NewGate();
        var gate2 = NewGate();
        var gates = new Queue<TaskCompletionSource>([gate1, gate2]);
        _dialogs.HoldPicker = _ => gates.Dequeue().Task;
        _dialogs.Pick = p => p.Selected;
        _vm.AddRowCommand.Execute(null);

        var first = CommitAsync(YouTubeLinks.PlaylistUrl("PL1"), _vm.Items[0]);
        var second = CommitAsync(YouTubeLinks.PlaylistUrl(secondPlaylist), _vm.Items[1]);
        gate1.SetResult();
        await first;
        gate2.SetResult();
        await second;
    }

    [Fact]
    public async Task Two_overlapping_pickers_of_one_playlist_add_no_duplicates_and_stay_within_ten()
    {
        AddPlaylist("PL1", 12);

        await RunTwoOverlappingPickersAsync("PL1");

        Assert.Equal(10, _vm.Items.Count);
        Assert.Equal([.. Enumerable.Range(1, 9).Select(Id)], _vm.Items.Where(i => i.VideoId is not null).Select(i => i.VideoId));
        Assert.Equal(SongState.Empty, _vm.Items[9].State);
    }

    [Fact]
    public async Task Two_overlapping_pickers_of_different_playlists_stay_within_ten()
    {
        AddPlaylist("PL1", 12);
        AddPlaylist("PL2", 12, first: 31);

        await RunTwoOverlappingPickersAsync("PL2");

        Assert.Equal([.. Enumerable.Range(1, 9).Select(Id), Id(31)], _vm.Items.Select(i => i.VideoId));
        Assert.All(_vm.Items, i => Assert.Equal(SongState.Ready, i.State));
    }

    [Fact]
    public async Task A_picker_that_returns_more_than_the_free_slots_never_pushes_the_list_past_ten()
    {
        AddPlaylist("PL1", 12);
        var row = await CommitAsync(YouTubeLinks.WatchUrl(Id(2)) + "&list=PL1");
        _dialogs.Pick = p => [.. p.Items.Select(i => i.Entry)];

        await ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand<SongItemViewModel>)_vm.ChoosePlaylistSongsCommand)
            .ExecuteAsync(row);

        Assert.Equal([Id(2), Id(1), .. Enumerable.Range(3, 8).Select(Id)], _vm.Items.Select(i => i.VideoId));
    }

    // ----- Download all waits for songs that are still loading -----

    [Fact]
    public async Task Download_all_is_disabled_and_the_status_says_so_while_songs_load()
    {
        AddPlaylist("PL1", 3);
        var hold = HoldVideo(2);
        _dialogs.Pick = p => p.Selected;
        var first = CommitAsync(YouTubeLinks.PlaylistUrl("PL1"), _vm.Items[0]);
        var changed = 0;
        _vm.DownloadAllCommand.CanExecuteChanged += (_, _) => changed++;

        Assert.Equal(SongState.Ready, _vm.Items[0].State);
        Assert.False(_vm.DownloadAllCommand.CanExecute(null));
        Assert.Equal("Loading songs…", _vm.BatchStatusText);

        hold.SetResult();
        await first;

        Assert.True(changed > 0);
        Assert.True(_vm.DownloadAllCommand.CanExecute(null));
        Assert.Equal("", _vm.BatchStatusText);
    }
}
