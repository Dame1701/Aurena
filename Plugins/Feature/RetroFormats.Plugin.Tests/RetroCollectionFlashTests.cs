// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using Aurena.Core;
using Aurena.Core.MessageBus;
using Aurena.Core.TypedIds;
using Aurena.Workflow.Abstractions;
using NSubstitute;
using RetroFormats.Plugin.Data.Models;
using RetroFormats.Plugin.Library;

namespace RetroFormats.Plugin.Tests;

// The artwork flash a finished per-collection loudness analysis triggers, mirroring the album tile: the tile
// and the open header each bump a monotonic token their ArtworkFlash overlay animates on. The token is what
// makes consecutive runs each replay — a bool would latch after the first.
public sealed class RetroCollectionFlashTests
{
    [Fact]
    public void FlashArtwork_bumpsTheTokenOnceEachTime()
    {
        var vm = CreateViewModel();

        Assert.Equal(0, vm.FlashToken);

        vm.FlashArtwork();
        Assert.Equal(1, vm.FlashToken);

        // A second analysis of the same collection must flash again rather than latch.
        vm.FlashArtwork();
        Assert.Equal(2, vm.FlashToken);
    }

    private static RetroCollectionViewModel CreateViewModel() =>
        new(
            new RetroCollectionSummary(
                RetroCollectionId.Generate(), "C64 Classics", null, null, null, "C64", MediaPoolId.Generate(),
                3, ImmutableArray<Aurena.Core.Platforms.ComputerPlatform>.Empty, ImmutableArray<string>.Empty),
            [],
            _ => Task.FromResult<RetroTrackCollection?>(null),
            Substitute.For<IMediaPoolService>(),
            Substitute.For<IMemoryMessageBus>(),
            Substitute.For<IWorkflowEngine>(),
            Substitute.For<IFolderContentRemover>());
}
