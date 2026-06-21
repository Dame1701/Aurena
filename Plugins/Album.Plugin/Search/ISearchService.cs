// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.TypedIds;
using Models = Album.Plugin.Data.Models;

namespace Album.Plugin.Search;

internal interface ISearchService : IDisposable
{
    void ClearIndex();

    void AddAlbumsToSearchIndex(params List<Models.Album> albums);

    void RemoveAlbumsFromSearchIndex(params List<Models.Album> albums);

    List<AlbumId> SearchAlbums(string searchTerms);

    void AddTracksToSearchIndex(IEnumerable<(Models.AlbumTrack track, Models.Album album)> tracks);

    void RemoveTracksFromSearchIndex(IEnumerable<TrackId> trackIds);

    List<(TrackId TrackId, AlbumId CollectionId)> SearchTracks(string searchTerms);

    IReadOnlySet<AlbumId> GetIndexedAlbumIds(IReadOnlyCollection<AlbumId> candidates);
}