using Mp3Downloader.Core.Storage;

namespace Mp3Downloader.Core.Tests.TestDoubles;

public sealed class InMemorySettingsStore(AppSettings? initial = null) : ISettingsStore
{
    public AppSettings Current { get; set; } = initial ?? AppSettings.Default;

    /// <summary>Successful saves so far.</summary>
    public int SaveCount { get; private set; }

    /// <summary>When set, Save throws it (a locked or read-only settings file).</summary>
    public Exception? SaveError { get; set; }

    /// <summary>
    /// When set, the file can't be read (e.g. locked for a moment): Load gives defaults, as the real store
    /// does, and Update throws it without writing. Save stays blind to it, like a write that still succeeds.
    /// </summary>
    public Exception? ReadError { get; set; }

    public AppSettings Load() => ReadError is null ? Current : AppSettings.Default;

    public void Save(AppSettings settings)
    {
        if (SaveError is not null) throw SaveError;
        Current = settings;
        SaveCount++;
    }

    public AppSettings Update(Func<AppSettings, AppSettings> change)
    {
        if (ReadError is not null) throw ReadError;
        var next = change(Current);
        Save(next);
        return next;
    }
}
