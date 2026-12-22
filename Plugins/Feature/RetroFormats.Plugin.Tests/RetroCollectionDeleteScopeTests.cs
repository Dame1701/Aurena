// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using System.Reactive;
using System.Reactive.Linq;
using Aurena.Core;
using Aurena.Core.Abstractions;
using Aurena.Core.Platforms;
using Aurena.Core.TypedIds;
using Aurena.Testing;
using Aurena.UI.Common;
using Aurena.Workflow.Abstractions;
using NSubstitute;
using ReactiveUI;
using RetroFormats.Plugin.Data.Models;
using RetroFormats.Plugin.Events;
using RetroFormats.Plugin.Library;

namespace RetroFormats.Plugin.Tests;

// Deleting a collection used to remove its whole folder, taking whatever else lived there — an album's own
// tracks sharing the folder, the user's own files — and leaving the other plugin's library rows pointing at
// nothing. The tile now tells the confirmation what else is in there and carries the user's answer.
public sealed class RetroCollectionDeleteScopeTests
{
    private readonly SyncBus _bus = new();
    private readonly IFolderContentRemover _folderContentRemover = Substitute.For<IFolderContentRemover>();
    private readonly IMediaPoolService _pools = Substitute.For<IMediaPoolService>();

    [Fact]
    public async Task Delete_OffersTheConfirmationWhatTheFolderHoldsThatTheCollectionDoesNotOwn()
    {
        var (vm, _) = CreateViewModel();
        var report = new FolderContentReport(3, ["01 One.wav"]);
        _folderContentRemover
            .InspectAsync(Arg.Any<string>(), Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>())
            .Returns(report);

        FolderContentReport? offered = null;
        vm.ConfirmDelete = seen =>
        {
            offered = seen;
            return Task.FromResult<DeleteCollectionOptions?>(
                new DeleteCollectionOptions(FileDeletionScope.OwnedFilesOnly));
        };

        await InvokeDeleteAsync(vm);

        Assert.Same(report, offered);
    }

    // Several subsongs share one module file, so the same path must not be offered (or deleted) twice.
    [Fact]
    public async Task Delete_DeclaresEachModuleFileOnce_HoweverManySubsongsShareIt()
    {
        var (vm, poolRoot) = CreateViewModel();
        vm.ConfirmDelete = _ => Task.FromResult<DeleteCollectionOptions?>(
            new DeleteCollectionOptions(FileDeletionScope.OwnedFilesOnly));

        await InvokeDeleteAsync(vm);

        var owned = (IReadOnlyCollection<string>)_folderContentRemover.ReceivedCalls()
            .Single(c => c.GetMethodInfo().Name == nameof(IFolderContentRemover.InspectAsync))
            .GetArguments()[1]!;
        Assert.Equal([Path.Combine(poolRoot, "C64", "Ninja.sid")], owned);
    }

    [Theory]
    [InlineData(FileDeletionScope.None)]
    [InlineData(FileDeletionScope.OwnedFilesOnly)]
    [InlineData(FileDeletionScope.EntireFolder)]
    public async Task Delete_CarriesTheUsersChoiceOnTheRequest(FileDeletionScope chosen)
    {
        var (vm, _) = CreateViewModel();
        vm.ConfirmDelete = _ => Task.FromResult<DeleteCollectionOptions?>(new DeleteCollectionOptions(chosen));

        await InvokeDeleteAsync(vm);

        var request = Assert.Single(_bus.Published.OfType<DeleteCollectionRequestEvent>());
        Assert.Equal(chosen, request.Scope);
    }

    // Headless (no view to confirm with) must not fall back to a whole-folder delete: that is the very
    // behaviour that destroyed other people's files, and nobody is there to be warned.
    [Fact]
    public async Task Delete_WithoutAConfirmation_AsksOnlyForTheCollectionsOwnFiles()
    {
        var (vm, _) = CreateViewModel();

        await InvokeDeleteAsync(vm);

        var request = Assert.Single(_bus.Published.OfType<DeleteCollectionRequestEvent>());
        Assert.Equal(FileDeletionScope.OwnedFilesOnly, request.Scope);
    }

    private (RetroCollectionViewModel Vm, string PoolRoot) CreateViewModel()
    {
        var poolId = MediaPoolId.Generate();
        var poolRoot = Path.Combine(Path.GetTempPath(), $"aurena-retrodelete-{Guid.NewGuid():N}");
        var modulePath = Path.Combine("C64", "Ninja.sid");
        var collectionId = RetroCollectionId.Generate();

        // Two subsongs of the one file — the shape that must de-duplicate to a single owned path.
        var collection = new RetroCollection
        {
            Id = collectionId,
            Name = "C64 Classics",
            DirectoryPath = "C64",
            MediaPoolId = poolId,
            Tracks =
            [
                new RetroTrack(modulePath)
                {
                    MediaPoolId = poolId,
                    SubsongIndex = 0
                },
                new RetroTrack(modulePath)
                {
                    MediaPoolId = poolId,
                    SubsongIndex = 1
                }
            ]
        };

        _pools.Resolve(poolId, "C64").Returns(Path.Combine(poolRoot, "C64"));
        _pools.ResolvePath(Arg.Any<ITrack>()).Returns(Path.Combine(poolRoot, modulePath));

        var summary = new RetroCollectionSummary(
            collectionId, "C64 Classics", null, null, null, "C64", poolId, 2,
            ImmutableArray<ComputerPlatform>.Empty, ImmutableArray<string>.Empty);

        var vm = new RetroCollectionViewModel(
            summary, [],
            _ => Task.FromResult<RetroTrackCollection?>(new RetroTrackCollection
            {
                SourceCollection = collection
            }),
            _pools, _bus, Substitute.For<IWorkflowEngine>(), _folderContentRemover);

        return (vm, poolRoot);
    }

    private static async Task InvokeDeleteAsync(RetroCollectionViewModel vm) =>
        await ((ReactiveCommand<Unit, Unit>)vm.DeleteCommand).Execute().FirstAsync();
}
