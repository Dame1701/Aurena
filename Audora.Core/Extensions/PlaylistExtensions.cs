// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Models;

namespace Audora.Core.Extensions;

public static class PlaylistExtensions
{
    public static Album ConvertToAlbum(this Playlist playlist)
    {
        for (var i = 0; i < playlist.Tracks.Count; ++i)
        {
            playlist.Tracks[i].Index = i + 1;
        }
        
        var playlistAlbum = new Album(playlist.PlaylistAlbumId, playlist.Name)
        {
            Tracks = playlist.Tracks
        };
        
        return playlistAlbum;
    }
}