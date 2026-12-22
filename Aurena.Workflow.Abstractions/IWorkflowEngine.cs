// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using Aurena.Core.Events;
using Aurena.Core.TypedIds;

namespace Aurena.Workflow.Abstractions;

/// <summary>
///     The engine's submission surface — how a consumer (the host, or a plugin) hands a built
///     <see cref="WorkflowDefinition" /> to the engine. It lives in the abstractions, not the engine, so a
///     plugin can submit workflows while referencing only this neutral contract (docs/workflow-engine-plan.md
///     §6). Submission is persist-then-run (§3): the workflow is durably persisted before it is scheduled, so a
///     crash before the returned task completes is as if nothing happened, and one after it is picked up by
///     launch recovery.
/// </summary>
public interface IWorkflowEngine
{
    /// <summary>Persist a workflow and queue it for execution. Returns its assigned id.</summary>
    Task<WorkflowId> SubmitAsync(WorkflowDefinition definition, CancellationToken cancellationToken = default);

    /// <summary>Request cooperative cancellation of a workflow (queued → dropped; running → token tripped, §7).</summary>
    Task CancelAsync(WorkflowId workflowId, CancellationToken cancellationToken = default);

    /// <summary>
    ///     Re-queue a faulted or cancelled workflow, resuming at the node it stopped on — the nodes before it
    ///     succeeded and must not run a second time. Returns false if the workflow is missing or is neither
    ///     faulted nor cancelled (i.e. still running, queued, or completed), so a stale button cannot restart
    ///     something that has moved on.
    /// </summary>
    Task<bool> RetryAsync(WorkflowId workflowId, CancellationToken cancellationToken = default);

    /// <summary>
    ///     Forget a finished workflow's record. Returns false if the workflow is missing or is still queued or
    ///     running — deleting a live workflow would strand the run with nothing to record its outcome against.
    /// </summary>
    Task<bool> DeleteAsync(WorkflowId workflowId, CancellationToken cancellationToken = default);

    /// <summary>
    ///     The workflows still in flight (queued or running), oldest first — the same snapshots the live status
    ///     stream carries, for a consumer that was not listening when they were last reported.
    ///     <para>
    ///         This is what makes re-attachment by <see cref="WorkflowDefinition.Origin" /> reliable (§18.4).
    ///         Launch recovery re-emits every recovered workflow's status at boot, but that happens while the
    ///         host is still starting hosted services — before any tab ViewModel exists to hear it. A tab that
    ///         wants its own recovered work asks here when it initialises rather than hoping the re-emission
    ///         arrived after it subscribed.
    ///     </para>
    /// </summary>
    Task<ImmutableArray<WorkflowStatusSnapshot>> GetActiveAsync(CancellationToken cancellationToken = default);

    /// <summary>
    ///     The most recently finished workflows, newest first, so a UI can show history that outlives the
    ///     process rather than only what it happened to watch this session.
    /// </summary>
    Task<ImmutableArray<FinishedWorkflow>> GetFinishedAsync(
        int limit, CancellationToken cancellationToken = default);

    /// <summary>
    ///     Keep only the <paramref name="keep" /> most recently finished workflows and delete the rest,
    ///     returning how many were removed. This is what stops finished records accumulating forever: the
    ///     retention limit and what the UI displays are deliberately the same number, so the list on screen is
    ///     the whole truth rather than a window onto an invisible pile.
    /// </summary>
    Task<int> TrimFinishedAsync(int keep, CancellationToken cancellationToken = default);
}

/// <summary>
///     A finished workflow as history: the same immutable snapshot the live status stream carries, plus when it
///     ended — which the snapshot has no room for, and which "recently completed" is ordered by.
/// </summary>
public sealed record FinishedWorkflow(WorkflowStatusSnapshot Status, DateTimeOffset FinishedAt);