// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.Core.TrackIndex;
using Aurena.Core.TypedIds;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Aurena.Infrastructure.Data.TrackIndex;

// The single write site for play history: when a track becomes the current one it has started playing, so
// record a play (count + last-played) keyed by its (SourceId, TrackId) in the kernel Idx_TrackPlayHistory
// table. It also records a play a remote client reported via Subsonic scrobble, so a phone play counts the
// same as a local one. The media engine stays ignorant of history; this recorder owns the wiring.
//
// The "current track" signal is TrackChangedEvent, which fires for both a fresh load/skip AND a natural
// end-of-track advance; the heavier MediaEngineTrackChangedEvent fires only on a fresh load, so it is used
// only to capture which collection is playing. Keying the record off MediaEngineTrackChangedEvent alone
// (as this once did) silently missed every auto-advanced track — the whole tail of an album playthrough.
//
// The bus delivers each subscriber's handlers serially, so the read-modify-write below never races itself
// and _collection is only ever touched here. The smart-playlist engine reads these counts back by SQL-joining
// the facet rows — not through this service — so there is no in-memory cache to keep.
internal sealed class PlaybackHistoryRecorder(IMemoryMessageBus messageBus, IServiceScopeFactory scopeFactory, ILogger<PlaybackHistoryRecorder> logger) : IHostedService
{
    private readonly List<IDisposable> _subscriptions = [];
    private TrackCollectionSnapshot? _collection;

    public Task StartAsync(CancellationToken cancellationToken)
    {
        _subscriptions.Add(messageBus.SubscribeAsync<MediaEngineTrackChangedEvent>(OnCollectionChangedAsync));
        _subscriptions.Add(messageBus.SubscribeAsync<TrackChangedEvent>(OnTrackChangedAsync));
        _subscriptions.Add(messageBus.SubscribeAsync<RemotePlaybackScrobbledEvent>(OnRemoteScrobbleAsync));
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

    private async Task OnRemoteScrobbleAsync(RemotePlaybackScrobbledEvent e)
    {
        if (e.SourceId == SourceId.Empty)
        {
            return;
        }

        try
        {
            await RecordPlayAsync(e.SourceId, e.TrackId);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to record remote play history for {SourceId}/{TrackId}", e.SourceId, e.TrackId);
        }
    }

    // Capture the collection now playing. The TrackChangedEvent that follows (on the same publish order, so
    // it reaches this lane after this handler) records the play against it.
    private Task OnCollectionChangedAsync(MediaEngineTrackChangedEvent e)
    {
        _collection = e.TrackCollection;
        return Task.CompletedTask;
    }

    private async Task OnTrackChangedAsync(TrackChangedEvent e)
    {
        // Index -1 is "stopped". Resolve the now-current track against the captured collection.
        if (e.TrackIndex < 0 || _collection is not { } collection)
        {
            return;
        }

        var tracks = collection.OrderedTracks;
        if (e.TrackIndex >= tracks.Count)
        {
            return;
        }

        var track = tracks[e.TrackIndex];
        if (track.SourceId == SourceId.Empty)
        {
            return;
        }

        try
        {
            await RecordPlayAsync(track.SourceId, track.Id);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to record play history for {SourceId}/{TrackId}", track.SourceId, track.Id);
        }
    }

    private async Task RecordPlayAsync(SourceId sourceId, TrackId trackId)
    {
        var now = DateTime.UtcNow;

        using var scope = scopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AurenaContext>();
        var existing = await context.TrackPlayHistory.FindAsync(sourceId, trackId);

        if (existing is null)
        {
            context.TrackPlayHistory.Add(new TrackPlayHistoryRow
            {
                SourceId = sourceId,
                TrackId = trackId,
                PlayCount = 1,
                LastPlayedUtc = now
            });
        }
        else
        {
            existing.PlayCount += 1;
            existing.LastPlayedUtc = now;
        }

        await context.SaveChangesAsync();
    }
}