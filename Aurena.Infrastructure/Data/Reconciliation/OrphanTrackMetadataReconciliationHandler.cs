// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Abstractions;
using Aurena.Core.Reconciliation;
using Aurena.Core.TypedIds;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Aurena.Infrastructure.Data.Reconciliation;

// Deletes host-owned per-track metadata (ratings, favourites, loudness, play history) whose track no longer exists in its
// source — the rows orphaned when a track, or a whole media pool's worth of them, is removed (the metadata
// lives in AurenaContext, keyed by (SourceId, TrackId), with no FK to the plugin track tables, so nothing
// cascades it). One global sweep, idempotent and self-healing: it also clears drift left by earlier deletes
// that had no cleanup, so a single run repairs the whole backlog. Rows whose SourceId has no ITrackSource
// registered this run (its plugin isn't loaded) are left untouched — we can't prove they're orphaned, the
// same caution the scan takes over a pool that's gone from config. Enqueued on every TracksRemovedEvent and
// drained by the ReconciliationProcessor, so a crash mid-sweep is simply retried.
//
// It deletes straight from the context, bypassing the metadata services' in-memory caches; that is safe
// because an orphaned key is a *deleted* track — nothing in the app queries a gone track's rating — so the
// stale cache entry is never read and self-corrects on the next load (restart). This must never delete a
// live track's metadata, which is what the per-source existence check guarantees.
internal sealed class OrphanTrackMetadataReconciliationHandler(IServiceScopeFactory scopeFactory)
    : IReconciliationHandler
{
    public const string ReconciliationKind = "OrphanTrackMetadata";

    // SQLite caps host parameters (~999); delete the orphan set in chunks rather than one IN list.
    private const int DeleteChunkSize = 500;

    public string Kind => ReconciliationKind;

    public async Task ReconcileAsync(string targetId, CancellationToken cancellationToken = default)
    {
        using var scope = scopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AurenaContext>();
        var sourcesById = scope.ServiceProvider.GetServices<ITrackSource>().ToDictionary(s => s.SourceId);

        // Every (source, track) the metadata tables reference, unioned so each track's liveness is tested once
        // even when it carries several kinds of metadata.
        var keys = new HashSet<(SourceId Source, TrackId Track)>();
        await CollectKeysAsync(context.TrackRatings.Select(x => new Key(x.SourceId, x.TrackId)), keys, cancellationToken);
        await CollectKeysAsync(context.TrackFavourites.Select(x => new Key(x.SourceId, x.TrackId)), keys, cancellationToken);
        await CollectKeysAsync(context.TrackLoudnesses.Select(x => new Key(x.SourceId, x.TrackId)), keys, cancellationToken);
        await CollectKeysAsync(context.TrackPlayHistory.Select(x => new Key(x.SourceId, x.TrackId)), keys, cancellationToken);

        var orphans = new List<TrackId>();
        foreach (var group in keys.GroupBy(k => k.Source))
        {
            // Unknown source (plugin not loaded this run): can't verify existence, so leave its rows alone.
            if (!sourcesById.TryGetValue(group.Key, out var source))
            {
                continue;
            }

            var trackIds = group.Select(k => k.Track).ToList();
            var live = await source.FilterExistingAsync(
                trackIds.Select(t => t.ToString()).ToList(), cancellationToken);
            orphans.AddRange(trackIds.Where(t => !live.Contains(t.ToString())));
        }

        if (orphans.Count == 0)
        {
            return;
        }

        // TrackId is globally unique, so an orphan is deleted from every metadata table by id alone.
        foreach (var chunk in orphans.Chunk(DeleteChunkSize))
        {
            await context.TrackRatings.Where(x => chunk.Contains(x.TrackId)).ExecuteDeleteAsync(cancellationToken);
            await context.TrackFavourites.Where(x => chunk.Contains(x.TrackId)).ExecuteDeleteAsync(cancellationToken);
            await context.TrackLoudnesses.Where(x => chunk.Contains(x.TrackId)).ExecuteDeleteAsync(cancellationToken);
            await context.TrackPlayHistory.Where(x => chunk.Contains(x.TrackId)).ExecuteDeleteAsync(cancellationToken);
        }
    }

    private static async Task CollectKeysAsync(
        IQueryable<Key> query, HashSet<(SourceId, TrackId)> keys, CancellationToken cancellationToken)
    {
        foreach (var key in await query.ToListAsync(cancellationToken))
        {
            keys.Add((key.SourceId, key.TrackId));
        }
    }

    private readonly record struct Key(SourceId SourceId, TrackId TrackId);
}