using Microsoft.UI.Dispatching;
using Mp3Downloader.Core.ViewModels;

namespace Mp3Downloader.Services;

/// <summary>Runs view-model updates on the UI thread (inline when already on it).</summary>
public sealed class DispatcherQueueDispatcher(DispatcherQueue queue) : IUiDispatcher
{
    public void Post(Action action)
    {
        if (queue.HasThreadAccess) action();
        else queue.TryEnqueue(() => action());
    }
}
