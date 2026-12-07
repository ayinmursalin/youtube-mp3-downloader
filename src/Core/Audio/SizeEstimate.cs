using System.Globalization;

namespace Mp3Downloader.Core.Audio;

public static class SizeEstimate
{
    public static long Bytes(double seconds, int kbps) =>
        (long)(seconds * kbps * 1000 / 8);

    /// <summary>Formats like Windows Explorer (binary units): "5.2 MB" or "445 KB". Null culture means current culture.</summary>
    public static string Format(double seconds, int kbps, IFormatProvider? culture = null)
    {
        culture ??= CultureInfo.CurrentCulture;
        var bytes = Bytes(seconds, kbps);
        var mb = bytes / (1024.0 * 1024);
        return mb >= 1
            ? string.Create(culture, $"{mb:0.0} MB")
            : string.Create(culture, $"{bytes / 1024.0:0} KB");
    }
}
