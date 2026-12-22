// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Threading.Channels;
using Aurena.Core.Events;
using Aurena.Core.TypedIds;
using Aurena.Workflow.Execution;
using Aurena.Workflow.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Aurena.Workflow.Scheduling;

/// <summary>
///     A persisted queue drained by a bounded pool of <c>N</c> slots (§8), with event-driven allocation and no
///     polling (§3). All scheduling state — the pending queue, the running set, the held exclusive keys — is
///     owned by a single serial loop; every mutation arrives as a message and is applied on the loop thread, so
///     admission decisions never race (the same lane-ownership discipline the bus enforces elsewhere). Worker
///     tasks run workflows off the loop and report completion back as a message.
/// </summary>
internal sealed class WorkflowScheduler(
    WorkflowExecutor executor,
    WorkflowEngineOptions options,
    IServiceScopeFactory scopeFactory,
    IWorkflowStatusReporter statusReporter,
    TimeProvider timeProvider,
    ILogger<WorkflowScheduler> logger)
{
    private readonly HashSet<string> _heldExclusiveKeys = new(StringComparer.Ordinal);
    private readonly Channel<ISchedulerMessage> _messages = Channel.CreateUnbounded<ISchedulerMessage>(
        new UnboundedChannelOptions
        {
            SingleReader = true
        });

    private readonly List<PendingWorkflow> _pending = [];
    private readonly HashSet<WorkflowId> _running = [];
    private readonly Dictionary<WorkflowId, RunningWorkflow> _runningState = [];

    /// <summary>Queue a persisted workflow for execution (from submission or recovery).</summary>
    public void Enqueue(PendingWorkflow workflow) => _messages.Writer.TryWrite(new Submitted(workflow));

    /// <summary>Request cooperative cancellation (queued → dropped; running → its token is tripped).</summary>
    public void RequestCancel(WorkflowId workflowId) => _messages.Writer.TryWrite(new CancelRequested(workflowId));

    /// <summary>The scheduler loop. Runs until <paramref name="stoppingToken" /> is cancelled (app shutdown).</summary>
    public async Task RunAsync(CancellationToken stoppingToken)
    {
        try
        {
            await foreach (var message in _messages.Reader.ReadAllAsync(stoppingToken))
            {
                switch (message)
                {
                    case Submitted submitted:
                        _pending.Add(submitted.Workflow);
                        break;
                    case Completed completed:
                        OnCompleted(completed.WorkflowId);
                        break;
                    case CancelRequested cancel:
                        OnCancel(cancel.WorkflowId, stoppingToken);
                        break;
                }

                AdmitReadyWorkflows(stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Normal shutdown; in-flight workflows resume from their persisted node index on next launch.
        }
    }

    private void AdmitReadyWorkflows(CancellationToken stoppingToken)
    {
        // Oldest first (recovered workflows carry their original submission time, so they lead).
        _pending.Sort(static (a, b) => a.CreatedAtUtc.CompareTo(b.CreatedAtUtc));

        while (_running.Count < options.SlotCount)
        {
            var next = _pending.FirstOrDefault(IsAdmissible);
            if (next is null)
            {
                break;
            }

            _pending.Remove(next);
            Start(next, stoppingToken);
        }
    }

    // Exclusive workflows (scan, relocation) claim a key and cannot overlap another holder of the same key;
    // everything else (no key) runs freely under the slot limit (§9). Shared-reader keys are a later refinement.
    private bool IsAdmissible(PendingWorkflow workflow) =>
        workflow.ExclusiveKey is null || !_heldExclusiveKeys.Contains(workflow.ExclusiveKey);

    private void Start(PendingWorkflow workflow, CancellationToken stoppingToken)
    {
        var cts = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        _running.Add(workflow.Id);
        _runningState[workflow.Id] = new RunningWorkflow(workflow.ExclusiveKey, cts);
        if (workflow.ExclusiveKey is not null)
        {
            _heldExclusiveKeys.Add(workflow.ExclusiveKey);
        }

        _ = RunWorkflowAsync(workflow.Id, workflow.IsResume, cts.Token);
    }

    private async Task RunWorkflowAsync(WorkflowId workflowId, bool isResume, CancellationToken cancellationToken)
    {
        try
        {
            await executor.ExecuteAsync(workflowId, isResume, cancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Unhandled failure executing workflow {WorkflowId}", workflowId);
        }
        finally
        {
            _messages.Writer.TryWrite(new Completed(workflowId));
        }
    }

    private void OnCompleted(WorkflowId workflowId)
    {
        _running.Remove(workflowId);
        if (_runningState.Remove(workflowId, out var state))
        {
            if (state.ExclusiveKey is not null)
            {
                _heldExclusiveKeys.Remove(state.ExclusiveKey);
            }

            state.Cancellation.Dispose();
        }
    }

    private void OnCancel(WorkflowId workflowId, CancellationToken stoppingToken)
    {
        if (_runningState.TryGetValue(workflowId, out var state))
        {
            state.Cancellation.Cancel(); // running: cooperative stop; executor reports Cancelled then Completed
            return;
        }

        // Queued but not started: drop it on the loop (in-memory), then persist the terminal state off the loop.
        // Doing the DB round-trip inline would stall admission of every other workflow behind it (§3).
        var pending = _pending.FirstOrDefault(w => w.Id == workflowId);
        if (pending is null)
        {
            return;
        }

        _pending.Remove(pending);

        // Onto a worker, not a bare fire-and-forget: SQLite's async methods complete synchronously, so an
        // un-offloaded call would run the whole DB round-trip on this loop thread before ever suspending —
        // exactly the admission stall we are removing. Task.Run guarantees it leaves the loop immediately.
        _ = Task.Run(() => PersistQueuedCancellationAsync(workflowId, stoppingToken));
    }

    private async Task PersistQueuedCancellationAsync(WorkflowId workflowId, CancellationToken stoppingToken)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var context = scope.ServiceProvider.GetRequiredService<WorkflowEngineContext>();
            var record = await context.Workflows
                .Include(w => w.Nodes)
                .SingleOrDefaultAsync(w => w.Id == workflowId, stoppingToken);
            if (record is null)
            {
                return;
            }

            record.MarkTerminal(WorkflowRunState.Cancelled, timeProvider.GetUtcNow().UtcDateTime);
            await context.SaveChangesAsync(stoppingToken);
            statusReporter.Report(WorkflowStatusSnapshots.Create(
                record.Id,
                record.Kind,
                record.Origin,
                [.. record.Nodes.OrderBy(n => n.NodeIndex).Select(n => n.LogicalName)],
                record.CurrentNodeIndex,
                WorkflowStatus.Cancelled));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Normal shutdown; the workflow stays queued on disk and is re-evaluated on next launch.
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to persist cancellation of queued workflow {WorkflowId}", workflowId);
        }
    }

    private sealed record RunningWorkflow(string? ExclusiveKey, CancellationTokenSource Cancellation);

    private interface ISchedulerMessage;

    private sealed record Submitted(PendingWorkflow Workflow) : ISchedulerMessage;

    private sealed record Completed(WorkflowId WorkflowId) : ISchedulerMessage;

    private sealed record CancelRequested(WorkflowId WorkflowId) : ISchedulerMessage;
}

/// <summary>A queued workflow's admission facts — the minimum the scheduler holds in memory per workflow.</summary>
// IsResume marks this execution as continuing prior work — a retry or a crash recovery — rather than a fresh
// submission. Transient run metadata (never persisted): it only chooses the spin-up phase's word in the tab
// ("Resuming" vs "Initialising"). Carried here because by the time the executor runs, the persisted record has
// been reset to look fresh (retry clears node state), so only the enqueuer still knows.
internal sealed record PendingWorkflow(
    WorkflowId Id,
    string? ExclusiveKey,
    DateTime CreatedAtUtc,
    bool IsResume = false);