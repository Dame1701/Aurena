// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Concurrent;
using Aurena.Core;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Aurena.Infrastructure.Data.Services;

// Singleton in-memory cache + write-through over Aud_TrackFavourite. A favourite is the presence of a
// row, so unfavouriting deletes it. The cached value is the AddedUtc time, so getStarred can stamp when
// each favourite was made. Mutations publish a TrackFavouriteChangedEvent so open views refresh in place.
//
// The cache is a ConcurrentDictionary so the lock-free IsFavourite/GetFavourites read paths are safe
// against the in-place mutations made under the WriteGatedCache gate, which serialises the DB
// read-modify-write and the one-time lazy load. Mirrors RatingService.
internal sealed class FavouriteService(
    IServiceScopeFactory scopeFactory,
    IMemoryMessageBus messageBus,
    ILogger<FavouriteService> logger) : IFavouriteService
{
    private readonly WriteGatedCache<ConcurrentDictionary<(SourceId SourceId, TrackId TrackId), DateTime>> _cache =
        new(scopeFactory, LoadFromDbAsync, logger);

    public bool IsFavourite(SourceId sourceId, TrackId trackId)
        => _cache.Get().ContainsKey((sourceId, trackId));

    public IReadOnlyList<TrackFavouriteSnapshot> GetFavourites()
        => _cache.Get()
            .Select(kv => new TrackFavouriteSnapshot(kv.Key.SourceId, kv.Key.TrackId, kv.Value))
            .ToList();

    public async Task SetFavouriteAsync(SourceId sourceId, TrackId trackId, bool favourite)
    {
        await _cache.MutateAsync(async (cache, scope) =>
        {
            var context = scope.GetRequiredService<AurenaContext>();
            var existing = await context.TrackFavourites.FindAsync(sourceId, trackId);

            if (!favourite)
            {
                if (existing is not null)
                {
                    context.TrackFavourites.Remove(existing);
                }

                cache.TryRemove((sourceId, trackId), out _);
            }
            else if (existing is null)
            {
                var addedUtc = DateTime.UtcNow;
                context.TrackFavourites.Add(new TrackFavourite
                {
                    SourceId = sourceId,
                    TrackId = trackId,
                    AddedUtc = addedUtc
                });
                cache[(sourceId, trackId)] = addedUtc;
            }

            // Already a favourite and asked to favourite again: no-op, keep the original AddedUtc.
            await context.SaveChangesAsync();
        });

        messageBus.Publish(new TrackFavouriteChangedEvent(sourceId, trackId, favourite));
    }

    public Task LoadAsync()
        => _cache.ReloadAsync();

    private static async Task<ConcurrentDictionary<(SourceId SourceId, TrackId TrackId), DateTime>> LoadFromDbAsync(
        IServiceProvider scope)
    {
        var context = scope.GetRequiredService<AurenaContext>();
        var favourites = await context.TrackFavourites.AsNoTracking().ToListAsync();
        return new ConcurrentDictionary<(SourceId SourceId, TrackId TrackId), DateTime>(
            favourites.Select(f =>
                new KeyValuePair<(SourceId, TrackId), DateTime>((f.SourceId, f.TrackId), f.AddedUtc)));
    }
}