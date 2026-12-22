// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Data.Repository;
using Aurena.Core.Reconciliation;
using Aurena.Core.TrackIndex;
using Aurena.Core.TypedIds;
using Microsoft.Extensions.DependencyInjection;
using Models = Albums.Plugin.Data.Models;

namespace Albums.Plugin.Tracks;

// Reconciles a single album's facets in the smart-playlist read model with the album's current state.
// Queued by AlbumTrackIndexer when a live push or a reconcile batch fails; the ReconciliationProcessor
// calls this with the album id. Re-fetches the album and re-pushes its facets — idempotent, so running
// it more than once is safe. A throw signals "try later"; returning signals the facets are in sync and
// the queue entry is removed.
internal sealed class AlbumIndexReconciliationHandler(IServiceScopeFactory scopeFactory, ITrackIndex index) : IReconciliationHandler
{
    public const string ReconciliationKind = "AlbumIndex";

    public string Kind => ReconciliationKind;

    public async Task ReconcileAsync(string targetId, CancellationToken cancellationToken = default)
    {
        if (!AlbumId.TryParse(targetId, out var albumId))
        {
            // A malformed id can never succeed; treat as done so it isn't re-attempted forever.
            return;
        }

        using var scope = scopeFactory.CreateScope();
        var repository = scope.ServiceProvider.GetRequiredService<IAlbumReader>();
        var album = await repository.GetAlbumByIdReadOnlyAsync(albumId);

        if (album is null)
        {
            // The album was deleted before reconciliation ran; nothing to index. Its track rows are removed
            // via TracksRemovedEvent, so completing here just clears the stale queue entry.
            return;
        }

        await index.UpsertAsync(AlbumFacetMapper.ToFacets(Models.AlbumSnapshot.From(album)), cancellationToken);
    }
}