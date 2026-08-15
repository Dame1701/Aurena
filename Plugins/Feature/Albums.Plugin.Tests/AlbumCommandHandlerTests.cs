// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Albums.Plugin.Albums;
using Albums.Plugin.Artwork;
using Albums.Plugin.Events;
using Albums.Plugin.MediaScan;
using Albums.Plugin.Search;
using Aurena.Core;
using Aurena.Core.Events;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Aurena.Infrastructure.Data;
using Aurena.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using AlbumContext = Albums.Plugin.Data.Repository.AlbumContext;
using IAlbumRepository = Albums.Plugin.Data.Repository.IAlbumRepository;
using Models = Albums.Plugin.Data.Models;

namespace Albums.Plugin.Tests;

// The repository-backed mutation bodies (delete, rescan), now isolated in AlbumCommandHandler and
// constructible with substituted collaborators — no hosted-service or scan-coordinator machinery. These
// cover the ordering and index/cache bookkeeping the happy-path scan tests never exercise.
public sealed class AlbumCommandHandlerTests : IDisposable
{
    private readonly IArtworkService _artwork = Substitute.For<IArtworkService>();
    private readonly SyncBus _bus = new();
    private readonly AlbumCache _cache;
    private readonly IFileRemover _fileRemover = Substitute.For<IFileRemover>();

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
            _tagWriter, _pools, _fileRemover, _cache, NullLogger<AlbumCommandHandler>.Instance);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempRoot))
        {
            Directory.Delete(_tempRoot, true);
        }
    }

    // A producing workflow (CD rip, import) claims the album row up front (§9.3), so by the time the rip
    // completes the scan finds an EXISTING album and reports nothing as "newly added". Indexing and artwork
    // must still happen — keying them off the scan's new-album list silently skips both, leaving the album
    // unsearchable and coverless.
    [Fact]
    public async Task RipCompleted_IndexesAndFetchesArtwork_ForAnAlbumClaimedUpFront()
    {
        var pool = new MediaPool
        {
            Id = MediaPoolId.Generate(),
            Name = "Test",
            RootPath = _tempRoot
        };
        _pools.GetById(pool.Id).Returns(pool);

        var albumDir = Path.Combine(_tempRoot, "Pink Floyd", "Animals");
        Directory.CreateDirectory(albumDir);

        var claimed = new Models.Album("Animals", "Pink Floyd", 1977)
        {
            MediaPoolId = pool.Id,
            DirectoryPath = "Pink Floyd/Animals"
        };
        // The scan adds nothing — the row already exists — which is exactly the case that used to be skipped.
        _repository.FindAlbumByLocationAsync(pool.Id, Arg.Any<string>()).Returns(claimed);

        await _handler.OnAlbumRipCompletedAsync(new AlbumRipCompletedEvent(albumDir, pool.Id));

        _search.Received().AddAlbumsToSearchIndex(
            Arg.Is<List<Models.AlbumSnapshot>>(a => a.Any(x => x.Id == claimed.Id)));
        await _artwork.Received(1).GetArtwork(
            Arg.Is<Models.Album>(a => a.Id == claimed.Id), Arg.Any<CancellationToken>());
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
    public async Task DeleteAlbum_WithDeleteFiles_RoutesTheFolderThroughTheFileRemover()
    {
        // The file delete must go through IFileRemover (which honours the "move to Trash" preference), not a
        // raw Directory.Delete. A real rooted, existing folder so the safety guard passes and a delete is attempted.
        var albumDir = Path.Combine(_tempRoot, "Rooted Album");
        Directory.CreateDirectory(albumDir);
        var album = new Models.Album(AlbumId.Generate(), "Rooted Album")
        {
            MediaPool = new MediaPool()
        };
        _cache.Cache(Models.AlbumSnapshot.From(album));
        _repository.DeleteAlbumAsync(album.Id).Returns(new List<TrackId>());
        _pools.Resolve(album.MediaPoolId, album.DirectoryPath).Returns(albumDir);

        await _handler.DeleteAlbumAsync(new DeleteAlbumRequestEvent(album.Id, true));

        await _fileRemover.Received(1).RemoveAsync(albumDir);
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
        Assert.Contains(_bus.Published,
            e => e is AlbumRescanCompletedEvent completed && completed.Id == resident.Id);
    }

    // The completion signal exists so the UI can flash the artwork even when the rescan changed nothing — so
    // it must fire on a pure no-op too, where no TracksRemovedEvent (or any other change event) is published.
    [Fact]
    public async Task RescanAlbum_PublishesCompletion_EvenWhenNothingChanged()
    {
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

        // Nothing pruned — the no-op case.
        _repository.RemoveStaleTracksAsync(resident.Id, Arg.Any<HashSet<string>>()).Returns(new List<TrackId>());

        await _handler.RescanAlbumAsync(new RescanAlbumRequestEvent(resident.Id));

        Assert.Contains(_bus.Published,
            e => e is AlbumRescanCompletedEvent completed && completed.Id == resident.Id);
        Assert.DoesNotContain(_bus.Published, e => e is TracksRemovedEvent);
    }
}