using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Mp3Downloader.Core.Storage;
using Mp3Downloader.Core.Testing;
using Mp3Downloader.Core.ViewModels;
using Mp3Downloader.Core.YtDlp;
using Mp3Downloader.Services;

namespace Mp3Downloader;

/// <summary>Composition root: picks the backend and stores, builds the view model and the window.</summary>
public partial class App : Application
{
    /// <summary>"1" runs against a built-in fake yt-dlp (UI tests, screenshots): no network, no processes.</summary>
    public const string FakeBackendVariable = "YTMP3_FAKE_BACKEND";

    private MainWindow? _window;

    public App()
    {
        InitializeComponent();
    }

    protected override async void OnLaunched(LaunchActivatedEventArgs args)
    {
        Notice? startupProblem = null;
        IYtDlp ytDlp;
        if (Environment.GetEnvironmentVariable(FakeBackendVariable) == "1")
        {
            ytDlp = CreateFakeBackend();
        }
        else
        {
            var exe = Path.Combine(AppContext.BaseDirectory, "yt-dlp.exe");
            var ffmpegDir = FfmpegLocator.FindDir(AppContext.BaseDirectory, Environment.GetEnvironmentVariable("PATH"));
            ytDlp = new YtDlpClient(exe, ffmpegDir, AppPaths.WorkRoot);
            if (!File.Exists(exe))
                startupProblem = new Notice(NoticeKind.Error, "yt-dlp.exe is missing",
                    "Put yt-dlp.exe in the same folder as this app, then restart it.");
            else if (ffmpegDir is null)
                startupProblem = new Notice(NoticeKind.Warning, "ffmpeg isn't installed",
                    "It's needed to make MP3s. Install it with: winget install Gyan.FFmpeg. Or put ffmpeg.exe next to this app. Then restart.");
        }

        var settings = new JsonSettingsStore(AppPaths.SettingsFile);
        var dialogs = new WinUiDialogs();
        var viewModel = new BatchViewModel(
            ytDlp,
            new JsonDownloadHistory(AppPaths.HistoryFile),
            settings,
            dialogs,
            new WinUiShell(),
            new DispatcherQueueDispatcher(DispatcherQueue.GetForCurrentThread()),
            TimeProvider.System,
            File.Exists)
        {
            CurrentNotice = startupProblem,
        };

        _window = new MainWindow(viewModel, settings);
        dialogs.Root = _window.DialogRoot;
        _window.Activate();

        await viewModel.StartupAsync(); // weekly yt-dlp update; fails quietly
    }

    /// <summary>Two videos and a 12-song playlist, with progress slow enough to watch.</summary>
    private static FakeYtDlp CreateFakeBackend()
    {
        var fake = new FakeYtDlp { StepDelay = TimeSpan.FromMilliseconds(500) };
        fake.Videos["pAcoBnUr1p0"] = new VideoInfo("pAcoBnUr1p0",
            "DENNY CAKNAN FEAT. ERI PRAS - PACOBANING URIP | DC MUSIK", 342, "DC. PRODUCTION", null);
        fake.Videos["jNQXAC9IVRw"] = new VideoInfo("jNQXAC9IVRw", "Me at the zoo", 19, "jawed", null);

        string[] songs =
        [
            "Kalah Cepet", "Sugeng Dalu", "Kartonyono Medot Janji", "Los Dol", "Satru", "Mendung Tanpo Udan",
            "Wirang", "Ojo Nangis", "Tutur Batin", "Lintang Asmoro", "Cundamani", "Rungkad",
        ];
        var entries = new List<PlaylistEntry>();
        for (var i = 0; i < songs.Length; i++)
        {
            var id = $"fakeSong{i:D3}";
            var title = $"Denny Caknan - {songs[i]} (Official Music Video)";
            var seconds = 180 + i * 17;
            fake.Videos[id] = new VideoInfo(id, title, seconds, "DC. PRODUCTION", null);
            entries.Add(new PlaylistEntry(id, title, seconds, null));
        }
        fake.Playlists["PLfakeDennyCaknan12"] = new PlaylistInfo("PLfakeDennyCaknan12", "Denny Caknan hits", entries, Truncated: false);
        return fake;
    }
}
