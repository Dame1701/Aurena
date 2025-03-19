// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Models;
using ReactiveUI;

namespace Audora.ViewModels;

public class PlaylistEditViewModel : ReactiveObject
{
    public string Name => Playlist.Name;
    
    public Playlist Playlist { get; set; }

    public PlaylistEditViewModel(Playlist playlist)
    {
        Playlist = playlist;
    }
}