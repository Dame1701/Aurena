// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Workflow.Persistence;

/// <summary>
///     The overall state of a persisted workflow. Distinct from <see cref="Abstractions.WorkflowOutcome" />
///     (which is a single node's terminal report): this is the row-level lifecycle the scheduler and recovery
///     read. Stored as text so the DB is legible when debugging (§15).
/// </summary>
internal enum WorkflowRunState
{
    /// <summary>Persisted and queued; no node has started. Recovery treats this as "run from node 0".</summary>
    Pending,

    /// <summary>A node is (or was, before a crash) executing. Recovery resumes or rolls back the current node.</summary>
    Running,

    /// <summary>Every node succeeded. Terminal.</summary>
    Completed,

    /// <summary>Hit the retry ceiling or could not resume on recovery. Terminal; surfaced to the user.</summary>
    Faulted,

    /// <summary>Cooperatively cancelled (or dropped from the queue before starting). Terminal.</summary>
    Cancelled
}