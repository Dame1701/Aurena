// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Albums;
using Aurena.UI;
using Aurena.Core;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Aurena.Workflow.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Models = Albums.Plugin.Data.Models;

namespace Albums.Plugin.Tests;

// The tile drops its placeholder backing when it has artwork, so HasArtwork has to mean a cover file exists
// -- not merely that the album's pool resolved, which is true for every album in a mounted pool.
public sealed class AlbumGridItemArtworkTests : IDisposable
{
    private readonly Models.AlbumSnapshot _album;
    private readonly string _root;
    private readonly IMediaPoolService _pools = Substitute.For<IMediaPoolService>();

    public AlbumGridItemArtworkTests()
    {
        _root = Path.Combine(Path.GetTempPath(), $"aurena-gridart-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_root);

        var poolId = MediaPoolId.Generate();
        _pools.GetById(poolId).Returns(new MediaPool { Id = poolId, Name = "Main", RootPath = _root });
        _album = Models.AlbumSnapshot.From(new Models.Album(AlbumId.Generate(), "Rumours") { MediaPoolId = poolId });
    }

    public void Dispose()
    {
        Directory.Delete(_root, true);
    }

    [Fact]
    public void HasArtwork_PoolResolvesButNoCoverFile_IsFalse()
    {
        // Arrange
        var vm = CreateViewModel();

        // Act
        var hasArtwork = vm.HasArtwork;

        // Assert
        Assert.False(hasArtwork);
    }

    [Fact]
    public void HasArtwork_AfterCoverFileLandsAndArtworkUpdated_IsTrue()
    {
        // Arrange
        var vm = CreateViewModel();
        Assert.NotNull(vm.ArtworkPath);
        Directory.CreateDirectory(Path.GetDirectoryName(vm.ArtworkPath)!);
        File.WriteAllText(vm.ArtworkPath, "cover");

        // Act
        vm.ArtworkUpdated();

        // Assert
        Assert.True(vm.HasArtwork);
    }

    private AlbumGridItemViewModel CreateViewModel() =>
        new(
            Substitute.For<IAlbumArtworkCacheService>(),
            _pools,
            Substitute.For<IMemoryMessageBus>(),
            [],
            [],
            Substitute.For<IServiceScopeFactory>(),
            Substitute.For<IWorkflowEngine>(),
            Substitute.For<IFolderContentRemover>(),
            _album);
}
