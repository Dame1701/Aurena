// --------------------------------------------------------------
//  Copyright (c) 2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.Immutable;
using System.Reactive;
using System.Reactive.Linq;
using Album.Plugin.Artwork;
using Aurena.Core.Events;
using Aurena.Core.MediaLibrary;
using Aurena.Core.TypedIds;
using Aurena.Workflow.Abstractions;
using NSubstitute;
using ReactiveUI;

namespace Album.Plugin.Tests;

/// <summary>
///     The Album tab's artwork-sweep projection. It watches a stream that reports <b>every</b> workflow, so
///     what it must get right is "which of these is mine": identity comes from the persisted
///     <see cref="WorkflowDefinition.Origin" /> (docs/workflow-engine-plan.md §18) — which, unlike the id the
///     tab holds in memory, survives a restart — and the affordance only lights when the artwork node is the
///     one actually running.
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

        Assert.True(_harness.Vm.ArtworkScanActive);
        Assert.Equal(0.5, _harness.Vm.ArtworkProgress);
    }

    [Fact]
    public void AnotherTabsWorkflowContainingTheArtworkNode_IsIgnored()
    {
        // The library scan will end with the artwork node inside its own chain (§12.4). Asking "does this
        // workflow contain the node" would have the Album tab adopt the whole scan and render its progress as
        // "Fetching artwork…" from the first pool onwards — and its Cancel would stop the scan.
        Publish(
            WorkflowId.Generate(), "Scan", ["scan-pool", ArtworkScanNode.LogicalName], 0, WorkflowStatus.Running);

        Assert.False(_harness.Vm.ArtworkScanActive);
    }

    [Fact]
    public void OwnWorkflowNotAtTheArtworkNode_IsIgnored()
    {
        // Origin is identity, not authority (§18.3): being ours does not make us the artwork stage. The tab
        // lights when the artwork node is *running*, not merely when the workflow belongs to it.
        Publish(
            WorkflowId.Generate(), Origin, ["write-tags", ArtworkScanNode.LogicalName], 0, WorkflowStatus.Running);

        Assert.False(_harness.Vm.ArtworkScanActive);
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

        Assert.True(_harness.Vm.ArtworkScanActive);

        // And the tab has genuinely re-attached: its Cancel acts on the recovered workflow, not on nothing.
        await ExecuteAsync(_harness.Vm.CancelArtworkScanCommand);
        await _harness.Engine.Received(1).CancelAsync(id, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void CatchUpQuery_IgnoresAnotherTabsInFlightWork()
    {
        _harness.Engine.GetActiveAsync(Arg.Any<CancellationToken>())
            .Returns([Snapshot(
                WorkflowId.Generate(), "Scan", ["scan-pool", ArtworkScanNode.LogicalName], 0,
                WorkflowStatus.Queued)]);

        _harness.Activate();

        Assert.False(_harness.Vm.ArtworkScanActive);
    }

    [Fact]
    public void TerminalStatusForTheTrackedSweep_ClearsTheAffordance()
    {
        var id = WorkflowId.Generate();
        Publish(id, Origin, [ArtworkScanNode.LogicalName], 0, WorkflowStatus.Running);

        // Completed reports an index past the last node, so a projection that insisted on the current node
        // being the artwork one would never see this and would stay lit forever.
        Publish(id, Origin, [ArtworkScanNode.LogicalName], 1, WorkflowStatus.Completed);

        Assert.False(_harness.Vm.ArtworkScanActive);
        Assert.Equal(0, _harness.Vm.ArtworkProgress);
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
    public async Task SubmittedSweep_IsAttributedToThisTab()
    {
        await ExecuteAsync(_harness.Vm.ScanArtworkCommand);

        // Without this the workflow is anonymous, and nothing the tab does later can recognise it as its own.
        await _harness.Engine.Received(1).SubmitAsync(
            Arg.Is<WorkflowDefinition>(d => d.Origin == Origin), Arg.Any<CancellationToken>());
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
