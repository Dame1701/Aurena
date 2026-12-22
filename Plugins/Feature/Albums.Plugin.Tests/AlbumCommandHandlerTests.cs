// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Data.Repository;
using System.Collections.Immutable;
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

    // What the album owns is this plugin's knowledge, so these pin the handoff: the paths and the user's
    // scope the handler passes on. What the remover then does with them (keep the folder's other occupants,
    // prune what empties) is pinned on the real implementation in FolderContentRemoverTests.
    private readonly IFolderContentRemover _folderContentRemover = Substitute.For<IFolderContentRemover>();

    private readonly AlbumCommandHandler _handler;
    private readonly IMediaPoolService _pools = Substitute.For<IMediaPoolService>();
    private readonly IAlbumStoreDouble _repository = Substitute.For<IAlbumStoreDouble>();
    private readonly ITrackScanService _scanner = Substitute.For<ITrackScanService>();
    private readonly IServiceScope _scope = Substitute.For<IServiceScope>();
    private readonly IServiceScopeFactory _scopeFactory = Substitute.For<IServiceScopeFactory>();
    private readonly IAlbumSearchIndex _search = Substitute.For<IAlbumSearchIndex>();
    private readonly string _tempRoot = Path.Combine(Path.GetTempPath(), "aurena-cmdhandler-" + Guid.NewGuid());
    private readonly IUnitOfWork<AlbumContext> _unitOfWork = Substitute.For<IUnitOfWork<AlbumContext>>();

    public AlbumCommandHandlerTests()
    {
        var provider = Substitute.For<IServiceProvider>();
        provider.GetService(typeof(IAlbumReader)).Returns(_repository);
        provider.GetService(typeof(IAlbumWriter)).Returns(_repository);
        provider.GetService(typeof(IUnitOfWork<AlbumContext>)).Returns(_unitOfWork);
        _scope.ServiceProvider.Returns(provider);
        _scopeFactory.CreateScope().Returns(_scope);

        _cache = new AlbumCache();

        _handler = new AlbumCommandHandler(
            _scopeFactory, _bus, _artwork, _search, _scanner,
            _pools, _folderContentRemover, _cache, NullLogger<AlbumCommandHandler>.Instance);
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
        _repository.FindAlbumByLocationReadOnlyAsync(pool.Id, Arg.Any<string>()).Returns(claimed);

        await _handler.OnAlbumRipCompletedAsync(new AlbumRipCompletedEvent(albumDir, pool.Id));

        _search.Received().AddAlbumsToSearchIndex(
            Arg.Is<List<Models.AlbumSnapshot>>(a => a.Any(x => x.Id == claimed.Id)));
        await _artwork.Received(1).GetArtwork(
            Arg.Is<Models.Album>(a => a.Id == claimed.Id), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task DeleteAlbum_PublishesAlbumAndTracksRemoved()
    {
        // Arrange
        var album = new Models.Album(AlbumId.Generate(), "Doomed")
        {
            MediaPool = new MediaPool()
        };
        _cache.Upsert(Models.AlbumSnapshot.From(album));
        var removedTrackIds = new List<TrackId>
        {
            TrackId.Generate(),
            TrackId.Generate()
        };
        _repository.DeleteAlbumAsync(album.Id).Returns(removedTrackIds);
        _pools.Resolve(album.MediaPoolId, album.DirectoryPath).Returns(string.Empty);

        // Act
        await _handler.DeleteAlbumAsync(new DeleteAlbumRequestEvent(album.Id, FileDeletionScope.None));

        // Assert — the lane's OnAlbumRemoved / OnTracksRemoved handlers do the cache and index work.
        Assert.Contains(_bus.Published, e => e is AlbumRemovedEvent removed && removed.Id == album.Id);
        Assert.Contains(_bus.Published,
            e => e is TracksRemovedEvent removed && removed.TrackIds.SequenceEqual(removedTrackIds));
    }

    [Fact]
    public void OnAlbumRemoved_DropsTheAlbumFromCacheAndIndex()
    {
        // Arrange
        var album = new Models.Album(AlbumId.Generate(), "Doomed") { MediaPool = new MediaPool() };
        _cache.Upsert(Models.AlbumSnapshot.From(album));

        // Act
        _handler.OnAlbumRemoved(new AlbumRemovedEvent(album.Id));

        // Assert
        Assert.False(_cache.TryGet(album.Id, out _));
        _search.Received(1).RemoveAlbumsFromSearchIndex(Arg.Is<List<AlbumId>>(a => a.Contains(album.Id)));
    }

    [Fact]
    public void OnTracksRemoved_DropsTheTracksFromTheIndex()
    {
        // Arrange
        var trackIds = ImmutableArray.Create(TrackId.Generate(), TrackId.Generate());

        // Act
        _handler.OnTracksRemoved(new TracksRemovedEvent(trackIds));

        // Assert
        _search.Received(1).RemoveTracksFromSearchIndex(
            Arg.Is<IEnumerable<TrackId>>(ids => ids.SequenceEqual(trackIds)));
    }

    [Fact]
    public async Task DeleteAlbum_AlbumNotInCache_IsNoOp()
    {
        // Arrange — nothing cached
        var unknownId = AlbumId.Generate();

        // Act
        await _handler.DeleteAlbumAsync(new DeleteAlbumRequestEvent(unknownId, FileDeletionScope.EntireFolder));

        // Assert
        await _repository.DidNotReceive().DeleteAlbumAsync(Arg.Any<AlbumId>());
        Assert.DoesNotContain(_bus.Published, e => e is AlbumRemovedEvent);
    }

    [Fact]
    public async Task DeleteAlbum_UnresolvedRelativePath_IsNotDeleted()
    {
        // Arrange — Resolve returning a relative path signals resolution failure; the guard must never
        // delete it (a relative path would target the process working directory).
        var album = new Models.Album(AlbumId.Generate(), "Unresolved")
        {
            MediaPool = new MediaPool()
        };
        _cache.Upsert(Models.AlbumSnapshot.From(album));
        _repository.DeleteAlbumAsync(album.Id).Returns(new List<TrackId>());
        _pools.Resolve(album.MediaPoolId, album.DirectoryPath).Returns(Path.Combine("relative", "dir"));

        // Act
        await _handler.DeleteAlbumAsync(new DeleteAlbumRequestEvent(album.Id, FileDeletionScope.EntireFolder));

        // Assert — library removal still happened, but no failed-delete was reported (nothing was attempted)
        Assert.Contains(_bus.Published, e => e is AlbumRemovedEvent);
        Assert.DoesNotContain(_bus.Published, e => e is AlbumDeleteFailedEvent);
    }

    // The reported bug: an album sharing its folder with files that are not its own — a few wavs among a pile
    // of retro tunes — took the whole folder with it, destroying the other plugin's media and leaving its
    // library rows pointing at nothing. The album now names what it owns and the user's scope decides the rest.
    [Fact]
    public async Task DeleteAlbum_OwnedFilesOnly_HandsOverEveryFileTheAlbumOwns_AndTheUsersScope()
    {
        var (album, albumDir) = ArrangeAlbumOnDisk("Mixed Folder", "01 One.wav");

        await _handler.DeleteAlbumAsync(new DeleteAlbumRequestEvent(album.Id, FileDeletionScope.OwnedFilesOnly));

        var owned = await CapturedOwnedPathsAsync(albumDir, FileDeletionScope.OwnedFilesOnly);
        Assert.Contains(Path.Combine(albumDir, "01 One.wav"), owned);
        Assert.Contains(Path.Combine(albumDir, FileTypes.MetadataStoreName, "01 One.wav.json"), owned);
        Assert.Contains(Path.Combine(albumDir, FileTypes.MetadataStoreName, "album.json"), owned);
        Assert.Contains(FileTypes.CreateArtworkFilename(albumDir), owned);

        // The cover the grid draws lives in the pool's artwork store, outside the album's folder — a folder
        // delete never reached it, so every deleted album used to leak its artwork there for good.
        Assert.Contains(FileTypes.GetArtworkStorePath(_tempRoot, album.Id), owned);
    }

    [Fact]
    public async Task DeleteAlbum_EntireFolder_PassesThatScopeStraightThrough()
    {
        var (album, albumDir) = ArrangeAlbumOnDisk("Doomed Folder", "01 One.wav");

        await _handler.DeleteAlbumAsync(new DeleteAlbumRequestEvent(album.Id, FileDeletionScope.EntireFolder));

        await CapturedOwnedPathsAsync(albumDir, FileDeletionScope.EntireFolder);
    }

    [Fact]
    public async Task DeleteAlbum_WithoutFileDeletion_NeverTouchesDisk()
    {
        var (album, _) = ArrangeAlbumOnDisk("Library Only", "01 One.wav");

        await _handler.DeleteAlbumAsync(new DeleteAlbumRequestEvent(album.Id, FileDeletionScope.None));

        await _folderContentRemover.DidNotReceiveWithAnyArgs()
            .RemoveAsync(default!, default!, default, default!);
        Assert.Contains(_bus.Published, e => e is AlbumRemovedEvent);
    }

    // The one call the handler should have made, with the folder, scope and pool root it should have named,
    // returning the owned paths it declared so a test can say what had to be in them.
    private async Task<IReadOnlyCollection<string>> CapturedOwnedPathsAsync(
        string albumDir, FileDeletionScope scope)
    {
        await _folderContentRemover.Received(1).RemoveAsync(
            albumDir,
            Arg.Any<IReadOnlyCollection<string>>(),
            scope,
            _tempRoot,
            Arg.Any<CancellationToken>());

        return (IReadOnlyCollection<string>)_folderContentRemover.ReceivedCalls()
            .Single(c => c.GetMethodInfo().Name == nameof(IFolderContentRemover.RemoveAsync))
            .GetArguments()[1]!;
    }

    // An album on disk with one track, cached (track-less, as the grid holds it) and loadable with its
    // tracks — the shape the delete reads to work out what the album owns.
    private (Models.Album Album, string AlbumDir) ArrangeAlbumOnDisk(string folderName, string trackFileName)
    {
        var poolId = MediaPoolId.Generate();
        var pool = new MediaPool
        {
            Id = poolId,
            RootPath = _tempRoot
        };
        _pools.GetById(poolId).Returns(pool);

        var albumDir = Path.Combine(_tempRoot, folderName);
        Directory.CreateDirectory(albumDir);
        var relativeTrackPath = Path.Combine(folderName, trackFileName);

        var album = new Models.Album(AlbumId.Generate(), folderName)
        {
            MediaPoolId = poolId,
            MediaPool = pool,
            DirectoryPath = folderName,
            Tracks =
            {
                new Models.AlbumTrack(relativeTrackPath)
                {
                    MediaPoolId = poolId
                }
            }
        };

        _pools.Resolve(poolId, folderName).Returns(albumDir);
        _pools.Resolve(poolId, relativeTrackPath).Returns(Path.Combine(albumDir, trackFileName));
        _cache.Upsert(Models.AlbumSnapshot.From(album));
        _repository.GetAlbumByIdReadOnlyAsync(album.Id).Returns(album);
        _repository.DeleteAlbumAsync(album.Id).Returns(new List<TrackId>());
        return (album, albumDir);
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
        _cache.Upsert(Models.AlbumSnapshot.From(resident));

        var full = new Models.Album(resident.Id, "Resident")
        {
            MediaPoolId = poolId
        };
        full.Tracks.Add(new Models.AlbumTrack(Path.Combine("Album", "01.flac")));
        _repository.GetAlbumByIdReadOnlyAsync(resident.Id).Returns(full);

        var staleTrackIds = new List<TrackId>
        {
            TrackId.Generate()
        };
        _repository.RemoveStaleTracksAsync(resident.Id, Arg.Any<HashSet<string>>()).Returns(staleTrackIds);

        // Act
        await _handler.RescanAlbumAsync(new RescanAlbumRequestEvent(resident.Id));

        // Assert — scan runs before the stale-track prune, and the removed tracks are announced
        Received.InOrder(() =>
        {
            _scanner.ScanDirectoryAsync(
                Arg.Any<IAlbumWriter>(), Arg.Any<IUnitOfWork<AlbumContext>>(), pool,
                Arg.Any<string>(), Arg.Any<List<Models.Album>>(), Arg.Any<List<string>>());
            _repository.RemoveStaleTracksAsync(resident.Id, Arg.Any<HashSet<string>>());
        });
        Assert.Contains(_bus.Published,
            e => e is TracksRemovedEvent removed && removed.TrackIds.SequenceEqual(staleTrackIds));
        Assert.Contains(_bus.Published,
            e => e is AlbumRescanCompletedEvent completed && completed.Id == resident.Id);
    }

    // The folders a rescan walks were derived only from the tracks the album still has, so an album whose
    // files were all deleted — and pruned down to nothing by the previous rescan — had no folder left to walk.
    // Putting the files back and rescanning did nothing, for ever: the album could never recover.
    [Fact]
    public async Task RescanAlbum_WithEveryTrackPruned_StillWalksItsOwnFolder()
    {
        // Arrange — the files are back on disk, but the album was emptied by an earlier rescan
        var poolId = MediaPoolId.Generate();
        var pool = new MediaPool
        {
            Id = poolId,
            RootPath = _tempRoot
        };
        _pools.GetById(poolId).Returns(pool);

        var albumDir = Path.Combine(_tempRoot, "Emptied");
        Directory.CreateDirectory(albumDir);
        File.WriteAllText(Path.Combine(albumDir, "01.flac"), "audio");

        var resident = new Models.Album(AlbumId.Generate(), "Emptied")
        {
            MediaPoolId = poolId,
            DirectoryPath = "Emptied",
            MediaPool = pool
        };
        _cache.Upsert(Models.AlbumSnapshot.From(resident));

        var emptied = new Models.Album(resident.Id, "Emptied")
        {
            MediaPoolId = poolId,
            DirectoryPath = "Emptied"
        };
        _repository.GetAlbumByIdReadOnlyAsync(resident.Id).Returns(emptied);

        // Act
        await _handler.RescanAlbumAsync(new RescanAlbumRequestEvent(resident.Id));

        // Assert
        await _scanner.Received(1).ScanDirectoryAsync(
            Arg.Any<IAlbumWriter>(), Arg.Any<IUnitOfWork<AlbumContext>>(), pool,
            albumDir, Arg.Any<List<Models.Album>>(), Arg.Any<List<string>>());
    }

    // TracksRemovedEvent carries track ids and no album, so nothing holding this album by identity — the
    // hydration cache, the open track list — learns from it that its track set shrank. Deleting files from an
    // album folder and rescanning left both showing tracks whose files were gone, until Aurena was restarted.
    // The scanner announces the additions half of a rescan with AlbumUpdatedEvent; the prune is the other half.
    [Fact]
    public async Task RescanAlbum_ThatPrunedTracks_AnnouncesTheAlbumChanged()
    {
        // Arrange — a real on-disk track directory so the scan loop runs; the scan itself is stubbed.
        var poolId = MediaPoolId.Generate();
        var pool = new MediaPool
        {
            Id = poolId,
            RootPath = _tempRoot
        };
        _pools.GetById(poolId).Returns(pool);

        var trackDir = Path.Combine(_tempRoot, "Pruned");
        Directory.CreateDirectory(trackDir);
        File.WriteAllText(Path.Combine(trackDir, "01.flac"), "audio");

        var resident = new Models.Album(AlbumId.Generate(), "Pruned")
        {
            MediaPoolId = poolId,
            DirectoryPath = "Pruned",
            MediaPool = pool
        };
        _cache.Upsert(Models.AlbumSnapshot.From(resident));

        var full = new Models.Album(resident.Id, "Pruned")
        {
            MediaPoolId = poolId
        };
        full.Tracks.Add(new Models.AlbumTrack(Path.Combine("Pruned", "01.flac")));
        _repository.GetAlbumByIdReadOnlyAsync(resident.Id).Returns(full);
        _repository.RemoveStaleTracksAsync(resident.Id, Arg.Any<HashSet<string>>())
            .Returns([TrackId.Generate()]);

        // Act
        await _handler.RescanAlbumAsync(new RescanAlbumRequestEvent(resident.Id));

        // Assert
        Assert.Contains(_bus.Published,
            e => e is AlbumUpdatedEvent updated && updated.Album.CollectionId == resident.CollectionId);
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
        _cache.Upsert(Models.AlbumSnapshot.From(resident));

        var full = new Models.Album(resident.Id, "Resident")
        {
            MediaPoolId = poolId
        };
        full.Tracks.Add(new Models.AlbumTrack(Path.Combine("Album", "01.flac")));
        _repository.GetAlbumByIdReadOnlyAsync(resident.Id).Returns(full);

        // Nothing pruned — the no-op case.
        _repository.RemoveStaleTracksAsync(resident.Id, Arg.Any<HashSet<string>>()).Returns(new List<TrackId>());

        await _handler.RescanAlbumAsync(new RescanAlbumRequestEvent(resident.Id));

        Assert.Contains(_bus.Published,
            e => e is AlbumRescanCompletedEvent completed && completed.Id == resident.Id);
        Assert.DoesNotContain(_bus.Published, e => e is TracksRemovedEvent);
    }
}