using Mp3Downloader.Core.Naming;
using Xunit;

namespace Mp3Downloader.Core.Tests;

public class FileNamesTests
{
    [Fact]
    public void Sanitize_replaces_invalid_characters() =>
        Assert.Equal("a_b__c_d_e_f_g_h_i", FileNames.Sanitize("a<b>:c\"d/e\\f|g?h*i"));

    [Fact]
    public void Sanitize_replaces_control_characters() =>
        Assert.Equal("a_b", FileNames.Sanitize("a\tb"));

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("...")]
    public void Sanitize_empty_becomes_audio(string name) =>
        Assert.Equal("audio", FileNames.Sanitize(name));

    [Theory]
    [InlineData("CON", "CON_")]
    [InlineData("con", "con_")]
    [InlineData("NUL", "NUL_")]
    [InlineData("COM1", "COM1_")]
    [InlineData("LPT9", "LPT9_")]
    [InlineData("AUX.txt", "AUX_.txt")]
    [InlineData("CONSOLE", "CONSOLE")]
    [InlineData("COM0", "COM0")]
    public void Sanitize_avoids_reserved_names(string name, string expected) =>
        Assert.Equal(expected, FileNames.Sanitize(name));

    [Fact]
    public void Sanitize_trims_trailing_dots_and_spaces() =>
        Assert.Equal("Song", FileNames.Sanitize("  Song. . "));

    [Fact]
    public void Sanitize_limits_length_to_180() =>
        Assert.Equal(180, FileNames.Sanitize(new string('a', 300)).Length);

    [Fact]
    public void Sanitize_retrims_after_truncation() =>
        Assert.Equal(new string('a', 179), FileNames.Sanitize(new string('a', 179) + ". b"));
}
