// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Workflow.Abstractions;

/// <summary>
///     The terminal state a node (and, by extension, the workflow it is running in) reports back to the
///     engine. See docs/workflow-engine-plan.md §2.
/// </summary>
public enum WorkflowOutcome
{
    /// <summary>The work is done and verified; the engine advances to the next node.</summary>
    Succeeded,

    /// <summary>
    ///     A transient failure. The engine retries the whole node (its idempotent <c>Start</c> skips the
    ///     already-done items) up to the retry ceiling.
    /// </summary>
    Failed,

    /// <summary>
    ///     Terminal — needs intervention. Reached when retries hit the ceiling, so a poisoned job stops
    ///     re-running every launch. Surfaced to the user.
    /// </summary>
    Faulted,

    /// <summary>A cooperative stop at a clean boundary (the cancellation token tripped).</summary>
    Cancelled,

    /// <summary>An immediate drop; artefacts are left for the node's own next-run cleanup.</summary>
    Aborted
}