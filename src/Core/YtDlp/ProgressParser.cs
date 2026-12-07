using System.Globalization;

namespace Mp3Downloader.Core.YtDlp;

/// <summary>Parses the "[prog]" and "[file]" lines yt-dlp prints via --progress-template / --print.</summary>
public static class ProgressParser
{
    private const string ProgPrefix = "[prog] ";
    private const string FilePrefix = "[file] ";

    public static bool TryParse(string line, out DownloadProgress progress)
    {
        progress = null!;
        if (!line.StartsWith(ProgPrefix, StringComparison.Ordinal)) return false;
        var f = line[ProgPrefix.Length..].Split('|');
        if (f.Length < 5) return false;

        if (f[0] == "finished")
        {
            progress = new DownloadProgress(100, null, Converting: true);
            return true;
        }

        var done = Num(f[1]) ?? 0;
        var total = Num(f[2]) ?? Num(f[3]) ?? 0;
        var pct = total > 0 ? Math.Min(done / total * 100, 100) : 0;
        progress = new DownloadProgress(pct, Num(f[4]), Converting: false);
        return true;
    }

    public static bool TryParseFile(string line, out string path)
    {
        path = "";
        if (!line.StartsWith(FilePrefix, StringComparison.Ordinal)) return false;
        path = line[FilePrefix.Length..].Trim();
        return path.Length > 0;
    }

    private static double? Num(string s) =>
        double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : null;
}
