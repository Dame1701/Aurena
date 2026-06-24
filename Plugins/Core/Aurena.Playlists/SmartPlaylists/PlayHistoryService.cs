// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.Concurrent;
using Aurena.Core.SmartPlaylists;
using Aurena.Core.TypedIds;
using Aurena.Infrastructure.Data;
using Aurena.Playlists.Data.Models;
using Aurena.Playlists.Data.Repository;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Aurena.Playlists.SmartPlaylists;

// Singleton in-memory cache + write-through over Pls_TrackPlayHistory, keyed by (SourceId, TrackId).
// Mirrors RatingService: a ConcurrentDictionary lock-free read path, safe against in-place mutations
// made under the ScopedDbCache gate which serialises the DB read-modify-write and the one-time lazy load.
internal sealed class PlayHistoryService(
    IServiceScopeFactory scopeFactory, ILogger<PlayHistoryService> logger) : IPlayHistoryService
{
    private readonly ScopedDbCache<
        ConcurrentDictionary<(string SourceId, TrackId TrackId), (int PlayCount, DateTime LastPlayedUtc)>> _cache =
        new(scopeFactory, LoadFromDbAsync, logger);

    public int GetPlayCount(string sourceId, TrackId trackId)
    {
        return _cache.Get().TryGetValue((sourceId, trackId), out var entry) ? entry.PlayCount : 0;
    }

    public DateTime? GetLastPlayed(string sourceId, TrackId trackId)
    {
        return _cache.Get().TryGetValue((sourceId, trackId), out var entry) ? entry.LastPlayedUtc : null;
    }

    public Task RecordPlayAsync(string sourceId, TrackId trackId)
    {
        return _cache.MutateAsync(async (cache, scope) =>
        {
            var now = DateTime.UtcNow;

            var context = scope.GetRequiredService<PlaylistContext>();
            var existing = await context.TrackPlayHistory
                .FindAsync(sourceId, trackId)
                .ConfigureAwait(false);

            if (existing is null)
            {
                context.TrackPlayHistory.Add(new TrackPlayHistoryEntity
                {
                    SourceId = sourceId,
                    TrackId = trackId,
                    PlayCount = 1,
                    LastPlayedUtc = now
                });
                cache[(sourceId, trackId)] = (1, now);
            }
            else
            {
                existing.PlayCount += 1;
                existing.LastPlayedUtc = now;
                cache[(sourceId, trackId)] = (existing.PlayCount, now);
            }

            await context.SaveChangesAsync().ConfigureAwait(false);
        });
    }

    public Task LoadAsync()
    {
        return _cache.ReloadAsync();
    }

    private static async Task<
        ConcurrentDictionary<(string SourceId, TrackId TrackId), (int PlayCount, DateTime LastPlayedUtc)>>
        LoadFromDbAsync(IServiceProvider scope)
    {
        var context = scope.GetRequiredService<PlaylistContext>();
        var rows = await context.TrackPlayHistory.AsNoTracking().ToListAsync().ConfigureAwait(false);
        return new ConcurrentDictionary<(string, TrackId), (int PlayCount, DateTime LastPlayedUtc)>(
            rows.Select(r => new KeyValuePair<(string, TrackId), (int PlayCount, DateTime LastPlayedUtc)>(
                (r.SourceId, r.TrackId), (r.PlayCount, r.LastPlayedUtc))));
    }
}
