// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Events;
using Aurena.Workflow.Persistence;

namespace Aurena.Workflow.Tests;

// Cancelling a *running* workflow is the path the Ripper tab's cancel button takes, and it had no coverage at
// all. The node stops cooperatively, but stopping is only half of it: the terminal state has to be persisted
// and reported, or the UI waits forever for a status that never comes and recovery resurrects the workflow on
// the next launch. The trap is that the run's own token is already cancelled by the time any of that happens,
// so anything still passing it — a SaveChanges, a delay — throws and takes the terminal handling with it.
public sealed class WorkflowCancellationTests
{
    [Fact]
    public async Task CancellingARunningWorkflow_PersistsTheCancelledState()
    {
        await using var harness = new WorkflowEngineHarness(new FakeNodeMonitor
        {
            Gated = true
        });
        var id = await harness.SubmitAsync("gated", null, "a");
        await harness.WaitForStartsAsync(1);

        await harness.Engine.CancelAsync(id);

        Assert.Equal(WorkflowRunState.Cancelled, await harness.WaitForTerminalAsync(id));
    }

    // What the Ripper tab and the Workflows tab are both waiting on. Without it the tab sits on "Cancelling…"
    // and the workflow row stays Running for the rest of the session.
    [Fact]
    public async Task CancellingARunningWorkflow_ReportsATerminalCancelledStatus()
    {
        var reporter = new RecordingStatusReporter();
        await using var harness = new WorkflowEngineHarness(
            new FakeNodeMonitor
            {
                Gated = true
            }, statusReporter: reporter);
        var id = await harness.SubmitAsync("gated", null, "a");
        await harness.WaitForStartsAsync(1);

        await harness.Engine.CancelAsync(id);
        await reporter.WaitForStatusAsync(id, WorkflowStatus.Cancelled);

        Assert.Contains(WorkflowStatus.Cancelled, reporter.StatusesFor(id));
    }

    // The state has to survive on disk, not just in the reported snapshot: a workflow left Running is picked
    // up by launch recovery, so a rip the user deliberately cancelled would start itself again.
    [Fact]
    public async Task ACancelledWorkflow_IsNotResurrectedByRecovery()
    {
        await using var harness = new WorkflowEngineHarness(new FakeNodeMonitor
        {
            Gated = true
        });
        var id = await harness.SubmitAsync("gated", null, "a");
        await harness.WaitForStartsAsync(1);
        await harness.Engine.CancelAsync(id);
        await harness.WaitForTerminalAsync(id);
        var startsBeforeRecovery = harness.Monitor.TotalStarts;

        await harness.RecoverAsync();
        await Task.Delay(200);

        Assert.Equal(startsBeforeRecovery, harness.Monitor.TotalStarts);
        Assert.Equal(WorkflowRunState.Cancelled, await harness.GetStateAsync(id));
    }

    // The gap the cooperative tests all miss. A node that cannot interrupt its work answers a cancel with
    // Succeeded, and the executor's *next* token-bound save then throws on a token that is already cancelled —
    // so this is not a race at all, it fails every time. AlbumDbStoreNode is exactly this shape: it writes a
    // folder full of sidecars with nothing to hand a token to.
    [Fact]
    public async Task CancellingANodeThatIgnoresItsToken_StillEndsAsCancelled()
    {
        await using var harness = new WorkflowEngineHarness(
            new FakeNodeMonitor
            {
                UninterruptibleWork = TimeSpan.FromMilliseconds(300)
            });
        var id = await harness.SubmitAsync("stubborn", null, "a", "b");
        await harness.WaitForStartsAsync(1);

        await harness.Engine.CancelAsync(id);

        Assert.Equal(WorkflowRunState.Cancelled, await harness.WaitForTerminalAsync(id));
    }

    [Fact]
    public async Task CancellingANodeThatIgnoresItsToken_StillReportsATerminalStatus()
    {
        var reporter = new RecordingStatusReporter();
        await using var harness = new WorkflowEngineHarness(
            new FakeNodeMonitor
            {
                UninterruptibleWork = TimeSpan.FromMilliseconds(300)
            },
            statusReporter: reporter);
        var id = await harness.SubmitAsync("stubborn", null, "a", "b");
        await harness.WaitForStartsAsync(1);

        await harness.Engine.CancelAsync(id);
        await reporter.WaitForStatusAsync(id, WorkflowStatus.Cancelled);

        Assert.Contains(WorkflowStatus.Cancelled, reporter.StatusesFor(id));
    }

    [Fact]
    public async Task CancellingANodeThatIgnoresItsToken_IsNotResurrectedByRecovery()
    {
        await using var harness = new WorkflowEngineHarness(
            new FakeNodeMonitor
            {
                UninterruptibleWork = TimeSpan.FromMilliseconds(300)
            });
        var id = await harness.SubmitAsync("stubborn", null, "a", "b");
        await harness.WaitForStartsAsync(1);
        await harness.Engine.CancelAsync(id);
        await harness.WaitForTerminalAsync(id);
        var startsBeforeRecovery = harness.Monitor.TotalStarts;

        await harness.RecoverAsync();
        await Task.Delay(200);

        Assert.Equal(startsBeforeRecovery, harness.Monitor.TotalStarts);
    }

    // Cancelling while a failed node waits out its retry backoff hits the same defect by a different route:
    // the delay is tied to the run's token, so it throws straight past the terminal handling.
    [Fact]
    public async Task CancellingDuringRetryBackoff_StillEndsAsCancelled()
    {
        await using var harness = new WorkflowEngineHarness(
            new FakeNodeMonitor
            {
                FailuresBeforeSuccess = 10
            },
            new WorkflowEngineOptions
            {
                SlotCount = 1,
                RetryCeiling = 50,
                RetryBackoff = _ => TimeSpan.FromMilliseconds(250)
            });
        var id = await harness.SubmitAsync("retrying", null, "a");
        await harness.WaitForStartsAsync(1);

        await harness.Engine.CancelAsync(id);

        Assert.Equal(WorkflowRunState.Cancelled, await harness.WaitForTerminalAsync(id));
    }
}