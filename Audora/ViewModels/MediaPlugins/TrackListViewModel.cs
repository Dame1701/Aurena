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

    // TODO make it so we enable the controls for playback but we don't actually change the album or track until the play button is pressed
    private TrackViewModel? _selectedTrack;

    public TrackViewModel? SelectedTrack
    {
        get => _selectedTrack;
        set => _selectedTrack = value;
    }

    public ITrackCollection? SelectedTrackCollection { get; private set; }

    public ObservableCollection<TrackViewModel> Tracks { get; } = [];

    public TrackListViewModel(
        IMemoryMessageBus messageBus,
        IAlbumPlayService albumPlayService)
    {
        _messageBus = messageBus;
        
        _messageBus.Subscribe<MediaBrowserTrackCollectionChangedEvent>(TrackCollectionChanged);
        _messageBus.Subscribe<MediaBrowserAlbumUpdatedEvent>(AlbumUpdated);
        _messageBus.Subscribe<TrackChangedEvent>(TrackChanged);

        _albumPlayService = albumPlayService;

        BackToAlbumsCommand = ReactiveCommand.Create(BackToAlbums);
        ItemDoubleClickedCommand = ReactiveCommand.Create(ItemDoubleClicked);
    }

    private void BackToAlbums()
    {
        _messageBus.Publish(new MediaBrowserViewChangedEvent(MediaBrowserViewType.MediaPanels));
    }

    private void ItemDoubleClicked()
    {
        if (SelectedTrackCollection is null || SelectedTrack is null)
        {
            return;
        }
        
        _messageBus.Publish(new MediaEngineTrackChangedEvent(SelectedTrackCollection, SelectedTrack.Track));
    }

    private void TrackCollectionChanged(MediaBrowserTrackCollectionChangedEvent e)
    {
        if (e.TrackCollection is not null && e.TrackCollection.CollectionId == SelectedTrackCollection?.CollectionId)
        {
            return;
        }

        SelectedTrackCollection = e.TrackCollection;
        Tracks.Clear();

        if (SelectedTrackCollection is not null)
        {
            Tracks.AddRange(SelectedTrackCollection.Tracks
                .OrderBy(t => t.Index)
                .Select(t => new TrackViewModel(t)));
        }

        TrackChanged(new TrackChangedEvent(_albumPlayService.SelectedTrack));

        this.RaisePropertyChanged(nameof(SelectedTrackCollection));
    }

    private void AlbumUpdated(MediaBrowserAlbumUpdatedEvent e)
    {
        /*
        if (e.Album.Id != SelectedAlbum?.Id)
        {
            return;
        }

        Tracks.Clear();

        Tracks.AddRange(e.Album.Tracks
            .OrderBy(t => t.Index)
            .Select(t => new TrackViewModel(t)));
            */
    }
    
    private void TrackChanged(TrackChangedEvent e)
    {
        SelectedTrack = Tracks.FirstOrDefault(t => t.Track.Id == e.NewTrack?.Id);
        this.RaisePropertyChanged(nameof(SelectedTrack));
    }
}