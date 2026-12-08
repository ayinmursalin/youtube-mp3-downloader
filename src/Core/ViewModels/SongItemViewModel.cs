using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Mp3Downloader.Core.Audio;
using Mp3Downloader.Core.Links;
using Mp3Downloader.Core.Naming;
using Mp3Downloader.Core.Storage;
using Mp3Downloader.Core.YtDlp;

namespace Mp3Downloader.Core.ViewModels;

public enum SongState
{
    Empty, Loading, Ready, LoadFailed, Waiting, Downloading, Converting, Saved, Failed, Cancelled,
}

/// <summary>One row in the song list.</summary>
public partial class SongItemViewModel : ObservableObject
{
    private readonly IYtDlp _ytDlp;
    private readonly IDownloadHistory _history;
    private readonly Func<string, bool> _fileExists;
    private int _kbps = Quality.Default.Kbps;

    public SongItemViewModel(IYtDlp ytDlp, IDownloadHistory history, IUiDispatcher ui, Func<string, bool> fileExists)
    {
        _ytDlp = ytDlp;
        _history = history;
        Ui = ui;
        _fileExists = fileExists;
    }

    /// <summary>Kept for later tasks that marshal progress to the UI thread.</summary>
    protected IUiDispatcher Ui { get; }

    [ObservableProperty] public partial string Url { get; set; } = "";
    [ObservableProperty] public partial SongState State { get; set; } = SongState.Empty;
    [ObservableProperty] public partial string? VideoId { get; set; }
    [ObservableProperty] public partial string? PlaylistId { get; set; }
    /// <summary>The raw YouTube title (kept for history).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DisplayTitle))]
    public partial string Title { get; set; } = "";
    [ObservableProperty] public partial string? Channel { get; set; }
    [ObservableProperty] public partial double? Duration { get; set; }
    [ObservableProperty] public partial string? ThumbnailUrl { get; set; }
    [ObservableProperty] public partial string FileName { get; set; } = "";
    [ObservableProperty] public partial string SizeText { get; set; } = "";
    [ObservableProperty] public partial double Percent { get; set; }
    [ObservableProperty] public partial string StatusText { get; set; } = "";
    [ObservableProperty] public partial string? HistoryText { get; set; }
    [ObservableProperty] public partial string? SavedPath { get; set; }
    [ObservableProperty] public partial bool HasNameConflict { get; set; }
    [ObservableProperty] public partial bool IsHighlighted { get; set; }

    /// <summary>The cleaned title shown in the row; the raw one when cleaning leaves nothing.</summary>
    public string DisplayTitle => TitleCleaner.Clean(Title) is { Length: > 0 } clean ? clean : Title;

    public async Task LoadAsync(CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(Url))
        {
            ClearLoaded();
            State = SongState.Empty;
            StatusText = "";
            return;
        }

        var link = YouTubeLinks.Parse(Url);
        switch (link.Kind)
        {
            case LinkKind.Invalid:
                ClearLoaded();
                State = SongState.LoadFailed;
                StatusText = "Not a YouTube link";
                return;
            case LinkKind.Playlist:
                return;
        }

        VideoId = link.VideoId;
        PlaylistId = link.Kind == LinkKind.VideoInPlaylist ? link.PlaylistId : null;
        State = SongState.Loading;
        StatusText = "Loading…";

        try
        {
            var info = await _ytDlp.GetVideoAsync(link.VideoId!, ct);
            Title = info.Title;
            Channel = info.Channel;
            Duration = info.Duration;
            ThumbnailUrl = info.ThumbnailUrl;
            FileName = FileNames.Sanitize(TitleCleaner.Clean(info.Title));
            UpdateSizeText();
            State = SongState.Ready;
            StatusText = "Ready";
            RefreshHistory();
        }
        catch (OperationCanceledException)
        {
            ClearLoaded();
            State = SongState.Empty;
            StatusText = "";
        }
        catch (Exception ex)
        {
            State = SongState.LoadFailed;
            StatusText = "Couldn't load this link: " + ex.Message;
        }
    }

    /// <summary>Back to an empty row.</summary>
    public void Clear()
    {
        Url = "";
        ClearLoaded();
        State = SongState.Empty;
        StatusText = "";
    }

    public void MarkLoading(string text)
    {
        State = SongState.Loading;
        StatusText = text;
    }

    public void MarkLoadFailed(string text)
    {
        State = SongState.LoadFailed;
        StatusText = text;
    }

    public void ApplyQuality(int kbps)
    {
        _kbps = kbps;
        UpdateSizeText();
    }

    public void RefreshHistory() =>
        HistoryText = VideoId is null
            ? null
            : Storage.HistoryText.Describe(_history.Find(VideoId), _fileExists, CultureInfo.CurrentCulture);

    private void UpdateSizeText() =>
        SizeText = Duration is { } seconds ? "About " + SizeEstimate.Format(seconds, _kbps, CultureInfo.CurrentCulture) : "";

    private void ClearLoaded()
    {
        VideoId = null;
        PlaylistId = null;
        Title = "";
        Channel = null;
        Duration = null;
        ThumbnailUrl = null;
        FileName = "";
        SizeText = "";
        HistoryText = null;
    }
}
