using Xunit;

namespace Mp3Downloader.Core.Tests;

public class SmokeTests
{
    [Fact]
    public void Core_assembly_loads()
    {
        Assert.NotNull(typeof(Mp3Downloader.Core.AssemblyMarker).Assembly);
    }
}
