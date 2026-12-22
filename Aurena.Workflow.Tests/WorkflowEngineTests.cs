// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Events;
using Aurena.Workflow.Abstractions;
using Aurena.Workflow.Persistence;

namespace Aurena.Workflow.Tests;

public class WorkflowEngineTests
{
    [Fact]
    public async Task SubmittedWorkflow_RunsAllNodesAndCompletes()
    {
        await using var harness = new WorkflowEngineHarness(new FakeNodeMonitor());

        var id = await harness.SubmitAsync("two-node", null, "a", "b");

        Assert.Equal(WorkflowRunState.Completed, await harness.WaitForTerminalAsync(id));
        Assert.Equal(2, harness.Monitor.TotalStarts);
    }

    [Fact]
    public async Task FailingNode_RetriesThenSucceeds()
    {
        // Fails twice, succeeds on the third attempt; ceiling is 3.
        await using var harness = new WorkflowEngineHarness(new FakeNodeMonitor
        {
            FailuresBeforeSuccess = 2
        });

        var id = await harness.SubmitAsync("retrying", null, "a");

        Assert.Equal(WorkflowRunState.Completed, await harness.WaitForTerminalAsync(id));
        Assert.Equal(3, harness.Monitor.TotalStarts); // 2 failed + 1 succeeded
    }

    [Fact]
    public async Task NodeThatNeverSucceeds_FaultsAtTheRetryCeiling()
    {
        await using var harness = new WorkflowEngineHarness(new FakeNodeMonitor
        {
            FailuresBeforeSuccess = 999
        });

        var id = await harness.SubmitAsync("poisoned", null, "a");

        Assert.Equal(WorkflowRunState.Faulted, await harness.WaitForTerminalAsync(id));
        Assert.Equal(3, harness.Monitor.TotalStarts); // stops at the ceiling, not forever
    }

    [Fact]
    public async Task SlotCount_BoundsConcurrency()
    {
        var options = new WorkflowEngineOptions
        {
            SlotCount = 1,
            RetryCeiling = 3,
            RetryBackoff = _ => TimeSpan.Zero
        };
        await using var harness = new WorkflowEngineHarness(new FakeNodeMonitor
        {
            Gated = true
        }, options);

        var first = await harness.SubmitAsync("w1", null, "a");
        var second = await harness.SubmitAsync("w2", null, "b");

        await harness.WaitForStartsAsync(1);
        await Task.Delay(100); // give a second node the chance to (wrongly) start

        Assert.Equal(1, harness.Monitor.MaxConcurrency);

        harness.Monitor.ReleaseGate();
        Assert.Equal(WorkflowRunState.Completed, await harness.WaitForTerminalAsync(first));
        Assert.Equal(WorkflowRunState.Completed, await harness.WaitForTerminalAsync(second));
    }

    [Fact]
    public async Task ExclusiveWorkflows_OnTheSameKey_DoNotOverlap()
    {
        var options = new WorkflowEngineOptions
        {
            SlotCount = 3,
            RetryCeiling = 3,
            RetryBackoff = _ => TimeSpan.Zero
        };
        await using var harness = new WorkflowEngineHarness(new FakeNodeMonitor
        {
            Gated = true
        }, options);
        var key = new WorkflowResourceKey("album-1");

        await harness.SubmitAsync("relocate-1", key, "a");
        await harness.SubmitAsync("relocate-2", key, "b");

        await harness.WaitForStartsAsync(1);
        await Task.Delay(100);

        Assert.Equal(1, harness.Monitor.MaxConcurrency); // the second waits on the held key
    }

    [Fact]
    public async Task ExclusiveWorkflows_OnDifferentKeys_Overlap()
    {
        var options = new WorkflowEngineOptions
        {
            SlotCount = 3,
            RetryCeiling = 3,
            RetryBackoff = _ => TimeSpan.Zero
        };
        await using var harness = new WorkflowEngineHarness(new FakeNodeMonitor
        {
            Gated = true
        }, options);

        await harness.SubmitAsync("relocate-1", new WorkflowResourceKey("album-1"), "a");
        await harness.SubmitAsync("relocate-2", new WorkflowResourceKey("album-2"), "b");

        await harness.WaitForStartsAsync(2);

        Assert.Equal(2, harness.Monitor.MaxConcurrency);
    }

    [Fact]
    public async Task StatusReporter_EmitsTheLifecycle_ForTheWorkflowsTab()
    {
        var reporter = new RecordingStatusReporter();
        await using var harness = new WorkflowEngineHarness(new FakeNodeMonitor(), statusReporter: reporter);

        var id = await harness.SubmitAsync("two-node", null, "a", "b");
        Assert.Equal(WorkflowRunState.Completed, await harness.WaitForTerminalAsync(id));

        // The terminal state is persisted before it is reported, so the row can read Completed a moment
        // before the reporter has been told — the assertions below are about the report, not the row.
        await reporter.WaitForStatusAsync(id, WorkflowStatus.Completed);

        var statuses = reporter.StatusesFor(id);
        // Queued on submit, Running as each node starts, Completed at the end (progress ticks may interleave).
        Assert.Equal(WorkflowStatus.Queued, statuses[0]);
        Assert.Contains(WorkflowStatus.Running, statuses);
        Assert.Equal(WorkflowStatus.Completed, statuses[^1]);

        // The terminal snapshot carries the workflow's shape for the tab (kind + ordered node names).
        var terminal = reporter.Snapshots.Last(s => s.Id == id);
        Assert.Equal("two-node", terminal.Kind);
        Assert.Equal(new[]
        {
            "fake",
            "fake"
        }, terminal.NodeNames.ToArray());
    }

    [Fact]
    public async Task Recovery_ResumesAnInFlightWorkflow()
    {
        await using var harness = new WorkflowEngineHarness(new FakeNodeMonitor());

        // A crash left this workflow Running at node 1 (node 0 already Succeeded).
        var id = await harness.SeedRunningWorkflowAsync(
            1, (FakeNode.LogicalName, "a"), (FakeNode.LogicalName, "b"));

        await harness.RecoverAsync();

        Assert.Equal(WorkflowRunState.Completed, await harness.WaitForTerminalAsync(id));
        Assert.Equal(1, harness.Monitor.TotalStarts); // only the remaining node re-ran, not node 0
    }
}