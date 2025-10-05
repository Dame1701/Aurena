// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Windows.Input;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Playlist.Plugin.Editor;
using ReactiveUI;

namespace Playlist.Plugin;

public class PlaylistViewModel : ReactiveObject
{
    private readonly IMemoryMessageBus _messageBus;

    private Models.Playlist _playlist;
    public Models.Playlist Playlist
    {
        get => _playlist;
        set
        {
            _playlist = value;
            this.RaisePropertyChanged();
        }
    }
    
    public ICommand PlaylistSelectedCommand { get; }
    
    public string Name => Playlist.Name;

    public PlaylistViewModel(IMemoryMessageBus messageBus, Models.Playlist playlist)
    {
        _messageBus = messageBus;
        
        _playlist = playlist;
        PlaylistSelectedCommand = ReactiveCommand.Create(PlaylistSelected);
    }
    
    public void UpdatePlaylist(Models.Playlist updatedPlaylist)
    {
        _playlist = updatedPlaylist;
    }

    public void SyncTracks(ObservableCollection<TrackItemViewModel> tracks)
    {
        _playlist.SyncTracks(tracks.Select(x => x.PlaylistTrack).ToList());
    }
    
    private void PlaylistSelected()
    {
        _messageBus.Publish(new MediaBrowserTrackCollectionChangedEvent(Playlist));
        _messageBus.Publish(new MediaBrowserViewChangedEvent(MediaBrowserViewType.Tracks));
    }
}