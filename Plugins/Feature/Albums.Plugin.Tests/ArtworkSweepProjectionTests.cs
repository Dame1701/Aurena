// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Reactive;
using System.Reactive.Linq;
using Albums.Plugin.Artwork;
using Albums.Plugin.Data.Models;
using Albums.Plugin.Events;
using Aurena.Core.Events;
using Aurena.Core.MediaLibrary;
using Aurena.Core.TypedIds;
using Aurena.Extensibility;
using Aurena.Workflow.Abstractions;
using NSubstitute;
using ReactiveUI;

namespace Albums.Plugin.Tests;

/// <summary>
///     The Album tab's artwork-sweep projection. It watches a stream that reports <b>every</b> workflow, so it
///     must get two things right. Progress lights whenever the artwork node is the one <i>running</i> — the
///     tab's own sweep or a library scan that has reached its artwork stage (docs/workflow-engine-plan.md
///     §12.4), regardless of origin. Cancel, though, is offered only for the tab's own standalone (artwork-only)
///     sweep, because cancelling a node cancels its whole workflow — a shape gate, not an origin one, so a
///     sweep recovered after a restart is still cancellable (§18.3).
/// </summary>
public sealed class ArtworkSweepProjectionTests : IDisposable
{
    private const string Origin = "Albums";

    private readonly AlbumsPluginViewModelHarness _harness = new();

    public void Dispose() => _harness.Dispose();

    [Fact]
    public void OwnSweep_LightsTheAffordance()
    {
        Publish(WorkflowId.Generate(), Origin, [ArtworkScanNode.LogicalName], 0, WorkflowStatus.Running, 0.5);

        Assert.True(_harness.Vm.ArtworkSweep.IsActive);
        Assert.Equal(0.5, _harness.Vm.ArtworkSweep.Progress);
    }

    [Fact]
    public void ScanNotYetAtItsArtworkNode_IsIgnored()
    {
        // The library scan ends with the artwork node inside its own chain (§12.4). While it is still on an
        // earlier node the affordance stays dark — asking "does this workflow contain the node" would instead
        // light it as "Fetching artwork…" from the first pool onwards. It lights only once the scan *reaches*
        // that node (see LibraryScanAtItsArtworkStage_LightsTheAffordance).
        Publish(
            WorkflowId.Generate(), "Scan", ["scan-pool", ArtworkScanNode.LogicalName], 0, WorkflowStatus.Running);

        Assert.False(_harness.Vm.ArtworkSweep.IsActive);
    }

    [Fact]
    public void LibraryScanArtworkStage_LightsProgressButIsNotCancellable()
    {
        // Cancelling a node cancels its whole workflow, so a Cancel on a scan's artwork stage would silently
        // abort the entire scan. The tab shows the progress but withholds its Cancel — the Workflows tab owns
        // that row's cancel. The gate is shape (an artwork-only workflow), not origin.
        Publish(
            WorkflowId.Generate(), "Scan", ["scan-pool", ArtworkScanNode.LogicalName], 1, WorkflowStatus.Running,
            0.5);

        Assert.True(_harness.Vm.ArtworkSweep.IsActive);
        Assert.False(_harness.Vm.ArtworkSweep.IsCancellable);
    }

    [Fact]
    public void OwnStandaloneSweep_IsCancellable()
    {
        // The tab's own sweep is a single artwork-only node, so it is safe to cancel from here.
        Publish(WorkflowId.Generate(), Origin, [ArtworkScanNode.LogicalName], 0, WorkflowStatus.Running, 0.5);

        Assert.True(_harness.Vm.ArtworkSweep.IsCancellable);
    }

    [Fact]
    public void LibraryScanAtItsArtworkStage_LightsTheAffordance()
    {
        // §12.4: the library scan ends with the artwork node. When the scan *reaches* that node its progress is
        // artwork progress the Album tab should show — even though the scan was submitted by another tab. The
        // display gate is the running node alone, not the origin.
        Publish(
            WorkflowId.Generate(), "Scan", ["scan-pool", ArtworkScanNode.LogicalName], 1, WorkflowStatus.Running,
            0.5);

        Assert.True(_harness.Vm.ArtworkSweep.IsActive);
        Assert.Equal(0.5, _harness.Vm.ArtworkSweep.Progress);
    }

    [Fact]
    public void WorkflowNotAtTheArtworkNode_IsIgnored()
    {
        // The tab lights when the artwork node is *running*, not merely when a workflow that contains it is —
        // a multi-node workflow parked on an earlier node leaves the affordance dark.
        Publish(
            WorkflowId.Generate(), Origin, ["write-tags", ArtworkScanNode.LogicalName], 0, WorkflowStatus.Running);

        Assert.False(_harness.Vm.ArtworkSweep.IsActive);
    }

    [Fact]
    public async Task RecoveredSweep_IsAdoptedFromTheCatchUpQueryOnActivation()
    {
        // The restart case §18 exists for. Recovery re-emits at boot, long before this tab is constructed, so
        // the live stream alone would never mention the sweep again until its next progress tick.
        var id = WorkflowId.Generate();
        _harness.Engine.GetActiveAsync(Arg.Any<CancellationToken>())
            .Returns([Snapshot(id, Origin, [ArtworkScanNode.LogicalName], 0, WorkflowStatus.Queued)]);

        _harness.Activate();

        Assert.True(_harness.Vm.ArtworkSweep.IsActive);

        // And the tab has genuinely re-attached: its Cancel acts on the recovered workflow, not on nothing.
        await ExecuteAsync(_harness.Vm.ArtworkSweep.CancelCommand);
        await _harness.Engine.Received(1).CancelAsync(id, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void CatchUpQuery_IgnoresAnotherTabsInFlightWork()
    {
        _harness.Engine.GetActiveAsync(Arg.Any<CancellationToken>())
            .Returns([
                Snapshot(
                    WorkflowId.Generate(), "Scan", ["scan-pool", ArtworkScanNode.LogicalName], 0,
                    WorkflowStatus.Queued)
            ]);

        _harness.Activate();

        Assert.False(_harness.Vm.ArtworkSweep.IsActive);
    }

    [Fact]
    public void TerminalStatusForTheTrackedSweep_ClearsTheAffordance()
    {
        var id = WorkflowId.Generate();
        Publish(id, Origin, [ArtworkScanNode.LogicalName], 0, WorkflowStatus.Running);

        // Completed reports an index past the last node, so a projection that insisted on the current node
        // being the artwork one would never see this and would stay lit forever.
        Publish(id, Origin, [ArtworkScanNode.LogicalName], 1, WorkflowStatus.Completed);

        Assert.False(_harness.Vm.ArtworkSweep.IsActive);
        Assert.Equal(0, _harness.Vm.ArtworkSweep.Progress);
    }

    [Fact]
    public void CompletedLibraryScan_DoesNotSubmitAnArtworkWorkflow()
    {
        // The post-scan artwork sweep is now a node chained onto the end of the scan workflow the Scan tab
        // submits (§12.4) — no longer a separate workflow this tab kicks off on MediaLibraryScanCompletedEvent.
        // A completed scan (even one that changed albums) must trigger no submission here.
        _harness.Bus.Publish(new MediaLibraryScanCompletedEvent(MediaLibraryIds.AlbumMediaLibraryId, 3, []));

        _harness.Engine.DidNotReceive().SubmitAsync(
            Arg.Any<WorkflowDefinition>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ManualSweep_IsSubmittedExactlyAsAScanTabArtworkRun()
    {
        await ExecuteAsync(_harness.Vm.ArtworkSweep.ScanCommand);

        // The manual button submits the same workflow a Scan-tab artwork-only run would: the whole library (empty
        // pool set — no telling which pools hold albums), exclusive on the shared media-library scan lane (so it
        // can't run alongside a scan or a second sweep and double-fetch), and stamped with the scan origin so the
        // Scan tab tracks it (status message + per-pool breathing) as its own. This tab still shows it too — its
        // projection recognises the running artwork node by shape, not origin.
        await _harness.Engine.Received(1).SubmitAsync(
            Arg.Is<WorkflowDefinition>(d =>
                d.Origin == WorkflowOrigins.MediaLibraryScan
                && d.ExclusiveKey == new WorkflowResourceKey(WorkflowResourceKeys.MediaLibraryScan)
                && d.Nodes.Length == 1
                && ((ArtworkScanNodeParameters)d.Nodes[0].Parameters).PoolIds.IsDefaultOrEmpty),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public void ArtworkSweep_YieldsTheFooterCentreFromTheAlbumCount()
    {
        // The footer's centre cross-fades: while a sweep runs the album count steps aside for the progress
        // readout (ShowAlbumCount goes false even though albums exist), and returns once the sweep ends.
        _harness.Bus.Publish(new AlbumGridBatchLoadedEvent(
            [AlbumSnapshot.From(new Album("Album", "Artist", 2000))], true, true));
        Assert.True(_harness.Vm.ShowAlbumCount);

        var id = WorkflowId.Generate();
        Publish(id, Origin, [ArtworkScanNode.LogicalName], 0, WorkflowStatus.Running);
        Assert.False(_harness.Vm.ShowAlbumCount);

        Publish(id, Origin, [ArtworkScanNode.LogicalName], 1, WorkflowStatus.Completed);
        Assert.True(_harness.Vm.ShowAlbumCount);
    }

    [Fact]
    public void TrackedScanMovingPastItsArtworkNode_ClearsTheAffordance()
    {
        // A library scan is one workflow whose artwork node is followed by the loudness node. When the scan
        // moves on, the sweep is over — but the workflow is not, so the terminal branch never fires. Without
        // clearing here the tab keeps showing the last album it illustrated for the whole loudness pass.
        var id = WorkflowId.Generate();
        Publish(id, "Scan", ["scan-pool", ArtworkScanNode.LogicalName, "pool-loudness"], 1, WorkflowStatus.Running, 0.5);
        Assert.True(_harness.Vm.ArtworkSweep.IsActive);

        Publish(id, "Scan", ["scan-pool", ArtworkScanNode.LogicalName, "pool-loudness"], 2, WorkflowStatus.Running, 0.1);

        Assert.False(_harness.Vm.ArtworkSweep.IsActive);
        Assert.Equal(0, _harness.Vm.ArtworkSweep.Progress);
        Assert.Equal(string.Empty, _harness.Vm.ArtworkSweep.StatusMessage);
    }

    [Fact]
    public void ScanMovingOnToLoudness_ReturnsTheFooterCentreToTheAlbumCount()
    {
        // The user-visible half of the bug: the footer's centre must hand back to the album count the moment
        // the sweep's node ends, not when the whole scan finally finishes.
        _harness.Bus.Publish(new AlbumGridBatchLoadedEvent(
            [AlbumSnapshot.From(new Album("Album", "Artist", 2000))], true, true));

        var id = WorkflowId.Generate();
        Publish(id, "Scan", ["scan-pool", ArtworkScanNode.LogicalName, "pool-loudness"], 1, WorkflowStatus.Running);
        Assert.False(_harness.Vm.ShowAlbumCount);

        Publish(id, "Scan", ["scan-pool", ArtworkScanNode.LogicalName, "pool-loudness"], 2, WorkflowStatus.Running);

        Assert.True(_harness.Vm.ShowAlbumCount);
    }

    [Fact]
    public void AnotherWorkflowsNonArtworkNode_LeavesTheTrackedSweepLit()
    {
        // The clear above is guarded on the tracked id for the same reason the terminal branch is: the stream
        // carries every workflow in the app, and an unrelated one reporting a non-artwork node must not put
        // out a sweep this tab is genuinely tracking.
        Publish(WorkflowId.Generate(), Origin, [ArtworkScanNode.LogicalName], 0, WorkflowStatus.Running, 0.5);
        Assert.True(_harness.Vm.ArtworkSweep.IsActive);

        Publish(WorkflowId.Generate(), "Other", ["write-tags"], 0, WorkflowStatus.Running);

        Assert.True(_harness.Vm.ArtworkSweep.IsActive);
    }

    private void Publish(
        WorkflowId id, string? origin, string[] nodeNames, int currentNodeIndex, WorkflowStatus status,
        double fraction = 0d) =>
        _harness.Bus.Publish(new WorkflowStatusChangedEvent(
            Snapshot(id, origin, nodeNames, currentNodeIndex, status, fraction)));

    private static WorkflowStatusSnapshot Snapshot(
        WorkflowId id, string? origin, string[] nodeNames, int currentNodeIndex, WorkflowStatus status,
        double fraction = 0d) =>
        new(id, "Album artwork", origin, [.. nodeNames], currentNodeIndex, fraction, 0, 0, null, status);

    private static async Task ExecuteAsync(ReactiveCommand<Unit, Unit> command)
        => await command.Execute().FirstAsync();
}