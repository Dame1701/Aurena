// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using System.Collections.ObjectModel;
using System.Linq;
using DynamicData;
using MusicPlayer.Core.Events;
using MusicPlayer.Core.MessageBus;
using MusicPlayer.Core.Models;
using MusicPlayer.Core.Services;
using MusicPlayer.ViewModels;

namespace MusicPlayer.Services;

public interface IAlbumPlayService
{
    public Album? SelectedAlbum { get; }

    public void ChangeSelectedAlbum(Guid? albumId);

    public ObservableCollection<TrackViewModel> Tracks { get; }

    public TrackViewModel? SelectedTrack { get; set; }

    public TrackViewModel? GetPreviousTrack();

    public TrackViewModel? GetNextTrack();
}

internal class AlbumPlayService(
    IMemoryMessageBus messageBus,
    IMediaLibrary mediaLibrary) : IAlbumPlayService
{
    private TrackViewModel? _selectedTrack;

    public Album? SelectedAlbum { get; private set; }
    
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

    public void ChangeSelectedAlbum(Guid? albumId)
    {
        SelectedAlbum = mediaLibrary.Albums.SingleOrDefault(a => a.Id == albumId);

        Tracks.Clear();

        if (SelectedAlbum is not null)
        {
            Tracks.AddRange(SelectedAlbum.Tracks
                .OrderBy(t => t.Index)
                .Select(t => new TrackViewModel(t)));
        }

        messageBus.Publish(new AlbumChangedEvent(albumId));
    }

    public TrackViewModel? GetPreviousTrack()
    {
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