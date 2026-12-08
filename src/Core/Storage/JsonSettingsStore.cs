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
    /// <summary>Never throws: a missing, damaged or unreadable file gives defaults (for startup).</summary>
    AppSettings Load();

    /// <summary>
    /// Merges into the file, keeping unknown keys. IO errors propagate to the caller, including a file
    /// that exists but can't be read: then nothing is written, so unknown keys are never lost.
    /// </summary>
    void Save(AppSettings settings);

    /// <summary>
    /// Reads the file once, applies <paramref name="change"/> and writes the result; returns it. A file that
    /// exists but can't be read (locked, no access) throws and nothing is written, so a passing read failure
    /// never replaces the owner's settings with defaults. A missing or damaged file counts as defaults.
    /// </summary>
    AppSettings Update(Func<AppSettings, AppSettings> change);
}

/// <summary>Same file and keys as the earlier versions, so existing settings carry over.</summary>
public sealed class JsonSettingsStore(string filePath) : ISettingsStore
{
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    public AppSettings Load()
    {
        try
        {
            return FromObject(ReadObject());
        }
        catch
        {
            return AppSettings.Default; // unreadable right now: start with defaults, write nothing
        }
    }

    public void Save(AppSettings settings) => Write(ReadObject(), settings);

    public AppSettings Update(Func<AppSettings, AppSettings> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        var o = ReadObject();
        var next = change(FromObject(o));
        Write(o, next);
        return next;
    }

    private static AppSettings FromObject(JsonObject o) =>
        new(
            Folder: GetString(o, "folder"),
            Kbps: ReadKbps(o["quality"]),
            OpenFolder: o["open_folder"] is JsonValue b && b.TryGetValue<bool>(out var open) && open,
            Theme: GetString(o, "theme") is "light" or "dark" or "system" ? GetString(o, "theme")! : "system",
            LastUpdateCheck: DateTimeOffset.TryParse(GetString(o, "last_update_check"), CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind, out var t) ? t : null);

    private void Write(JsonObject o, AppSettings settings)
    {
        Set(o, "folder", settings.Folder);
        o["quality"] = settings.Kbps.ToString(CultureInfo.InvariantCulture);
        o["open_folder"] = settings.OpenFolder;
        o["theme"] = settings.Theme;
        Set(o, "last_update_check", settings.LastUpdateCheck?.ToString("O", CultureInfo.InvariantCulture));

        AtomicFile.WriteAllText(filePath, o.ToJsonString(Indented));
    }

    /// <summary>The file's keys; empty on first run or for a damaged file. Throws when it exists but can't be read.</summary>
    private JsonObject ReadObject()
    {
        string text;
        try
        {
            text = File.ReadAllText(filePath);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return new JsonObject(); // first run
        }

        try
        {
            return JsonNode.Parse(text) as JsonObject ?? new JsonObject();
        }
        catch (JsonException)
        {
            return new JsonObject(); // damaged file: the next save rewrites it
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
