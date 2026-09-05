// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Albums.Plugin.Albums;
using Albums.Plugin.Artwork;
using Albums.Plugin.MediaScan;
using Albums.Plugin.Search;
using Aurena.Core;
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
using IAlbumRepository = Albums.Plugin.Data.Repository.IAlbumRepository;

namespace Albums.Plugin.Tests;

// Scan/rebuild coordination in AlbumMediaLibrary — the mutually-exclusive paths that keep a scan and a
// search-index rebuild from corrupting the index they both touch. These are timing-sensitive guards
// (a busy flag plus the scanner state) that a happy-path test never exercises, so they get dedicated
// concurrency tests here with the collaborators substituted.
public sealed class AlbumMediaLibraryScanLifecycleTests
{
    private readonly IArtworkService _artwork = Substitute.For<IArtworkService>();
    private readonly SyncBus _bus = new();
    private readonly IMediaPoolService _pools = Substitute.For<IMediaPoolService>();
    private readonly IAlbumRepository _repository = Substitute.For<IAlbumRepository>();
    private readonly ITrackScanService _scanner = Substitute.For<ITrackScanService>();
    private readonly IServiceScope _scope = Substitute.For<IServiceScope>();
    private readonly IServiceScopeFactory _scopeFactory = Substitute.For<IServiceScopeFactory>();
    private readonly ISearchService _search = Substitute.For<ISearchService>();

    public AlbumMediaLibraryScanLifecycleTests()
    {
        var provider = Substitute.For<IServiceProvider>();
        provider.GetService(typeof(IAlbumRepository)).Returns(_repository);
        provider.GetService(typeof(IUnitOfWork<AlbumContext>)).Returns(Substitute.For<IUnitOfWork<AlbumContext>>());
        _scope.ServiceProvider.Returns(provider);
        _scopeFactory.CreateScope().Returns(_scope);
    }

    [Fact]
    public async Task BeginScan_WhileRebuilding_ReturnsNoOpSession_AndLeavesStateIdle()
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

        // Assert — it got the no-op session and never claimed the scanner (state stays Idle).
        Assert.Same(NoOpMediaScanSession.Instance, session);
        Assert.Equal(ScannerState.Idle, library.State);

        // Cleanup — let the rebuild finish.
        release.SetResult();
        await rebuild;
    }

    [Fact]
    public async Task Rebuild_WhileScanning_SkipsWithoutTouchingTheIndex()
    {
        // Arrange — a scan is already in progress.
        var library = NewLibrary();
        library.State = ScannerState.ScanningMusic;

        // Act — a rebuild requested while the library is busy is skipped, not queued.
        await library.RebuildAsync(CancellationToken.None);

        // Assert — it bailed before clearing or rebuilding the index, leaving the running scan alone.
        _search.DidNotReceive().ClearIndex();
        await _repository.DidNotReceive().GetAllAlbumIdsAsync();
        Assert.Equal(ScannerState.ScanningMusic, library.State);
    }

    [Fact]
    public async Task BeginScan_WhenSessionSetupFaults_ResetsStateToIdle_AndRethrows()
    {
        // Arrange — opening the session faults (the pool snapshot throws). BeginScanAsync has already set
        // the scanner state by then, and the session never exists for the coordinator to dispose back.
        _pools.GetAllAsync().Returns<Task<IReadOnlyList<MediaPool>>>(_ => throw new InvalidOperationException("boom"));
        var library = NewLibrary();

        // Act / Assert — the fault surfaces...
        await Assert.ThrowsAsync<InvalidOperationException>(() => library.BeginScanAsync([], CancellationToken.None));

        // ...and the library unwound the state it set, so it isn't stuck reporting a scan that never ran.
        Assert.Equal(ScannerState.Idle, library.State);
    }

    private AlbumMediaLibrary NewLibrary()
    {
        var cache = new AlbumCache();
        var queryService = new AlbumLibraryQueryService(
            _scopeFactory, _bus, _search, _pools, cache,
            new ConfigurationBuilder().Build(), NullLogger<AlbumLibraryQueryService>.Instance);

        var commands = new AlbumCommandHandler(
            _scopeFactory, _bus, _artwork, _search, _scanner,
            Substitute.For<IAlbumTagWriter>(), _pools, Substitute.For<IFolderContentRemover>(), cache,
            NullLogger<AlbumCommandHandler>.Instance);
        var indexBuilder = new AlbumSearchIndexBuilder(_search, _bus, NullLogger<AlbumSearchIndexBuilder>.Instance);

        return new AlbumMediaLibrary(
            _scopeFactory, _bus, _search, _scanner,
            Substitute.For<IPendingDeletesService>(),
            _pools, cache, commands, indexBuilder, queryService, NullLogger<AlbumMediaLibrary>.Instance);
    }
}