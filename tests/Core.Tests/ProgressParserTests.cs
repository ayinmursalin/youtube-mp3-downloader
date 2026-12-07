using Mp3Downloader.Core.YtDlp;
using Xunit;

namespace Mp3Downloader.Core.Tests;

public class ProgressParserTests
{
    [Fact]
    public void Downloading_line_gives_percent_and_speed()
    {
        Assert.True(ProgressParser.TryParse("[prog] downloading|512|1024|NA|2048", out var p));
        Assert.Equal(50, p.Percent);
        Assert.Equal(2048, p.SpeedBytesPerSec);
        Assert.False(p.Converting);
    }

    [Fact]
    public void Estimate_is_used_when_total_is_unknown()
    {
        Assert.True(ProgressParser.TryParse("[prog] downloading|250|NA|1000|NA", out var p));
        Assert.Equal(25, p.Percent);
        Assert.Null(p.SpeedBytesPerSec);
    }

    [Fact]
    public void Finished_means_converting()
    {
        Assert.True(ProgressParser.TryParse("[prog] finished|1024|1024|NA|NA", out var p));
        Assert.True(p.Converting);
        Assert.Equal(100, p.Percent);
    }

    [Fact]
    public void File_line_gives_path()
    {
        Assert.True(ProgressParser.TryParseFile(@"[file] C:\x\audio.mp3", out var path));
        Assert.Equal(@"C:\x\audio.mp3", path);
    }

    [Theory]
    [InlineData("junk")]
    [InlineData("[prog] downloading|1")]
    [InlineData("[file] C:\\x\\audio.mp3")]
    [InlineData("")]
    public void Other_lines_are_not_progress(string line) =>
        Assert.False(ProgressParser.TryParse(line, out _));

    [Fact]
    public void Junk_is_not_a_file_line() =>
        Assert.False(ProgressParser.TryParseFile("[prog] finished|1|1|NA|NA", out _));
}
