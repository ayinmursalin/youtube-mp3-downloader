using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Mp3Downloader.Core.ViewModels;
using Mp3Downloader.Core.YtDlp;
using Mp3Downloader.Views;

namespace Mp3Downloader.Services;

/// <summary>ContentDialogs shown over the main window. Set <see cref="Root"/> once the window exists.</summary>
public sealed class WinUiDialogs : IDialogs
{
    public FrameworkElement? Root { get; set; }

    public async Task<ConflictChoice> AskReplaceAsync(IReadOnlyList<string> fileNames)
    {
        var content = fileNames.Count == 1
            ? $"{fileNames[0]} is already in this folder."
            : $"These files are already in this folder:\n{string.Join("\n", fileNames)}";
        var dialog = Prepare(new ContentDialog
        {
            Title = fileNames.Count == 1 ? "Replace the existing file?" : "Replace the existing files?",
            Content = new ScrollViewer { Content = new TextBlock { Text = content, TextWrapping = TextWrapping.Wrap }, MaxHeight = 240 },
            PrimaryButtonText = "Replace",
            SecondaryButtonText = "Skip those",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close, // Enter never overwrites files
        });
        return await dialog.ShowAsync() switch
        {
            ContentDialogResult.Primary => ConflictChoice.Replace,
            ContentDialogResult.Secondary => ConflictChoice.Skip,
            _ => ConflictChoice.Cancel,
        };
    }

    public async Task<IReadOnlyList<PlaylistEntry>?> PickPlaylistSongsAsync(PlaylistPickerViewModel picker)
    {
        var dialog = Prepare(new PlaylistPickerDialog(picker));
        return await dialog.ShowAsync() == ContentDialogResult.Primary ? picker.Selected : null;
    }

    public async Task<bool> ConfirmClearHistoryAsync()
    {
        var dialog = Prepare(new ContentDialog
        {
            Title = "Clear download history?",
            Content = "Songs will no longer show when they were downloaded. Your MP3 files stay where they are.",
            PrimaryButtonText = "Clear history",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
        });
        return await dialog.ShowAsync() == ContentDialogResult.Primary;
    }

    private T Prepare<T>(T dialog) where T : ContentDialog
    {
        var root = Root ?? throw new InvalidOperationException("Dialogs need the main window first.");
        dialog.XamlRoot = root.XamlRoot;
        dialog.RequestedTheme = root.ActualTheme; // follows the app's own theme choice
        dialog.Style ??= (Style)Application.Current.Resources["DefaultContentDialogStyle"];
        dialog.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("ms-appx:///AccentButtons.xaml") });
        return dialog;
    }
}
