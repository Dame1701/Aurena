// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Windows.Input;
using Audora.Core;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Audora.Core.Models;
using Audora.UI;
using DynamicData;
using ReactiveUI;

namespace Playlist.Plugin.TrackList;

public class PlaylistTrackListViewModel : ReactiveObject, IPluginDetailsViewModel
{
    private readonly IAudioPlayService _audioPlayService;
    private readonly IMemoryMessageBus _messageBus;
    private int _selectedTrackIndex;

    public PlaylistTrackListViewModel(
        IMemoryMessageBus messageBus,
        IAudioPlayService audioPlayService)
    {
        _messageBus = messageBus;
        _audioPlayService = audioPlayService;

        _messageBus.Subscribe<MediaBrowserTrackCollectionChangedEvent>(TrackCollectionChanged);
        _messageBus.Subscribe<TrackChangedEvent>(TrackChanged);

        BackToMainViewCommand = ReactiveCommand.Create(BackToPlaylists);
        ItemDoubleClickedCommand = ReactiveCommand.Create<int>(ItemDoubleClicked);
    }

    public ICommand BackToMainViewCommand { get; }
    public ICommand ItemDoubleClickedCommand { get; }

    public int SelectedTrackIndex
    {
        get => _selectedTrackIndex;
        set
        {
            if (_selectedTrackIndex == value)
            {
                return;
            }

            _selectedTrackIndex = value;
            this.RaisePropertyChanged();
            this.RaisePropertyChanged(nameof(SelectedItemIndex));
        }
    }

    public int SelectedItemIndex
    {
        get => _selectedTrackIndex;
        set
        {
            if (value >= 0)
            {
                SelectedTrackIndex = value;
            }
        }
    }

    public TrackCollection? SelectedTrackCollection { get; private set; }

    public ObservableCollection<PlaylistTrackItemViewModel> Items { get; } = [];

    private void BackToPlaylists()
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
        if (e.TrackCollection is not Models.Playlist playlist)
        {
            return;
        }

        SelectedTrackCollection = playlist;
        Items.Clear();
        Items.AddRange(playlist.OrderedTracks.Select(t => new PlaylistTrackItemViewModel(t)));

        TrackChanged(new TrackChangedEvent(_audioPlayService.PlayingTrackIndex));

        this.RaisePropertyChanged(nameof(SelectedTrackCollection));
    }

    private void TrackChanged(TrackChangedEvent e)
    {
        SelectedTrackIndex = e.TrackIndex;
    }
}
