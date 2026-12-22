// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Data.Repository;
using Albums.Plugin.Albums;
using Albums.Plugin.Artwork;
using Albums.Plugin.Data;
using Albums.Plugin.Data.Models;
using Albums.Plugin.Events;
using Albums.Plugin.MediaScan;
using Albums.Plugin.Search;
using Aurena.Core;
using Aurena.Core.Events;
using Aurena.Core.MediaLibrary;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Aurena.Infrastructure.Data;
using Aurena.Testing;
using Aurena.UI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using AlbumContext = Albums.Plugin.Data.Repository.AlbumContext;

namespace Albums.Plugin.Tests;

// Scan/rebuild coordination in AlbumMediaLibrary — the mutually-exclusive paths that keep a scan and a
// search-index rebuild from corrupting the index they both touch. These are timing-sensitive guards
// (a busy flag plus the scanner state) that a happy-path test never exercises, so they get dedicated
// concurrency tests here with the collaborators substituted.
public sealed class AlbumMediaLibraryScanLifecycleTests
{
    private readonly AlbumCache _cache = new();
    private readonly IArtworkService _artwork = Substitute.For<IArtworkService>();
    private readonly SyncBus _bus = new();
    private readonly IMediaPoolService _pools = Substitute.For<IMediaPoolService>();
    private readonly IAlbumStoreDouble _repository = Substitute.For<IAlbumStoreDouble>();
    private readonly ITrackScanService _scanner = Substitute.For<ITrackScanService>();
    private readonly IServiceScope _scope = Substitute.For<IServiceScope>();
    private readonly IServiceScopeFactory _scopeFactory = Substitute.For<IServiceScopeFactory>();
    private readonly IAlbumSearchIndex _index = Substitute.For<IAlbumSearchIndex>();
    private readonly IAlbumSearch _search = Substitute.For<IAlbumSearch>();

    public AlbumMediaLibraryScanLifecycleTests()
    {
        var provider = Substitute.For<IServiceProvider>();
        provider.GetService(typeof(IAlbumReader)).Returns(_repository);
        provider.GetService(typeof(IAlbumWriter)).Returns(_repository);
        provider.GetService(typeof(IUnitOfWork<AlbumContext>)).Returns(Substitute.For<IUnitOfWork<AlbumContext>>());
        _scope.ServiceProvider.Returns(provider);
        _scopeFactory.CreateScope().Returns(_scope);
    }

    [Fact]
    public async Task BeginScan_WhileRebuilding_ReturnsNoOpSession()
    {
        // Arrange — hold a rebuild open inside its index walk so _isRebuilding stays set, then race a
        // scan against it. The rebuild blocks on GetAllAlbumIdsAsync until we release it.
        var entered = new TaskCompletionSource();
        var release = new TaskCompletionSource();
        _repository.GetAllAlbumIdsAsync().Returns(async _ =>
        {
            entered.TrySetResult();
            await release.Task;
            return new List<AlbumId>();
        });

        var library = NewLibrary();
        var rebuild = library.RebuildAsync(CancellationToken.None);
        await entered.Task;

        // Act — a scan starting mid-rebuild must opt out rather than corrupt the index the rebuild owns.
        var session = await library.BeginScanAsync([], CancellationToken.None);

        // Assert
        Assert.Same(NoOpMediaScanSession.Instance, session);

        // Cleanup — let the rebuild finish.
        release.SetResult();
        await rebuild;
    }

    [Fact]
    public async Task Rebuild_WhileScanning_SkipsWithoutTouchingTheIndex()
    {
        // Arrange — a scan is already in progress.
        var library = NewLibrary();
        _pools.GetAllAsync().Returns(new List<MediaPool>());
        await using var scan = await library.BeginScanAsync([], CancellationToken.None);

        // Act — a rebuild requested while the library is busy is skipped, not queued.
        await library.RebuildAsync(CancellationToken.None);

        // Assert — it bailed before clearing or rebuilding the index, leaving the running scan alone.
        _index.DidNotReceive().ClearIndex();
        await _repository.DidNotReceive().GetAllAlbumIdsAsync();
    }

    [Fact]
    public async Task BeginScan_WhenSessionSetupFaults_EndsTheScan_AndRethrows()
    {
        // Arrange — opening the session faults (the pool snapshot throws). BeginScanAsync has already set
        // the scanner state by then, and the session never exists for the coordinator to dispose back.
        _pools.GetAllAsync().Returns<Task<IReadOnlyList<MediaPool>>>(_ => throw new InvalidOperationException("boom"));
        var library = NewLibrary();

        // Act / Assert — the fault surfaces...
        await Assert.ThrowsAsync<InvalidOperationException>(() => library.BeginScanAsync([], CancellationToken.None));

        // ...and the library unwound the state it set, so it isn't stuck reporting a scan that never ran.
        Assert.False(library.IsBusy);
    }

    [Fact]
    public async Task Rebuild_WhenGridLoadFinishesDuringScan_StillSkips()
    {
        // Arrange — a scan is running, then a grid load starts and completes while it is still going.
        _pools.GetAllAsync().Returns(new List<MediaPool>());
        _repository.GetAllAlbumSummariesAsyncEnumerable(Arg.Any<AlbumSortMode>(), Arg.Any<bool>())
            .Returns(NoAlbums());
        var library = NewLibrary();
        await using var scan = await library.BeginScanAsync([], CancellationToken.None);
        _bus.Publish(new MediaLibraryRequestItemsEvent(library.Id));

        // Act
        await library.RebuildAsync(CancellationToken.None);

        // Assert — the load finishing must not have declared the library idle under the live scan.
        _index.DidNotReceive().ClearIndex();
    }

    [Fact]
    public void AlbumRemoved_DropsTheAlbumFromTheCacheAndSearchIndex()
    {
        // Arrange — an album resident in the cache, as a claimed-then-rolled-back rip placeholder would be.
        var album = new Album(AlbumId.Generate(), "Ghost") { MediaPool = new MediaPool() };
        _cache.Upsert(AlbumSnapshot.From(album));
        _ = NewLibrary();

        // Act — whoever removed the album (delete, prune, rip rollback) only announces it.
        _bus.Publish(new AlbumRemovedEvent(album.Id));

        // Assert
        Assert.False(_cache.TryGet(album.Id, out _));
        _index.Received(1).RemoveAlbumsFromSearchIndex(Arg.Is<List<AlbumId>>(ids => ids.Contains(album.Id)));
    }

    private static async IAsyncEnumerable<Album> NoAlbums()
    {
        await Task.CompletedTask;
        yield break;
    }

    private AlbumMediaLibrary NewLibrary()
    {
        var cache = _cache;
        var queryService = new AlbumLibraryQueryService(
            _scopeFactory, _bus, _search, _pools, cache,
            new ConfigurationBuilder().Build(), NullLogger<AlbumLibraryQueryService>.Instance);

        var commands = new AlbumCommandHandler(
            _scopeFactory, _bus, _artwork, _index, _scanner,
            _pools, Substitute.For<IFolderContentRemover>(), cache,
            NullLogger<AlbumCommandHandler>.Instance);
        var indexBuilder = new AlbumSearchIndexBuilder(_index, _search, _bus, NullLogger<AlbumSearchIndexBuilder>.Instance);

        return new AlbumMediaLibrary(
            _scopeFactory, _bus, _index,
            new AlbumScanSessionFactory(
                _scopeFactory, _scanner, _index, _bus, _pools, NullLogger<AlbumScanSessionFactory>.Instance),
            Substitute.For<IPendingFolderDeletes>(),
            _pools, cache, commands, indexBuilder, queryService, NullLogger<AlbumMediaLibrary>.Instance);
    }
}