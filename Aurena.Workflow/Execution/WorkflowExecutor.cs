// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using Aurena.Core.Events;
using Aurena.Core.TypedIds;
using Aurena.Workflow.Abstractions;
using Aurena.Workflow.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Aurena.Workflow.Execution;

/// <summary>
///     Runs a single workflow through its linear nodes to a terminal state, persisting each transition (§3,
///     §7). Idempotent by design: it resumes from the persisted <see cref="WorkflowRecord.CurrentNodeIndex" />
///     and re-runs the in-flight node's <c>Start</c> (which itself skips already-done work), so a retry or a
///     crash-recovery re-run continues rather than restarts. Each call runs in its own DI scope with its own
///     <see cref="WorkflowEngineContext" /> and node instances.
/// </summary>
internal sealed class WorkflowExecutor(
    IServiceScopeFactory scopeFactory,
    WorkflowNodeRegistry registry,
    WorkflowEngineOptions options,
    IWorkflowStatusReporter statusReporter,
    TimeProvider timeProvider,
    ILogger<WorkflowExecutor> logger)
{
    public async Task<WorkflowRunState> ExecuteAsync(
        WorkflowId workflowId, bool isResume, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var context = services.GetRequiredService<WorkflowEngineContext>();

        // Loaded unconditionally: without the record there is nothing to mark terminal and nothing to report,
        // so a cancel arriving this early would strand the workflow as Running.
        var workflow = await context.Workflows
            .Include(w => w.Nodes)
            .SingleOrDefaultAsync(w => w.Id == workflowId, CancellationToken.None);

        if (workflow is null)
        {
            logger.LogWarning("Workflow {WorkflowId} vanished before execution", workflowId);
            return WorkflowRunState.Faulted;
        }

        var nodes = workflow.Nodes.OrderBy(n => n.NodeIndex).ToList();
        var nodeNames = nodes.Select(n => n.LogicalName).ToImmutableArray();

        // Whether this run continues prior work (a retry or a crash recovery) rather than a fresh submission —
        // supplied by the enqueuer, since a retry resets the persisted record to look fresh. Only picks the
        // spin-up phase's word (Resuming vs Initialising), never a lifecycle decision.
        var resuming = isResume;

        try
        {
            workflow.State = WorkflowRunState.Running;
            await context.SaveChangesAsync(cancellationToken);

            for (var index = workflow.CurrentNodeIndex; index < nodes.Count; index++)
            {
                var nodeRecord = nodes[index];
                // A node starting (index 0, a retry re-entry, or an advance) is a stage change — report it. It
                // is spinning up (CurrentNodeStarted: false) until its first progress callback flips it Running.
                statusReporter.Report(Snapshot(workflow, nodeNames, index, WorkflowStatus.Running, resuming: resuming));
                var terminal = await RunNodeAsync(
                    context, workflow, nodeRecord, nodeNames, resuming, services, cancellationToken);
                if (terminal is not null)
                {
                    statusReporter.Report(Snapshot(workflow, nodeNames, index, ToStatus(terminal.Value)));
                    return terminal.Value;
                }

                workflow.CurrentNodeIndex = index + 1;
                await context.SaveChangesAsync(cancellationToken);
            }

            workflow.MarkTerminal(WorkflowRunState.Completed, timeProvider.GetUtcNow().UtcDateTime);
            // Not the run's token: a workflow that reached the end has genuinely completed, and recording it as
            // anything else would have launch recovery run the whole thing again.
            await context.SaveChangesAsync(CancellationToken.None);
            statusReporter.Report(Snapshot(workflow, nodeNames, nodes.Count, WorkflowStatus.Completed));
            logger.LogInformation("Workflow {WorkflowId} ({Kind}) completed", workflowId, workflow.Kind);
            return WorkflowRunState.Completed;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // A cancellation that escaped the cooperative path above. The common cause is a node that cannot
            // observe its token — it finishes its work and answers Succeeded, and then the *next* token-bound
            // save in here throws on an already-cancelled token. That is not a race: it happens every time.
            // Whatever the route, a cancelled run must end Cancelled, or the row stays Running and launch
            // recovery restarts what the user stopped.
            return await RecordEscapedCancellationAsync(context, workflow, nodeNames);
        }
    }

    /// <summary>
    ///     Records the terminal state for a cancellation that threw its way out of the run, so the guarantee
    ///     "a cancelled workflow ends Cancelled" does not rest on every node author remembering to honour the
    ///     token. Persisted with <see cref="CancellationToken.None" /> for the obvious reason.
    /// </summary>
    private async Task<WorkflowRunState> RecordEscapedCancellationAsync(
        WorkflowEngineContext context, WorkflowRecord workflow, ImmutableArray<string> nodeNames)
    {
        workflow.MarkTerminal(WorkflowRunState.Cancelled, timeProvider.GetUtcNow().UtcDateTime);

        // The node that was in flight stopped without finishing, whatever it managed to return.
        var current = workflow.Nodes.FirstOrDefault(n => n.NodeIndex == workflow.CurrentNodeIndex);
        if (current is { State: WorkflowNodeState.Running })
        {
            current.State = WorkflowNodeState.Cancelled;
        }

        await context.SaveChangesAsync(CancellationToken.None);
        statusReporter.Report(
            Snapshot(workflow, nodeNames, workflow.CurrentNodeIndex, WorkflowStatus.Cancelled));
        logger.LogInformation("Workflow {WorkflowId} ({Kind}) cancelled", workflow.Id, workflow.Kind);
        return WorkflowRunState.Cancelled;
    }

    /// <summary>
    ///     Runs one node with the retry ceiling. Returns the workflow's terminal state if the node ended the
    ///     workflow (Faulted/Cancelled), or <c>null</c> if it succeeded and the workflow should advance.
    /// </summary>
    private async Task<WorkflowRunState?> RunNodeAsync(
        WorkflowEngineContext context,
        WorkflowRecord workflow,
        WorkflowNodeRecord nodeRecord,
        ImmutableArray<string> nodeNames,
        bool resuming,
        IServiceProvider services,
        CancellationToken cancellationToken)
    {
        if (!registry.TryResolve(nodeRecord.LogicalName, services, out var node))
        {
            logger.LogError("No workflow node registered for '{LogicalName}' — faulting {WorkflowId}",
                nodeRecord.LogicalName, workflow.Id);
            nodeRecord.State = WorkflowNodeState.Faulted;
            workflow.MarkTerminal(WorkflowRunState.Faulted, timeProvider.GetUtcNow().UtcDateTime);
            await context.SaveChangesAsync(cancellationToken);
            return WorkflowRunState.Faulted;
        }

        if (node is IParameterisedWorkflowNode parameterised)
        {
            parameterised.BindParameters(nodeRecord.ParametersJson);
        }

        var nodeContext = new WorkflowNodeContext(
            workflow.Id,
            // A progress callback means the node has begun producing work — CurrentNodeStarted: true flips it
            // from the spin-up phase to genuinely Running.
            progress => statusReporter.ReportProgress(
                Snapshot(workflow, nodeNames, nodeRecord.NodeIndex, WorkflowStatus.Running, progress,
                    currentNodeStarted: true, resuming: resuming)));

        nodeRecord.State = WorkflowNodeState.Running;
        await context.SaveChangesAsync(cancellationToken);

        while (true)
        {
            var outcome = await StartNodeAsync(node, nodeContext, cancellationToken);

            switch (outcome)
            {
                case WorkflowOutcome.Succeeded:
                    nodeRecord.State = WorkflowNodeState.Succeeded;
                    await context.SaveChangesAsync(cancellationToken);
                    return null;

                case WorkflowOutcome.Cancelled:
                    nodeRecord.State = WorkflowNodeState.Cancelled;
                    workflow.MarkTerminal(WorkflowRunState.Cancelled, timeProvider.GetUtcNow().UtcDateTime);
                    // NOT the run's token: it is already cancelled, so passing it here throws and takes the
                    // caller's terminal status report with it — leaving the row Running forever (the UI waits
                    // on a status that never arrives, and launch recovery restarts what the user cancelled).
                    await context.SaveChangesAsync(CancellationToken.None);
                    return WorkflowRunState.Cancelled;

                case WorkflowOutcome.Failed when nodeRecord.AttemptCount + 1 < options.RetryCeiling:
                    nodeRecord.AttemptCount++;
                    await context.SaveChangesAsync(cancellationToken);
                    logger.LogWarning("Node {LogicalName} of {WorkflowId} failed (attempt {Attempt}); retrying",
                        nodeRecord.LogicalName, workflow.Id, nodeRecord.AttemptCount);

                    // Cancelling mid-backoff throws out to ExecuteAsync's handler, which records the terminal
                    // state — no special case needed here.
                    await Task.Delay(options.RetryBackoff(nodeRecord.AttemptCount), cancellationToken);
                    continue;

                // Failed at the ceiling, or Faulted/Aborted outright: terminal — roll back and fault.
                default:
                    nodeRecord.AttemptCount++;
                    await RollbackAsync(node, nodeContext, workflow.Id, nodeRecord.LogicalName);
                    nodeRecord.State = WorkflowNodeState.Faulted;
                    workflow.MarkTerminal(WorkflowRunState.Faulted, timeProvider.GetUtcNow().UtcDateTime);
                    // Also unconditional: a node that faulted *while* cancellation was in flight still has to
                    // record that it faulted, for the same reason.
                    await context.SaveChangesAsync(CancellationToken.None);
                    logger.LogError("Node {LogicalName} of {WorkflowId} faulted after {Attempt} attempt(s)",
                        nodeRecord.LogicalName, workflow.Id, nodeRecord.AttemptCount);
                    return WorkflowRunState.Faulted;
            }
        }
    }

    private async Task<WorkflowOutcome> StartNodeAsync(
        IWorkflowNode node, IWorkflowNodeContext nodeContext, CancellationToken cancellationToken)
    {
        try
        {
            return await node.StartAsync(nodeContext, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return WorkflowOutcome.Cancelled;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Node {NodeType} threw; treating as a transient failure", node.GetType().Name);
            return WorkflowOutcome.Failed;
        }
    }

    private async Task RollbackAsync(
        IWorkflowNode node, IWorkflowNodeContext nodeContext, WorkflowId workflowId, string logicalName)
    {
        try
        {
            // Rollback runs even as the workflow faults, so it must not be tied to the run's cancellation.
            await node.RollbackAsync(nodeContext, CancellationToken.None);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Rollback of node {LogicalName} in {WorkflowId} threw", logicalName, workflowId);
        }
    }

    private static WorkflowStatusSnapshot Snapshot(
        WorkflowRecord workflow, ImmutableArray<string> nodeNames, int index, WorkflowStatus status,
        WorkflowNodeProgress progress = default, bool currentNodeStarted = false, bool resuming = false) =>
        WorkflowStatusSnapshots.Create(
            workflow.Id, workflow.Kind, workflow.Origin, nodeNames, index, status, progress,
            currentNodeStarted, resuming);

    // The executor only reaches here for a node-level terminal (Completed is handled at the loop's end),
    // so a non-Cancelled terminal is a fault.
    private static WorkflowStatus ToStatus(WorkflowRunState state) =>
        state == WorkflowRunState.Cancelled ? WorkflowStatus.Cancelled : WorkflowStatus.Faulted;
}