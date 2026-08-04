// --------------------------------------------------------------
//  Copyright (c) 2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.Immutable;
using System.Reactive.Linq;
using Aurena.Core.Events;
using Aurena.Core.TypedIds;
using Aurena.Hosts.Workflows;
using Aurena.Workflow.Abstractions;

namespace Aurena.Tests.UI;

// Each row offers cancel, retry and delete, and only ever shows the ones its current state can act on — the
// buttons bind IsVisible to these, so getting them wrong means offering the user an action the engine will
// refuse. Which apply is purely a function of Status, and has to move with it: a running row's Cancel becomes
// a finished row's Delete without anything rebuilding the row.
public sealed class WorkflowRowActionsTests
{
    private static readonly WorkflowRowActions NoActions =
        new(_ => Task.CompletedTask, _ => Task.CompletedTask, _ => Task.CompletedTask);

    [Theory]
    [InlineData(WorkflowStatus.Queued, true, false, false)]
    [InlineData(WorkflowStatus.Running, true, false, false)]
    [InlineData(WorkflowStatus.Completed, false, false, true)]
    [InlineData(WorkflowStatus.Cancelled, false, true, true)]
    [InlineData(WorkflowStatus.Faulted, false, true, true)]
    public void TheActionsOfferedFollowTheStatus(
        WorkflowStatus status, bool canCancel, bool canRetry, bool canDelete)
    {
        var row = NewRow();

        row.Update(Snapshot(status));

        Assert.Equal(canCancel, row.CanCancel);
        Assert.Equal(canRetry, row.CanRetry);
        Assert.Equal(canDelete, row.CanDelete);
    }

    // The buttons are bound, so a status change has to raise for them or a finished row keeps offering Cancel.
    [Fact]
    public void MovingToATerminalStatus_NotifiesTheActionsChanged()
    {
        var row = NewRow();
        row.Update(Snapshot(WorkflowStatus.Running));

        var changed = new List<string>();
        row.PropertyChanged += (_, e) => changed.Add(e.PropertyName ?? string.Empty);

        row.Update(Snapshot(WorkflowStatus.Faulted));

        Assert.Contains(nameof(WorkflowRowViewModel.CanCancel), changed);
        Assert.Contains(nameof(WorkflowRowViewModel.CanRetry), changed);
        Assert.Contains(nameof(WorkflowRowViewModel.CanDelete), changed);
    }

    [Fact]
    public async Task CancelCommand_IsUnavailable_OnceTheWorkflowHasFinished()
    {
        var row = NewRow();
        row.Update(Snapshot(WorkflowStatus.Completed));

        Assert.False(await row.CancelCommand.CanExecute.FirstAsync());
    }

    [Fact]
    public async Task RetryCommand_IsAvailable_OnAFaultedOrCancelledWorkflow()
    {
        var row = NewRow();

        row.Update(Snapshot(WorkflowStatus.Completed));
        Assert.False(await row.RetryCommand.CanExecute.FirstAsync());

        row.Update(Snapshot(WorkflowStatus.Faulted));
        Assert.True(await row.RetryCommand.CanExecute.FirstAsync());

        row.Update(Snapshot(WorkflowStatus.Cancelled));
        Assert.True(await row.RetryCommand.CanExecute.FirstAsync());
    }

    [Fact]
    public async Task DeleteCommand_IsUnavailable_WhileTheWorkflowIsStillRunning()
    {
        var row = NewRow();
        row.Update(Snapshot(WorkflowStatus.Running));

        Assert.False(await row.DeleteCommand.CanExecute.FirstAsync());
    }

    [Fact]
    public async Task InvokingAnAction_PassesItsOwnRowToTheHub()
    {
        WorkflowRowViewModel? deleted = null;
        var row = new WorkflowRowViewModel(
            WorkflowId.Generate(),
            new StubRegistry(),
            new WorkflowRowActions(
                _ => Task.CompletedTask,
                _ => Task.CompletedTask,
                r =>
                {
                    deleted = r;
                    return Task.CompletedTask;
                }));
        row.Update(Snapshot(WorkflowStatus.Completed));

        await row.DeleteCommand.Execute().FirstAsync();

        Assert.Same(row, deleted);
    }

    // A retried workflow leaves the finished list, so the finish time beside it has to go with it — otherwise
    // a running row carries the timestamp of the run it just replaced.
    [Fact]
    public void ClearFinished_DropsTheTimestamp()
    {
        var row = NewRow();
        row.MarkFinished(DateTimeOffset.Now);
        Assert.NotEqual(string.Empty, row.Finished);

        row.ClearFinished();

        Assert.Equal(string.Empty, row.Finished);
    }

    private static WorkflowRowViewModel NewRow() =>
        new(WorkflowId.Generate(), new StubRegistry(), NoActions);

    private static WorkflowStatusSnapshot Snapshot(WorkflowStatus status) =>
        new(
            WorkflowId.Generate(),
            "Demo",
            Origin: null,
            ImmutableArray.Create("write-tags", "file-copy"),
            CurrentNodeIndex: 0,
            CurrentNodeFraction: 0,
            CompletedItems: 0,
            TotalItems: 0,
            Message: null,
            status);

    private sealed class StubRegistry : IWorkflowNodeRegistry
    {
        public void Register(
            string logicalName, WorkflowNodeDisplay display, Func<IServiceProvider, IWorkflowNode> factory) =>
            throw new NotSupportedException();

        public bool TryResolve(string logicalName, IServiceProvider services, out IWorkflowNode node) =>
            throw new NotSupportedException();

        public bool TryGetDisplay(string logicalName, out WorkflowNodeDisplay display)
        {
            display = new WorkflowNodeDisplay("Step", "A step", "Circle");
            return true;
        }
    }
}
