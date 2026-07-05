// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.Concurrent;
using Aurena.Core;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Aurena.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Aurena.Infrastructure.Data.Services;

// Singleton in-memory cache + write-through over Aud_TrackRating. A rating of 0 is
// "unrated" and is stored as the absence of a row, so clearing a rating deletes it.
// Mutations publish a TrackRatingChangedEvent so open views refresh in place.
//
// The cache is a ConcurrentDictionary so the lock-free GetRating read path is safe against the in-place
// mutations made under the WriteGatedCache gate, which serialises the DB read-modify-write and the
// one-time lazy load.
internal sealed class RatingService(
    IServiceScopeFactory scopeFactory,
    IMemoryMessageBus messageBus,
    ILogger<RatingService> logger) : IRatingService
{
    private readonly WriteGatedCache<ConcurrentDictionary<(SourceId SourceId, TrackId TrackId), int>> _cache =
        new(scopeFactory, LoadFromDbAsync, logger);

    public int GetRating(SourceId sourceId, TrackId trackId)
        => _cache.Get().GetValueOrDefault((sourceId, trackId));

    public async Task SetRatingAsync(SourceId sourceId, TrackId trackId, int rating)
    {
        rating = Math.Clamp(rating, 0, 5);

        await _cache.MutateAsync(async (cache, scope) =>
        {
            var context = scope.GetRequiredService<AurenaContext>();
            var existing = await context.TrackRatings.FindAsync(sourceId, trackId);

            if (rating == 0)
            {
                if (existing is not null)
                {
                    context.TrackRatings.Remove(existing);
                }

                cache.TryRemove((sourceId, trackId), out _);
            }
            else if (existing is null)
            {
                context.TrackRatings.Add(new TrackRating
                {
                    SourceId = sourceId,
                    TrackId = trackId,
                    Rating = rating,
                    UpdatedUtc = DateTime.UtcNow
                });
                cache[(sourceId, trackId)] = rating;
            }
            else
            {
                existing.Rating = rating;
                existing.UpdatedUtc = DateTime.UtcNow;
                cache[(sourceId, trackId)] = rating;
            }

            await context.SaveChangesAsync();
        });

        messageBus.Publish(new TrackRatingChangedEvent(sourceId, trackId, rating));
    }

    public Task LoadAsync()
        => _cache.ReloadAsync();

    private static async Task<ConcurrentDictionary<(SourceId SourceId, TrackId TrackId), int>> LoadFromDbAsync(
        IServiceProvider scope)
    {
        var context = scope.GetRequiredService<AurenaContext>();
        var ratings = await context.TrackRatings.AsNoTracking().ToListAsync();
        return new ConcurrentDictionary<(SourceId SourceId, TrackId TrackId), int>(
            ratings.Select(r => new KeyValuePair<(SourceId, TrackId), int>((r.SourceId, r.TrackId), r.Rating)));
    }
}