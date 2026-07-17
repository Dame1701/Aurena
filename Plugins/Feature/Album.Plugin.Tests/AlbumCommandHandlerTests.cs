using Album.Plugin.Albums;
using Album.Plugin.Artwork;
using Album.Plugin.Events;
using Album.Plugin.MediaScan;
using Album.Plugin.Search;
using Aurena.Core;
using Aurena.Core.Events;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Aurena.Infrastructure.Data;
using Aurena.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using AlbumContext = Album.Plugin.Data.Repository.AlbumContext;
using IAlbumRepository = Album.Plugin.Data.Repository.IAlbumRepository;
using Models = Album.Plugin.Data.Models;

namespace Album.Plugin.Tests;

// The repository-backed mutation bodies (delete, rescan), now isolated in AlbumCommandHandler and
// constructible with substituted collaborators — no hosted-service or scan-coordinator machinery. These
// cover the ordering and index/cache bookkeeping the happy-path scan tests never exercise.
public sealed class AlbumCommandHandlerTests : IDisposable
{
    private readonly IArtworkService _artwork = Substitute.For<IArtworkService>();
    private readonly SyncBus _bus = new();
    private readonly AlbumCache _cache;

    private readonly AlbumCommandHandler _handler;
    private readonly IMediaPoolService _pools = Substitute.For<IMediaPoolService>();
    private readonly IAlbumRepository _repository = Substitute.For<IAlbumRepository>();
    private readonly ITrackScanService _scanner = Substitute.For<ITrackScanService>();
    private readonly IServiceScope _scope = Substitute.For<IServiceScope>();
    private readonly IServiceScopeFactory _scopeFactory = Substitute.For<IServiceScopeFactory>();
    private readonly ISearchService _search = Substitute.For<ISearchService>();
    private readonly IAlbumTagWriter _tagWriter = Substitute.For<IAlbumTagWriter>();
    private readonly string _tempRoot = Path.Combine(Path.GetTempPath(), "aurena-cmdhandler-" + Guid.NewGuid());
    private readonly IUnitOfWork<AlbumContext> _unitOfWork = Substitute.For<IUnitOfWork<AlbumContext>>();

    public AlbumCommandHandlerTests()
    {
        var provider = Substitute.For<IServiceProvider>();
        provider.GetService(typeof(IAlbumRepository)).Returns(_repository);
        provider.GetService(typeof(IUnitOfWork<AlbumContext>)).Returns(_unitOfWork);
        _scope.ServiceProvider.Returns(provider);
        _scopeFactory.CreateScope().Returns(_scope);

        _cache = new AlbumCache();

        _handler = new AlbumCommandHandler(
            _scopeFactory, _bus, _artwork, _search, _scanner,
            _tagWriter, _pools, _cache, NullLogger<AlbumCommandHandler>.Instance);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempRoot))
        {
            Directory.Delete(_tempRoot, true);
        }
    }

    [Fact]
    public async Task DeleteAlbum_RemovesFromCacheAndIndex_AndPublishesRemoved()
    {
        // Arrange
        var album = new Models.Album(AlbumId.Generate(), "Doomed")
        {
            MediaPool = new MediaPool()
        };
        _cache.Cache(Models.AlbumSnapshot.From(album));
        var removedTrackIds = new List<TrackId>
        {
            TrackId.Generate(),
            TrackId.Generate()
        };
        _repository.DeleteAlbumAsync(album.Id).Returns(removedTrackIds);
        _pools.Resolve(album.MediaPoolId, album.DirectoryPath).Returns(string.Empty);

        // Act
        await _handler.DeleteAlbumAsync(new DeleteAlbumRequestEvent(album.Id, false));

        // Assert
        Assert.False(_cache.TryGet(album.Id, out _));
        _search.Received(1).RemoveAlbumsFromSearchIndex(Arg.Is<List<AlbumId>>(a => a.Contains(album.Id)));
        _search.Received(1).RemoveTracksFromSearchIndex(
            Arg.Is<IEnumerable<TrackId>>(ids => ids.SequenceEqual(removedTrackIds)));
        Assert.Contains(_bus.Published, e => e is AlbumRemovedEvent removed && removed.Id == album.Id);
    }

    [Fact]
    public async Task DeleteAlbum_AlbumNotInCache_IsNoOp()
    {
        // Arrange — nothing cached
        var unknownId = AlbumId.Generate();

        // Act
        await _handler.DeleteAlbumAsync(new DeleteAlbumRequestEvent(unknownId, true));

        // Assert
        await _repository.DidNotReceive().DeleteAlbumAsync(Arg.Any<AlbumId>());
        Assert.DoesNotContain(_bus.Published, e => e is AlbumRemovedEvent);
    }

    [Fact]
    public async Task DeleteAlbum_WithDeleteFiles_UnresolvedRelativePath_IsNotDeleted()
    {
        // Arrange — Resolve returning a relative path signals resolution failure; the guard must never
        // delete it (a relative path would target the process working directory).
        var album = new Models.Album(AlbumId.Generate(), "Unresolved")
        {
            MediaPool = new MediaPool()
        };
        _cache.Cache(Models.AlbumSnapshot.From(album));
        _repository.DeleteAlbumAsync(album.Id).Returns(new List<TrackId>());
        _pools.Resolve(album.MediaPoolId, album.DirectoryPath).Returns(Path.Combine("relative", "dir"));

        // Act
        await _handler.DeleteAlbumAsync(new DeleteAlbumRequestEvent(album.Id, true));

        // Assert — library removal still happened, but no failed-delete was reported (nothing was attempted)
        Assert.False(_cache.TryGet(album.Id, out _));
        Assert.Contains(_bus.Published, e => e is AlbumRemovedEvent);
        Assert.DoesNotContain(_bus.Published, e => e is AlbumDeleteFailedEvent);
    }

    [Fact]
    public async Task RescanAlbum_ScansBeforePruning_AndReportsRemovedTracks()
    {
        // Arrange — a real on-disk track directory so the scan loop runs; the scan itself is stubbed.
        var poolId = MediaPoolId.Generate();
        var pool = new MediaPool
        {
            Id = poolId,
            RootPath = _tempRoot
        };
        _pools.GetById(poolId).Returns(pool);

        var trackDir = Path.Combine(_tempRoot, "Album");
        Directory.CreateDirectory(trackDir);
        File.WriteAllText(Path.Combine(trackDir, "01.flac"), "audio");

        var resident = new Models.Album(AlbumId.Generate(), "Resident")
        {
            MediaPoolId = poolId,
            DirectoryPath = "Album",
            MediaPool = pool
        };
        _cache.Cache(Models.AlbumSnapshot.From(resident));

        var full = new Models.Album(resident.Id, "Resident")
        {
            MediaPoolId = poolId
        };
        full.Tracks.Add(new Models.AlbumTrack(Path.Combine("Album", "01.flac")));
        _repository.GetAlbumByIdAsync(resident.Id).Returns(full);

        var staleTrackIds = new List<TrackId>
        {
            TrackId.Generate()
        };
        _repository.RemoveStaleTracksAsync(resident.Id, Arg.Any<HashSet<string>>()).Returns(staleTrackIds);

        // Act
        await _handler.RescanAlbumAsync(new RescanAlbumRequestEvent(resident.Id));

        // Assert — scan runs before the stale-track prune, and the removed tracks reach the index + bus
        Received.InOrder(() =>
        {
            _scanner.ScanDirectoryAsync(
                Arg.Any<IAlbumRepository>(), Arg.Any<IUnitOfWork<AlbumContext>>(), pool,
                Arg.Any<string>(), Arg.Any<List<Models.Album>>(), Arg.Any<List<string>>());
            _repository.RemoveStaleTracksAsync(resident.Id, Arg.Any<HashSet<string>>());
        });
        _search.Received(1).RemoveTracksFromSearchIndex(
            Arg.Is<IEnumerable<TrackId>>(ids => ids.SequenceEqual(staleTrackIds)));
        Assert.Contains(_bus.Published,
            e => e is TracksRemovedEvent removed && removed.TrackIds.SequenceEqual(staleTrackIds));
    }
}