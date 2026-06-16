// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.Immutable;
using Aurena.Core;
using Aurena.Core.Abstractions;
using Aurena.Core.Enums;
using Aurena.Core.Events;
using Aurena.Core.Jukebox;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.Infrastructure.Data;
using Jukebox.Plugin.Data.Repository;
using Jukebox.Plugin.Events;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jukebox.Plugin.Jukebox;

internal sealed class JukeboxService : IJukeboxService, IHostedService
{
    private const int MaxTracksPerUser = 3;
    private const int UpNextWindow = 5;
    private readonly IAudioPlayService _audioService;
    private readonly Dictionary<string, DateTime> _cooldowns = new();

    // Track-bearing collections for the entries the jukebox holds (now-playing + queue). The resident
    // store only keeps track-less summaries, and the play paths (PeekNextJukeboxTrack/PlayEntry) are
    // synchronous, so each collection is hydrated up front in AddTrackAsync and kept here until it
    // leaves the queue — guaranteed available without depending on the store's bounded cache.
    private readonly Dictionary<Guid, TrackCollection> _hydratedCollections = new();
    private readonly Lock _lock = new();
    private readonly ILogger<JukeboxService> _logger;

    private readonly IMemoryMessageBus _messageBus;
    private readonly CancellationTokenSource _persistShutdown = new();

    // Persistence: mutations signal _persistSignal (non-blocking, coalescing); a single worker started
    // in StartAsync drains it and writes the whole queue, so writes never overlap or reorder.
    private readonly SemaphoreSlim _persistSignal = new(0, 1);

    private readonly List<JukeboxEntry> _queue = new();
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly JukeboxSettings _settings;

    private readonly IEnumerable<ITrackStore> _trackStores;

    // Set before publishing MediaEngineTrackChangedEvent so we can ignore our own events
    private (Guid CollectionId, int TrackIndex)? _expectedPlay;
    private bool _isActive;

    private JukeboxEntry? _nowPlaying;
    private Task? _persistWorker;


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
        _trackStores = trackStores;
        _scopeFactory = scopeFactory;
        _settings = settings;
        _logger = logger;

        messageBus.SubscribeAsync<MediaEngineTrackChangedEvent>(OnTrackChangedAsync).BindToApplicationLifetime();
        messageBus.SubscribeAsync<JukeboxSettingsChangedEvent>(OnSettingsChangedAsync).BindToApplicationLifetime();
        messageBus.SubscribeAsync<AppModeChangedEvent>(OnAppModeChangedAsync).BindToApplicationLifetime();
        messageBus.SubscribeAsync<JukeboxSkipNextRequestedEvent>(OnSkipNextRequestedAsync).BindToApplicationLifetime();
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
        await using var scope = _scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<JukeboxContext>();
        await context.Database.MigrateAsync(cancellationToken);

        // Restore is best-effort: a failure here (DB not ready, a store throwing) must never stop the
        // app launching — worst case the jukebox starts with an empty queue.
        try
        {
            await RestoreQueueAsync(scope.ServiceProvider);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to restore persisted jukebox queue");
        }

        _persistWorker = Task.Run(() => PersistLoopAsync(_persistShutdown.Token), CancellationToken.None);
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        // Stop the worker, then guarantee the very latest state is written on a clean exit — so the
        // only loss window is a hard crash, never an orderly shutdown.
        await _persistShutdown.CancelAsync();
        if (_persistWorker is not null)
        {
            try
            {
                await _persistWorker;
            }
            catch (OperationCanceledException)
            {
            }
        }

        await PersistOnceAsync();
    }

    public async Task<AddTrackResult> AddTrackAsync(
        string userId, string username,
        Guid collectionId, int trackIndex,
        string trackTitle, string? artist, string? collectionName, double? durationSeconds)
    {
        // Hydrate the collection's tracks up front (outside the lock) so the synchronous play paths
        // can resolve the queued track even though the resident store holds only a summary.
        var hydrated = await HydrateAsync(collectionId);

        // Also hydrate any not-yet-hydrated restored entries: adding here can activate the jukebox and
        // play the head of the queue, which may be a restored entry whose tracks aren't loaded yet.
        await EnsureQueueHydratedAsync();

        JukeboxEntry? addedEntry;
        int? cooldownSeconds = null;
        var refreshNextTrack = false;
        lock (_lock)
        {
            var userCount = _queue.Count(e => e.UserId == userId);
            if (userCount >= MaxTracksPerUser)
            {
                return new AddTrackResult(
                    false,
                    $"You've got {MaxTracksPerUser} tracks in the queue — more room opens once one plays",
                    null);
            }

            if (_settings.CooldownEnabled && _cooldowns.TryGetValue(userId, out var lastAdd))
            {
                var cooldown = TimeSpan.FromSeconds(_settings.CooldownDurationSeconds);
                var elapsed = DateTime.UtcNow - lastAdd;
                if (elapsed < cooldown)
                {
                    var remaining = (int)Math.Ceiling((cooldown - elapsed).TotalSeconds);
                    return new AddTrackResult(
                        false,
                        $"Next track unlocks in {remaining}s",
                        null,
                        remaining);
                }
            }

            if (hydrated is not null)
            {
                _hydratedCollections[collectionId] = hydrated;
            }

            var pos = FindInsertionIndex(userId);
            addedEntry = new JukeboxEntry(
                Guid.NewGuid(), userId, username,
                collectionId, trackIndex,
                trackTitle, artist, collectionName, durationSeconds,
                DateTime.UtcNow);

            _queue.Insert(pos, addedEntry);
            _cooldowns[userId] = DateTime.UtcNow;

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
            _cooldowns.Remove(userId);
            PruneHydratedCollections();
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

            var inCooldown = false;
            int? cooldownRemaining = null;
            if (_settings.CooldownEnabled && _cooldowns.TryGetValue(userId, out var lastAdd))
            {
                var cooldown = TimeSpan.FromSeconds(_settings.CooldownDurationSeconds);
                var elapsed = DateTime.UtcNow - lastAdd;
                if (elapsed < cooldown)
                {
                    inCooldown = true;
                    cooldownRemaining = (int)Math.Ceiling((cooldown - elapsed).TotalSeconds);
                }
            }

            int? nextPos = null;
            var idx = _queue.FindIndex(e => e.UserId == userId);
            if (idx >= 0)
            {
                nextPos = idx + 1;
            }

            return new JukeboxUserStatus(count, inCooldown, cooldownRemaining, nextPos);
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
            _audioService.NextTrackProvider = null;
            _audioService.TrackAdvancedByProvider = null;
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

    // Runs on a message-bus thread (off the UI thread), like every other jukebox Stop() — the engine
    // teardown (Stop/Dispose of the GStreamer pipelines) must not run on the UI thread, or it leaves
    // the pipeline half-torn-down (it keeps emitting and the next Stop throws ObjectDisposed). The
    // state mutation is under the lock; Stop + PublishState run outside it. PublishState persists the
    // now-empty queue, so the clear survives a relaunch too.
    // Stops the current track and empties the queue. PublishState persists the now-empty queue, so the
    // clear survives a relaunch too. Mirrors the AdvanceInternal teardown (all under the lock).
    public void ClearQueue()
    {
        lock (_lock)
        {
            _logger.LogDebug("Jukebox queue cleared ({QueueDepth} entries discarded)", _queue.Count);
            _queue.Clear();
            _nowPlaying = null;
            _isActive = false;
            _audioService.NextTrackProvider = null;
            _audioService.TrackAdvancedByProvider = null;
            _hydratedCollections.Clear();
            _audioService.Stop();
            PublishState();
        }
    }

    // Reloads a queue persisted before the last shutdown/crash. The whole ordered set (the
    // ex-now-playing entry sits at the head) reloads as the queue, inactive and not playing; the
    // normal activation/take-over flow then starts playback from the head.
    private async Task RestoreQueueAsync(IServiceProvider serviceProvider)
    {
        var repo = serviceProvider.GetRequiredService<IJukeboxRepository>();
        var restored = await repo.LoadQueueAsync();
        if (restored.Count == 0)
        {
            return;
        }

        // Load track-less for now. At startup the album summaries the track stores need to hydrate
        // aren't loaded yet, so hydration is deferred to EnsureQueueHydratedAsync, which runs at the
        // activation seams (mode change / add) once summaries are available. Track-less is fine until
        // then: a queued entry carries its own title/artist for display; only playback needs tracks.
        lock (_lock)
        {
            _queue.Clear();
            _queue.AddRange(restored);
        }
    }

    // Hydrates every collection referenced by the current now-playing/queue that isn't already
    // hydrated, so the synchronous play paths can resolve their tracks. Idempotent and cheap once the
    // queue is hydrated (a no-op when nothing is missing). Called at the async activation seams
    // because the track stores can only hydrate albums whose summaries have loaded.
    private async Task EnsureQueueHydratedAsync()
    {
        List<Guid> needed;
        lock (_lock)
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

            needed = referenced.Where(id => !_hydratedCollections.ContainsKey(id)).ToList();
        }

        foreach (var collectionId in needed)
        {
            var hydrated = await HydrateAsync(collectionId);
            if (hydrated is not null)
            {
                lock (_lock)
                {
                    _hydratedCollections[collectionId] = hydrated;
                }
            }
        }
    }

    // Resolves a collection with its tracks loaded, via the shared hydration seam.
    private async Task<TrackCollection?> HydrateAsync(Guid collectionId)
    {
        foreach (var store in _trackStores)
        {
            var collection = await store.GetHydratedItemAsync(collectionId);
            if (collection is not null)
            {
                return collection;
            }
        }

        return null;
    }

    // Resolves a queued collection (with tracks) for the synchronous play paths. Caller holds _lock.
    // Prefers the hydrated copy captured at enqueue; falls back to the store summary.
    private TrackCollection? ResolveQueuedCollection(Guid collectionId)
    {
        if (_hydratedCollections.TryGetValue(collectionId, out var hydrated))
        {
            return hydrated;
        }

        foreach (var store in _trackStores)
        {
            var collection = store.GetItem(collectionId);
            if (collection is not null)
            {
                return collection;
            }
        }

        return null;
    }

    // Drops hydrated collections no longer referenced by the now-playing entry or the queue.
    // Caller holds _lock.
    private void PruneHydratedCollections()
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

        var stale = _hydratedCollections.Keys.Where(id => !referenced.Contains(id)).ToList();
        foreach (var id in stale)
        {
            _hydratedCollections.Remove(id);
        }
    }

    private int FindInsertionIndex(string userId)
    {
        var userIsInUpNextWindow = _queue.Take(UpNextWindow).Any(e => e.UserId == userId);
        if (userIsInUpNextWindow)
        {
            // Push past the protected window so they can't keep stacking the top of the queue.
            return FirstNonAdjacentSlotFrom(UpNextWindow, userId);
        }

        // Returning user: insert after their last queued track so they append rather than jump ahead.
        for (var i = _queue.Count - 1; i >= 0; i--)
        {
            if (_queue[i].UserId == userId)
            {
                return FirstNonAdjacentSlotFrom(i + 1, userId);
            }
        }

        return _queue.Count;
    }

    private int FirstNonAdjacentSlotFrom(int start, string userId)
    {
        for (var pos = start; pos <= _queue.Count; pos++)
        {
            var prev = pos > 0 ? _queue[pos - 1].UserId : null;
            var next = pos < _queue.Count ? _queue[pos].UserId : null;
            if (prev != userId && next != userId)
            {
                return pos;
            }
        }

        return _queue.Count;
    }

    private Task OnSettingsChangedAsync(JukeboxSettingsChangedEvent e)
    {
        _settings.CooldownEnabled = e.CooldownEnabled;
        _settings.CooldownDurationSeconds = e.CooldownDurationSeconds;
        return Task.CompletedTask;
    }

    private async Task OnAppModeChangedAsync(AppModeChangedEvent e)
    {
        if (e.Mode == AppMode.Jukebox)
        {
            _audioService.Stop();
            // Hydrate a restored queue here — by now the album summaries the track stores need are
            // loaded, so the tracks resolve when TakeOver starts playback from the head.
            await EnsureQueueHydratedAsync();
            TakeOver();
        }
        else
        {
            Deactivate();
            _audioService.Stop();
        }
    }

    // Manual "skip to next queue item" from the transport. Advances via the normal play path (which
    // sets the right collection context for the next track's album). No-op when inactive or the queue
    // is empty — the transport disables the button in those cases, this just guards against races.
    private Task OnSkipNextRequestedAsync(JukeboxSkipNextRequestedEvent e)
    {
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
                _audioService.NextTrackProvider = null;
                _audioService.TrackAdvancedByProvider = null;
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
            _nowPlaying = null;
            _isActive = false;
            _audioService.NextTrackProvider = null;
            _audioService.TrackAdvancedByProvider = null;
            _audioService.Stop();
            PruneHydratedCollections();
            PublishState();
            return;
        }

        _nowPlaying = _queue[0];
        _queue.RemoveAt(0);
        _logger.LogDebug(
            "Jukebox advance to entry {EntryId} '{TrackTitle}' (collection {CollectionId}, track index {TrackIndex}); {QueueDepth} remaining",
            _nowPlaying.EntryId, _nowPlaying.TrackTitle, _nowPlaying.CollectionId, _nowPlaying.TrackIndex, _queue.Count);
        _audioService.NextTrackProvider = PeekNextJukeboxTrack;
        _audioService.TrackAdvancedByProvider = OnJukeboxTrackAdvanced;
        PlayEntry(_nowPlaying);
        PruneHydratedCollections();
        PublishState();
    }

    private ITrack? PeekNextJukeboxTrack()
    {
        lock (_lock)
        {
            if (_queue.Count == 0)
            {
                return null;
            }

            var entry = _queue[0];
            var collection = ResolveQueuedCollection(entry.CollectionId);
            if (collection is not null && entry.TrackIndex < collection.OrderedTracks.Count)
            {
                return collection.OrderedTracks[entry.TrackIndex];
            }

            return null;
        }
    }

    private void OnJukeboxTrackAdvanced()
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
                _nowPlaying = null;
                _isActive = false;
                _audioService.NextTrackProvider = null;
                _audioService.TrackAdvancedByProvider = null;
            }

            PruneHydratedCollections();
        }

        PublishState();
    }

    private void PlayEntry(JukeboxEntry entry)
    {
        var collection = ResolveQueuedCollection(entry.CollectionId);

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
        _messageBus.Publish(new MediaEngineTrackChangedEvent(collection, entry.TrackIndex));
    }

    private void PublishState()
    {
        _messageBus.Publish(new JukeboxQueueChangedEvent(GetState()));
        MarkDirty();
    }

    // Signals the persist worker that state changed. Non-blocking and safe to call under _lock or from
    // the audio thread — it never touches the database. Coalescing: at most one pending signal, so a
    // burst of changes collapses into one write of the latest snapshot.
    private void MarkDirty()
    {
        if (_persistSignal.CurrentCount != 0)
        {
            return;
        }

        try
        {
            _persistSignal.Release();
        }
        catch (SemaphoreFullException)
        {
            // Already signalled by a concurrent caller — nothing to do.
        }
    }

    // Single serialized writer: one task drains the signal, so persists never overlap or reorder.
    // Started only by StartAsync, so a service constructed without starting (tests) never writes.
    // Failures are logged and retried on the next signal — never swallowed.
    private async Task PersistLoopAsync(CancellationToken shutdown)
    {
        while (!shutdown.IsCancellationRequested)
        {
            try
            {
                await _persistSignal.WaitAsync(shutdown);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            await PersistOnceAsync();
        }
    }

    private async Task PersistOnceAsync()
    {
        List<JukeboxEntry> snapshot;
        lock (_lock)
        {
            snapshot = BuildPersistSnapshot();
        }

        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var repo = scope.ServiceProvider.GetRequiredService<IJukeboxRepository>();
            var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork<JukeboxContext>>();
            await repo.ReplaceQueueAsync(snapshot);
            await unitOfWork.SaveChangesAsync();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to persist jukebox queue");
        }
    }

    // The now-playing entry is persisted at the head so that, after a crash, the whole set reloads as
    // the queue and the interrupted track replays from the start. Caller holds _lock.
    private List<JukeboxEntry> BuildPersistSnapshot()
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