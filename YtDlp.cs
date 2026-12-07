using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Mp3Downloader;

public record VideoInfo(string Title, double? Duration, string? Channel, string? ThumbnailUrl);

public record DownloadProgress(double Percent, double? SpeedBytesPerSec, bool Converting);

public class YtDlpException(string message) : Exception(message);

/// <summary>Runs the bundled yt-dlp.exe (and ffmpeg) as a background process.</summary>
public static partial class YtDlp
{
    public static string ExePath => Path.Combine(AppContext.BaseDirectory, "yt-dlp.exe");

    /// <summary>Prefer an ffmpeg.exe next to the app (portable copy), else the one on PATH.</summary>
    public static string? FindFfmpegDir()
    {
        if (File.Exists(Path.Combine(AppContext.BaseDirectory, "ffmpeg.exe")))
            return AppContext.BaseDirectory;

        var path = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (var entry in path.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                var dir = entry.Trim().Trim('"');
                if (File.Exists(Path.Combine(dir, "ffmpeg.exe")))
                    return dir;
            }
            catch
            {
                // malformed PATH entry
            }
        }
        return null;
    }

    public static async Task<VideoInfo> FetchInfoAsync(string url, CancellationToken ct)
    {
        var (code, stdout, stderr) = await RunAsync(
            ["--dump-single-json", "--no-playlist", "--skip-download", "--no-warnings", "--", url],
            onLine: null, ct);
        if (code != 0)
            throw new YtDlpException(CleanError(stderr));

        using var doc = JsonDocument.Parse(stdout);
        var info = doc.RootElement;
        if (info.TryGetProperty("_type", out var type) && type.GetString() == "playlist"
            && info.TryGetProperty("entries", out var entries))
        {
            foreach (var entry in entries.EnumerateArray())
            {
                if (entry.ValueKind == JsonValueKind.Object) { info = entry; break; }
            }
        }

        string? Str(string key) =>
            info.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

        double? duration = info.TryGetProperty("duration", out var d) && d.ValueKind == JsonValueKind.Number
            ? d.GetDouble() : null;
        return new VideoInfo(
            Str("title") ?? "audio",
            duration,
            Str("channel") ?? Str("uploader"),
            PickThumbnail(info) ?? Str("thumbnail"));
    }

    /// <summary>
    /// YouTube's default thumbnail is often WebP, which the image control may not decode.
    /// Prefer "mqdefault.jpg": 320×180, exactly 16:9 (no black bars) and always present.
    /// </summary>
    private static string? PickThumbnail(JsonElement info)
    {
        if (!info.TryGetProperty("thumbnails", out var thumbs) || thumbs.ValueKind != JsonValueKind.Array)
            return null;
        var jpgs = thumbs.EnumerateArray()
            .Select(t => t.TryGetProperty("url", out var u) && u.ValueKind == JsonValueKind.String ? u.GetString() : null)
            .Where(u => u is not null && u.Split('?')[0].EndsWith(".jpg", StringComparison.OrdinalIgnoreCase))
            .ToList();
        return jpgs.FirstOrDefault(u => u!.EndsWith("/mqdefault.jpg", StringComparison.Ordinal)) ?? jpgs.LastOrDefault();
    }

    /// <summary>Downloads and converts to MP3. Returns the saved file path (if yt-dlp reported it).</summary>
    public static async Task<string?> DownloadAsync(
        string url, string folder, string name, string bitrateKbps, string? ffmpegDir,
        IProgress<DownloadProgress> progress, CancellationToken ct)
    {
        var args = new List<string>
        {
            "-f", "bestaudio/best",
            "-x", "--audio-format", "mp3", "--audio-quality", bitrateKbps + "K",
            "--embed-metadata",
            "--no-playlist", "--force-overwrites", "--no-warnings",
            "--newline", "--progress",
            "--progress-template",
            "download:[prog] %(progress.status)s|%(progress.downloaded_bytes)s|%(progress.total_bytes)s|%(progress.total_bytes_estimate)s|%(progress.speed)s",
            "--print", "after_move:[file] %(filepath)s",
            // yt-dlp treats %(...)s in the path as a template, so escape % in folder and name
            "-o", Path.Combine(folder, name).Replace("%", "%%") + ".%(ext)s",
        };
        if (ffmpegDir is not null)
        {
            args.Add("--ffmpeg-location");
            args.Add(ffmpegDir);
        }
        args.Add("--");
        args.Add(url);

        string? savedPath = null;
        var converting = false;

        void OnLine(string line)
        {
            if (line.StartsWith("[file] ", StringComparison.Ordinal))
            {
                savedPath = line[7..].Trim();
            }
            else if (line.StartsWith("[prog] ", StringComparison.Ordinal) && !converting)
            {
                var f = line[7..].Split('|');
                if (f.Length < 5) return;
                if (f[0] == "finished")
                {
                    converting = true;
                    progress.Report(new DownloadProgress(100, null, Converting: true));
                    return;
                }
                var done = Num(f[1]) ?? 0;
                var total = Num(f[2]) ?? Num(f[3]) ?? 0;
                var pct = total > 0 ? Math.Min(done / total * 100, 100) : 0;
                progress.Report(new DownloadProgress(pct, Num(f[4]), Converting: false));
            }
        }

        var (code, _, stderr) = await RunAsync(args, OnLine, ct);
        if (code != 0)
            throw new YtDlpException(CleanError(stderr));
        return savedPath;
    }

    /// <summary>Runs "yt-dlp -U" and returns its last status line.</summary>
    public static async Task<string> UpdateAsync(CancellationToken ct)
    {
        var (code, stdout, stderr) = await RunAsync(["-U"], onLine: null, ct);
        var lines = (stdout + "\n" + stderr)
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(StripAnsi)
            .ToList();
        if (code != 0)
            throw new YtDlpException(CleanError(stderr));
        return lines.LastOrDefault() ?? "Done.";
    }

    private static async Task<(int Code, string Stdout, string Stderr)> RunAsync(
        IEnumerable<string> args, Action<string>? onLine, CancellationToken ct)
    {
        if (!File.Exists(ExePath))
            throw new YtDlpException($"yt-dlp.exe was not found next to the app:\n{ExePath}");

        var psi = new ProcessStartInfo(ExePath)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        psi.ArgumentList.Add("--encoding");
        psi.ArgumentList.Add("utf-8");
        foreach (var a in args) psi.ArgumentList.Add(a);
        psi.Environment["PYTHONIOENCODING"] = "utf-8";

        using var proc = new Process { StartInfo = psi };
        var stdout = new StringBuilder();
        var stderr = new StringBuilder();
        // yt-dlp prints progress to stderr when --print is used, so watch both streams.
        proc.OutputDataReceived += (_, e) =>
        {
            if (e.Data is null) return;
            lock (stdout) stdout.AppendLine(e.Data);
            onLine?.Invoke(e.Data);
        };
        proc.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is null) return;
            lock (stderr) stderr.AppendLine(e.Data);
            onLine?.Invoke(e.Data);
        };

        proc.Start();
        proc.BeginOutputReadLine();
        proc.BeginErrorReadLine();

        using (ct.Register(() =>
        {
            try { proc.Kill(entireProcessTree: true); } catch { /* already exited */ }
        }))
        {
            await proc.WaitForExitAsync(ct);
        }

        return (proc.ExitCode, stdout.ToString(), stderr.ToString());
    }

    private static double? Num(string s) =>
        double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : null;

    private static string StripAnsi(string s) => AnsiRegex().Replace(s, "");

    private static string CleanError(string stderr)
    {
        var lines = stderr.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(StripAnsi)
            .Where(l => !l.StartsWith("[prog]", StringComparison.Ordinal))
            .ToList();
        var errors = lines.Where(l => l.StartsWith("ERROR:", StringComparison.Ordinal)).Select(l => l["ERROR:".Length..].Trim()).ToList();
        var msg = string.Join("\n", errors.Count > 0 ? errors : lines.TakeLast(3));
        if (msg.Length == 0) msg = "yt-dlp failed without an error message.";
        return msg.Length > 600 ? msg[..600] + "…" : msg;
    }

    [GeneratedRegex(@"\x1b\[[0-9;]*m")]
    private static partial Regex AnsiRegex();
}
