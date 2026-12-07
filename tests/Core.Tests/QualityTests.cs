using Mp3Downloader.Core.Audio;
using Xunit;

namespace Mp3Downloader.Core.Tests;

public class QualityTests
{
    [Fact]
    public void All_is_ordered_low_medium_high() =>
        Assert.Equal(["Low", "Medium", "High"], Quality.All.Select(q => q.Label));

    [Fact]
    public void Default_is_medium_192_and_the_instance_in_All()
    {
        Assert.Equal(192, Quality.Default.Kbps);
        Assert.Same(Quality.All[1], Quality.Default);
    }

    [Fact]
    public void FromKbps_returns_matching_instance() =>
        Assert.Equal("High", Quality.FromKbps(320).Label);

    [Theory]
    [InlineData(999)]
    [InlineData(null)]
    public void FromKbps_returns_Default_for_unknown_or_null(int? kbps) =>
        Assert.Same(Quality.Default, Quality.FromKbps(kbps));

    [Fact]
    public void Hints_match_options() =>
        Assert.Equal(["Smaller file", "Good for most", "Best sound"], Quality.All.Select(q => q.Hint));
}
