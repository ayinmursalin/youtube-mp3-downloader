using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Mp3Downloader.Core.Links;
using Mp3Downloader.Core.Storage;
using Mp3Downloader.Core.YtDlp;

namespace Mp3Downloader.Core.ViewModels;

/// <summary>The song list: rows, duplicate detection and the playlist picker.</summary>
public partial class BatchViewModel : ObservableObject, IDisposable
{
    public const int MaxSongs = 10;
    private const int PlaylistLimit = 100;

    private readonly IYtDlp _ytDlp;
    private readonly IDownloadHistory _history;
    private readonly ISettingsStore _settings;
    private readonly IDialogs _dialogs;
    private readonly IShell _shell;
    private readonly IUiDispatcher _ui;
    private readonly TimeProvider _time;
    private readonly Func<string, bool> _fileExists;
    private readonly CancellationTokenSource _cts = new();

    public BatchViewModel(
        IYtDlp ytDlp,
        IDownloadHistory history,
        ISettingsStore settings,
        IDialogs dialogs,
        IShell shell,
        IUiDispatcher ui,
        TimeProvider time,
        Func<string, bool> fileExists)
    {
        _ytDlp = ytDlp;
        _history = history;
        _settings = settings;
        _dialogs = dialogs;
        _shell = shell;
        _ui = ui;
        _time = time;
        _fileExists = fileExists;

        Kbps = settings.Load().Kbps;
        AddRowCore();
    }

    public ObservableCollection<SongItemViewModel> Items { get; } = [];

    [ObservableProperty] public partial int FreeSlots { get; private set; } = MaxSongs;
    [ObservableProperty] public partial bool CanAddRow { get; private set; } = true;
    [ObservableProperty] public partial int Kbps { get; set; }

    /// <summary>Set by the download queue; blocks list edits while it runs.</summary>
    [ObservableProperty] public partial bool IsBusy { get; set; }

    protected CancellationToken Token => _cts.Token;

    public void Dispose() => _cts.Cancel();

    partial void OnKbpsChanged(int value)
    {
        foreach (var item in Items) item.ApplyQuality(value);
    }

    partial void OnIsBusyChanged(bool value)
    {
        AddRowCommand.NotifyCanExecuteChanged();
        RemoveRowCommand.NotifyCanExecuteChanged();
        ClearFinishedCommand.NotifyCanExecuteChanged();
        ChoosePlaylistSongsCommand.NotifyCanExecuteChanged();
    }

    private bool CanAdd() => !IsBusy && CanAddRow;
    private bool CanEdit() => !IsBusy;
    private bool CanChoose(SongItemViewModel? row) => !IsBusy && row?.PlaylistId is not null;

    [RelayCommand(CanExecute = nameof(CanAdd))]
    private void AddRow()
    {
        if (CanAddRow) AddRowCore();
    }

    [RelayCommand(CanExecute = nameof(CanEdit))]
    private void RemoveRow(SongItemViewModel row)
    {
        if (!Items.Contains(row)) return;
        RemoveCore(row);
        EnsureOneRow();
        Recount();
    }

    [RelayCommand(CanExecute = nameof(CanEdit))]
    private void ClearFinished()
    {
        foreach (var row in Items.Where(i => i.State == SongState.Saved).ToList()) RemoveCore(row);
        EnsureOneRow();
        Recount();
    }

    [RelayCommand(CanExecute = nameof(CanChoose))]
    private async Task ChoosePlaylistSongsAsync(SongItemViewModel row)
    {
        if (row.PlaylistId is not { } playlistId) return;
        var ct = Token;
        try
        {
            var info = await _ytDlp.GetPlaylistAsync(playlistId, PlaylistLimit, ct);
            var selection = await PickAsync(info, MaxSongs - InUse().Count(), InUse().ToList());
            if (selection is { Count: > 0 })
                await AddSongsAfterAsync(row, selection, ct);
        }
        catch (OperationCanceledException) { }
        catch (YtDlpException ex)
        {
            row.StatusText = "Couldn't load this playlist: " + ex.Message;
        }
    }

    /// <summary>Called by the view after a paste, a typing pause or Enter.</summary>
    public async Task OnUrlCommittedAsync(SongItemViewModel item)
    {
        var ct = Token;
        var link = YouTubeLinks.Parse(item.Url);
        switch (link.Kind)
        {
            case LinkKind.Video or LinkKind.VideoInPlaylist:
                var existing = Items.FirstOrDefault(i =>
                    !ReferenceEquals(i, item) && i.State != SongState.Empty && i.VideoId == link.VideoId);
                if (existing is not null)
                {
                    item.Clear();
                    _ = HighlightAsync(existing, ct);
                    return;
                }
                await item.LoadAsync(ct);
                return;

            case LinkKind.Playlist:
                await LoadPlaylistIntoAsync(item, link.PlaylistId!, ct);
                return;

            default:
                await item.LoadAsync(ct);
                return;
        }
    }

    private async Task LoadPlaylistIntoAsync(SongItemViewModel item, string playlistId, CancellationToken ct)
    {
        item.MarkLoading("Loading playlist…");
        try
        {
            var info = await _ytDlp.GetPlaylistAsync(playlistId, PlaylistLimit, ct);
            var others = InUse().Where(i => !ReferenceEquals(i, item)).ToList();
            var selection = await PickAsync(info, MaxSongs - others.Count, others);
            if (selection is not { Count: > 0 })
            {
                item.Clear();
                return;
            }

            item.Url = YouTubeLinks.WatchUrl(selection[0].VideoId);
            await AddSongsAfterAsync(item, selection.Skip(1).ToList(), ct, loadAnchor: true);
        }
        catch (OperationCanceledException)
        {
            item.Clear();
        }
        catch (YtDlpException ex)
        {
            item.MarkLoadFailed("Couldn't load this playlist: " + ex.Message);
        }
    }

    private Task<IReadOnlyList<PlaylistEntry>?> PickAsync(
        PlaylistInfo info, int freeSlots, IReadOnlyList<SongItemViewModel> inList)
    {
        var ids = inList.Where(i => i.VideoId is not null).Select(i => i.VideoId!).ToList();
        return _dialogs.PickPlaylistSongsAsync(new PlaylistPickerViewModel(info, freeSlots, _history, ids, _fileExists));
    }

    /// <summary>Inserts one row per song after the anchor, then loads them one after another.</summary>
    private async Task AddSongsAfterAsync(
        SongItemViewModel anchor, IReadOnlyList<PlaylistEntry> songs, CancellationToken ct, bool loadAnchor = false)
    {
        MakeRoomFor(songs.Count, anchor);

        var rows = new List<SongItemViewModel>();
        if (loadAnchor) rows.Add(anchor);
        var at = Items.IndexOf(anchor) + 1;
        foreach (var song in songs)
        {
            var row = CreateRow();
            row.Url = YouTubeLinks.WatchUrl(song.VideoId);
            Items.Insert(at++, row);
            rows.Add(row);
        }
        Recount();

        foreach (var row in rows)
            await row.LoadAsync(ct);
    }

    /// <summary>Drops spare empty rows so the inserted songs fit within the maximum.</summary>
    private void MakeRoomFor(int count, SongItemViewModel keep)
    {
        while (Items.Count + count > MaxSongs)
        {
            var spare = Items.LastOrDefault(i => i.State == SongState.Empty && !ReferenceEquals(i, keep));
            if (spare is null) break;
            RemoveCore(spare);
        }
    }

    private async Task HighlightAsync(SongItemViewModel row, CancellationToken ct)
    {
        row.IsHighlighted = true;
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(2), _time, ct);
        }
        catch (OperationCanceledException) { }
        row.IsHighlighted = false;
    }

    private IEnumerable<SongItemViewModel> InUse() => Items.Where(i => i.State != SongState.Empty);

    private SongItemViewModel CreateRow()
    {
        var row = new SongItemViewModel(_ytDlp, _history, _ui, _fileExists);
        row.ApplyQuality(Kbps);
        row.PropertyChanged += OnRowChanged;
        return row;
    }

    private void AddRowCore()
    {
        Items.Add(CreateRow());
        Recount();
    }

    private void RemoveCore(SongItemViewModel row)
    {
        row.PropertyChanged -= OnRowChanged;
        Items.Remove(row);
    }

    private void EnsureOneRow()
    {
        if (Items.Count == 0) Items.Add(CreateRow());
    }

    private void OnRowChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SongItemViewModel.State)) Recount();
    }

    private void Recount()
    {
        FreeSlots = MaxSongs - InUse().Count();
        CanAddRow = Items.Count < MaxSongs;
        AddRowCommand.NotifyCanExecuteChanged();
    }
}
