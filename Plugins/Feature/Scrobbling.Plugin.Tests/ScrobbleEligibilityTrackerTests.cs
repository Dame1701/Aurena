// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.Abstractions;
using Aurena.Core.Events;
using Aurena.Core.Models;
using Aurena.Testing;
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
        var tracker = new ScrobbleEligibilityTracker(_bus, _queue, config, _clock);
        tracker.StartAsync(CancellationToken.None).GetAwaiter().GetResult();
        return tracker;
    }

    private static ITrack Track(string name = "Windowlicker", TimeSpan? duration = null)
        => SharedTestData.Track(name: name, duration: duration ?? SixMinutes);

    // A fresh load, exactly as AudioPlayService sequences it: the heavier MediaEngineTrackChangedEvent
    // (collection + index) followed by the lightweight TrackChangedEvent (the index that also fires on a
    // natural advance).
    private void PlayTrack(ITrack track, string artist = "Aphex Twin", string album = "Windowlicker EP")
    {
        var snapshot = TrackCollectionSnapshot.From(
            SharedTestData.Album(name: album, artist: artist, tracks: [track]));
        _bus.Publish(new MediaEngineTrackChangedEvent(snapshot, 0));
        _bus.Publish(new TrackChangedEvent(0));
    }

    private void ReportPosition(ITrack track, float percent, TimeSpan? duration = null)
        => _bus.Publish(new MediaEngineTrackPositionChangedEvent(track.Id, percent, duration ?? SixMinutes));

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
        // The bug: a track that starts because the previous one ended (not a manual start) fires only a
        // TrackChangedEvent — no new MediaEngineTrackChangedEvent — so keying candidates off the latter alone
        // silently skipped every auto-advanced track.
        StartTracker();
        var t1 = Track("Track 1");
        var t2 = Track("Track 2");
        var album = TrackCollectionSnapshot.From(
            SharedTestData.Album(name: "Parklife", artist: "Blur", tracks: [t1, t2]));

        // Fresh load at track 1.
        _bus.Publish(new MediaEngineTrackChangedEvent(album, 0));
        _bus.Publish(new TrackChangedEvent(0));
        ReportPosition(t1, 50f);
        Assert.Single(_queue.Enqueued);

        // Track 1 ends, track 2 begins by natural advance — TrackChangedEvent only, album already loaded.
        _clock.UtcNow = Start.AddMinutes(5);
        _bus.Publish(new TrackChangedEvent(1));
        ReportPosition(t2, 50f);

        Assert.Equal(2, _queue.Enqueued.Count);
        Assert.Equal("Track 2", _queue.Enqueued[1].TrackName);
        Assert.Equal("Blur", _queue.Enqueued[1].ArtistName);
        Assert.Equal("Parklife", _queue.Enqueued[1].ReleaseName);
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
