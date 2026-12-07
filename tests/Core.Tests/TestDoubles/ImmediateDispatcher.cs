using Mp3Downloader.Core.ViewModels;

namespace Mp3Downloader.Core.Tests.TestDoubles;

/// <summary>Runs posted actions synchronously on the calling thread.</summary>
public sealed class ImmediateDispatcher : IUiDispatcher
{
    public void Post(Action action) => action();
}
