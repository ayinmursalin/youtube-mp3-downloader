using Mp3Downloader.Core.Storage;

namespace Mp3Downloader.Core.Tests.TestDoubles;

public sealed class InMemoryHistory : IDownloadHistory
{
    private readonly Dictionary<string, HistoryEntry> _entries = [];

    /// <summary>When set, Record throws it (a locked or unreadable history file).</summary>
    public Exception? RecordError { get; set; }

    public HistoryEntry? Find(string videoId) => _entries.GetValueOrDefault(videoId);

    public void Record(HistoryEntry entry)
    {
        if (RecordError is not null) throw RecordError;
        _entries[entry.VideoId] = entry;
    }

    public void Clear() => _entries.Clear();
}
