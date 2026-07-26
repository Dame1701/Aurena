// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.Immutable;
using Aurena.Core.Events;
using Aurena.Workflow.Execution;
using Aurena.Workflow.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Aurena.Workflow.Scheduling;

/// <summary>
///     Launch recovery (§11): rehydrate every workflow that was still in flight (Pending or Running) at the last
///     shutdown/crash and re-queue it. A Running workflow resumes from its persisted <c>CurrentNodeIndex</c> —
///     the executor re-runs the in-flight node's idempotent <c>Start</c>, which re-derives its progress. Held
///     exclusive keys are reconstructed by the scheduler as it admits the recovered workflows oldest-first, so a
///     recovered exclusive job reclaims its key before any newly-submitted conflicting one can start.
/// </summary>
internal sealed class WorkflowRecoveryService(
    IServiceScopeFactory scopeFactory,
    WorkflowScheduler scheduler,
    IWorkflowStatusReporter statusReporter,
    ILogger<WorkflowRecoveryService> logger)
{
    public async Task RecoverAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<WorkflowEngineContext>();

        var incomplete = await context.Workflows
            .Where(w => w.State == WorkflowRunState.Pending || w.State == WorkflowRunState.Running)
            .OrderBy(w => w.CreatedAtUtc)
            .Select(w => new
            {
                w.Id,
                w.Kind,
                w.ExclusiveResourceKey,
                w.CurrentNodeIndex,
                w.CreatedAtUtc,
                NodeNames = w.Nodes.OrderBy(n => n.NodeIndex).Select(n => n.LogicalName).ToList(),
            })
            .ToListAsync(cancellationToken);

        foreach (var workflow in incomplete)
        {
            scheduler.Enqueue(new PendingWorkflow(workflow.Id, workflow.ExclusiveResourceKey, workflow.CreatedAtUtc));
            // Re-emit as Queued so the Workflows tab shows recovery happening; the executor re-emits Running
            // when the scheduler admits it (§12.5).
            statusReporter.Report(WorkflowStatusSnapshots.Create(
                workflow.Id, workflow.Kind, [.. workflow.NodeNames], workflow.CurrentNodeIndex, WorkflowStatus.Queued));
        }

        logger.LogInformation("Workflow recovery re-queued {Count} in-flight workflow(s)", incomplete.Count);
    }
}
