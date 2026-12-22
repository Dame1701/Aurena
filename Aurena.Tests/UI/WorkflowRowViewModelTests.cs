// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using Aurena.Core.Events;
using Aurena.Core.TypedIds;
using Aurena.Hosts.Workflows;
using Aurena.Workflow.Abstractions;

namespace Aurena.Tests.UI;

// The Workflows tab draws each workflow as a left-to-right node diagram, and the per-node state is a pure
// projection of the workflow's current index plus its lifecycle status. These tests pin that projection —
// in particular that a node downstream of a failure is distinguishable from one that simply has not run
// yet, which is what lets the diagram fade the former out.
public sealed class WorkflowRowViewModelTests
{
    private static readonly WorkflowNodeDisplay Display = new("Step", "A step", "Circle");

    // These tests are about the node-status projection; the row's actions are exercised separately.
    private static readonly WorkflowRowActions NoActions =
        new(_ => Task.CompletedTask, _ => Task.CompletedTask, _ => Task.CompletedTask);

    [Fact]
    public void NodesAfterTheFaultedOne_AreSkipped_NotPending()
    {
        // Arrange — a three-node workflow that faulted on the middle node.
        var row = new WorkflowRowViewModel(WorkflowId.Generate(), new StubRegistry(), NoActions);

        // Act
        row.Update(Snapshot(1, WorkflowStatus.Faulted));

        // Assert — the node before it succeeded, the node itself failed, and the one after never ran.
        Assert.Equal(WorkflowNodeDisplayStatus.Done, row.Nodes[0].Status);
        Assert.Equal(WorkflowNodeDisplayStatus.Faulted, row.Nodes[1].Status);
        Assert.Equal(WorkflowNodeDisplayStatus.Skipped, row.Nodes[2].Status);
    }

    [Fact]
    public void NodesAfterTheCancelledOne_AreSkipped()
    {
        var row = new WorkflowRowViewModel(WorkflowId.Generate(), new StubRegistry(), NoActions);

        row.Update(Snapshot(0, WorkflowStatus.Cancelled));

        Assert.Equal(WorkflowNodeDisplayStatus.Cancelled, row.Nodes[0].Status);
        Assert.Equal(WorkflowNodeDisplayStatus.Skipped, row.Nodes[1].Status);
        Assert.Equal(WorkflowNodeDisplayStatus.Skipped, row.Nodes[2].Status);
    }

    [Fact]
    public void NodesAfterTheRunningOne_StayPending()
    {
        // The same "after the current index" position, but a healthy workflow — these are still to come.
        var row = new WorkflowRowViewModel(WorkflowId.Generate(), new StubRegistry(), NoActions);

        row.Update(Snapshot(1, WorkflowStatus.Running));

        Assert.Equal(WorkflowNodeDisplayStatus.Running, row.Nodes[1].Status);
        Assert.Equal(WorkflowNodeDisplayStatus.Pending, row.Nodes[2].Status);
    }

    [Fact]
    public void CurrentNodeOfAQueuedWorkflow_ReadsQueued_WhileLaterNodesWait()
    {
        // A queued workflow has NOT been picked up yet — it is waiting its turn, typically behind another
        // workflow holding its exclusive lane (a per-album loudness run queued behind a library scan), which
        // can be a long wait. So its current node reads "Queued": not "Initialising" (that word belongs to a
        // run the engine has actually started, and claiming a spin-up that has not happened is a lie the user
        // watches for minutes), and not the idle "Waiting" its still-to-come successors show. The card now
        // agrees with the row header, which has always said "Queued" for this state.
        var row = new WorkflowRowViewModel(WorkflowId.Generate(), new StubRegistry(), NoActions);

        row.Update(Snapshot(0, WorkflowStatus.Queued));

        Assert.Equal(WorkflowNodeDisplayStatus.Queued, row.Nodes[0].Status);
        Assert.Equal("Queued", row.Nodes[0].StatusText);
        Assert.Equal("Queued", row.StatusLabel);
        Assert.Equal(WorkflowNodeDisplayStatus.Pending, row.Nodes[1].Status);
        Assert.Equal("Waiting", row.Nodes[1].StatusText);
    }

    [Fact]
    public void AQueuedWorkflowsCurrentNode_BecomesInitialising_OnceTheEngineStartsIt()
    {
        // The hand-off the fix turns into a real transition: Queued (waiting for the lane) → Initialising
        // (started, spinning up) → Running. Initialising must still mean "started but not yet reporting".
        var row = new WorkflowRowViewModel(WorkflowId.Generate(), new StubRegistry(), NoActions);

        row.Update(Snapshot(0, WorkflowStatus.Queued));
        Assert.Equal(WorkflowNodeDisplayStatus.Queued, row.Nodes[0].Status);

        row.Update(new WorkflowStatusSnapshot(
            WorkflowId.Generate(), "Demo", null,
            ImmutableArray.Create("write-tags", "file-copy", "cleanup"),
            0, 0d, 0, 0, null, WorkflowStatus.Running));

        Assert.Equal(WorkflowNodeDisplayStatus.Initialising, row.Nodes[0].Status);
        Assert.Equal("Initialising", row.Nodes[0].StatusText);
    }

    [Fact]
    public void FreshRunSpinningUpTheFirstNode_ReadsInitialising()
    {
        // Running, on the first node, which has not started producing work yet (CurrentNodeStarted: false) —
        // the spin-up phase. A fresh run (IsResuming: false) reads "Initialising", on the header and the card.
        var row = new WorkflowRowViewModel(WorkflowId.Generate(), new StubRegistry(), NoActions);

        row.Update(new WorkflowStatusSnapshot(
            WorkflowId.Generate(), "Demo", null,
            ImmutableArray.Create("write-tags", "file-copy", "cleanup"),
            0, 0d, 0, 0, null, WorkflowStatus.Running));

        Assert.Equal("Initialising", row.StatusLabel);
        Assert.Equal(WorkflowNodeDisplayStatus.Initialising, row.Nodes[0].Status);
        Assert.Equal("Initialising", row.Nodes[0].StatusText);
    }

    [Fact]
    public void ResumedRunSpinningUpTheFirstNode_ReadsResuming()
    {
        // Same spin-up phase, but a recovered/retried run (IsResuming: true) reads "Resuming" instead.
        var row = new WorkflowRowViewModel(WorkflowId.Generate(), new StubRegistry(), NoActions);

        row.Update(new WorkflowStatusSnapshot(
            WorkflowId.Generate(), "Demo", null,
            ImmutableArray.Create("write-tags", "file-copy", "cleanup"),
            0, 0d, 0, 0, null, WorkflowStatus.Running, false, true));

        Assert.Equal("Resuming", row.StatusLabel);
        Assert.Equal("Resuming", row.Nodes[0].StatusText);
    }

    [Fact]
    public void NodeThatHasStarted_ReadsRunning_EvenAtZeroPercentWithManyItems()
    {
        // Once the node has reported (CurrentNodeStarted: true) it is genuinely running, even at 0% done with
        // a large item count still to process — this is the "lots of files" case that must never read as
        // spinning up.
        var row = new WorkflowRowViewModel(WorkflowId.Generate(), new StubRegistry(), NoActions);

        row.Update(new WorkflowStatusSnapshot(
            WorkflowId.Generate(), "Demo", null,
            ImmutableArray.Create("write-tags", "file-copy", "cleanup"),
            0, 0d, 0, 5000, null, WorkflowStatus.Running, true));

        Assert.Equal("Running", row.StatusLabel);
        Assert.Equal(WorkflowNodeDisplayStatus.Running, row.Nodes[0].Status);
    }

    [Fact]
    public void HeaderStaysRunning_OncePastTheFirstNode_EvenWhileALaterNodeSpinsUp()
    {
        // Option (b): the header shows the spin-up word only for the first node. A later node spinning up
        // (Started: false at index > 0) still reads "Running" on the header — though its own card shows the
        // per-node Initialising phase.
        var row = new WorkflowRowViewModel(WorkflowId.Generate(), new StubRegistry(), NoActions);

        row.Update(new WorkflowStatusSnapshot(
            WorkflowId.Generate(), "Demo", null,
            ImmutableArray.Create("write-tags", "file-copy", "cleanup"),
            1, 0d, 0, 0, null, WorkflowStatus.Running));

        Assert.Equal("Running", row.StatusLabel);
        Assert.Equal(WorkflowNodeDisplayStatus.Initialising, row.Nodes[1].Status);
    }

    [Fact]
    public void NonRunningStates_ShowTheirPlainName()
    {
        // "Resuming" is only for the pre-progress running phase; every other state shows its own name even
        // with zero progress (a queued workflow has not started, so it is not "resuming").
        var row = new WorkflowRowViewModel(WorkflowId.Generate(), new StubRegistry(), NoActions);

        row.Update(new WorkflowStatusSnapshot(
            WorkflowId.Generate(), "Demo", null,
            ImmutableArray.Create("write-tags", "file-copy", "cleanup"),
            0, 0d, 0, 0, null, WorkflowStatus.Queued));

        Assert.Equal("Queued", row.StatusLabel);
    }

    [Fact]
    public void NodeWhosePluginIsGone_FallsBackToItsPrettifiedName()
    {
        // A recovered workflow can name a node whose plugin has since been removed; the card must still read.
        var row = new WorkflowRowViewModel(WorkflowId.Generate(), new EmptyRegistry(), NoActions);

        row.Update(Snapshot(0, WorkflowStatus.Running));

        Assert.Equal("Write tags", row.Nodes[0].Title);
    }

    // A genuinely-running snapshot: the current node has started producing work (CurrentNodeStarted: true)
    // and is halfway through. Tests about the spin-up phase build their own snapshots with Started: false.
    private static WorkflowStatusSnapshot Snapshot(int currentNodeIndex, WorkflowStatus status) =>
        new(
            WorkflowId.Generate(),
            "Demo",
            null,
            ImmutableArray.Create("write-tags", "file-copy", "cleanup"),
            currentNodeIndex,
            0.5,
            0,
            0,
            null,
            status,
            true);

    // Every name resolves, so the tests exercise the status projection rather than the fallback.
    private sealed class StubRegistry : IWorkflowNodeRegistry
    {

        public bool TryResolve(string logicalName, IServiceProvider services, out IWorkflowNode node) =>
            throw new NotSupportedException();

        public bool TryGetDisplay(string logicalName, out WorkflowNodeDisplay display)
        {
            display = Display;
            return true;
        }
        public void Register(string logicalName, WorkflowNodeDisplay display, Func<IServiceProvider, IWorkflowNode> factory) =>
            throw new NotSupportedException();
    }

    // Stands in for a build where the node's plugin is no longer installed.
    private sealed class EmptyRegistry : IWorkflowNodeRegistry
    {

        public bool TryResolve(string logicalName, IServiceProvider services, out IWorkflowNode node) =>
            throw new NotSupportedException();

        public bool TryGetDisplay(string logicalName, out WorkflowNodeDisplay display)
        {
            display = default;
            return false;
        }
        public void Register(string logicalName, WorkflowNodeDisplay display, Func<IServiceProvider, IWorkflowNode> factory) =>
            throw new NotSupportedException();
    }
}