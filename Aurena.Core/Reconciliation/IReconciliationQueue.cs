// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Reconciliation;

// A durable, cross-cutting queue of derived state that has drifted out of sync with its source of truth
// and needs re-deriving. When a write to a denormalised/derived store fails in a way a later attempt
// could fix (e.g. a bulk index push that lost one batch), it records the affected target here by a
// string Kind and a TargetId; the ReconciliationProcessor drains the queue, dispatching each entry to
// the IReconciliationHandler registered for its Kind, and removes it once the derived state is back in
// sync. Persisted so pending reconciliations survive a restart. This is consistency repair, distinct
// from job execution — a future export/job engine owns run-once units of work and its own retry policy.
// Generic by design — a new reconcilable concern adds a Kind and a handler, not a new table.
public interface IReconciliationQueue
{
    Task EnqueueAsync(string kind, string targetId, string? error = null,
        CancellationToken cancellationToken = default);
}