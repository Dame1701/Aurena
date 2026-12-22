// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Events;

/// <summary>
///     The UI-facing lifecycle of a workflow, as carried on a <see cref="WorkflowStatusSnapshot" />. A coarser,
///     stable projection of the engine's internal run-state (which stays private to the engine): the read-only
///     Workflows tab (docs/workflow-engine-plan.md §12.5) shows counts and rows keyed on these values.
/// </summary>
public enum WorkflowStatus
{
    /// <summary>Persisted and waiting for a free slot; no node has started yet.</summary>
    Queued,

    /// <summary>A node is executing (or resuming after recovery).</summary>
    Running,

    /// <summary>Every node succeeded. Terminal — the tab drops the row.</summary>
    Completed,

    /// <summary>Cooperatively cancelled, or dropped from the queue before starting. Terminal — the tab drops the row.</summary>
    Cancelled,

    /// <summary>Hit the retry ceiling or could not resume. Terminal, but kept visible — it needs attention.</summary>
    Faulted
}