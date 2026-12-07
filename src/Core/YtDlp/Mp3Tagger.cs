using Mp3Downloader.Core.Naming;

namespace Mp3Downloader.Core.YtDlp;

/// <summary>Writes ID3v2.3 title/artist with ffmpeg, keeping the embedded cover art.</summary>
public static class Mp3Tagger
{
    public static IReadOnlyList<string> Args(string input, string output, TrackName tags)
    {
        var args = new List<string>
        {
            "-y", "-i", input, "-map", "0", "-c", "copy", "-id3v2_version", "3",
            "-metadata", "title=" + tags.Title,
        };
        if (tags.Artist.Length > 0)
        {
            args.Add("-metadata");
            args.Add("artist=" + tags.Artist);
        }
        args.Add(output);
        return args;
    }

    /// <summary>Returns the path of the tagged copy (tagged.mp3 next to the input).</summary>
    public static async Task<string> TagAsync(string? ffmpegDir, string input, TrackName tags, CancellationToken ct)
    {
        var output = Path.Combine(Path.GetDirectoryName(input)!, "tagged.mp3");
        var exe = ffmpegDir is null ? "ffmpeg" : Path.Combine(ffmpegDir, "ffmpeg.exe");
        var result = await ProcessRunner.RunAsync(exe, Args(input, output, tags), onLine: null, ct);
        if (result.ExitCode != 0)
            throw new YtDlpException("Could not write the song's tags: " + ProcessRunner.CleanError(result.Stderr));
        return output;
    }
}
