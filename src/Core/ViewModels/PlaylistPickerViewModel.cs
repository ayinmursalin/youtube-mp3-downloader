using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Mp3Downloader.Core.Storage;
using Mp3Downloader.Core.YtDlp;

namespace Mp3Downloader.Core.ViewModels;

/// <summary>One song in the playlist picker.</summary>
public partial class PickerItem(PlaylistEntry entry, string? note) : ObservableObject
{
    public PlaylistEntry Entry { get; } = entry;

    /// <summary>"Downloaded 7 Dec, Low", "Already in the list", or null.</summary>
    public string? HistoryText { get; } = note;

    [ObservableProperty] public partial bool IsChecked { get; set; }
    [ObservableProperty] public partial bool IsEnabled { get; set; } = true;
}

/// <summary>Lets the user choose which songs of a playlist to add, up to the free slots.</summary>
public partial class PlaylistPickerViewModel : ObservableObject
{
    private const string InListText = "Already in the list";

    private readonly int _freeSlots;
    private readonly HashSet<string> _inList;

    public PlaylistPickerViewModel(
        PlaylistInfo info,
        int freeSlots,
        IDownloadHistory history,
        IReadOnlyCollection<string> videoIdsInList,
        Func<string, bool> fileExists)
    {
        _freeSlots = freeSlots;
        _inList = [.. videoIdsInList];
        Title = info.Title;
        TruncatedText = info.Truncated ? "Showing the first 100 songs" : null;

        var preTicked = 0;
        var items = new List<PickerItem>();
        foreach (var entry in info.Entries)
        {
            var inList = _inList.Contains(entry.VideoId);
            var past = history.Find(entry.VideoId);
            var note = inList
                ? InListText
                : HistoryText.Describe(past, fileExists, CultureInfo.CurrentCulture);
            var item = new PickerItem(entry, note);
            if (!inList && past is null && preTicked < freeSlots)
            {
                item.IsChecked = true;
                preTicked++;
            }
            item.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(PickerItem.IsChecked)) Refresh();
            };
            items.Add(item);
        }

        Items = items;
        Refresh();
    }

    public string? Title { get; }

    public IReadOnlyList<PickerItem> Items { get; }

    public string? TruncatedText { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(LimitText))]
    [NotifyPropertyChangedFor(nameof(CanConfirm))]
    public partial int SelectedCount { get; private set; }

    public string LimitText => $"{SelectedCount} of {_freeSlots} selected";

    public bool CanConfirm => SelectedCount > 0;

    /// <summary>Ticked entries in playlist order.</summary>
    public IReadOnlyList<PlaylistEntry> Selected => [.. Items.Where(i => i.IsChecked).Select(i => i.Entry)];

    private void Refresh()
    {
        SelectedCount = Items.Count(i => i.IsChecked);
        foreach (var item in Items)
            item.IsEnabled = !_inList.Contains(item.Entry.VideoId) && (item.IsChecked || SelectedCount < _freeSlots);
    }
}
