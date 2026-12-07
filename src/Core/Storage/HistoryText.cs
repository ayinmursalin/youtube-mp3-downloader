using Mp3Downloader.Core.Audio;

namespace Mp3Downloader.Core.Storage;

public static class HistoryText
{
    /// <summary>"Downloaded 7 Dec, Low", "Downloaded before, file not found", or null when there is no entry.</summary>
    public static string? Describe(HistoryEntry? entry, Func<string, bool> fileExists, IFormatProvider culture)
    {
        if (entry is null) return null;
        if (!fileExists(entry.FilePath)) return "Downloaded before, file not found";
        var date = entry.DownloadedAt.ToLocalTime().ToString("d MMM", culture);
        return $"Downloaded {date}, {Quality.FromKbps(entry.Kbps).Label}";
    }
}
