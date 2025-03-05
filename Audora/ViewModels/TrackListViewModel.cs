// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Input;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Audora.Core.Models;
using Audora.Services;
using ReactiveUI;

namespace Audora.ViewModels;

public class TrackListViewModel : ReactiveObject
{
    private readonly IAlbumPlayService _albumPlayService;
    private readonly IMemoryMessageBus _messageBus;

    private readonly PlayerTransportViewModel _playerTransportViewModel;

    public ICommand BackToAlbumsCommand { get; }

    public ICommand ItemDoubleClickedCommand { get; }

    public TrackViewModel? SelectedTrack { get; set; }

    public Album? SelectedAlbum => _albumPlayService.SelectedAlbum;

    public ObservableCollection<TrackViewModel> Tracks => _albumPlayService.Tracks;

    public TrackListViewModel(
        IMemoryMessageBus messageBus,
        IAlbumPlayService albumPlayService,
        PlayerTransportViewModel playerTransportViewModel)
    {
        _messageBus = messageBus;
        _messageBus.Subscribe<AlbumChangedEvent>(AlbumChanged);
        _messageBus.Subscribe<TrackChangedEvent>(TrackChanged);

        _albumPlayService = albumPlayService;
        _playerTransportViewModel = playerTransportViewModel;

        BackToAlbumsCommand = ReactiveCommand.Create(BackToAlbums);
        ItemDoubleClickedCommand = ReactiveCommand.Create(ItemDoubleClicked);
    }

    private void BackToAlbums()
    {
        _messageBus.Publish(new AlbumViewChangedEvent(AlbumTrackListView.Albums));
    }

    private void ItemDoubleClicked()
    {
        if (SelectedTrack is null)
        {
            return;
        }
        
        _messageBus.Publish(new TrackChangedEvent(SelectedTrack.Track));
        
        /*
        if (SelectedTrack is null)
        {
            return;
        }

        _albumPlayService.SelectedTrack = SelectedTrack;
        _playerTransportViewModel.LoadTrack(SelectedTrack.Track);
        _playerTransportViewModel.PlayPauseCommand.Execute(null);
        */
    }

    private void AlbumChanged(AlbumChangedEvent e)
    {
        this.RaisePropertyChanged(nameof(SelectedAlbum));
    }

    private void TrackChanged(TrackChangedEvent e)
    {
        SelectedTrack = Tracks.FirstOrDefault(t => t.Track.Id == e.NewTrack?.Id);
        this.RaisePropertyChanged(nameof(SelectedTrack));
    }
}