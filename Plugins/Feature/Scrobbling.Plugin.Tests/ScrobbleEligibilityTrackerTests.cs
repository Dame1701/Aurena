// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.Abstractions;
using Aurena.Core.Events;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Aurena.Testing;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Scrobbling.Plugin.Scrobbling;
using Scrobbling.Plugin.Settings;

namespace Scrobbling.Plugin.Tests;

public sealed class ScrobbleEligibilityTrackerTests
{
    private static readonly DateTime Start = new(2026, 8, 13, 10, 0, 0, DateTimeKind.Utc);
    private static readonly TimeSpan SixMinutes = TimeSpan.FromMinutes(6);

    private readonly SyncBus _bus = new();
    private readonly FixedTimeProvider _clock = new(Start);
    private readonly FakeScrobbleQueue _queue = new();

    private ScrobbleEligibilityTracker StartTracker(bool enabled = true, string? token = "tok")
    {
        var config = new ScrobbleConfigState(new ScrobblingSettings { ListenBrainzEnabled = enabled, ListenBrainzToken = token });
        var tracker = new ScrobbleEligibilityTracker(
            _bus, _queue, config, _clock, NullLogger<ScrobbleEligibilityTracker>.Instance);
        tracker.StartAsync(CancellationToken.None).GetAwaiter().GetResult();
        return tracker;
    }

    private static ITrack Track(string name = "Windowlicker", TimeSpan? duration = null)
        => SharedTestData.Track(name: name, duration: duration ?? SixMinutes);

    // A track becoming current, as AudioPlayService announces it: a TrackChangedEvent carrying the collection
    // the index points into. Fires for a fresh load, a skip and a natural advance alike.
    private void PlayTrack(ITrack track, string artist = "Aphex Twin", string album = "Windowlicker EP")
    {
        var snapshot = TrackCollectionSnapshot.From(
            SharedTestData.Album(name: album, artist: artist, tracks: [track]));
        _bus.Publish(new TrackChangedEvent(0, snapshot));
    }

    private void ReportPosition(ITrack track, float percent, TimeSpan? duration = null)
        => _bus.Publish(new MediaEngineTrackPositionChangedEvent(track.Id, percent, duration ?? SixMinutes));

    // A track that reports its own artist/album per row (IDescribedTrack) — as a playlist/queue row does —
    // rather than leaving them to a collection-level artist.
    private static ITrack DescribedTrack(string name, string artist, string album, TimeSpan? duration = null)
    {
        var track = Substitute.For<ITrack, IDescribedTrack>();
        track.Id.Returns(TrackId.Generate());
        track.Name.Returns(name);
        track.Duration.Returns(duration ?? SixMinutes);
        track.FilePath.Returns("/x.flac");
        ((IDescribedTrack)track).ArtistName.Returns(artist);
        ((IDescribedTrack)track).AlbumName.Returns(album);
        return track;
    }

    [Fact]
    public void Enqueues_one_listen_once_the_track_passes_the_threshold()
    {
        StartTracker();
        var track = Track();

        PlayTrack(track);
        ReportPosition(track, 49f); // just short of the 3-minute half-way mark
        Assert.Empty(_queue.Enqueued);

        ReportPosition(track, 50f); // reaches the threshold

        var listen = Assert.Single(_queue.Enqueued);
        Assert.Equal("Windowlicker", listen.TrackName);
        Assert.Equal("Aphex Twin", listen.ArtistName);
        Assert.Equal("Windowlicker EP", listen.ReleaseName);
        Assert.Equal(SixMinutes, listen.Duration);
        Assert.Equal(Start, listen.ListenedAtUtc); // start time, not the moment it became eligible
    }

    [Fact]
    public void Does_not_enqueue_a_track_skipped_before_the_threshold()
    {
        StartTracker();
        var first = Track("First");

        PlayTrack(first);
        ReportPosition(first, 40f); // 2:24 of 6:00 — under half
        PlayTrack(Track("Second")); // skipped on

        Assert.Empty(_queue.Enqueued);
    }

    [Fact]
    public void Enqueues_again_when_the_same_track_is_repeated()
    {
        StartTracker();
        var track = Track();

        PlayTrack(track);
        ReportPosition(track, 50f);

        _clock.UtcNow = Start.AddMinutes(6); // the repeat starts six minutes later
        PlayTrack(track); // repeat-one restarts the same track
        ReportPosition(track, 50f);

        Assert.Equal(2, _queue.Enqueued.Count);
        Assert.Equal(Start, _queue.Enqueued[0].ListenedAtUtc);
        Assert.Equal(Start.AddMinutes(6), _queue.Enqueued[1].ListenedAtUtc);
    }

    [Fact]
    public void Enqueues_only_once_despite_further_position_reports()
    {
        StartTracker();
        var track = Track();

        PlayTrack(track);
        ReportPosition(track, 50f);
        ReportPosition(track, 75f);
        ReportPosition(track, 99f);

        Assert.Single(_queue.Enqueued);
    }

    [Fact]
    public void Does_not_enqueue_tracks_at_or_below_thirty_seconds()
    {
        StartTracker();
        var jingle = Track("Jingle", TimeSpan.FromSeconds(25));

        PlayTrack(jingle);
        ReportPosition(jingle, 100f, TimeSpan.FromSeconds(25));

        Assert.Empty(_queue.Enqueued);
    }

    [Fact]
    public void Scrobbles_a_looping_unknown_length_tune_after_four_minutes_of_play()
    {
        StartTracker();
        var tune = Track("Commando", TimeSpan.Zero); // a chiptune that reports no duration

        PlayTrack(tune, artist: "Rob Hubbard", album: "Commando");

        // Position ticks carry no real duration for a looping tune; eligibility rides the wall clock.
        _clock.UtcNow = Start.AddMinutes(3);
        ReportPosition(tune, 0f, TimeSpan.Zero);
        Assert.Empty(_queue.Enqueued);

        _clock.UtcNow = Start.AddMinutes(4);
        ReportPosition(tune, 0f, TimeSpan.Zero);

        var listen = Assert.Single(_queue.Enqueued);
        Assert.Equal("Commando", listen.TrackName);
        Assert.Equal("Rob Hubbard", listen.ArtistName);
        Assert.Equal(TimeSpan.Zero, listen.Duration); // unknown length carried through; DTO omits duration_ms
        Assert.Equal(Start, listen.ListenedAtUtc);
    }

    [Fact]
    public void Scrobbles_the_next_album_track_reached_by_natural_advance()
    {
        // A track that starts because the previous one ended (not a manual start) still fires a
        // TrackChangedEvent, carrying the same album and the new index — so the auto-advanced track scrobbles.
        StartTracker();
        var t1 = Track("Track 1");
        var t2 = Track("Track 2");
        var album = TrackCollectionSnapshot.From(
            SharedTestData.Album(name: "Parklife", artist: "Blur", tracks: [t1, t2]));

        // Fresh load at track 1.
        _bus.Publish(new TrackChangedEvent(0, album));
        ReportPosition(t1, 50f);
        Assert.Single(_queue.Enqueued);

        // Track 1 ends, track 2 begins by natural advance — same album, new index.
        _clock.UtcNow = Start.AddMinutes(5);
        _bus.Publish(new TrackChangedEvent(1, album));
        ReportPosition(t2, 50f);

        Assert.Equal(2, _queue.Enqueued.Count);
        Assert.Equal("Track 2", _queue.Enqueued[1].TrackName);
        Assert.Equal("Blur", _queue.Enqueued[1].ArtistName);
        Assert.Equal("Parklife", _queue.Enqueued[1].ReleaseName);
    }

    [Fact]
    public void Scrobbles_a_queued_track_from_a_different_collection()
    {
        // The Up Next bug: draining a queued track from a DIFFERENT collection is a natural advance, so it
        // fires only a TrackChangedEvent — no new MediaEngineTrackChangedEvent. Resolving that index against
        // the last cached collection lands on the wrong track (its TrackId then never matches the position
        // reports), so the queued track silently never scrobbled. It must resolve against the carried collection.
        StartTracker();
        var albumTrack = Track("Album Track");
        var queuedTrack = Track("Queued Track");
        var album = TrackCollectionSnapshot.From(
            SharedTestData.Album(name: "Album A", artist: "Artist A", tracks: [albumTrack]));
        var queued = TrackCollectionSnapshot.From(
            SharedTestData.Album(name: "Album B", artist: "Artist B", tracks: [queuedTrack]));

        // Fresh load of album A.
        _bus.Publish(new TrackChangedEvent(0, album));
        ReportPosition(albumTrack, 50f);
        Assert.Single(_queue.Enqueued);

        // The queued cross-collection track drains by natural advance — TrackChangedEvent only, carrying album B.
        _clock.UtcNow = Start.AddMinutes(5);
        _bus.Publish(new TrackChangedEvent(0, queued));
        ReportPosition(queuedTrack, 50f);

        Assert.Equal(2, _queue.Enqueued.Count);
        Assert.Equal("Queued Track", _queue.Enqueued[1].TrackName);
        Assert.Equal("Artist B", _queue.Enqueued[1].ArtistName);
        Assert.Equal("Album B", _queue.Enqueued[1].ReleaseName);
    }

    [Fact]
    public void Scrobbles_a_track_whose_artist_lives_on_the_row_not_the_collection()
    {
        // The Up Next / playlist bug: a queued track's collection has no collection-level artist (only albums
        // do) — the artist/album live on the row (IDescribedTrack). Reading only the collection artist left the
        // candidate with a blank artist and it was silently dropped. The track's own artist/album must be used,
        // falling back to the collection.
        StartTracker();
        var track = DescribedTrack("Windowlicker", artist: "Aphex Twin", album: "Windowlicker EP");

        // A playlist-like collection: it has a name but is not IAttributedCollection, so its artist is blank.
        var collection = TrackCollectionSnapshot.From(new TrackCollection
        {
            CollectionId = Guid.NewGuid(),
            Name = "My Playlist",
            OrderedTracks = [track]
        });

        _bus.Publish(new TrackChangedEvent(0, collection));
        ReportPosition(track, 50f);

        var listen = Assert.Single(_queue.Enqueued);
        Assert.Equal("Windowlicker", listen.TrackName);
        Assert.Equal("Aphex Twin", listen.ArtistName); // the row's artist, not the (blank) collection artist
        Assert.Equal("Windowlicker EP", listen.ReleaseName); // the row's album, not the playlist name
    }

    [Fact]
    public void Does_not_track_when_scrobbling_is_disabled()
    {
        StartTracker(enabled: false);
        var track = Track();

        PlayTrack(track);
        ReportPosition(track, 100f);

        Assert.Empty(_queue.Enqueued);
    }

    [Fact]
    public void Stopping_playback_abandons_the_current_candidate()
    {
        StartTracker();
        var track = Track();

        PlayTrack(track);
        ReportPosition(track, 40f); // not yet eligible
        _bus.Publish(new MediaPlayerStateChangedEvent(PlayerState.NoMedia));
        ReportPosition(track, 90f); // a late straggler for the abandoned track

        Assert.Empty(_queue.Enqueued);
    }
}
