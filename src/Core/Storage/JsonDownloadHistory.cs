using System.Text.Json;

namespace Mp3Downloader.Core.Storage;

internal sealed record HistoryFile(int Version, List<HistoryEntry> Entries);

/// <summary>
/// history.json: {"version":1,"entries":[...]}. A missing or damaged file reads as empty. A file that exists
/// but can't be read (locked, no access) is never overwritten: Record reads it again first and throws if it
/// still can't.
/// </summary>
public sealed class JsonDownloadHistory : IDownloadHistory
{
    private readonly string _filePath;
    private readonly object _gate = new();
    private readonly Dictionary<string, HistoryEntry> _entries = new(StringComparer.Ordinal);
    private bool _unread;

    public JsonDownloadHistory(string filePath)
    {
        _filePath = filePath;
        try
        {
            ReadFile();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _unread = true; // start empty for now; the next Record reads it again before writing
        }
    }

    public HistoryEntry? Find(string videoId)
    {
        lock (_gate) return _entries.GetValueOrDefault(videoId);
    }

    public void Record(HistoryEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        lock (_gate)
        {
            if (_unread) ReadFile(); // throws while it still can't be read: nothing is written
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
            _unread = false; // the user asked for an empty history; whatever was there is meant to go
        }
    }

    /// <summary>Loads the file into memory. Missing or damaged reads as empty; IO and access errors propagate.</summary>
    private void ReadFile()
    {
        string text;
        try
        {
            text = File.ReadAllText(_filePath);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            _unread = false; // first run
            return;
        }

        _unread = false;
        try
        {
            var file = JsonSerializer.Deserialize(text, CoreJsonContext.Default.HistoryFile);
            foreach (var e in file?.Entries ?? [])
                if (!string.IsNullOrEmpty(e?.VideoId)) _entries[e.VideoId] = e;
        }
        catch (JsonException)
        {
            // damaged file: start empty; the next Record rewrites a valid file
        }
    }

    private void Save() =>
        AtomicFile.WriteAllText(_filePath,
            JsonSerializer.Serialize(new HistoryFile(1, [.. _entries.Values]), CoreJsonContext.Default.HistoryFile));
}
