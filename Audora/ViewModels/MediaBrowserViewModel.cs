// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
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
        TrackListViewModel trackListViewModel,
        PlaylistEditorViewModel playlistEditorViewModel)
    {
        messageBus.Subscribe<MediaBrowserViewChangedEvent>(AlbumViewChanged);

        AlbumListViewModel = albumListViewModel;
        TrackListViewModel = trackListViewModel;
        PlaylistEditorViewModel = playlistEditorViewModel;
    }
    
    public AlbumListViewModel AlbumListViewModel { get; }

    public TrackListViewModel TrackListViewModel { get; }

    public PlaylistEditorViewModel PlaylistEditorViewModel { get; }
    
    public bool ShowAlbums => _currentViewType == MediaBrowserViewType.Albums;

    public bool ShowTracks => _currentViewType == MediaBrowserViewType.Track;

    private void AlbumViewChanged(MediaBrowserViewChangedEvent args)
    {
        _currentViewType = args.ViewTypeType;

        this.RaisePropertyChanged(nameof(ShowAlbums));
        this.RaisePropertyChanged(nameof(ShowTracks));
    }
}