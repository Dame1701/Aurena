// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Concurrent;
using System.Collections.Immutable;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.TypedIds;
using Aurena.Workflow.Abstractions;

namespace Aurena.Workflow.Execution;

/// <summary>
///     The engine's status-emission seam (§12.5). Every meaningful transition — queued, running, node-advanced,
///     terminal — is a <see cref="Report" />; a node's frequent advisory ticks are a coalesced
///     <see cref="ReportProgress" />. The production implementation publishes <see cref="WorkflowStatusChangedEvent" />
///     on the bus for the read-only Workflows tab; a no-op is registered when nothing consumes it (the tests).
/// </summary>
internal interface IWorkflowStatusReporter
{
    /// <summary>Emit a state transition immediately (never dropped).</summary>
    void Report(WorkflowStatusSnapshot snapshot);

    /// <summary>Emit an advisory progress update; may be coalesced so a fast per-item loop cannot flood the bus.</summary>
    void ReportProgress(WorkflowStatusSnapshot snapshot);
}

/// <summary>Default sink while nothing consumes status (the test harness). Discards everything.</summary>
internal sealed class NullWorkflowStatusReporter : IWorkflowStatusReporter
{
    public void Report(WorkflowStatusSnapshot snapshot)
    {
    }

    public void ReportProgress(WorkflowStatusSnapshot snapshot)
    {
    }
}

/// <summary>
///     Publishes status onto the bus. Transitions go out immediately; progress ticks are throttled per workflow
///     to <see cref="WorkflowEngineOptions.ProgressThrottle" /> so a tight per-file loop cannot swamp the bus
///     (§12.5). The throttle state is trimmed as each workflow reaches a terminal state.
/// </summary>
internal sealed class BusWorkflowStatusReporter(
    IMemoryMessageBus bus,
    WorkflowEngineOptions options,
    TimeProvider clock) : IWorkflowStatusReporter
{
    // A workflow's last progress timestamp, or Terminal once it has been reported terminal. The sentinel is
    // what makes progress-after-terminal droppable: a node's Progress<T> callback near 100% runs on the thread
    // pool *after* the node returned and the executor already reported Completed, so a late progress tick can
    // reach here behind the terminal one. Published, it would repaint the finished row back to Running@100% —
    // a "stuck at 100%, cancel does nothing" card that only clears on restart (§12.5).
    private const long Terminal = long.MaxValue;

    private readonly ConcurrentDictionary<WorkflowId, long> _lastProgressTicks = new();

    public void Report(WorkflowStatusSnapshot snapshot)
    {
        // Marking terminal closes the workflow to further progress; any non-terminal transition (a retry's
        // Queued/Running) reopens it, so genuine progress from the fresh run flows again.
        if (snapshot.Status is WorkflowStatus.Completed or WorkflowStatus.Cancelled or WorkflowStatus.Faulted)
        {
            _lastProgressTicks[snapshot.Id] = Terminal;
        }
        else
        {
            _lastProgressTicks.TryRemove(snapshot.Id, out _);
        }

        bus.Publish(new WorkflowStatusChangedEvent(snapshot));
    }

    public void ReportProgress(WorkflowStatusSnapshot snapshot)
    {
        var last = _lastProgressTicks.GetOrAdd(snapshot.Id, 0L);
        if (last == Terminal)
        {
            return;
        }

        var now = clock.GetTimestamp();
        var minTicks = (long)(options.ProgressThrottle.TotalSeconds * clock.TimestampFrequency);
        if (now - last < minTicks)
        {
            return;
        }

        _lastProgressTicks[snapshot.Id] = now;
        bus.Publish(new WorkflowStatusChangedEvent(snapshot));
    }
}

/// <summary>Builds the immutable status snapshots the reporter publishes, keeping the mapping in one place.</summary>
internal static class WorkflowStatusSnapshots
{
    public static WorkflowStatusSnapshot Create(
        WorkflowId id,
        string kind,
        string? origin,
        ImmutableArray<string> nodeNames,
        int currentNodeIndex,
        WorkflowStatus status,
        WorkflowNodeProgress progress = default,
        bool currentNodeStarted = false,
        bool isResuming = false) =>
        new(id, kind, origin, nodeNames, currentNodeIndex,
            progress.Fraction, progress.CompletedItems, progress.TotalItems, progress.Message, status,
            currentNodeStarted, isResuming);
}