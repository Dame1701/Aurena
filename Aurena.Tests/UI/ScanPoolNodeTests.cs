// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Text.Json;
using Aurena.Core.Events;
using Aurena.Core.TypedIds;
using Aurena.UI;
using Aurena.Workflow.Abstractions;
using NSubstitute;

namespace Aurena.Tests.UI;

// ScanPoolNode wraps the shared library-scan walk (IMediaScanCoordinator) as a recoverable workflow node, so
// the scan gains cancellation, crash-recovery and Workflows-tab visibility — and the artwork sweep can be
// chained after it in the same workflow (§12.4). These pin that it drives the walk over exactly the selected
// pools, reports the walk's problems on the bus (a node cannot return them the way the old awaited coordinator
// call did), and surfaces cancellation rather than a false Succeeded.
public sealed class ScanPoolNodeTests
{
    private readonly SyncBus _bus = new();
    private readonly IMediaScanCoordinator _coordinator = Substitute.For<IMediaScanCoordinator>();

    private ScanPoolNode CreateBoundNode(params MediaPoolId[] poolIds)
    {
        var node = new ScanPoolNode(_coordinator, _bus);
        ((IParameterisedWorkflowNode)node).BindParameters(
            JsonSerializer.Serialize(new ScanPoolNodeParameters([.. poolIds])));
        return node;
    }

    [Fact]
    public async Task StartAsync_WalksTheSelectedPools_PublishesProblems_AndSucceeds()
    {
        var poolA = MediaPoolId.Generate();
        var poolB = MediaPoolId.Generate();
        _coordinator.ScanAsync(Arg.Any<IReadOnlyCollection<MediaPoolId>?>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<string>>(["Could not read '/x'"]));

        var outcome = await CreateBoundNode(poolA, poolB).StartAsync(
            Substitute.For<IWorkflowNodeContext>(), CancellationToken.None);

        Assert.Equal(WorkflowOutcome.Succeeded, outcome);

        // Drove the walk over exactly the selected pools, in order.
        await _coordinator.Received(1).ScanAsync(
            Arg.Is<IReadOnlyCollection<MediaPoolId>?>(p => p != null && p.SequenceEqual(new[]
            {
                poolA,
                poolB
            })),
            Arg.Any<CancellationToken>());

        // Surfaced the walk's problems on the bus for the Scan tab's banner.
        var completed = Assert.Single(_bus.Published.OfType<MediaScanCompletedEvent>());
        Assert.Equal("Could not read '/x'", Assert.Single(completed.Errors));
    }

    [Fact]
    public async Task StartAsync_BridgesPerFileScanProgress_IntoNodeProgress()
    {
        // The Workflows tab should see the scan advance, not just a static "scanning" line. The node bridges
        // the coordinator's own scan events — a total, then one tick per file — into node progress.
        var context = Substitute.For<IWorkflowNodeContext>();
        _coordinator.ScanAsync(Arg.Any<IReadOnlyCollection<MediaPoolId>?>(), Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                _bus.Publish(new MediaScanStartedEvent(2));
                _bus.PublishSync(new MediaScanProgressEvent());
                _bus.PublishSync(new MediaScanProgressEvent());
                return Task.FromResult<IReadOnlyList<string>>([]);
            });

        await CreateBoundNode().StartAsync(context, CancellationToken.None);

        // Two files of a two-file total were reported as they were processed.
        context.Received().ReportProgress(
            Arg.Is<WorkflowNodeProgress>(p => p.CompletedItems == 1 && p.TotalItems == 2));
        context.Received().ReportProgress(
            Arg.Is<WorkflowNodeProgress>(p => p.CompletedItems == 2 && p.TotalItems == 2));
    }

    [Fact]
    public async Task StartAsync_WhenCancelled_SurfacesCancellation_RatherThanSucceeding()
    {
        _coordinator.ScanAsync(Arg.Any<IReadOnlyCollection<MediaPoolId>?>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<string>>([]));
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            CreateBoundNode().StartAsync(Substitute.For<IWorkflowNodeContext>(), cts.Token));
    }
}