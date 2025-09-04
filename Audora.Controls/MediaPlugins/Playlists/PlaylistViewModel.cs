// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Windows.Input;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Audora.Core.Models;
using ReactiveUI;

namespace Audora.Controls.MediaPlugins;

public class PlaylistViewModel : ReactiveObject
{
    private readonly IMemoryMessageBus _messageBus;

    private Playlist _playlist;
    public Playlist Playlist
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

    public PlaylistViewModel(IMemoryMessageBus messageBus, Playlist playlist)
    {
        _messageBus = messageBus;
        
        _playlist = playlist;
        PlaylistSelectedCommand = ReactiveCommand.Create(PlaylistSelected);
    }
    
    public void UpdatePlaylist(Playlist updatedPlaylist)
    {
        _playlist = updatedPlaylist;
    }
    
    private void PlaylistSelected()
    {
        _messageBus.Publish(new MediaBrowserTrackCollectionChangedEvent(Playlist));
        _messageBus.Publish(new MediaBrowserViewChangedEvent(MediaBrowserViewType.Tracks));
    }
}