// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Events;
using Aurena.Workflow.Persistence;

namespace Aurena.Workflow.Tests;

// Finished workflows are read back so the Workflows tab shows what is actually on disk rather than only what
// it watched this session, and trimmed so those records cannot pile up unseen. The two are deliberately the
// same number: what falls off the list is deleted, so the list is the whole history.
public sealed class WorkflowHistoryTests
{
    [Fact]
    public async Task GetFinished_ReturnsFinishedWorkflows_NewestFirst()
    {
        await using var harness = new WorkflowEngineHarness(new FakeNodeMonitor());

        var first = await harness.SubmitAsync("first", null, "a");
        await harness.WaitForTerminalAsync(first);
        var second = await harness.SubmitAsync("second", null, "a");
        await harness.WaitForTerminalAsync(second);

        var finished = await harness.Engine.GetFinishedAsync(10);

        Assert.Equal([second, first], finished.Select(f => f.Status.Id));
    }

    // A workflow still running has no finish time, so it must not appear in history — it belongs in the
    // active list, and trimming must never consider it a candidate for deletion.
    [Fact]
    public async Task GetFinished_ExcludesAWorkflowStillRunning()
    {
        await using var harness = new WorkflowEngineHarness(new FakeNodeMonitor
        {
            Gated = true
        });
        var id = await harness.SubmitAsync("gated", null, "a");
        await harness.WaitForStartsAsync(1);

        var finished = await harness.Engine.GetFinishedAsync(10);

        Assert.DoesNotContain(id, finished.Select(f => f.Status.Id));
    }

    [Fact]
    public async Task GetFinished_CarriesTheStatusAndNodeNamesTheDiagramDrawsFrom()
    {
        await using var harness = new WorkflowEngineHarness(new FakeNodeMonitor());
        var id = await harness.SubmitAsync("two-node", null, "a", "b");
        await harness.WaitForTerminalAsync(id);

        var entry = Assert.Single(await harness.Engine.GetFinishedAsync(10));

        Assert.Equal(WorkflowStatus.Completed, entry.Status.Status);
        Assert.Equal("two-node", entry.Status.Kind);
        Assert.Equal(2, entry.Status.NodeNames.Length);
        Assert.NotEqual(default, entry.FinishedAt);
    }

    // A completed workflow's index sits past its last node, which is what makes every card read as done.
    [Fact]
    public async Task GetFinished_PutsACompletedWorkflowsIndexPastItsLastNode()
    {
        await using var harness = new WorkflowEngineHarness(new FakeNodeMonitor());
        var id = await harness.SubmitAsync("two-node", null, "a", "b");
        await harness.WaitForTerminalAsync(id);

        var entry = Assert.Single(await harness.Engine.GetFinishedAsync(10));

        Assert.Equal(2, entry.Status.CurrentNodeIndex);
    }

    [Fact]
    public async Task TrimFinished_KeepsTheNewestAndDeletesTheRest()
    {
        await using var harness = new WorkflowEngineHarness(new FakeNodeMonitor());
        var oldest = await harness.SubmitAsync("one", null, "a");
        await harness.WaitForTerminalAsync(oldest);
        var middle = await harness.SubmitAsync("two", null, "a");
        await harness.WaitForTerminalAsync(middle);
        var newest = await harness.SubmitAsync("three", null, "a");
        await harness.WaitForTerminalAsync(newest);

        Assert.Equal(2, await harness.Engine.TrimFinishedAsync(1));

        Assert.True(await harness.ExistsAsync(newest));
        Assert.False(await harness.ExistsAsync(middle));
        Assert.False(await harness.ExistsAsync(oldest));
    }

    // The one thing trimming must never do: reach a workflow that has not finished. However low the limit
    // goes, a queued or running workflow is not history.
    [Fact]
    public async Task TrimFinished_NeverDeletesAWorkflowStillRunning()
    {
        await using var harness = new WorkflowEngineHarness(new FakeNodeMonitor
        {
            Gated = true
        });
        var id = await harness.SubmitAsync("gated", null, "a");
        await harness.WaitForStartsAsync(1);

        await harness.Engine.TrimFinishedAsync(0);

        Assert.True(await harness.ExistsAsync(id));
        Assert.Equal(WorkflowRunState.Running, await harness.GetStateAsync(id));
    }

    [Fact]
    public async Task TrimFinished_WithNothingToRemove_DeletesNothing()
    {
        await using var harness = new WorkflowEngineHarness(new FakeNodeMonitor());
        var id = await harness.SubmitAsync("one", null, "a");
        await harness.WaitForTerminalAsync(id);

        Assert.Equal(0, await harness.Engine.TrimFinishedAsync(10));
        Assert.True(await harness.ExistsAsync(id));
    }

    // Retrying pulls a workflow back out of history, so its finish stamp has to go — otherwise a running
    // workflow still counts against retention and could be trimmed away underneath the executor.
    [Fact]
    public async Task Retry_ClearsTheFinishStamp_SoItLeavesHistory()
    {
        await using var harness = new WorkflowEngineHarness(
            new FakeNodeMonitor
            {
                FailuresBeforeSuccess = 1,
                Gated = true
            },
            new WorkflowEngineOptions
            {
                SlotCount = 1,
                RetryCeiling = 1,
                RetryBackoff = _ => TimeSpan.Zero
            });

        var id = await harness.SubmitAsync("flaky", null, "a");
        harness.Monitor.ReleaseGate();
        Assert.Equal(WorkflowRunState.Faulted, await harness.WaitForTerminalAsync(id));
        Assert.Single(await harness.Engine.GetFinishedAsync(10));

        await harness.Engine.RetryAsync(id);
        await harness.WaitForTerminalAsync(id);

        // Back in history once it finished again — but as the completed run, not the faulted one.
        var entry = Assert.Single(await harness.Engine.GetFinishedAsync(10));
        Assert.Equal(WorkflowStatus.Completed, entry.Status.Status);
    }
}