// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Windows.Input;
using Audora.AudioEngine;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Audora.Core.Models;
using Audora.ViewModels.Common;
using DynamicData;
using ReactiveUI;

namespace Audora.Controls;

public class TrackListViewModel : ReactiveObject
{
    private readonly IMemoryMessageBus _messageBus;
    private readonly IAudioPlayService _audioPlayService;
    private int _selectedTrackIndex;

    public ICommand BackToAlbumsCommand { get; }

    public ICommand ItemDoubleClickedCommand { get; }

    public int SelectedTrackIndex
    {
        get
        {
            if (_audioPlayService.PlayingTrackCollection is not null &&
                SelectedTrackCollection?.CollectionId != _audioPlayService.PlayingTrackCollection.CollectionId)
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
        IAudioPlayService audioPlayService)
    {
        _messageBus = messageBus;

        _messageBus.Subscribe<MediaBrowserTrackCollectionChangedEvent>(TrackCollectionChanged);
        _messageBus.Subscribe<TrackChangedEvent>(TrackChanged);

        _audioPlayService = audioPlayService;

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
            Tracks.AddRange(SelectedTrackCollection.OrderedTracks.Select(t => new TrackViewModel(t)));
        }

        TrackChanged(new TrackChangedEvent(_audioPlayService.PlayingTrackIndex));

        this.RaisePropertyChanged(nameof(SelectedTrackCollection));
    }

    private void TrackChanged(TrackChangedEvent e)
    {
        SelectedTrackIndex = e.TrackIndex;
    }
}