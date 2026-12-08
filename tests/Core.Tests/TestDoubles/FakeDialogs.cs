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

    public int ReplaceCalls { get; private set; }
    public IReadOnlyList<string> LastReplaceNames { get; private set; } = [];

    public Task<ConflictChoice> AskReplaceAsync(IReadOnlyList<string> fileNames)
    {
        ReplaceCalls++;
        LastReplaceNames = fileNames;
        return Task.FromResult(ReplaceChoice);
    }

    /// <summary>Awaited before Pick runs, so a test can hold the picker open (as if queued behind another dialog).</summary>
    public Func<PlaylistPickerViewModel, Task>? HoldPicker { get; set; }

    public async Task<IReadOnlyList<PlaylistEntry>?> PickPlaylistSongsAsync(PlaylistPickerViewModel picker)
    {
        LastPicker = picker;
        PickerCalls++;
        if (HoldPicker is not null) await HoldPicker(picker);
        return Pick(picker);
    }

    public Task<bool> ConfirmClearHistoryAsync() => Task.FromResult(ClearHistoryAnswer);
}
