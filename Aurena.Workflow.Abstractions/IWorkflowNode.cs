// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Workflow.Abstractions;

/// <summary>
///     One operation in a workflow (copy, encode, album-store). See docs/workflow-engine-plan.md §7.
///     <para>
///         Cancellation and abort are <b>not</b> methods here: cancellation is cooperative through the
///         <see cref="CancellationToken" /> the engine passes to <see cref="StartAsync" /> (trip it → stop at a
///         clean boundary → return <see cref="WorkflowOutcome.Cancelled" />), and an abort is the engine
///         abandoning the running task and marking it <see cref="WorkflowOutcome.Aborted" />. This matches the
///         plan's "cooperative cancellation token through the copy loop" (§15); the §7 <c>Cancel()</c>/<c>Abort()</c>
///         entries were illustrative.
///     </para>
/// </summary>
public interface IWorkflowNode
{
    /// <summary>
    ///     Begin — or re-run, on retry or crash recovery — this node's work. MUST be idempotent and
    ///     self-verifying: inspect the world and skip already-done items, delete/redo partial ones (§7). The
    ///     engine persists no per-item progress, so a node owns its own resume semantics. Report completion by
    ///     returning the terminal <see cref="WorkflowOutcome" />.
    /// </summary>
    Task<WorkflowOutcome> StartAsync(IWorkflowNodeContext context, CancellationToken cancellationToken);

    /// <summary>
    ///     Undo this node's partial artefacts when it cannot resume on recovery (the engine calls this after a
    ///     recovery-path <see cref="StartAsync" /> reports <see cref="WorkflowOutcome.Failed" /> — §11). Most
    ///     nodes are always-resumable and never need meaningful work here.
    /// </summary>
    ValueTask RollbackAsync(IWorkflowNodeContext context, CancellationToken cancellationToken);

    /// <summary>
    ///     The node's current advisory progress, for the UI and for on-demand display at resume. Ephemeral —
    ///     rebuilt, never trusted for correctness (§7).
    /// </summary>
    WorkflowNodeProgress GetProgress();
}