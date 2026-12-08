using System.Collections.Specialized;
using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Mp3Downloader.Core.Storage;
using Mp3Downloader.Core.ViewModels;
using Mp3Downloader.Views;
using Windows.Graphics;
using Windows.Storage.Pickers;

namespace Mp3Downloader;

/// <summary>The view: binds to <see cref="BatchViewModel"/>; owns only theme, window and picker plumbing.</summary>
public sealed partial class MainWindow : Window
{
    private readonly ISettingsStore _settings;
    private readonly bool _loading;
    private bool _closeAfterCancel;

    public MainWindow(BatchViewModel viewModel, ISettingsStore settings)
    {
        ViewModel = viewModel;
        _settings = settings;
        _loading = true;
        InitializeComponent();

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Tall;
        SizeAndCenter(720, 800);

        // RadioButtons doesn't report a selection made before the window shows, so the view model holds it.
        QualityButtons.SelectedIndex = ViewModel.Kbps switch { 128 => 0, 320 => 2, _ => 1 };
        ApplyTheme(settings.Load().Theme);
        Root.ActualThemeChanged += (_, _) => UpdateTitleBarButtons(); // Windows switched light/dark
        _loading = false;

        ViewModel.PropertyChanged += ViewModel_PropertyChanged;
        ViewModel.Items.CollectionChanged += Items_CollectionChanged;
        foreach (var item in ViewModel.Items) item.PropertyChanged += Item_PropertyChanged;
        ShowNotice(ViewModel.CurrentNotice);

        AppWindow.Closing += AppWindow_Closing;
        Closed += (_, _) =>
        {
            if (ViewModel.CancelCommand.CanExecute(null)) ViewModel.CancelCommand.Execute(null);
            ViewModel.Dispose(); // stops info loads and updates; kills yt-dlp
        };
    }

    public BatchViewModel ViewModel { get; }

    /// <summary>Where dialogs attach (XamlRoot and theme).</summary>
    public FrameworkElement DialogRoot => Root;

    // ---------- List ----------

    private void SongList_ContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
    {
        if (args.InRecycleQueue) return;
        if (args.ItemContainer.ContentTemplateRoot is SongRow row) row.Batch = ViewModel;
        AutomationProperties.SetName(args.ItemContainer, "Song");
    }

    private void Items_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        foreach (SongItemViewModel item in e.OldItems ?? Array.Empty<SongItemViewModel>())
            item.PropertyChanged -= Item_PropertyChanged;
        foreach (SongItemViewModel item in e.NewItems ?? Array.Empty<SongItemViewModel>())
            item.PropertyChanged += Item_PropertyChanged;
        UpdateClearFinished();
    }

    private void Item_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SongItemViewModel.State)) UpdateClearFinished();
        // A pasted duplicate highlights the row that already has it: make sure it's on screen.
        // Deferred: the cleared link box asks to stay in view on the next layout pass.
        if (e.PropertyName == nameof(SongItemViewModel.IsHighlighted) && sender is SongItemViewModel { IsHighlighted: true } row)
            DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => SongList.ScrollIntoView(row));
    }

    /// <summary>"Clear finished" only appears once something is saved.</summary>
    private void UpdateClearFinished() =>
        ClearFinishedButton.Visibility = ViewModel.Items.Any(i => i.State == SongState.Saved)
            ? Visibility.Visible
            : Visibility.Collapsed;

    // ---------- Quality / folder / checkbox ----------

    private void QualityButtons_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || e.AddedItems.FirstOrDefault() is not RadioButton { Tag: string tag }) return;
        var kbps = int.Parse(tag, System.Globalization.CultureInfo.InvariantCulture);
        ViewModel.Kbps = kbps;
        Remember(s => s with { Kbps = kbps });
    }

    private async void BrowseButton_Click(object sender, RoutedEventArgs e)
    {
        var picker = new FolderPicker { SuggestedStartLocation = PickerLocationId.MusicLibrary };
        picker.FileTypeFilter.Add("*");
        WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(this));
        var folder = await picker.PickSingleFolderAsync();
        if (folder is null || ViewModel.IsBusy) return;
        ViewModel.Folder = folder.Path;
        Remember(s => s with { Folder = folder.Path });
    }

    private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(BatchViewModel.CurrentNotice):
                ShowNotice(ViewModel.CurrentNotice);
                break;
            case nameof(BatchViewModel.OpenFolder):
                var open = ViewModel.OpenFolder;
                Remember(s => s with { OpenFolder = open });
                break;
        }
    }

    /// <summary>Saves a preference right away, as the app always has; a locked file just skips it.</summary>
    private void Remember(Func<AppSettings, AppSettings> change)
    {
        try
        {
            _settings.Save(change(_settings.Load()));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // a preference that can't be saved now is saved with the next download
        }
    }

    // ---------- Messages ----------

    private void ShowNotice(Notice? notice)
    {
        if (notice is null)
        {
            MessageBar.IsOpen = false;
            return;
        }
        MessageBar.Severity = notice.Kind switch
        {
            NoticeKind.Success => InfoBarSeverity.Success,
            NoticeKind.Warning => InfoBarSeverity.Warning,
            NoticeKind.Error => InfoBarSeverity.Error,
            _ => InfoBarSeverity.Informational,
        };
        MessageBar.Title = notice.Title;
        MessageBar.Message = notice.Text;
        if (notice.ActionText is { } text && notice.Action is { } action)
        {
            var button = new Button { Content = text };
            AutomationProperties.SetAutomationId(button, "MessageAction");
            button.Click += (_, _) => action();
            MessageBar.ActionButton = button;
        }
        else
        {
            MessageBar.ActionButton = null;
        }
        MessageBar.IsOpen = true;
    }

    private void MessageBar_Closed(InfoBar sender, InfoBarClosedEventArgs args)
    {
        // Closed by the user: forget it, so the same message can show again later.
        if (args.Reason == InfoBarCloseReason.CloseButton) ViewModel.CurrentNotice = null;
    }

    // ---------- Theme ----------

    private void ThemeItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not RadioMenuFlyoutItem { Tag: string theme }) return;
        ApplyTheme(theme);
        Remember(s => s with { Theme = theme });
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

    // ---------- Closing ----------

    /// <summary>
    /// Closing mid-download: hide at once, cancel, and close only after the queue has stopped,
    /// so yt-dlp is killed and its temp work folder deleted before the app exits.
    /// </summary>
    private async void AppWindow_Closing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        if (_closeAfterCancel || !ViewModel.IsBusy) return;
        args.Cancel = true;
        _closeAfterCancel = true;
        sender.Hide();
        ViewModel.CancelCommand.Execute(null);
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (ViewModel.IsBusy && DateTime.UtcNow < deadline) await Task.Delay(50);
        Close();
    }

    // ---------- x:Bind helpers ----------

    public static bool Not(bool value) => !value;

    public static bool Either(bool a, bool b) => a || b;

    public static Visibility VisibleIf(bool value) => value ? Visibility.Visible : Visibility.Collapsed;

    // ---------- Window size ----------

    private void SizeAndCenter(int width, int height)
    {
        var scale = GetDpiForWindow(WinRT.Interop.WindowNative.GetWindowHandle(this)) / 96.0;
        var size = new SizeInt32((int)(width * scale), (int)(height * scale));
        AppWindow.Resize(size);
        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.PreferredMinimumWidth = (int)(600 * scale);
            presenter.PreferredMinimumHeight = (int)(600 * scale);
        }
        var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        AppWindow.Move(new PointInt32(area.X + (area.Width - size.Width) / 2, area.Y + (area.Height - size.Height) / 2));
    }

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);
}
