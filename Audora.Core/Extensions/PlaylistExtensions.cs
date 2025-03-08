// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Models;

namespace Audora.Core.Extensions;

public static class PlaylistExtensions
{
    public static Album ConvertToAlbum(this Playlist playlist)
    {
        var playlistAlbum = new Album(playlist.PlaylistAlbumId, playlist.Name)
        {
            Tracks = playlist.Tracks
        };
        
        return playlistAlbum;
    }
}