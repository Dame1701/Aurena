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
using DynamicData;
using ReactiveUI;

namespace Audora.ViewModels;

public class TrackListViewModel : ReactiveObject
{
    private readonly IMemoryMessageBus _messageBus;
    private readonly IAlbumPlayService _albumPlayService;
    
    public ICommand BackToAlbumsCommand { get; }

    public ICommand ItemDoubleClickedCommand { get; }

    public TrackViewModel? SelectedTrack { get; set; }

    public Album? SelectedAlbum { get; private set; }

    public ObservableCollection<TrackViewModel> Tracks { get; } = [];

    public TrackListViewModel(
        IMemoryMessageBus messageBus,
        IAlbumPlayService albumPlayService)
    {
        _messageBus = messageBus;
        _messageBus.Subscribe<AlbumChangedEvent>(AlbumChanged);
        _messageBus.Subscribe<TrackChangedEvent>(TrackChanged);

        _albumPlayService = albumPlayService;
        
        BackToAlbumsCommand = ReactiveCommand.Create(BackToAlbums);
        ItemDoubleClickedCommand = ReactiveCommand.Create(ItemDoubleClicked);
    }

    private void BackToAlbums()
    {
        _messageBus.Publish(new AlbumViewChangedEvent(AlbumTrackListView.Albums));
    }

    private void ItemDoubleClicked()
    {
        if (SelectedAlbum is null || SelectedTrack is null)
        {
            return;
        }
        
        _messageBus.Publish(new MediaAlbumChangedEvent(SelectedAlbum));
        _messageBus.Publish(new TrackChangedEvent(SelectedTrack.Track));
    }

    private void AlbumChanged(AlbumChangedEvent e)
    {
        SelectedAlbum = e.Album;
        Tracks.Clear();

        if (SelectedAlbum is not null)
        {
            Tracks.AddRange(SelectedAlbum.Tracks
                .OrderBy(t => t.Index)
                .Select(t => new TrackViewModel(t)));
        }
        
        TrackChanged(new TrackChangedEvent(_albumPlayService.SelectedTrack));
        
        this.RaisePropertyChanged(nameof(SelectedAlbum));
    }

    private void TrackChanged(TrackChangedEvent e)
    {
        SelectedTrack = Tracks.FirstOrDefault(t => t.Track.Id == e.NewTrack?.Id);
        this.RaisePropertyChanged(nameof(SelectedTrack));
    }
}