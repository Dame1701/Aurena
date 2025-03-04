// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Models;

namespace Audora.Core.Services;

public interface IMediaLibrary
{
    List<Album> Albums { get; }
    
    string DirectoryPath { get; set; }

    void GetAlbumsFromDb();

    void SearchAlbums(string searchTerms);
    
    void Scan();

    void Stop();
}