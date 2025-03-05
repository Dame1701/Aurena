// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Audora.Core;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Audora.Core.Models;
using Audora.Core.Services;
using Audora.Core.TypedIds;
using Audora.ViewModels;
using DynamicData;

namespace Audora.Services;

public interface IAlbumPlayService
{
    public Album? SelectedAlbum { get; }

    public PlayerState State { get; }
    
    public float Position { get; set; }
    
    public void ChangeSelectedAlbum(AlbumId albumId);

    public void Play();

    public void Pause();
    
    public ObservableCollection<TrackViewModel> Tracks { get; }

    public TrackViewModel? SelectedTrack { get; }

    public void SkipPreviousTrack();

    public void SkipNextTrack();

    public void ShuffleNextTrack();
}

internal class AlbumPlayService : IAlbumPlayService
{
    private readonly IMemoryMessageBus _messageBus;
    private readonly IMediaLibrary _mediaLibrary;
    private readonly IMediaPlayerEngine _playerEngine;
    
    private readonly Random _random = new((int)DateTime.Now.Ticks);
    private Queue<int> _shuffleQueue = new();
    
    private TrackViewModel? _selectedTrack;

    public AlbumPlayService(IMemoryMessageBus messageBus, IMediaLibrary mediaLibrary, IMediaPlayerEngine playerEngine)
    {
        _messageBus = messageBus;
        _mediaLibrary = mediaLibrary;
        _playerEngine = playerEngine;
        
        _messageBus.Subscribe<TrackChangedEvent>(TrackChanged);
    }
    
    public PlayerState State => _playerEngine.State;
    
    public float Position
    {
        get => _playerEngine.Position;
        set => _playerEngine.Position = value;
    }
    
    public Album? SelectedAlbum { get; private set; }
    
    public ObservableCollection<TrackViewModel> Tracks { get; } = [];

    public TrackViewModel? SelectedTrack => _selectedTrack;

#if DEBUG
    internal void SetSelectedTrack(TrackViewModel track)
    {
        //SelectedTrack = track;
    }
    #endif

    public void Play()
    {
        _playerEngine.Play();
    }

    public void Pause()
    {
        _playerEngine.Pause();
    }
    
    public void ChangeSelectedAlbum(AlbumId albumId)
    {
        SelectedAlbum = _mediaLibrary.Albums.SingleOrDefault(a => a.Id == albumId);

        Tracks.Clear();

        if (SelectedAlbum is not null)
        {
            Tracks.AddRange(SelectedAlbum.Tracks
                .OrderBy(t => t.Index)
                .Select(t => new TrackViewModel(t)));
        }

        _messageBus.Publish(new AlbumChangedEvent(albumId));
    }

    public void SkipPreviousTrack()
    {
        if (SelectedTrack is null)
        {
            return;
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

        _messageBus.Publish(new TrackChangedEvent(Tracks[currentIndex].Track));
    }

    public void SkipNextTrack()
    {
        if (SelectedTrack is null)
        {
            return;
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
        
        _messageBus.Publish(new TrackChangedEvent(Tracks[currentIndex].Track));
    }

    public void ShuffleNextTrack()
    {
        if (!_shuffleQueue.Any())
        {
            var indices = Enumerable.Range(0, Tracks.Count)
                .OrderBy(_ => _random.Next())
                .ToList();
            _shuffleQueue = new Queue<int>(indices);
        }

        var nextIndex = _shuffleQueue.Dequeue();
        _messageBus.Publish(new TrackChangedEvent(Tracks[nextIndex].Track));
    }
    
    private void TrackChanged(TrackChangedEvent e)
    {
        if (e.NewTrack is null)
        {
            return;
        }
        
        _selectedTrack = Tracks.FirstOrDefault(t => t.Track.Id == e.NewTrack?.Id);
        LoadTrack(e.NewTrack);
    }
    
    private void LoadTrack(Track track)
    {
        _playerEngine.Load(track);
    }
}