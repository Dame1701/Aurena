// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using Aurena.Core;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.Core.Shell;
using Jukebox.Plugin.Events;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jukebox.Plugin.Jukebox;

// The jukebox playback state machine: the ordered queue, the now-playing entry, and the active/idle
// and take-over transitions that wire it to the audio engine. The surrounding concerns are delegated
// to collaborators — fairness positioning (JukeboxFairnessPolicy), the add cooldown
// (JukeboxCooldownTracker), track hydration (TrackHydrationCache), and durability
// (JukeboxQueuePersister) — leaving this class to own queue state and the engine handshake.
internal sealed class JukeboxService : IJukeboxService, IHostedService
{
    private readonly IAudioPlayService _audioService;
    private readonly JukeboxCooldownTracker _cooldowns;
    private readonly TrackHydrationCache _hydration;
    private readonly Lock _lock = new();
    private readonly ILogger<JukeboxService> _logger;
    private readonly IMemoryMessageBus _messageBus;
    private readonly JukeboxNavigator _navigator;
    private readonly JukeboxQueuePersister _persister;
    private readonly List<JukeboxEntry> _queue = new();
    private readonly JukeboxSettings _settings;

    // Set before publishing MediaEngineTrackChangedEvent so we can ignore our own events
    private (Guid CollectionId, int TrackIndex)? _expectedPlay;
    private bool _isActive;
    private JukeboxEntry? _nowPlaying;


    public JukeboxService(
        IMemoryMessageBus messageBus,
        IAudioPlayService audioService,
        IEnumerable<ITrackStore> trackStores,
        IServiceScopeFactory scopeFactory,
        JukeboxSettings settings,
        ILogger<JukeboxService> logger)
    {
        _messageBus = messageBus;
        _audioService = audioService;
        _settings = settings;
        _logger = logger;
        _cooldowns = new JukeboxCooldownTracker(settings);
        _hydration = new TrackHydrationCache(trackStores);
        _navigator = new JukeboxNavigator(this);
        _persister = new JukeboxQueuePersister(scopeFactory, BuildPersistSnapshot, logger);

        messageBus.SubscribeAsync<MediaEngineTrackChangedEvent>(OnTrackChangedAsync);
        messageBus.SubscribeAsync<JukeboxSettingsChangedEvent>(OnSettingsChangedAsync);
        messageBus.SubscribeAsync<ShellModeChangedEvent>(OnShellModeChangedAsync);
        messageBus.SubscribeAsync<ShellActionRequestedEvent>(OnShellActionRequestedAsync);
    }

    // Concrete-only (not on IJukeboxService — nothing consumes it polymorphically): the fairness
    // tests read the queue directly. Production reads state via GetState()/JukeboxQueueChangedEvent.
    public IReadOnlyList<JukeboxEntry> Queue
    {
        get
        {
            lock (_lock)
            {
                return _queue.ToList();
            }
        }
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        // Restore is best-effort: a failure here (DB not ready, a store throwing) must never stop the
        // app launching — worst case the jukebox starts with an empty queue.
        try
        {
            await RestoreQueueAsync();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to restore persisted jukebox queue");
        }

        _persister.Start();
    }

    public Task StopAsync(CancellationToken cancellationToken)
        => _persister.StopAsync();

    public async Task<AddTrackResult> AddTrackAsync(
        string userId, string username,
        Guid collectionId, int trackIndex,
        string trackTitle, string? artist, string? collectionName, string? artworkPath, double? durationSeconds)
    {
        // Hydrate the collection's tracks up front (outside the lock) so the synchronous play paths
        // can resolve the queued track even though the resident store holds only a summary.
        var hydrated = await _hydration.HydrateAsync(collectionId);

        // Also hydrate any not-yet-hydrated restored entries: adding here can activate the jukebox and
        // play the head of the queue, which may be a restored entry whose tracks aren't loaded yet.
        await EnsureQueueHydratedAsync();

        JukeboxEntry? addedEntry;
        int? cooldownSeconds;
        var refreshNextTrack = false;
        lock (_lock)
        {
            var userCount = _queue.Count(e => e.UserId == userId);
            if (userCount >= JukeboxFairnessPolicy.MaxTracksPerUser)
            {
                return new AddTrackResult(
                    false,
                    $"You've got {JukeboxFairnessPolicy.MaxTracksPerUser} tracks in the queue — more room opens once one plays",
                    null);
            }

            var remaining = _cooldowns.RemainingSeconds(userId);
            if (remaining is not null)
            {
                return new AddTrackResult(false, $"Next track unlocks in {remaining}s", null, remaining);
            }

            if (hydrated is not null)
            {
                _hydration.Cache(collectionId, hydrated);
            }

            var pos = JukeboxFairnessPolicy.FindInsertionIndex(_queue, userId);
            addedEntry = new JukeboxEntry(
                Guid.NewGuid(), userId, username,
                collectionId, trackIndex,
                trackTitle, artist, collectionName, artworkPath, durationSeconds,
                DateTime.UtcNow);

            _queue.Insert(pos, addedEntry);
            _cooldowns.Record(userId);

            cooldownSeconds = _settings.CooldownEnabled ? _settings.CooldownDurationSeconds : null;

            if (!_isActive)
            {
                _isActive = true;
                if (_nowPlaying is null)
                {
                    AdvanceInternal();
                    return new AddTrackResult(true, null, addedEntry, cooldownSeconds);
                }
            }

            // The new entry is now the imminent next track — tell the audio service to
            // preload it. This covers the common case where the queue was empty when the
            // current track started (so nothing was preloaded) and a user has since queued.
            refreshNextTrack = pos == 0 && _nowPlaying is not null;
        }

        if (refreshNextTrack)
        {
            _audioService.UpdateNextTrack();
        }

        PublishState();
        return new AddTrackResult(true, null, addedEntry, cooldownSeconds);
    }

    public bool RemoveEntry(Guid entryId, string userId)
    {
        var refreshNextTrack = false;
        lock (_lock)
        {
            var entry = _queue.FirstOrDefault(e => e.EntryId == entryId && e.UserId == userId);
            if (entry is null)
            {
                return false;
            }

            refreshNextTrack = _queue.IndexOf(entry) == 0 && _nowPlaying is not null;
            _queue.Remove(entry);
            // Entry was still queued (not playing) — cancelling it resets the cooldown
            _cooldowns.Clear(userId);
            PruneHydration();
        }

        if (refreshNextTrack)
        {
            _audioService.UpdateNextTrack();
        }

        PublishState();
        return true;
    }

    public JukeboxUserStatus GetUserStatus(string userId)
    {
        lock (_lock)
        {
            var count = _queue.Count(e => e.UserId == userId);

            var cooldownRemaining = _cooldowns.RemainingSeconds(userId);

            int? nextPos = null;
            var idx = _queue.FindIndex(e => e.UserId == userId);
            if (idx >= 0)
            {
                nextPos = idx + 1;
            }

            return new JukeboxUserStatus(count, cooldownRemaining is not null, cooldownRemaining, nextPos);
        }
    }

    public JukeboxState GetState()
    {
        lock (_lock)
        {
            return new JukeboxState(_isActive, _nowPlaying, _queue.ToImmutableArray());
        }
    }

    public void Activate()
    {
        lock (_lock)
        {
            _isActive = true;
            _logger.LogDebug("Jukebox activated (queue depth {QueueDepth})", _queue.Count);
        }

        PublishState();
    }

    public void Deactivate()
    {
        lock (_lock)
        {
            _isActive = false;
            _audioService.ClearNavigatorOverride();
            _logger.LogDebug("Jukebox deactivated (queue depth {QueueDepth})", _queue.Count);
        }

        PublishState();
    }

    public void TakeOver()
    {
        lock (_lock)
        {
            _isActive = true;
            _logger.LogDebug(
                "Jukebox take-over: re-queued now-playing={Requeued}, queue depth {QueueDepth}",
                _nowPlaying is not null, _queue.Count);

            if (_nowPlaying is not null)
            {
                _queue.Insert(0, _nowPlaying);
                _nowPlaying = null;
            }

            AdvanceInternal();
        }
    }

    // Stops the current track and empties the queue. PublishState persists the now-empty queue, so the
    // clear survives a relaunch too. Mirrors the AdvanceInternal teardown (all under the lock). Runs on
    // a message-bus thread (off the UI thread), like every other jukebox Stop() — the engine teardown
    // (Stop/Dispose of the GStreamer pipelines) must not run on the UI thread, or it leaves the
    // pipeline half-torn-down (it keeps emitting and the next Stop throws ObjectDisposed).
    public void ClearQueue()
    {
        lock (_lock)
        {
            _logger.LogDebug("Jukebox queue cleared ({QueueDepth} entries discarded)", _queue.Count);
            _queue.Clear();
            GoIdle();
            _hydration.Clear();
            _audioService.Stop();
            PublishState();
        }
    }

    // Reloads a queue persisted before the last shutdown/crash. The whole ordered set (the
    // ex-now-playing entry sits at the head) reloads as the queue, inactive and not playing; the
    // normal activation/take-over flow then starts playback from the head.
    //
    // Load track-less for now. At startup the album summaries the track stores need to hydrate aren't
    // loaded yet, so hydration is deferred to EnsureQueueHydratedAsync, which runs at the activation
    // seams (mode change / add) once summaries are available. Track-less is fine until then: a queued
    // entry carries its own title/artist for display; only playback needs tracks.
    private async Task RestoreQueueAsync()
    {
        var restored = await _persister.LoadAsync();
        if (restored.Count == 0)
        {
            return;
        }

        // Drop entries whose collection (or the track within it) is gone — a collection deleted, or a whole
        // media pool removed, since the queue was saved. The entry carries a denormalised title, so without
        // this a phantom would sit in the visible queue until it reached the head and was skipped. Hydrating
        // here caches each surviving collection, so the play paths resolve it without a second load. An entry
        // whose collection resolves but whose track index now points past the end (tracks pruned) is dropped
        // too, matching the play path's own validity test.
        var live = new List<JukeboxEntry>(restored.Count);
        foreach (var entry in restored)
        {
            // HydrateAsync loads the full track list (the authority on existence and track count), unlike
            // Resolve, which at restore time would fall back to a possibly track-less store summary.
            var collection = await _hydration.HydrateAsync(entry.CollectionId);
            if (collection is null || entry.TrackIndex >= collection.OrderedTracks.Count)
            {
                continue;
            }

            _hydration.Cache(entry.CollectionId, collection);
            live.Add(entry);
        }

        if (live.Count != restored.Count)
        {
            _logger.LogInformation(
                "Dropped {Count} jukebox queue entr(y/ies) whose track no longer exists",
                restored.Count - live.Count);
        }

        lock (_lock)
        {
            _queue.Clear();
            _queue.AddRange(live);
        }
    }

    // Hydrates every collection referenced by the current now-playing/queue. Called at the async
    // activation seams because the track stores can only hydrate albums whose summaries have loaded.
    private async Task EnsureQueueHydratedAsync()
    {
        HashSet<Guid> referenced;
        lock (_lock)
        {
            referenced = ReferencedCollectionIds();
        }

        await _hydration.EnsureHydratedAsync(referenced);
    }

    // Drops hydrated collections no longer referenced by the now-playing entry or the queue.
    // Caller holds _lock.
    private void PruneHydration()
    {
        _hydration.Prune(ReferencedCollectionIds());
    }

    // The collections the now-playing entry and queue currently reference. Caller holds _lock.
    private HashSet<Guid> ReferencedCollectionIds()
    {
        var referenced = new HashSet<Guid>();
        if (_nowPlaying is not null)
        {
            referenced.Add(_nowPlaying.CollectionId);
        }

        foreach (var entry in _queue)
        {
            referenced.Add(entry.CollectionId);
        }

        return referenced;
    }

    private Task OnSettingsChangedAsync(JukeboxSettingsChangedEvent e)
    {
        _settings.CooldownEnabled = e.CooldownEnabled;
        _settings.CooldownDurationSeconds = e.CooldownDurationSeconds;
        return Task.CompletedTask;
    }

    private async Task OnShellModeChangedAsync(ShellModeChangedEvent e)
    {
        // Idempotent: this also fires when the jukebox re-publishes its mode on queue changes (same mode),
        // so only act on the actual enter/leave transition.
        if (e.Mode is JukeboxShellMode)
        {
            if (_isActive)
            {
                return;
            }

            _audioService.Stop();
            // Hydrate a restored queue here — by now the album summaries the track stores need are
            // loaded, so the tracks resolve when TakeOver starts playback from the head.
            await EnsureQueueHydratedAsync();
            TakeOver();
        }
        else if (_isActive)
        {
            Deactivate();
            _audioService.Stop();
        }
    }

    // Manual "skip to next queue item" from the transport. Advances via the normal play path (which
    // sets the right collection context for the next track's album). No-op when inactive or the queue
    // is empty — the transport disables the button in those cases, this just guards against races.
    private Task OnShellActionRequestedAsync(ShellActionRequestedEvent e)
    {
        if (e is not { ModeId: JukeboxShellMode.ModeId, Action: ShellAction.SkipNext })
        {
            return Task.CompletedTask;
        }

        lock (_lock)
        {
            if (_isActive && _queue.Count > 0)
            {
                AdvanceInternal();
            }
        }

        return Task.CompletedTask;
    }

    private Task OnTrackChangedAsync(MediaEngineTrackChangedEvent e)
    {
        bool deactivate;
        lock (_lock)
        {
            if (_expectedPlay.HasValue &&
                _expectedPlay.Value.CollectionId == e.TrackCollection.CollectionId &&
                _expectedPlay.Value.TrackIndex == e.NewTrackIndex)
            {
                _expectedPlay = null;
                return Task.CompletedTask;
            }

            // External play — take over detected
            deactivate = _isActive;
            if (deactivate)
            {
                _logger.LogDebug(
                    "Jukebox deactivating: external play detected (collection {CollectionId}, track index {TrackIndex})",
                    e.TrackCollection.CollectionId, e.NewTrackIndex);
                _isActive = false;
                _expectedPlay = null;
                _audioService.ClearNavigatorOverride();
            }
        }

        if (deactivate)
        {
            PublishState();
        }

        return Task.CompletedTask;
    }

    private void Advance()
    {
        lock (_lock)
        {
            AdvanceInternal();
        }
    }

    // Must be called with _lock held.
    private void AdvanceInternal()
    {
        if (_queue.Count == 0)
        {
            _logger.LogDebug("Jukebox advance: queue empty, stopping and going idle");
            GoIdle();
            _audioService.Stop();
            PruneHydration();
            PublishState();
            return;
        }

        _nowPlaying = _queue[0];
        _queue.RemoveAt(0);
        _logger.LogDebug(
            "Jukebox advance to entry {EntryId} '{TrackTitle}' (collection {CollectionId}, track index {TrackIndex}); {QueueDepth} remaining",
            _nowPlaying.EntryId, _nowPlaying.TrackTitle, _nowPlaying.CollectionId, _nowPlaying.TrackIndex, _queue.Count);
        _audioService.SetNavigatorOverride(_navigator);
        PlayEntry(_nowPlaying);
        PruneHydration();
        PublishState();
    }

    // The jukebox has nothing left to play: drop the now-playing entry, go inactive, and release the audio
    // navigator override so next-track selection returns to the built-in play modes. Callers add their own
    // surrounding teardown (stop the engine, prune hydration, publish state). Caller holds _lock.
    private void GoIdle()
    {
        _nowPlaying = null;
        _isActive = false;
        _audioService.ClearNavigatorOverride();
    }

    // Internal, not private: the JukeboxNavigator (the audio-service override) delegates its peek here.
    internal NextTrackSelection? PeekNextJukeboxTrack()
    {
        lock (_lock)
        {
            if (_queue.Count == 0)
            {
                return null;
            }

            var entry = _queue[0];
            var collection = _hydration.Resolve(entry.CollectionId);
            if (collection is not null && entry.TrackIndex < collection.OrderedTracks.Count)
            {
                // Carry the entry's own index AND its collection — a jukebox queue jumps freely between
                // albums, so the audio service switches to this collection gaplessly rather than re-indexing
                // into the one still playing. Frozen to a snapshot so the immutable position the service
                // publishes never carries a live aggregate. Carrying the index (not just the track) keeps a
                // duplicate track id disambiguated, since the position is known here.
                var snapshot = TrackCollectionSnapshot.From(collection);
                return new NextTrackSelection(snapshot.OrderedTracks[entry.TrackIndex], entry.TrackIndex, snapshot);
            }

            return null;
        }
    }

    // Internal, not private: the JukeboxNavigator (the audio-service override) delegates its advance here.
    internal void OnJukeboxTrackAdvanced()
    {
        lock (_lock)
        {
            if (_queue.Count > 0)
            {
                _nowPlaying = _queue[0];
                _queue.RemoveAt(0);
                _logger.LogDebug(
                    "Jukebox track advanced by provider to entry {EntryId} '{TrackTitle}' (track index {TrackIndex}); {QueueDepth} remaining",
                    _nowPlaying.EntryId, _nowPlaying.TrackTitle, _nowPlaying.TrackIndex, _queue.Count);
            }
            else
            {
                _logger.LogDebug("Jukebox track advanced by provider with empty queue; going idle");
                GoIdle();
            }

            PruneHydration();
        }

        PublishState();
    }

    private void PlayEntry(JukeboxEntry entry)
    {
        var collection = _hydration.Resolve(entry.CollectionId);

        if (collection is null || entry.TrackIndex >= collection.OrderedTracks.Count)
        {
            // Collection gone, or resolved only to a track-less summary (hydration gap) — skip to the
            // next entry rather than publish an out-of-range track change that would fault the engine.
            _logger.LogDebug(
                "Jukebox skipping entry {EntryId} '{TrackTitle}': collection {CollectionId} {Reason} (track index {TrackIndex})",
                entry.EntryId, entry.TrackTitle, entry.CollectionId,
                collection is null ? "unresolved" : "has too few tracks", entry.TrackIndex);
            Advance();
            return;
        }

        _expectedPlay = (collection.CollectionId, entry.TrackIndex);
        _logger.LogDebug(
            "Jukebox playing entry {EntryId} '{TrackTitle}' (collection {CollectionId}, track index {TrackIndex})",
            entry.EntryId, entry.TrackTitle, collection.CollectionId, entry.TrackIndex);
        _messageBus.PublishTrackChange(collection, entry.TrackIndex);
    }

    private void PublishState()
    {
        _messageBus.Publish(new JukeboxQueueChangedEvent(GetState()));
        _persister.MarkDirty();
    }

    // The now-playing entry is persisted at the head so that, after a crash, the whole set reloads as
    // the queue and the interrupted track replays from the start.
    private IReadOnlyList<JukeboxEntry> BuildPersistSnapshot()
    {
        lock (_lock)
        {
            var snapshot = new List<JukeboxEntry>(_queue.Count + 1);
            if (_nowPlaying is not null)
            {
                snapshot.Add(_nowPlaying);
            }

            snapshot.AddRange(_queue);
            return snapshot;
        }
    }
}