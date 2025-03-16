// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Reactive.Linq;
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
    
    private readonly SourceList<TrackViewModel> _tracks = new();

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
    
    public ICommand? DeleteTrackCommand { get; }
    
    public string Name => Playlist.Name;

    public ReadOnlyObservableCollection<TrackViewModel> Tracks { get; private set; }

    public PlaylistViewModel(IMemoryMessageBus messageBus, ICommand? deleteTrackCommand, Playlist playlist)
    {
        _messageBus = messageBus;
        
        Playlist = playlist;
        
        DeleteTrackCommand = deleteTrackCommand;
        
        PlaylistSelectedCommand = ReactiveCommand.Create(PlaylistSelected);
        
        _tracks.AddRange(playlist.Tracks.Select(x => new TrackViewModel(x, DeleteTrackCommand)));
        
        var tracksObservable = _tracks.Connect()
            .ObserveOn(RxApp.MainThreadScheduler);
        
        tracksObservable
            .Bind(out var tracks)
            .Subscribe(changeSet =>
            {
                foreach (var change in changeSet)
                {
                    switch (change.Reason)
                    {
                        case ListChangeReason.Add:
                        {
                            Playlist.Tracks.Add(change.Item.Current.Track);
                            break;
                        }
                        case ListChangeReason.Remove:
                        {
                            var removedTrack = Playlist.Tracks.FirstOrDefault(t => t.Id == change.Item.Current.Track.Id);
                            if (removedTrack != null)
                            {
                                Playlist.Tracks.Remove(removedTrack);
                            }
                            break;
                        }
                    }
                }
            });

        Tracks = tracks;
    }
    
    public void AddTrack(Track track, TrackViewModel? targetTrackVm = null)
    {
        var trackVm = new TrackViewModel(track, DeleteTrackCommand);

        if (targetTrackVm != null)
        {
            var targetIndex = Tracks.IndexOf(targetTrackVm);
            if (targetIndex >= 0)
            {
                _tracks.Insert(targetIndex, trackVm); 
            }
        }
        else
        {
            _tracks.Add(trackVm);
        }
    }

    public void DeleteTrack(TrackViewModel track)
    {
        _tracks.Remove(track);
    }
    
    public void ReorderTrack(TrackViewModel trackVm, TrackViewModel? targetTrackVm = null)
    {
        var tracksList = _tracks.Items.ToList();

        if (targetTrackVm is not null)
        {
            var oldIndex = tracksList.IndexOf(trackVm);
            var newIndex = tracksList.IndexOf(targetTrackVm);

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
        
        _tracks.Clear();
        _tracks.AddRange(tracksList);
        Playlist.UpdateTracks(_tracks.Items.Select(x => x.Track));
    }
    
    private void PlaylistSelected()
    {
        _messageBus.Publish(new MediaBrowserTrackCollectionChangedEvent(Playlist));
        _messageBus.Publish(new MediaBrowserViewChangedEvent(MediaBrowserViewType.Tracks));
    }
}