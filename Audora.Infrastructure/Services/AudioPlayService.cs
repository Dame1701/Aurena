// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core;
using Audora.Core.Abstractions;
using Audora.Core.Configuration;
using Audora.Core.Enums;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Audora.Core.Models;
using Audora.Core.Services;
using Microsoft.Extensions.Logging;

namespace Audora.Infrastructure.Services;

internal class AudioPlayService : IAudioPlayService
{
    private readonly CrossfadeSettings _crossfadeSettings;
    private readonly ILogger<AudioPlayService> _logger;
    private readonly IMemoryMessageBus _messageBus;
    private readonly IMediaPlayerEngine _playerEngine;

    private readonly Random _random = new((int)DateTime.Now.Ticks);

    // Guards _shuffleQueue — CrossfadeStartedEvent and MediaEngineTrackPlaybackFinishedEvent
    // handlers both run on thread-pool threads and can access the queue concurrently.
    private readonly Lock _shuffleLock = new();

    // Serialises concurrent MediaTrackChanged calls. The message bus creates one
    // Task.Run per Publish, so rapid track selections can overlap without this.
    private readonly SemaphoreSlim _trackChangeLock = new(1, 1);

    private volatile AppMode _appMode = AppMode.Player;

    // Index of the track that will become current after the next crossfade.
    private int _nextCrossfadeIndex = -1;
    private volatile ITrack? _playingTrack;

    private volatile int _playingTrackIndex;
    private Queue<int> _shuffleQueue = new();

    public AudioPlayService(
        IMemoryMessageBus messageBus,
        IMediaPlayerEngine playerEngine,
        CrossfadeSettings crossfadeSettings,
        ILogger<AudioPlayService> logger)
    {
        _logger = logger;
        _messageBus = messageBus;
        _playerEngine = playerEngine;
        _crossfadeSettings = crossfadeSettings;

        _messageBus.SubscribeAsync<MediaEngineTrackChangedEvent>(MediaTrackChanged).BindToApplicationLifetime();
        _messageBus.Subscribe<MediaEngineTrackPlaybackFinishedEvent>(TrackFinished).BindToApplicationLifetime();
        _messageBus.SubscribeAsync<CrossfadeStartedEvent>(OnCrossfadeStarted).BindToApplicationLifetime();
        _messageBus.Subscribe<CrossfadeTrackAdvancedEvent>(OnCrossfadeTrackAdvanced).BindToApplicationLifetime();
        _messageBus.Subscribe<CrossfadeSettingsChangedEvent>(OnCrossfadeSettingsChanged).BindToApplicationLifetime();
        _messageBus.Subscribe<AppModeChangedEvent>(e => _appMode = e.Mode).BindToApplicationLifetime();
    }

    public TrackPlayMode TrackPlayMode { get; set; }

    public int PlayingTrackIndex
    {
        get
        {
            if (_playingTrack is not null && PlayingTrackCollection is not null)
            {
                var tracks = PlayingTrackCollection.OrderedTracks;
                var idx = tracks.FindIndex(t => t.Id == _playingTrack.Id);
                if (idx >= 0)
                {
                    return idx;
                }
            }

            return _playingTrackIndex;
        }
    }

    public PlayerState State => _playerEngine.State;

    public float Position
    {
        get => _playerEngine.Position;
        set => _playerEngine.Position = value;
    }

    public float Volume
    {
        get => _playerEngine.Volume;
        set => _playerEngine.Volume = value;
    }

    public bool IsMuted
    {
        get => _playerEngine.IsMuted;
        set => _playerEngine.IsMuted = value;
    }

    public TrackCollection? PlayingTrackCollection { get; private set; }

    public ITrack? GetTrackFromIndex(int index)
    {
        if (PlayingTrackCollection is null || index < 0)
        {
            return null;
        }

        return index < PlayingTrackCollection.OrderedTracks.Count
            ? PlayingTrackCollection.OrderedTracks[index]
            : null;
    }

    public void Play()
    {
        _playerEngine.Play();
    }

    public void Pause()
    {
        _playerEngine.Pause();
    }

    public void Stop()
    {
        PlayingTrackCollection = null;
        _playingTrack = null;
        _playingTrackIndex = 0;
        _playerEngine.Stop();
        _messageBus.Publish(new TrackChangedEvent(-1));
    }

    public void CommitCrossfade()
    {
        _playerEngine.CommitCrossfade();
    }

    public void SkipPreviousTrack()
    {
        if (PlayingTrackCollection is null)
        {
            return;
        }

        Position = 0;
        var currentIndex = PlayingTrackIndex; // single read — avoids a double-read race
        var newIndex = currentIndex == 0
            ? PlayingTrackCollection.OrderedTracks.Count - 1
            : currentIndex - 1;

        _messageBus.Publish(new MediaEngineTrackChangedEvent(PlayingTrackCollection, newIndex));
    }

    public void SkipNextTrack()
    {
        if (PlayingTrackCollection is null)
        {
            return;
        }

        Position = 0;
        var currentIndex = PlayingTrackIndex; // single read — avoids a double-read race
        var newIndex = currentIndex == PlayingTrackCollection.OrderedTracks.Count - 1
            ? 0
            : currentIndex + 1;

        _messageBus.Publish(new MediaEngineTrackChangedEvent(PlayingTrackCollection, newIndex));
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  Internal track-advance helpers
    // ─────────────────────────────────────────────────────────────────────────

    private void ShuffleNextTrack()
    {
        if (PlayingTrackCollection is null)
        {
            return;
        }

        Position = 0;

        int newIndex;
        lock (_shuffleLock)
        {
            if (_shuffleQueue.Count == 0)
            {
                RepopulateShuffleQueue();
            }

            newIndex = _shuffleQueue.Dequeue();
        }

        _messageBus.Publish(new MediaEngineTrackChangedEvent(PlayingTrackCollection, newIndex));
    }

    private void RepeatTrack()
    {
        Position = 0;
        _messageBus.Publish(new TrackChangedEvent(PlayingTrackIndex));
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  Next-index computation (used for crossfade pre-loading)
    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>
    ///     Computes the index of the track that should play after the current one,
    ///     according to the active <see cref="TrackPlayMode" />.  For Shuffle mode
    ///     this peeks at the front of the queue without consuming it so that
    ///     <see cref="OnCrossfadeStarted" /> can dequeue it at the right time.
    /// </summary>
    private int ComputeNextTrackIndex()
    {
        if (PlayingTrackCollection is null)
        {
            return PlayingTrackIndex;
        }

        if (TrackPlayMode == TrackPlayMode.Shuffle)
        {
            lock (_shuffleLock)
            {
                return PeekNextShuffleIndex();
            }
        }

        var currentIndex = PlayingTrackIndex; // single read — avoids a double-read race
        return TrackPlayMode switch
        {
            TrackPlayMode.Repeat => currentIndex,
            _ => currentIndex == PlayingTrackCollection.OrderedTracks.Count - 1
                ? 0
                : currentIndex + 1
        };
    }

    private int PeekNextShuffleIndex()
    {
        // Must be called under _shuffleLock.
        if (_shuffleQueue.Count == 0)
        {
            RepopulateShuffleQueue();
        }

        return _shuffleQueue.Count > 0 ? _shuffleQueue.Peek() : PlayingTrackIndex;
    }

    private void RepopulateShuffleQueue()
    {
        // Must be called under _shuffleLock.
        if (PlayingTrackCollection is null)
        {
            return;
        }

        var indices = Enumerable.Range(0, PlayingTrackCollection.OrderedTracks.Count)
            .OrderBy(_ => _random.Next())
            .ToList();

        _shuffleQueue = new Queue<int>(indices);
    }

    /// <summary>
    ///     Asks the engine to pre-load the next track if crossfade is enabled.
    ///     Stores <see cref="_nextCrossfadeIndex" /> so we can advance state when
    ///     <see cref="CrossfadeTrackAdvancedEvent" /> fires.
    /// </summary>
    private void PreloadNextForCrossfade()
    {
        if (!_crossfadeSettings.Enabled || PlayingTrackCollection is null)
        {
            _playerEngine.PreloadNextTrack(null);
            return;
        }

        _nextCrossfadeIndex = ComputeNextTrackIndex();
        var nextTrack = GetTrackFromIndex(_nextCrossfadeIndex);
        _playerEngine.PreloadNextTrack(nextTrack);
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  Event handlers
    // ─────────────────────────────────────────────────────────────────────────

    private async Task MediaTrackChanged(MediaEngineTrackChangedEvent e)
    {
        if (e.TrackIndex < 0)
        {
            return;
        }

        // Block until any concurrent track-change has finished. Rapid selections
        // each trigger their own Task.Run in the message bus, so without this they
        // race on shared state and on GStreamer pipeline creation/destruction.
        await _trackChangeLock.WaitAsync();
        try
        {
            if (e.TrackCollection.CollectionId != PlayingTrackCollection?.CollectionId)
            {
                PlayingTrackCollection = e.TrackCollection;
            }

            // Set _playingTrack before _playingTrackIndex so that PlayingTrackIndex (which
            // prefers the ID-based lookup) is never in a state where _playingTrackIndex has
            // advanced but _playingTrack still refers to the previous track.
            var track = e.TrackCollection.OrderedTracks[e.TrackIndex];
            _playingTrack = track;
            _playingTrackIndex = e.TrackIndex;
            _logger.LogDebug("Loading track [{Index}] '{Name}' from collection '{Collection}'",
                _playingTrackIndex, track.Name, PlayingTrackCollection.Name);

            _playerEngine.Load(track);

            _messageBus.Publish(new TrackChangedEvent(PlayingTrackIndex));

            // Pre-load the following track so the engine is ready to crossfade.
            PreloadNextForCrossfade();
        }
        finally
        {
            _trackChangeLock.Release();
        }
    }

    private void TrackFinished(MediaEngineTrackPlaybackFinishedEvent args)
    {
        // Jukebox owns track advancement when active — let it handle this event.
        if (_appMode == AppMode.Jukebox)
        {
            return;
        }

        // This event is only fired when the track ends WITHOUT a crossfade.
        _logger.LogDebug("Track finished (mode: {Mode}), advancing", TrackPlayMode);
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
            default: throw new ArgumentOutOfRangeException();
        }
    }

    private async Task OnCrossfadeStarted(CrossfadeStartedEvent e)
    {
        if (PlayingTrackCollection is null || _nextCrossfadeIndex < 0)
        {
            return;
        }

        // Consume the shuffle queue entry that was peeked when pre-loading.
        if (TrackPlayMode == TrackPlayMode.Shuffle)
        {
            lock (_shuffleLock)
            {
                if (_shuffleQueue.Count > 0)
                {
                    _shuffleQueue.Dequeue();
                }
            }
        }

        // Serialise the write to _playingTrackIndex against MediaTrackChanged, which also
        // writes it under _trackChangeLock. Without this guard the two handlers race.
        await _trackChangeLock.WaitAsync();
        try
        {
            // Advance the logical track index immediately so the UI transitions to
            // the new track at 0:00 right as the crossfade begins, not after it ends.
            _playingTrackIndex = _nextCrossfadeIndex;
            _playingTrack = GetTrackFromIndex(_playingTrackIndex);
            _logger.LogDebug("Crossfade started, advancing to track index {Index}", _playingTrackIndex);
            _messageBus.Publish(new TrackChangedEvent(_playingTrackIndex));
        }
        finally
        {
            _trackChangeLock.Release();
        }
    }

    private void OnCrossfadeTrackAdvanced(CrossfadeTrackAdvancedEvent e)
    {
        // The UI and state were already advanced when the crossfade started.
        // Now that the old pipeline is torn down, the next-track slot is free
        // so we can pre-load the track that follows the one now playing.
        PreloadNextForCrossfade();
    }

    private void OnCrossfadeSettingsChanged(CrossfadeSettingsChangedEvent e)
    {
        _crossfadeSettings.Enabled = e.Enabled;
        _crossfadeSettings.DurationSeconds = e.DurationSeconds;

        if (e.Enabled)
        {
            PreloadNextForCrossfade();
        }
        else
        {
            _playerEngine.PreloadNextTrack(null);
        }
    }
}