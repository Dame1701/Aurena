// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.Concurrent;
using Aurena.Core.SmartPlaylists;
using Aurena.Core.TypedIds;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Aurena.Infrastructure.SmartPlaylists;

// Singleton in-memory cache + write-through over Aur_TrackPlayHistory, keyed by (SourceId, TrackId).
// Mirrors RatingService: the lock-free read path is safe against in-place mutations made under _gate,
// which serialises the DB read-modify-write and the one-time lazy load.
internal sealed class PlayHistoryService(IServiceScopeFactory scopeFactory) : IPlayHistoryService
{
    private readonly SemaphoreSlim _gate = new(1, 1);

    private volatile ConcurrentDictionary<(string SourceId, TrackId TrackId), (int PlayCount, DateTime LastPlayedUtc)>?
        _cache;

    public int GetPlayCount(string sourceId, TrackId trackId)
    {
        return EnsureLoaded().TryGetValue((sourceId, trackId), out var entry) ? entry.PlayCount : 0;
    }

    public DateTime? GetLastPlayed(string sourceId, TrackId trackId)
    {
        return EnsureLoaded().TryGetValue((sourceId, trackId), out var entry) ? entry.LastPlayedUtc : null;
    }

    public async Task RecordPlayAsync(string sourceId, TrackId trackId)
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            var cache = _cache ??= await LoadFromDbAsync().ConfigureAwait(false);
            var now = DateTime.UtcNow;

            using var scope = scopeFactory.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<AurenaContext>();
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
        }
        finally
        {
            _gate.Release();
        }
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

    private ConcurrentDictionary<(string SourceId, TrackId TrackId), (int PlayCount, DateTime LastPlayedUtc)>
        EnsureLoaded()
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

    private async
        Task<ConcurrentDictionary<(string SourceId, TrackId TrackId), (int PlayCount, DateTime LastPlayedUtc)>>
        LoadFromDbAsync()
    {
        using var scope = scopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AurenaContext>();
        var rows = await context.TrackPlayHistory.AsNoTracking().ToListAsync().ConfigureAwait(false);
        return new ConcurrentDictionary<(string, TrackId), (int PlayCount, DateTime LastPlayedUtc)>(
            rows.Select(r => new KeyValuePair<(string, TrackId), (int PlayCount, DateTime LastPlayedUtc)>(
                (r.SourceId, r.TrackId), (r.PlayCount, r.LastPlayedUtc))));
    }
}