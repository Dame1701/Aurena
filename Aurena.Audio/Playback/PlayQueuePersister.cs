// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using Aurena.Audio.Events;
using Aurena.Core.Abstractions;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.Core.Playback;
using Aurena.Core.TypedIds;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Aurena.Audio.Playback;

// Durability for the "Up Next" queue: restore on start, and a single serialized, coalescing writer that keeps
// the store in step with the live queue. Mirrors the Jukebox persister — mutations only signal (non-blocking),
// one worker drains the signal and writes the whole queue, so writes never overlap or reorder, and a burst of
// edits collapses into one write of the latest state. Restore rebuilds each saved row into a self-contained
// one-track collection and hands them to the audio lane (which owns the queue) via a restore event.
internal sealed class PlayQueuePersister : IHostedService
{
    private readonly ILogger<PlayQueuePersister> _logger;
    private readonly IMemoryMessageBus _messageBus;
    private readonly PlayQueueService _queue;
    private readonly CancellationTokenSource _shutdown = new();

    // Coalescing: at most one pending signal, so a burst of changes collapses into one write of the latest state.
    private readonly SemaphoreSlim _signal = new(0, 1);
    private readonly IPlayQueueStore _store;
    private readonly IReadOnlyDictionary<SourceId, ITrackSource> _trackSources;
    private IDisposable? _subscription;
    private Task? _worker;

    public PlayQueuePersister(
        PlayQueueService queue,
        IPlayQueueStore store,
        IEnumerable<ITrackSource> trackSources,
        IMemoryMessageBus messageBus,
        ILogger<PlayQueuePersister> logger)
    {
        _queue = queue;
        _store = store;
        _trackSources = trackSources.ToDictionary(s => s.SourceId);
        _messageBus = messageBus;
        _logger = logger;
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        // Restore is best-effort: a failure here (DB not ready, a bad row) must never stop the app launching —
        // worst case the queue comes up empty.
        try
        {
            await RestoreAsync();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to restore persisted play queue");
        }

        // Only start tracking changes after restore, so the restore's own announcement doesn't self-trigger.
        _subscription = _messageBus.Subscribe<PlayQueueChangedEvent>(_ => MarkDirty());
        _worker = Task.Run(() => RunAsync(_shutdown.Token), CancellationToken.None);
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        _subscription?.Dispose();
        await _shutdown.CancelAsync();
        if (_worker is not null)
        {
            try
            {
                await _worker;
            }
            catch (OperationCanceledException)
            {
            }
        }

        // Guarantee the very latest state is written on a clean exit — the only loss window is a hard crash.
        await PersistOnceAsync();
    }

    private async Task RestoreAsync()
    {
        var rows = await _store.LoadAsync();
        if (rows.Count == 0)
        {
            return;
        }

        // Drop entries whose track no longer exists in its source — a track (or a whole media pool) deleted
        // since the queue was saved. The row carries a denormalised name/path, so without this a phantom entry
        // would restore into "Up Next" and fail only when played. A row whose source isn't loaded this run is
        // kept: we can't prove it's gone (the same caution the orphan-metadata sweep takes). The store isn't
        // rewritten here — the queue rebuilds from the filtered set and the next persist cleans the stale rows.
        var liveRows = await FilterLiveRowsAsync(rows);
        if (liveRows.Count == 0)
        {
            return;
        }

        var restored = liveRows.Select(row =>
        {
            var track = new PersistedTrack(
                row.TrackId, row.SourceId, row.TrackName, TimeSpan.FromTicks(row.DurationTicks),
                row.FilePath, row.SubsongIndex, row.MediaPoolId);
            // A one-track collection carrying just this track, keeping the saved collection identity/name for
            // the panel's "from …" label. The queue only ever plays this one track from it before moving on.
            var collection = TrackCollectionSnapshot.From(new TrackCollection
            {
                CollectionId = row.CollectionId,
                Name = row.CollectionName,
                OrderedTracks = [track]
            });
            return new RestoredPlayQueueEntry(row.EntryId, collection, 0);
        }).ToImmutableArray();

        _messageBus.Publish(new RestorePlayQueueRequestedEvent(restored));
    }

    // Keeps only the rows whose track still exists in its source. Existence is checked once per source over
    // all its ids (FilterExistingAsync is a cheap id-only query), so a large restored queue costs a handful of
    // lookups, not one per entry. A row whose source has no registered provider this run is kept unchanged.
    private async Task<IReadOnlyList<PlayQueueEntry>> FilterLiveRowsAsync(IReadOnlyList<PlayQueueEntry> rows)
    {
        var liveBySource = new Dictionary<SourceId, IReadOnlySet<string>>();
        foreach (var group in rows.GroupBy(r => r.SourceId))
        {
            if (_trackSources.TryGetValue(group.Key, out var source))
            {
                liveBySource[group.Key] = await source.FilterExistingAsync(
                    group.Select(r => r.TrackId.ToString()).Distinct().ToList());
            }
        }

        // A source not in liveBySource has no provider loaded — keep its rows (can't prove they're orphaned).
        var kept = rows
            .Where(r => !liveBySource.TryGetValue(r.SourceId, out var live) || live.Contains(r.TrackId.ToString()))
            .ToList();

        if (kept.Count != rows.Count)
        {
            _logger.LogInformation(
                "Dropped {Count} play-queue entr(y/ies) whose track no longer exists", rows.Count - kept.Count);
        }

        return kept;
    }

    // Signals the worker that state changed. Non-blocking and safe to call from any thread — it never touches
    // the database.
    private void MarkDirty()
    {
        if (_signal.CurrentCount != 0)
        {
            return;
        }

        try
        {
            _signal.Release();
        }
        catch (SemaphoreFullException)
        {
            // Already signalled by a concurrent caller — nothing to do.
        }
    }

    // Single serialized writer: one task drains the signal, so persists never overlap or reorder. Failures are
    // logged and retried on the next signal — never swallowed.
    private async Task RunAsync(CancellationToken shutdown)
    {
        while (!shutdown.IsCancellationRequested)
        {
            try
            {
                await _signal.WaitAsync(shutdown);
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
        try
        {
            await _store.ReplaceAsync(_queue.PersistRows);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to persist play queue");
        }
    }
}