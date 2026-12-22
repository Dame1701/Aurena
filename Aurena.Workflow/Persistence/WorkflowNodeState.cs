// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Workflow.Persistence;

/// <summary>
///     The persisted state of one node within a workflow. The engine advances a workflow by moving its
///     current node through these. Stored as text (§15).
/// </summary>
internal enum WorkflowNodeState
{
    /// <summary>Not yet reached.</summary>
    Pending,

    /// <summary>Executing (or was, before a crash — recovery re-runs its idempotent Start).</summary>
    Running,

    /// <summary>Completed and verified; the workflow advanced past it.</summary>
    Succeeded,

    /// <summary>Transient failure; awaiting a retry (attempt count &lt; ceiling).</summary>
    Failed,

    /// <summary>Retry ceiling reached, or unrecoverable; the workflow is Faulted.</summary>
    Faulted,

    /// <summary>Cooperatively cancelled at a clean boundary.</summary>
    Cancelled
}