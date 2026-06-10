// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.Concurrent;
using Audora.Core;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Audora.Core.Models;
using Audora.Core.TypedIds;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Audora.Infrastructure.Services;

// Singleton in-memory cache + write-through over Aud_TrackRating. A rating of 0 is
// "unrated" and is stored as the absence of a row, so clearing a rating deletes it.
// Mutations publish a TrackRatingChangedEvent so open views refresh in place.
//
// The cache is a ConcurrentDictionary so the lock-free GetRating read path is safe against
// the in-place mutations made under _gate. _gate still serialises the DB read-modify-write
// and the one-time lazy load.
internal sealed class RatingService(IServiceScopeFactory scopeFactory, IMemoryMessageBus messageBus) : IRatingService
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private volatile ConcurrentDictionary<(string SourceId, TrackId TrackId), int>? _cache;

    public int GetRating(string sourceId, TrackId trackId)
    {
        return EnsureLoaded().GetValueOrDefault((sourceId, trackId));
    }

    public async Task SetRatingAsync(string sourceId, TrackId trackId, int rating)
    {
        rating = Math.Clamp(rating, 0, 5);

        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            var cache = _cache ??= await LoadFromDbAsync().ConfigureAwait(false);

            using var scope = scopeFactory.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<AudoraContext>();
            var existing = await context.TrackRatings
                .FindAsync(sourceId, trackId)
                .ConfigureAwait(false);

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

            await context.SaveChangesAsync().ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }

        messageBus.Publish(new TrackRatingChangedEvent(sourceId, trackId, rating));
    }

    public async Task LoadAsync()
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            _cache = await LoadFromDbAsync().ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    private ConcurrentDictionary<(string SourceId, TrackId TrackId), int> EnsureLoaded()
    {
        if (_cache is not null)
        {
            return _cache;
        }

        _gate.Wait();
        try
        {
            return _cache ??= LoadFromDbAsync().GetAwaiter().GetResult();
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<ConcurrentDictionary<(string SourceId, TrackId TrackId), int>> LoadFromDbAsync()
    {
        using var scope = scopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AudoraContext>();
        var ratings = await context.TrackRatings.AsNoTracking().ToListAsync().ConfigureAwait(false);
        return new ConcurrentDictionary<(string SourceId, TrackId TrackId), int>(
            ratings.Select(r => new KeyValuePair<(string, TrackId), int>((r.SourceId, r.TrackId), r.Rating)));
    }
}