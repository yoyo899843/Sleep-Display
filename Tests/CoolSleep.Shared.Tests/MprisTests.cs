using CoolSleep.Core;
using Xunit;

public class MprisTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 14, 8, 0, 0, TimeSpan.Zero);

    private static Dictionary<string, object> Player(string status, Dictionary<string, object> metadata, object? position = null)
    {
        var properties = new Dictionary<string, object> { ["PlaybackStatus"] = status, ["Metadata"] = metadata, ["Rate"] = 1.0 };
        if (position is not null) properties["Position"] = position;
        return properties;
    }

    [Fact]
    public void ParsesStandardMetadata()
    {
        var state = Mpris.Parse("org.mpris.MediaPlayer2.spotify", Player("Playing", new()
        {
            ["xesam:title"] = "Song",
            ["xesam:artist"] = new[] { "A", "B" },
            ["xesam:album"] = "Album",
            ["mpris:length"] = 215_000_000L,
            ["mpris:artUrl"] = "https://example.com/a.jpg",
        }, position: 12_500_000L), Now);

        var track = state.Track!;
        Assert.Equal("Song", track.Title);
        Assert.Equal("A, B", track.Artist);
        Assert.Equal("Album", track.Album);
        Assert.True(track.IsPlaying);
        Assert.Equal(TimeSpan.FromSeconds(215), track.Duration);
        Assert.Equal(TimeSpan.FromSeconds(12.5), track.Position);
        Assert.Equal("https://example.com/a.jpg", state.ArtUrl);
    }

    [Fact]
    public void AcceptsUnsignedLengthAndSingleArtist()
    {
        var track = Mpris.Parse("org.mpris.MediaPlayer2.vlc", Player("Paused", new()
        {
            ["xesam:title"] = "Song",
            ["xesam:artist"] = "Solo",
            ["mpris:length"] = 60_000_000UL,
        }), Now).Track!;

        Assert.False(track.IsPlaying);
        Assert.Equal("Solo", track.Artist);
        Assert.Equal(TimeSpan.FromMinutes(1), track.Duration);
        Assert.Null(track.Position);
    }

    [Fact]
    public void FallsBackToFileNameTitle()
    {
        var track = Mpris.Parse("org.mpris.MediaPlayer2.firefox", Player("Playing", new()
        {
            ["xesam:url"] = "file:///home/me/Music/My%20Song.flac",
        }), Now).Track!;

        Assert.Equal("My Song", track.Title);
    }

    [Fact]
    public void NoTitleMeansNoTrack() =>
        Assert.Null(Mpris.Parse("org.mpris.MediaPlayer2.x", Player("Playing", new()), Now).Track);

    [Fact]
    public void IgnoresPlayerctld()
    {
        Assert.False(Mpris.IsPlayerBusName("org.mpris.MediaPlayer2.playerctld"));
        Assert.True(Mpris.IsPlayerBusName("org.mpris.MediaPlayer2.spotify"));
        Assert.False(Mpris.IsPlayerBusName("org.freedesktop.Notifications"));
    }

    private static Mpris.PlayerState State(string name, bool? playing) =>
        new(name, playing is { } p ? new NowPlaying(name, null, null, p, null, null, Now) : null, null);

    [Fact]
    public void PrefersPlayingPlayer() =>
        Assert.Equal("b", Mpris.Choose(new[] { State("a", false), State("b", true) }, "a")!.BusName);

    [Fact]
    public void KeepsPreviousPlayerWhileItPlays() =>
        Assert.Equal("b", Mpris.Choose(new[] { State("a", true), State("b", true) }, "b")!.BusName);

    [Fact]
    public void FallsBackToPausedPreviousPlayer() =>
        Assert.Equal("b", Mpris.Choose(new[] { State("a", false), State("b", false) }, "b")!.BusName);

    [Fact]
    public void NothingToShow() =>
        Assert.Null(Mpris.Choose(new[] { State("a", null) }, null));
}
