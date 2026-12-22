// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.Abstractions;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Scrobbling.Plugin.Events;

namespace Scrobbling.Plugin.Scrobbling;

/// <summary>
///     Watches playback and enqueues a listen once the current track has been played enough to count (see
///     <see cref="ScrobbleEligibility" />).
///     <para>
///         A candidate is (re)built on every <see cref="TrackChangedEvent" /> — which fires for <b>both</b> a
///         fresh load/skip <i>and</i> a natural end-of-track advance — from the collection the event carries
///         alongside the index. Resolving the track from that one coherent (collection, index) pair is what
///         makes a cross-collection natural advance (an Up Next entry from another album) scrobble correctly;
///         caching the collection from the fresh-load-only <see cref="MediaEngineTrackChangedEvent" /> instead
///         resolved that advance's index against the wrong, stale collection and silently never scrobbled it.
///     </para>
///     Because the bus serialises a subscriber instance's handlers onto one lane, the fields below are only
///     ever touched by this tracker's own handlers and never race — no lock needed. It only ever enqueues; a
///     separate flush loop does the network I/O.
/// </summary>
internal sealed class ScrobbleEligibilityTracker(
    IMemoryMessageBus messageBus,
    IScrobbleQueue queue,
    ScrobbleConfigState config,
    TimeProvider timeProvider,
    ILogger<ScrobbleEligibilityTracker> logger) : IHostedService
{
    private readonly List<IDisposable> _subscriptions = [];
    private Candidate? _current;

    public Task StartAsync(CancellationToken cancellationToken)
    {
        // TrackChangedEvent is the "the current track is now (collection, index)" signal — it fires on a
        // fresh load, a skip AND a natural advance, and carries the collection the index points into, so the
        // candidate is built entirely from it.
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

    private Task OnTrackChangedAsync(TrackChangedEvent e)
    {
        // Index -1 (or a null collection) is "stopped". Otherwise a new track is current — supersede the old
        // candidate. Nothing to finalise: the position handler already enqueued the previous listen the moment
        // it crossed the threshold, well before this fires.
        _current = e is { TrackIndex: >= 0, Collection: { } collection }
            ? BuildCandidate(collection, e.TrackIndex)
            : null;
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

    private Candidate? BuildCandidate(TrackCollectionSnapshot collection, int trackIndex)
    {
        // Only track while at least one destination can receive — no point accruing listens we can't send.
        if (!config.AnyActive)
        {
            return null;
        }

        var tracks = collection.OrderedTracks;
        if (trackIndex < 0 || trackIndex >= tracks.Count)
        {
            logger.LogWarning(
                "Not scrobbling: index {Index} out of range for collection '{Collection}' with {Count} track(s)",
                trackIndex, collection.Name, tracks.Count);
            return null;
        }

        var track = tracks[trackIndex];
        var trackName = track.Name;

        // Prefer the track's own artist/album — a playlist or Up Next row carries them per-row via
        // IDescribedTrack, while its collection has no artist of its own (only an album does). Fall back to
        // the collection for an album, whose artist/name live at the collection level. Reading only the
        // collection artist silently dropped every queued/playlist/compilation track whose artist is on the row.
        var described = track as IDescribedTrack;
        var artistName = FirstNonBlank(described?.ArtistName, collection.Artist);
        var releaseName = FirstNonBlank(described?.AlbumName, collection.Name);

        // A scrobble requires a track and artist name; a listen missing either can never be accepted. Log it
        // (once per candidate, not per position tick) so a silently-unscrobblable track is visible rather than
        // just "nothing sent".
        if (string.IsNullOrWhiteSpace(trackName) || string.IsNullOrWhiteSpace(artistName))
        {
            logger.LogWarning(
                "Not scrobbling '{Track}' from '{Collection}': missing {Missing} (row artist '{RowArtist}', collection artist '{CollectionArtist}')",
                trackName, collection.Name,
                string.IsNullOrWhiteSpace(trackName) ? "track name" : "artist",
                described?.ArtistName ?? "<none>", collection.Artist);
            return null;
        }

        return new Candidate
        {
            TrackId = track.Id,
            TrackName = trackName,
            ArtistName = artistName,
            ReleaseName = string.IsNullOrWhiteSpace(releaseName) ? null : releaseName,
            Duration = track.Duration,
            StartedAtUtc = timeProvider.GetUtcNow().UtcDateTime
        };
    }

    // The track's own value when it has one, else the collection's — the artist/album a playlist or queue row
    // carries per-row take precedence over the (often blank) collection-level value.
    private static string FirstNonBlank(string? preferred, string fallback)
        => string.IsNullOrWhiteSpace(preferred) ? fallback : preferred;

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