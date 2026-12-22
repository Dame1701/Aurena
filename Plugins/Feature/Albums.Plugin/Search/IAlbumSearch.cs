// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Abstractions;
using Aurena.Core.TypedIds;
using Models = Albums.Plugin.Data.Models;

namespace Albums.Plugin.Search;

// Writing to the search index: the commands that keep it in step with the library.
internal interface IAlbumSearchIndex
{
    void ClearIndex();

    void AddAlbumsToSearchIndex(params List<Models.AlbumSnapshot> albums);

    void RemoveAlbumsFromSearchIndex(params List<AlbumId> albumIds);

    void AddTracksToSearchIndex(IEnumerable<(ITrack track, Models.AlbumSnapshot album)> tracks);

    void RemoveTracksFromSearchIndex(IEnumerable<TrackId> trackIds);
}

// Asking the search index: queries that change nothing, so a view model can be handed this and no more.
internal interface IAlbumSearch
{
    IReadOnlyList<AlbumId> SearchAlbums(string searchTerms);

    IReadOnlyList<(TrackId TrackId, AlbumId CollectionId)> SearchTracks(string searchTerms, int max = 20);

    IReadOnlySet<AlbumId> GetIndexedAlbumIds(IReadOnlyCollection<AlbumId> candidates);
}
