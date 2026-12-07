using Mp3Downloader.Core.ViewModels;

namespace Mp3Downloader.Core.Tests.TestDoubles;

public sealed class FakeShell : IShell
{
    public List<string> Shown { get; } = [];

    public void ShowInFolder(string filePath) => Shown.Add(filePath);
}
