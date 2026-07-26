// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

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
