// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using Aurena.Core.Events;
using Aurena.Core.TypedIds;
using Aurena.Workflow.Abstractions;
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
///     <para>
///         The exception is a workflow stopped inside a node marked <see cref="INonResumableAfterRestart" />,
///         whose work depends on something the restart destroyed (§19). That one is faulted here instead, before
///         anything is enqueued — so no hardware is touched at launch — and waits for the user's Retry.
///     </para>
/// </summary>
internal sealed class WorkflowRecoveryService(
    IServiceScopeFactory scopeFactory,
    WorkflowScheduler scheduler,
    WorkflowNodeRegistry registry,
    IWorkflowStatusReporter statusReporter,
    TimeProvider timeProvider,
    ILogger<WorkflowRecoveryService> logger)
{
    public async Task RecoverAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<WorkflowEngineContext>();

        var incomplete = await context.Workflows
            .Include(w => w.Nodes)
            .Where(w => w.State == WorkflowRunState.Pending || w.State == WorkflowRunState.Running)
            .OrderBy(w => w.CreatedAtUtc)
            .ToListAsync(cancellationToken);

        var requeued = 0;
        foreach (var workflow in incomplete)
        {
            var nodes = workflow.Nodes.OrderBy(n => n.NodeIndex).ToList();
            var nodeNames = nodes.Select(n => n.LogicalName).ToImmutableArray();

            // The node recovery would resume *into* — the only one whose ability to survive a restart matters,
            // since everything before it has already succeeded (CurrentNodeIndex advances on success alone).
            var current = nodes.ElementAtOrDefault(workflow.CurrentNodeIndex);
            if (current is not null && !registry.ResumesAfterRestart(current.LogicalName))
            {
                await FaultUnresumableAsync(context, workflow, current, nodeNames, cancellationToken);
                continue;
            }

            scheduler.Enqueue(new PendingWorkflow(
                workflow.Id, workflow.ExclusiveResourceKey, workflow.CreatedAtUtc, true));
            // Re-emit as Queued so the Workflows tab shows recovery happening; the executor re-emits Running
            // when the scheduler admits it (§12.5).
            statusReporter.Report(WorkflowStatusSnapshots.Create(
                workflow.Id, workflow.Kind, workflow.Origin, nodeNames, workflow.CurrentNodeIndex,
                WorkflowStatus.Queued));
            requeued++;
        }

        logger.LogInformation(
            "Workflow recovery re-queued {Requeued} of {Total} in-flight workflow(s)", requeued, incomplete.Count);
    }

    /// <summary>
    ///     End a workflow that stopped inside a node which cannot resume after a restart (§19.3). Nothing is
    ///     enqueued and nothing is started — that is the whole point: the drive never spins up unbidden.
    ///     <para>
    ///         The outcome is <see cref="WorkflowRunState.Faulted" />, not Failed: Failed is retryable, so the
    ///         executor would drive straight back into the same wall, whereas a Faulted row offers <b>Retry</b>,
    ///         which resumes at this very node — reinsert the disc, press Retry, it picks up where it stopped.
    ///     </para>
    ///     <para>
    ///         Only the in-flight node is rolled back (§19.4). Retry resumes at it, so it needs everything the
    ///         completed nodes established still in place; cascading the unwind backwards would leave the retry
    ///         writing into a folder that no longer exists. A user who never retries leaves that behind, which
    ///         the library's own orphan pass reclaims (§13).
    ///     </para>
    /// </summary>
    private async Task FaultUnresumableAsync(
        WorkflowEngineContext context,
        WorkflowRecord workflow,
        WorkflowNodeRecord current,
        ImmutableArray<string> nodeNames,
        CancellationToken cancellationToken)
    {
        await RollbackAsync(workflow.Id, current);

        current.State = WorkflowNodeState.Faulted;
        workflow.MarkTerminal(WorkflowRunState.Faulted, timeProvider.GetUtcNow().UtcDateTime);
        await context.SaveChangesAsync(cancellationToken);

        var label = registry.TryGetDisplay(current.LogicalName, out var display) ? display.Label : current.LogicalName;
        statusReporter.Report(WorkflowStatusSnapshots.Create(
            workflow.Id, workflow.Kind, workflow.Origin, nodeNames, workflow.CurrentNodeIndex,
            WorkflowStatus.Faulted,
            new WorkflowNodeProgress(0d, 0, 0, $"'{label}' cannot resume after a restart — retry it when ready.")));

        logger.LogWarning(
            "Workflow {WorkflowId} ({Kind}) stopped in '{LogicalName}', which cannot resume after a restart; "
            + "faulted for the user to retry",
            workflow.Id, workflow.Kind, current.LogicalName);
    }

    // Undo the interrupted node's partial artefacts. Its own scope, as the executor gives every node run, and
    // best-effort: cleanup that fails must not stop the workflow being recorded as faulted, or the next launch
    // would find it in flight all over again.
    private async Task RollbackAsync(WorkflowId workflowId, WorkflowNodeRecord nodeRecord)
    {
        await using var nodeScope = scopeFactory.CreateAsyncScope();
        if (!registry.TryResolve(nodeRecord.LogicalName, nodeScope.ServiceProvider, out var node))
        {
            return;
        }

        try
        {
            if (node is IParameterisedWorkflowNode parameterised)
            {
                parameterised.BindParameters(nodeRecord.ParametersJson);
            }

            // Progress is discarded: nothing is watching a node that will not run.
            await node.RollbackAsync(new WorkflowNodeContext(workflowId, _ => { }), CancellationToken.None);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Recovery rollback of node '{LogicalName}' in {WorkflowId} threw",
                nodeRecord.LogicalName, workflowId);
        }
    }
}