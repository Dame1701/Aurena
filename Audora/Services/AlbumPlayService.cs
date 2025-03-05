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
using Audora.ViewModels;
using DynamicData;

namespace Audora.Services;

public interface IAlbumPlayService
{
    public Album? PlayingAlbum { get; }

    public PlayerState State { get; }
    
    public float Position { get; set; }

    public void Play();

    public void Pause();
    
    public ObservableCollection<TrackViewModel> Tracks { get; }
    
    public void SkipPreviousTrack();

    public void SkipNextTrack();

    public void ShuffleNextTrack();
}

internal class AlbumPlayService : IAlbumPlayService
{
    private readonly IMemoryMessageBus _messageBus;
    private readonly IMediaPlayerEngine _playerEngine;
    
    private readonly Random _random = new((int)DateTime.Now.Ticks);
    private Queue<int> _shuffleQueue = new();
    
    private TrackViewModel? _selectedTrack;

    public AlbumPlayService(IMemoryMessageBus messageBus, IMediaPlayerEngine playerEngine)
    {
        _messageBus = messageBus;
        _playerEngine = playerEngine;
        
        _messageBus.Subscribe<TrackChangedEvent>(TrackChanged);
        _messageBus.Subscribe<PlayingAlbumChangedEvent>(PlayingAlbumChanged);
    }
    
    public PlayerState State => _playerEngine.State;
    
    public float Position
    {
        get => _playerEngine.Position;
        set => _playerEngine.Position = value;
    }
    
    public Album? PlayingAlbum { get; private set; }
    
    public ObservableCollection<TrackViewModel> Tracks { get; } = [];
    
    public void Play()
    {
        _playerEngine.Play();
    }

    public void Pause()
    {
        _playerEngine.Pause();
    }
    
    public void SkipPreviousTrack()
    {
        if (_selectedTrack is null)
        {
            return;
        }

        var currentIndex = Tracks.IndexOf(_selectedTrack);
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
        if (_selectedTrack is null)
        {
            return;
        }

        var currentIndex = Tracks.IndexOf(_selectedTrack);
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
        if (_shuffleQueue.Count == 0)
        {
            var indices = Enumerable.Range(0, Tracks.Count)
                .OrderBy(_ => _random.Next())
                .ToList();
            
            _shuffleQueue = new Queue<int>(indices);
        }

        var nextIndex = _shuffleQueue.Dequeue();
        _messageBus.Publish(new TrackChangedEvent(Tracks[nextIndex].Track));
    }

    private void PlayingAlbumChanged(PlayingAlbumChangedEvent e)
    {
        PlayingAlbum = e.Album;
        
        Tracks.Clear();
        if (e.Album is not null)
        {
            Tracks.AddRange(e.Album.Tracks
                .OrderBy(t => t.Index)
                .Select(t => new TrackViewModel(t)));
        }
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