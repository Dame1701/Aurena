// --------------------------------------------------------------
//  Copyright (c) 2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Album.Plugin.Albums;
using Album.Plugin.Data;
using Album.Plugin.Events;
using Album.Plugin.Search;
using Aurena.Core;
using Aurena.Core.MediaLibrary;
using Aurena.Core.Models;
using Aurena.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using IAlbumRepository = Album.Plugin.Data.Repository.IAlbumRepository;

namespace Album.Plugin.Tests;

// The grid load's read side. The one behaviour pinned here is that an *empty* library still publishes an
// initial batch: the grid tab relies on that batch as its "load settled" signal (to drop its loading gate
// and reset any stale tiles), so a library with no albums must not simply publish nothing.
public sealed class AlbumLibraryQueryServiceTests
{
    private readonly SyncBus _bus = new();
    private readonly IMediaPoolService _pools = Substitute.For<IMediaPoolService>();
    private readonly IAlbumRepository _repository = Substitute.For<IAlbumRepository>();
    private readonly IServiceScopeFactory _scopeFactory = Substitute.For<IServiceScopeFactory>();
    private readonly ISearchService _search = Substitute.For<ISearchService>();

    public AlbumLibraryQueryServiceTests()
    {
        var provider = Substitute.For<IServiceProvider>();
        provider.GetService(typeof(IAlbumRepository)).Returns(_repository);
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
        var added = Assert.IsType<AlbumsAddedEvent>(Assert.Single(_bus.Published));
        Assert.True(added.IsInitialBatch);
        Assert.Empty(added.Albums);
    }

    private AlbumLibraryQueryService NewQueryService() => new(
        _scopeFactory,
        _bus,
        _search,
        _pools,
        new AlbumCache(),
        new ConfigurationBuilder().Build(),
        NullLogger<AlbumLibraryQueryService>.Instance);

    private static async IAsyncEnumerable<Data.Models.Album> EmptyAlbums()
    {
        await Task.CompletedTask;
        yield break;
    }
}
