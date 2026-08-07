// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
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
    public void CurrentNodeOfAQueuedWorkflow_ReadsInitialising_WhileLaterNodesWait()
    {
        // A queued workflow (freshly submitted, or an in-flight run adopted from recovery, which the engine
        // reports as Queued) has its current node spinning up — that reads as "Initialising", not the idle
        // "Waiting" its still-to-come successors show.
        var row = new WorkflowRowViewModel(WorkflowId.Generate(), new StubRegistry(), NoActions);

        row.Update(Snapshot(0, WorkflowStatus.Queued));

        Assert.Equal(WorkflowNodeDisplayStatus.Initialising, row.Nodes[0].Status);
        Assert.Equal("Initialising", row.Nodes[0].StatusText);
        Assert.Equal(WorkflowNodeDisplayStatus.Pending, row.Nodes[1].Status);
        Assert.Equal("Waiting", row.Nodes[1].StatusText);
    }

    [Fact]
    public void NodeWhosePluginIsGone_FallsBackToItsPrettifiedName()
    {
        // A recovered workflow can name a node whose plugin has since been removed; the card must still read.
        var row = new WorkflowRowViewModel(WorkflowId.Generate(), new EmptyRegistry(), NoActions);

        row.Update(Snapshot(0, WorkflowStatus.Running));

        Assert.Equal("Write tags", row.Nodes[0].Title);
    }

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
            status);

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