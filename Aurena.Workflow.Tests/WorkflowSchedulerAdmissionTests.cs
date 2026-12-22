// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Events;
using Aurena.Workflow.Abstractions;
using Aurena.Workflow.Execution;

namespace Aurena.Workflow.Tests;

// The scheduler loop owns all admission state and must apply each message fast: worker DB I/O runs off the
// loop. Cancelling a *queued* workflow persists its terminal state, and that persist (and its status report)
// must be offloaded like a running workflow's execution — done inline it stalls admission of every other
// workflow behind a database round-trip (review finding F2).
public sealed class WorkflowSchedulerAdmissionTests
{
    [Fact]
    public async Task CancellingAQueuedWorkflow_DoesNotBlockAdmissionOfAnotherWorkflow()
    {
        // The gated reporter stalls only the queued-cancel's terminal Cancelled report — standing in for a slow
        // terminal persist. If that report runs on the loop, admission of a later workflow waits behind it.
        var reporter = new CancelGatedStatusReporter();
        await using var harness = new WorkflowEngineHarness(
            new FakeNodeMonitor
            {
                Gated = true
            }, statusReporter: reporter);
        try
        {
            var key = new WorkflowResourceKey("exclusive-key");

            // A running workflow holds the exclusive key (and a slot), so the next same-key workflow stays queued.
            await harness.SubmitAsync("running", key, "r");
            await harness.WaitForStartsAsync(1);

            // Queued but never admitted (its exclusive key is already held), then cancelled — the drop path.
            var queued = await harness.SubmitAsync("queued", key, "q");
            await harness.Engine.CancelAsync(queued);

            // A free-to-admit workflow submitted right after the cancel: a slot is free and it holds no key.
            await harness.SubmitAsync("admissible", null, "n");

            // With the terminal persist offloaded, the loop admits this straight away; done on the loop, the
            // stalled Cancelled report would hold admission until the report is released.
            var admitted = await TryWaitForStartAsync(harness, TimeSpan.FromSeconds(2));
            Assert.True(
                admitted,
                "A workflow submitted after a queued-cancel was not admitted while that cancel's terminal " +
                "persist was in flight — the loop was blocked behind off-loop I/O.");
        }
        finally
        {
            reporter.ReleaseCancel();
        }
    }

    private static async Task<bool> TryWaitForStartAsync(WorkflowEngineHarness harness, TimeSpan timeout)
    {
        try
        {
            await harness.WaitForStartsAsync(1, timeout);
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    // Blocks synchronously on the first terminal Cancelled report until released, so a test can hold the
    // queued-cancel's persist mid-flight and observe whether the loop keeps admitting other work.
    private sealed class CancelGatedStatusReporter : IWorkflowStatusReporter
    {
        private readonly TaskCompletionSource _gate = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void Report(WorkflowStatusSnapshot snapshot)
        {
            if (snapshot.Status == WorkflowStatus.Cancelled)
            {
                _gate.Task.Wait();
            }
        }

        public void ReportProgress(WorkflowStatusSnapshot snapshot)
        {
        }

        public void ReleaseCancel() => _gate.TrySetResult();
    }
}