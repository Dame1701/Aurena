// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using System.Text.Json;
using Aurena.Core.Events;
using Aurena.Core.TypedIds;
using Aurena.Workflow.Abstractions;
using Aurena.Workflow.Persistence;
using Aurena.Workflow.Scheduling;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Aurena.Workflow.Execution;

/// <summary>
///     Persist-then-run submission (§3): builds and durably commits the workflow (serialising each node's typed
///     template to <c>ParametersJson</c>) before handing it to the scheduler. A crash before the commit leaves
///     nothing; after it, launch recovery picks the workflow up.
/// </summary>
internal sealed class WorkflowSubmissionService(
    IServiceScopeFactory scopeFactory,
    WorkflowScheduler scheduler,
    IWorkflowStatusReporter statusReporter,
    TimeProvider timeProvider) : IWorkflowEngine
{
    public async Task<WorkflowId> SubmitAsync(
        WorkflowDefinition definition, CancellationToken cancellationToken = default)
    {
        var id = WorkflowId.Generate();
        var createdAt = timeProvider.GetUtcNow().UtcDateTime;
        var exclusiveKey = definition.ExclusiveKey?.Value;

        var record = new WorkflowRecord
        {
            Id = id,
            Kind = definition.Kind,
            Origin = definition.Origin,
            State = WorkflowRunState.Pending,
            CurrentNodeIndex = 0,
            CreatedAtUtc = createdAt,
            Access = definition.ExclusiveKey is null ? WorkflowResourceAccess.Shared : WorkflowResourceAccess.Exclusive,
            ExclusiveResourceKey = exclusiveKey,
            Nodes =
            [
                .. definition.Nodes.Select((node, index) => new WorkflowNodeRecord
                {
                    WorkflowId = id,
                    NodeIndex = index,
                    LogicalName = node.LogicalName,
                    ParametersJson = JsonSerializer.Serialize(node.Parameters, node.Parameters.GetType()),
                    State = WorkflowNodeState.Pending
                })
            ]
        };

        await using (var scope = scopeFactory.CreateAsyncScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<WorkflowEngineContext>();
            context.Workflows.Add(record);
            await context.SaveChangesAsync(cancellationToken);
        }

        scheduler.Enqueue(new PendingWorkflow(id, exclusiveKey, createdAt));
        statusReporter.Report(WorkflowStatusSnapshots.Create(
            id, definition.Kind, definition.Origin, [.. definition.Nodes.Select(n => n.LogicalName)], 0,
            WorkflowStatus.Queued));
        return id;
    }

    public Task CancelAsync(WorkflowId workflowId, CancellationToken cancellationToken = default)
    {
        scheduler.RequestCancel(workflowId);
        return Task.CompletedTask;
    }

    public async Task<bool> RetryAsync(WorkflowId workflowId, CancellationToken cancellationToken = default)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<WorkflowEngineContext>();
        var record = await context.Workflows
            .Include(w => w.Nodes)
            .SingleOrDefaultAsync(w => w.Id == workflowId, cancellationToken);

        // A faulted or a cancelled workflow is retryable — both stopped part-way with work still to do. Anything
        // else is still going or finished on purpose, and a button the user clicked a moment ago may be
        // describing a state that has since moved on.
        if (record is null || record.State is not (WorkflowRunState.Faulted or WorkflowRunState.Cancelled))
        {
            return false;
        }

        // Resume at the node it stopped on: CurrentNodeIndex still points there (it only advances on success),
        // and everything before it has already done its work. A faulted node was rolled back when it faulted; a
        // cancelled node was not, so it resumes on top of its own partial work — safe because the executor
        // re-runs the node's idempotent Start (which skips what is already done), the same resume crash recovery
        // relies on. Its attempt count resets or it would hit the retry ceiling immediately.
        foreach (var node in record.Nodes.Where(n => n.NodeIndex >= record.CurrentNodeIndex))
        {
            node.State = WorkflowNodeState.Pending;
            node.AttemptCount = 0;
        }

        record.MarkRequeued();
        await context.SaveChangesAsync(cancellationToken);

        // Re-enqueued under its original creation time so a retry keeps its place in the FIFO queue rather
        // than going to the back of it.
        scheduler.Enqueue(new PendingWorkflow(
            record.Id, record.ExclusiveResourceKey, record.CreatedAtUtc, true));
        statusReporter.Report(WorkflowStatusSnapshots.Create(
            record.Id,
            record.Kind,
            record.Origin,
            [.. record.Nodes.OrderBy(n => n.NodeIndex).Select(n => n.LogicalName)],
            record.CurrentNodeIndex,
            WorkflowStatus.Queued));
        return true;
    }

    public async Task<bool> DeleteAsync(WorkflowId workflowId, CancellationToken cancellationToken = default)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<WorkflowEngineContext>();
        var record = await context.Workflows
            .Include(w => w.Nodes)
            .SingleOrDefaultAsync(w => w.Id == workflowId, cancellationToken);

        // Refused while live: the executor is holding this record and will write its outcome to it, so
        // deleting it now would either resurrect the row or throw on a workflow the user can no longer see.
        // Cancel it first, then delete.
        if (record is null || record.State is WorkflowRunState.Pending or WorkflowRunState.Running)
        {
            return false;
        }

        context.Nodes.RemoveRange(record.Nodes);
        context.Workflows.Remove(record);
        await context.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<ImmutableArray<WorkflowStatusSnapshot>> GetActiveAsync(
        CancellationToken cancellationToken = default)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<WorkflowEngineContext>();

        // Oldest first — the order the scheduler drains them in, so a consumer reads them the way they will run.
        var records = await context.Workflows
            .AsNoTracking()
            .Include(w => w.Nodes)
            .Where(w => w.State == WorkflowRunState.Pending || w.State == WorkflowRunState.Running)
            .OrderBy(w => w.CreatedAtUtc)
            .ToListAsync(cancellationToken);

        // A mid-run record reports Running, a not-yet-started one Queued — matching its persisted state. The
        // snapshot deliberately carries no live fraction/items and leaves CurrentNodeStarted false: progress is
        // advisory and never persisted (§7), so the tab genuinely does not know whether the current node has
        // begun producing work — only that its lifecycle is Running. Reporting it as started would be a guess
        // that mislabels a node still spinning up as "Running"; leaving it false shows "Initialising" until the
        // first live progress tick resolves it, which is the truthful reading. The next status tick fills the
        // rest in.
        return
        [
            .. records.Select(record => WorkflowStatusSnapshots.Create(
                record.Id,
                record.Kind,
                record.Origin,
                [.. record.Nodes.OrderBy(n => n.NodeIndex).Select(n => n.LogicalName)],
                record.CurrentNodeIndex,
                record.State == WorkflowRunState.Running ? WorkflowStatus.Running : WorkflowStatus.Queued))
        ];
    }

    public async Task<ImmutableArray<FinishedWorkflow>> GetFinishedAsync(
        int limit, CancellationToken cancellationToken = default)
    {
        if (limit <= 0)
        {
            return [];
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<WorkflowEngineContext>();

        var records = await context.Workflows
            .AsNoTracking()
            .Include(w => w.Nodes)
            .Where(w => w.FinishedAtUtc != null)
            .OrderByDescending(w => w.FinishedAtUtc)
            .Take(limit)
            .ToListAsync(cancellationToken);

        return [.. records.Select(ToFinished)];
    }

    public async Task<int> TrimFinishedAsync(int keep, CancellationToken cancellationToken = default)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<WorkflowEngineContext>();

        // Everything finished, newest first, skipping the ones being kept — so a workflow still queued or
        // running is never a candidate however long the queue gets.
        var doomed = await context.Workflows
            .Include(w => w.Nodes)
            .Where(w => w.FinishedAtUtc != null)
            .OrderByDescending(w => w.FinishedAtUtc)
            .Skip(Math.Max(keep, 0))
            .ToListAsync(cancellationToken);

        if (doomed.Count == 0)
        {
            return 0;
        }

        context.Nodes.RemoveRange(doomed.SelectMany(w => w.Nodes));
        context.Workflows.RemoveRange(doomed);
        await context.SaveChangesAsync(cancellationToken);
        return doomed.Count;
    }

    // A persisted workflow rebuilt into the same shape the live status stream publishes, so a restored row is
    // built by exactly the code path a watched one is. A finished workflow's index sits past its last node when
    // it completed, and on the node that ended it otherwise — which is what the diagram already draws from.
    private static FinishedWorkflow ToFinished(WorkflowRecord record)
    {
        var nodes = record.Nodes.OrderBy(n => n.NodeIndex).ToList();
        return new FinishedWorkflow(
            WorkflowStatusSnapshots.Create(
                record.Id,
                record.Kind,
                record.Origin,
                [.. nodes.Select(n => n.LogicalName)],
                record.State == WorkflowRunState.Completed ? nodes.Count : record.CurrentNodeIndex,
                record.State switch
                {
                    WorkflowRunState.Completed => WorkflowStatus.Completed,
                    WorkflowRunState.Cancelled => WorkflowStatus.Cancelled,
                    _ => WorkflowStatus.Faulted
                }),
            new DateTimeOffset(record.FinishedAtUtc!.Value, TimeSpan.Zero));
    }
}