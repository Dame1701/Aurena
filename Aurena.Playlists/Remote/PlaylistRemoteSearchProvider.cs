// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Remote;
using Aurena.Core.Remote.Dtos;
using Aurena.Playlists.Services;

namespace Aurena.Playlists.Remote;

internal sealed class PlaylistRemoteSearchProvider(PlaylistMediaLibrary library) : IRemoteSearchProvider
{
    public string ProviderName => "Playlists";

    public Task<IEnumerable<RemoteSearchResult>> SearchAsync(string query, CancellationToken ct = default)
    {
        var results = library.SearchPlaylists(query)
            .Select(p => new RemoteSearchResult(
                p.CollectionId.ToString(),
                "playlist",
                p.Name,
                null,
                $"{p.OrderedTracks.Count} tracks"));

        return Task.FromResult(results);
    }
}