// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Album.Plugin.Data.Repository;
using Aurena.Core.Remote;
using Aurena.Core.Remote.Dtos;
using Aurena.Core.TypedIds;
using Microsoft.Extensions.DependencyInjection;
using Models = Album.Plugin.Data.Models;

namespace Album.Plugin.Search;

internal sealed class AlbumRemoteSearchProvider(ISearchService searchService, IServiceScopeFactory scopeFactory)
    : IRemoteSearchProvider, IJukeboxTrackSource
{
    public string ProviderName => "Albums";

    public IReadOnlyCollection<string> JukeboxTrackTypes => ["track"];

    public async Task<IEnumerable<RemoteSearchResult>> SearchAsync(string query, CancellationToken ct = default)
    {
        var albumIds = searchService.SearchAlbums(query);
        var trackResults = searchService.SearchTracks(query);

        var results = new List<RemoteSearchResult>();

        await using var scope = scopeFactory.CreateAsyncScope();
        var repo = scope.ServiceProvider.GetRequiredService<IAlbumRepository>();

        foreach (var albumId in albumIds)
        {
            var album = await repo.GetAlbumByIdAsync(albumId);
            if (album is null)
            {
                continue;
            }

            results.Add(new RemoteSearchResult(
                album.CollectionId.ToString(),
                "album",
                album.Name,
                album.Artist,
                null));
        }

        var distinctAlbumIds = trackResults.Select(r => r.CollectionId).Distinct().ToList();
        var albumCache = new Dictionary<AlbumId, Models.Album>();
        foreach (var albumId in distinctAlbumIds)
        {
            if (albumCache.ContainsKey(albumId))
            {
                continue;
            }

            var album = await repo.GetAlbumByIdAsync(albumId);
            if (album is not null)
            {
                albumCache[albumId] = album;
            }
        }

        foreach (var (trackId, albumId) in trackResults)
        {
            if (!albumCache.TryGetValue(albumId, out var album))
            {
                continue;
            }

            var track = album.OrderedTracks.FirstOrDefault(t => t.Id == trackId);
            if (track is null)
            {
                continue;
            }

            results.Add(new RemoteSearchResult(
                trackId.ToString(),
                "track",
                track.Name,
                album.Artist,
                album.Name,
                album.CollectionId.ToString()));
        }

        return results;
    }
}