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
    public Album? PlayingAlbum { get; }

    public Track? SelectedTrack { get; }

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

    public Track? SelectedTrack { get; private set; }

    public AlbumPlayService(IMemoryMessageBus messageBus, IMediaPlayerEngine playerEngine)
    {
        _messageBus = messageBus;
        _playerEngine = playerEngine;

        //_messageBus.Subscribe<TrackChangedEvent>(TrackChanged);
        _messageBus.Subscribe<MediaEngineAlbumTrackChangedEvent>(MediaAlbumTrackChanged);
        _messageBus.Subscribe<MediaEngineTrackPlaybackFinishedEvent>(TrackFinished);
    }

    public PlayerState State => _playerEngine.State;

    public float Position
    {
        get => _playerEngine.Position;
        set => _playerEngine.Position = value;
    }

    public Album? PlayingAlbum { get; private set; }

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

        if (SelectedTrack is null)
        {
            return;
        }

        var index = _tracks.IndexOf(SelectedTrack);
        if (index == 0)
        {
            index = _tracks.Count - 1;
        }
        else
        {
            index--;
        }

        if (PlayingAlbum is not null)
        {
            _messageBus.Publish(new MediaEngineAlbumTrackChangedEvent(PlayingAlbum, _tracks[index]));
        }
    }

    public void SkipNextTrack()
    {
        Position = 0;

        if (SelectedTrack is null)
        {
            return;
        }

        var index = _tracks.IndexOf(SelectedTrack);
        if (index == _tracks.Count - 1)
        {
            index = 0;
        }
        else
        {
            index++;
        }

        if (PlayingAlbum is not null)
        {
            _messageBus.Publish(new MediaEngineAlbumTrackChangedEvent(PlayingAlbum, _tracks[index]));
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

        var index = _shuffleQueue.Dequeue();
        if (PlayingAlbum is not null)
        {
            _messageBus.Publish(new MediaEngineAlbumTrackChangedEvent(PlayingAlbum, _tracks[index]));
        }
    }

    private void RepeatTrack()
    {
        Position = 0;

        _messageBus.Publish(new TrackChangedEvent(SelectedTrack));
    }

    private void MediaAlbumTrackChanged(MediaEngineAlbumTrackChangedEvent e)
    {
        if (e.Album.Id != PlayingAlbum?.Id)
        {
            PlayingAlbum = e.Album;
            _tracks.Clear();
            _tracks.AddRange(PlayingAlbum.Tracks.OrderBy(t => t.Index));
        }

        Position = 0;

        SelectedTrack = _tracks.FirstOrDefault(t => t.Id == e.Track.Id);
        LoadTrack(e.Track);
        
        _messageBus.Publish(new TrackChangedEvent(e.Track));
    }

    private void TrackChanged(TrackChangedEvent e)
    {
        if (e.NewTrack is null)
        {
            return;
        }

        SelectedTrack = _tracks.FirstOrDefault(t => t.Id == e.NewTrack?.Id);
        LoadTrack(e.NewTrack);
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