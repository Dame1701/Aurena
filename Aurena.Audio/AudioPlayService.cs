// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Audio.Events;
using Aurena.Audio.Playback;
using Aurena.Core;
using Aurena.Core.Abstractions;
using Aurena.Core.Configuration;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.Core.Playback;
using Aurena.Core.Services;
using Aurena.Core.TypedIds;
using Microsoft.Extensions.Logging;

namespace Aurena.Audio;

internal class AudioPlayService : IAudioPlayService
{
    private readonly CrossfadeSettings _crossfadeSettings;
    private readonly LinearNavigator _linearNavigator = new();

    // The three built-in navigators, selected by the two play-mode axes (see ModeNavigator): sequential vs
    // shuffle (order) and the loop mode. Persistent instances (not recreated on each toggle) so Shuffle keeps
    // its heard-order/back-history across a toggle and Linear/Shuffle carry their loop flag forward. Shuffle
    // owns the RNG + its permutation; Repeat is stateless.
    private readonly ILogger<AudioPlayService> _logger;
    private readonly IMemoryMessageBus _messageBus;

    // The live play-mode axes. Held on the injected settings object (loaded from persisted config, so it comes
    // up restored) and mutated in place like the other settings coordinators do — the state lives off this
    // bus-subscriber so its setters delegate rather than write lane-owned fields (cf. Volume -> the engine).
    private readonly PlaybackModeSettings _playbackMode;
    private readonly IMediaPlayerEngine _playerEngine;

    // Whose volume the fader is moving — Aurena's own, or the device's while bit-perfect output holds it.
    private readonly OutputVolumeController _volume;

    // The queue's ordered state + context-resume machine. Lane-confined: mutated only from the enqueue handler
    // and the QueueNavigator's peek/advance, all on this instance's serial lane.
    private readonly PlayQueueService _playQueue;

    // The permanent "Up Next" queue decorator wrapping the mode navigator. Unlike the Jukebox override it is
    // always installed; while its backing queue is empty it delegates straight to the mode navigator, so
    // playback is identical to having no queue. Sits inside ActiveNavigator so a Jukebox clear-override lands
    // back on the queue-aware path.
    private readonly QueueNavigator _queueNavigator;

    private readonly Random _random;
    private readonly ITrackNavigator _repeatNavigator = new RepeatNavigator();
    private readonly ShuffleNavigator _shuffleNavigator;

    // Sources keyed by SourceId, used to fill in a track's FilePath on demand the instant before the
    // engine loads or prerolls it. An album track already carries a rooted path, so this is a no-op for
    // it; a playlist row arrives path-less and is resolved here — see EnsurePlayableAsync.
    private readonly Dictionary<SourceId, ITrackSource> _trackSources;

    // An external next-track strategy (the Jukebox) that overrides the mode navigators while set — the
    // documented extensibility seam (docs/playback-collection-boundary.md). Assigned off-lane by the plugin
    // (a reference write is atomic) and read on this instance's serial lane via ActiveNavigator.
    private ITrackNavigator? _overrideNavigator;

    // The track that will become current after the next crossfade or provider-based advancement, together
    // with the position it was chosen at (see NextTrackSelection). Lane-confined — only the bus handlers on
    // this instance's serial queue touch it — so it needs no volatility.
    private NextTrackSelection? _pendingNext;

    // The current playing track. Lane-confined — written and read only on this instance's serial queue (it
    // feeds the refresh-relocation path) — so it needs no volatility.
    private ITrack? _playingTrack;

    // Where playback is: the playing collection and the index into it, as one immutable unit. Written only on
    // the serial lane, but read from the UI thread (CanSkipPrevious, PlayingTrackIndex, GetTrackFromIndex), so
    // it is published through a single volatile reference. Carrying the collection and index together means a
    // cross-thread reader always observes a coherent pair — two separate volatile fields would each stay fresh
    // yet tear relative to each other (a new collection seen with a stale index). null means nothing is playing.
    private volatile PlaybackPosition? _position;

    public AudioPlayService(
        IMemoryMessageBus messageBus,
        IMediaPlayerEngine playerEngine,
        IEnumerable<ITrackSource> trackSources,
        CrossfadeSettings crossfadeSettings,
        PlaybackModeSettings playbackModeSettings,
        PlayQueueService playQueue,
        OutputVolumeController volume,
        ILogger<AudioPlayService> logger,
        Random? random = null)
    {
        _logger = logger;
        _messageBus = messageBus;
        _playerEngine = playerEngine;
        _volume = volume;
        _trackSources = trackSources.ToDictionary(ts => ts.SourceId);
        _crossfadeSettings = crossfadeSettings;
        _playbackMode = playbackModeSettings;
        _playQueue = playQueue;
        _random = random ?? new Random((int)DateTime.Now.Ticks);
        _shuffleNavigator = new ShuffleNavigator(_random);
        // Wrap the mode navigator once. The inner navigator is resolved lazily on every call (via ModeNavigator)
        // so the queue always decorates the navigator the current play-mode axes select.
        _queueNavigator = new QueueNavigator(playQueue, () => ModeNavigator);
        // The axes come up restored from the persisted settings (a fresh install defaults to sequential +
        // loop-off). Seed the navigators' wrap/extend flag from the restored loop mode.
        _linearNavigator.Loop = _shuffleNavigator.Loop = _playbackMode.Loop == LoopMode.All;

        _messageBus.SubscribeAsync<MediaEngineTrackChangedEvent>(MediaTrackChanged);
        _messageBus.SubscribeAsync<PlayingCollectionRefreshedEvent>(OnPlayingCollectionRefreshed);
        _messageBus.Subscribe<PlaybackEndedEvent>(OnPlaybackEnded);
        _messageBus.SubscribeAsync<TransitionStartedEvent>(OnTransitionStarted);
        // Preloading the next track resolves its path on demand, so these advance/settings handlers are
        // async — they run on this subscriber's serial queue alongside MediaTrackChanged.
        _messageBus.SubscribeAsync<TransitionCompletedEvent>(OnTransitionCompleted);
        _messageBus.SubscribeAsync<CrossfadeSettingsChangedEvent>(OnCrossfadeSettingsChanged);
        // Coalesce every out-of-band "recompute the next track" trigger onto this subscriber's serial
        // queue. UpdateNextTrack() and the Shuffle/Loop setters publish PreloadNextRequestedEvent
        // instead of calling PreloadNextAsync fire-and-forget, so the preload can't run concurrently
        // with the handlers above — which also mutate _pendingNextTrack and the engine's preroll slot.
        _messageBus.SubscribeAsync<PreloadNextRequestedEvent>(_ => PreloadNextAsync());
        // Navigation and stop are driven from arbitrary caller threads (transport UI, remote API,
        // assistant, jukebox, album workflows). They publish onto this same serial lane rather than
        // touching _position/_playingTrack directly, so they can't race the advance handlers that read
        // and write that state.
        _messageBus.Subscribe<SkipRequestedEvent>(OnSkipRequested);
        _messageBus.Subscribe<StopRequestedEvent>(OnStopRequested);
        // Enqueue is a command published from arbitrary threads (track-list menus, remote, assistant). Applying
        // it here, on this serial lane, keeps the queue state lane-confined — the publishers never touch it.
        _messageBus.Subscribe<EnqueueTrackRequestedEvent>(OnEnqueueRequested);
        // The "Up Next" panel's edit gestures, applied on the same lane for the same reason.
        _messageBus.Subscribe<RemoveFromPlayQueueRequestedEvent>(OnRemoveFromQueueRequested);
        _messageBus.Subscribe<ReorderPlayQueueRequestedEvent>(OnReorderQueueRequested);
        _messageBus.Subscribe<ClearPlayQueueRequestedEvent>(OnClearQueueRequested);
        // Restore the persisted queue onto this lane at startup (the persister rebuilt the entries off-lane).
        _messageBus.Subscribe<RestorePlayQueueRequestedEvent>(OnRestoreQueueRequested);
        // Start a restored/queued run when nothing is playing (the transport Play button, otherwise inert).
        _messageBus.Subscribe<StartPlayQueueRequestedEvent>(OnStartQueueRequested);
    }

    // The playing collection's ordered tracks. The collection is a TrackCollectionSnapshot whose OrderedTracks
    // is a frozen, non-reallocating list, so this reads straight through; empty when nothing is playing.
    private IReadOnlyList<ITrack> OrderedTracks => _position?.Collection.OrderedTracks ?? [];

    // The strategy that decides the track around the current one: the Jukebox override when one is set,
    // otherwise the always-installed queue decorator (which itself delegates to the active play mode's
    // navigator while its queue is empty). Read only on the serial lane.
    private ITrackNavigator ActiveNavigator => _overrideNavigator ?? _queueNavigator;

    // Selected by the two axes: repeat-one short-circuits to the Repeat navigator regardless of order; otherwise
    // the order axis picks Shuffle vs Linear, and those two carry the loop-all/off boundary via their Loop flag.
    private ITrackNavigator ModeNavigator =>
        Loop == LoopMode.One ? _repeatNavigator
        : Shuffle ? _shuffleNavigator
        : _linearNavigator;

    // A read-only snapshot of where playback is, handed to the active navigator for every peek/commit.
    private PlaybackCursor CurrentCursor => CursorOf(_position);

    public void UpdateNextTrack()
    {
        _messageBus.Publish(new PreloadNextRequestedEvent());
    }

    // Gates the transport's previous button. A pure navigator query (HasPrevious never mutates), so it's safe to
    // read off the playback lane from the UI thread. Snapshots _position once so the null check and the cursor
    // it builds see the same coherent (collection, index) pair.
    public bool CanSkipPrevious
    {
        get
        {
            var position = _position;
            return position is not null && ActiveNavigator.HasPrevious(CursorOf(position));
        }
    }

    public void SetNavigatorOverride(ITrackNavigator navigator)
    {
        _overrideNavigator = navigator;
    }

    public void ClearNavigatorOverride()
    {
        _overrideNavigator = null;
    }

    // Changing either play-mode axis mid-track must re-evaluate the prerolled next track: the engine always
    // keeps a "next" slot populated for the gapless/crossfade swap, so a stale slot chosen under the previous
    // mode would otherwise play through. Most visibly, switching to repeat-one has to re-point the prerolled
    // next at the current track so the engine loops it; switching loop off at the last track has to drop the
    // prerolled wrap-around so playback stops. Re-preloading is a no-op when nothing is playing.
    public bool Shuffle
    {
        get => _playbackMode.Shuffle;
        set
        {
            if (_playbackMode.Shuffle == value)
            {
                return;
            }

            _playbackMode.Shuffle = value;
            _messageBus.Publish(new PreloadNextRequestedEvent());
            PublishModeChanged();
        }
    }

    public LoopMode Loop
    {
        get => _playbackMode.Loop;
        set
        {
            if (_playbackMode.Loop == value)
            {
                return;
            }

            _playbackMode.Loop = value;
            // Linear/Shuffle wrap (extend) only in loop-all; repeat-one is handled by ModeNavigator swapping to
            // the Repeat navigator, so their flag is immaterial there. Persistent instances, so the flag is
            // pushed onto them rather than recreating them (which would drop Shuffle's heard history).
            _linearNavigator.Loop = _shuffleNavigator.Loop = value == LoopMode.All;
            _messageBus.Publish(new PreloadNextRequestedEvent());
            PublishModeChanged();
        }
    }

    // The position of the currently playing track. Authoritative and carried: every advance
    // (MediaTrackChanged, CommitAdvanceTo) and skip sets this to the index its producer chose, so it is
    // never reconstructed from the track — a reconstruction that would be ambiguous when the collection holds
    // the same track id more than once. The only thing that can invalidate it is an in-place collection
    // refresh that moves tracks under us; OnPlayingCollectionRefreshed re-locates it there.
    public int PlayingTrackIndex => _position?.Index ?? 0;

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

    // Routed rather than handed straight to the engine: bit-perfect output takes Aurena's own volume out
    // of the chain, and the fader then moves the device's instead. Every caller (transport, remote API,
    // assistant) comes through here, so the rule is applied once rather than known in three places.
    public float Volume
    {
        get => _volume.Volume;
        set => _volume.Volume = value;
    }

    public bool IsMuted
    {
        get => _volume.IsMuted;
        set => _volume.IsMuted = value;
    }

    public AudioVolumeSource VolumeSource => _volume.Source;

    // The playing collection, derived from the single published position so it stays coherent with
    // PlayingTrackIndex. null when nothing is playing.
    public TrackCollection? PlayingTrackCollection => _position?.Collection;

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

    // Announces the current axes so the persistence layer writes them back to the settings file. The service
    // owns the play-mode state, so it is the single publisher — any caller that changes an axis triggers a save.
    private void PublishModeChanged() => _messageBus.Publish(new PlaybackModeChangedEvent(_playbackMode.Shuffle, _playbackMode.Loop));

    // Builds a navigator cursor from one position snapshot, so the collection and index it carries are always
    // the coherent pair captured in a single read of _position rather than two independent reads that could tear.
    // The collection travels on the cursor too so the queue can freeze the context's identity for its resume.
    private static PlaybackCursor CursorOf(PlaybackPosition? position) =>
        new(position?.Collection.OrderedTracks ?? [], position?.Index ?? 0, position?.Collection);

    // Chooses the next track together with its position, so the index travels with the advance instead of
    // being reconstructed from the track at commit time (which is ambiguous when a collection holds the same
    // track id more than once). The active navigator owns the choice: the Jukebox override when set,
    // otherwise the current play mode's navigator.
    private NextTrackSelection? SelectNext()
        => PlayingTrackCollection is null ? null : ActiveNavigator.PeekNext(CurrentCursor);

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
    // so nothing is reconstructed here. A selection may also carry its own collection (a provider/queue entry
    // drawn from a different collection than the one playing); a null collection means "the collection already
    // playing", the historical in-collection re-index. The range guard rejects only a stale/foreign index
    // within the collection the selection actually targets.
    private void CommitAdvanceTo(NextTrackSelection selection)
    {
        var current = _position;
        var from = current?.Index ?? 0;
        _playingTrack = selection.Track;

        var target = selection.Collection ?? current?.Collection;
        if (target is not null && (uint)selection.Index < (uint)target.OrderedTracks.Count)
        {
            var collectionChanged = current is null || target.CollectionId != current.Collection.CollectionId;
            _position = new PlaybackPosition(target, selection.Index);

            // A cross-collection advance switches the playing set under the navigator, so drop its
            // collection-scoped state (Shuffle's order + history) and regenerate it against the new set —
            // exactly as the fresh-load path does in MediaTrackChanged.
            if (collectionChanged)
            {
                ActiveNavigator.OnCollectionChanged(CurrentCursor);
            }
        }

        LogIndexTransition(_overrideNavigator is not null ? "provider-advance" : "advance", from, PlayingTrackIndex);
        // Carry the collection the index now points into — a cross-collection advance (queue drain, provider)
        // switched it under us, and downstream consumers must resolve the track against this, not a stale cache.
        _messageBus.Publish(new TrackChangedEvent(
            PlayingTrackIndex, _position is { } p ? TrackCollectionSnapshot.From(p.Collection) : null));
    }

    // Safety-net trace of every change to the playing position: the path that caused it, the old/new index,
    // the active mode, the collection, and the managed thread id. Greppable as "Playing index". If a
    // wrong-track report ever resurfaces, this pins whether the bad index came from a natural advance, the
    // provider, a fresh load, a skip-driven load, a stop or the refresh relocation — and the thread id flags
    // any write that somehow escaped the bus's serial lane.
    private void LogIndexTransition(string via, int from, int to) =>
        _logger.LogDebug(
            "Playing index {From} -> {To} via {Via} (shuffle {Shuffle}, loop {Loop}, collection '{Collection}', thread {Thread})",
            from, to, via, Shuffle, Loop, PlayingTrackCollection?.Name ?? "<none>",
            Environment.CurrentManagedThreadId);

    // Re-locates the playing entry after an in-place refresh by its carried per-entry identity: the ordinal
    // occurrence of its track id in the pre-refresh order — derived from the authoritative index we already
    // hold, not re-scanned blindly. Matching that same occurrence in the refreshed set keeps playback on the
    // exact entry even when the collection holds the same track id more than once, where a first-match id scan
    // would jump to the wrong occurrence. A live filter drops/restores entries without reordering the
    // survivors, so the occurrence is stable across the refresh. Returns the new index, or -1 if that entry
    // did not survive.
    private static int LocatePlayingEntry(
        IReadOnlyList<ITrack> previousTracks, int playingIndex, IReadOnlyList<ITrack> refreshedTracks, TrackId id)
    {
        if ((uint)playingIndex >= (uint)previousTracks.Count)
        {
            return -1;
        }

        // Which occurrence of the id the playing entry is (1-based) in the pre-refresh order.
        var occurrence = 0;
        for (var i = 0; i <= playingIndex; i++)
        {
            if (previousTracks[i].Id == id)
            {
                occurrence++;
            }
        }

        // The same occurrence in the refreshed order.
        var seen = 0;
        for (var i = 0; i < refreshedTracks.Count; i++)
        {
            if (refreshedTracks[i].Id == id && ++seen == occurrence)
            {
                return i;
            }
        }

        return -1;
    }

    // Ordered track ids, not just the count: a rescan that replaced one file with another keeps the count
    // and is still a different album to navigate.
    private static bool TrackSetChanged(TrackCollection playing, TrackCollection incoming)
    {
        if (playing.OrderedTracks.Count != incoming.OrderedTracks.Count)
        {
            return true;
        }

        for (var i = 0; i < playing.OrderedTracks.Count; i++)
        {
            if (playing.OrderedTracks[i].Id != incoming.OrderedTracks[i].Id)
            {
                return true;
            }
        }

        return false;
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

        // MediaTrackChanged and OnTransitionStarted both mutate the position, and rapid selections republish
        // this event. The message bus now serialises every handler on this instance through one queue, so these
        // can no longer overlap.
        var current = _position;
        var collectionChanged = e.TrackCollection.CollectionId != current?.Collection.CollectionId;

        // The event's index is authoritative — the publisher chose this exact position — so adopt it directly;
        // nothing is reconstructed. When the collection id is unchanged the existing (same-id) snapshot is kept;
        // a new collection adopts the event's payload, which is already an immutable snapshot (the publish helper
        // froze it). _playingTrack is kept in step for the refresh-relocation path.
        var from = current?.Index ?? 0;
        var track = e.TrackCollection.OrderedTracks[e.NewTrackIndex];

        // Keeping the existing snapshot for a known id stops a plain track-to-track move churning it — but
        // only while it still describes the same album. A rescan that finds a new file republishes the same
        // collection id with one more track, and holding the old snapshot left everything that reads the
        // playing collection (navigation, the transport listing, the queue's context) working from an album
        // that ended a track early, until the app was restarted.
        var collection = collectionChanged || TrackSetChanged(current!.Collection, e.TrackCollection)
            ? e.TrackCollection
            : current.Collection;
        _playingTrack = track;
        _position = new PlaybackPosition(collection, e.NewTrackIndex);

        // A fresh load is an explicit (re)navigation — the user started a new album/track, or a skip landed
        // here — so re-base the queue's context to this position: any pending "Up Next" entries now resume
        // around here, not around wherever playback was when they were queued. The queue's own natural drain
        // never routes through this handler, so this can't disturb a resume in flight.
        _playQueue.ResetContext();

        // A new collection resets any collection-scoped navigator state (e.g. Shuffle's order + history) so
        // its next pick is drawn from this collection, anchored at the track just started — not from indices
        // into the previous collection, which against a shorter one would peek out of range and stop
        // playback dead at end-of-track. A same-id jump (user clicked another track in the playing
        // collection) is left for the navigator to re-anchor on its next peek.
        if (collectionChanged)
        {
            ActiveNavigator.OnCollectionChanged(CurrentCursor);
        }

        _logger.LogDebug("Loading track '{Name}' from collection '{Collection}'", track.Name, collection.Name);
        LogIndexTransition("load", from, PlayingTrackIndex);

        // A fresh Load installs a brand-new engine already at position 0, so no seek is issued here: a
        // Position=0 would route to the OUTGOING (still-primary) engine and, for retro, trigger a full
        // RestartSound that replays the tune's opening into the live pipeline (the first-second glitch).
        _playerEngine.Load(await EnsurePlayableAsync(track) ?? track);

        _messageBus.Publish(new TrackChangedEvent(PlayingTrackIndex, TrackCollectionSnapshot.From(collection)));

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
        var current = _position;
        if (current is null || e.Collection.CollectionId != current.Collection.CollectionId)
        {
            return;
        }

        // The pre-refresh order carries the playing entry's identity (its ordinal occurrence of the track id);
        // the refreshed order is where we relocate it to.
        var previousTracks = current.Collection.OrderedTracks;
        var refreshedTracks = e.Collection.OrderedTracks;

        // The refresh moved tracks under us (a live filter dropped/restored some), so the carried index may no
        // longer point at the playing track. Re-locate it by carried per-entry identity, not a first-match id
        // scan — the latter jumps to the wrong entry when the collection holds the same track id twice.
        var index = current.Index;
        if (_playingTrack is not null)
        {
            var idx = LocatePlayingEntry(previousTracks, current.Index, refreshedTracks, _playingTrack.Id);
            if (idx >= 0 && idx != current.Index)
            {
                LogIndexTransition("refresh-relocate", current.Index, idx);
                index = idx;
            }
        }

        // Publish the new collection and the relocated index as one swap, so a cross-thread reader never sees
        // the refreshed collection paired with the pre-refresh index.
        _position = new PlaybackPosition(e.Collection, index);

        // The set changed under us (same id, different contents), so drop navigator state built against the
        // stale set and regenerate against the refreshed one, anchored at the (possibly relocated) track.
        ActiveNavigator.OnCollectionChanged(CurrentCursor);

        await PreloadNextAsync();
    }

    // Fired when the stream ended and the engine had nothing prerolled to transition to. Every play
    // mode (including Repeat, which preloads the current track again) keeps the next slot populated,
    // so this is reached only when there genuinely is no next track: an external provider has run dry.
    private void OnPlaybackEnded(PlaybackEndedEvent e)
    {
        _logger.LogDebug("Playback ended with nothing queued, stopping");
        // Let a run-dry override (the Jukebox) consume its empty queue and go idle before we stop.
        ActiveNavigator.OnAdvanced(CurrentCursor);
        // Already on the serial lane, so clear the state directly rather than round-tripping through
        // StopRequestedEvent.
        StopInternal();
    }

    // Chooses the skip target on the serial lane, so the read of the position (collection + index) is
    // ordered against every handler that writes it and can't observe a half-updated advance. Routes through
    // the active navigator so a manual skip obeys the play
    // mode exactly like an auto-advance: Next in Shuffle picks a shuffled track (not index+1), Previous
    // walks the heard order back. Then commits the navigator's move and republishes as a normal track
    // change. A navigator with nothing in that direction (Shuffle at the start of its history, a forward-only
    // Jukebox) returns null and the skip is a no-op.
    private void OnSkipRequested(SkipRequestedEvent e)
    {
        if (PlayingTrackCollection is null)
        {
            return;
        }

        var cursor = CurrentCursor;
        var selection = e.Forward ? ActiveNavigator.PeekNext(cursor) : ActiveNavigator.PeekPrevious(cursor);
        if (selection is not { } target)
        {
            _logger.LogDebug("User skip-{Dir}: nothing in that direction, ignoring", e.Forward ? "next" : "previous");
            return;
        }

        if (e.Forward)
        {
            ActiveNavigator.OnAdvanced(cursor);
        }
        else
        {
            ActiveNavigator.OnMovedBack(cursor);
        }

        _logger.LogDebug("User skip-{Dir}: track index {From} -> {To}",
            e.Forward ? "next" : "previous", cursor.CurrentIndex, target.Index);
        // Honour the collection the selection carries — a manual Next into a cross-collection queue head (or any
        // provider whose track lives elsewhere) must load that collection, not re-index into the current one.
        _messageBus.PublishTrackChange(target.Collection ?? PlayingTrackCollection, target.Index);
    }

    private void OnStopRequested(StopRequestedEvent e)
    {
        StopInternal();
    }

    // Applies an "Up Next" enqueue on the serial lane. With something already playing the track joins the queue
    // and we re-evaluate the prerolled next (the imminent next may now be the queued head). With nothing playing
    // there is no transition cycle to drive the queue and no context to resume to, so the request simply starts
    // that track — enqueuing on a stopped player behaves like pressing play, matching mainstream players.
    private void OnEnqueueRequested(EnqueueTrackRequestedEvent e)
    {
        if (PlayingTrackCollection is null)
        {
            _logger.LogDebug("Enqueue with nothing playing — starting '{Collection}' at index {Index}",
                e.Collection.Name, e.Index);
            _messageBus.PublishTrackChange(e.Collection, e.Index);
            return;
        }

        _playQueue.Enqueue(e.Collection, e.Index, e.Position);
        _logger.LogDebug("Enqueued track index {Index} of '{Collection}' ({Position})",
            e.Index, e.Collection.Name, e.Position);
        // The imminent next track may now be the queued head, so re-preload onto this same lane.
        _messageBus.Publish(new PreloadNextRequestedEvent());
    }

    // Removes one queued entry on the serial lane, then re-evaluates the prerolled next — removing the head
    // changes what plays next, so the engine's next slot must be refreshed.
    private void OnRemoveFromQueueRequested(RemoveFromPlayQueueRequestedEvent e)
    {
        _playQueue.Remove(e.EntryId);
        _messageBus.Publish(new PreloadNextRequestedEvent());
    }

    // Reorders the queue on the serial lane, then re-evaluates the prerolled next — moving an entry to or
    // from the head changes what plays next, so the engine's next slot must be refreshed.
    private void OnReorderQueueRequested(ReorderPlayQueueRequestedEvent e)
    {
        _playQueue.Move(e.EntryId, e.TargetEntryId, e.InsertBefore);
        _messageBus.Publish(new PreloadNextRequestedEvent());
    }

    // Empties the queue on the serial lane; the frozen context stays, so the prerolled next becomes the
    // context's own next again.
    private void OnClearQueueRequested(ClearPlayQueueRequestedEvent e)
    {
        _playQueue.Clear();
        _messageBus.Publish(new PreloadNextRequestedEvent());
    }

    // Repopulates the queue from persisted entries at startup. Applied on the lane; if a track is already
    // playing the imminent next may now be the restored head, so re-evaluate the preroll.
    private void OnRestoreQueueRequested(RestorePlayQueueRequestedEvent e)
    {
        _playQueue.Restore(e.Entries.Select(entry => (entry.EntryId, entry.Collection, entry.Index)));
        _messageBus.Publish(new PreloadNextRequestedEvent());
    }

    // Starts the queue from its head when nothing is playing — the only way to kick off a queue restored on
    // relaunch, which has no current track for the normal advance to run from. A no-op when a track is already
    // playing (the queue will drain naturally after it) or the queue is empty.
    private void OnStartQueueRequested(StartPlayQueueRequestedEvent e)
    {
        if (PlayingTrackCollection is not null || !_playQueue.TryDequeueHead(out var collection, out var index))
        {
            return;
        }

        _messageBus.PublishTrackChange(collection, index);
    }

    // Clears the playing state and stops the engine. Must run on the service's serial lane: it writes the same
    // _position/_playingTrack state the advance handlers write, so it is reached only through the bus (public
    // Stop() -> StopRequestedEvent) or from another on-lane handler (OnPlaybackEnded) — never off a caller thread.
    private void StopInternal()
    {
        var from = _position?.Index ?? 0;
        _position = null;
        _playingTrack = null;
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

        // Consume the peeked proposal first — Shuffle steps its position over the heard track, the Jukebox
        // dequeues its entry — so the navigator's history is up to date before CommitAdvanceTo publishes
        // TrackChangedEvent and the transport re-reads CanSkipPrevious. (Order is otherwise immaterial: the
        // navigators ignore the cursor here.)
        ActiveNavigator.OnAdvanced(CurrentCursor);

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

    // The cross-thread-shared playing position: the collection and the index into it, held together so they are
    // published (and observed) as one coherent unit through the single volatile _position reference. Immutable —
    // an advance/refresh swaps in a new instance rather than mutating fields independently.
    private sealed record PlaybackPosition(TrackCollection Collection, int Index);
}