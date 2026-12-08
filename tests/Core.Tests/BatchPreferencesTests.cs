using System.Globalization;
using Microsoft.Extensions.Time.Testing;
using Mp3Downloader.Core.Links;
using Mp3Downloader.Core.Storage;
using Mp3Downloader.Core.Testing;
using Mp3Downloader.Core.Tests.TestDoubles;
using Mp3Downloader.Core.ViewModels;
using Mp3Downloader.Core.YtDlp;
using Xunit;

namespace Mp3Downloader.Core.Tests;

/// <summary>Choices remembered at once, the finished-rows flag, the empty hint and the view's notices.</summary>
public sealed class BatchPreferencesTests : IDisposable
{
    private const string Id = "abcdefghijk";

    private readonly CultureInfo _savedCulture = CultureInfo.CurrentCulture;
    private readonly FakeYtDlp _yt = new();
    private readonly InMemorySettingsStore _settings =
        new(AppSettings.Default with { Kbps = 192, OpenFolder = false, Theme = "dark" });
    private readonly BatchViewModel _vm;

    public BatchPreferencesTests()
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
        _yt.Videos[Id] = new VideoInfo(Id, "Song", 100, "Chan", null);
        _vm = new BatchViewModel(_yt, new InMemoryHistory(), _settings, new FakeDialogs(), new FakeShell(),
            new ImmediateDispatcher(), new FakeTimeProvider(), _ => true);
    }

    public void Dispose()
    {
        _vm.Dispose();
        CultureInfo.CurrentCulture = _savedCulture;
    }

    private async Task<SongItemViewModel> LoadRowAsync()
    {
        var row = _vm.Items.Last();
        row.Url = YouTubeLinks.WatchUrl(Id);
        await _vm.OnUrlCommittedAsync(row);
        return row;
    }

    [Fact]
    public void Starting_up_reads_settings_without_writing_them()
    {
        Assert.Equal("dark", _vm.Theme);
        Assert.Equal(0, _settings.SaveCount);
    }

    [Fact]
    public void Changing_the_quality_saves_it_at_once_and_keeps_the_other_settings()
    {
        _vm.Kbps = 320;

        Assert.Equal(320, _settings.Current.Kbps);
        Assert.Equal("dark", _settings.Current.Theme);
    }

    [Fact]
    public void Changing_open_folder_saves_it_at_once()
    {
        _vm.OpenFolder = true;

        Assert.True(_settings.Current.OpenFolder);
    }

    [Fact]
    public void Changing_the_theme_saves_it_at_once()
    {
        _vm.Theme = "light";

        Assert.Equal("light", _settings.Current.Theme);
        Assert.Equal(192, _settings.Current.Kbps);
    }

    [Fact]
    public void Choosing_a_folder_sets_and_saves_it()
    {
        var dir = Path.Combine(Path.GetTempPath(), "ytmp3-pref");

        _vm.ChooseFolder(dir);

        Assert.Equal(dir, _vm.Folder);
        Assert.Equal(dir, _settings.Current.Folder);
    }

    [Fact]
    public void Typing_in_the_folder_box_saves_nothing_until_a_download()
    {
        _vm.Folder = @"C:\half typed";

        Assert.Equal(0, _settings.SaveCount);
    }

    [Fact]
    public void Typing_an_existing_folder_saves_nothing_until_it_is_committed()
    {
        _vm.Folder = @"C:\";
        _vm.Folder = Path.GetTempPath();

        Assert.Equal(0, _settings.SaveCount);
    }

    [Fact]
    public void Committing_an_existing_folder_saves_it()
    {
        _vm.Folder = Path.GetTempPath();

        _vm.CommitFolder();

        Assert.Equal(Path.GetTempPath(), _settings.Current.Folder);
        Assert.Equal(1, _settings.SaveCount);
    }

    [Fact]
    public void Committing_a_folder_that_does_not_exist_saves_nothing()
    {
        _vm.Folder = Path.Combine(Path.GetTempPath(), "ytmp3-missing-" + Guid.NewGuid().ToString("N"));

        _vm.CommitFolder();

        Assert.Equal(0, _settings.SaveCount);
    }

    [Fact]
    public void A_settings_file_that_cannot_be_read_is_never_overwritten_with_defaults()
    {
        _settings.Current = _settings.Current with { Folder = @"G:\Musics", OpenFolder = true };
        _settings.ReadError = new IOException("The file is in use.");

        _vm.Kbps = 320;
        _vm.Theme = "light";
        _vm.ChooseFolder(Path.GetTempPath());

        Assert.Equal(AppSettings.Default with { Folder = @"G:\Musics", OpenFolder = true, Theme = "dark" },
            _settings.Current);
        Assert.Equal(320, _vm.Kbps);
        Assert.Equal("light", _vm.Theme);
        Assert.Equal(Path.GetTempPath(), _vm.Folder);
    }

    [Theory]
    [InlineData(typeof(IOException))]
    [InlineData(typeof(UnauthorizedAccessException))]
    public void A_settings_file_that_cannot_be_written_keeps_the_choice_for_this_session(Type error)
    {
        _settings.SaveError = (Exception)Activator.CreateInstance(error)!;

        _vm.Kbps = 320;
        _vm.OpenFolder = true;
        _vm.Theme = "light";
        _vm.ChooseFolder(Path.GetTempPath());

        Assert.Equal(320, _vm.Kbps);
        Assert.True(_vm.OpenFolder);
        Assert.Equal("light", _vm.Theme);
    }

    [Fact]
    public async Task HasFinished_is_true_while_a_saved_row_is_in_the_list()
    {
        var row = await LoadRowAsync();
        Assert.False(_vm.HasFinished);

        row.State = SongState.Saved;
        Assert.True(_vm.HasFinished);

        _vm.ClearFinishedCommand.Execute(null);
        Assert.False(_vm.HasFinished);
    }

    [Fact]
    public async Task The_hint_shows_only_while_no_song_is_in_the_list()
    {
        Assert.Equal("Paste a link to start. Add up to 10 songs or pick from a playlist.", _vm.HintText);

        var row = await LoadRowAsync();
        Assert.Null(_vm.HintText);

        _vm.RemoveRowCommand.Execute(row);
        Assert.NotNull(_vm.HintText);
    }

    [Fact]
    public void Missing_yt_dlp_is_an_error_and_wins_over_missing_ffmpeg()
    {
        _vm.ReportMissingTools(ytDlpMissing: true, ffmpegMissing: true);

        Assert.Equal(NoticeKind.Error, _vm.CurrentNotice!.Kind);
        Assert.Equal("yt-dlp.exe is missing", _vm.CurrentNotice.Title);
        Assert.Equal("Put yt-dlp.exe in the same folder as this app, then restart it.", _vm.CurrentNotice.Text);
    }

    [Fact]
    public void Missing_ffmpeg_is_a_warning_with_how_to_install_it()
    {
        _vm.ReportMissingTools(ytDlpMissing: false, ffmpegMissing: true);

        Assert.Equal(NoticeKind.Warning, _vm.CurrentNotice!.Kind);
        Assert.Equal("ffmpeg isn't installed", _vm.CurrentNotice.Title);
        Assert.Contains("winget install Gyan.FFmpeg", _vm.CurrentNotice.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void No_missing_tools_shows_nothing()
    {
        _vm.ReportMissingTools(ytDlpMissing: false, ffmpegMissing: false);

        Assert.Null(_vm.CurrentNotice);
    }

    [Fact]
    public void Nothing_to_paste_says_what_to_do()
    {
        _vm.ReportNothingToPaste();

        Assert.Equal(NoticeKind.Info, _vm.CurrentNotice!.Kind);
        Assert.Equal("Nothing to paste", _vm.CurrentNotice.Title);
        Assert.Equal("Copy a YouTube link first, then select Paste.", _vm.CurrentNotice.Text);
    }
}
