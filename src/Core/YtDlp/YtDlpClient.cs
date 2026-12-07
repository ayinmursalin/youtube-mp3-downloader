namespace Mp3Downloader.Core.YtDlp;

/// <summary>Runs yt-dlp.exe (and ffmpeg) as background processes.</summary>
public sealed class YtDlpClient(string ytDlpExe, string? ffmpegDir, string workRoot) : IYtDlp
{
    public async Task<VideoInfo> GetVideoAsync(string videoId, CancellationToken ct)
    {
        var result = await RunYtDlpAsync(YtDlpArgs.Video(videoId), null, ct);
        if (result.ExitCode != 0) throw new YtDlpException(ProcessRunner.CleanError(result.Stderr));

        return YtDlpJson.ParseVideo(result.Stdout, videoId);
    }

    public async Task<PlaylistInfo> GetPlaylistAsync(string playlistId, int maxEntries, CancellationToken ct)
    {
        var result = await RunYtDlpAsync(YtDlpArgs.Playlist(playlistId, maxEntries), null, ct);
        if (result.ExitCode != 0) throw new YtDlpException(ProcessRunner.CleanError(result.Stderr));

        return YtDlpJson.ParsePlaylist(result.Stdout, playlistId, maxEntries);
    }

    public async Task<string> DownloadAsync(
        DownloadRequest request, IProgress<DownloadProgress> progress, CancellationToken ct)
    {
        var workDir = Path.Combine(workRoot, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(workDir);
        try
        {
            string? savedPath = null;
            var converting = false;

            void OnLine(string line)
            {
                if (ProgressParser.TryParseFile(line, out var path))
                {
                    savedPath = path;
                }
                else if (!converting && ProgressParser.TryParse(line, out var p))
                {
                    converting = p.Converting;
                    progress.Report(p);
                }
            }

            var result = await RunYtDlpAsync(YtDlpArgs.Download(request, workDir, ffmpegDir), OnLine, ct);
            if (result.ExitCode != 0) throw new YtDlpException(ProcessRunner.CleanError(result.Stderr));

            var mp3 = savedPath is not null && File.Exists(savedPath) ? savedPath : Path.Combine(workDir, "audio.mp3");
            if (!File.Exists(mp3)) throw new YtDlpException("yt-dlp finished but did not produce an MP3 file.");

            var tagged = await Mp3Tagger.TagAsync(ffmpegDir, mp3, request.Tags, ct);

            Directory.CreateDirectory(request.DestinationFolder);
            var target = Path.Combine(request.DestinationFolder, request.FileName + ".mp3");
            File.Move(tagged, target, overwrite: true);
            return target;
        }
        finally
        {
            TryDeleteDirectory(workDir);
        }
    }

    public async Task<UpdateResult> UpdateAsync(CancellationToken ct)
    {
        var result = await RunYtDlpAsync(YtDlpArgs.Update(), null, ct);
        if (result.ExitCode != 0) throw new YtDlpException(ProcessRunner.CleanError(result.Stderr));

        var output = ProcessRunner.StripAnsi(result.Stdout + "\n" + result.Stderr);
        var last = output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .LastOrDefault() ?? "Done.";
        return new UpdateResult(output.Contains("Updated yt-dlp to", StringComparison.Ordinal), last);
    }

    private Task<ProcessResult> RunYtDlpAsync(IReadOnlyList<string> args, Action<string>? onLine, CancellationToken ct)
    {
        if (!File.Exists(ytDlpExe))
            throw new YtDlpException($"yt-dlp.exe was not found next to the app:\n{ytDlpExe}");
        return ProcessRunner.RunAsync(ytDlpExe, ["--encoding", "utf-8", .. args], onLine, ct, utf8Python: true);
    }

    private static void TryDeleteDirectory(string dir)
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            try
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
                return;
            }
            catch (IOException) { Thread.Sleep(100); }
            catch (UnauthorizedAccessException) { Thread.Sleep(100); }
        }
    }
}
