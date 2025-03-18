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

    public Track? PlayingTrack { get; }
    
    public TrackPlayMode TrackPlayMode { get; set; }

    public PlayerState State { get; }

    public float Position { get; set; }

    public void Play();

    public void Pause();

    public void SkipPreviousTrack();

    public void SkipNextTrack();
}

internal class AlbumPlayService : IAlbumPlayService
{
    private readonly IMemoryMessageBus _messageBus;
    private readonly IMediaPlayerEngine _playerEngine;

    private readonly List<Track> _tracks = [];
    private readonly Random _random = new((int)DateTime.Now.Ticks);
    private Queue<int> _shuffleQueue = new();
    
    public TrackPlayMode TrackPlayMode { get; set; }

    public Track? PlayingTrack
    {
        get
        {
            if (_tracks.Count == 0)
            {
                return null;
            }

            if (PlayingTrackIndex < _tracks.Count)
            {
                return _tracks[PlayingTrackIndex];
            }

            return null;
        }

    }
    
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
        Position = 0;
        
        if (PlayingTrackIndex == 0)
        {
            PlayingTrackIndex = _tracks.Count - 1;
        }
        else
        {
            PlayingTrackIndex--;
        }
        
        if (PlayingTrackCollection is not null)
        {
            _messageBus.Publish(new MediaEngineTrackChangedEvent(PlayingTrackCollection, PlayingTrackIndex));
        }
    }

    public void SkipNextTrack()
    {
        Position = 0;
        
        if (PlayingTrackIndex == _tracks.Count - 1)
        {
            PlayingTrackIndex = 0;
        }
        else
        {
            PlayingTrackIndex++;
        }

        if (PlayingTrackCollection is not null)
        {
            _messageBus.Publish(new MediaEngineTrackChangedEvent(PlayingTrackCollection, PlayingTrackIndex));
        }
    }

    private void ShuffleNextTrack()
    {
        Position = 0;

        if (_shuffleQueue.Count == 0)
        {
            var indices = Enumerable.Range(0, _tracks.Count)
                .OrderBy(_ => _random.Next())
                .ToList();

            _shuffleQueue = new Queue<int>(indices);
        }

        PlayingTrackIndex = _shuffleQueue.Dequeue();
        if (PlayingTrackCollection is not null)
        {
            _messageBus.Publish(new MediaEngineTrackChangedEvent(PlayingTrackCollection, PlayingTrackIndex));
        }
    }

    private void RepeatTrack()
    {
        Position = 0;

        _messageBus.Publish(new TrackChangedEvent(_tracks[PlayingTrackIndex]));
    }

    private void MediaTrackChanged(MediaEngineTrackChangedEvent e)
    {
        if (e.TrackCollection.CollectionId != PlayingTrackCollection?.CollectionId)
        {
            PlayingTrackIndex = 0;
            PlayingTrackCollection = e.TrackCollection;
            _tracks.Clear();
            _tracks.AddRange(PlayingTrackCollection.Tracks.OrderBy(t => t.Index));
        }

        Position = 0;
        LoadTrack(_tracks[PlayingTrackIndex]);
        
        _messageBus.Publish(new TrackChangedEvent(_tracks[PlayingTrackIndex]));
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