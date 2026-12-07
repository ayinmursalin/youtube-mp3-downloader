using Mp3Downloader.Core.Naming;
using Xunit;

namespace Mp3Downloader.Core.Tests;

public class TitleCleanerTests
{
    [Theory]
    [InlineData("DENNY CAKNAN FEAT. ERI PRAS - PACOBANING URIP | DC.CONGYENG (OFFICIAL LIVE MUSIC VIDEO) | DC MUSIK", "Denny Caknan feat. Eri Pras - Pacobaning Urip")]
    [InlineData("Denny Caknan - Kalah Bersaing (Official Music Video)", "Denny Caknan - Kalah Bersaing")]
    [InlineData("NDX AKA - KIMCIL KEPOLEN [LYRICS]", "Ndx Aka - Kimcil Kepolen")]
    [InlineData("NDX AKA - Kimcil Kepolen [Lyrics]", "NDX AKA - Kimcil Kepolen")]
    [InlineData("Artist - Song (feat. Someone) (Acoustic Version)", "Artist - Song (feat. Someone) (Acoustic Version)")]
    [InlineData("ARTIST FT. OTHER - SONG [HD] [4K]", "Artist ft. Other - Song")]
    [InlineData("Song   -   Title  |  ", "Song - Title")]
    [InlineData("(Official Video)", "")]
    [InlineData("A - B (Live)", "A - B")]
    [InlineData("A - B (MV)", "A - B")]
    [InlineData("A - B (Lyric Video)", "A - B")]
    [InlineData("A - B (Visualizer)", "A - B")]
    [InlineData("A - B (Official Audio)", "A - B")]
    [InlineData("A - B (Music Video)", "A - B")]
    [InlineData("A - B [official video]", "A - B")]
    [InlineData("A - B (Live at Wembley)", "A - B (Live at Wembley)")]
    [InlineData("1234 - 5678", "1234 - 5678")]
    [InlineData("ARTIST - SONG (ACOUSTIC VERSION)", "Artist - Song (Acoustic Version)")]
    [InlineData("ARTIST - SONG (FEAT. OTHER)", "Artist - Song (feat. Other)")]
    [InlineData("ARTIST - \"HELLO\"", "Artist - \"Hello\"")]
    [InlineData("Artist - Song (Official Live Video)", "Artist - Song (Official Live Video)")]
    public void Clean_produces_expected_name(string raw, string expected) =>
        Assert.Equal(expected, TitleCleaner.Clean(raw));

    [Theory]
    [InlineData("Denny Caknan feat. Eri Pras - Pacobaning Urip", "Denny Caknan feat. Eri Pras", "Pacobaning Urip")]
    [InlineData("Denny Caknan – Pacobaning Urip", "Denny Caknan", "Pacobaning Urip")]
    [InlineData("Denny Caknan — Pacobaning Urip", "Denny Caknan", "Pacobaning Urip")]
    [InlineData("A - B - C", "A", "B - C")]
    [InlineData("A – B - C", "A", "B - C")]
    public void Split_uses_first_dash_separator(string name, string artist, string title) =>
        Assert.Equal(new TrackName(artist, title), TitleCleaner.Split(name, "DC. PRODUCTION"));

    [Fact]
    public void Split_without_separator_uses_channel_as_artist() =>
        Assert.Equal(new TrackName("DC. PRODUCTION", "Pacobaning Urip"), TitleCleaner.Split("Pacobaning Urip", "DC. PRODUCTION"));

    [Fact]
    public void Split_without_separator_or_channel_has_empty_artist() =>
        Assert.Equal(new TrackName("", "Song"), TitleCleaner.Split("Song", null));
}
