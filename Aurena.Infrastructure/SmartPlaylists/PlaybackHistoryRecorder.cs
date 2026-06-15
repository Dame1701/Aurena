// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.SmartPlaylists;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Aurena.Infrastructure.SmartPlaylists;

// The single write site for play history: when the engine makes a track the current one, that track has
// started playing, so record a play (count + last-played) keyed by its (SourceId, TrackId). The engine
// stays ignorant of history; this host service owns the wiring.
internal sealed class PlaybackHistoryRecorder : IHostedService
{
    private readonly ILogger<PlaybackHistoryRecorder> _logger;
    private readonly IMemoryMessageBus _messageBus;
    private readonly IPlayHistoryService _playHistory;
    private IDisposable? _subscription;

    public PlaybackHistoryRecorder(
        IMemoryMessageBus messageBus, IPlayHistoryService playHistory, ILogger<PlaybackHistoryRecorder> logger)
    {
        _messageBus = messageBus;
        _playHistory = playHistory;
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
        if (string.IsNullOrEmpty(track.SourceId))
        {
            return;
        }

        try
        {
            await _playHistory.RecordPlayAsync(track.SourceId, track.Id).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to record play history for {SourceId}/{TrackId}", track.SourceId, track.Id);
        }
    }
}
