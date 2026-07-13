// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Audio.Events;
using Aurena.Core;
using Aurena.Core.Abstractions;
using Aurena.Core.Configuration;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.Core.Services;
using Aurena.Core.TypedIds;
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
    private readonly Dictionary<SourceId, ITrackSource> _trackSources;

    // The track that will become current after the next crossfade or provider-based advancement, together
    // with the position it was chosen at (see NextTrackSelection). Lane-confined — only the bus handlers on
    // this instance's serial queue touch it — so it needs no volatility.
    private NextTrackSelection? _pendingNext;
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

        _messageBus.SubscribeAsync<MediaEngineTrackChangedEvent>(MediaTrackChanged);
        _messageBus.SubscribeAsync<PlayingCollectionRefreshedEvent>(OnPlayingCollectionRefreshed);
        _messageBus.Subscribe<PlaybackEndedEvent>(OnPlaybackEnded);
        _messageBus.SubscribeAsync<TransitionStartedEvent>(OnTransitionStarted);
        // Preloading the next track resolves its path on demand, so these advance/settings handlers are
        // async — they run on this subscriber's serial queue alongside MediaTrackChanged.
        _messageBus.SubscribeAsync<TransitionCompletedEvent>(OnTransitionCompleted);
        _messageBus.SubscribeAsync<CrossfadeSettingsChangedEvent>(OnCrossfadeSettingsChanged);
        // Coalesce every out-of-band "recompute the next track" trigger onto this subscriber's serial
        // queue. UpdateNextTrack() and the TrackPlayMode setter publish PreloadNextRequestedEvent
        // instead of calling PreloadNextAsync fire-and-forget, so the preload can't run concurrently
        // with the handlers above — which also mutate _pendingNextTrack and the engine's preroll slot.
        _messageBus.SubscribeAsync<PreloadNextRequestedEvent>(_ => PreloadNextAsync());
        // Navigation and stop are driven from arbitrary caller threads (transport UI, remote API,
        // assistant, jukebox, album workflows). They publish onto this same serial lane rather than
        // touching _playingTrack/_playingTrackIndex/PlayingTrackCollection directly, so they can't race
        // the advance handlers that read and write that state.
        _messageBus.Subscribe<SkipRequestedEvent>(OnSkipRequested);
        _messageBus.Subscribe<StopRequestedEvent>(OnStopRequested);
    }

    // The playing collection's ordered tracks. PlayingTrackCollection is a TrackCollectionSnapshot whose
    // OrderedTracks is a frozen, non-reallocating list, so this reads straight through; empty when nothing
    // is playing.
    private IReadOnlyList<ITrack> OrderedTracks => PlayingTrackCollection?.OrderedTracks ?? [];

    public void UpdateNextTrack()
    {
        _messageBus.Publish(new PreloadNextRequestedEvent());
    }

    public Func<NextTrackSelection?>? NextTrackProvider { get; set; }

    public Action? TrackAdvancedByProvider { get; set; }

    // Changing the play mode mid-track must re-evaluate the prerolled next track: the engine always
    // keeps a "next" slot populated for the gapless/crossfade swap, so a stale slot chosen under the
    // previous mode would otherwise play through. Most visibly, toggling Repeat while a track is
    // playing has to re-point the prerolled next track at the current track so the engine loops it
    // instead of advancing. Re-preloading is a no-op when nothing is playing.
    public TrackPlayMode TrackPlayMode
    {
        get;
        set
        {
            if (field == value)
            {
                return;
            }

            field = value;
            _messageBus.Publish(new PreloadNextRequestedEvent());
        }
    }

    // The position of the currently playing track. Authoritative and carried: every advance
    // (MediaTrackChanged, CommitAdvanceTo) and skip sets this to the index its producer chose, so it is
    // never reconstructed from the track — a reconstruction that would be ambiguous when the collection holds
    // the same track id more than once. The only thing that can invalidate it is an in-place collection
    // refresh that moves tracks under us; OnPlayingCollectionRefreshed re-locates it there.
    public int PlayingTrackIndex => _playingTrackIndex;

    public PlayerState State => _playerEngine.State;

    public bool IsSeeking => _playerEngine.IsSeeking;

    public float Position
    {
        get => _playerEngine.Position;
        set
        {
            _playerEngine.Position = value;

            // Announce the seek so every UI reflects it, not just the client that requested it. Internal
            // resets (track load) go straight to the engine to avoid a spurious seek announcement.
            _messageBus.Publish(new MediaEngineSeekRequestedEvent(value));
        }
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
        _messageBus.Publish(new StopRequestedEvent());
    }

    public void CommitCrossfade()
    {
        _playerEngine.CommitCrossfade();
    }

    public void SkipPreviousTrack()
    {
        _messageBus.Publish(new SkipRequestedEvent(Forward: false));
    }

    public void SkipNextTrack()
    {
        _messageBus.Publish(new SkipRequestedEvent(Forward: true));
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
        _playerEngine.Position = 0;
        _playerEngine.Load(track);
    }

    // Chooses the next track together with its position, so the index travels with the advance instead of
    // being reconstructed from the track at commit time (which is ambiguous when a collection holds the same
    // track id more than once). The provider owns the choice when set; otherwise the active play mode does.
    private NextTrackSelection? SelectNext()
    {
        if (NextTrackProvider is not null)
        {
            return NextTrackProvider();
        }

        if (PlayingTrackCollection is null)
        {
            return null;
        }

        var index = ComputeNextTrackIndex();
        return GetTrackFromIndex(index) is { } track ? new NextTrackSelection(track, index) : null;
    }

    // Pre-loads the track that should play next so the engine can transition to it (faded or
    // instant). The next track is whatever the active play mode chose: sequential, shuffle, an
    // external provider, or — in Repeat mode — the current track again, so the engine loops it
    // through the same transition path (a crossfade when enabled, otherwise a gapless instant swap)
    // rather than stopping at end-of-stream. Its FilePath is resolved here, one track ahead, before
    // it is handed to the engine — so a path-less playlist row is made playable without resolving
    // the whole list.
    private async Task PreloadNextAsync()
    {
        var selection = SelectNext();
        _pendingNext = selection;
        _playerEngine.PreloadNextTrack(await EnsurePlayableAsync(selection?.Track));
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

    // Shared logical-advance commit. Caller owns engine load / pre-loading — they differ between a fresh
    // load and a crossfade swap. Adopts the position the producer already chose (carried on the selection),
    // so nothing is reconstructed here. The range guard only rejects a stale/foreign index — a provider
    // whose track lives in a different collection than the one currently playing.
    private void CommitAdvanceTo(NextTrackSelection selection)
    {
        var from = _playingTrackIndex;
        _playingTrack = selection.Track;
        if ((uint)selection.Index < (uint)OrderedTracks.Count)
        {
            _playingTrackIndex = selection.Index;
        }

        LogIndexTransition(NextTrackProvider is not null ? "provider-advance" : "advance", from, _playingTrackIndex);
        _messageBus.Publish(new TrackChangedEvent(PlayingTrackIndex));
        TrackAdvancedByProvider?.Invoke();
    }

    // Safety-net trace of every change to the playing position: the path that caused it, the old/new index,
    // the active mode, the collection, and the managed thread id. Greppable as "Playing index". If a
    // wrong-track report ever resurfaces, this pins whether the bad index came from a natural advance, the
    // provider, a fresh load, a skip-driven load, a stop or the refresh relocation — and the thread id flags
    // any write that somehow escaped the bus's serial lane.
    private void LogIndexTransition(string via, int from, int to) =>
        _logger.LogDebug(
            "Playing index {From} -> {To} via {Via} (mode {Mode}, collection '{Collection}', thread {Thread})",
            from, to, via, TrackPlayMode, PlayingTrackCollection?.Name ?? "<none>",
            Environment.CurrentManagedThreadId);

    // Best-effort locate of target by id, or -1. Used only when an in-place collection refresh has moved
    // tracks under us and the carried index must be re-established (see OnPlayingCollectionRefreshed) — the
    // one place a position is reconstructed rather than carried. A manual scan avoids a per-call closure.
    // TODO(entry-identity): first-match by id is ambiguous when the collection holds the same track twice;
    // a per-entry identity on the collection would make this exact.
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
            // The payload is already an immutable snapshot (the publish helper froze it), so it can be
            // adopted directly as the shareable playing collection.
            PlayingTrackCollection = e.TrackCollection;

            // Drop any shuffle queue left over from the previous collection: its indices are positions
            // into that collection, so against a shorter one the peeked entry is out of range, preloads
            // nothing, and playback stops dead at end-of-track. Cleared here so the next peek repopulates
            // against the new collection's size.
            lock (_shuffleLock)
            {
                _shuffleQueue.Clear();
            }
        }

        // The event's index is authoritative — the publisher chose this exact position — so adopt it
        // directly; nothing is reconstructed. _playingTrack is kept in step for the refresh-relocation path.
        var from = _playingTrackIndex;
        var track = e.TrackCollection.OrderedTracks[e.NewTrackIndex];
        _playingTrack = track;
        _playingTrackIndex = e.NewTrackIndex;
        _logger.LogDebug("Loading track '{Name}' from collection '{Collection}'", track.Name, PlayingTrackCollection.Name);
        LogIndexTransition("load", from, _playingTrackIndex);

        LoadTrack(await EnsurePlayableAsync(track) ?? track);

        _messageBus.Publish(new TrackChangedEvent(PlayingTrackIndex));

        // Pre-load the following track so the engine is ready to transition (fade or instant).
        await PreloadNextAsync();
    }

    // The playing collection's contents changed in place (same id) — e.g. the retro min-subsong-duration
    // filter dropped or restored subsongs. Adopt the refreshed immutable snapshot for that same collection
    // without reloading the current track (it keeps playing), and reset the shuffle queue so its next pick
    // is drawn from the new set rather than from now-stale indices. A refresh for any other collection (not
    // the one playing) is ignored. Re-preloads the next track so an already-chosen, now-filtered-out next is
    // replaced before the engine transitions to it.
    private async Task OnPlayingCollectionRefreshed(PlayingCollectionRefreshedEvent e)
    {
        if (PlayingTrackCollection is null || e.Collection.CollectionId != PlayingTrackCollection.CollectionId)
        {
            return;
        }

        PlayingTrackCollection = e.Collection;

        // The refresh moved tracks under us (a live filter dropped/restored some), so the carried index may
        // no longer point at the playing track. This is the one place a position must be reconstructed —
        // re-locate the playing track by id (best-effort; see IndexOf's TODO for the duplicate case).
        if (_playingTrack is not null)
        {
            var idx = IndexOf(OrderedTracks, _playingTrack);
            if (idx >= 0 && idx != _playingTrackIndex)
            {
                LogIndexTransition("refresh-relocate", _playingTrackIndex, idx);
                _playingTrackIndex = idx;
            }
        }

        lock (_shuffleLock)
        {
            _shuffleQueue.Clear();
        }

        await PreloadNextAsync();
    }

    // Fired when the stream ended and the engine had nothing prerolled to transition to. Every play
    // mode (including Repeat, which preloads the current track again) keeps the next slot populated,
    // so this is reached only when there genuinely is no next track: an external provider has run dry.
    private void OnPlaybackEnded(PlaybackEndedEvent e)
    {
        _logger.LogDebug("Playback ended with nothing queued, stopping");
        TrackAdvancedByProvider?.Invoke();
        // Already on the serial lane, so clear the state directly rather than round-tripping through
        // StopRequestedEvent.
        StopInternal();
    }

    // Chooses the skip target on the serial lane, so the read of PlayingTrackIndex (the
    // _playingTrack/_playingTrackIndex pair) is ordered against every handler that writes it and can't
    // observe a half-updated advance. Then republishes as a normal track change.
    private void OnSkipRequested(SkipRequestedEvent e)
    {
        if (PlayingTrackCollection is null)
        {
            return;
        }

        var count = OrderedTracks.Count;
        var currentIndex = PlayingTrackIndex; // single read — avoids a double-read race
        var newIndex = e.Forward
            ? currentIndex == count - 1 ? 0 : currentIndex + 1
            : currentIndex == 0 ? count - 1 : currentIndex - 1;
        _logger.LogDebug("User skip-{Dir}: track index {From} -> {To}",
            e.Forward ? "next" : "previous", currentIndex, newIndex);
        _messageBus.PublishTrackChange(PlayingTrackCollection, newIndex);
    }

    private void OnStopRequested(StopRequestedEvent e)
    {
        StopInternal();
    }

    // Clears the playing state and stops the engine. Must run on the service's serial lane: it writes the
    // same _playingTrack/_playingTrackIndex/PlayingTrackCollection trio the advance handlers write, so it is
    // reached only through the bus (public Stop() -> StopRequestedEvent) or from another on-lane handler
    // (OnPlaybackEnded) — never off a caller thread.
    private void StopInternal()
    {
        var from = _playingTrackIndex;
        PlayingTrackCollection = null;
        _playingTrack = null;
        _playingTrackIndex = 0;
        LogIndexTransition("stop", from, -1);
        _playerEngine.Stop();
        _messageBus.Publish(new TrackChangedEvent(-1));
    }

    private Task OnTransitionStarted(TransitionStartedEvent e)
    {
        if (_pendingNext is not { } selection)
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
        _logger.LogDebug("Transition started, advancing to '{Name}'", selection.Track.Name);
        CommitAdvanceTo(selection);
        return Task.CompletedTask;
    }

    private async Task OnTransitionCompleted(TransitionCompletedEvent e)
    {
        // The UI and state were already advanced when the transition started.
        // Now that the old pipeline is torn down, the next-track slot is free
        // so we can pre-load the track that follows the one now playing.
        _pendingNext = null;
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