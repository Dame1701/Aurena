// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using Aurena.Core.Events;
using Aurena.Core.TypedIds;
using Aurena.Workflow.Execution;

namespace Aurena.Workflow.Tests;

// The reporter is the single chokepoint where node progress and lifecycle transitions reach the bus, so it is
// where the ordering guarantee has to hold: once a workflow has been reported terminal, a *later* progress tick
// for it must not go out. Such a tick is real — a Progress<T> callback the encode node queued near 100% runs on
// the thread pool after the node returned and the executor already reported Completed — and if it reached the
// bus it would repaint the finished row back to Running@100% (a "stuck at 100%, cancel does nothing" card that
// only clears on restart). See docs/workflow-engine-plan.md §12.5.
public sealed class WorkflowStatusReporterTests
{
    private readonly CapturingBus _bus = new();
    private readonly BusWorkflowStatusReporter _reporter;

    public WorkflowStatusReporterTests()
    {
        _reporter = new BusWorkflowStatusReporter(_bus, new WorkflowEngineOptions(), TimeProvider.System);
    }

    [Fact]
    public void Progress_arriving_after_a_terminal_report_is_dropped()
    {
        var id = WorkflowId.Generate();

        _reporter.Report(Snapshot(id, WorkflowStatus.Completed));
        _reporter.ReportProgress(Snapshot(id, WorkflowStatus.Running, 1.0));

        Assert.Equal(
            [WorkflowStatus.Completed],
            _bus.PublishedOf<WorkflowStatusChangedEvent>().Select(e => e.Status.Status));
    }

    [Fact]
    public void A_fresh_run_after_terminal_reopens_progress()
    {
        var id = WorkflowId.Generate();

        // Faulted, then the user retries: the new run reports a non-terminal transition, which must reopen the
        // workflow so its genuine progress is published again rather than swallowed forever.
        _reporter.Report(Snapshot(id, WorkflowStatus.Faulted));
        _reporter.Report(Snapshot(id, WorkflowStatus.Running));
        _reporter.ReportProgress(Snapshot(id, WorkflowStatus.Running, 0.5));

        Assert.Equal(
            [WorkflowStatus.Faulted, WorkflowStatus.Running, WorkflowStatus.Running],
            _bus.PublishedOf<WorkflowStatusChangedEvent>().Select(e => e.Status.Status));
    }

    private static WorkflowStatusSnapshot Snapshot(WorkflowId id, WorkflowStatus status, double fraction = 0.0) =>
        new(id, "Export", "Albums", ImmutableArray.Create("encode"), 0, fraction, 0, 0, null, status);
}