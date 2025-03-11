// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Events;
using Audora.Core.MessageBus;
using ReactiveUI;

namespace Audora.ViewModels;

public class MediaBrowserViewModel : ReactiveObject
{
    private MediaBrowserViewType _currentViewType = MediaBrowserViewType.Albums;
    
    public MediaBrowserViewModel(
        IMemoryMessageBus messageBus,
        AlbumListViewModel albumListViewModel,
        PlaylistListViewModel playlistListViewModel,
        TrackListViewModel trackListViewModel,
        PlaylistEditorViewModel playlistEditorViewModel)
    {
        messageBus.Subscribe<MediaBrowserViewChangedEvent>(AlbumViewChanged);

        AlbumListViewModel = albumListViewModel;
        PlaylistListViewModel = playlistListViewModel;
        TrackListViewModel = trackListViewModel;
        
        PlaylistEditorViewModel = playlistEditorViewModel;
    }
    
    public AlbumListViewModel AlbumListViewModel { get; }
    
    public PlaylistListViewModel PlaylistListViewModel { get; }

    public TrackListViewModel TrackListViewModel { get; }

    public PlaylistEditorViewModel PlaylistEditorViewModel { get; }
    
    public bool ShowAlbums => _currentViewType == MediaBrowserViewType.Albums;

    public bool ShowPlaylists => _currentViewType == MediaBrowserViewType.Playlists;
    
    public bool ShowTracks => _currentViewType == MediaBrowserViewType.Tracks;

    private void AlbumViewChanged(MediaBrowserViewChangedEvent args)
    {
        _currentViewType = args.ViewType;

        this.RaisePropertyChanged(nameof(ShowAlbums));
        this.RaisePropertyChanged(nameof(ShowPlaylists));
        this.RaisePropertyChanged(nameof(ShowTracks));
    }
}