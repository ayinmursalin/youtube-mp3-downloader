using System.Text.Json;
using System.Text.Json.Nodes;

namespace Mp3Downloader;

/// <summary>
/// Remembers folder / quality / open-folder choice between runs.
/// Same file and keys as the Python version, so existing settings carry over.
/// </summary>
public static class Settings
{
    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "YouTubeMP3Downloader", "settings.json");

    public static JsonObject Load()
    {
        try
        {
            return JsonNode.Parse(File.ReadAllText(FilePath)) as JsonObject ?? new JsonObject();
        }
        catch
        {
            return new JsonObject(); // first run or damaged file
        }
    }

    /// <summary>Merge changes into the settings file; a failed save never breaks the app.</summary>
    public static void Save(Action<JsonObject> change)
    {
        try
        {
            var data = Load();
            change(data);
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, data.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        }
        catch
        {
            // ignore
        }
    }

    public static string? GetString(JsonObject data, string key) =>
        data[key] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

    public static bool GetBool(JsonObject data, string key) =>
        data[key] is JsonValue v && v.TryGetValue<bool>(out var b) && b;
}
