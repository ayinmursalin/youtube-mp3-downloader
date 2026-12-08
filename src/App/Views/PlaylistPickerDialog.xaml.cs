using System.Globalization;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Mp3Downloader.Core.ViewModels;

namespace Mp3Downloader.Views;

/// <summary>Modal, so the picker's free-slot count can't go stale while it is open.</summary>
public sealed partial class PlaylistPickerDialog : ContentDialog
{
    public PlaylistPickerDialog(PlaylistPickerViewModel viewModel)
    {
        ViewModel = viewModel;
        InitializeComponent();
    }

    public PlaylistPickerViewModel ViewModel { get; }

    protected override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        // The dialog restyles its default button, so a style setter can't carry the ID; set it on the part.
        if (GetTemplateChild("PrimaryButton") is Button confirm)
            AutomationProperties.SetAutomationId(confirm, "PickerConfirm");
    }

    public static string FormatDuration(double? seconds)
    {
        if (seconds is not double s) return "";
        var t = TimeSpan.FromSeconds(s);
        return t.TotalHours >= 1
            ? t.ToString(@"h\:mm\:ss", CultureInfo.CurrentCulture)
            : t.ToString(@"m\:ss", CultureInfo.CurrentCulture);
    }
}
