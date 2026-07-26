// --------------------------------------------------------------
//  Copyright (c) 2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.Immutable;
using System.Reactive.Linq;
using Aurena.Core;
using Aurena.Core.Events;
using Aurena.Core.TypedIds;
using Aurena.Hosts.Workflows;
using Aurena.Testing;
using Aurena.Workflow.Abstractions;
using NSubstitute;

namespace Aurena.Tests.UI;

// The hub keeps two lists — active and recently finished — and a row belongs to exactly one of them. Deleting
// and retrying are the two things that move a row against the normal flow, so these pin that a workflow is
// never in both lists and never in neither.
public sealed class WorkflowsHubListMovementTests
{
    // The debug enqueue actions are a test-mode affordance; these tests are about everything else.
    private static readonly AppEnvironment NotTestMode = new(isKiosk: false, isTestMode: false);

    private readonly SyncBus _bus = new();
    private readonly IWorkflowEngine _engine = Substitute.For<IWorkflowEngine>();
    private readonly WorkflowsHubViewModel _hub;

    public WorkflowsHubListMovementTests()
    {
        var registry = Substitute.For<IWorkflowNodeRegistry>();
        registry.TryGetDisplay(Arg.Any<string>(), out Arg.Any<WorkflowNodeDisplay>())
            .Returns(call =>
            {
                call[1] = new WorkflowNodeDisplay("Step", "A step", "Circle");
                return true;
            });

        // A generous retention limit keeps these tests about list movement rather than eviction.
        _hub = new WorkflowsHubViewModel(
            _bus, _engine, registry, new WorkflowsSettings { MaxRecent = 30 }, NotTestMode, new ImmediateDispatcher());
    }

    // A retried workflow reports Queued again while its row is still sitting in the finished list. Without
    // pulling it back the tab would show the same workflow twice — once running, once as the failure it left.
    [Fact]
    public void ARetriedWorkflow_MovesBackToActive_RatherThanAppearingTwice()
    {
        var id = WorkflowId.Generate();
        Publish(id, WorkflowStatus.Running);
        Publish(id, WorkflowStatus.Faulted);
        Assert.Single(_hub.RecentWorkflows);
        Assert.Empty(_hub.Workflows);

        // What RetryAsync reports.
        Publish(id, WorkflowStatus.Queued);

        Assert.Single(_hub.Workflows);
        Assert.Empty(_hub.RecentWorkflows);
    }

    [Fact]
    public void ARetriedWorkflow_LosesTheFinishTimeFromItsPreviousRun()
    {
        var id = WorkflowId.Generate();
        Publish(id, WorkflowStatus.Running);
        Publish(id, WorkflowStatus.Faulted);
        Assert.NotEqual(string.Empty, _hub.RecentWorkflows[0].Finished);

        Publish(id, WorkflowStatus.Queued);

        Assert.Equal(string.Empty, _hub.Workflows[0].Finished);
    }

    [Fact]
    public async Task DeletingAFinishedRow_RemovesItFromTheList()
    {
        var id = WorkflowId.Generate();
        _engine.DeleteAsync(id, Arg.Any<CancellationToken>()).Returns(true);
        Publish(id, WorkflowStatus.Completed);
        var row = _hub.RecentWorkflows.Single();

        await row.DeleteCommand.Execute().FirstAsync();

        Assert.Empty(_hub.RecentWorkflows);
    }

    // The engine refuses to delete anything still live, and the row may have been painted before the workflow
    // moved on. If it refuses, the row must stay — silently dropping it would hide a workflow still running.
    [Fact]
    public async Task DeletingARowTheEngineRefuses_LeavesItInPlace()
    {
        var id = WorkflowId.Generate();
        _engine.DeleteAsync(id, Arg.Any<CancellationToken>()).Returns(false);
        Publish(id, WorkflowStatus.Completed);
        var row = _hub.RecentWorkflows.Single();

        await row.DeleteCommand.Execute().FirstAsync();

        Assert.Single(_hub.RecentWorkflows);
    }

    [Fact]
    public async Task CancellingARow_AsksTheEngine()
    {
        var id = WorkflowId.Generate();
        Publish(id, WorkflowStatus.Running);

        await _hub.Workflows.Single().CancelCommand.Execute().FirstAsync();

        await _engine.Received(1).CancelAsync(id, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RetryingARow_AsksTheEngine()
    {
        var id = WorkflowId.Generate();
        Publish(id, WorkflowStatus.Faulted);

        await _hub.RecentWorkflows.Single().RetryCommand.Execute().FirstAsync();

        await _engine.Received(1).RetryAsync(id, Arg.Any<CancellationToken>());
    }

    private void Publish(WorkflowId id, WorkflowStatus status) =>
        _bus.Publish(new WorkflowStatusChangedEvent(new WorkflowStatusSnapshot(
            id,
            "Demo",
            ImmutableArray.Create("write-tags", "file-copy"),
            CurrentNodeIndex: 0,
            CurrentNodeFraction: 0,
            CompletedItems: 0,
            TotalItems: 0,
            Message: null,
            status)));
}
