// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Models;
using ReactiveUI;

namespace Audora.ViewModels;

public class PlaylistViewModel : ReactiveObject
{
    public required Playlist Playlist { get; set; }
    
    public string Name => Playlist.Name;
}