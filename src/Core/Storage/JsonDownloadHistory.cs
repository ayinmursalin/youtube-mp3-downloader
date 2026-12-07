using System.Text.Json;

namespace Mp3Downloader.Core.Storage;

internal sealed record HistoryFile(int Version, List<HistoryEntry> Entries);

/// <summary>history.json: {"version":1,"entries":[...]}. A missing or damaged file reads as empty.</summary>
public sealed class JsonDownloadHistory : IDownloadHistory
{
    private readonly string _filePath;
    private readonly object _gate = new();
    private readonly Dictionary<string, HistoryEntry> _entries = new(StringComparer.Ordinal);

    public JsonDownloadHistory(string filePath)
    {
        _filePath = filePath;
        try
        {
            var file = JsonSerializer.Deserialize(File.ReadAllText(filePath), CoreJsonContext.Default.HistoryFile);
            foreach (var e in file?.Entries ?? [])
                if (!string.IsNullOrEmpty(e?.VideoId)) _entries[e.VideoId] = e;
        }
        catch
        {
            // first run or damaged file: start empty; the next Record rewrites a valid file
        }
    }

    public HistoryEntry? Find(string videoId)
    {
        lock (_gate) return _entries.GetValueOrDefault(videoId);
    }

    public void Record(HistoryEntry entry)
    {
        lock (_gate)
        {
            _entries[entry.VideoId] = entry;
            Save();
        }
    }

    public void Clear()
    {
        lock (_gate)
        {
            _entries.Clear();
            Save();
        }
    }

    private void Save() =>
        AtomicFile.WriteAllText(_filePath,
            JsonSerializer.Serialize(new HistoryFile(1, [.. _entries.Values]), CoreJsonContext.Default.HistoryFile));
}
