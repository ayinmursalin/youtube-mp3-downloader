using System.Diagnostics.CodeAnalysis;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Mp3Downloader.Core.ViewModels;
using Mp3Downloader.Core.YtDlp;
using Mp3Downloader.Views;

namespace Mp3Downloader.Services;

/// <summary>ContentDialogs shown over the main window. Set <see cref="Root"/> once the window exists.</summary>
[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable",
    Justification = "One instance lives as long as the app; the semaphore has no wait handle to release (AvailableWaitHandle is never used).")]
public sealed class WinUiDialogs : IDialogs
{
    // WinUI allows one open ContentDialog per window; a second ShowAsync throws. Later ones wait their turn.
    private readonly SemaphoreSlim _oneAtATime = new(1, 1);

    public FrameworkElement? Root { get; set; }

    public async Task<ConflictChoice> AskReplaceAsync(IReadOnlyList<string> fileNames)
    {
        var content = fileNames.Count == 1
            ? $"{fileNames[0]} is already in this folder."
            : $"These files are already in this folder:\n{string.Join("\n", fileNames)}";
        var dialog = new ContentDialog
        {
            Title = fileNames.Count == 1 ? "Replace the existing file?" : "Replace the existing files?",
            Content = new ScrollViewer { Content = new TextBlock { Text = content, TextWrapping = TextWrapping.Wrap }, MaxHeight = 240 },
            PrimaryButtonText = "Replace",
            SecondaryButtonText = "Skip those",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close, // Enter never overwrites files
        };
        return await ShowAsync(dialog) switch
        {
            ContentDialogResult.Primary => ConflictChoice.Replace,
            ContentDialogResult.Secondary => ConflictChoice.Skip,
            _ => ConflictChoice.Cancel,
        };
    }

    public async Task<IReadOnlyList<PlaylistEntry>?> PickPlaylistSongsAsync(PlaylistPickerViewModel picker)
    {
        return await ShowAsync(new PlaylistPickerDialog(picker)) == ContentDialogResult.Primary ? picker.Selected : null;
    }

    public async Task<bool> ConfirmClearHistoryAsync()
    {
        var dialog = new ContentDialog
        {
            Title = "Clear download history?",
            Content = "Songs will no longer show when they were downloaded. Your MP3 files stay where they are.",
            PrimaryButtonText = "Clear history",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
        };
        return await ShowAsync(dialog) == ContentDialogResult.Primary;
    }

    /// <summary>Shows one dialog at a time, prepared when its turn comes (so it gets the current theme).</summary>
    private async Task<ContentDialogResult> ShowAsync(ContentDialog dialog)
    {
        await _oneAtATime.WaitAsync();
        try
        {
            return await Prepare(dialog).ShowAsync();
        }
        finally
        {
            _oneAtATime.Release();
        }
    }

    private ContentDialog Prepare(ContentDialog dialog)
    {
        var root = Root ?? throw new InvalidOperationException("Dialogs need the main window first.");
        dialog.XamlRoot = root.XamlRoot;
        dialog.RequestedTheme = root.ActualTheme; // follows the app's own theme choice
        dialog.Style ??= (Style)Application.Current.Resources["DefaultContentDialogStyle"];
        dialog.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("ms-appx:///AccentButtons.xaml") });
        return dialog;
    }
}
