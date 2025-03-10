// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Models;
using Audora.Core.TypedIds;

namespace Audora.Core.Services;

public interface IMediaLibrary
{
    List<Album> Albums { get; }
    
    string DirectoryPath { get; set; }

    Album? GetAlbum(AlbumId albumId);
    
    void GetAlbumsFromDb();

    void SearchAlbums(string searchTerms);
    
    void Scan();

    void Stop();
}