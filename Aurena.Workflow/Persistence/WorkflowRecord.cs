// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.TypedIds;
using Aurena.Workflow.Abstractions;

namespace Aurena.Workflow.Persistence;

/// <summary>
///     The workflow-level row: the persist-then-run source of truth for one job (§3, §11). The ordered node
///     definition lives in the child <see cref="WorkflowNodeRecord" /> rows (logical name + parameters per
///     node) — there is no serialised object graph (§35). Together the two tables are Engine B's
///     def/status split: this row carries workflow-level status (current index, overall state), the child
///     rows carry per-node definition + status.
/// </summary>
internal sealed class WorkflowRecord
{
    /// <summary>Stable identity, assigned at submission.</summary>
    public WorkflowId Id { get; set; }

    /// <summary>A short human-readable label for the UI/logs ("Write tags — Abbey Road"). Display only.</summary>
    public string Kind { get; set; } = string.Empty;

    /// <summary>
    ///     Who submitted this (the submitting tab's <c>PluginName</c>), or null for an unknown origin — which
    ///     every workflow written before this column existed legitimately is. Persisted precisely so it outlives
    ///     the process: a tab's in-memory <see cref="WorkflowId" /> does not survive a restart, but this does,
    ///     so a recovered workflow can still be recognised by whoever started it (§18). Attribution only —
    ///     nothing in the scheduler or the executor may read it.
    /// </summary>
    public string? Origin { get; set; }

    public WorkflowRunState State { get; set; } = WorkflowRunState.Pending;

    /// <summary>Index of the node currently running / to run next. The only per-workflow position persisted.</summary>
    public int CurrentNodeIndex { get; set; }

    /// <summary>Submission timestamp; the scheduler drains in this order (FIFO for a single-user system, §8).</summary>
    public DateTime CreatedAtUtc { get; set; }

    /// <summary>
    ///     When the workflow reached a terminal state; null while it is still pending or running. This is what
    ///     "recently completed" is ordered and trimmed by — submission order is not the same thing, since a
    ///     workflow queued first can finish last.
    /// </summary>
    public DateTime? FinishedAtUtc { get; set; }

    /// <summary>
    ///     Whether this workflow overlaps freely or claims a resource exclusively (§9). Recovery rebuilds the
    ///     exclusive/busy set from these fields — there is no separate claims table (§11).
    /// </summary>
    public WorkflowResourceAccess Access { get; set; } = WorkflowResourceAccess.Shared;

    /// <summary>The opaque resource key held when <see cref="Access" /> is Exclusive; null when Shared.</summary>
    public string? ExclusiveResourceKey { get; set; }

    /// <summary>The ordered node definitions + their per-node status. Ordered by <see cref="WorkflowNodeRecord.NodeIndex" />.</summary>
    public List<WorkflowNodeRecord> Nodes { get; set; } = [];

    /// <summary>
    ///     Move to a terminal state and stamp the finish time in one step, so the two cannot drift apart —
    ///     the engine reaches a terminal state from six places and a missed timestamp would drop the workflow
    ///     out of the tab's ordering silently.
    /// </summary>
    public void MarkTerminal(WorkflowRunState state, DateTime whenUtc)
    {
        State = state;
        FinishedAtUtc = whenUtc;
    }

    /// <summary>Back to the queue (a retry): it has not finished any more, so the stamp goes with it.</summary>
    public void MarkRequeued()
    {
        State = WorkflowRunState.Pending;
        FinishedAtUtc = null;
    }
}