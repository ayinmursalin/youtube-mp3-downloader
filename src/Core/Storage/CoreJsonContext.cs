using System.Text.Json.Serialization;

namespace Mp3Downloader.Core.Storage;

/// <summary>
/// Source-generated JSON metadata (trim-safe). Settings use JsonNode and need no types here;
/// add [JsonSerializable] entries for new persisted types (e.g. history).
/// </summary>
[JsonSourceGenerationOptions(WriteIndented = true)]
[JsonSerializable(typeof(AppSettings))]
internal sealed partial class CoreJsonContext : JsonSerializerContext
{
}
