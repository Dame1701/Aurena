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
    private int _selectedTrackIndex;

    public ICommand BackToAlbumsCommand { get; }

    public ICommand ItemDoubleClickedCommand { get; }

    public int SelectedTrackIndex
    {
        get
        {
            if (_albumPlayService.PlayingTrackCollection is not null &&
                SelectedTrackCollection?.CollectionId != _albumPlayService.PlayingTrackCollection.CollectionId)
            {
                return _selectedTrackIndex;
            }

            return _selectedTrackIndex;
        }
        set
        {
            if (_selectedTrackIndex == value)
            {
                return;
            }

            _selectedTrackIndex = value;
            this.RaisePropertyChanged();
        }
    }

    public ITrackCollection? SelectedTrackCollection { get; private set; }

    public ObservableCollection<TrackViewModel> Tracks { get; } = [];

    public TrackListViewModel(
        IMemoryMessageBus messageBus,
        IAlbumPlayService albumPlayService)
    {
        _messageBus = messageBus;

        _messageBus.Subscribe<MediaBrowserTrackCollectionChangedEvent>(TrackCollectionChanged);
        _messageBus.Subscribe<TrackChangedEvent>(TrackChanged);

        _albumPlayService = albumPlayService;

        BackToAlbumsCommand = ReactiveCommand.Create(BackToAlbums);
        ItemDoubleClickedCommand = ReactiveCommand.Create<int>(ItemDoubleClicked);
    }

    private void BackToAlbums()
    {
        _messageBus.Publish(new MediaBrowserViewChangedEvent(MediaBrowserViewType.MediaPanels));
    }

    private void ItemDoubleClicked(int selectedTrackIndex)
    {
        if (SelectedTrackCollection is null)
        {
            return;
        }

        _messageBus.Publish(new MediaEngineTrackChangedEvent(SelectedTrackCollection, selectedTrackIndex));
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

        TrackChanged(new TrackChangedEvent(_albumPlayService.PlayingTrackIndex));

        this.RaisePropertyChanged(nameof(SelectedTrackCollection));
    }

    private void TrackChanged(TrackChangedEvent e)
    {
        SelectedTrackIndex = e.TrackIndex;
    }
}