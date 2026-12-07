using Mp3Downloader.Core.Storage;

namespace Mp3Downloader.Core.Tests.TestDoubles;

public sealed class InMemorySettingsStore(AppSettings? initial = null) : ISettingsStore
{
    public AppSettings Current { get; set; } = initial ?? AppSettings.Default;

    public AppSettings Load() => Current;

    public void Save(AppSettings settings) => Current = settings;
}
