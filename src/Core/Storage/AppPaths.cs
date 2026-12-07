namespace Mp3Downloader.Core.Storage;

/// <summary>Where the app keeps its files. YTMP3_DATA_DIR overrides the data folder (tests, UI tests).</summary>
public static class AppPaths
{
    public const string DataDirVariable = "YTMP3_DATA_DIR";

    public static string DataDir
    {
        get
        {
            var overridden = Environment.GetEnvironmentVariable(DataDirVariable);
            return !string.IsNullOrWhiteSpace(overridden)
                ? overridden
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "YouTubeMP3Downloader");
        }
    }

    public static string SettingsFile => Path.Combine(DataDir, "settings.json");

    public static string HistoryFile => Path.Combine(DataDir, "history.json");

    public static string WorkRoot => Path.Combine(Path.GetTempPath(), "YouTubeMP3Downloader");
}
