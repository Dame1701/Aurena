// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Reconciliation;

// Re-derives the state for one Kind of pending reconciliation. Implementations register in DI; the
// ReconciliationProcessor matches a pending entry's Kind to its handler. Reconciliation must be
// idempotent — it can run more than once (the same entry may be re-attempted after a crash, or queued
// more than once) and must converge to the correct state. Throwing signals the attempt failed and should
// be retried later; returning normally signals the derived state is in sync and the entry is removed.
public interface IReconciliationHandler
{
    string Kind { get; }

    Task ReconcileAsync(string targetId, CancellationToken cancellationToken = default);
}