// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Windows.Input;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using ReactiveUI;

namespace Playlist.Plugin;

public class PlaylistViewModel : ReactiveObject
{
    private readonly IMemoryMessageBus _messageBus;

    private Audora.Core.Models.Playlist _playlist;
    public Audora.Core.Models.Playlist Playlist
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

    public PlaylistViewModel(IMemoryMessageBus messageBus, Audora.Core.Models.Playlist playlist)
    {
        _messageBus = messageBus;
        
        _playlist = playlist;
        PlaylistSelectedCommand = ReactiveCommand.Create(PlaylistSelected);
    }
    
    public void UpdatePlaylist(Audora.Core.Models.Playlist updatedPlaylist)
    {
        _playlist = updatedPlaylist;
    }
    
    private void PlaylistSelected()
    {
        _messageBus.Publish(new MediaBrowserTrackCollectionChangedEvent(Playlist));
        _messageBus.Publish(new MediaBrowserViewChangedEvent(MediaBrowserViewType.Tracks));
    }
}