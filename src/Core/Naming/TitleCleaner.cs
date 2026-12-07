using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Mp3Downloader.Core.Naming;

public sealed record TrackName(string Artist, string Title);

public static partial class TitleCleaner
{
    private static readonly string[] Separators = [" - ", " – ", " — "];

    [GeneratedRegex(@"[\(\[]\s*(?:official\s+live\s+music\s+video|official\s+music\s+video|official\s+video|official\s+audio|music\s+video|lyrics?|lyric\s+video|visualizer|live|mv|hd|4k)\s*[\)\]]", RegexOptions.IgnoreCase)]
    private static partial Regex NoiseGroup();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    public static string Clean(string rawTitle)
    {
        var title = rawTitle;
        var bar = title.IndexOf(" | ", StringComparison.Ordinal);
        if (bar >= 0) title = title[..bar];

        title = NoiseGroup().Replace(title, " ");
        title = Whitespace().Replace(title, " ").Trim().Trim('-', '|', ' ');

        return NeedsRecasing(title) ? ToTitleCase(title) : title;
    }

    public static TrackName Split(string name, string? channel)
    {
        var index = -1;
        var length = 0;
        foreach (var separator in Separators)
        {
            var found = name.IndexOf(separator, StringComparison.Ordinal);
            if (found >= 0 && (index < 0 || found < index))
            {
                index = found;
                length = separator.Length;
            }
        }

        if (index < 0) return new TrackName(channel?.Trim() ?? "", name.Trim());
        return new TrackName(name[..index].Trim(), name[(index + length)..].Trim());
    }

    private static bool NeedsRecasing(string text)
    {
        var hasLetter = false;
        foreach (var c in text)
        {
            if (char.IsLower(c)) return false;
            if (char.IsLetter(c)) hasLetter = true;
        }
        return hasLetter;
    }

    private static string ToTitleCase(string text)
    {
        var builder = new StringBuilder(text.Length);
        foreach (var word in text.Split(' '))
        {
            if (builder.Length > 0) builder.Append(' ');
            var letter = 0;
            while (letter < word.Length && !char.IsLetter(word[letter])) letter++;
            builder.Append(word, 0, letter);

            var rest = word[letter..];
            if (rest.Equals("feat.", StringComparison.OrdinalIgnoreCase)) builder.Append("feat.");
            else if (rest.Equals("ft.", StringComparison.OrdinalIgnoreCase)) builder.Append("ft.");
            else if (rest.Length > 0)
            {
                builder.Append(rest[..1].ToUpper(CultureInfo.InvariantCulture));
                builder.Append(rest[1..].ToLower(CultureInfo.InvariantCulture));
            }
        }
        return builder.ToString();
    }
}
