using System.Text.Json.Serialization;

namespace Mp3Downloader.Core.Storage;

/// <summary>
/// Source-generated JSON metadata (trim-safe). Settings use JsonNode and need no types here;
/// add [JsonSerializable] entries for new persisted types.
/// </summary>
[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(AppSettings))]
[JsonSerializable(typeof(HistoryFile))]
internal sealed partial class CoreJsonContext : JsonSerializerContext
{
}
