// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using MusicPlayer.Core.Models;

namespace MusicPlayer.Core.Services;

public interface ISearchService : IDisposable
{
    void AddAlbumsToSearchIndex(params List<Album> albums);
    
    List<Guid> SearchAlbums(string searchTerms);
}