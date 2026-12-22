// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.Reconciliation;
using Microsoft.Extensions.Hosting;

namespace Aurena.Infrastructure.Data.Reconciliation;

// Enqueues the orphaned-metadata sweep whenever tracks are removed — a single album/retro delete, a rescan
// prune, or a whole media-pool delete all publish TracksRemovedEvent. The sweep is a global orphan check
// (not scoped to the removed ids), so the target id is a constant: enqueue is idempotent on (Kind, TargetId),
// which coalesces a burst of removals into one pending entry, and the sweep repairs everything in one pass.
// The durable ReconciliationProcessor owns running it, with retry/parking, so a crash mid-sweep is recovered.
internal sealed class OrphanMetadataSweepTrigger(IMemoryMessageBus messageBus, IReconciliationQueue queue)
    : IHostedService
{
    // The sweep has no per-target parameter (it checks the whole metadata set), so every enqueue shares one
    // target id — the dedupe key that collapses a pool delete's many TracksRemovedEvent batches into a single
    // pending sweep.
    private const string SweepTargetId = "all";

    private IDisposable? _subscription;

    public Task StartAsync(CancellationToken cancellationToken)
    {
        _subscription = messageBus.SubscribeAsync<TracksRemovedEvent>(OnTracksRemovedAsync);
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        _subscription?.Dispose();
        _subscription = null;
        return Task.CompletedTask;
    }

    private Task OnTracksRemovedAsync(TracksRemovedEvent e) =>
        queue.EnqueueAsync(OrphanTrackMetadataReconciliationHandler.ReconciliationKind, SweepTargetId);
}