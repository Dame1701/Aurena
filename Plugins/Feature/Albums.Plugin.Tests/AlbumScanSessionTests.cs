// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Metadata;
using Albums.Plugin.Data.Repository;
using Albums.Plugin.Albums;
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
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using AlbumContext = Albums.Plugin.Data.Repository.AlbumContext;
using AlbumRepository = Albums.Plugin.Data.Repository.AlbumRepository;
using ISidecarService = Albums.Plugin.Metadata.ISidecarService;
using TagLibTagReader = Albums.Plugin.Metadata.TagLibTagReader;
using AlbumEntity = Albums.Plugin.Data.Models.Album;
using AlbumSidecar = Albums.Plugin.Metadata.AlbumSidecar;
using TrackEntity = Albums.Plugin.Data.Models.AlbumTrack;

namespace Albums.Plugin.Tests;

// Lifecycle edge cases for AlbumScanSession — the object the scan coordinator owns for one run. Two
// behaviours that are easy to regress and invisible in a happy-path scan: a cancelled run must NOT
// prune (it never visited every directory, so "missing on disk" can't be trusted), and a session
// whose setup faults must free its DI scope rather than leak it. Prune runs against a real SQLite
// AlbumRepository so the assertions are about real rows surviving / disappearing.
public sealed class AlbumScanSessionTests : IDisposable
{

    // Round-trips the album sidecar the scanner writes then reads back when resolving an album's
    // identity (mirrors TrackScanServiceTests) so a tag-driven album resolves its name from the tags
    // rather than falling back to the folder name.
    private readonly Dictionary<string, AlbumSidecar> _albumSidecars = [];
    private readonly SyncBus _bus = new();
    private readonly SqliteConnection _connection;
    private readonly DbContextOptions<AlbumContext> _options;
    private readonly MediaPool _pool;
    private readonly string _root;
    private readonly IAlbumSearchIndex _search = Substitute.For<IAlbumSearchIndex>();
    private readonly ISidecarService _sidecars = Substitute.For<ISidecarService>();

    public AlbumScanSessionTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:;Foreign Keys=False");
        _connection.Open();
        _options = new DbContextOptionsBuilder<AlbumContext>().UseSqlite(_connection).Options;
        using var ctx = new AlbumContext(_options);
        ctx.Database.EnsureCreated();

        _root = Path.Combine(Path.GetTempPath(), $"aurena_session_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_root);
        _pool = new MediaPool
        {
            Id = MediaPoolId.Generate(),
            Name = "Test",
            RootPath = _root
        };

        _sidecars.ReadAlbumAsync(Arg.Any<string>())
            .Returns(ci => _albumSidecars.GetValueOrDefault((string)ci[0]));
        _sidecars.When(s => s.WriteAlbumAsync(Arg.Any<string>(), Arg.Any<AlbumSidecar>()))
            .Do(ci => _albumSidecars[(string)ci[0]] = (AlbumSidecar)ci[1]);
    }

    public void Dispose()
    {
        _connection.Dispose();
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, true);
        }
    }

    [Fact]
    public async Task CompleteScan_FullRun_PrunesAlbumWhoseFilesAreAllGone()
    {
        // Arrange — an album whose only track points at a file that does not exist under the pool root,
        // so a full reconcile should drop it.
        var album = await SeedOrphanAlbumAsync();

        // Act — a non-cancelled completion runs the orphan prune.
        await using var session = await BeginSessionAsync();
        await session.CompleteScanAsync(CancellationToken.None);

        // Assert — the album is gone and the removal was announced so the cache / grid stay in step.
        Assert.Null(await LoadAlbumAsync(album.Id));
        Assert.Equal(album.Id, Assert.Single(_bus.Published.OfType<AlbumRemovedEvent>()).Id);
    }

    [Fact]
    public async Task CompleteScan_PrunesAlbumWhoseDirectoryIsScanExcluded_EvenThoughItsFilesExist()
    {
        // Arrange — an album whose track file really exists on disk, but whose directory has since been
        // marked scan-excluded (as a podcast download folder is). The per-track existence check would keep
        // it; the exclusion must prune it, clearing an album a past scan created before the folder was
        // opted out.
        var directory = Path.Combine(_root, "Podcasts", "feed");
        Directory.CreateDirectory(directory);
        var file = Path.Combine(directory, "episode.flac");
        File.WriteAllText(file, "x");
        File.WriteAllText(Path.Combine(directory, MediaScanExclusion.MarkerFileName), "");

        var album = new AlbumEntity("Some Feed", "Podcast", 2020)
        {
            MediaPoolId = _pool.Id,
            DirectoryPath = _pool.ToRelative(directory)
        };
        album.Tracks.Add(new TrackEntity(_pool.ToRelative(file))
        {
            Name = "Episode 1",
            Index = 1
        });
        await using (var context = new AlbumContext(_options))
        {
            await new AlbumRepository(context).AddOrUpdateAsync(album);
            await context.SaveChangesAsync();
        }

        // Act — a full, non-cancelled completion runs the orphan prune.
        await using var session = await BeginSessionAsync();
        await session.CompleteScanAsync(CancellationToken.None);

        // Assert — pruned despite the file still existing, and the removal announced.
        Assert.Null(await LoadAlbumAsync(album.Id));
        Assert.Equal(album.Id, Assert.Single(_bus.Published.OfType<AlbumRemovedEvent>()).Id);
    }

    [Fact]
    public async Task CompleteScan_Cancelled_LeavesOrphanAlbumForTheNextScan()
    {
        // Arrange — same orphan album as the full-run case.
        var album = await SeedOrphanAlbumAsync();

        // Act — a cancelled scan never visited every directory, so completion must skip the prune
        // rather than delete things it simply hadn't reached.
        await using var session = await BeginSessionAsync();
        await session.CompleteScanAsync(new CancellationToken(true));

        // Assert — the album survives untouched and nothing was announced as removed.
        Assert.NotNull(await LoadAlbumAsync(album.Id));
        Assert.Empty(_bus.Published.OfType<AlbumRemovedEvent>());
    }

    [Fact]
    public async Task ConsumeThenCancel_KeepsAlbumScannedBeforeCancel_ButSkipsThePrune()
    {
        // Arrange — an existing orphan album a full scan would prune, plus a real new album on disk that
        // the scan consumes before the user cancels.
        var orphan = await SeedOrphanAlbumAsync();
        var directory = Path.Combine(_root, "NewBand", "NewRecord");
        Directory.CreateDirectory(directory);
        var file = Path.Combine(directory, "01.wav");
        WavFixture.Write(file, "Opener", "New Record", "New Band", 1, year: 2020);

        await using var session = await BeginSessionAsync();

        // Act — consume the one directory the walk reached (committing the new album), then complete on a
        // token that was cancelled before the walk finished.
        var progress = new CountingProgress();
        await session.ConsumeAsync(new ScanUnit(_pool, directory, [file]), progress, CancellationToken.None);
        await session.CompleteScanAsync(new CancellationToken(true));

        // Assert — the album consumed before the cancel is kept (one progress tick, one reported change),
        // and completion is still announced...
        Assert.Equal(1, progress.Total);
        var names = (await AlbumsInDbAsync()).Select(a => a.Name).ToList();
        Assert.Contains("New Record", names);
        Assert.Equal(1, Assert.Single(_bus.Published.OfType<MediaLibraryScanCompletedEvent>()).ItemsChanged);

        // ...but the prune is skipped, so the orphan the walk never re-reached survives untouched.
        Assert.Contains(orphan.Name, names);
        Assert.Empty(_bus.Published.OfType<AlbumRemovedEvent>());
    }

    [Fact]
    public async Task BeginAsync_WhenSetupFaults_DisposesScopeSoItNeverLeaks()
    {
        // Arrange — a scope that resolves its services fine, but the pool snapshot (the last setup step)
        // throws. The scope is already open at that point and must be freed in BeginAsync's catch.
        var scope = Substitute.For<IServiceScope>();
        var provider = Substitute.For<IServiceProvider>();
        scope.ServiceProvider.Returns(provider);
        provider.GetService(typeof(IAlbumReader)).Returns(Substitute.For<IAlbumStoreDouble>());
        provider.GetService(typeof(IAlbumWriter)).Returns(Substitute.For<IAlbumStoreDouble>());
        provider.GetService(typeof(IUnitOfWork<AlbumContext>))
            .Returns(Substitute.For<IUnitOfWork<AlbumContext>>());
        var scopeFactory = Substitute.For<IServiceScopeFactory>();
        scopeFactory.CreateScope().Returns(scope);

        var pools = Substitute.For<IMediaPoolService>();
        pools.GetAllAsync().Returns<Task<IReadOnlyList<MediaPool>>>(_ => throw new InvalidOperationException("boom"));

        // Act / Assert — the fault propagates...
        await Assert.ThrowsAsync<InvalidOperationException>(() => new AlbumScanSessionFactory(
            scopeFactory, Substitute.For<ITrackScanService>(), _search, _bus, pools,
            NullLogger<AlbumScanSessionFactory>.Instance).BeginAsync([], () => { }));

        // ...and the scope was disposed, not leaked.
        scope.Received(1).Dispose();
    }

    // Builds a session over the real SQLite repository, the way the coordinator's BeginScanAsync does:
    // one scope, one context shared by the repository (reads/stages) and the unit of work (commits),
    // and a pool snapshot whose root exists so it is in scope for pruning.
    private async Task<AlbumScanSession> BeginSessionAsync()
    {
        var context = new AlbumContext(_options);
        var scope = Substitute.For<IServiceScope>();
        var provider = Substitute.For<IServiceProvider>();
        scope.ServiceProvider.Returns(provider);
        provider.GetService(typeof(IAlbumReader)).Returns(new AlbumRepository(context));
        provider.GetService(typeof(IAlbumWriter)).Returns(new AlbumRepository(context));
        provider.GetService(typeof(IUnitOfWork<AlbumContext>)).Returns(new TestUnitOfWork(context));
        var scopeFactory = Substitute.For<IServiceScopeFactory>();
        scopeFactory.CreateScope().Returns(scope);

        var pools = Substitute.For<IMediaPoolService>();
        pools.GetAllAsync().Returns([_pool]);

        var scanner = new TrackScanService(
            _sidecars, new TagLibTagReader(), Substitute.For<ILoudnessService>(), _bus,
            NullLogger<TrackScanService>.Instance);
        return await new AlbumScanSessionFactory(
            scopeFactory, scanner, _search, _bus, pools, NullLogger<AlbumScanSessionFactory>.Instance)
            .BeginAsync([_pool.Id], () => { });
    }

    private async Task<AlbumEntity> SeedOrphanAlbumAsync()
    {
        var album = new AlbumEntity("Vanished", "Nobody", 2000)
        {
            MediaPoolId = _pool.Id
        };
        album.Tracks.Add(new TrackEntity("Vanished/gone.flac")
        {
            Name = "Gone",
            Index = 1
        });

        await using var context = new AlbumContext(_options);
        var repo = new AlbumRepository(context);
        await repo.AddOrUpdateAsync(album);
        await context.SaveChangesAsync();
        return album;
    }

    private async Task<AlbumEntity?> LoadAlbumAsync(AlbumId id)
    {
        await using var context = new AlbumContext(_options);
        return await new AlbumRepository(context).GetTrackedAlbumByIdAsync(id);
    }

    private async Task<List<AlbumEntity>> AlbumsInDbAsync()
    {
        await using var context = new AlbumContext(_options);
        return await new AlbumRepository(context).GetAllAlbumsAsync();
    }

    // A synchronous IProgress so tick counts are deterministic; the production Progress<int> posts to a
    // synchronization context asynchronously, which would race the assertions.
    private sealed class CountingProgress : IProgress<int>
    {
        public int Total { get; private set; }

        public void Report(int value)
        {
            Total += value;
        }
    }

    // Commits the same context the repository stages onto, standing in for the DI-provided
    // IUnitOfWork<AlbumContext> (whose implementation is internal to Aurena.Infrastructure).
    private sealed class TestUnitOfWork(AlbumContext context) : IUnitOfWork<AlbumContext>
    {
        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
            => context.SaveChangesAsync(cancellationToken);
    }
}