// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Events;

namespace Aurena.Workflow.Tests;

/// <summary>
///     Workflow origin (docs/workflow-engine-plan.md §18): an opaque, persisted attribution string that rides
///     the status stream, so a submitter can recognise its own work — including after a restart, where the
///     <see cref="Core.TypedIds.WorkflowId" /> it held in memory is gone and only the persisted origin remains.
/// </summary>
public class WorkflowOriginTests
{
    [Fact]
    public async Task SubmittedOrigin_RidesEveryStatusSnapshotForThatWorkflow()
    {
        var reporter = new RecordingStatusReporter();
        await using var harness = new WorkflowEngineHarness(new FakeNodeMonitor(), statusReporter: reporter);

        var id = await harness.SubmitWithOriginAsync("Albums", "attributed", null, "a");
        await harness.WaitForTerminalAsync(id);

        // Queued at submission, Running from the executor, Completed at the end — the whole lifecycle carries
        // it, not just the snapshot the submitter happened to be handed.
        var mine = reporter.Snapshots.Where(s => s.Id == id).ToList();
        Assert.NotEmpty(mine);
        Assert.All(mine, s => Assert.Equal("Albums", s.Origin));
    }

    [Fact]
    public async Task UnattributedWorkflow_ReportsANullOrigin()
    {
        var reporter = new RecordingStatusReporter();
        await using var harness = new WorkflowEngineHarness(new FakeNodeMonitor(), statusReporter: reporter);

        // Most workflows are watched only on the Workflows tab and name no submitter. Null is a legitimate
        // value ("unknown origin"), which is also what every row written before the column existed reads as.
        var id = await harness.SubmitAsync("anonymous", null, "a");
        await harness.WaitForTerminalAsync(id);

        Assert.All(reporter.Snapshots.Where(s => s.Id == id), s => Assert.Null(s.Origin));
    }

    [Fact]
    public async Task RecoveredWorkflow_ReEmitsItsOrigin()
    {
        var reporter = new RecordingStatusReporter();
        await using var harness = new WorkflowEngineHarness(
            new FakeNodeMonitor
            {
                Gated = true
            }, statusReporter: reporter);

        // The restart case §18 exists for: the submitting tab's id is gone, so origin is all that identifies it.
        var id = await harness.SeedRunningWorkflowAsync("Albums", 0, (FakeNode.LogicalName, "a"));

        await harness.RecoverAsync();

        // The requeued run is picked up straight away, so its Running report can arrive before its Queued one:
        // wait for the Queued report itself rather than taking whichever comes first.
        await reporter.WaitForStatusAsync(id, WorkflowStatus.Queued);
        var requeued = reporter.Snapshots.FirstOrDefault(s => s.Id == id && s.Status == WorkflowStatus.Queued);
        Assert.NotNull(requeued);
        Assert.Equal("Albums", requeued.Origin);
    }

    [Fact]
    public async Task FinishedWorkflow_KeepsItsOriginInHistory()
    {
        await using var harness = new WorkflowEngineHarness(new FakeNodeMonitor());

        var id = await harness.SubmitWithOriginAsync("Albums", "attributed", null, "a");
        await harness.WaitForTerminalAsync(id);

        var finished = await harness.Engine.GetFinishedAsync(10);
        Assert.Equal("Albums", finished.Single(f => f.Status.Id == id).Status.Origin);
    }

    [Fact]
    public async Task GetActive_ReturnsInFlightWorkflowsWithTheirOrigin()
    {
        // Gated: the node blocks, so the workflow is genuinely still in flight while the query runs.
        await using var harness = new WorkflowEngineHarness(new FakeNodeMonitor
        {
            Gated = true
        });

        var id = await harness.SubmitWithOriginAsync("Albums", "attributed", null, "a");
        await harness.WaitForStartsAsync(1);

        var active = await harness.Engine.GetActiveAsync();

        var mine = Assert.Single(active, s => s.Id == id);
        Assert.Equal("Albums", mine.Origin);
        Assert.Equal([FakeNode.LogicalName], mine.NodeNames.ToArray());
        // A record that is genuinely mid-run reports Running, not Queued — otherwise a tab adopting it shows the
        // running node as "Initialising" (not started) while its own footer already reads as analysing.
        Assert.Equal(WorkflowStatus.Running, mine.Status);
    }

    [Fact]
    public async Task GetActive_ExcludesFinishedWorkflows()
    {
        // The catch-up query is for adopting live work; a finished workflow belongs to history, and returning
        // it here would have a re-attaching tab light up for something that ended before it was even built.
        await using var harness = new WorkflowEngineHarness(new FakeNodeMonitor());

        var id = await harness.SubmitWithOriginAsync("Albums", "attributed", null, "a");
        await harness.WaitForTerminalAsync(id);

        Assert.DoesNotContain(await harness.Engine.GetActiveAsync(), s => s.Id == id);
    }
}