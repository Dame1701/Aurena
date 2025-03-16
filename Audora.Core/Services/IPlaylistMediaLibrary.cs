// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Models;
using Audora.Core.TypedIds;

namespace Audora.Core.Services;

public interface IPlaylistMediaLibrary
{
    List<Playlist> Playlists { get; }

    Playlist? GetPlaylist(PlaylistId id);
    
    void GetPlaylistsFromDb();
}