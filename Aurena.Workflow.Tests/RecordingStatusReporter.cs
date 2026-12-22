// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Concurrent;
using Aurena.Core.Events;
using Aurena.Core.TypedIds;
using Aurena.Workflow.Execution;

namespace Aurena.Workflow.Tests;

/// <summary>
///     Captures every status snapshot the engine emits, so a test can assert the lifecycle a real subscriber
///     (the Workflows tab) would see. Progress ticks arrive here un-throttled — the throttle lives in the
///     bus-backed reporter, not the engine's call sites.
/// </summary>
internal sealed class RecordingStatusReporter : IWorkflowStatusReporter
{
    private readonly ConcurrentQueue<WorkflowStatusSnapshot> _snapshots = new();

    public IReadOnlyList<WorkflowStatusSnapshot> Snapshots => _snapshots.ToArray();

    public void Report(WorkflowStatusSnapshot snapshot) => _snapshots.Enqueue(snapshot);

    public void ReportProgress(WorkflowStatusSnapshot snapshot) => _snapshots.Enqueue(snapshot);

    public IReadOnlyList<WorkflowStatus> StatusesFor(WorkflowId id) =>
        _snapshots.Where(s => s.Id == id).Select(s => s.Status).ToArray();

    /// <summary>
    ///     Wait until <paramref name="status" /> has actually been reported for the run. The engine persists a
    ///     terminal state and reports it as two steps, in that order, so a test synchronised on the persisted
    ///     state (<c>WaitForTerminalAsync</c>, which polls the row) can land in the window between the two and
    ///     assert against a reporter that has not been told yet. Waiting on the reporter's own signal is what
    ///     closes that window. Returns on timeout rather than throwing, so the caller's assertion is what
    ///     reports the failure — this is synchronisation, not a check.
    /// </summary>
    public async Task WaitForStatusAsync(WorkflowId id, WorkflowStatus status, TimeSpan? timeout = null)
    {
        var deadline = DateTime.UtcNow + (timeout ?? TimeSpan.FromSeconds(5));
        while (DateTime.UtcNow < deadline && !StatusesFor(id).Contains(status))
        {
            await Task.Delay(15);
        }
    }
}