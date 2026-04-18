// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Album.Plugin.Repository;
using Album.Plugin.Services;
using Audora.Core.Remote;
using Audora.Core.TypedIds;
using Microsoft.Extensions.DependencyInjection;

namespace Album.Plugin.Remote;

internal sealed class AlbumRemoteSearchProvider : IRemoteSearchProvider
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ISearchService _searchService;

    public AlbumRemoteSearchProvider(ISearchService searchService, IServiceScopeFactory scopeFactory)
    {
        _searchService = searchService;
        _scopeFactory = scopeFactory;
    }

    public string ProviderName => "Albums";

    public async Task<IEnumerable<RemoteSearchResult>> SearchAsync(string query, CancellationToken ct = default)
    {
        var albumIds = _searchService.SearchAlbums(query);
        var trackResults = _searchService.SearchTracks(query);

        var results = new List<RemoteSearchResult>();

        await using var scope = _scopeFactory.CreateAsyncScope();
        var repo = scope.ServiceProvider.GetRequiredService<AlbumRepository>();

        foreach (var albumId in albumIds)
        {
            var album = await repo.GetAlbumByIdAsync(albumId);
            if (album is null) continue;
            results.Add(new RemoteSearchResult(
                album.Id.ToString(),
                "album",
                album.Name,
                album.Artist,
                null));
        }

        var distinctAlbumIds = trackResults.Select(r => r.AlbumId).Distinct().ToList();
        var albumCache = new Dictionary<AlbumId, Models.Album>();
        foreach (var albumId in distinctAlbumIds)
        {
            if (albumCache.ContainsKey(albumId)) continue;
            var album = await repo.GetAlbumByIdAsync(albumId);
            if (album is not null) albumCache[albumId] = album;
        }

        foreach (var (trackId, albumId) in trackResults)
        {
            if (!albumCache.TryGetValue(albumId, out var album)) continue;
            var track = album.OrderedTracks.FirstOrDefault(t => t.Id == trackId);
            if (track is null) continue;
            results.Add(new RemoteSearchResult(
                trackId.ToString(),
                "track",
                track.Name ?? string.Empty,
                album.Artist,
                album.Name));
        }

        return results;
    }
}
