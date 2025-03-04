// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Models;

namespace Audora.Core.Services;

public interface ISearchService : IDisposable
{
    void AddAlbumsToSearchIndex(params List<Album> albums);
    
    List<Guid> SearchAlbums(string searchTerms);
}