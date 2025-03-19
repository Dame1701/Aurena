// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Input;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Audora.Core.Models;
using DynamicData;
using ReactiveUI;

namespace Audora.ViewModels;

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
    
    public ICommand DeleteTrackCommand { get; }
    
    public string Name => Playlist.Name;

    public ObservableCollection<PlaylistTrackViewModel> Tracks { get; } = [];

    public PlaylistViewModel(IMemoryMessageBus messageBus, ICommand deleteTrackCommand, Playlist playlist)
    {
        _messageBus = messageBus;
        
        Playlist = playlist;
        
        DeleteTrackCommand = deleteTrackCommand;
        
        PlaylistSelectedCommand = ReactiveCommand.Create(PlaylistSelected);

        foreach (var track in Playlist.OrderedTracks)
        {
            Tracks.Add(new PlaylistTrackViewModel(track, deleteTrackCommand));
        }
    }
    
    public void UpdatePlaylist(Playlist updatedPlaylist)
    {
        _playlist = updatedPlaylist;
        
        Tracks.Clear();
        Tracks.AddRange(_playlist.OrderedTracks.Select(x => new PlaylistTrackViewModel(x, DeleteTrackCommand)));
    }
    
    /*
    public void AddTrack(Track track, TrackViewModel? targetTrackVm = null)
    {
        var trackVm = new TrackViewModel(track, DeleteTrackCommand);

        if (targetTrackVm != null)
        {
            var targetIndex = Tracks.IndexOf(targetTrackVm);
            if (targetIndex >= 0)
            {
                Tracks.Insert(targetIndex, trackVm); 
            }
        }
        else
        {
            Tracks.Add(trackVm);
        }
    }
*/
    /*
    public void DeleteTrack(TrackViewModel track)
    {
       Tracks.Remove(track);
    }
    */
    public void ReorderTrack(TrackViewModel trackVm, TrackViewModel? targetTrackVm = null)
    {
        /*
        var tracksList = Playlist.OrderedTracks.ToList();

        if (targetTrackVm is not null)
        {
            var oldIndex = tracksList.IndexOf(trackVm.Track);
            var newIndex = tracksList.IndexOf(targetTrackVm.Track);

            if (oldIndex == -1 || newIndex == -1 || oldIndex == newIndex)
            {
                return;
            }

            tracksList.RemoveAt(oldIndex);
            tracksList.Insert(newIndex, trackVm);
        }
        else
        {
            var oldIndex = tracksList.IndexOf(trackVm);
            tracksList.RemoveAt(oldIndex);
            tracksList.Insert(tracksList.Count, trackVm);
        }
        
        
        
        
        //Playlist.UpdateTracks(Tracks.Select(x => x.Track));
        */
    }
    
    private void PlaylistSelected()
    {
        _messageBus.Publish(new MediaBrowserTrackCollectionChangedEvent(Playlist));
        _messageBus.Publish(new MediaBrowserViewChangedEvent(MediaBrowserViewType.Tracks));
    }
}