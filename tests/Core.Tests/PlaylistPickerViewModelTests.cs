using System.Globalization;
using Mp3Downloader.Core.Storage;
using Mp3Downloader.Core.Tests.TestDoubles;
using Mp3Downloader.Core.ViewModels;
using Mp3Downloader.Core.YtDlp;
using Xunit;

namespace Mp3Downloader.Core.Tests;

public sealed class PlaylistPickerViewModelTests : IDisposable
{
    private readonly CultureInfo _savedCulture = CultureInfo.CurrentCulture;
    private readonly InMemoryHistory _history = new();

    public PlaylistPickerViewModelTests() => CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");

    public void Dispose() => CultureInfo.CurrentCulture = _savedCulture;

    private static PlaylistInfo Playlist(int count, bool truncated = false) =>
        new("PL1", "Mix", [.. Enumerable.Range(1, count).Select(i => new PlaylistEntry($"vid{i:D8}abc"[..11], $"Song {i}", 100, null))], truncated);

    private PlaylistPickerViewModel Make(PlaylistInfo info, int freeSlots, params string[] inList) =>
        new(info, freeSlots, _history, inList, _ => true);

    [Fact]
    public void Pre_ticks_the_first_entries_up_to_the_free_slots()
    {
        var picker = Make(Playlist(12), 9);

        Assert.Equal(9, picker.SelectedCount);
        Assert.All(picker.Items.Take(9), i => Assert.True(i.IsChecked));
        Assert.All(picker.Items.Skip(9), i => Assert.False(i.IsChecked));
        Assert.Equal("9 of 9 selected", picker.LimitText);
        Assert.True(picker.CanConfirm);
    }

    [Fact]
    public void History_entries_start_unticked_with_their_text_and_are_skipped_by_the_pre_tick()
    {
        var info = Playlist(4);
        _history.Record(new HistoryEntry(info.Entries[0].VideoId, "Song 1", "C:\\m\\1.mp3", 128, DateTimeOffset.UtcNow));

        var picker = Make(info, 3);

        Assert.False(picker.Items[0].IsChecked);
        Assert.StartsWith("Downloaded ", picker.Items[0].HistoryText);
        Assert.Null(picker.Items[1].HistoryText);
        Assert.Equal(["Song 2", "Song 3", "Song 4"], picker.Selected.Select(e => e.Title));
    }

    [Fact]
    public void Entries_already_in_the_list_are_unticked_disabled_and_noted()
    {
        var info = Playlist(3);

        var picker = Make(info, 5, info.Entries[1].VideoId);

        var item = picker.Items[1];
        Assert.False(item.IsChecked);
        Assert.False(item.IsEnabled);
        Assert.Equal("Already in the list", item.HistoryText);
        Assert.Equal(2, picker.SelectedCount);
    }

    [Fact]
    public void Reaching_the_limit_disables_unticked_items_and_unticking_re_enables_them()
    {
        var info = Playlist(5);
        var picker = Make(info, 2);

        Assert.Equal(2, picker.SelectedCount);
        Assert.All(picker.Items.Skip(2), i => Assert.False(i.IsEnabled));
        Assert.All(picker.Items.Take(2), i => Assert.True(i.IsEnabled));

        picker.Items[0].IsChecked = false;

        Assert.Equal(1, picker.SelectedCount);
        Assert.Equal("1 of 2 selected", picker.LimitText);
        Assert.All(picker.Items, i => Assert.True(i.IsEnabled));
    }

    [Fact]
    public void Already_in_the_list_entries_stay_disabled_when_the_limit_frees_up()
    {
        var info = Playlist(3);
        var picker = Make(info, 2, info.Entries[2].VideoId);

        picker.Items[0].IsChecked = false;

        Assert.False(picker.Items[2].IsEnabled);
        Assert.True(picker.Items[0].IsEnabled);
    }

    [Fact]
    public void Selected_is_in_playlist_order_and_CanConfirm_follows_the_count()
    {
        var picker = Make(Playlist(4), 4);
        foreach (var item in picker.Items) item.IsChecked = false;
        Assert.False(picker.CanConfirm);

        picker.Items[3].IsChecked = true;
        picker.Items[1].IsChecked = true;

        Assert.Equal(["Song 2", "Song 4"], picker.Selected.Select(e => e.Title));
        Assert.True(picker.CanConfirm);
    }

    [Fact]
    public void Truncated_playlists_say_so()
    {
        Assert.Equal("Showing the first 100 songs", Make(Playlist(3, truncated: true), 3).TruncatedText);
        Assert.Null(Make(Playlist(3), 3).TruncatedText);
    }
}
