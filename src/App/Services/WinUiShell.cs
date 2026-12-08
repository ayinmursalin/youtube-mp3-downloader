using System.Diagnostics;
using Mp3Downloader.Core.ViewModels;

namespace Mp3Downloader.Services;

public sealed class WinUiShell : IShell
{
    /// <summary>Opens File Explorer with the file highlighted.</summary>
    public void ShowInFolder(string filePath)
    {
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{filePath}\"") { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            // not important enough to show an error
        }
    }
}
