using Mp3Downloader.Core.ViewModels;
using Mp3Downloader.Core.YtDlp;

namespace Mp3Downloader.Core.Tests.TestDoubles;

public sealed class FakeDialogs : IDialogs
{
    /// <summary>The picker view model the last PickPlaylistSongsAsync call received.</summary>
    public PlaylistPickerViewModel? LastPicker { get; private set; }

    public int PickerCalls { get; private set; }

    /// <summary>Chooses the songs from the picker; null (the default) means the user cancelled.</summary>
    public Func<PlaylistPickerViewModel, IReadOnlyList<PlaylistEntry>?> Pick { get; set; } = _ => null;

    public ConflictChoice ReplaceChoice { get; set; } = ConflictChoice.Replace;
    public bool ClearHistoryAnswer { get; set; } = true;

    public Task<ConflictChoice> AskReplaceAsync(IReadOnlyList<string> fileNames) => Task.FromResult(ReplaceChoice);

    public Task<IReadOnlyList<PlaylistEntry>?> PickPlaylistSongsAsync(PlaylistPickerViewModel picker)
    {
        LastPicker = picker;
        PickerCalls++;
        return Task.FromResult(Pick(picker));
    }

    public Task<bool> ConfirmClearHistoryAsync() => Task.FromResult(ClearHistoryAnswer);
}
