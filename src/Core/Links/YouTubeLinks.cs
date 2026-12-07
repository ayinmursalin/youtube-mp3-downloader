using System.Text.RegularExpressions;

namespace Mp3Downloader.Core.Links;

public enum LinkKind { Invalid, Video, VideoInPlaylist, Playlist }

public sealed record LinkInfo(LinkKind Kind, string? VideoId, string? PlaylistId);

public static partial class YouTubeLinks
{
    private static readonly LinkInfo InvalidLink = new(LinkKind.Invalid, null, null);

    [GeneratedRegex(@"^[A-Za-z0-9_-]{11}$")]
    private static partial Regex VideoIdPattern();

    [GeneratedRegex(@"^[A-Za-z0-9_-]+$")]
    private static partial Regex PlaylistIdPattern();

    public static string WatchUrl(string videoId) => $"https://www.youtube.com/watch?v={videoId}";

    public static string PlaylistUrl(string playlistId) => $"https://www.youtube.com/playlist?list={playlistId}";

    public static LinkInfo Parse(string? text)
    {
        var trimmed = text?.Trim();
        if (string.IsNullOrEmpty(trimmed))
            return InvalidLink;

        if (!trimmed.Contains("://", StringComparison.Ordinal))
            trimmed = "https://" + trimmed;

        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
            return InvalidLink;

        var host = uri.Host.ToLowerInvariant();
        var path = uri.AbsolutePath;

        if (host == "youtu.be")
        {
            var id = path.Trim('/');
            return IsVideoId(id) ? new LinkInfo(LinkKind.Video, id, null) : InvalidLink;
        }

        if (host is not ("youtube.com" or "www.youtube.com" or "m.youtube.com" or "music.youtube.com"))
            return InvalidLink;

        var list = GetQueryValue(uri.Query, "list");
        var playlistId = list is not null && PlaylistIdPattern().IsMatch(list) ? list : null;

        if (path.Equals("/playlist", StringComparison.OrdinalIgnoreCase))
            return playlistId is null ? InvalidLink : new LinkInfo(LinkKind.Playlist, null, playlistId);

        if (path.StartsWith("/shorts/", StringComparison.OrdinalIgnoreCase))
        {
            var id = path["/shorts/".Length..].Trim('/');
            return IsVideoId(id) ? new LinkInfo(LinkKind.Video, id, null) : InvalidLink;
        }

        if (path.Equals("/watch", StringComparison.OrdinalIgnoreCase))
        {
            var v = GetQueryValue(uri.Query, "v");
            if (!IsVideoId(v))
                return InvalidLink;
            return playlistId is null
                ? new LinkInfo(LinkKind.Video, v, null)
                : new LinkInfo(LinkKind.VideoInPlaylist, v, playlistId);
        }

        return InvalidLink;
    }

    private static bool IsVideoId(string? id) => id is not null && VideoIdPattern().IsMatch(id);

    private static string? GetQueryValue(string query, string key)
    {
        foreach (var pair in query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var eq = pair.IndexOf('=');
            if (eq <= 0) continue;
            if (pair.AsSpan(0, eq).Equals(key, StringComparison.Ordinal))
                return Uri.UnescapeDataString(pair[(eq + 1)..]);
        }
        return null;
    }
}
