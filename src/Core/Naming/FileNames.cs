using System.Text.RegularExpressions;

namespace Mp3Downloader.Core.Naming;

public static partial class FileNames
{
    private const int MaxLength = 180;

    [GeneratedRegex(@"[<>:""/\\|?*\x00-\x1f]")]
    private static partial Regex InvalidChars();

    [GeneratedRegex(@"^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])(?=\.|$)", RegexOptions.IgnoreCase)]
    private static partial Regex ReservedName();

    public static string Sanitize(string name)
    {
        name = InvalidChars().Replace(name, "_").Trim().TrimEnd('.', ' ');
        if (name.Length > MaxLength) name = name[..MaxLength].TrimEnd('.', ' ');
        if (name.Length == 0) return "audio";
        return ReservedName().Replace(name, "$&_");
    }
}
