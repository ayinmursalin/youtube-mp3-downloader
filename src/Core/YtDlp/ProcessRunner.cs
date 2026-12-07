using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

namespace Mp3Downloader.Core.YtDlp;

internal sealed record ProcessResult(int ExitCode, string Stdout, string Stderr);

internal static partial class ProcessRunner
{
    /// <summary>Runs a process, streaming both stdout and stderr lines (yt-dlp prints progress to stderr with --print).</summary>
    public static async Task<ProcessResult> RunAsync(
        string exe, IEnumerable<string> args, Action<string>? onLine, CancellationToken ct, bool utf8Python = false)
    {
        var psi = new ProcessStartInfo(exe)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var a in args) psi.ArgumentList.Add(a);
        if (utf8Python) psi.Environment["PYTHONIOENCODING"] = "utf-8";

        using var proc = new Process { StartInfo = psi };
        var stdout = new StringBuilder();
        var stderr = new StringBuilder();
        proc.OutputDataReceived += (_, e) =>
        {
            if (e.Data is null) return;
            lock (stdout) stdout.AppendLine(e.Data);
            onLine?.Invoke(e.Data);
        };
        proc.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is null) return;
            lock (stderr) stderr.AppendLine(e.Data);
            onLine?.Invoke(e.Data);
        };

        try
        {
            proc.Start();
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or FileNotFoundException)
        {
            throw new YtDlpException($"Could not start {Path.GetFileName(exe)}: {ex.Message}");
        }
        proc.BeginOutputReadLine();
        proc.BeginErrorReadLine();

        try
        {
            using (ct.Register(() =>
            {
                try { proc.Kill(entireProcessTree: true); } catch { /* already exited */ }
            }))
            {
                await proc.WaitForExitAsync(ct);
            }
        }
        catch (OperationCanceledException)
        {
            // Make sure file handles are released before the caller deletes the work dir.
            try { await proc.WaitForExitAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5)); }
            catch { /* give up waiting */ }
            throw;
        }

        string o, e2;
        lock (stdout) o = stdout.ToString();
        lock (stderr) e2 = stderr.ToString();
        return new ProcessResult(proc.ExitCode, o, e2);
    }

    public static string StripAnsi(string s) => AnsiRegex().Replace(s, "");

    public static string CleanError(string stderr)
    {
        var lines = stderr.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(StripAnsi)
            .Where(l => !l.StartsWith("[prog]", StringComparison.Ordinal))
            .ToList();
        var errors = lines.Where(l => l.StartsWith("ERROR:", StringComparison.Ordinal))
            .Select(l => l["ERROR:".Length..].Trim()).ToList();
        var msg = string.Join("\n", errors.Count > 0 ? errors : lines.TakeLast(3));
        if (msg.Length == 0) msg = "yt-dlp failed without an error message.";
        return msg.Length > 600 ? msg[..600] + "…" : msg;
    }

    [GeneratedRegex(@"\x1b\[[0-9;]*m")]
    private static partial Regex AnsiRegex();
}
