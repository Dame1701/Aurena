// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Reactive;
using System.Reactive.Linq;
using Albums.Plugin.Albums;
using Albums.Plugin.Data.Repository;
using Albums.Plugin.Events;
using Aurena.Core;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Aurena.Testing;
using Aurena.UI;
using Aurena.UI.Common;
using Aurena.Workflow.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using ReactiveUI;
using Models = Albums.Plugin.Data.Models;

namespace Albums.Plugin.Tests;

// Deleting an album used to remove its whole folder, taking whatever else lived there — a retro collection's
// tunes, the user's own scans — and leaving the other plugin's library rows pointing at nothing. The tile now
// tells the confirmation what else is in there and carries the user's answer on the request.
public sealed class AlbumDeleteScopeTests
{
    private readonly IFolderContentRemover _folderContentRemover = Substitute.For<IFolderContentRemover>();
    private readonly SyncBus _bus = new();
    private readonly IMediaPoolService _pools = Substitute.For<IMediaPoolService>();
    private readonly IAlbumStoreDouble _repository = Substitute.For<IAlbumStoreDouble>();

    [Fact]
    public async Task Delete_OffersTheConfirmationWhatTheFolderHoldsThatTheAlbumDoesNotOwn()
    {
        var (vm, album, albumDir) = CreateViewModel();
        var report = new FolderContentReport(42, ["Ninja.sid"]);
        _folderContentRemover
            .InspectAsync(albumDir, Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>())
            .Returns(report);

        FolderContentReport? offered = null;
        vm.ConfirmDeleteAlbum = seen =>
        {
            offered = seen;
            return Task.FromResult<DeleteCollectionOptions?>(
                new DeleteCollectionOptions(FileDeletionScope.OwnedFilesOnly));
        };

        await InvokeDeleteAsync(vm);

        Assert.Same(report, offered);

        // The album's own files are what it declares owned — its tracks and the sidecars beside them.
        var owned = (IReadOnlyCollection<string>)_folderContentRemover.ReceivedCalls()
            .Single(c => c.GetMethodInfo().Name == nameof(IFolderContentRemover.InspectAsync))
            .GetArguments()[1]!;
        Assert.Contains(Path.Combine(albumDir, "01 One.wav"), owned);
        Assert.Contains(FileTypes.GetArtworkStorePath(Path.GetDirectoryName(albumDir)!, album.Id), owned);
    }

    [Theory]
    [InlineData(FileDeletionScope.None)]
    [InlineData(FileDeletionScope.OwnedFilesOnly)]
    [InlineData(FileDeletionScope.EntireFolder)]
    public async Task Delete_CarriesTheUsersChoiceOnTheRequest(FileDeletionScope chosen)
    {
        var (vm, album, _) = CreateViewModel();
        vm.ConfirmDeleteAlbum = _ =>
            Task.FromResult<DeleteCollectionOptions?>(new DeleteCollectionOptions(chosen));

        await InvokeDeleteAsync(vm);

        var request = Assert.Single(_bus.Published.OfType<DeleteAlbumRequestEvent>());
        Assert.Equal(album.Id, request.Id);
        Assert.Equal(chosen, request.Scope);
    }

    [Fact]
    public async Task Delete_CancelledConfirmation_PublishesNothing()
    {
        var (vm, _, _) = CreateViewModel();
        vm.ConfirmDeleteAlbum = _ => Task.FromResult<DeleteCollectionOptions?>(null);

        await InvokeDeleteAsync(vm);

        Assert.Empty(_bus.Published.OfType<DeleteAlbumRequestEvent>());
    }

    // Headless (no view to confirm with) must not fall back to a whole-folder delete: that is the very
    // behaviour that destroyed other people's files, and nobody is there to be warned.
    [Fact]
    public async Task Delete_WithoutAConfirmation_AsksOnlyForTheAlbumsOwnFiles()
    {
        var (vm, _, _) = CreateViewModel();

        await InvokeDeleteAsync(vm);

        var request = Assert.Single(_bus.Published.OfType<DeleteAlbumRequestEvent>());
        Assert.Equal(FileDeletionScope.OwnedFilesOnly, request.Scope);
    }

    private (AlbumGridItemViewModel Vm, Models.Album Album, string AlbumDir) CreateViewModel()
    {
        var poolId = MediaPoolId.Generate();
        var poolRoot = Path.Combine(Path.GetTempPath(), $"aurena-deletescope-{Guid.NewGuid():N}");
        var albumDir = Path.Combine(poolRoot, "Rumours");
        _pools.GetById(poolId).Returns(new MediaPool
        {
            Id = poolId,
            RootPath = poolRoot
        });

        var album = new Models.Album(AlbumId.Generate(), "Rumours")
        {
            MediaPoolId = poolId,
            DirectoryPath = "Rumours",
            Tracks =
            {
                new Models.AlbumTrack(Path.Combine("Rumours", "01 One.wav"))
                {
                    MediaPoolId = poolId
                }
            }
        };

        _pools.Resolve(poolId, "Rumours").Returns(albumDir);
        _pools.Resolve(poolId, Path.Combine("Rumours", "01 One.wav")).Returns(Path.Combine(albumDir, "01 One.wav"));
        _repository.GetAlbumByIdReadOnlyAsync(album.Id).Returns(album);

        var provider = Substitute.For<IServiceProvider>();
        provider.GetService(typeof(IAlbumReader)).Returns(_repository);
        provider.GetService(typeof(IAlbumWriter)).Returns(_repository);
        var scope = Substitute.For<IServiceScope>();
        scope.ServiceProvider.Returns(provider);
        var scopeFactory = Substitute.For<IServiceScopeFactory>();
        scopeFactory.CreateScope().Returns(scope);

        var vm = new AlbumGridItemViewModel(
            Substitute.For<IAlbumArtworkCacheService>(), _pools, _bus, [], [], scopeFactory,
            Substitute.For<IWorkflowEngine>(), _folderContentRemover, Models.AlbumSnapshot.From(album));

        return (vm, album, albumDir);
    }

    private static async Task InvokeDeleteAsync(AlbumGridItemViewModel vm) =>
        await ((ReactiveCommand<Unit, Unit>)vm.DeleteAlbumCommand).Execute().FirstAsync();
}
