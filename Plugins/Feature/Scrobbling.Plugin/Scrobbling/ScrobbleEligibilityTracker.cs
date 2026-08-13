// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Microsoft.Extensions.Hosting;
using Scrobbling.Plugin.Events;

namespace Scrobbling.Plugin.Scrobbling;

/// <summary>
///     Watches playback and enqueues a listen once the current track has been played enough to count (see
///     <see cref="ScrobbleEligibility" />).
///     <para>
///         A candidate is (re)built on every <see cref="TrackChangedEvent" /> — which fires for <b>both</b> a
///         fresh load/skip <i>and</i> a natural end-of-track advance — using the collection captured from the
///         most recent <see cref="MediaEngineTrackChangedEvent" /> (that heavier event fires only on a fresh
///         load, not on natural advance, so keying off it alone silently skips every auto-advanced track).
///         The position handler's TrackId cross-check keeps a stale collection from ever scrobbling the wrong
///         track (e.g. a cross-collection queue advance): a mismatch simply doesn't accrue.
///     </para>
///     Because the bus serialises a subscriber instance's handlers onto one lane, the fields below are only
///     ever touched by this tracker's own handlers and never race — no lock needed. It only ever enqueues; a
///     separate flush loop does the network I/O.
/// </summary>
internal sealed class ScrobbleEligibilityTracker(
    IMemoryMessageBus messageBus,
    IScrobbleQueue queue,
    ScrobbleConfigState config,
    TimeProvider timeProvider) : IHostedService
{
    private readonly List<IDisposable> _subscriptions = [];
    private TrackCollectionSnapshot? _collection;
    private Candidate? _current;

    public Task StartAsync(CancellationToken cancellationToken)
    {
        // MediaEngineTrackChangedEvent only tells us which collection is now playing (fresh loads); the
        // actual "the current track is now index N" signal — which also fires on natural advance — is
        // TrackChangedEvent, so the candidate is built from that.
        _subscriptions.Add(messageBus.SubscribeAsync<MediaEngineTrackChangedEvent>(OnCollectionChangedAsync));
        _subscriptions.Add(messageBus.SubscribeAsync<TrackChangedEvent>(OnTrackChangedAsync));
        _subscriptions.Add(messageBus.SubscribeAsync<MediaEngineTrackPositionChangedEvent>(OnPositionChangedAsync));
        _subscriptions.Add(messageBus.SubscribeAsync<MediaPlayerStateChangedEvent>(OnStateChangedAsync));
        // Apply settings changes on this same serial lane, so the config the play handlers read is only
        // ever written here — never torn against an in-flight track/position handler.
        _subscriptions.Add(messageBus.SubscribeAsync<ScrobblingSettingsChangedEvent>(OnSettingsChangedAsync));
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        foreach (var subscription in _subscriptions)
        {
            subscription.Dispose();
        }

        _subscriptions.Clear();
        return Task.CompletedTask;
    }

    private Task OnCollectionChangedAsync(MediaEngineTrackChangedEvent e)
    {
        // Capture the collection now playing. The TrackChangedEvent that AudioPlayService publishes straight
        // after this (on the same publish order, so it reaches our lane after this handler) builds the
        // candidate from it.
        _collection = e.TrackCollection;
        return Task.CompletedTask;
    }

    private Task OnTrackChangedAsync(TrackChangedEvent e)
    {
        // Index -1 is "stopped". Otherwise a new track is current — supersede the old candidate. Nothing to
        // finalise: the position handler already enqueued the previous listen the moment it crossed the
        // threshold, well before this fires.
        _current = e.TrackIndex < 0 ? null : BuildCandidate(e.TrackIndex);
        return Task.CompletedTask;
    }

    private async Task OnPositionChangedAsync(MediaEngineTrackPositionChangedEvent e)
    {
        var candidate = _current;
        if (candidate is null || candidate.Submitted || e.TrackId != candidate.TrackId)
        {
            return;
        }

        // The event carries the authoritative real duration; prefer it over the collection's declared length.
        if (e.Duration > TimeSpan.Zero)
        {
            candidate.Duration = e.Duration;
        }

        // With a known length, measure elapsed from the engine's position percentage; a track of unknown
        // length (a looping chiptune) has no meaningful percentage, so fall back to how long it has actually
        // been playing on the wall clock.
        var elapsed = candidate.Duration > TimeSpan.Zero
            ? ScrobbleEligibility.ElapsedFrom(e.Position, candidate.Duration)
            : timeProvider.GetUtcNow().UtcDateTime - candidate.StartedAtUtc;

        if (!ScrobbleEligibility.IsEligible(elapsed, candidate.Duration))
        {
            return;
        }

        candidate.Submitted = true;
        await queue.EnqueueAsync(
            new Listen(candidate.TrackName, candidate.ArtistName, candidate.ReleaseName, candidate.Duration,
                candidate.StartedAtUtc),
            CancellationToken.None);
    }

    private Task OnSettingsChangedAsync(ScrobblingSettingsChangedEvent e)
    {
        config.Apply(e.ListenBrainzEnabled, e.ListenBrainzToken, e.ListenBrainzApiRoot,
            e.LastFmEnabled, e.LastFmSessionKey, e.LastFmUsername);
        return Task.CompletedTask;
    }

    private Task OnStateChangedAsync(MediaPlayerStateChangedEvent e)
    {
        // Playback fully stopped — drop the candidate so a later resume starts a fresh listen rather than
        // continuing to accrue against a track the user has moved on from.
        if (e.State == PlayerState.NoMedia)
        {
            _current = null;
        }

        return Task.CompletedTask;
    }

    private Candidate? BuildCandidate(int trackIndex)
    {
        // Only track while at least one destination can receive — no point accruing listens we can't send.
        if (!config.AnyActive || _collection is not { } collection)
        {
            return null;
        }

        var tracks = collection.OrderedTracks;
        if (trackIndex < 0 || trackIndex >= tracks.Count)
        {
            return null;
        }

        var track = tracks[trackIndex];
        var trackName = track.Name;
        var artistName = collection.Artist;

        // A scrobble requires a track and artist name; a listen missing either can never be accepted, so
        // don't even start a candidate for it.
        if (string.IsNullOrWhiteSpace(trackName) || string.IsNullOrWhiteSpace(artistName))
        {
            return null;
        }

        return new Candidate
        {
            TrackId = track.Id,
            TrackName = trackName,
            ArtistName = artistName,
            ReleaseName = string.IsNullOrWhiteSpace(collection.Name) ? null : collection.Name,
            Duration = track.Duration,
            StartedAtUtc = timeProvider.GetUtcNow().UtcDateTime
        };
    }

    private sealed class Candidate
    {
        public required TrackId TrackId { get; init; }
        public required string TrackName { get; init; }
        public required string ArtistName { get; init; }
        public required string? ReleaseName { get; init; }
        public required TimeSpan Duration { get; set; }
        public required DateTime StartedAtUtc { get; init; }
        public bool Submitted { get; set; }
    }
}
