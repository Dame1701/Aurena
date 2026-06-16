// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core;
using Aurena.Core.Abstractions;
using Aurena.Core.Configuration;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.Core.Services;
using Microsoft.Extensions.Logging;

namespace Aurena.Audio;

internal class AudioPlayService : IAudioPlayService
{
    private readonly CrossfadeSettings _crossfadeSettings;
    private readonly ILogger<AudioPlayService> _logger;
    private readonly IMemoryMessageBus _messageBus;
    private readonly IMediaPlayerEngine _playerEngine;

    private readonly Random _random;

    // Guards _shuffleQueue — TransitionStartedEvent (dequeue) and the various PreloadNextAsync
    // callers (peek) can access the queue from different threads.
    private readonly Lock _shuffleLock = new();

    // Sources keyed by SourceId, used to fill in a track's FilePath on demand the instant before the
    // engine loads or prerolls it. An album track already carries a rooted path, so this is a no-op for
    // it; a playlist row arrives path-less and is resolved here — see EnsurePlayableAsync.
    private readonly Dictionary<string, ITrackSource> _trackSources;
    private IReadOnlyList<ITrack> _orderedTracks = [];

    // TrackCollection.OrderedTracks sorts and allocates a fresh list on every read, and the
    // navigation/preload paths read it several times per operation. The playing collection is
    // immutable while it plays — edits reload it as a new instance and republish via
    // MediaEngineTrackChangedEvent — so we cache the snapshot and refresh only when the collection
    // instance changes. Keeps the hot PlayingTrackIndex and next-track reads allocation-free.
    private TrackCollection? _orderedTracksSource;

    // Track that will become current after the next crossfade or provider-based advancement.
    private volatile ITrack? _pendingNextTrack;
    private volatile ITrack? _playingTrack;

    private volatile int _playingTrackIndex;
    private Queue<int> _shuffleQueue = new();

    public AudioPlayService(
        IMemoryMessageBus messageBus,
        IMediaPlayerEngine playerEngine,
        IEnumerable<ITrackSource> trackSources,
        CrossfadeSettings crossfadeSettings,
        ILogger<AudioPlayService> logger,
        Random? random = null)
    {
        _logger = logger;
        _messageBus = messageBus;
        _playerEngine = playerEngine;
        _trackSources = trackSources.ToDictionary(ts => ts.SourceId);
        _crossfadeSettings = crossfadeSettings;
        _random = random ?? new Random((int)DateTime.Now.Ticks);

        _messageBus.SubscribeAsync<MediaEngineTrackChangedEvent>(MediaTrackChanged).BindToApplicationLifetime();
        _messageBus.Subscribe<PlaybackEndedEvent>(OnPlaybackEnded).BindToApplicationLifetime();
        _messageBus.SubscribeAsync<TransitionStartedEvent>(OnTransitionStarted).BindToApplicationLifetime();
        // Preloading the next track resolves its path on demand, so these advance/settings handlers are
        // async — they run on this subscriber's serial queue alongside MediaTrackChanged.
        _messageBus.SubscribeAsync<TransitionCompletedEvent>(OnTransitionCompleted).BindToApplicationLifetime();
        _messageBus.SubscribeAsync<CrossfadeSettingsChangedEvent>(OnCrossfadeSettingsChanged)
            .BindToApplicationLifetime();
    }

    // The playing collection's ordered tracks, snapshotted once per collection instance. Refreshes
    // automatically when PlayingTrackCollection is swapped (including a reload with the same id, via
    // reference comparison); empty when nothing is playing.
    private IReadOnlyList<ITrack> OrderedTracks
    {
        get
        {
            var collection = PlayingTrackCollection;
            if (!ReferenceEquals(collection, _orderedTracksSource))
            {
                _orderedTracksSource = collection;
                _orderedTracks = collection?.OrderedTracks ?? [];
            }

            return _orderedTracks;
        }
    }

    public void UpdateNextTrack()
    {
        _ = PreloadNextAsync();
    }

    public Func<ITrack?>? NextTrackProvider { get; set; }

    public Action? TrackAdvancedByProvider { get; set; }

    public TrackPlayMode TrackPlayMode { get; set; }

    public int PlayingTrackIndex
    {
        get
        {
            if (_playingTrack is not null && PlayingTrackCollection is not null)
            {
                var idx = IndexOf(OrderedTracks, _playingTrack);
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

        var tracks = OrderedTracks;
        return index < tracks.Count ? tracks[index] : null;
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

        var currentIndex = PlayingTrackIndex; // single read — avoids a double-read race
        var newIndex = currentIndex == 0
            ? OrderedTracks.Count - 1
            : currentIndex - 1;
        _logger.LogDebug("User skip-previous: track index {From} -> {To}", currentIndex, newIndex);
        _messageBus.Publish(new MediaEngineTrackChangedEvent(PlayingTrackCollection, newIndex));
    }

    public void SkipNextTrack()
    {
        if (PlayingTrackCollection is null)
        {
            return;
        }

        var currentIndex = PlayingTrackIndex; // single read — avoids a double-read race
        var newIndex = currentIndex == OrderedTracks.Count - 1
            ? 0
            : currentIndex + 1;
        _logger.LogDebug("User skip-next: track index {From} -> {To}", currentIndex, newIndex);
        _messageBus.Publish(new MediaEngineTrackChangedEvent(PlayingTrackCollection, newIndex));
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  Internal track-advance helpers
    // ─────────────────────────────────────────────────────────────────────────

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
    ///     <see cref="OnTransitionStarted" /> can dequeue it at the right time.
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
            _ => currentIndex == OrderedTracks.Count - 1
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

        var indices = Enumerable.Range(0, OrderedTracks.Count)
            .OrderBy(_ => _random.Next())
            .ToList();

        _shuffleQueue = new Queue<int>(indices);
    }

    private void LoadTrack(ITrack track)
    {
        Position = 0;
        _playerEngine.Load(track);
    }

    private ITrack? BuiltInNextTrack()
    {
        if (PlayingTrackCollection is null)
        {
            return null;
        }

        return GetTrackFromIndex(ComputeNextTrackIndex());
    }

    // Pre-loads the track that should play next so the engine can transition to it (faded or
    // instant). In Repeat mode with no external provider there is no "next" — we preload nothing
    // and let the engine's PlaybackEndedEvent drive a seek-to-zero loop, avoiding a needless
    // pipeline rebuild. The next track is whatever the active play mode chose (sequential, shuffle or
    // an external provider); its FilePath is resolved here, one track ahead, before it is handed to
    // the engine — so a path-less playlist row is made playable without resolving the whole list.
    private async Task PreloadNextAsync()
    {
        if (NextTrackProvider is null && TrackPlayMode == TrackPlayMode.Repeat)
        {
            _pendingNextTrack = null;
            _playerEngine.PreloadNextTrack(null);
            return;
        }

        var next = NextTrackProvider is not null ? NextTrackProvider() : BuiltInNextTrack();
        _pendingNextTrack = next;
        _playerEngine.PreloadNextTrack(await EnsurePlayableAsync(next));
    }

    // Ensures a track can be opened by the engine: a track that already carries a FilePath (every album
    // track, and any playlist row added this session) is returned unchanged; a path-less row is resolved
    // through its owning source, which yields a track with an absolute path. Resolution failures fall back
    // to the original track so a transient source error degrades to "this one track won't play" rather
    // than faulting the transition. Called at the load/preroll boundary, after the play mode has already
    // chosen the track, so it is mode-agnostic.
    private async Task<ITrack?> EnsurePlayableAsync(ITrack? track)
    {
        if (track is null || !string.IsNullOrEmpty(track.FilePath))
        {
            return track;
        }

        try
        {
            if (_trackSources.TryGetValue(track.SourceId, out var source)
                && await source.ResolveAsync(track.Id.ToString()) is { } resolved)
            {
                return resolved;
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to resolve playable path for track '{Name}'", track.Name);
        }

        return track;
    }

    // Shared logical-advance commit. Caller owns engine load / pre-loading — they differ
    // between a fresh load and a crossfade swap.
    private void CommitAdvanceTo(ITrack track)
    {
        _playingTrack = track;
        var idx = IndexOf(OrderedTracks, track);
        if (idx >= 0)
        {
            _playingTrackIndex = idx;
        }

        _messageBus.Publish(new TrackChangedEvent(PlayingTrackIndex));
        TrackAdvancedByProvider?.Invoke();
    }

    // Index of the track sharing target's id, or -1. A manual scan rather than List.FindIndex so
    // there is no per-call closure allocation on the navigation hot path, and it works against the
    // read-only ordered snapshot.
    private static int IndexOf(IReadOnlyList<ITrack> tracks, ITrack target)
    {
        for (var i = 0; i < tracks.Count; i++)
        {
            if (tracks[i].Id == target.Id)
            {
                return i;
            }
        }

        return -1;
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  Event handlers
    // ─────────────────────────────────────────────────────────────────────────

    private async Task MediaTrackChanged(MediaEngineTrackChangedEvent e)
    {
        if (e.NewTrackIndex < 0)
        {
            return;
        }

        // Defensive: this event is published from many places (every plugin's track lists, the remote
        // API, the jukebox). Its contract is "NewTrackIndex is a valid index into TrackCollection's
        // OrderedTracks" — but a publisher passing a track-less (un-hydrated) collection or a stale
        // index would otherwise fault the engine here. Ignore the malformed event rather than crash.
        if (e.NewTrackIndex >= e.TrackCollection.OrderedTracks.Count)
        {
            _logger.LogWarning(
                "Ignoring track-changed event: index {Index} is out of range for collection '{Collection}' with {Count} track(s)",
                e.NewTrackIndex, e.TrackCollection.Name, e.TrackCollection.OrderedTracks.Count);
            return;
        }

        // MediaTrackChanged and OnTransitionStarted both mutate _playingTrack/_playingTrackIndex,
        // and rapid selections republish this event. The message bus now serialises every
        // handler on this instance through one queue, so these can no longer overlap.
        if (e.TrackCollection.CollectionId != PlayingTrackCollection?.CollectionId)
        {
            PlayingTrackCollection = e.TrackCollection;
        }

        // Set _playingTrack before _playingTrackIndex so that PlayingTrackIndex (which
        // prefers the ID-based lookup) is never in a state where _playingTrackIndex has
        // advanced but _playingTrack still refers to the previous track.
        var track = e.TrackCollection.OrderedTracks[e.NewTrackIndex];
        _playingTrack = track;
        _playingTrackIndex = e.NewTrackIndex;
        _logger.LogDebug("Loading track [{Index}] '{Name}' from collection '{Collection}'",
            _playingTrackIndex, track.Name, PlayingTrackCollection.Name);

        LoadTrack(await EnsurePlayableAsync(track) ?? track);

        _messageBus.Publish(new TrackChangedEvent(PlayingTrackIndex));

        // Pre-load the following track so the engine is ready to transition (fade or instant).
        await PreloadNextAsync();
    }

    // Fired when the stream ended and the engine had nothing prerolled to transition to.
    // That only happens when we deliberately preloaded nothing: Repeat (loop the current
    // track) or an external provider that has run dry (stop).
    private void OnPlaybackEnded(PlaybackEndedEvent e)
    {
        if (NextTrackProvider is null && TrackPlayMode == TrackPlayMode.Repeat)
        {
            _logger.LogDebug("Playback ended, repeating current track");
            RepeatTrack();
            return;
        }

        _logger.LogDebug("Playback ended with nothing queued, stopping");
        TrackAdvancedByProvider?.Invoke();
        Stop();
    }

    private Task OnTransitionStarted(TransitionStartedEvent e)
    {
        if (_pendingNextTrack is null)
        {
            return Task.CompletedTask;
        }

        // Consume the shuffle queue entry that was peeked when pre-loading.
        if (NextTrackProvider is null && TrackPlayMode == TrackPlayMode.Shuffle)
        {
            lock (_shuffleLock)
            {
                if (_shuffleQueue.Count > 0)
                {
                    _shuffleQueue.Dequeue();
                }
            }
        }

        // Advance the logical track immediately so the UI moves to the new track at 0:00 right
        // as the transition begins, not after it ends. The message bus serialises every handler
        // on this instance, so this can't overlap MediaTrackChanged.
        _logger.LogDebug("Transition started, advancing to '{Name}'", _pendingNextTrack.Name);
        CommitAdvanceTo(_pendingNextTrack);
        return Task.CompletedTask;
    }

    private async Task OnTransitionCompleted(TransitionCompletedEvent e)
    {
        // The UI and state were already advanced when the transition started.
        // Now that the old pipeline is torn down, the next-track slot is free
        // so we can pre-load the track that follows the one now playing.
        _pendingNextTrack = null;
        await PreloadNextAsync();
    }

    private async Task OnCrossfadeSettingsChanged(CrossfadeSettingsChangedEvent e)
    {
        // The engine always keeps a prerolled next (gapless needs it for the instant swap),
        // so just re-evaluate what that next track should be under the new setting.
        _crossfadeSettings.Apply(e.Enabled, e.DurationSeconds);
        await PreloadNextAsync();
    }
}