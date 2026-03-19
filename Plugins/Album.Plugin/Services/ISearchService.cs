// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.TypedIds;

namespace Album.Plugin.Services;

public interface ISearchService : IDisposable
{
    void AddAlbumsToSearchIndex(params List<Models.Album> albums);

    void RemoveAlbumsFromSearchIndex(params List<Models.Album> albums);

    List<AlbumId> SearchAlbums(string searchTerms);
}