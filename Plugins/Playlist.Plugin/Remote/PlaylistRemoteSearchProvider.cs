// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Remote;
using Audora.Core.Remote.Dtos;
using Playlist.Plugin.Services;

namespace Playlist.Plugin.Remote;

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
                $"{p.OrderedTracks.Count} tracks"))
            .Cast<RemoteSearchResult>();

        return Task.FromResult(results);
    }
}
