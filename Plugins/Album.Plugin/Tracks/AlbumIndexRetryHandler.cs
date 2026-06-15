// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Album.Plugin.Data.Repository;
using Aurena.Core.Retry;
using Aurena.Core.SmartPlaylists;
using Aurena.Core.TypedIds;
using Microsoft.Extensions.DependencyInjection;

namespace Album.Plugin.Tracks;

// Retries indexing a single album into the smart-playlist facet read model. Queued by AlbumTrackIndexer
// when a live push or a reconcile batch fails; the retry processor calls this with the album id. Re-fetches
// the album's current state and re-pushes its facets — idempotent, so running it more than once is safe.
// A throw signals "retry later"; returning signals success and the queue entry is removed.
internal sealed class AlbumIndexRetryHandler(IServiceScopeFactory scopeFactory, ITrackIndex index) : IRetryHandler
{
    public const string RetryKind = "AlbumIndex";

    public string Kind => RetryKind;

    public async Task RetryAsync(string targetId, CancellationToken cancellationToken = default)
    {
        if (!AlbumId.TryParse(targetId, out var albumId))
        {
            // A malformed id can never succeed; treat as done so it doesn't retry forever.
            return;
        }

        using var scope = scopeFactory.CreateScope();
        var repository = scope.ServiceProvider.GetRequiredService<IAlbumRepository>();
        var album = await repository.GetAlbumByIdReadOnlyAsync(albumId).ConfigureAwait(false);

        if (album is null)
        {
            // The album was deleted before the retry ran; nothing to index. Its track rows are removed via
            // TracksRemovedEvent, so completing here just clears the stale retry entry.
            return;
        }

        await index.UpsertAsync(AlbumFacetMapper.ToFacets(album), cancellationToken).ConfigureAwait(false);
    }
}
