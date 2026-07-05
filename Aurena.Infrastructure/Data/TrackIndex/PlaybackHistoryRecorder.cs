// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.TrackIndex;
using Aurena.Core.TypedIds;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Aurena.Infrastructure.Data.TrackIndex;

// The single write site for play history: when the engine makes a track the current one, that track has
// started playing, so record a play (count + last-played) keyed by its (SourceId, TrackId) in the kernel
// Idx_TrackPlayHistory table. The media engine stays ignorant of history; this recorder owns the wiring.
// The bus delivers each subscriber's handlers serially, so the read-modify-write below never races itself.
// The smart-playlist engine reads these counts back by SQL-joining the facet rows — not through this
// service — so there is no in-memory cache to keep.
internal sealed class PlaybackHistoryRecorder : IHostedService
{
    private readonly ILogger<PlaybackHistoryRecorder> _logger;
    private readonly IMemoryMessageBus _messageBus;
    private readonly IServiceScopeFactory _scopeFactory;
    private IDisposable? _subscription;

    public PlaybackHistoryRecorder(
        IMemoryMessageBus messageBus, IServiceScopeFactory scopeFactory, ILogger<PlaybackHistoryRecorder> logger)
    {
        _messageBus = messageBus;
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        _subscription = _messageBus.SubscribeAsync<MediaEngineTrackChangedEvent>(OnTrackChangedAsync);
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        _subscription?.Dispose();
        return Task.CompletedTask;
    }

    private async Task OnTrackChangedAsync(MediaEngineTrackChangedEvent e)
    {
        var tracks = e.TrackCollection.OrderedTracks;
        if (e.NewTrackIndex < 0 || e.NewTrackIndex >= tracks.Count)
        {
            return;
        }

        var track = tracks[e.NewTrackIndex];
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
            _logger.LogWarning(ex, "Failed to record play history for {SourceId}/{TrackId}", track.SourceId, track.Id);
        }
    }

    private async Task RecordPlayAsync(SourceId sourceId, TrackId trackId)
    {
        var now = DateTime.UtcNow;

        using var scope = _scopeFactory.CreateScope();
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
