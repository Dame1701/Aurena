// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Linq;
using DynamicData;
using MusicPlayer.Core.Events;
using MusicPlayer.Core.MessageBus;
using MusicPlayer.ViewModels;

namespace MusicPlayer.Services;

public interface IAlbumService
{
    public AlbumViewModel? SelectedAlbum { get; }
    
    public void ChangeSelectedAlbum(AlbumViewModel? newAlbum);
    
    public ObservableCollection<TrackViewModel> Tracks { get; }
    
    public TrackViewModel? SelectedTrack { get; set; }

    public TrackViewModel? GetPreviousTrack();

    public TrackViewModel? GetNextTrack();
}

internal class AlbumService(
    IMemoryMessageBus messageBus) : IAlbumService
{
    private TrackViewModel? _selectedTrack;
    
    public AlbumViewModel? SelectedAlbum { get; private set; }

    public ObservableCollection<TrackViewModel> Tracks { get; } = [];
    
    public TrackViewModel? SelectedTrack
    {
        get => _selectedTrack;
        set
        {
            _selectedTrack = value;
            messageBus.Publish(new TrackChangedEvent(_selectedTrack?.Track));
        }
    }
    
    public void ChangeSelectedAlbum(AlbumViewModel? newAlbum)
    {
        SelectedAlbum = newAlbum;
        
        Tracks.Clear();
        if (newAlbum is not null)
        {
            Tracks.AddRange(newAlbum.Album.Tracks
                .OrderBy(t => t.Index)
                .Select(t => new TrackViewModel(t)));
        }
        
        messageBus.Publish(new AlbumChangedEvent(newAlbum?.Album));
    }
    
    public TrackViewModel? GetPreviousTrack()
    {
        if (SelectedAlbum is null)
        {
            return null;
        }
        
        if (SelectedTrack is null)
        {
            return null;
        }
        
        var currentIndex = Tracks.IndexOf(SelectedTrack);
        if (currentIndex == 0)
        {
            currentIndex = Tracks.Count - 1;
        }
        else
        {
            currentIndex--;
        }
        
        return Tracks[currentIndex];
    }

    public TrackViewModel? GetNextTrack()
    {
        if (SelectedAlbum is null)
        {
            return null;
        }
        
        if (SelectedTrack is null)
        {
            return null;
        }
        
        var currentIndex = Tracks.IndexOf(SelectedTrack);
        if (currentIndex == Tracks.Count - 1)
        {
            currentIndex = 0;
        }
        else
        {
            currentIndex++;
        }
        
        return Tracks[currentIndex];
    }
}