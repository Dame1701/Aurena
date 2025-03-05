// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Input;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Audora.Core.Models;
using Audora.Core.Services;
using Audora.Services;
using DynamicData;
using ReactiveUI;

namespace Audora.ViewModels;

public class TrackListViewModel : ReactiveObject
{
    private readonly IMemoryMessageBus _messageBus;

    public ICommand BackToAlbumsCommand { get; }

    public ICommand ItemDoubleClickedCommand { get; }

    public TrackViewModel? SelectedTrack { get; set; }

    public Album? SelectedAlbum { get; private set; }

    public ObservableCollection<TrackViewModel> Tracks { get; private set; } = [];

    public TrackListViewModel(
        IMemoryMessageBus messageBus)
    {
        _messageBus = messageBus;
        _messageBus.Subscribe<AlbumChangedEvent>(AlbumChanged);
        _messageBus.Subscribe<TrackChangedEvent>(TrackChanged);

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
        
        _messageBus.Publish(new PlayingAlbumChangedEvent(SelectedAlbum));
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
        
        this.RaisePropertyChanged(nameof(SelectedAlbum));
    }

    private void TrackChanged(TrackChangedEvent e)
    {
        // TODO check we are on the same album and change
        SelectedTrack = Tracks.FirstOrDefault(t => t.Track.Id == e.NewTrack?.Id);
        this.RaisePropertyChanged(nameof(SelectedTrack));
    }
}