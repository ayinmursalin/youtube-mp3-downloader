using System.Text.Json;
using System.Text.RegularExpressions;

namespace Mp3Downloader.Core.YtDlp;

/// <summary>Pure mapping from yt-dlp JSON output to the app's info records.</summary>
internal static partial class YtDlpJson
{
    [GeneratedRegex(@"^[A-Za-z0-9_-]{11}\z")]
    private static partial Regex VideoIdPattern();

    public static VideoInfo ParseVideo(string json, string fallbackId)
    {
        using var doc = Parse(json);
        var info = doc.RootElement;
        return new VideoInfo(
            Str(info, "id") ?? fallbackId,
            Str(info, "title") ?? "audio",
            Num(info, "duration"),
            Str(info, "channel") ?? Str(info, "uploader"),
            PickThumbnail(info, allowAnyJpg: true) ?? Str(info, "thumbnail"));
    }

    public static PlaylistInfo ParsePlaylist(string json, string fallbackId, int maxEntries)
    {
        using var doc = Parse(json);
        var root = doc.RootElement;
        var entries = new List<PlaylistEntry>();
        if (root.TryGetProperty("entries", out var list) && list.ValueKind == JsonValueKind.Array)
        {
            foreach (var e in list.EnumerateArray())
            {
                if (e.ValueKind != JsonValueKind.Object) continue;
                var id = Str(e, "id");
                if (id is null || !VideoIdPattern().IsMatch(id)) continue;
                entries.Add(new PlaylistEntry(
                    id,
                    Str(e, "title") ?? "",
                    Num(e, "duration"),
                    PickThumbnail(e, allowAnyJpg: false) ?? $"https://i.ytimg.com/vi/{id}/mqdefault.jpg"));
            }
        }

        var truncated = entries.Count > maxEntries;
        if (truncated) entries.RemoveRange(maxEntries, entries.Count - maxEntries);
        return new PlaylistInfo(Str(root, "id") ?? fallbackId, Str(root, "title"), entries, truncated);
    }

    private static JsonDocument Parse(string json)
    {
        try { return JsonDocument.Parse(json); }
        catch (JsonException) { throw new YtDlpException("yt-dlp returned data the app could not read."); }
    }

    private static string? Str(JsonElement e, string key) =>
        e.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static double? Num(JsonElement e, string key) =>
        e.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : null;

    /// <summary>
    /// YouTube's default thumbnail is often WebP, which the image control may not decode.
    /// Prefer "mqdefault.jpg": 320x180, exactly 16:9 (no black bars) and always present.
    /// </summary>
    private static string? PickThumbnail(JsonElement info, bool allowAnyJpg)
    {
        if (!info.TryGetProperty("thumbnails", out var thumbs) || thumbs.ValueKind != JsonValueKind.Array)
            return null;
        var jpgs = thumbs.EnumerateArray()
            .Select(t => t.ValueKind == JsonValueKind.Object ? Str(t, "url") : null)
            .Where(u => u is not null && u.Split('?')[0].EndsWith(".jpg", StringComparison.OrdinalIgnoreCase))
            .ToList();
        return jpgs.FirstOrDefault(u => u!.Split('?')[0].EndsWith("/mqdefault.jpg", StringComparison.Ordinal))
            ?? (allowAnyJpg ? jpgs.LastOrDefault() : null);
    }
}
