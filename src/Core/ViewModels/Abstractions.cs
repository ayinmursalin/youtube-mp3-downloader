namespace Mp3Downloader.Core.ViewModels;

/// <summary>Marshals work onto the UI thread; tests use an immediate implementation.</summary>
public interface IUiDispatcher
{
    void Post(Action action);
}

public enum ConflictChoice { Replace, Skip, Cancel }

/// <summary>The dialogs the view models need; the App implements them with ContentDialogs.</summary>
public interface IDialogs
{
    Task<ConflictChoice> AskReplaceAsync(IReadOnlyList<string> fileNames);

    /// <summary>Returns the ticked songs, or null when the user cancels.</summary>
    Task<IReadOnlyList<Mp3Downloader.Core.YtDlp.PlaylistEntry>?> PickPlaylistSongsAsync(PlaylistPickerViewModel picker);

    Task<bool> ConfirmClearHistoryAsync();
}

public interface IShell
{
    void ShowInFolder(string filePath);
}

public enum NoticeKind { Info, Success, Warning, Error }

/// <summary>A message shown above the list, optionally with one action button.</summary>
public sealed record Notice(NoticeKind Kind, string Title, string Text, string? ActionText = null, Action? Action = null);
