using Mp3Downloader.Core.Storage;

namespace Mp3Downloader.Core.Tests.TestDoubles;

public sealed class InMemorySettingsStore(AppSettings? initial = null) : ISettingsStore
{
    public AppSettings Current { get; set; } = initial ?? AppSettings.Default;

    /// <summary>Successful saves so far.</summary>
    public int SaveCount { get; private set; }

    /// <summary>When set, Save throws it (a locked or read-only settings file).</summary>
    public Exception? SaveError { get; set; }

    public AppSettings Load() => Current;

    public void Save(AppSettings settings)
    {
        if (SaveError is not null) throw SaveError;
        Current = settings;
        SaveCount++;
    }
}
