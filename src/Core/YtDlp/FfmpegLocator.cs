namespace Mp3Downloader.Core.YtDlp;

public static class FfmpegLocator
{
    /// <summary>Directory holding ffmpeg.exe: appDir\ffmpeg, then appDir, then PATH; null if not found.</summary>
    public static string? FindDir(string appDir, string? pathVariable)
    {
        var sub = Path.Combine(appDir, "ffmpeg");
        if (File.Exists(Path.Combine(sub, "ffmpeg.exe"))) return sub;
        if (File.Exists(Path.Combine(appDir, "ffmpeg.exe"))) return appDir;

        foreach (var entry in (pathVariable ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                var dir = entry.Trim().Trim('"');
                if (dir.Length > 0 && File.Exists(Path.Combine(dir, "ffmpeg.exe"))) return dir;
            }
            catch
            {
                // malformed PATH entry
            }
        }
        return null;
    }
}
