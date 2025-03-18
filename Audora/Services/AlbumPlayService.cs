// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using System.Collections.Generic;
using System.Linq;
using Audora.Core;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Audora.Core.Models;
using Audora.Core.Services;
using Audora.ViewModels;

namespace Audora.Services;

public interface IAlbumPlayService
{
    public ITrackCollection? PlayingTrackCollection { get; }
    
    public int PlayingTrackIndex { get; }
    
    public TrackPlayMode TrackPlayMode { get; set; }

    public PlayerState State { get; }

    public float Position { get; set; }

    public Track? GetTrackFromIndex(int index);
    
    public void Play();

    public void Pause();

    public void SkipPreviousTrack();

    public void SkipNextTrack();
}

internal class AlbumPlayService : IAlbumPlayService
{
    private readonly IMemoryMessageBus _messageBus;
    private readonly IMediaPlayerEngine _playerEngine;
    
    private readonly Random _random = new((int)DateTime.Now.Ticks);
    private Queue<int> _shuffleQueue = new();
    
    public TrackPlayMode TrackPlayMode { get; set; }
    
    public int PlayingTrackIndex
    {
        get; private set;
    }

    public AlbumPlayService(IMemoryMessageBus messageBus, IMediaPlayerEngine playerEngine)
    {
        _messageBus = messageBus;
        _playerEngine = playerEngine;
        
        _messageBus.Subscribe<MediaEngineTrackChangedEvent>(MediaTrackChanged);
        _messageBus.Subscribe<MediaEngineTrackPlaybackFinishedEvent>(TrackFinished);
    }

    public PlayerState State => _playerEngine.State;

    public float Position
    {
        get => _playerEngine.Position;
        set => _playerEngine.Position = value;
    }

    public ITrackCollection? PlayingTrackCollection { get; private set; }

    public Track? GetTrackFromIndex(int index)
    {
        if (PlayingTrackCollection is null)
        {
            return null;
        }

        if (index < 0)
        {
            return null;
        }
        
        if (index < PlayingTrackCollection.Tracks.Count)
        {
            return PlayingTrackCollection.Tracks[index];
        }

        return null;
    }
    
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
        if (PlayingTrackCollection is null)
        {
            return;
        }

        Position = 0;
        int newPlayingTrackIndex;
        
        if (PlayingTrackIndex == 0)
        {
            newPlayingTrackIndex = PlayingTrackCollection.Tracks.Count - 1;
        }
        else
        {
            newPlayingTrackIndex = PlayingTrackIndex-1;
        }
        
        if (PlayingTrackCollection is not null)
        {
            _messageBus.Publish(new MediaEngineTrackChangedEvent(PlayingTrackCollection, newPlayingTrackIndex));
        }
    }

    public void SkipNextTrack()
    {
        if (PlayingTrackCollection is null)
        {
            return;
        }
        
        Position = 0;
        int newPlayingTrackIndex;
        
        if (PlayingTrackIndex == PlayingTrackCollection.Tracks.Count - 1)
        {
            newPlayingTrackIndex = 0;
        }
        else
        {
            newPlayingTrackIndex = PlayingTrackIndex + 1;
        }

        if (PlayingTrackCollection is not null)
        {
            _messageBus.Publish(new MediaEngineTrackChangedEvent(PlayingTrackCollection, newPlayingTrackIndex));
        }
    }

    private void ShuffleNextTrack()
    {
        if (PlayingTrackCollection is null)
        {
            return;
        }
        
        Position = 0;

        if (_shuffleQueue.Count == 0)
        {
            var indices = Enumerable.Range(0, PlayingTrackCollection.Tracks.Count)
                .OrderBy(_ => _random.Next())
                .ToList();

            _shuffleQueue = new Queue<int>(indices);
        }

        var newPlayingTrackIndex = _shuffleQueue.Dequeue();
        if (PlayingTrackCollection is not null)
        {
            _messageBus.Publish(new MediaEngineTrackChangedEvent(PlayingTrackCollection, newPlayingTrackIndex));
        }
    }

    private void RepeatTrack()
    {
        Position = 0;
        _messageBus.Publish(new TrackChangedEvent(PlayingTrackIndex));
    }

    private void MediaTrackChanged(MediaEngineTrackChangedEvent e)
    {
        if (e.TrackIndex < 0)
        {
            return;
        }
        
        PlayingTrackIndex = e.TrackIndex;
        
        if (e.TrackCollection.CollectionId != PlayingTrackCollection?.CollectionId)
        {
            PlayingTrackCollection = e.TrackCollection;
            PlayingTrackCollection.Tracks.Sort();
        }
        
        Position = 0;
        LoadTrack(PlayingTrackCollection.Tracks[PlayingTrackIndex]);
        
        _messageBus.Publish(new TrackChangedEvent(PlayingTrackIndex));
    }

    private void LoadTrack(Track track)
    {
        _playerEngine.Load(track);
    }

    private void TrackFinished(MediaEngineTrackPlaybackFinishedEvent args)
    {
        switch (TrackPlayMode)
        {
            case TrackPlayMode.Normal:
                SkipNextTrack();
                return;
            case TrackPlayMode.Shuffle:
                ShuffleNextTrack();
                return;
            case TrackPlayMode.Repeat:
                RepeatTrack();
                return;
            default:
                throw new ArgumentOutOfRangeException();
        }
    }
}