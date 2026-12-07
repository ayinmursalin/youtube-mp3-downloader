using System.Text.Json;
using System.Text.RegularExpressions;

namespace Mp3Downloader.Core.YtDlp;

/// <summary>Runs yt-dlp.exe (and ffmpeg) as background processes.</summary>
public sealed partial class YtDlpClient(string ytDlpExe, string? ffmpegDir, string workRoot) : IYtDlp
{
    [GeneratedRegex(@"^[A-Za-z0-9_-]{11}\z")]
    private static partial Regex VideoIdPattern();

    public async Task<VideoInfo> GetVideoAsync(string videoId, CancellationToken ct)
    {
        var result = await RunYtDlpAsync(YtDlpArgs.Video(videoId), null, ct);
        if (result.ExitCode != 0) throw new YtDlpException(ProcessRunner.CleanError(result.Stderr));

        using var doc = ParseJson(result.Stdout);
        var info = doc.RootElement;
        return new VideoInfo(
            Str(info, "id") ?? videoId,
            Str(info, "title") ?? "audio",
            Num(info, "duration"),
            Str(info, "channel") ?? Str(info, "uploader"),
            PickThumbnail(info) ?? Str(info, "thumbnail"));
    }

    public async Task<PlaylistInfo> GetPlaylistAsync(string playlistId, int maxEntries, CancellationToken ct)
    {
        var result = await RunYtDlpAsync(YtDlpArgs.Playlist(playlistId, maxEntries), null, ct);
        if (result.ExitCode != 0) throw new YtDlpException(ProcessRunner.CleanError(result.Stderr));

        using var doc = ParseJson(result.Stdout);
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
                    PickThumbnail(e) ?? $"https://i.ytimg.com/vi/{id}/mqdefault.jpg"));
            }
        }

        var truncated = entries.Count > maxEntries;
        if (truncated) entries.RemoveRange(maxEntries, entries.Count - maxEntries);
        return new PlaylistInfo(Str(root, "id") ?? playlistId, Str(root, "title"), entries, truncated);
    }

    public async Task<string> DownloadAsync(
        DownloadRequest request, IProgress<DownloadProgress> progress, CancellationToken ct)
    {
        var workDir = Path.Combine(workRoot, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(workDir);
        try
        {
            string? savedPath = null;
            var converting = false;

            void OnLine(string line)
            {
                if (ProgressParser.TryParseFile(line, out var path))
                {
                    savedPath = path;
                }
                else if (!converting && ProgressParser.TryParse(line, out var p))
                {
                    converting = p.Converting;
                    progress.Report(p);
                }
            }

            var result = await RunYtDlpAsync(YtDlpArgs.Download(request, workDir, ffmpegDir), OnLine, ct);
            if (result.ExitCode != 0) throw new YtDlpException(ProcessRunner.CleanError(result.Stderr));

            var mp3 = savedPath is not null && File.Exists(savedPath) ? savedPath : Path.Combine(workDir, "audio.mp3");
            if (!File.Exists(mp3)) throw new YtDlpException("yt-dlp finished but did not produce an MP3 file.");

            var tagged = await Mp3Tagger.TagAsync(ffmpegDir, mp3, request.Tags, ct);

            Directory.CreateDirectory(request.DestinationFolder);
            var target = Path.Combine(request.DestinationFolder, request.FileName + ".mp3");
            File.Move(tagged, target, overwrite: true);
            return target;
        }
        finally
        {
            TryDeleteDirectory(workDir);
        }
    }

    public async Task<UpdateResult> UpdateAsync(CancellationToken ct)
    {
        var result = await RunYtDlpAsync(YtDlpArgs.Update(), null, ct);
        if (result.ExitCode != 0) throw new YtDlpException(ProcessRunner.CleanError(result.Stderr));

        var output = ProcessRunner.StripAnsi(result.Stdout + "\n" + result.Stderr);
        var last = output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .LastOrDefault() ?? "Done.";
        return new UpdateResult(output.Contains("Updated yt-dlp to", StringComparison.Ordinal), last);
    }

    private Task<ProcessResult> RunYtDlpAsync(IReadOnlyList<string> args, Action<string>? onLine, CancellationToken ct)
    {
        if (!File.Exists(ytDlpExe))
            throw new YtDlpException($"yt-dlp.exe was not found next to the app:\n{ytDlpExe}");
        return ProcessRunner.RunAsync(ytDlpExe, ["--encoding", "utf-8", .. args], onLine, ct, utf8Python: true);
    }

    private static void TryDeleteDirectory(string dir)
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            try
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
                return;
            }
            catch (IOException) { Thread.Sleep(100); }
            catch (UnauthorizedAccessException) { Thread.Sleep(100); }
        }
    }

    private static JsonDocument ParseJson(string json)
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
    private static string? PickThumbnail(JsonElement info)
    {
        if (!info.TryGetProperty("thumbnails", out var thumbs) || thumbs.ValueKind != JsonValueKind.Array)
            return null;
        var jpgs = thumbs.EnumerateArray()
            .Select(t => t.ValueKind == JsonValueKind.Object ? Str(t, "url") : null)
            .Where(u => u is not null && u.Split('?')[0].EndsWith(".jpg", StringComparison.OrdinalIgnoreCase))
            .ToList();
        return jpgs.FirstOrDefault(u => u!.Split('?')[0].EndsWith("/mqdefault.jpg", StringComparison.Ordinal))
            ?? jpgs.LastOrDefault();
    }
}
