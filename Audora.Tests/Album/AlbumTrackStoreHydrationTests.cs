using Album.Plugin.Events;
using Album.Plugin.Tracks;
using Audora.Core;
using Audora.Core.Abstractions;
using Audora.Core.TypedIds;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using AlbumContext = Album.Plugin.Data.Repository.AlbumContext;
using AlbumRepository = Album.Plugin.Data.Repository.AlbumRepository;
using IAlbumRepository = Album.Plugin.Data.Repository.IAlbumRepository;
using AlbumEntity = Album.Plugin.Data.Models.Album;
using TrackEntity = Album.Plugin.Data.Models.AlbumTrack;

namespace Audora.Tests.Album;

// AlbumTrackStore.GetHydratedItemAsync is the shared on-demand track hydration: the resident store
// holds track-less summaries (post D-Phase 1), so anything needing tracks (album open, web browse,
// jukebox, Subsonic) must hydrate from the DB on demand and cache the result.
public sealed class AlbumTrackStoreHydrationTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly SyncBus _bus = new();
    private readonly IMediaPoolService _mediaPool = Substitute.For<IMediaPoolService>();
    private readonly ServiceProvider _provider;

    public AlbumTrackStoreHydrationTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:;Foreign Keys=False");
        _connection.Open();

        var services = new ServiceCollection();
        services.AddDbContext<AlbumContext>(o => o.UseSqlite(_connection));
        services.AddScoped<IAlbumRepository, AlbumRepository>();
        _provider = services.BuildServiceProvider();

        using var scope = _provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<AlbumContext>().Database.EnsureCreated();
    }

    public void Dispose()
    {
        _provider.Dispose();
        _connection.Dispose();
    }

    private AlbumTrackStore CreateStore()
    {
        return new AlbumTrackStore(_bus, _mediaPool, _provider.GetRequiredService<IServiceScopeFactory>());
    }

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
        await scope.ServiceProvider.GetRequiredService<IAlbumRepository>().AddOrUpdateAsync(album);

        return new AlbumEntity(album.Id, album.Name);
    }

    [Fact]
    public async Task GetHydratedItemAsync_LoadsTracksFromDb_WhenSummaryIsTrackLess()
    {
        // Arrange
        var summary = await SeedAlbumAndGetSummaryAsync(10);
        var store = CreateStore();
        _bus.Publish(new AlbumsAddedEvent([summary], PreSorted: true, IsInitialBatch: true));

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
        _bus.Publish(new AlbumsAddedEvent([summary], PreSorted: true, IsInitialBatch: true));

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
        _bus.Publish(new AlbumsAddedEvent([summary], PreSorted: true, IsInitialBatch: true));
        var first = await store.GetHydratedItemAsync(summary.CollectionId);

        // Act: an update drops the stale hydrated copy.
        _bus.Publish(new AlbumUpdatedEvent(summary));
        var second = await store.GetHydratedItemAsync(summary.CollectionId);

        // Assert: a fresh instance was hydrated (cache was invalidated), still with the tracks.
        Assert.NotSame(first, second);
        Assert.Equal(5, second!.OrderedTracks.Count);
    }

    [Fact]
    public async Task ResolveTrackFilePath_ResolvesTrackFromHydratedAlbum()
    {
        // Arrange
        var summary = await SeedAlbumAndGetSummaryAsync(3);
        var store = CreateStore();
        _bus.Publish(new AlbumsAddedEvent([summary], PreSorted: true, IsInitialBatch: true));

        var hydrated = await store.GetHydratedItemAsync(summary.CollectionId);
        var track = (TrackEntity)hydrated!.OrderedTracks[0];
        _mediaPool.ResolvePath(Arg.Any<ITrack>()).Returns("/resolved/path.flac");

        // Act
        var path = store.ResolveTrackFilePath(track.Id);

        // Assert: the trackId index built during hydration lets us resolve the path.
        Assert.Equal("/resolved/path.flac", path);
    }
}
