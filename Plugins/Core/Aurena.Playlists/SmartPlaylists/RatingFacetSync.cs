// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Playlists.Data.Repository;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Aurena.Playlists.SmartPlaylists;

// Keeps the denormalised TrackIndex.Rating facet in step with the kernel rating store, which is the
// source of truth. The kernel publishes TrackRatingChangedEvent on every rating change (it knows nothing
// about the smart-playlist index); this plugin-side subscriber writes the new value straight onto the
// index row. A set-based UPDATE that is a no-op when the track is not yet indexed — that case is covered
// instead by TrackIndexService seeding Rating from IRatingService when the row is (re-)created.
internal sealed class RatingFacetSync : IHostedService
{
    private readonly ILogger<RatingFacetSync> _logger;
    private readonly IMemoryMessageBus _messageBus;
    private readonly IServiceScopeFactory _scopeFactory;
    private IDisposable? _subscription;

    public RatingFacetSync(
        IMemoryMessageBus messageBus, IServiceScopeFactory scopeFactory, ILogger<RatingFacetSync> logger)
    {
        _messageBus = messageBus;
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        _subscription = _messageBus.SubscribeAsync<TrackRatingChangedEvent>(OnRatingChangedAsync);
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        _subscription?.Dispose();
        return Task.CompletedTask;
    }

    private async Task OnRatingChangedAsync(TrackRatingChangedEvent e)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<PlaylistContext>();
            await context.TrackIndex
                .Where(x => x.SourceId == e.SourceId && x.TrackId == e.TrackId)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.Rating, e.Rating))
                .ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to sync rating facet for {SourceId}/{TrackId}", e.SourceId, e.TrackId);
        }
    }
}
