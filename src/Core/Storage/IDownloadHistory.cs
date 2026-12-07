namespace Mp3Downloader.Core.Storage;

public sealed record HistoryEntry(string VideoId, string Title, string FilePath, int Kbps, DateTimeOffset DownloadedAt);

public interface IDownloadHistory
{
    /// <summary>Case-sensitive match on the YouTube video ID.</summary>
    HistoryEntry? Find(string videoId);

    /// <summary>Replaces any earlier entry with the same video ID. IO errors propagate to the caller.</summary>
    void Record(HistoryEntry entry);

    /// <summary>Writes an empty history file.</summary>
    void Clear();
}
