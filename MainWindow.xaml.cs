using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.UI;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.ApplicationModel.DataTransfer;
using Windows.Graphics;
using Windows.Storage.Pickers;

namespace Mp3Downloader;

// CA1001: _closing is disposed when the window closes (see Closed handler); a Window isn't IDisposable.
#pragma warning disable CA1001
public sealed partial class MainWindow : Window
#pragma warning restore CA1001
{
    private sealed record Quality(string Label, string Bitrate, string Hint);

    private static readonly Quality[] Qualities =
    [
        new("Low", "128", "Smaller file"),
        new("Medium", "192", "Good for most"),
        new("High", "320", "Best sound"),
    ];
    private const string DefaultQuality = "192";

    private readonly DispatcherQueueTimer _autoFetchTimer;
    private readonly CancellationTokenSource _closing = new();
    private readonly Dictionary<string, TextBlock> _details;
    private readonly string? _ffmpegDir;
    private string _lastFetchedUrl = "";
    private double? _duration; // seconds, known after fetching the video info
    private bool _busy;
    private bool _loading = true;
    private string _bitrate = DefaultQuality;

    public MainWindow()
    {
        InitializeComponent();

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Tall;
        SizeAndCenter(640, 620);

        _details = new() { ["128"] = LowDetail, ["192"] = MediumDetail, ["320"] = HighDetail };

        // Restore last choices
        var settings = Settings.Load();
        var folder = Settings.GetString(settings, "folder");
        FolderBox.Text = folder is not null && Directory.Exists(folder) ? folder : DefaultFolder();
        var quality = Settings.GetString(settings, "quality");
        if (!Qualities.Any(q => q.Bitrate == quality)) quality = DefaultQuality;
        _bitrate = quality!;
        QualityButtons.SelectedIndex = Array.FindIndex(Qualities, q => q.Bitrate == quality);
        OpenFolderCheck.IsChecked = Settings.GetBool(settings, "open_folder");
        ApplyTheme(Settings.GetString(settings, "theme") ?? "system");
        Root.ActualThemeChanged += (_, _) => UpdateTitleBarButtons(); // Windows switched light/dark
        _loading = false;
        UpdateQualityDetails();

        // Load the track shortly after a YouTube link is pasted/typed
        _autoFetchTimer = DispatcherQueue.CreateTimer();
        _autoFetchTimer.Interval = TimeSpan.FromMilliseconds(600);
        _autoFetchTimer.IsRepeating = false;
        _autoFetchTimer.Tick += (_, _) => _ = FetchAsync(auto: true);

        _ffmpegDir = YtDlp.FindFfmpegDir();
        if (!File.Exists(YtDlp.ExePath))
            ShowMessage(InfoBarSeverity.Error, "yt-dlp.exe is missing",
                "Put yt-dlp.exe in the same folder as this app, then restart it.");
        else if (_ffmpegDir is null)
            ShowMessage(InfoBarSeverity.Warning, "ffmpeg isn't installed",
                "It's needed to make MP3s. Install it with: winget install Gyan.FFmpeg. Or put ffmpeg.exe next to this app. Then restart.");

        Root.Loaded += (_, _) => UrlBox.Focus(FocusState.Programmatic);
        Closed += (_, _) =>
        {
            _closing.Cancel(); // stops any running download
            _closing.Dispose();
        };
    }

    // ---------- Link + track ----------

    private void UrlBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        _autoFetchTimer.Stop();
        if (LooksLikeYouTube(UrlBox.Text)) _autoFetchTimer.Start();
    }

    private void UrlBox_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == Windows.System.VirtualKey.Enter) _ = FetchAsync(auto: false);
    }

    private async void PasteButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var content = Clipboard.GetContent();
            if (!content.Contains(StandardDataFormats.Text))
            {
                ShowMessage(InfoBarSeverity.Informational, "Nothing to paste", "Copy a YouTube link first, then select Paste.");
                return;
            }
            UrlBox.Text = (await content.GetTextAsync()).Trim();
            _ = FetchAsync(auto: false);
        }
        catch (Exception ex)
        {
            ShowMessage(InfoBarSeverity.Error, "Couldn't read the clipboard", ex.Message);
        }
    }

    private async Task FetchAsync(bool auto)
    {
        _autoFetchTimer.Stop();
        var url = UrlBox.Text.Trim();
        if (_busy || url.Length == 0) return;
        if (auto && (url == _lastFetchedUrl || !LooksLikeYouTube(url))) return;

        _lastFetchedUrl = url;
        _duration = null;
        UpdateQualityDetails();
        SetBusy(true);
        MessageBar.IsOpen = false;
        ShowTrackLoading();
        StatusText.Text = "Loading video info…";
        try
        {
            var info = await YtDlp.FetchInfoAsync(url, _closing.Token);
            NameBox.Text = SanitizeFileName(info.Title);
            _duration = info.Duration;
            UpdateQualityDetails();
            ShowTrack(info);
            StatusText.Text = "Ready to download.";
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception ex)
        {
            _lastFetchedUrl = "";
            ShowTrackEmpty();
            StatusText.Text = "Couldn't load that link.";
            ShowMessage(InfoBarSeverity.Error, "Couldn't load that video",
                $"{ex.Message}\nCheck the link, then press Enter to try again.");
        }
        finally
        {
            if (!_closing.IsCancellationRequested) SetBusy(false);
        }
    }

    private void ShowTrackEmpty()
    {
        ArtworkSpinner.IsActive = false;
        Artwork.Opacity = 0;
        ArtworkPlaceholder.Visibility = Visibility.Visible;
        TrackTitle.Text = "No track yet";
        TrackChannel.Text = "Paste a YouTube link to load the song here.";
        TrackDuration.Text = "";
    }

    private void ShowTrackLoading()
    {
        Artwork.Opacity = 0;
        ArtworkPlaceholder.Visibility = Visibility.Collapsed;
        ArtworkSpinner.IsActive = true;
        TrackTitle.Text = "Loading…";
        TrackChannel.Text = "";
        TrackDuration.Text = "";
    }

    private void ShowTrack(VideoInfo info)
    {
        TrackTitle.Text = info.Title;
        TrackChannel.Text = info.Channel ?? "";
        TrackDuration.Text = FormatDuration(info.Duration);
        if (Uri.TryCreate(info.ThumbnailUrl, UriKind.Absolute, out var thumb))
        {
            Artwork.Source = new BitmapImage(thumb); // spinner stays until the image arrives
        }
        else
        {
            ArtworkSpinner.IsActive = false;
            ArtworkPlaceholder.Visibility = Visibility.Visible;
        }
    }

    private void Artwork_ImageOpened(object sender, RoutedEventArgs e)
    {
        ArtworkSpinner.IsActive = false;
        ArtworkPlaceholder.Visibility = Visibility.Collapsed;
        Artwork.Opacity = 1;
    }

    private void Artwork_ImageFailed(object sender, ExceptionRoutedEventArgs e)
    {
        ArtworkSpinner.IsActive = false;
        Artwork.Opacity = 0;
        ArtworkPlaceholder.Visibility = Visibility.Visible;
    }

    // ---------- Quality / folder / checkbox ----------

    private void QualityButtons_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (e.AddedItems.FirstOrDefault() is RadioButton { Tag: string bitrate }) _bitrate = bitrate;
        if (_loading) return;
        var saved = _bitrate;
        Settings.Save(s => s["quality"] = saved);
    }

    /// <summary>Each option shows the file size once the song's length is known, otherwise a hint.</summary>
    private void UpdateQualityDetails()
    {
        foreach (var q in Qualities)
        {
            _details[q.Bitrate].Text = _duration is double d ? $"About {EstimateSize(d, q.Bitrate)}" : q.Hint;
        }
    }

    private async void BrowseButton_Click(object sender, RoutedEventArgs e)
    {
        var picker = new FolderPicker { SuggestedStartLocation = PickerLocationId.MusicLibrary };
        picker.FileTypeFilter.Add("*");
        WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(this));
        var folder = await picker.PickSingleFolderAsync();
        if (folder is null) return;
        FolderBox.Text = folder.Path;
        Settings.Save(s => s["folder"] = folder.Path);
    }

    private void OpenFolderCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        var open = OpenFolderCheck.IsChecked == true;
        Settings.Save(s => s["open_folder"] = open);
    }

    // ---------- Theme ----------

    private void ThemeItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not RadioMenuFlyoutItem { Tag: string theme }) return;
        ApplyTheme(theme);
        Settings.Save(s => s["theme"] = theme);
    }

    /// <summary>"system" follows Windows; "light"/"dark" force that theme for this app only.</summary>
    private void ApplyTheme(string theme)
    {
        if (theme is not ("light" or "dark")) theme = "system";
        Root.RequestedTheme = theme switch
        {
            "light" => ElementTheme.Light,
            "dark" => ElementTheme.Dark,
            _ => ElementTheme.Default,
        };
        ThemeSystemItem.IsChecked = theme == "system";
        ThemeLightItem.IsChecked = theme == "light";
        ThemeDarkItem.IsChecked = theme == "dark";
        UpdateTitleBarButtons();
    }

    /// <summary>The minimize/maximize/close buttons are drawn by Windows, so recolor them to match.</summary>
    private void UpdateTitleBarButtons()
    {
        var dark = Root.ActualTheme == ElementTheme.Dark;
        var fg = dark ? Colors.White : Colors.Black;
        var tb = AppWindow.TitleBar;
        tb.ButtonBackgroundColor = Colors.Transparent;
        tb.ButtonInactiveBackgroundColor = Colors.Transparent;
        tb.ButtonForegroundColor = fg;
        tb.ButtonHoverForegroundColor = fg;
        tb.ButtonPressedForegroundColor = fg;
        tb.ButtonHoverBackgroundColor = dark ? Windows.UI.Color.FromArgb(0x15, 0xFF, 0xFF, 0xFF) : Windows.UI.Color.FromArgb(0x0F, 0, 0, 0);
        tb.ButtonPressedBackgroundColor = dark ? Windows.UI.Color.FromArgb(0x0B, 0xFF, 0xFF, 0xFF) : Windows.UI.Color.FromArgb(0x0A, 0, 0, 0);
        tb.ButtonInactiveForegroundColor = dark ? Windows.UI.Color.FromArgb(0xFF, 0x71, 0x71, 0x71) : Windows.UI.Color.FromArgb(0xFF, 0x9B, 0x9B, 0x9B);
    }

    // ---------- Download ----------

    private void DownloadButton_Click(object sender, RoutedEventArgs e) => _ = DownloadAsync();

    private async Task DownloadAsync()
    {
        if (_busy) return;
        var url = UrlBox.Text.Trim();
        var folder = FolderBox.Text.Trim();
        if (url.Length == 0) { ShowMessage(InfoBarSeverity.Warning, "Add a link first", "Paste a YouTube link, then download."); return; }
        if (NameBox.Text.Trim().Length == 0) { ShowMessage(InfoBarSeverity.Warning, "Add a file name", "Type a name for the MP3, or load the link to use the song title."); return; }
        if (folder.Length == 0) { ShowMessage(InfoBarSeverity.Warning, "Choose a folder", "Pick where to save the MP3."); return; }

        try
        {
            folder = Path.GetFullPath(folder);
            Directory.CreateDirectory(folder);
        }
        catch (Exception ex)
        {
            ShowMessage(InfoBarSeverity.Error, "Can't use that folder", ex.Message);
            return;
        }

        var name = SanitizeFileName(NameBox.Text);
        var target = Path.Combine(folder, name + ".mp3");
        if (File.Exists(target) && !await ConfirmOverwriteAsync(Path.GetFileName(target))) return;

        NameBox.Text = name;
        FolderBox.Text = folder;
        var bitrate = SelectedBitrate;
        Settings.Save(s => { s["folder"] = folder; s["quality"] = bitrate; });

        SetBusy(true);
        MessageBar.IsOpen = false;
        Progress.IsIndeterminate = false;
        Progress.Value = 0;
        StatusText.Text = "Starting download…";

        var progress = new Progress<DownloadProgress>(p =>
        {
            if (!_busy || _closing.IsCancellationRequested) return;
            if (p.Converting)
            {
                Progress.IsIndeterminate = true;
                StatusText.Text = "Converting to MP3…";
            }
            else
            {
                Progress.Value = p.Percent;
                var speed = p.SpeedBytesPerSec is double s ? $", {s / 1024 / 1024:0.0} MB/s" : "";
                StatusText.Text = $"Downloading {p.Percent:0}%{speed}";
            }
        });

        try
        {
            var saved = await YtDlp.DownloadAsync(url, folder, name, bitrate, _ffmpegDir, progress, _closing.Token) ?? target;
            SetBusy(false);
            Progress.IsIndeterminate = false;
            Progress.Value = 100;
            StatusText.Text = $"Saved to {Path.GetDirectoryName(saved)}";
            ShowMessage(InfoBarSeverity.Success, "Saved", Path.GetFileName(saved), "Show in folder", () => ShowInFolder(saved));
            if (OpenFolderCheck.IsChecked == true) ShowInFolder(saved);
        }
        catch (OperationCanceledException)
        {
            // window closed
        }
        catch (Exception ex)
        {
            SetBusy(false);
            Progress.IsIndeterminate = false;
            Progress.Value = 0;
            StatusText.Text = "Download failed.";
            ShowMessage(InfoBarSeverity.Error, "Download failed",
                $"{ex.Message}\nIf this keeps happening, choose More options > Update downloader.");
        }
    }

    // RadioButtons doesn't report a selection made before the window is shown, so it's tracked here.
    private string SelectedBitrate => _bitrate;

    private async Task<bool> ConfirmOverwriteAsync(string fileName)
    {
        var dialog = new ContentDialog
        {
            RequestedTheme = Root.ActualTheme,
            XamlRoot = Root.XamlRoot,
            Title = "Replace the existing file?",
            Content = $"{fileName} is already in this folder.",
            PrimaryButtonText = "Replace",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close,
        };
        return await dialog.ShowAsync() == ContentDialogResult.Primary;
    }

    private static void ShowInFolder(string path)
    {
        try
        {
            // Opens File Explorer with the new file highlighted
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
        }
        catch
        {
            // not important enough to show an error
        }
    }

    // ---------- Update yt-dlp ----------

    private async void UpdateMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        SetBusy(true);
        MessageBar.IsOpen = false;
        Progress.IsIndeterminate = true;
        StatusText.Text = "Checking for downloader updates…";
        try
        {
            var result = await YtDlp.UpdateAsync(_closing.Token);
            StatusText.Text = "Downloader checked.";
            ShowMessage(InfoBarSeverity.Success, "Downloader", result);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception ex)
        {
            StatusText.Text = "Update failed.";
            ShowMessage(InfoBarSeverity.Error, "Update failed", ex.Message);
        }
        finally
        {
            if (!_closing.IsCancellationRequested)
            {
                Progress.IsIndeterminate = false;
                Progress.Value = 0;
                SetBusy(false);
            }
        }
    }

    // ---------- Helpers ----------

    private void SetBusy(bool busy)
    {
        _busy = busy;
        PasteButton.IsEnabled = !busy;
        DownloadButton.IsEnabled = !busy;
        BrowseButton.IsEnabled = !busy;
        UpdateMenuItem.IsEnabled = !busy;
    }

    private void ShowMessage(InfoBarSeverity severity, string title, string message,
        string? actionText = null, Action? action = null)
    {
        MessageBar.Severity = severity;
        MessageBar.Title = title;
        MessageBar.Message = message;
        if (actionText is not null && action is not null)
        {
            var button = new Button { Content = actionText };
            button.Click += (_, _) => action();
            MessageBar.ActionButton = button;
        }
        else
        {
            MessageBar.ActionButton = null;
        }
        MessageBar.IsOpen = true;
    }

    private static string DefaultFolder()
    {
        foreach (var dir in new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.MyMusic),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"),
        })
        {
            if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir)) return dir;
        }
        return Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    }

    /// <summary>Rough MP3 size: length × bitrate (very predictable for a fixed bitrate).</summary>
    private static string EstimateSize(double durationSeconds, string bitrateKbps)
    {
        var bytes = durationSeconds * int.Parse(bitrateKbps, CultureInfo.InvariantCulture) * 1000 / 8;
        var mb = bytes / (1024 * 1024); // same units Windows Explorer uses
        return mb >= 1 ? $"{mb:0.0} MB" : $"{bytes / 1024:0} KB";
    }

    private static string FormatDuration(double? seconds)
    {
        if (seconds is not double s) return "";
        var t = TimeSpan.FromSeconds(s);
        return t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss", CultureInfo.InvariantCulture) : t.ToString(@"m\:ss", CultureInfo.InvariantCulture);
    }

    private static string SanitizeFileName(string name)
    {
        name = InvalidFileChars().Replace(name, "_").Trim().TrimEnd('.', ' ');
        if (name.Length > 180) name = name[..180];
        return name.Length == 0 ? "audio" : name;
    }

    private static bool LooksLikeYouTube(string url) => YouTubeUrl().IsMatch(url.Trim());

    [GeneratedRegex(@"[<>:""/\\|?*\x00-\x1f]")]
    private static partial Regex InvalidFileChars();

    [GeneratedRegex(@"^(https?://)?(www\.|m\.|music\.)?(youtube\.com|youtu\.be)/", RegexOptions.IgnoreCase)]
    private static partial Regex YouTubeUrl();

    private void SizeAndCenter(int width, int height)
    {
        var scale = GetDpiForWindow(WinRT.Interop.WindowNative.GetWindowHandle(this)) / 96.0;
        var size = new SizeInt32((int)(width * scale), (int)(height * scale));
        AppWindow.Resize(size);
        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.PreferredMinimumWidth = (int)(520 * scale);
            presenter.PreferredMinimumHeight = (int)(560 * scale);
        }
        var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        AppWindow.Move(new PointInt32(area.X + (area.Width - size.Width) / 2, area.Y + (area.Height - size.Height) / 2));
    }

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);
}
