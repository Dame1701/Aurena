// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using ReactiveUI;

namespace MusicPlayer.ViewModels;

public class MainWindowViewModel(
    PlayerTransportViewModel playerTransportViewModel, 
    AlbumTrackListSwitcherViewModel albumTrackListSwitcherViewModel) : ReactiveObject
{
    public PlayerTransportViewModel PlayerTransportViewModel { get; } = playerTransportViewModel;
    
    public AlbumTrackListSwitcherViewModel AlbumTrackListSwitcherViewModel { get; } = albumTrackListSwitcherViewModel;
}