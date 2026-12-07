using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Mp3Downloader.Core.Storage;

public sealed record AppSettings(string? Folder, int Kbps, bool OpenFolder, string Theme, DateTimeOffset? LastUpdateCheck)
{
    public static AppSettings Default { get; } = new(null, 192, false, "system", null);
}

public interface ISettingsStore
{
    /// <summary>Never throws: a missing or damaged file gives defaults.</summary>
    AppSettings Load();

    /// <summary>Merges into the file, keeping unknown keys. IO errors propagate to the caller.</summary>
    void Save(AppSettings settings);
}

/// <summary>Same file and keys as the earlier versions, so existing settings carry over.</summary>
public sealed class JsonSettingsStore(string filePath) : ISettingsStore
{
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    public AppSettings Load()
    {
        var o = ReadObject();
        return new AppSettings(
            Folder: GetString(o, "folder"),
            Kbps: ReadKbps(o["quality"]),
            OpenFolder: o["open_folder"] is JsonValue b && b.TryGetValue<bool>(out var open) && open,
            Theme: GetString(o, "theme") is "light" or "dark" or "system" ? GetString(o, "theme")! : "system",
            LastUpdateCheck: DateTimeOffset.TryParse(GetString(o, "last_update_check"), CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind, out var t) ? t : null);
    }

    public void Save(AppSettings settings)
    {
        var o = ReadObject();
        Set(o, "folder", settings.Folder);
        o["quality"] = settings.Kbps.ToString(CultureInfo.InvariantCulture);
        o["open_folder"] = settings.OpenFolder;
        o["theme"] = settings.Theme;
        Set(o, "last_update_check", settings.LastUpdateCheck?.ToString("O", CultureInfo.InvariantCulture));

        var dir = Path.GetDirectoryName(Path.GetFullPath(filePath))!;
        Directory.CreateDirectory(dir);
        var tmp = Path.Combine(dir, Path.GetFileName(filePath) + "." + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            File.WriteAllText(tmp, o.ToJsonString(Indented));
            File.Move(tmp, filePath, overwrite: true);
        }
        finally
        {
            if (File.Exists(tmp)) File.Delete(tmp);
        }
    }

    private JsonObject ReadObject()
    {
        try
        {
            return JsonNode.Parse(File.ReadAllText(filePath)) as JsonObject ?? new JsonObject();
        }
        catch
        {
            return new JsonObject(); // first run or damaged file
        }
    }

    private static string? GetString(JsonObject o, string key) =>
        o[key] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

    private static void Set(JsonObject o, string key, string? value)
    {
        if (value is null) o.Remove(key); else o[key] = value;
    }

    private static int ReadKbps(JsonNode? node)
    {
        if (node is JsonValue v)
        {
            if (v.TryGetValue<string>(out var s) && int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out var n)) return Valid(n);
            if (v.TryGetValue<int>(out var i)) return Valid(i);
        }
        return 192;

        static int Valid(int k) => k is 128 or 192 or 320 ? k : 192;
    }
}
