// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.Concurrent;
using Aurena.Core.Events;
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

    public IReadOnlyList<WorkflowStatus> StatusesFor(Aurena.Core.TypedIds.WorkflowId id) =>
        _snapshots.Where(s => s.Id == id).Select(s => s.Status).ToArray();

    public void Report(WorkflowStatusSnapshot snapshot) => _snapshots.Enqueue(snapshot);

    public void ReportProgress(WorkflowStatusSnapshot snapshot) => _snapshots.Enqueue(snapshot);
}
