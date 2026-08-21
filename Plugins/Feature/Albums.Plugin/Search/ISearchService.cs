// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Core.Abstractions;
using Aurena.Core.TypedIds;
using Models = Albums.Plugin.Data.Models;

namespace Albums.Plugin.Search;

internal interface ISearchService : IDisposable
{
    void ClearIndex();

    void AddAlbumsToSearchIndex(params List<Models.AlbumSnapshot> albums);

    void RemoveAlbumsFromSearchIndex(params List<AlbumId> albumIds);

    List<AlbumId> SearchAlbums(string searchTerms);

    void AddTracksToSearchIndex(IEnumerable<(ITrack track, Models.AlbumSnapshot album)> tracks);

    void RemoveTracksFromSearchIndex(IEnumerable<TrackId> trackIds);

    List<(TrackId TrackId, AlbumId CollectionId)> SearchTracks(string searchTerms, int max = 20);

    IReadOnlySet<AlbumId> GetIndexedAlbumIds(IReadOnlyCollection<AlbumId> candidates);
}