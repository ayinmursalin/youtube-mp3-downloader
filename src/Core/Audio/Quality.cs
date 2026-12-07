namespace Mp3Downloader.Core.Audio;

public sealed record Quality(string Label, int Kbps, string Hint)
{
    public static IReadOnlyList<Quality> All { get; } =
    [
        new("Low", 128, "Smaller file"),
        new("Medium", 192, "Good for most"),
        new("High", 320, "Best sound"),
    ];

    public static Quality Default { get; } = All[1];

    public static Quality FromKbps(int? kbps) =>
        All.FirstOrDefault(q => q.Kbps == kbps) ?? Default;
}
