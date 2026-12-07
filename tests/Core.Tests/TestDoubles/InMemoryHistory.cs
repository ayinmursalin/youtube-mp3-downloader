using Mp3Downloader.Core.Storage;

namespace Mp3Downloader.Core.Tests.TestDoubles;

public sealed class InMemoryHistory : IDownloadHistory
{
    private readonly Dictionary<string, HistoryEntry> _entries = [];

    public HistoryEntry? Find(string videoId) => _entries.GetValueOrDefault(videoId);

    public void Record(HistoryEntry entry) => _entries[entry.VideoId] = entry;

    public void Clear() => _entries.Clear();
}
