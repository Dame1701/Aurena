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

// Singleton in-memory cache + write-through over Aud_TrackLoudness. A missing key means "unanalysed"
// (GetLoudness returns null, GetState returns Unanalysed) — 0 dB gain is a valid result, so absence, never
// a sentinel value, is the empty state. A cached entry is either Analysed (carries a Loudness) or Failed
// (analysis couldn't produce one). SetLoudnessAsync upserts and publishes a TrackLoudnessChangedEvent so
// open views refresh in place (writes arrive off the UI thread); SetFailedAsync marks the row so a
// background resume skips it, and is silent (a Failed track reads as unanalysed on screen).
//
// The cache is a ConcurrentDictionary so the lock-free read path is safe against the in-place mutations
// made under the WriteGatedCache gate, which serialises the DB read-modify-write and the one-time lazy load.
internal sealed class LoudnessService(
    IServiceScopeFactory scopeFactory,
    IMemoryMessageBus messageBus,
    ILogger<LoudnessService> logger) : ILoudnessService
{
    private readonly WriteGatedCache<ConcurrentDictionary<(SourceId SourceId, TrackId TrackId), StoredLoudness>>
        _cache = new(scopeFactory, LoadFromDbAsync, logger);

    public Loudness? GetLoudness(SourceId sourceId, TrackId trackId)
        => _cache.Get().GetValueOrDefault((sourceId, trackId)).Value;

    public LoudnessState GetState(SourceId sourceId, TrackId trackId)
        => _cache.Get().TryGetValue((sourceId, trackId), out var entry) ? entry.State : LoudnessState.Unanalysed;

    public async Task SetLoudnessAsync(SourceId sourceId, TrackId trackId, Loudness loudness)
    {
        // Precedence guard: a lower-authority source (a tag read) must never overwrite a higher one (a deep
        // analysis). The gate serialises this read-modify-write, so the cached origin we compare against can't
        // change under us. A refused write publishes nothing — nothing changed. See LoudnessOriginRules.
        var wrote = false;
        await _cache.MutateAsync(async (cache, scope) =>
        {
            var existingOrigin = cache.TryGetValue((sourceId, trackId), out var cached) && cached.Value is { } v
                ? v.Origin
                : LoudnessOrigin.None;
            if (!LoudnessOriginRules.Supersedes(loudness.Origin, existingOrigin))
            {
                return;
            }

            var context = scope.GetRequiredService<AurenaContext>();
            var existing = await context.TrackLoudnesses.FindAsync(sourceId, trackId);

            if (existing is null)
            {
                context.TrackLoudnesses.Add(Row(sourceId, trackId, loudness));
            }
            else
            {
                Apply(existing, loudness);
            }

            cache[(sourceId, trackId)] = new StoredLoudness(LoudnessState.Analysed, loudness);

            await context.SaveChangesAsync();
            wrote = true;
        });

        if (wrote)
        {
            messageBus.Publish(new TrackLoudnessChangedEvent(sourceId, trackId, loudness));
        }
    }

    public async Task SetFailedAsync(SourceId sourceId, TrackId trackId)
    {
        await _cache.MutateAsync(async (cache, scope) =>
        {
            var context = scope.GetRequiredService<AurenaContext>();
            var existing = await context.TrackLoudnesses.FindAsync(sourceId, trackId);

            if (existing is null)
            {
                context.TrackLoudnesses.Add(new TrackLoudness
                {
                    SourceId = sourceId,
                    TrackId = trackId,
                    Status = LoudnessState.Failed,
                    UpdatedUtc = DateTime.UtcNow
                });
            }
            else
            {
                existing.Status = LoudnessState.Failed;
                existing.UpdatedUtc = DateTime.UtcNow;
            }

            cache[(sourceId, trackId)] = new StoredLoudness(LoudnessState.Failed, null);

            await context.SaveChangesAsync();
        });
    }

    public Task LoadAsync()
        => _cache.ReloadAsync();

    private static TrackLoudness Row(SourceId sourceId, TrackId trackId, Loudness loudness)
    {
        var row = new TrackLoudness
        {
            SourceId = sourceId,
            TrackId = trackId
        };
        Apply(row, loudness);
        return row;
    }

    private static void Apply(TrackLoudness row, Loudness loudness)
    {
        row.TrackGainDb = loudness.TrackGainDb;
        row.AlbumGainDb = loudness.AlbumGainDb;
        row.TrackPeak = loudness.TrackPeak;
        row.AlbumPeak = loudness.AlbumPeak;
        row.IntegratedLufs = loudness.IntegratedLufs;
        row.ReferenceLufs = loudness.ReferenceLufs;
        row.Origin = loudness.Origin;
        row.Status = LoudnessState.Analysed;
        row.UpdatedUtc = DateTime.UtcNow;
    }

    private static async Task<ConcurrentDictionary<(SourceId SourceId, TrackId TrackId), StoredLoudness>>
        LoadFromDbAsync(IServiceProvider scope)
    {
        var context = scope.GetRequiredService<AurenaContext>();
        var rows = await context.TrackLoudnesses.AsNoTracking().ToListAsync();
        return new ConcurrentDictionary<(SourceId SourceId, TrackId TrackId), StoredLoudness>(
            rows.Select(r => new KeyValuePair<(SourceId, TrackId), StoredLoudness>(
                (r.SourceId, r.TrackId),
                new StoredLoudness(
                    r.Status,
                    r.Status == LoudnessState.Failed
                        ? null
                        : new Loudness(
                            r.TrackGainDb, r.AlbumGainDb, r.TrackPeak, r.AlbumPeak,
                            r.IntegratedLufs, r.ReferenceLufs, r.Origin)))));
    }

    // The cached view of a row: its state plus, for an Analysed row, the measured value (null when Failed).
    private readonly record struct StoredLoudness(LoudnessState State, Loudness? Value);
}