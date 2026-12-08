using System.Collections.Specialized;
using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.UI;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Mp3Downloader.Core.ViewModels;
using Mp3Downloader.Views;
using Windows.Graphics;
using Windows.Storage.Pickers;

namespace Mp3Downloader;

/// <summary>The view: binds to <see cref="BatchViewModel"/>; owns only theme, window and picker plumbing.</summary>
public sealed partial class MainWindow : Window
{
    private const int WidthDip = 720;
    private const int MinHeightDip = 480;

    private bool _closeAfterCancel;

    public MainWindow(BatchViewModel viewModel)
    {
        ViewModel = viewModel;
        InitializeComponent();

        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico"));
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Tall;
        SizeAndCenter(WidthDip, 600); // the height then follows the list (see FitHeightToList)

        // RadioButtons doesn't report a selection made before the window shows, so the view model holds it.
        QualityButtons.SelectedIndex = ViewModel.Kbps switch { 128 => 0, 320 => 2, _ => 1 };
        ApplyTheme(ViewModel.Theme);
        Root.ActualThemeChanged += (_, _) => UpdateTitleBarButtons(); // Windows switched light/dark

        ViewModel.PropertyChanged += ViewModel_PropertyChanged;
        ViewModel.Items.CollectionChanged += Items_CollectionChanged;
        foreach (var item in ViewModel.Items) item.PropertyChanged += Item_PropertyChanged;
        ShowNotice(ViewModel.CurrentNotice);

        Root.Loaded += (_, _) => WatchListHeight();
        AppWindow.Changed += AppWindow_Changed;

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
        if (_watchedContainers.Add(args.ItemContainer)) args.ItemContainer.SizeChanged += (_, _) => QueueFit();
    }

    private void Items_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        foreach (SongItemViewModel item in e.OldItems ?? Array.Empty<SongItemViewModel>())
            item.PropertyChanged -= Item_PropertyChanged;
        foreach (SongItemViewModel item in e.NewItems ?? Array.Empty<SongItemViewModel>())
            item.PropertyChanged += Item_PropertyChanged;
        QueueFit();
    }

    private void Item_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        // A pasted duplicate highlights the row that already has it: make sure it's on screen.
        // Deferred: the cleared link box asks to stay in view on the next layout pass.
        if (e.PropertyName == nameof(SongItemViewModel.IsHighlighted) && sender is SongItemViewModel { IsHighlighted: true } row)
            DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () => SongList.ScrollIntoView(row));
    }

    // ---------- Quality / folder / checkbox ----------

    private void QualityButtons_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (e.AddedItems.FirstOrDefault() is RadioButton { Tag: string tag })
            ViewModel.Kbps = int.Parse(tag, System.Globalization.CultureInfo.InvariantCulture);
    }

    private async void BrowseButton_Click(object sender, RoutedEventArgs e)
    {
        var picker = new FolderPicker { SuggestedStartLocation = PickerLocationId.MusicLibrary };
        picker.FileTypeFilter.Add("*");
        WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(this));
        var folder = await picker.PickSingleFolderAsync();
        if (folder is null || ViewModel.IsBusy) return;
        ViewModel.ChooseFolder(folder.Path);
    }

    // A typed folder is remembered when the box loses focus or gets Enter, not on every keystroke.
    private void FolderBox_LostFocus(object sender, RoutedEventArgs e) => ViewModel.CommitFolder();

    private void FolderBox_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != Windows.System.VirtualKey.Enter) return;
        e.Handled = true;
        ViewModel.CommitFolder();
    }

    private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(BatchViewModel.CurrentNotice):
                ShowNotice(ViewModel.CurrentNotice);
                break;
            case nameof(BatchViewModel.Theme):
                ApplyTheme(ViewModel.Theme);
                break;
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
        if (sender is RadioMenuFlyoutItem { Tag: string theme }) ViewModel.Theme = theme; // applied via PropertyChanged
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

    private readonly HashSet<SelectorItem> _watchedContainers = [];
    private ScrollViewer? _listScroller;
    private bool _fitQueued;
    private bool _fitToList = true;   // until the user resizes the window themselves
    private bool _centerOnFit = true; // the first fit also centres the window
    private SizeInt32 _lastFitSize;

    /// <summary>Re-fits whenever a row changes size, rows come and go, or the list's space changes (notices).</summary>
    private void WatchListHeight()
    {
        _listScroller = FindChild<ScrollViewer>(SongList);
        if (_listScroller is null) return;
        _listScroller.RegisterPropertyChangedCallback(ScrollViewer.ViewportHeightProperty, (_, _) => QueueFit());
        QueueFit();
    }

    /// <summary>Height the rows need (the scroll extent never reports less than the visible space).</summary>
    private double ListContentHeight()
    {
        double sum = 0;
        var realized = 0;
        for (var i = 0; i < ViewModel.Items.Count; i++)
        {
            if (SongList.ContainerFromIndex(i) is FrameworkElement row)
            {
                sum += row.ActualHeight;
                realized++;
            }
        }
        if (realized > 0 && realized < ViewModel.Items.Count)
            sum += (ViewModel.Items.Count - realized) * (sum / realized); // rows not laid out yet: assume average
        return sum + SongList.Padding.Top + SongList.Padding.Bottom;
    }

    private void QueueFit()
    {
        if (_fitQueued || !_fitToList) return;
        _fitQueued = true;
        DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
        {
            _fitQueued = false;
            FitHeightToList();
        });
    }

    /// <summary>
    /// The window is as tall as its songs need: no empty space under one row, and it grows with
    /// each song until the screen is full, after which the list scrolls.
    /// </summary>
    private void FitHeightToList()
    {
        if (!_fitToList || _listScroller is null || Root.XamlRoot is null) return;
        if (AppWindow.Presenter is OverlappedPresenter { State: not OverlappedPresenterState.Restored }) return;

        var slackDip = _listScroller.ViewportHeight - ListContentHeight(); // > 0: empty space under the rows
        var scale = Root.XamlRoot.RasterizationScale;
        var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Nearest).WorkArea;
        var current = AppWindow.Size;
        var height = Math.Clamp(current.Height - (int)Math.Round(slackDip * scale),
            (int)(MinHeightDip * scale), (int)(area.Height * 0.92));
        if (Math.Abs(height - current.Height) > 1)
        {
            _lastFitSize = new SizeInt32(current.Width, height);
            AppWindow.Resize(_lastFitSize);
        }

        var pos = AppWindow.Position;
        var top = _centerOnFit
            ? area.Y + (area.Height - height) / 2
            : Math.Min(pos.Y, area.Y + area.Height - height); // keep the bottom on screen
        _centerOnFit = false;
        if (top != pos.Y) AppWindow.Move(new PointInt32(pos.X, Math.Max(area.Y, top)));
    }

    private void AppWindow_Changed(AppWindow sender, AppWindowChangedEventArgs args)
    {
        // A size we didn't set means the user resized the window: leave the height to them from now on.
        if (args.DidSizeChange && _listScroller is not null && sender.Size.Height != _lastFitSize.Height
            && sender.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Restored })
            _fitToList = false;
    }

    private static T? FindChild<T>(DependencyObject parent) where T : DependencyObject
    {
        for (var i = 0; i < Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(parent, i);
            if (child is T found) return found;
            if (FindChild<T>(child) is { } deeper) return deeper;
        }
        return null;
    }

    private void SizeAndCenter(int width, int height)
    {
        var scale = GetDpiForWindow(WinRT.Interop.WindowNative.GetWindowHandle(this)) / 96.0;
        var size = new SizeInt32((int)(width * scale), (int)(height * scale));
        AppWindow.Resize(size);
        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.PreferredMinimumWidth = (int)(600 * scale);
            presenter.PreferredMinimumHeight = (int)(MinHeightDip * scale);
        }
        var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        AppWindow.Move(new PointInt32(area.X + (area.Width - size.Width) / 2, area.Y + (area.Height - size.Height) / 2));
    }

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);
}
