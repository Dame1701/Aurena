// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Models;
using Audora.Core.TypedIds;

namespace Audora.Core.Services;

public interface ISearchService : IDisposable
{
    void AddAlbumsToSearchIndex(params List<Album> albums);

    void RemoveAlbumsFromSearchIndex(params List<Album> albums);
    
    List<AlbumId> SearchAlbums(string searchTerms);
}