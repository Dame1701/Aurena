// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Events;
using Aurena.Workflow.Persistence;

namespace Aurena.Workflow.Tests;

/// <summary>
///     Crash-resume policy (docs/workflow-engine-plan.md §19): a node marked
///     <see cref="Abstractions.INonResumableAfterRestart" /> depends on something a restart destroys — a disc in
///     the drive — so recovery must fault the workflow rather than re-queue it. The guarantee under test is that
///     <b>nothing runs</b>: the drive never spins up unbidden at launch, and the user reinserts the disc and
///     presses Retry instead.
/// </summary>
public class WorkflowCrashResumePolicyTests
{
    [Fact]
    public async Task Recovery_FaultsAWorkflowStoppedInsideANonResumableNode_WithoutRunningIt()
    {
        var reporter = new RecordingStatusReporter();
        await using var harness = new WorkflowEngineHarness(new FakeNodeMonitor(), statusReporter: reporter);

        // A crash left the rip mid-disc: node 0 done, the volatile node in flight.
        var id = await harness.SeedRunningWorkflowAsync(
            1, (FakeNode.LogicalName, "store"), (VolatileFakeNode.LogicalName, "rip"));

        await harness.RecoverAsync();

        // Terminal-needs-intervention, not Failed: Failed is retryable, so the executor would drive straight
        // back into the same wall. Faulted offers Retry, which resumes at this node once the disc is back.
        Assert.Equal(WorkflowRunState.Faulted, await harness.GetStateAsync(id));

        // Nothing was admitted — the whole point. Give the scheduler a moment to prove it stays that way.
        await Task.Delay(100);
        Assert.Equal(0, harness.Monitor.TotalStarts);

        // The tab is told, and told why.
        var terminal = reporter.Snapshots.Last(s => s.Id == id);
        Assert.Equal(WorkflowStatus.Faulted, terminal.Status);
        Assert.Equal(1, terminal.CurrentNodeIndex);
        Assert.Contains("restart", terminal.Message);
    }

    [Fact]
    public async Task Recovery_RollsBackOnlyTheInFlightNode()
    {
        await using var harness = new WorkflowEngineHarness(new FakeNodeMonitor());

        var id = await harness.SeedRunningWorkflowAsync(
            1, (FakeNode.LogicalName, "store"), (VolatileFakeNode.LogicalName, "rip"));

        await harness.RecoverAsync();

        // §19.4: CurrentNodeIndex advances on success alone, so node 0 genuinely completed — and Retry resumes
        // *at* node 1, which needs what node 0 established still in place. Unwinding it would leave the retry
        // writing into a folder that no longer exists.
        Assert.Equal(new[]
        {
            "rip"
        }, harness.Monitor.RolledBack.ToArray());
        Assert.Equal(
            new[]
            {
                WorkflowNodeState.Succeeded,
                WorkflowNodeState.Faulted
            },
            await harness.GetNodeStatesAsync(id));
    }

    [Fact]
    public async Task Recovery_ResumesAWorkflowThatHasAlreadyPassedItsNonResumableNode()
    {
        await using var harness = new WorkflowEngineHarness(new FakeNodeMonitor());

        // The rip finished; the crash landed in the node after it. Every track is already on disk, so no disc
        // is needed — this is exactly what a workflow-level flag would have thrown away (§19.2).
        var id = await harness.SeedRunningWorkflowAsync(
            1, (VolatileFakeNode.LogicalName, "rip"), (FakeNode.LogicalName, "encode"));

        await harness.RecoverAsync();

        Assert.Equal(WorkflowRunState.Completed, await harness.WaitForTerminalAsync(id));
        Assert.Equal(1, harness.Monitor.TotalStarts);
        Assert.Empty(harness.Monitor.RolledBack);
    }

    [Fact]
    public async Task Recovery_FaultsANonResumableWorkflowThatNeverStarted()
    {
        await using var harness = new WorkflowEngineHarness(new FakeNodeMonitor());

        // Queued but never admitted before the crash. Nothing has been ripped, but starting it at launch is the
        // same unbidden drive spin-up — the user submits a rip, not a rip-whenever-the-app-next-opens.
        var id = await harness.SeedRunningWorkflowAsync(
            0, (VolatileFakeNode.LogicalName, "rip"));

        await harness.RecoverAsync();

        Assert.Equal(WorkflowRunState.Faulted, await harness.GetStateAsync(id));
        Assert.Equal(0, harness.Monitor.TotalStarts);
    }

    [Fact]
    public async Task RetryingAFaultedNonResumableWorkflow_RunsItAgain()
    {
        await using var harness = new WorkflowEngineHarness(new FakeNodeMonitor());

        var id = await harness.SeedRunningWorkflowAsync(
            1, (FakeNode.LogicalName, "store"), (VolatileFakeNode.LogicalName, "rip"));
        await harness.RecoverAsync();

        // The affordance the Faulted outcome exists for: the disc goes back in, the user presses Retry, and the
        // workflow picks up at the node it stopped on rather than from the beginning.
        Assert.True(await harness.Engine.RetryAsync(id));

        Assert.Equal(WorkflowRunState.Completed, await harness.WaitForTerminalAsync(id));
        Assert.Equal(1, harness.Monitor.TotalStarts);
    }
}