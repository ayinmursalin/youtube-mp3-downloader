namespace Mp3Downloader.Core.ViewModels;

/// <summary>Marshals work onto the UI thread; tests use an immediate implementation.</summary>
public interface IUiDispatcher
{
    void Post(Action action);
}
