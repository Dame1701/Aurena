// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.TypedIds;
using Aurena.Workflow.Abstractions;

namespace Aurena.Workflow.Execution;

/// <summary>
///     The per-node-execution context (§7). Carries the workflow id and forwards advisory progress to the
///     engine's coalescing sink for the UI (§12.5). One instance per node run.
/// </summary>
internal sealed class WorkflowNodeContext(WorkflowId workflowId, Action<WorkflowNodeProgress> onProgress)
    : IWorkflowNodeContext
{
    public WorkflowId WorkflowId => workflowId;

    public void ReportProgress(WorkflowNodeProgress progress) => onProgress(progress);
}