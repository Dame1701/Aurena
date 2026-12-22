// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Events;
using Aurena.Core.TypedIds;
using Aurena.Workflow.Persistence;

namespace Aurena.Workflow.Tests;

// Retry and delete back the Workflows tab's per-row buttons. Both refuse states they do not apply to, because
// a button describes the row as it was painted and the workflow may have moved on since — the guard belongs
// in the engine, not only in whether the button was visible.
public sealed class WorkflowRetryAndDeleteTests
{
    // A workflow that exhausted its retries stops on the node that failed. Retrying resumes there rather than
    // from the top: the earlier nodes did their work and running them twice is exactly what the engine's
    // resume design exists to avoid.
    [Fact]
    public async Task Retry_ResumesAtTheFaultedNode_WithoutRerunningTheOnesBeforeIt()
    {
        var monitor = new FakeNodeMonitor
        {
            FailuresBeforeSuccess = 2
        };
        await using var harness = new WorkflowEngineHarness(
            monitor, new WorkflowEngineOptions
            {
                SlotCount = 1,
                RetryCeiling = 1,
                RetryBackoff = _ => TimeSpan.Zero
            });

        var id = await harness.SubmitAsync("two-step", null, "first", "second");
        Assert.Equal(WorkflowRunState.Faulted, await harness.WaitForTerminalAsync(id));

        // "first" succeeded once; "second" burned its single attempt. Retrying must only re-run "second".
        var startsBeforeRetry = monitor.TotalStarts;

        Assert.True(await harness.Engine.RetryAsync(id));
        await harness.WaitForTerminalAsync(id);

        Assert.Equal(startsBeforeRetry + 1, monitor.TotalStarts);
    }

    // The engine flags a run that continues prior work so the tab can say "Resuming" rather than
    // "Initialising" during spin-up. A fresh run is not resuming; its retry, which re-enters a node that has
    // already run, is.
    [Fact]
    public async Task FreshRunIsNotResuming_ButItsRetryIs()
    {
        var reporter = new RecordingStatusReporter();
        var monitor = new FakeNodeMonitor
        {
            FailuresBeforeSuccess = 1
        };
        await using var harness = new WorkflowEngineHarness(
            monitor,
            new WorkflowEngineOptions
            {
                SlotCount = 1,
                RetryCeiling = 1,
                RetryBackoff = _ => TimeSpan.Zero
            },
            reporter);

        var id = await harness.SubmitAsync("flaky", null, "a");
        Assert.Equal(WorkflowRunState.Faulted, await harness.WaitForTerminalAsync(id));

        // Nothing in the fresh run is flagged as resuming.
        Assert.DoesNotContain(reporter.Snapshots, s => s.Id == id && s.IsResuming);

        Assert.True(await harness.Engine.RetryAsync(id));
        Assert.Equal(WorkflowRunState.Completed, await harness.WaitForTerminalAsync(id));

        // The retried run re-enters the faulted node, so its running reports carry the resume flag.
        Assert.Contains(reporter.Snapshots,
            s => s.Id == id && s.Status == WorkflowStatus.Running && s.IsResuming);
    }

    [Fact]
    public async Task Retry_OfAFaultedWorkflow_CanCarryItAllTheWayToCompleted()
    {
        // Fails once, so the first run faults at the ceiling and the retry sails through.
        var monitor = new FakeNodeMonitor
        {
            FailuresBeforeSuccess = 1
        };
        await using var harness = new WorkflowEngineHarness(
            monitor, new WorkflowEngineOptions
            {
                SlotCount = 1,
                RetryCeiling = 1,
                RetryBackoff = _ => TimeSpan.Zero
            });

        var id = await harness.SubmitAsync("flaky", null, "a");
        Assert.Equal(WorkflowRunState.Faulted, await harness.WaitForTerminalAsync(id));

        await harness.Engine.RetryAsync(id);

        Assert.Equal(WorkflowRunState.Completed, await harness.WaitForTerminalAsync(id));
    }

    // A workflow the user cancelled is resumable exactly like a faulted one: cancel a scan or an export, clear
    // whatever prompted the stop, and Retry picks it up at the node it stopped on rather than from the top. The
    // cancelled node was not rolled back, so this leans on the same idempotent resume that crash recovery does.
    [Fact]
    public async Task Retry_OfACancelledWorkflow_ResumesItToCompletion()
    {
        var monitor = new FakeNodeMonitor
        {
            Gated = true
        };
        await using var harness = new WorkflowEngineHarness(monitor);

        var id = await harness.SubmitAsync("gated", null, "a");
        await harness.WaitForStartsAsync(1);
        await harness.Engine.CancelAsync(id);
        Assert.Equal(WorkflowRunState.Cancelled, await harness.WaitForTerminalAsync(id));

        // Whatever prompted the cancel is cleared, so the resumed run is unobstructed.
        monitor.ReleaseGate();

        Assert.True(await harness.Engine.RetryAsync(id));
        Assert.Equal(WorkflowRunState.Completed, await harness.WaitForTerminalAsync(id));
    }

    // The tab needs the row to move back to Active, which it only does off a status snapshot.
    [Fact]
    public async Task Retry_ReportsTheWorkflowAsQueuedAgain()
    {
        var reporter = new RecordingStatusReporter();
        await using var harness = new WorkflowEngineHarness(
            new FakeNodeMonitor
            {
                FailuresBeforeSuccess = 1
            },
            new WorkflowEngineOptions
            {
                SlotCount = 1,
                RetryCeiling = 1,
                RetryBackoff = _ => TimeSpan.Zero
            },
            reporter);

        var id = await harness.SubmitAsync("flaky", null, "a");
        await harness.WaitForTerminalAsync(id);
        var before = reporter.StatusesFor(id).Count;

        await harness.Engine.RetryAsync(id);

        Assert.Contains(WorkflowStatus.Queued, reporter.StatusesFor(id).Skip(before));
    }

    [Fact]
    public async Task Retry_OfACompletedWorkflow_IsRefused()
    {
        await using var harness = new WorkflowEngineHarness(new FakeNodeMonitor());
        var id = await harness.SubmitAsync("fine", null, "a");
        Assert.Equal(WorkflowRunState.Completed, await harness.WaitForTerminalAsync(id));

        Assert.False(await harness.Engine.RetryAsync(id));
    }

    [Fact]
    public async Task Retry_OfAWorkflowThatIsGone_IsRefused()
    {
        await using var harness = new WorkflowEngineHarness(new FakeNodeMonitor());

        Assert.False(await harness.Engine.RetryAsync(WorkflowId.Generate()));
    }

    [Fact]
    public async Task Delete_OfAFinishedWorkflow_ForgetsIt()
    {
        await using var harness = new WorkflowEngineHarness(new FakeNodeMonitor());
        var id = await harness.SubmitAsync("fine", null, "a");
        await harness.WaitForTerminalAsync(id);

        Assert.True(await harness.Engine.DeleteAsync(id));
        Assert.False(await harness.ExistsAsync(id));
    }

    // Deleting mid-run would pull the record out from under the executor, which is still going to write the
    // outcome to it. Cancel first, then delete.
    [Fact]
    public async Task Delete_OfARunningWorkflow_IsRefused()
    {
        await using var harness = new WorkflowEngineHarness(new FakeNodeMonitor
        {
            Gated = true
        });
        var id = await harness.SubmitAsync("gated", null, "a");
        await harness.WaitForStartsAsync(1);

        Assert.False(await harness.Engine.DeleteAsync(id));
        Assert.True(await harness.ExistsAsync(id));
    }

    [Fact]
    public async Task Delete_AfterCancelling_IsAllowed()
    {
        await using var harness = new WorkflowEngineHarness(new FakeNodeMonitor
        {
            Gated = true
        });
        var id = await harness.SubmitAsync("gated", null, "a");
        await harness.WaitForStartsAsync(1);
        await harness.Engine.CancelAsync(id);
        await harness.WaitForTerminalAsync(id);

        Assert.True(await harness.Engine.DeleteAsync(id));
        Assert.False(await harness.ExistsAsync(id));
    }

    // A deleted workflow must not come back at the next launch — the point of deleting it is that it is gone.
    [Fact]
    public async Task Delete_LeavesNothingForRecoveryToResume()
    {
        var monitor = new FakeNodeMonitor();
        await using var harness = new WorkflowEngineHarness(monitor);
        var id = await harness.SubmitAsync("fine", null, "a");
        await harness.WaitForTerminalAsync(id);
        await harness.Engine.DeleteAsync(id);
        var startsBeforeRecovery = monitor.TotalStarts;

        await harness.RecoverAsync();
        await Task.Delay(200);

        Assert.Equal(startsBeforeRecovery, monitor.TotalStarts);
    }
}