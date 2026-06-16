using Aurena.Core;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Aurena.Infrastructure.Data;
using Aurena.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using RetroFormats.Plugin.Data.Models;
using RetroFormats.Plugin.Data.Repository;
using RetroFormats.Plugin.Library;
using RetroFormats.Plugin.Registry;
using RetroFormats.Plugin.Scan;

namespace RetroFormats.Plugin.Tests;

// RetroScanService scans media-pool directories for retro module files and reconciles them against the
// DB. The module-parsing path needs real tracker/SID files, so these tests focus on the parts that are
// behaviourally observable without them: LoadAllCollectionsAsync (DB read + ordering + path resolution
// + duration filtering) and ScanAllPoolsAsync's orphan reconciliation + scan-started count, driven
// against an in-memory RetroContext with empty or non-retro pool directories (nothing to parse).
public sealed class RetroScanServiceTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly ServiceProvider _provider;
    private readonly IMediaPoolService _mediaPool = Substitute.For<IMediaPoolService>();
    private readonly SyncBus _bus = new();
    private readonly List<string> _tempDirs = [];

    public RetroScanServiceTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:;Foreign Keys=False");
        _connection.Open();
        var services = new ServiceCollection();
        services.AddDbContext<RetroContext>(o => o.UseSqlite(_connection));
        services.AddScoped<RetroRepository>();
        services.AddUnitOfWork<RetroContext>();
        _provider = services.BuildServiceProvider();
        using var scope = _provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<RetroContext>().Database.EnsureCreated();
    }

    public void Dispose()
    {
        _provider.Dispose();
        _connection.Dispose();
        foreach (var dir in _tempDirs.Where(Directory.Exists))
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    private RetroScanService CreateService()
    {
        return new RetroScanService(
            new RetroAgentRegistry(), _provider.GetRequiredService<IServiceScopeFactory>(),
            _mediaPool, _bus, NullLogger<RetroScanService>.Instance);
    }

    private MediaPool PoolWithDirectory(string name = "Retro")
    {
        var dir = Path.Combine(Path.GetTempPath(), $"aurena-retro-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        _tempDirs.Add(dir);
        return new MediaPool { Id = MediaPoolId.Generate(), Name = name, RootPath = dir };
    }

    private RetroContext NewContext()
    {
        return _provider.GetRequiredService<IServiceScopeFactory>().CreateScope()
            .ServiceProvider.GetRequiredService<RetroContext>();
    }

    private static async Task<List<T>> CollectAsync<T>(IAsyncEnumerable<T> source)
    {
        var items = new List<T>();
        await foreach (var item in source)
        {
            items.Add(item);
        }

        return items;
    }

    private async Task SeedAsync(params object[] entities)
    {
        await using var context = NewContext();
        foreach (var entity in entities)
        {
            context.Add(entity);
        }

        await context.SaveChangesAsync();
    }

    // ── LoadAllCollectionsAsync ──────────────────────────────────────────────────

    [Fact]
    public async Task LoadAllCollections_ResolvesTrackPathsToAbsolute_ViaPool()
    {
        // Arrange
        var pool = PoolWithDirectory();
        var collection = new RetroCollection { Name = "Demos", MediaPoolId = pool.Id };
        collection.Tracks.Add(new RetroTrack("sub/song.mod") { Name = "Song", Index = 1, MediaPoolId = pool.Id });
        await SeedAsync(collection);

        // Act
        var loaded = await CreateService().LoadAllCollectionsAsync(
            new Dictionary<MediaPoolId, MediaPool> { [pool.Id] = pool });

        // Assert — the stored relative path is resolved against the pool root.
        var track = loaded.Single().Tracks.Single();
        Assert.Equal(Path.Combine(pool.RootPath, "sub/song.mod"), track.FilePath);
    }

    [Fact]
    public async Task LoadAllCollections_PoolNotProvided_LeavesPathsRelative()
    {
        // Arrange
        var poolId = MediaPoolId.Generate();
        var collection = new RetroCollection { Name = "Demos", MediaPoolId = poolId };
        collection.Tracks.Add(new RetroTrack("song.mod") { Name = "Song", Index = 1, MediaPoolId = poolId });
        await SeedAsync(collection);

        // Act — the pool isn't in the lookup, so paths are returned as stored.
        var loaded = await CreateService().LoadAllCollectionsAsync(new Dictionary<MediaPoolId, MediaPool>());

        // Assert
        Assert.Equal("song.mod", loaded.Single().Tracks.Single().FilePath);
    }

    [Fact]
    public async Task LoadAllCollections_OrdersCollectionsByName()
    {
        // Arrange
        await SeedAsync(
            new RetroCollection { Name = "Zeta" },
            new RetroCollection { Name = "Alpha" },
            new RetroCollection { Name = "Mu" });

        // Act
        var loaded = await CreateService().LoadAllCollectionsAsync(new Dictionary<MediaPoolId, MediaPool>());

        // Assert
        Assert.Equal(["Alpha", "Mu", "Zeta"], loaded.Select(c => c.Name));
    }

    [Fact]
    public async Task LoadAllCollections_OrdersTracksByIndexThenSubsong()
    {
        // Arrange — interleaved indices/subsongs to prove the ordering.
        var collection = new RetroCollection { Name = "Tunes" };
        collection.Tracks.Add(new RetroTrack("b.mod") { Name = "B", Index = 2, SubsongIndex = 0 });
        collection.Tracks.Add(new RetroTrack("a2.mod") { Name = "A2", Index = 1, SubsongIndex = 1 });
        collection.Tracks.Add(new RetroTrack("a1.mod") { Name = "A1", Index = 1, SubsongIndex = 0 });
        await SeedAsync(collection);

        // Act
        var loaded = await CreateService().LoadAllCollectionsAsync(new Dictionary<MediaPoolId, MediaPool>());

        // Assert
        Assert.Equal(["A1", "A2", "B"], loaded.Single().Tracks.Select(t => t.Name));
    }

    [Fact]
    public async Task LoadAllCollections_MinDuration_FiltersShortSubsongs_ButKeepsUnknownDuration()
    {
        // Arrange — a long track, a short track, and one with unknown (zero) duration.
        var collection = new RetroCollection { Name = "Tunes" };
        collection.Tracks.Add(new RetroTrack("long.mod")
            { Name = "Long", Index = 1, Duration = TimeSpan.FromSeconds(120) });
        collection.Tracks.Add(new RetroTrack("short.mod")
            { Name = "Short", Index = 2, Duration = TimeSpan.FromSeconds(5) });
        collection.Tracks.Add(new RetroTrack("unknown.mod")
            { Name = "Unknown", Index = 3, Duration = TimeSpan.Zero });
        await SeedAsync(collection);

        // Act — filter out subsongs shorter than 30s (zero/unknown duration is kept).
        var loaded = await CreateService().LoadAllCollectionsAsync(
            new Dictionary<MediaPoolId, MediaPool>(), minSubsongDurationSeconds: 30);

        // Assert
        Assert.Equal(["Long", "Unknown"], loaded.Single().Tracks.Select(t => t.Name));
    }

    // ── StreamCollectionSummariesAsync ───────────────────────────────────────────

    [Fact]
    public async Task StreamCollectionSummaries_ReturnsTrackCounts_OrderedByName()
    {
        // Arrange — two collections with differing track counts, seeded out of name order.
        var zeta = new RetroCollection { Name = "Zeta" };
        zeta.Tracks.Add(new RetroTrack("z1.mod") { Name = "Z1", Index = 1 });
        zeta.Tracks.Add(new RetroTrack("z2.mod") { Name = "Z2", Index = 2 });
        var alpha = new RetroCollection { Name = "Alpha" };
        alpha.Tracks.Add(new RetroTrack("a1.mod") { Name = "A1", Index = 1 });
        await SeedAsync(zeta, alpha);

        // Act
        var summaries = await CollectAsync(CreateService().StreamCollectionSummariesAsync(0));

        // Assert — ordered by name, count carried without loading any track entity.
        Assert.Equal(["Alpha", "Zeta"], summaries.Select(s => s.Name));
        Assert.Equal([1, 2], summaries.Select(s => s.TrackCount));
    }

    [Fact]
    public async Task StreamCollectionSummaries_MinDuration_CountsOnlyQualifyingSubsongs()
    {
        // Arrange — a long, a short, and an unknown-duration subsong (unknown is kept like the open path).
        var collection = new RetroCollection { Name = "Tunes" };
        collection.Tracks.Add(new RetroTrack("long.mod") { Name = "Long", Index = 1, Duration = TimeSpan.FromSeconds(120) });
        collection.Tracks.Add(new RetroTrack("short.mod") { Name = "Short", Index = 2, Duration = TimeSpan.FromSeconds(5) });
        collection.Tracks.Add(new RetroTrack("unknown.mod") { Name = "Unknown", Index = 3, Duration = TimeSpan.Zero });
        await SeedAsync(collection);

        // Act — count subsongs of at least 30s (zero/unknown duration counts).
        var summaries = await CollectAsync(CreateService().StreamCollectionSummariesAsync(30));

        // Assert — long + unknown qualify, short is excluded.
        Assert.Equal(2, summaries.Single().TrackCount);
    }

    // ── LoadCollectionWithTracksAsync ────────────────────────────────────────────

    [Fact]
    public async Task LoadCollectionWithTracks_ResolvesPaths_OrdersTracks()
    {
        // Arrange
        var pool = PoolWithDirectory();
        var collection = new RetroCollection { Name = "Demos", MediaPoolId = pool.Id };
        collection.Tracks.Add(new RetroTrack("b.mod") { Name = "B", Index = 2, SubsongIndex = 0, MediaPoolId = pool.Id });
        collection.Tracks.Add(new RetroTrack("a.mod") { Name = "A", Index = 1, SubsongIndex = 0, MediaPoolId = pool.Id });
        await SeedAsync(collection);

        // Act
        var loaded = await CreateService().LoadCollectionWithTracksAsync(
            collection.Id, new Dictionary<MediaPoolId, MediaPool> { [pool.Id] = pool });

        // Assert — ordered by index, paths resolved to absolute.
        Assert.NotNull(loaded);
        Assert.Equal(["A", "B"], loaded!.Tracks.Select(t => t.Name));
        Assert.Equal(Path.Combine(pool.RootPath, "a.mod"), loaded.Tracks[0].FilePath);
    }

    [Fact]
    public async Task LoadCollectionWithTracks_UnknownId_ReturnsNull()
    {
        var loaded = await CreateService().LoadCollectionWithTracksAsync(
            RetroCollectionId.Generate(), new Dictionary<MediaPoolId, MediaPool>());

        Assert.Null(loaded);
    }

    [Fact]
    public async Task LoadCollectionWithTracks_MinDuration_FiltersShortSubsongs_ButKeepsUnknown()
    {
        // Arrange
        var collection = new RetroCollection { Name = "Tunes" };
        collection.Tracks.Add(new RetroTrack("long.mod") { Name = "Long", Index = 1, Duration = TimeSpan.FromSeconds(120) });
        collection.Tracks.Add(new RetroTrack("short.mod") { Name = "Short", Index = 2, Duration = TimeSpan.FromSeconds(5) });
        collection.Tracks.Add(new RetroTrack("unknown.mod") { Name = "Unknown", Index = 3, Duration = TimeSpan.Zero });
        await SeedAsync(collection);

        // Act
        var loaded = await CreateService().LoadCollectionWithTracksAsync(
            collection.Id, new Dictionary<MediaPoolId, MediaPool>(), minSubsongDurationSeconds: 30);

        // Assert
        Assert.Equal(["Long", "Unknown"], loaded!.Tracks.Select(t => t.Name));
    }

    // ── ScanAllPoolsAsync: scan-started count ────────────────────────────────────

    [Fact]
    public async Task ScanAllPools_EmptyPool_PublishesScanStartedWithZeroTotal()
    {
        // Arrange
        var pool = PoolWithDirectory();
        _mediaPool.GetAllAsync().Returns([pool]);

        // Act
        await CreateService().ScanAllPoolsAsync(null, CancellationToken.None);

        // Assert
        var started = Assert.Single(_bus.Published.OfType<RetroScanStartedEvent>());
        Assert.Equal(0, started.Total);
    }

    [Fact]
    public async Task ScanAllPools_NonRetroFiles_AreNotCounted()
    {
        // Arrange — a directory of non-retro files contributes nothing to the scan total.
        var pool = PoolWithDirectory();
        File.WriteAllText(Path.Combine(pool.RootPath, "readme.txt"), "x");
        File.WriteAllText(Path.Combine(pool.RootPath, "cover.jpg"), "x");
        _mediaPool.GetAllAsync().Returns([pool]);

        // Act
        await CreateService().ScanAllPoolsAsync(null, CancellationToken.None);

        // Assert
        Assert.Equal(0, _bus.Published.OfType<RetroScanStartedEvent>().Single().Total);
    }

    // ── ScanAllPoolsAsync: orphan reconciliation ─────────────────────────────────

    [Fact]
    public async Task ScanAllPools_RemovesTrack_WhoseFileNoLongerExists()
    {
        // Arrange — a track in a scanned pool whose backing file is gone.
        var pool = PoolWithDirectory();
        var collection = new RetroCollection { Name = "C", DirectoryPath = "", MediaPoolId = pool.Id };
        collection.Tracks.Add(new RetroTrack("missing.mod") { Name = "Gone", Index = 1, MediaPoolId = pool.Id });
        await SeedAsync(collection);
        _mediaPool.GetAllAsync().Returns([pool]);

        // Act
        await CreateService().ScanAllPoolsAsync(null, CancellationToken.None);

        // Assert
        await using var verify = NewContext();
        Assert.Empty(verify.Tracks);
    }

    [Fact]
    public async Task ScanAllPools_RemovesTrack_WhosePoolNoLongerExists()
    {
        // Arrange — a track whose pool id is not among the current pools.
        var scannedPool = PoolWithDirectory();
        var orphanPoolId = MediaPoolId.Generate();
        var collection = new RetroCollection { Name = "C", MediaPoolId = orphanPoolId };
        collection.Tracks.Add(new RetroTrack("x.mod") { Name = "Orphan", Index = 1, MediaPoolId = orphanPoolId });
        await SeedAsync(collection);
        _mediaPool.GetAllAsync().Returns([scannedPool]);

        // Act
        await CreateService().ScanAllPoolsAsync(null, CancellationToken.None);

        // Assert
        await using var verify = NewContext();
        Assert.Empty(verify.Tracks);
    }

    [Fact]
    public async Task ScanAllPools_RemovesCollection_InScannedPoolThatWasNotTouched()
    {
        // Arrange — an empty scanned pool means its stale collection is no longer present on disk.
        var pool = PoolWithDirectory();
        await SeedAsync(new RetroCollection { Name = "Stale", DirectoryPath = "old", MediaPoolId = pool.Id });
        _mediaPool.GetAllAsync().Returns([pool]);

        // Act
        await CreateService().ScanAllPoolsAsync(null, CancellationToken.None);

        // Assert
        await using var verify = NewContext();
        Assert.Empty(verify.Collections);
    }

    [Fact]
    public async Task ScanAllPools_KeepsCollection_InAPoolThatWasNotScanned()
    {
        // Arrange — a collection in a pool that isn't part of this scan must be left alone.
        var scannedPool = PoolWithDirectory();
        var otherPoolId = MediaPoolId.Generate();
        await SeedAsync(new RetroCollection { Name = "Keep", MediaPoolId = otherPoolId });
        _mediaPool.GetAllAsync().Returns([scannedPool]);

        // Act
        await CreateService().ScanAllPoolsAsync(null, CancellationToken.None);

        // Assert — only collections in a scanned pool are reconciled, so this one survives.
        await using var verify = NewContext();
        Assert.Single(verify.Collections);
    }
}
