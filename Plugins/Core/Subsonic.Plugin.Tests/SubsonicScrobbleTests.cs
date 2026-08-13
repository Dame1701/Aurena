// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Core.MediaLibrary;
using Aurena.Core.TypedIds;
using Aurena.Testing;

namespace Subsonic.Plugin.Tests;

// The scrobble decision that turned the old no-op endpoint real: which requests become a recorded play,
// and how the song maps onto the published event.
public sealed class SubsonicScrobbleTests
{
    private static readonly SourceId Source = SharedTestData.Source;
    private static readonly TrackId Track = TrackId.Generate();

    private static LibrarySong Song(string title = "Windowlicker", string artist = "Aphex Twin",
        string album = "Windowlicker EP", int durationSeconds = 360)
        => new("id", title, artist, "artistId", artist, album, "albumId", "/x.flac", 1999,
            durationSeconds, 1, 1, DateTime.UtcNow, [], null, 0);

    [Fact]
    public void BuildEvent_maps_the_song_and_parses_the_listen_time()
    {
        var e = SubsonicScrobble.BuildEvent(Song(), Source, Track, submission: null, timeMs: "1000");

        Assert.NotNull(e);
        Assert.Equal(Source, e!.SourceId);
        Assert.Equal(Track, e.TrackId);
        Assert.Equal("Windowlicker", e.TrackName);
        Assert.Equal("Aphex Twin", e.Artist);
        Assert.Equal("Windowlicker EP", e.Album);
        Assert.Equal(TimeSpan.FromSeconds(360), e.Duration);
        Assert.Equal(DateTimeOffset.FromUnixTimeMilliseconds(1000).UtcDateTime, e.PlayedAtUtc);
    }

    [Fact]
    public void BuildEvent_treats_a_missing_submission_flag_as_a_completed_play()
        => Assert.NotNull(SubsonicScrobble.BuildEvent(Song(), Source, Track, submission: null, timeMs: null));

    [Fact]
    public void BuildEvent_ignores_a_now_playing_notification()
        => Assert.Null(SubsonicScrobble.BuildEvent(Song(), Source, Track, submission: "false", timeMs: null));

    [Fact]
    public void BuildEvent_defaults_the_listen_time_to_now_when_absent()
    {
        var before = DateTime.UtcNow;
        var e = SubsonicScrobble.BuildEvent(Song(), Source, Track, submission: null, timeMs: null);
        Assert.NotNull(e);
        Assert.InRange(e!.PlayedAtUtc, before, DateTime.UtcNow);
    }

    [Fact]
    public void BuildEvent_maps_a_blank_album_to_null()
    {
        var e = SubsonicScrobble.BuildEvent(Song(album: ""), Source, Track, submission: null, timeMs: null);
        Assert.NotNull(e);
        Assert.Null(e!.Album);
    }
}
