using CoolSleep.Core;
using Xunit;

public class NowPlayingTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 14, 8, 0, 0, TimeSpan.Zero);

    private static NowPlaying Track(bool playing, double position = 30, double? duration = 200, double rate = 1) =>
        new("Song", "Artist", "Album", playing,
            duration is { } d ? TimeSpan.FromSeconds(d) : null,
            TimeSpan.FromSeconds(position), T0, rate);

    [Fact]
    public void PlayingTrackAdvancesFromReferenceTime() =>
        Assert.Equal(TimeSpan.FromSeconds(40), Track(true).Elapsed(T0.AddSeconds(10)));

    [Fact]
    public void PausedTrackStaysPut() =>
        Assert.Equal(TimeSpan.FromSeconds(30), Track(false).Elapsed(T0.AddSeconds(10)));

    [Fact]
    public void RateScalesAdvancement() =>
        Assert.Equal(TimeSpan.FromSeconds(50), Track(true, rate: 2).Elapsed(T0.AddSeconds(10)));

    [Fact]
    public void InvalidRateFallsBackToOne() =>
        Assert.Equal(TimeSpan.FromSeconds(40), Track(true, rate: double.NaN).Elapsed(T0.AddSeconds(10)));

    [Fact]
    public void ElapsedNeverPassesDuration() =>
        Assert.Equal(TimeSpan.FromSeconds(200), Track(true).Elapsed(T0.AddMinutes(10)));

    [Fact]
    public void ClockGoingBackwardsDoesNotRewind() =>
        Assert.Equal(TimeSpan.FromSeconds(30), Track(true).Elapsed(T0.AddSeconds(-5)));

    [Fact]
    public void ProgressIsRatioOfDuration() =>
        Assert.Equal(0.25, Track(true, position: 50).Progress(T0)!.Value, 3);

    [Fact]
    public void ProgressNeedsDuration() =>
        Assert.Null(Track(true, duration: null).Progress(T0));

    [Theory]
    [InlineData("A", "B", "A · B")]
    [InlineData("A", null, "A")]
    [InlineData(null, "B", "B")]
    [InlineData(" ", null, "")]
    public void DetailsJoinsArtistAndAlbum(string? artist, string? album, string expected) =>
        Assert.Equal(expected, new NowPlaying("T", artist, album, true, null, null, T0).Details);
}

public class TimeTextTests
{
    [Theory]
    [InlineData(0, "0:00")]
    [InlineData(65.9, "1:05")]
    [InlineData(3599, "59:59")]
    [InlineData(3600, "1:00:00")]
    [InlineData(4384, "1:13:04")]
    public void FormatsDurations(double seconds, string expected) =>
        Assert.Equal(expected, TimeText.Duration(TimeSpan.FromSeconds(seconds)));

    [Fact]
    public void UnknownDuration() => Assert.Equal("–:––", TimeText.Duration(null));

    [Fact]
    public void ClockIs24Hour() => Assert.Equal("07:05", TimeText.Clock(new DateTime(2026, 1, 1, 7, 5, 59)));

    [Fact]
    public void AfternoonClock() => Assert.Equal("23:40", TimeText.Clock(new DateTime(2026, 1, 1, 23, 40, 0)));
}

public class StringsTests
{
    private static readonly DateTime Monday = new(2026, 12, 14);

    [Fact]
    public void ChineseDate() => Assert.Equal("12月14日 星期一", AppLanguage.TraditionalChinese.Date(Monday));

    [Fact]
    public void EnglishDate() => Assert.Equal("Monday, December 14", AppLanguage.English.Date(Monday));

    [Fact]
    public void LooksUpText()
    {
        Assert.Equal("播放中", AppLanguage.TraditionalChinese.Text("playback.nowPlaying"));
        Assert.Equal("Now Playing", AppLanguage.English.Text("playback.nowPlaying"));
    }

    [Fact]
    public void EveryThemeHasText()
    {
        foreach (var theme in Enum.GetValues<ColorTheme>())
            Assert.NotEqual(theme.Key(), AppLanguage.English.Text(theme.Key()));
    }
}

public class SettingsTests
{
    [Fact]
    public void RoundTripsThroughDisk()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "settings.json");
        try
        {
            var settings = AppSettings.Load(path);
            settings.Language = AppLanguage.English;
            settings.Appearance = Appearance.Light;
            settings.Theme = ColorTheme.Amber;
            Assert.True(settings.Save());

            var loaded = AppSettings.Load(path);
            Assert.Equal(AppLanguage.English, loaded.Language);
            Assert.Equal(Appearance.Light, loaded.Appearance);
            Assert.Equal(ColorTheme.Amber, loaded.Theme);
            Assert.Contains("\"Amber\"", File.ReadAllText(path));
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(path)!, recursive: true);
        }
    }

    [Fact]
    public void CorruptFileFallsBackToDefaults()
    {
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, "{ not json");
            var settings = AppSettings.Load(path);
            Assert.Equal(ColorTheme.Mint, settings.Theme);
            Assert.Equal(Appearance.Dark, settings.Appearance);
        }
        finally
        {
            File.Delete(path);
        }
    }
}

public class LayoutTests
{
    [Fact]
    public void LargeWindowUsesMacSizes()
    {
        var layout = PlaybackLayout.For(1920, 1080);
        Assert.Equal(470, layout.Cover);
        Assert.Equal(70.5, layout.Spacing, 3);
        Assert.Equal(460, layout.DetailsWidth);
        Assert.Equal(108, layout.ClockSize);
    }

    [Fact]
    public void SmallWindowShrinksCover()
    {
        var layout = PlaybackLayout.For(800, 500);
        Assert.Equal(328, layout.Cover);
        Assert.True(layout.Width <= 800);
    }

    [Fact]
    public void FitScaleNeverEnlarges() => Assert.Equal(1, PlaybackLayout.FitScale(100, 100, 4000, 4000));

    [Fact]
    public void FitScaleShrinksToAvailableSpace() =>
        Assert.Equal(0.5, PlaybackLayout.FitScale(1000, 100, 540, 500), 3);
}
