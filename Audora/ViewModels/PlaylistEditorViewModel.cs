// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Windows.Input;
using ReactiveUI;

namespace Audora.ViewModels;

public class PlaylistEditorViewModel
{
    public ObservableCollection<PlaylistViewModel> Playlists { get; } = [];
    
    public ObservableCollection<TrackViewModel> PlaylistTracks { get; } = [];
    
    public ICommand NewPlaylistCommand { get; }
    
    public ICommand CopyPlaylistCommand { get; }
    
    public ICommand DeletePlaylistCommand { get; }

    public PlaylistEditorViewModel()
    {
        NewPlaylistCommand = ReactiveCommand.Create(NewPlaylist);
        CopyPlaylistCommand = ReactiveCommand.Create(CopyPlaylist);
        DeletePlaylistCommand = ReactiveCommand.Create(DeletePlaylist);
    }
    
    private void NewPlaylist()
    {
     
        
    }

    private void CopyPlaylist()
    {
       
    }
    
    private void DeletePlaylist()
    {
       
    }
}