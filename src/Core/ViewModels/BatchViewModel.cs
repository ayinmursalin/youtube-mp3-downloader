using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Mp3Downloader.Core.Links;
using Mp3Downloader.Core.Naming;
using Mp3Downloader.Core.Storage;
using Mp3Downloader.Core.YtDlp;

namespace Mp3Downloader.Core.ViewModels;

/// <summary>The song list: rows, duplicate detection and the playlist picker.</summary>
public sealed partial class BatchViewModel : ObservableObject, IDisposable
{
    public const int MaxSongs = 10;
    private const int PlaylistLimit = 100;
    private const string EmptyHint = "Paste a link to start. Add up to 10 songs or pick from a playlist.";
    private const string BusyPlaylistText =
        "Playlist not opened: songs are downloading. Press Enter to try again when they finish.";
    private const string WaitingToLoadText = "Waiting to load…";
    private const string LoadingSongsText = "Loading songs…";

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

        var saved = settings.Load();
        Kbps = saved.Kbps;
        OpenFolder = saved.OpenFolder;
        Folder = saved.Folder is { Length: > 0 } dir && Directory.Exists(dir)
            ? dir
            : Environment.GetFolderPath(Environment.SpecialFolder.MyMusic);
        Theme = saved.Theme;
        AddRowCore();
        _started = true; // from here on, choices are remembered as they change
    }

    private readonly bool _started;

    public ObservableCollection<SongItemViewModel> Items { get; } = [];

    [ObservableProperty] public partial int FreeSlots { get; private set; } = MaxSongs;
    [ObservableProperty] public partial bool CanAddRow { get; private set; } = true;
    [ObservableProperty] public partial int Kbps { get; set; }

    /// <summary>Set by the download queue; blocks list edits while it runs.</summary>
    [ObservableProperty] public partial bool IsBusy { get; set; }

    [ObservableProperty] public partial string Folder { get; set; } = "";
    [ObservableProperty] public partial bool OpenFolder { get; set; }

    /// <summary>"system", "light" or "dark"; the view applies it.</summary>
    [ObservableProperty] public partial string Theme { get; set; } = "system";

    /// <summary>True while a saved row is in the list ("Clear finished" applies).</summary>
    [ObservableProperty] public partial bool HasFinished { get; private set; }

    /// <summary>What to do first, while no song is in the list; null otherwise.</summary>
    [ObservableProperty] public partial string? HintText { get; private set; }

    /// <summary>Set while yt-dlp updates itself; blocks starting a batch.</summary>
    [ObservableProperty] public partial bool IsUpdating { get; set; }

    [ObservableProperty] public partial string BatchStatusText { get; set; } = "";
    [ObservableProperty] public partial Notice? CurrentNotice { get; set; }

    private CancellationTokenSource? _batchCts;

    private CancellationToken Token => _cts.Token;

    /// <summary>
    /// Stops info loads and updates. The token source is cancelled, not disposed: continuations still
    /// pending after this read <see cref="Token"/>.
    /// </summary>
    public void Dispose() => _cts.Cancel();

    partial void OnKbpsChanged(int value)
    {
        foreach (var item in Items) item.ApplyQuality(value);
        Remember(s => s with { Kbps = value });
    }

    partial void OnOpenFolderChanged(bool value) => Remember(s => s with { OpenFolder = value });

    partial void OnThemeChanged(string value) => Remember(s => s with { Theme = value });

    /// <summary>A folder picked with Browse is remembered at once (typing waits for a commit or Download all).</summary>
    public void ChooseFolder(string path)
    {
        Folder = path;
        Remember(s => s with { Folder = path });
    }

    /// <summary>
    /// The view calls this when the folder box loses focus or gets Enter: a typed path that is an existing
    /// folder is remembered then (once, not on every keystroke). Other paths wait for Download all.
    /// </summary>
    public void CommitFolder()
    {
        var path = Folder;
        if (path.Length > 0 && Directory.Exists(path)) Remember(s => s with { Folder = path });
    }

    /// <summary>Saves a choice right away; a settings file that can't be written keeps it for this session only.</summary>
    private void Remember(Func<AppSettings, AppSettings> change)
    {
        if (!_started) return;
        try
        {
            _settings.Update(change); // reads once; an unreadable file throws and nothing is written
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Folder and quality are saved again with the next download.
        }
    }

    /// <summary>Startup check of the tools next to the app; the view passes in what it found.</summary>
    public void ReportMissingTools(bool ytDlpMissing, bool ffmpegMissing)
    {
        if (ytDlpMissing)
            CurrentNotice = new Notice(NoticeKind.Error, "yt-dlp.exe is missing",
                "Put yt-dlp.exe in the same folder as this app, then restart it.");
        else if (ffmpegMissing)
            CurrentNotice = new Notice(NoticeKind.Warning, "ffmpeg isn't installed",
                "It's needed to make MP3s. Install it with: winget install Gyan.FFmpeg. Or put ffmpeg.exe next to this app. Then restart.");
    }

    /// <summary>Paste found no text on the clipboard.</summary>
    public void ReportNothingToPaste() =>
        CurrentNotice = new Notice(NoticeKind.Info, "Nothing to paste", "Copy a YouTube link first, then select Paste.");

    partial void OnIsBusyChanged(bool value)
    {
        AddRowCommand.NotifyCanExecuteChanged();
        RemoveRowCommand.NotifyCanExecuteChanged();
        ClearFinishedCommand.NotifyCanExecuteChanged();
        ChoosePlaylistSongsCommand.NotifyCanExecuteChanged();
        DownloadAllCommand.NotifyCanExecuteChanged();
        CancelCommand.NotifyCanExecuteChanged();
        UpdateDownloaderCommand.NotifyCanExecuteChanged();
        ClearHistoryCommand.NotifyCanExecuteChanged();
    }

    partial void OnIsUpdatingChanged(bool value)
    {
        DownloadAllCommand.NotifyCanExecuteChanged();
        UpdateDownloaderCommand.NotifyCanExecuteChanged();
    }

    private static readonly TimeSpan UpdateInterval = TimeSpan.FromDays(7);

    /// <summary>Called once at startup: quietly updates yt-dlp when the last check is a week old.</summary>
    public async Task StartupAsync()
    {
        var last = _settings.Load().LastUpdateCheck;
        var due = last is null || _time.GetUtcNow() - last.Value >= UpdateInterval;
        if (!due || IsBusy || IsUpdating) return;

        var result = await RunUpdateAsync();
        if (result is { Updated: true } updated)
            CurrentNotice = new Notice(NoticeKind.Success, "Downloader updated", updated.Message);
    }

    private bool CanUpdate() => !IsBusy && !IsUpdating;

    [RelayCommand(CanExecute = nameof(CanUpdate))]
    private async Task UpdateDownloaderAsync()
    {
        try
        {
            var result = await RunUpdateAsync(rethrow: true);
            if (result is null) return;
            CurrentNotice = result.Updated
                ? new Notice(NoticeKind.Success, "Downloader updated", result.Message)
                : new Notice(NoticeKind.Info, "Downloader is up to date", result.Message);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            CurrentNotice = new Notice(NoticeKind.Error, "Couldn't update the downloader", ex.Message);
        }
    }

    /// <summary>Runs yt-dlp's self-update with downloads blocked; null when it failed quietly or was cancelled.</summary>
    private async Task<UpdateResult?> RunUpdateAsync(bool rethrow = false)
    {
        IsUpdating = true;
        BatchStatusText = "Updating downloader…";
        try
        {
            var result = await _ytDlp.UpdateAsync(Token);
            var checkedAt = _time.GetUtcNow();
            Remember(s => s with { LastUpdateCheck = checkedAt }); // a settings file we can't touch just checks again next start
            return result;
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        catch (Exception) when (!rethrow)
        {
            return null;
        }
        finally
        {
            IsUpdating = false;
            BatchStatusText = "";
        }
    }

    private bool CanClearHistory() => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanClearHistory))]
    private async Task ClearHistoryAsync()
    {
        if (!await _dialogs.ConfirmClearHistoryAsync()) return;
        _history.Clear();
        foreach (var row in Items) row.RefreshHistory();
        CurrentNotice = new Notice(NoticeKind.Info, "Download history cleared",
            "Songs are no longer marked as downloaded.");
    }

    private static bool IsRunnable(SongItemViewModel row) =>
        row.State is SongState.Ready or SongState.Failed or SongState.Cancelled;

    /// <summary>Not while songs are still loading: they would be left out of the batch.</summary>
    private bool CanDownload() => !IsBusy && !IsUpdating && !IsLoadingSongs && Items.Any(IsRunnable);

    private bool IsLoadingSongs => Items.Any(i => i.State == SongState.Loading);
    private bool CanCancel() => IsBusy;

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
            if (IsBusy) return; // a batch started meanwhile: the list stays locked
            var selection = await PickAsync(info, MaxSongs - InUse().Count(), InUse().ToList());
            if (selection is null || IsBusy) return;
            var fitting = StillFitting(selection, exclude: null);
            if (fitting.Count > 0) await AddSongsAfterAsync(row, fitting, ct);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            row.StatusText = "Couldn't load this playlist: " + ex.Message;
        }
    }

    [RelayCommand(CanExecute = nameof(CanCancel))]
    private void Cancel() => _batchCts?.Cancel();

    [RelayCommand(CanExecute = nameof(CanDownload))]
    private async Task DownloadAllAsync()
    {
        var rows = Items.Where(IsRunnable).ToList();
        if (rows.Count == 0) return;

        // 1. Two rows must not end up with the same file name.
        var names = rows.ToDictionary(r => r, r => FileNames.Sanitize(r.FileName));
        var clashing = rows
            .GroupBy(r => names[r], StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1)
            .ToList();
        foreach (var row in Items) row.HasNameConflict = false;
        if (clashing.Count > 0)
        {
            foreach (var row in clashing.SelectMany(g => g)) row.HasNameConflict = true;
            CurrentNotice = new Notice(NoticeKind.Warning, "Same file name",
                $"Two songs would be saved as {clashing[0].Key}.mp3. Rename one.");
            return;
        }

        // 2. The folder has to exist or be creatable.
        string folder;
        try
        {
            folder = Path.GetFullPath(Folder);
            Directory.CreateDirectory(folder);
        }
        catch (Exception ex)
        {
            CurrentNotice = new Notice(NoticeKind.Error, $"Can't save to {Folder}", ex.Message);
            return;
        }

        // 3. Never overwrite silently.
        var existing = rows.Where(r => _fileExists(Path.Combine(folder, names[r] + ".mp3"))).ToList();
        if (existing.Count > 0)
        {
            var choice = await _dialogs.AskReplaceAsync([.. existing.Select(r => names[r] + ".mp3")]);
            if (choice == ConflictChoice.Cancel) return;
            if (choice == ConflictChoice.Skip) rows.RemoveAll(existing.Contains);
            if (rows.Count == 0) return;
        }

        // 4. Remember the choices (a settings file we can't read or write must not stop the downloads).
        var kbps = Kbps; // one quality for the whole batch
        Folder = folder;
        Remember(s => s with { Folder = folder, Kbps = kbps });

        await RunBatchAsync(rows, names, folder, kbps);
    }

    private async Task RunBatchAsync(
        List<SongItemViewModel> rows, Dictionary<SongItemViewModel, string> names, string folder, int kbps)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(Token);
        int saved = 0, failed = 0;
        var cancelled = false;
        string? lastSavedPath = null;
        try
        {
            _batchCts = cts;
            IsBusy = true;
            CurrentNotice = null;
            foreach (var row in rows)
            {
                row.State = SongState.Waiting;
                row.StatusText = "Waiting";
            }

            for (var i = 0; i < rows.Count; i++)
            {
                var row = rows[i];
                var number = i + 1;
                row.State = SongState.Downloading;
                row.Percent = 0;
                row.StatusText = "Downloading 0%";
                BatchStatusText = $"Song {number} of {rows.Count}, downloading…";
                var name = names[row];
                row.FileName = name;
                var request = new DownloadRequest(
                    row.VideoId!, folder, name, kbps, TitleCleaner.Split(name, row.Channel));
                try
                {
                    var path = await _ytDlp.DownloadAsync(
                        request, new UiProgress(this, row, number, rows.Count), cts.Token);
                    row.State = SongState.Saved;
                    row.SavedPath = path;
                    row.Percent = 100;
                    row.StatusText = "Saved";
                    lastSavedPath = path;
                    saved++;
                    RecordHistory(row, path, kbps);
                }
                catch (OperationCanceledException)
                {
                    row.State = SongState.Cancelled;
                    row.StatusText = "Cancelled";
                    foreach (var rest in rows.Skip(i + 1))
                    {
                        rest.State = SongState.Ready;
                        rest.StatusText = "Ready";
                    }
                    cancelled = true;
                    break;
                }
                catch (Exception ex)
                {
                    row.State = SongState.Failed;
                    row.StatusText = "Failed: " + ex.Message;
                    failed++;
                }
            }
        }
        finally
        {
            _batchCts = null;
            IsBusy = false;
        }

        CurrentNotice = Summarize(saved, failed, cancelled, lastSavedPath);
        BatchStatusText = CurrentNotice.Text;
        if (OpenFolder && lastSavedPath is not null) _shell.ShowInFolder(lastSavedPath);
    }

    /// <summary>The MP3 is saved whatever happens here: a history file we can't write only loses the reminder.</summary>
    private void RecordHistory(SongItemViewModel row, string path, int kbps)
    {
        try
        {
            _history.Record(new HistoryEntry(row.VideoId!, row.Title, path, kbps, _time.GetUtcNow()));
            row.RefreshHistory();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The row stays Saved and counts as saved.
        }
    }

    private Notice Summarize(int saved, int failed, bool cancelled, string? lastSavedPath)
    {
        if (cancelled)
            return new Notice(NoticeKind.Info, "Cancelled", $"{saved} saved before cancelling.");
        if (failed > 0)
            return new Notice(NoticeKind.Warning, "Finished with errors",
                $"{saved} saved, {failed} failed. Select Download all to retry.");
        return new Notice(NoticeKind.Success, "Saved", $"{saved} saved.", "Show in folder",
            () => _shell.ShowInFolder(lastSavedPath!));
    }

    /// <summary>Reports progress through the UI dispatcher; ignores reports that arrive after the row finished.</summary>
    private sealed class UiProgress(BatchViewModel owner, SongItemViewModel row, int number, int total)
        : IProgress<DownloadProgress>
    {
        public void Report(DownloadProgress value) => owner._ui.Post(() =>
        {
            if (row.State is not (SongState.Downloading or SongState.Converting)) return;
            if (value.Converting)
            {
                row.State = SongState.Converting;
                row.StatusText = "Converting…";
                owner.BatchStatusText = $"Song {number} of {total}, converting…";
            }
            else
            {
                row.Percent = value.Percent;
                row.StatusText = $"Downloading {value.Percent:0}%";
            }
        });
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
            if (IsBusy)
            {
                item.MarkLoadFailed(BusyPlaylistText); // a batch started meanwhile: the list stays locked
                return;
            }
            var others = InUse().Where(i => !ReferenceEquals(i, item)).ToList();
            var selection = await PickAsync(info, MaxSongs - others.Count, others);
            if (selection is { Count: > 0 } && IsBusy)
            {
                item.MarkLoadFailed(BusyPlaylistText);
                return;
            }
            var fitting = selection is null ? [] : StillFitting(selection, exclude: item);
            if (fitting.Count == 0)
            {
                item.Clear();
                return;
            }

            item.Url = YouTubeLinks.WatchUrl(fitting[0].VideoId);
            item.VideoId = fitting[0].VideoId;
            await AddSongsAfterAsync(item, fitting.Skip(1).ToList(), ct, loadAnchor: true);
        }
        catch (OperationCanceledException)
        {
            item.Clear();
        }
        catch (Exception ex)
        {
            // yt-dlp errors, and anything the picker dialog throws: the row says so, nothing is left hanging
            item.MarkLoadFailed("Couldn't load this playlist: " + ex.Message);
        }
    }

    private Task<IReadOnlyList<PlaylistEntry>?> PickAsync(
        PlaylistInfo info, int freeSlots, IReadOnlyList<SongItemViewModel> inList)
    {
        var ids = inList.Where(i => i.VideoId is not null).Select(i => i.VideoId!).ToList();
        return _dialogs.PickPlaylistSongsAsync(new PlaylistPickerViewModel(info, freeSlots, _history, ids, _fileExists));
    }

    /// <summary>
    /// A picker may have waited behind another dialog while the list changed: drops songs that are in the
    /// list by now (and repeats), and trims to the slots free now. <paramref name="exclude"/> is the row
    /// that takes the first song, if any.
    /// </summary>
    private List<PlaylistEntry> StillFitting(IReadOnlyList<PlaylistEntry> selection, SongItemViewModel? exclude)
    {
        var others = InUse().Where(i => !ReferenceEquals(i, exclude)).ToList();
        var seen = others.Select(i => i.VideoId).OfType<string>().ToHashSet(StringComparer.Ordinal);
        return [.. selection.Where(e => seen.Add(e.VideoId)).Take(Math.Max(0, MaxSongs - others.Count))];
    }

    /// <summary>
    /// Inserts one row per song after the anchor (never past <see cref="MaxSongs"/> rows), then loads them one
    /// after another. Until its turn a row shows "Waiting to load…" and already counts as in the list.
    /// </summary>
    private async Task AddSongsAfterAsync(
        SongItemViewModel anchor, List<PlaylistEntry> songs, CancellationToken ct, bool loadAnchor = false)
    {
        MakeRoomFor(songs.Count, anchor);

        var rows = new List<SongItemViewModel>();
        if (loadAnchor) rows.Add(anchor);
        var at = Items.IndexOf(anchor) + 1;
        foreach (var song in songs.Take(Math.Max(0, MaxSongs - Items.Count)))
        {
            var row = CreateRow();
            row.Url = YouTubeLinks.WatchUrl(song.VideoId);
            row.VideoId = song.VideoId;
            row.MarkLoading(WaitingToLoadText);
            Items.Insert(at++, row);
            rows.Add(row);
        }
        Recount();

        foreach (var row in rows)
        {
            if (!Items.Contains(row)) continue; // removed while it waited
            await row.LoadAsync(ct);
        }
    }

    /// <summary>Drops spare empty rows so the inserted songs fit within the maximum; rows waiting to load are not spare.</summary>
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
        HasFinished = Items.Any(i => i.State == SongState.Saved);
        HintText = FreeSlots == MaxSongs ? EmptyHint : null;
        CanAddRow = Items.Count < MaxSongs;
        ShowLoadingStatus();
        AddRowCommand.NotifyCanExecuteChanged();
        DownloadAllCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Says why Download all waits while songs load; the batch and the updater own the line otherwise.</summary>
    private void ShowLoadingStatus()
    {
        if (IsBusy || IsUpdating) return;
        if (IsLoadingSongs) BatchStatusText = LoadingSongsText;
        else if (BatchStatusText == LoadingSongsText) BatchStatusText = "";
    }
}
