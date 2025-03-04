// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Events;
using Audora.Core.MessageBus;
using ReactiveUI;

namespace Audora.ViewModels;

public class AlbumTrackListSwitcherViewModel : ReactiveObject
{
    private AlbumTrackListView _currentView = AlbumTrackListView.Albums;

    public AlbumTrackListSwitcherViewModel(
        IMemoryMessageBus messageBus,
        AlbumListViewModel albumListViewModel,
        TrackListViewModel trackListViewModel)
    {
        messageBus.Subscribe<AlbumViewChangedEvent>(AlbumViewChanged);

        AlbumListViewModel = albumListViewModel;
        TrackListViewModel = trackListViewModel;
    }

    public AlbumListViewModel AlbumListViewModel { get; set; }

    public TrackListViewModel TrackListViewModel { get; set; }

    public bool ShowAlbums => _currentView == AlbumTrackListView.Albums;

    public bool ShowTracks => _currentView == AlbumTrackListView.Track;

    private void AlbumViewChanged(AlbumViewChangedEvent args)
    {
        _currentView = args.NewTrackListView;

        this.RaisePropertyChanged(nameof(ShowAlbums));
        this.RaisePropertyChanged(nameof(ShowTracks));
    }
}