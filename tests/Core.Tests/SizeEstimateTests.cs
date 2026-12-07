using System.Globalization;
using Mp3Downloader.Core.Audio;
using Xunit;

namespace Mp3Downloader.Core.Tests;

public class SizeEstimateTests
{
    private static readonly CultureInfo En = CultureInfo.GetCultureInfo("en-US");

    [Fact]
    public void Bytes_is_seconds_times_kbps_times_125() =>
        Assert.Equal(456000L, SizeEstimate.Bytes(19, 192));

    [Fact]
    public void Format_uses_KB_below_one_MiB() =>
        Assert.Equal("445 KB", SizeEstimate.Format(19, 192, En));

    [Fact]
    public void Format_uses_MiB_with_one_decimal() =>
        Assert.Equal("5.2 MB", SizeEstimate.Format(342, 128, En));

    [Fact]
    public void Format_honors_culture() =>
        Assert.Equal("5,2 MB", SizeEstimate.Format(342, 128, CultureInfo.GetCultureInfo("de-DE")));
}
