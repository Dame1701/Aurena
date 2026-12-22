// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using System.Text.Json;
using Albums.Plugin.Artwork;
using Aurena.Core.TypedIds;
using Aurena.Workflow.Abstractions;
using NSubstitute;

namespace Albums.Plugin.Tests;

// ArtworkScanNode wraps the library-wide artwork sweep (IArtworkService.RetrieveAllArtwork) as a recoverable
// workflow node — the home the artwork scan moved into so the Album tab no longer owns a detached Task.Run and
// a mutable CancellationTokenSource (the F1 race). These pin that it drives the sweep with progress wired, and
// surfaces cancellation (which the executor maps to a Cancelled outcome) rather than a false Succeeded.
public sealed class ArtworkScanNodeTests
{
    private readonly IArtworkService _artwork = Substitute.For<IArtworkService>();

    private ArtworkScanNode CreateBoundNode(ArtworkScanNodeParameters? parameters = null)
    {
        var node = new ArtworkScanNode(_artwork);
        ((IParameterisedWorkflowNode)node).BindParameters(
            JsonSerializer.Serialize(parameters ?? new ArtworkScanNodeParameters()));
        return node;
    }

    [Fact]
    public async Task StartAsync_DrivesTheSweep_WithProgressWired_AndSucceeds()
    {
        // Act
        var outcome = await CreateBoundNode().StartAsync(
            Substitute.For<IWorkflowNodeContext>(), CancellationToken.None);

        // Assert — the sweep ran once, with a progress sink wired so the Workflows tab gets per-album ticks.
        Assert.Equal(WorkflowOutcome.Succeeded, outcome);
        await _artwork.Received(1).RetrieveAllArtwork(
            Arg.Any<ImmutableArray<MediaPoolId>>(),
            Arg.Is<IProgress<ArtworkScanProgress>?>(p => p != null), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task StartAsync_ScopesTheSweep_ToTheParametersPools()
    {
        // A partial library scan passes only the pools it walked; the node must forward that filter so the
        // sweep never fetches art for pools this run never scanned.
        var pools = ImmutableArray.Create(MediaPoolId.Generate(), MediaPoolId.Generate());

        await CreateBoundNode(new ArtworkScanNodeParameters(pools)).StartAsync(
            Substitute.For<IWorkflowNodeContext>(), CancellationToken.None);

        await _artwork.Received(1).RetrieveAllArtwork(
            Arg.Is<ImmutableArray<MediaPoolId>>(ids => ids.SequenceEqual(pools)),
            Arg.Any<IProgress<ArtworkScanProgress>?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task StartAsync_WhenCancelled_SurfacesCancellation_RatherThanSucceeding()
    {
        // RetrieveAllArtwork breaks its loop and returns (rather than throwing) on cancellation, so the node
        // must itself surface the cancellation — the executor maps the OperationCanceledException to a
        // Cancelled outcome — instead of reporting a false Succeeded.
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            CreateBoundNode().StartAsync(Substitute.For<IWorkflowNodeContext>(), cts.Token));
    }
}