using System.ComponentModel;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Mp3Downloader.Core.Links;
using Mp3Downloader.Core.ViewModels;
using Windows.ApplicationModel.DataTransfer;

namespace Mp3Downloader.Views;

/// <summary>One song in the list. Commits a link on Paste, Enter, or a short pause after typing one.</summary>
public sealed partial class SongRow : UserControl
{
    public static readonly DependencyProperty ItemProperty = DependencyProperty.Register(
        nameof(Item), typeof(SongItemViewModel), typeof(SongRow), new PropertyMetadata(null, OnItemChanged));

    public static readonly DependencyProperty BatchProperty = DependencyProperty.Register(
        nameof(Batch), typeof(BatchViewModel), typeof(SongRow), new PropertyMetadata(null, OnBatchChanged));

    private readonly DispatcherQueueTimer _typingPause;

    public SongRow()
    {
        InitializeComponent();
        _typingPause = DispatcherQueue.CreateTimer();
        _typingPause.Interval = TimeSpan.FromMilliseconds(600);
        _typingPause.IsRepeating = false;
        _typingPause.Tick += (_, _) => Commit();
    }

    public SongItemViewModel? Item
    {
        get => (SongItemViewModel?)GetValue(ItemProperty);
        set => SetValue(ItemProperty, value);
    }

    /// <summary>The list this row belongs to (commands and the busy lock).</summary>
    public BatchViewModel? Batch
    {
        get => (BatchViewModel?)GetValue(BatchProperty);
        set => SetValue(BatchProperty, value);
    }

    // ---------- Link commits ----------

    private void UrlBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        // Text set from the view model (cleared, playlist anchor) already matches Item.Url: not a user edit.
        if (Item is not { } item || UrlBox.Text == item.Url) return;
        item.Url = UrlBox.Text;
        _typingPause.Stop();
        if (YouTubeLinks.Parse(UrlBox.Text).Kind != LinkKind.Invalid) _typingPause.Start();
    }

    private void UrlBox_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != Windows.System.VirtualKey.Enter) return;
        e.Handled = true;
        Commit();
    }

    private async void PasteButton_Click(object sender, RoutedEventArgs e)
    {
        if (Item is not { State: not SongState.Loading } item) return;
        string text;
        try
        {
            var content = Clipboard.GetContent();
            text = content.Contains(StandardDataFormats.Text) ? (await content.GetTextAsync()).Trim() : "";
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
        {
            text = ""; // clipboard busy or unreadable
        }
        if (text.Length == 0)
        {
            Batch?.ReportNothingToPaste();
            return;
        }
        if (!ReferenceEquals(item, Item) || item.State == SongState.Loading) return;
        item.Url = text;
        Commit();
    }

    private async void Commit()
    {
        _typingPause.Stop();
        // The batch locks rows while it downloads; the view model doesn't check that itself.
        if (Item is not { } item || Batch is not { IsBusy: false } batch) return;
        if (string.IsNullOrWhiteSpace(item.Url) || item.State == SongState.Loading) return;
        try
        {
            await batch.OnUrlCommittedAsync(item); // reports its own failures on the row
        }
        catch (Exception ex)
        {
            // Never let a commit take the app down; the row keeps whatever state it reached.
            System.Diagnostics.Debug.WriteLine($"Link commit failed: {ex}");
        }
    }

    // ---------- Visual states ----------

    private static void OnItemChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var row = (SongRow)d;
        row._typingPause.Stop();
        if (e.OldValue is SongItemViewModel old) old.PropertyChanged -= row.Item_PropertyChanged;
        if (e.NewValue is SongItemViewModel item) item.PropertyChanged += row.Item_PropertyChanged;
        row.UpdateStates(useTransitions: false);
        row.RefreshPlaylistCommand();
    }

    private static void OnBatchChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) =>
        ((SongRow)d).RefreshPlaylistCommand();

    /// <summary>The playlist command can run only once the row knows its playlist; tell the link.</summary>
    private void RefreshPlaylistCommand() => Batch?.ChoosePlaylistSongsCommand.NotifyCanExecuteChanged();

    private void Item_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SongItemViewModel.PlaylistId)) RefreshPlaylistCommand();
        if (e.PropertyName is nameof(SongItemViewModel.State) or nameof(SongItemViewModel.HasNameConflict)
            or nameof(SongItemViewModel.IsHighlighted))
            UpdateStates(useTransitions: true);
        if (e.PropertyName == nameof(SongItemViewModel.State) && Item?.State == SongState.Ready && HasFocusInside())
            DispatcherQueue.TryEnqueue(() => FileNameBox.Focus(FocusState.Programmatic)); // the link box just went away
    }

    private void UpdateStates(bool useTransitions)
    {
        var item = Item;
        var status = item?.State switch
        {
            SongState.Waiting or SongState.Downloading or SongState.Converting => "StatusActive",
            SongState.Saved => "StatusDone",
            SongState.LoadFailed or SongState.Failed => "StatusProblem",
            _ => "StatusQuiet",
        };
        VisualStateManager.GoToState(this, status, useTransitions);
        VisualStateManager.GoToState(this, item?.HasNameConflict == true ? "Conflict" : "NoConflict", useTransitions);
        VisualStateManager.GoToState(this, item?.IsHighlighted == true ? "Highlighted" : "NotHighlighted", useTransitions);
    }

    private bool HasFocusInside()
    {
        if (XamlRoot is null || FocusManager.GetFocusedElement(XamlRoot) is not DependencyObject focused) return false;
        for (var node = focused; node is not null; node = VisualTreeHelper.GetParent(node))
            if (ReferenceEquals(node, this)) return true;
        return false;
    }

    // ---------- x:Bind helpers ----------

    public static bool Not(bool value) => !value;

    public static Visibility VisibleIfText(string? text) =>
        string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;

    private static bool IsLinkState(SongState state) => state is SongState.Empty or SongState.Loading or SongState.LoadFailed;

    public static Visibility LinkMode(SongState state) => IsLinkState(state) ? Visibility.Visible : Visibility.Collapsed;

    public static Visibility SongMode(SongState state) => IsLinkState(state) ? Visibility.Collapsed : Visibility.Visible;

    public static bool IsLoading(SongState state) => state == SongState.Loading;

    /// <summary>A row that is loading (or waiting its turn to load) keeps its link until it's done.</summary>
    public static bool CanPaste(bool busy, SongState state) => !busy && state != SongState.Loading;

    public static Visibility PlaceholderVisible(SongState state) =>
        state == SongState.Loading ? Visibility.Collapsed : Visibility.Visible;

    public static bool IsConverting(SongState state) => state == SongState.Converting;

    public static Visibility IsTransferring(SongState state) =>
        state is SongState.Downloading or SongState.Converting ? Visibility.Visible : Visibility.Collapsed;

    public static bool CanEditName(bool busy, SongState state) => !busy && state != SongState.Saved;

    public static Visibility PlaylistLinkVisible(string? playlistId, SongState state) =>
        playlistId is not null && !IsLinkState(state) ? Visibility.Visible : Visibility.Collapsed;

    public static string StatusGlyph(SongState state) => state switch
    {
        SongState.Saved => "",                          // check mark
        SongState.Failed or SongState.LoadFailed => "", // error
        SongState.Cancelled => "",                     // cancel
        _ => "",
    };

    public static Visibility StatusIconVisible(SongState state) => VisibleIfText(StatusGlyph(state));

    /// <summary>Remote thumbnail for an Image element; null shows the music-note placeholder underneath.</summary>
    public static ImageSource? Thumbnail(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp)
            ? new BitmapImage(uri) { DecodePixelWidth = 192, DecodePixelType = DecodePixelType.Logical }
            : null;
}
