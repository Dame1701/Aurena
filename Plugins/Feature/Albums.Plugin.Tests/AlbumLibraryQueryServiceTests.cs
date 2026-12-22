// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Data.Repository;
using Albums.Plugin.Albums;
using Albums.Plugin.Data.Models;
using Albums.Plugin.Events;
using Albums.Plugin.Search;
using Aurena.Core;
using Aurena.Core.MediaLibrary;
using Aurena.Core.Models;
using Aurena.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Albums.Plugin.Tests;

// The grid load's read side. The one behaviour pinned here is that an *empty* library still publishes an
// initial batch: the grid tab relies on that batch as its "load settled" signal (to drop its loading gate
// and reset any stale tiles), so a library with no albums must not simply publish nothing.
public sealed class AlbumLibraryQueryServiceTests
{
    private readonly SyncBus _bus = new();
    private readonly IMediaPoolService _pools = Substitute.For<IMediaPoolService>();
    private readonly IAlbumStoreDouble _repository = Substitute.For<IAlbumStoreDouble>();
    private readonly IServiceScopeFactory _scopeFactory = Substitute.For<IServiceScopeFactory>();
    private readonly IAlbumSearch _search = Substitute.For<IAlbumSearch>();

    public AlbumLibraryQueryServiceTests()
    {
        var provider = Substitute.For<IServiceProvider>();
        provider.GetService(typeof(IAlbumReader)).Returns(_repository);
        provider.GetService(typeof(IAlbumWriter)).Returns(_repository);
        var scope = Substitute.For<IServiceScope>();
        scope.ServiceProvider.Returns(provider);
        _scopeFactory.CreateScope().Returns(scope);
        _pools.GetAllAsync().Returns(new List<MediaPool>());
    }

    [Fact]
    public async Task LoadAsync_EmptyLibrary_PublishesEmptyInitialBatch()
    {
        // Arrange — the repository streams nothing (no albums in the library).
        _repository.GetAllAlbumSummariesAsyncEnumerable(Arg.Any<AlbumSortMode>(), Arg.Any<bool>())
            .Returns(EmptyAlbums());

        // Act
        await NewQueryService().LoadAsync();

        // Assert — one initial batch, empty. Without it the grid tab would never learn the load finished
        // (leaving its loading gate stuck) and an emptied grid would keep its stale tiles.
        var added = Assert.IsType<AlbumGridBatchLoadedEvent>(Assert.Single(_bus.Published));
        Assert.True(added.IsInitialBatch);
        Assert.Empty(added.Albums);
    }

    [Fact]
    public async Task LoadAsync_RepositoryThrowsBeforeFirstBatch_StillPublishesInitialBatch()
    {
        // Arrange
        _repository.GetAllAlbumSummariesAsyncEnumerable(Arg.Any<AlbumSortMode>(), Arg.Any<bool>())
            .Returns(ThrowingAlbums());

        // Act
        await NewQueryService().LoadAsync();

        // Assert
        var added = Assert.IsType<AlbumGridBatchLoadedEvent>(Assert.Single(_bus.Published));
        Assert.True(added.IsInitialBatch);
    }

    private AlbumLibraryQueryService NewQueryService() => new(
        _scopeFactory,
        _bus,
        _search,
        _pools,
        new AlbumCache(),
        new ConfigurationBuilder().Build(),
        NullLogger<AlbumLibraryQueryService>.Instance);

    private static async IAsyncEnumerable<Album> EmptyAlbums()
    {
        await Task.CompletedTask;
        yield break;
    }

    private static async IAsyncEnumerable<Album> ThrowingAlbums()
    {
        await Task.CompletedTask;
        throw new InvalidOperationException("database unavailable");
#pragma warning disable CS0162
        yield break;
#pragma warning restore CS0162
    }
}
