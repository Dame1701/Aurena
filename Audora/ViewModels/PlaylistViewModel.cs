// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Reactive.Linq;
using Audora.Core.Models;
using DynamicData;
using ReactiveUI;

namespace Audora.ViewModels;

public class PlaylistViewModel : ReactiveObject
{
    private readonly SourceList<TrackViewModel> _tracks = new();

    public Playlist Playlist
    {
        get;
    }

    public string Name => Playlist.Name;

    public ReadOnlyObservableCollection<TrackViewModel> Tracks { get; private set; }

    public PlaylistViewModel(Playlist playlist)
    {
        Playlist = playlist;
        
        _tracks.AddRange(playlist.Tracks.Select(x => new TrackViewModel(x)));
        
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
                        default:
                            throw new Exception($"[BUG] {change.Reason} not implemented");
                    }
                }
            });

        Tracks = tracks;
    }

    public void AddTrack(TrackViewModel track)
    {
        _tracks.Add(track);
    }

    public void AddTracks(IEnumerable<TrackViewModel> tracks)
    {
        _tracks.AddRange(tracks);
    }
    
    public void RemoveTrack(TrackViewModel track)
    {
        _tracks.Remove(track);
    }
}