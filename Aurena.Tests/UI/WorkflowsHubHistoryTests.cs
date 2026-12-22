// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using System.Reactive.Linq;
using Aurena.Core.Events;
using Aurena.Core.TypedIds;
using Aurena.Hosts.Workflows;
using Aurena.Workflow.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Aurena.Tests.UI;

// The finished list is a view of what the engine has stored, not its own separate memory. That means it is
// loaded from the engine on activation rather than accumulated from whatever this session happened to watch,
// and that a row leaving the list — evicted by the retention limit, or cleared — is deleted rather than
// hidden. Hiding is what left an invisible pile of records behind before.
public sealed class WorkflowsHubHistoryTests
{
    // The debug enqueue actions are a test-mode affordance; these tests are about everything else.

    private readonly SyncBus _bus = new();
    private readonly IWorkflowEngine _engine = Substitute.For<IWorkflowEngine>();

    public WorkflowsHubHistoryTests()
    {
        _engine.GetFinishedAsync(Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(ImmutableArray<FinishedWorkflow>.Empty);
        _engine.GetActiveAsync(Arg.Any<CancellationToken>())
            .Returns(ImmutableArray<WorkflowStatusSnapshot>.Empty);
        _engine.DeleteAsync(Arg.Any<WorkflowId>(), Arg.Any<CancellationToken>()).Returns(true);
    }

    [Fact]
    public async Task OnActivation_TheFinishedListIsLoadedFromTheEngine()
    {
        var stored = new[]
        {
            Finished(WorkflowStatus.Completed),
            Finished(WorkflowStatus.Faulted)
        };
        _engine.GetFinishedAsync(Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns([.. stored]);
        var hub = CreateHub(maxRecent: 30);

        await ActivateAsync(hub);

        Assert.Equal(stored.Select(s => s.Status.Id), hub.RecentWorkflows.Select(r => r.Id));
    }

    // Launch recovery re-queues an interrupted workflow and re-emits its status once during host startup —
    // before this tab is realised to hear it. So the tab must adopt the engine's active set on activation, or a
    // recovered workflow (e.g. a long loudness resume that reports no progress for minutes) runs invisibly here
    // until its next status change, reading as though nothing is happening.
    [Fact]
    public async Task OnActivation_ActiveWorkflowsAreAdoptedFromTheEngine()
    {
        var running = Snapshot(WorkflowId.Generate(), WorkflowStatus.Running);
        _engine.GetActiveAsync(Arg.Any<CancellationToken>()).Returns([running]);
        var hub = CreateHub(maxRecent: 30);

        await ActivateAsync(hub);

        Assert.Contains(running.Id, hub.Workflows.Select(w => w.Id));
        Assert.True(hub.HasWorkflows);
    }

    // Trim before load, or the tab briefly shows rows that are about to be deleted.
    [Fact]
    public async Task OnActivation_RetentionIsAppliedToTheEngine()
    {
        var hub = CreateHub(maxRecent: 12);

        await ActivateAsync(hub);

        await _engine.Received(1).TrimFinishedAsync(12, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task OnActivation_TheStoredFinishTimeIsShown_NotTheTimeItWasLoaded()
    {
        var finishedAt = new DateTimeOffset(2026, 7, 20, 18, 30, 45, TimeSpan.Zero);
        _engine.GetFinishedAsync(Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns([Finished(WorkflowStatus.Completed, finishedAt)]);
        var hub = CreateHub(maxRecent: 30);

        await ActivateAsync(hub);

        Assert.Equal(finishedAt.ToLocalTime().ToString("d MMM yyyy HH:mm:ss"), hub.RecentWorkflows[0].Finished);
    }

    // The retention limit is what is *kept*, not merely what is drawn, so eviction has to reach the engine.
    // Uses the minimum permitted limit: below that a single rip's own history would evict itself.
    [Fact]
    public async Task WhenTheListOverflows_TheEvictedWorkflowIsDeleted()
    {
        var limit = WorkflowsSettings.MinimumRecent;
        var hub = CreateHub(maxRecent: limit);
        await ActivateAsync(hub);

        var oldest = WorkflowId.Generate();
        Publish(oldest, WorkflowStatus.Completed);
        for (var i = 0; i < limit; i++)
        {
            Publish(WorkflowId.Generate(), WorkflowStatus.Completed);
        }

        Assert.Equal(limit, hub.RecentWorkflows.Count);
        Assert.DoesNotContain(oldest, hub.RecentWorkflows.Select(r => r.Id));
        await _engine.Received(1).DeleteAsync(oldest, Arg.Any<CancellationToken>());
    }

    // A limit below the floor is clamped rather than honoured — a value that low would make the list evict a
    // workflow's own history before it could be read.
    [Fact]
    public async Task ARetentionLimitBelowTheFloor_IsClampedUp()
    {
        var hub = CreateHub(maxRecent: 1);

        await ActivateAsync(hub);

        await _engine.Received(1)
            .TrimFinishedAsync(WorkflowsSettings.MinimumRecent, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ClearingTheList_DeletesEveryWorkflowInIt()
    {
        var one = Finished(WorkflowStatus.Completed);
        var two = Finished(WorkflowStatus.Faulted);
        _engine.GetFinishedAsync(Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns([one, two]);
        var hub = CreateHub(maxRecent: 30);
        await ActivateAsync(hub);

        await hub.ClearRecentCommand.Execute().FirstAsync();

        Assert.Empty(hub.RecentWorkflows);
        await _engine.Received(1).DeleteAsync(one.Status.Id, Arg.Any<CancellationToken>());
        await _engine.Received(1).DeleteAsync(two.Status.Id, Arg.Any<CancellationToken>());
    }

    // Editing the limit has to reach the database too, or lowering it would leave the surplus behind.
    [Fact]
    public async Task ChangingTheRetentionSetting_RetrimsAndReloads()
    {
        var hub = CreateHub(maxRecent: 30);
        await ActivateAsync(hub);

        _bus.Publish(new WorkflowsSettingsChangedEvent(5));

        await _engine.Received(1).TrimFinishedAsync(5, Arg.Any<CancellationToken>());
    }

    // Switching away from the tab and back must not reset a running row's live progress. This VM is a singleton
    // whose status subscription is never torn down, so its rows stay current on their own while the tab is
    // hidden. Re-running the startup catch-up on every re-activation painted the coarse GetActiveAsync snapshot
    // (no live progress — it is advisory and never persisted) over a row the live stream had already advanced,
    // blanking its node's fill and detail back to nothing until the next tick — the pause the user saw.
    [Fact]
    public async Task ReactivatingTheTab_DoesNotResetARunningRowsLiveProgress()
    {
        var id = WorkflowId.Generate();
        _engine.GetActiveAsync(Arg.Any<CancellationToken>())
            .Returns([Snapshot(id, WorkflowStatus.Running)]);
        var hub = CreateHub(maxRecent: 30);
        await ActivateAsync(hub);

        // A live tick advances the running node halfway through the first of two nodes → 25% overall.
        _bus.Publish(new WorkflowStatusChangedEvent(new WorkflowStatusSnapshot(
            id, "Demo", null, ImmutableArray.Create("write-tags", "file-copy"),
            0, 0.5, 7, 40, "File 7 of 40", WorkflowStatus.Running, true)));
        await Task.Yield();
        Assert.Equal(25d, hub.Workflows.Single(w => w.Id == id).Percent);

        // Switch away and back: the catch-up must not fire again and repaint the coarse (0%) snapshot over it.
        hub.Activator.Deactivate();
        await ActivateAsync(hub);

        Assert.Equal(25d, hub.Workflows.Single(w => w.Id == id).Percent);
    }

    private WorkflowsHubViewModel CreateHub(int maxRecent)
    {
        var registry = Substitute.For<IWorkflowNodeRegistry>();
        registry.TryGetDisplay(Arg.Any<string>(), out Arg.Any<WorkflowNodeDisplay>())
            .Returns(call =>
            {
                call[1] = new WorkflowNodeDisplay("Step", "A step", "Circle");
                return true;
            });

        return new WorkflowsHubViewModel(
            _bus, _engine, registry, new WorkflowsSettings
            {
                MaxRecent = maxRecent
            },
            new ImmediateDispatcher(), NullLogger<WorkflowsHubViewModel>.Instance);
    }

    // Activation is what runs the hub's initialisation; the dispatcher is synchronous, so a short yield is
    // enough for the awaited engine calls to have landed.
    private static async Task ActivateAsync(WorkflowsHubViewModel hub)
    {
        hub.Activator.Activate();
        await Task.Yield();
    }

    private static FinishedWorkflow Finished(WorkflowStatus status, DateTimeOffset? finishedAt = null) =>
        new(Snapshot(WorkflowId.Generate(), status), finishedAt ?? DateTimeOffset.UtcNow);

    private void Publish(WorkflowId id, WorkflowStatus status) =>
        _bus.Publish(new WorkflowStatusChangedEvent(Snapshot(id, status)));

    private static WorkflowStatusSnapshot Snapshot(WorkflowId id, WorkflowStatus status) =>
        new(
            id,
            "Demo",
            null,
            ImmutableArray.Create("write-tags", "file-copy"),
            0,
            0,
            0,
            0,
            null,
            status);
}