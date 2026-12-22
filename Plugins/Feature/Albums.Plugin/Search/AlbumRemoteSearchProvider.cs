// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Albums;
using Aurena.Core.Remote;
using Aurena.Core.Remote.Dtos;

namespace Albums.Plugin.Search;

// The assistant's and remote API's view of the album library. It reads the same resident snapshots as the
// in-app and global search (AlbumLibraryQueryService), so a query costs one batched track lookup rather than
// a database load per hit.
internal sealed class AlbumRemoteSearchProvider(AlbumLibraryQueryService queryService)
    : IRemoteSearchProvider, IJukeboxTrackSource
{
    // Albums and tracks are each capped, so a one-letter query cannot return the whole library.
    private const int MaxResultsPerKind = 20;

    public IReadOnlyCollection<string> JukeboxTrackTypes => ["track"];
    public string ProviderName => AlbumsTab.Name;

    public async Task<IEnumerable<RemoteSearchResult>> SearchAsync(string query, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var hits = await queryService.SearchForResultsAsync(query);
        ct.ThrowIfCancellationRequested();

        var albums = hits.Albums.Take(MaxResultsPerKind).Select(album => new RemoteSearchResult(
            album.CollectionId.ToString(),
            "album",
            album.Name,
            album.Artist,
            null));

        var tracks = hits.Tracks.Take(MaxResultsPerKind).Select(hit => new RemoteSearchResult(
            hit.Track.Id.ToString(),
            "track",
            hit.Track.Name,
            hit.Album.Artist,
            hit.Album.Name,
            hit.Album.CollectionId.ToString()));

        return [.. albums, .. tracks];
    }
}
