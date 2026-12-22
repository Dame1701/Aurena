// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Data.Repository;
using Albums.Plugin.Data;
using Albums.Plugin.Events;
using Albums.Plugin.Tracks;
using Aurena.Core;
using Aurena.Infrastructure.Data;
using Aurena.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using AlbumContext = Albums.Plugin.Data.Repository.AlbumContext;
using AlbumRepository = Albums.Plugin.Data.Repository.AlbumRepository;
using AlbumEntity = Albums.Plugin.Data.Models.Album;
using AlbumSnapshot = Albums.Plugin.Data.Models.AlbumSnapshot;
using TrackEntity = Albums.Plugin.Data.Models.AlbumTrack;

namespace Albums.Plugin.Tests;

// AlbumTrackStore.GetHydratedItemAsync is the shared on-demand track hydration: the resident store
// holds track-less summaries (post D-Phase 1), so anything needing tracks (album open, web browse,
// jukebox, Subsonic) must hydrate from the DB on demand and cache the result.
public sealed class AlbumTrackStoreHydrationTests : IDisposable
{
    private readonly SyncBus _bus = new();
    private readonly SqliteConnection _connection;
    private readonly IMediaPoolService _mediaPool = Substitute.For<IMediaPoolService>();
    private readonly ServiceProvider _provider;

    public AlbumTrackStoreHydrationTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:;Foreign Keys=False");
        _connection.Open();

        var services = new ServiceCollection();
        services.AddDbContext<AlbumContext>(o => o.UseSqlite(_connection));
        services.AddAlbumRepository();
        services.AddUnitOfWork<AlbumContext>();
        _provider = services.BuildServiceProvider();

        using var scope = _provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<AlbumContext>().Database.EnsureCreated();
    }

    public void Dispose()
    {
        _provider.Dispose();
        _connection.Dispose();
    }

    [Fact]
    public async Task GetHydratedItemAsync_LoadsTracksFromDb_WhenSummaryIsTrackLess()
    {
        // Arrange
        var summary = await SeedAlbumAndGetSummaryAsync(10);
        var store = CreateStore();
        _bus.Publish(new AlbumGridBatchLoadedEvent([AlbumSnapshot.From(summary)], true, true));

        // Sanity: the resident summary has no tracks.
        Assert.Empty(store.GetItem(summary.CollectionId)!.OrderedTracks);

        // Act
        var hydrated = await store.GetHydratedItemAsync(summary.CollectionId);

        // Assert
        Assert.NotNull(hydrated);
        Assert.Equal(10, hydrated!.OrderedTracks.Count);
    }

    [Fact]
    public async Task GetHydratedItemAsync_UnknownId_ReturnsNull()
    {
        var store = CreateStore();

        Assert.Null(await store.GetHydratedItemAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task GetHydratedItemAsync_CachesResult_SecondCallReturnsSameInstance()
    {
        // Arrange
        var summary = await SeedAlbumAndGetSummaryAsync(5);
        var store = CreateStore();
        _bus.Publish(new AlbumGridBatchLoadedEvent([AlbumSnapshot.From(summary)], true, true));

        // Act
        var first = await store.GetHydratedItemAsync(summary.CollectionId);
        var second = await store.GetHydratedItemAsync(summary.CollectionId);

        // Assert: the second call is served from the hydration cache, not re-queried.
        Assert.Same(first, second);
    }

    [Fact]
    public async Task AlbumUpdated_InvalidatesHydratedCache_NextHydrationReQueries()
    {
        // Arrange
        var summary = await SeedAlbumAndGetSummaryAsync(5);
        var store = CreateStore();
        _bus.Publish(new AlbumGridBatchLoadedEvent([AlbumSnapshot.From(summary)], true, true));
        var first = await store.GetHydratedItemAsync(summary.CollectionId);

        // Act: an update drops the stale hydrated copy.
        _bus.Publish(new AlbumUpdatedEvent(AlbumSnapshot.From(summary)));
        var second = await store.GetHydratedItemAsync(summary.CollectionId);

        // Assert: a fresh instance was hydrated (cache was invalidated), still with the tracks.
        Assert.NotSame(first, second);
        Assert.Equal(5, second!.OrderedTracks.Count);
    }

    [Fact]
    public async Task GetHydratedItemAsync_AlbumUpdatedWhileHydrating_DoesNotCacheTheStaleCopy()
    {
        // Arrange — the update lands after the database read but before the copy would be cached (the
        // media-pool lookup sits in that window).
        var summary = await SeedAlbumAndGetSummaryAsync(5);
        var store = CreateStore();
        _bus.Publish(new AlbumGridBatchLoadedEvent([AlbumSnapshot.From(summary)], true, true));
        var updated = false;
        _mediaPool.GetById(Arg.Any<Aurena.Core.TypedIds.MediaPoolId>()).Returns(_ =>
        {
            if (!updated)
            {
                updated = true;
                _bus.Publish(new AlbumUpdatedEvent(AlbumSnapshot.From(summary)));
            }

            return null;
        });

        // Act
        var duringUpdate = await store.GetHydratedItemAsync(summary.CollectionId);
        var afterUpdate = await store.GetHydratedItemAsync(summary.CollectionId);

        // Assert — the copy read before the update was handed to its caller but not kept, so the next call
        // reads the album again instead of serving it.
        Assert.NotNull(duringUpdate);
        Assert.NotSame(duringUpdate, afterUpdate);
    }

    private AlbumTrackStore CreateStore()
        => new(_bus, _mediaPool, _provider.GetRequiredService<IServiceScopeFactory>());

    // Seeds a full album (with tracks) into the DB and returns a TRACK-LESS summary with the same id,
    // mirroring what the resident store actually holds.
    private async Task<AlbumEntity> SeedAlbumAndGetSummaryAsync(int trackCount)
    {
        var album = new AlbumEntity("Test Album", "Test Artist", 2020);
        for (var i = 1; i <= trackCount; i++)
        {
            album.Tracks.Add(new TrackEntity($"Test Artist/Test Album/{i:D2}.flac")
            {
                AlbumId = album.Id,
                Name = $"Track {i}",
                Index = i,
                DiscNumber = 1
            });
        }

        using var scope = _provider.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IAlbumWriter>().AddOrUpdateAsync(album);
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork<AlbumContext>>().SaveChangesAsync();

        return new AlbumEntity(album.Id, album.Name);
    }
}